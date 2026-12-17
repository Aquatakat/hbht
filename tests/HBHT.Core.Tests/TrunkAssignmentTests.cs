using HBHT.Core.Playthrough;

namespace HBHT.Core.Tests;

/// <summary>
/// The trunk's assignment (<see cref="Trunk.Choose"/>, <see cref="Trunk.Assign"/>): each target goes to the latest trunk save of those
/// within the slack of its nearest, and a target with no window goes to the start's job or nowhere.
/// </summary>
public sealed class TrunkAssignmentTests
{
    private static TrunkLook Look(int step, params (int Flag, float Far)[] live) =>
        new(step, live.ToDictionary(l => Ids.Flag(l.Flag), l => l.Far), 1, 0);

    [Fact]
    public void TheLatestSaveWithinFiftyOfTheNearestIsChosen()
    {
        // Nearest at step 3 (20); steps 5 and 7 are within 50 of it, step 9 isn't.
        Assert.Equal(7, Trunk.Choose([(1, 400), (3, 20), (5, 60), (7, 69), (9, 71)]));
    }

    [Fact]
    public void FarOffTheSlackIsHalfAsFarAgainAsTheNearest()
    {
        // Nearest 1,000: within 1,500 rather than 1,050.
        Assert.Equal(6, Trunk.Choose([(2, 1_000), (4, 1_200), (6, 1_490), (8, 1_510)]));
        // Near, 50 is the more.
        Assert.Equal(4, Trunk.Choose([(2, 10), (4, 59), (6, 61)]));
    }

    [Fact]
    public void AWindowWithOneSaveTakesItAndNoneTakesNothing()
    {
        Assert.Equal(12, Trunk.Choose([(12, 5_000)]));
        Assert.Null(Trunk.Choose([]));
    }

    [Fact]
    public void AnotherMapSetsDistanceIsTheSameFromEverySaveSoTheLatestIsTaken()
    {
        // A target in a map set the trunk never stands in is 10,000 and a bit from every save: the latest in its window, where the party
        // is furthest on.
        Assert.Equal(30, Trunk.Choose([(10, 10_012), (20, 10_012), (30, 10_012)]));
        // One save in its map set wins over the rest.
        Assert.Equal(20, Trunk.Choose([(10, 10_012), (20, 300), (30, 10_012)]));
    }

    [Fact]
    public void EveryTargetGoesToOneSaveInItsWindowTheStartsJobOrNowhere()
    {
        var saves = new[]
        {
            Look(1, (10, 5), (11, 300)),
            Look(2, (10, 30), (11, 250), (12, 40)),
            Look(4, (11, 100), (12, 400)),
        };
        // 13 is live only from the start, 14 from nowhere, 15 the trunk set itself.
        var start = Look(0, (10, 5), (11, 300), (12, 40), (13, 70), (15, 0));
        var targets = new[] { 10, 11, 12, 13, 14, 15 }.Select(Ids.Flag).ToList();
        var assignment = Trunk.Assign(targets, saves, start, new HashSet<HBHT.Plugins.RecordId> { Ids.Flag(15) });

        Assert.Equal(2, assignment.Chosen[Ids.Flag(10)]);
        Assert.Equal(4, assignment.Chosen[Ids.Flag(11)]);
        Assert.Equal(2, assignment.Chosen[Ids.Flag(12)]);
        Assert.Equal([Ids.Flag(13)], assignment.FromStart);
        Assert.Equal([Ids.Flag(14)], assignment.Nowhere);
        Assert.Equal([Ids.Flag(15)], assignment.Covered);
        // Each chosen save is in the target's window.
        foreach (var (target, step) in assignment.Chosen)
            Assert.Contains(saves, s => s.Step == step && s.Live.ContainsKey(target));
        Assert.Equal([2, 4], assignment.ByStep().Keys);
    }

