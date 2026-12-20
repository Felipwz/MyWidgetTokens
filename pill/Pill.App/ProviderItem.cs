using System.Windows;
using System.Windows.Media;
using Pill.Core;

namespace Pill.App;

/// <summary>ProviderView translated into what the XAML binds to.</summary>
public sealed class ProviderItem
{
    static readonly Brush Green = Frozen(0x4A, 0xDE, 0x80);
    static readonly Brush Yellow = Frozen(0xFA, 0xCC, 0x15);
    static readonly Brush Red = Frozen(0xF8, 0x71, 0x71);
    static readonly Brush Gray = Frozen(0x8A, 0x8A, 0x8A);

    public ProviderItem(ProviderView view)
    {
        Kind = view.Key;
        Symbol = view.Symbol ?? "";
        SymbolVisibility = view.Symbol is null ? Visibility.Collapsed : Visibility.Visible;
        NumbersVisibility = view.Symbol is null ? Visibility.Visible : Visibility.Collapsed;
        FiveHourText = view.FiveHour.Text;
        FiveHourBrush = ToBrush(view.FiveHour.Band);
        WeeklyText = view.Weekly.Text;
        WeeklyBrush = ToBrush(view.Weekly.Band);
        ClockVisibility = view.ShowClock ? Visibility.Visible : Visibility.Collapsed;
    }

    public string Kind { get; }
    public string Symbol { get; }
    public Brush SymbolBrush => Gray;
    public Visibility SymbolVisibility { get; }
    public Visibility NumbersVisibility { get; }
    public string FiveHourText { get; }
    public Brush FiveHourBrush { get; }
    public string WeeklyText { get; }
    public Brush WeeklyBrush { get; }
    public Visibility ClockVisibility { get; }

    static Brush ToBrush(Band? band) => band switch
    {
        Band.Green => Green,
        Band.Yellow => Yellow,
        Band.Red => Red,
        _ => Gray,
    };

    static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
