using System.Globalization;
using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>What a bridge takes the camera onto (section 10).</summary>
public enum BridgeKind
{
    /// <summary>Rule 10's hold: from the commit onto where the camera comes to rest while the first plan is made. Not a change of path.</summary>
    Hold,
    /// <summary>From the pose held onto the first plan.</summary>
    FirstPlan,
    /// <summary>Onto the aim's pan ridden in.</summary>
    LeadIn,
    /// <summary>A replan mid-take, as the timeline's version rose or it completed.</summary>
    Replan,
    /// <summary>A plan extended past the horizon.</summary>
    Extension,
    /// <summary>A repair's plan, for a strike the path would leave unseen.</summary>
    Repair,
    /// <summary>A take turned back where running on would hide its subjects.</summary>
    TurnedBack,
    /// <summary>A transition whose own path doesn't fit the limits in the time it was given, taken over to its arrival.</summary>
    Short,
}

/// <summary>
/// The chain's driver (docs/battle-camera-design.md, section 10): while the player watches, under <see cref="CameraTuning.Planner"/>, it
/// plans a chain of takes through what the timeline holds (<see cref="CameraChain.Plan"/>) and steps the present camera's own mover along
/// it, so the <see cref="FollowCamera"/>, its cuts and the hand are the present camera's. <see cref="BattleDirector.Step"/> hands it the
/// picture each tick no turn of the player's is open, and takes it back as one opens.
/// </summary>
public sealed class CameraDriver
{
    private const float Deg = MathF.PI / 180;

    private CameraField? _field;
    private (Vector2 Min, Vector2 Max)? _bounds;
    private CameraTuning? _fieldTuning;
    private Battle? _battle;
    private ulong _seed;

    private int _begin, _version;

    /// <summary>Whether the plan stopped at the horizon (<see cref="CameraTuning.PlannerHorizon"/>) with moments after it.</summary>
    private bool _beyond;
    private bool _complete;

    private IReadOnlyList<HashSet<Beat>> _takeBeats = [];

    /// <summary>Each strike's repair so far: 1, planned again for it; 2, cut for it.</summary>
    private readonly Dictionary<Beat, int> _repaired = [];

    /// <summary>Whether it has the picture: a sequence of watching is open.</summary>
    public bool Active { get; private set; }

    /// <summary>The chain it rides; null before the sequence's first plan.</summary>
    public CameraChainPlan? Plan { get; private set; }

    /// <summary>Plans made, replans among them (a version risen, the timeline completing), repairs, and cuts made while it drove.</summary>
    public int Plans { get; private set; }

    public int Replans { get; private set; }

    public int Repairs { get; private set; }

    public int Cuts { get; private set; }

    /// <summary>Replans that kept no takes because a moment of theirs joined one after (rule 9's exception, for the tests).</summary>
    public int JoinedDropped { get; private set; }

    /// <summary>The work spent this tick (transitions priced, sight tests made) and the most in any one tick so far.</summary>
    public (long Planned, int Sight) Work { get; private set; }

    public (long Planned, int Sight) MostWork { get; private set; }

    /// <summary>What it did this tick in a line: which take and why, for F3 and the log.</summary>
    public string Line { get; private set; } = "";

    /// <summary>The take shown (an index into <see cref="Plan"/>'s takes; -1 the start pose), and whether it's travelling into it.</summary>
    public (int Take, bool Travelling) Where { get; private set; } = (-1, false);

    /// <summary>Arrived, but the path's lag behind the take's own pose not yet run out: a soft landing's tail (rule 19), or the ease
    /// onto a move going back.</summary>
    public bool Landing { get; private set; }

    /// <summary>In a take, how far the pose drawn is from the take's own: the yaw, degrees, and the aim, units.</summary>
    public (float Yaw, float Aim) Lag { get; private set; }

    /// <summary>Whom the take shown is about: its strikes' targets and sources, where they're drawn as they strike.</summary>
    public IReadOnlyList<ShotSubject> Subjects => Plan is { } p && Where.Take >= 0 && Where.Take < _takeSubjects.Count ? _takeSubjects[Where.Take] : [];

    private IReadOnlyList<List<ShotSubject>> _takeSubjects = [];

    /// <summary>What happened since the log last read it (<see cref="TakeEvents"/>): plans, replans, repairs and cuts with their reasons,
    /// drawn tick first. Bounded at <see cref="EventsKept"/>, the oldest dropped, so it can't grow while no log reads it.</summary>
    public List<string> Events { get; } = [];

    /// <summary>The most events kept unread.</summary>
    public const int EventsKept = 512;

    /// <summary>The events since the last call, which are then cleared: the log carries them to the next line it writes.</summary>
    public IReadOnlyList<string> TakeEvents()
    {
        var all = Events.ToArray();
        Events.Clear();
        return all;
    }

    private readonly List<string> _history = [];
    private BattleComposer? _composer;

    private void Note(string e)
    {
        _history.Add(e);
        if (_history.Count > 8)
            _history.RemoveAt(0);
        Events.Add(e);
        if (Events.Count > EventsKept)
            Events.RemoveRange(0, Events.Count - EventsKept);
    }

    /// <summary>The goal this tick and the pose shown after stepping to it.</summary>
    public Shot Goal { get; private set; }

    public Shot Shown { get; private set; }

    /// <summary>A plan being made: why, the tick it was begun and its work so far; null when none is.</summary>
    // A plan searched apart shows none till it lands: what the worker has done is the machine's, which a replay of its tape can't know.
    public (string Why, int Began, long Work)? Making => _pending is { } p ? (p.Why, p.Began, p.Planning is { Apart: true, Done: false } ? 0 : p.Planning?.Work ?? 0) : null;

    /// <summary>The cuts it made while watching, each with its cause, for the tests.</summary>
    public List<string> CutNotes { get; } = [];

    /// <summary>The aim's pan offered as the sequence's lead-in, taken by the next tick that begins one (<see cref="Offer"/>).</summary>
    private (Func<int, Shot> At, int Left)? _offer;

    /// <summary>
    /// The lead-in the sequence rides: the aim's pan, committed mid-way (section 12), by drawn tick, to its end. Its first plan starts from
    /// the pose it ends on, and the picture rides it till the plan leaves it or it ends.
    /// </summary>
    private (Func<int, Shot> At, int End)? _lead;

    private TakeMove? _leadMove;

    /// <summary>Sequences begun on an aim's pan in flight: the tick, the pan's end, and the first strike's tick then.</summary>
    public List<(int Tick, int End, int? Strike)> LeadIns { get; } = [];

    /// <summary>A blow committed mid-pan: the pan's rest, which the sequence begun this tick rides to its end and plans from.</summary>
    public void Offer((Func<int, Shot> At, int Left)? pan) => _offer = pan;

    /// <summary>Whether the last tick rode the aim's pan, at its own rate rather than the watch's caps.</summary>
    public bool Riding { get; private set; }

    // The lead-in's pose at drawn tick k, while it's ridden: till it ends, and before the plan's first transition leaves it.
    private Shot? LeadAt(int k, CameraChainPlan? plan) =>
        _lead is { } l && k <= l.End && (plan is null || plan.Transitions.Count == 0 || k < plan.Transitions[0].Leave) ? l.At(k) : null;

    /// <summary>The sequence ends: the player's turn opens and the present camera has the picture again.</summary>
    public void End()
    {
        // A search on another thread isn't left running once the sequence it was for is over (the battle may end with it).
        if (_pending?.Planning is { Apart: true } searching)
        {
            Cancel(searching);
            _pending = null;
        }
        _lead = null;
        if (!Active)
            return;
        Active = false;
        Plan = null;
        _repaired.Clear();
        Where = (-1, false);
    }

