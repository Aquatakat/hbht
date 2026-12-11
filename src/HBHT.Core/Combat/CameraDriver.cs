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
    /// <summary>A plan from the mover begun again mid-sequence (behind kept takes that found no path).</summary>
    FromTheMover,
    /// <summary>A take turned back where running on would hide its subjects.</summary>
    TurnedBack,
    /// <summary>A transition whose own path doesn't fit the limits in the time it was given, taken over to its arrival.</summary>
    Short,
}

/// <summary>What a plan was begun for (section 10).</summary>
public enum PlanCause
{
    /// <summary>A sequence's first plan, from the mover: the timeline complete, or <see cref="CameraTuning.PlannerWait"/> passed.</summary>
    Begun,
    /// <summary>The timeline's version rose or it completed: what's ahead planned again behind the takes kept.</summary>
    Replanned,
    /// <summary>What follows the net's cut, planned behind the take cut to.</summary>
    AfterTheNetsCut,
    /// <summary>Behind kept takes no path was found: everything planned again from the mover.</summary>
    AgainFromTheMover,
}

/// <summary>Why a plan was begun, with what the timeline was then; its text is what the notes and the log say.</summary>
/// <param name="Complete">Whether the timeline was complete.</param>
/// <param name="Version">A replan's version risen, from and to; null where it completed.</param>
public readonly record struct PlanReason(PlanCause Cause, bool Complete = false, (int From, int To)? Version = null)
{
    public override string ToString() => Cause switch
    {
        PlanCause.Begun => Complete ? "planned, the timeline complete" : "planned, the timeline not yet complete",
        PlanCause.Replanned => Version is { } v ? string.Create(CultureInfo.InvariantCulture, $"replanned, version {v.From} to {v.To}") : "replanned, the timeline complete",
        PlanCause.AfterTheNetsCut => "after the net's cut",
        _ => "planned again from the mover, no path behind the kept takes",
    };
}

/// <summary>A cut the driver made while watching: the drawn tick, the take it cut into (counted from 1), the strike the net cut for
/// (null for the chain's own cut), and its note.</summary>
public sealed record DriverCut(int Tick, int Into, int? Strike, string Note)
{
    /// <summary>The net's (<see cref="CameraDriver"/>'s Check), not the chain's own.</summary>
    public bool ByTheNet => Strike is not null;

    public override string ToString() => Note;
}

/// <summary>
/// The chain's driver (docs/systems/battle-camera.md, section 10): while the player watches, it
/// plans a chain of takes through what the timeline holds (<see cref="CameraChain.Plan"/>) and steps the present camera's own mover along
/// it, so the <see cref="FollowCamera"/>, its cuts and the hand are the present camera's. <see cref="BattleDirector.Step"/> hands it the
/// picture each tick no turn of the player's is open, and takes it back as one opens.
/// </summary>
public sealed partial class CameraDriver
{
    private const float Deg = MathF.PI / 180;

    private CameraField? _field;
    private (Vector2 Min, Vector2 Max)? _bounds;
    private CameraTuning? _fieldTuning;
    private Battle? _battle;
    private ulong _seed;

    private int _begin, _version;

    private bool _complete;

    /// <summary>The strikes the net has cut for (<see cref="Check"/>), each once.</summary>
    private readonly HashSet<Beat> _cutFor = [];

    /// <summary>Whether it has the picture: a sequence of watching is open.</summary>
    public bool Active { get; private set; }

    /// <summary>The chain it rides; null before the sequence's first plan.</summary>
    public CameraChainPlan? Plan => _placed?.Plan;

    /// <summary>
    /// The plan in place and what rides with it take by take: the strikes each take is for (<see cref="Beats"/>) and whom each is about
    /// (<see cref="Subjects"/>). Only <see cref="Place"/> and <see cref="Reshape"/> change it, each replacing it whole, so the three
    /// can't part.
    /// </summary>
    private sealed record Placed(CameraChainPlan Plan, IReadOnlyList<HashSet<Beat>> Beats, IReadOnlyList<List<ShotSubject>> Subjects);

    private Placed? _placed;

    private IReadOnlyList<HashSet<Beat>> TakeBeats => _placed?.Beats ?? [];

    /// <summary>Puts <paramref name="plan"/> in place with its takes' strikes and subjects; null for none.</summary>
    private void Place(CameraChainPlan? plan, IReadOnlyList<HashSet<Beat>>? beats = null, IReadOnlyList<List<ShotSubject>>? subjects = null) =>
        _placed = plan is null ? null : new Placed(plan, beats!, subjects!);

