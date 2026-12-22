using System.Collections.Concurrent;
using System.Numerics;
using HBHT.Core.Chunks;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;

namespace HBHT.Core.Combat;

/// <summary>
/// Where a body can stand and walk in an arena: the floor's height at each point of a fine lattice over its collision, and how far
/// each is from the nearest wall. The port's own, for <see cref="ArenaPaths"/>; the rules' own grid (<see cref="ArenaGrid"/>) is a unit
/// a cell and knows nothing of walls. docs/systems/combat-paths.md.
/// </summary>
/// <remarks>
/// It holds nothing of any body: a body fits where <see cref="Clear"/> is its collision sphere's radius or more, so one floor serves
/// every size. A point is worked out the first time it's asked for, and kept, for every battle in an arena of the same collision
/// (<see cref="For"/>). It's the same whoever asks and in whatever order, and the threads of battles played side by side may share it.
/// </remarks>
public sealed class ArenaFloor
{
    /// <summary>The units between the lattice's points.</summary>
    public const float Step = 0.25f;

    /// <summary>The farthest <see cref="Clear"/> says: past it a wall is no matter to any body.</summary>
    public const float Farthest = 4;

    /// <summary>
    /// A rise a body walks up without noticing: a wall no higher above the floor beside it isn't one, and neither is the step between
    /// two points. Both movements climb it at every body's size (<see cref="ModernRules.StepHeight"/>; the original's sphere rides up
    /// over an edge lower than about its radius).
    /// </summary>
    public const float Climb = 0.3f;

    /// <summary>How much more a point may rise from the last for each unit across, the slope of ground both movements walk.</summary>
    private const float Slope = 1;

    /// <summary>How high above the floor a wall still stands in a body's way.</summary>
    private const float Headroom = 1.5f;

    private static readonly ConcurrentDictionary<(ulong Shape, int Count), ArenaFloor> Shared = new();

    /// <summary>A triangle of the arena's collision in its chunk's own coordinates, and whether it's ground to walk on.</summary>
    private readonly record struct Face(Vector3 A, Vector3 B, Vector3 C, bool Ground);

    /// <summary>The units across a bin of <see cref="_bins"/>.</summary>
    private const float Bin = 4;

    private readonly Face[] _faces;

    /// <summary>The faces within <see cref="Farthest"/> of each bin, row by row in Z.</summary>
    private readonly int[][] _bins;
    private readonly int _binsAcross;

    /// <summary>Each point's height and clearance, as the bits of its two floats, so that a thread reads both of one writing.</summary>
    private readonly long[] _points;
    private readonly Vector2 _start;

    /// <summary>The points across in X.</summary>
    public int Width { get; }

    /// <summary>The points across in Z.</summary>
    public int Depth { get; }

    /// <summary>
    /// The floor of the arena whose chunk's coordinates start at <paramref name="origin"/>, from the triangles added under
    /// <paramref name="part"/> alone, as the rules' grid is filled (<see cref="ArenaGrid.Fill"/>).
    /// </summary>
    public static ArenaFloor For(CollisionWorld world, Vector3 origin, ChunkKey part)
    {
        var triangles = new List<CollisionWorld.Triangle>();
        world.Near(-1e6f, -1e6f, 1e6f, 1e6f, triangles, part);
        var rules = ModernRules.Default;
        var faces = triangles.Where(t => !t.Has(CollisionFlags.Passable))
            .Select(t => new Face(t.A - origin, t.B - origin, t.C - origin, rules.Ground(t.Surface, t.Normal.Y))).ToArray();
        // To the bit: a copy of the arena elsewhere in the map set, whose corners round otherwise, is another floor.
        var shape = 14695981039346656037UL;
        foreach (var f in faces)
        {
            foreach (var corner in (ReadOnlySpan<Vector3>)[f.A, f.B, f.C])
                Mix(ref shape, BitConverter.SingleToUInt32Bits(corner.X), BitConverter.SingleToUInt32Bits(corner.Y), BitConverter.SingleToUInt32Bits(corner.Z));
            Mix(ref shape, f.Ground ? 1u : 0u, 0, 0);
        }
        return Shared.GetOrAdd((shape, faces.Length), _ => new ArenaFloor(faces));

        static void Mix(ref ulong hash, uint a, uint b, uint c)
        {
            foreach (var v in (ReadOnlySpan<uint>)[a, b, c])
                hash = (hash ^ v) * 1099511628211UL;
        }
    }

