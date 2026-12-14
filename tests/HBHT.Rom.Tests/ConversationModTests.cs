using HBHT.Core;
using HBHT.Core.Events;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// Mods' edits to a real conversation and a real trigger of NA 1.0's base plugin, merged by the loader and played: Abrecan's greeting
/// (<c>0x0384</c>), whose first node is a menu of three replies, and the last scene's trigger (<c>aidyn:trigger/3</c>), whose cinematic takes
/// over. Core.Tests' ConversationModTests plays the same edits on a hand-made base.
/// </summary>
public sealed class ConversationModTests(Na10Import fixture) : IDisposable
{
    private static readonly RecordId Abrecan = Script(0x0384);
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static string AddsReply(string mod) => $$"""
        { "patch": "aidyn:script/0x0384", "nodes": [
          { "index": "{{mod}}:reply", "kind": "Line", "text": "{{mod}} asks.", "links": ["{{mod}}:answer"] },
          { "index": "{{mod}}:answer", "kind": "Line", "text": "{{mod}} is answered.", "effect": { "op": "script.end" } },
          { "index": 0, "links": { "$append": ["{{mod}}:reply"] } }
        ] }
        """;

    private PluginSet Load(params string[] mods) =>
        PluginSet.Load([fixture.Data.Dir, .. mods.Select(m => _temp.Add(m, ["aidyn"], ("mod.json", AddsReply(m))))]);

    /// <summary>Starts Abrecan's greeting in a new game and moves on to its menu's choices.</summary>
    private static ScriptRunner ToTheMenu(PluginSet set)
    {
        var runner = GameState.NewGame(set).RunScript(set.Get<ScriptRecord>(Abrecan), new CueLog());
        runner.Start();
        while (runner.Page is { Choices.Count: 0 })
            runner.Continue();
        return runner;
    }

    [Fact]
    public void AModsReplyToARealMenuIsOfferedAndPlays()
    {
        var set = Load("work");
        Assert.True(set.ValidateHeld(unread: false).IsClean, set.ValidateHeld(unread: false).Describe());
        var runner = ToTheMenu(set);

        var choices = runner.Page!.Choices.Select(c => c.Text).ToList();
        Assert.Equal(["I'm on my way.", "I was looking for Gechina.", "Is he angry?", "work asks."], choices.Select(TestRoms.Plain));
        runner.Choose(3);
        Assert.Equal("work is answered.", runner.Page!.Line.Text);
        runner.Continue();
        Assert.Equal(ScriptStatus.Ended, runner.Status);
    }

    [Fact]
    public void TwoModsRepliesToARealMenuAreBothThereInLoadOrder()
    {
        foreach (var mods in new[] { new[] { "amod", "bmod" }, ["bmod", "amod"] })
        {
            // PluginSet.Load takes the folders in the load order given.
            var runner = ToTheMenu(Load(mods));
            Assert.Equal(mods.Select(m => $"{m} asks."), runner.Page!.Choices.Skip(3).Select(c => c.Text));
            runner.Choose(4);
            Assert.Equal($"{mods[1]} is answered.", runner.Page!.Line.Text);
        }
    }

    [Fact]
    public void AModsTriggerRunsBeforeTheLastScenesCinematicAndAnotherSwitchesItOff()
    {
        var subject = Script(0x04FE);
        var mine = _temp.Add("first", ["aidyn"], ("t.json", """
            { "id": "first:trigger/mine", "on": "script.ended", "subject": "aidyn:script/0x04FE", "priority": 1, "do": [{ "op": "flag.set", "flag": "aidyn:flag/3442" }] }
            """));
        var set = PluginSet.Load([fixture.Data.Dir, mine]);
        var game = GameState.NewGame(set);
        Assert.False(game.Flags.IsSet(Flag(3442)));

        var takeOver = new Triggers(set).Fire(game, GameEvents.ScriptEnded, subject, _ => { });

        Assert.True(game.Flags.IsSet(Flag(3442)));
        Assert.IsType<ScriptOp.CinematicPlay>(takeOver);

        var off = _temp.Add("quiet", ["aidyn"], ("t.json", """{ "patch": "aidyn:trigger/3", "disabled": true }"""));
        var quiet = PluginSet.Load([fixture.Data.Dir, off]);
        Assert.Null(new Triggers(quiet).Fire(GameState.NewGame(quiet), GameEvents.ScriptEnded, subject, _ => { }));
    }
}