    /// <summary>The plan in place changed in its takes' moves or its transitions, the takes the same moments: what rides with them kept.</summary>
    private void Reshape(CameraChainPlan plan)
    {
        System.Diagnostics.Debug.Assert(_placed is { } p && p.Plan.Takes.Count == plan.Takes.Count);
        _placed = _placed! with { Plan = plan };
    }

    /// <summary>Plans made, replans among them (a version risen, the timeline completing), and cuts made while it drove.</summary>
    public int Plans { get; private set; }

    public int Replans { get; private set; }

    public int Cuts { get; private set; }

    /// <summary>Replans that kept no takes because a moment of theirs joined one after (rule 9's exception, for the tests).</summary>
    public int JoinedDropped { get; private set; }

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
    public IReadOnlyList<ShotSubject> Subjects => _placed is { } p && Where.Take >= 0 && Where.Take < p.Subjects.Count ? p.Subjects[Where.Take] : [];

    /// <summary>What it gathers for measuring, only where asked for (<see cref="CameraDriverLog"/>): null in play.</summary>
    public CameraDriverLog? Log { get; set; }

    private BattleComposer? _composer;

    /// <summary>The goal this tick and the pose shown after stepping to it.</summary>
    public Shot Goal { get; private set; }

    public Shot Shown { get; private set; }

    /// <summary>A plan being made: why, and the tick it was begun; null when none is.</summary>
    public (PlanReason Why, int Began)? Making => _pending is { } p ? (p.Why, p.Began) : null;

    /// <summary>The aim's pan offered as the sequence's lead-in, taken by the next tick that begins one (<see cref="Offer"/>).</summary>
    private (Func<int, Shot> At, int Left)? _offer;

    /// <summary>
    /// The lead-in the sequence rides: the aim's pan, committed mid-way (section 12), by drawn tick, to its end. Its first plan starts from
    /// the pose it ends on, and the picture rides it till the plan leaves it or it ends.
    /// </summary>
    private (Func<int, Shot> At, int End)? _lead;

