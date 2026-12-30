using HBHT.Plugins.Records;
using HBHT.Core.Ui;
using HBHT.Plugins;

namespace HBHT.Core.Tests;

/// <summary>What the boxes drawn without a picture and those cut from one are drawn by, and a picture's own edges (docs/systems/ui.md#boxes).</summary>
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

    private static BoxShape In(PictureStyle style, float width = 44, float height = 60) => BoxShape.Of(style, 10, 20, 10 + width, 20 + height);

    [Fact]
    public void APicturesFeatherGoesInFromItsEdgeAndItsCornersStayAsRoundThere()
    {
        // One with no feather is its own place, with its own corners.
        var corners = new BoxCorners(4, 0, 6, 2);
        Assert.Equal(new BoxShape(10, 20, 54, 80, default, corners, corners), In(new PictureStyle(corners)));
        // The solid part is in by the feather, whose outside is the picture's edge: a corner's 12 there is 4 and the feather's 8.
        Assert.Equal(new BoxShape(18, 28, 46, 72, BoxSides.All(8), BoxCorners.All(4), BoxCorners.All(4)), In(new PictureStyle(BoxCorners.All(12), BoxSides.All(8))));
        // Sides of their own: each way a corner's radius and the feather's width make the corner's, or the feather's alone does where it's wider.
        Assert.Equal(new BoxShape(12, 20, 54, 70, new BoxSides(2, 0, 0, 10), new BoxCorners(3, 5, 5, 3), new BoxCorners(5, 5, 0, 0)), In(new PictureStyle(BoxCorners.All(5), new BoxSides(2, 0, 0, 10))));
    }

    [Fact]
    public void ACornerIsNoMoreThanHalfTheShorterSide()
    {
        // So any that's large enough makes a round picture, or a box with round ends.
        Assert.Equal(BoxCorners.All(22), In(new PictureStyle(BoxCorners.All(200))).Across);
        Assert.Equal(new BoxCorners(22, 0, 3, 0), In(new PictureStyle(new BoxCorners(44, 0, 3, 0))).Down);
        Assert.Equal(BoxCorners.All(18), In(new PictureStyle(BoxCorners.All(200), BoxSides.All(4))).Across);
        Assert.Equal(new BoxShape(0, 0, 100, 20, BoxSides.All(3), BoxCorners.All(10), BoxCorners.All(10)), BoxShape.Of(new BoxStyle(default, Corners: BoxCorners.All(50)), 0, 0, 100, 20, BoxSides.All(3)));
        // One side's feather that leaves the other's corners less room than they'd take.
        Assert.Equal(new BoxCorners(0, 4, 4, 0), In(new PictureStyle(BoxCorners.All(200), new BoxSides(40))).Across);
    }

    [Fact]
    public void SidesThatWouldFadePastEachOtherMeet()
    {
        Assert.Equal(new BoxShape(32, 42, 32, 58, BoxSides.All(22), default, default), In(new PictureStyle(Feather: BoxSides.All(200))));
        // The wider of two is still the wider.
        Assert.Equal(new BoxShape(43, 20, 43, 80, new BoxSides(33, 0, 11, 0), default, default), In(new PictureStyle(Feather: new BoxSides(66, 0, 22, 0))));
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
