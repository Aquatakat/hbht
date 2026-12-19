using System.Numerics;

namespace HBHT.Core.Combat;

public sealed partial class BattleComposer
{
    /// <summary>
    /// A search for an action's start, which may go on over several drawn ticks; or for how far on a walk drawing may be taken
    /// (<see cref="Skippable"/>), its start moved back.
    /// </summary>
    private sealed class Searching(DrawnAction action, int start, int window, List<Placed>[] mine, List<Pair> pairs,
        List<(Beat Beat, int From, int To)> beats, IReadOnlyList<Beat>? strikes = null)
    {
        /// <summary>The action's own beats placed against the others': all of it, or those still to strike of one drawing.</summary>
        public IReadOnlyList<Beat> Strikes { get; } = strikes ?? action.Beats;

        public DrawnAction Action { get; } = action;
        public int Start { get; } = start;
        public int Window { get; } = window;
        public List<Placed>[] Mine { get; } = mine;
        public List<Pair> Pairs { get; } = pairs;

        /// <summary>The other actions' beats near the search's first drawn tick or after, by the drawn ticks they play on (<see cref="BeatsNear"/>).</summary>
        public List<(Beat Beat, int From, int To)> Beats { get; } = beats;

        /// <summary>The next delay from <see cref="Start"/> to try.</summary>
        public int Next { get; set; }
    }

    private readonly record struct Pair(Placed?[] X, Placed?[] Y, (Vector3 Min, Vector3 Max) Box, object Key);

    /// <summary>
    /// The drawn tick an action starts on, or null if the search must go on next tick: the earliest, no earlier than the last action's start
    /// or now, where every body it involves has finished its episodes in earlier actions before its own begins, and nothing it draws (a
    /// body in or resting after one of its episodes, its missiles, its spells' actors) comes within reach of a shape another action, or a
    /// body idling, draws then, nearer than both shapes' ticks recorded them. A search past <see cref="MaxSearch"/> ticks gives up, and
    /// the action waits for every earlier one.
    /// </summary>
    private int? Search(DrawnAction b, TickBudget budget)
    {
        if (_search?.Action != b)
        {
            _search = null;
            var start = _drawn;
            for (var i = _live; i < b.Index; i++)
                start = Math.Max(start, _actions.Actions[i].Start!.Value);
            // Each body's earlier episodes end, as drawn, before its episode in this one begins.
            foreach (var e in b.Episodes)
            {
                foreach (var earlier in _actions.EpisodesOf(e.Body))
                {
                    if (earlier == e)
                        break;
                    if (earlier.Action == b || earlier.Action.Start is not { } s)
                        continue;
                    var end = s + earlier.Action.Offset(earlier.To, earlier.Part);
                    start = Math.Max(start, end + 1 - b.Offset(e.From, e.Part));
                }
            }
            var window = Window();
            if (start > window)
                return Spaced(b, start);
            // What the others draw on each drawn tick of the window, as if this one weren't there, and what this one draws by its own ticks.
            var n = window - start + 1;
            var theirs = new List<Placed>[n];
            var mine = new List<Placed>[n];
            for (var i = 0; i < n; i++)
            {
                theirs[i] = Others(start + i);
                mine[i] = Mine(b, i);
            }
            _search = new Searching(b, start, window, mine, Pairs(theirs, mine), BeatsNear(start));
        }
        var search = _search;
        var delays = Math.Min(search.Window - search.Start + 1, MaxSearch + 1);
        _shapes.Clear();
        for (var delay = Math.Max(search.Next, _drawn - search.Start); delay < delays; delay++)
        {
            if (Clear(search, delay))
            {
                _search = null;
                return search.Start + delay;
            }
            if (budget.Spent())
            {
                search.Next = delay + 1;
                return null;
            }
        }
        _search = null;
        var after = Math.Max(search.Window + 1, _drawn);
        return Spaced(b, after);
    }

