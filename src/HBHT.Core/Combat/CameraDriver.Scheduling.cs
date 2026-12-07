using System.Globalization;
using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

// The driver's scheduling (section 10): the net, plans begun, searched, due, hurried and landed, and where a plan from the mover starts.
public sealed partial class CameraDriver
{
    /// <summary>
    /// The net (section 10): a strike within <see cref="CameraTuning.ChainLead"/> whose target the pose drawn would leave unseen is cut
    /// for, once. The cut lands on a take that sees the strike, wider than the pose drawn and keeping its aim in frame, so it reads as a
    /// pull-back (rule 7): the take holding the strike, else the cheapest the last plan made that is (only those wider and framing the aim are judged with sight);
    /// with no wider one, the first that sees it. What comes after is planned from the take cut to.
    /// </summary>
    private void Check(BattleTimeline tl, BattleComposer composer, CappedMotion motion, CameraField field, CameraTuning t, int now, ref bool cut)
    {
        var r = tl.Actions.SelectMany(a => a.Results).Where(r => r.Strike > now && r.Strike - now <= t.ChainLead && !_cutFor.Contains(r.Beat))
            .OrderBy(r => r.Strike).FirstOrDefault(r => Unseen(r, field) is not null);
        if (r is null)
            return;
        _cutFor.Add(r.Beat);
        var plan = Plan!;
        var i = Index(plan, r.Strike);
        var shown = motion.Current;
        var (subject, bodies) = (new ShotSubject((r.TargetAt ?? field.Place(r.Target, r.Strike))!.Value, r.Target.Body.ScaledRadius), field.BodiesAt(r.Strike));
        CameraTake? to = null, seeing = null;
        foreach (var c in (i >= 0 ? [plan.Takes[i].Take] : Enumerable.Empty<CameraTake>()).Concat(_lastPlanning?.ByCost() ?? []))
        {
            if (CameraChain.Widens(shown, c.Running(now), t)
                && field.Arena.Sees(c.Running(r.Strike), subject, bodies) is null)
            {
                to = c;
                break;
            }
            seeing ??= field.Arena.Sees(c.Running(r.Strike), subject, bodies) is null ? c : null;
        }
        to ??= seeing;
        var why = Unseen(r, field);
        if (to is null)
        {
            Log?.Note(string.Create(CultureInfo.InvariantCulture, $"{now}: {r.Target.Sheet.Name} struck at {r.Strike} would go unseen ({why}), and nothing tried sees it: no cut"));
            return;
        }
        // The take cut to holds the strike's moment, or, where no take of the plan does, is the plan's first, held through its hold.
        var take = i >= 0 ? plan.Takes[i] with { Take = to } : new ChainTake(to, 0, 0, new CameraJudgement(null, []), Math.Max(now, r.HoldEnd), Math.Max(now, r.Strike - t.ChainLead));
        var k = Math.Max(i, 0);
        Place(plan with
        {
            Takes = [.. plan.Takes.Take(k), take],
            Transitions = [.. plan.Transitions.Take(k), new CameraTransition(0, 0, 0, 0, 0, true, now, [new(CameraChain.Cut, t.ChainCut)])],
        }, i >= 0 ? [.. _placed!.Beats.Take(k + 1)] : [[r.Beat]], i >= 0 ? [.. _placed!.Subjects.Take(k + 1)] : [[subject]]);
        motion.Cut(to.Running(now));
        _bridge = null;
        cut = true;
        Cuts++;
        if (Log is { } log)
        {
            var landed = to.Running(now);
            var wider = CameraChain.Widens(shown, landed, t);
            log.Cuts.Add(new DriverCut(now, k + 1, r.Strike, string.Create(CultureInfo.InvariantCulture, $"{now}: cut for {r.Target.Sheet.Name} struck at {r.Strike}, unseen ({why}), to {(ReferenceEquals(to, i >= 0 ? plan.Takes[i].Take : null) ? "the take holding it" : "a candidate")}, {(wider ? "wider" : "the fallback, none wider")}: {shown.Distance:F1} to {landed.Distance:F1} units, turned {MathF.Abs(Shot.Wrap(landed.Yaw - shown.Yaw)) / Deg:F0}°, the aim it left {(field.Arena.Framed(landed, new ShotSubject(shown.Aim)) ? "in frame" : "out of frame")}, the strike {(field.Arena.Sees(to.Running(r.Strike), subject, bodies) is null ? "seen" : "unseen")}")));
            log.Note(log.Cuts[^1].Note);
        }
        Make(tl, composer, motion, field, t, keep: true, new PlanReason(PlanCause.AfterTheNetsCut, tl.Complete));
    }

