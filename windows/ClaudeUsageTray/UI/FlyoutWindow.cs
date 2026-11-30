// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using ClaudeUsageTray.Core;

namespace ClaudeUsageTray.UI;

/// <summary>
/// The panel that opens above the tray icon, like the Windows 11 volume or network flyouts. It is rebuilt
/// from the latest snapshot every time it is shown or the data changes.
/// </summary>
public sealed class FlyoutWindow : Window
{
    const double PanelWidth = 400;
    const double ScreenMargin = 12;
    public const string UsageUrl = "https://claude.ai/settings/usage";

    readonly StackPanel _content = new();
    readonly ScrollViewer _scroll;
    readonly Border _frame;
    Theme _theme = Theme.Current();
    Snapshot? _snap;
    bool _loading;

    /// <summary>Raised by the refresh button.</summary>
    public event Action? RefreshRequested;

    /// <summary>When the flyout was last hidden by losing focus (to tell a toggle click from a reopen).</summary>
    public DateTime LastAutoHide { get; private set; } = DateTime.MinValue;

    public FlyoutWindow()
    {
        Title = "Claude Usage";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = true;
        SizeToContent = SizeToContent.Height;
        Width = PanelWidth;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 12.5;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        _content.Margin = new Thickness(16, 14, 16, 14);
        _scroll = new ScrollViewer
        {
            Content = _content,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        _frame = new Border { BorderThickness = new Thickness(1), Child = _scroll };
        Content = _frame;

        Deactivated += (_, _) =>
        {
            if (IsVisible)
            {
                LastAutoHide = DateTime.UtcNow;
                Hide();
            }
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                Hide();
        };
        SourceInitialized += (_, _) => ApplyWindowsChrome();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(PlaceAboveTray);
        SizeChanged += (_, _) => PlaceAboveTray();
    }

    // ── Showing ─────────────────────────────────────────────────────────────────────────────────────────

    public void ShowFlyout()
    {
        _theme = Theme.Current();
        Rebuild();
        // Height limit: the work area of the screen under the pointer, minus a margin.
        var wa = WorkAreaPx();
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
        MaxHeight = Math.Max(200, wa.Height / scale - 2 * ScreenMargin);
        Show();
        PlaceAboveTray();
        Activate();
        Focus();
    }

    public void Update(Snapshot? snap, bool loading)
    {
        _snap = snap;
        _loading = loading;
        if (IsVisible)
            Rebuild();
    }

    static System.Drawing.Rectangle WorkAreaPx() =>
        System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;

    /// <summary>Bottom-right corner of the work area (the Windows 11 taskbar is always at the bottom).</summary>
    void PlaceAboveTray()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !IsVisible)
            return;
        if (!GetWindowRect(hwnd, out var r))
            return;
        var wa = WorkAreaPx();
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var m = (int)Math.Round(ScreenMargin * scale);
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        SetWindowPos(hwnd, IntPtr.Zero, wa.Right - w - m, wa.Bottom - h - m, 0, 0,
                     SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    void ApplyWindowsChrome()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        try
        {
            int round = DWMWCP_ROUND;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
            int dark = _theme.Dark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        }
        catch (Exception) { }    // older Windows: square corners, nothing else changes
    }

    // ── Content ─────────────────────────────────────────────────────────────────────────────────────────

