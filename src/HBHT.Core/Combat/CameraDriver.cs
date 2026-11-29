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

    /// <summary>The work spent this tick (transitions priced, sight tests made) and the most in any one tick so far.</summary>
    public (int Transitions, int Sight) Work { get; private set; }

    public (int Transitions, int Sight) MostWork { get; private set; }

    /// <summary>What it did this tick in a line: which take and why, for F3 and the log.</summary>
    public string Line { get; private set; } = "";

    /// <summary>The take shown (an index into <see cref="Plan"/>'s takes; -1 the start pose), and whether it's travelling into it.</summary>
    public (int Take, bool Travelling) Where { get; private set; } = (-1, false);

    /// <summary>Whom the take shown is about: its strikes' targets and sources, where they're drawn as they strike.</summary>
    public IReadOnlyList<ShotSubject> Subjects => Plan is { } p && Where.Take >= 0 && Where.Take < _takeSubjects.Count ? _takeSubjects[Where.Take] : [];

    private IReadOnlyList<List<ShotSubject>> _takeSubjects = [];

    /// <summary>What happened since the log last read it: plans, replans and repairs with their reasons, drawn tick first.</summary>
    public List<string> Events { get; } = [];

    /// <summary>The cuts it made while watching, each with its cause, for the tests.</summary>
    public List<string> CutNotes { get; } = [];

    /// <summary>The sequence ends: the player's turn opens and the present camera has the picture again.</summary>
    public void End()
    {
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
        CameraProfile.Reset();
        var tick0 = CameraProfile.Now;
        var tl = composer.Timeline();
        var now = tl.Now;
        var field = Field(battle, composer, t);
        var (tests, priced) = (field.Arena.SightTests, 0);
        if (!Active)
        {
            (Active, _begin, Plan) = (true, now, null);
            _repaired.Clear();
        }
        Caps(motion, t);

        // Beginning a sequence: the aim's pose kept till the timeline is complete, or PlannerWait; then planned, and planned again as
        // it completes or its version rises.
        if (Plan is null)
        {
            if (tl.Complete || now - _begin >= t.PlannerWait)
                priced += Make(tl, composer, motion, field, t, keep: false, tl.Complete ? "planned, the timeline complete" : "planned, the timeline not yet complete");
        }
        else if (_beyond && Index(Plan, now) >= Plan.Takes.Count - 1)
            priced += Make(tl, composer, motion, field, t, keep: true, "extended past the horizon");
        else if (tl.Version != _version || tl.Complete && !_complete)
        {
            Replans++;
            priced += Make(tl, composer, motion, field, t, keep: true, tl.Version != _version ? $"replanned, version {_version} to {tl.Version}" : "replanned, the timeline complete");
        }

        if (Plan is null)
        {
            // Kept: slowing onto where it comes to rest, so nothing jolts (rule 10).
            var rest = motion.Rest;
            motion.Step(rest);
            Line = $"driver: keeping the aim's pose, {now - _begin} ticks into the sequence, the timeline {(tl.Complete ? "complete" : "not complete")}";
            Spent(field, tests, priced);
            Profiled(now, tick0);
            return rest;
        }

        // Check the next strike: where the mover will be as it strikes, along the chain, sees the target, or it's repaired.
        var tc = CameraProfile.Now;
        priced += Check(tl, composer, motion, field, t, now, ref cut);
        CameraProfile.Add(CameraProfile.Check, tc);

        var plan = Plan!;
        var goal = plan.At(now) ?? motion.Current;
        var next = plan.At(now + 1) ?? goal;
        var planCut = plan.Transitions.Any(x => x.Cut && x.Leave == now);
        if (planCut && !cut)
        {
            motion.Cut(goal);
            cut = true;
            Cuts++;
            CutNotes.Add($"{now}: the chain's own cut into take {Index(plan, now) + 1}, a transition short of time by more than ChainShortMost");
        }
        else if (!cut)
            motion.Step(goal, Speeds(goal, next));
        Where = (Index(plan, now), Travelling(plan, now));
        Line = Where.Take < 0 ? "driver: leaving the start pose" : string.Create(CultureInfo.InvariantCulture,
            $"driver: {(Where.Travelling ? "travelling into" : "in")} take {Where.Take + 1} of {plan.Takes.Count}, {plan.Takes[Where.Take].Take.Move}, moments {plan.Takes[Where.Take].First + 1}–{plan.Takes[Where.Take].Last + 1}, cost {plan.Takes[Where.Take].Judgement.Cost:F0}");
        Spent(field, tests, priced);
        Profiled(now, tick0);
        return goal;
    }

    /// <summary>The slowest tick's wall time and its phases (<see cref="CameraProfile"/>), for measuring only.</summary>
    public (int Tick, double Ms, double[] Phases) Slowest { get; private set; } = (0, 0, []);

    private void Profiled(int now, long since)
    {
        var ms = CameraProfile.Ms(CameraProfile.Now - since);
        if (ms > Slowest.Ms)
            Slowest = (now, ms, [.. CameraProfile.Ticks.Select(CameraProfile.Ms)]);
    }

    private void Spent(CameraField field, int tests, int priced)
    {
        Work = (priced, field.Arena.SightTests - tests);
        MostWork = (Math.Max(MostWork.Transitions, Work.Transitions), Math.Max(MostWork.Sight, Work.Sight));
    }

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

    /// <summary>The mover stepped along the chain to drawn tick <paramref name="to"/>, from a copy: where it will be then.</summary>
    private static Shot Predict(CappedMotion motion, CameraChainPlan plan, int now, int to)
    {
        var copy = motion.Copy();
        for (var k = now; k < to; k++)
        {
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
    private int Check(BattleTimeline tl, BattleComposer composer, CappedMotion motion, CameraField field, CameraTuning t, int now, ref bool cut)
    {
        var priced = 0;
        foreach (var r in tl.Actions.SelectMany(a => a.Results).Where(r => r.Strike > now && r.Strike - now <= t.PlannerLook).OrderBy(r => r.Strike))
        {
            var state = _repaired.GetValueOrDefault(r.Beat);
            if (state >= 2)
                continue;
            if (Unseen(r, motion, field, now) is not { } why)
                continue;
            if (state == 0)
            {
                _repaired[r.Beat] = 1;
                Repairs++;
                Events.Add(string.Create(CultureInfo.InvariantCulture, $"{now}: repair, {r.Target.Sheet.Name} struck at {r.Strike} would go unseen ({why}): planned again from the mover"));
                priced += Make(tl, composer, motion, field, t, keep: false, "repair");
                if (Unseen(r, motion, field, now) is null)
                    continue;
            }
            if (r.Strike - now > t.ChainLead)
                return priced;
            // A cut, last: to the take that holds the strike, as it runs then.
            _repaired[r.Beat] = 2;
            var plan = Plan!;
            var i = Index(plan, r.Strike);
            var to = i >= 0 ? plan.Takes[i].Take.Running(now) : plan.At(now) ?? motion.Current;
            motion.Cut(to);
            cut = true;
            Cuts++;
            var still = Unseen(r, motion, field, now);
            CutNotes.Add(string.Create(CultureInfo.InvariantCulture, $"{now}: cut for {r.Target.Sheet.Name} struck at {r.Strike}, unseen ({why}) after planning again; {(still is null ? "seen from the cut" : $"still unseen from the cut ({still})")}"));
            Events.Add(CutNotes[^1]);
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
                priced += Make(tl, composer, motion, field, t, keep: true, "after a repair's cut");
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
        var pose = Predict(motion, plan, now, r.Strike);
        Predicted += r.Strike - now;
        return _seen[(r.Beat, r.Strike)] = field.Arena.Sees(pose, new ShotSubject(at, r.Target.Body.ScaledRadius), field.BodiesAt(r.Strike));
    }

    private readonly Dictionary<(Beat, int), CameraRefusal?> _seen = [];
    private CameraChainPlan? _seenPlan;
    private int _seenCuts;

    /// <summary>Mover steps predicted, in all.</summary>
    public long Predicted { get; private set; }

    /// <summary>
    /// Plans (section 10, "Replanning"): with <paramref name="keep"/>, the takes shown and travelled to stay, unless a strike in them would
    /// go unseen, and the moments after them are planned from where the last ends; else everything from the mover, from where it comes to
    /// rest, priced from the tick it gets there. Returns the transitions priced.
    /// </summary>
    private int Make(BattleTimeline tl, BattleComposer composer, CappedMotion motion, CameraField field, CameraTuning t, bool keep, string why)
    {
        var now = tl.Now;
        var began = CameraProfile.Now;
        (_version, _complete) = (tl.Version, tl.Complete);
        Plans++;
        var tm = CameraProfile.Now;
        var moments = CameraMoments.Of(tl, composer.BodyAt, t, _battle!.Combatants);
        CameraProfile.Add(CameraProfile.Moments, tm);
        var dice = CameraDice.For(_seed, tl.Actions.Count > 0 ? tl.Actions[0].Index : 0).Fork(Plans);
        var k = keep && Plan is { } old ? Index(old, now) + 1 : 0;
        IReadOnlyList<CameraMoment> rest = moments;
        string? dropped = null;
        if (k > 0)
        {
            var old2 = Plan!;
            var beats = _takeBeats.Take(k).SelectMany(b => b).ToHashSet();
            var fixedEnd = old2.Takes[k - 1].Ready;
            if (moments.Any(m => m.Strikes.Any(s => beats.Contains(s.Beat)) && !m.Strikes.All(s => beats.Contains(s.Beat))))
                dropped = "a moment of theirs joined to one after";
            else if (tl.Actions.SelectMany(a => a.Results).FirstOrDefault(r => beats.Contains(r.Beat) && r.Strike >= now && SeenOn(old2, r, field) is not null) is { } unseen)
                dropped = $"{unseen.Target.Sheet.Name} struck at {unseen.Strike} would go unseen in them (rule 9's exception)";
            if (dropped is null)
                rest = [.. moments.Where(m => m.Strikes.Count > 0 ? !m.Strikes.All(s => beats.Contains(s.Beat)) : m.Start >= fixedEnd)];
            else
                k = 0;
        }
        _beyond = t.PlannerHorizon > 0 && rest.Count > t.PlannerHorizon;
        rest = Horizon(rest, t);
        CameraChainPlan? plan;
        var tests = field.Arena.SightTests;
        if (k > 0)
        {
            var old3 = Plan!;
            var last = old3.Takes[k - 1];
            var leave = Math.Max(last.Ready, old3.Transitions[k - 1].Arrive);
            var after = rest.Count == 0 ? null : CameraChain.Plan(rest, now, last.Take.Running(leave), dice, field, from: new ChainStart(leave, last.Take.Move, last.Take.Running));
            plan = old3 with
            {
                Takes = [.. old3.Takes.Take(k), .. after?.Takes ?? []],
                Transitions = [.. old3.Transitions.Take(k), .. after?.Transitions ?? []],
                Terms = after?.Terms ?? [],
                TransitionsEvaluated = after?.TransitionsEvaluated ?? 0,
                SightTests = after?.SightTests ?? 0,
                Passes = after?.Passes ?? 0,
            };
            _takeBeats = [.. _takeBeats.Take(k), .. Beats(after, rest)];
            _takeSubjects = [.. _takeSubjects.Take(k), .. SubjectsOf(after, rest)];
        }
        else
        {
            // Priced from the camera's real speed: from where it comes to rest, as it gets there.
            var (pose, tick) = Stopping(motion);
            plan = CameraChain.Plan(rest, now, pose, dice, field, from: new ChainStart(now + tick)) ?? Idle(motion, pose, now + tick, t);
            _takeBeats = Beats(plan, rest);
            _takeSubjects = SubjectsOf(plan, rest);
        }
        Plan = plan;
        Events.Add(string.Create(CultureInfo.InvariantCulture,
            $"{now}: {why}; {(k > 0 ? $"{k} takes kept, " : dropped is not null ? $"none kept ({dropped}), " : "")}{rest.Count} moments planned, {plan?.Takes.Count ?? 0} takes, cost {plan?.Cost ?? 0:F0}, {plan?.TransitionsEvaluated ?? 0} transitions priced, {field.Arena.SightTests - tests} sight tests, {plan?.Made ?? 0} made, {plan?.Kept ?? 0} kept, {plan?.Passes ?? 0} passes, {CameraProfile.Ms(CameraProfile.Now - began):F1} ms"));
        return plan?.TransitionsEvaluated ?? 0;
    }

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

    /// <summary>Where the mover comes to rest from its speeds (<see cref="CappedMotion.Rest"/>), and about how many ticks it takes.</summary>
    private static (Shot Pose, int Ticks) Stopping(CappedMotion motion)
    {
        var caps = motion.Caps;
        var (yaw, pitch, _) = motion.Speeds;
        var turn = MathF.Max(MathF.Abs(yaw), MathF.Abs(pitch)) / MathF.Max(caps.Turn * Deg, 1e-3f);
        var aim = motion.AimSpeed.Length() / MathF.Max(caps.Aim, 1e-3f);
        return (motion.Rest, (int)MathF.Ceiling(MathF.Max(turn, aim) * 60));
    }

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
