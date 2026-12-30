using System.Numerics;
using HBHT.Core.Chunks;
using HBHT.Core.MapObjects;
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
/// <remarks>
/// Collision is as a new game has it, its gates shut, with the scene objects that block the way (<see cref="SceneObject.Blocks"/>) and are there with no flags set. For one thread at a time.
/// </remarks>
public sealed class MapGround(PluginSet plugins, MapSetRecord set)
{
    /// <summary>How upright a floor must face to be one, as bodies' shadows have it.</summary>
    private const float FloorUp = 0.3f;

    /// <summary>How far above another a floor is to be one of its own.</summary>
    internal const float Apart = 0.5f;

    private const float Highest = 400;

    private readonly CollisionWorld _world = new();
    // What each chunk was added as, so that only a chunk that has another collision is read again.
    private readonly Dictionary<ChunkKey, ChunkRecord> _added = [];
    // The scene objects that block the way, of the chunks with any, apart from the chunks' own collision so that some can be left out of a question.
    private readonly Dictionary<ChunkKey, List<Solid>> _solids = [];
    // The floors alone, by the squares they're in, as dragging asks for the heights at hundreds of spots at each move of the mouse.
    private readonly Dictionary<(int X, int Z), List<CollisionWorld.Triangle>> _floors = [];
    private readonly List<CollisionWorld.Triangle> _near = [];
    private PluginSet _plugins = plugins;

    /// <summary>A scene object that blocks the way: its triangles in the map set, and the box round them.</summary>
    private sealed record Solid(SolidObject Of, CollisionWorld.Triangle[] Triangles, Vector3 Least, Vector3 Most);

    public MapSetRecord Set { get; private set; } = set;

    /// <summary>The collision of the chunks added.</summary>
    public CollisionWorld World => _world;

    /// <summary>
    /// Goes on over the plugins as an edit left them. A chunk whose collision is another, or that's gone, is to be added again. One whose scene objects that block the way have changed, or their
    /// files, has those taken again and nothing else read.
    /// </summary>
    /// <returns>The chunks whose scene objects changed what's solid.</returns>
    public IReadOnlyList<ChunkKey> Follow(PluginSet plugins)
    {
        var changed = new List<ChunkKey>();
        _plugins = plugins;
        Set = plugins.TryGet<MapSetRecord>(Set.Id) ?? Set;
        foreach (var (key, was) in _added.ToList())
        {
            if (plugins.ChunkAt(key.MapSet, key.Row, key.Column) is { } chunk && chunk.Collision == was.Collision)
            {
                // The same record can have a model whose file has changed.
                if (ReferenceEquals(chunk, was) && !chunk.Objects.Any(o => o is SceneObject { Blocks: true }))
                    continue;
                _added[key] = chunk;
                if (TakeSolids(key, chunk))
                    changed.Add(key);
                continue;
            }
            if (_solids.Remove(key))
                changed.Add(key);
            _world.Remove(key);
            _added.Remove(key);
            foreach (var floors in _floors.Values)
                floors.RemoveAll(t => t.Part == key);
        }
        changed.AddRange(Open().Except(changed));
        return changed;
    }

    /// <summary>Has the way open where the openings of the chunks added are, those there with no flags set. The floors that are dragged along are the chunks' whole ones, as an opening leaves its floor.</summary>
    private IReadOnlyList<ChunkKey> Open() => _world.Open([.. _added.Values.OrderBy(c => c.Row).ThenBy(c => c.Column)
        .SelectMany(c => OpeningBox.In(c, o => MapObjectPresence.There(o, _ => false)).Select(b => b.Moved(Set.Origin(c.Row, c.Column))))]);

    /// <summary>Has a chunk's scene objects that block the way as they are now. Returns whether that's otherwise than before.</summary>
    private bool TakeSolids(ChunkKey key, ChunkRecord chunk)
    {
        var now = SolidObjects.AsPlaced(_plugins, chunk).Where(s => s.IsThere).ToList();
        var before = _solids.GetValueOrDefault(key) ?? [];
        if (now.Count == before.Count && now.Zip(before).All(p => p.First.IsLike(p.Second.Of)))
            return false;
        var origin = Set.Origin(chunk.Row, chunk.Column);
        var solids = new List<Solid>();
        var all = new List<CollisionTriangle>();
        foreach (var solid in now)
        {
            var (least, most) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            var its = new List<CollisionWorld.Triangle>();
            foreach (var t in solid.Triangles())
            {
                all.Add(t);
                if (InMap(t, origin, key) is not { } placed)
                    continue;
                its.Add(placed);
                least = Vector3.Min(least, Vector3.Min(placed.A, Vector3.Min(placed.B, placed.C)));
                most = Vector3.Max(most, Vector3.Max(placed.A, Vector3.Max(placed.B, placed.C)));
            }
            solids.Add(new Solid(solid, [.. its], least, most));
        }
        if (solids.Count > 0)
            _solids[key] = solids;
        else
            _solids.Remove(key);
        _world.Place(key, all, origin);
        return true;
    }

