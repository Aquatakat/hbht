using System.Numerics;
using HBHT.Core.Chunks;

namespace HBHT.Core.Physics;

/// <summary>
/// What is solid to the battle camera's lens (docs/systems/battle-camera.md, section 8, rule 21): the surfaces an arena draws, taken once
/// from its <see cref="VisibleWorld"/> as the battle begins and never changed after, so a plan's search on a worker reads it as the main
/// thread does. Solid is what the enhanced trek camera's drawn limits call solid with scrolling surfaces counted
/// (<see cref="VisibleWorld.RaycastSolid"/>): opaque draws, lava among them; cut-outs (canopies) and translucent draws aren't. Water's
/// surface (translucent and scrolling: the sea round the boat) is kept apart, only so the eye never goes under it. Collision with nothing
/// drawn at it, an arena's tub of plain walls, isn't here at all. Only what lies within reach of the battlefield is kept.
/// </summary>
public sealed class LensWorld
{
    private readonly FaceGrid _solid, _water;

    [ThreadStatic] private static List<Face>? _near;

    /// <summary>A triangle kept, with its unit normal and its box.</summary>
    private readonly record struct Face(Vector3 A, Vector3 B, Vector3 C, Vector3 Normal, Vector3 Min, Vector3 Max);

    /// <summary>
    /// Faces binned by <see cref="CellSize"/> cells in X and Z over their box, each cell an array: a query lists those whose cells its box
    /// touches, each once (a stamp a face, the thread's own), so a big terrain triangle spanning many cells costs one listing.
    /// </summary>
    private sealed class FaceGrid
    {
        private const float CellSize = 2;
        private readonly Face[] _faces;
        private readonly int[][] _cells;
        private readonly float _x, _z;
        private readonly int _w, _h;

        [ThreadStatic] private static int[]? _stamp;
        [ThreadStatic] private static int _mark;

        public FaceGrid(List<Face> faces)
        {
            _faces = [.. faces];
            if (faces.Count == 0)
            {
                _cells = [];
                return;
            }
            (_x, _z) = (faces.Min(f => f.Min.X), faces.Min(f => f.Min.Z));
            _w = (int)((faces.Max(f => f.Max.X) - _x) / CellSize) + 1;
            _h = (int)((faces.Max(f => f.Max.Z) - _z) / CellSize) + 1;
            var lists = new List<int>?[_w * _h];
            for (var i = 0; i < _faces.Length; i++)
            {
                var f = _faces[i];
                for (var cx = Cell(f.Min.X, _x, _w); cx <= Cell(f.Max.X, _x, _w); cx++)
                {
                    for (var cz = Cell(f.Min.Z, _z, _h); cz <= Cell(f.Max.Z, _z, _h); cz++)
                        (lists[cz * _w + cx] ??= []).Add(i);
                }
            }
            _cells = [.. lists.Select(l => l is null ? [] : l.ToArray())];
        }

        public int Count => _faces.Length;

        private static int Cell(float v, float origin, int n) => Math.Clamp((int)MathF.Floor((v - origin) / CellSize), 0, n - 1);

        /// <summary>The faces whose cells the box touches, each once; replaces what <paramref name="into"/> held.</summary>
        public void Near(float minX, float minZ, float maxX, float maxZ, List<Face> into)
        {
            into.Clear();
            if (_faces.Length == 0 || maxX < _x || maxZ < _z || minX > _x + _w * CellSize || minZ > _z + _h * CellSize)
                return;
            var (x0, x1, z0, z1) = (Cell(minX, _x, _w), Cell(maxX, _x, _w), Cell(minZ, _z, _h), Cell(maxZ, _z, _h));
            if (x0 == x1 && z0 == z1)
            {
                foreach (var i in _cells[z0 * _w + x0])
                    into.Add(_faces[i]);
                return;
            }
            if (_stamp is null || _stamp.Length < _faces.Length)
                _stamp = new int[Math.Max(_faces.Length, 1024)];
            if (++_mark == int.MaxValue)
            {
                Array.Clear(_stamp);
                _mark = 1;
            }
            for (var cz = z0; cz <= z1; cz++)
            {
                for (var cx = x0; cx <= x1; cx++)
                {
                    foreach (var i in _cells[cz * _w + cx])
                    {
                        if (_stamp[i] == _mark)
                            continue;
                        _stamp[i] = _mark;
                        into.Add(_faces[i]);
                    }
                }
            }
        }
    }

