using System.Numerics;

namespace HBHT.Core.Combat;

/// <summary>Where a body is drawn on a drawn tick, now or to come, or null where it isn't (<see cref="BattleComposer.BodyAt"/> fits).</summary>
public delegate Vector3? BodyPlace(Combatant body, int drawnTick);

/// <summary>The way a body faces across the ground on a drawn tick, now or to come; null where it isn't drawn then.</summary>
public delegate Vector2? BodyFacing(Combatant body, int drawnTick);

/// <summary>
/// An arc's or a moment's shape (docs/systems/battle-camera.md, section 6). Every arc with a strike has one distance class (Close, Mid,
/// Far) from its reach, and Approach and Many beside it.
/// </summary>
[Flags]
public enum CameraShape
{
    None = 0,

    /// <summary>A reach of <see cref="CameraTuning.MomentClose"/> or less: a blow, a self-cast, a result with no source.</summary>
    Close = 1,

    /// <summary>A body walks <see cref="CameraTuning.MomentWalk"/> or more, ending in a strike or not.</summary>
    Approach = 2,

    /// <summary>A reach of more than <see cref="CameraTuning.MomentFar"/>.</summary>
    Far = 4,

    /// <summary>Results on two or more different targets, whatever ticks they land on.</summary>
    Many = 8,

    /// <summary>A reach of more than <see cref="CameraTuning.MomentClose"/>, up to <see cref="CameraTuning.MomentFar"/>.</summary>
    Mid = 16,
}

/// <summary>A result as the camera must show it: a hard deadline.</summary>
/// <param name="Tick">The drawn tick it strikes on.</param>
/// <param name="HoldEnd">The last drawn tick it must be shown on.</param>
public sealed record CameraStrike(Beat Beat, int Tick, BeatKind Kind, Combatant Target, Combatant? Source, Vector3? TargetAt, Vector3? SourceAt, int HoldEnd)
{
    /// <summary>
    /// Rule 25's face is asked of it: a result with no line (no source, or the struck its own: a potion drunk, a spell on oneself) whose
    /// action lands on no other body. The caster of a spell on several, itself among them, has lines to the others, and is drawn turned
    /// to their middle through the cast (<c>BattleComposer.FaceCasts</c>), not the way the recording has it face, which the face would judge by.
    /// </summary>
    public bool Faced => (Source is null || Source == Target) && !Beat.Action.Parts.Any(p => p.Target is { } other && other != Target);
}

/// <summary>A body the camera should hold at a tick, by how much it matters: a target 1, a source or a walker 0.5.</summary>
public sealed record CameraSubject(Combatant Body, Vector3 At, float Weight);

/// <summary>A moment's subjects at one drawn tick: a strike's, or for a moment with none, its start's.</summary>
/// <param name="SetsOff">
/// A walk's first tick drawn one after another (rule 23): the walker setting off, judged as any subject tick but not framed by the
/// base poses, which frame where the moment's walks and strikes end (<see cref="CameraTakes.BasePoses"/>).
/// </param>
public sealed record CameraSubjects(int Tick, IReadOnlyList<CameraSubject> Bodies, bool SetsOff = false);

/// <summary>
/// One scheduled action as the camera sees it (docs/systems/battle-camera.md, section 6): its results, its walks of
/// <see cref="CameraTuning.MomentWalk"/> or more, whether something flies, and its shape. An action whose results land on several
/// drawn ticks (a part a target, a later defeat) is one arc with several strikes.
/// </summary>
/// <param name="Action">The action's index (<see cref="ScheduledAction.Index"/>).</param>
/// <param name="Start">
/// The first drawn tick to show: its earliest walk's start, or the action's start, whichever is sooner. It can be in the past: the
/// camera's time for the arc begins at the later of it and now.
/// </param>
/// <param name="Land">The drawn tick it lands on: its first strike, or with none, its longest walk's end, or its start.</param>
/// <param name="End">The last drawn tick to show: its last result's hold, or with none, its last walk's end.</param>
/// <param name="Reach">The greatest distance across the ground from a source to its target at their strike, over its strikes: 0 for a result with no source or on its own.</param>
/// <param name="Places">Where it happens, across which its spread is measured: its targets and sources at their strikes, and its walks' ends.</param>
public sealed record CameraArc(int Action, Combatant? Body, CameraShape Shape, int Start, int Land, int End, IReadOnlyList<CameraStrike> Strikes,
    IReadOnlyList<ScheduledWalk> Walks, bool Flies, float Reach, IReadOnlyList<Vector3> Places);

