using System.Diagnostics;
using System.Numerics;
using HBHT.Core.Flags;
using HBHT.Core.Headless;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Core.Playthrough;

/// <summary>
/// The run's flag coverage (docs/systems/playthrough.md, "Flag coverage"): with a <see cref="CoverGoal"/>, each step it looks at which
/// targets are still live (a relaxation over every action from the real state, with the world graph's places), takes the step nearest
/// the player that sets one and loses none, else plans to the most promising one, and records a branch where a step loses targets.
/// </summary>
public sealed partial class Playthrough
{
    private Coverage? _cover;
    private Dictionary<int, CoverTarget> _targets = [];
    private bool _coverDone;
    private IReadOnlySet<RecordId> _elsewhere = new HashSet<RecordId>();
    private int _refreshedAt;

    /// <summary>The live targets before the step being played, and whether the loss check said it would lose some.</summary>
    private (int Step, string Action, int Index, HashSet<int> Live, bool Predicted)? _pending;

    /// <summary>The step the cover goal last chose, and its number: what stranded the run if nothing has a plan after it.</summary>
    private (int Step, string Action, int Index)? _lastChosen;

    /// <summary>What the cover goal came to: null unless the run's goal is one.</summary>
    public Coverage? Coverage => _cover;

    /// <summary>The most direct steps the loss check weighs before taking the best it found.</summary>
    private const int MostChecks = 60;

    /// <summary>The safe steps whose routes are asked of the world graph, to choose the nearest.</summary>
    private const int MostRouted = 4;

    /// <summary>The plans found in one look, to the most promising targets first, before the step that loses fewest is taken.</summary>
    private const int MostPlanned = 3;

    /// <summary>The plans tried in one look, found or not.</summary>
    private const int MostPlanTries = 12;

    internal void StartCover(CoverGoal goal)
    {
        Host.Ledger ??= new FlagLedger(Model.Flags.Count);
        var targets = new List<CoverTarget>();
        foreach (var flag in goal.Targets.Distinct())
        {
            if (Model.Flags.TryHandle(flag, out var h))
                targets.Add(new CoverTarget(flag, h));
        }
        _cover = new Coverage(goal, targets);
        if (goal.PartyMade && goal.HasParty)
            _cover.PartyAt = 0;
        _targets = targets.ToDictionary(t => t.Handle);
        // Set already as the run begins, as a new game's start sets a few before the ledger can watch: covered, seen at step 0.
        foreach (var target in targets.Where(t => Game.Flags.Get(t.Handle)))
        {
            target.State = TargetState.Covered;
            target.Why = "set as the run began";
            _cover.Seen.Add(new CoverSeen(target.Flag, 0, Host.Clock.Ticks, null));
        }
        _elsewhere = goal.CoveredElsewhere?.Invoke() ?? new HashSet<RecordId>();
        foreach (var avoid in goal.Avoid)
            _bannedForGood.UnionWith(CoverGoal.Avoided(Model, avoid));
        // A party job keeps the party it makes: no step leaves one of its members out, or brings in one it keeps out but to set a target.
        if (goal.Party.Count > 0)
            _bannedForGood.UnionWith(PartyNeeds.Leaves(Model, goal.Party));
        if (goal.Out.Count > 0)
        {
            _outBans = PartyJobs.Joining(Model, goal.Out, goal.Targets);
            _outBans.ExceptWith(_bannedForGood);
            _bannedForGood.UnionWith(_outBans);
        }
    }

    /// <summary>The flags first seen since the last look, put down to the step just played (or, before the first, to none).</summary>
    private void TakeSeen()
    {
        if (_cover is null || Host.Ledger is not { } ledger)
            return;
        var fresh = ledger.TakeFresh();
        if (fresh.Count == 0)
            return;
        var save = _step > 0 ? SaveBefore() : null;
        foreach (var h in fresh)
        {
            _cover.Seen.Add(new CoverSeen(Model.Flags.Id(h), _step, Host.Clock.Ticks, save));
            if (_targets.TryGetValue(h, out var target) && target.State != TargetState.Covered)
            {
                target.State = TargetState.Covered;
                target.Step = _step;
                target.Why = _step > 0 ? $"step {_step}" : "before the first step";
            }
        }
    }

