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

    /// <summary>A take kept held fixed: the last drawn tick an outcome hold still needs it (<see cref="ChainEnd.Holds"/>).</summary>
    public int? Holds { get; init; }

    /// <summary>
    /// The pose the chain starts from, where it isn't the one its search was begun with: a plan from the mover finished ticks after it was
    /// begun (searched on the worker) starts from where the camera comes to rest as it lands, so its first take is chosen from there.
    /// </summary>
    public Shot? Pose { get; init; }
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
/// One end of a transition (docs/systems/battle-camera.md, section 9): the pose a take has at the tick it may be left from (its last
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

    /// <summary>An end a take is left from: the last drawn tick an outcome hold still needs its pose (its strikes' greatest
    /// <see cref="CameraStrike.HoldEnd"/>); null, none. A cut's first frame on the next shot comes after it (<see cref="CameraChain.CutAt"/>).</summary>
    public int? Holds { get; init; }

    /// <summary>An end a take is reached at: the drawn tick of its first strike; null, none.</summary>
    public int? Strike { get; init; }

    /// <summary>
    /// An end a take is reached at, drawn one after another only: the walker of its span's longest walk walking at a drawn tick, where
    /// it's drawn then, its velocity (units a second, level) and its radius; null where none is walking then. What tells a take's aim
    /// slide that is the walker's own from one the camera chose (<see cref="CameraTuning.ChainFollowAlong"/>).
    /// </summary>
    public Func<int, (Vector3 At, Vector3 Velocity, float Radius)?>? Walker { get; init; }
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
public sealed record ChainTake(CameraTake Take, int First, int Last, CameraJudgement Judgement, int Ready, int Due)
{
    /// <summary>The last drawn tick an outcome hold still needs it (<see cref="ChainEnd.Holds"/>); null, none.</summary>
    public int? Holds { get; init; }
}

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

/// <summary>The chain (docs/systems/battle-camera.md, section 9): the cheapest path through candidate takes for a sequence's moments.</summary>
public static partial class CameraChain
{
    private const float Deg = MathF.PI / 180;

    // The transition's terms, by name.
    public const string Turn = "turn", Travel = "travel", Sides = "sides", SameMove = "same move", ShortOfTime = "short of time", Cut = "cut",
        AgainstInto = "against the move into", AgainstFrom = "against the move left";

    /// <summary>
    /// The chain for <paramref name="moments"/> from drawn tick <paramref name="now"/>, starting from <paramref name="present"/>: the
    /// driver's planner (<see cref="Planning"/>) searched at once, with no horizon. Null where there are no moments.
    /// </summary>
    /// <param name="from">Where the start pose is left from (section 10): the tick it may be left on, and the move it runs on meanwhile
    /// (a take held fixed as a replan keeps it); null, the present pose left as the plan is made, standing.</param>
    public static CameraChainPlan? Plan(IReadOnlyList<CameraMoment> moments, int now, Shot? present, CameraDice dice, CameraField field,
        ChainStart? from = null) =>
        moments.Count == 0 ? null : Begin(moments, now, present, dice, field).Finish(from);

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
            takes.Add(new ChainTake(c.Take, g.First, g.Last, c.Judgement, Math.Max(g.Ready, due), due) { Holds = g.Holds });
            foreach (var term in c.Judgement.Terms.Concat(tr.Terms))
                terms[term.Name] = terms.GetValueOrDefault(term.Name) + term.Cost;
        }
        return new CameraChainPlan(now, present, takes, transitions,
            [.. terms.Select(x => new CameraTerm(x.Key, x.Value)).OrderByDescending(x => x.Cost)], made, kept, sight, evaluated, passes)
        { Limits = PathLimits.Of(t), Float = t };
    }
}
