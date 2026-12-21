using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>What the script runner does for mods and their tools alone, which no base script has: tests that go to menus, and going on in a script that's been changed (docs/systems/scripts.md#how-it-walks).</summary>
public sealed class ScriptModTests
{
    private static readonly RecordId Maren = RecordId.Hex(RecordTypes.Entity, 0x0239), Goblin = RecordId.Hex(RecordTypes.Entity, 0x0280);
    private static readonly ScriptOp End = new ScriptOp.ScriptEnd(), Pay = new ScriptOp.PartyAddGold(50);

    private readonly ScriptRunnerTests.World _world = new();
    private readonly ScriptRunnerTests.Host _host = new();

    private static ScriptNode Line(int index, string text, int? link, params ScriptOp[] ops) => ScriptNodes.Line(index, text, link, Maren, ops);

    private static ScriptNode Parts(ScriptNodeKind kind, int index, string text, int[] links, params ScriptOp[] ops) => ScriptNodes.Node(index, kind, text, links, null, ops);

    private ScriptRunner Runner(params ScriptNode[] nodes) =>
        new(new ScriptRecord(RecordId.Hex(RecordTypes.Script, 0x0400), 1234, ScriptMode.Conversation, nodes), ScriptRunnerTests.Flags(), _world, _host, new Lcg(), _ => null);

    private ScriptRunner Started(params ScriptNode[] nodes)
    {
        var runner = Runner(nodes);
        runner.Start();
        return runner;
    }

    private static string Shows(ScriptRunner runner) => runner.Page is { } page ? $"{page.Line.Text}{string.Concat(page.Choices.Select(c => $" [{c.Text}]"))}" : $"{runner.Ending?.Kind} {runner.Ending?.Fault}";

    [Fact]
    public void ATestGoesToAMenuWithItsChoices()
    {
        var runner = Started(Parts(ScriptNodeKind.If, 0, "", [1, 2], new ScriptOp.CheckFlag(Flag(1))), Parts(ScriptNodeKind.Menu, 1, "Back again?", [3, 4], Pay), Line(2, "Well met.", null, End),
            Line(3, "Any news?", 5), Line(4, "Bye.", null, End), Line(5, "None.", null));
        Assert.Equal("Back again? [Any news?] [Bye.]", Shows(runner));
        Assert.Equal(50u, _world.Gold);
        // It's the menu that's gone back to.
        runner.Choose(0);
        runner.Continue();
        Assert.Equal("Back again? [Bye.]", Shows(runner));
        runner.Choose(0);
        Assert.Equal("Ended ", Shows(runner));
    }

    [Fact]
    public void ATestAndACaseGoToWhatGoesByANumber()
    {
        _world.Gold = 10;
        var runner = Started(Parts(ScriptNodeKind.If, 0, "", [1, 1], new ScriptOp.CheckFlag(Flag(1))), Parts(ScriptNodeKind.Case, 1, "How rich are you?", [2, 5], new ScriptOp.CheckGold()),
            Parts(ScriptNodeKind.Case, 2, "And with whom?", [3], new ScriptOp.CheckPartySize()) with { Selects = new ScriptRange(0, 99) }, Parts(ScriptNodeKind.Menu, 3, "Alone, then. Shall we?", [4]) with { Selects = new ScriptRange(1) },
            Line(4, "Yes.", null, End), Line(5, "Very.", null, End) with { Selects = new ScriptRange(100) });
        Assert.Equal("How rich are you?", Shows(runner));
        runner.Continue();
        Assert.Equal("And with whom?", Shows(runner));
        runner.Continue();
        Assert.Equal("Alone, then. Shall we? [Yes.]", Shows(runner));
    }

    [Fact]
    public void AnAnimationOnALineThatSaysNothingPlaysAsItsWalkedThrough()
    {
        var runner = Started(Line(0, "Here.", 1, Pay), Line(1, "", 2, new ScriptOp.ActorAnimate(Maren, RecordIds.Request(19))), Line(2, "Take it.", null, End));
        Assert.DoesNotContain(_host.Cues, c => c is AnimateCue);
        runner.Continue();
        Assert.Equal("Take it.", Shows(runner));
        Assert.Equal(new AnimateCue(Maren, 19), Assert.Single(_host.Cues, c => c is AnimateCue));
    }

    // ---- Going on in a script that's been changed --------------------------------------------------------------------------

    [Fact]
    public void WhatWasDoneAsALineWasReachedIsntDoneAgain()
    {
        var look = new ScriptOp.CameraLookAt { Entity = Maren };
        ScriptNode[] nodes = [Parts(ScriptNodeKind.Menu, 0, "Here. Anything else?", [1, 2], Pay, look), Line(1, "Who are you?", 3, look), Line(2, "Bye.", null, End), Line(3, "No one.", null, look)];
        var was = Started(nodes);
        was.Choose(0);
        was.Continue();
        Assert.Equal(("Here. Anything else? [Bye.]", 100u), (Shows(was), _world.Gold));
        var cues = _host.Cues.Count;

        // Node 2 is at 4 now, and the menu says something else.
        nodes[0] = nodes[0] with { Text = "Is that all?", Links = [1, 4] };
        var now = Runner(nodes[0], nodes[1], Line(2, "New.", null, End), nodes[3], nodes[2] with { Index = 4 });
        Assert.True(now.GoOnFrom(was, n => n == 2 ? 4 : n));
        Assert.Equal(("Is that all? [Bye.]", 100u, cues), (Shows(now), _world.Gold, _host.Cues.Count));
        now.Choose(0);
        Assert.Equal("Ended ", Shows(now));

        Assert.False(Runner(nodes[0]).GoOnFrom(was, _ => null));
    }

    [Fact]
    public void WhatWasGatheredAndWaitedForIsKept()
    {
        ScriptNode[] nodes = [Line(0, "Goblins!", 1, new ScriptOp.BattleAddEnemy(Goblin)), Line(1, "Wait.", 2, new ScriptOp.ScriptWait(30)), Line(2, "Now!", null, new ScriptOp.BattleStart())];
        var was = Started(nodes);
        was.Continue();
        was.Continue();
        was.Step(10);
        var now = Runner(nodes);
        Assert.True(now.GoOnFrom(was, n => n));
        Assert.Equal((ScriptWait.Timer, 1), (now.Wait, now.WaitingNode));
        now.Step(20);
        Assert.Equal("Now!", Shows(now));
        now.Continue();
        Assert.Equal(Goblin, Assert.Single(now.Ending!.Battle!.Enemies).Entity);
    }
}
