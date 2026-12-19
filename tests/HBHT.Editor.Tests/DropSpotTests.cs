using Godot;

namespace HBHT.Editor.Tests;

/// <summary>Where a dragged tab would land in a group of 400 by 320, its row of three tabs 30 tall.</summary>
public sealed class DropSpotTests
{
    private static readonly (int, Rect2)[] Tabs = [(2, new Rect2(0, 0, 100, 30)), (3, new Rect2(100, 0, 50, 30)), (4, new Rect2(150, 0, 100, 30))];

    private static DropSpot At(float x, float y) => DropSpot.Of(new Vector2(x, y), new Vector2(400, 320), 30, Tabs);

    [Theory]
    // Before the tab whose near half it's over, the first two being scrolled out of sight, and past the last, after it.
    [InlineData(10, 2)]
    [InlineData(60, 3)]
    [InlineData(120, 3)]
    [InlineData(130, 4)]
    [InlineData(240, 5)]
    [InlineData(390, 5)]
    public void AmongTheTabs(float x, int place)
    {
        var spot = At(x, 12);
        Assert.Equal(((int?)place, (Side?)null), (spot.At, spot.Side));
        Assert.Equal(30, spot.Shade.Size.Y);
    }

    [Theory]
    [InlineData(20, 170, Side.Left, 0, 30, 200, 290)]
    [InlineData(380, 170, Side.Right, 200, 30, 200, 290)]
    [InlineData(200, 50, Side.Top, 0, 30, 400, 145)]
    [InlineData(200, 310, Side.Bottom, 0, 175, 400, 145)]
    // In a corner, the edge that's nearer for the room there is.
    [InlineData(20, 100, Side.Left, 0, 30, 200, 290)]
    [InlineData(80, 40, Side.Top, 0, 30, 400, 145)]
    public void OnASide(float x, float y, Side side, float left, float top, float width, float height)
    {
        var spot = At(x, y);
        Assert.Equal(((int?)null, (Side?)side), (spot.At, spot.Side));
        Assert.Equal(new Rect2(left, top, width, height), spot.Shade);
    }

    [Fact]
    public void InTheMiddleItGoesInTheGroup()
    {
        var spot = At(200, 170);
        Assert.Equal(((int?)null, (Side?)null), (spot.At, spot.Side));
        Assert.Equal(new Rect2(0, 30, 400, 290), spot.Shade);
        // A group with no tabs has no row of them.
        Assert.Equal(new Rect2(0, 0, 400, 320), DropSpot.Of(new Vector2(200, 170), new Vector2(400, 320), 0, []).Shade);
    }
}