    [Fact]
    public void AGivenUpTargetIsTriedAgainFromTheLatestUntriedSaveThenTheNearest()
    {
        (int, float)[] window = [(3, 40), (10, 5), (20, 300), (30, 5)];
        Assert.Equal(30, Trunk.Retry(window, new HashSet<int> { 10 }, round: 1));
        // The nearest untried, the latest of equals.
        Assert.Equal(3, Trunk.Retry(window, new HashSet<int> { 10, 30 }, round: 2));
        Assert.Equal(30, Trunk.Retry(window, new HashSet<int> { 10 }, round: 2));
        Assert.Null(Trunk.Retry(window, new HashSet<int> { 3, 10, 20, 30 }, round: 3));
    }
    [Fact]
    public void ARetryTriesFirstTheLatestSaveWhosePlanStartsAtHandInNoMoreLayersThanWhereItWasTried()
    {
        // Sheridan's goodbye (82): nearest the castle's saves (4 to 7), given up from step 6, where it's 5 layers on; from Oriana's hut (2,
        // 3) its plan's first step, her door, is at hand and it's 4 layers on. Step 1's plan starts at hand too, but 6 layers on.
        (int, float)[] window = [(1, 10_010), (2, 10_010), (3, 10_010), (4, 412), (5, 457), (6, 206), (7, 400)];
        var starts = new Dictionary<int, (float Start, int Layer)>
        {
            [1] = (25, 6), [2] = (3.5f, 4), [3] = (6.2f, 4), [4] = (193, 5), [5] = (456, 5), [6] = (461, 5), [7] = (10_029, 5),
        };
        Assert.Equal(3, Trunk.Retry(window, new HashSet<int> { 6 }, round: 1, starts));
        Assert.Equal(2, Trunk.Retry(window, new HashSet<int> { 6, 3 }, round: 2, starts));
        // With the near starts tried, the rounds go on as before: the latest, then the nearest.
        Assert.Equal(7, Trunk.Retry(window, new HashSet<int> { 6, 3, 2 }, round: 3, starts));
        Assert.Equal(4, Trunk.Retry(window, new HashSet<int> { 6, 3, 2, 7 }, round: 4, starts));
        // Step 1 starts at hand but is more layers on than any save tried, as an earlier save mostly is: it isn't taken first.
        Assert.Equal(7, Trunk.Retry(window, new HashSet<int> { 6, 3, 2 }, round: 1, starts));
        // Without what the looks found of the plans' starts (a tree from before stage 10), as before.
        Assert.Equal(7, Trunk.Retry(window, new HashSet<int> { 6 }, round: 1));
    }

    [Fact]
    public void ANearStartNeedsALayerKnownWhereItWasTried()
    {
        (int, float)[] window = [(2, 10_010), (6, 206), (7, 400)];
        // Tried from step 6, of which the look knew nothing: no near start is taken, and the round goes as before.
        var starts = new Dictionary<int, (float Start, int Layer)> { [2] = (3.5f, 1) };
        Assert.Equal(7, Trunk.Retry(window, new HashSet<int> { 6 }, round: 1, starts));
    }

    [Fact]
    public void TheAssignmentFileReadsBackAsItWasWritten()
    {
        List<TrunkLook> saves = [Look(3, (10, 20.04f)) with { Starts = new Dictionary<HBHT.Plugins.RecordId, float> { [Ids.Flag(10)] = 6 }, Layers = new Dictionary<HBHT.Plugins.RecordId, int> { [Ids.Flag(10)] = 4 } }, Look(5, (10, 60), (11, 7))];
        var assignment = Trunk.Assign([Ids.Flag(10), Ids.Flag(11), Ids.Flag(12)], saves, null, new HashSet<HBHT.Plugins.RecordId>());
        var folder = Path.Combine(Path.GetTempPath(), "hbht-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            TrunkAssignmentFile.Of([Ids.Flag(10), Ids.Flag(11), Ids.Flag(12)], assignment, saves, new HashSet<HBHT.Plugins.RecordId>()).Write(folder);
            var file = TrunkAssignmentFile.Read(folder);
            var ten = file.Targets.Single(t => t.Flag == Ids.Flag(10).ToString());
            Assert.Equal("t005", ten.Job);
            Assert.Equal([new TrunkAssignmentFile.Window(3, 20f, 6, 4), new TrunkAssignmentFile.Window(5, 60)], ten.Window);
            Assert.Null(file.Targets.Single(t => t.Flag == Ids.Flag(12).ToString()).Job);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
