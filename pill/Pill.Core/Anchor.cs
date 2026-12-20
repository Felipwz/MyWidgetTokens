namespace Pill.Core;

public readonly record struct Area(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double Bottom => Top + Height;
}

/// <summary>The pill is anchored by its right edge: when it gets wider it grows to the left.</summary>
public static class Anchor
{
    public const double DefaultMargin = 16;

    public static (double Left, double Top) Place(double? savedRight, double? savedTop,
        double width, double height, Area workArea, Area bounds)
    {
        double right = savedRight ?? workArea.Right - DefaultMargin;
        double top = savedTop ?? workArea.Bottom - height - DefaultMargin;
        return (Clamp(right - width, bounds.Left, bounds.Right - width),
                Clamp(top, bounds.Top, bounds.Bottom - height));
    }

    static double Clamp(double value, double min, double max) =>
        max < min ? min : Math.Min(Math.Max(value, min), max);
}