    /// <summary>A triangle where its chunk is, or null for one with no area.</summary>
    private static CollisionWorld.Triangle? InMap(in CollisionTriangle t, Vector3 origin, ChunkKey key)
    {
        var normal = Vector3.Cross(t.B - t.A, t.C - t.A);
        return normal.Length() < 1e-6f ? null : new(t.A + origin, t.B + origin, t.C + origin, Vector3.Normalize(normal), t.Surface, t.Flags, t.Role, t.Target, key);
    }

    /// <summary>Adds a chunk, where it isn't there yet.</summary>
    /// <param name="triangles">Its collision, for whoever has read it; else it's read.</param>
    public void Add(ChunkRecord chunk, IReadOnlyList<CollisionTriangle>? triangles = null)
    {
        var (key, origin) = (ChunkKey.Of(chunk), Set.Origin(chunk.Row, chunk.Column));
        if (!_added.TryAdd(key, chunk))
            return;
        triangles ??= CollisionMesh.For(_plugins, chunk);
        if (triangles.Count > 0)
            _world.Add(key, triangles, origin);
        TakeSolids(key, chunk);
        if (_world.HasOpenings || chunk.Objects.Any(o => o is OpeningObject))
            Open();
        foreach (var t in triangles)
        {
            if (t.Flags.HasFlag(CollisionFlags.SeeThrough) || InMap(t, origin, key) is not { Normal.Y: >= FloorUp } floor)
                continue;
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
    /// <param name="but">Map objects to leave out, as what's placed there: a hut doesn't stand on its own floor.</param>
    public float? FloorUnder(Vector3 at, IReadOnlySet<RecordId>? but = null)
    {
        AddAbout(at);
        var heights = Heights(at.X, at.Z, but);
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
    /// <param name="but">Map objects to leave out.</param>
    public IReadOnlyList<float> HeightsAt(Vector3 at, IReadOnlySet<RecordId>? but = null)
    {
        AddAbout(at);
        return Heights(at.X, at.Z, but);
    }

    /// <summary>How steep the floor nearest to a place's height is there, in degrees, or 0 where there's none.</summary>
    /// <param name="but">Map objects to leave out.</param>
    public float SlopeAt(Vector3 at, IReadOnlySet<RecordId>? but = null)
    {
        AddAbout(at);
        var (nearest, up) = (float.MaxValue, 1f);
        foreach (var t in FloorsOver(at.X, at.Z, but))
        {
            if (HeightOn(t, at.X, at.Z) is { } y && MathF.Abs(y - at.Y) < nearest)
                (nearest, up) = (MathF.Abs(y - at.Y), t.Normal.Y);
        }
        return MathF.Acos(Math.Clamp(up, -1, 1)) * 180 / MathF.PI;
    }

    // The same triangles as FloorsAt's, found quicker, and where they meet too, which its sweep can fall between.
    private List<float> Heights(float x, float z, IReadOnlySet<RecordId>? but)
    {
        var heights = new List<float>();
        foreach (var t in FloorsOver(x, z, but))
        {
            if (HeightOn(t, x, z) is { } y)
                heights.Add(y);
        }
        return heights;
    }

    /// <summary>The floors that may be over a spot: the chunks', and those of the scene objects that block the way.</summary>
    private List<CollisionWorld.Triangle> FloorsOver(float x, float z, IReadOnlySet<RecordId>? but)
    {
        var floors = _floors.GetValueOrDefault((SquareOf(x), SquareOf(z))) ?? None;
        if (_solids.Count == 0)
            return floors;
        List<CollisionWorld.Triangle>? all = null;
        foreach (var solid in Solids(but))
        {
            if (x < solid.Least.X || x > solid.Most.X || z < solid.Least.Z || z > solid.Most.Z)
                continue;
            (all ??= [.. floors]).AddRange(solid.Triangles.Where(t => t.Normal.Y >= FloorUp));
        }
        return all ?? floors;
    }

    /// <summary>The floors with any of their box over a rectangle of the ground, each once, of the chunks added.</summary>
    internal IEnumerable<CollisionWorld.Triangle> FloorsIn(Vector2 least, Vector2 most)
    {
        var floors = new HashSet<CollisionWorld.Triangle>();
        for (var x = SquareOf(least.X); x <= SquareOf(most.X); x++)
        {
            for (var z = SquareOf(least.Y); z <= SquareOf(most.Y); z++)
                floors.UnionWith(_floors.GetValueOrDefault((x, z)) ?? None);
        }
        return floors.Concat(Solids(null).SelectMany(s => s.Triangles).Where(t => t.Normal.Y >= FloorUp)).Where(t =>
            MathF.Max(t.A.X, MathF.Max(t.B.X, t.C.X)) > least.X && MathF.Min(t.A.X, MathF.Min(t.B.X, t.C.X)) < most.X
            && MathF.Max(t.A.Z, MathF.Max(t.B.Z, t.C.Z)) > least.Y && MathF.Min(t.A.Z, MathF.Min(t.B.Z, t.C.Z)) < most.Y);
    }

    private static readonly List<CollisionWorld.Triangle> None = [];

    private IEnumerable<Solid> Solids(IReadOnlySet<RecordId>? but) => _solids.Values.SelectMany(s => s).Where(s => but?.Contains(s.Of.Id) != true);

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
    /// <param name="but">Map objects to leave out, as what's dragged.</param>
    public (float Height, bool IsFloor) Follow(Vector3 from, float x, float z, IReadOnlySet<RecordId>? but = null)
    {
        var (dx, dz) = (x - from.X, z - from.Z);
        var strides = Math.Clamp((int)MathF.Ceiling(MathF.Sqrt(dx * dx + dz * dz) / Stride), 1, 2000);
        var (height, found) = (from.Y, false);
        for (var i = 1; i <= strides; i++)
        {
            var share = i / (float)strides;
            var floors = Heights(from.X + dx * share, from.Z + dz * share, but).Where(f => MathF.Abs(f - height) < Step).ToList();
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
    private bool Leads(Vector3 from, Vector3 to, IReadOnlySet<RecordId>? but)
    {
        var strides = Math.Clamp((int)MathF.Ceiling(Vector2.Distance(new(from.X, from.Z), new(to.X, to.Z)) / Stride), 1, 2000);
        List<float> on = [from.Y];
        var floors = on;
        for (var i = 1; i <= strides; i++)
        {
            var share = i / (float)strides;
            floors = [.. Heights(from.X + (to.X - from.X) * share, from.Z + (to.Z - from.Z) * share, but).Where(h => on.Any(o => MathF.Abs(h - o) < Step))];
            if (floors.Count > 0)
                on = floors;
        }
        return floors.Any(h => MathF.Abs(h - to.Y) < 0.05f);
    }

    /// <summary>
    /// The place on the ground that's pointed at, for something that's dragged from another: on the floor it's on, wherever the line goes through that, whatever is in front of it, as under a bridge or in
    /// a room with another over it; else on the floor that's seen, as from a bridge down to the river or up onto a ledge or a solid platform. Null where that's neither: at a wall, the sky, or a hole.
    /// </summary>
    /// <param name="from">Where it's dragged from, on its floor.</param>
    /// <param name="eye">Where it's looked at from.</param>
    /// <param name="way">The way to what's pointed at, of any length.</param>
    /// <param name="but">Map objects to leave out, as what's dragged.</param>
    public Vector3? Pointed(Vector3 from, Vector3 eye, Vector3 way, IReadOnlySet<RecordId>? but = null)
    {
        const float Furthest = 3000;
        way = Vector3.Normalize(way);
        // No further than where it's under everything.
        var far = way.Y < -1e-4f ? Math.Min(Furthest, (eye.Y + Highest) / -way.Y) : Furthest;
        var to = eye + way * far;
        _world.Along(new Vector2(eye.X, eye.Z), new Vector2(to.X, to.Z), 0.01f, _near);
        var (floors, seen, seenAt) = (new List<(float Far, Vector3 At)>(), false, float.MaxValue);
        if (_solids.Count > 0)
        {
            // The world has the scene objects' triangles among the rest, but not whose each is.
            _near.RemoveAll(t => t.Placed);
            foreach (var solid in Solids(but))
            {
                if (Crosses(solid, eye, to - eye))
                    _near.AddRange(solid.Triangles);
            }
        }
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
        var isIn = IsIn(from, but);
        foreach (var (_, at) in floors)
        {
            if ((isIn || !IsIn(at, but)) && Leads(from, at, but))
                return at;
        }
        return seen ? eye + way * seenAt : null;
    }

    /// <summary>
    /// Whether a place is inside a scene object that blocks the way, with no room for anyone: the ground that a platform or a crate stands on. Over it there's then the back of a face, which a ceiling
    /// or the underside of a bridge isn't.
    /// </summary>
    private bool IsIn(Vector3 at, IReadOnlySet<RecordId>? but)
    {
        // Less than any room has, and more than a person's height.
        const float Room = 2.5f;
        if (_solids.Count == 0)
            return false;
        var from = at with { Y = at.Y + 0.05f };
        foreach (var solid in Solids(but))
        {
            if (!Crosses(solid, from, Vector3.UnitY * Room))
                continue;
            var (nearest, isBack) = (Room, false);
            foreach (var t in solid.Triangles)
            {
                if (Meets(t, from, Vector3.UnitY) is { } over && over < nearest)
                    (nearest, isBack) = (over, t.Normal.Y > 0);
            }
            if (isBack)
                return true;
        }
        return false;
    }

    /// <summary>Whether a line goes through the box round a scene object.</summary>
    private static bool Crosses(Solid solid, Vector3 from, Vector3 by)
    {
        var (near, far) = (0f, 1f);
        for (var i = 0; i < 3; i++)
        {
            var (least, most) = (solid.Least[i] - 0.01f, solid.Most[i] + 0.01f);
            if (MathF.Abs(by[i]) < 1e-9f)
            {
                if (from[i] < least || from[i] > most)
                    return false;
                continue;
            }
            var (a, b) = ((least - from[i]) / by[i], (most - from[i]) / by[i]);
            (near, far) = (MathF.Max(near, MathF.Min(a, b)), MathF.Min(far, MathF.Max(a, b)));
        }
        return near <= far;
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