    /// <summary>
    /// A drawn tick of watching: plans or replans as section 10 says, repairs a strike the mover would leave unseen, and steps
    /// <paramref name="motion"/> along the chain. Returns the goal; <paramref name="cut"/> says whether it cut.
    /// </summary>
    public Shot Step(BattleComposer composer, Battle battle, CappedMotion motion, CameraTuning t, out bool cut)
    {
        cut = false;
        Riding = false;
        var tick0 = CameraProfile.Now;
        var tl = composer.Timeline();
        var now = tl.Now;
        _composer = composer;
        var field = Field(battle, composer, t);
        var tests = field.Arena.SightTests;
        long priced = 0;
        _tickWork = 0;
        _tickRushed = false;
        var budget = t.PlannerBudget > 0 ? (long)t.PlannerBudget : long.MaxValue;
        if (!Active)
        {
            if (_pending?.Planning is { Apart: true } stale)
                Cancel(stale);
            (Active, _begin, Plan, _pending, _signature) = (true, now, null, null, "");
            if (t.PlannerMemoryWatched != 0)
                (_yawWay, _slideWay) = (default, default);
            _repaired.Clear();
            _opening = null;
            _lead = null;
            if (_offer is { } offer && offer.Left > 0)
            {
                // Drawn tick now shows the pan's next pose; it ends Left - 1 ticks on.
                var from = now;
                _lead = (k => offer.At(k - from + 1), now + offer.Left - 1);
                var strike = tl.Actions.SelectMany(a => a.Results).Where(r => r.Strike >= now).Select(r => (int?)r.Strike).Min();
                LeadIns.Add((now, _lead.Value.End, strike));
                // The pan's way, so the chain prices turning back against it as against a take's move.
                var turned = Shot.Wrap(offer.At(offer.Left).Yaw - offer.At(0).Yaw);
                _leadMove = MathF.Abs(turned) < 2 * Deg ? null : turned > 0 ? TakeMove.OrbitLeft : TakeMove.OrbitRight;
            }
            // Held till the first plan: the lead-in's end, or where the camera comes to rest under the watch's limits.
            _hold = _lead is { } l0 ? l0.At(l0.End) : Stop(motion, t).Pose;
            _leftover = _lead is null ? _hold : null;
            (_drawnOf, _bridge, _ahead) = (null, null, null);
        }
        _offer = null;
        Saw(motion, now, t);
        if (_lead is { } led && now > led.End)
            _lead = null;
        Caps(motion, t);

        // Beginning a sequence: the aim's pose kept till the timeline is complete, or PlannerWait; then planned, and planned again as
        // it completes or its version rises. A plan is made a budget a tick; one being made is begun again only if its moments changed.
        var risen = tl.Version != _version || tl.Complete && !_complete;
        if (_pending is not null && !risen)
            priced += Advance(motion, field, t, now, budget);
        else if (Plan is null)
        {
            if (_pending is not null || tl.Complete || now - _begin >= t.PlannerWait)
                priced += Make(tl, composer, motion, field, t, keep: false, tl.Complete ? "planned, the timeline complete" : "planned, the timeline not yet complete", budget);
        }
        else if (risen)
            priced += Make(tl, composer, motion, field, t, keep: true, tl.Version != _version ? $"replanned, version {_version} to {tl.Version}" : "replanned, the timeline complete", budget);
        else if (_beyond && (Index(Plan, now) >= Plan.Takes.Count - 1 || (long)(Due(Plan, Plan.Takes.Count) - now) * budget <= MomentWork(t) * t.PlannerHorizon))
            // Extended behind every take there is, begun once the ticks till the last may be left hold no more than a full horizon's
            // expected work at the budget, so it's in place before it's needed.
            priced += Make(tl, composer, motion, field, t, keep: true, "extended past the horizon", budget - priced, all: true);

        if (Plan is null)
        {
            // Kept: slowing onto where it comes to rest, so nothing jolts (rule 10); or riding the aim's pan on to its end.
            var held = Draw(motion, now, false, t);
            Line = $"driver: keeping the aim's pose, {now - _begin} ticks into the sequence, the timeline {(tl.Complete ? "complete" : "not complete")}";
            Spent(field, tests, priced);
            Profiled(now, tick0);
            (Goal, Shown) = (held, motion.Current);
            Unplanned(tl, now);
            return held;
        }

        // Check the next strike: where the camera will be as it strikes, along the path drawn, sees the target, or it's repaired.
        priced += Check(tl, composer, motion, field, t, now, budget - priced, ref cut);

        RunOn(tl, field, t, now);
        var plan = Plan!;
        var planCut = plan.Transitions.Any(x => x.Cut && x.Leave == now);
        if (planCut && !cut)
        {
            cut = true;
            Cuts++;
            var tr = plan.Transitions.First(x => x.Cut && x.Leave == now);
            // What hid the take's first strike from the start pose.
            var hid = "";
            var into = Index(plan, now);
            if (into >= 0 && plan.Start is { } start && _takeBeats.Count > into
                && tl.Actions.SelectMany(a => a.Results).Where(x => _takeBeats[into].Contains(x.Beat)).OrderBy(x => x.Strike).FirstOrDefault() is { } first
                && (first.TargetAt ?? field.Place(first.Target, first.Strike)) is { } fat)
                hid = $", {first.Target.Sheet.Name} struck at {first.Strike} from the start pose {field.Arena.Sees(start, new ShotSubject(fat, first.Target.Body.ScaledRadius), field.BodiesAt(first.Strike))?.ToString() ?? "seen"}";
            CutNotes.Add($"{now}: the chain's own cut into take {Index(plan, now) + 1}, needing {tr.Need} ticks of {tr.There} (turn {tr.Turn:F0}°, travel {tr.Travel:F1}, pitch {tr.PitchChange:F0}°), {now - _begin} ticks into the sequence, its plan made {plan.Now - _begin} ticks in{hid}");
        }
        if (cut)
            _lead = null;
        var goal = Draw(motion, now, cut, t);
        Where = (Index(plan, now), Travelling(plan, now));
        Landing = Where is { Take: >= 0, Travelling: false } && plan.Transitions[Where.Take] is { Cut: false, Need: > 0 } la
            && now < la.Arrive + plan.Path(Where.Take).EaseTicks;
        Lag = Where.Take >= 0 && !Where.Travelling && plan.Takes[Where.Take].Take.Running(now) is var own
            ? (MathF.Abs(Shot.Wrap(goal.Yaw - own.Yaw)) / Deg, Vector3.Distance(goal.Aim, own.Aim)) : default;
        Unplanned(tl, now);
        Line = Where.Take < 0 ? "driver: leaving the start pose" : string.Create(CultureInfo.InvariantCulture,
            $"driver: {(Where.Travelling ? "travelling into" : "in")} take {Where.Take + 1} of {plan.Takes.Count}, {plan.Takes[Where.Take].Take.Move}, moments {plan.Takes[Where.Take].First + 1}–{plan.Takes[Where.Take].Last + 1}, cost {plan.Takes[Where.Take].Judgement.Cost:F0}");
        Spent(field, tests, priced);
        Profiled(now, tick0);
        (Goal, Shown) = (goal, motion.Current);
        return goal;
    }

    /// <summary>Strikes while it had the picture that no take of the plan was for as they struck, each with why, for the tests.</summary>
    public List<string> UnplannedNotes { get; } = [];

    /// <summary>Plans put in place over moments with no take, or with a take over no moments (the idle orbit, with no moments, aside).</summary>
    public List<string> EmptyNotes { get; } = [];

    private void Unplanned(BattleTimeline tl, int now)
    {
        foreach (var r in tl.Actions.SelectMany(a => a.Results).Where(r => r.Strike == now))
        {
            if (Plan is not null && _takeBeats.Any(b => b.Contains(r.Beat)))
                continue;
            UnplannedNotes.Add(string.Create(CultureInfo.InvariantCulture,
                $"{now}: {r.Target.Sheet.Name} struck, {(Plan is null ? "no plan yet" : $"no take for it among {Plan.Takes.Count}")}, {now - _begin} ticks into the sequence{(_pending is { } p ? $", a plan being made since {p.Began} ({p.Why})" : "")}; plan made {Plan?.Now}, beyond {_beyond}, takes' moments {(Plan is null ? "" : string.Join(",", Plan.Takes.Select(x => $"{x.First}-{x.Last}")))}, take beats {string.Join(",", _takeBeats.Select(b => b.Count))}, moments now {string.Join(",", CameraMoments.Of(tl, _composer!.BodyAt, _fieldTuning!, _battle!.Combatants).Select(m => $"{m.Start}-{m.End}[{string.Join(" ", m.Strikes.Select(s => $"{s.Tick}{(s.Beat == r.Beat ? "*" : "")}{(_takeBeats.Any(b => b.Contains(s.Beat)) ? "k" : "")}"))}]"))}, version {tl.Version}/{_version} complete {tl.Complete}; last events: {string.Join(" / ", _history.TakeLast(4))}"));
        }
    }

    /// <summary>The slowest tick's wall time (<see cref="CameraProfile"/>), for measuring only.</summary>
    public (int Tick, double Ms) Slowest { get; private set; }

    /// <summary>The last tick's wall time in <see cref="Step"/> (<see cref="CameraProfile"/>), and whether a hurried plan was given work
    /// in it, for measuring only.</summary>
    public double TickMs { get; private set; }

    public bool TickRushed => _tickRushed;

    /// <summary>Every tick it spent planning work on: the tick, its wall time and its counted work, for measuring only: what a tuning
    /// pass sets <see cref="CameraTuning.PlannerBudget"/> by, with <see cref="CameraChain.Planning.Calibration"/>'s cost of a unit.</summary>
    public List<(int Tick, double Ms, long Work)> PlanningTicks { get; } = [];

    private void Profiled(int now, long since)
    {
        var ms = TickMs = CameraProfile.Ms(CameraProfile.Now - since);
        if (Work.Planned > 0)
            PlanningTicks.Add((now, ms, Work.Planned));
        if (ms > Slowest.Ms)
            Slowest = (now, ms);
    }

    private void Spent(CameraField field, int tests, long priced)
    {
        Work = (priced, field.Arena.SightTests - tests);
        MostWork = (Math.Max(MostWork.Planned, Work.Planned), Math.Max(MostWork.Sight, Work.Sight));
        if (!_tickRushed)
            MostOrdinary = Math.Max(MostOrdinary, priced);
    }

    private bool _tickRushed;

    /// <summary>The most work in a tick no hurried plan was given work in: the budget, passed by at most one step (<see cref="MostStep"/>).</summary>
    public long MostOrdinary { get; private set; }

    /// <summary>Takes held past their move's end (a lull, a turn slow to open, the battle over): run on, and turned back (section 10).</summary>
    public int RanOn { get; private set; }

    public int TurnedBack { get; private set; }

    /// <summary>
    /// A take that runs long (section 10): held past its move's end, the move runs on (<see cref="CameraTake.Running"/>) while the pose
    /// <see cref="CameraTuning.PlannerRunOnLook"/> on still passes the scorer's cheap judgement (the eye, the pitch, the take's subjects in
    /// frame), judged as it ends and every <see cref="CameraTuning.PlannerRunOnLook"/> after; else it's turned into the opposite move from
    /// where it is, which the mover's caps ease into. It never stops.
    /// </summary>
    private void RunOn(BattleTimeline tl, CameraField field, CameraTuning t, int now)
    {
        if (Plan is not { } plan || t.PlannerRunOnLook <= 0)
            return;
        var i = Index(plan, now);
        if (i < 0 || i >= plan.Takes.Count)
            return;
        var held = plan.Takes[i];
        var take = held.Take;
        var past = now - take.End;
        if (past < 1 || (past - 1) % t.PlannerRunOnLook != 0 || i + 1 < plan.Transitions.Count && plan.Transitions[i + 1].Leave <= now)
            return;
        if (past == 1)
            RanOn++;
        var look = now + t.PlannerRunOnLook;
        var who = i < _takeBeats.Count
            ? tl.Actions.SelectMany(a => a.Results).Where(r => _takeBeats[i].Contains(r.Beat)).SelectMany(r => (Combatant?[])[r.Target, r.Source]).OfType<Combatant>().Distinct()
            : [];
        var subjects = who.Select(c => field.Place(c, look) is { } at ? new CameraSubject(c, at, 1) : null).OfType<CameraSubject>().ToList();
        var judged = CameraScorer.Judge(take.Running(look), new CameraInstant(look, [], subjects, field.BodiesAt(look)), field.Arena, sight: false);
        if (judged.Allowed)
            return;
        // The opposite move from the pose now, over the take's own length: the turn and the distance's change undone, the aim and the
        // pitch held.
        var pose0 = take.Running(now);
        var span = Math.Max(1, take.End - take.Start);
        var back = new CameraTake(Opposite(take.Move), pose0, pose0 with { Yaw = pose0.Yaw - take.Turn, Distance = MathF.Max(0.5f, pose0.Distance - (take.To.Distance - take.From.Distance)) },
            now, now + span, -take.Turn);
        Plan = plan with { Takes = [.. plan.Takes.Take(i), held with { Take = back }, .. plan.Takes.Skip(i + 1)] };
        _change = "turned back";
        TurnedBack++;
        Note(string.Create(CultureInfo.InvariantCulture, $"{now}: take {i + 1} ran long, its pose {t.PlannerRunOnLook} ticks on refused ({judged.Refusal}): turned into {back.Move}"));
    }

