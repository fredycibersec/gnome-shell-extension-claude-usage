// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Reflection;
using System.Threading;
using System.Windows;
using ClaudeUsageTray.UI;

namespace ClaudeUsageTray;

public static class Program
{
    public const string ProjectUrl = "https://github.com/fredycibersec/gnome-shell-extension-claude-usage";

    public static string Version =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            .Split('+')[0] ?? "0.0.0";

    [STAThread]
    public static int Main(string[] args)
    {
        // One instance per user session: a second launch just exits.
        using var mutex = new Mutex(initiallyOwned: true, @"Local\ClaudeUsageTray-6f0c2b1e", out var first);
        if (!first)
            return 0;

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        TrayController? tray = null;
        app.Startup += (_, _) => tray = new TrayController();
        app.Exit += (_, _) => tray?.Dispose();
        app.DispatcherUnhandledException += (_, e) =>
        {
            // Keep the tray icon alive: report the error and carry on.
            MessageBox.Show(e.Exception.Message, "Claude Usage", MessageBoxButton.OK, MessageBoxImage.Warning);
            e.Handled = true;
        };
        return app.Run();
    }
}
