using System.Numerics;
using HBHT.Core.Chunks;
using HBHT.Core.Physics;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Movement;

/// <summary>A floor at a spot: where it is, how far it leans from level, in degrees, and its surface's number.</summary>
public sealed record Floor(float Height, float Slope, int? Surface);

/// <summary>What there is to stand on at a spot of a map set.</summary>
/// <param name="Feet">Where something set down there has its feet, as a body is made or arrives (<see cref="Body.SetDown"/>), in the map set's coordinates; null for no ground.</param>
/// <param name="Rests">Where the player set down there comes to rest: the same place, or somewhere he slides or is pushed to. Null where he finds no rest.</param>
/// <param name="Floors">Every floor over the spot, the highest first, as a house has a roof and a room.</param>
public sealed record Stand(Vector3? Feet, Vector3? Rests, IReadOnlyList<Floor> Floors)
{
    /// <summary>How far he may settle and still be said to stand where he was put.</summary>
    private const float Settles = 0.5f;

    /// <summary>Whether someone can be put there and stay.</summary>
    public bool Holds => Feet is { } feet && Rests is { } rests && Vector2.Distance(new(feet.X, feet.Z), new(rests.X, rests.Z)) < Settles;
}

/// <summary>A way on foot from one place to another.</summary>
/// <param name="Way">The places it goes by, a few units apart, from the one to the other.</param>
/// <param name="Length">How far it is.</param>
public sealed record Walk(IReadOnlyList<Vector3> Way, float Length);

/// <summary>
/// The ground of a map set, for placing something on it with nothing drawn: the height under a point, whether someone can stand there, and whether the player can walk from one place to
/// another. It goes by the game's own collision and steps, in the chunks trek would have loaded about the place, as a new game loads them.
/// </summary>
/// <remarks>Not for more than one thread at a time. One may be kept while the plugins are the same.</remarks>
public sealed class Footing
{
    // How far above another a floor is to be one of its own.
    private const float Apart = 0.5f;

    // How a way between two places is looked for: how far to either side of the straight line, setting off from how many places and in how many ways. Near the line and roughly first, as
    // most are found so and going over the ground takes seconds, and then thoroughly: a way that's found is one he really ran, however he was sent.
    private static readonly (float Aside, float StartCell, int Ways)[] Searches = [(20, 4, 6), (60, 5, 8), (60, 2.5f, 12)];

    private readonly PluginSet _plugins;
    private readonly GameState _game;
    private readonly CollisionWorld _world = new();
    private readonly ChunkStreamer _chunks;

    public Footing(PluginSet plugins, MapSetRecord set)
    {
        (_plugins, Set) = (plugins, set);
        _game = GameState.NewGame(plugins);
        _chunks = new ChunkStreamer(plugins, _game, _world, set);
    }

    public MapSetRecord Set { get; }

    /// <summary>Where a place in a chunk is in the map set.</summary>
    public Vector3 At(ChunkRecord chunk, Vector3 local) => Set.Origin(chunk.Row, chunk.Column) + local;

    /// <summary>Which chunk a place is in, and where in it; null where there's no chunk.</summary>
    public (ChunkRecord Chunk, Vector3 Local)? ChunkAt(Vector3 at) => _chunks.ChunkAt(at) is { } chunk ? (chunk, at - Set.Origin(chunk.Row, chunk.Column)) : null;

    /// <summary>
    /// What there is to stand on under or over a place. With <paramref name="near"/>, the ground nearest that height is taken, as an npc's place is; with none, what's hit first from on
    /// high, as a teleporter with no height would be.
    /// </summary>
    /// <param name="radius">How wide the body is.</param>
    public Stand Under(Vector3 at, float? near = null, float radius = PlayerMotion.Radius)
    {
        _chunks.Update(at);
        var floors = FloorsAt(at);
        if (near is { } height && floors.Count > 0)
            near = floors.MinBy(f => MathF.Abs(f.Height - height))!.Height;
        var (ground, grounded) = Body.SetDown(_world, at, radius, null, near + radius);
        if (!grounded)
            return new Stand(null, null, floors);
        var feet = ground with { Y = ground.Y - radius };
        // The floor itself where the body touches a wall or the edge of something beside it first.
        var rests = Reach.RestFrom(_plugins, _game, _world, ground with { Y = feet.Y + PlayerMotion.Radius });
        return new Stand(feet, rests is { } r ? r with { Y = r.Y - PlayerMotion.Radius } : null, floors);
    }

