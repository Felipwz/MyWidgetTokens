using System;
using System.IO;
using System.Threading;
using System.Windows;
using Pill.Core;

namespace Pill.App;

public partial class App : Application
{
    Mutex? _single;
    bool _ownsMutex;
    CollectorHost? _collector;
    TrayIcon? _tray;

    /// <summary>True once a real shutdown started; MainWindow cancels Closing (Alt+F4) until then.</summary>
    public bool Exiting { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Unexpected UI-thread exception: shut down cleanly (tray icon removed, collector gets EOF, mutex released).
        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            Exiting = true;
            Shutdown();
        };

        // First run or update: copy ourselves to %LOCALAPPDATA%\MyWidgetTokens\app, relaunch from there and exit.
        if (Installer.Run(AppPaths.Default()))
        {
            Shutdown();
            return;
        }

        // One pill = one collector. A second launch exits silently.
        _single = new Mutex(true, @"Local\MyWidgetTokens.Pill", out _ownsMutex);
        if (!_ownsMutex)
        {
            Shutdown();
            return;
        }

        var paths = AppPaths.Default();
        try
        {
            // Always overwrite: collector and pill stay the same version.
            CollectorFiles.Extract(typeof(App).Assembly, paths.CollectorDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The collector will then fail to start and the pill shows "coletor não iniciou".
        }
        var settings = SettingsStore.Load(paths.SettingsFile);
        var window = new MainWindow(paths, settings, () => _collector?.Failure);
        _collector = new CollectorHost(paths, Dispatcher);
        _tray = new TrayIcon(settings,
            refresh: () => paths.RequestRefresh(),
            setOpacity: value =>
            {
                settings.Opacity = value;
                window.ApplyOpacity();
                SettingsStore.TrySave(paths.SettingsFile, settings);
            },
            setLocked: value =>
            {
                settings.Locked = value;
                SettingsStore.TrySave(paths.SettingsFile, settings);
            },
            exit: () =>
            {
                Exiting = true;
                Shutdown();
            });

        window.Show();
        _collector.Start();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        Exiting = true;   // let Windows logoff/shutdown close the pill window
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Exiting = true;
        try
        {
            _tray?.Dispose();   // first: the icon disappears now, not after the collector wait
            _collector?.Dispose();
        }
        finally
        {
            try
            {
                if (_ownsMutex) _single?.ReleaseMutex();
                _single?.Dispose();
            }
            finally
            {
                base.OnExit(e);
            }
        }
    }
}
