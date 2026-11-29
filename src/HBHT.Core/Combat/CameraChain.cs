using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>
/// Where a chain's start pose is left from, when it isn't the present pose standing as the plan is made (section 10): the tick it may be
/// left on (a camera still moving, where it comes to rest; a take held fixed, its <c>Ready</c>), the move it runs on till then, and its
/// pose for each tick (<see cref="CameraTake.Running"/>).
/// </summary>
public sealed record ChainStart(int Tick, TakeMove? Move = null, Func<int, Shot>? Running = null);

/// <summary>A body a take holds, where it's drawn at the tick the take is left or reached.</summary>
public readonly record struct HeldBody(Combatant Body, Vector3 At, float Radius);

/// <summary>
/// One end of a transition (docs/battle-camera-design.md, section 9): the pose a take has at the tick it may be left from (its last
/// strike's hold ending, <c>Ready</c>) or must be reached by (<c>Due</c>), the drawn tick, its move, and the bodies it holds there. The chain's start
/// is one too: the pose the camera has when the plan is made, with no move.
/// </summary>
/// <param name="Free">A take beginning with a lull: nothing strikes in it, so it has no deadline, and the transition into it has all the time it needs.</param>
/// <param name="Otherwise">An approach's due (<see cref="Tick"/>) is only a deadline the transition can meet: where it can't, the take is
/// due by this, its first strike less the lead, instead.</param>
public sealed record ChainEnd(Shot Pose, int Tick, TakeMove? Move, IReadOnlyList<HeldBody> Held, bool Free = false, int? Otherwise = null);

/// <summary>
/// A transition from one take to the next, priced (section 9): the turn (degrees), the travel (units), the pitch's change (degrees),
/// the time it needs against the time there is (drawn ticks), whether it's a cut, the drawn tick the camera leaves on, its cost by term,
/// and the share of its time its blend speeds up and slows down over (<see cref="CameraChain.Ease"/>).
/// </summary>
public sealed record CameraTransition(float Turn, float Travel, float PitchChange, int Need, int There, bool Cut, int Leave, IReadOnlyList<CameraTerm> Terms,
    float Ease = 0.5f)
{
    public float Cost => Terms.Sum(t => t.Cost);

    /// <summary>How many drawn ticks it's short of time.</summary>
    public int Short => Math.Max(0, Need - Math.Max(0, There));

    /// <summary>The drawn tick the camera is in the next take: a cut's is its leaving.</summary>
    public int Arrive => Cut ? Leave : Leave + Need;
}

/// <summary>
/// A take of a chain: the candidate, the moments it covers (indices into the plan's moments, first to last), its judgement (with sight),
/// the drawn tick its last strike's hold ends (<see cref="Ready"/>, when it may be left) and the one it's due by (<see cref="Due"/>, half a
/// second before its first strike, or sooner for an approach's last two seconds).
/// </summary>
public sealed record ChainTake(CameraTake Take, int First, int Last, CameraJudgement Judgement, int Ready, int Due);

/// <summary>
/// A chain of takes through a sequence's moments (section 9), the transition into each (the first from <see cref="Start"/>), and the
/// work spent: candidates made and kept for the path, sight tests, transitions priced, and the passes of the path made before the path
/// found was judged in full.
/// </summary>
public sealed record CameraChainPlan(int Now, Shot? Start, IReadOnlyList<ChainTake> Takes, IReadOnlyList<CameraTransition> Transitions,
    IReadOnlyList<CameraTerm> Terms, int Made, int Kept, int SightTests, int TransitionsEvaluated, int Passes)
{
    public float Cost => Terms.Sum(t => t.Cost);

    /// <summary>
    /// The chain's pose on drawn tick <paramref name="tick"/>: the start pose until the first transition leaves (as the plan is made,
    /// unless the first take's span hasn't begun); inside a take, its move
    /// running (<see cref="CameraTake.Running"/>); between two, the two blended with an ease over the transition's time, a stand-in for
    /// the mover; a cut jumps.
    /// </summary>
    public Shot? At(int tick)
    {
        if (Takes.Count == 0)
            return Start;
        var n = -1;
        for (var i = 0; i < Transitions.Count; i++)
        {
            if (Transitions[i].Leave <= tick)
                n = i;
        }
        if (n < 0)
            return Start ?? Takes[0].Take.Running(tick);
        var into = Takes[n].Take.Running(tick);
        var tr = Transitions[n];
        if (tr.Cut || tick >= tr.Arrive || tr.Need <= 0)
            return into;
        var was = n == 0 ? Start ?? into : Takes[n - 1].Take.Running(tick);
        var e = CameraChain.Blend((tick - tr.Leave) / (float)tr.Need, tr.Ease);
        return new Shot(Vector3.Lerp(was.Aim, into.Aim, e), was.Yaw + Shot.Wrap(into.Yaw - was.Yaw) * e,
            was.Pitch + (into.Pitch - was.Pitch) * e, was.Distance + (into.Distance - was.Distance) * e);
    }

    /// <summary>The drawn ticks take <paramref name="n"/> is held: from the camera arriving to its leaving for the next (or null, on).</summary>
    public (int From, int? To) Held(int n) => (Transitions[n].Arrive, n + 1 < Transitions.Count ? Transitions[n + 1].Leave : null);
}

