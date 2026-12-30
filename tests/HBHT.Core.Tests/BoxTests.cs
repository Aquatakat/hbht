using HBHT.Plugins.Records;
using HBHT.Core.Ui;
using HBHT.Plugins;

namespace HBHT.Core.Tests;

/// <summary>What the boxes drawn without a picture and those cut from one are drawn by (docs/systems/ui.md#boxes).</summary>
public class BoxTests
{
    private static readonly RecordId Frame = RecordId.Parse("mymod:image/frame");

    private static List<SlicePiece> Lay(NineSlice slices, float width, float height, int image = 24)
    {
        var pieces = new List<SlicePiece> { default };
        slices.Lay(image, image, 10, 20, 10 + width, 20 + height, pieces);
        return pieces;
    }

    private static float Area(IEnumerable<SlicePiece> pieces) => pieces.Sum(p => p.Width * p.Height);

    [Fact]
    public void ThePopupsRampIsItsEdgesAlphas()
    {
        // The left edge's texels (0x01C0), over the middle's 136.
        Assert.Equal([0, 17, 34, 51, 51, 68, 85, 102, 102, 119, 119, 119, 119, 119, 136, 136], BoxStyle.Popup.Ramp!.Select(r => r * BoxStyle.Popup.Fill.A));
        Assert.Equal(BoxStyle.MostSteps, BoxStyle.Popup.Ramp!.Count);
        Assert.Equal(new FeatheredPanel(new ScreenRect(1, 2, 3, 4), 16, 16, 16, 16), FeatheredPanel.Around(new ScreenRect(1, 2, 3, 4)));
    }

    [Fact]
    public void ANineSliceKeepsItsCornersAndStretchesTheRest()
    {
        var pieces = Lay(new NineSlice(Frame, new BoxSides(4, 5, 6, 7)), 100, 60);
        Assert.Equal(9, pieces.Count);
        Assert.Equal(new SlicePiece(0, 0, 4, 5, 10, 20, 4, 5), pieces[0]);
        Assert.Equal(new SlicePiece(4, 0, 14, 5, 14, 20, 90, 5), pieces[1]);
        Assert.Equal(new SlicePiece(4, 5, 14, 12, 14, 25, 90, 48), pieces[4]);
        Assert.Equal(new SlicePiece(18, 17, 6, 7, 104, 73, 6, 7), pieces[8]);
        Assert.Equal(100 * 60, Area(pieces));
    }

    [Fact]
    public void ATiledPieceRepeatsAtItsOwnSizeAndTheLastIsCutOff()
    {
        // The middle's 8 pixels of 24 go 2 and a half times into 20, both ways.
        var pieces = Lay(new NineSlice(Frame, BoxSides.All(8), Middle: SliceFill.Tile), 36, 36);
        var middle = pieces.Where(p => p is { SourceX: 8, SourceY: 8 }).ToList();
        Assert.Equal(8 + 9, pieces.Count);
        Assert.Equal(new SlicePiece(8, 8, 8, 8, 18, 28, 8, 8), middle[0]);
        Assert.Equal(new SlicePiece(8, 8, 4, 8, 34, 28, 4, 8), middle[2]);
        Assert.Equal(new SlicePiece(8, 8, 4, 4, 34, 44, 4, 4), middle[8]);
        Assert.Equal(36 * 36, Area(pieces));

        // Edges alone: along the side they're on, three on each, and the corners and middle once.
        pieces = Lay(new NineSlice(Frame, BoxSides.All(8), Edges: SliceFill.Tile), 36, 36);
        Assert.Equal(4 + 1 + 4 * 3, pieces.Count);
        Assert.Equal(36 * 36, Area(pieces));
        Assert.All(pieces.Where(p => p.SourceY == 0), p => Assert.Equal(8, p.Height));
    }

    [Fact]
    public void AMiddleOnePixelWideIsStretchedForAllItsTiling() =>
        Assert.Equal(9, Lay(new NineSlice(Frame, BoxSides.All(8), SliceFill.Tile, SliceFill.Tile), 300, 200, image: 17).Count);

    [Fact]
    public void ABoxTooSmallForItsCornersHasThemSmaller()
    {
        var pieces = Lay(new NineSlice(Frame, BoxSides.All(8)), 8, 40);
        // Half across, so half down as well, and nothing between the left and the right.
        Assert.Equal(new SlicePiece(0, 0, 8, 8, 10, 20, 4, 4), pieces[0]);
        Assert.Equal(8 * 40, Area(pieces));
        Assert.All(pieces, p => Assert.InRange(p.X + p.Width, 10, 18));

        // One cut at no side is its middle alone, and a box of no size has nothing.
        Assert.Equal([new SlicePiece(0, 0, 24, 24, 10, 20, 50, 50)], Lay(new NineSlice(Frame, default), 50, 50));
        Assert.Empty(Lay(new NineSlice(Frame, BoxSides.All(8)), 0, 40));
    }
}