    /// <summary>
    /// Where each target stands from the real state, with the places' reach the step will be planned with: covered as the ledger or
    /// another job saw it, live while the relaxation can still set it, waiting while it holds in the plan's state without being set, and
    /// lost when it was live before the last step and isn't now, with a branch from the save before that step.
    /// </summary>
    private (Relaxation Relaxation, Relaxation.Result Result, HashSet<int> Live) LookAtTargets(PlanState state)
    {
        var clock = Stopwatch.StartNew();
        TakeSeen();
        if (_cover!.Goal.CoveredElsewhere is { } elsewhere && _step - _refreshedAt >= CoverGoal.RefreshSteps)
        {
            _elsewhere = elsewhere();
            _refreshedAt = _step;
        }
        // Over every action, the banned ones too: a ban is the bot's, and a target only a banned step sets is given up for no plan, not lost.
        var relaxation = new Relaxation(Model, Enumerable.Range(0, Model.Actions.Count));
        var result = relaxation.Run(state);
        var facts = Model.Facts(state);
        var live = new HashSet<int>();
        var lost = new List<CoverTarget>();
        foreach (var target in _cover.Targets)
        {
            if (target.State is TargetState.Covered or TargetState.GivenUp)
                continue;
            if (_elsewhere.Contains(target.Flag))
            {
                target.State = TargetState.Covered;
                target.Why = "seen by another job";
                continue;
            }
            var fact = Model.FlagFact(target.Handle, true);
            if (!result.Reached(fact))
            {
                if (target.State == TargetState.Lost)
                    continue;
                if (_pending is { } before && before.Live.Contains(target.Handle))
                {
                    lost.Add(target);
                }
                else if (target.State is TargetState.Live or TargetState.Waits && _step == 0)
                {
                    target.State = TargetState.GivenUp;
                    target.Why = "not reachable from the job's start with the world graph's places";
                }
                else
                {
                    target.State = TargetState.GivenUp;
                    target.Why = $"no longer reachable after step {_step}";
                }
                continue;
            }
            if (target.State == TargetState.Lost)
                Progress?.Invoke($"     target {FlagIs.Key(target.Flag)} is reachable again");
            // A derived flag over what the engine writes can hold in the plan's state while the game hasn't set it, and so can an engine flag
            // itself: it waits.
            if (facts[fact] && Model.Flags.Kind(target.Handle) is FlagKind.Derived or FlagKind.Engine)
            {
                target.State = TargetState.Waits;
                target.Why = "holds in the planner's state, over flags the engine writes, but the game hasn't set it";
                continue;
            }
            target.State = TargetState.Live;
            live.Add(target.Handle);
        }
        if (lost.Count > 0)
        {
            var (step, action, index, _, predicted) = _pending!.Value;
            var save = SaveBefore();
            // A loss the check didn't foresee may be a story trigger the step crossed on the way: the branch shuns those it crossed.
            var crossed = !predicted && Played.Count > 0 && Played[^1].Number == step ? Played[^1].Outcome?.Crossed ?? [] : [];
            // A step meant to set one of what it lost, that crossed a story trigger on its way, lost it to the trigger: the branch shuns
            // the trigger and takes the step again. Lugash's talk in the caves under the Barrows (9/G03/12, 0x04D6, 1011) crossed G03/10 on
            // the way, whose battle with him shut the talk; a branch avoiding the talk had no other way to 1011.
            var own = crossed.Count > 0 && lost.Any(t => Model.Adds(index).Contains(Model.FlagFact(t.Handle, true)));
            _cover.Branches.Add(new CoverBranch(step, action, save, [.. lost.Select(t => t.Flag)], predicted)
                { ActionIndex = index, Crossed = crossed, AvoidStep = !own });
            // Lost by the places alone: the relaxation with every place reached still sets them, so where the step left the player walls
            // them off (a way down with none back up, or the world graph's reach from there).
            var stranded = StrandedOf(state, lost);
            foreach (var target in lost)
            {
                target.State = TargetState.Lost;
                target.Why = $"lost at step {step} ({action}){(stranded.Contains(target.Handle) ? " by the places alone" : "")}; " +
                    $"{(save is null ? "no save before it to branch from" : "a branch from the save before it")}";
            }
            Progress?.Invoke($"     step {step} lost {lost.Count} target(s){(predicted ? ", as the loss check said" : "")}" +
                $"{(stranded.Count > 0 ? $", {stranded.Count} by the places alone" : "")}: " +
                $"{string.Join(", ", lost.Take(12).Select(t => FlagIs.Key(t.Flag)))}{(lost.Count > 12 ? ", …" : "")}");
        }
        _pending = null;
        _cover.Looks++;
        _cover.LookSeconds += clock.Elapsed.TotalSeconds;
        return (relaxation, result, live);
    }

    /// <summary>The targets of those lost that the relaxation with every place taken as reached still sets.</summary>
    private HashSet<int> StrandedOf(PlanState state, List<CoverTarget> lost)
    {
        var reach = Model.Reach;
        try
        {
            Model.Reach = Everywhere.Instance;
            var free = new Relaxation(Model, Enumerable.Range(0, Model.Actions.Count)).Run(state);
            return [.. lost.Where(t => free.Reached(Model.FlagFact(t.Handle, true))).Select(t => t.Handle)];
        }
        finally
        {
            Model.Reach = reach;
        }
    }