    private TakeMove? _leadMove;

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
        if (_pending?.Planning is { } searching)
        {
            Cancel(searching);
            _pending = null;
        }
        _lead = null;
        if (!Active)
            return;
        Active = false;
        Place(null);
        _cutFor.Clear();
        Where = (-1, false);
    }

    /// <summary>
    /// A drawn tick of watching: plans or replans as section 10 says, cuts for a strike the pose drawn would leave unseen, and steps
    /// <paramref name="motion"/> along the chain. Returns the goal; <paramref name="cut"/> says whether it cut.
    /// </summary>
    public Shot Step(BattleComposer composer, Battle battle, CappedMotion motion, CameraTuning t, out bool cut)
    {
        cut = false;
        Riding = false;
        var tl = composer.Timeline();
        var now = tl.Now;
        _composer = composer;
        var field = Field(battle, composer, t);
        if (!Active)
        {
            if (_pending?.Planning is { } stale)
                Cancel(stale);
            (Active, _begin, _pending, _signature) = (true, now, null, "");
            // The net's candidates are this sequence's alone: none till its first plan is searched.
            _lastPlanning = null;
            Place(null);
            (_yawWay, _slideWay) = (default, default);
            _cutFor.Clear();
            _opening = null;
            _lead = null;
            if (_offer is { } offer && offer.Left > 0)
            {
                // Drawn tick now shows the pan's next pose; it ends Left - 1 ticks on.
                var from = now;
                _lead = (k => offer.At(k - from + 1), now + offer.Left - 1);
                Log?.LeadIns.Add((now, _lead.Value.End, tl.Actions.SelectMany(a => a.Results).Where(r => r.Strike >= now).Select(r => (int?)r.Strike).Min()));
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
        Saw(motion, now);
        if (_lead is { } led && now > led.End)
            _lead = null;
        Caps(motion, t);

        // Beginning a sequence: the aim's pose kept till the timeline is complete, or PlannerWait; then planned, and planned again as
        // it completes or its version rises, every plan covering all the timeline holds. One being made is begun again only if its
        // moments changed.
        var risen = tl.Version != _version || tl.Complete && !_complete;
        if (_pending is not null && !risen)
            Advance(motion, field, t, now);
        else if (Plan is null)
        {
            if (_pending is not null || tl.Complete || now - _begin >= t.PlannerWait)
                Make(tl, composer, motion, field, t, keep: false, new PlanReason(PlanCause.Begun, tl.Complete));
        }
        else if (risen)
            Make(tl, composer, motion, field, t, keep: true, new PlanReason(PlanCause.Replanned, tl.Complete, tl.Version != _version ? (_version, tl.Version) : null));

        if (Plan is null)
        {
            // Kept: slowing onto where it comes to rest, so nothing jolts (rule 10); or riding the aim's pan on to its end.
            var held = Draw(motion, now, false, t);
            Line = $"driver: keeping the aim's pose, {now - _begin} ticks into the sequence, the timeline {(tl.Complete ? "complete" : "not complete")}";
            (Goal, Shown) = (held, motion.Current);
            Unplanned(tl, now);
            return held;
        }

        // Check the next strike: where the camera will be as it strikes, along the path drawn, sees the target, or the net cuts for it.
        Check(tl, composer, motion, field, t, now, ref cut);
        TooLate(tl, motion, t, now);

        RunOn(tl, field, t, now);
        var plan = Plan!;
        var planCut = plan.Transitions.Any(x => x.Cut && x.Leave == now);
        if (planCut && !cut)
        {
            cut = true;
            Cuts++;
            if (Log is not null)
                LogChainsCut(tl, field, plan, now);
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
        (Goal, Shown) = (goal, motion.Current);
        return goal;
    }

    // The chain's own cut, logged: what hid the take's first strike from the start pose.
    private void LogChainsCut(BattleTimeline tl, CameraField field, CameraChainPlan plan, int now)
    {
        var tr = plan.Transitions.First(x => x.Cut && x.Leave == now);
        var hid = "";
        var into = Index(plan, now);
        if (into >= 0 && plan.Start is { } start && TakeBeats.Count > into
            && tl.Actions.SelectMany(a => a.Results).Where(x => TakeBeats[into].Contains(x.Beat)).OrderBy(x => x.Strike).FirstOrDefault() is { } first
            && (first.TargetAt ?? field.Place(first.Target, first.Strike)) is { } fat)
            hid = $", {first.Target.Sheet.Name} struck at {first.Strike} from the start pose {field.Arena.Sees(start, new ShotSubject(fat, first.Target.Body.ScaledRadius), field.BodiesAt(first.Strike))?.ToString() ?? "seen"}";
        Log!.Cuts.Add(new DriverCut(now, into + 1, null, $"{now}: the chain's own cut into take {into + 1}, needing {tr.Need} ticks of {tr.There} (turn {tr.Turn:F0}°, travel {tr.Travel:F1}, pitch {tr.PitchChange:F0}°), {now - _begin} ticks into the sequence, its plan made {plan.Now - _begin} ticks in{hid}"));
    }

    // Strikes while it had the picture that no take of the plan was for as they struck, logged with why.
    private void Unplanned(BattleTimeline tl, int now)
    {
        if (Log is not { } log)
            return;
        foreach (var r in tl.Actions.SelectMany(a => a.Results).Where(r => r.Strike == now))
        {
            if (Plan is not null && TakeBeats.Any(b => b.Contains(r.Beat)))
                continue;
            log.UnplannedNotes.Add(string.Create(CultureInfo.InvariantCulture,
                $"{now}: {r.Target.Sheet.Name} struck, {(Plan is null ? "no plan yet" : $"no take for it among {Plan.Takes.Count}")}, {now - _begin} ticks into the sequence{(_pending is { } p ? $", a plan being made since {p.Began} ({p.Why})" : "")}; plan made {Plan?.Now}, takes' moments {(Plan is null ? "" : string.Join(",", Plan.Takes.Select(x => $"{x.First}-{x.Last}")))}, take beats {string.Join(",", TakeBeats.Select(b => b.Count))}, moments now {string.Join(",", CameraMoments.Of(tl, _composer!.BodyAt, _fieldTuning!, _battle!.Combatants).Select(m => $"{m.Start}-{m.End}[{string.Join(" ", m.Strikes.Select(s => $"{s.Tick}{(s.Beat == r.Beat ? "*" : "")}{(TakeBeats.Any(b => b.Contains(s.Beat)) ? "k" : "")}"))}]"))}, version {tl.Version}/{_version} complete {tl.Complete}; last events: {string.Join(" / ", log.Recent.TakeLast(4))}"));
        }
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

    /// <summary>The field the planner judges on, for the aim's camera (<see cref="BattleAim"/>).</summary>
    internal CameraField FieldFor(Battle battle, BattleComposer composer, CameraTuning t) => Field(battle, composer, t);

    private CameraField Field(Battle battle, BattleComposer composer, CameraTuning t)
    {
        if (_field is { } f && ReferenceEquals(_battle, battle) && ReferenceEquals(_fieldTuning, t) && f.Arena.OneAfterAnother == !composer.Overlaps)
            return f;
        if (!ReferenceEquals(_battle, battle))
            _seed = SeedOf(battle);
        (_battle, _fieldTuning) = (battle, t);
        _bounds = CameraScene.FieldOf(battle);
        return _field = new CameraField(new CameraArena(battle.Lens, _bounds, t) { OneAfterAnother = !composer.Overlaps }, composer.BodyAt,
            battle.Combatants, composer.FacingAt);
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