/// <summary>The chain (docs/battle-camera-design.md, section 9): the cheapest path through candidate takes for a sequence's moments.</summary>
public static partial class CameraChain
{
    private const float Deg = MathF.PI / 180;

    // The transition's terms, by name.
    public const string Turn = "turn", Travel = "travel", Sides = "sides", SameMove = "same move", ShortOfTime = "short of time", Cut = "cut",
        AgainstInto = "against the move into", AgainstFrom = "against the move left";

    /// <summary>
    /// Prices going from <paramref name="left"/> to <paramref name="reached"/> (section 9): a degree a degree of yaw
    /// (<see cref="CameraTuning.ChainTurn"/>), <see cref="CameraTuning.ChainTravel"/> a unit of the aim's travel, sides
    /// (<see cref="SidesSwap"/>), the same move twice, and time. The time needed is the longest of the yaw's rest-to-rest time
    /// (<see cref="BeatShots.TurnTime"/>), the aim's flight (<see cref="CameraTuning.Flight"/>) and the pitch at
    /// <see cref="CameraTuning.ChainPitchSpeed"/>; the time there is runs from the tick the camera leaves to <paramref name="reached"/>'s.
    /// Short by up to <see cref="CameraTuning.ChainShortMost"/>, <see cref="CameraTuning.ChainShort"/> a second; by more, a cut
    /// (<see cref="CameraTuning.ChainCut"/>) in place of the turn, the travel and the time.
    /// <para>
    /// The camera leaves as soon as it may (section 10's "setting off"): at <paramref name="left"/>'s tick (<c>Ready</c>), unless the next
    /// take's span hasn't begun (<paramref name="begins"/>), then that less the time needed; never later than <paramref name="reached"/>'s
    /// tick (<c>Due</c>) less the time needed, unless that's before <c>Ready</c> (then it leaves at <c>Ready</c>, short), and a free end
    /// has no such limit. With <paramref name="running"/>, the pose the take left runs on as it's held past its tick; with
    /// <paramref name="into"/>, the camera arrives into the next take's pose for the tick it arrives. The time needed is measured once
    /// from the stored poses, and once more from those two.
    /// </para>
    /// </summary>
    public static CameraTransition Transition(ChainEnd left, ChainEnd reached, CameraTuning t, Func<int, Shot>? running = null,
        Func<int, Shot>? into = null, int begins = int.MinValue)
    {
        var (turn, travel, pitch, need) = Needs(left.Pose, reached.Pose, t);
        var leave = Leave(need);
        var pose = running is not null && leave > left.Tick ? running(leave) : left.Pose;
        var goal = into is not null ? into(leave + need) : reached.Pose;
        if (running is not null || into is not null)
        {
            (turn, travel, pitch, need) = Needs(pose, goal, t);
            leave = Leave(need);
        }
        if (reached.Otherwise is { } later && !reached.Free && leave + need > reached.Tick)
            return Transition(left, reached with { Tick = later, Otherwise = null }, t, running, into, begins);
        var there = reached.Free ? Math.Max(reached.Tick - leave, need) : reached.Tick - leave;
        var shortBy = need - Math.Max(0, there);
        var cut = shortBy > t.ChainShortMost;
        var terms = new List<CameraTerm>();
        if (cut)
            terms.Add(new(Cut, t.ChainCut));
        else
        {
            if (turn * t.ChainTurn > 0)
                terms.Add(new(Turn, turn * t.ChainTurn));
            if (travel * t.ChainTravel > 0)
                terms.Add(new(Travel, travel * t.ChainTravel));
            if (shortBy > 0)
                terms.Add(new(ShortOfTime, shortBy / 60f * t.ChainShort));
        }
        if (SidesSwap(left with { Pose = pose }, reached with { Pose = goal }, t))
            terms.Add(new(Sides, t.ChainSides));
        if (left.Move is { } m && m == reached.Move)
            terms.Add(new(SameMove, t.ChainSameMove));
        // A turn against the move it arrives into, or the move it leaves: the picture goes one way and comes back. With hardly a turn
        // between, a move arrived into that turns against the one left.
        if (!cut)
        {
            var way = turn > t.ChainAgainstLeast ? MathF.Sign(Shot.Wrap(goal.Yaw - pose.Yaw)) : 0;
            if (way == 0)
            {
                if (left.Move is { } lm0 && reached.Move is { } rm0 && Way(lm0) != Way(rm0))
                    terms.Add(new(AgainstInto, t.ChainAgainstInto));
            }
            else
            {
                if (reached.Move is { } rm && Way(rm) != way)
                    terms.Add(new(AgainstInto, t.ChainAgainstInto));
                if (left.Move is { } lm && Way(lm) != way)
                    terms.Add(new(AgainstFrom, t.ChainAgainstFrom));
            }
        }
        return new CameraTransition(turn, travel, pitch, need, there, cut, cut ? Math.Max(left.Tick, reached.Tick) : leave, terms,
            Ease(turn, need, t));

        int Leave(int needed)
        {
            var at = Math.Max(left.Tick, begins == int.MinValue ? left.Tick : begins - needed);
            return reached.Free ? at : Math.Max(left.Tick, Math.Min(at, reached.Tick - needed));
        }
    }

