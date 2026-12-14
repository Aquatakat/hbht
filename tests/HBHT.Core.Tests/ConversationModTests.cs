using HBHT.Core.Events;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>
/// Mods' edits to a conversation they don't own, merged by the loader (docs/systems/plugins.md#adding-to-a-conversation) and played
/// through the script runner; and mods' triggers ordered among a base trigger's. Plugins.Tests' ListEditTests has what the merge and
/// validation say of the same edits.
/// </summary>
public sealed class ConversationModTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    // A menu (0) of two replies: the town (1, then 3, 4) and goodbye (2).
    private const string Base = """
        [
          { "id": "aidyn:script/0x0400", "number": 1, "mode": "Conversation", "nodes": [
            { "index": 0, "kind": "Menu", "text": "What'll it be?", "links": [1, 2] },
            { "index": 1, "kind": "Line", "text": "Tell me of the town.", "links": [3] },
            { "index": 2, "kind": "Line", "text": "Farewell.", "effect": { "op": "script.end" } },
            { "index": 3, "kind": "Line", "text": "It's quiet.", "links": [4] },
            { "index": 4, "kind": "Line", "text": "Too quiet.", "effect": { "op": "script.end" } }
          ] },
          { "id": "aidyn:trigger/0", "on": "script.ended", "do": [{ "op": "cinematic.play", "cinematic": "aidyn:cinematic/0" }] },
          { "id": "aidyn:trigger/1", "on": "script.ended", "do": [{ "op": "flag.set", "flag": "aidyn:flag/1" }] }
        ]
        """;

    private static string AddsReply(string mod, string text) => $$"""
        { "patch": "aidyn:script/0x0400", "nodes": [
          { "index": "{{mod}}:reply", "kind": "Line", "text": "{{text}}", "links": ["{{mod}}:answer"] },
          { "index": "{{mod}}:answer", "kind": "Line", "text": "{{mod}} answers.", "effect": { "op": "script.end" } },
          { "index": 0, "links": { "$append": ["{{mod}}:reply"] } }
        ] }
        """;

    private PluginSet Load(params (string Id, string Json)[] mods) =>
        PluginSet.Load([_temp.Add("aidyn", null, ("base.json", Base)), .. mods.Select(m => _temp.Add(m.Id, ["aidyn"], ("mod.json", m.Json)))]);

    private static ScriptRunner Play(PluginSet set)
    {
        var script = set.Get<ScriptRecord>(Ids.Script(0x0400));
        var runner = new ScriptRunner(script, ScriptRunnerTests.Flags(), new ScriptRunnerTests.World(), new ScriptRunnerTests.Host(), new Lcg(), _ => null);
        runner.Start();
        return runner;
    }

    private static List<string> Choices(ScriptRunner runner) => [.. runner.Page!.Choices.Select(c => c.Text)];

    /// <summary>Reads the lines up to the end, continuing past each.</summary>
    private static List<string> ReadToEnd(ScriptRunner runner)
    {
        var lines = new List<string>();
        while (runner.Status == ScriptStatus.Showing)
        {
            lines.Add(runner.Page!.Line.Text);
            runner.Continue();
        }
        Assert.Equal(ScriptStatus.Ended, runner.Status);
        return lines;
    }

    [Fact]
    public void AModsReplyIsOfferedAndPlays()
    {
        var runner = Play(Load(("work", AddsReply("work", "Any work?"))));

        Assert.Equal(["Tell me of the town.", "Farewell.", "Any work?"], Choices(runner));
        runner.Choose(2);
        Assert.Equal(["work answers."], ReadToEnd(runner));
    }

    [Fact]
    public void TwoModsRepliesAreBothOfferedInLoadOrder()
    {
        var runner = Play(Load(("amod", AddsReply("amod", "A's reply.")), ("bmod", AddsReply("bmod", "B's reply."))));
        Assert.Equal(["Tell me of the town.", "Farewell.", "A's reply.", "B's reply."], Choices(runner));
        runner.Choose(3);
        Assert.Equal(["bmod answers."], ReadToEnd(runner));
    }

    [Fact]
    public void AModsLineBetweenTwoBaseLinesPlaysBetweenThem()
    {
        var runner = Play(Load(("gossip", """
            { "patch": "aidyn:script/0x0400", "nodes": [
              { "index": "gossip:aside", "kind": "Line", "text": "Mind, the mill's haunted.", "links": [4] },
              { "index": 3, "links": ["gossip:aside"] }
            ] }
            """)));
        runner.Choose(0);
        Assert.Equal(["It's quiet.", "Mind, the mill's haunted.", "Too quiet."], ReadToEnd(runner));
    }

    [Fact]
    public void AModRemovesALineAndThePlayRelinksAroundIt()
    {
        var runner = Play(Load(("terse", """{ "patch": "aidyn:script/0x0400", "nodes": [{ "index": 3, "$remove": true }, { "index": 1, "links": [4] }] }""")));
        runner.Choose(0);
        Assert.Equal(["Too quiet."], ReadToEnd(runner));
    }

    [Fact]
    public void AModsTriggerGoesBeforeABaseTriggerThatTakesOverAndAModSwitchesOneOff()
    {
        var plain = new Triggers(Load());
        Assert.Equal(["aidyn:trigger/0", "aidyn:trigger/1"], plain.On(GameEvents.ScriptEnded).Select(t => t.Id.ToString()));

        var set = Load(
            ("first", """{ "id": "first:trigger/mine", "on": "script.ended", "priority": 1, "do": [{ "op": "flag.set", "flag": "aidyn:flag/2" }] }"""),
            ("quiet", """{ "patch": "aidyn:trigger/0", "disabled": true }"""),
            ("zlast", """{ "id": "zlast:trigger/late", "on": "script.ended", "do": [{ "op": "flag.set", "flag": "aidyn:flag/3" }] }"""));
        var triggers = new Triggers(set);

        // Priority first; at one priority, the definers' load order: the base's, then zlast's.
        Assert.Equal(["first:trigger/mine", "aidyn:trigger/1", "zlast:trigger/late"], triggers.On(GameEvents.ScriptEnded).Select(t => t.Id.ToString()));
        Assert.Empty(triggers.Problems);
    }
}
