using System.Reflection;
using System.Runtime.CompilerServices;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>Places in the party and scripts that run others, as records: what may be written, what's refused, and what the index and the forms make of them (docs/systems/scripts.md#calling-a-script).</summary>
public sealed class ScriptCallRecordTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static readonly RecordId Ana = RecordId.Parse("my:entity/ana");

    /// <summary>Every field of an op that a place can be written in is one that the runner puts an entity in place of.</summary>
    [Fact]
    public void EveryFieldThatTakesAPlaceIsReadByWhoHasIt()
    {
        var fields = typeof(ScriptOp).GetNestedTypes().Where(t => t.IsSubclassOf(typeof(ScriptOp)) && !t.IsAbstract)
            .SelectMany(t => t.GetProperties().Where(p => p.GetCustomAttribute<RefersToAttribute>()?.Types.Contains(RecordTypes.Who) == true).Select(p => (Op: t, Field: p))).ToList();
        Assert.True(fields.Count >= 20, $"{fields.Count}");
        foreach (var (type, field) in fields)
        {
            var op = (ScriptOp)RuntimeHelpers.GetUninitializedObject(type);
            var isList = !field.PropertyType.IsAssignableFrom(typeof(RecordId));
            field.SetValue(op, isList ? new[] { Who.Companion1 } : Who.Companion1);
            Assert.Equal(Who.Companion1, op.NamedByPlace);
            var filled = op.With(id => id == Who.Companion1 ? Ana : null);
            Assert.True(filled is not null, $"{type.Name}.{field.Name}");
            Assert.Equal(Ana, isList ? Assert.Single((IEnumerable<RecordId>)field.GetValue(filled)!) : (RecordId)field.GetValue(filled)!);
            Assert.True(op.With(_ => null) is null, $"{type.Name}.{field.Name} of no one");
            // One that names no place is itself, so that nothing's made for the base game's.
            Assert.Same(filled, filled.With(_ => null));
        }
    }

    [Fact]
    public void OnlyThePlacesThereAreCanBeWritten()
    {
        Assert.Equal("hbht:who/companion/1", Who.Companion1.ToString());
        Assert.False(RecordId.TryParse("hbht:who/companion/4", out _));
        Assert.False(RecordId.TryParse("my:who/leader", out _));
        Assert.False(RecordId.TryParse("aidyn:who/leader", out _));
    }

    [Fact]
    public void TheEnginesNamespaceIsNoPlugins()
    {
        Assert.False(RecordId.TryParse("hbht:flag/met", out _, out var why));
        Assert.Contains("HBHT's own namespace", why, StringComparison.Ordinal);
        Assert.Contains("the namespace of what HBHT itself defines", Assert.Throws<InvalidDataException>(() => Plugin.Open(_temp.Mod("hbht", "[]"))).Message, StringComparison.Ordinal);
        Assert.Contains("the namespace of what HBHT itself defines", Assert.Throws<ModEditException>(() => ModProject.Create(_temp.Root, new PluginManifest("hbht", "Mine", "1"))).Message, StringComparison.Ordinal);
    }

    private string[] Problems(string json)
    {
        _temp.Aidyn();
        var set = PluginSet.Load([Path.Combine(_temp.Root, "aidyn"), _temp.Mod("my", $"[{json}]")]);
        return [.. set.ValidateHeld().Problems.Select(p => $"{p.Record.Key} {p.Path}: {p.Message}")];
    }

    private static string Script(string id, string mode, string kind, string effect, string more = "") =>
        $$"""{ "id": "my:script/{{id}}", "number": 0, "mode": "{{mode}}", "nodes": [{ "index": 0, "kind": "{{kind}}", "text": "Hm.", "effect": {{effect}}{{more}} }, { "index": 1, "kind": "Line", "text": "So.", "effect": { "op": "script.end" } }] }""";

    [Fact]
    public void WhatCantBeRunIsRefused()
    {
        const string call = """{ "op": "script.call", "script": "my:script/talk" }""", farewell = """{ "op": "script.farewell", "entity": "hbht:who/companion/1", "otherwise": "my:script/scene" }""";
        Assert.Empty(Problems($"{Script("talk", "Conversation", "Line", """{ "op": "script.end" }""")}, {Script("scene", "Cutscene", "Line", call)}"));
        var wrong = Problems($$"""
            {{Script("talk", "Conversation", "Menu", call, ", \"links\": [1]")}}, {{Script("scene", "Cutscene", "Line", farewell)}},
            {{Script("back", "Backdrop", "Line", call)}},
            { "id": "my:trigger/t", "on": "game.started", "do": [{ "op": "party.removeMember", "entity": "hbht:who/companion/1" }] }
            """);
        Assert.Contains(wrong, p => p.StartsWith("talk nodes[0].effect", StringComparison.Ordinal) && p.Contains("Only a line runs another script", StringComparison.Ordinal));
        Assert.Contains(wrong, p => p.StartsWith("scene nodes[0].effect", StringComparison.Ordinal) && p.Contains("is a cut-scene", StringComparison.Ordinal));
        Assert.Contains(wrong, p => p.StartsWith("back nodes[0].effect", StringComparison.Ordinal) && p.Contains("A backdrop can't run a conversation", StringComparison.Ordinal));
        Assert.Contains(wrong, p => p.StartsWith("t do[0]", StringComparison.Ordinal) && p.Contains("name an entity", StringComparison.Ordinal));
        Assert.True(wrong.Count(p => !p.StartsWith("back backdrop", StringComparison.Ordinal)) == 4, string.Join("\n", wrong));
    }

    private PluginSet Band() => _temp.Aidyn(("band.json", """
        [
          { "id": "aidyn:flag/10" }, { "id": "aidyn:flag/11" }, { "id": "aidyn:flag/12" },
          { "id": "aidyn:entity/0x0201", "name": "Ana", "farewell": "aidyn:script/0x0002", "member": { "joined": "aidyn:flag/10", "left": "aidyn:flag/11", "died": "aidyn:flag/12" } },
          { "id": "aidyn:script/0x0001", "number": 1, "mode": "Conversation", "nodes": [
            { "index": 0, "kind": "Line", "effect": { "op": "script.farewell", "entity": "hbht:who/companion/1", "otherwise": "aidyn:script/0x0004" }, "links": [1] },
            { "index": 1, "kind": "Line", "text": "Well.", "effect": { "op": "script.call", "script": "aidyn:script/0x0004", "about": "aidyn:entity/0x0201" } }] },
          { "id": "aidyn:script/0x0002", "number": 2, "mode": "Conversation", "nodes": [
            { "index": 0, "kind": "Line", "speaker": "hbht:who/subject", "text": "Bye.", "effect": { "op": "script.call", "script": "aidyn:script/0x0003" } }] },
          { "id": "aidyn:script/0x0003", "number": 3, "mode": "Conversation", "nodes": [
            { "index": 0, "kind": "Line", "effect": { "op": "party.removeMember", "entity": "hbht:who/subject" } }] },
          { "id": "aidyn:script/0x0004", "number": 4, "mode": "Conversation", "nodes": [{ "index": 0, "kind": "Line", "speaker": "hbht:who/subject", "text": "No." }] },
        ]
        """));

    [Fact]
    public void TheAtlasFollowsACallAndWhoItsAbout()
    {
        var index = QuestIndex.Build(Band());
        static RecordId Id(int n) => RecordId.Hex(RecordTypes.Script, n);
        Assert.Equal([(RecordId.Hex(RecordTypes.Entity, 0x0201), null)], index.StartersOf(Id(2)).Select(s => (s.By, s.At)));
        Assert.Equal([(Id(2), (int?)0)], index.StartersOf(Id(3)).Select(s => (s.By, s.At)));
        Assert.Equal([(Id(1), (int?)0), (Id(1), 1)], index.StartersOf(Id(4)).Select(s => (s.By, s.At)));
        // What's run from her farewell takes her out, whom it's about being handed on to it.
        var leaves = Assert.Single(index.UsesOf(Flag(11)), u => u.Role == FlagRole.MemberRemoved);
        Assert.Equal((Id(3), FlagAccess.Set), (leaves.By, leaves.Access));
    }

    [Fact]
    public void AScriptThatsRunGoesBackAndSaysWhoItsAbout()
    {
        var catalog = PluginCatalog.Build(Band());
        static RecordId Id(int n) => RecordId.Hex(RecordTypes.Script, n);
        Assert.Empty(ScriptForm.CallersOf(catalog, Id(1)));
        Assert.Equal([Id(1)], ScriptForm.CallersOf(catalog, Id(4)));
        Assert.Equal(RecordId.Hex(RecordTypes.Entity, 0x0201), ScriptForm.AboutOf(catalog, Id(2)));
        Assert.Equal(RecordId.Hex(RecordTypes.Entity, 0x0201), ScriptForm.AboutOf(catalog, Id(4)));

        var json = catalog.Plugins.GetJson(Id(4))!;
        ScriptGoes Goes(bool isCalled) => Assert.Single(new ScriptGraph(json, isCalled).CardOf("0")!.Exits).Goes;
        Assert.Equal((ScriptGoes.Returns, ScriptGoes.Nowhere), (Goes(true), Goes(false)));
        Assert.Empty(ScriptNotes.Of(new ScriptGraph(json, true), catalog.Plugins));
        Assert.Contains("about no one", Assert.Single(ScriptNotes.Of(new ScriptGraph(json), catalog.Plugins)).Says, StringComparison.Ordinal);
        // Her conversations have her farewell, which needn't name her.
        Assert.Contains(EntityTies.Of(catalog, RecordId.Hex(RecordTypes.Entity, 0x0201)).Conversations, c => c.Script == Id(2));
    }

    [Fact]
    public void APickerHasThePlacesFirstAndTheWordsSayThem()
    {
        var catalog = PluginCatalog.Build(Band());
        var found = new LinkSearch(catalog, [RecordTypes.Entity, RecordTypes.Who]).Find("", 50, out _);
        Assert.Equal(Who.All, found.Take(Who.All.Count).Select(f => f.Id));
        Assert.Equal(["Companion 2"], new LinkSearch(catalog, [RecordTypes.Entity, RecordTypes.Who]).Find("companion 2", 50, out _).Select(f => f.Name).Take(1));
        Assert.DoesNotContain(new LinkSearch(catalog, [RecordTypes.Entity]).Find("", 50, out _), f => Who.Is(f.Id));
        Assert.Equal("Companion 1", RecordNames.Of(catalog, Who.Companion1));
        Assert.True(RecordNames.IsThere(catalog, Who.Companion1));
        Assert.Contains(ScriptText.Marks, m => m.Typed == "{companion1}");
        Assert.Equal("Well, , no.", ScriptText.WithoutNames("Well, {companion1}{player}, no."));
    }
}
