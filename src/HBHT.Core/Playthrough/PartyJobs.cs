using HBHT.Plugins;

namespace HBHT.Core.Playthrough;

/// <summary>Where a party job starts: a trunk save, the members to have in the party first and those to keep out, and how far that is.</summary>
/// <param name="Step">The trunk step the save is before.</param>
/// <param name="Members">The members the target needs in the party from there (<see cref="TrunkLook.Needs"/>).</param>
/// <param name="Far">
/// The target's distance from the save, each member's distance to join (0 for one in the party), and each member to keep out's distance
/// to leave (0 for one out of it).
/// </param>
public sealed record PartyStart(int Step, IReadOnlyList<RecordId> Members, float Far)
{
    /// <summary>The members the target needs out of the party from there, and kept out (<see cref="TrunkLook.Out"/>).</summary>
    public IReadOnlyList<RecordId> Out { get; init; } = [];

    /// <summary>The save and the members, as <c>trunk/party.json</c> keeps what each target was tried from.</summary>
    public string Key => $"{Step}:{string.Join("_", Members.Select(m => m.Key))}{(Out.Count > 0 ? $":out {string.Join("_", Out.Select(m => m.Key))}" : "")}";

    /// <summary>The party it gets first.</summary>
    public PartyGoal Goal => new(Members, Out);

    public bool Equals(PartyStart? other) => other is not null && Step == other.Step && Members.SequenceEqual(other.Members) && Out.SequenceEqual(other.Out);

    public override int GetHashCode() => Out.Aggregate(Members.Aggregate(Step, HashCode.Combine), HashCode.Combine);
}

/// <summary>A trunk join that asks only some to leave a full party (<see cref="PartyJobs.Crowds"/>).</summary>
/// <param name="Step">The trunk step of the join.</param>
/// <param name="Leavers">Those its ways can send away.</param>
/// <param name="Party">The trunk's party before it, in its order.</param>
public sealed record Crowd(int Step, IReadOnlySet<RecordId> Leavers, IReadOnlyList<RecordId> Party);

/// <summary>A party round's choice (<see cref="PartyJobs.Choose"/>).</summary>
/// <param name="Chosen">Each target's start, for those given one.</param>
/// <param name="Second">A second start from another save, for those whose party is reached there too.</param>
/// <param name="Tried">By target, the keys of the starts it's now been tried from (<see cref="PartyStart.Key"/>), in order.</param>
public sealed record PartyChoice(Dictionary<RecordId, PartyStart> Chosen, Dictionary<RecordId, PartyStart> Second, Dictionary<RecordId, List<string>> Tried)
{
    /// <summary>
    /// The round's jobs: one for each start chosen, and one for each second start that's no first one's, for targets whose first start
    /// keeps no members (or who have none).
    /// </summary>
    /// <param name="folder">The trunk's folder, relative to the tree's root.</param>
    public List<CoverJob> Jobs(TrunkManifest manifest, string folder, int round)
    {
        var jobs = PartyJobs.Jobs(manifest, Chosen, folder, round);
        var firsts = Chosen.Values.ToHashSet();
        var ids = jobs.Select(j => j.Id).ToHashSet();
        jobs.AddRange(PartyJobs.Jobs(manifest, Second.Where(s => !firsts.Contains(s.Value) && Chosen.GetValueOrDefault(s.Key) is { Members.Count: 0 } or null)
            .ToDictionary(s => s.Key, s => s.Value), folder, round).Where(j => ids.Add(j.Id)));
        return jobs;
    }
}

/// <summary>
/// Party jobs (docs/systems/playthrough.md, "Party jobs"): once a trunk tree is done, the targets still uncovered that need someone in the
/// party from a trunk save get a job from the save best for them, which first gets that party (<see cref="CoverGoal.Party"/>), then
/// sweeps its targets as any cover job does.
/// </summary>
public static class PartyJobs
{
    /// <summary>The most members a target may need: the party holds four, Alaron always among them.</summary>
    public const int MostMembers = HBHT.Core.Characters.Party.MaxSize - 1;

