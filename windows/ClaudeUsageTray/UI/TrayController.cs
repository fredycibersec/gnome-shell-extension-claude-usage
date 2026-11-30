// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Threading;
using ClaudeUsageTray.Core;

namespace ClaudeUsageTray.UI;

/// <summary>
/// The notification-area icon: refreshes the data in the background, redraws the icon and tooltip, opens the
/// flyout on left click and the settings menu on right click.
/// </summary>
public sealed class TrayController : IDisposable
{
    const double ApiMaxAgeSeconds = 150;         // reuse the last API answer if it is newer than this
    const double OpenRefreshAgeSeconds = 60;     // opening the flyout refreshes data older than this

    readonly NotifyIcon _icon;
    readonly FlyoutWindow _flyout = new();
    readonly DispatcherTimer _timer = new();
    readonly HttpClient _http;
    readonly Settings _settings = Settings.Load();
    Snapshot? _snap;
    bool _loading;
    Icon? _currentIcon;

    public TrayController()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"claude-usage-tray/{Program.Version}");

        _icon = new NotifyIcon { Text = "Claude", Visible = true, ContextMenuStrip = BuildMenu() };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ToggleFlyout();
        };
        _flyout.RefreshRequested += () => _ = RefreshAsync(force: true);
        Redraw();

        _timer.Interval = TimeSpan.FromMinutes(_settings.RefreshMinutes);
        _timer.Tick += (_, _) => _ = RefreshAsync();
        _timer.Start();
        _ = RefreshAsync();
    }

    void ToggleFlyout()
    {
        // A click on the icon first takes the focus away from the flyout, which hides it; that click must not
        // reopen it straight away.
        if (_flyout.IsVisible || (DateTime.UtcNow - _flyout.LastAutoHide).TotalMilliseconds < 400)
        {
            _flyout.Hide();
            return;
        }
        _flyout.Update(_snap, _loading);
        _flyout.ShowFlyout();
        if (_snap == null || UsageApi.Now - _snap.GeneratedAt > OpenRefreshAgeSeconds)
            _ = RefreshAsync();
    }

    async Task RefreshAsync(bool force = false)
    {
        if (_loading)
            return;
        _loading = true;
        _flyout.Update(_snap, true);
        try
        {
            var remotePrices = _settings.UpdatePrices;
            var maxAge = force ? 0 : ApiMaxAgeSeconds;
            _snap = await Task.Run(() => Collector.Collect(_http, useApi: true, maxAge, remotePrices));
        }
        catch (Exception e)
        {
            _snap = new Snapshot { GeneratedAt = UsageApi.Now, Stale = true, Error = e.Message };
        }
        finally
        {
            _loading = false;
        }
        Redraw();
        _flyout.Update(_snap, false);
    }

    void Redraw()
    {
        var session = _snap?.Session;
        var stale = _snap == null || _snap.Stale;
        var icon = IconRenderer.Render(session?.Percent, stale && _snap != null, _settings.ShowPercent,
                                       Theme.Current().Dark);
        _icon.Icon = icon;
        _currentIcon?.Dispose();
        _currentIcon = icon;
        _icon.Text = Tooltip();
    }

    /// <summary>The notification-area tooltip is limited to 127 characters.</summary>
    string Tooltip()
    {
        if (_snap == null)
            return "Claude · " + Strings.T("Loading…");
        var parts = new List<string>();
        if (_snap.Session is { } s)
            parts.Add($"{Strings.T("Session")} {Math.Round(s.Percent)}% ({Format.ShortCountdown(s.ResetsAt)})");
        if (_snap.Weekly is { } w)
            parts.Add($"{Strings.T("Weekly")} {Math.Round(w.Percent)}%");
        var line1 = "Claude" + (parts.Count > 0 ? " · " + string.Join(" · ", parts) : "");
        var lines = new List<string> { line1 };
        if (_snap.Local != null)
            lines.Add($"{Strings.T("Today")} {Format.Usd(_snap.Local.Periods["today"].Cost)} · " +
                      $"{Strings.T("30 days")} {Format.Usd(_snap.Local.Periods["days30"].Cost)}");
        if (_snap.Stale && !string.IsNullOrEmpty(_snap.Error))
            lines.Add("⚠ " + _snap.Error);
        var text = string.Join("\n", lines);
        return text.Length <= 127 ? text : text[..126] + "…";
    }

    ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(Strings.T("Refresh now"), null, (_, _) => _ = RefreshAsync(force: true));
        menu.Items.Add(Strings.T("Usage on claude.ai"), null, (_, _) => FlyoutWindow.OpenUrl(FlyoutWindow.UsageUrl));
        menu.Items.Add(new ToolStripSeparator());

        var showPct = new ToolStripMenuItem(Strings.T("Show percentage in the icon")) { Checked = _settings.ShowPercent };
        showPct.Click += (_, _) =>
        {
            _settings.ShowPercent = showPct.Checked = !_settings.ShowPercent;
            _settings.Save();
            Redraw();
        };
        menu.Items.Add(showPct);

        var interval = new ToolStripMenuItem(Strings.T("Refresh every"));
        foreach (var min in new[] { 1, 3, 5, 10, 15 })
        {
            var item = new ToolStripMenuItem(Strings.F("{0} min", min)) { Checked = _settings.RefreshMinutes == min, Tag = min };
            item.Click += (_, _) =>
            {
                _settings.RefreshMinutes = min;
                _settings.Save();
                _timer.Interval = TimeSpan.FromMinutes(min);
                foreach (ToolStripMenuItem i in interval.DropDownItems)
                    i.Checked = (int)i.Tag! == min;
            };
            interval.DropDownItems.Add(item);
        }
        menu.Items.Add(interval);

        var prices = new ToolStripMenuItem(Strings.T("Download price updates")) { Checked = _settings.UpdatePrices };
        prices.Click += (_, _) =>
        {
            _settings.UpdatePrices = prices.Checked = !_settings.UpdatePrices;
            _settings.Save();
        };
        menu.Items.Add(prices);

        var startup = new ToolStripMenuItem(Strings.T("Start with Windows"));
        menu.Opening += (_, _) => startup.Checked = Settings.StartWithWindows;
        startup.Click += (_, _) =>
        {
            try { Settings.StartWithWindows = !Settings.StartWithWindows; }
            catch (Exception e) { MessageBox.Show(e.Message, "Claude Usage", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        };
        menu.Items.Add(startup);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Strings.F("About (v{0})", Program.Version), null,
                       (_, _) => FlyoutWindow.OpenUrl(Program.ProjectUrl));
        menu.Items.Add(Strings.T("Exit"), null, (_, _) => System.Windows.Application.Current.Shutdown());
        return menu;
    }

    public void Dispose()
    {
        _timer.Stop();
        _icon.Visible = false;
        _icon.Dispose();
        _currentIcon?.Dispose();
        _flyout.Close();
        _http.Dispose();
    }
}