    /// <summary>
    /// The cover goal's next step (see the class's summary). Once no step nearby sets a target safely, the member goal comes before the
    /// plans, while the party has a slot and its next step loses no target. Empty when no target is live, which ends the run, or when the
    /// targets planned to all found nothing and were struck.
    /// </summary>
    private (Goal Goal, List<PlayerAction> Steps, Plan? Plan) ChooseCover(PlanState state)
    {
        var (relaxation, result, live) = LookAtTargets(state);
        if (_cover!.Goal.HasParty && _cover.PartyAt is null && PartyWanted.Holds(Game.Party.Contains))
        {
            _cover.PartyAt = _step;
            Progress?.Invoke($"     the party is whole{(_step > 0 ? $" after step {_step}" : "")}: {PartyWanted.Describe()}");
        }
        if (live.Count == 0 && LetIn())
            return ChooseCover(state);
        if (live.Count == 0)
        {
            _coverDone = true;
            var waited = WaitForTheClock();
            foreach (var waiting in _cover!.Targets.Where(t => t.State == TargetState.Waits))
            {
                waiting.State = TargetState.GivenUp;
                waiting.Why = Model.Flags.Horizon(waiting.Handle) == 0
                    ? "holds in the planner's state, over the terrain, the party's skills or the journal's flag, which a job doesn't wait for, but the game never set it"
                    : $"holds in the planner's state, over the clock, the date or the weather, but the game didn't set it in {waited / (double)Calendar.GameClock.Day:0.#} game days of waiting";
            }
            return (Goal, [], null);
        }
        // Nothing done for the targets in many steps: whatever the run is doing, it's going round.
        var moved = _cover!.Targets.Count(t => t.State is not TargetState.Live and not TargetState.Waits);
        if (moved != _movedCount)
            (_movedCount, _movedAt) = (moved, _step);
        else if (_step - _movedAt >= MostIdleSteps)
        {
            foreach (var h in live)
            {
                _targets[h].State = TargetState.GivenUp;
                _targets[h].Why = $"no target covered, lost or given up in the {MostIdleSteps} steps up to step {_step}: the run was going round";
            }
            Progress?.Invoke($"     {MostIdleSteps} steps with nothing done for the targets: the {live.Count} live are given up");
            _coverDone = true;
            return (Goal, [], null);
        }
        var banned = Banned(state);
        var here = Here();

        // Getting past a story trigger that turned the player back comes first, as in any run.
        if (ChoosePass(state) is { } passing)
            return Pending(passing.Goal, passing.Steps, passing.Plan, live, false);

        // Steps that can be done now and set a live target, nearest first.
        var candidates = new List<(PlayerAction Action, int Target, float Far)>();
        var derived = Model.Flags.PlainInputs(live);
        foreach (var action in Model.Actions)
        {
            if (banned.Contains(action.Index) || !state.CanDo(action) || Gains(state, action, live, derived) is not { } target
                || Unmet(action) is not null)
                continue;
            candidates.Add((action, target, Far(action.Place, here)));
        }
        candidates.Sort((a, b) => a.Far.CompareTo(b.Far));
        var safe = new List<(PlayerAction Action, int Target, float Far)>();
        (Goal Goal, List<PlayerAction> Steps, Plan? Plan, int Lost)? fewest = null;
        var checks = 0;
        foreach (var c in candidates)
        {
            if (checks++ >= MostChecks)
                break;
            var lost = Losses(relaxation, state, c.Action, live);
            if (lost.Count == 0)
            {
                safe.Add(c);
                if (safe.Count >= MostRouted)
                    break;
            }
            else if (fewest is null || lost.Count < fewest.Value.Lost)
            {
                fewest = (new FlagGoal(Model.Flags.Id(c.Target)), [c.Action], null, lost.Count);
            }
        }
        if (safe.Count > 0)
        {
            var best = safe.Count == 1 ? safe[0] : safe.MinBy(c => Routed(c.Action, here, c.Far));
            return Pending(new FlagGoal(Model.Flags.Id(best.Target)), [best.Action], null, live, false);
        }

        // A party job's party comes next, before anyone else joins or any target is planned to.
        if (ChooseParty(state, relaxation, live) is { } party)
            return party;

        // A step of a live target's relaxed plan that can be done here, near, and loses nothing, before anyone joins or a plan goes
        // further: from Oriana's hut, walking out by its door (6/E03/1, 51) leads to the questioning outside the castle (63) and Sheridan's
        // goodbye in the barracks (82, 1523), which the castle's farewell on the road (M07/17, 98) shuts once the party has gone to the
        // castle and come back.
        if (NearHelpful(state, relaxation, result, live, banned, here) is { } helpful)
            return Pending(new FlagGoal(Model.Flags.Id(helpful.Target)), [helpful.Action], null, live, false);

        // Nothing to do here, so the run must go further: someone joins first, while the party has a slot and the way loses nothing. Not
        // in a party job that keeps someone out: its targets want the party small, and the loss check can't see what a join closes behind
        // the places. From Oriana's hut with Abrecan and Godric kept out, Brenna and then Rheda joined in Gwernia castle, whose way out
        // only two of Abrecan, Godric and Rheda open, and the questioning outside it (63) that the castle's conversations wait on was
        // walled off.
        if (!_memberResting && _outBans is null && Game.Party.HasEmptySlot())
        {
            var member = new MemberGoal();
            var (steps, plan) = PlanTo(member, state);
            if (steps.Count == 0)
            {
                Rest($"no step towards it: {plan?.Why ?? "the planner found none"}");
            }
            else if (Losses(relaxation, state, steps[0], live) is { Count: > 0 } lost)
            {
                Rest($"its next step, {steps[0].Describe()}, would lose {lost.Count} target(s)");
            }
            else
            {
                return Pending(member, steps, plan, live, false);
            }
        }

        // Nothing to do here: plan to the most promising targets, the nearest in the relaxation first. A job riding the story plans again
        // to a target it had no plan to only every few steps: a search that finds nothing goes on to its budget.
        var rides = Rides;
        var (found, tries) = (0, 0);
        var order = live.Select(h => _targets[h]).Where(t => t.NoPlanAt != _step && !(rides && t.NoPlans > 0 && _step - t.NoPlanAt < RideReplan))
            .OrderBy(t => result.FactLayer[Model.FlagFact(t.Handle, true)])
            .ThenBy(t => result.Achiever[Model.FlagFact(t.Handle, true)] is var a && a >= 0 ? Far(Model.Actions[a].Place, here) : float.MaxValue)
            .ToList();
        foreach (var target in order)
        {
            if (found >= MostPlanned || tries++ >= MostPlanTries)
                break;
            var goal = new FlagGoal(target.Flag);
            var clock = Stopwatch.StartNew();
            var (steps, plan) = PlanTo(goal, state);
            _cover!.Plans++;
            _cover.PlanSeconds += clock.Elapsed.TotalSeconds;
            if (steps.Count == 0)
            {
                target.NoPlans++;
                target.NoPlanAt = _step;
                // The planner's why is kept from the first, so a target given up where the run stood says it.
                var stuck = _reach is { } reach ? Stuck(state, goal, reach) : "";
                target.Why = $"no plan: {plan?.Why?.Split(Environment.NewLine)[0] ?? "the planner found none"}{(stuck.Length > 0 ? $"; {stuck}" : "")}";
                if (target.NoPlans >= CoverGoal.MostNoPlans && !rides)
                    target.State = TargetState.GivenUp;
                continue;
            }
            if (Unmet(steps[0]) is { } gate)
            {
                // Its next step's code gate isn't met now (a lock the party can't pick): left until the run has moved on.
                target.NoPlanAt = _step;
                target.Why = $"its next step, {steps[0].Describe()}, needs {gate.What}, which the party doesn't meet";
                continue;
            }
            found++;
            var lost = Losses(relaxation, state, steps[0], live);
            if (lost.Count == 0)
                return Pending(goal, steps, plan, live, false);
            if (fewest is null || lost.Count < fewest.Value.Lost)
                fewest = (goal, steps, plan, lost.Count);
        }
        if (fewest is { } least)
        {
            Progress?.Invoke($"     no step loses nothing; the one that loses fewest ({least.Lost}) is taken: {least.Steps[0].Describe()}");
            return Pending(least.Goal, least.Steps, least.Plan, live, true);
        }
        // A party job with its party whole and no plan to any target rides the story on with the party kept, as the trunk plays it, until
        // the targets come within a plan: Becan joins only between Erromon and the goblin camp's end (5003), and his targets want him at
        // the Barrows and after Lugash, far beyond any plan from where he joins.
        if (rides && found == 0)
        {
            var (steps, plan) = PlanTo(new EndingGoal(), state);
            if (steps.Count == 0 && Release(state) is { } freed)
                (steps, plan) = freed;
            if (steps.Count > 0 && Unmet(steps[0]) is null)
            {
                var lost = Losses(relaxation, state, steps[0], live);
                _movedAt = _step;
                Progress?.Invoke($"     no plan to a target: the story on, with the party kept: {steps[0].Describe()}{(lost.Count > 0 ? $", losing {lost.Count}" : "")}");
                return Pending(new EndingGoal(), steps, plan, live, lost.Count > 0);
            }
            StopRiding("no plan to a target, and no step towards the ending");
            return ChooseCover(state);
        }
        // Every target planned to found nothing where the run stands.
        if (order.Count == 0)
        {
            // The relaxation still sets them, so it's where the last step left the player (a part of the world graph with no way on):
            // they go to a branch from the save before that step, which avoids it. Only where there's no such step, or no save before it,
            // are they given up.
            var save = _lastChosen is { } last && last.Step == _step && _step > 0 ? SaveBefore() : null;
            var targets = live.Select(h => _targets[h]).ToList();
            if (save is not null)
            {
                _cover!.Branches.Add(new CoverBranch(_step, _lastChosen!.Value.Action, save, [.. targets.Select(t => t.Flag)], false, Stranded: true)
                    { ActionIndex = _lastChosen.Value.Index });
                Progress?.Invoke($"     stranded after step {_step} ({_lastChosen.Value.Action}): no plan to any of {targets.Count} live target(s); " +
                    "a branch from the save before it avoids it");
            }
            foreach (var target in targets)
            {
                target.State = save is null ? TargetState.GivenUp : TargetState.Lost;
                target.Why = save is null
                    ? target.Why ?? "no plan from where the run stood"
                    : $"stranded after step {_step} ({_lastChosen!.Value.Action}): no plan to any target from there; a branch from the save before it avoids it";
            }
            // Nothing is left for this run where it stands: it ends, and the branch goes on.
            if (save is not null)
                _coverDone = true;
        }
        return (Goal, [], null);
    }

