using System.Diagnostics;
using System.Numerics;
using HBHT.Core.Flags;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Playthrough;

/// <summary>
/// A party job's run (<see cref="CoverGoal.Party"/>, docs/systems/playthrough.md, "Party jobs"): getting its party first, keeping the
/// members it means to keep, riding the story with them, and letting go of the party when it can't be made.
/// </summary>
public sealed partial class Playthrough
{
    /// <summary>
    /// A party job's next step towards its party (<see cref="CoverGoal.Party"/>), while it isn't whole and the run hasn't stopped trying;
    /// else null. A plan whose first step the loss check says loses targets is planned again without that step, up to
    /// <see cref="MostPartyPlans"/> plans, so the party isn't got by a way that loses what it's wanted for. With none that loses nothing, the one that loses fewest is taken all the same: the party is what the
    /// job is for, and what it loses goes to a branch as any step's does. A party the planner finds no plan to is given up on for the run.
    /// </summary>
    private (Goal Goal, List<PlayerAction> Steps, Plan? Plan)? ChooseParty(PlanState state, Relaxation relaxation, HashSet<int> live)
    {
        var cover = _cover!;
        if (!cover.Goal.HasParty || cover.PartyWhy is not null || PartyWanted.Holds(Game.Party.Contains))
            return null;
        var goal = PartyWanted;
        // A member let go at a join comes back only by a free slot, no one else sent away (the join's newcomer is the story's), and is
        // planned to every few steps as the run rides on, never given up on.
        var again = AnyLetGo;
        if (again && _step - _partyAgainAt < RideReplan)
            return null;
        var slot = again ? PartyNeeds.Leaves(Model, Game.Party.Members.Select(m => m.Entity)) : [];
        if (again)
            _partyAgainAt = _step;
        (List<PlayerAction> Steps, Plan? Plan, int Lost)? best = null;
        var without = new HashSet<int>(slot);
        string? why = null;
        for (var tries = 0; tries < MostPartyPlans; tries++)
        {
            var clock = Stopwatch.StartNew();
            var (steps, plan) = tries == 0 && !again ? PlanTo(goal, state) : Replan(goal, state, without);
            cover.Plans++;
            cover.PlanSeconds += clock.Elapsed.TotalSeconds;
            if (steps.Count == 0 || plan is { Found: false })
            {
                why = plan?.Why?.Split(Environment.NewLine)[0] ?? "the planner found none";
                break;
            }
            var lost = Losses(relaxation, state, steps[0], live).Count;
            if (best is null || lost < best.Value.Lost)
                best = (steps, plan, lost);
            if (lost == 0)
                break;
            without.Add(steps[0].Index);
        }
        if (best is not { } chosen)
        {
            if (again)
                Progress?.Invoke($"     no plan yet to bring back who was let go: {why}");
            else
                StopParty($"no plan: {why}");
            return null;
        }
        if (chosen.Lost > 0)
            Progress?.Invoke($"     towards the party, {chosen.Steps[0].Describe()} loses {chosen.Lost} target(s), the fewest; it's taken all the same");
        return Pending(goal, chosen.Steps, chosen.Plan, live, chosen.Lost > 0);
    }

    /// <summary>The steps a party job keeps out of its plans to keep members out (<see cref="PartyJobs.Joining"/>), while it does.</summary>
    private HashSet<int>? _outBans;

    /// <summary>
    /// Once a party job that keeps members out has nothing live, it lets them in for the rest of the run, if a target it gave up for no
    /// plan may then have one: those are played on. Gwernia castle's conversations need two of Abrecan, Godric and Rheda kept out, and
    /// Gabrion's second talk in the kitchen (1522, derived 5366) needs his first (32) and then the party gathered. Whether it did.
    /// </summary>
    private bool LetIn()
    {
        if (_outBans is null)
            return false;
        _bannedForGood.ExceptWith(_outBans);
        _outBans = null;
        var again = _cover!.Targets.Where(t => t.State == TargetState.GivenUp && t.Why?.StartsWith("no plan", StringComparison.Ordinal) == true).ToList();
        if (again.Count > 0)
            Progress?.Invoke($"     nothing live: the members kept out may join now, for {again.Count} target(s) with no plan");
        foreach (var target in again)
        {
            target.State = TargetState.Live;
            target.NoPlans = 0;
            target.NoPlanAt = -1;
            target.Why = null;
        }
        return again.Count > 0;
    }

    /// <summary>A party job's party: its members in and those it keeps out.</summary>
    private PartyGoal PartyWanted => new(_cover!.Goal.Party, _cover.Goal.Out);

    /// <summary>
    /// Whether the run rides the story on when it has no plan to a target: a party job with members to have in, its party whole now, that
    /// hasn't stopped riding. Its targets with no plan aren't given up for it while it rides.
    /// </summary>
    private bool Rides => _cover!.Goal.Party.Count > 0 && _cover.PartyAt is not null && _rodeTo is null;