    void Rebuild()
    {
        Background = _theme.Background;
        _frame.Background = _theme.Background;
        _frame.BorderBrush = _theme.Border;
        Foreground = _theme.Text;
        _content.Children.Clear();
        var d = _snap;

        // Header: title, plan badge, last update, refresh button
        var header = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 8) };
        var title = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        title.Children.Add(Text("Claude", 16, FontWeights.SemiBold));
        if (!string.IsNullOrEmpty(d?.Plan))
            title.Children.Add(new Border
            {
                Background = Theme.Brush(Color.FromArgb(48, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B)),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 1, 7, 2),
                Margin = new Thickness(8, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = Text(Format.Capitalize(d!.Plan!), 11, FontWeights.SemiBold, Theme.Brush(Theme.Accent)),
            });
        DockPanel.SetDock(title, Dock.Left);
        header.Children.Add(title);
        var refresh = new Button
        {
            Content = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 13,
            ToolTip = Strings.T("Refresh now"), Padding = new Thickness(6, 3, 6, 3), Margin = new Thickness(8, 0, 0, 0),
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = _theme.Text,
            Cursor = Cursors.Hand, IsEnabled = !_loading,
        };
        refresh.Click += (_, _) => RefreshRequested?.Invoke();
        DockPanel.SetDock(refresh, Dock.Right);
        header.Children.Add(refresh);
        var updated = Muted(_loading ? Strings.T("Updating…")
                           : d != null ? Strings.F("Updated {0}", Format.Ago(d.GeneratedAt)) : Strings.T("Loading…"));
        updated.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(updated, Dock.Right);
        header.Children.Add(updated);
        _content.Children.Add(header);

        if (d == null)
            return;

        // Warnings
        var warnings = new List<string>();
        if (!string.IsNullOrEmpty(d.Error))
            warnings.Add(d.Limits.Count > 0
                ? Strings.F("{0} — showing the last data ({1})", d.Error!, Format.Ago(d.FetchedAt))
                : d.Error!);
        warnings.AddRange(d.Errors);
        foreach (var w in warnings)
        {
            var t = Text("⚠ " + w, 12, FontWeights.Normal, Theme.Brush(Theme.Crit));
            t.TextWrapping = TextWrapping.Wrap;
            t.Margin = new Thickness(0, 0, 0, 6);
            _content.Children.Add(t);
        }

        // Plan limits
        if (d.Limits.Count > 0 || d.Extra != null)
        {
            Section(Strings.T("PLAN LIMITS"));
            foreach (var l in d.Limits)
                LimitRow(l);
            if (d.Extra is { } ex)
            {
                var pct = ex.Percent ?? (ex.Limit > 0 ? 100.0 * (ex.Used ?? 0) / ex.Limit.Value : 0);
                LimitRow(new Limit { Id = "extra", Label = Strings.T("Extra usage (month)"), Kind = "extra", Percent = pct },
                         right: $"{Format.Money(ex.Used, ex.Currency)} / {Format.Money(ex.Limit, ex.Currency)}",
                         sub: ex.LimitReached ? Strings.T("spend limit reached") : Strings.T("real spend beyond the plan"),
                         color: Theme.Accent);
            }
        }

        var loc = d.Local;
        if (loc != null)
        {
            Section(Strings.T("USAGE · API-EQUIVALENT COST (USD)"));
            var tiles = new UniformGrid { Columns = 4, Margin = new Thickness(-3, 0, -3, 0) };
            foreach (var (key, name) in new[] { ("today", Strings.T("Today")), ("week", Strings.T("7 days")),
                                               ("days30", Strings.T("30 days")), ("month", Strings.T("This month")) })
            {
                var b = loc.Periods[key];
                var tile = new StackPanel();
                tile.Children.Add(Text(Format.Usd(b.Cost), 15, FontWeights.SemiBold));
                tile.Children.Add(Text(name, 11.5, FontWeights.Normal, _theme.Text));
                tile.Children.Add(Muted(Strings.F("{0} · {1} req.", Format.Tokens(b.Tokens), b.Requests), 10.5));
                tiles.Children.Add(new Border
                {
                    Background = _theme.Card, CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 6, 6, 6),
                    Margin = new Thickness(3), Child = tile,
                });
            }
            _content.Children.Add(tiles);
            var p = loc.Periods;
            var rate = Muted(Strings.F("Last hour {0} · last 5 h {1} · yesterday {2}",
                                       Format.Usd(p["last_hour"].Cost), Format.Usd(p["last_5h"].Cost),
                                       Format.Usd(p["yesterday"].Cost)));
            rate.Margin = new Thickness(0, 4, 0, 0);
            _content.Children.Add(rate);

            DailyChart(loc);
            if (loc.Periods["today"].Requests > 0)
                HourlyChart(loc);
            TokenBar(loc.Periods["days30"]);
            Breakdown(Strings.T("BY MODEL · 30 DAYS"), loc.Models.Select(m => (m.Name, m.Bucket, Theme.ModelColor(m.Name))));
            Breakdown(Strings.T("BY PROJECT · 30 DAYS"), loc.Projects.Take(4).Select(m => (m.Name, m.Bucket, Theme.Accent)));
            if (loc.UnpricedModels.Count > 0)
                _content.Children.Add(Muted(Strings.F("No known price: {0}", string.Join(", ", loc.UnpricedModels))));
        }
        if (!string.IsNullOrEmpty(d.PricingUpdated))
            _content.Children.Add(Muted(Strings.F("API price table of {0}", d.PricingUpdated)));

        // Footer
        var footer = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 10, 0, 0) };
        if (loc != null)
        {
            var total = Muted(Strings.F("Total recorded {0} · {1} tokens", Format.Usd(loc.Periods["all"].Cost),
                                        Format.Tokens(loc.Periods["all"].Tokens)));
            total.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(total, Dock.Left);
            footer.Children.Add(total);
        }
        var web = new Button
        {
            Content = Strings.T("Usage on claude.ai"), Padding = new Thickness(10, 4, 10, 4), Cursor = Cursors.Hand,
            Background = _theme.Card, Foreground = _theme.Text, BorderBrush = _theme.Border,
        };
        web.Click += (_, _) => { OpenUrl(UsageUrl); Hide(); };
        DockPanel.SetDock(web, Dock.Right);
        footer.Children.Add(web);
        _content.Children.Add(footer);
    }

    public static void OpenUrl(string url)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception) { }
    }

    void LimitRow(Limit l, string? right = null, string? sub = null, Color? color = null)
    {
        var row = new StackPanel { Margin = new Thickness(0, 2, 0, 8) };
        var top = new DockPanel();
        var name = Text(l.Label, 12.5, FontWeights.SemiBold);
        DockPanel.SetDock(name, Dock.Left);
        top.Children.Add(name);
        var value = right != null
            ? Text(right, 12.5, FontWeights.Normal)
            : Text($"{Math.Round(l.Percent)}%", 12.5, FontWeights.SemiBold, Theme.Brush(_theme.Severity(l.Percent)));
        value.HorizontalAlignment = HorizontalAlignment.Right;
        top.Children.Add(value);
        row.Children.Add(top);

        double? pace = null;
        if (Collector.WindowSeconds.TryGetValue(l.Kind, out var win) && l.ResetsAt is { } r)
            pace = Math.Clamp(1 - (r - DateTimeOffset.Now).TotalSeconds / win, 0, 1);
        row.Children.Add(Bar(l.Percent, pace, color ?? _theme.Severity(l.Percent)));

        var subText = sub ?? Format.Countdown(l.ResetsAt);
        if (pace != null && l.Percent > 0)
        {
            var ahead = l.Percent - pace.Value * 100;
            if (Math.Abs(ahead) >= 5)
                subText += " · " + (ahead > 0 ? Strings.F("{0} pts ahead of pace", (int)Math.Round(ahead))
                                              : Strings.F("{0} pts below pace", (int)Math.Round(-ahead)));
        }
        row.Children.Add(Muted(subText));

        if (l.Models != null)
        {
            var box = new StackPanel { Margin = new Thickness(10, 3, 0, 0) };
            if (l.Models.Count == 0)
                box.Children.Add(Muted(Strings.T("No usage in this window")));
            var scoped = l.Kind == "weekly_model";
            foreach (var m in l.Models)
            {
                var mr = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
                var left = new StackPanel { Orientation = Orientation.Horizontal };
                left.Children.Add(new Ellipse
                {
                    Width = 8, Height = 8, Fill = Theme.Brush(Theme.ModelColor(m.Name)),
                    Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
                });
                left.Children.Add(Text(m.Name, 12));
                DockPanel.SetDock(left, Dock.Left);
                mr.Children.Add(left);
                var info = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                info.Children.Add(Muted(Strings.F("{0} · {1} · {2} req.", Format.Usd(m.Cost), Format.Tokens(m.Tokens), m.Requests)));
                if (!scoped && l.Models.Count > 1)
                {
                    var est = Text($"≈{Math.Round(m.EstPercent)}%", 12, FontWeights.SemiBold);
                    est.MinWidth = 38;
                    est.TextAlignment = TextAlignment.Right;
                    info.Children.Add(est);
                }
                mr.Children.Add(info);
                box.Children.Add(mr);
            }
            row.Children.Add(box);
        }
        _content.Children.Add(row);
    }

    /// <summary>Progress bar with an optional pace marker (how much of the window has elapsed).</summary>
    FrameworkElement Bar(double percent, double? pace, Color fill)
    {
        var grid = new Grid { Height = 8, Margin = new Thickness(0, 4, 0, 3) };
        grid.Children.Add(new Border { Background = _theme.Track, CornerRadius = new CornerRadius(4) });
        var frac = Math.Clamp(percent / 100, 0, 1);
        var cols = new Grid();
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(frac, GridUnitType.Star) });
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - frac, GridUnitType.Star) });
        cols.Children.Add(new Border { Background = Theme.Brush(fill), CornerRadius = new CornerRadius(4) });
        grid.Children.Add(cols);
        if (pace != null)
        {
            var mark = new Grid();
            mark.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(pace.Value, GridUnitType.Star) });
            mark.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            mark.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - pace.Value, GridUnitType.Star) });
            var tick = new Rectangle { Width = 2, Fill = _theme.Text, Opacity = 0.75, Margin = new Thickness(0, -2, 0, -2),
                                       ToolTip = Strings.T("Even pace: share of the window already elapsed") };
            Grid.SetColumn(tick, 1);
            mark.Children.Add(tick);
            grid.Children.Add(mark);
        }
        return grid;
    }

    void DailyChart(LocalUsage loc)
    {
        if (loc.Daily.Count == 0)
            return;
        var max = loc.Daily.MaxBy(x => x.Bucket.Cost);
        var caption = Muted("");
        var idle = max.Bucket.Cost > 0
            ? Strings.F("Daily cost, 30 days · max. {0} ({1})", Format.Usd(max.Bucket.Cost), Format.Day(max.Date))
            : Strings.T("Daily cost, 30 days");
        caption.Text = idle;
        caption.Margin = new Thickness(0, 12, 0, 4);
        _content.Children.Add(caption);
        _content.Children.Add(Bars(loc.Daily.Select(x => x.Bucket).ToList(), 54, Theme.Accent, caption, idle,
            i => Strings.F("{0} · {1} · {2} tokens · {3} requests", Format.Day(loc.Daily[i].Date, "dddd d MMM"),
                           Format.Usd(loc.Daily[i].Bucket.Cost), Format.Tokens(loc.Daily[i].Bucket.Tokens),
                           loc.Daily[i].Bucket.Requests)));
        var axis = new DockPanel { LastChildFill = false };
        var first = Muted(Format.Day(loc.Daily[0].Date, "d MMM"), 10.5);
        DockPanel.SetDock(first, Dock.Left);
        axis.Children.Add(first);
        var last = Muted(Strings.T("today"), 10.5);
        DockPanel.SetDock(last, Dock.Right);
        axis.Children.Add(last);
        _content.Children.Add(axis);
    }

    void HourlyChart(LocalUsage loc)
    {
        var idle = Strings.F("Today by hour · {0}", Format.Usd(loc.Periods["today"].Cost));
        var caption = Muted(idle);
        caption.Margin = new Thickness(0, 10, 0, 4);
        _content.Children.Add(caption);
        var hours = loc.HourlyToday.ToList();
        var now = DateTime.Now.Hour;
        _content.Children.Add(Bars(hours, 34, Theme.InputColor, caption, idle,
            i => $"{i:00}:00 · {Format.Usd(hours[i].Cost)} · {Format.Tokens(hours[i].Tokens)} · {hours[i].Requests} req.",
            futureFrom: now + 1));
    }

    /// <summary>Simple bar chart; hovering a bar writes its details into the caption.</summary>
    UIElement Bars(List<Bucket> data, double height, Color color, TextBlock caption, string idle,
                   Func<int, string> describe, int futureFrom = int.MaxValue)
    {
        var grid = new Grid { Height = height, Background = Brushes.Transparent };
        var max = Math.Max(data.Max(b => b.Cost), 1e-9);
        for (var i = 0; i < data.Count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var idx = i;
            var cell = new Grid { Background = Brushes.Transparent, Margin = new Thickness(1, 0, 1, 0) };
            var h = data[i].Cost > 0 ? Math.Max(2, height * data[i].Cost / max) : 1;
            cell.Children.Add(new Border
            {
                Height = h, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(2, 2, 0, 0),
                Background = data[i].Cost > 0 ? Theme.Brush(color) : _theme.Track,
                Opacity = i >= futureFrom ? 0.3 : 1,
            });
            cell.MouseEnter += (_, _) => caption.Text = describe(idx);
            cell.MouseLeave += (_, _) => caption.Text = idle;
            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }
        return grid;
    }

    void TokenBar(Bucket t30)
    {
        if (t30.Tokens == 0)
            return;
        Section(Strings.F("TOKENS · 30 DAYS · {0}", Format.Tokens(t30.Tokens)));
        var parts = new (string Label, long Value, Color Color)[]
        {
            (Strings.T("Input"), t30.Input, Theme.InputColor), (Strings.T("Cache write"), t30.CacheWrite, Theme.CacheWriteColor),
            (Strings.T("Cache read"), t30.CacheRead, Theme.CacheReadColor), (Strings.T("Output"), t30.Output, Theme.Accent),
        };
        var bar = new Grid { Height = 8, Margin = new Thickness(0, 0, 0, 5) };
        var col = 0;
        foreach (var p in parts)
        {
            if (p.Value <= 0)
                continue;
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(p.Value, GridUnitType.Star) });
            var seg = new Border { Background = Theme.Brush(p.Color), ToolTip = $"{p.Label} {Format.Tokens(p.Value)}" };
            Grid.SetColumn(seg, col++);
            bar.Children.Add(seg);
        }
        _content.Children.Add(new Border { CornerRadius = new CornerRadius(4), ClipToBounds = true, Child = bar });
        var legend = new WrapPanel();
        foreach (var p in parts)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 0) };
            item.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = Theme.Brush(p.Color), Margin = new Thickness(0, 0, 5, 0),
                                            VerticalAlignment = VerticalAlignment.Center });
            item.Children.Add(Muted($"{p.Label} {Format.Tokens(p.Value)}"));
            legend.Children.Add(item);
        }
        _content.Children.Add(legend);
    }

    void Breakdown(string title, IEnumerable<(string Name, Bucket Bucket, Color Color)> rows)
    {
        var list = rows.ToList();
        if (list.Count == 0)
            return;
        Section(title);
        var max = Math.Max(list.Max(r => r.Bucket.Cost), 1e-9);
        foreach (var (name, b, color) in list)
        {
            var g = new Grid { Margin = new Thickness(0, 1, 0, 1) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            var n = Text(name, 12);
            n.TextTrimming = TextTrimming.CharacterEllipsis;
            n.ToolTip = name;
            g.Children.Add(n);
            var track = new Grid { Height = 6, Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(b.Cost / max, GridUnitType.Star) });
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - b.Cost / max, GridUnitType.Star) });
            track.Children.Add(new Border { Background = Theme.Brush(color), CornerRadius = new CornerRadius(3) });
            Grid.SetColumn(track, 1);
            g.Children.Add(track);
            var cost = Text(Format.Usd(b.Cost), 12, FontWeights.SemiBold);
            cost.TextAlignment = TextAlignment.Right;
            Grid.SetColumn(cost, 2);
            g.Children.Add(cost);
            var tok = Muted(Format.Tokens(b.Tokens));
            tok.TextAlignment = TextAlignment.Right;
            Grid.SetColumn(tok, 3);
            g.Children.Add(tok);
            _content.Children.Add(g);
        }
    }

    void Section(string title)
    {
        var t = Text(title, 11, FontWeights.SemiBold, _theme.Muted);
        t.Margin = new Thickness(0, 12, 0, 6);
        _content.Children.Add(t);
    }

    TextBlock Text(string s, double size = 12.5, FontWeight? weight = null, Brush? brush = null) => new()
    {
        Text = s, FontSize = size, FontWeight = weight ?? FontWeights.Normal, Foreground = brush ?? _theme.Text,
    };

    TextBlock Muted(string s, double size = 11.5) => Text(s, size, FontWeights.Normal, _theme.Muted);

    // ── Win32 ───────────────────────────────────────────────────────────────────────────────────────────

    const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    const int DWMWCP_ROUND = 2;
    const uint SWP_NOSIZE = 0x0001, SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010;

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