    /// <summary>The way a move turns the yaw: 1 for a left (the yaw rising), -1 for a right.</summary>
    public static int Way(TakeMove m) => (int)m % 2 == 0 ? 1 : -1;

    /// <summary>
    /// The share of a transition's time spent speeding up (and again slowing down) in its blend (<see cref="CameraChainPlan.At"/>): a half,
    /// the gentlest even push, unless that would turn the yaw faster than <see cref="CameraTuning.StopTurnSpeed"/>, then as much as keeps
    /// it at that speed between. Over the time a turn needs at the caps that is the caps' own rest-to-rest, so the mover can ride it; a
    /// smoothstep there asks half as much again of the acceleration, and the mover lagged it and went past where it arrived.
    /// </summary>
    public static float Ease(float turnDeg, int need, CameraTuning t)
    {
        if (need <= 0 || turnDeg <= 0)
            return 0.5f;
        var seconds = need / 60f;
        return 2 * turnDeg / seconds <= t.StopTurnSpeed ? 0.5f : Math.Clamp(1 - turnDeg / (t.StopTurnSpeed * seconds), 0.05f, 0.5f);
    }

    /// <summary>A blend's share at <paramref name="f"/> of its time, speeding up evenly over <paramref name="p"/> of it, even between, slowing evenly over the last <paramref name="p"/>.</summary>
    public static float Blend(float f, float p)
    {
        f = Math.Clamp(f, 0, 1);
        var top = 1 / (1 - p);
        if (f < p)
            return 0.5f * top / p * f * f;
        if (f > 1 - p)
            return 1 - 0.5f * top / p * (1 - f) * (1 - f);
        return top * (f - p / 2);
    }

    private static (float Turn, float Travel, float Pitch, int Need) Needs(Shot a, Shot b, CameraTuning t)
    {
        var turn = MathF.Abs(Shot.Wrap(b.Yaw - a.Yaw)) / Deg;
        var travel = Vector3.Distance(a.Aim, b.Aim);
        var pitch = MathF.Abs(b.Pitch - a.Pitch) / Deg;
        var need = Math.Max(Math.Max((int)MathF.Ceiling(BeatShots.TurnTime(turn * Deg, t) * 60), t.Flight(travel)),
            (int)MathF.Ceiling(pitch / MathF.Max(t.ChainPitchSpeed, 1e-3f) * 60));
        return (turn, travel, pitch, need);
    }