    /// <summary>
    /// The trunk saves a target may start a party job from, best first: those it's live from and needs someone in the party from (no more
    /// than <see cref="MostMembers"/>, each able to join there) or someone out of it (each in the party able to leave there), each weighed
    /// by the target's distance and the members' distances to join or leave. A member it needs both in and out of it, as Godric's agreeing
    /// to join (73) needs him out until the conversation that sets it brings him in, is kept out, but for the steps that set the target.
    /// They're ordered as <see cref="Trunk.Choose"/> picks, again and again: the nearest, and of those within its slack the latest, so the
    /// party starts as far on in the story as nearness allows. Starts already tried are left out.
    /// </summary>
    /// <param name="brought">
    /// By each save's step, the members the trunk brings into the party after it (<see cref="Brought"/>): a target that needs only them
    /// has no start there.
    /// </param>
    /// <param name="crowds">The trunk's joins that ask who leaves of only some (<see cref="Crowds"/>): a start's members kept, with those the
    /// trunk has in at such a join whom it can't send away, would fill the party there, so the latest of those to join are kept out.</param>
    public static List<PartyStart> Starts(RecordId target, IEnumerable<TrunkLook> looks, IReadOnlySet<string>? tried = null,
        IReadOnlyDictionary<int, HashSet<RecordId>>? brought = null, IReadOnlyList<Crowd>? crowds = null)
    {
        var options = new List<PartyStart>();
        foreach (var look in looks)
        {
            if (!look.Live.TryGetValue(target, out var far))
                continue;
            var outs = look.Out.GetValueOrDefault(target) ?? [];
            var members = (look.Needs.GetValueOrDefault(target) ?? []).Where(m => !outs.Contains(m)).ToList();
            if (members.Count == 0 && outs.Count == 0)
                continue;
            // Needing only members the trunk brings in itself is the story's own order, not a party: no start here. Needing one it
            // doesn't, the party is all of them: Abrecan and Becan together for 416 at Overworld O17/1 (0x0474), though the trunk
            // brings Abrecan in at the castle. Needing someone out, it's a party whatever the trunk does: the trunk takes them in.
            var later = brought?.GetValueOrDefault(look.Step);
            if (members.Count > MostMembers || outs.Count == 0 && later is not null && members.All(later.Contains))
                continue;
            // Those the trunk brings in later come with the story, which the job rides on with the rest kept: Niesen, whose joining in
            // Terminor is the story's way on, so that every target past it seems to need him, and who dies in Shamsuk's Tower; Abrecan,
            // who leaves at Erromon and comes back at Overworld I13. Kept from the start, a job could never take the story past them.
            // With someone to keep out, members the trunk brings in later are left to the story too, though they're all it needs: Gwernia
            // castle's conversations need Abrecan and Godric out, and in stage 9's tree Rheda in as well, and kept from the castle's save
            // the job had her join there first and never went back out by Oriana's door (51) to the questioning (63) they wait on.
            if (later is not null && (outs.Count > 0 || members.Any(m => !later.Contains(m))))
                members = [.. members.Where(m => !later.Contains(m))];
            // Members the story's later joins can't send away, crowding the members kept, are kept out too, as a start of its own ahead of
            // the one without them: Becan's targets lie past Niesen's join in Terminor, and Keelin's, from saves where Rheda is in and
            // can't leave before Shamsuk, before it.
            var crowding = crowds is not null && members.Count > 0 ? Crowding(look.Step, members, outs, crowds) : [];
            IReadOnlyList<RecordId>[] variants = crowding.Count > 0 ? [[.. outs, .. crowding], outs] : [outs];
            foreach (var those in variants)
            {
                float? joins = 0;
                foreach (var m in members)
                    joins = look.Joins.TryGetValue(m, out var j) ? joins + j : null;
                foreach (var m in those.Where(look.Party.Contains))
                    joins = look.Leaves.TryGetValue(m, out var l) ? joins + l : null;
                if (joins is not { } toJoin)
                    continue;
                var start = new PartyStart(look.Step, members, far + toJoin) { Out = those };
                if (tried?.Contains(start.Key) != true)
                    options.Add(start);
            }
        }
        var ordered = new List<PartyStart>();
        while (options.Count > 0)
        {
            var step = Trunk.Choose(options.Select(o => (o.Step, o.Far)))!.Value;
            var best = options.First(o => o.Step == step);
            ordered.Add(best);
            options.Remove(best);
        }
        return ordered;
    }