    private static TakeMove Opposite(TakeMove m) => m switch
    {
        TakeMove.OrbitLeft => TakeMove.OrbitRight,
        TakeMove.OrbitRight => TakeMove.OrbitLeft,
        TakeMove.PushInLeft => TakeMove.PullOutRight,
        TakeMove.PushInRight => TakeMove.PullOutLeft,
        TakeMove.PullOutLeft => TakeMove.PushInRight,
        TakeMove.PullOutRight => TakeMove.PushInLeft,
        TakeMove.TruckLeft => TakeMove.TruckRight,
        TakeMove.CloseInLeft => TakeMove.PullOutRight,
        TakeMove.CloseInRight => TakeMove.PullOutLeft,
        _ => TakeMove.TruckLeft,
    };

    /// <summary>The take index on tick <paramref name="tick"/>: the last whose transition has left, -1 before any.</summary>
    public static int Index(CameraChainPlan plan, int tick)
    {
        var n = -1;
        for (var i = 0; i < plan.Transitions.Count; i++)
        {
            if (plan.Transitions[i].Leave <= tick)
                n = i;
        }
        return n;
    }

    private static bool Travelling(CameraChainPlan plan, int tick)
    {
        var n = Index(plan, tick);
        return n >= 0 && !plan.Transitions[n].Cut && tick < plan.Transitions[n].Arrive;
    }

    /// <summary>The mover's caps while it drives: the watch's turn (<see cref="CameraTuning.StopTurnAcceleration"/>, top speed
    /// <see cref="CameraTuning.StopTurnSpeed"/>), the travel's aim (<see cref="CameraTuning.TravelAcceleration"/>), the pitch's rate.</summary>
    private static void Caps(CappedMotion motion, CameraTuning t)
    {
        var caps = t.Caps;
        if (t.StopTurnAcceleration < caps.Turn)
            caps = caps with { Turn = t.StopTurnAcceleration, TurnSettle = caps.TurnSettle * MathF.Sqrt(t.StopTurnAcceleration / MathF.Max(caps.Turn, 1e-3f)) };
        if (t.TravelAcceleration > caps.Aim)
            caps = caps with { Aim = t.TravelAcceleration, Settle = caps.Settle * MathF.Sqrt(t.TravelAcceleration / MathF.Max(caps.Aim, 1e-3f)) };
        motion.Caps = caps;
        motion.TurnSpeedMost = t.StopTurnSpeed * Deg;
        motion.PitchSpeedMost = t.ControlPitchRate * Deg;
        motion.CarryEased = false;
        motion.MostFollowed = (0, 0);
        motion.NearestDistance = MathF.Min(t.NearestDistance, motion.Current.Distance);
    }

    /// <summary>The goal's speeds from its pose this tick to the next's, as <see cref="CappedMotion.Step(Shot, ValueTuple{Vector3, float, float, float}, Shot?)"/> takes them.</summary>
    private static (Vector3 Aim, float Yaw, float Pitch, float Distance) Speeds(Shot a, Shot b) =>
        ((b.Aim - a.Aim) * 60, Shot.Wrap(b.Yaw - a.Yaw) * 60, (b.Pitch - a.Pitch) * 60, MathF.Log(MathF.Max(b.Distance, 1e-3f) / MathF.Max(a.Distance, 1e-3f)) * 60);

    /// <summary>The pose held while no plan is in place: the lead-in's end, or where the camera came to rest as the sequence began.</summary>
    private Shot _hold;

    /// <summary>What the pose drawn last tick was on (the plan, the lead-in, the hold): a change under the camera bridges.</summary>
    private object? _drawnOf;

    private static readonly object Leading = new(), Holding = new();

    /// <summary>The bridge in flight: the tick it began, its path, and the path's pose and the next where it joins.</summary>
    private (int Begin, CameraPath Path, (Shot Pose, Shot Next) Joins)? _bridge;

    /// <summary>The longest a bridge is looked for over, drawn ticks.</summary>
    private const int BridgeMost = 180;

    /// <summary>Whether the pose drawn this tick is on a bridge, not the path itself.</summary>
    public bool Bridging { get; private set; }

    /// <summary>Every bridge: the drawn tick it began, its ticks, its kind (what the path under the camera changed to), and whether it
    /// fit the watch's limits.</summary>
    public List<(int Tick, int Ticks, BridgeKind Kind, bool Fits)> Bridges { get; } = [];

    // What last put a plan in place: the planning's reason, or a take turned back.
    private string _change = "";

    // The path on drawn tick k: the lead-in while it's ridden, the plan, or the pose held.
    private Shot PathAt(int k) => LeadAt(k, Plan) ?? Plan?.At(k) ?? _hold;

    /// <summary>The pose drawn on drawn tick <paramref name="k"/> as things stand: the path, and the bridge onto it while one is in flight.</summary>
    private Shot DrawnAt(int k) => _bridge is { } b && k - b.Begin < b.Path.Ticks + b.Path.EaseTicks ? b.Path.At(k - b.Begin, PathAt(k)) : PathAt(k);

    /// <summary>
    /// Draws this tick (section 10): the pose is the path's, the plan's pose for the tick (<see cref="CameraChainPlan.At"/>), the lead-in's
    /// or the pose held, put on the old camera's mover with its speeds (<see cref="CappedMotion.Take"/>) as the follow camera and the aim
    /// put theirs, so nothing chases it. Where the path under the camera changed since the last tick (a first plan, a replan or repair
    /// that changed the take shown or the transition in flight, a take turned back), a bridge takes the pose and speeds drawn onto it
    /// within the watch's limits; a cut is a cut.
    /// </summary>
    private Shot Draw(CappedMotion motion, int now, bool cut, CameraTuning t)
    {
        object on = LeadAt(now, Plan) is not null ? Leading : (object?)Plan ?? Holding;
        // The aim's pan ridden in is the aim's own path going on (section 12): taken up as it is, at its own rate, as before.
        if (cut || on == Leading && _drawnOf is null)
            _bridge = null;
        else if (!ReferenceEquals(on, _drawnOf))
        {
            // A plan from the camera, not yet left: it starts where the camera comes to rest, so its first transition leaves once the
            // bridge has slowed it there (never both moving it at once, which no bridge onto a path speeding up at the limit can join).
            if (Plan is { Start: { } start } pl && ReferenceEquals(on, pl) && pl.Transitions.Count > 0 && pl.Transitions[0] is { Cut: false } tr0 && now <= tr0.Leave)
            {
                var l = PathLimits.Of(t);
                var (y0, p0, d0) = motion.Speeds;
                var v = new PoseAxes(motion.AimSpeed, y0, p0, d0);
                var c = (v * (1 / 60f)).Onto(motion.Current);
                for (var n = 1; n <= 60; n++)
                {
                    if (!CameraPath.Between(c, v, start, default, n, l).Fits)
                        continue;
                    var later = now + n;
                    if (later > tr0.Leave && later + tr0.Ticks <= (pl.Transitions.Count > 1 ? pl.Transitions[1].Leave : int.MaxValue))
                    {
                        Plan = pl with { Transitions = [tr0 with { Leave = later, There = tr0.There - (later - tr0.Leave) }, .. pl.Transitions.Skip(1)] };
                        on = Plan;
                    }
                    break;
                }
            }
            Bridge(motion, now, t, on == Leading ? BridgeKind.LeadIn : on == Holding ? BridgeKind.Hold : _drawnOf is not CameraChainPlan ? BridgeKind.FirstPlan
                : _change.StartsWith("repair", StringComparison.Ordinal) || _change.Contains("from the mover", StringComparison.Ordinal) ? BridgeKind.Repair
                : _change == "turned back" ? BridgeKind.TurnedBack : _change.StartsWith("extended", StringComparison.Ordinal) ? BridgeKind.Extension : BridgeKind.Replan);
        }
        // A transition whose own path wouldn't fit the watch's limits (its time given was short for the moves either end) is taken
        // over by a bridge into the take, given the time it needs: more time, never a limit broken.
        if (!cut && _bridge is null && Plan is { } fp && ReferenceEquals(on, fp) && Index(fp, now) is var fi and >= 0 && fp.Transitions[fi] is { Cut: false, Need: > 0 } ft
            && now >= ft.Leave && now < ft.Arrive && !fp.Path(fi).Fits)
            Bridge(motion, now, t, BridgeKind.Short, ft.Arrive - now);
        _drawnOf = on;
        Riding = on == Leading;
        var goal = DrawnAt(now);
        var next = DrawnAt(now + 1);
        Bridging = _bridge is { } b && now - b.Begin < b.Path.Ticks + b.Path.EaseTicks;
        if (_bridge is { } e && now + 1 - e.Begin >= e.Path.Ticks + e.Path.EaseTicks)
            _bridge = null;
        var (aim, yaw, pitch, distance) = Speeds(goal, next);
        motion.Take(goal, aim, yaw, pitch, distance);
        _ahead = (now + 1, next, DrawnAt(now + 2));
        return goal;
    }

    /// <summary>Where the camera would have been drawn next tick and the tick after, as things stood: what a change of path bridges from.</summary>
    private (int Tick, Shot Pose, Shot Next)? _ahead;