    /// <summary>
    /// The scheduled actions' beats an action starting from drawn tick <paramref name="start"/> could come near: those shown then or
    /// after, or struck within an outcome hold and the camera's longest travel before (<see cref="StartEarlyPacing.TravelReach"/>).
    /// </summary>
    private List<(Beat Beat, int From, int To)> BeatsNear(int start)
    {
        var beats = new List<(Beat, int, int)>();
        foreach (var a in Scheduled())
        {
            foreach (var beat in a.Beats)
            {
                var (from, to) = (a.DrawnAt(beat.From, beat.Part), a.DrawnAt(Shown(beat), beat.Part));
                if (to >= start || from + Pacing.OutcomeHold + Pacing.TravelReach > start)
                    beats.Add((beat, from, to));
            }
        }
        return beats;
    }

    /// <summary>The actions with a start, still drawing or to come: every one before the action searched for.</summary>
    private IEnumerable<DrawnAction> Scheduled()
    {
        for (var i = _live; i < _unscheduled; i++)
        {
            if (_actions.Actions[i] is { Start: not null } a)
                yield return a;
        }
    }

    /// <summary>
    /// An action starting once every earlier one has drawn its last (<paramref name="start"/>, past the window searched) has nothing to
    /// cross but the camera's travel: it starts no sooner than its results are a hold and a travel after theirs (<see cref="BeatsClear"/>).
    /// </summary>
    private int Spaced(DrawnAction b, int start)
    {
        var search = new Searching(b, start, start - 1, [], [], BeatsNear(start));
        var most = Pacing.OutcomeHold + Pacing.TravelReach;
        for (var k = 0; k < most; k++)
        {
            if (BeatsClear(search, start + k))
                return start + k;
        }
        return start + most;
    }

    /// <summary>How many drawn ticks past its earliest an action's start is searched for, before it waits for every earlier one.</summary>
    public const int MaxSearch = 1200;

    /// <summary>
    /// The pairs of shapes, one this action draws (<paramref name="mine"/>, by its ticks) and one another does (<paramref name="theirs"/>,
    /// by drawn ticks), that could cross: their paths come near at all, and they aren't both standing where both recordings have them.
    /// </summary>
    private List<Pair> Pairs(List<Placed>[] theirs, List<Placed>[] mine)
    {
        var pairs = new List<Pair>();
        var theirKeys = Paths(theirs);
        foreach (var (x, xs) in Paths(mine))
        {
            foreach (var (y, ys) in theirKeys)
            {
                if (x != y && Near(xs.Box, ys.Box) && !Still(x, xs, y, ys))
                    pairs.Add(new Pair(xs.At, ys.At, ys.Box, y));
            }
        }
        return pairs;
    }