    /// <summary>
    /// By each trunk save's step, the members out of the party there whom the trunk itself brings in later. The story's own joins aren't
    /// what a party job is for: from before Rheda joins, most of the targets still uncovered need her, as the story does, and a cover job's
    /// planner brings her in as the trunk did, with a slot free or by a conversation that asks who leaves.
    /// </summary>
    public static Dictionary<int, HashSet<RecordId>> Brought(TrunkManifest manifest)
    {
        var saves = manifest.Saves.OrderBy(s => s.Step).ToList();
        var brought = new Dictionary<int, HashSet<RecordId>>();
        var later = new HashSet<RecordId>();
        for (var i = saves.Count - 1; i >= 0; i--)
        {
            var party = saves[i].Party.Select(m => RecordId.Parse(m.Entity)).ToHashSet();
            brought[saves[i].Step] = [.. later.Where(m => !party.Contains(m))];
            later.UnionWith(party);
        }
        return brought;
    }

    /// <summary>
    /// The trunk's joins whose conversation, with the party full, asks only some members to leave: each with its step, those it can send
    /// away, and the trunk's party before it, in the order they joined. Niesen's in Terminor (<c>0x0472</c> at 8/G01/18) sends away
    /// Abrecan, Arturo, Becan, Godric or Keelin, never Brenna or Rheda, whom the castle brings in and who leave only after Shamsuk.
    /// </summary>
    public static List<Crowd> Crowds(QuestModel model, TrunkManifest manifest)
    {
        var crowds = new List<Crowd>();
        var byDescription = model.Actions.GroupBy(a => a.Describe()).ToDictionary(g => g.Key, g => g.First());
        foreach (var save in manifest.Saves.OrderBy(s => s.Step))
        {
            if (!byDescription.TryGetValue(save.Action, out var action) || action.Place is not { } place
                || action.Effects.OfType<Join>().FirstOrDefault() is not { } join)
                continue;
            var leavers = model.Actions.Where(a => a.Place == place && a.Effects.OfType<Join>().Any(j => j.Entity == join.Entity))
                .SelectMany(a => a.Effects.OfType<Leave>().Select(l => l.Entity)).ToHashSet();
            if (leavers.Count > 0)
                crowds.Add(new Crowd(save.Step, leavers, [.. save.Party.Select(m => RecordId.Parse(m.Entity))]));
        }
        return crowds;
    }

    /// <summary>
    /// The members to keep out of a start's party so its members, kept, leave room at the trunk's crowded joins after it: of those the
    /// trunk has in there whom the join can't send away (and not the first, Alaron), the latest to join, until the kept and the rest are
    /// three. Becan's job from Oriana's hut took Brenna and Rheda as the story does, and at Terminor no way took Niesen in without Becan
    /// leaving.
    /// </summary>
    public static List<RecordId> Crowding(int step, IReadOnlyList<RecordId> members, IReadOnlyList<RecordId> outs, IReadOnlyList<Crowd> crowds)
    {
        var keep = new List<RecordId>();
        foreach (var crowd in crowds.Where(c => c.Step > step))
        {
            var fixedIn = crowd.Party.Skip(1).Where(m => !crowd.Leavers.Contains(m) && !members.Contains(m) && !outs.Contains(m)).ToList();
            // Alaron, the members kept and those fixed in leave a slot: three at most.
            var room = HBHT.Core.Characters.Party.MaxSize - 2 - members.Count;
            for (var i = fixedIn.Count - 1; i >= 0 && i >= room; i--)
            {
                if (!keep.Contains(fixedIn[i]))
                    keep.Add(fixedIn[i]);
            }
        }
        return keep;
    }

