using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Pill.Core;

namespace Pill.App;

public partial class MainWindow : Window
{
    readonly AppPaths _paths;
    readonly PillSettings _settings;
    readonly Func<string?> _collectorFailure;
    readonly DispatcherTimer _readTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    readonly DispatcherTimer _topmostTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    StatusSnapshot? _last;
    string? _tooltip;

    public MainWindow(AppPaths paths, PillSettings settings, Func<string?> collectorFailure)
    {
        _paths = paths;
        _settings = settings;
        _collectorFailure = collectorFailure;
        InitializeComponent();
        ApplyOpacity();
        _readTimer.Tick += (_, _) => Refresh();
        _topmostTimer.Tick += (_, _) => NativeMethods.KeepOnTop(this);
        SourceInitialized += (_, _) => NativeMethods.HideFromAltTab(this);
        SizeChanged += (_, _) => Reposition();
        MouseLeftButtonDown += OnDrag;
        Closing += (_, e) =>
        {
            // Alt+F4 must not close the pill while the tray/collector keep running.
            if (Application.Current is App app && !app.Exiting) e.Cancel = true;
        };
        Loaded += (_, _) =>
        {
            Refresh();
            _readTimer.Start();
            _topmostTimer.Start();
        };
    }

    /// <summary>Reads status.json and redraws. On a failed read, keeps the last good data and marks it stale.</summary>
    public void Refresh()
    {
        var snap = StatusReader.ReadFile(_paths.StatusFile);
        bool fresh = snap is not null;
        if (fresh) _last = snap;
        var now = DateTimeOffset.UtcNow;
        var views = PillPresenter.Build(_last, fresh, now, _settings.Thresholds, _collectorFailure());
        Providers.ItemsSource = views.Select(v => new ProviderItem(v)).ToList();
        var text = TooltipText.Build(_last, views, fresh, now, TimeZoneInfo.Local);
        if (text != _tooltip)
        {
            PillBorder.ToolTip = text;
            _tooltip = text;
        }
    }

    /// <summary>Opacity applies to the background only; text stays fully opaque (as in the mockup).</summary>
    public void ApplyOpacity()
    {
        var alpha = (byte)Math.Round(Math.Clamp(_settings.Opacity, 0, 1) * 255);
        PillBorder.Background = new SolidColorBrush(Color.FromArgb(alpha, 32, 32, 32));
    }

    void Reposition()
    {
        var work = SystemParameters.WorkArea;
        var (left, top) = Anchor.Place(_settings.Right, _settings.Top, ActualWidth, ActualHeight,
            new Area(work.Left, work.Top, work.Width, work.Height),
            new Area(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                     SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight));
        Left = left;
        Top = top;
    }

    void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (_settings.Locked) return;
        try { DragMove(); } // blocks until the mouse button is released
        catch (InvalidOperationException) { return; } // button already up: no move, no save
        _settings.Right = Left + ActualWidth;
        _settings.Top = Top;
        Reposition(); // pulls it back if it was dropped outside every monitor
        _settings.Right = Left + ActualWidth;
        _settings.Top = Top;
        SettingsStore.TrySave(_paths.SettingsFile, _settings);
    }
}