    /// <summary>
    /// Whether the 180° rule is broken (rule 15): two bodies both ends hold, each in frame in both poses, stand in one order across the
    /// screen in one and the other order in the other, at least <see cref="CameraTuning.ChainSidesApart"/> of the half-width apart in
    /// both. Two near poses can't swap a pair that far apart, and a body alone has no side.
    /// </summary>
    public static bool SidesSwap(ChainEnd a, ChainEnd b, CameraTuning t)
    {
        var lens = t.Lens;
        var xs = new List<(float A, float B)>();
        foreach (var h in a.Held)
        {
            var other = b.Held.FirstOrDefault(x => x.Body == h.Body);
            if (other.Body is null || !Framed(a.Pose, h, lens) || !Framed(b.Pose, other, lens))
                continue;
            var (xa, _, _) = ShotFraming.OnScreen(a.Pose, h.At, lens);
            var (xb, _, _) = ShotFraming.OnScreen(b.Pose, other.At, lens);
            xs.Add((xa, xb));
        }
        for (var i = 0; i < xs.Count; i++)
        {
            for (var j = i + 1; j < xs.Count; j++)
            {
                var (da, db) = (xs[i].A - xs[j].A, xs[i].B - xs[j].B);
                if (MathF.Abs(da) >= t.ChainSidesApart && MathF.Abs(db) >= t.ChainSidesApart && MathF.Sign(da) != MathF.Sign(db))
                    return true;
            }
        }
        return false;
    }

    private static bool Framed(Shot pose, HeldBody h, Lens lens) =>
        ShotJudge.Fault(pose, new ShotSubject(h.At, h.Radius), new SightQuestion { Lens = lens }) is null;

    /// <summary>Pairs of candidates compared by reference.</summary>
    private sealed class ReferenceEqualityComparer2 : IEqualityComparer<(Candidate, Candidate)>
    {
        public static readonly ReferenceEqualityComparer2 Instance = new();

        public bool Equals((Candidate, Candidate) x, (Candidate, Candidate) y) => ReferenceEquals(x.Item1, y.Item1) && ReferenceEquals(x.Item2, y.Item2);

        public int GetHashCode((Candidate, Candidate) x) => HashCode.Combine(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(x.Item1),
            System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(x.Item2));
    }

    private sealed class Candidate(CameraTake take, CameraJudgement cheap, ChainEnd entry, ChainEnd exit)
    {
        public CameraTake Take { get; } = take;
        public CameraJudgement Judgement { get; set; } = cheap;
        public float Cost { get; set; } = cheap.Cost;
        public bool Judged { get; set; }
        public bool Dead { get; set; }
        public ChainEnd Entry { get; } = entry;
        public ChainEnd Exit { get; } = exit;

        /// <summary>Its place in its group's candidates sorted by cheap cost, and its thinning bins: reached at, left at, by pitch.</summary>
        public int Seq, Entering, Leaving, Pitch;
    }

    private sealed class Group
    {
        public int First, Last, Start, End, Ready, Due, Made;
        public CameraMoment Moment = null!;
        public IReadOnlyList<CameraInstant> Instants = [];
        public List<Candidate> Candidates = [], All = [];
        public IReadOnlyList<HeldBody> AtNow = [];
    }

