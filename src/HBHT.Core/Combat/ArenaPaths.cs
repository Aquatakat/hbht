using System.Numerics;

namespace HBHT.Core.Combat;

/// <summary>A body in a walker's way: where it stands, in the arena chunk's own coordinates across the ground, and how wide it is.</summary>
/// <param name="Radius">Its scaled radius, which bodies push each other apart by (<see cref="Movement.Crowd"/>).</param>
public readonly record struct Standing(Vector2 At, float Radius);

/// <summary>Who wants a way, and past what. Every place is in the arena chunk's own coordinates across the ground.</summary>
/// <param name="From">Where it stands.</param>
/// <param name="Radius">Its collision sphere's radius, unscaled, which walls stop.</param>
/// <param name="Size">Its scaled radius, which other bodies are pushed by.</param>
/// <param name="Bodies">
/// Everyone it must go round: the living, and the places others have chosen to end at. The one it goes to attack is among them.
/// </param>
/// <param name="Cost">
/// What a unit of the way costs at a place over its length, or null for nothing: 1 there makes it twice as long to the finder. Never
/// under 0. It's asked of many places, so it should be quick, and must give the same each time.
/// </param>
public sealed record Walker(Vector2 From, float Radius, float Size, IReadOnlyList<Standing> Bodies, Func<Vector2, float>? Cost = null);

/// <summary>A way to walk: points to run through one after another, from where the walker stands.</summary>
/// <param name="Points">The points, the first where it stands and the last where it ends.</param>
/// <param name="Arrives">Whether it gets to what was asked for, rather than as near as it could.</param>
public sealed record Way(IReadOnlyList<Vector2> Points, bool Arrives)
{
    /// <summary>Where it ends.</summary>
    public Vector2 End => Points[^1];

    /// <summary>How long it is.</summary>
    public float Length
    {
        get
        {
            var length = 0f;
            for (var i = 1; i < Points.Count; i++)
                length += Vector2.Distance(Points[i - 1], Points[i]);
            return length;
        }
    }

    /// <summary>
    /// The way as far as it stays within <paramref name="radius"/> of <paramref name="centre"/>, ending where it first leaves, or all of
    /// it: a turn's leg of a longer way. It must begin within; one that doesn't ends where it stands.
    /// </summary>
    public Way Within(Vector2 centre, float radius) => Until(centre, radius, leaving: true);

    /// <summary>The way as far as where it first comes within <paramref name="radius"/> of <paramref name="centre"/>, or all of it: an aura's edge.</summary>
    public Way Outside(Vector2 centre, float radius) => Until(centre, radius, leaving: false);

    private Way Until(Vector2 centre, float radius, bool leaving)
    {
        for (var i = 1; i < Points.Count; i++)
        {
            if (Vector2.Distance(Points[i], centre) > radius != leaving)
                continue;
            var (a, b) = (Points[i - 1] - centre, Points[i] - centre);
            var e = b - a;
            // |a + t e| = radius, the crossing on the way out or in.
            var (qa, qb, qc) = (e.LengthSquared(), Vector2.Dot(a, e), a.LengthSquared() - radius * radius);
            var root = MathF.Sqrt(MathF.Max(0, qb * qb - qa * qc));
            var t = qa > 0 ? Math.Clamp((-qb + (leaving ? root : -root)) / qa, 0, 1) : 0;
            return new Way([.. Points.Take(i), Points[i - 1] + (Points[i] - Points[i - 1]) * t], false);
        }
        return this;
    }
}

/// <summary>
/// Finds a body's way across an arena, round its walls and everyone standing in it. The port's own, for the enhanced battle AI, whose
/// walks it plans and whose choices it can weigh. docs/systems/combat-paths.md.
/// </summary>
/// <remarks>
/// It searches the floor's lattice (<see cref="ArenaFloor"/>) for the least cost, pulls what it finds straight wherever nothing is lost
/// by it, and then bends the corners into curves (<see cref="Bend"/>). It draws on no random stream and the same question always has
/// the same answer. One belongs to one battle and thread; the floor under it may be shared.
/// </remarks>
public sealed class ArenaPaths(ArenaFloor floor)
{
    /// <summary>How much room it leaves past a wall or a body, for what running and turning stray from the way.</summary>
    public const float Room = 0.1f;

    /// <summary>How far past its <see cref="Room"/> it would rather keep, and what the nearest costs: a person doesn't brush by where there's space.</summary>
    private const float Berth = 0.5f, BerthCost = 0.5f;