    /// <summary>How far up from the eye a surface is looked for that the eye would be under.</summary>
    private const float UpReach = 200;

    /// <summary>Whether a drawn triangle is solid to the lens: not absorbing, or opaque and scrolling (lava).</summary>
    public static bool IsSolid(in DrawnTriangle t) => !t.Absorbs || t.Scrolls;

    /// <summary>Whether a drawn triangle is water's surface (or a light shaft's): translucent and scrolling.</summary>
    public static bool IsWater(in DrawnTriangle t) => t.Absorbs && t.Flows && !t.Scrolls;

    /// <param name="triangles">The drawn triangles, in world coordinates.</param>
    /// <param name="within">Where they matter, in X and Z: those wholly outside it are left out.</param>
    public LensWorld(IEnumerable<DrawnTriangle> triangles, (Vector2 Min, Vector2 Max)? within = null)
    {
        var (solid, water) = (new List<Face>(), new List<Face>());
        foreach (var t in triangles)
        {
            var water1 = IsWater(t);
            if (!IsSolid(t) && !water1)
                continue;
            if (within is var (min, max)
                && (MathF.Max(t.A.X, MathF.Max(t.B.X, t.C.X)) < min.X || MathF.Min(t.A.X, MathF.Min(t.B.X, t.C.X)) > max.X
                    || MathF.Max(t.A.Z, MathF.Max(t.B.Z, t.C.Z)) < min.Y || MathF.Min(t.A.Z, MathF.Min(t.B.Z, t.C.Z)) > max.Y))
                continue;
            var normal = Vector3.Cross(t.B - t.A, t.C - t.A);
            if (normal.Length() < 1e-6f)
                continue;
            normal = Vector3.Normalize(normal);
            // Water's surface counts only where it's level enough to be under; a light shaft's walls aren't.
            if (water1 && MathF.Abs(normal.Y) < 0.5f)
                continue;
            (water1 ? water : solid).Add(new Face(t.A, t.B, t.C, normal, Vector3.Min(t.A, Vector3.Min(t.B, t.C)), Vector3.Max(t.A, Vector3.Max(t.B, t.C))));
        }
        (_solid, _water) = (new FaceGrid(solid), new FaceGrid(water));
        (Solid, Water) = (solid.Count, water.Count);
        // The clearance's lattice over where the solid faces are, within the region kept and at most LatticeHeight high.
        if (solid.Count > 0)
        {
            var lo = new Vector3(solid.Min(f => f.Min.X), solid.Min(f => f.Min.Y), solid.Min(f => f.Min.Z)) - new Vector3(LatticeCap);
            var hi = new Vector3(solid.Max(f => f.Max.X), solid.Max(f => f.Max.Y), solid.Max(f => f.Max.Z)) + new Vector3(LatticeCap);
            if (within is var (wMin, wMax))
                (lo, hi) = (Vector3.Max(lo, new Vector3(wMin.X, lo.Y, wMin.Y)), Vector3.Min(hi, new Vector3(wMax.X, hi.Y, wMax.Y)));
            hi.Y = MathF.Min(hi.Y, lo.Y + LatticeHeight);
            (_origin, _nx, _ny, _nz) = (lo, (int)(hi.X - lo.X) + 2, (int)(hi.Y - lo.Y) + 2, (int)(hi.Z - lo.Z) + 2);
            if ((long)_nx * _ny * _nz <= LatticeMost)
            {
                _lattice = new float[_nx * _ny * _nz];
                Array.Fill(_lattice, -1);
            }
        }
    }

