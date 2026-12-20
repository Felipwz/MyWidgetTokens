using Xunit;

namespace Pill.Core.Tests;

public class ColorBandsTests
{
    [Theory]
    [InlineData(0, Band.Green)]
    [InlineData(49, Band.Green)]
    [InlineData(50, Band.Yellow)]
    [InlineData(80, Band.Yellow)]
    [InlineData(81, Band.Red)]
    [InlineData(100, Band.Red)]
    public void Default_bands(int percent, Band expected)
    {
        Assert.Equal(expected, ColorBands.For(percent, Thresholds.Default));
    }

    [Theory]
    [InlineData(59, Band.Green)]
    [InlineData(60, Band.Yellow)]
    [InlineData(90, Band.Yellow)]
    [InlineData(91, Band.Red)]
    public void Custom_bands(int percent, Band expected)
    {
        Assert.Equal(expected, ColorBands.For(percent, new Thresholds(60, 90)));
    }
}
