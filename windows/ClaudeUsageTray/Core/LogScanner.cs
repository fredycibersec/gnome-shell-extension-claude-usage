// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ClaudeUsageTray.Core;

/// <summary>Token usage of one assistant message, as logged by Claude Code.</summary>
public sealed record LogEntry(
    double Ts, string Model, long Input, long CacheWrite5m, long CacheWrite1h, long CacheRead, long Output,
    bool Fast, bool GeoUs, int WebSearches, string Project)
{
    public long Tokens => Input + CacheWrite5m + CacheWrite1h + CacheRead + Output;
}

/// <summary>
/// Reads Claude Code's JSONL logs (~/.claude/projects/**/*.jsonl) incrementally: only what was appended since
/// the last pass is parsed, and the parsed entries are kept in a cache file between runs.
/// </summary>
public static class LogScanner
{
    const int CacheVersion = 1;

    sealed class FileState
    {
        public long Id { get; set; }            // creation time: Windows has no stable inode to compare
        public long Offset { get; set; }
        public long Size { get; set; }
        public long Mtime { get; set; }
        public Dictionary<string, LogEntry> Entries { get; set; } = new();
    }

    sealed class Cache
    {
        public int Version { get; set; }
        public Dictionary<string, FileState> Files { get; set; } = new();
    }

    static string CachePath => Path.Combine(Paths.CacheDir, "logs-v1.json");
    static readonly Regex DateSuffix = new(@"-\d{8}$", RegexOptions.Compiled);

    /// <summary>claude-sonnet-4-5-20250929 → claude-sonnet-4-5</summary>
    public static string NormModel(string? model) => DateSuffix.Replace(model ?? "", "");

    public static (List<LogEntry> Entries, List<string> Errors) Scan(bool rescan = false)
    {
        var cache = rescan ? null : JsonFile.Load<Cache>(CachePath);
        if (cache == null || cache.Version != CacheVersion)
            cache = new Cache { Version = CacheVersion };
        var files = cache.Files;
        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();

        foreach (var root in Paths.ProjectRoots())
        {
            IEnumerable<string> paths;
            try { paths = Directory.EnumerateFiles(root, "*.jsonl", SearchOption.AllDirectories); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                errors.Add($"{root}: {e.Message}");
                continue;
            }
            foreach (var path in paths)
            {
                present.Add(path);
                FileInfo info;
                try
                {
                    info = new FileInfo(path);
                    _ = info.Length;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
                long id = info.CreationTimeUtc.Ticks, size = info.Length, mtime = info.LastWriteTimeUtc.Ticks;
                files.TryGetValue(path, out var fc);
                if (fc != null && fc.Id == id && fc.Size == size && fc.Mtime == mtime)
                    continue;
                // New, replaced or truncated file → read it from the start
                if (fc == null || fc.Id != id || size < fc.Offset)
                    fc = new FileState { Id = id };
                byte[] data;
                try
                {
                    // Claude Code may be writing the file right now: share it for reading and writing.
                    using var fs = new FileStream(path, FileMode.Open, FileAccess.Read,
                                                  FileShare.ReadWrite | FileShare.Delete);
                    fs.Seek(fc.Offset, SeekOrigin.Begin);
                    using var ms = new MemoryStream();
                    fs.CopyTo(ms);
                    data = ms.ToArray();
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    errors.Add($"{path}: {e.Message}");
                    continue;
                }
                var end = Array.LastIndexOf(data, (byte)'\n');
                if (end >= 0)
                {
                    foreach (var raw in Encoding.UTF8.GetString(data, 0, end).Split('\n'))
                    {
                        var r = ParseRecord(raw);
                        if (r != null)
                            fc.Entries[r.Value.Key] = r.Value.Entry;    // the last fragment of a message wins
                    }
                    fc.Offset += end + 1;
                }
                fc.Size = size;
                fc.Mtime = mtime;
                files[path] = fc;
            }
        }

        foreach (var p in new List<string>(files.Keys))   // deleted files are forgotten
            if (!present.Contains(p))
                files.Remove(p);
        try { JsonFile.SaveAtomic(CachePath, cache); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { errors.Add($"cache: {e.Message}"); }

        // Global de-duplication: resumed sessions copy the earlier history into the new file.
        var merged = new Dictionary<string, LogEntry>();
        foreach (var fc in files.Values)
            foreach (var kv in fc.Entries)
                merged[kv.Key] = kv.Value;
        return (new List<LogEntry>(merged.Values), errors);
    }

    static long Int(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetInt64() : 0;

    static string? Str(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;

    static JsonElement Obj(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object
            ? v : default;

    /// <summary>(dedupe key, entry) for a line holding the usage of an assistant message, or null.</summary>
    public static (string Key, LogEntry Entry)? ParseRecord(string line)
    {
        if (!line.Contains("\"usage\"") || !line.Contains("\"assistant\""))
            return null;
        JsonDocument doc;
        try { doc = JsonDocument.Parse(line); }
        catch (JsonException) { return null; }
        using (doc)
        {
            var rec = doc.RootElement;
            if (rec.ValueKind != JsonValueKind.Object || Str(rec, "type") != "assistant")
                return null;
            var msg = Obj(rec, "message");
            var usage = Obj(msg, "usage");
            var model = NormModel(Str(msg, "model"));
            if (usage.ValueKind != JsonValueKind.Object || model.Length == 0 || model == "<synthetic>")
                return null;
            long inp = Int(usage, "input_tokens"), outp = Int(usage, "output_tokens");
            long cw = Int(usage, "cache_creation_input_tokens"), cr = Int(usage, "cache_read_input_tokens");
            // Incomplete streaming fragments: stop_reason null, no output and no cache
            if (msg.TryGetProperty("stop_reason", out var sr) && sr.ValueKind == JsonValueKind.Null
                && outp == 0 && cw == 0 && cr == 0)
                return null;
            if (inp == 0 && outp == 0 && cw == 0 && cr == 0)
                return null;
            var cc = Obj(usage, "cache_creation");
            long w1h = Int(cc, "ephemeral_1h_input_tokens"), w5m = Int(cc, "ephemeral_5m_input_tokens");
            if (w1h + w5m != cw)          // breakdown missing or inconsistent → the rest as 5-minute writes
            {
                w1h = Math.Min(w1h, cw);
                w5m = cw - w1h;
            }
            var stu = Obj(usage, "server_tool_use");
            if (!DateTimeOffset.TryParse(Str(rec, "timestamp"), CultureInfo.InvariantCulture,
                                         DateTimeStyles.AssumeUniversal, out var ts))
                return null;
            var mid = Str(msg, "id") ?? "";
            var rid = Str(rec, "requestId") ?? Str(rec, "request_id") ?? "";
            var key = mid.Length > 0 || rid.Length > 0
                ? $"{mid}:{rid}"
                : $"{Str(rec, "sessionId")}:{Str(rec, "uuid")}";
            var cwd = (Str(rec, "cwd") ?? "").TrimEnd('/', '\\');
            var slash = cwd.LastIndexOfAny(new[] { '/', '\\' });
            var project = slash >= 0 ? cwd[(slash + 1)..] : cwd;
            return (key, new LogEntry(
                Math.Round(ts.ToUnixTimeMilliseconds() / 1000.0, 3), model, inp, w5m, w1h, cr, outp,
                Str(usage, "speed") == "fast", Str(usage, "inference_geo") == "us",
                (int)Int(stu, "web_search_requests"), project.Length > 0 ? project : "?"));
        }
    }
}