/// <summary>
/// Something the camera must show (docs/systems/battle-camera.md, section 6): one arc, or several at one place, with its span, its
/// strikes, the walks into it and its subjects at each strike.
/// </summary>
/// <param name="Shape">Its arcs' shapes together.</param>
/// <param name="Lull">The moment that covers the gap from the last one's end to the player's turn opening: no arcs, no strikes.</param>
public sealed record CameraMoment(int Start, int End, CameraShape Shape, IReadOnlyList<CameraArc> Arcs, IReadOnlyList<CameraStrike> Strikes,
    IReadOnlyList<ScheduledWalk> Approach, IReadOnlyList<CameraSubjects> Subjects, bool Lull = false);

/// <summary>Arcs and moments from a timeline: pure functions, no camera, composer or clock inside.</summary>
public static class CameraMoments
{
    public const float TargetWeight = 1f, SourceWeight = 0.5f, WalkerWeight = 0.5f, WalkedAtWeight = 1f;

    /// <summary>A walker followed, drawn one after another (rule 23): as much the picture's subject as a target, since the walk is all there is to see.</summary>
    public const float FollowedWeight = 1f;

    /// <summary>Each scheduled action with something left to show from the timeline's now as an arc, in the order of their landing ticks.</summary>
    public static IReadOnlyList<CameraArc> Arcs(BattleTimeline timeline, CameraTuning tuning)
    {
        var arcs = new List<CameraArc>();
        foreach (var a in timeline.Actions)
        {
            if (Arc(a, tuning, timeline.Now) is { } arc)
                arcs.Add(arc);
        }
        return [.. arcs.OrderBy(x => x.Land).ThenBy(x => x.Action)];
    }

    /// <summary>
    /// One action as an arc, from drawn tick <paramref name="now"/>: a strike whose hold ended before it and a walk that ended before it
    /// are left out before its shape is decided, and a flight's walks are left out whole (<see cref="ScheduledAction.Flight"/>). Null if
    /// nothing is left.
    /// </summary>
    public static CameraArc? Arc(ScheduledAction a, CameraTuning tuning, int now)
    {
        var strikes = a.Results.Where(r => r.HoldEnd >= now).OrderBy(r => r.Strike)
            .Select(r => new CameraStrike(r.Beat, r.Strike, r.Kind, r.Target, r.Source, r.TargetAt, r.SourceAt, r.HoldEnd)).ToList();
        // A flight isn't an approach (rule 13): its walk, and its leaving, make nothing; a result in it is shown as any.
        var walks = a.Flight ? [] : a.Walks.Where(w => w.Length >= tuning.MomentWalk && w.End >= now).ToList();
        if (strikes.Count == 0 && walks.Count == 0)
            return null;
        var flies = a.Flights.Count > 0;
        var reach = strikes.Count == 0 ? 0 : strikes.Max(s => Apart(s) ?? 0);
        var shape = CameraShape.None;
        if (strikes.Count > 0)
            shape |= reach <= tuning.MomentClose ? CameraShape.Close : reach <= tuning.MomentFar ? CameraShape.Mid : CameraShape.Far;
        if (walks.Count > 0)
            shape |= CameraShape.Approach;
        if (strikes.Select(s => s.Target).Distinct().Count() > 1)
            shape |= CameraShape.Many;
        var start = walks.Count > 0 ? Math.Min(a.Start, walks.Min(w => w.Start)) : a.Start;
        var land = strikes.Count > 0 ? strikes[0].Tick : walks.Count > 0 ? walks.MaxBy(w => w.Length)!.End : a.Start;
        var end = strikes.Count > 0 ? strikes.Max(s => s.HoldEnd) : walks.Count > 0 ? walks.Max(w => w.End) : a.End ?? a.Start;
        var places = new List<Vector3>();
        foreach (var s in strikes)
        {
            if (s.TargetAt is { } t)
                places.Add(t);
            if (s.SourceAt is { } src)
                places.Add(src);
        }
        places.AddRange(walks.Select(w => w.To));
        return new CameraArc(a.Index, a.Body, shape, start, land, Math.Max(end, land), strikes, walks, flies, reach, places);
    }