    /// <summary>
    /// A party job's name: <c>p&lt;round&gt;-t&lt;step&gt;-&lt;members&gt;</c>, the members by their hex numbers, and those it keeps
    /// out after <c>out-</c>: <c>p1-t006-out-0248_024C</c>.
    /// </summary>
    public static string JobId(int round, PartyStart start)
    {
        static string Hex(IEnumerable<RecordId> members) =>
            string.Join("_", members.Select(m => m.Key.StartsWith("0x", StringComparison.Ordinal) ? m.Key[2..] : m.Key));
        var id = $"p{round}-t{start.Step:000}";
        if (start.Members.Count > 0)
            id += $"-{Hex(start.Members)}";
        if (start.Out.Count > 0)
            id += $"-out-{Hex(start.Out)}";
        return id;
    }

    /// <summary>A party round's jobs: one for each start given targets, at depth 0, with the party it gets first.</summary>
    /// <param name="folder">The trunk's folder, relative to the tree's root.</param>
    public static List<CoverJob> Jobs(TrunkManifest manifest, IReadOnlyDictionary<RecordId, PartyStart> chosen, string folder, int round)
    {
        var saves = manifest.Saves.ToDictionary(s => s.Step);
        return [.. chosen.GroupBy(c => c.Value).OrderBy(g => g.Key.Step).ThenBy(g => g.Key.Key, StringComparer.Ordinal).Select(g => new CoverJob(
            JobId(round, g.Key), null, $"{folder}/{saves[g.Key.Step].Save}", [.. g.Select(c => c.Key.ToString()).Order(StringComparer.Ordinal)], 0,
            g.Key.Step, saves[g.Key.Step].Action, $"party {round}: the targets need {g.Key.Goal.Describe()}",
            Party: [.. g.Key.Members.Select(m => m.ToString())], Out: g.Key.Out.Count > 0 ? [.. g.Key.Out.Select(m => m.ToString())] : null))];
    }

    /// <summary>How many of its starts, best first, a target's party is planned from before it's given no party job.</summary>
    public const int MostPartyStarts = 4;