    private ArenaFloor(Face[] faces)
    {
        _faces = faces;
        if (faces.Length == 0)
        {
            (_bins, _points) = ([], []);
            return;
        }
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (var f in faces)
        {
            min = Vector2.Min(min, Vector2.Min(Flat(f.A), Vector2.Min(Flat(f.B), Flat(f.C))));
            max = Vector2.Max(max, Vector2.Max(Flat(f.A), Vector2.Max(Flat(f.B), Flat(f.C))));
        }
        // On whole units, so that the lattice has the arena's cells' corners whatever its edge is.
        _start = new Vector2(MathF.Floor(min.X), MathF.Floor(min.Y));
        Width = (int)MathF.Ceiling((max.X - _start.X) / Step) + 1;
        Depth = (int)MathF.Ceiling((max.Y - _start.Y) / Step) + 1;
        _points = new long[Width * Depth];
        _binsAcross = (int)(Width * Step / Bin) + 1;
        var down = (int)(Depth * Step / Bin) + 1;
        _bins = new int[_binsAcross * down][];
        for (var z = 0; z < down; z++)
        {
            for (var x = 0; x < _binsAcross; x++)
            {
                var low = _start + new Vector2(x, z) * Bin - new Vector2(Farthest);
                var high = _start + new Vector2(x + 1, z + 1) * Bin + new Vector2(Farthest);
                _bins[z * _binsAcross + x] = [.. Enumerable.Range(0, faces.Length).Where(i => Touches(faces[i], low, high))];
            }
        }

        static bool Touches(Face f, Vector2 low, Vector2 high) =>
            MathF.Min(f.A.X, MathF.Min(f.B.X, f.C.X)) <= high.X && MathF.Max(f.A.X, MathF.Max(f.B.X, f.C.X)) >= low.X
            && MathF.Min(f.A.Z, MathF.Min(f.B.Z, f.C.Z)) <= high.Y && MathF.Max(f.A.Z, MathF.Max(f.B.Z, f.C.Z)) >= low.Y;
    }

    private static Vector2 Flat(Vector3 v) => new(v.X, v.Z);

    /// <summary>Where a point of the lattice is, in the arena chunk's own coordinates across the ground.</summary>
    public Vector2 At(int point) => _start + new Vector2(point % Width, point / Width) * Step;

    /// <summary>The point of the lattice nearest a place, or -1 off it.</summary>
    public int Nearest(Vector2 at)
    {
        var x = (int)MathF.Round((at.X - _start.X) / Step);
        var z = (int)MathF.Round((at.Y - _start.Y) / Step);
        return x < 0 || z < 0 || x >= Width || z >= Depth ? -1 : z * Width + x;
    }

    /// <summary>
    /// The floor's height at a point, the topmost ground there (<see cref="ModernRules.Ground"/>), or not a number with none; and how
    /// far the nearest wall is across the ground, to <see cref="Farthest"/>.
    /// </summary>
    public (float Height, float Clear) this[int point]
    {
        get
        {
            var held = Volatile.Read(ref _points[point]);
            if (held == 0)
            {
                var (height, clear) = Measure(At(point));
                // A height of nothing and no clearance would read as not worked out, and be again: the same, only slower.
                held = (long)BitConverter.SingleToUInt32Bits(height) << 32 | BitConverter.SingleToUInt32Bits(clear);
                Volatile.Write(ref _points[point], held);
            }
            return (BitConverter.UInt32BitsToSingle((uint)(held >> 32)), BitConverter.UInt32BitsToSingle((uint)held));
        }
    }

    /// <summary>
    /// How far the nearest wall is from a place, taken between the points about it; where they aren't on one floor, one past a wall or
    /// up on it, the least of them.
    /// </summary>
    public float ClearAt(Vector2 at)
    {
        var (x, z) = ((at.X - _start.X) / Step, (at.Y - _start.Y) / Step);
        var (ix, iz) = ((int)MathF.Floor(x), (int)MathF.Floor(z));
        if (ix < 0 || iz < 0 || ix + 1 >= Width || iz + 1 >= Depth)
            return 0;
        var (fx, fz) = (x - ix, z - iz);
        var point = iz * Width + ix;
        var (a, b, c, d) = (this[point], this[point + 1], this[point + Width], this[point + Width + 1]);
        if (!Walks(a.Height, b.Height, Step) || !Walks(c.Height, d.Height, Step) || !Walks(a.Height, c.Height, Step) || !Walks(b.Height, d.Height, Step))
            return MathF.Min(MathF.Min(a.Clear, b.Clear), MathF.Min(c.Clear, d.Clear));
        return float.Lerp(float.Lerp(a.Clear, b.Clear, fx), float.Lerp(c.Clear, d.Clear, fx), fz);
    }