    /// <summary>
    /// Once nothing is live, the targets that wait on the clock or the weather (<see cref="FlagModel.Horizon"/>) are waited for where the
    /// player stands in trek, an hour at a time, up to the longest horizon of those still waiting and not seen by another job: a day for the
    /// time of day, four weeks for the moon and the rain. Trek brings the network up to date every tick nothing fades, so the ledger sees a
    /// derived flag as soon as it holds. Wanderers may come while he stands, and the battle pilot plays them. The ticks waited.
    /// </summary>
    private long WaitForTheClock()
    {
        var waiting = _cover!.Targets.Where(t => t.State == TargetState.Waits && Model.Flags.Horizon(t.Handle) > 0).ToList();
        if (waiting.Count == 0)
            return 0;
        var hour = (long)Calendar.GameClock.Hour / Game.Clock.Speed;
        // Game time waited, in the clock's own units (it wraps at a year), and when the other jobs' flags were last read.
        ulong waited = 0, refresh = 0;
        var last = Game.Clock.Time;
        var camps = 0;
        var camping = true;
        Progress?.Invoke($"     waiting for the clock: {string.Join(", ", waiting.Take(12).Select(t => FlagIs.Key(t.Flag)))}{(waiting.Count > 12 ? ", …" : "")}");
        while (true)
        {
            waited += (Game.Clock.Time + Game.Clock.Year - last) % Game.Clock.Year;
            last = Game.Clock.Time;
            var horizon = waiting.Count == 0 ? 0 : waiting.Max(t => Model.Flags.Horizon(t.Handle));
            if (_cover.Goal.CoveredElsewhere is { } elsewhere && waited >= refresh)
            {
                _elsewhere = elsewhere();
                refresh = waited + (horizon > MostStoodFor ? Game.Clock.Week : Calendar.GameClock.Day);
            }
            TakeSeen();
            foreach (var target in waiting.Where(t => t.State == TargetState.Waits && _elsewhere.Contains(t.Flag)))
            {
                target.State = TargetState.Covered;
                target.Why = "seen by another job";
            }
            waiting.RemoveAll(t => t.State != TargetState.Waits);
            if (waiting.Count == 0 || waited >= waiting.Max(t => Model.Flags.Horizon(t.Handle)) || OutOfBudget(out _) is not null || Host.End != HostEnd.None)
                break;
            // Months for the date and the season pass by camping, eight hours a camp, where the ground lets the party camp; an ambush is a
            // battle the battle pilot plays. Elsewhere, and for the hour, the moon and the rain, he stands and waits an hour at a time.
            var before = Host.Clock.Ticks;
            if (horizon > MostStoodFor && camping && Resting.CampNow(Host))
            {
                var time = Game.Clock.Time;
                if (Host.RunUntil(h => h.PlayerHasControl && h.Game.Clock.Time != time, 8 * hour) != HostRun.Done && Host.End != HostEnd.None)
                    break;
                // A camp that passed no hours (refused, or its menu left) isn't tried again: he stands instead.
                if ((Game.Clock.Time + Game.Clock.Year - time) % Game.Clock.Year < Calendar.GameClock.Hour)
                    camping = false;
                else
                    camps++;
                continue;
            }
            var until = before + hour;
            if (Host.RunUntil(h => h.Clock.Ticks >= until && h.PlayerHasControl, 4 * hour) != HostRun.Done && Host.End != HostEnd.None)
                break;
        }
        Progress?.Invoke($"     waited {waited / (double)Calendar.GameClock.Day:0.#} game days{(camps > 0 ? $", {camps} camps" : "")}; {waiting.Count} still waiting");
        return (long)waited;
    }