    /// <summary>The arena's drawn world as the battle begins, kept within <paramref name="reach"/> of <paramref name="field"/>.</summary>
    public static LensWorld Of(VisibleWorld visible, (Vector2 Min, Vector2 Max)? field, float reach) =>
        new(visible.All(), field is var (min, max) ? (min - new Vector2(reach), max + new Vector2(reach)) : null);

    /// <summary>
    /// The clearance at each point of a 1-unit lattice, at most <see cref="LatticeCap"/>, worked out as it's first asked (-1 till then)
    /// from any thread: each is a pure function of the faces, so two threads writing one write the same.
    /// </summary>
    private readonly float[]? _lattice;
    private readonly Vector3 _origin;
    private readonly int _nx, _ny, _nz;

    /// <summary>The farthest a lattice point's clearance is measured to, units.</summary>
    public const float LatticeCap = 3;

    /// <summary>How far any point is from its nearest lattice point at most: half a unit cube's diagonal.</summary>
    private const float LatticeSlack = 0.8661f;

    private const float LatticeHeight = 80;
    private const long LatticeMost = 4_000_000;

    /// <summary>
    /// A lower bound on <see cref="Nearest"/> at <paramref name="p"/>, from the lattice (its nearest point's clearance less how far it
    /// can be from it), at most <see cref="LatticeCap"/> less that; 0 outside the lattice.
    /// </summary>
    public float LeastClearance(Vector3 p, ref long tested)
    {
        if (_lattice is null)
            return 0;
        var (x, y, z) = ((int)MathF.Round(p.X - _origin.X), (int)MathF.Round(p.Y - _origin.Y), (int)MathF.Round(p.Z - _origin.Z));
        if ((uint)x >= (uint)_nx || (uint)y >= (uint)_ny || (uint)z >= (uint)_nz)
            return 0;
        var k = (z * _ny + y) * _nx + x;
        var v = Volatile.Read(ref _lattice[k]);
        if (v < 0)
            Volatile.Write(ref _lattice[k], v = Nearest(_origin + new Vector3(x, y, z), LatticeCap, ref tested));
        return v - LatticeSlack;
    }

    /// <summary>The solid triangles kept.</summary>
    public int Solid { get; }

    /// <summary>The water triangles kept.</summary>
    public int Water { get; }

    /// <summary>Whether a solid surface crosses the line from <paramref name="from"/> to <paramref name="to"/>, from either side.</summary>
    /// <param name="tested">Counts the triangles tested.</param>
    public bool Blocked(Vector3 from, Vector3 to, ref long tested)
    {
        var near = _near ??= [];
        _solid.Near(MathF.Min(from.X, to.X), MathF.Min(from.Z, to.Z), MathF.Max(from.X, to.X), MathF.Max(from.Z, to.Z), near);
        tested += near.Count;
        var delta = to - from;
        var (min, max) = (Vector3.Min(from, to), Vector3.Max(from, to));
        for (var i = 0; i < near.Count; i++)
        {
            // The grid lists a big triangle in every cell it spans: its box apart from the line's, it can't cross it.
            var f = near[i];
            if (f.Max.Y < min.Y || f.Min.Y > max.Y || f.Max.X < min.X || f.Min.X > max.X || f.Max.Z < min.Z || f.Min.Z > max.Z)
                continue;
            if (Cross(from, delta, f) is not null)
                return true;
        }
        return false;
    }