    /// <summary>Transitions not begun because the turn's opening would cut them off (<see cref="NotBegun"/>).</summary>
    public int NotBegun { get; private set; }

    /// <summary>
    /// Setting off (section 10), a move the turn's opening would cut off isn't begun (rule 17's cut ends whatever the camera is doing,
    /// and a move begun with too little time reads as a twitch). With the timeline complete, the turn opens no sooner than
    /// <see cref="BattleTimeline.TurnOpensBy"/>, and once every result's hold is past it may open on any tick; a transition leaving
    /// now that arrives after that, into a take with no strike still to come, is dropped with every take after it, so the take the
    /// camera is in runs on (<see cref="RunOn"/>); from the start pose, the slow orbit (rule 4). A take with a strike to come is always
    /// travelled to (rule 3).
    /// </summary>
    private void TooLate(BattleTimeline tl, CappedMotion motion, CameraTuning t, int now)
    {
        if (Plan is not { } plan || !tl.Complete || tl.TurnOpensBy is not { } opens)
            return;
        var i = -1;
        for (var n = 0; n < plan.Transitions.Count; n++)
        {
            // The slow orbit's own setting off (a take for no moment) is no move to anything.
            if (plan.Transitions[n] is { Cut: false, Need: > 0 } x && x.Leave == now && x.Arrive > opens && plan.Takes[n].Last >= plan.Takes[n].First)
                i = n;
        }
        if (i < 0 || i < TakeBeats.Count && tl.Actions.SelectMany(a => a.Results).Any(r => r.Strike >= now && TakeBeats[i].Contains(r.Beat)))
            return;
        var tr = plan.Transitions[i];
        NotBegun++;
        Log?.NotBegun.Add((now, tr.Need, opens - now));
        Log?.Note(string.Create(CultureInfo.InvariantCulture, $"{now}: the move into take {i + 1} not begun: it needs {tr.Need} ticks and the turn may open in {opens - now} (rule 17); {(i > 0 ? $"take {i} runs on" : "the slow orbit")}"));
        if (i > 0)
            Place(plan with { Takes = [.. plan.Takes.Take(i)], Transitions = [.. plan.Transitions.Take(i)] }, [.. _placed!.Beats.Take(i)], [.. _placed.Subjects.Take(i)]);
        else
        {
            var (pose, tick) = StartOf(motion, now, t);
            Place(Idle(motion, pose, now + tick, t), [[]], [[]]);
            _change = BridgeKind.FromTheMover;
        }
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

    /// <summary>A plan being made (<see cref="CameraChain.Planning"/>): what it was begun from and for.</summary>
    private sealed record Pending(CameraChain.Planning? Planning, CameraChainPlan? Over, int Kept, IReadOnlyList<CameraMoment> Moments, PlanReason Why,
        string? Dropped, int Began, string Signature)
    {
        /// <summary>
        /// The tick it's needed by: a replan's, as its last kept take may be left;
        /// any other from the mover's, by its first strike to come (<see cref="FromTheMoverDue"/>). Not done by then, it's hurried
        /// (<see cref="CameraChain.Planning.Hurry"/>).
        /// </summary>
        public int? Due { get; set; }

        /// <summary>The field it was begun with, its own arena and places frozen.</summary>
        public CameraField? Own { get; init; }

        /// <summary>Its number among the session's (<see cref="SearchTape.Begun"/>), or -1 with no session's account.</summary>
        public int Number { get; init; } = -1;

        /// <summary>Replaying a tape's landings: the times it's found not yet done before it lands, as played (never, for one with none).</summary>
        public int? TapedPolls { get; init; }

        /// <summary>The times it has been found not yet done.</summary>
        public int Polls { get; set; }
    }

    private Pending? _pending;

    /// <summary>The tick the <paramref name="k"/>th take of <paramref name="plan"/> may be left on, its last kept.</summary>
    private static int Due(CameraChainPlan plan, int k) => k <= 0 ? int.MinValue : Math.Max(plan.Takes[k - 1].Ready, plan.Transitions[k - 1].Arrive);

    /// <summary>
    /// A plan from the mover is due <see cref="CameraTuning.PlannerFirstLead"/> before the camera must be in its first strike's take
    /// (<see cref="CameraTuning.ChainLead"/> before the strike), so the camera has time to get there; with no strike, before the first
    /// moment's end less the lead. And at most <see cref="CameraTuning.PlannerFirstMost"/> after it's begun, so the camera isn't left at
    /// rest waiting on it (rule 4). Never before it's begun.
    /// </summary>
    private static int FromTheMoverDue(IReadOnlyList<CameraMoment> rest, int now, CameraTuning t)
    {
        // Strikes still to come: a moment's strike already struck, held, has no deadline (it made every such plan due on its first tick).
        var strikes = rest.SelectMany(m => m.Strikes).Where(s => s.Tick > now).ToList();
        // With none, by the first moment's end, as a lull's take is due.
        var by = strikes.Count > 0 ? strikes.Min(s => s.Tick) : rest[0].End;
        var due = Math.Clamp(by - t.ChainLead - t.PlannerFirstLead, now + t.PlannerFirstLeast, now + t.PlannerFirstMost);
        return Math.Max(now, Math.Min(due, by - t.ChainLead));
    }

    /// <summary>Plans hurried, not done on the tick they were due (<see cref="Pending.Due"/>).</summary>
    public int Hurried { get; private set; }

    private CameraChain.Planning? _lastPlanning;
    private string _signature = "";

    /// <summary>
    /// A battle whose first action is watched (an enemy's, or a party member's the AI plays) begins on its first plan's first take
    /// (section 10): the battle's start is a cut, so there's no pose to price a transition from, and the plan is chosen with a free start
    /// (<see cref="CameraChain.Plan"/> with none) and searched here and now on the battle's first drawn tick, its first take drawn from
    /// that tick, the intro's ticks part of it and moving (rule 4). Returns the pose for this tick; null where the timeline holds no
    /// moment yet, or the driver already has the picture.
    /// </summary>
    public Shot? Open(BattleComposer composer, Battle battle, CameraTuning t)
    {
        if (Active)
            return null;
        var tl = composer.Timeline();
        var now = tl.Now;
        _composer = composer;
        // The field (and the battle's seed and bounds, which the frozen field reads) as of this battle.
        _ = Field(battle, composer, t);
        var moments = CameraMoments.Of(tl, composer.BodyAt, t, battle.Combatants);
        if (moments.Count == 0)
            return null;
        Plans++;
        var planning = CameraChain.Begin(moments, now, null, CameraDice.For(_seed, tl.Actions.Count > 0 ? tl.Actions[0].Index : 0).Fork(Plans), FrozenField(t));
        planning.Search();
        if (planning.Fault is { } fault)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(fault);
        if (planning.Finish(null) is not { Takes.Count: > 0 } plan)
            return null;
        var why = new PlanReason(PlanCause.Begun, tl.Complete);
        (Active, _begin, _pending, _signature, _version, _complete) = (true, now, null, Signature(moments, 0), tl.Version, tl.Complete);
        if (t.PlannerMemoryWatched != 0)
            (_yawWay, _slideWay) = (default, default);
        _cutFor.Clear();
        (_opening, _lead, _offer, _leftover) = (null, null, null, null);
        _lastPlanning = planning;
        Place(plan, Beats(plan, moments), SubjectsOf(plan, moments));
        _change = BridgeKind.Replan;
        _hold = plan.At(now)!.Value;
        (_drawnOf, _bridge, _ahead) = (plan, null, null);
        Log?.Landings.Add((now, now, moments.Count, false, why));
        Log?.Note(string.Create(CultureInfo.InvariantCulture,
            $"{now}: {why}, the battle's first, from a free start; {moments.Count} moments planned, {plan.Takes.Count} takes, cost {plan.Cost:F0}, {plan.TransitionsEvaluated} transitions priced, {plan.SightTests} sight tests, {plan.Made} made, {plan.Kept} kept"));
        return _hold;
    }

    /// <summary>
    /// Begins a plan (section 10, "Replanning"): with <paramref name="keep"/>, the takes shown and travelled to stay, unless a strike in
    /// them would go unseen, and the moments after them are planned from where the last ends; else everything from the mover, from where
    /// it comes to rest, priced from the tick it gets there. The plan is searched apart (<see cref="Searched"/>) and put in place as it
    /// lands (<see cref="Advance"/>); meanwhile the camera rides the plan it has, or keeps the aim's pose. Moments the same as those planned
    /// last aren't planned again.
    /// </summary>
    private void Make(BattleTimeline tl, BattleComposer composer, CappedMotion motion, CameraField field, CameraTuning t, bool keep, PlanReason why)
    {
        var now = tl.Now;
        (_version, _complete) = (tl.Version, tl.Complete);
        var moments = CameraMoments.Of(tl, composer.BodyAt, t, _battle!.Combatants);
        var k = keep && Plan is { } old ? Index(old, now) + 1 : 0;
        IReadOnlyList<CameraMoment> rest = moments;
        string? dropped = null;
        // The view the player's turn left isn't a take to keep (rule 10): where the plan's first take is still it, its aim where the
        // sequence began and its yaw near, rule 9's keep doesn't hold it, and everything the timeline holds is planned from the mover.
        var leftover = k > 0 && t.PlannerLeftoverWithin > 0 && Leftover(Plan!.Takes[0].Take, t);
        if (leftover)
        {
            (k, dropped) = (0, "the first take is the view the turn left (rule 10)");
        }
        if (k > 0)
        {
            var old2 = Plan!;
            var beats = TakeBeats.Take(k).SelectMany(b => b).ToHashSet();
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
        // Every plan, a sequence's first and a replan behind kept takes alike, covers all the timeline holds, so every take is chosen
        // knowing what comes after it, from where the takes before it leave the camera.
        // A replan with nothing new to plan isn't one: the same moments after the same kept takes, or none after them all.
        var signature = Signature(rest, k);
        if (_pending is { } going && going.Signature == signature)
        {
            Advance(motion, field, t, now);
            return;
        }
        if (keep && Plan is not null && _pending is null && (signature == _signature || rest.Count == 0 && k == Plan.Takes.Count))
            return;
        Plans++;
        if (why.Cause == PlanCause.Replanned)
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
        if (rest.Count > 0)
        {
            Searched(rest, now, present, dice, k, why, dropped, signature, motion, field, t);
            return;
        }
        // Nothing left to plan: a search for what there was is stopped, as one begun again is.
        if (_pending?.Planning is { } gone)
            Cancel(gone);
        _pending = new Pending(null, k > 0 ? Plan : null, k, rest, why, dropped, now, signature) { Due = k > 0 ? Due(Plan!, k) : null };
        Advance(motion, field, t, now);
    }

    // The view the turn left: the pose the sequence began from (where the camera came to rest), with no aim's pan ridden in. A take is
    // still it while its aim stays within LeftoverWithin of that pose's and it begins within LeftoverYaw of its yaw, however long it's run.
    private Shot? _leftover;

    private bool Leftover(CameraTake take, CameraTuning t) => _leftover is { } v
        && Vector3.Distance(take.From.Aim, v.Aim) <= t.PlannerLeftoverWithin && Vector3.Distance(take.To.Aim, v.Aim) <= t.PlannerLeftoverWithin
        && MathF.Abs(Shot.Wrap(take.From.Yaw - v.Yaw)) <= t.PlannerLeftoverYaw * Deg;

    private static string Signature(IReadOnlyList<CameraMoment> rest, int k) => string.Create(CultureInfo.InvariantCulture,
        $"{k}|{string.Join(";", rest.Select(m => $"{m.Start},{m.End},{m.Lull},{string.Join(".", m.Strikes.Select(x => $"{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(x.Beat)}@{x.Tick}"))}"))}");

    /// <summary>Puts the plan being made in place once it has landed (<see cref="Landed"/>).</summary>
    private void Advance(CappedMotion motion, CameraField field, CameraTuning t, int now)
    {
        if (_pending is not { } p)
            return;
        if (p.Planning is { } searched && !Landed(p, searched, motion, t, now))
            return;
        _pending = null;
        _lastPlanning = p.Planning ?? _lastPlanning;
        CameraChainPlan plan;
        List<HashSet<Beat>> beats;
        List<List<ShotSubject>> subjects;
        var rest = p.Moments;
        var found = p.Planning?.Result;
        if (rest.Count > 0 && (found is null || found.Takes.Count == 0))
        {
            // A plan that found no path (a hurried one, its groups cut short) is never put in place. Behind kept takes the moments after
            // them are planned again from the mover, keeping none; from the mover, the plan there was is kept, and the net's cut that
            // follows lands on a candidate verified to see the strike; with none, the slow orbit (rule 4).
            Log?.Note(string.Create(CultureInfo.InvariantCulture, $"{now}: {p.Why}, begun at {p.Began}, found no path{(p.Kept > 0 ? $" behind {p.Kept} kept takes" : "")}{(p.Planning?.Capped == true ? " (hurried)" : "")}: {(p.Kept > 0 ? "planned again from the mover" : Plan is null ? "the slow orbit" : "the plan kept")}"));
            if (p.Kept > 0 && _composer is { } composer)
            {
                NoPath++;
                Make(composer.Timeline(), composer, motion, field, t, keep: false, new PlanReason(PlanCause.AgainFromTheMover, composer.Timeline().Complete));
                return;
            }
            if (Plan is not null)
                return;
            found = null;
        }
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
            (beats, subjects) = ([.. _placed!.Beats.Take(p.Kept), .. Beats(after, rest)], [.. _placed!.Subjects.Take(p.Kept), .. SubjectsOf(after, rest)]);
        }
        else
        {
            // From the camera as it is now, which went on along the plan it rode while this one was made: its start where the camera
            // comes to rest from here, which the bridge slows it onto.
            var (pose, tick) = StartOf(motion, now, t);
            // Kept as priced where the path from there wouldn't fit the time its transition was given.
            plan = found is { } f0 ? f0 with { Start = pose } is var moved && (moved.Transitions.Count == 0 || moved.Transitions[0].Cut || moved.Path(0).Fits) ? moved : f0
                : Idle(motion, pose, now + tick, t);
            (beats, subjects) = (Beats(plan, rest), SubjectsOf(plan, rest));
            if (Plan is null)
                Log?.FirstLate.Add(now - _begin);
        }
        if (rest.Count > 0 && (plan.Takes.Count <= p.Kept || plan.Takes.Any(x => x.Last < x.First)))
            Log?.EmptyNotes.Add(string.Create(CultureInfo.InvariantCulture, $"{now}: {p.Why}, begun at {p.Began}, put in place with {plan.Takes.Count - p.Kept} takes for {rest.Count} moments{(plan.Takes.Any(x => x.Last < x.First) ? ", a take over no moments among them" : "")}"));
        Place(plan, beats, subjects);
        _change = p.Why.Cause == PlanCause.AgainFromTheMover ? BridgeKind.FromTheMover : BridgeKind.Replan;
        Log?.Note(string.Create(CultureInfo.InvariantCulture,
            $"{now}: {p.Why}, begun at {p.Began}; {(p.Kept > 0 ? $"{p.Kept} takes kept, " : p.Dropped is not null ? $"none kept ({p.Dropped}), " : "")}{rest.Count} moments planned, {plan.Takes.Count} takes, cost {plan.Cost:F0}{(p.Planning?.Capped == true ? " (hurried)" : "")}, {plan.TransitionsEvaluated} transitions priced, {p.Own?.Arena.SightTests ?? 0} sight tests, {plan.Made} made, {plan.Kept} kept, over {now - p.Began + 1} ticks"));
    }

    // Where the plan is left from, as of this tick, for its finishing: priced from the tick it's really left on, never one gone by.
    private ChainStart Leave(Pending p, CappedMotion motion, int now, CameraTuning t)
    {
        if (p.Kept > 0)
        {
            var old = p.Over!;
            var last = old.Takes[p.Kept - 1];
            return new ChainStart(Math.Max(Math.Max(last.Ready, old.Transitions[p.Kept - 1].Arrive), now), last.Take.Move, last.Take.Running);
        }
        // Priced from the camera's real pose and speed now: from where it comes to rest, as it gets there, which a plan searched on the
        // worker for some ticks has moved on from where it was begun. Every strike is judged on the plan's own path, which is the pose drawn.
        var (pose, ticks) = StartOf(motion, now, t);
        return new ChainStart(now + ticks, _lead is not null && now <= _lead.Value.End ? _leadMove : null) { Last = LastWay(now, ticks), Pose = pose };
    }

    /// <summary>
    /// Begins a plan's search: where every body is drawn frozen as of this tick and an arena of its own, so the search reads nothing the
    /// main thread writes; under <see cref="CameraTuning.PlannerThread"/> 1 searched on the thread pool, else here and now. The one in
    /// flight, if any, is cancelled. It's put in place at once if it lands this tick.
    /// </summary>
    private void Searched(IReadOnlyList<CameraMoment> rest, int now, Shot present, CameraDice dice, int k, PlanReason why, string? dropped, string signature,
        CappedMotion motion, CameraField field, CameraTuning t)
    {
        if (_pending?.Planning is { } going)
            Cancel(going);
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
                Log?.Note($"{now}: {log.Parted}");
                (log.Replay, log.AtOnce) = (null, true);
            }
            else
                taped = found;
        }
        var planning = CameraChain.Begin(rest, now, present, dice, own, taped?.CapAt);
        _pending = new Pending(planning, k > 0 ? Plan : null, k, rest, why, dropped, now, signature)
        {
            Due = k > 0 ? Due(Plan!, k) : FromTheMoverDue(rest, now, t),
            Own = own,
            Number = number,
            TapedPolls = log?.Replay is null ? null : taped?.Polls ?? int.MaxValue,
        };
        if (log?.Replay is not null)
        {
            if (taped is not null)
                planning.Search();
        }
        else if (log is { Stalled: true })
        {
            // Searched only once it's due (Landed).
        }
        else if (t.PlannerThread != 1 || log is { AtOnce: true })
            planning.Search();
        else
            ThreadPool.UnsafeQueueUserWorkItem(static pl => pl.Search(), planning, preferLocal: false);
        Advance(motion, field, t, now);
    }

    /// <summary>
    /// A plan's own field: an arena of its own (its scratch, memo slot and sight test count) and where every body on the field now is
    /// drawn, frozen as of this tick (<see cref="BattleComposer.Frozen"/>). A body's radius and look never change once it's made.
    /// </summary>
    private CameraField FrozenField(CameraTuning t)
    {
        var bodies = _battle!.Combatants.ToArray();
        return new CameraField(new CameraArena(_battle.Lens, _bounds, t), _composer!.Frozen(bodies), bodies, _composer.FrozenFacing(bodies));
    }

    private void Cancel(CameraChain.Planning searching)
    {
        if (searching.SearchOver)
            return;
        searching.Cancel();
        SearchesCancelled++;
    }

    /// <summary>
    /// A plan on a tick of its making: not done searching, it's hurried once it's due (it judges no more candidates and finds its path
    /// among those it has, <see cref="CameraTuning.PlannerCappedTake"/>) and false, the main thread never waiting on it; done, it's
    /// finished here, its start priced from this tick, and true.
    /// </summary>
    private bool Landed(Pending p, CameraChain.Planning apart, CappedMotion motion, CameraTuning t, int now)
    {
        if (_battle!.Searches is { Stalled: true, Replay: null } && !apart.SearchOver && !apart.Cancelled)
        {
            if (p.Due is not { } at || now < at)
            {
                p.Polls++;
                return false;
            }
            apart.Hurry();
            Hurried++;
            apart.Search();
        }
        // Replaying a tape's landings, it's done when it was found done as played: the same look, not the machine's.
        if (!(p.TapedPolls is { } polls ? p.Polls >= polls : apart.SearchOver))
        {
            p.Polls++;
            if (p.Due is { } due && now >= due && !apart.Capped)
            {
                apart.Hurry();
                Hurried++;
                Log?.Note(string.Create(CultureInfo.InvariantCulture, $"{now}: {p.Why}, begun at {p.Began}, hurried: due {due}{(p.Kept > 0 ? $" as its last kept take may be left" : "")}, first strike {p.Moments.SelectMany(m => m.Strikes).Where(s => s.Tick > p.Began).Select(s => (int?)s.Tick).Min()}"));
            }
            return false;
        }
        if (apart.Cancelled)
            throw new InvalidOperationException("a cancelled search is never put in place");
        if (apart.Fault is { } fault)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(fault);
        if (!apart.Done)
        {
            var finishing = Recording.WallTimes.Start();
            apart.Finish(Leave(p, motion, now, t));
            if (finishing != 0)
                Recording.WallTimes.Landed(p.Began, now, p.Moments.Count, apart.Capped, apart.SearchTook,
                    System.Diagnostics.Stopwatch.GetTimestamp() - finishing, apart.SearchThread != Environment.CurrentManagedThreadId);
            Log?.Landings.Add((p.Began, now, p.Moments.Count, apart.Capped, p.Why));
            // On the worker, as recorded: what a replay needs to land it the same.
            if (_battle!.Searches is { Recording: true, Replay: null, AtOnce: false } log && t.PlannerThread == 1 && p.Number >= 0)
                log.Landed.Add(new TapedSearch(p.Number, p.Began, p.Polls, apart.HurriedAt));
        }
        return true;
    }

    /// <summary>Whether a search apart is in flight on a worker, for a headless run to pace its ticks by (measuring and tests only).</summary>
    public bool Searching => _pending is { TapedPolls: null, Planning.SearchOver: false };

    /// <summary>Searches apart cancelled in flight (a plan begun again, the sequence over).</summary>
    public int SearchesCancelled { get; private set; }

    /// <summary>Replans behind kept takes that found no path, and so planned again from the mover.</summary>
    public int NoPath { get; private set; }

    /// <summary>
    /// Nothing to show (no moment in the timeline): a slow orbit from where the mover comes to rest at
    /// <see cref="CameraTuning.PlannerIdleTurn"/>, so it's never at rest (rule 4), the way it was turning unless the other way keeps the
    /// eye clear of what's drawn longer (rule 21), and only as long as it stays clear, at least a second: past that it runs on as any take
    /// does, turned back where it would meet what's drawn (<see cref="RunOn"/>). It may be left at once.
    /// </summary>
    private CameraChainPlan Idle(CappedMotion motion, Shot pose, int start, CameraTuning t)
    {
        var way = motion.Speeds.Yaw < 0 ? -1 : 1;
        const int span = 600;
        CameraTake Orbit(int w, int ticks)
        {
            var turn = w * t.PlannerIdleTurn * Deg * ticks / 60;
            return new CameraTake(w > 0 ? TakeMove.OrbitLeft : TakeMove.OrbitRight, pose, pose with { Yaw = pose.Yaw + turn }, start, start + ticks, turn);
        }
        var ticks = span;
        if (_field?.Arena is { } arena)
        {
            int Clear(int w)
            {
                var take = Orbit(w, span);
                for (var k = start; k < start + span; k += CameraTakes.SweepTicks)
                {
                    if (CameraTakes.Sweep(take, arena, k, k + CameraTakes.SweepTicks) is not null)
                        return k - start;
                }
                return span;
            }
            var (mine, other) = (Clear(way), 0);
            if (mine < span && (other = Clear(-way)) > mine)
                (way, mine) = (-way, other);
            ticks = Math.Max(60, mine);
        }
        var orbit = Orbit(way, ticks);
        // Set off from rest into the orbit over a half second, within the watch's limits, rather than at its speed at once.
        return new CameraChainPlan(start, pose, [new ChainTake(orbit, 0, -1, new CameraJudgement(null, []), start, start)],
            [new CameraTransition(0, 0, 0, 30, 30, false, start, [])], [], 0, 0, 0, 0, 0) { Limits = PathLimits.Of(t) };
    }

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
}
