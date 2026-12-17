using HBHT.Core.Playthrough;
using HBHT.Plugins;

namespace HBHT.Core.Tests;

/// <summary>
/// Party jobs' starts (<see cref="PartyJobs.Starts"/>, <see cref="PartyJobs.Brought"/>): a target goes to the trunk saves it needs someone
/// from, weighed by its distance and the members' distances to join, best first; members the trunk brings in itself aren't asked for.
/// </summary>
public sealed class PartyJobsTests
{
    private static readonly RecordId Becan = Ids.Entity(0x0242);
    private static readonly RecordId Godric = Ids.Entity(0x0248);
    private static readonly RecordId Rheda = Ids.Entity(0x024C);
    private static readonly RecordId Keelin = Ids.Entity(0x0249);

    private static TrunkLook Look(int step, float far, IReadOnlyList<RecordId> needs, params (RecordId Member, float Far)[] joins) =>
        new(step, new Dictionary<RecordId, float> { [Ids.Flag(10)] = far }, 1, 0)
        {
            Needs = needs.Count == 0 ? new Dictionary<RecordId, IReadOnlyList<RecordId>>() : new Dictionary<RecordId, IReadOnlyList<RecordId>> { [Ids.Flag(10)] = needs },
            Joins = joins.ToDictionary(j => j.Member, j => j.Far),
        };

    [Fact]
    public void ATargetsStartsAreTheSavesItNeedsSomeoneFromNearestFirstWithTheLatestWithinTheSlack()
    {
        List<TrunkLook> looks =
        [
            Look(2, 40, [Becan], (Becan, 10)),
            Look(4, 30, [Becan], (Becan, 50)),
            // Nothing needed from here: no party job starts here.
            Look(6, 5, []),
            // Godric can't join from here.
            Look(8, 5, [Godric]),
            Look(9, 300, [Becan], (Becan, 400)),
        ];
        var starts = PartyJobs.Starts(Ids.Flag(10), looks);
        // 50 and 80: both within 50 of the nearest, so the later first; then the far one.
        Assert.Equal([4, 2, 9], starts.Select(s => s.Step));
        Assert.All(starts, s => Assert.Equal([Becan], s.Members));
        Assert.Equal(80, starts[0].Far);

        // A start tried before is left out.
        Assert.Equal([2, 9], PartyJobs.Starts(Ids.Flag(10), looks, new HashSet<string> { starts[0].Key }).Select(s => s.Step));
        // A target live from nowhere it needs someone from has none.
        Assert.Empty(PartyJobs.Starts(Ids.Flag(11), looks));
    }

    [Fact]
    public void ATargetNeedingOnlyMembersTheTrunkBringsInLaterHasNoStartThere()
    {
        var manifest = new TrunkManifest("the ending", true, null, 3, 0, 0,
        [
            new TrunkSave(1, "a", 0, null, [new MemberLevel(Ids.Alaron.ToString(), "Alaron", 1, 0)], "t001.sav"),
            new TrunkSave(2, "b", 0, null, [new MemberLevel(Ids.Alaron.ToString(), "Alaron", 1, 0), new MemberLevel(Rheda.ToString(), "Rheda", 1, 0)], "t002.sav"),
            new TrunkSave(3, "c", 0, null, [new MemberLevel(Ids.Alaron.ToString(), "Alaron", 1, 0)], "t003.sav"),
        ], [], DateTimeOffset.UnixEpoch);
        var brought = PartyJobs.Brought(manifest);
        Assert.Equal([Rheda], brought[1]);
        Assert.Empty(brought[2]);
        Assert.Empty(brought[3]);

        // Rheda alone from step 1 is the story's own order: she joins there as the trunk has her. From step 3, where the trunk never
        // brings her back, she's a party; and with Godric, whom the trunk never brings, so is the pair from step 1, whose job has Godric
        // alone to keep: Rheda comes with the story, which the job rides on.
        List<TrunkLook> alone = [Look(1, 10, [Rheda], (Rheda, 5)), Look(3, 10, [Rheda], (Rheda, 5))];
        Assert.Equal([3], PartyJobs.Starts(Ids.Flag(10), alone, brought: brought).Select(s => s.Step));
        List<TrunkLook> pair = [Look(1, 10, [Rheda, Godric], (Rheda, 5), (Godric, 20)), Look(3, 10, [Rheda], (Rheda, 5))];
        var starts = PartyJobs.Starts(Ids.Flag(10), pair, brought: brought);
        Assert.Equal([(3, (IReadOnlyList<RecordId>)[Rheda]), (1, [Godric])], starts.Select(s => (s.Step, s.Members)), Comparer);
        Assert.Equal(30, starts[1].Far);
    }