    /// <summary>The longest wait (game time) the player stands through; longer ones, the date's and the season's, pass by camping.</summary>
    private uint MostStoodFor => (uint)Game.Clock.Calendar.Moon.Days * Calendar.GameClock.Day;

    private (Goal Goal, List<PlayerAction> Steps, Plan? Plan) Pending(Goal goal, List<PlayerAction> steps, Plan? plan, HashSet<int> live, bool predicted)
    {
        _pending = (_step + 1, steps[0].Describe(), steps[0].Index, live, predicted);
        _lastChosen = (_step + 1, steps[0].Describe(), steps[0].Index);
        return (goal, steps, plan);
    }

    /// <summary>
    /// The choices to take in the story triggers a step opens (<see cref="PilotStep.Consequences"/>, <see cref="StoryTriggers.Opened"/>):
    /// each is played by its way that loses the fewest of the targets live before the step and then sets the most, where its ways differ.
    /// The queen's conversation (0x03FB) by the way that wins her trust (231) opens her scene at Overworld G12/4 (0x03FC), which then
    /// plays at once; by the host's default it closes without giving Pandara's amulet (234), which its way by choices 26, 62 and 83
    /// gives, and which the riddle at the Jundar Gate (479) wants long after.
    /// </summary>
    private List<ChoiceWanted> Consequences(PlayerAction action, PlanState state)
    {
        if (_pending is not { } pending || pending.Index != action.Index || pending.Live.Count == 0)
            return [];
        var derived = Model.Flags.PlainInputs(pending.Live);
        var wanted = new List<ChoiceWanted>();
        var notes = new List<string>();
        var relaxation = new Relaxation(Model, Enumerable.Range(0, Model.Actions.Count));
        HashSet<int>? live = null;
        int Worth(PlanState next, PlayerAction play)
        {
            if (live is null)
            {
                var result = relaxation.Run(next);
                live = [.. pending.Live.Where(h => result.Reached(Model.FlagFact(h, true)))];
            }
            return pending.Live.Count(h => Sets(next, play, h, derived)) - 1000 * Losses(relaxation, next, play, live).Count;
        }
        foreach (var (trigger, play) in Triggers.Opened(state, action, Worth))
        {
            wanted.AddRange(StepTranslation.Choices(play, Model.Plugins, notes));
            Progress?.Invoke($"     the step opens {trigger.Id}; if it plays, it goes by {play.Describe()}");
        }
        return wanted;
    }