    /// <summary>How fast the room it leaves grows back, for each unit walked, from where it stands closer than that already.</summary>
    private const float Loosening = 0.25f;

    /// <summary>How much farther than straight there a way may be: twice as far and this. Past it, the nearest it found stands.</summary>
    private const float Detour = 40;

    /// <summary>How far from a place that's taken another is looked for in its stead.</summary>
    private const float Beside = 4;

    /// <summary>The cost of ending a unit away from the side it would rather come at its target from (<see cref="ToReach"/>).</summary>
    private const float SideCost = 0.5f;

    /// <summary>The units between the points a way is bent at, and how many times over.</summary>
    private const float BendStep = 0.5f;
    private const int BendPasses = 80;

    /// <summary>The farthest apart a finished way's points are, and how far a straight between two may leave the curve.</summary>
    private const float LongestStride = 1.5f, Flatness = 0.03f;

    private static readonly (int X, int Z, float Length)[] Neighbours =
    [
        (0, -1, 1), (1, 0, 1), (0, 1, 1), (-1, 0, 1), (1, -1, MathF.Sqrt(2)), (1, 1, MathF.Sqrt(2)), (-1, 1, MathF.Sqrt(2)), (-1, -1, MathF.Sqrt(2)),
    ];

    private readonly ArenaFloor _floor = floor;

    // What the search now going knows of each point: its cost so far, the point before it, and what a unit there costs (not a number
    // where the walker can't stand). They hold for it where the point's mark is the search's.
    private readonly float[] _costs = new float[floor.Width * floor.Depth];
    private readonly float[] _rates = new float[floor.Width * floor.Depth];
    private readonly int[] _before = new int[floor.Width * floor.Depth];
    private readonly int[] _marks = new int[floor.Width * floor.Depth];
    private int _mark;
    private readonly PriorityQueue<int, float> _open = new();

    // The walker of the search now going, with how near each body and the walls are to where it stands.
    private Walker _walker = null!;
    private float[] _apart = [];
    private float _clear;

    /// <summary>A point's <see cref="_before"/> where the way begins.</summary>
    private const int Start = -1;

    /// <summary>The floor it finds ways over.</summary>
    public ArenaFloor Floor => _floor;

    /// <summary>
    /// The way to a place, or if it's taken or can't be stood on, to the nearest to it that can be got to. Null where the walker can't
    /// go anywhere at all.
    /// </summary>
    public Way? To(Walker walker, Vector2 place)
    {
        Begin(walker);
        var arrives = Stands(place);
        var goal = arrives ? place : BesideOf(place) ?? place;
        return Find(goal, p => Vector2.Distance(p, goal), p => Vector2.DistanceSquared(p, goal) <= ArenaFloor.Step * ArenaFloor.Step && Straight(p, goal) is not null,
            null, arrives ? place : null, arrives);
    }

    /// <summary>
    /// The way to anywhere within <paramref name="within"/> of a target with nothing between, centre to centre, or as near as can be got
    /// to: the least walk, or near <paramref name="side"/> if that's not much farther. The target should be among the walker's bodies.
    /// </summary>
    public Way? ToReach(Walker walker, Vector2 target, float within, Vector2? side = null)
    {
        Begin(walker);
        return Find(target, p => MathF.Max(0, Vector2.Distance(p, target) - within), p => Vector2.Distance(p, target) <= within && Open(p, target),
            side is { } s ? p => Vector2.Distance(p, s) * SideCost : null, null, true);
    }

    /// <summary>Everywhere the walker can get to without leaving the circle of <paramref name="radius"/> about <paramref name="centre"/>, with the cost of each.</summary>
    public Reachable Reaches(Walker walker, Vector2 centre, float radius)
    {
        Begin(walker);
        var found = new List<(Vector2 At, float Cost, int Before)>();
        var places = new Dictionary<int, int>();
        Seed(_ => 0);
        while (_open.TryDequeue(out var point, out var cost))
        {
            if (cost > _costs[point] || places.ContainsKey(point))
                continue;
            var at = _floor.At(point);
            if (Vector2.Distance(at, centre) > radius)
                continue;
            places.Add(point, found.Count);
            found.Add((at, cost, _before[point] == Start ? Start : places[_before[point]]));
            Spread(point, _ => 0);
        }
        return new Reachable(this, walker, found, places);
    }