    // A bridge from where the camera was going this tick, at the speeds it had, onto the path now, if they're apart by more than a hair;
    // a path the same where the camera is (a replan keeping the takes it's in) keeps any bridge in flight.
    private void Bridge(CappedMotion motion, int now, CameraTuning t, BridgeKind why, int least = 1)
    {
        Shot on;
        PoseAxes v;
        if (_ahead is { } a && a.Tick == now)
            // Its speed at this tick, between the step drawn and the one it was to take.
            (on, v) = (a.Pose, PoseAxes.Between(motion.Current, a.Next) * 30);
        else
        {
            var (y0, p0, d0) = motion.Speeds;
            v = new PoseAxes(motion.AimSpeed, y0, p0, d0);
            on = (v * (1 / 60f)).Onto(motion.Current);
        }
        // A bridge in flight goes on where the path it joins is the same where it joins it.
        if (_bridge is { } inFlight && now - inFlight.Begin < inFlight.Path.Ticks + inFlight.Path.EaseTicks)
        {
            var end = inFlight.Begin + inFlight.Path.Ticks;
            if (Hair(inFlight.Joins.Pose, PathAt(end), PoseAxes.Between(inFlight.Joins.Pose, inFlight.Joins.Next), PoseAxes.Between(PathAt(end), PathAt(end + 1))))
                return;
        }
        _bridge = null;
        var (p, p1) = (PathAt(now), PathAt(now + 1));
        if (least <= 1 && Hair(on, p, v * (1 / 60f), PoseAxes.Between(p, p1)))
            return;
        // A path of its own from the pose and speeds drawn to the path's pose and speeds some ticks on, within the watch's limits: the
        // least ticks that fit without passing where it's headed, else (the camera already moving past it) the least that fit at all;
        // so a slow move goes on onto the path's.
        var l = PathLimits.Of(t);
        var unfit = Plan is { } up
            ? up.Transitions.Select((tr, i) => (tr, i)).Where(x => x.tr is { Cut: false, Need: > 0 } && x.tr.Arrive > now && !up.Path(x.i).Fits).Select(x => (x.tr.Leave, x.tr.Arrive)).ToList()
            : [];
        // A cut ahead ends any bridge: one joins before it or not at all.
        var barrier = Plan?.Transitions.Where(x => x.Cut && x.Leave > now).Select(x => x.Leave).DefaultIfEmpty(int.MaxValue).Min() ?? int.MaxValue;
        CameraPath? found = null;
        // Without passing where it's headed within a second; else (a hair of speed the other way, or the camera already going past) the
        // least that fits at all.
        for (var n = least; n <= Math.Max(60, least + 60) && found is null; n++)
            Try(n, true, out found);
        var most = Math.Max(BridgeMost, Plan is { } bp && Index(bp, now) is var bi and >= 0 && bi < bp.Transitions.Count ? bp.Transitions[bi].Arrive - now + 60 : 0);
        for (var n = least; n <= Math.Max(most, least + 60) && found is null; n++)
            Try(n, false, out found);
        // Nothing joins the path before the plan cuts: the camera slows to rest at the limits, and the cut takes it from there.
        if (found is null && barrier < int.MaxValue)
        {
            var ticks = (int)MathF.Ceiling(MathF.Max(MathF.Max(v.Aim.Length() / l.Aim, MathF.Abs(v.Yaw) / l.Turn), MathF.Max(MathF.Abs(v.Pitch) / l.Pitch, MathF.Abs(v.Log) / l.Zoom)) * 60) + 1;
            // Every axis slowing evenly over the slowest's time: each within its limit, and none turning back.
            var rest = (v * (ticks / 120f)).Onto(on);
            for (var n = ticks; n <= ticks + 30 && found is null; n++)
                found = CameraPath.Between(on, v, rest, default, n, l, true, exact: true) is { Fits: true } c ? c : null;
        }
        var path = found ?? Path(BridgeMost, false);
        _bridge = (now, path, (PathAt(now + path.Ticks), PathAt(now + path.Ticks + 1)));
        Bridges.Add((now, path.Ticks, why, found is not null));

        bool Try(int n, bool once, out CameraPath? fit)
        {
            fit = null;
            // Never joining inside a transition whose own path doesn't fit the limits: past its arrival.
            if (now + n >= barrier || unfit.Any(u => now + n > u.Leave && now + n < u.Arrive))
                return false;
            var c = Path(n, once);
            fit = c.Fits ? c : null;
            return c.Fits;
        }

        CameraPath Path(int n, bool once)
        {
            var (to, to1) = (PathAt(now + n), PathAt(now + n + 1));
            return CameraPath.Between(on, v, to, PoseAxes.Between(to, to1) * 60, n, l, once, exact: true);
        }
    }

    // Two poses and their steps a tick apart within a hair of each other.
    private static bool Hair(Shot a, Shot b, PoseAxes va, PoseAxes vb)
    {
        var e = PoseAxes.Between(b, a);
        var ev = va + vb * -1;
        return e.Aim.Length() < 1e-3f && MathF.Abs(e.Yaw) < 1e-4f && MathF.Abs(e.Pitch) < 1e-4f && MathF.Abs(e.Log) < 1e-4f
            && ev.Aim.Length() < 0.02f / 60 && MathF.Abs(ev.Yaw) < 2e-3f / 60 && MathF.Abs(ev.Pitch) < 2e-3f / 60 && MathF.Abs(ev.Log) < 2e-3f / 60;
    }

    /// <summary>Where the camera comes to rest from the pose drawn and its speeds, each axis slowing at the watch's limit, and the ticks it takes.</summary>
    private static (Shot Pose, int Ticks) Stop(CappedMotion motion, CameraTuning t)
    {
        var l = PathLimits.Of(t);
        // From where it goes on to next tick, as the bridge sets off from there.
        var (y, p, d) = motion.Speeds;
        var a = motion.AimSpeed;
        var c = (new PoseAxes(a, y, p, d) * (1 / 60f)).Onto(motion.Current);
        var pose = new Shot(c.Aim + a * (a.Length() / (2 * l.Aim)), c.Yaw + y * MathF.Abs(y) / (2 * l.Turn), c.Pitch + p * MathF.Abs(p) / (2 * l.Pitch),
            c.Distance * MathF.Exp(d * MathF.Abs(d) / (2 * l.Zoom)));
        var ticks = (int)MathF.Ceiling(MathF.Max(MathF.Max(a.Length() / l.Aim, MathF.Abs(y) / l.Turn), MathF.Max(MathF.Abs(p) / l.Pitch, MathF.Abs(d) / l.Zoom)) * 60) + 1;
        return (pose, ticks);
    }

    /// <summary>
    /// Repair (section 10): the next strike within <see cref="CameraTuning.PlannerLook"/> the mover would have unseen along the chain is
    /// planned for again from the mover as it is, once; if that still leaves it unseen, a cut to the take that holds it, counted, once it's
    /// within <see cref="CameraTuning.ChainLead"/>.
    /// </summary>
    private long Check(BattleTimeline tl, BattleComposer composer, CappedMotion motion, CameraField field, CameraTuning t, int now, long left, ref bool cut)
    {
        long priced = 0;
        foreach (var r in tl.Actions.SelectMany(a => a.Results).Where(r => r.Strike > now && r.Strike - now <= t.PlannerLook).OrderBy(r => r.Strike))
        {
            var state = _repaired.GetValueOrDefault(r.Beat);
            if (state >= 2)
                continue;
            // Only a strike the plan was made for: one past its horizon is planned as the plan is extended, not repaired from a take
            // running on past its end.
            if (_beyond && !_takeBeats.Any(b => b.Contains(r.Beat)))
                continue;
            if (Unseen(r, field) is not { } why)
                continue;
            if (state == 0)
            {
                _repaired[r.Beat] = 1;
                Repairs++;
                Note(string.Create(CultureInfo.InvariantCulture, $"{now}: repair, {r.Target.Sheet.Name} struck at {r.Strike} would go unseen ({why}): planned again from the mover"));
                priced += Make(tl, composer, motion, field, t, keep: false, "repair", left, r.Beat);
                if (_pending is not null && r.Strike - now > t.ChainLead)
                    return priced;
            }
            // A repair still being made is finished at once only when the strike is within the lead.
            if (_pending is { Why: "repair" })
            {
                if (r.Strike - now > t.ChainLead)
                    return priced;
                _pending.Rushed = true;
                priced += Advance(motion, field, t, now, left - priced);
            }
            if (state <= 1 && _repaired[r.Beat] == 1 && Unseen(r, field) is null)
                continue;
            if (r.Strike - now > t.ChainLead)
                return priced;
            // A cut, last: to the take that holds the strike, as it runs then.
            _repaired[r.Beat] = 2;
            var plan = Plan!;
            var own = SeenOn(plan, r, field);
            var i = Index(plan, r.Strike);
            // The cut lands on a pose verified to see the strike: the take holding it if it does, else the cheapest candidate the repair
            // made that does, judged with sight in cost order.
            var subject = new ShotSubject((r.TargetAt ?? field.Place(r.Target, r.Strike))!.Value, r.Target.Body.ScaledRadius);
            var holding = i >= 0 ? plan.Takes[i].Take : null;
            var verified = "the take holding it";
            if (holding is null || field.Arena.Sees(holding.Running(r.Strike), subject, field.BodiesAt(r.Strike)) is not null)
            {
                var (seeing, tried) = _lastPlanning?.Seeing(subject, r.Strike, t.PlannerCutTries, _lastPlanning.Apart ? field : null) ?? (null, 0);
                verified = seeing is null ? $"none of {tried} candidates sees it" : $"candidate {tried} in cost order";
                if (seeing is not null)
                {
                    var k = Math.Max(i, 0);
                    if (k < plan.Takes.Count && i >= 0)
                        plan = plan with { Takes = [.. plan.Takes.Take(k), plan.Takes[k] with { Take = seeing }, .. plan.Takes.Skip(k + 1)] };
                    else
                    {
                        // No take of the plan holds the strike (the plan's first leaves after it, or it has none): the take cut to is
                        // the plan's first, for the strike's moment, held through its hold, so the replan behind it has till then.
                        k = 0;
                        plan = plan with
                        {
                            Takes = [new ChainTake(seeing, 0, 0, new CameraJudgement(null, []), Math.Max(now, r.HoldEnd), Math.Max(now, r.Strike - t.ChainLead))],
                            Transitions = [new CameraTransition(0, 0, 0, 0, 0, true, now, [])],
                        };
                        _takeBeats = [[r.Beat]];
                        _takeSubjects = [[subject]];
                    }
                    (i, holding) = (k, seeing);
                }
            }
            var to = holding?.Running(now) ?? plan.At(now) ?? motion.Current;
            motion.Cut(to);
            Plan = plan;
            _bridge = null;
            cut = true;
            Cuts++;
            var still = Unseen(r, field);
            CutNotes.Add(string.Create(CultureInfo.InvariantCulture, $"{now}: cut for {r.Target.Sheet.Name} struck at {r.Strike}, unseen ({why}) after planning again, at the chain's own pose {(own is null ? "seen" : $"unseen ({own})")}; cut to {verified}; {(still is null ? "seen from the cut" : $"still unseen from the cut ({still})")}"));
            Note(CutNotes[^1]);
            // Everything after is planned from the cut, riding the take cut to.
            if (i >= 0)
            {
                var take = plan.Takes[i];
                Plan = plan with
                {
                    Takes = [.. plan.Takes.Take(i + 1)],
                    Transitions = [.. plan.Transitions.Take(i), new CameraTransition(0, 0, 0, 0, 0, true, now, [new(CameraChain.Cut, t.ChainCut)]), ],
                };
                _takeBeats = [.. _takeBeats.Take(i + 1)];
                _takeSubjects = [.. _takeSubjects.Take(i + 1)];
                priced += Make(tl, composer, motion, field, t, keep: true, "after a repair's cut", left - priced);
            }
            return priced;
        }
        return priced;
    }