    private List<Floor> FloorsAt(Vector3 at)
    {
        const float Highest = 400, Point = 0.001f;
        var floors = new List<Floor>();
        var from = at with { Y = Highest };
        while (SpherePhysics.SweepNearest(_world, from, at with { Y = -Highest }, Point, skipSeeThrough: true, minUp: 0.3f, out var point, out var normal))
        {
            floors.Add(new Floor(point.Y, MathF.Acos(Math.Clamp(normal.Y, -1, 1)) * 180 / MathF.PI, SpherePhysics.GroundSurface(_world, at with { Y = point.Y + 0.1f })));
            from = at with { Y = point.Y - Apart };
        }
        return floors;
    }

    /// <summary>
    /// The way the player walks from one place on the ground to another, or null where he can't without leaving a box about the two, or without a door, which the search doesn't go through.
    /// </summary>
    public Walk? Between(Vector3 from, Vector3 to)
    {
        foreach (var search in Searches)
        {
            if (Between(from, to, search.Aside, search.StartCell, search.Ways) is { } walk)
                return walk;
        }
        return null;
    }

    private Walk? Between(Vector3 from, Vector3 to, float aside, float startCell, int ways)
    {
        var around = new Vector3(aside, Searches[^1].Aside, aside);
        var reach = Reach.Explore(_plugins, Set, [(from, from.Y)], new Reach.Options(MovementMode.Modern, Ways: ways, StartCell: startCell, Within: (Vector3.Min(from, to) - around, Vector3.Max(from, to) + around), Edges: true),
            setsOff: at => FromLine(at, from, to) < aside);
        if (Nearest(reach, from) is not { } first || Nearest(reach, to) is not { } last)
            return null;
        var steps = reach.Edges.ToLookup(e => e.From, e => e.To);
        var (best, queue, by) = (new Dictionary<Reach.Cell, float> { [first] = 0 }, new PriorityQueue<Reach.Cell, float>([(first, 0)]), new Dictionary<Reach.Cell, Reach.Cell>());
        while (queue.TryDequeue(out var cell, out var far))
        {
            if (cell == last)
            {
                var way = new List<Vector3> { reach.Feet(cell) };
                for (var at = cell; by.TryGetValue(at, out var before); at = before)
                    way.Add(reach.Feet(before));
                way.Reverse();
                return new Walk(way, far);
            }
            if (far > best[cell])
                continue;
            foreach (var next in steps[cell])
            {
                var length = far + Vector3.Distance(reach.Feet(cell), reach.Feet(next));
                if (best.TryGetValue(next, out var known) && known <= length)
                    continue;
                (best[next], by[next]) = (length, cell);
                queue.Enqueue(next, length);
            }
        }
        return null;
    }

    /// <summary>How far across the ground a place is from the straight line between two.</summary>
    private static float FromLine(Vector3 at, Vector3 from, Vector3 to)
    {
        var (p, a, b) = (new Vector2(at.X, at.Z), new Vector2(from.X, from.Z), new Vector2(to.X, to.Z));
        var share = a == b ? 0 : Math.Clamp(Vector2.Dot(p - a, b - a) / (b - a).LengthSquared(), 0, 1);
        return Vector2.Distance(p, a + (b - a) * share);
    }

    // As near as he needs to be to talk to someone, or open something.
    private static Reach.Cell? Nearest(Reach reach, Vector3 at)
    {
        const float Within = 2.5f;
        var near = reach.Cells.Where(c => Vector3.Distance(reach.Feet(c), at) < Within).ToList();
        return near.Count == 0 ? null : near.MinBy(c => Vector3.Distance(reach.Feet(c), at));
    }
}