    /// <summary>The way back along a <see cref="Reachable"/>'s places, straightened and bent.</summary>
    internal Way Finish(Walker walker, List<Vector2> points, bool arrives)
    {
        Begin(walker);
        return new Way(Thin(Bend(Pull(points))), arrives);
    }

    private void Begin(Walker walker)
    {
        _walker = walker;
        _mark++;
        _open.Clear();
        _apart = [.. walker.Bodies.Select(b => Vector2.Distance(b.At, walker.From))];
        _clear = _floor.ClearAt(walker.From);
    }

    /// <summary>
    /// A* over the lattice from where the walker stands, by the least a point still has to go, to the first point that will do; or with a
    /// last cost, the least of them all. Then the way there, on to <paramref name="last"/> itself if it's given.
    /// </summary>
    private Way? Find(Vector2 goal, Func<Vector2, float> toGo, Func<Vector2, bool> there, Func<Vector2, float>? ending, Vector2? last, bool arrives)
    {
        var farthest = Detour + 2 * toGo(_walker.From);
        if (!(ending is null && there(_walker.From)) || last is not null && last != _walker.From)
            Seed(toGo);
        var (end, best) = (Start, float.MaxValue);
        var (near, nearest) = (Start, toGo(_walker.From));
        if (there(_walker.From) && last is null)
            best = ending?.Invoke(_walker.From) ?? 0;
        while (_open.TryDequeue(out var point, out var least))
        {
            if (least >= best || least > farthest)
                break;
            var at = _floor.At(point);
            var left = toGo(at);
            if (least > _costs[point] + left + 1e-3f)
                continue;
            if (left < nearest)
                (near, nearest) = (point, left);
            if (there(at))
            {
                var cost = _costs[point] + (ending?.Invoke(at) ?? 0);
                if (cost < best)
                    (end, best) = (point, cost);
                if (ending is null)
                    break;
            }
            Spread(point, toGo);
        }
        var found = best < float.MaxValue;
        if (!found)
            end = near;
        var points = new List<Vector2>();
        for (var p = end; p != Start; p = _before[p])
            points.Add(_floor.At(p));
        points.Add(_walker.From);
        points.Reverse();
        if (found && last is { } on && points[^1] != on)
            points.Add(on);
        if (points.Count == 1)
            return found ? new Way([_walker.From], arrives) : null;
        return new Way(Thin(Bend(Pull(points))), found && arrives);
    }

    /// <summary>Opens the lattice's points about where the walker stands, the nearest it can step to.</summary>
    private void Seed(Func<Vector2, float> toGo)
    {
        var at = _floor.Nearest(_walker.From);
        if (at < 0)
            return;
        var height = _floor[at].Height;
        // The nine about it, or where none will do, one a little farther.
        for (var ring = 1; ring <= 4 && _open.Count == 0; ring++)
        {
            for (var z = -ring; z <= ring; z++)
            {
                for (var x = -ring; x <= ring; x++)
                {
                    var (px, pz) = (at % _floor.Width + x, at / _floor.Width + z);
                    if (px < 0 || pz < 0 || px >= _floor.Width || pz >= _floor.Depth)
                        continue;
                    var point = pz * _floor.Width + px;
                    if (float.IsNaN(Rate(point)))
                        continue;
                    var place = _floor.At(point);
                    if (!ArenaFloor.Walks(height, _floor[point].Height, Vector2.Distance(place, _walker.From) + ArenaFloor.Step))
                        continue;
                    var cost = Vector2.Distance(place, _walker.From) * (1 + _rates[point]);
                    (_costs[point], _before[point]) = (cost, Start);
                    _open.Enqueue(point, cost + toGo(place));
                }
            }
        }
    }

    /// <summary>Opens a point's neighbours that it's the cheapest way to yet.</summary>
    private void Spread(int point, Func<Vector2, float> toGo)
    {
        var (x, z) = (point % _floor.Width, point / _floor.Width);
        var height = _floor[point].Height;
        foreach (var (dx, dz, length) in Neighbours)
        {
            var (nx, nz) = (x + dx, z + dz);
            if (nx < 0 || nz < 0 || nx >= _floor.Width || nz >= _floor.Depth)
                continue;
            var next = nz * _floor.Width + nx;
            var rate = Rate(next);
            if (float.IsNaN(rate))
                continue;
            var across = length * ArenaFloor.Step;
            var cost = _costs[point] + across * (1 + (rate + _rates[point]) / 2);
            if (cost >= _costs[next] - 1e-5f || !ArenaFloor.Walks(height, _floor[next].Height, across))
                continue;
            (_costs[next], _before[next]) = (cost, point);
            _open.Enqueue(next, cost + toGo(_floor.At(next)));
        }
    }

