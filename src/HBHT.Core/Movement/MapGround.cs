using System.Numerics;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Movement;

/// <summary>
/// The ground of a map set for whoever lays things out on it: the collision of as many chunks as are added, without a game, so that a question takes far less than a frame. It's what things are
/// dragged along (<see cref="MapDrag"/>) and where the game sets npcs and encounters down. <see cref="Footing"/> has the questions that need someone to walk.
/// </summary>
/// <remarks>Collision is as a new game has it, its gates shut. For one thread at a time.</remarks>
public sealed class MapGround(PluginSet plugins, MapSetRecord set)
{
    /// <summary>How upright a floor must face to be one, as bodies' shadows have it.</summary>
    private const float FloorUp = 0.3f;

    /// <summary>How far above another a floor is to be one of its own.</summary>
    internal const float Apart = 0.5f;

    private const float Highest = 400;

    private readonly CollisionWorld _world = new();
    // What collision each chunk was added with, so that only a chunk that has another is read again.
    private readonly Dictionary<ChunkKey, RecordId?> _added = [];
    // The floors alone, by the squares they're in, as dragging asks for the heights at hundreds of spots at each move of the mouse.
    private readonly Dictionary<(int X, int Z), List<CollisionWorld.Triangle>> _floors = [];
    private readonly List<CollisionWorld.Triangle> _near = [];
    private PluginSet _plugins = plugins;

    public MapSetRecord Set { get; private set; } = set;

    /// <summary>The collision of the chunks added.</summary>
    public CollisionWorld World => _world;

    /// <summary>Goes on over the plugins as an edit left them. A chunk whose collision is another, or that's gone, is to be added again.</summary>
    public void Follow(PluginSet plugins)
    {
        _plugins = plugins;
        Set = plugins.TryGet<MapSetRecord>(Set.Id) ?? Set;
        foreach (var (key, collision) in _added.ToList())
        {
            if (plugins.ChunkAt(key.MapSet, key.Row, key.Column) is { } chunk && chunk.Collision == collision)
                continue;
            _world.Remove(key);
            _added.Remove(key);
            foreach (var floors in _floors.Values)
                floors.RemoveAll(t => t.Part == key);
        }
    }

    /// <summary>Adds a chunk, where it isn't there yet.</summary>
    /// <param name="triangles">Its collision, for whoever has read it; else it's read.</param>
    public void Add(ChunkRecord chunk, IReadOnlyList<CollisionTriangle>? triangles = null)
    {
        if (!_added.TryAdd(ChunkKey.Of(chunk), chunk.Collision))
            return;
        triangles ??= CollisionMesh.For(_plugins, chunk);
        if (triangles is not { Count: > 0 })
            return;
        var (key, origin) = (ChunkKey.Of(chunk), Set.Origin(chunk.Row, chunk.Column));
        _world.Add(key, triangles, origin);
        foreach (var t in triangles)
        {
            var normal = Vector3.Cross(t.B - t.A, t.C - t.A);
            if (normal.Length() < 1e-6f || t.Flags.HasFlag(CollisionFlags.SeeThrough) || Vector3.Normalize(normal) is not { Y: >= FloorUp } up)
                continue;
            var floor = new CollisionWorld.Triangle(t.A + origin, t.B + origin, t.C + origin, up, t.Surface, t.Flags, t.Role, t.Target, key);
            var (least, most) = (Vector3.Min(floor.A, Vector3.Min(floor.B, floor.C)), Vector3.Max(floor.A, Vector3.Max(floor.B, floor.C)));
            for (var x = SquareOf(least.X); x <= SquareOf(most.X); x++)
            {
                for (var z = SquareOf(least.Z); z <= SquareOf(most.Z); z++)
                {
                    if (!_floors.TryGetValue((x, z), out var square))
                        _floors[(x, z)] = square = [];
                    square.Add(floor);
                }
            }
        }
    }

    private static int SquareOf(float at) => (int)MathF.Floor(at / 5);

    /// <summary>Adds the chunks trek has loaded about a place: its own and the eight around it.</summary>
    public void AddAbout(Vector3 at)
    {
        var (row, column) = CellAt(at);
        for (var r = row - 1; r <= row + 1; r++)
        {
            for (var c = column - 1; c <= column + 1; c++)
            {
                if (!_added.ContainsKey(new ChunkKey(Set.Id, r, c)) && _plugins.ChunkAt(Set.Id, r, c) is { } chunk)
                    Add(chunk);
            }
        }
    }

    private (int Row, int Column) CellAt(Vector3 at) => ((int)MathF.Floor(at.X / Set.CellSize), (int)MathF.Floor(at.Z / Set.CellSize));