    /// <summary>
    /// Whether the pose drawn as <paramref name="r"/> strikes (<see cref="DrawnAt"/>: the plan's, or a bridge onto it) leaves its target
    /// unseen. Kept while the plan, the cuts and the bridge are the same: one sight test a strike a plan, not one a tick.
    /// </summary>
    private CameraRefusal? Unseen(ScheduledResult r, CameraField field)
    {
        if (Plan is not { } plan || (r.TargetAt ?? field.Place(r.Target, r.Strike)) is not { } at)
            return null;
        var bridge = _bridge?.Begin ?? int.MinValue;
        if (!ReferenceEquals(_seenPlan, plan) || _seenCuts != Cuts || _seenBridge != bridge)
        {
            _seen.Clear();
            (_seenPlan, _seenCuts, _seenBridge) = (plan, Cuts, bridge);
        }
        if (_seen.TryGetValue((r.Beat, r.Strike), out var known))
            return known;
        return _seen[(r.Beat, r.Strike)] = field.Arena.Sees(DrawnAt(r.Strike), new ShotSubject(at, r.Target.Body.ScaledRadius), field.BodiesAt(r.Strike));
    }

    private readonly Dictionary<(Beat, int), CameraRefusal?> _seen = [];
    private CameraChainPlan? _seenPlan;
    private int _seenCuts, _seenBridge;

    /// <summary>A plan being made a budget a tick (<see cref="CameraChain.Planning"/>): what it was begun from and for.</summary>
    private sealed record Pending(CameraChain.Planning? Planning, CameraChainPlan? Over, int Kept, IReadOnlyList<CameraMoment> Moments, string Why,
        string? Dropped, int Began, int Tests, long Wall, string Signature)
    {
        /// <summary>Not done on the tick it's needed: given up to <see cref="CameraTuning.PlannerHurryMost"/> a tick, judging no more candidates.</summary>
        public bool Rushed { get; set; }

        /// <summary>Whether moments past its horizon wait, as the timeline now holds them: a version risen with the same moments in the horizon may add some.</summary>
        public bool Beyond { get; set; }

        /// <summary>The tick it's needed by, or none (a plan from the mover, needed as soon as it can be).</summary>
        public int? Due { get; init; }

        /// <summary>Searched apart (<see cref="CameraTuning.PlannerThread"/>): the field it was begun with, its own arena and places frozen.</summary>
        public CameraField? Own { get; init; }

        /// <summary>Searched apart: its number among the session's (<see cref="SearchTape.Begun"/>), or -1 with no session's account.</summary>
        public int Number { get; init; } = -1;

        /// <summary>Replaying a tape's landings: the times it's found not yet done before it lands, as played (never, for one with none).</summary>
        public int? TapedPolls { get; init; }

        /// <summary>Planned again after a plan that landed late didn't join the camera: it stands.</summary>
        public bool Again { get; init; }

        /// <summary>The times it has been found not yet done.</summary>
        public int Polls { get; set; }
    }

    private Pending? _pending;

    /// <summary>The work spent planning in the drawn tick being stepped, which never passes <see cref="CameraTuning.PlannerHurryMost"/>.</summary>
    private long _tickWork;

    /// <summary>Work and moments over every plan finished, for the work a moment is expected to cost.</summary>
    private (long Work, int Moments) _measured;

    private long MomentWork(CameraTuning t) => _measured.Moments > 0 ? Math.Max(1, _measured.Work / _measured.Moments) : t.PlannerMomentWork;

    /// <summary>The tick the <paramref name="k"/>th take of <paramref name="plan"/> may be left on, its last kept.</summary>
    private static int Due(CameraChainPlan plan, int k) => k <= 0 ? int.MinValue : Math.Max(plan.Takes[k - 1].Ready, plan.Transitions[k - 1].Arrive);

    /// <summary>Plans hurried, not done on the tick they were needed (a replan as its last kept take could be left, a repair within the lead).</summary>
    public int Hurried { get; private set; }

    /// <summary>For each replan behind kept takes that was hurried, the ticks it was finished past the tick it was needed by.</summary>
    public List<int> HurriedLate { get; } = [];

    /// <summary>Each hurried replan: when, why, and its work by phase.</summary>
    public List<string> HurriedNotes { get; } = [];
    private CameraChain.Planning? _lastPlanning;
    private string _signature = "";

    /// <summary>Plans whose work reached <see cref="CameraTuning.PlannerMostWork"/>.</summary>
    public int Capped { get; private set; }

    /// <summary>Each sequence's first plan: drawn ticks from the sequence's beginning to its riding, for the tests and the tape.</summary>
    public List<int> FirstLate { get; } = [];

    /// <summary>
    /// Begins a plan (section 10, "Replanning"): with <paramref name="keep"/>, the takes shown and travelled to stay, unless a strike in
    /// them would go unseen, and the moments after them are planned from where the last ends; else everything from the mover, from where
    /// it comes to rest, priced from the tick it gets there. The plan is made <see cref="CameraTuning.PlannerBudget"/> work a tick
    /// (<see cref="Advance"/>); meanwhile the camera rides the plan it has, or keeps the aim's pose. Moments the same as those planned last
    /// aren't planned again. Returns the work spent.
    /// </summary>
    private long Make(BattleTimeline tl, BattleComposer composer, CappedMotion motion, CameraField field, CameraTuning t, bool keep, string why, long left, Beat? through = null, bool all = false)
    {
        var now = tl.Now;
        (_version, _complete) = (tl.Version, tl.Complete);
        var moments = CameraMoments.Of(tl, composer.BodyAt, t, _battle!.Combatants);
        var k = keep && Plan is { } old ? all ? old.Takes.Count : Index(old, now) + 1 : 0;
        IReadOnlyList<CameraMoment> rest = moments;
        string? dropped = null;
        // The view the player's turn left isn't a take to keep (rule 10): where the plan's first take is still it, its aim where the
        // sequence began and its yaw near, rule 9's keep doesn't hold it, and everything the timeline holds is planned from the mover.
        var leftover = k > 0 && LeftoverAim(t) > 0 && Leftover(Plan!.Takes[0].Take, t);
        if (leftover)
        {
            (k, dropped) = (0, "the first take is the view the turn left (rule 10)");
            LeftoverDropped++;
        }
        if (k > 0)
        {
            var old2 = Plan!;
            var beats = _takeBeats.Take(k).SelectMany(b => b).ToHashSet();
            var fixedEnd = old2.Takes[k - 1].Ready;
            if (moments.Any(m => m.Strikes.Any(s => beats.Contains(s.Beat)) && !m.Strikes.All(s => beats.Contains(s.Beat))))
            {
                dropped = "a moment of theirs joined to one after";
                JoinedDropped++;
            }
            else if (tl.Actions.SelectMany(a => a.Results).FirstOrDefault(r => beats.Contains(r.Beat) && r.Strike >= now && SeenOn(old2, r, field) is not null) is { } unseen)
                dropped = $"{unseen.Target.Sheet.Name} struck at {unseen.Strike} would go unseen in them (rule 9's exception)";
            if (dropped is null)
                rest = [.. moments.Where(m => m.Strikes.Count > 0 ? !m.Strikes.All(s => beats.Contains(s.Beat)) : m.Start >= fixedEnd)];
            else
                k = 0;
        }
        // Any plan from the mover, keeping no takes (a sequence's first, a repair's, a replan that dropped its takes), plans the first
        // plan's horizon and extends behind it, so it's in place in a few ticks; the plan there was is ridden meanwhile.
        // Behind kept takes, what must be ready as the last may be left is the next take: the plan covers PlannerReplanHorizon moments,
        // more only as their expected work fits the budget over the ticks till then, the rest extended behind it as it's ridden.
        var first = k == 0;
        var horizon = first && !leftover && t.PlannerFirstHorizon > 0 ? t.PlannerFirstHorizon : t.PlannerHorizon;
        // The rail (PlannerRail, where the search is apart): every plan, a sequence's first and a replan behind kept takes alike, covers
        // what the timeline holds up to PlannerRailHorizon, so the take before a strike is chosen knowing the strike; the budget's sizing
        // below is the pumped planner's.
        if (Rail(t))
            // Planned again after a late plan didn't join the camera: one moment, so it lands in a tick or two from where the camera is,
            // the rest extended behind it.
            horizon = _again ? 1 : t.PlannerRailHorizon;
        else if (!first && t.PlannerReplanHorizon > 0 && t.PlannerBudget > 0)
        {
            var fits = (long)Math.Max(0, Due(Plan!, k) - now) * t.PlannerBudget / Math.Max(1, MomentWork(t));
            var most = t.PlannerHorizon > 0 ? t.PlannerHorizon : int.MaxValue;
            horizon = (int)Math.Clamp(fits, Math.Min(t.PlannerReplanHorizon, most), most);
        }
        // A repair plans at least through the moment of the strike it's for, so it can't trade that strike for a cut into an earlier one.
        if (through is { } beat && horizon > 0)
            horizon = Math.Max(horizon, rest.ToList().FindIndex(m => m.Strikes.Any(s => s.Beat == beat)) + 1);
        var beyond = horizon > 0 && rest.Count > horizon;
        var held = rest.Count;
        if (beyond)
            rest = [.. rest.Take(horizon)];
        if (first && Plan is null)
            FirstCovers.Add((now, rest.Count, held));
        // A replan with nothing new to plan isn't one: the same moments after the same kept takes, or none after them all.
        var signature = Signature(rest, k);
        // Either way what lies past the horizon is as the timeline holds it now: a version risen with the same moments in the horizon
        // can add moments after it, which only an extension plans (tape 180651's 3970 to 4307, four strikes no take was for).
        if (_pending is { } going && going.Signature == signature)
        {
            going.Beyond = beyond;
            return Advance(motion, field, t, now, left);
        }
        if (keep && Plan is not null && _pending is null && (signature == _signature || rest.Count == 0 && k == Plan.Takes.Count))
        {
            _beyond = beyond;
            return 0;
        }
        Plans++;
        if (why.StartsWith("replanned", StringComparison.Ordinal))
            Replans++;
        var dice = CameraDice.For(_seed, tl.Actions.Count > 0 ? tl.Actions[0].Index : 0).Fork(Plans);
        Shot present;
        if (k > 0)
        {
            var last = Plan!.Takes[k - 1];
            present = last.Take.Running(Math.Max(last.Ready, Plan.Transitions[k - 1].Arrive));
        }
        else
            present = StartOf(motion, now, t).Pose;
        if (t.PlannerThread != 0 && rest.Count > 0)
            return Searched(rest, now, present, dice, k, why, dropped, signature, beyond, motion, field, t, left);
        if (FreezePumped && rest.Count > 0)
        {
            // For measuring only: pumped as ever, on places frozen as it's begun, which sets apart what freezing alone changes.
            var own = FrozenField(t);
            _pending = new Pending(CameraChain.Begin(rest, now, present, dice, own, t.PlannerMostWork), k > 0 ? Plan : null, k, rest, why, dropped, now, 0,
                CameraProfile.Now, signature) { Beyond = beyond, Due = k > 0 ? Due(Plan!, k) : null, Own = own };
            return Advance(motion, field, t, now, left);
        }
        // Nothing left to plan: a search apart for what there was is stopped, as one begun again is.
        if (_pending?.Planning is { Apart: true } gone)
            Cancel(gone);
        var planning = rest.Count == 0 ? null : CameraChain.Begin(rest, now, present, dice, field, t.PlannerMostWork);
        _pending = new Pending(planning, k > 0 ? Plan : null, k, rest, why, dropped, now, field.Arena.SightTests, CameraProfile.Now, signature)
        {
            Beyond = beyond,
            Due = k > 0 ? Due(Plan!, k) : null,
        };
        return Advance(motion, field, t, now, left);
    }

