namespace Pill.Core;

public enum Band { Green, Yellow, Red }

/// <summary>Green below YellowFrom; yellow from YellowFrom up to RedAbove; red above RedAbove.</summary>
public sealed record Thresholds(int YellowFrom = 50, int RedAbove = 80)
{
    public static readonly Thresholds Default = new();
}

public static class ColorBands
{
    public static Band For(int percent, Thresholds t) =>
        percent > t.RedAbove ? Band.Red : percent >= t.YellowFrom ? Band.Yellow : Band.Green;
}