    /// <summary>
    /// The chain for <paramref name="moments"/> from drawn tick <paramref name="now"/>, starting from <paramref name="present"/> (section
    /// 9's recurrence): every way of cutting the moments into consecutive groups of one to <see cref="CameraTuning.ChainGroupMost"/>, each
    /// group a take over its moments joined (<see cref="CameraTakes.Join"/>), and a candidate for each. Sight is lazy: the path is found on
    /// the cheap judgements, which are a lower bound; the takes on it are judged with sight, and where one cost more or was refused the
    /// path is found again, until the path found is judged in full. With <paramref name="thin"/>, each group keeps for the path its
    /// cheapest <see cref="CameraTuning.ChainKeepBest"/>, every candidate from the present pose, and the cheapest at each
    /// <see cref="CameraTuning.ChainBin"/> degrees of yaw and each pitch, both by the yaw it's reached at and the yaw it's left at, so a
    /// candidate a little worse for its moment and well placed for the next stays. Null where there are no moments.
    /// </summary>
    /// <param name="from">Where the start pose is left from (section 10): the tick it may be left on, and the move it runs on meanwhile
    /// (a take held fixed as a replan keeps it); null, the present pose left as the plan is made, standing.</param>
    public static CameraChainPlan? Plan(IReadOnlyList<CameraMoment> moments, int now, Shot? present, CameraDice dice, CameraField field, bool thin = true,
        ChainStart? from = null, bool upfront = true)
    {
        var n = moments.Count;
        if (n == 0)
            return null;
        if (thin && upfront)
            return Begin(moments, now, present, dice, field).Finish(from);
        var t = field.Arena.Tuning;
        var tests = field.Arena.SightTests;
        var groups = new List<Group>();
        var most = Math.Max(1, t.ChainGroupMost);
        for (var i = 0; i < n; i++)
        {
            for (var len = 1; len <= most && i + len <= n; len++)
                groups.Add(Make(moments, i, i + len - 1, now, present, dice.Fork(i * most + len - 1), field, thin));
        }
        var byEnd = Enumerable.Range(0, n).Select(j => groups.Where(g => g.Last == j).ToList()).ToList();
        var index = groups.Select((g, i) => (g, i)).ToDictionary(x => x.g, x => x.i);
        var pairs = new Dictionary<(int, int), float[]>();
        var starts = new Dictionary<int, float[]>();
        // Every transition priced, by its two candidates (a pure function of them): a group thinned again keeps the prices of the pairs
        // it still holds, so the lazy path's passes price each pair once (a plan of 128 passes priced 5.9 million without it).
        var priced = new Dictionary<(Candidate, Candidate), float>(ReferenceEqualityComparer2.Instance);
        var pricedFromStart = new Dictionary<Candidate, float>(ReferenceEqualityComparer.Instance);
        var evaluated = 0;
        var best = groups.ToDictionary(g => g, g => new float[g.Candidates.Count]);
        var back = groups.ToDictionary(g => g, g => new (Group? G, int K)[g.Candidates.Count]);
        var passes = 0;
        // Each group's candidates in order of their best so far, so a candidate's search over the group before can stop at the first whose
        // best alone is past the least found: a transition never costs less than nothing. Ties go as a plain scan would have them, to the
        // first group before and the first candidate in it.
        var order = groups.ToDictionary(g => g, g => Array.Empty<int>());
        var redo = 0;
        List<(Group G, int K)> path;
        while (true)
        {
            passes++;
            for (var j = redo; j < n; j++)
            {
                foreach (var g in byEnd[j])
                {
                    var bg = best[g];
                    for (var k = 0; k < g.Candidates.Count; k++)
                    {
                        var c = g.Candidates[k];
                        if (c.Dead)
                        {
                            bg[k] = float.PositiveInfinity;
                            continue;
                        }
                        var (v, via) = (float.PositiveInfinity, ((Group?)null, -1));
                        if (g.First == 0)
                            v = StartCost(g, k);
                        else
                        {
                            var before = byEnd[g.First - 1];
                            var (vp, vk) = (int.MaxValue, int.MaxValue);
                            for (var pi = 0; pi < before.Count; pi++)
                            {
                                var p = before[pi];
                                var bp = best[p];
                                var row = Row(p, g);
                                var width = g.Candidates.Count;
                                foreach (var kp in order[p])
                                {
                                    var b = bp[kp];
                                    if (b > v || float.IsPositiveInfinity(b))
                                        break;
                                    var at = kp * width + k;
                                    var cost = row[at];
                                    if (float.IsNaN(cost))
                                        row[at] = cost = Price(p.Candidates[kp], g.Candidates[k]);
                                    var sum = b + cost;
                                    if (sum < v || sum == v && (pi < vp || pi == vp && kp < vk))
                                        (v, via, vp, vk) = (sum, (p, kp), pi, kp);
                                }
                            }
                        }
                        bg[k] = v + c.Cost;
                        back[g][k] = via;
                    }
                    var o = new int[bg.Length];
                    for (var i = 0; i < o.Length; i++)
                        o[i] = i;
                    Array.Sort((float[])bg.Clone(), o);
                    // Array.Sort isn't stable: equal bests back in index order.
                    for (var a = 0; a < o.Length;)
                    {
                        var e = a + 1;
                        while (e < o.Length && bg[o[e]] == bg[o[a]])
                            e++;
                        Array.Sort(o, a, e - a);
                        a = e;
                    }
                    order[g] = o;
                }
            }
            (Group G, int K)? end = null;
            var least = float.PositiveInfinity;
            foreach (var g in byEnd[n - 1])
            {
                for (var k = 0; k < g.Candidates.Count; k++)
                {
                    if (best[g][k] < least)
                        (least, end) = (best[g][k], (g, k));
                }
            }
            path = [];
            if (end is null)
                break;
            for (var at = end; at is { } x && x.G is not null;)
            {
                path.Add((x.G, x.K));
                var b = back[x.G][x.K];
                at = b.G is null ? null : (b.G, b.K);
            }
            path.Reverse();
            var changed = new HashSet<Group>();
            foreach (var (g, k) in path)
            {
                var c = g.Candidates[k];
                if (c.Judged)
                    continue;
                c.Judged = true;
                var j = CameraTakes.Judge(c.Take, g.Moment, g.Instants, field, sight: true);
                if (!j.Allowed)
                {
                    c.Dead = true;
                    changed.Add(g);
                    continue;
                }
                if (j.Cost > c.Cost + 1e-3f)
                    changed.Add(g);
                (c.Judgement, c.Cost) = (j, j.Cost);
            }
            if (changed.Count == 0)
                break;
            // Only the groups from the first that changed on are found again: a group's bests hang on the groups before it alone.
            redo = changed.Min(g => g.Last);
            // Thinning is lazy too: a group whose candidate rose or was refused is thinned again on the costs now, so the next in its
            // bins takes its place, and its transitions are priced afresh.
            foreach (var g in changed)
            {
                if (!thin)
                    continue;
                var next = Thin(g.All, present, t);
                if (next.SequenceEqual(g.Candidates))
                    continue;
                g.Candidates = next;
                (best[g], back[g]) = (new float[next.Count], new (Group?, int)[next.Count]);
                var gi = index[g];
                starts.Remove(gi);
                foreach (var key in pairs.Keys.Where(x => x.Item1 == gi || x.Item2 == gi).ToList())
                    pairs.Remove(key);
            }
        }

        return Assemble([.. path.Select(x => (x.G, x.G.Candidates[x.K]))], now, present, from, t,
            groups.Sum(g => g.Made), groups.Sum(g => g.Candidates.Count), field.Arena.SightTests - tests, evaluated, passes);

        CameraTransition Link(Candidate a, Candidate b) => Transition(a.Exit, b.Entry, t, a.Take.Running, b.Take.Running, b.Take.Start);

        CameraTransition FromStart(Group g, int k) => StartOf(g, g.Candidates[k], now, present, from, t);

        float StartCost(Group g, int k)
        {
            var gi = index[g];
            if (!starts.TryGetValue(gi, out var row))
                starts[gi] = row = Enumerable.Repeat(float.NaN, g.Candidates.Count).ToArray();
            if (float.IsNaN(row[k]))
            {
                var c = g.Candidates[k];
                if (!pricedFromStart.TryGetValue(c, out var cost))
                {
                    evaluated++;
                    pricedFromStart[c] = cost = FromStart(g, k).Cost;
                }
                row[k] = cost;
            }
            return row[k];
        }

        float[] Row(Group a, Group b)
        {
            var key = (index[a], index[b]);
            if (!pairs.TryGetValue(key, out var row))
            {
                pairs[key] = row = new float[a.Candidates.Count * b.Candidates.Count];
                Array.Fill(row, float.NaN);
            }
            return row;
        }

        float Price(Candidate a, Candidate b)
        {
            var key2 = (a, b);
            if (!priced.TryGetValue(key2, out var cost))
            {
                evaluated++;
                priced[key2] = cost = Link(a, b).Cost;
            }
            return cost;
        }
    }