    /// <summary>Each plan from the mover begun before the sequence had one: the drawn tick, the moments it covers and the moments the
    /// timeline held then, for the tests and measuring.</summary>
    public List<(int Tick, int Covers, int Held)> FirstCovers { get; } = [];

    /// <summary>Whether plans are made on the rail: searched apart (<see cref="CameraTuning.PlannerThread"/> 1 or 2) with
    /// <see cref="CameraTuning.PlannerRail"/> on.</summary>
    private static bool Rail(CameraTuning t) => t.PlannerThread != 0 && t.PlannerRail != 0;

    // The view the turn left, not kept as a take (rule 10): on the rail, PlannerRailLeftoverAim; else PlannerLeftoverAim (off).
    private static float LeftoverAim(CameraTuning t) => Rail(t) ? t.PlannerRailLeftoverAim : t.PlannerLeftoverAim;

    /// <summary>Replans and extensions whose first take was the view the turn left, planned from the mover instead (rule 10).</summary>
    public int LeftoverDropped { get; private set; }

    // The view the turn left: the pose the sequence began from (where the camera came to rest), with no aim's pan ridden in. A take is
    // still it while its aim stays within LeftoverAim of that pose's and it begins within LeftoverYaw of its yaw, however long it's run.
    private Shot? _leftover;

    private bool Leftover(CameraTake take, CameraTuning t) => _leftover is { } v
        && Vector3.Distance(take.From.Aim, v.Aim) <= LeftoverAim(t) && Vector3.Distance(take.To.Aim, v.Aim) <= LeftoverAim(t)
        && MathF.Abs(Shot.Wrap(take.From.Yaw - v.Yaw)) <= t.PlannerLeftoverYaw * Deg;

    private static string Signature(IReadOnlyList<CameraMoment> rest, int k) => string.Create(CultureInfo.InvariantCulture,
        $"{k}|{string.Join(";", rest.Select(m => $"{m.Start},{m.End},{m.Lull},{string.Join(".", m.Strikes.Select(x => $"{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(x.Beat)}@{x.Tick}"))}"))}");

    /// <summary>Pumps the plan being made up to <paramref name="left"/> work, and puts it in place once it's done. Returns the work spent.</summary>
    private long Advance(CappedMotion motion, CameraField field, CameraTuning t, int now, long left)
    {
        if (_pending is not { } p)
            return 0;
        long spent = 0;
        if (p.Planning is { Apart: true } apart)
        {
            if (!Landed(p, apart, motion, t, now, out spent))
                return 0;
        }
        else
        {
            // A replan behind takes held fixed is needed by the time the last of them may be left: the camera sets off from it then for
            // what's next. Not done by then, it's hurried: it judges no more candidates, and has up to PlannerHurryMost in a tick, never more.
            if (p.Planning is { Done: false } && p.Due is { } due && now >= due)
                p.Rushed = true;
            if (p.Rushed && p.Planning is { Done: false, Capped: false } late)
            {
                late.Hurry();
                Hurried++;
            }
            var most = t.PlannerHurryMost > 0 && t.PlannerBudget > 0 ? t.PlannerHurryMost : long.MaxValue;
            if (p.Rushed)
            {
                _tickRushed = true;
                left = Math.Max(left, most - _tickWork);
            }
            var bound = left >= most - _tickWork;
            left = Math.Min(left, most - _tickWork);
            if (p.Planning is { } pl && !pl.Done && left > 0)
            {
                Leave(p, pl, motion, now, t);
                spent = pl.Pump(left, within: bound);
                MostStep = Math.Max(MostStep, pl.Largest);
            }
        }
        _tickWork += spent;
        if (p.Planning is { Done: false })
            return spent;
        if (p.Rushed && p.Due is { } d)
        {
            HurriedLate.Add(now - d);
            HurriedNotes.Add(string.Create(CultureInfo.InvariantCulture, $"{now}: {p.Why} begun {p.Began}, due {d}, {p.Moments.Count} moments, work by phase {string.Join("/", p.Planning?.ByPhase ?? [])}, path repairs {p.Planning?.PathRepairs}"));
        }
        if (p.Planning is { } done)
            _measured = (_measured.Work + done.Work, _measured.Moments + p.Moments.Count);
        _pending = null;
        _lastPlanning = p.Planning ?? _lastPlanning;
        CameraChainPlan plan;
        var rest = p.Moments;
        var found = p.Planning?.Result;
        if (rest.Count > 0 && (found is null || found.Takes.Count == 0))
        {
            // A plan that found no path (a hurried one, its groups cut short) is never put in place. Behind kept takes the moments after
            // them are planned again from the mover, keeping none; from the mover, the plan there was is kept, and a repair's cut that
            // follows lands on a candidate verified to see the strike; with none, the slow orbit (rule 4).
            Note(string.Create(CultureInfo.InvariantCulture, $"{now}: {p.Why}, begun at {p.Began}, found no path{(p.Kept > 0 ? $" behind {p.Kept} kept takes" : "")} in work {p.Planning?.Work ?? 0}{(p.Planning?.Capped == true ? " (capped)" : "")}: {(p.Kept > 0 ? "planned again from the mover" : Plan is null ? "the slow orbit" : "the plan kept")}"));
            if (p.Kept > 0 && _composer is { } composer)
            {
                NoPath++;
                return spent + Make(composer.Timeline(), composer, motion, field, t, keep: false, "planned again from the mover, no path behind the kept takes", Math.Max(0, left - spent));
            }
            if (Plan is not null)
                return spent;
            found = null;
        }
        // A plan from the mover searched apart that lands after the tick it was begun (the worker took a while) was priced from where the
        // camera was then: put in place only where it joins the camera where it is now and as it's moving, its way from where the camera
        // comes to rest fitting and no cut in its first transitions; else it's planned again from the mover on this tick, once, and that
        // one stands (rules 7 and 9: a late plan doesn't jump the picture, tape 181708's 1450 and 1488 under PlannerThread 1).
        if (!MendOff && p.Kept == 0 && p.Planning is { Apart: true } && now > p.Began && !p.Again && found is { Takes.Count: > 0 } landedLate
            && Unjoined(landedLate, motion, now, t) is { } unjoined && _composer is { } again)
        {
            Note(string.Create(CultureInfo.InvariantCulture, $"{now}: {p.Why}, begun at {p.Began}, landed {now - p.Began} ticks on and doesn't join the camera ({unjoined}): planned again from the mover"));
            LateAgain++;
            _again = true;
            var made = Make(again.Timeline(), again, motion, field, t, keep: false, "planned again from the mover, the plan landed late", Math.Max(0, left - spent));
            // Whether or not that began a search (nothing may be left to plan): the next plan begun isn't this one.
            _again = false;
            return spent + made;
        }
        _beyond = p.Beyond;
        _signature = p.Signature;
        if (p.Kept > 0)
        {
            // The kept takes are as they were begun from, the start's transitions priced from the tick the plan is left on.
            // The kept takes as they're drawn now: the plan in place, which may have changed under the replan (its first transition left
            // once a bridge had slowed the camera, a take turned back), not as it was when the replan was begun.
            var old3 = Plan is { } cur && cur.Takes.Count >= p.Kept ? cur : p.Over!;
            var after = found;
            plan = old3 with
            {
                Takes = [.. old3.Takes.Take(p.Kept), .. after?.Takes ?? []],
                Transitions = [.. old3.Transitions.Take(p.Kept), .. after?.Transitions ?? []],
                Terms = after?.Terms ?? [],
                TransitionsEvaluated = after?.TransitionsEvaluated ?? 0,
                SightTests = after?.SightTests ?? 0,
                Passes = after?.Passes ?? 0,
            };
            _takeBeats = [.. _takeBeats.Take(p.Kept), .. Beats(after, rest)];
            _takeSubjects = [.. _takeSubjects.Take(p.Kept), .. SubjectsOf(after, rest)];
        }
        else
        {
            // From the camera as it is now, which went on along the plan it rode while this one was made: its start where the camera
            // comes to rest from here, which the bridge slows it onto.
            var (pose, tick) = StartOf(motion, now, t);
            // Kept as priced where the path from there wouldn't fit the time its transition was given.
            plan = found is { } f0 ? f0 with { Start = pose } is var moved && (moved.Transitions.Count == 0 || moved.Transitions[0].Cut || moved.Path(0).Fits) ? moved : f0
                : Idle(motion, pose, now + tick, t);
            _takeBeats = Beats(plan, rest);
            _takeSubjects = SubjectsOf(plan, rest);
            if (Plan is null)
                FirstLate.Add(now - _begin);
        }
        if (p.Planning?.Capped == true)
            Capped++;
        if (rest.Count > 0 && (plan.Takes.Count <= p.Kept || plan.Takes.Any(x => x.Last < x.First)))
            EmptyNotes.Add(string.Create(CultureInfo.InvariantCulture, $"{now}: {p.Why}, begun at {p.Began}, put in place with {plan.Takes.Count - p.Kept} takes for {rest.Count} moments{(plan.Takes.Any(x => x.Last < x.First) ? ", a take over no moments among them" : "")}"));
        Plan = plan;
        _change = p.Why;
        Note(string.Create(CultureInfo.InvariantCulture,
            $"{now}: {p.Why}, begun at {p.Began}; {(p.Kept > 0 ? $"{p.Kept} takes kept, " : p.Dropped is not null ? $"none kept ({p.Dropped}), " : "")}{rest.Count} moments planned, {plan.Takes.Count} takes, cost {plan.Cost:F0}, work {p.Planning?.Work ?? 0}{(p.Planning?.Capped == true ? " (capped)" : "")}, {plan.TransitionsEvaluated} transitions priced, {(p.Own ?? field).Arena.SightTests - p.Tests} sight tests, {plan.Made} made, {plan.Kept} kept, {CameraProfile.Ms(CameraProfile.Now - p.Wall):F1} ms over {now - p.Began + 1} ticks"));
        return spent;
    }