    /// <summary>What a unit costs at a point over its length, worked out the first time the search comes to it.</summary>
    private float Rate(int point)
    {
        if (_marks[point] != _mark)
        {
            _marks[point] = _mark;
            _costs[point] = float.MaxValue;
            _rates[point] = RateOf(_floor.At(point), _floor[point].Clear);
        }
        return _rates[point];
    }

    /// <summary>
    /// What a unit costs at a place over its length: more within its <see cref="Berth"/> of a wall or a body, and what the caller says; not
    /// a number where the walker doesn't fit. Where it stands nearer something than its <see cref="Room"/> already, as beside whoever it
    /// has just fought, it may leave by where the room grows.
    /// </summary>
    private float RateOf(Vector2 at, float clear)
    {
        var gone = Vector2.Distance(at, _walker.From) * Loosening - 0.01f;
        var spare = clear - _walker.Radius - Room;
        if (spare < 0 && clear < _clear + gone || clear <= 0)
            return float.NaN;
        var bodies = _walker.Bodies;
        for (var i = 0; i < bodies.Count; i++)
        {
            var apart = Vector2.Distance(at, bodies[i].At);
            var over = apart - bodies[i].Radius - _walker.Size - Room;
            if (over < 0 && apart < _apart[i] + gone)
                return float.NaN;
            spare = MathF.Min(spare, over);
        }
        return BerthCost * Math.Clamp(1 - spare / Berth, 0, 1) + (_walker.Cost?.Invoke(at) ?? 0);
    }

    /// <summary>Whether the walker could stand at a place.</summary>
    private bool Stands(Vector2 at) => _floor.Nearest(at) >= 0 && !float.IsNaN(RateOf(at, _floor.ClearAt(at)));

    /// <summary>The nearest point to a place that the walker could stand at, or null with none near.</summary>
    private Vector2? BesideOf(Vector2 place)
    {
        Vector2? best = null;
        var nearest = Beside;
        var span = (int)(Beside / ArenaFloor.Step);
        for (var z = -span; z <= span; z++)
        {
            for (var x = -span; x <= span; x++)
            {
                var at = place + new Vector2(x, z) * ArenaFloor.Step;
                var distance = Vector2.Distance(at, place);
                if (distance < nearest && Stands(at))
                    (best, nearest) = (at, distance);
            }
        }
        return best;
    }

    /// <summary>Whether no wall is between two places, for a blow to pass.</summary>
    private bool Open(Vector2 from, Vector2 to)
    {
        var steps = (int)MathF.Ceiling(Vector2.Distance(from, to) / ArenaFloor.Step);
        for (var i = 1; i < steps; i++)
        {
            if (_floor.ClearAt(Vector2.Lerp(from, to, (float)i / steps)) < Room)
                return false;
        }
        return true;
    }

    /// <summary>What walking straight between two places costs, or null where the walker can't.</summary>
    private float? Straight(Vector2 from, Vector2 to)
    {
        var length = Vector2.Distance(from, to);
        var steps = Math.Max(1, (int)MathF.Ceiling(length / ArenaFloor.Step));
        var (cost, height) = (0f, _floor[_floor.Nearest(from)].Height);
        for (var i = 1; i <= steps; i++)
        {
            var at = Vector2.Lerp(from, to, (float)i / steps);
            var rate = RateOf(at, _floor.ClearAt(at));
            if (float.IsNaN(rate))
                return null;
            var next = _floor[_floor.Nearest(at)].Height;
            // The lattice's point may be half a step off either way.
            if (!ArenaFloor.Walks(height, next, 2 * ArenaFloor.Step))
                return null;
            (cost, height) = (cost + length / steps * (1 + rate), next);
        }
        return cost;
    }

    /// <summary>The way with every stretch that may as well be straight pulled straight: where it's clear, and costs no more than the lattice's steps.</summary>
    private List<Vector2> Pull(List<Vector2> points)
    {
        if (points.Count < 3)
            return points;
        var run = new float[points.Count];
        for (var i = 1; i < points.Count; i++)
            run[i] = run[i - 1] + (Straight(points[i - 1], points[i]) ?? Vector2.Distance(points[i - 1], points[i]) * (1 + BerthCost));
        var pulled = new List<Vector2> { points[0] };
        for (var i = 0; i < points.Count - 1;)
        {
            var j = i + 1;
            // On from each that will do until several in a row won't, rather than back from the end, which a long way would pay for.
            for (var (k, missed) = (i + 2, 0); k < points.Count && missed < 12; k++)
            {
                if (Straight(points[i], points[k]) is { } cost && cost <= run[k] - run[i] + 0.02f)
                    (j, missed) = (k, 0);
                else
                    missed++;
            }
            pulled.Add(points[j]);
            i = j;
        }
        return pulled;
    }

