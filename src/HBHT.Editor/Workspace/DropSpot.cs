using Godot;

namespace HBHT.Editor;

/// <summary>Where a dragged tab would land in a group: among its tabs, in it behind its last, or on a side of it, which splits it.</summary>
/// <param name="At">Among the tabs, the place it goes before; null elsewhere.</param>
/// <param name="Side">The side it takes; null to go into the group.</param>
/// <param name="Shade">What to shade to show it, in the group's own coordinates.</param>
public sealed record DropSpot(int? At, Side? Side, Rect2 Shade)
{
    // How far in from an edge, of the room there is, is that side.
    private const float Edge = 0.25f;

    /// <summary>The spot at a point of a group.</summary>
    /// <param name="point">In the group's own coordinates.</param>
    /// <param name="size">The group's.</param>
    /// <param name="bar">How tall its row of tabs is, at its top.</param>
    /// <param name="tabs">Its tabs' rectangles, for those that are to be seen, by their places.</param>
    public static DropSpot Of(Vector2 point, Vector2 size, float bar, IReadOnlyList<(int Place, Rect2 Rect)> tabs)
    {
        if (point.Y < bar)
        {
            const float Mark = 3;
            foreach (var (place, rect) in tabs)
            {
                if (point.X < rect.GetCenter().X)
                    return new DropSpot(place, null, new Rect2(Math.Max(rect.Position.X - Mark / 2, 0), 0, Mark, bar));
            }
            var (last, end) = tabs.Count == 0 ? (-1, 0) : (tabs[^1].Place, tabs[^1].Rect.End.X);
            return new DropSpot(last + 1, null, new Rect2(end - Mark / 2, 0, Mark, bar));
        }
        var room = new Rect2(0, bar, size.X, size.Y - bar);
        var (x, y) = ((point.X - room.Position.X) / room.Size.X, (point.Y - room.Position.Y) / room.Size.Y);
        // The edge it's nearest, by its share of the way there.
        var (side, near) = new[] { (HBHT.Editor.Side.Left, x), (HBHT.Editor.Side.Right, 1 - x), (HBHT.Editor.Side.Top, y), (HBHT.Editor.Side.Bottom, 1 - y) }.MinBy(s => s.Item2);
        if (near > Edge)
            return new DropSpot(null, null, room);
        var half = room.Size / 2;
        return new DropSpot(null, side, side switch
        {
            HBHT.Editor.Side.Left => new Rect2(room.Position, new Vector2(half.X, room.Size.Y)),
            HBHT.Editor.Side.Right => new Rect2(room.Position + new Vector2(half.X, 0), new Vector2(half.X, room.Size.Y)),
            HBHT.Editor.Side.Top => new Rect2(room.Position, new Vector2(room.Size.X, half.Y)),
            _ => new Rect2(room.Position + new Vector2(0, half.Y), new Vector2(room.Size.X, half.Y)),
        });
    }
}