    /// <summary>Whether an action sets a target that isn't set in the state: a plain one by its effects, a derived one by its formula.</summary>
    private bool Sets(PlanState state, PlayerAction action, int target, HashSet<int> derivedInputs)
    {
        if (Model.Flags.Kind(target) == FlagKind.Plain)
            return !state.Plain(target) && Model.Adds(action.Index).Contains(Model.FlagFact(target, true));
        if (Model.Flags.Kind(target) != FlagKind.Derived || SetFor(state, target)
            || !Model.Adds(action.Index).Any(f => f < 2 * Model.Flags.Count && derivedInputs.Contains(f / 2)))
            return false;
        return SetFor(state.Apply(action), target);
    }

    /// <summary>How near (as <see cref="Far"/> measures) a step of a target's relaxed plan must be to be taken first (<see cref="NearHelpful"/>).</summary>
    public const float NearHelpfulFar = 30;

    /// <summary>The targets whose relaxed plans are looked at for a near step, the first in the relaxation first.</summary>
    private const int MostHelpfulTargets = 8;

    /// <summary>The last near step taken and the state it was taken in, to ban one that changed nothing.</summary>
    private (PlanState State, PlayerAction Action)? _helpfulLast;

    /// <summary>
    /// A first step of a live target's relaxed plan (<see cref="Relaxation.Extract"/>'s helpful actions) that can be done now, within
    /// <see cref="NearHelpfulFar"/> of the player, and loses no live target; null if none. A step taken so that changed nothing is banned
    /// where it was taken.
    /// </summary>
    private (PlayerAction Action, int Target)? NearHelpful(PlanState state, Relaxation relaxation, Relaxation.Result result, HashSet<int> live, HashSet<int> banned, Place? here)
    {
        // One played again for a roll that went against it changed nothing by the roll, not by the step: Pandara's Troubadour check at
        // Overworld G12/16 (0x03FB) was banned so after its first miss, and the run stranded without her amulet (234).
        if (_helpfulLast is { } last && last.State.Equals(state) && Played.LastOrDefault() is not { Again: true })
        {
            Ban(last.Action, state);
            banned.Add(last.Action.Index);
        }
        _helpfulLast = null;
        foreach (var h in live.Where(h => _targets[h].NoPlanAt != _step).OrderBy(h => result.FactLayer[Model.FlagFact(h, true)]).Take(MostHelpfulTargets))
        {
            var goal = new FlagGoal(Model.Flags.Id(h));
            var facts = _planner.GoalFacts(state, goal);
            if (facts.Count == 0)
                continue;
            var relevant = _planner.Relevant(facts);
            relevant.ExceptWith(banned);
            var relaxed = new Relaxation(Model, relevant);
            if (relaxed.Extract(relaxed.Run(state), facts) is not { } plan)
                continue;
            foreach (var a in plan.Helpful)
            {
                var action = Model.Actions[a];
                if (banned.Contains(a) || !state.CanDo(action) || Unmet(action) is not null || Far(action.Place, here) > NearHelpfulFar
                    || Losses(relaxation, state, action, live).Count > 0)
                    continue;
                _helpfulLast = (state, action);
                Progress?.Invoke($"     near, on the way to {FlagIs.Key(Model.Flags.Id(h))}: {action.Describe()}");
                return (action, h);
            }
        }
        return null;
    }