    /// <summary>
    /// The way's corners bent into curves: its points set evenly along it, and each moved again and again to where the way turns least
    /// sharply, while the walker still fits there. So it swings out round what it passes, as a person does who sees it coming, and
    /// nowhere comes nearer anything than the way it was bent from might.
    /// </summary>
    private List<Vector2> Bend(List<Vector2> corners)
    {
        if (corners.Count < 3)
            return corners;
        var points = new List<Vector2> { corners[0] };
        for (var i = 1; i < corners.Count; i++)
        {
            var steps = Math.Max(1, (int)MathF.Round(Vector2.Distance(corners[i - 1], corners[i]) / BendStep));
            for (var k = 1; k <= steps; k++)
                points.Add(Vector2.Lerp(corners[i - 1], corners[i], (float)k / steps));
        }
        for (var pass = 0; pass < BendPasses; pass++)
        {
            for (var i = 1; i < points.Count - 1; i++)
            {
                var (a, b) = (points[i - 1], points[i + 1]);
                // Where a smooth curve through its neighbours and theirs has it; the last at each end, halfway.
                var to = i > 1 && i < points.Count - 2 ? (a + b) * (2f / 3) - (points[i - 2] + points[i + 2]) / 6 : (a + b) / 2;
                to = Vector2.Lerp(points[i], to, 0.5f);
                if (Vector2.DistanceSquared(to, points[i]) > 1e-8f && Fits(a, to) && Fits(to, b))
                    points[i] = to;
            }
        }
        return points;
    }

    /// <summary>Whether a short step is one the walker can take.</summary>
    private bool Fits(Vector2 from, Vector2 to) => Straight(from, to) is not null;

    /// <summary>The way with no more points than it takes to run it: none along a straight but every <see cref="LongestStride"/>.</summary>
    private static List<Vector2> Thin(List<Vector2> points)
    {
        var kept = new List<Vector2> { points[0] };
        for (var i = 0; i < points.Count - 1;)
        {
            var j = i + 1;
            while (j + 1 < points.Count && Vector2.Distance(points[i], points[j + 1]) <= LongestStride && Flat(i, j + 1))
                j++;
            kept.Add(points[j]);
            i = j;
        }
        return kept;

        bool Flat(int from, int to)
        {
            for (var k = from + 1; k < to; k++)
            {
                if (ArenaFloor.ToSegment(points[k], points[from], points[to]) > Flatness * Flatness)
                    return false;
            }
            return true;
        }
    }
}

/// <summary>Everywhere a walker can get to in a turn (<see cref="ArenaPaths.Reaches"/>): the places, <see cref="ArenaFloor.Step"/> apart, what each costs to get to, and the way there.</summary>
public sealed class Reachable
{
    private readonly ArenaPaths _paths;
    private readonly Walker _walker;
    private readonly List<(Vector2 At, float Cost, int Before)> _found;
    private readonly Dictionary<int, int> _places;

    internal Reachable(ArenaPaths paths, Walker walker, List<(Vector2 At, float Cost, int Before)> found, Dictionary<int, int> places) =>
        (_paths, _walker, _found, _places) = (paths, walker, found, places);

    /// <summary>How many places there are.</summary>
    public int Count => _found.Count;

    /// <summary>A place and what it costs to get to, the cheapest first.</summary>
    public (Vector2 At, float Cost) this[int index] => (_found[index].At, _found[index].Cost);

    /// <summary>Which place is the nearest point to a spot, or -1 if the walker can't get to it.</summary>
    public int IndexOf(Vector2 at) => _places.GetValueOrDefault(_paths.Floor.Nearest(at), -1);

    /// <summary>The way to a place.</summary>
    public Way WayTo(int index)
    {
        var points = new List<Vector2>();
        for (var i = index; i >= 0; i = _found[i].Before)
            points.Add(_found[i].At);
        points.Add(_walker.From);
        points.Reverse();
        return _paths.Finish(_walker, points, true);
    }
}