    /// <summary>
    /// Whether the action starting <paramref name="delay"/> ticks after the search's first draws nothing through another's path: no pair's
    /// shape it draws k ticks in crosses the other's drawn then. The delay is below zero for a walk taken on (<see cref="Skippable"/>).
    /// </summary>
    private bool Clear(Searching search, int delay)
    {
        if (!BeatsClear(search, search.Start + delay))
            return false;
        foreach (var (xs, ys, box, y) in search.Pairs)
        {
            for (var k = Math.Max(0, -delay); k < xs.Length && k + delay < ys.Length; k++)
            {
                if (xs[k] is not { } px || ys[k + delay] is not { } py || !Near(Box(px), box) || Holds(search.Mine[k], y))
                    continue;
                if (Crosses(px, py))
                    return false;
            }
        }
        return true;

        static bool Holds(List<Placed> my, object key)
        {
            foreach (var x in my)
            {
                if (x.Key == key)
                    return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Whether the action searched for, starting on drawn tick <paramref name="start"/>, strikes no beat where one shot can't hold it
    /// with the earlier actions' beats playing then: on the drawn tick each of its beats would overlap one of theirs, every beat
    /// playing then, its own and theirs, is put to <see cref="Framing"/>.
    /// </summary>
    private bool BeatsClear(Searching search, int start)
    {
        var b = search.Action;
        if (search.Strikes.Count == 0 || search.Beats.Count == 0)
            return true;
        var last = _actions.Last;
        var hold = Pacing.OutcomeHold;
        foreach (var mine in search.Strikes)
        {
            var (from, to) = (start + b.Offset(mine.From, mine.Part), start + b.Offset(Shown(mine), mine.Part));
            foreach (var (theirs, theirFrom, theirTo) in search.Beats)
            {
                // Each result is held on the screen a moment before another action's strikes (the outcome hold), either way round, and
                // the camera given the time to fly from the one to the other where one stop doesn't feature both (BeatShots.Travel).
                var gap = Math.Abs(from - theirFrom);
                if (gap < hold || gap < hold + Travel(mine, theirs, from < theirFrom))
                    return false;
                if (theirTo < from || theirFrom > to)
                    continue;
                var d = Math.Max(from, theirFrom);
                var playing = new List<FramedBeat>();
                foreach (var m in search.Strikes)
                {
                    var mf = start + b.Offset(m.From, m.Part);
                    if (mf <= d && d <= start + b.Offset(Shown(m), m.Part) && Framed(m, m.From + (d - mf)) is { } f)
                        playing.Add(f);
                }
                foreach (var (o, of, ot) in search.Beats)
                {
                    if (of <= d && d <= ot && Framed(o, o.From + (d - of)) is { } f)
                        playing.Add(f);
                }
                if (!Framing.CanHold(d, playing, null))
                    return false;
            }
        }
        return true;
    }

    /// <summary>
    /// The camera's travel between two results of different actions (<see cref="IBeatFraming.Travel"/>), each as recorded as it strikes,
    /// from the one striking first: asked once a pair.
    /// </summary>
    private int Travel(Beat mine, Beat theirs, bool mineFirst)
    {
        var key = mineFirst ? (mine, theirs) : (theirs, mine);
        if (_travels.TryGetValue(key, out var known))
            return known;
        var travel = Framed(key.Item1, key.Item1.From) is { } a && Framed(key.Item2, key.Item2.From) is { } b ? Framing.Travel(a, b) : 0;
        return _travels[key] = travel;
    }

    /// <summary>
    /// Whether two shapes that never move stand where both recordings have them: each where the other's ticks have it, so no tick of
    /// the one can be drawn nearer the other than it was recorded.
    /// </summary>
    private bool Still(object x, (Placed?[] At, (Vector3 Min, Vector3 Max) Box) xs, object y, (Placed?[] At, (Vector3 Min, Vector3 Max) Box) ys)
    {
        if (Place(xs) is not { } px || Place(ys) is not { } py)
            return false;
        foreach (var p in xs.At)
        {
            if (p is { } at && (ShapeOf(y, at.Tick) is not { } then || !Same(then, py)))
                return false;
        }
        foreach (var p in ys.At)
        {
            if (p is { } at && (ShapeOf(x, at.Tick) is not { } then || !Same(then, px)))
                return false;
        }
        return true;

        // Its one shape, if it never moves.
        static Shape? Place((Placed?[] At, (Vector3 Min, Vector3 Max) Box) path)
        {
            Shape? one = null;
            foreach (var p in path.At)
            {
                if (p is not { } at)
                    continue;
                if (one is { } o && !Same(o, at.Shape))
                    return null;
                one = at.Shape;
            }
            return one;
        }
    }

    /// <summary>
    /// Whether two shapes stand within <see cref="Still"/>'s tolerance of each other: under half the slack each, so two shapes that stay
    /// within it can't be drawn nearer than recorded by the slack.
    /// </summary>
    private static bool Same(Shape a, Shape b) =>
        Vector3.DistanceSquared(a.A, b.A) < StillTolerance * StillTolerance && Vector3.DistanceSquared(a.B, b.B) < StillTolerance * StillTolerance;

    private const float StillTolerance = Slack / 2 - 0.001f;

    private static (Vector3 Min, Vector3 Max) Box(Placed p)
    {
        var grow = new Vector3(p.Shape.Radius + Margin);
        return (Vector3.Min(p.Shape.A, p.Shape.B) - grow, Vector3.Max(p.Shape.A, p.Shape.B) + grow);
    }

    /// <summary>Each key's shape at each index, and the box all of them fit in, grown by their reach.</summary>
    private static Dictionary<object, (Placed?[] At, (Vector3 Min, Vector3 Max) Box)> Paths(List<Placed>[] lists)
    {
        var paths = new Dictionary<object, (Placed?[] At, (Vector3 Min, Vector3 Max) Box)>();
        for (var i = 0; i < lists.Length; i++)
        {
            foreach (var p in lists[i])
            {
                if (!paths.TryGetValue(p.Key, out var path))
                    path = (new Placed?[lists.Length], (new Vector3(float.MaxValue), new Vector3(float.MinValue)));
                path.At[i] = p;
                var grow = new Vector3(p.Shape.Radius + Margin);
                var min = Vector3.Min(path.Box.Min, Vector3.Min(p.Shape.A, p.Shape.B) - grow);
                var max = Vector3.Max(path.Box.Max, Vector3.Max(p.Shape.A, p.Shape.B) + grow);
                paths[p.Key] = (path.At, (min, max));
            }
        }
        return paths;
    }

    private static bool Near((Vector3 Min, Vector3 Max) a, (Vector3 Min, Vector3 Max) b) =>
        a.Min.X <= b.Max.X && b.Min.X <= a.Max.X && a.Min.Y <= b.Max.Y && b.Min.Y <= a.Max.Y && a.Min.Z <= b.Max.Z && b.Min.Z <= a.Max.Z;

    /// <summary>The last drawn tick a scheduled action draws on, or one of its beats plays to.</summary>
    private int Window()
    {
        var end = int.MinValue;
        foreach (var a in Scheduled())
        {
            end = Math.Max(end, a.Start!.Value + (a.EndOffset ?? a.Offset(_actions.Last, 0)));
            foreach (var beat in a.Beats)
                end = Math.Max(end, a.DrawnAt(beat.End(_actions.Last), beat.Part));
        }
        return end;
    }

    /// <summary>Every shape drawn on drawn tick <paramref name="d"/> by the scheduled actions, and the bodies idling.</summary>
    private List<Placed> Others(int d)
    {
        var list = new List<Placed>();
        foreach (var body in _actions.Bodies)
        {
            if (Place(body, d, null, 0) is { } placed)
                list.Add(placed);
        }
        foreach (var a in Scheduled())
        {
            var t = a.Base(d);
            if (t < a.First || t < _actions.Kept)
                continue;
            AddThings(a, t, list);
        }
        return list;
    }

    /// <summary>
    /// What <paramref name="b"/> draws <paramref name="k"/> ticks into it: each body in one of its episodes then, or resting after one, and
    /// its missiles and spells' actors.
    /// </summary>
    private List<Placed> Mine(DrawnAction b, int k)
    {
        var list = new List<Placed>();
        var t = b.First + k;
        if (t < _actions.Kept)
            return list;
        var last = _actions.Last;
        foreach (var e in b.Episodes)
        {
            // Each timeline has its own tick k drawn ticks in (a later part's ahead of the first's).
            var (from, to) = (b.Offset(e.From, e.Part), b.Offset(e.To, e.Part));
            var at = from <= k && k <= to ? b.At(t, e.Part) : to < k && LastBefore(b, e, k) ? Math.Min(e.To + 1, last) : -1;
            if (at >= 0 && at <= last && Centre(e.Body, at) is { } centre)
                list.Add(new Placed(e.Body, new Shape(centre, centre, e.Body.Body.Sphere.Radius), at, true));
        }
        AddThings(b, t, list);
        return list;

        // Whether an episode drawn before k is the body's last in b drawn by then, and it's in none of b's at k.
        static bool LastBefore(DrawnAction b, Episode episode, int k)
        {
            Episode? latest = null;
            var latestTo = int.MinValue;
            foreach (var e in b.Episodes)
            {
                if (e.Body != episode.Body)
                    continue;
                var (from, to) = (b.Offset(e.From, e.Part), b.Offset(e.To, e.Part));
                if (from <= k && k <= to)
                    return false;
                if (to < k && to > latestTo)
                    (latest, latestTo) = (e, to);
            }
            return latest == episode;
        }
    }

    /// <summary>An action's missiles and spells' actors living at base tick <paramref name="t"/>, each at its part's tick then.</summary>
    private void AddThings(DrawnAction a, int t, List<Placed> list)
    {
        foreach (var (thing, ended) in a.Things)
        {
            if (thing is not (MissileFlight or SpellFxVisual))
                continue;
            var part = a.PartOf(thing);
            var at = a.At(t, part);
            if (!a.Decided(part) || ended < at || at > _actions.Last || at < _actions.Kept)
                continue;
            if (ShapeOf(thing, at) is { } shape)
                list.Add(new Placed(thing, shape, at, false));
        }
    }

    /// <summary>
    /// Where a body is drawn on drawn tick <paramref name="d"/> with <paramref name="b"/> starting on <paramref name="start"/>: in an
    /// episode of a scheduled action then, at that action's tick; else resting where its last episode drawn by then left it, or where
    /// it's drawn now. Null if it isn't on the field.
    /// </summary>
    private Placed? Place(Combatant body, int d, DrawnAction? b, int start)
    {
        var track = _tracks.GetValueOrDefault(body);
        int? rest = null;
        var restMine = false;
        var restEnd = int.MinValue;
        var episodes = _actions.EpisodesOf(body);
        for (var k = Math.Max(0, (track?.Episode ?? 0) - 1); k < episodes.Count; k++)
        {
            var e = episodes[k];
            var a = e.Action;
            int s;
            if (a == b)
                s = start;
            else if (a.Start is { } scheduled && a.Decided(e.Part))
                s = scheduled;
            else
                continue;
            var from = s + a.Offset(e.From, e.Part);
            var to = s + a.Offset(e.To, e.Part);
            if (d >= from && d <= to)
                return At(body, Math.Max(a.At(a.First + (d - s), e.Part), _actions.Kept), a == b);
            if (to < d && to > restEnd)
                (rest, restMine, restEnd) = (Math.Min(e.To + 1, _actions.Last), a == b, to);
        }
        var tick = rest ?? track?.Cursor ?? _actions.Last;
        return At(body, Math.Max(tick, _actions.Kept), restMine);

        Placed? At(Combatant c, int t, bool mine) =>
            t > _actions.Last || Centre(c, t) is not { } at
                ? null
                : new Placed(c, new Shape(at, at, c.Body.Sphere.Radius), t, mine);
    }

    /// <summary>Whether two shapes drawn from different ticks come within reach, nearer than either's tick recorded them.</summary>
    private bool Crosses(Placed x, Placed y)
    {
        if (x.Key == y.Key)
            return false;
        var reach = x.Shape.Radius + y.Shape.Radius + Margin;
        var drawn = Distance(x.Shape, y.Shape);
        if (drawn >= reach)
            return false;
        var mine = ShapeOf(y.Key, x.Tick) is { } yThen ? Distance(x.Shape, yThen) : float.PositiveInfinity;
        var theirs = ShapeOf(x.Key, y.Tick) is { } xThen ? Distance(xThen, y.Shape) : float.PositiveInfinity;
        return drawn < Math.Min(mine, theirs) - Slack;
    }

    /// <summary>A body's, missile's or spell's actor's shape on a tick, or null if it isn't there.</summary>
    private Shape? ShapeOf(object key, int t)
    {
        if (_shapes.TryGetValue((key, t), out var known))
            return known;
        return _shapes[(key, t)] = Look(key, t);
    }

    private Shape? Look(object key, int t)
    {
        if (t < _actions.Kept || t > _actions.Last)
            return null;
        switch (key)
        {
            case Combatant c:
                return Centre(c, t) is { } at ? new Shape(at, at, c.Body.Sphere.Radius) : null;
            case MissileFlight m:
                return _actions[t].Missile is { } flying && flying.Flight == m ? new Shape(flying.Drawn, flying.Drawn, MissileRadius) : null;
            case SpellFxVisual v:
                foreach (var drawn in _actions[t].Visuals)
                {
                    if (drawn.Visual != v || drawn.Played)
                        continue;
                    var other = v.Other is { } o && o != v.Owner ? Centre(o, t) : null;
                    return new Shape(drawn.Position, other ?? drawn.Position, VisualRadius);
                }
                return null;
        }
        return null;
    }

    /// <summary>Where a body's centre is at tick <paramref name="t"/>, or null if it isn't on the field or the tick isn't kept.</summary>
    private Vector3? CentreAt(Combatant c, int t) => t < _actions.Kept || t > _actions.Last ? null : Centre(c, t);

    /// <summary>Whether a body is drawn freed, dead or fled and fading, on tick <paramref name="t"/>.</summary>
    private bool FreedAt(Combatant c, int t)
    {
        if (t < _actions.Kept || t > _actions.Last)
            return false;
        return _actions[t].BodyOf(c) is { } b && (b.Standing & BodyState.Freed) != 0;
    }

    /// <summary>
    /// Whether a body is drawn leaving the battle on tick <paramref name="t"/>: dead, falling or lying where it fell till the battle
    /// frees it, or freed (<see cref="FreedAt"/>). All that's left of its timeline is its fall and its fade.
    /// </summary>
    private bool LeavingAt(Combatant c, int t)
    {
        if (t < _actions.Kept || t > _actions.Last)
            return false;
        return _actions[t].BodyOf(c) is { } b && (b.Standing & (BodyState.Freed | BodyState.Dead)) != 0;
    }

    private Vector3? Centre(Combatant c, int t) => _actions[t].BodyOf(c)?.Centre;

    private readonly record struct Shape(Vector3 A, Vector3 B, float Radius);

    private readonly record struct Placed(object Key, Shape Shape, int Tick, bool Mine);

    /// <summary>The distance between two capsules' axes.</summary>
    private static float Distance(Shape p, Shape q)
    {
        if (p.A == p.B && q.A == q.B)
            return Vector3.Distance(p.A, q.A);
        var (a, b) = ClosestPoints(p.A, p.B, q.A, q.B);
        return Vector3.Distance(a, b);
    }

    private static (Vector3, Vector3) ClosestPoints(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
    {
        var d1 = q1 - p1;
        var d2 = q2 - p2;
        var r = p1 - p2;
        var a = Vector3.Dot(d1, d1);
        var e = Vector3.Dot(d2, d2);
        var f = Vector3.Dot(d2, r);
        float s, t;
        if (a <= 1e-8f && e <= 1e-8f)
            return (p1, p2);
        if (a <= 1e-8f)
        {
            s = 0;
            t = Math.Clamp(f / e, 0, 1);
        }
        else
        {
            var c = Vector3.Dot(d1, r);
            if (e <= 1e-8f)
            {
                t = 0;
                s = Math.Clamp(-c / a, 0, 1);
            }
            else
            {
                var bb = Vector3.Dot(d1, d2);
                var denom = a * e - bb * bb;
                s = denom != 0 ? Math.Clamp((bb * f - c * e) / denom, 0, 1) : 0;
                t = (bb * s + f) / e;
                if (t < 0)
                {
                    t = 0;
                    s = Math.Clamp(-c / a, 0, 1);
                }
                else if (t > 1)
                {
                    t = 1;
                    s = Math.Clamp((bb - c) / a, 0, 1);
                }
            }
        }
        return (p1 + d1 * s, p2 + d2 * t);
    }
}