    /// <summary>The loss check (<see cref="LossCheck.Lost"/>), timed.</summary>
    private List<int> Losses(Relaxation relaxation, PlanState state, PlayerAction action, HashSet<int> live)
    {
        var clock = Stopwatch.StartNew();
        var lost = LossCheck.Lost(relaxation, state, action, live);
        // Opening a trapped container and its trap going off each rule the other out. The run opens it, as it would without the trap's
        // flag to see, and the look after the step sends the exploded flag to a branch from the save before it, which sets the trap off
        // once the opened flag is covered.
        if (action.Kind == ActionKind.Open && action.Place is { } place && Springs.TryGetValue(place, out var blown))
            lost.Remove(blown);
        _cover!.LossChecks++;
        _cover.LossSeconds += clock.Elapsed.TotalSeconds;
        return lost;
    }

    /// <summary>The first of a step's code gates the party doesn't meet now (<see cref="CodeGates.Meets"/>), which keeps it from being played.</summary>
    private CodeGate? Unmet(PlayerAction action) => action.Gates.Distinct().FirstOrDefault(g => CodeGates.Meets(g, Game) == false);

    private bool SetFor(PlanState state, int handle) => LossCheck.SetFor(state, handle);

    /// <summary>A live target the action sets for certain that isn't set now, the first such; null if none.</summary>
    private int? Gains(PlanState state, PlayerAction action, HashSet<int> live, HashSet<int> derivedInputs)
    {
        var touches = false;
        foreach (var f in Model.Adds(action.Index))
        {
            if (f >= 2 * Model.Flags.Count)
                continue;
            var h = f / 2;
            if (f % 2 == 0 && live.Contains(h) && !state.Plain(h))
                return h;
            touches |= derivedInputs.Contains(h);
        }
        if (!touches)
            return null;
        var next = state.Apply(action);
        foreach (var h in live)
        {
            if (Model.Flags.Kind(h) == FlagKind.Derived && SetFor(next, h) && !SetFor(state, h))
                return h;
        }
        return null;
    }

    /// <summary>How far a place is from the player (<see cref="Distance"/>); a step with no place is no distance.</summary>
    private float Far(RecordId? place, Place? here) => place is { } id ? Distance(PositionOf(Model.Plugins, id), here) : 0;

    /// <summary>The walk to a step's map object by the world graph's route, or its distance as the crow flies and more where there's none.</summary>
    private float Routed(PlayerAction action, Place? here, float far)
    {
        if (here is not { } from || action.Place is not { } place || place.Type != RecordTypes.MapObject)
            return far;
        var clock = Stopwatch.StartNew();
        var route = Graph.Route(Game, from, place);
        _cover!.Routes++;
        _cover.RouteSeconds += clock.Elapsed.TotalSeconds;
        return route.Route is { } r ? r.Length : far + 5_000;
    }