    /// <summary>The distance from <paramref name="p"/> to the nearest solid surface, or <paramref name="within"/> where none is nearer.</summary>
    public float Nearest(Vector3 p, float within, ref long tested)
    {
        var near = _near ??= [];
        _solid.Near(p.X - within, p.Z - within, p.X + within, p.Z + within, near);
        tested += near.Count;
        var best = within * within;
        for (var i = 0; i < near.Count; i++)
        {
            var f = near[i];
            if (f.Max.Y < p.Y - within || f.Min.Y > p.Y + within || f.Max.X < p.X - within || f.Min.X > p.X + within || f.Max.Z < p.Z - within
                || f.Min.Z > p.Z + within)
                continue;
            var d = Vector3.DistanceSquared(p, Closest(p, f.A, f.B, f.C));
            if (d < best)
                best = d;
        }
        return MathF.Sqrt(best);
    }

    /// <summary>
    /// Whether <paramref name="p"/> is under what's drawn: straight up from it is water's surface, or the nearest solid surface on the
    /// vertical line through it, up or down, is seen from its back: a ground above facing up (the eye under it), or a surface below
    /// facing down. A ceiling above faces down, and the eye may stand under one; a sail high over a deck leaves an eye nearer the deck
    /// above the deck (the boat, I11); a ground over lava (the island, C11) is nearer than the lava below it.
    /// </summary>
    public bool Under(Vector3 p, ref long tested)
    {
        var near = _near ??= [];
        var up = new Vector3(0, UpReach, 0);
        var (best, under) = (float.MaxValue, false);
        _solid.Near(p.X, p.Z, p.X, p.Z, near);
        tested += near.Count;
        for (var i = 0; i < near.Count; i++)
        {
            if (Cross(p, up, near[i]) is { } s && s < best)
                (best, under) = (s, near[i].Normal.Y > 0);
            else if (Cross(p, -up, near[i]) is { } d && d < best)
                (best, under) = (d, near[i].Normal.Y < 0);
        }
        if (under)
            return true;
        _water.Near(p.X, p.Z, p.X, p.Z, near);
        tested += near.Count;
        for (var i = 0; i < near.Count; i++)
        {
            if (Cross(p, up, near[i]) is not null)
                return true;
        }
        return false;
    }

    // How far along the line it crosses the triangle, from 0 to 1, or null (Möller–Trumbore, both faces).
    private static float? Cross(Vector3 from, Vector3 delta, in Face t)
    {
        var ab = t.B - t.A;
        var ac = t.C - t.A;
        var p = Vector3.Cross(delta, ac);
        var det = Vector3.Dot(ab, p);
        if (MathF.Abs(det) < 1e-9f)
            return null;
        var inverse = 1 / det;
        var s = from - t.A;
        var u = Vector3.Dot(s, p) * inverse;
        if (u < 0 || u > 1)
            return null;
        var q = Vector3.Cross(s, ab);
        var v = Vector3.Dot(delta, q) * inverse;
        if (v < 0 || u + v > 1)
            return null;
        var share = Vector3.Dot(ac, q) * inverse;
        return share is >= 0 and <= 1 ? share : null;
    }

    // The point of triangle abc nearest p (Ericson, Real-Time Collision Detection, 5.1.5).
    private static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        var (ab, ac, ap) = (b - a, c - a, p - a);
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0 && d2 <= 0)
            return a;
        var bp = p - b;
        float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0 && d4 <= d3)
            return b;
        var vc = d1 * d4 - d3 * d2;
        if (vc <= 0 && d1 >= 0 && d3 <= 0)
            return a + ab * (d1 / (d1 - d3));
        var cp = p - c;
        float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0 && d5 <= d6)
            return c;
        var vb = d5 * d2 - d1 * d6;
        if (vb <= 0 && d2 >= 0 && d6 <= 0)
            return a + ac * (d2 / (d2 - d6));
        var va = d3 * d6 - d5 * d4;
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
            return b + (c - b) * ((d4 - d3) / (d4 - d3 + (d5 - d6)));
        var denom = 1 / (va + vb + vc);
        return a + ab * (vb * denom) + ac * (vc * denom);
    }
}
