// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.IO;
using ClaudeUsageTray.Core;
using Microsoft.Win32;

namespace ClaudeUsageTray;

/// <summary>User settings, kept in %LOCALAPPDATA%\ClaudeUsageTray\settings.json.</summary>
public sealed class Settings
{
    /// <summary>Draw the session percentage in the tray icon (otherwise a small gauge).</summary>
    public bool ShowPercent { get; set; } = true;
    /// <summary>Minutes between background refreshes.</summary>
    public int RefreshMinutes { get; set; } = 3;
    /// <summary>Download the latest price table once a day (otherwise use the embedded one).</summary>
    public bool UpdatePrices { get; set; } = true;

    static string FilePath => Path.Combine(Paths.AppDir, "settings.json");

    public static Settings Load()
    {
        var s = JsonFile.Load<Settings>(FilePath) ?? new Settings();
        s.RefreshMinutes = Math.Clamp(s.RefreshMinutes, 1, 60);
        return s;
    }

    public void Save()
    {
        try { JsonFile.SaveAtomic(FilePath, this); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // ── Start with Windows (HKCU Run key, no admin rights needed) ─────────────────────────────────────────

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunValue = "ClaudeUsageTray";

    public static bool StartWithWindows
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue(RunValue) is string;
        }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value && Environment.ProcessPath is { } exe)
                k.SetValue(RunValue, $"\"{exe}\"");
            else
                k.DeleteValue(RunValue, throwOnMissingValue: false);
        }
    }
}
