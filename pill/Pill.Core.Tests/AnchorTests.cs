using Xunit;

namespace Pill.Core.Tests;

public class AnchorTests
{
    static readonly Area Work = new(0, 0, 1920, 1032);
    static readonly Area Screen = new(0, 0, 1920, 1080);

    [Fact]
    public void Keeps_right_edge_when_width_changes()
    {
        Assert.Equal((1300d, 500d), Anchor.Place(1500, 500, 200, 30, Work, Screen));
        Assert.Equal((1240d, 500d), Anchor.Place(1500, 500, 260, 30, Work, Screen));
    }

    [Fact]
    public void Default_is_bottom_right_of_work_area()
    {
        Assert.Equal((1704d, 986d), Anchor.Place(null, null, 200, 30, Work, Screen));
    }

    [Fact]
    public void Clamps_inside_bounds()
    {
        Assert.Equal((1720d, 0d), Anchor.Place(5000, -40, 200, 30, Work, Screen));
        Assert.Equal((0d, 1050d), Anchor.Place(50, 3000, 200, 30, Work, Screen));
    }

    [Fact]
    public void Wider_than_bounds_sticks_to_left()
    {
        Assert.Equal((0d, 0d), Anchor.Place(100, 0, 3000, 30, Work, Screen));
    }

    [Fact]
    public void Allows_monitor_on_the_left()
    {
        var both = new Area(-1920, 0, 3840, 1080);

        Assert.Equal((-300d, 100d), Anchor.Place(-100, 100, 200, 30, Work, both));
    }
}