    /// <summary>
    /// The members kept who are out of the party since it was whole: let go at one of the story's joins that could send only them away
    /// (<see cref="Release"/>), to be brought back once a slot is free.
    /// </summary>
    private bool AnyLetGo => _cover!.PartyAt is not null && _cover.Goal.Party.Any(m => !Game.Party.Contains(m));

    /// <summary>The step a party job last planned to bring back a member it let go.</summary>
    private int _partyAgainAt = int.MinValue;

    /// <summary>
    /// With no step towards the ending while the party is kept, the plan to it that may let a kept member go at a join that brings someone
    /// else in, if there's one; else null. Niesen's join in Terminor (<c>0x0472</c> at 8/G01/18) is the story's way on, and with Brenna
    /// and Rheda in (who can't leave before Shamsuk) it can send only Keelin away: a job keeping her stranded there. She waits at
    /// Terminor's C05 once met in Port Saiid (5413), and the party goal brings her back when a slot is free, after Shamsuk.
    /// </summary>
    private (List<PlayerAction> Steps, Plan? Plan)? Release(PlanState state)
    {
        var kept = _cover!.Goal.Party.Where(Game.Party.Contains).ToList();
        if (kept.Count == 0)
            return null;
        var letGo = PartyNeeds.Leaves(Model, kept);
        letGo.RemoveWhere(a => !Model.Actions[a].Effects.OfType<Join>().Any(j => !kept.Contains(j.Entity)));
        if (letGo.Count == 0)
            return null;
        var banned = Banned(state);
        banned.ExceptWith(letGo);
        var plan = _planner.Plan(state, new EndingGoal(), Options.PlanBudget, banned);
        if (!plan.Found || plan.Steps.Count == 0)
            return null;
        Progress?.Invoke($"     no step towards the ending with the party kept; one that lets a member go at a join: " +
            $"{string.Join(", ", plan.Steps.Where(s => letGo.Contains(s.Index)).Take(1).Select(s => s.Describe()))}");
        return (plan.Steps.ToList(), plan);
    }

    /// <summary>The step the run stopped riding the story at, if it has.</summary>
    private int? _rodeTo;

    /// <summary>How many steps a run riding the story waits before planning again to a target it had no plan to.</summary>
    private const int RideReplan = 4;

    /// <summary>Stops riding the story: the targets that had no plan twice are given up, as they'd have been.</summary>
    private void StopRiding(string why)
    {
        if (_rodeTo is not null)
            return;
        _rodeTo = _step;
        Progress?.Invoke($"     the story is ridden no further: {why}");
        foreach (var target in _cover!.Targets.Where(t => t.State == TargetState.Live && t.NoPlans >= CoverGoal.MostNoPlans))
        {
            target.State = TargetState.GivenUp;
            target.Why = $"{target.Why}; the story was ridden to step {_step}, and then {why}";
        }
    }

    /// <summary>The plans to the party tried in one look, each without the first steps of those before it that lost targets.</summary>
    private const int MostPartyPlans = 3;

    /// <summary>A new plan to a goal with some more actions banned, beside the run's own bans.</summary>
    private (List<PlayerAction> Steps, Plan? Plan) Replan(Goal goal, PlanState state, IEnumerable<int> without)
    {
        var banned = Banned(state);
        banned.UnionWith(without);
        var plan = _planner.Plan(state, goal, Options.PlanBudget, banned);
        return (plan.Steps.ToList(), plan);
    }

    /// <summary>The run stops trying to make its party, and sweeps its targets with the party it has.</summary>
    private void StopParty(string why)
    {
        _cover!.PartyWhy = why;
        Progress?.Invoke($"     the party is given up on: {why}");
        Entry(EntryKind.Unreachable, null, PartyWanted.Describe(), $"given up on for the run: {why}", fromStep: false);
    }

    /// <summary>
    /// A step towards the party played out. One meant to bring one of its members in, or take one it keeps out away, that did neither failed
    /// all the same: it's banned where it was played, and after <see cref="MostMemberMisses"/> such running the run stops trying to make
    /// its party.
    /// </summary>
    private void CoverPartyDone(RunStep step, PlanState state)
    {
        var wanted = _cover!.Goal.Party.Where(m => !state.InParty(m)).ToList();
        var away = _cover.Goal.Out.Where(state.InParty).ToList();
        var adds = Model.Adds(step.Action.Index);
        if (!wanted.Any(m => Model.PersonFact(m, true) is { } f && adds.Contains(f)) && !away.Any(m => Model.PersonFact(m, false) is { } f && adds.Contains(f)))
            return;
        if (wanted.Any(Game.Party.Contains) || away.Any(m => !Game.Party.Contains(m)))
        {
            _partyMisses = 0;
            return;
        }
        Ban(step.Action, state);
        if (++_partyMisses >= MostMemberMisses)
            StopParty($"{MostMemberMisses} steps towards it played out with none of it joining, the last {step.Action.Describe()}");
    }

    private int _partyMisses;

    /// <summary>The run stops trying to make its party after steps towards it failed in a row.</summary>
    private void CoverPartyFailed() => StopParty($"{Options.MostFailures} steps towards it failed in a row");
}
