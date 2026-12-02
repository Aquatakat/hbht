using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>
/// Where a chain's start pose is left from, when it isn't the present pose standing as the plan is made (section 10): the tick it may be
/// left on (a camera still moving, where it comes to rest; a take held fixed, its <c>Ready</c>), the move it runs on till then, and its
/// pose for each tick (<see cref="CameraTake.Running"/>).
/// </summary>
public sealed record ChainStart(int Tick, TakeMove? Move = null, Func<int, Shot>? Running = null)
{
    /// <summary>The way the camera last moved, with no move to run on (<see cref="ChainWay"/>): priced against for
    /// <see cref="CameraTuning.ChainStartMemory"/> ticks after it.</summary>
    public ChainWay? Last { get; init; }
}

/// <summary>
/// The way the camera last moved and the drawn tick it last did (rule 9): the yaw's way (1 left, -1 right, 0 none) and the aim's slide
/// (a direction, or zero), each with the tick it last moved.
/// </summary>
public sealed record ChainWay(int Yaw, int YawTick, System.Numerics.Vector3 Slide, int SlideTick)
{
    public int Tick => Math.Max(Yaw != 0 ? YawTick : int.MinValue, Slide != System.Numerics.Vector3.Zero ? SlideTick : int.MinValue);
}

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
public sealed record ChainEnd(Shot Pose, int Tick, TakeMove? Move, IReadOnlyList<HeldBody> Held, bool Free = false, int? Otherwise = null)
{
    /// <summary>The chain's start only: the way the camera last moved, where it has no move (<see cref="ChainStart.Last"/>).</summary>
    public ChainWay? Last { get; init; }
}

/// <summary>
/// A transition from one take to the next, priced (section 9): the turn (degrees), the travel (units), the pitch's change (degrees),
/// the time it needs against the time there is (drawn ticks), whether it's a cut, the drawn tick the camera leaves on, and its cost by
/// term. Its path over that time is the plan's (<see cref="CameraChainPlan.Path"/>).
/// </summary>
public sealed record CameraTransition(float Turn, float Travel, float PitchChange, int Need, int There, bool Cut, int Leave, IReadOnlyList<CameraTerm> Terms)
{
    public float Cost => CameraScorer.Total(Terms);

    /// <summary>How many drawn ticks it's short of time.</summary>
    public int Short => Math.Max(0, Need - Math.Max(0, There));

    /// <summary>The drawn tick the camera is in the next take: a cut's is its leaving.</summary>
    public int Arrive => Cut ? Leave : Leave + Ticks;

    /// <summary>The drawn ticks its path takes: the time it needs, and the time it left sooner than that from spare time (rule 19).</summary>
    public int Ticks => Need + Early;

    /// <summary>How many drawn ticks sooner than it needed the camera leaves, where it would otherwise have waited in the take it's
    /// leaving for the next's span to begin (<see cref="CameraTuning.FloatEarly"/>). What it needs, and so whether there's time, is as before.</summary>
    public int Early { get; init; }

    /// <summary>The drawn ticks a soft landing is made within (<see cref="PathLanding"/>): the next take's due, its first strike (none,
    /// <see cref="int.MaxValue"/>) and its soonest leaving. Null, the even glide.</summary>
    public (int Due, int Strike, int Until)? Land { get; init; }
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
    public float Cost => CameraScorer.Total(Terms);

    /// <summary>The watch's limits its paths between takes are made within (<see cref="CameraPath"/>).</summary>
    public PathLimits Limits { get; init; } = PathLimits.Default;

