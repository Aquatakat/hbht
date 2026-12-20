namespace HBHT.Editor.Tests;

public class GridShapeTests
{
    // Three to a row in four rows, the last with one, and two and a half rows in sight.
    private static readonly GridShape Shape = new(10, 320, 250, 100, 100);

    [Fact]
    public void AsManyGoInARowAsFit()
    {
        Assert.Equal((3, 4, 400f, 150f), (Shape.Columns, Shape.Rows, Shape.Total, Shape.MostScroll));
        Assert.Equal(1, (Shape with { Width = 40 }).Columns);
        Assert.Equal((0, 0f), ((Shape with { Count = 0 }).Rows, (Shape with { Count = 0 }).MostScroll));
        // What's over is shared out.
        Assert.Equal((320f / 3, 100f, 320f / 3), Shape.At(4));
    }

    [Fact]
    public void APointIsOverOneOrNone()
    {
        Assert.Equal(0, Shape.Over(0, 0));
        Assert.Equal(5, Shape.Over(319.9f, 199));
        Assert.Equal(9, Shape.Over(10, 399));
        Assert.Equal(-1, Shape.Over(150, 350));
        Assert.Equal(-1, Shape.Over(320, 10));
        Assert.Equal(-1, Shape.Over(10, 400));
    }

    [Fact]
    public void WhatsInSightIsWholeRows()
    {
        Assert.Equal((0, 9), Shape.InSight(0));
        Assert.Equal((3, 7), Shape.InSight(150));
        Assert.Equal((0, 9), Shape.InSight(50));
        Assert.Equal((0, 0), (Shape with { Count = 0 }).InSight(0));
    }

    [Theory]
    [InlineData(-1, GridStep.Right, 0)]
    [InlineData(2, GridStep.Right, 3)]
    [InlineData(3, GridStep.Left, 2)]
    [InlineData(0, GridStep.Left, 0)]
    [InlineData(1, GridStep.Down, 4)]
    [InlineData(1, GridStep.Up, 1)]
    // The last row has none under it, so it's the last.
    [InlineData(8, GridStep.Down, 9)]
    [InlineData(9, GridStep.Down, 9)]
    [InlineData(9, GridStep.Up, 6)]
    [InlineData(1, GridStep.PageDown, 7)]
    [InlineData(7, GridStep.PageUp, 1)]
    [InlineData(5, GridStep.First, 0)]
    [InlineData(5, GridStep.Last, 9)]
    public void TheKeysGoOverIt(int from, GridStep step, int to) => Assert.Equal(to, Shape.Go(from, step));

    [Fact]
    public void ScrollingToOneIsNoFurtherThanItTakes()
    {
        Assert.Equal(20, Shape.Showing(3, 20));
        Assert.Equal(100, Shape.Showing(3, 150));
        Assert.Equal(50, Shape.Showing(6, 0));
        Assert.Equal(-1, (Shape with { Count = 0 }).Go(-1, GridStep.Down));
        // One a way off is brought to the middle.
        Assert.Equal(1925, (Shape with { Count = 100 }).Showing(60, 0));
    }
}
