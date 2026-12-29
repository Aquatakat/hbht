using HBHT.Core.Combat;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>Scripts that run others (docs/systems/scripts.md#calling-a-script) and name those in the party by their places (docs/systems/scripts.md#places-in-the-party).</summary>
public sealed class ScriptCallTests
{
    private static readonly RecordId Alaron = RecordId.Hex(RecordTypes.Entity, 0x023F), Ana = Named("ana"), Bo = Named("bo"), Cy = Named("cy"), Maren = Named("maren");
    private static readonly RecordId Main = ScriptId("main"), Other = ScriptId("other"), Third = ScriptId("third");
    private static readonly ScriptOp End = new ScriptOp.ScriptEnd();

    private readonly ScriptRunnerTests.World _world = new();
    private readonly ScriptRunnerTests.Host _host = new();
    private readonly Core.Flags.FlagNetwork _flags = ScriptRunnerTests.Flags();
    private readonly Dictionary<RecordId, ScriptRecord> _scripts = [];

    public ScriptCallTests()
    {
        foreach (var (who, name) in new[] { (Alaron, "Alaron"), (Ana, "Ana"), (Bo, "Bo"), (Cy, "Cy"), (Maren, "Maren") })
            _world.Names[who] = name;
    }

    private static RecordId Named(string key) => RecordId.Parse($"my:entity/{key}");
    private static RecordId ScriptId(string key) => RecordId.Parse($"my:script/{key}");

    private static ScriptNode Line(int index, string text, int? link, params ScriptOp[] ops) => ScriptNodes.Line(index, text, link, null, ops);
    private static ScriptNode Says(int index, RecordId speaker, string text, int? link, params ScriptOp[] ops) => ScriptNodes.Line(index, text, link, speaker, ops);
    private static ScriptNode Parts(ScriptNodeKind kind, int index, string text, int[] links, params ScriptOp[] ops) => ScriptNodes.Node(index, kind, text, links, null, ops);

    private ScriptRecord Has(RecordId id, ScriptMode mode, params ScriptNode[] nodes) => _scripts[id] = new ScriptRecord(id, 0, mode, nodes);

    private void Party(params RecordId[] members)
    {
        foreach (var member in members)
            _world.Members.Add(member);
        _world.PartySize = members.Length;
    }

    private ScriptRunner Started(ScriptStart? start = null)
    {
        var runner = new ScriptRunner(_scripts[Main], _flags, _world, _host, new Lcg(), _scripts.GetValueOrDefault, start);
        runner.Start();
        return runner;
    }

    private static string Shows(ScriptRunner runner) => runner.Page is { } page ? $"{page.Line.Text}{string.Concat(page.Choices.Select(c => $" [{c.Text}]"))}" : $"{runner.Ending?.Kind} {runner.Ending?.Fault}".Trim();

    /// <summary>What shows from here to the end, page by page, with the first choice taken of any.</summary>
    private static List<string> Rest(ScriptRunner runner)
    {
        var pages = new List<string>();
        for (var i = 0; runner.Ending is null && i < 100; i++)
        {
            pages.Add(Shows(runner));
            if (runner.Status == ScriptStatus.Waiting)
                runner.Resume();
            else if (runner.Page is { Choices.Count: > 0 })
                runner.Choose(0);
            else
                runner.Continue();
        }
        pages.Add(Shows(runner));
        return pages;
    }

    // ---- Calling ------------------------------------------------------------------------------------------------------------

    [Fact]
    public void AScriptIsRunAsItsLineIsLeftAndTheTalkGoesOnFromThere()
    {
        Has(Main, ScriptMode.Conversation, Line(0, "Before.", 1, new ScriptOp.ScriptCall([Other])), Line(1, "After.", null, End));
        Has(Other, ScriptMode.Conversation, Line(0, "One.", 1), Line(1, "Two.", null, End));
        var runner = Started();
        Assert.Equal((Main, null), (runner.Playing.Id, runner.Page!.Line.Called));
        runner.Continue();
        Assert.Equal((Other, Other, 0), (runner.Playing.Id, runner.Page!.Line.Called!.Value, runner.Frames[0].Calling!.Value));
        Assert.Equal(["One.", "Two.", "After.", "Ended"], Rest(runner));
    }

    [Fact]
    public void ALineWithNowhereToGoComesBackAndNeverToTheCallersChoices()
    {
        // The caller's menu is its own: what's run goes back to its caller's node, not to those choices.
        Has(Main, ScriptMode.Conversation, Parts(ScriptNodeKind.Menu, 0, "Well?", [1, 2]), Line(1, "Tell me.", 3, new ScriptOp.ScriptCall([Other])), Line(2, "Bye.", null, End), Line(3, "That's all.", null));
        Has(Other, ScriptMode.Conversation, Line(0, "It's a tale.", null));
        Assert.Equal(["Well? [Tell me.] [Bye.]", "It's a tale.", "That's all.", "Well? [Bye.]", "Ended"], Rest(Started()));
    }

    [Fact]
    public void ACalledScriptsOwnChoicesAreGoneBackToAndAreFreshEachTime()
    {
        Has(Main, ScriptMode.Conversation, Line(0, "", 1, new ScriptOp.ScriptCall([Other])), Line(1, "Again.", 2, new ScriptOp.ScriptCall([Other])), Line(2, "Done.", null, End));
        Has(Other, ScriptMode.Conversation, Parts(ScriptNodeKind.Menu, 0, "Ask.", [1, 2]), Line(1, "Who?", 3), Line(2, "Enough.", null, End), Line(3, "No one.", null));
        Assert.Equal(["Ask. [Who?] [Enough.]", "No one.", "Ask. [Enough.]", "Again.", "Ask. [Who?] [Enough.]", "No one.", "Ask. [Enough.]", "Done.", "Ended"], Rest(Started()));
    }

    [Fact]
    public void MarksCountFromTheCallersAndWhatTheCallAdds()
    {
        Has(Main, ScriptMode.Cutscene, Line(0, "", 1, new ScriptOp.ScriptCall([Other], Marks: 5)), Line(1, "", 2, new ScriptOp.FlagSet(Flag(5))), Line(2, "End.", null, End));
        Has(Other, ScriptMode.Cutscene, Line(0, "There.", null, new ScriptOp.ActorFace(Alaron, 2)));
        Started(new ScriptStart(Marks: 100));
        Assert.Equal(107, Assert.Single(_host.Cues.OfType<FaceCue>()).Mark);
    }

    [Fact]
    public void ItsDoneFlagIsSetAsItComesBackAndItsFlagsSayWhatCameOfIt()
    {
        Has(Main, ScriptMode.Conversation, Line(0, "", 1, new ScriptOp.ScriptCall([Other])), Parts(ScriptNodeKind.If, 1, "", [2, 3], new ScriptOp.CheckFlag(Flag(5))), Line(2, "So yes.", null, End), Line(3, "So no.", null, End));
        _scripts[Other] = Has(Other, ScriptMode.Conversation, Line(0, "Yes.", null, new ScriptOp.FlagSet(Flag(5)))) with { Done = Flag(6) };
        var runner = Started();
        Assert.False(_flags.IsSet(Flag(6)));
        runner.Continue();
        Assert.Equal("So yes.", Shows(runner));
        Assert.True(_flags.IsSet(Flag(6)));
    }

    [Fact]
    public void AShopInsideEndsItAllWithEveryDoneFlagSet()
    {
        _scripts[Main] = Has(Main, ScriptMode.Conversation, Line(0, "", 1, new ScriptOp.ScriptCall([Other])), Line(1, "Never.", null, End)) with { Done = Flag(4) };
        _scripts[Other] = Has(Other, ScriptMode.Conversation, Says(0, Maren, "Buy?", null, new ScriptOp.ShopOpen(Maren))) with { Done = Flag(6) };
        var runner = Started();
        runner.Continue();
        Assert.Equal((ScriptEndKind.Shop, Maren), (runner.Ending!.Kind, runner.Ending.Speaker));
        Assert.True(_flags.IsSet(Flag(4)) && _flags.IsSet(Flag(6)));
    }

    [Fact]
    public void ABattleInsideIsByItsOwnRulesWithTheEnemiesOfThemAll()
    {
        _scripts[Main] = Has(Main, ScriptMode.Cutscene, Line(0, "", null, new ScriptOp.BattleAddEnemy(Ana), new ScriptOp.ScriptCall([Other]))) with { Won = Flag(4) };
        _scripts[Other] = Has(Other, ScriptMode.Conversation, Line(0, "Fight!", null, new ScriptOp.BattleAddEnemy(Bo), new ScriptOp.BattleStart())) with { Won = Flag(6) };
        var runner = Started();
        runner.Continue();
        Assert.Equal(ScriptEndKind.Battle, runner.Ending!.Kind);
        Assert.Equal([Ana, Bo], runner.Ending.Battle!.Enemies.Select(e => e.Entity));
        Assert.Equal(Flag(6), runner.Ending.Battle.EncounterFlag);
    }

    [Fact]
    public void OneThatRunsItselfIsAtFaultAndDoesntHang()
    {
        Has(Main, ScriptMode.Conversation, Line(0, "", null, new ScriptOp.ScriptCall([Main])));
        Assert.Contains($"{ScriptRunner.MaxFrames} scripts in one another", Started().Ending!.Fault);
        // Nor does one that goes round for ever without going deeper.
        Has(Main, ScriptMode.Conversation, Line(0, "", 1, new ScriptOp.ScriptCall([Other])), Line(1, "", 0));
        Has(Other, ScriptMode.Conversation, Line(0, "", null));
        Assert.Contains("without showing anything", Started().Ending!.Fault);
    }

    [Fact]
    public void WhatCantBeRunIsAtFault()
    {
        string? Fault(ScriptMode main, ScriptMode other, ScriptNodeKind kind = ScriptNodeKind.Line)
        {
            Has(Main, main, Parts(kind, 0, "Go.", [1], new ScriptOp.ScriptCall([Other])), Line(1, "Went.", null, End));
            Has(Other, other, Line(0, "In.", null));
            var runner = Started();
            if (runner.Ending is null && runner.Page!.Line.Text == "Go.")
                runner.Continue();
            return runner.Ending?.Fault;
        }

        Assert.Null(Fault(ScriptMode.Conversation, ScriptMode.Conversation));
        Assert.Null(Fault(ScriptMode.Cutscene, ScriptMode.Conversation));
        Assert.Contains("a Cutscene, which a Conversation can't", Fault(ScriptMode.Conversation, ScriptMode.Cutscene));
        Assert.Contains("only a line can", Fault(ScriptMode.Conversation, ScriptMode.Conversation, ScriptNodeKind.Menu));
        Has(Main, ScriptMode.Conversation, Line(0, "", null, new ScriptOp.ScriptCall([Other])));
        _scripts.Remove(Other);
        Assert.Contains("isn't loaded", Started().Ending!.Fault);
    }

    [Fact]
    public void ByItselfOneThatOthersRunEndsWhereItWouldGoBack()
    {
        Has(Main, ScriptMode.Conversation, Says(0, Who.Subject, "I'm {subject}.", null));
        var runner = Started(new ScriptStart(About: Maren, IsCalled: true));
        Assert.Equal(["I'm Maren.", "Ended"], Rest(runner));
        Assert.Contains("no menu to go back to", Rest(Started())[^1]);
    }

    // ---- Places -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void PlacesAreWhoeverHasThemWithTheirNamesAndTheirCameras()
    {
        Party(Alaron, Ana, Bo);
        Has(Main, ScriptMode.Cutscene, Says(0, Who.Companion1, "I'm {companion1}, and that's {companion2} with {player}.", 1, new ScriptOp.ActorSpawn(Who.Companion1, 3), new ScriptOp.CameraLookAt { Entity = Who.Companion2 }), Says(1, Who.Leader, "Yes.", null, End));
        var runner = Started();
        Assert.Equal((Ana, "I'm Ana, and that's Bo with Alaron."), (runner.Page!.Line.Speaker!.Value, runner.Page.Line.Text));
        Assert.Equal(Ana, Assert.Single(_host.Cues.OfType<SpawnCue>()).Actor);
        Assert.Equal(Bo, Assert.Single(_host.Cues.OfType<CameraCue>()).Actor);
        runner.Continue();
        Assert.Equal(Alaron, runner.Page!.Line.Speaker);
    }

    [Fact]
    public void WhoeverLeavesKeepsTheirPlaceAndNoOneMovesUpNorHasWhoeverJoinsOne()
    {
        Party(Alaron, Ana, Bo);
        ScriptOp Is(RecordId who) => new ScriptOp.CheckMember(who);
        Has(Main, ScriptMode.Conversation, Line(0, "", 1, new ScriptOp.PartyRemoveMember(Who.Companion1)), Says(1, Who.Companion1, "{companion1} goes, {companion2} stays.", 2, new ScriptOp.PartyAddMember(Maren)),
            Parts(ScriptNodeKind.If, 2, "", [5, 3], Is(Who.Companion1)), Parts(ScriptNodeKind.If, 3, "", [4, 5], Is(Who.Companion2)), Parts(ScriptNodeKind.If, 4, "", [5, 6], Is(Who.Companion3)),
            Line(5, "Wrong.", null, End), Says(6, Who.Companion3, "I'm no one yet.", 7), Line(7, "Right.", null, End));
        var runner = Started();
        Assert.Equal(Ana, runner.Page!.Line.Speaker);
        Assert.Equal(["Ana goes, Bo stays.", "Right.", "Ended"], Rest(runner));
        Assert.Equal(new HashSet<RecordId> { Alaron, Bo, Maren }, _world.Members);
    }

    [Fact]
    public void WhatsAboutAnEmptyPlaceIsPassedOver()
    {
        Party(Alaron, Ana);
        Has(Main, ScriptMode.Cutscene,
            // Its walk would wait for its actor, and the scene would never go on.
            Line(0, "", 1, new ScriptOp.ActorSpawn(Who.Companion2, 1), new ScriptOp.ActorWalkTo(Who.Companion2, 2)),
            Says(1, Who.Companion2, "Not said.", 2, new ScriptOp.FlagSet(Flag(5))),
            Line(2, "Nor of {companion3}.", 3, new ScriptOp.ScriptCall([Other], Who.Companion3)),
            Line(3, "", 4),
            Parts(ScriptNodeKind.Menu, 4, "Who goes?", [5, 6, 7]), Says(5, Who.Companion1, "Me.", null, End), Says(6, Who.Companion2, "Me too.", null, End), Line(7, "{companion3}?", null, End));
        Has(Other, ScriptMode.Conversation, Line(0, "In.", null));
        Assert.Equal(["Who goes? [Me.]", "Ended"], Rest(Started()));
        Assert.DoesNotContain(_host.Cues, c => c is SpawnCue or MoveCue);
        // The line isn't said, and what it does is still done.
        Assert.True(_flags.IsSet(Flag(5)));
    }

    [Fact]
    public void ACasePassesOverALineThatNoOneSays()
    {
        Party(Alaron, Ana);
        var alone = new ScriptRange(2, 2);
        Has(Main, ScriptMode.Conversation, Parts(ScriptNodeKind.Case, 0, "How many?", [1, 2], new ScriptOp.CheckPartySize()), Says(1, Who.Companion2, "Three.", null, End) with { Selects = alone },
            Says(2, Who.Companion1, "Two.", null, End) with { Selects = alone });
        Assert.Equal(["How many?", "Two.", "Ended"], Rest(Started()));
    }

    [Fact]
    public void WhomItsAboutIsHandedOnUnlessTheCallSays()
    {
        Party(Alaron, Ana);
        Has(Main, ScriptMode.Conversation, Line(0, "", null, new ScriptOp.ScriptCall([Other], Who.Companion1)), Line(1, "", null));
        Has(Other, ScriptMode.Conversation, Line(0, "", 1, new ScriptOp.ScriptCall([Third])), Line(1, "", null, new ScriptOp.ScriptCall([Third], Maren)));
        Has(Third, ScriptMode.Conversation, Line(0, "It's {subject}.", null));
        var runner = Started();
        Assert.Equal("It's Ana.", Shows(runner));
        runner.Continue();
        Assert.Equal("It's Maren.", Shows(runner));
    }

    // ---- Several in a list --------------------------------------------------------------------------------------------------

    private static ScriptOp.ScriptCall Both(ScriptOp? stopWhen = null) => new([Other, Third], StopWhen: stopWhen);

    [Fact]
    public void EachScriptInTheListPlaysWholeAndThenTheTalkCarriesOn()
    {
        Has(Main, ScriptMode.Conversation, Line(0, "Before.", 1, Both()), Line(1, "After.", null, End));
        _scripts[Other] = Has(Other, ScriptMode.Conversation, Parts(ScriptNodeKind.Menu, 0, "First?", [1]), Line(1, "Yes.", 2), Line(2, "", null, End)) with { Done = Flag(4) };
        // The next has no menu of its own, and doesn't go back to the first's.
        Has(Third, ScriptMode.Conversation, Line(0, "Second.", null));
        var runner = Started();
        runner.Continue();
        Assert.False(_flags.IsSet(Flag(4)));
        Assert.Equal((Other, 1), (runner.Playing.Id, runner.Frames[0].Ran));
        runner.Choose(0);
        Assert.Equal(("Second.", true, 2), (Shows(runner), _flags.IsSet(Flag(4)), runner.Frames[0].Ran));
        Assert.Equal(["Second.", "After.", "Ended"], Rest(runner));
    }

    [Fact]
    public void AnEmptyListCarriesOnAndTheSameScriptCanBeInItTwice()
    {
        Has(Main, ScriptMode.Conversation, Line(0, "", 1, new ScriptOp.ScriptCall([])), Line(1, "Once.", 2, new ScriptOp.ScriptCall([Other, Other])), Line(2, "Done.", null, End));
        Has(Other, ScriptMode.Conversation, Line(0, "Hm.", null));
        Assert.Equal(["Once.", "Hm.", "Hm.", "Done.", "Ended"], Rest(Started()));
    }

    [Fact]
    public void WhatStopsItIsCheckedBeforeEachScript()
    {
        Has(Main, ScriptMode.Conversation, Line(0, "", 1, Both(new ScriptOp.CheckFlag(Flag(5)))), Line(1, "After.", null, End));
        Has(Other, ScriptMode.Conversation, Line(0, "First.", null, new ScriptOp.FlagSet(Flag(5))));
        Has(Third, ScriptMode.Conversation, Line(0, "Second.", null));
        Assert.Equal(["First.", "After.", "Ended"], Rest(Started()));
        // It holds from the start this time.
        Assert.Equal(["After.", "Ended"], Rest(Started()));
        _flags.TrySet(Flag(5), false);
        Has(Other, ScriptMode.Conversation, Line(0, "First.", null));
        Assert.Equal(["First.", "Second.", "After.", "Ended"], Rest(Started()));
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(3, false)]
    [InlineData(1, false)]
    public void ANumberStopsItInItsRange(int size, bool plays)
    {
        _world.PartySize = size;
        Has(Main, ScriptMode.Conversation, Line(0, "", 1, new ScriptOp.ScriptCall([Other], StopWhen: new ScriptOp.CheckPartySize { Between = new ScriptRange(0, 3) })), Line(1, "After.", null, End));
        Has(Other, ScriptMode.Conversation, Line(0, "Asked.", null));
        Assert.Equal(plays ? ["Asked.", "After.", "Ended"] : ["After.", "Ended"], Rest(Started()));
    }

    [Fact]
    public void TheListIsAboutOneAndItsMarksCountFromTheSamePlace()
    {
        Party(Alaron, Ana);
        Has(Main, ScriptMode.Cutscene, Line(0, "", 1, new ScriptOp.ScriptCall([Other, Third], Who.Companion1, 5)), Line(1, "", null, End));
        foreach (var id in new[] { Other, Third })
            Has(id, ScriptMode.Cutscene, Line(0, "It's {subject}.", null, new ScriptOp.ActorSpawn(Who.Subject, 1)) with { Setup = [new ScriptOp.CameraCutTo { Mark = 2 }] });
        var runner = Started(new ScriptStart(100));
        Assert.Equal(("It's Ana.", 105), (Shows(runner), runner.Frames[^1].Marks));
        runner.Continue();
        Assert.Equal(("It's Ana.", 105), (Shows(runner), runner.Frames[^1].Marks));
        // No one has the third place, so none of them plays.
        Has(Main, ScriptMode.Cutscene, Line(0, "", 1, new ScriptOp.ScriptCall([Other, Third], Who.Companion3)), Line(1, "Alone.", null, End));
        Assert.Equal(["Alone.", "Ended"], Rest(Started()));
    }

    [Fact]
    public void AFaultOrABattleInOneEndsThemAll()
    {
        Has(Main, ScriptMode.Conversation, Line(0, "", 1, Both()), Line(1, "After.", null, End));
        Has(Other, ScriptMode.Conversation, Parts(ScriptNodeKind.Menu, 0, "", []));
        Has(Third, ScriptMode.Conversation, Line(0, "Second.", null));
        var runner = Started();
        Assert.Contains("In my:script/other", runner.Ending!.Fault, StringComparison.Ordinal);
        Has(Other, ScriptMode.Conversation, Line(0, "", null, new ScriptOp.BattleStart()));
        Assert.Equal((ScriptEndKind.Battle, null), (Started().Ending!.Kind, Started().Ending!.Fault));
        // One that isn't loaded is only come to once those before it have played.
        _scripts.Remove(Third);
        Has(Other, ScriptMode.Conversation, Line(0, "First.", null));
        runner = Started();
        Assert.Equal("First.", Shows(runner));
        runner.Continue();
        Assert.Contains("my:script/third, which isn't loaded", runner.Ending!.Fault, StringComparison.Ordinal);
    }

    /// <summary>With no link to take a test does as a line with none: back to the last choices, else its script is done, and only in one that plays by itself is that a fault.</summary>
    [Fact]
    public void ATestWithNoLinkToTakeDoesAsALineWithNone()
    {
        var asks = new ScriptOp.CheckFlag(Flag(5));
        Has(Other, ScriptMode.Conversation, Parts(ScriptNodeKind.If, 0, "", [1], asks), Line(1, "It's so.", null));
        Has(Main, ScriptMode.Conversation, Line(0, "", 1, new ScriptOp.ScriptCall([Other])), Line(1, "After.", null, End));
        Assert.Equal(["After.", "Ended"], Rest(Started()));
        Has(Main, ScriptMode.Conversation, Parts(ScriptNodeKind.Menu, 0, "Well?", [1, 2]), Line(1, "Ask.", 3), Line(2, "Bye.", null, End), Parts(ScriptNodeKind.If, 3, "", [2], asks));
        Assert.Equal(["Well? [Ask.] [Bye.]", "Well? [Bye.]", "Ended"], Rest(Started()));
        Has(Main, ScriptMode.Conversation, Parts(ScriptNodeKind.If, 0, "", [1], asks), Line(1, "It's so.", null, End));
        Assert.Contains("no link to take", Started().Ending!.Fault, StringComparison.Ordinal);
    }

    // ---- Going on after a change ---------------------------------------------------------------------------------------------

    [Fact]
    public void AScriptThatsChangedGoesOnInsideWhatItRuns()
    {
        Party(Alaron, Ana);
        Has(Other, ScriptMode.Conversation, Line(0, "One.", 1), Says(1, Who.Subject, "{subject}: two.", null));
        Has(Main, ScriptMode.Conversation, Line(0, "", 1, new ScriptOp.ScriptCall([Other], Who.Companion1)), Line(1, "Old.", null, End));
        var was = Started();
        _world.Members.Remove(Ana);
        Has(Main, ScriptMode.Conversation, Line(0, "New first.", 1), Line(1, "", 2, new ScriptOp.ScriptCall([Other], Who.Companion1)), Line(2, "New.", null, End));
        var runner = new ScriptRunner(_scripts[Main], _flags, _world, _host, new Lcg(), _scripts.GetValueOrDefault);
        Assert.True(runner.GoOnFrom(was, n => n + 1));
        Assert.Equal(["One.", "Ana: two.", "New.", "Ended"], Rest(runner));
    }

    [Fact]
    public void AChangedListGoesOnFromTheScriptThatWasPlaying()
    {
        var last = ScriptId("last");
        Has(Other, ScriptMode.Conversation, Line(0, "One.", null));
        Has(Third, ScriptMode.Conversation, Line(0, "Two.", null));
        Has(last, ScriptMode.Conversation, Line(0, "Three.", null));
        ScriptRunner Changed(params RecordId[] now)
        {
            Has(Main, ScriptMode.Conversation, Line(0, "", 1, Both()), Line(1, "After.", null, End));
            var was = Started();
            was.Continue();
            Assert.Equal("Two.", Shows(was));
            Has(Main, ScriptMode.Conversation, Line(0, "", 1, new ScriptOp.ScriptCall(now)), Line(1, "After.", null, End));
            var runner = new ScriptRunner(_scripts[Main], _flags, _world, _host, new Lcg(), _scripts.GetValueOrDefault);
            Assert.True(runner.GoOnFrom(was, n => n));
            return runner;
        }
        // One put before it, one after it, and it taken out itself.
        Assert.Equal(["Two.", "After.", "Ended"], Rest(Changed(last, Other, Third)));
        Assert.Equal(["Two.", "Three.", "After.", "Ended"], Rest(Changed(Other, Third, last)));
        Assert.Equal(["Two.", "Three.", "After.", "Ended"], Rest(Changed(Other, last)));
    }
}
