// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace ClaudeUsageTray.UI;

/// <summary>
/// Draws the tray icon at the size Windows uses for the notification area at the current DPI: the session
/// percentage on a rounded square coloured by severity, or a small gauge when the number is turned off.
/// </summary>
public static class IconRenderer
{
    [DllImport("user32.dll")] static extern uint GetDpiForSystem();
    [DllImport("user32.dll", SetLastError = true)] static extern bool DestroyIcon(IntPtr hIcon);

    static readonly Color OkC = ColorTranslator.FromHtml("#57e389");
    static readonly Color WarnC = ColorTranslator.FromHtml("#f6d32d");
    static readonly Color CritC = ColorTranslator.FromHtml("#ff7b63");
    static readonly Color AccentC = ColorTranslator.FromHtml("#D97757");
    static readonly Color GreyC = ColorTranslator.FromHtml("#9a9996");
    static readonly Color InkC = ColorTranslator.FromHtml("#1e1e1e");

    public static int TraySize()
    {
        uint dpi = 96;
        try { dpi = GetDpiForSystem(); }
        catch (Exception) { }
        return Math.Max(16, (int)Math.Round(16 * dpi / 96.0));
    }

    static Color Severity(double pct) => pct >= 90 ? CritC : pct >= 70 ? WarnC : OkC;

    /// <param name="percent">Session percentage, or null while there is no data.</param>
    /// <param name="stale">Data is old or the last query failed (drawn in grey).</param>
    public static Icon Render(double? percent, bool stale, bool showNumber, bool dark)
    {
        var size = TraySize();
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);
            var fill = percent == null ? AccentC : stale ? GreyC : Severity(percent.Value);
            if (showNumber)
                DrawNumber(g, size, percent, fill);
            else
                DrawGauge(g, size, percent ?? 0, fill, dark);
        }
        var h = bmp.GetHicon();
        try
        {
            using var tmp = Icon.FromHandle(h);
            return (Icon)tmp.Clone();          // own copy, so the GDI handle can be released now
        }
        finally
        {
            DestroyIcon(h);
        }
    }

    static void DrawNumber(Graphics g, int size, double? percent, Color fill)
    {
        var r = size / 4f;
        using (var path = Rounded(new RectangleF(0, 0, size, size), r))
        using (var b = new SolidBrush(fill))
            g.FillPath(b, path);
        var text = percent == null ? "…" : Math.Min(999, (int)Math.Round(percent.Value)).ToString();
        // Two digits fill the square; three need a smaller font.
        var em = size * (text.Length >= 3 ? 0.46f : 0.66f);
        using var font = new Font("Segoe UI", em, FontStyle.Bold, GraphicsUnit.Pixel);
        using var ink = new SolidBrush(InkC);
        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(text, font, ink, new RectangleF(-1, 0, size + 2, size + 1), fmt);
    }

    static void DrawGauge(Graphics g, int size, double percent, Color fill, bool dark)
    {
        var w = Math.Max(2f, size / 6f);
        var rect = new RectangleF(w / 2 + 0.5f, w / 2 + 0.5f, size - w - 1, size - w - 1);
        using (var track = new Pen(dark ? Color.FromArgb(110, 255, 255, 255) : Color.FromArgb(110, 0, 0, 0), w))
            g.DrawEllipse(track, rect);
        using var arc = new Pen(fill, w) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        var sweep = (float)(Math.Clamp(percent, 0, 100) * 3.6);
        if (sweep > 0)
            g.DrawArc(arc, rect, -90, sweep);
    }

    static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
