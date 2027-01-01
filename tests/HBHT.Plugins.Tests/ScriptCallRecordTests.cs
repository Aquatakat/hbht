using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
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

    private string[] Problems(string json, bool dangling = false)
    {
        _temp.Aidyn();
        var set = PluginSet.Load([Path.Combine(_temp.Root, "aidyn"), _temp.Mod("my", $"[{json}]")]);
        return [.. (dangling ? set.Validate() : set.ValidateHeld()).Problems.Select(p => $"{p.Record.Key} {p.Path}: {p.Message}")];
    }

    private static string Script(string id, string mode, string kind, string effect, string more = "") =>
        $$"""{ "id": "my:script/{{id}}", "number": 0, "mode": "{{mode}}", "nodes": [{ "index": 0, "kind": "{{kind}}", "text": "Hm.", "effect": {{effect}}{{more}} }, { "index": 1, "kind": "Line", "text": "So.", "effect": { "op": "script.end" } }] }""";

    [Fact]
    public void WhatCantBeRunIsRefused()
    {
        const string call = """{ "op": "script.call", "scripts": ["my:script/talk"] }""";
        Assert.Empty(Problems($"{Script("talk", "Conversation", "Line", """{ "op": "script.end" }""")}, {Script("scene", "Cutscene", "Line", call)}"));
        var wrong = Problems($$"""
            {{Script("talk", "Conversation", "Menu", call, ", \"links\": [1]")}}, {{Script("calls", "Conversation", "Line", """{ "op": "script.call", "scripts": ["my:script/scene"] }""")}}, {{Script("scene", "Cutscene", "Line", call)}},
            {{Script("back", "Backdrop", "Line", call)}},
            { "id": "my:trigger/t", "on": "game.started", "do": [{ "op": "party.removeMember", "entity": "hbht:who/companion/1" }] }
            """);
        Assert.Contains(wrong, p => p.StartsWith("talk nodes[0].effect", StringComparison.Ordinal) && p.Contains("Only a line runs another script", StringComparison.Ordinal));
        Assert.Contains(wrong, p => p.StartsWith("calls nodes[0].effect", StringComparison.Ordinal) && p.Contains("A conversation can't run a cut-scene", StringComparison.Ordinal));
        Assert.Contains(wrong, p => p.StartsWith("back nodes[0].effect", StringComparison.Ordinal) && p.Contains("A backdrop can't run a conversation", StringComparison.Ordinal));
        Assert.Contains(wrong, p => p.StartsWith("t do[0]", StringComparison.Ordinal) && p.Contains("name an entity", StringComparison.Ordinal));
        Assert.True(wrong.Count(p => !p.StartsWith("back backdrop", StringComparison.Ordinal)) == 4, string.Join("\n", wrong));
    }

    /// <summary>Two mods add to the list of a line that isn't theirs, and neither touches the other's.</summary>
    [Fact]
    public void ModsAddToTheListWithoutAConflict()
    {
        _temp.Aidyn();
        string Mod(string id) => _temp.Add(id, ["aidyn", "my"], ("mod.json", $$"""
            [{ "id": "{{id}}:script/ask", "number": 0, "mode": "Conversation", "nodes": [{ "index": 0, "kind": "Line", "text": "{{id}}?" }] },
             { "patch": "my:script/room", "nodes": [{ "index": 0, "effect": { "scripts": { "$append": ["{{id}}:script/ask"] } } }] }]
            """));
        var set = PluginSet.Load([Path.Combine(_temp.Root, "aidyn"), _temp.Mod("my", """
            [{ "id": "my:script/room", "number": 0, "mode": "Conversation", "nodes": [{ "index": 0, "kind": "Line",
               "effect": { "op": "script.call", "scripts": [], "stopWhen": { "op": "check.partySize", "between": { "min": 0, "max": 3 } } } }] }]
            """), Mod("tam"), Mod("lil")]);
        Assert.Empty(set.Conflicts);
        Assert.True(set.ValidateHeld(unread: false).IsClean, set.ValidateHeld(unread: false).Describe());
        var call = Assert.IsType<ScriptOp.ScriptCall>(set.Get<ScriptRecord>(RecordId.Parse("my:script/room")).NodeAt(0)!.Effect);
        Assert.Equal(["tam:script/ask", "lil:script/ask"], call.Scripts.Select(s => s.ToString()));
        Assert.Equal(new ScriptRange(0, 3), Assert.IsType<ScriptOp.CheckPartySize>(call.StopWhen).Between);
    }

    [Fact]
    public void WhatsWrongInAListIsSaidWhereItIs()
    {
        var wrong = Problems($$"""
            {{Script("talk", "Conversation", "Line", """{ "op": "script.end" }""")}}, {{Script("scene", "Cutscene", "Line", """{ "op": "script.end" }""")}},
            {{Script("a", "Conversation", "Line", """{ "op": "script.call", "scripts": ["my:script/talk", "my:script/scene", "my:script/gone"], "stopWhen": { "op": "flag.set", "flag": "my:flag/there" } }""")}},
            {{Script("b", "Conversation", "Line", """{ "op": "script.call", "scripts": [], "stopWhen": { "op": "lua", "file": "", "handler": "" } }""")}},
            {{Script("c", "Conversation", "Line", """{ "op": "script.call", "scripts": [], "stopWhen": { "op": "check.flag", "flag": "my:flag/gone" } }""")}},
            { "id": "my:flag/there" }
            """, dangling: true);
        Assert.Contains(wrong, p => p.StartsWith("a nodes[0].effect.scripts[1]", StringComparison.Ordinal) && p.Contains("can't run a cut-scene", StringComparison.Ordinal));
        Assert.Contains(wrong, p => p.StartsWith("a nodes[0].effect.scripts[2]", StringComparison.Ordinal));
        Assert.Contains(wrong, p => p.StartsWith("a nodes[0].effect.stopWhen", StringComparison.Ordinal) && p.Contains("can't run in a call's stopWhen", StringComparison.Ordinal));
        Assert.Contains(wrong, p => p.StartsWith("b nodes[0].effect.stopWhen", StringComparison.Ordinal) && p.Contains("which file's function", StringComparison.Ordinal));
        Assert.Contains(wrong, p => p.StartsWith("c nodes[0].effect.stopWhen", StringComparison.Ordinal));
    }

    /// <summary>A test holds at 1, or in its between. A case has none, as its links select by theirs.</summary>
    [Fact]
    public void ATestMayHaveABetweenAndACaseMayNot()
    {
        static string Asks(string key, string kind) => $$"""{ "id": "my:script/{{key}}", "number": 0, "mode": "Conversation", "nodes": [{ "index": 0, "kind": "{{kind}}", "text": "?", "condition": { "op": "check.partySize", "between": { "min": 0, "max": 3 } }, "links": [1, 1] }, { "index": 1, "kind": "Line", "effect": { "op": "script.end" } }] }""";
        var wrong = Problems($"{Asks("a", "If")}, {Asks("b", "Case")}");
        Assert.Contains("a Case's links select by theirs", Assert.Single(wrong, p => p.Contains("between", StringComparison.Ordinal)), StringComparison.Ordinal);

        var check = new ScriptOp.CheckPartySize { Between = new ScriptRange(2, 3) };
        Assert.Equal([false, true, true, false], new[] { 1, 2, 3, 4 }.Select(check.Holds));
        foreach (var asked in new ScriptOp.Check[] { check, new ScriptOp.CheckPartySize(), new ScriptOp.CheckPartySize { Between = new ScriptRange(0, 3) } })
            Assert.True(asked.Holds(asked.At(true)) && !asked.Holds(asked.At(false)));
    }

    [Fact]
    public void AListIsChangedInPlaceAndSaidInWords()
    {
        var names = new ScriptNames("my", true);
        static JsonObject New(string node) => (JsonObject)JsonNode.Parse($$"""{ "mode": "Conversation", "nodes": [{{node}}] }""")!;
        static string[] Calls(JsonObject script, string key) => [.. new ScriptGraph(script)[key]!.Calls];
        static RecordId Id(string key) => RecordId.Parse($"my:script/{key}");
        var script = New("""{ "index": 0, "kind": "Line", "text": "Hm." }""");
        Assert.Equal("0", ScriptEdits.AddCalled(script, "0", Id("a"), names));
        Assert.Equal("0", ScriptEdits.AddCalled(script, "0", Id("b"), names));
        ScriptEdits.MoveCalled(script, "0", 1, -1);
        Assert.Equal(["my:script/b", "my:script/a"], Calls(script, "0"));
        Assert.Contains("first already", Assert.Throws<ModEditException>(() => ScriptEdits.MoveCalled(script, "0", 0, -1)).Message, StringComparison.Ordinal);
        ScriptEdits.StopWhen(script, "0", (JsonObject)JsonNode.Parse("""{ "op": "check.partySize" }""")!);
        Assert.Contains(ScriptNotes.Of(new ScriptGraph(script), Band()), n => n.Says.Contains("exactly 1", StringComparison.Ordinal));
        ScriptEdits.RemoveCalled(script, "0", 0);
        ScriptEdits.RemoveCalled(script, "0", 0);
        // The list stays for other mods to add to.
        Assert.Equal("""{"op":"script.call","scripts":[],"stopWhen":{"op":"check.partySize"}}""", script["nodes"]![0]!["effect"]!.ToJsonString());
        ScriptEdits.StopWhen(script, "0", null);
        Assert.Null(new ScriptGraph(script)["0"]!.StopWhen);
        // Beside something else that's done it's a line of its own after it.
        script = New("""{ "index": 0, "kind": "Line", "text": "Hm.", "effect": { "op": "party.addGold", "amount": 5 } }""");
        var made = ScriptEdits.AddCalled(script, "0", Id("a"), names);
        Assert.NotEqual("0", made);
        Assert.Equal(["my:script/a"], Calls(script, made));
        Assert.Throws<ModEditException>(() => ScriptEdits.StopWhen(script, "0", null));
    }

    /// <summary>In a script that another runs, a test may go nowhere where it isn't so, as the script is then done. In one that plays by itself it has to go somewhere.</summary>
    [Fact]
    public void ATestInAScriptThatsRunMayGoNowhere()
    {
        JsonObject New() => (JsonObject)JsonNode.Parse("""
            { "mode": "Conversation", "nodes": [{ "index": 0, "kind": "If", "condition": { "op": "check.gold" }, "links": [1, 2] }, { "index": 1, "kind": "Line", "text": "So." }, { "index": 2, "kind": "Line", "text": "Not." }] }
            """)!;
        Assert.Throws<ModEditException>(() => ScriptEdits.Go(New(), "0", 1, null));
        Assert.Throws<ModEditException>(() => ScriptEdits.Go(New(), "0", 0, null, isCalled: true));
        var script = New();
        ScriptEdits.Go(script, "0", 1, null, isCalled: true);
        Assert.Equal("[1]", script["nodes"]![0]!["links"]!.ToJsonString());
        ScriptGoes Else(bool isCalled) => new ScriptGraph(script, isCalled).CardOf("0")!.Exits.Single(e => e.Slot == 1).Goes;
        Assert.Equal((ScriptGoes.Returns, ScriptGoes.Nowhere), (Else(true), Else(false)));
    }

    private PluginSet Band() => _temp.Aidyn(("band.json", """
        [
          { "id": "aidyn:flag/10" }, { "id": "aidyn:flag/11" }, { "id": "aidyn:flag/12" },
          { "id": "aidyn:entity/0x0201", "name": "Ana", "member": { "joined": "aidyn:flag/10", "left": "aidyn:flag/11", "died": "aidyn:flag/12" } },
          { "id": "aidyn:script/0x0001", "number": 1, "mode": "Conversation", "nodes": [
            { "index": 0, "kind": "Line", "effect": { "op": "script.call", "scripts": ["aidyn:script/0x0002"], "about": "aidyn:entity/0x0201" }, "links": [1] },
            { "index": 1, "kind": "Line", "text": "Well.", "effect": { "op": "script.call", "scripts": ["aidyn:script/0x0004"], "about": "hbht:who/companion/1" } }] },
          { "id": "aidyn:script/0x0002", "number": 2, "mode": "Conversation", "nodes": [
            { "index": 0, "kind": "Line", "speaker": "hbht:who/subject", "text": "Bye.", "effect": { "op": "script.call", "scripts": ["aidyn:script/0x0003"] } }] },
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
        Assert.Equal([(Id(1), (int?)0)], index.StartersOf(Id(2)).Select(s => (s.By, s.At)));
        Assert.Equal([(Id(2), (int?)0)], index.StartersOf(Id(3)).Select(s => (s.By, s.At)));
        Assert.Equal([(Id(1), (int?)1)], index.StartersOf(Id(4)).Select(s => (s.By, s.At)));
        // What's run from the one about her takes her out, whom it's about being handed on to it.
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
        // Its caller hands on whom it's about itself.
        Assert.Equal(RecordId.Hex(RecordTypes.Entity, 0x0201), ScriptForm.AboutOf(catalog, Id(3)));
        // Whoever has a place isn't known.
        Assert.Null(ScriptForm.AboutOf(catalog, Id(4)));

        var json = catalog.Plugins.GetJson(Id(4))!;
        ScriptGoes Goes(bool isCalled) => Assert.Single(new ScriptGraph(json, isCalled).CardOf("0")!.Exits).Goes;
        Assert.Equal((ScriptGoes.Returns, ScriptGoes.Nowhere), (Goes(true), Goes(false)));
        Assert.Empty(ScriptNotes.Of(new ScriptGraph(json, true), catalog.Plugins));
        Assert.Contains("about no one", Assert.Single(ScriptNotes.Of(new ScriptGraph(json), catalog.Plugins)).Says, StringComparison.Ordinal);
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
