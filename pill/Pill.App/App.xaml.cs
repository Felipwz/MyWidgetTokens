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

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // One pill = one collector. A second launch exits silently.
        _single = new Mutex(true, @"Local\MyWidgetTokens.Pill", out _ownsMutex);
        if (!_ownsMutex)
        {
            Shutdown();
            return;
        }

        var paths = AppPaths.Default();
        var settings = SettingsStore.Load(paths.SettingsFile);
        var window = new MainWindow(paths, settings);
        _collector = new CollectorHost(settings, Dispatcher);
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
            exit: () => Shutdown());

        window.Show();
        _collector.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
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