    /// <summary>
    /// The moments of a timeline: its arcs walked in order of their landing ticks, each joining the moment before it where its first strike
    /// lands before that moment's last hold ends and they stand at one place (<see cref="OnePlace"/>). An arc with no result
    /// makes a moment only where no other moment overlaps it in time. Then the lull, if the last moment ends before the player's turn is
    /// expected to open (<see cref="BattleTimeline.TurnOpensBy"/>), holding the last moment's bodies of weight 1 (its targets and whoever
    /// was walked at), not its sources and walkers; where the actions are drawn one after another (<see cref="BattleTimeline.OneAfterAnother"/>)
    /// only with no other moment, the last moment's take running on through the wait (section 2's reading of the wait). What is past is left out (<see cref="Arc"/>); every result left
    /// is in exactly one moment.
    /// </summary>
    /// <param name="bodies">The bodies on the field, among which an approach's walked-at body is found (<see cref="WalkedAt"/>); none, none is.</param>
    public static IReadOnlyList<CameraMoment> Of(BattleTimeline timeline, BodyPlace place, CameraTuning tuning, IEnumerable<Combatant>? bodies = null)
    {
        var field = bodies?.ToList() ?? [];
        var arcs = Arcs(timeline, tuning);
        var groups = new List<List<CameraArc>>();
        foreach (var arc in arcs.Where(x => x.Strikes.Count > 0))
        {
            // Only arcs that overlap: the later's first strike lands before the moment's last hold ends. Arcs that follow one another
            // are moments of their own, which the chain may cover with one take where that's cheaper.
            if (groups.Count > 0 && groups[^1] is var last && arc.Strikes.Min(s => s.Tick) < last.Max(x => x.End)
                && OnePlace([.. last.SelectMany(x => x.Places)], arc.Places, tuning))
                last.Add(arc);
            else
                groups.Add([arc]);
        }
        var follow = timeline.OneAfterAnother ? timeline.Now : (int?)null;
        var moments = groups.Select(g => Make(g, place, field, tuning, follow)).ToList();
        foreach (var arc in arcs.Where(x => x.Strikes.Count == 0 && x.Walks.Count > 0))
        {
            if (!moments.Any(m => m.Start <= arc.End && arc.Start <= m.End))
                moments.Add(Make([arc], place, field, tuning, follow));
        }
        moments.Sort((x, y) => x.Start != y.Start ? x.Start.CompareTo(y.Start) : x.End.CompareTo(y.End));
        // Drawn one after another, the wait before the turn is known to be long, and a take of its own for it would set off toward the
        // last bodies struck (section 2's reading of the wait): the last moment's take covers it and runs on till the turn opens. A sequence with no moment
        // still has the lull, so its slow move (rule 4).
        if (timeline.TurnOpensBy is { } opens && !(timeline.OneAfterAnother && moments.Count > 0))
        {
            var lastEnd = moments.Count > 0 ? moments.Max(m => m.End) : timeline.Now - 1;
            if (lastEnd < opens)
            {
                var from = Math.Max(lastEnd + 1, timeline.Now);
                var before = moments.Count > 0 ? moments.MaxBy(m => m.End)! : null;
                var lull = new List<CameraSubject>();
                if (before is not null)
                {
                    // Only whom the last moment was about: its bodies of weight 1 (targets, whoever was walked at).
                    foreach (var (body, weight) in Weights(before.Subjects).Where(x => x.Weight >= TargetWeight))
                    {
                        if (place(body, from) is { } at)
                            lull.Add(new CameraSubject(body, at, weight));
                    }
                }
                moments.Add(new CameraMoment(from, opens, CameraShape.None, [], [], [], [new CameraSubjects(from, lull)], Lull: true));
            }
        }
        return moments;
    }