    /// <summary>The chunk a place is in, or null where there's none.</summary>
    public ChunkRecord? ChunkAt(Vector3 at) => CellAt(at) is var (row, column) ? _plugins.ChunkAt(Set.Id, row, column) : null;

    /// <summary>Every floor over a place, the highest first, as a house has a roof and a room.</summary>
    public IReadOnlyList<Floor> FloorsAt(Vector3 at)
    {
        AddAbout(at);
        return FloorsAt(_world, at);
    }

    internal static List<Floor> FloorsAt(CollisionWorld world, Vector3 at)
    {
        const float Point = 0.001f;
        var floors = new List<Floor>();
        var from = at with { Y = Highest };
        while (SpherePhysics.SweepNearest(world, from, at with { Y = -Highest }, Point, skipSeeThrough: true, FloorUp, out var point, out var normal))
        {
            floors.Add(new Floor(point.Y, MathF.Acos(Math.Clamp(normal.Y, -1, 1)) * 180 / MathF.PI, SpherePhysics.GroundSurface(world, at with { Y = point.Y + 0.1f })));
            from = at with { Y = point.Y - Apart };
        }
        return floors;
    }

    /// <summary>The floor something at a place is on or over: the highest that isn't above it, or where it's under them all, the lowest. Null where there's none.</summary>
    public float? FloorUnder(Vector3 at)
    {
        AddAbout(at);
        var heights = Heights(at.X, at.Z);
        // A thing is as often placed a little into its floor as on it.
        return heights.Where(h => h <= at.Y + Apart).Select(h => (float?)h).Max() ?? heights.Select(h => (float?)h).Min();
    }

    /// <summary>
    /// Where the game first has an npc or an encounter, its feet and not its sphere's middle: its body made at its place and set down, as trek makes one as its chunk loads
    /// (<see cref="Body.Spawn"/>, docs/systems/wanderers.md#bodies-as-their-chunk-loads).
    /// </summary>
    /// <param name="at">Its place in the map set.</param>
    /// <returns>Its feet, and whether there was ground for them. With none it's where it was put, and the game has it fall.</returns>
    public (Vector3 Feet, bool Grounded) Stands(Vector3 at, EntityBody look)
    {
        AddAbout(at);
        // What the game rolls to try a little to the side with, where it misses, it has a stream for. Any will do here, if it's the same each time.
        var (centre, grounded) = Body.SetDown(_world, at, look.Radius, new Lcg(0), at.Y);
        return grounded ? (centre with { Y = centre.Y - look.Radius }, true) : (at, false);
    }

    /// <summary>The heights of the floors at a place, in no order.</summary>
    public IReadOnlyList<float> HeightsAt(Vector3 at)
    {
        AddAbout(at);
        return Heights(at.X, at.Z);
    }

    // The same triangles as FloorsAt's, found quicker, and where they meet too, which its sweep can fall between.
    private List<float> Heights(float x, float z)
    {
        var heights = new List<float>();
        foreach (var t in _floors.GetValueOrDefault((SquareOf(x), SquareOf(z))) ?? [])
        {
            if (HeightOn(t, x, z) is { } y)
                heights.Add(y);
        }
        return heights;
    }

    private static float? HeightOn(in CollisionWorld.Triangle t, float x, float z)
    {
        // Where two triangles meet neither may have the spot, by rounding.
        const float Rounding = 1e-3f;
        var (ab, ac, ap) = (new Vector2(t.B.X - t.A.X, t.B.Z - t.A.Z), new Vector2(t.C.X - t.A.X, t.C.Z - t.A.Z), new Vector2(x - t.A.X, z - t.A.Z));
        var area = ab.X * ac.Y - ab.Y * ac.X;
        if (MathF.Abs(area) < 1e-9f)
            return null;
        var (u, v) = ((ap.X * ac.Y - ap.Y * ac.X) / area, (ab.X * ap.Y - ab.Y * ap.X) / area);
        return u < -Rounding || v < -Rounding || u + v > 1 + Rounding ? null : t.A.Y + u * (t.B.Y - t.A.Y) + v * (t.C.Y - t.A.Y);
    }

