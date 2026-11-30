// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Globalization;
using ClaudeUsageTray.Core;

namespace ClaudeUsageTray.UI;

public static class Format
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Usd(double? v)
    {
        if (v == null)
            return "—";
        var x = v.Value;
        if (x >= 1000)
            return "$" + (x / 1000).ToString("0.0", Inv) + "k";
        if (x >= 100)
            return "$" + x.ToString("0", Inv);
        return "$" + x.ToString("0.00", Inv);
    }

    public static string Money(double? v, string currency)
    {
        try
        {
            var nf = (NumberFormatInfo)CultureInfo.CurrentCulture.NumberFormat.Clone();
            nf.CurrencySymbol = currency switch { "USD" => "$", "EUR" => "€", "GBP" => "£", _ => currency + " " };
            return (v ?? 0).ToString("C2", nf);
        }
        catch (Exception)
        {
            return $"{v ?? 0:0.00} {currency}";
        }
    }

    public static string Tokens(double n)
    {
        foreach (var (div, suf) in new[] { (1e9, "B"), (1e6, "M"), (1e3, "k") })
            if (n >= div)
                return (n / div).ToString(n / div >= 100 ? "0" : "0.0", Inv) + suf;
        return Math.Round(n).ToString(Inv);
    }

    public static string Countdown(DateTimeOffset? at)
    {
        if (at == null)
            return "";
        var secs = (at.Value - DateTimeOffset.Now).TotalSeconds;
        if (secs <= 0)
            return Strings.T("resetting…");
        var d = (int)(secs / 86400);
        var h = (int)(secs % 86400 / 3600);
        var m = (int)(secs % 3600 / 60);
        var left = d > 0 ? $"{d} d {h} h" : h > 0 ? $"{h} h {m:00} min" : $"{m} min";
        var local = at.Value.ToLocalTime();
        var when = d > 0 ? local.ToString("ddd HH:mm", CultureInfo.CurrentCulture) : local.ToString("HH:mm");
        return $"{Strings.F("resets in {0}", left)} · {when}";
    }

    /// <summary>Short countdown for the tooltip: 2h05 / 3d 4h.</summary>
    public static string ShortCountdown(DateTimeOffset? at)
    {
        if (at == null)
            return "";
        var secs = Math.Max(0, (at.Value - DateTimeOffset.Now).TotalSeconds);
        var d = (int)(secs / 86400);
        var h = (int)(secs % 86400 / 3600);
        var m = (int)(secs % 3600 / 60);
        return d > 0 ? $"{d}d {h}h" : $"{h}h{m:00}";
    }

    public static string Ago(double? epoch)
    {
        if (epoch == null)
            return Strings.T("never");
        var s = Math.Max(0, UsageApi.Now - epoch.Value);
        if (s < 60)
            return Strings.T("just now");
        if (s < 3600)
            return Strings.F("{0} min ago", (int)(s / 60));
        return Strings.F("{0} h ago", (int)(s / 3600));
    }

    public static string Day(DateOnly d, string fmt = "ddd d MMM") =>
        d.ToDateTime(TimeOnly.MinValue).ToString(fmt, CultureInfo.CurrentCulture);

    public static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpper(s[0]) + s[1..];
}