    /// <summary>
    /// The chain's pose on drawn tick <paramref name="tick"/>, which is the pose drawn: the start pose until the first transition leaves
    /// (as the plan is made, unless the first take's span hasn't begun); inside a take, its move running (<see cref="CameraTake.Running"/>);
    /// between two, the path (<see cref="Path"/>) from the pose the take is left at, at its move's speeds, into the next take's pose for the
    /// tick it's reached, at its, each axis within the watch's limits and never passing where it's headed; a cut jumps.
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
        if (tr.Cut || tr.Need <= 0)
            return into;
        var path = Path(n);
        return tick - tr.Leave >= path.Ticks + path.EaseTicks ? into : path.At(tick - tr.Leave, into);
    }

    /// <summary>The path of transition <paramref name="n"/> (not a cut): from the pose left, moving at the speeds it has, to the next
    /// take's pose as it's reached, moving at its move's.</summary>
    public CameraPath Path(int n)
    {
        var tr = Transitions[n];
        var take = Takes[n].Take;
        Func<int, Shot> was = n == 0 ? Start is { } s ? _ => s : take.Running : Takes[n - 1].Take.Running;
        return CameraChain.PathOf(tr, was, take.Running, Limits, Float);
    }

    /// <summary>The <c>Float…</c> values its paths land softly by (rule 19); null, the even glide.</summary>
    public CameraTuning? Float { get; init; }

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
        Func<int, Shot>? into = null, int begins = int.MinValue, int until = int.MinValue)
    {
        var terms = new List<CameraTerm>();
        return Move(left, reached, reached.Tick, reached.Otherwise, t, running, into, begins, until, terms, null).Made(terms);
    }

    /// <summary>A transition's numbers without its terms (<see cref="CameraTransition"/>'s), which <see cref="Move"/> writes into a list
    /// the caller owns, so the path's search prices one without making anything.</summary>
    private readonly record struct Moved(float Turn, float Travel, float Pitch, int Need, int There, bool Cut, int Leave, int Early,
        (int Due, int Strike, int Until)? Land)
    {
        public int Ticks => Need + Early;

        public int Arrive => Cut ? Leave : Leave + Ticks;

        public CameraTransition Made(IReadOnlyList<CameraTerm> terms) =>
            new(Turn, Travel, Pitch, Need, There, Cut, Leave, terms) { Early = Early, Land = Land };
    }

    /// <summary><see cref="Transition"/>, its terms added to <paramref name="terms"/> in their order; <paramref name="reachedTick"/> and
    /// <paramref name="otherwise"/> stand for <paramref name="reached"/>'s own (an approach's due given way to its strike's), and
    /// <paramref name="xs"/>, where given, is <see cref="SidesSwap"/>'s list to reuse.</summary>
    private static Moved Move(ChainEnd left, ChainEnd reached, int reachedTick, int? otherwise, CameraTuning t, Func<int, Shot>? running,
        Func<int, Shot>? into, int begins, int until, List<CameraTerm> terms, List<(float A, float B)>? xs)
    {
        var l = PathLimits.Of(t);
        var (turn, travel, pitch, need) = Needs(left.Pose, reached.Pose, t, l);
        var leave = Leave(need);
        var pose = running is not null && leave > left.Tick ? running(leave) : left.Pose;
        var goal = into is not null ? into(leave + need) : reached.Pose;
        if (running is not null || into is not null)
        {
            (turn, travel, pitch, need) = Needs(pose, goal, t, l);
            leave = Leave(need);
        }
        // The time each axis needs from rest to rest, longer where the moves either end ask more (a take left turning the other way, a
        // short turn into a quick move): what the path over it (CameraChainPlan.Path) follows within the watch's limits.
        if (into is not null)
        {
            for (var i = 0; i < 12; i++)
            {
                var (a0, b0) = (From(leave), into(leave + need));
                if (CameraPath.Between(a0, PoseAxes.Between(From(leave - 1), a0) * 60, b0, PoseAxes.Between(b0, into(leave + need + 1)) * 60, need, l).Fits)
                    break;
                need += Math.Max(2, need / 6);
                leave = Leave(need);
            }
            pose = running is not null && leave > left.Tick ? running(leave) : left.Pose;
            goal = into(leave + need);
        }
        if (otherwise is { } later && !reached.Free && leave + need > reachedTick)
            return Move(left, reached, later, null, t, running, into, begins, until, terms, xs);
        var there = reached.Free ? Math.Max(reachedTick - leave, need) : reachedTick - leave;
        var shortBy = need - Math.Max(0, there);
        var cut = shortBy > t.ChainShortMost;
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
        if (SidesSwap(pose, left.Held, goal, reached.Held, t, xs ?? []))
            terms.Add(new(Sides, t.ChainSides));
        if (left.Move is { } m && m == reached.Move)
            terms.Add(new(SameMove, t.ChainSameMove));
        // A turn against the move it arrives into, or the move it leaves: the picture goes one way and comes back. With hardly a turn
        // between, a move arrived into that turns against the one left.
        if (!cut)
        {
            var way = turn > t.ChainAgainstLeast ? MathF.Sign(Shot.Wrap(goal.Yaw - pose.Yaw)) : 0;
            var against = false;
            if (way == 0)
            {
                // A turn too small to set a way of its own still reads as one against a move either side: the picture goes on one way
                // and comes back by a degree (the five fights' reversals at bandits' 2768, bandits split's 4358 and 5498).
                var small = turn > t.ChainStartAgainstLeast ? MathF.Sign(Shot.Wrap(goal.Yaw - pose.Yaw)) : 0;
                against = small == 0
                    ? left.Move is { } lm0 && reached.Move is { } rm0 && Way(lm0) != Way(rm0)
                    : left.Move is { } lm1 && Way(lm1) != small || reached.Move is { } rm2 && Way(rm2) != small;
            }
            else
            {
                against = reached.Move is { } rm && Way(rm) != way;
                if (left.Move is { } lm && Way(lm) != way)
                    terms.Add(new(AgainstFrom, t.ChainAgainstFrom));
            }
            // The start with no move, where the camera was moving a moment ago (gap B): a turn back against the way it last turned,
            // however small, or into a take turning back, or a slide back along its last slide, is the picture going one way and
            // coming back, priced as against a take's move (rule 9).
            if (!against && left.Move is null && left.Last is { } last)
            {
                var back = turn > t.ChainStartAgainstLeast ? MathF.Sign(Shot.Wrap(goal.Yaw - pose.Yaw)) : 0;
                if (last.Yaw != 0 && left.Tick - last.YawTick <= t.ChainStartMemory)
                    against = back != 0 ? back != last.Yaw : reached.Move is { } rm1 && Way(rm1) != last.Yaw;
                if (!against && last.Slide != Vector3.Zero && left.Tick - last.SlideTick <= t.ChainStartMemory && travel > t.ChainAgainstAimLeast)
                    against = Vector3.Dot(goal.Aim - pose.Aim, last.Slide) < 0;
            }
            // The aim's slide as the yaw's: arriving into a take whose aim moves back along the way it slid (a truck the other way).
            if (!against && into is not null && travel > t.ChainAgainstAimLeast)
            {
                var arrive = leave + need;
                var slide = (into(arrive + 1).Aim - into(arrive).Aim) * 60;
                against = slide.Length() > 0.05f && Vector3.Dot(slide, goal.Aim - pose.Aim) < 0;
            }
            if (against)
                terms.Add(new(AgainstInto, t.ChainAgainstInto));
        }
        var made = new Moved(turn, travel, pitch, need, there, cut, cut ? Math.Max(left.Tick, reachedTick) : leave, 0, null);
        if (cut || into is null || need <= 0 || t.Float <= 0)
            return made;
        // Rule 19: a watched move lands softly, from time the camera has to spare. Where it would wait in the take it's leaving for the
        // next's span to begin, it leaves up to FloatEarly of the time it needs sooner (where the even path still fits from there); and
        // it may land past its arrival as a tail under the next take's move, done by the take's soonest leaving. What it needs is as
        // priced, so the softness changes no plan's feasibility.
        var early = Math.Min(leave - left.Tick, (int)(need * t.FloatEarly));
        if (early > 0 && running is not null)
        {
            var at = leave - early;
            var (a0, b0) = (running(at), into(leave + need));
            if (!CameraPath.Between(a0, PoseAxes.Between(running(at - 1), a0) * 60, b0, PoseAxes.Between(b0, into(leave + need + 1)) * 60, need + early, l).Fits)
                early = 0;
        }
        var strike = reached.Free ? int.MaxValue : (otherwise ?? reachedTick) + t.ChainLead;
        return made with
        {
            Leave = leave - Math.Max(0, early),
            Early = Math.Max(0, early),
            Land = (reachedTick, strike, Math.Max(until, leave + need)),
        };

        int Leave(int needed)
        {
            var at = Math.Max(left.Tick, begins == int.MinValue ? left.Tick : begins - needed);
            return reached.Free ? at : Math.Max(left.Tick, Math.Min(at, reachedTick - needed));
        }

        Shot From(int tick) => running is null ? left.Pose : running(tick);
    }

    /// <summary>The way a move turns the yaw: 1 for a left (the yaw rising), -1 for a right.</summary>
    public static int Way(TakeMove m) => (int)m % 2 == 0 ? 1 : -1;

    private static (float Turn, float Travel, float Pitch, int Need) Needs(Shot a, Shot b, CameraTuning t, PathLimits l)
    {
        var turn = MathF.Abs(Shot.Wrap(b.Yaw - a.Yaw)) / Deg;
        var travel = Vector3.Distance(a.Aim, b.Aim);
        var pitch = MathF.Abs(b.Pitch - a.Pitch) / Deg;
        // The pitch and the distance from rest to rest under the watch's limits too, so the path over the time can keep every axis within them.
        var zoom = MathF.Abs(MathF.Log(MathF.Max(b.Distance, 1e-3f) / MathF.Max(a.Distance, 1e-3f)));
        var need = Math.Max(Math.Max((int)MathF.Ceiling(BeatShots.TurnTime(turn * Deg, t) * 60), t.Flight(travel)),
            Math.Max((int)MathF.Ceiling(PathLimits.RestToRest(pitch * Deg, l.Pitch, l.PitchSpeed) * 60),
                (int)MathF.Ceiling(PathLimits.RestToRest(zoom, l.Zoom, float.PositiveInfinity) * 60)));
        return (turn, travel, pitch, need);
    }

    /// <summary>
    /// Whether the 180° rule is broken (rule 15): two bodies both ends hold, each in frame in both poses, stand in one order across the
    /// screen in one and the other order in the other, at least <see cref="CameraTuning.ChainSidesApart"/> of the half-width apart in
    /// both. Two near poses can't swap a pair that far apart, and a body alone has no side.
    /// </summary>
    public static bool SidesSwap(ChainEnd a, ChainEnd b, CameraTuning t) => SidesSwap(a.Pose, a.Held, b.Pose, b.Held, t, []);

    /// <summary><see cref="SidesSwap(ChainEnd, ChainEnd, CameraTuning)"/> over two poses and what each end holds, with
    /// <paramref name="xs"/> a list to reuse.</summary>
    private static bool SidesSwap(Shot poseA, IReadOnlyList<HeldBody> heldA, Shot poseB, IReadOnlyList<HeldBody> heldB, CameraTuning t,
        List<(float A, float B)> xs)
    {
        var lens = t.Lens;
        xs.Clear();
        for (var i = 0; i < heldA.Count; i++)
        {
            var h = heldA[i];
            var other = default(HeldBody);
            for (var k = 0; k < heldB.Count; k++)
            {
                if (heldB[k].Body == h.Body)
                {
                    other = heldB[k];
                    break;
                }
            }
            if (other.Body is null || !Framed(poseA, h, lens) || !Framed(poseB, other, lens))
                continue;
            var (xa, _, _) = ShotFraming.OnScreen(poseA, h.At, lens);
            var (xb, _, _) = ShotFraming.OnScreen(poseB, other.At, lens);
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

    private sealed class Candidate(CameraTake take, CameraJudgement cheap, ChainEnd entry, ChainEnd exit, IReadOnlyList<CameraInstant>? windUps = null)
    {
        /// <summary>Its group's instants that judge an attacker (rule 12), in tick order.</summary>
        public IReadOnlyList<CameraInstant> WindUps { get; } = windUps ?? [];

        /// <summary>Rule 12's cost at an instant from its own pose (<see cref="Own"/>), and from its pose running as it's left for another
        /// group's (<see cref="AsLeft"/>), each judged once.</summary>
        public Dictionary<CameraInstant, float> Own => _own ??= new(ReferenceEqualityComparer.Instance);

        public Dictionary<CameraInstant, float> AsLeft => _asLeft ??= new(ReferenceEqualityComparer.Instance);

        private Dictionary<CameraInstant, float>? _own, _asLeft;

        /// <summary><see cref="Own"/> for a judgement to fill, where its group has an instant judging an attacker; else null, as it would
        /// stay empty, and none is made.</summary>
        public Dictionary<CameraInstant, float>? OwnToFill => WindUps.Count > 0 ? Own : null;

        public CameraTake Take { get; } = take;

        /// <summary><see cref="CameraTake.Running"/> as a delegate, made once for every transition priced from or into it.</summary>
        public Func<int, Shot> Running => _running ??= Take.Running;

        private Func<int, Shot>? _running;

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
        var scratch = new LinkScratch();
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
                var j = CameraTakes.Judge(c.Take, g.Moment, g.Instants, field, sight: true, c.OwnToFill);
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

        return Assemble([.. path.Select(x => (x.G, x.G.Candidates[x.K]))], now, present, from, field.Arena,
            groups.Sum(g => g.Made), groups.Sum(g => g.Candidates.Count), field.Arena.SightTests - tests, evaluated, passes);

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
                    pricedFromStart[c] = cost = CameraChain.StartCost(g, c, now, present, from, field.Arena, scratch);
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
                priced[key2] = cost = LinkCost(a, b, field.Arena, scratch);
            }
            return cost;
        }
    }

    /// <summary>Rule 12's term for a take reached after its wind-up began (<see cref="LateWindUp"/>).</summary>
    public const string WindUpMissed = "wind-up missed";

    private static CameraTransition Link(Candidate a, Candidate b, CameraArena arena)
    {
        var terms = new List<CameraTerm>();
        return Link(a.Exit, a, b, arena, terms, null).Made(terms);
    }

    /// <summary><see cref="Link"/>'s cost alone, its terms summed as <see cref="CameraTransition.Cost"/> sums them, written into the
    /// plan's own lists (<paramref name="s"/>) and nothing made.</summary>
    private static float LinkCost(Candidate a, Candidate b, CameraArena arena, LinkScratch s)
    {
        s.Terms.Clear();
        Link(a.Exit, a, b, arena, s.Terms, s.Xs);
        return CameraScorer.Total(s.Terms);
    }

    /// <summary>The transition from <paramref name="a"/>, left at <paramref name="exit"/>, into <paramref name="b"/>, a late wind-up's
    /// term (<see cref="LateWindUp"/>) added to <paramref name="terms"/> last.</summary>
    private static Moved Link(ChainEnd exit, Candidate a, Candidate b, CameraArena arena, List<CameraTerm> terms, List<(float A, float B)>? xs)
    {
        var tr = Move(exit, b.Entry, b.Entry.Tick, b.Entry.Otherwise, arena.Tuning, a.Running, b.Running, b.Take.Start, b.Exit.Tick, terms, xs);
        var extra = LateWindUp(tr, b, a.Running, default, a, arena);
        if (extra > 0)
            terms.Add(new CameraTerm(WindUpMissed, extra));
        return tr;
    }

    /// <summary>A plan's own lists, which pricing a transition for the path's search writes into and clears: never shared between plans.</summary>
    private sealed class LinkScratch
    {
        public readonly List<CameraTerm> Terms = new(8);
        public readonly List<(float A, float B)> Xs = new(8);
    }

    /// <summary>
    /// A take is charged at each tick for what the chain really shows then (rule 12): at a wind-up tick before the camera is in
    /// <paramref name="b"/>, the attacker is judged from where the chain is instead: the pose left (<paramref name="before"/>, as
    /// <paramref name="was"/> runs) until the transition leaves it, and the path between from then (<see cref="CameraChainPlan.Path"/>,
    /// made the same way), so a late arrival, a cut among them, pays for a wind-up it isn't there for. What the take was charged there
    /// from its own pose is taken back, never more than the chain is charged, so a transition never costs less than nothing.
    /// </summary>
    /// <returns>The term's cost: nothing, where no wind-up is missed.</returns>
    /// <param name="was">The pose left as it runs; null, <paramref name="still"/> standing.</param>
    /// <param name="left">The candidate left, whose rule 12 cost as it runs is cached on it (<see cref="Candidate.AsLeft"/>); null, the
    /// cost from <paramref name="still"/>, uncached.</param>
    private static float LateWindUp(in Moved tr, Candidate b, Func<int, Shot>? was, Shot still, Candidate? left, CameraArena arena)
    {
        var extra = 0f;
        CameraPath? path = null;
        // A soft landing's tail runs on past the arrival, and the pose there is the chain's too.
        var soft = arena.Tuning.Float > 0 && tr.Land is not null ? arena.Tuning : null;
        var windUps = b.WindUps;
        for (var k = 0; k < windUps.Count; k++)
        {
            var i = windUps[k];
            if (i.Tick >= tr.Arrive && (soft is null || tr.Cut))
                break;
            float chain;
            if (i.Tick < tr.Leave)
                chain = left is not null ? Cached(left.AsLeft, i, left.Running, arena) : CameraScorer.AttackerCost(still, i, arena);
            else
            {
                path ??= PathOf(tr.Leave, tr.Ticks, tr.Land, was, still, b.Running, PathLimits.Of(arena.Tuning), soft);
                if (i.Tick - tr.Leave >= path.Value.Ticks + path.Value.EaseTicks)
                    break;
                chain = CameraScorer.AttackerCost(path.Value.At(i.Tick - tr.Leave, b.Take.Running(i.Tick)), i, arena, sight: false);
            }
            // Its own cost as its judgement with sight found it; not yet judged (a hurried plan's), by the frame alone, as its cheap judgement.
            var own = b.Own.TryGetValue(i, out var o) ? o : CameraScorer.AttackerCost(b.Take.At(i.Tick), i, arena, sight: false);
            extra += MathF.Max(0, chain - own);
        }
        return extra;
    }

    /// <summary>The path of a transition (not a cut) from a pose running as <paramref name="was"/> to one as <paramref name="into"/>,
    /// as <see cref="CameraChainPlan.Path"/> makes it.</summary>
    internal static CameraPath PathOf(CameraTransition tr, Func<int, Shot> was, Func<int, Shot> into, PathLimits limits, CameraTuning? soft) =>
        PathOf(tr.Leave, tr.Ticks, tr.Land, was, default, into, limits, soft);

    /// <summary><see cref="PathOf(CameraTransition, Func{int, Shot}, Func{int, Shot}, PathLimits, CameraTuning?)"/> by the transition's
    /// numbers, from <paramref name="still"/> where <paramref name="was"/> is null.</summary>
    private static CameraPath PathOf(int leave, int ticks, (int Due, int Strike, int Until)? landAt, Func<int, Shot>? was, Shot still,
        Func<int, Shot> into, PathLimits limits, CameraTuning? soft)
    {
        var (a, a0) = was is null ? (still, still) : (was(leave - 1), was(leave));
        var arrive = leave + ticks;
        var (b0, b1) = (into(arrive), into(arrive + 1));
        var land = soft is not null && landAt is { } l ? PathLanding.Of(soft, leave, l.Due, l.Strike, l.Until) : null;
        return CameraPath.Between(a0, PoseAxes.Between(a, a0) * 60, b0, PoseAxes.Between(b0, b1) * 60, ticks, limits, land: land);
    }

    private static float Cached(Dictionary<CameraInstant, float> cache, CameraInstant i, Func<int, Shot> running, CameraArena arena)
    {
        if (!cache.TryGetValue(i, out var v))
            cache[i] = v = CameraScorer.AttackerCost(running(i.Tick), i, arena);
        return v;
    }

    /// <summary>The transition from the plan's start pose into candidate <paramref name="c"/> of the first group.</summary>
    private static CameraTransition StartOf(Group g, Candidate c, int now, Shot? present, ChainStart? from, CameraArena arena)
    {
        if (present is null)
            return new CameraTransition(0, 0, 0, 0, c.Entry.Tick - now, false, now, []);
        var terms = new List<CameraTerm>();
        return StartOf(g, c, now, present.Value, from, arena, terms, null).Made(terms);
    }

    /// <summary><see cref="StartOf(Group, Candidate, int, Shot?, ChainStart?, CameraArena)"/>'s cost alone, written into the plan's own
    /// lists (<paramref name="s"/>).</summary>
    private static float StartCost(Group g, Candidate c, int now, Shot? present, ChainStart? from, CameraArena arena, LinkScratch s)
    {
        if (present is null)
            return 0;
        s.Terms.Clear();
        StartOf(g, c, now, present.Value, from, arena, s.Terms, s.Xs);
        return CameraScorer.Total(s.Terms);
    }

    private static Moved StartOf(Group g, Candidate c, int now, Shot p, ChainStart? from, CameraArena arena, List<CameraTerm> terms,
        List<(float A, float B)>? xs)
    {
        var t = arena.Tuning;
        var tick = from?.Tick ?? now;
        var start = new ChainEnd(p, tick, from?.Move, g.AtNow) { Last = from?.Last is { } w && tick - w.Tick <= t.ChainStartMemory ? w : null };
        var running = from?.Running;
        // Drawn, the start pose stands till the plan leaves it (CameraChainPlan.At).
        var tr = Move(start, c.Entry, c.Entry.Tick, c.Entry.Otherwise, t, running, c.Running, int.MinValue, c.Exit.Tick, terms, xs);
        var extra = LateWindUp(tr, c, null, p, null, arena);
        if (extra > 0)
            terms.Add(new CameraTerm(WindUpMissed, extra));
        return tr;
    }

    /// <summary>The plan from the path found: each take with the transition into it, priced again where the one before was reached late.</summary>
    private static CameraChainPlan Assemble(List<(Group G, Candidate C)> path, int now, Shot? present, ChainStart? from, CameraArena arena,
        int made, int kept, int sight, int evaluated, int passes)
    {
        var t = arena.Tuning;
        var takes = new List<ChainTake>();
        var transitions = new List<CameraTransition>();
        var terms = new Dictionary<string, float>();
        for (var i = 0; i < path.Count; i++)
        {
            var (g, c) = path[i];
            var tr = i == 0 ? StartOf(g, c, now, present, from, arena) : Link(path[i - 1].C, c, arena);
            // A take isn't left before it's reached: where the one before was arrived at after its Ready, it's left from then.
            if (i > 0 && transitions[^1].Arrive > tr.Leave && path[i - 1].C is { } a && transitions[^1].Arrive > a.Exit.Tick)
            {
                var arrived = transitions[^1].Arrive;
                var late = new List<CameraTerm>();
                tr = Link(a.Exit with { Tick = arrived, Pose = a.Take.Running(arrived) }, a, c, arena, late, null).Made(late);
            }
            transitions.Add(tr);
            // An approach's due the transition couldn't meet gave way to the strike's.
            var due = c.Entry.Otherwise is { } later && !tr.Cut && tr.Arrive > g.Due ? later : g.Due;
            takes.Add(new ChainTake(c.Take, g.First, g.Last, c.Judgement, Math.Max(g.Ready, due), due));
            foreach (var term in c.Judgement.Terms.Concat(tr.Terms))
                terms[term.Name] = terms.GetValueOrDefault(term.Name) + term.Cost;
        }
        return new CameraChainPlan(now, present, takes, transitions,
            [.. terms.Select(x => new CameraTerm(x.Key, x.Value)).OrderByDescending(x => x.Cost)], made, kept, sight, evaluated, passes)
        { Limits = PathLimits.Of(t), Float = t.Float > 0 ? t : null };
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
        var windUps = g.Instants.Where(x => x.Attackers is { Count: > 0 }).ToList();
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
            if (!Bare(entry) || !Bare(exit))
                continue;
            all.Add(new Candidate(take, j, new ChainEnd(entry, due, take.Move, atDue, ms[0].Lull, otherwise), new ChainEnd(exit, ready, take.Move, atReady), windUps));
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

        // The eye and the pitch alone allow a pose (the scorer at an instant with nothing in it), judged into the arena's own list.
        bool Bare(Shot pose)
        {
            var spare = field.Arena.Scratch.Instant;
            spare.Clear();
            return CameraScorer.Judge(pose, none, field.Arena, false, spare) is null;
        }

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
