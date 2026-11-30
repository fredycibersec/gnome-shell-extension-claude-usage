// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Windows.Media;
using Microsoft.Win32;

namespace ClaudeUsageTray.UI;

/// <summary>Colours for the flyout, following the Windows light/dark app mode.</summary>
public sealed class Theme
{
    public bool Dark { get; }
    public SolidColorBrush Background { get; }
    public SolidColorBrush Card { get; }
    public SolidColorBrush Border { get; }
    public SolidColorBrush Text { get; }
    public SolidColorBrush Muted { get; }
    public SolidColorBrush Track { get; }

    // Same palette as the GNOME extension
    public static readonly Color Accent = Hex("#D97757");
    public static readonly Color Ok = Hex("#57e389");
    public static readonly Color Warn = Hex("#f6d32d");
    public static readonly Color Crit = Hex("#ff7b63");
    public static readonly Color InputColor = Hex("#62a0ea");
    public static readonly Color CacheWriteColor = Hex("#c061cb");
    public static readonly Color CacheReadColor = Hex("#6b6b78");
    public static readonly Color Grey = Hex("#9a9996");

    Theme(bool dark)
    {
        Dark = dark;
        Background = Brush(dark ? "#202020" : "#f3f3f3");
        Card = Brush(dark ? "#2b2b2b" : "#ffffff");
        Border = Brush(dark ? "#3a3a3a" : "#d9d9d9");
        Text = Brush(dark ? "#ffffff" : "#1a1a1a");
        Muted = Brush(dark ? "#a6a6a6" : "#616161");
        Track = Brush(dark ? "#3d3d3d" : "#e1e1e1");
    }

    public static Theme Current()
    {
        var dark = true;
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (k?.GetValue("AppsUseLightTheme") is int v)
                dark = v == 0;
        }
        catch (Exception) { }
        return new Theme(dark);
    }

    /// <summary>Severity colour of a percentage. In light mode the darker variants keep the contrast.</summary>
    public Color Severity(double pct) => pct >= 90 ? (Dark ? Crit : Hex("#c0392b"))
                                       : pct >= 70 ? (Dark ? Warn : Hex("#b7950b"))
                                       : (Dark ? Ok : Hex("#1e8449"));

    public static Color ModelColor(string? name)
    {
        var fam = (name ?? "").Split(' ')[0].ToLowerInvariant();
        return fam switch
        {
            "fable" => Hex("#e5a50a"), "mythos" => Hex("#dc8add"), "opus" => Hex("#D97757"),
            "sonnet" => Hex("#62a0ea"), "haiku" => Hex("#57e389"), _ => Grey,
        };
    }

    public static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static SolidColorBrush Brush(string hex) => Brush(Hex(hex));

    public static SolidColorBrush Brush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
