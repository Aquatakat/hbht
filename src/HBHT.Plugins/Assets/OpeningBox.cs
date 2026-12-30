using System.Numerics;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Assets;

/// <summary>
/// Where an <see cref="OpeningObject"/> cuts the way through a chunk's collision: a box, standing on the middle of its foot. What's
/// blocked by faces inside it is cut to its edges, but for the floor someone walks through it on (docs/systems/plugins.md#openings).
/// </summary>
/// <param name="Foot">The middle of its foot.</param>
/// <param name="Size">Its width along X, its height, and its depth along Z, before it's turned.</param>
public readonly record struct OpeningBox(Vector3 Foot, Vector3 Size, Quaternion Turn)
{
    /// <summary>How far under its foot it cuts walls, so that uneven ground leaves none of one standing as a lip.</summary>
    public const float Under = 0.5f;

    /// <summary>How far over its foot a floor may start and stay. What's higher is the top of a wall or a fence, and goes with it.</summary>
    public const float FloorWithin = 0.75f;

    /// <summary>
    /// How upright a face is to be a floor, and one of plain collision, whose surfaces are the barriers: what Modern movement stands on
    /// (<c>ModernRules.FloorUp</c>, <c>PlainLevelUp</c>, docs/systems/movement.md).
    /// </summary>
    public const float FloorUp = 0.45f, PlainFloorUp = 0.97f;

    // Nearer a side than this is on it, so a wall that only touches the box isn't cut.
    private const float On = 1e-3f;

    /// <summary>The opening's box, in its chunk's coordinates.</summary>
    public static OpeningBox Of(OpeningObject o) => new(o.Position, Vector3.Abs(o.Size), SceneObject.OrientationOf(o.Rotation ?? Vector3.Zero));

    /// <summary>The boxes of a chunk's openings that are there, in its coordinates.</summary>
    public static IEnumerable<OpeningBox> In(ChunkRecord chunk, Func<OpeningObject, bool> isThere) =>
        chunk.Objects.OfType<OpeningObject>().Where(o => o.Size is { X: not 0, Y: not 0, Z: not 0 } && isThere(o)).Select(Of);

    /// <summary>
    /// Whether an opening that hides what's drawn cuts a model that the map places, as it does the chunk's own scenes: one of the chunk's
    /// own objects, as many a house is, and not one that a mod put there, which may be the door in the opening, nor a container. An actor never is.
    /// </summary>
    public static bool Opens(SceneObject o) => PositionalLists.NameOf(o) is null && o is { Opened: null, GoesOut: false };

    public OpeningBox Moved(Vector3 by) => this with { Foot = Foot + by };

    /// <summary>The middle of what it cuts, and half its size.</summary>
    private (Vector3 Centre, Vector3 Half) Reach()
    {
        var half = new Vector3(Size.X, Size.Y + Under, Size.Z) / 2;
        return (Foot + Vector3.Transform(new Vector3(0, half.Y - Under, 0), Turn), half);
    }

    /// <summary>The level box round what it cuts.</summary>
    public (Vector3 Least, Vector3 Most) Bounds()
    {
        var (centre, half) = Reach();
        var reach = Vector3.Abs(Vector3.Transform(new Vector3(half.X, 0, 0), Turn)) + Vector3.Abs(Vector3.Transform(new Vector3(0, half.Y, 0), Turn))
            + Vector3.Abs(Vector3.Transform(new Vector3(0, 0, half.Z), Turn));
        return (centre - reach, centre + reach);
    }

    /// <summary>What a corner or an edge of a piece is: one the triangle didn't collide with, one it did, or one the cut made.</summary>
    private enum Has : byte { Not, Own, Cut }

    /// <param name="Edge">The edge from this corner to the next.</param>
    private readonly record struct Corner(Vector3 At, Has Vertex, Has Edge);

    /// <summary>
    /// The corners and edges of a part's pieces that something collides with already: each is collided with once, as in the original's files
    /// (<see cref="CollisionFlags.EdgeAB"/>).
    /// </summary>
    public sealed class Seams
    {
        private readonly HashSet<(int, int, int)> _corners = [];
        private readonly HashSet<((int, int, int), (int, int, int))> _edges = [];

        internal bool Corner(Vector3 at) => _corners.Add(SolidShape.Spot(at));

        internal bool Edge(Vector3 a, Vector3 b) => _edges.Add(SolidShape.Between(SolidShape.Spot(a), SolidShape.Spot(b)));
    }

    /// <summary>A triangle with every box cut out of it: its pieces, none where nothing is left, or null where no box cuts it.</summary>
    public static IReadOnlyList<CollisionTriangle>? Cut(in CollisionTriangle triangle, IReadOnlyList<OpeningBox> boxes, Seams seams)
    {
        List<CollisionTriangle>? pieces = null;
        foreach (var box in boxes)
        {
            if (pieces is null)
            {
                pieces = box.CutFrom(triangle, seams);
                continue;
            }
            var left = new List<CollisionTriangle>();
            foreach (var piece in pieces)
            {
                if (box.CutFrom(piece, seams) is { } its)
                    left.AddRange(its);
                else
                    left.Add(piece);
            }
            pieces = left;
        }
        return pieces;
    }

    /// <summary>
    /// A triangle that a chunk's scenery draws with every box cut out of it, as <see cref="Cut"/>, but that which side it's drawn from says
    /// nothing of whether it's a floor.
    /// </summary>
    public static IEnumerable<(Vector3 A, Vector3 B, Vector3 C)>? CutDrawn(Vector3 a, Vector3 b, Vector3 c, IReadOnlyList<OpeningBox> boxes)
    {
        if (Vector3.Cross(b - a, c - a).Length() < 1e-6f)
            return null;
        var isDown = Vector3.Cross(b - a, c - a).Y < 0;
        var t = isDown ? new CollisionTriangle(a, c, b, 0, CollisionRole.Normal, CollisionFlags.None) : new CollisionTriangle(a, b, c, 0, CollisionRole.Normal, CollisionFlags.None);
        return Cut(t, boxes, new Seams())?.Select(p => isDown ? (p.A, p.C, p.B) : (p.A, p.B, p.C));
    }

    /// <summary>How much a point on a triangle has of each of its corners, which come to 1.</summary>
    public static Vector3 Share(Vector3 at, Vector3 a, Vector3 b, Vector3 c)
    {
        var normal = Vector3.Cross(b - a, c - a);
        var whole = normal.LengthSquared();
        var (ofB, ofC) = (Vector3.Dot(Vector3.Cross(at - a, c - a), normal) / whole, Vector3.Dot(Vector3.Cross(b - a, at - a), normal) / whole);
        return new Vector3(1 - ofB - ofC, ofB, ofC);
    }

    private List<CollisionTriangle>? CutFrom(in CollisionTriangle t, Seams seams)
    {
        var (least, most) = Bounds();
        var (low, high) = (Vector3.Min(t.A, Vector3.Min(t.B, t.C)), Vector3.Max(t.A, Vector3.Max(t.B, t.C)));
        if (low.X > most.X || low.Y > most.Y || low.Z > most.Z || high.X < least.X || high.Y < least.Y || high.Z < least.Z)
            return null;
        Has If(CollisionFlags flags, CollisionFlags flag) => (flags & flag) != 0 ? Has.Own : Has.Not;
        List<Corner> inside =
        [
            new(t.A, If(t.Flags, CollisionFlags.VertexA), If(t.Flags, CollisionFlags.EdgeAB)),
            new(t.B, If(t.Flags, CollisionFlags.VertexB), If(t.Flags, CollisionFlags.EdgeBC)),
            new(t.C, If(t.Flags, CollisionFlags.VertexC), If(t.Flags, CollisionFlags.EdgeCA)),
        ];
        // What's outside each side in turn is a piece that stays, and the rest goes on to the next side.
        var stays = new List<List<Corner>>();
        var (centre, half) = Reach();
        for (var side = 0; side < 6; side++)
        {
            var axis = side / 2;
            var way = Vector3.Transform(axis switch { 0 => Vector3.UnitX, 1 => Vector3.UnitY, _ => Vector3.UnitZ }, Turn) * (side % 2 == 0 ? 1 : -1);
            var (beyond, within) = Split(inside, way, Vector3.Dot(way, centre) + half[axis]);
            if (within.Count < 3)
                return null;
            if (beyond.Count >= 3)
                stays.Add(beyond);
            inside = within;
        }
        var normal = Vector3.Normalize(Vector3.Cross(t.B - t.A, t.C - t.A));
        if (normal.Y >= (t.Surface is 1 or 2 ? PlainFloorUp : FloorUp))
        {
            var up = Vector3.Transform(Vector3.UnitY, Turn);
            foreach (var corner in inside)
            {
                if (Vector3.Dot(corner.At - Foot, up) <= FloorWithin)
                    return null;
            }
        }

        var pieces = new List<CollisionTriangle>();
        foreach (var piece in stays)
        {
            for (var i = 1; i + 1 < piece.Count; i++)
            {
                var (a, b, c) = (piece[0], piece[i], piece[i + 1]);
                if (Vector3.Cross(b.At - a.At, c.At - a.At).Length() < 1e-6f)
                    continue;
                var flags = t.Flags & ~(CollisionFlags.VertexA | CollisionFlags.VertexB | CollisionFlags.VertexC
                    | CollisionFlags.EdgeAB | CollisionFlags.EdgeBC | CollisionFlags.EdgeCA);
                foreach (var (corner, flag) in new[] { (a, CollisionFlags.VertexA), (b, CollisionFlags.VertexB), (c, CollisionFlags.VertexC) })
                {
                    if (corner.Vertex != Has.Not && seams.Corner(corner.At))
                        flags |= flag;
                }
                // The edges between the triangles a piece is made of are the cut's own.
                var ab = i == 1 ? a.Edge : Has.Cut;
                var ca = i + 2 == piece.Count ? c.Edge : Has.Cut;
                foreach (var (edge, from, to, flag) in new[] { (ab, a, b, CollisionFlags.EdgeAB), (b.Edge, b, c, CollisionFlags.EdgeBC), (ca, c, a, CollisionFlags.EdgeCA) })
                {
                    if (edge != Has.Not && seams.Edge(from.At, to.At))
                        flags |= flag;
                }
                pieces.Add(t with { A = a.At, B = b.At, C = c.At, Flags = flags });
            }
        }
        return pieces;
    }

    /// <summary>A flat shape with no hollows, parted by a plane: what's beyond it, and what's within.</summary>
    private static (List<Corner> Beyond, List<Corner> Within) Split(List<Corner> shape, Vector3 way, float at)
    {
        var far = new float[shape.Count];
        for (var i = 0; i < far.Length; i++)
        {
            far[i] = Vector3.Dot(way, shape[i].At) - at;
            if (MathF.Abs(far[i]) < On)
                far[i] = 0;
        }
        if (!far.Any(f => f > 0))
            // All of it on the plane only touches the box.
            return far.All(f => f == 0) ? (shape, []) : ([], shape);
        if (!far.Any(f => f < 0))
            return (shape, []);
        var (beyond, within) = (new List<Corner>(), new List<Corner>());
        for (var i = 0; i < far.Length; i++)
        {
            var (corner, next) = (shape[i], (i + 1) % far.Length);
            if (far[i] == 0)
            {
                // The edge on from here goes to one side, and the other side's is along the plane.
                beyond.Add(far[next] >= 0 ? corner : corner with { Edge = Has.Cut });
                within.Add(far[next] <= 0 ? corner : corner with { Edge = Has.Cut });
                continue;
            }
            var (here, there) = far[i] > 0 ? (beyond, within) : (within, beyond);
            here.Add(corner);
            if (far[i] * far[next] >= 0)
                continue;
            var cut = Vector3.Lerp(corner.At, shape[next].At, far[i] / (far[i] - far[next]));
            here.Add(new Corner(cut, Has.Cut, Has.Cut));
            there.Add(new Corner(cut, Has.Cut, corner.Edge));
        }
        return (beyond, within);
    }
}