    private static CameraTransition Link(Candidate a, Candidate b, CameraTuning t) => Transition(a.Exit, b.Entry, t, a.Take.Running, b.Take.Running, b.Take.Start);

    /// <summary>The transition from the plan's start pose into candidate <paramref name="c"/> of the first group.</summary>
    private static CameraTransition StartOf(Group g, Candidate c, int now, Shot? present, ChainStart? from, CameraTuning t) => present is { } p
        ? Transition(new ChainEnd(p, from?.Tick ?? now, from?.Move, g.AtNow), c.Entry, t, from?.Running, c.Take.Running)
        : new CameraTransition(0, 0, 0, 0, c.Entry.Tick - now, false, now, []);

    /// <summary>The plan from the path found: each take with the transition into it, priced again where the one before was reached late.</summary>
    private static CameraChainPlan Assemble(List<(Group G, Candidate C)> path, int now, Shot? present, ChainStart? from, CameraTuning t,
        int made, int kept, int sight, int evaluated, int passes)
    {
        var takes = new List<ChainTake>();
        var transitions = new List<CameraTransition>();
        var terms = new Dictionary<string, float>();
        for (var i = 0; i < path.Count; i++)
        {
            var (g, c) = path[i];
            var tr = i == 0 ? StartOf(g, c, now, present, from, t) : Link(path[i - 1].C, c, t);
            // A take isn't left before it's reached: where the one before was arrived at after its Ready, it's left from then.
            if (i > 0 && transitions[^1].Arrive > tr.Leave && path[i - 1].C is { } a && transitions[^1].Arrive > a.Exit.Tick)
            {
                var arrived = transitions[^1].Arrive;
                tr = Transition(a.Exit with { Tick = arrived, Pose = a.Take.Running(arrived) }, c.Entry, t, a.Take.Running, c.Take.Running, c.Take.Start);
            }
            transitions.Add(tr);
            // An approach's due the transition couldn't meet gave way to the strike's.
            var due = c.Entry.Otherwise is { } later && !tr.Cut && tr.Leave + tr.Need > g.Due ? later : g.Due;
            takes.Add(new ChainTake(c.Take, g.First, g.Last, c.Judgement, Math.Max(g.Ready, due), due));
            foreach (var term in c.Judgement.Terms.Concat(tr.Terms))
                terms[term.Name] = terms.GetValueOrDefault(term.Name) + term.Cost;
        }
        return new CameraChainPlan(now, present, takes, transitions,
            [.. terms.Select(x => new CameraTerm(x.Key, x.Value)).OrderByDescending(x => x.Cost)], made, kept, sight, evaluated, passes);
    }

