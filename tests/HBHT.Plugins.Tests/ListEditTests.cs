using System.Text.Json.Nodes;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>
/// The edits a modder makes to lists another plugin wrote, without knowing what else is installed (ADR 0005): a conversation's nodes
/// by name, list operations on plain lists, and what the conflict report and validation say of them. Played through the script runner in
/// Core.Tests' ConversationModTests and, over a real conversation, Rom.Tests' ConversationModTests.
/// </summary>
public sealed class ListEditTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>
    /// A shopkeeper's conversation: a menu (0) of two replies, a long line of three (1, 3, 4) and goodbye (2); flags 1–3; a trigger on
    /// script.ended that sets flag 1 and plays a cinematic.
    /// </summary>
    public const string Base = """
        [
          { "id": "aidyn:flag/1" }, { "id": "aidyn:flag/2" }, { "id": "aidyn:flag/3" },
          { "id": "aidyn:script/0x0001", "number": 1, "mode": "Conversation", "nodes": [
            { "index": 0, "kind": "Menu", "text": "What'll it be?", "links": [1, 2] },
            { "index": 1, "kind": "Line", "text": "Tell me of the town.", "links": [3] },
            { "index": 2, "kind": "Line", "text": "Farewell.", "effect": { "op": "script.end" } },
            { "index": 3, "kind": "Line", "text": "It's quiet.", "links": [4] },
            { "index": 4, "kind": "Line", "text": "Too quiet.", "setup": [{ "op": "camera.time", "ticks": 10 }], "effect": { "op": "script.end" } }
          ] },
          { "id": "aidyn:trigger/0", "on": "script.ended", "subject": "aidyn:script/0x0001", "do": [{ "op": "flag.set", "flag": "aidyn:flag/1" }] }
        ]
        """;

    public string BaseDir() => _temp.Add("aidyn", null, ("base.json", Base));

    /// <summary>A mod that adds a reply to the menu: a node of its own, and a link to it appended to the menu's.</summary>
    public static string AddsReply(string mod, string text) => $$"""
        { "patch": "aidyn:script/0x0001", "nodes": [
          { "index": "{{mod}}:reply", "kind": "Line", "text": "{{text}}", "effect": { "op": "script.end" } },
          { "index": 0, "links": { "$append": ["{{mod}}:reply"] } }
        ] }
        """;

    private static ScriptRecord Script(PluginSet set) => set.Get<ScriptRecord>(Script(0x0001));

    private static List<string> MenuReplies(PluginSet set)
    {
        var script = Script(set);
        return [.. script.NodeAt(0)!.Links!.Select(l => script.NodeAt(l)!.Text)];
    }

    [Fact]
    public void AModsReplyGetsAPositionAfterTheBasesAndTheMenuLinksToIt()
    {
        var set = PluginSet.Load([BaseDir(), _temp.Mod("work", AddsReply("work", "Any work?"))]);

        var script = Script(set);
        Assert.Equal([1, 2, 5], script.NodeAt(0)!.Links);
        Assert.Equal("Any work?", script.NodeAt(5)!.Text);
        Assert.Equal(["Tell me of the town.", "Farewell.", "Any work?"], MenuReplies(set));
        // The merged JSON keeps the name; only the record as read has positions.
        Assert.Equal("work:reply", (string)set.GetJson(Script(0x0001))!["nodes"]!.AsArray().Last()!["index"]!);
        Assert.True(set.ValidateHeld().IsClean);
        Assert.Empty(set.Conflicts);
    }

    [Fact]
    public void TwoModsRepliesAreBothThereInLoadOrderWhicheverLoadsFirst()
    {
        var a = _temp.Mod("amod", AddsReply("amod", "A's reply."));
        var b = _temp.Mod("bmod", AddsReply("bmod", "B's reply."));

        foreach (var order in new[] { new[] { a, b }, [b, a] })
        {
            var set = PluginSet.Load([BaseDir(), .. order]);
            var first = Path.GetFileName(order[0]) == "amod" ? "A's reply." : "B's reply.";
            var second = first == "A's reply." ? "B's reply." : "A's reply.";
            Assert.Equal(["Tell me of the town.", "Farewell.", first, second], MenuReplies(set));
            // Positions follow the load order of the names' plugins, so the first loaded's node is 5.
            Assert.Equal(first, Script(set).NodeAt(5)!.Text);
            Assert.True(set.ValidateHeld().IsClean);
            Assert.Empty(set.Conflicts);
        }
    }

    [Fact]
    public void AModInsertsALineBetweenTwoBaseLines()
    {
        var set = PluginSet.Load([BaseDir(), _temp.Mod("gossip", """
            { "patch": "aidyn:script/0x0001", "nodes": [
              { "index": "gossip:aside", "kind": "Line", "text": "Mind, the mill's haunted.", "links": [4] },
              { "index": 3, "links": ["gossip:aside"] }
            ] }
            """)]);

        var script = Script(set);
        Assert.Equal([5], script.NodeAt(3)!.Links);
        Assert.Equal([4], script.NodeAt(5)!.Links);
        Assert.True(set.ValidateHeld().IsClean);
    }

    [Fact]
    public void AModRemovesANodeAndRelinksAroundItLeavingItsPositionEmpty()
    {
        var set = PluginSet.Load([BaseDir(), _temp.Mod("terse", """
            { "patch": "aidyn:script/0x0001", "nodes": [
              { "index": 3, "$remove": true },
              { "index": 1, "links": [4] }
            ] }
            """)]);

        var script = Script(set);
        Assert.Null(script.NodeAt(3));
        Assert.Equal("Too quiet.", script.NodeAt(4)!.Text);
        Assert.Equal([4], script.NodeAt(1)!.Links);
        Assert.True(set.ValidateHeld().IsClean);
    }

    [Fact]
    public void RemovingANodeAnotherModLinksToIsAProblemNamingBoth()
    {
        var gossip = _temp.Mod("gossip", """
            { "patch": "aidyn:script/0x0001", "nodes": [
              { "index": "gossip:aside", "kind": "Line", "text": "Mind the mill.", "links": [3] },
              { "index": 0, "links": { "$append": ["gossip:aside"] } }
            ] }
            """);
        var terse = _temp.Mod("terse", """{ "patch": "aidyn:script/0x0001", "nodes": [{ "index": 3, "$remove": true }, { "index": 1, "links": [4] }] }""");

        var problem = Assert.Single(PluginSet.Load([BaseDir(), gossip, terse]).ValidateHeld().Problems);

        Assert.Equal(("nodes[gossip:aside].links[0]", "terse", ProblemKind.Rule), (problem.Path, problem.Plugin, problem.Kind));
        Assert.Contains("terse removed", problem.Message, StringComparison.Ordinal);
        Assert.Contains("gossip", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ALinkToANodeNoOneHasIsAProblemOfTheModThatWroteIt()
    {
        var set = PluginSet.Load([BaseDir(), _temp.Mod("typo", """{ "patch": "aidyn:script/0x0001", "nodes": [{ "index": 0, "links": { "$append": ["typo:reqly"] } }] }""")]);

        var problem = Assert.Single(set.ValidateHeld().Problems);
        Assert.Equal(("nodes[0].links[2]", "typo", ProblemKind.Rule), (problem.Path, problem.Plugin, problem.Kind));
        Assert.Contains("nodes[typo:reqly]", problem.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "index": 5, "kind": "Line", "text": "Mine." }""", "only the record's definer numbers")]
    [InlineData("""{ "index": "other:reply", "kind": "Line", "text": "Mine." }""", "named in other's namespace")]
    [InlineData("""{ "index": "reply", "kind": "Line", "text": "Mine." }""", "isn't a name for an element")]
    public void AModsNodeIsNamedInItsOwnNamespace(string node, string message)
    {
        var mod = _temp.Mod("mymod", $$"""{ "patch": "aidyn:script/0x0001", "nodes": [{{node}}] }""");
        var e = Assert.Throws<InvalidDataException>(() => PluginSet.Load([BaseDir(), mod]));
        Assert.Contains(message, e.Message, StringComparison.Ordinal);
        Assert.Contains("nodes[", e.Message, StringComparison.Ordinal);
        Assert.Contains("mymod", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AModMayPatchAndRemoveAnotherModsNode()
    {
        var set = PluginSet.Load([BaseDir(), _temp.Mod("work", AddsReply("work", "Any work?")), _temp.Mod("polish", """
            { "patch": "aidyn:script/0x0001", "nodes": [{ "index": "work:reply", "text": "Got any work?" }] }
            """)]);
        Assert.Equal("Got any work?", Script(set).NodeAt(5)!.Text);
        Assert.Empty(set.Conflicts);
    }

    [Fact]
    public void TwoModsEachAddAnOpToOneNodeAndAnActionToOneTrigger()
    {
        static string Adds(string flag, int ticks) => $$"""
            [{ "patch": "aidyn:script/0x0001", "nodes": [{ "index": 4, "setup": { "$append": [{ "op": "camera.time", "ticks": {{ticks}} }] } }] },
             { "patch": "aidyn:trigger/0", "do": { "$prepend": [{ "op": "flag.set", "flag": "{{flag}}" }] } }]
            """;
        var set = PluginSet.Load([BaseDir(), _temp.Mod("amod", Adds("aidyn:flag/2", 20)), _temp.Mod("bmod", Adds("aidyn:flag/3", 30))]);

        var setup = Script(set).NodeAt(4)!.Setup!.Cast<ScriptOp.CameraTime>().Select(o => o.Ticks);
        Assert.Equal([10, 20, 30], setup);
        var trigger = set.Get<TriggerRecord>(RecordId.Parse("aidyn:trigger/0"));
        Assert.Equal(["2", "3", "1"], trigger.Do.Cast<ScriptOp.FlagSet>().Select(o => o.Flag.Key));
        Assert.True(set.ValidateHeld().IsClean);
        Assert.Empty(set.Conflicts);
    }

    [Fact]
    public void AnchorsAreTheListAsWrittenWholeSoModsInsertionsDontMoveEachOthers()
    {
        // The setup as the definer wrote it is [flag 1]; with two more, each mod's anchors still count from it.
        var widened = _temp.Mod("wide", """{ "patch": "aidyn:script/0x0001", "nodes": [{ "index": 4, "setup": { "$prepend": [{ "op": "camera.time", "ticks": 20 }] } }] }""");
        var after = _temp.Mod("zafter", """{ "patch": "aidyn:script/0x0001", "nodes": [{ "index": 4, "setup": { "$after": { "0": [{ "op": "camera.time", "ticks": 30 }] }, "$remove": [0] } }] }""");

        var set = PluginSet.Load([BaseDir(), widened, after]);

        Assert.Equal([20, 30], Script(set).NodeAt(4)!.Setup!.Cast<ScriptOp.CameraTime>().Select(o => o.Ticks));
    }

    [Theory]
    [InlineData("""{ "index": 4, "setup": { "$insert": [] } }""", "isn't one")]
    [InlineData("""{ "index": 4, "setup": { "$before": { "1": [] } } }""", "has 1 element")]
    [InlineData("""{ "index": 4, "setup": { "$remove": [-1] } }""", "an anchor is a position")]
    [InlineData("""{ "index": 4, "setup": { "$append": { "op": "script.end" } } }""", "a list of the elements")]
    public void AMalformedListOperationIsALoadProblemWithItsPath(string node, string message)
    {
        var mod = _temp.Mod("mymod", $$"""{ "patch": "aidyn:script/0x0001", "nodes": [{{node}}] }""");
        var e = Assert.Throws<InvalidDataException>(() => PluginSet.Load([BaseDir(), mod]));
        Assert.Contains("nodes[4].setup", e.Message, StringComparison.Ordinal);
        Assert.Contains("mymod", e.Message, StringComparison.Ordinal);
        Assert.Contains(message, e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ListOperationsAreForPlainListsNotKeyedListsOrMaps()
    {
        var keyed = _temp.Mod("keyed", """{ "patch": "aidyn:script/0x0001", "nodes": { "$append": [] } }""");
        Assert.Contains("list operations are for plain lists", Assert.Throws<InvalidDataException>(() => PluginSet.Load([BaseDir(), keyed])).Message, StringComparison.Ordinal);

        var (type, map) = RecordTypes.Registry.Select(t => t.Class).OfType<Type>()
            .SelectMany(t => RecordSchema.Properties(t).Values.Select(p => (t, p)))
            .First(x => RecordSchema.DictionaryTypes(Nullable.GetUnderlyingType(x.p.Type) ?? x.p.Type) is not null);
        var target = new JsonObject { [map.Name] = new JsonObject() };
        var e = Assert.Throws<InvalidDataException>(() => MergePatch.Apply(target, new JsonObject { [map.Name] = new JsonObject { ["$append"] = new JsonArray() } }, type, _ => { }));
        Assert.Contains("is a map", e.Message, StringComparison.Ordinal);
        // A key that only starts like one is a key: a font's glyph for "$".
        MergePatch.Apply(target, new JsonObject { [map.Name] = new JsonObject { ["$"] = 3 } }, type, _ => { });
        Assert.Equal(3, (int)target[map.Name]!["$"]!);
    }

    [Fact]
    public void ASpellsEffectsAndALootTablesDropsTakeTheSameOperations()
    {
        // The mechanism is MergePatch's and RecordSchema's, for every plain list: here a spell's effects and a loot table's drops.
        var spell = JsonNode.Parse("""{ "id": "aidyn:spell/1", "effects": [{ "type": "damage" }] }""")!.AsObject();
        var layouts = new ListOps.Layouts();
        var touched = new List<string>();
        MergePatch.Apply(spell, JsonNode.Parse("""{ "effects": { "$append": [{ "type": "a" }] } }""")!.AsObject(), typeof(SpellRecord), touched.Add, "amod", layouts);
        MergePatch.Apply(spell, JsonNode.Parse("""{ "effects": { "$append": [{ "type": "b" }] } }""")!.AsObject(), typeof(SpellRecord), touched.Add, "bmod", layouts);
        Assert.Equal(["damage", "a", "b"], spell["effects"]!.AsArray().Select(e => (string)e!["type"]!));
        Assert.Equal(["effects[+]", "effects[+]"], touched);

        var loot = JsonNode.Parse("""{ "id": "aidyn:loot/1", "drops": [{ "item": "aidyn:item/0x0701", "chance": 50 }] }""")!.AsObject();
        MergePatch.Apply(loot, JsonNode.Parse("""{ "drops": { "$prepend": [{ "item": "aidyn:item/0x0702", "chance": 5 }] } }""")!.AsObject(), typeof(LootRecord), _ => { });
        Assert.Equal(["aidyn:item/0x0702", "aidyn:item/0x0701"], loot["drops"]!.AsArray().Select(e => (string)e!["item"]!));
    }

    [Fact]
    public void AWholeListReplacedBesideAnotherModsOperationsIsAConflict()
    {
        static string Adds(string flag) => $$"""{ "patch": "aidyn:trigger/0", "do": { "$append": [{ "op": "flag.set", "flag": "{{flag}}" }] } }""";
        var set = PluginSet.Load([BaseDir(), _temp.Mod("amod", Adds("aidyn:flag/2")), _temp.Mod("bmod", Adds("aidyn:flag/3")),
            _temp.Mod("cmod", """{ "patch": "aidyn:trigger/0", "do": [{ "op": "flag.set", "flag": "aidyn:flag/3" }] }""")]);

        var conflict = Assert.Single(set.Conflicts);
        Assert.Equal("do", conflict.Path);
        Assert.Equal(["amod", "bmod", "cmod"], conflict.Plugins);
        // The replacement, last, holds.
        Assert.Single(set.Get<TriggerRecord>(RecordId.Parse("aidyn:trigger/0")).Do);
    }

    [Fact]
    public void AModSwitchesABaseTriggerOffAndOrdersItsOwn()
    {
        var set = PluginSet.Load([BaseDir(), _temp.Mod("quiet", """
            [{ "patch": "aidyn:trigger/0", "disabled": true },
             { "id": "quiet:trigger/first", "on": "script.ended", "priority": 10, "do": [{ "op": "flag.set", "flag": "aidyn:flag/2" }] }]
            """)]);
        Assert.True(set.Get<TriggerRecord>(RecordId.Parse("aidyn:trigger/0")).Disabled);
        Assert.Equal(10, set.Get<TriggerRecord>(RecordId.Parse("quiet:trigger/first")).Priority);
        Assert.True(set.ValidateHeld().IsClean);
    }

    private static RecordId Script(int key) => Ids.Script(key);
}
