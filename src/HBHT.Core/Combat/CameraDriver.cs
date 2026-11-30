using System.Globalization;
using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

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
    public (string Why, int Began, long Work)? Making => _pending is { } p ? (p.Why, p.Began, p.Planning?.Work ?? 0) : null;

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
            (Active, _begin, Plan, _pending, _signature) = (true, now, null, null, "");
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
        }
        _offer = null;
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
            var rest = motion.Rest;
            if (LeadAt(now, null) is { } riding)
            {
                Ride(motion, riding, now);
                rest = riding;
            }
            else
                motion.Step(rest);
            Line = $"driver: keeping the aim's pose, {now - _begin} ticks into the sequence, the timeline {(tl.Complete ? "complete" : "not complete")}";
            Spent(field, tests, priced);
            Profiled(now, tick0);
            (Goal, Shown) = (rest, motion.Current);
            Unplanned(tl, now);
            return rest;
        }

        // Check the next strike: where the mover will be as it strikes, along the chain, sees the target, or it's repaired.
        priced += Check(tl, composer, motion, field, t, now, budget - priced, ref cut);

        RunOn(tl, field, t, now);
        var plan = Plan!;
        var goal = plan.At(now) ?? motion.Current;
        var next = plan.At(now + 1) ?? goal;
        var planCut = plan.Transitions.Any(x => x.Cut && x.Leave == now);
        if (planCut && !cut)
        {
            motion.Cut(goal);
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
        else if (!cut && LeadAt(now, plan) is { } riding)
        {
            goal = riding;
            Ride(motion, riding, now);
        }
        else if (!cut)
            motion.Step(goal, Speeds(goal, next));
        if (cut)
            _lead = null;
        Where = (Index(plan, now), Travelling(plan, now));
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

    /// <summary>Every tick it spent planning work on: the tick, its wall time and its counted work, for measuring only: what a tuning
    /// pass sets <see cref="CameraTuning.PlannerBudget"/> by, with <see cref="CameraChain.Planning.Calibration"/>'s cost of a unit.</summary>
    public List<(int Tick, double Ms, long Work)> PlanningTicks { get; } = [];

    private void Profiled(int now, long since)
    {
        var ms = CameraProfile.Ms(CameraProfile.Now - since);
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

    // The mover put on the lead-in's pose for tick k, at the pan's own speed (its pose a tick on), at rest at its end.
    private void Ride(CappedMotion motion, Shot pose, int k)
    {
        Riding = true;
        var next = _lead is { } l && k < l.End ? l.At(k + 1) : pose;
        var (aim, yaw, pitch, distance) = Speeds(pose, next);
        motion.Take(pose, aim, yaw, pitch, distance);
    }

    /// <summary>The mover stepped along the chain to drawn tick <paramref name="to"/>, from a copy: where it will be then.</summary>
    private Shot Predict(CappedMotion motion, CameraChainPlan plan, int now, int to, CameraTuning t)
    {
        var copy = motion.Copy();
        // Through tick to: Check runs before this tick's step, so the pose shown on the strike's tick is the one after stepping it.
        for (var k = now; k <= to; k++)
        {
            // The caps the driver sets each tick (Caps), so the copy is the mover's path by construction.
            if (k > now)
                copy.NearestDistance = MathF.Min(t.NearestDistance, copy.Current.Distance);
            if (LeadAt(k, plan) is { } riding)
            {
                var ahead = _lead is { } l && k < l.End ? l.At(k + 1) : riding;
                var (a, y, p, d) = Speeds(riding, ahead);
                copy.Take(riding, a, y, p, d);
                continue;
            }
            var g = plan.At(k) ?? copy.Current;
            if (plan.Transitions.Any(x => x.Cut && x.Leave == k))
                copy.Cut(g);
            else
                copy.Step(g, Speeds(g, plan.At(k + 1) ?? g));
        }
        return copy.Current;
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
            if (Unseen(r, motion, field, now) is not { } why)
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
            if (state <= 1 && _repaired[r.Beat] == 1 && Unseen(r, motion, field, now) is null)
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
                var (seeing, tried) = _lastPlanning?.Seeing(subject, r.Strike, t.PlannerCutTries) ?? (null, 0);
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
            cut = true;
            Cuts++;
            var still = Unseen(r, motion, field, now);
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
    /// Whether the mover, stepped along the plan, would leave <paramref name="r"/>'s target unseen. The mover follows the plan exactly as
    /// the prediction steps it, so the answer is kept while the plan and the mover's last cut are the same (it changed only if a plan or a
    /// cut did): one prediction a strike a plan, not one a tick.
    /// </summary>
    private CameraRefusal? Unseen(ScheduledResult r, CappedMotion motion, CameraField field, int now)
    {
        if (Plan is not { } plan || (r.TargetAt ?? field.Place(r.Target, r.Strike)) is not { } at)
            return null;
        if (!ReferenceEquals(_seenPlan, plan) || _seenCuts != Cuts)
        {
            _seen.Clear();
            (_seenPlan, _seenCuts) = (plan, Cuts);
        }
        if (_seen.TryGetValue((r.Beat, r.Strike), out var known))
            return known;
        var pose = Predict(motion, plan, now, r.Strike, field.Arena.Tuning);
        Predicted += r.Strike - now;
        Predictions[r.Strike] = (plan, Cuts, pose);
        return _seen[(r.Beat, r.Strike)] = field.Arena.Sees(pose, new ShotSubject(at, r.Target.Body.ScaledRadius), field.BodiesAt(r.Strike));
    }

    private readonly Dictionary<(Beat, int), CameraRefusal?> _seen = [];
    private CameraChainPlan? _seenPlan;
    private int _seenCuts;

    /// <summary>The pose predicted for each strike tick, with the plan and the cut count it was predicted under, for the tests: the mover
    /// is there at the strike wherever neither changed between.</summary>
    public Dictionary<int, (CameraChainPlan Plan, int Cuts, Shot Pose)> Predictions { get; } = [];

    /// <summary>Mover steps predicted, in all.</summary>
    public long Predicted { get; private set; }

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
        var horizon = first && t.PlannerFirstHorizon > 0 ? t.PlannerFirstHorizon : t.PlannerHorizon;
        if (!first && t.PlannerReplanHorizon > 0 && t.PlannerBudget > 0)
        {
            var fits = (long)Math.Max(0, Due(Plan!, k) - now) * t.PlannerBudget / Math.Max(1, MomentWork(t));
            var most = t.PlannerHorizon > 0 ? t.PlannerHorizon : int.MaxValue;
            horizon = (int)Math.Clamp(fits, Math.Min(t.PlannerReplanHorizon, most), most);
        }
        // A repair plans at least through the moment of the strike it's for, so it can't trade that strike for a cut into an earlier one.
        if (through is { } beat && horizon > 0)
            horizon = Math.Max(horizon, rest.ToList().FindIndex(m => m.Strikes.Any(s => s.Beat == beat)) + 1);
        var beyond = horizon > 0 && rest.Count > horizon;
        if (beyond)
            rest = [.. rest.Take(horizon)];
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
            present = StartOf(motion, now).Pose;
        var planning = rest.Count == 0 ? null : CameraChain.Begin(rest, now, present, dice, field, t.PlannerMostWork);
        _pending = new Pending(planning, k > 0 ? Plan : null, k, rest, why, dropped, now, field.Arena.SightTests, CameraProfile.Now, signature)
        {
            Beyond = beyond,
            Due = k > 0 ? Due(Plan!, k) : null,
        };
        return Advance(motion, field, t, now, left);
    }

    private static string Signature(IReadOnlyList<CameraMoment> rest, int k) => string.Create(CultureInfo.InvariantCulture,
        $"{k}|{string.Join(";", rest.Select(m => $"{m.Start},{m.End},{m.Lull},{string.Join(".", m.Strikes.Select(x => $"{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(x.Beat)}@{x.Tick}"))}"))}");

    /// <summary>Pumps the plan being made up to <paramref name="left"/> work, and puts it in place once it's done. Returns the work spent.</summary>
    private long Advance(CappedMotion motion, CameraField field, CameraTuning t, int now, long left)
    {
        if (_pending is not { } p)
            return 0;
        long spent = 0;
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
            // Where the plan is left from, as of this tick, for its finishing: priced from the tick it's really left on, never one gone by.
            if (p.Kept > 0)
            {
                var old = p.Over!;
                var last = old.Takes[p.Kept - 1];
                pl.Leaving(new ChainStart(Math.Max(Math.Max(last.Ready, old.Transitions[p.Kept - 1].Arrive), now), last.Take.Move, last.Take.Running));
            }
            else
            {
                // Priced from the camera's real speed now: from where it comes to rest, as it gets there; every strike judged from where
                // the mover following the chain will be.
                var (_, ticks) = StartOf(motion, now);
                pl.Leaving(new ChainStart(now + ticks, _lead is not null && now <= _lead.Value.End ? _leadMove : null), (q, at) => Predict(motion, q, now, at, t));
            }
            spent = pl.Pump(left, within: bound);
            MostStep = Math.Max(MostStep, pl.Largest);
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
        _beyond = p.Beyond;
        _signature = p.Signature;
        if (p.Kept > 0)
        {
            // The kept takes are as they were begun from, the start's transitions priced from the tick the plan is left on.
            var old3 = p.Over!;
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
            var (pose, tick) = StartOf(motion, now);
            plan = found ?? Idle(motion, pose, now + tick, t);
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
        Note(string.Create(CultureInfo.InvariantCulture,
            $"{now}: {p.Why}, begun at {p.Began}; {(p.Kept > 0 ? $"{p.Kept} takes kept, " : p.Dropped is not null ? $"none kept ({p.Dropped}), " : "")}{rest.Count} moments planned, {plan.Takes.Count} takes, cost {plan.Cost:F0}, work {p.Planning?.Work ?? 0}{(p.Planning?.Capped == true ? " (capped)" : "")}, {plan.TransitionsEvaluated} transitions priced, {field.Arena.SightTests - p.Tests} sight tests, {plan.Made} made, {plan.Kept} kept, {CameraProfile.Ms(CameraProfile.Now - p.Wall):F1} ms over {now - p.Began + 1} ticks"));
        return spent;
    }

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
        return new CameraChainPlan(start, pose, [new ChainTake(take, 0, -1, new CameraJudgement(null, []), start, start)],
            [new CameraTransition(0, 0, 0, 0, 0, false, start, [])], [], 0, 0, 0, 0, 0);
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

    // Where a plan from the mover starts: where the lead-in ends, while it's ridden; else where the mover comes to rest.
    private (Shot Pose, int Ticks) StartOf(CappedMotion motion, int now) =>
        _lead is { } l && now <= l.End ? (l.At(l.End), l.End - now) : Stopping(motion);

    /// <summary>Where the mover comes to rest from its speeds (<see cref="CappedMotion.Rest"/>), and about how many ticks it takes.</summary>
    private static (Shot Pose, int Ticks) Stopping(CappedMotion motion)
    {
        var caps = motion.Caps;
        var (yaw, pitch, _) = motion.Speeds;
        var turn = MathF.Max(MathF.Abs(yaw), MathF.Abs(pitch)) / MathF.Max(caps.Turn * Deg, 1e-3f);
        var aim = motion.AimSpeed.Length() / MathF.Max(caps.Aim, 1e-3f);
        return (motion.Rest, (int)MathF.Ceiling(MathF.Max(turn, aim) * 60));
    }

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
        return _field = new CameraField(new CameraArena(battle.World, CameraScene.FieldOf(battle), t), composer.BodyAt, battle.Combatants);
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