    /// <summary>
    /// A party round's choice: each target needing a party (<paramref name="needing"/>) given a start, of its <see cref="Starts"/>
    /// (<paramref name="every"/>), whose party the planner reaches by a way that keeps the target. Each start asked about is planned once,
    /// side by side on <paramref name="threads"/> threads, by <paramref name="plan"/> (<see cref="PlanParty"/>, as the job would plan it).
    /// </summary>
    /// <param name="looks">The looks from the trunk's saves, for the party standing at each.</param>
    public static PartyChoice Choose(IReadOnlyList<RecordId> needing, IReadOnlyDictionary<RecordId, List<PartyStart>> every, IEnumerable<TrunkLook> looks,
        Func<PartyStart, (Plan Plan, IReadOnlySet<RecordId> Keeps)> plan, int threads = 1)
    {
        var starts = every.ToDictionary(s => s.Key, s => s.Value.Take(MostPartyStarts).ToList());
        var verdicts = new System.Collections.Concurrent.ConcurrentDictionary<PartyStart, (Plan Plan, IReadOnlySet<RecordId> Keeps)>();
        bool Takes(RecordId target, PartyStart start) => verdicts.TryGetValue(start, out var v) && v.Plan.Found && v.Keeps.Contains(target);
        void PlanAll(IEnumerable<PartyStart> asked) => BigStack.ForEach([.. asked], threads, start => verdicts[start] = plan(start));

        // The first start of each target's from at[target] on whose party the planner reaches keeping it, but those at a step to skip.
        Dictionary<RecordId, PartyStart> Pick(Dictionary<RecordId, int> at, Func<RecordId, PartyStart, bool> skip)
        {
            var chosen = new Dictionary<RecordId, PartyStart>();
            while (true)
            {
                var asked = new HashSet<PartyStart>();
                foreach (var target in needing.Where(t => !chosen.ContainsKey(t)))
                {
                    while (at[target] < starts[target].Count && (skip(target, starts[target][at[target]])
                        || verdicts.ContainsKey(starts[target][at[target]]) && !Takes(target, starts[target][at[target]])))
                        at[target]++;
                    if (at[target] >= starts[target].Count)
                        continue;
                    var start = starts[target][at[target]];
                    if (verdicts.ContainsKey(start))
                        chosen[target] = start;
                    else
                        asked.Add(start);
                }
                if (asked.Count == 0)
                    return chosen;
                PlanAll(asked);
            }
        }
        var at = needing.ToDictionary(t => t, _ => 0);
        var chosen = Pick(at, (_, _) => false);
        // And a second start, from another save, where one's party is reached too: a start the relaxation calls good may be closed by the
        // story's order, which it can't see. Gwernia castle's conversations, from after Phelan's talk, want Oriana's door and the
        // questioning outside the castle (51, 63), which only two joined (5004) lets the party go back out to, closing them; from before it,
        // the job goes out by the door first.
        var at2 = needing.ToDictionary(t => t, t => chosen.ContainsKey(t) ? at[t] + 1 : starts[t].Count);
        var second = Pick(at2, (t, s) => chosen.TryGetValue(t, out var first) && first.Step == s.Step);
        // A target none of whose best starts would do rides along with a start chosen for another, further down its own list, whose
        // party the planner reaches keeping it.
        foreach (var target in needing.Where(t => !chosen.ContainsKey(t)))
        {
            if (every[target].Skip(MostPartyStarts).FirstOrDefault(s => chosen.ContainsValue(s) && Takes(target, s)) is { } along)
                chosen[target] = along;
        }
        // One still with none takes, further down its own list, the first of the next few starts whose party already stands at its save
        // (its members in, those it keeps out out) and whose look keeps it: no plan to the party to fail, only the save being further
        // off. Rheda's talk in Port Saiid (262, 1001) is nearest the saves there, from which every way to take her out is after Shamsuk.
        var party = looks.ToDictionary(l => l.Step, l => l.Party);
        bool Stands(PartyStart s) => party.TryGetValue(s.Step, out var p) && s.Members.All(p.Contains) && !s.Out.Any(p.Contains);
        var further = needing.Where(t => !chosen.ContainsKey(t))
            .ToDictionary(t => t, t => every[t].Skip(MostPartyStarts).Where(Stands).Take(MostPartyStarts).ToList());
        PlanAll(further.Values.SelectMany(s => s).Distinct().Where(s => !verdicts.ContainsKey(s)));
        foreach (var (target, list) in further)
        {
            if (list.FirstOrDefault(s => Takes(target, s)) is { } standing)
                chosen[target] = standing;
        }
        // One that needs, from a save, the members a start chosen there keeps and others besides rides along with it too, if its plan keeps
        // the target: the others join as the job gets to it. Godric and Becan's camp after Shamsuk (468, 5150) goes with Becan's job, which
        // rides the story past Shamsuk; Godric, who leaves on the way, comes back at Overworld H13 (0x0529) before the camp.
        // It does so before a start of its own that keeps them all from the start: theirs strand where the members kept close what the
        // story's order needs first.
        var starts0 = chosen.Values.Distinct().Where(s => s.Members.Count > 0).OrderBy(s => s.Step).ToList();
        foreach (var target in needing)
        {
            var own = chosen.GetValueOrDefault(target);
            if (starts0.FirstOrDefault(s => s != own && Takes(target, s) && (own is null || own.Members.Count > s.Members.Count)
                && every[target].Concat(starts[target]).Any(o => o.Step == s.Step && s.Members.All(o.Members.Contains) && o.Members.Count > s.Members.Count)) is { } with)
                chosen[target] = with;
        }
        // The starts planned and found wanting are tried too: they'd be found wanting again.
        var tried = new Dictionary<RecordId, List<string>>();
        foreach (var target in needing)
        {
            var upTo = Math.Max(at[target] + (chosen.ContainsKey(target) ? 1 : 0), Math.Min(starts[target].Count, at2[target] + (second.ContainsKey(target) ? 1 : 0)));
            tried[target] = [.. starts[target].Take(upTo).Select(s => s.Key), .. further.GetValueOrDefault(target, []).Select(s => s.Key)];
        }
        return new PartyChoice(chosen, second, tried);
    }