    /// <summary>
    /// Whether two arcs' places are one place: together they spread across the ground no more than <see cref="CameraTuning.MomentWiden"/>
    /// times the wider of either alone, each counted at least <see cref="CameraTuning.MomentClose"/>. <see cref="BeatShots.SharesStop"/>'s
    /// test, over any number of bodies.
    /// </summary>
    public static bool OnePlace(IReadOnlyList<Vector3> a, IReadOnlyList<Vector3> b, CameraTuning tuning)
    {
        var alone = MathF.Max(tuning.MomentClose, MathF.Max(Spread(a, []), Spread(b, [])));
        return Spread(a, b) <= alone * tuning.MomentWiden;
    }

    /// <summary>The widest two of the bodies stand apart across the ground.</summary>
    private static float Spread(IReadOnlyList<Vector3> a, IReadOnlyList<Vector3> b)
    {
        var points = a.Concat(b).Select(v => new Vector2(v.X, v.Z)).ToList();
        var most = 0f;
        for (var i = 0; i < points.Count; i++)
        {
            for (var j = i + 1; j < points.Count; j++)
                most = MathF.Max(most, Vector2.Distance(points[i], points[j]));
        }
        return most;
    }

    /// <summary>The distance across the ground between a strike's two ends at the blow; null for a result with no source or on its own.</summary>
    public static float? Apart(CameraStrike s) =>
        s.TargetAt is { } t && s.SourceAt is { } src && s.Source != s.Target ? Vector2.Distance(new(t.X, t.Z), new(src.X, src.Z)) : null;

    /// <summary>
    /// Who a walk is walked at: the body hostile to the walker nearest the walk's end, across the ground, within
    /// <see cref="CameraTuning.MomentWalkedAt"/> of it, placed where it's drawn at <paramref name="tick"/>; null for none (a flee, a reserve
    /// walking on with nobody there).
    /// </summary>
    public static (Combatant Body, Vector3 At)? WalkedAt(ScheduledWalk w, int tick, BodyPlace place, IReadOnlyList<Combatant> bodies, CameraTuning tuning)
    {
        (Combatant, Vector3)? best = null;
        var most = tuning.MomentWalkedAt;
        var end = new Vector2(w.To.X, w.To.Z);
        foreach (var b in bodies)
        {
            if (b == w.Body || b.Hostile == w.Body.Hostile || place(b, tick) is not { } at)
                continue;
            var d = Vector2.Distance(end, new Vector2(at.X, at.Z));
            if (d <= most)
                (best, most) = ((b, at), d);
        }
        return best;
    }

    /// <summary>
    /// The strike a walk ends in: the first of <paramref name="strikes"/> its walker makes on someone else from the walk's start on;
    /// null for a walk with no strike of its own (a reserve walking on, a walk in someone else's action).
    /// </summary>
    public static CameraStrike? OwnStrike(IEnumerable<CameraStrike> strikes, ScheduledWalk w) =>
        strikes.Where(s => s.Source == w.Body && s.Target != w.Body && s.Tick >= w.Start).OrderBy(s => s.Tick).FirstOrDefault();

