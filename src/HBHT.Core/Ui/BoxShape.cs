using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>
/// What the views' one box shader has of a box's outline (docs/systems/ui.md#boxes): where it is, how far past that each side fades out, and its corners. A corner is a quarter of an
/// ellipse, as round across as <paramref name="Across"/> has it and down as <paramref name="Down"/> does, and its feather ends on another round the same centre.
/// </summary>
public readonly record struct BoxShape(float Left, float Top, float Right, float Bottom, BoxSides Feather, BoxCorners Across, BoxCorners Down)
{
    /// <summary>A box's own, its feather past its edge.</summary>
    public static BoxShape Of(BoxStyle style, float left, float top, float right, float bottom, BoxSides feather)
    {
        var corners = Fitted(style.Corners ?? default, right - left, bottom - top);
        return new(left, top, right, bottom, feather, corners, corners);
    }

    /// <summary>
    /// A picture's in its place, whose feather goes in from its edge, as there's nothing of it past that: the shape of a smaller box in it whose feather ends at the picture's edge.
    /// A corner is as round at the edge as its radius, or as the feather is wide where that's more. Sides that would fade past each other are made narrower alike, until they meet.
    /// </summary>
    public static BoxShape Of(PictureStyle style, float left, float top, float right, float bottom)
    {
        var (width, height, wide) = (right - left, bottom - top, style.Feather ?? default);
        var small = Math.Min(Share(width, wide.Left + wide.Right), Share(height, wide.Top + wide.Bottom));
        var f = new BoxSides(wide.Left * small, wide.Top * small, wide.Right * small, wide.Bottom * small);
        var round = Fitted(style.Corners ?? default, width, height);
        return new(left + f.Left, top + f.Top, right - f.Right, bottom - f.Bottom, f,
            Inside(new(round.TopLeft - f.Left, round.TopRight - f.Right, round.BottomRight - f.Right, round.BottomLeft - f.Left), width - f.Left - f.Right, isDown: false),
            Inside(new(round.TopLeft - f.Top, round.TopRight - f.Top, round.BottomRight - f.Bottom, round.BottomLeft - f.Bottom), height - f.Top - f.Bottom, isDown: true));
    }

    /// <summary>How much of what's wanted there's room for, 1 for all of it.</summary>
    private static float Share(float room, float wanted) => wanted > room ? Math.Max(room, 0) / wanted : 1;

    /// <summary>Radii of no more than half the shorter side, which makes its ends half circles.</summary>
    private static BoxCorners Fitted(BoxCorners corners, float width, float height) => Bounded(corners, 1, Math.Max(Math.Min(width, height) / 2, 0));

    /// <summary>What's left of a picture's corners one way within its feather, made smaller where those of the two sides would be past each other.</summary>
    private static BoxCorners Inside(BoxCorners corners, float room, bool isDown)
    {
        var c = Bounded(corners, 1, float.MaxValue);
        var near = isDown ? Math.Max(c.TopLeft, c.TopRight) : Math.Max(c.TopLeft, c.BottomLeft);
        var far = isDown ? Math.Max(c.BottomLeft, c.BottomRight) : Math.Max(c.TopRight, c.BottomRight);
        return Bounded(c, Share(room, near + far), float.MaxValue);
    }

    private static BoxCorners Bounded(BoxCorners corners, float share, float most)
    {
        return new(Bound(corners.TopLeft), Bound(corners.TopRight), Bound(corners.BottomRight), Bound(corners.BottomLeft));

        float Bound(float radius) => Math.Clamp(radius * share, 0, most);
    }
}
