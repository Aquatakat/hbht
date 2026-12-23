using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>A node that goes to its links in turn (docs/systems/scripts.md#in-turn): what comes back to it, where it goes after them, and what it's like inside another, over a menu and come to again.</summary>
public sealed class ScriptInTurnTests
{
    private static readonly RecordId Main = RecordId.Parse("my:script/main"), Other = RecordId.Parse("my:script/other");
    private static readonly ScriptOp End = new ScriptOp.ScriptEnd();

    private readonly ScriptRunnerTests.World _world = new();
    private readonly ScriptRunnerTests.Host _host = new();
    private readonly Core.Flags.FlagNetwork _flags = ScriptRunnerTests.Flags();
    private readonly Dictionary<RecordId, ScriptRecord> _scripts = [];

    private static ScriptNode Line(int index, string text, int? link = null, params ScriptOp[] ops) => ScriptNodes.Line(index, text, link, null, ops);
    private static ScriptNode Menu(int index, string text, params int[] links) => ScriptNodes.Node(index, ScriptNodeKind.Menu, text, links, null);
    private static ScriptNode If(int index, int flag, params int[] links) => ScriptNodes.Node(index, ScriptNodeKind.If, "", links, null, new ScriptOp.CheckFlag(Flag(flag)));
    private static ScriptNode InTurn(int index, int? then, params int[] links) => new(index, ScriptNodeKind.InTurn, Links: links, Then: then);

    private ScriptRecord Has(RecordId id, ScriptMode mode, params ScriptNode[] nodes) => _scripts[id] = new ScriptRecord(id, 0, mode, nodes);

    private ScriptRunner Runner(ScriptStart? start = null) => new(_scripts[Main], _flags, _world, _host, new Lcg(), _scripts.GetValueOrDefault, start);

    /// <summary>What's said from here to the end, or for twenty pages, and how it ended, with the choices taken as given and then the first.</summary>
    private static string Rest(ScriptRunner runner, params int[] choices)
    {
        var (said, taken) = (new List<string>(), new Queue<int>(choices));
        for (var i = 0; runner.Ending is null && i < 20; i++)
        {
            if (runner.Status == ScriptStatus.Waiting)
            {
                runner.Resume();
                continue;
            }
            var page = runner.Page!;
            said.Add(page.Line.Text);
            if (page.Choices.Count > 0)
                runner.Choose(taken.TryDequeue(out var choice) ? choice : 0);
            else
                runner.Continue();
        }
        return string.Join(" ", runner.Ending is { } ending ? [.. said, ending.Fault ?? "end"] : said);
    }

    private string Chosen(params int[] choices)
    {
        var runner = Runner();
        runner.Start();
        return Rest(runner, choices);
    }

    private string Played(params ScriptNode[] nodes)
    {
        Has(Main, ScriptMode.Conversation, nodes);
        return Chosen();
    }

    [Fact]
    public void EachIsGoneToAndThenOn()
    {
        Assert.Equal("A B C on end", Played(InTurn(0, 9, 1, 3, 4), Line(1, "A", 2), Line(2, "B"), Line(3, ""), Line(4, "C"), Line(9, "on", null, End)));
        // Its links needn't be there yet.
        Assert.Equal("on end", Played(InTurn(0, 9), Line(9, "on", null, End)));
        Assert.Equal("A on end", Played(Line(0, "", 1), InTurn(1, 9, 2), Line(2, "A", 1), Line(9, "on", null, End)));
        Assert.Contains("nowhere to go on or back to", Played(InTurn(0, null, 1), Line(1, "A")), StringComparison.Ordinal);
    }

    [Fact]
    public void AWayThatEndsOrGoesToWhatsAfterPassesOverTheRest()
    {
        Assert.Equal("A end", Played(InTurn(0, 9, 1, 2), Line(1, "A", null, End), Line(2, "B"), Line(9, "on", null, End)));
        Assert.Equal("A on end", Played(InTurn(0, 9, 1, 2), Line(1, "A", 9), Line(2, "B"), Line(9, "on", null, End)));
        // It's through with them by then, so what goes back goes back past it.
        Assert.Equal("Q A on Q end", Played(Menu(0, "Q", 1, 8), Line(1, "yes", 2), InTurn(2, 9, 3, 4), Line(3, "A", 9), Line(4, "B"), Line(8, "no", null, End), Line(9, "on")));
        // Taken as a choice, too, so that going back to it from there begins it again.
        Assert.Equal("A A end", Played(InTurn(0, 9, 1, 2), Menu(1, "A", 9, 3), Line(2, "B"), Line(3, "no", null, End), Line(9, "on", 0)));
    }

    [Fact]
    public void OneInAnotherGoesBackToThatOneWhenItsThrough()
    {
        Assert.Equal("A 1 2 B on end", Played(InTurn(0, 9, 1, 2, 5), Line(1, "A"), InTurn(2, null, 3, 4), Line(3, "1"), Line(4, "2"), Line(5, "B"), Line(9, "on", null, End)));
        // Going back to the outer one leaves the inner.
        Assert.Equal("1 B on end", Played(InTurn(0, 9, 2, 5), InTurn(2, null, 3, 4), Line(3, "1", 0), Line(4, "2"), Line(5, "B"), Line(9, "on", null, End)));
    }

    [Fact]
    public void AMenuInAWayHasItsOwnLinesBackUntilOneGoesOn()
    {
        Has(Main, ScriptMode.Conversation, InTurn(0, 9, 1, 5), Menu(1, "A?", 2, 3), Line(2, "why", 4), Line(3, "stay", 0), Line(4, "because"), Line(5, "B"), Line(9, "on", null, End));
        Assert.Equal("A? because A? B on end", Chosen(0, 0));
        Assert.Equal("A? B on end", Chosen(1));
    }

    [Fact]
    public void UnderAMenuItGoesBackToItsChoicesAndBeginsAnewTheNextTime()
    {
        Assert.Equal("Q A B Q A B Q end", Played(Menu(0, "Q", 1, 2, 3), Line(1, "all", 4), Line(2, "again", 4), Line(3, "bye", null, End), InTurn(4, null, 5, 6), Line(5, "A"), Line(6, "B")));
        // So it does where it was left for the menu it was come to from.
        Assert.Equal("Q A Q A Q end", Played(Menu(0, "Q", 1, 2, 3), Line(1, "all", 4), Line(2, "again", 4), Line(3, "bye", null, End), InTurn(4, null, 5, 6), Line(5, "A", 0), Line(6, "B")));
    }

    [Fact]
    public void ATestThatGoesNowhereIsOnToTheNext()
    {
        // Flag 1 is set and 2 isn't.
        Assert.Equal("B on end", Played(InTurn(0, 9, 1, 3), If(1, 2, 2), Line(2, "A"), If(3, 1, 4), Line(4, "B"), Line(9, "on", null, End)));
        // With nothing to go back to it's a fault, as it was.
        Assert.Contains("no link to take", Played(If(0, 2, 1), Line(1, "A", null, End)), StringComparison.Ordinal);
    }

    [Fact]
    public void ItsSetupIsRunAsItsBegunAlone()
    {
        Assert.Equal("A B on end", Played(InTurn(0, 9, 1, 2) with { Setup = [new ScriptOp.BattlePace(3), new ScriptOp.CameraCutTo { Mark = 5 }] }, Line(1, "A"), Line(2, "B"), Line(9, "on", null, End)));
        Assert.Single(_host.Cues.OfType<CameraCue>());
    }

    [Fact]
    public void OneThatGoesRoundWithNothingSaidStops()
    {
        Assert.Contains("without showing anything", Played(InTurn(0, 1, 2), Line(1, "", 0), Line(2, "")), StringComparison.Ordinal);
        Assert.Contains("without showing anything", Played(InTurn(0, 0, 1), Line(1, "")), StringComparison.Ordinal);
    }

    [Fact]
    public void InAScriptThatsRunItGoesBackWhenItsThrough()
    {
        Has(Other, ScriptMode.Conversation, InTurn(0, null, 1, 2, 3), Line(1, "A"), If(2, 2, 4), Line(3, "B"), Line(4, "C"));
        Has(Main, ScriptMode.Conversation, InTurn(0, 9, 1, 2), Line(1, "", null, new ScriptOp.ScriptCall(Other)), Line(2, "", null, new ScriptOp.ScriptCall(Other)), Line(9, "on", null, End));
        Assert.Equal("A B A B on end", Chosen());
        // By itself it's done there.
        Has(Main, ScriptMode.Conversation, [.. _scripts[Other].Nodes]);
        var runner = Runner(new ScriptStart(IsCalled: true));
        runner.Start();
        Assert.Equal("A B end", Rest(runner));
    }

    [Fact]
    public void AWayWithNoOneInItsPlaceIsGoneThroughUnsaid()
    {
        Assert.Equal("B on end", Played(InTurn(0, 9, 1, 2), ScriptNodes.Line(1, "A", null, Who.Companion1, new ScriptOp.FlagSet(Flag(5))), Line(2, "B"), Line(9, "on", null, End)));
        Assert.True(_flags.IsSet(Flag(5)));
    }

    [Fact]
    public void ASideTrackGoesInTurnAndIsDoneAfterTheLast()
    {
        Has(Main, ScriptMode.Cutscene, Line(0, "talk", 1, new ScriptOp.TrackStart("a", Node: 4)), Line(1, "", 2, new ScriptOp.TrackWait("a")), Line(2, "after", null, End),
            InTurn(4, null, 5, 6), Line(5, "", null, new ScriptOp.CameraCutTo { Mark = 1 }), Line(6, "", null, new ScriptOp.CameraCutTo { Mark = 2 }));
        var runner = Runner();
        runner.Start();
        Assert.Equal([1, 2], _host.Cues.OfType<CameraCue>().Select(c => c.Mark!.Value));
        Assert.Empty(runner.Tracks);
        Assert.Equal("talk after end", Rest(runner));
        Assert.Empty(runner.Problems);
    }

    [Fact]
    public void ItsPlayedFromAWayAsIfItHadComeThere()
    {
        Has(Main, ScriptMode.Conversation, InTurn(0, 9, 1, 2, 3), Line(1, "A"), Line(2, "B"), Line(3, "C"), Line(9, "on", null, End));
        var runner = Runner();
        runner.StartAt(2, back: [(0, 2)]);
        Assert.Equal("B C on end", Rest(runner));
    }

    [Fact]
    public void OneThatsChangedAsItPlaysGoesOnFromTheWayItWasIn()
    {
        Has(Main, ScriptMode.Conversation, InTurn(0, 9, 1, 2), Line(1, "A"), Line(2, "B"), Line(9, "on", null, End));
        var was = Runner();
        was.Start();
        // Another's put before the one it's in.
        Has(Main, ScriptMode.Conversation, InTurn(0, 9, 3, 1, 2), Line(1, "A"), Line(2, "B"), Line(3, "New"), Line(9, "on", null, End));
        var runner = Runner();
        Assert.True(runner.GoOnFrom(was, n => n));
        Assert.Equal("A B on end", Rest(runner));
    }
}