    /// <summary>Whether a body walks from one height to another over <paramref name="across"/> units.</summary>
    public static bool Walks(float from, float to, float across) => MathF.Abs(to - from) <= Climb + Slope * across;

    private (float Height, float Clear) Measure(Vector2 at)
    {
        var bin = _bins[(int)((at.Y - _start.Y) / Bin) * _binsAcross + (int)((at.X - _start.X) / Bin)];
        var floor = float.NaN;
        foreach (var i in bin)
        {
            if (_faces[i].Ground && HeightOn(_faces[i], at) is { } height && !(height <= floor))
                floor = height;
        }
        if (float.IsNaN(floor))
            return (floor, 0);
        var nearest = Farthest * Farthest;
        foreach (var i in bin)
        {
            if (!_faces[i].Ground)
                nearest = MathF.Min(nearest, ToWall(_faces[i], at, floor + Climb, floor + Headroom));
        }
        return (floor, MathF.Sqrt(nearest));
    }

    /// <summary>The height of a face over a place, or null beside it.</summary>
    private static float? HeightOn(in Face f, Vector2 at)
    {
        const float edge = -1e-4f;
        var (a, b, c) = (Flat(f.A), Flat(f.B), Flat(f.C));
        var area = Cross(b - a, c - a);
        if (MathF.Abs(area) < 1e-9f)
            return null;
        var v = Cross(at - a, c - a) / area;
        var w = Cross(b - a, at - a) / area;
        return v < edge || w < edge || v + w > 1 - edge ? null : f.A.Y + (f.B.Y - f.A.Y) * v + (f.C.Y - f.A.Y) * w;
    }

    private static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    /// <summary>
    /// The square of how far a place is across the ground from the part of a wall between two heights, nothing within it. From either
    /// side: a wall's back stops no body, but no body should end up there.
    /// </summary>
    private static float ToWall(in Face f, Vector2 at, float low, float high)
    {
        Span<Vector3> from = [f.A, f.B, f.C, default, default, default];
        Span<Vector3> cut = stackalloc Vector3[6];
        var count = Cut(from, 3, cut, low, 1);
        count = Cut(cut, count, from, high, -1);
        if (count == 0)
            return float.MaxValue;
        var best = float.MaxValue;
        var (left, right) = (false, false);
        for (var i = 0; i < count; i++)
        {
            var (p, q) = (Flat(from[i]), Flat(from[(i + 1) % count]));
            var side = Cross(q - p, at - p);
            left |= side > 1e-6f;
            right |= side < -1e-6f;
            best = MathF.Min(best, ToSegment(at, p, q));
        }
        // A vertical wall has no inside: seen from above it's a line, with the place to both its edges' sides.
        return left != right ? 0 : best;
    }

    /// <summary>What of a shape is over a height (<paramref name="sign"/> 1) or under it (−1). Returns its corners' count.</summary>
    private static int Cut(ReadOnlySpan<Vector3> shape, int count, Span<Vector3> into, float height, int sign)
    {
        var kept = 0;
        for (var i = 0; i < count; i++)
        {
            var (p, q) = (shape[i], shape[(i + 1) % count]);
            var (dp, dq) = ((p.Y - height) * sign, (q.Y - height) * sign);
            if (dp >= 0)
                into[kept++] = p;
            if (dp >= 0 != dq >= 0)
                into[kept++] = Vector3.Lerp(p, q, dp / (dp - dq));
        }
        return kept;
    }

    /// <summary>The square of how far a place is from a segment.</summary>
    internal static float ToSegment(Vector2 at, Vector2 p, Vector2 q)
    {
        var e = q - p;
        var length = e.LengthSquared();
        var t = length > 0 ? Math.Clamp(Vector2.Dot(at - p, e) / length, 0, 1) : 0;
        return Vector2.DistanceSquared(at, p + e * t);
    }
}