    /// <summary>A step towards a target failed: it's given up on once that's happened <see cref="CoverGoal.MostFailures"/> times running.</summary>
    private void CoverFailed(FlagGoal goal, RunStep step)
    {
        if (!_targets.TryGetValue(Model.Flags.Handle(goal.Flag), out var target) || target.State != TargetState.Live)
            return;
        if (++target.Failures < _cover!.Goal.MostFailures)
            return;
        target.State = TargetState.GivenUp;
        target.Why = $"{target.Failures} steps towards it failed, the last {step.Action.Describe()}: {step.Summary}";
        Progress?.Invoke($"     target {FlagIs.Key(goal.Flag)} given up: {target.Why}");
    }

    /// <summary>
    /// A step towards a target played out. One whose own effects set it, played out with the target not seen set, failed all the same: it's
    /// banned where it was played and counted against the target, so the run doesn't walk into a tripwire that sets nothing again and
    /// again. Otherwise the target's failures start again.
    /// </summary>
    private void CoverDone(FlagGoal goal, RunStep step, PlanState state)
    {
        if (!_targets.TryGetValue(Model.Flags.Handle(goal.Flag), out var target))
            return;
        var meant = Model.Adds(step.Action.Index).Contains(Model.FlagFact(target.Handle, true));
        if (meant && Host.Ledger?.Seen(target.Handle) == false && !Game.Flags.Get(target.Handle))
        {
            Ban(step.Action, state);
            CoverFailed(goal, step with { Summary = $"{step.Summary}, but the flag wasn't set" });
            return;
        }
        target.Failures = 0;
    }

    /// <summary>
    /// A step towards someone joining played out. One that brought no one in failed all the same: it's banned where it was played, and
    /// after <see cref="MostMemberMisses"/> such running the member goal rests until the next milestone. The companions' scenes at
    /// Overworld H13 and I13 (0x0529 by choice 94, 0x0527 by 110) each play out with no one joining, and a run would go from one to the
    /// other without end.
    /// </summary>
    private void CoverMemberDone(RunStep step, PlanState state, bool joined)
    {
        if (joined)
        {
            _memberMisses = 0;
            return;
        }
        Ban(step.Action, state);
        if (++_memberMisses >= MostMemberMisses)
        {
            _memberMisses = 0;
            Rest($"{MostMemberMisses} steps towards it played out with no one joining");
        }
    }

    private int _memberMisses;

    /// <summary>Steps towards someone joining that may play out with no one joining before the member goal rests.</summary>
    private const int MostMemberMisses = 2;

    /// <summary>
    /// Steps a cover run may play with no target covered, lost or given up before it gives the rest up: a guard against any loop that
    /// plays out step after step and does nothing for the targets.
    /// </summary>
    private const int MostIdleSteps = 60;

    /// <summary>The last step at which a target was covered, lost or given up.</summary>
    private int _movedAt;

    private int _movedCount = -1;

    /// <summary>
    /// As the run stops: what the last step saw and lost, looked at once more where the player has the controls in trek. The targets
    /// still live stay so, for whoever runs the job to carry on or give up.
    /// </summary>
    private void FinishCover()
    {
        if (_cover is null)
            return;
        if (!_coverDone && Host.End != HostEnd.None)
        {
            // The game ended in the last step (a battle lost again on its replay): its live targets go to a branch from the save before
            // it, which avoids it, as a stranded run's do.
            TakeSeen();
            var live = _cover.Targets.Where(t => t.State == TargetState.Live).ToList();
            var save = _lastChosen is { } last && last.Step == _step && _step > 0 && live.Count > 0 ? SaveBefore() : null;
            if (save is null)
                return;
            _cover.Branches.Add(new CoverBranch(_step, _lastChosen!.Value.Action, save, [.. live.Select(t => t.Flag)], false, Stranded: true, Ended: true)
                { ActionIndex = _lastChosen.Value.Index });
            foreach (var target in live)
            {
                target.State = TargetState.Lost;
                target.Why = $"the game ended ({Host.End}) in step {_step} ({_lastChosen.Value.Action}); a branch from the save before it avoids it";
            }
            Progress?.Invoke($"     the game ended in step {_step}: {live.Count} live target(s) go to a branch from the save before it, which avoids it");
            return;
        }
        if (_coverDone || Host.End != HostEnd.None || !Host.PlayerHasControl)
        {
            TakeSeen();
            return;
        }
        var state = Now();
        MakeReach(state);
        LookAtTargets(state);
    }

    /// <summary>
    /// The game as it stands written to <paramref name="path"/>, as the menu's save is, for a job to go on from: only with the player in
    /// trek with the controls. Whether it was.
    /// </summary>
    public bool SaveNow(string path)
    {
        if (Host.End != HostEnd.None || !Host.PlayerHasControl || !Host.Session.NotePlace())
            return false;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        SaveFile.Write(path, Save());
        return true;
    }
}