    private static readonly IEqualityComparer<(int, IReadOnlyList<RecordId>)> Comparer =
        EqualityComparer<(int, IReadOnlyList<RecordId>)>.Create((a, b) => a.Item1 == b.Item1 && a.Item2.SequenceEqual(b.Item2), x => x.Item1);

    [Fact]
    public void ATargetNeedingSomeoneOutStartsWhereverTheTrunkTakesThemInAndWeighsTheirLeaving()
    {
        var manifest = new TrunkManifest("the ending", true, null, 2, 0, 0,
        [
            new TrunkSave(1, "a", 0, null, [new MemberLevel(Ids.Alaron.ToString(), "Alaron", 1, 0)], "t001.sav"),
            new TrunkSave(2, "b", 0, null, [new MemberLevel(Ids.Alaron.ToString(), "Alaron", 1, 0), new MemberLevel(Rheda.ToString(), "Rheda", 1, 0)], "t002.sav"),
        ], [], DateTimeOffset.UnixEpoch);
        var brought = PartyJobs.Brought(manifest);
        TrunkLook Out(int step, float far, IReadOnlyList<RecordId> party, IReadOnlyList<RecordId> needs, IReadOnlyList<RecordId> outs,
            params (RecordId Member, float Far)[] leaves) =>
            new(step, new Dictionary<RecordId, float> { [Ids.Flag(10)] = far }, 1, 0)
            {
                Party = party,
                Needs = needs.Count == 0 ? new Dictionary<RecordId, IReadOnlyList<RecordId>>() : new Dictionary<RecordId, IReadOnlyList<RecordId>> { [Ids.Flag(10)] = needs },
                Out = new Dictionary<RecordId, IReadOnlyList<RecordId>> { [Ids.Flag(10)] = outs },
                Joins = new Dictionary<RecordId, float> { [Godric] = 7, [Becan] = 3 },
                Leaves = leaves.ToDictionary(l => l.Member, l => l.Far),
            };
        // Before Rheda joins, though the trunk brings her in, keeping her out is a party; after, she must leave first, which weighs.
        List<TrunkLook> looks =
        [
            Out(1, 100, [Ids.Alaron], [], [Rheda]),
            Out(2, 10, [Ids.Alaron, Rheda], [], [Rheda], (Rheda, 20)),
        ];
        var starts = PartyJobs.Starts(Ids.Flag(10), looks, brought: brought);
        Assert.Equal([2, 1], starts.Select(s => s.Step));
        Assert.All(starts, s => Assert.Equal([Rheda], s.Out));
        Assert.All(starts, s => Assert.Empty(s.Members));
        Assert.Equal(30, starts[0].Far);
        Assert.Equal("2::out 0x024C", starts[0].Key);
        Assert.Equal("the party without 0x024C", starts[0].Goal.Describe());
        // One she can't leave from is no start.
        Assert.Equal([1], PartyJobs.Starts(Ids.Flag(10), [looks[0], Out(2, 10, [Ids.Alaron, Rheda], [], [Rheda])]).Select(s => s.Step));

        // Needed both in and out, as Godric's agreeing to join (73) needs him out until the conversation that sets it brings him in: out.
        var both = PartyJobs.Starts(Ids.Flag(10), [Out(1, 10, [Ids.Alaron], [Godric, Becan], [Godric, Rheda])]);
        var start = Assert.Single(both);
        Assert.Equal([Becan], start.Members);
        Assert.Equal([Godric, Rheda], start.Out);
        Assert.Equal("p2-t001-0242-out-0248_024C", PartyJobs.JobId(2, start));
        Assert.Equal("p1-t002-out-024C", PartyJobs.JobId(1, starts[0]));
    }

    [Fact]
    public void MembersAStorysJoinCantSendAwayAreKeptOutWhereTheMembersKeptWouldFillTheParty()
    {
        // Niesen's join in Terminor (the trunk's step 37) sends away only Abrecan, Arturo, Becan, Godric or Keelin; the trunk has Alaron,
        // Brenna, Rheda and Arturo there. Kept from step 3, Becan with Brenna and Rheda would leave no way for Niesen: Rheda, the later to
        // join, is kept out.
        RecordId alaron = Ids.Entity(0x023F), abrecan = Ids.Entity(0x023E), arturo = Ids.Entity(0x0240), brenna = Ids.Entity(0x0243),
            keelin = Ids.Entity(0x0249);
        List<Crowd> crowds = [new(37, new HashSet<RecordId> { abrecan, arturo, Becan, Godric, keelin }, [alaron, brenna, Rheda, arturo])];
        Assert.Equal([Rheda], PartyJobs.Crowding(3, [Becan], [], crowds));
        // Two kept leave no room for either.
        Assert.Equal([Rheda, brenna], PartyJobs.Crowding(3, [Becan, keelin], [], crowds));
        // One kept out already is room enough; and after the join, nothing crowds.
        Assert.Empty(PartyJobs.Crowding(3, [Becan], [Rheda], crowds));
        Assert.Empty(PartyJobs.Crowding(40, [Becan], [], crowds));

        // A start for Becan from step 3 keeps Rheda out, ahead of the one that doesn't.
        var starts = PartyJobs.Starts(Ids.Flag(10), [Look(3, 10, [Becan], (Becan, 5))], crowds: crowds);
        Assert.Equal(2, starts.Count);
        Assert.Equal([Rheda], starts[0].Out);
        Assert.Empty(starts[1].Out);
    }

