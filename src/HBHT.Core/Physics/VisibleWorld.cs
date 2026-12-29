using System.Numerics;
using HBHT.Plugins;

namespace HBHT.Core.Physics;

/// <summary>
/// A triangle a chunk draws: one that rain splashes on, or one that takes it in without a splash
/// (<see cref="Absorbs"/>).
/// </summary>
/// <param name="Scrolls">Whether it is opaque and its texture scrolls (lava, a magic item's glow): absorbing, but solid to the enhanced trek camera's drawn limits; a translucent scrolling one (water, a light shaft) isn't.</param>
/// <param name="Flows">Whether its texture scrolls, opaque or not: with <paramref name="Absorbs"/> and not <paramref name="Scrolls"/>, water's surface (the sea round the boat, a river) or a light shaft, which the battle camera's eye mustn't go under (<see cref="LensWorld"/>).</param>
/// <param name="OneSided">Whether it's drawn from its front alone, where its corners go round counter-clockwise, so that it hides nothing from whoever is behind it (<see cref="VisibleWorld.Hides"/>).</param>
public readonly record struct DrawnTriangle(Vector3 A, Vector3 B, Vector3 C, bool Absorbs = false, bool Scrolls = false, bool Flows = false, bool OneSided = false);

/// <summary>
/// The surfaces the loaded chunks draw, in world coordinates, with a grid to find the triangles near a
/// line: what the port's rain and snow land on, where the original's land on the collision
/// (<see cref="CollisionWorld"/>), invisible walls and all. Each chunk's triangles go in under a key to remove
/// them by, as its collision does.
/// </summary>
public sealed class VisibleWorld
{
    private readonly TriangleGrid<Triangle> _grid = new();
    private readonly List<Triangle> _near = [];

    private readonly record struct Triangle(Vector3 A, Vector3 B, Vector3 C, Vector3 Normal, bool Absorbs, bool Scrolls, bool Flows, bool OneSided) : IGridTriangle;

    public int Count => _grid.Count;

    /// <summary>
    /// Adds a chunk's triangles, moved by <paramref name="offset"/>, under a key to remove them by, in place of any
    /// already under it. Triangles with no area are left out.
    /// </summary>
    public void Add(ChunkKey key, IEnumerable<DrawnTriangle> triangles, Vector3 offset)
    {
        var list = new List<Triangle>();
        foreach (var (a, b, c, absorbs, scrolls, flows, oneSided) in triangles)
        {
            var normal = Vector3.Cross(b - a, c - a);
            if (normal.Length() < 1e-6f)
                continue;
            list.Add(new Triangle(a + offset, b + offset, c + offset, Vector3.Normalize(normal), absorbs, scrolls, flows, oneSided));
        }

        _grid.Add(key, list);
    }

    public bool Remove(ChunkKey key) => _grid.Remove(key);

    /// <summary>Every triangle of every part, in world coordinates, as it was added: what a <see cref="LensWorld"/> is made from.</summary>
    public IEnumerable<DrawnTriangle> All() => _grid.All().Select(t => new DrawnTriangle(t.A, t.B, t.C, t.Absorbs, t.Scrolls, t.Flows, t.OneSided));

    /// <summary>Removes every part, as changing map set does.</summary>
    public void Clear() => _grid.Clear();

    /// <summary>
    /// The nearest surface the line from <paramref name="from"/> to <paramref name="to"/> crosses, from either side:
    /// where, its unit normal turned to face back along the line, and whether it absorbs what hits it. Of every part,
    /// or of the one added under <paramref name="only"/>.
    /// </summary>
    public bool Raycast(Vector3 from, Vector3 to, out Vector3 point, out Vector3 normal, out bool absorbs, ChunkKey? only = null)
    {
        var delta = to - from;
        var best = float.MaxValue;
        point = normal = default;
        absorbs = false;
        float minX = Math.Min(from.X, to.X), maxX = Math.Max(from.X, to.X);
        float minZ = Math.Min(from.Z, to.Z), maxZ = Math.Max(from.Z, to.Z);
        _grid.Near(minX, minZ, maxX, maxZ, _near, only);
        foreach (var t in _near)
        {
            if (Cross(from, delta, t) is not { } share || share >= best)
                continue;
            best = share;
            normal = Vector3.Dot(t.Normal, delta) > 0 ? -t.Normal : t.Normal;
            absorbs = t.Absorbs;
        }
        if (best == float.MaxValue)
            return false;
        point = from + delta * best;
        return true;
    }

    /// <summary>
    /// The nearest solid surface the line from <paramref name="from"/> to <paramref name="to"/> crosses, from either side, as
    /// the share of the way with its unit normal, or null: what <see cref="Raycast"/> finds, past those that absorb (cut-outs such as canopies,
    /// translucent draws such as light shafts, and scrolling ones such as water). The enhanced trek camera's arm uses it.
    /// </summary>
    /// <param name="scrollingSolid">Whether a scrolling surface (lava, water, a glow) counts as solid too.</param>
    public (float Share, Vector3 Normal)? RaycastSolid(Vector3 from, Vector3 to, bool scrollingSolid = false)
    {
        var delta = to - from;
        var best = float.MaxValue;
        var normal = Vector3.Zero;
        float minX = Math.Min(from.X, to.X), maxX = Math.Max(from.X, to.X);
        float minZ = Math.Min(from.Z, to.Z), maxZ = Math.Max(from.Z, to.Z);
        _grid.Near(minX, minZ, maxX, maxZ, _near);
        foreach (var t in _near)
        {
            if ((!t.Absorbs || (scrollingSolid && t.Scrolls)) && Cross(from, delta, t) is { } share && share < best)
                (best, normal) = (share, t.Normal);
        }
        return best == float.MaxValue ? null : (best, normal);
    }

    /// <summary>
    /// Whether something solid that's drawn stands between an eye and a place, as it's seen: a wall from behind isn't drawn and hides nothing, and neither do cut-outs, which are half holes, or what's
    /// seen through, such as water. Flat things that turn to the eye aren't in it.
    /// </summary>
    /// <param name="near">How far short of the place it stops, so that what it lies on doesn't hide it.</param>
    public bool Hides(Vector3 eye, Vector3 place, float near = 0.1f)
    {
        var delta = place - eye;
        var length = delta.Length();
        if (length <= near)
            return false;
        delta *= 1 - near / length;
        var to = eye + delta;
        _grid.Along(new Vector2(eye.X, eye.Z), new Vector2(to.X, to.Z), 0.01f, _near);
        foreach (var t in _near)
        {
            if ((!t.Absorbs || t.Scrolls) && !(t.OneSided && Vector3.Dot(t.Normal, delta) > 0) && Cross(eye, delta, t) is not null)
                return true;
        }
        return false;
    }

    private static float? Cross(Vector3 from, Vector3 delta, in Triangle t) => RayTriangle.Cross(t.A, t.B, t.C, from, delta);
}