    // Where the plan is left from, as of this tick, for its finishing: priced from the tick it's really left on, never one gone by.
    private void Leave(Pending p, CameraChain.Planning pl, CappedMotion motion, int now, CameraTuning t)
    {
        if (p.Kept > 0)
        {
            var old = p.Over!;
            var last = old.Takes[p.Kept - 1];
            pl.Leaving(new ChainStart(Math.Max(Math.Max(last.Ready, old.Transitions[p.Kept - 1].Arrive), now), last.Take.Move, last.Take.Running));
        }
        else
        {
            // Priced from the camera's real speed now: from where it comes to rest, as it gets there. Every strike is judged on the
            // plan's own path, which is the pose drawn.
            var (_, ticks) = StartOf(motion, now, t);
            pl.Leaving(new ChainStart(now + ticks, _lead is not null && now <= _lead.Value.End ? _leadMove : null) { Last = LastWay(now, ticks) });
        }
    }

    /// <summary>
    /// Begins a plan searched apart (<see cref="CameraTuning.PlannerThread"/> 1 and 2): where every body is drawn frozen as of this tick
    /// and an arena of its own, so the search reads nothing the main thread writes; under 1 searched on the thread pool, under 2 here and
    /// now. The one in flight, if any, is cancelled. Returns the work spent finishing it, if it lands this tick.
    /// </summary>
    private long Searched(IReadOnlyList<CameraMoment> rest, int now, Shot present, CameraDice dice, int k, string why, string? dropped, string signature,
        bool beyond, CappedMotion motion, CameraField field, CameraTuning t, long left)
    {
        if (_pending?.Planning is { Apart: true } going)
            Cancel(going);
        var t0 = CameraProfile.Now;
        var own = FrozenField(t);
        // Replaying a tape that carries the worker's landings: this plan's, by its number in the session, searched here at once and
        // capped where it was found hurried as played; with none (cancelled as played, or in flight as the tape ended) it never lands.
        var log = _battle!.Searches;
        var number = log is null ? -1 : log.Begun++;
        TapedSearch? taped = null;
        if (log?.Replay is { } replay && replay.TryGetValue(number, out var found))
        {
            if (found.Began >= 0 && found.Began != now)
            {
                // The replay's camera has parted from the tape's (a camera changed since, replayed along the tape's path): its plans from
                // here are searched and landed at once, and it says where.
                log.Parted = $"the tape's plan searched on the worker {number} was begun on drawn tick {found.Began}, where the replay begins it on {now}: its plans from there are landed at once";
                Note($"{now}: {log.Parted}");
                (log.Replay, log.AtOnce) = (null, true);
            }
            else
                taped = found;
        }
        var planning = CameraChain.Begin(rest, now, present, dice, own, Rail(t) ? t.PlannerRailMostWork : t.PlannerMostWork, apart: true, capAt: taped?.CapAt);
        FreezeMs.Add(CameraProfile.Ms(CameraProfile.Now - t0));
        _pending = new Pending(planning, k > 0 ? Plan : null, k, rest, why, dropped, now, 0, CameraProfile.Now, signature)
        {
            Beyond = beyond,
            Due = k > 0 ? Due(Plan!, k) : null,
            Own = own,
            Number = number,
            Again = _again,
            TapedPolls = log?.Replay is null ? null : taped?.Polls ?? int.MaxValue,
        };
        _again = false;
        if (log?.Replay is not null)
        {
            if (taped is not null)
                planning.Search();
        }
        else if (t.PlannerThread == 2 || log is { AtOnce: true })
            planning.Search();
        else
            ThreadPool.UnsafeQueueUserWorkItem(static pl => pl.Search(), planning, preferLocal: false);
        return Advance(motion, field, t, now, left);
    }

    /// <summary>
    /// A plan's own field: an arena of its own (its scratch, memo slot and sight test count) and where every body on the field now is
    /// drawn, frozen as of this tick (<see cref="BattleComposer.Frozen"/>). A body's radius and look never change once it's made.
    /// </summary>
    private CameraField FrozenField(CameraTuning t)
    {
        var bodies = _battle!.Combatants.ToArray();
        return new CameraField(new CameraArena(_battle.World, _bounds, t), _composer!.Frozen(bodies), bodies);
    }

    /// <summary>For measuring (env <c>HBHT_FREEZE_PUMPED</c>): under <see cref="CameraTuning.PlannerThread"/> 0, plans pumped as ever on
    /// a field of their own frozen as they're begun, to count the plans freezing alone changes.</summary>
    private static readonly bool FreezePumped = Environment.GetEnvironmentVariable("HBHT_FREEZE_PUMPED") is not null;

    private void Cancel(CameraChain.Planning searching)
    {
        if (searching.SearchOver)
            return;
        searching.Cancel();
        SearchesCancelled++;
    }

    /// <summary>
    /// A plan searched apart, on a tick of its making: not done searching, it's hurried once it's due (it judges no more candidates and
    /// finds its path among those it has, <see cref="CameraTuning.PlannerCappedTake"/>, as a pumped plan does) and false, the main thread
    /// never waiting on it; done, it's finished here, its start priced from this tick, and true.
    /// </summary>
    private bool Landed(Pending p, CameraChain.Planning apart, CappedMotion motion, CameraTuning t, int now, out long spent)
    {
        spent = 0;
        // Replaying a tape's landings, it's done when it was found done as played: the same look, not the machine's.
        if (!(p.TapedPolls is { } polls ? p.Polls >= polls : apart.SearchOver))
        {
            p.Polls++;
            if (p.Due is { } due && now >= due)
                p.Rushed = true;
            if (p.Rushed && !apart.Capped)
            {
                apart.Hurry();
                Hurried++;
            }
            _tickRushed |= p.Rushed;
            return false;
        }
        if (apart.Cancelled)
            throw new InvalidOperationException("a cancelled search is never put in place");
        if (apart.Fault is { } fault)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(fault);
        if (!apart.Done)
        {
            var t0 = CameraProfile.Now;
            Leave(p, apart, motion, now, t);
            spent = apart.Pump(long.MaxValue);
            Landings.Add((p.Began, now, p.Moments.Count, apart.SearchMs, CameraProfile.Ms(CameraProfile.Now - t0), CameraProfile.Ms(CameraProfile.Now - p.Wall),
                apart.Capped));
            // On the worker, as recorded: what a replay needs to land it the same.
            if (_battle!.Searches is { Recording: true, Replay: null, AtOnce: false } log && t.PlannerThread == 1 && p.Number >= 0)
                log.Landed.Add(new TapedSearch(p.Number, p.Began, p.Polls, apart.HurriedAt));
        }
        return true;
    }

    /// <summary>Whether a search apart is in flight on a worker, for a headless run to pace its ticks by (measuring and tests only).</summary>
    public bool Searching => _pending is { TapedPolls: null, Planning: { Apart: true, SearchOver: false } };

    /// <summary>
    /// Why a plan from the mover that landed late doesn't join the camera, or null where it does: from where the camera comes to rest
    /// now, its first transition's way doesn't fit the time it was given, or one of its first two transitions is a cut.
    /// </summary>
    private string? Unjoined(CameraChainPlan late, CappedMotion motion, int now, CameraTuning t)
    {
        var moved = late with { Start = StartOf(motion, now, t).Pose };
        if (moved.Transitions.Count > 0 && !moved.Transitions[0].Cut && !moved.Path(0).Fits)
            return "its way from where the camera comes to rest doesn't fit";
        for (var i = 0; i < Math.Min(2, moved.Transitions.Count); i++)
        {
            if (moved.Transitions[i].Cut)
                return $"its transition {i + 1} is a cut";
        }
        return null;
    }

    /// <summary>Plans from the mover that landed late and didn't join the camera, so were planned again (<see cref="Unjoined"/>).</summary>
    public int LateAgain { get; private set; }

    /// <summary>For measuring (env <c>HBHT_LATE_MEND_OFF</c>): a late plan put in place as before, joined to the camera or not.</summary>
    private static readonly bool MendOff = Environment.GetEnvironmentVariable("HBHT_LATE_MEND_OFF") is not null;

    // The next plan begun is one planned again after a late one didn't join: it stands, whatever it lands on.
    private bool _again;

    /// <summary>Searches apart cancelled in flight (a plan begun again, the sequence over).</summary>
    public int SearchesCancelled { get; private set; }

    /// <summary>Each plan searched apart that landed: the tick begun, the tick landed, its moments, the search's wall ms, finishing's on
    /// the tick it landed, the wall ms from begun to landed, and whether it was capped. For measuring only.</summary>
    public List<(int Began, int Landed, int Moments, double SearchMs, double FinishMs, double SinceMs, bool Capped)> Landings { get; } = [];

    /// <summary>The main thread's wall ms freezing each plan searched apart (its places and arena), for measuring only.</summary>
    public List<double> FreezeMs { get; } = [];