    [Fact]
    public void APartyJobIsNamedByItsRoundSaveAndMembersAndCarriesItsParty()
    {
        var start = new PartyStart(7, [Becan, Godric], 12);
        Assert.Equal("p1-t007-0242_0248", PartyJobs.JobId(1, start));
        var manifest = new TrunkManifest("the ending", true, null, 7, 0, 0,
            [new TrunkSave(7, "talk to someone", 0, null, [], "saves/steps/t007.sav")], [], DateTimeOffset.UnixEpoch);
        var jobs = PartyJobs.Jobs(manifest, new Dictionary<RecordId, PartyStart> { [Ids.Flag(10)] = start, [Ids.Flag(11)] = start with { } }, "trunk", 1);
        var job = Assert.Single(jobs);
        Assert.Equal("trunk/saves/steps/t007.sav", job.Save);
        Assert.Equal([Ids.Flag(10).ToString(), Ids.Flag(11).ToString()], job.Targets);
        Assert.Equal([Becan.ToString(), Godric.ToString()], job.Party);
        Assert.Null(job.Out);
        Assert.Equal(0, job.Depth);

        var without = Assert.Single(PartyJobs.Jobs(manifest, new Dictionary<RecordId, PartyStart> { [Ids.Flag(10)] = start with { Out = [Rheda] } }, "trunk", 1));
        Assert.Equal([Rheda.ToString()], without.Out);
        Assert.Equal("p1-t007-0242_0248-out-024C", without.Id);
    }

    [Fact]
    public void ABranchFromAfterThePartyWasMadeSaysSoInItsFile()
    {
        // A party job's branch from after its party was made starts with it made: a member kept who's out of it there was let go at a
        // join, to be brought back, not a party to plan from nothing. A job's file without the field reads as not made.
        var made = new CoverJob("p1-t028-0249.1", "p1-t028-0249", "saves/x.sav", [Ids.Flag(486).ToString()], 1, Party: [Keelin.ToString()], PartyMade: true);
        var back = System.Text.Json.JsonSerializer.Deserialize<CoverJob>(System.Text.Json.JsonSerializer.Serialize(made, CoverQueue.Json), CoverQueue.Json)!;
        Assert.True(back.PartyMade);
        var old = System.Text.Json.JsonSerializer.Deserialize<CoverJob>("""{"Id":"0","Save":null,"Targets":[],"Depth":0}""", CoverQueue.Json)!;
        Assert.Null(old.PartyMade);
    }

    [Fact]
    public void EachTargetTakesItsFirstStartWhosePartyIsReachedKeepingItAndEachStartIsPlannedOnce()
    {
        RecordId a = Ids.Flag(10), b = Ids.Flag(11);
        PartyStart s1 = new(1, [Becan], 10), s2 = new(2, [Becan], 20), s3 = new(3, [Becan], 30);
        Dictionary<RecordId, List<PartyStart>> every = new() { [a] = [s1, s2], [b] = [s2, s3] };
        var planned = new System.Collections.Concurrent.ConcurrentDictionary<PartyStart, int>();
        (Plan, IReadOnlySet<RecordId>) Plan(PartyStart start)
        {
            planned.AddOrUpdate(start, 1, (_, n) => n + 1);
            // s1's party is never reached; s2's keeps both; s3's keeps only b.
            IReadOnlySet<RecordId> keeps = start == s2 ? new HashSet<RecordId> { a, b } : new HashSet<RecordId> { b };
            return (new Plan(start.Goal, start != s1, [], null, [], 0, 0), keeps);
        }
        var choice = PartyJobs.Choose([a, b], every, [], Plan, threads: 2);
        Assert.Equal(s2, choice.Chosen[a]);
        Assert.Equal(s2, choice.Chosen[b]);
        // b's party is reached from another save too; a has no start left past s2.
        Assert.Equal(s3, choice.Second[b]);
        Assert.False(choice.Second.ContainsKey(a));
        Assert.Equal([s1.Key, s2.Key], choice.Tried[a]);
        Assert.Equal([s2.Key, s3.Key], choice.Tried[b]);
        Assert.All(planned.Values, n => Assert.Equal(1, n));
        Assert.Equal(3, planned.Count);
    }
}