    /// <summary>
    /// The plan from a game to the party, as a job would plan it: on a model of its own, with the world graph's places from where the
    /// player stands, within <paramref name="budget"/> states, never leaving one of the members out nor bringing in one it keeps out
    /// (<see cref="Banned"/>). With it, the targets of those given that the relaxation, without what the job never takes, still sets once
    /// the plan's steps are taken (with the places as they stand in the game): a plan that gets the party by a way that loses a target is
    /// no start for it. The relaxation can't see every loss this way: from Gwernia castle the plan to Godric goes through Erromon's
    /// 7/E03/1 (0x03C3), and in the game that step loses 73, which his castle conversation sets.
    /// </summary>
    public static (Plan Plan, IReadOnlySet<RecordId> Keeps) PlanParty(QuestModel shared, WorldGraph graph, GameState game,
        PartyGoal party, IReadOnlyCollection<RecordId> targets, int budget = 4000)
    {
        var model = shared.ForRun();
        var state = PlanState.From(model, game);
        WorldReach.Layered(model, graph, game, state, graph.PlaceOf(game));
        var banned = Banned(model, party, targets);
        var plan = new QuestPlanner(model).Plan(state, party, budget, banned);
        if (!plan.Found)
            return (plan, new HashSet<RecordId>());
        foreach (var step in plan.Steps)
            state = state.Apply(step);
        var result = new Relaxation(model, Enumerable.Range(0, model.Actions.Count).Where(a => !banned.Contains(a))).Run(state);
        return (plan, targets.Where(t => model.Flags.TryHandle(t, out var h) && result.Reached(model.FlagFact(h, true))).ToHashSet());
    }

    /// <summary>What a party job never takes: the steps that leave one of its members out, and those that bring one it keeps out in.</summary>
    public static HashSet<int> Banned(QuestModel model, PartyGoal party, IEnumerable<RecordId> targets)
    {
        var banned = Leaving(model, party.Members);
        banned.UnionWith(Joining(model, party.Without, targets));
        return banned;
    }

    /// <summary>
    /// The actions that bring one of the members kept out into the party, even for a moment (<see cref="PartyNeeds.Takes"/>), but for
    /// those that set one of the targets: a party job keeping Godric out takes his castle conversation all the same, which sets 73 as he
    /// joins.
    /// </summary>
    public static HashSet<int> Joining(QuestModel model, IEnumerable<RecordId> members, IEnumerable<RecordId> targets)
    {
        var taking = PartyNeeds.Takes(model, members);
        var facts = targets.Where(t => model.Flags.TryHandle(t, out _)).Select(t => model.FlagFact(model.Flags.Handle(t), true)).ToHashSet();
        taking.RemoveWhere(a => model.Adds(a).Any(facts.Contains));
        return taking;
    }

    /// <summary>
    /// The actions that leave one of the members out of the party: their last word on the member is a <see cref="Leave"/>. A party job
    /// never takes them, so the party it made stays made.
    /// </summary>
    public static HashSet<int> Leaving(QuestModel model, IEnumerable<RecordId> members) => PartyNeeds.Leaves(model, members);
}
