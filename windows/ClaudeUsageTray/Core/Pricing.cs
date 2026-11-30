// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace ClaudeUsageTray.Core;

/// <summary>USD per million tokens for one model.</summary>
public sealed class ModelPrice
{
    public double Input { get; init; }
    public double CacheWrite5m { get; init; }
    public double CacheWrite1h { get; init; }
    public double CacheRead { get; init; }
    public double Output { get; init; }
    /// <summary>Only for long-context prices: prompt size (tokens) above which they apply.</summary>
    public long Threshold { get; init; }
}

/// <summary>
/// The price table (pricing.json), shared with the GNOME extension. It is generated from Anthropic's
/// pricing page and refreshed weekly in that repository; this app downloads the latest copy at most once a
/// day and falls back to the copy embedded in the executable.
/// </summary>
public sealed class PricingTable
{
    const string RemoteUrl =
        "https://raw.githubusercontent.com/fredycibersec/gnome-shell-extension-claude-usage/main/src/helper/pricing.json";
    static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);

    public string Updated { get; private set; } = "";
    public string Origin { get; private set; } = "bundled";
    public Dictionary<string, ModelPrice> Models { get; } = new();
    public Dictionary<string, ModelPrice> LongContext { get; } = new();
    public Dictionary<string, ModelPrice> Fast { get; } = new();
    public double UsGeoMultiplier { get; private set; } = 1.1;
    public double WebSearchPerRequest { get; private set; } = 0.01;

    static string CachePath => Path.Combine(Paths.CacheDir, "pricing.json");
    static string StampPath => Path.Combine(Paths.CacheDir, "pricing.checked");

    public static PricingTable Load(HttpClient http, bool remote)
    {
        var bundled = Parse(ReadBundled(), "bundled")
                      ?? throw new InvalidDataException("embedded pricing.json is invalid");
        PricingTable? cached = null;
        try { cached = Parse(File.ReadAllText(CachePath), "cache"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        // A copy older than the embedded one is never preferred (e.g. after updating the app).
        if (cached != null && string.CompareOrdinal(cached.Updated, bundled.Updated) < 0)
            cached = null;

        bool due;
        try { due = DateTime.UtcNow - File.GetLastWriteTimeUtc(StampPath) > MaxAge || !File.Exists(StampPath); }
        catch (Exception) { due = true; }

        if (remote && due)
        {
            try
            {
                File.WriteAllText(StampPath, DateTime.UtcNow.ToString("o"));   // last attempt, ok or not
                var text = http.GetStringAsync(RemoteUrl).GetAwaiter().GetResult();
                var fresh = Parse(text, "remote");
                if (fresh != null && string.CompareOrdinal(fresh.Updated, bundled.Updated) >= 0)
                {
                    var tmp = CachePath + ".tmp";
                    File.WriteAllText(tmp, text);
                    File.Move(tmp, CachePath, overwrite: true);
                    return fresh;
                }
            }
            // OperationCanceledException covers the HttpClient timeout (TaskCanceledException).
            catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException
                                          or OperationCanceledException) { }
        }
        return cached ?? bundled;
    }

    static string ReadBundled()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("pricing.json")
                      ?? throw new InvalidDataException("pricing.json is not embedded");
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    static ModelPrice ReadPrice(JsonElement e) => new()
    {
        Input = Num(e, "input"),
        CacheWrite5m = Num(e, "cache_write_5m"),
        CacheWrite1h = Num(e, "cache_write_1h"),
        CacheRead = Num(e, "cache_read"),
        Output = Num(e, "output"),
        Threshold = e.TryGetProperty("threshold", out var t) && t.ValueKind == JsonValueKind.Number ? t.GetInt64() : 0,
    };

    static double Num(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;

    /// <summary>Parses and validates a price table; null when it does not look right.</summary>
    static PricingTable? Parse(string text, string origin)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            var t = new PricingTable { Origin = origin };
            t.Updated = root.TryGetProperty("updated", out var u) ? u.GetString() ?? "" : "";
            if (!root.TryGetProperty("models", out var models) || models.ValueKind != JsonValueKind.Object)
                return null;
            foreach (var m in models.EnumerateObject())
            {
                var p = ReadPrice(m.Value);
                foreach (var v in new[] { p.Input, p.CacheWrite5m, p.CacheWrite1h, p.CacheRead, p.Output })
                    if (!(v > 0 && v < 1000))
                        return null;
                t.Models[m.Name] = p;
            }
            if (t.Models.Count < 5)
                return null;
            if (root.TryGetProperty("long_context", out var lc) && lc.ValueKind == JsonValueKind.Object)
                foreach (var m in lc.EnumerateObject())
                    t.LongContext[m.Name] = ReadPrice(m.Value);
            if (root.TryGetProperty("fast", out var fast) && fast.ValueKind == JsonValueKind.Object)
                foreach (var m in fast.EnumerateObject())
                    t.Fast[m.Name] = ReadPrice(m.Value);
            if (root.TryGetProperty("us_geo_multiplier", out var g) && g.ValueKind == JsonValueKind.Number)
                t.UsGeoMultiplier = g.GetDouble();
            if (root.TryGetProperty("web_search_per_request", out var w) && w.ValueKind == JsonValueKind.Number)
                t.WebSearchPerRequest = w.GetDouble();
            return t;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>API-equivalent cost of one logged request, or null when the model has no known price.</summary>
    public double? Cost(LogEntry e)
    {
        if (!Models.TryGetValue(e.Model, out var price))
            return null;
        var isLong = LongContext.TryGetValue(e.Model, out var lc)
                     && e.Input + e.CacheWrite5m + e.CacheWrite1h + e.CacheRead > lc.Threshold;
        if (isLong)
            price = lc!;
        var cost = (e.Input * price.Input + e.CacheWrite5m * price.CacheWrite5m + e.CacheWrite1h * price.CacheWrite1h
                    + e.CacheRead * price.CacheRead + e.Output * price.Output) / 1_000_000;
        if (e.Fast)   // fast mode multiplies every category (caching multipliers stack on top)
            cost *= Fast.TryGetValue(e.Model, out var f) && !isLong && price.Input > 0 ? f.Input / price.Input : 2.0;
        if (e.GeoUs)
            cost *= UsGeoMultiplier;
        return cost + e.WebSearches * WebSearchPerRequest;
    }
}