    /// <summary>
    /// A group of moments <paramref name="first"/> to <paramref name="last"/> as one take: its span (slice 3's for a moment alone, from
    /// the later of its first's start and now to its last's end, at least <see cref="CameraTuning.TakeLeast"/>), the tick it may be left
    /// (its last strike's hold ending; with none, its end) and the one it's due by (its first strike less
    /// <see cref="CameraTuning.ChainLead"/>; with none, a lull's end or a walk's subject tick less it; sooner for an approach, by the start
    /// of its walk's last <see cref="CameraTuning.TakeWalkWindow"/> ticks; never before now), and its
    /// candidates through the cheap tests, the eye and pitch at those two ticks too, thinned.
    /// </summary>
    private static Group Make(IReadOnlyList<CameraMoment> moments, int first, int last, int now, Shot? present, CameraDice dice, CameraField field, bool thin)
    {
        var into = new List<Group>();
        foreach (var _ in Making(moments, first, last, now, present, dice, field, thin, into))
        {
        }
        return into[0];
    }

    /// <summary><see cref="Make"/> a take at a time, yielding the work of each (<see cref="CameraTuning.PlannerCheapWork"/>); the group
    /// lands in <paramref name="into"/> at the end. <paramref name="stop"/> true, no more takes are judged (a plan's work at its most).</summary>
    private static IEnumerable<int> Making(IReadOnlyList<CameraMoment> moments, int first, int last, int now, Shot? present, CameraDice dice,
        CameraField field, bool thin, List<Group> into, Func<bool>? stop = null)
    {
        var t = field.Arena.Tuning;
        var ms = moments.Skip(first).Take(last - first + 1).ToList();
        var m = CameraTakes.Join(ms);
        var start = Math.Max(ms[0].Start, now);
        var end = Math.Max(ms[^1].End, start + t.TakeLeast);
        var ready = m.Strikes.Count > 0 ? m.Strikes.Max(s => s.HoldEnd) : ms[^1].End;
        int due;
        if (m.Strikes.Count > 0)
            due = m.Strikes.Min(s => s.Tick) - t.ChainLead;
        else if (ms[0].Lull)
            due = ms[0].End - t.ChainLead;
        else
            due = (ms[0].Subjects.Count > 0 ? ms[0].Subjects.Max(s => s.Tick) : ms[0].End) - t.ChainLead;
        // An approach is due by the start of its walk's last TakeWalkWindow ticks, which the scorer judges against the take's pose.
        // where the window hasn't begun as the plan is made; where the transition can't get there by then, the strike's stands (Otherwise).
        due = Math.Max(due, now);
        int? otherwise = null;
        foreach (var w in m.Approach)
        {
            var window = Math.Max(w.Start, w.End - t.TakeWalkWindow);
            if (w.End > start && window > now && window < due)
                (otherwise, due) = (otherwise ?? due, window);
        }
        ready = Math.Max(ready, due);
        var g = new Group { First = first, Last = last, Moment = m, Start = start, End = end, Ready = ready, Due = due };
        g.Instants = CameraTakes.Instants(m, start, end, field);
        var bodies = m.Subjects.SelectMany(s => s.Bodies).Select(b => b.Body).Distinct().ToList();
        g.AtNow = HeldAt(now);
        var atDue = HeldAt(due);
        var atReady = HeldAt(ready);
        var bases = CameraTakes.BasePoses(m, start, present, null, dice, field, whole: ms.Count > 1);
        var takes = CameraTakes.Moves(bases, m, start, end, field);
        g.Made = takes.Count;
        var all = new List<Candidate>();
        var none = new CameraInstant(0, [], [], []);
        foreach (var take in takes)
        {
            if (stop?.Invoke() == true)
                break;
            yield return t.PlannerCheapWork;
            var j = CameraTakes.Judge(take, m, g.Instants, field, sight: false);
            if (!j.Allowed)
                continue;
            var entry = take.Running(due);
            var exit = take.Running(ready);
            if (!CameraScorer.Judge(entry, none, field.Arena, false).Allowed || !CameraScorer.Judge(exit, none, field.Arena, false).Allowed)
                continue;
            all.Add(new Candidate(take, j, new ChainEnd(entry, due, take.Move, atDue, ms[0].Lull, otherwise), new ChainEnd(exit, ready, take.Move, atReady)));
        }
        all.Sort((x, y) => x.Cost.CompareTo(y.Cost));
        for (var i = 0; i < all.Count; i++)
        {
            var c = all[i];
            (c.Seq, c.Pitch) = (i, (int)MathF.Round(c.Take.From.Pitch / Deg));
            (c.Entering, c.Leaving) = (Bin(c.Entry.Pose.Yaw, t), Bin(c.Exit.Pose.Yaw, t));
        }
        g.All = all;
        g.Candidates = thin ? Thin(all, present, t) : all;
        into.Add(g);

        List<HeldBody> HeldAt(int tick)
        {
            var list = new List<HeldBody>();
            foreach (var b in bodies)
            {
                if (field.Place(b, tick) is { } at)
                    list.Add(new HeldBody(b, at, b.Body.ScaledRadius));
            }
            return list;
        }
    }