    /// <summary>The most work one step of a plan has taken: how far past its budget a tick can go (section 10).</summary>
    public long MostStep { get; private set; }

    /// <summary>Replans behind kept takes that found no path, and so planned again from the mover.</summary>
    public int NoPath { get; private set; }

    /// <summary>
    /// Nothing to show (no moment in the timeline): a slow orbit from where the mover comes to rest, the way it was turning, at
    /// <see cref="CameraTuning.PlannerIdleTurn"/>, so it's never at rest (rule 4). It may be left at once.
    /// </summary>
    private static CameraChainPlan Idle(CappedMotion motion, Shot pose, int start, CameraTuning t)
    {
        var way = motion.Speeds.Yaw < 0 ? -1 : 1;
        const int span = 600;
        var turn = way * t.PlannerIdleTurn * Deg * span / 60;
        var take = new CameraTake(way > 0 ? TakeMove.OrbitLeft : TakeMove.OrbitRight, pose, pose with { Yaw = pose.Yaw + turn }, start, start + span, turn);
        // Set off from rest into the orbit over a half second, within the watch's limits, rather than at its speed at once.
        return new CameraChainPlan(start, pose, [new ChainTake(take, 0, -1, new CameraJudgement(null, []), start, start)],
            [new CameraTransition(0, 0, 0, 30, 30, false, start, [])], [], 0, 0, 0, 0, 0) { Limits = PathLimits.Of(t) };
    }

    /// <summary>The moments planned at once: the first <see cref="CameraTuning.PlannerHorizon"/>, or all.</summary>
    private static IReadOnlyList<CameraMoment> Horizon(IReadOnlyList<CameraMoment> moments, CameraTuning t) =>
        t.PlannerHorizon > 0 && moments.Count > t.PlannerHorizon ? [.. moments.Take(t.PlannerHorizon)] : moments;

    private static List<HashSet<Beat>> Beats(CameraChainPlan? plan, IReadOnlyList<CameraMoment> moments) =>
        plan is null ? [] : [.. plan.Takes.Select(x => moments.Skip(x.First).Take(x.Last - x.First + 1).SelectMany(m => m.Strikes).Select(s => s.Beat).ToHashSet())];

    private static List<List<ShotSubject>> SubjectsOf(CameraChainPlan? plan, IReadOnlyList<CameraMoment> moments) =>
        plan is null ? [] : [.. plan.Takes.Select(x => moments.Skip(x.First).Take(x.Last - x.First + 1).SelectMany(m => m.Strikes)
            .SelectMany(s => (ShotSubject?[])[s.TargetAt is { } at ? new ShotSubject(at, s.Target.Body.ScaledRadius) : null,
                s.SourceAt is { } from && s.Source is { } who ? new ShotSubject(from, who.Body.ScaledRadius) : null])
            .OfType<ShotSubject>().ToList())];

    private static CameraRefusal? SeenOn(CameraChainPlan plan, ScheduledResult r, CameraField field) =>
        (r.TargetAt ?? field.Place(r.Target, r.Strike)) is { } at && plan.At(r.Strike) is { } pose
            ? field.Arena.Sees(pose, new ShotSubject(at, r.Target.Body.ScaledRadius), field.BodiesAt(r.Strike)) : null;

    // The way the camera last moved (rule 9), from the pose drawn tick to tick: the yaw's way and the aim's slide, each with the tick.
    private (Shot Pose, int Tick)? _drawnLast;
    private (int Way, int Tick) _yawWay;
    private (Vector3 Slide, int Tick) _slideWay;

    /// <summary>The pose drawn as of drawn tick <paramref name="now"/>, every tick the planner is on: the way the watching camera last
    /// moved, which a plan's start remembers (rule 9, <see cref="ChainStart.Last"/>).</summary>
    public void Saw(CappedMotion motion, int now, CameraTuning t)
    {
        if (_drawnLast is { } same && same.Tick == now)
            return;
        var c = motion.Current;
        // Only moves the watching camera makes are remembered (rule 9): the driver's plan or the aim's pan it rides. The follow camera in
        // the player's turn and the hold slowing onto rest after it are the view the turn left, only where the camera starts from (rule 10).
        var watched = t.PlannerMemoryWatched == 0 || Active && (Plan is not null || _lead is { } ld && now <= ld.End);
        if (watched && _drawnLast is { } s && s.Tick == now - 1)
        {
            var dy = Shot.Wrap(c.Yaw - s.Pose.Yaw);
            if (MathF.Abs(dy) > 0.3f / 60 * Deg)
                _yawWay = (MathF.Sign(dy), now);
            var da = c.Aim - s.Pose.Aim;
            if (da.Length() > 0.05f / 60)
                _slideWay = (Vector3.Normalize(da), now);
        }
        else if (watched && MathF.Abs(motion.Speeds.Yaw) > 0.3f * Deg)
            _yawWay = (MathF.Sign(motion.Speeds.Yaw), now);
        _drawnLast = (c, now);
    }

    /// <summary>The way the camera last moved as a plan from the mover begun on drawn tick <paramref name="now"/>, at rest, would remember it.</summary>
    internal ChainWay? StartMemory(int now) => LastWay(now, 0);

    // The way it last moved as of the start of a plan from the camera, which comes to rest <paramref name="ticks"/> on: still moving
    // till then, it moves the way it goes now.
    private ChainWay? LastWay(int now, int ticks)
    {
        var yawTick = _yawWay.Tick == now && ticks > 0 ? now + ticks : _yawWay.Tick;
        var slideTick = _slideWay.Tick == now && ticks > 0 ? now + ticks : _slideWay.Tick;
        return _yawWay.Way == 0 && _slideWay.Slide == Vector3.Zero ? null : new ChainWay(_yawWay.Way, yawTick, _slideWay.Slide, slideTick);
    }

    // Where a plan from the camera starts: where the lead-in ends, while it's ridden; else where the camera comes to rest.
    private (Shot Pose, int Ticks) StartOf(CappedMotion motion, int now, CameraTuning t) =>
        _lead is { } l && now <= l.End ? (l.At(l.End), l.End - now) : Stop(motion, t);

    private (Combatant Who, CameraOpeningChoice? Choice, Shot? Pose, bool Keep)? _opening;

    /// <summary>Every opening shot chosen: the drawn tick, whose, the choice (null: none sees them), whether the pose shown was kept, and its wall time.</summary>
    public List<(int Tick, Combatant Who, CameraOpeningChoice? Choice, bool Kept, double Ms)> Openings { get; } = [];

    /// <summary>
    /// The opening shot of <paramref name="who"/>'s turn (section 11, <see cref="CameraOpening"/>), from the view last had,
    /// <paramref name="last"/>; chosen once a turn, on the tick it's first asked for, and kept till another's turn or a sequence of
    /// watching. Null where no candidate sees them, which leaves the present camera's own.
    /// </summary>
    public (Shot Pose, bool Keep)? Opening(Combatant who, Vector2 heading, Shot last, Shot now, BattleComposer composer, Battle battle, CameraTuning t)
    {
        if (_opening is { } o && o.Who == who)
            return o.Pose is { } p ? (p, o.Keep) : null;
        var at = CameraProfile.Now;
        var field = Field(battle, composer, t);
        var tick = composer.Timeline().Now;
        var choice = CameraOpening.Choose(who, last, tick, field);
        // Kept only where the pose shown, both as drawn now and where the mover comes to rest, already is the one chosen to within what
        // the eye can't tell; every other opening cuts, the battle's first turn and a turn straight from another's included.
        var keep = choice is not null && CameraOpening.Keeps(last, choice, t) && CameraOpening.Keeps(now, choice, t);
        _opening = (who, choice, keep ? last : choice?.Pose, keep);
        Openings.Add((tick, who, choice, keep, CameraProfile.Ms(CameraProfile.Now - at)));
        Note(choice is { } c
            ? FormattableString.Invariant($"{tick}: {who.Sheet.Name}'s turn opens{(keep ? " on the pose shown" : "")}, the pose chosen turned {Shot.Wrap(c.Pose.Yaw - last.Yaw) / Deg:F0}°, cost {c.Judgement.Cost:F1}{(c.Nearer || c.Outside ? FormattableString.Invariant($", fell back to {c.Pose.Distance:F1} at {Shot.Wrap(c.Pose.Yaw - last.Yaw) / Deg:F0}° ({c.Why})") : "")}{(c.Unseen ? $", NO POSE IN THE BAND SEES THEM ({c.Why})" : "")}, work {c.Work} ({c.Candidates} poses, {c.Judged} judged)")
            : FormattableString.Invariant($"{tick}: {who.Sheet.Name}'s turn opens, no opening shot sees them"));
        return _opening.Value.Pose is { } q ? (q, keep) : null;
    }

    /// <summary>The field the planner judges on, for the aim's camera (<see cref="BattleAim"/>).</summary>
    internal CameraField FieldFor(Battle battle, BattleComposer composer, CameraTuning t) => Field(battle, composer, t);

    private CameraField Field(Battle battle, BattleComposer composer, CameraTuning t)
    {
        if (_field is { } f && ReferenceEquals(_battle, battle) && ReferenceEquals(_fieldTuning, t))
            return f;
        if (!ReferenceEquals(_battle, battle))
            _seed = SeedOf(battle);
        (_battle, _fieldTuning) = (battle, t);
        _bounds = CameraScene.FieldOf(battle);
        return _field = new CameraField(new CameraArena(battle.World, _bounds, t), composer.BodyAt, battle.Combatants);
    }

    /// <summary>
    /// The planner's seed for a battle (<see cref="CameraDice"/>): the same for the same battle on every replay and never the battle's own
    /// random numbers, so the rules are unchanged by the camera. FNV-1a over its combatants and where it's fought, as
    /// <see cref="DialoguePlanner.SeedOf"/> is for a conversation.
    /// </summary>
    public static ulong SeedOf(Battle battle)
    {
        var hash = 0xCBF29CE484222325UL;
        var o = battle.Origin;
        var key = string.Create(CultureInfo.InvariantCulture, $"{o.X:R}|{o.Y:R}|{o.Z:R}|")
            + string.Join("|", battle.Combatants.Select(c => $"{c.Entity}/{c.Slot}/{c.Hostile}"));
        foreach (var ch in key)
            hash = (hash ^ ch) * 0x100000001B3UL;
        return hash;
    }
}
