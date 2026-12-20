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
        _collector?.Dispose();
        _tray?.Dispose();
        if (_ownsMutex) _single?.ReleaseMutex();
        _single?.Dispose();
        base.OnExit(e);
    }
}