    /// <summary>
    /// The candidates kept for the path from <paramref name="all"/>, in order of their cost now (cheap, or full once judged), the dead
    /// left out: the cheapest <see cref="CameraTuning.ChainKeepBest"/>, every one from <paramref name="present"/>, and the cheapest
    /// <see cref="CameraTuning.ChainBinKeep"/> in each bin of <see cref="CameraTuning.ChainBin"/> degrees of yaw and each pitch, by the
    /// yaw it's reached at and by the yaw it's left at.
    /// </summary>
    private static List<Candidate> Thin(List<Candidate> all, Shot? present, CameraTuning t)
    {
        var live = new List<Candidate>(all.Count);
        foreach (var c in all)
        {
            if (!c.Dead)
                live.Add(c);
        }
        live.Sort((x, y) => x.Cost != y.Cost ? x.Cost.CompareTo(y.Cost) : x.Seq.CompareTo(y.Seq));
        var keep = new List<Candidate>();
        var bins = new Dictionary<long, int>();
        for (var i = 0; i < live.Count; i++)
        {
            var c = live[i];
            var yes = i < t.ChainKeepBest;
            if (present is { } p && c.Take.From.Yaw == p.Yaw && c.Take.From.Pitch == p.Pitch)
                yes = true;
            yes |= Room(Key(0, c.Entering, c.Pitch));
            yes |= Room(Key(1, c.Leaving, c.Pitch));
            if (yes)
                keep.Add(c);
        }
        return keep;

        static long Key(int side, int bin, int pitch) => ((long)side << 62) | ((long)(uint)bin << 32) | (uint)pitch;

        bool Room(long key)
        {
            var had = bins.GetValueOrDefault(key);
            bins[key] = had + 1;
            return had < t.ChainBinKeep;
        }
    }

    private static int Bin(float yaw, CameraTuning t) => (int)MathF.Floor((Shot.Wrap(yaw) / Deg + 180) / MathF.Max(1, t.ChainBin));
}
