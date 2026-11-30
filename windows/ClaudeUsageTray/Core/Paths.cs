// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace ClaudeUsageTray.Core;

/// <summary>Where Claude Code keeps its files and where this app keeps its own.</summary>
public static class Paths
{
    public static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>%LOCALAPPDATA%\ClaudeUsageTray (settings and caches).</summary>
    public static string AppDir
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                   "ClaudeUsageTray");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string CacheDir
    {
        get
        {
            var dir = Path.Combine(AppDir, "cache");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    /// <summary>Claude Code config directories: CLAUDE_CONFIG_DIR (comma separated) or ~/.claude.</summary>
    public static List<string> ClaudeConfigDirs()
    {
        var dirs = new List<string>();
        var env = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
        if (!string.IsNullOrWhiteSpace(env))
            foreach (var p in env.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                dirs.Add(p);
        dirs.Add(Path.Combine(Home, ".config", "claude"));
        dirs.Add(Path.Combine(Home, ".claude"));
        return dirs;
    }

    /// <summary>The OAuth credentials file Claude Code writes (first config dir that has one).</summary>
    public static string CredentialsFile()
    {
        foreach (var d in ClaudeConfigDirs())
        {
            var f = Path.Combine(d, ".credentials.json");
            if (File.Exists(f))
                return f;
        }
        return Path.Combine(Home, ".claude", ".credentials.json");
    }

    public static List<string> ProjectRoots()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var roots = new List<string>();
        foreach (var d in ClaudeConfigDirs())
        {
            string full;
            try { full = Path.GetFullPath(Path.Combine(d, "projects")); }
            catch (Exception) { continue; }
            if (Directory.Exists(full) && seen.Add(full))
                roots.Add(full);
        }
        return roots;
    }
}

public static class JsonFile
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = false,
    };

    public static T? Load<T>(string path) where T : class
    {
        try
        {
            using var s = File.OpenRead(path);
            return JsonSerializer.Deserialize<T>(s, Options);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException
                                      or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Writes to a temporary file and renames it, so readers never see half a file.</summary>
    public static void SaveAtomic<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = $"{path}.{Environment.ProcessId}.tmp";
        using (var s = File.Create(tmp))
            JsonSerializer.Serialize(s, value, Options);
        File.Move(tmp, path, overwrite: true);
    }
}
