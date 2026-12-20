using System.Windows;
using Pill.Core;

namespace Pill.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var paths = AppPaths.Default();
        var settings = SettingsStore.Load(paths.SettingsFile);
        new MainWindow(paths, settings).Show();
    }
}
