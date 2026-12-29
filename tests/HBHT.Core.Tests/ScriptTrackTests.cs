using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>Side tracks (docs/systems/scripts.md#tracks) as the runner walks them, with the stage's part done by hand. <c>CutSceneTrackTests</c> has them on a stage.</summary>
public sealed class ScriptTrackTests
{
    private static readonly RecordId Alaron = RecordId.Hex(RecordTypes.Entity, 0x023F), Ana = RecordId.Parse("my:entity/ana"), Bo = RecordId.Parse("my:entity/bo");
    private static readonly RecordId Main = RecordId.Parse("my:script/main"), Other = RecordId.Parse("my:script/other");
    private static readonly ScriptOp End = new ScriptOp.ScriptEnd();

    private readonly ScriptRunnerTests.World _world = new();
    private readonly ScriptRunnerTests.Host _host = new();
    private readonly Core.Flags.FlagNetwork _flags = ScriptRunnerTests.Flags();
    private readonly Dictionary<RecordId, ScriptRecord> _scripts = [];

    private static ScriptNode Line(int index, string text, int? link, params ScriptOp[] ops) => ScriptNodes.Line(index, text, link, null, ops);

    private static ScriptOp Start(string track, int node, bool loops = false) => new ScriptOp.TrackStart(track, node, Loops: loops);
    private static ScriptOp Await(string track) => new ScriptOp.TrackWait(track);
    private static ScriptOp AwaitSignal(string signal) => new ScriptOp.TrackWait(Signal: signal);
    private static ScriptOp Walk(RecordId who, int mark) => new ScriptOp.ActorWalkTo(who, mark);
    private static ScriptOp Wait(int ticks) => new ScriptOp.ScriptWait(ticks);

    private ScriptRecord Has(RecordId id, ScriptMode mode, params ScriptNode[] nodes) => _scripts[id] = new ScriptRecord(id, 0, mode, nodes);

    private ScriptRunner Started(params ScriptNode[] nodes)
    {
        Has(Main, ScriptMode.Cutscene, nodes);
        var runner = new ScriptRunner(_scripts[Main], _flags, _world, _host, new Lcg(), _scripts.GetValueOrDefault);
        runner.Start();
        return runner;
    }

    /// <summary>What's gone out so far, each with its track: <c>vann:3</c> for a walk to mark 3, and clears it.</summary>
    private List<string> Walked()
    {
        List<string> walked = [.. _host.Cues.OfType<MoveCue>().Select(m => $"{m.Track?.Name ?? "-"}:{m.Mark}")];
        _host.Cues.Clear();
        return walked;
    }

    private static ScriptTrack Track(ScriptRunner runner, string name) => Assert.Single(runner.Tracks, t => t.Name == name);

    [Fact]
    public void ATrackRunsBesideTheLineThatStartsItAndTheLineIsReadOn()
    {
        var runner = Started(Line(0, "One.", 1, Start("vann", 5)), Line(1, "Two.", 2), Line(2, "Three.", null, End),
            Line(5, "", 6, Walk(Ana, 1)), Line(6, "", 7, Walk(Ana, 2)), Line(7, "", null));
        Assert.Equal((ScriptStatus.Showing, "One."), (runner.Status, runner.Page!.Line.Text));
        Assert.Equal(["vann:1"], Walked());
        runner.Continue();
        Assert.Equal("Two.", runner.Page!.Line.Text);
        Assert.Empty(Walked());
        // It goes on as its own walk's done, and the script stays where it is.
        Track(runner, "vann").Runner.Resume();
        Assert.Equal(["vann:2"], Walked());
        Assert.Equal("Two.", runner.Page!.Line.Text);
        Track(runner, "vann").Runner.Resume();
        Assert.Empty(runner.Tracks);
        runner.Continue();
        runner.Continue();
        Assert.Null(runner.Ending!.Fault);
        Assert.Empty(runner.Problems);
    }

    [Fact]
    public void TheScriptWaitsForATrackAndIsMovedOnAsItsDone()
    {
        var runner = Started(Line(0, "Go!", 1, Start("a", 5), Start("b", 6), Await("a")), Line(1, "", 2, Await("b")), Line(2, "Done.", null, End),
            Line(5, "", null, Walk(Ana, 1)), Line(6, "", null, Walk(Bo, 2)));
        Assert.Equal(["a:1", "b:2"], Walked());
        runner.Continue();
        Assert.Equal(ScriptWait.Track, runner.Wait);
        // The one that isn't waited for yet first: it's been done when it's come to.
        Track(runner, "b").Runner.Resume();
        Assert.Equal(ScriptWait.Track, runner.Wait);
        Track(runner, "a").Runner.Resume();
        Assert.Equal("Done.", runner.Page!.Line.Text);
    }

    [Fact]
    public void ASignalIsWaitedForEitherWayAndStaysGiven()
    {
        var runner = Started(Line(0, "One.", 1, Start("a", 5)), Line(1, "Two.", 2, new ScriptOp.TrackSignal("two")), Line(2, "", 3, AwaitSignal("there")), Line(3, "", 4, AwaitSignal("there")), Line(4, "Three.", null, End),
            Line(5, "", 6, AwaitSignal("two")), Line(6, "", 7, Walk(Ana, 1)), Line(7, "", null, new ScriptOp.TrackSignal("there"), Wait(100)));
        Assert.Empty(Walked());
        runner.Continue();
        Assert.Equal(["a:1"], Walked());
        runner.Continue();
        Assert.Equal(ScriptWait.Track, runner.Wait);
        Track(runner, "a").Runner.Resume();
        // The track goes on after the signal.
        Assert.Equal("Three.", runner.Page!.Line.Text);
        Assert.Equal(ScriptWait.Timer, Track(runner, "a").Runner.Wait);
    }

    [Fact]
    public void ATrackThatLoopsGoesRoundWithTheNextTickAndIsWaitedForToTheEndOfItsRound()
    {
        var runner = Started(Line(0, "One.", 1, Start("a", 5, loops: true)), Line(1, "", 2, Await("a")), Line(2, "Two.", 3), Line(3, "Three.", null, new ScriptOp.TrackStop("a"), End),
            Line(5, "", 6, Walk(Ana, 1)), Line(6, "", null, Walk(Ana, 2)));
        var track = Track(runner, "a");
        void Round()
        {
            track.Runner.Resume();
            track.Runner.Resume();
            Assert.Equal(["a:1", "a:2"], Walked());
            Assert.Equal(ScriptStatus.Showing, runner.Status);
            runner.TickTracks();
        }

        Round();
        Round();
        runner.Continue();
        Assert.Equal(ScriptWait.Track, runner.Wait);
        track.Runner.Resume();
        Assert.Equal(ScriptWait.Track, runner.Wait);
        track.Runner.Resume();
        Assert.Equal("Two.", runner.Page!.Line.Text);
        runner.TickTracks();
        Assert.Same(track, Track(runner, "a"));
        runner.Continue();
        Assert.Empty(runner.Tracks);
        Assert.Same(track, Assert.Single(_host.Cues.OfType<TrackStopCue>()).Stopped);
    }

    [Fact]
    public void ATrackOfTheSameNameTakesTheOthersPlaceAndTheSameOneRunsOn()
    {
        var runner = Started(ScriptNodes.Node(0, ScriptNodeKind.Menu, "Well?", [1, 2], null, Start("a", 5)), Line(1, "Again.", null), Line(2, "On.", 3), Line(3, "Now.", null, Start("a", 6), End),
            Line(5, "", null, Walk(Ana, 1)), Line(6, "", null, Walk(Ana, 2)));
        var first = Track(runner, "a");
        // Back at the menu, whose setup starts it once more.
        runner.Choose(0);
        Assert.Same(first, Track(runner, "a"));
        Assert.Equal(["a:1"], Walked());
        runner.Choose(0);
        Assert.NotSame(first, Track(runner, "a"));
        Assert.True(first.IsDone);
        Assert.Equal(["a:2"], Walked());
    }

    [Fact]
    public void AnotherCutSceneRunsBesideWithItsMarksAndWhoItsAboutAndItsDoneFlagIsLeft()
    {
        _scripts[Other] = Has(Other, ScriptMode.Cutscene, Line(0, "", 1, Walk(Who.Subject, 1)), Line(1, "", null, new ScriptOp.ScriptCall([RecordId.Parse("my:script/third")]))) with { Done = Flag(6) };
        _scripts[RecordId.Parse("my:script/third")] = Has(RecordId.Parse("my:script/third"), ScriptMode.Cutscene, Line(0, "", null, Walk(Who.Subject, 2))) with { Done = Flag(5) };
        var runner = Started(Line(0, "One.", 1, new ScriptOp.TrackStart("a", Script: Other, About: Ana, Marks: 40)), Line(1, "Two.", null, End));
        Assert.Equal((Ana, 41), (Assert.Single(_host.Cues.OfType<MoveCue>()).Actor, 41));
        Assert.Equal(["a:41"], Walked());
        Track(runner, "a").Runner.Resume();
        Assert.Equal(["a:42"], Walked());
        Track(runner, "a").Runner.Resume();
        Assert.Empty(runner.Tracks);
        // Nothing that a side track does is the game's to remember.
        Assert.False(_flags.IsSet(Flag(5)) || _flags.IsSet(Flag(6)));
    }

    [Fact]
    public void ItsTestsAndPartsAreItsOwn()
    {
        var runner = Started(Line(0, "One.", 1, new ScriptOp.CameraTime(10), Start("a", 5), new ScriptOp.CameraTime(20)), Line(1, "Two.", null, new ScriptOp.CameraMoveTo { Mark = 9 }, End),
            ScriptNodes.Node(5, ScriptNodeKind.If, "", [6, 7], null, new ScriptOp.CheckFlag(Flag(5))), Line(6, "", null, Walk(Ana, 1)), Line(7, "", null, new ScriptOp.CameraMoveTo { Mark = 8 }, new ScriptOp.CameraTime(99), Walk(Ana, 2)));
        Assert.Equal(["a:2"], [.. _host.Cues.OfType<MoveCue>().Select(m => $"{m.Track}:{m.Mark}")]);
        runner.Continue();
        Assert.Equal([(8, 10, "a"), (9, 20, null)], _host.Cues.OfType<CameraCue>().Select(c => (c.Mark!.Value, c.Ticks, c.Track?.Name)));
    }

    [Fact]
    public void AFadeIsStagingAndHoldsNothingUp()
    {
        var runner = Started(Line(0, "One.", 1, Start("a", 5), new ScriptOp.ActorFade(Ana, 128)), Line(1, "Two.", null, End), Line(5, "", null, new ScriptOp.ActorFade(Bo, Ticks: 30)));
        Assert.Empty(runner.Problems);
        Assert.Equal([(Ana, 128, 0, null), (Bo, 0, 30, "a")], _host.Cues.OfType<FadeCue>().Select(f => (f.Actor, (int)f.Alpha, f.Ticks, f.Track?.Name)));
        runner.Continue();
        Assert.Equal("Two.", runner.Page!.Line.Text);
    }

    // ---- What can't be ------------------------------------------------------------------------------------------------------

    private static string Wrong(ScriptRunner runner) => string.Join("\n", runner.Problems);

    [Fact]
    public void WhatATrackCantDoStopsItAndTheScriptGoesOn()
    {
        foreach (var (node, says) in new (ScriptNode, string)[]
        {
            (Line(5, "Hey!", null), "says something"),
            (ScriptNodes.Node(5, ScriptNodeKind.Menu, "Well?", [1], null), "says something"),
            (Line(5, "", null, new ScriptOp.PartyAddGold(5)), "party.addGold"),
            (Line(5, "", null, new ScriptOp.FlagSet(Flag(5))), "flag.set"),
            (Line(5, "", null, new ScriptOp.BattleStart()), "battle.start"),
            (Line(5, "", null, new ScriptOp.BattleAddEnemy(Bo)), "battle.addEnemy"),
            (Line(5, "", null, new ScriptOp.ScriptRandomLine(Other)), "script.randomLine"),
        })
        {
            var runner = Started(Line(0, "One.", 1, Start("a", 5)), Line(1, "", 2, Await("a")), Line(2, "Two.", null, End), node);
            Assert.Contains(says, Wrong(runner));
            runner.Continue();
            Assert.Equal("Two.", runner.Page!.Line.Text);
        }
        Assert.False(_flags.IsSet(Flag(5)));
        Assert.Equal(0u, _world.Gold);
    }

    [Fact]
    public void TracksThatCantBeStartedAreSaid()
    {
        Has(Other, ScriptMode.Conversation, Line(0, "Hm.", null));
        Assert.Contains("only a cut-scene can run beside one", Wrong(Started(Line(0, "One.", null, new ScriptOp.TrackStart("a", Script: Other), End))));
        Assert.Contains("isn't loaded", Wrong(Started(Line(0, "One.", null, new ScriptOp.TrackStart("a", Script: RecordId.Parse("my:script/no")), End))));
        Assert.Contains("no node 9", Wrong(Started(Line(0, "One.", null, Start("a", 9), End))));
        var many = Started(Line(0, "One.", null, [.. Enumerable.Range(0, ScriptRunner.MaxTracks + 2).Select(i => Start($"t{i}", 5)), End]), Line(5, "", null, Walk(Ana, 1)));
        Assert.Equal((ScriptRunner.MaxTracks, 2), (many.Tracks.Count, many.Problems.Count));
    }

    [Fact]
    public void NothingWaitsForWhatCantCome()
    {
        // For a track that never ran, or a signal that no one's left to give.
        var runner = Started(Line(0, "", 1, Await("no")), Line(1, "One.", 2), Line(2, "", 3, AwaitSignal("no")), Line(3, "Two.", null, End));
        Assert.Equal("One.", runner.Page!.Line.Text);
        Assert.Empty(runner.Problems);
        runner.Continue();
        Assert.Equal("Two.", runner.Page!.Line.Text);
        Assert.Contains("the signal no, and nothing that's running can bring it about", Wrong(runner));

        // For one that waits for this in turn.
        runner = Started(Line(0, "", 1, Start("a", 5), Await("a")), Line(1, "One.", null, new ScriptOp.TrackSignal("on"), End), Line(5, "", 6, AwaitSignal("on")), Line(6, "", null, Walk(Ana, 1)));
        Assert.Equal("One.", runner.Page!.Line.Text);
        Assert.Contains("the track a", Wrong(runner));
        // The track does have what it waits for then.
        Assert.Equal(["a:1"], Walked());

        // For one that goes round and round and never gives it.
        runner = Started(Line(0, "", 1, Start("a", 5, loops: true), AwaitSignal("no")), Line(1, "One.", null, End), Line(5, "", null, Wait(10)));
        for (var i = 0; i <= ScriptRunner.MaxTrackWait; i++)
        {
            Assert.Equal(ScriptWait.Track, runner.Wait);
            runner.TickTracks();
            Track(runner, "a").Runner.Step(1);
        }
        Assert.Equal("One.", runner.Page!.Line.Text);
        Assert.Contains("hasn't come about in 2 minutes", Wrong(runner));
    }

    [Fact]
    public void NothingGoesRoundForEver()
    {
        // A track that loops and waits for nothing goes round once a tick.
        var runner = Started(Line(0, "One.", null, Start("a", 5, loops: true), End), Line(5, "", null, new ScriptOp.ActorFace(Ana, 1)));
        for (var i = 1; i <= 5; i++)
        {
            Assert.Equal(i, _host.Cues.OfType<FaceCue>().Count());
            runner.TickTracks();
        }
        // One whose nodes go round, one that starts another that starts it, and a script that starts one and waits for it by turns.
        runner = Started(Line(0, "One.", null, Start("a", 5), End), Line(5, "", 5));
        Assert.Contains("without showing anything", Wrong(runner));
        Assert.Empty(runner.Tracks);
        runner = Started(Line(0, "One.", null, Start("a", 5), End), Line(5, "", null, Start("b", 6)), Line(6, "", null, Start("a", 7)), Line(7, "", null, Start("b", 8)), Line(8, "", null, Start("a", 5)));
        Assert.Contains("without showing anything", Wrong(runner));
        runner = Started(Line(0, "", 0, Start("a", 5), Await("a")), Line(5, "", null));
        Assert.Contains("without showing anything", runner.Ending!.Fault);
    }

    // ---- The end ------------------------------------------------------------------------------------------------------------

    [Fact]
    public void ABattleOrTheEndLeavesNoTrackRunning()
    {
        var runner = Started(Line(0, "Fight!", null, Start("a", 5), new ScriptOp.BattleAddEnemy(Bo), new ScriptOp.BattleStart()), Line(5, "", 6, Walk(Ana, 1)), Line(6, "", null, Walk(Ana, 2)));
        var track = Track(runner, "a");
        runner.Continue();
        Assert.Equal(ScriptEndKind.Battle, runner.Ending!.Kind);
        Assert.Empty(runner.Tracks);
        Assert.True(track.IsDone);
        // What it set going isn't stopped, as what the script did isn't: the screen goes down over it.
        Assert.Empty(_host.Cues.OfType<TrackStopCue>());
        // One that's started as the script ends never begins.
        Walked();
        runner = Started(Line(0, "Bye.", 1), Line(1, "", null, Start("a", 5), End), Line(5, "", null, Walk(Ana, 1)));
        runner.Continue();
        Assert.Empty(Walked());
    }

    [Fact]
    public void ATrackMayStopItselfAndItsNodesEffectIsntRun()
    {
        var runner = Started(Line(0, "One.", null, Start("a", 5), End), Line(5, "", 6, new ScriptOp.TrackStop("a"), Walk(Ana, 1)), Line(6, "", null, Walk(Ana, 2)));
        Assert.Empty(runner.Tracks);
        Assert.Empty(Walked());
        Assert.Empty(runner.Problems);
    }

    [Fact]
    public void AConversationHasNone()
    {
        Has(Main, ScriptMode.Conversation, Line(0, "One.", 1, Start("a", 5), new ScriptOp.CameraGoRound(90) { Entity = Ana }), Line(1, "", 2, Await("a")), Line(2, "Two.", null, End), Line(5, "", null, Walk(Ana, 1)));
        var runner = new ScriptRunner(_scripts[Main], _flags, _world, _host, new Lcg(), _scripts.GetValueOrDefault);
        runner.Start();
        runner.Continue();
        Assert.Equal("Two.", runner.Page!.Line.Text);
        Assert.Empty(_host.Cues);
    }

    [Fact]
    public void AConversationThatACutSceneRunsIsReadOverItsTracks()
    {
        Has(Other, ScriptMode.Conversation, Line(0, "In.", null));
        var runner = Started(Line(0, "", 1, Start("a", 5), new ScriptOp.ScriptCall([Other])), Line(1, "After.", null, End), Line(5, "", null, Walk(Ana, 1)));
        Assert.Equal(("In.", 1), (runner.Page!.Line.Text, runner.Tracks.Count));
        runner.Continue();
        Assert.Equal(("After.", 1), (runner.Page!.Line.Text, runner.Tracks.Count));
    }

    // ---- For a tool with no stage --------------------------------------------------------------------------------------------

    [Fact]
    public void AToolFinishesWaitsByHand()
    {
        var runner = Started(Line(0, "One.", 1, Start("a", 5), Start("b", 6, loops: true)), Line(1, "", 2, Await("a")), Line(2, "", 3, Await("b")), Line(3, "Two.", null, End),
            Line(5, "", 7, Walk(Ana, 1)), Line(6, "", null, Wait(300)), Line(7, "", null, Walk(Ana, 2)));
        Assert.True(runner.PassBeside());
        Assert.Equal(["a:1", "a:2"], Walked());
        runner.Continue();
        for (var waits = 0; runner.Status == ScriptStatus.Waiting; waits++)
        {
            Assert.InRange(waits, 0, 1);
            runner.FinishWait();
        }
        Assert.Equal("Two.", runner.Page!.Line.Text);
        Assert.Empty(runner.Problems);
    }
}