    /// <param name="follow">
    /// Drawn one after another (rule 23), the timeline's now: each walk is followed (<see cref="Follow"/>). Null under Start Early, where a
    /// walk is a subject only at its end or its strikes, its walker at half weight.
    /// </param>
    private static CameraMoment Make(List<CameraArc> arcs, BodyPlace place, IReadOnlyList<Combatant> field, CameraTuning tuning, int? follow)
    {
        var strikes = arcs.SelectMany(x => x.Strikes).OrderBy(s => s.Tick).ToList();
        var walks = arcs.SelectMany(x => x.Walks).OrderBy(w => w.Start).ToList();
        var start = arcs.Min(x => x.Start);
        var end = arcs.Max(x => x.End);
        var shape = arcs.Aggregate(CameraShape.None, (s, x) => s | x.Shape);
        var subjects = new List<CameraSubjects>();
        IEnumerable<int> ticks = strikes.Count > 0 ? strikes.Select(s => s.Tick).Distinct() : [walks.Count > 0 ? walks.Max(w => w.End) : start];
        foreach (var tick in ticks)
        {
            var bodies = new Dictionary<Combatant, CameraSubject>();
            void Add(Combatant body, Vector3? at, float weight)
            {
                if (at is { } p && (!bodies.TryGetValue(body, out var had) || had.Weight < weight))
                    bodies[body] = new CameraSubject(body, p, weight);
            }
            foreach (var s in strikes.Where(s => s.Tick == tick))
            {
                Add(s.Target, s.TargetAt, TargetWeight);
                if (s.Source is { } src)
                    Add(src, s.SourceAt, SourceWeight);
            }
            foreach (var w in walks.Where(w => w.Start <= tick))
            {
                Add(w.Body, place(w.Body, tick) ?? (w.End <= tick ? w.To : null), WalkerWeight);
                // A walk ending in the walker's own strike is at whom it strikes; the nearest hostile is the guess for one without.
                if (OwnStrike(strikes, w) is { } own)
                    Add(own.Target, own.Tick == tick ? own.TargetAt : place(own.Target, tick), WalkedAtWeight);
                else if (WalkedAt(w, tick, place, field, tuning) is { } at)
                    Add(at.Body, at.At, WalkedAtWeight);
            }
            subjects.Add(new CameraSubjects(tick, [.. bodies.Values]));
        }
        if (follow is { } now)
            Follow(subjects, strikes, walks, place, now);
        return new CameraMoment(start, end, shape, arcs, strikes, walks, subjects);
    }

    /// <summary>
    /// Drawn one after another (rule 23), each walk of the moment followed: a subject tick as it sets off (its first step, or
    /// <paramref name="now"/> where that's past), the walker alone at full weight, which a take must hold then rather than frame where
    /// it ends and wait; and for a moment of walks with no strike, the walker at full weight as it arrives, beside whom it walked at.
    /// Through the walk it's the walk term's (<see cref="CameraTuning.TakeWalkFollowed"/>), not more subject ticks: a subject tick
    /// prices the heaviest body off the middle, which would make the scorer prefer a take holding the walker in the middle the whole
    /// way (a truck) to one framing both ends and going between.
    /// </summary>
    private static void Follow(List<CameraSubjects> subjects, List<CameraStrike> strikes, List<ScheduledWalk> walks, BodyPlace place, int now)
    {
        foreach (var w in walks)
        {
            var from = Math.Max(w.Start, now);
            if (from < w.End && place(w.Body, from) is { } at && !subjects.Any(s => s.Tick == from))
                subjects.Add(new CameraSubjects(from, [new CameraSubject(w.Body, at, FollowedWeight)], SetsOff: true));
            if (strikes.Count > 0)
                continue;
            var i = subjects.FindIndex(s => s.Tick == w.End && !s.SetsOff);
            if (i >= 0)
                subjects[i] = subjects[i] with { Bodies = [.. subjects[i].Bodies.Select(b => b.Body == w.Body ? b with { Weight = FollowedWeight } : b)] };
        }
        subjects.Sort((x, y) => x.Tick.CompareTo(y.Tick));
    }

    /// <summary>Each body of some subjects, by the most it weighed.</summary>
    private static IEnumerable<(Combatant Body, float Weight)> Weights(IReadOnlyList<CameraSubjects> subjects) =>
        subjects.SelectMany(s => s.Bodies).GroupBy(b => b.Body).Select(g => (g.Key, g.Max(b => b.Weight)));
}