    /// <summary>
    /// The height of the floor that's the same one as at <paramref name="from"/>, going straight to another spot: up and down its slopes and steps, and over its holes and gaps at the height it had.
    /// </summary>
    /// <returns>The height there, and whether there's floor there at that height rather than a hole, a wall's top or a drop.</returns>
    public (float Height, bool IsFloor) Follow(Vector3 from, float x, float z)
    {
        var (dx, dz) = (x - from.X, z - from.Z);
        var strides = Math.Clamp((int)MathF.Ceiling(MathF.Sqrt(dx * dx + dz * dz) / Stride), 1, 2000);
        var (height, found) = (from.Y, false);
        for (var i = 1; i <= strides; i++)
        {
            var share = i / (float)strides;
            var floors = Heights(from.X + dx * share, from.Z + dz * share).Where(f => MathF.Abs(f - height) < Step).ToList();
            found = floors.Count > 0;
            // Up onto what stands on the floor, as steps do, where that's no more than a step, and else on what's most like where it was.
            var last = height;
            if (found)
                height = floors.Where(f => MathF.Abs(f - last) < Rise).Select(f => (float?)f).Max() ?? floors.MinBy(f => MathF.Abs(f - last));
        }
        return (height, found);
    }

    // As far as a step is told from another floor, in as short a stride as a step's deep: a slope as steep as a floor may be climbs less than that.
    private const float Stride = 0.5f, Step = 1.75f, Rise = 0.75f;

    /// <summary>Whether going straight to a place over slopes, steps and gaps can come out there, where there's more than one way: up the steps that stand on a floor, or along it.</summary>
    private bool Leads(Vector3 from, Vector3 to)
    {
        var strides = Math.Clamp((int)MathF.Ceiling(Vector2.Distance(new(from.X, from.Z), new(to.X, to.Z)) / Stride), 1, 2000);
        List<float> on = [from.Y];
        var floors = on;
        for (var i = 1; i <= strides; i++)
        {
            var share = i / (float)strides;
            floors = [.. Heights(from.X + (to.X - from.X) * share, from.Z + (to.Z - from.Z) * share).Where(h => on.Any(o => MathF.Abs(h - o) < Step))];
            if (floors.Count > 0)
                on = floors;
        }
        return floors.Any(h => MathF.Abs(h - to.Y) < 0.05f);
    }

    /// <summary>
    /// The place on the ground that's pointed at, for something that's dragged from another: on the floor it's on, wherever the line goes through that, whatever is in front of it, as under a bridge or in
    /// a room with another over it; else on the floor that's seen, as from a bridge down to the river or up onto a ledge. Null where that's neither: at a wall, the sky, or a hole.
    /// </summary>
    /// <param name="from">Where it's dragged from, on its floor.</param>
    /// <param name="eye">Where it's looked at from.</param>
    /// <param name="way">The way to what's pointed at, of any length.</param>
    public Vector3? Pointed(Vector3 from, Vector3 eye, Vector3 way)
    {
        const float Furthest = 3000;
        way = Vector3.Normalize(way);
        // No further than where it's under everything.
        var far = way.Y < -1e-4f ? Math.Min(Furthest, (eye.Y + Highest) / -way.Y) : Furthest;
        var to = eye + way * far;
        _world.Along(new Vector2(eye.X, eye.Z), new Vector2(to.X, to.Z), 0.01f, _near);
        var (floors, seen, seenAt) = (new List<(float Far, Vector3 At)>(), false, float.MaxValue);
        foreach (var t in _near)
        {
            if (t.Has(CollisionFlags.SeeThrough) || Meets(t, eye, way) is not { } distance || distance > far)
                continue;
            var isFloor = t.Normal.Y >= FloorUp;
            if (isFloor)
                floors.Add((distance, eye + way * distance));
            // What faces away isn't drawn: it's the ceiling that a room is looked into through.
            if (Vector3.Dot(way, t.Normal) < 0 && distance < seenAt)
                (seen, seenAt) = (isFloor, distance);
        }
        floors.Sort((a, b) => a.Far.CompareTo(b.Far));
        foreach (var (_, at) in floors)
        {
            if (Leads(from, at))
                return at;
        }
        return seen ? eye + way * seenAt : null;
    }

    /// <summary>How far along a line it meets a triangle, from either side (Möller–Trumbore).</summary>
    private static float? Meets(in CollisionWorld.Triangle t, Vector3 from, Vector3 way)
    {
        var (ab, ac) = (t.B - t.A, t.C - t.A);
        var p = Vector3.Cross(way, ac);
        var det = Vector3.Dot(ab, p);
        if (MathF.Abs(det) < 1e-9f)
            return null;
        var s = from - t.A;
        var u = Vector3.Dot(s, p) / det;
        if (u is < -1e-5f or > 1 + 1e-5f)
            return null;
        var q = Vector3.Cross(s, ab);
        var v = Vector3.Dot(way, q) / det;
        if (v < -1e-5f || u + v > 1 + 1e-5f)
            return null;
        return Vector3.Dot(ac, q) / det is > 0 and var distance ? distance : null;
    }
}
