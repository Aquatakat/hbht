using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;

namespace HBHT.Plugins.Tests;

/// <summary>
/// What a mod changes (docs/systems/mod-writer.md#what-a-mod-changes) and setting it back, over a small base. Rom.Tests'
/// <c>ModProjectFuzzTests</c> does both to random edits of the real records.
/// </summary>
public sealed class ModChangesTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    private const string Records = """
        [
          { "id": "aidyn:flag/1", "label": "one" }, { "id": "aidyn:flag/2", "label": "two" },
          { "id": "aidyn:spell/0x0303", "name": "Flames", "stamina": 10, "range": 4, "effects": [
            { "type": "damage", "diceCount": { "flat": 2 }, "elements": ["aidyn:element/5"] },
            { "type": "lua", "script": "a", "handler": "b" },
            { "type": "lua", "script": "c", "handler": "d" }
          ] },
          { "id": "aidyn:item/0x0713", "kind": "Weapon", "name": "Club", "weapon": { "damage": 3, "hit": 1 } },
          { "id": "aidyn:entity/0x0001", "name": "Someone", "sheet": { "level": 2, "attributes": { "aidyn:stat/0": 10, "aidyn:stat/1": 11 }, "skills": { "aidyn:skill/2": 1 } } },
          { "id": "aidyn:shop/0", "shopkeeper": "aidyn:entity/0x0001", "stock": [{ "item": "aidyn:item/0x0701", "quantity": 1 }, { "item": "aidyn:item/0x0702", "quantity": 2 }] },
          { "id": "aidyn:script/0x0001", "number": 1, "mode": "Conversation", "nodes": [
            { "index": 0, "kind": "Menu", "text": "Well?", "links": [1, 2] },
            { "index": 1, "kind": "Line", "text": "Hm.", "links": [2], "effect": { "op": "flag.set", "flag": "aidyn:flag/1" } },
            { "index": 2, "kind": "Line", "text": "Bye.", "effect": { "op": "script.end" } }
          ] },
          { "id": "aidyn:chunk/0/I08", "mapSet": "aidyn:mapset/0", "row": 9, "column": 8, "terrain": "aidyn:terrain/1", "objects": [
            { "type": "savePoint", "index": 0, "position": [1, 0, 1], "radius": 1 },
            { "type": "savePoint", "index": 1, "position": [2, 0, 2], "radius": 1 },
            { "type": "savePoint", "index": 2, "position": [3, 0, 3], "radius": 1 }
          ] },
          { "id": "aidyn:chunk/0/I09", "mapSet": "aidyn:mapset/0", "row": 9, "column": 9, "terrain": "aidyn:terrain/1" }
        ]
        """;

    private static readonly RecordId Flames = Id("aidyn:spell/0x0303"), Club = Id("aidyn:item/0x0713"), TheScript = Script(0x0001), Someone = Entity(0x0001), Shop = Id("aidyn:shop/0"),
        Chunk = Id("aidyn:chunk/0/I08"), Bare = Id("aidyn:chunk/0/I09");

    public ModChangesTests()
    {
        _temp.Add(BasePlugin.Folder, null, ("base.json", Records));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
    }

    public void Dispose() => _temp.Dispose();

    private static RecordId Id(string id) => RecordId.Parse(id);

    private static JsonNode Json(string json) => JsonNode.Parse(json)!;

    private ModProject New(params string[] needs) => ModProject.Create(_temp.Root, new PluginManifest("mm", "A mod", "1.0.0", ["aidyn", .. needs]));

    /// <summary>A mod, <c>mm</c>, with these files, open.</summary>
    private ModProject Open(params (string File, string Json)[] files)
    {
        _temp.Add("mm", ["aidyn"], files);
        return ModProject.Open(_temp.Root, "mm");
    }

    private static string Refused(Action action) => Assert.Throws<ModEditException>(action).Message;

    /// <summary>What a mod changes in a record, a line each: <c>stamina: 10 → 7</c>.</summary>
    private static string[] Lines(ModProject mod, RecordId id) => [.. ModChanges.Of(mod, id)!.Fields.Select(f => $"{f.Path} {f.Kind}: {f.Beneath?.ToJsonString() ?? "none"} → {f.Now?.ToJsonString() ?? "none"}")];

    /// <summary>The mod's files are these and say the same, in whatever order their fields are.</summary>
    private static void Holds(IReadOnlyDictionary<string, byte[]> expected, ModProject mod)
    {
        var files = mod.Snapshot().Files!;
        Assert.Equal(expected.Keys.Order(), files.Keys.Order());
        foreach (var (file, text) in expected)
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(text), JsonNode.Parse(files[file])), $"{file} is\n{System.Text.Encoding.UTF8.GetString(files[file])}\nnot\n{System.Text.Encoding.UTF8.GetString(text)}");
    }

    [Fact]
    public void FieldsAreToldByWhatBecameOfThem()
    {
        var mod = New();
        Assert.Empty(ModChanges.Of(mod));
        Assert.Null(ModChanges.Of(mod, Flames));

        mod.Change(Flames, r =>
        {
            r["stamina"] = 7;
            r.Remove("range");
            r["description"] = "Hot.";
        });
        mod.Change(Club, r => r["weapon"]!["hit"] = 3);
        mod.Change(Someone, r =>
        {
            var sheet = r["sheet"]!;
            sheet["attributes"]!["aidyn:stat/1"] = 12;
            sheet["skills"]!["aidyn:skill/5"] = 4;
            ((JsonObject)sheet["skills"]!).Remove("aidyn:skill/2");
        });

        var all = ModChanges.Of(mod);
        Assert.Equal([Someone, Club, Flames], all.Select(c => c.Id));
        Assert.All(all, c => Assert.Equal(ChangeKind.Changed, c.Kind));
        Assert.Equal(["stamina Changed: 10 → 7", "description Added: none → \"Hot.\"", "range Removed: 4 → none"], Lines(mod, Flames));
        Assert.Equal(["weapon.hit Changed: 1 → 3"], Lines(mod, Club));
        Assert.Equal(["sheet.attributes.aidyn:stat/1 Changed: 11 → 12", "sheet.skills.aidyn:skill/5 Added: none → 4", "sheet.skills.aidyn:skill/2 Removed: 1 → none"], Lines(mod, Someone));
    }

    [Fact]
    public void KeyedListsAreToldElementByElement()
    {
        var mod = New();
        mod.Change(Chunk, r =>
        {
            var objects = (JsonArray)r["objects"]!;
            objects[0]!["radius"] = 5;
            objects.RemoveAt(1);
            objects.Add(Json("""{ "type": "savePoint", "index": "mm:rest", "position": [9, 0, 9], "radius": 2 }"""));
        });
        mod.Change(TheScript, r =>
        {
            var nodes = (JsonArray)r["nodes"]!;
            nodes[0]!["links"] = Json("""[1, 2, "mm:offer"]""");
            // Another op is another thing altogether, so it's told whole.
            nodes[1]!["effect"] = Json("""{ "op": "party.addGold", "amount": 5 }""");
            nodes.Add(Json("""{ "index": "mm:offer", "kind": "Line", "text": "Work?", "links": [2] }"""));
        });
        // One whose record has no list yet.
        mod.Change(Bare, r => r["objects"] = Json("""[{ "type": "savePoint", "index": "mm:rest", "position": [0, 0, 0], "radius": 1 }]"""));
        // A list keyed by what an element holds rather than by a place.
        mod.Change(Shop, r => ((JsonArray)r["stock"]!)[1]!["quantity"] = 9);

        Assert.Equal(["objects[0].radius Changed: 1 → 5", """objects[mm:rest] Added: none → {"type":"savePoint","index":"mm:rest","position":[9,0,9],"radius":2}""",
            """objects[1] Removed: {"type":"savePoint","index":1,"position":[2,0,2],"radius":1} → none"""], Lines(mod, Chunk));
        Assert.Equal(["""nodes[0].links Changed: [1,2] → [1,2,"mm:offer"]""", """nodes[1].effect Changed: {"op":"flag.set","flag":"aidyn:flag/1"} → {"op":"party.addGold","amount":5}""",
            """nodes[mm:offer] Added: none → {"index":"mm:offer","kind":"Line","text":"Work?","links":[2]}"""], Lines(mod, TheScript));
        Assert.Equal(["""objects[mm:rest] Added: none → {"type":"savePoint","index":"mm:rest","position":[0,0,0],"radius":1}"""], Lines(mod, Bare));
        Assert.Equal(["stock[aidyn:item/0x0702].quantity Changed: 2 → 9"], Lines(mod, Shop));
    }

    [Fact]
    public void APlainListIsOneFieldThatSaysWhichElementsDiffer()
    {
        var mod = New();
        mod.Change(Flames, r =>
        {
            var effects = (JsonArray)r["effects"]!;
            effects[0]!["diceCount"]!["flat"] = 3;
            effects.RemoveAt(1);
            effects.Add(Json("""{ "type": "lua", "script": "e", "handler": "f" }"""));
        });
        var change = Assert.Single(ModChanges.Of(mod, Flames)!.Fields);
        Assert.Equal(("effects", ChangeKind.Changed), (change.Path, change.Kind));
        Assert.Equal([(ChangeKind.Changed, 0, 0), (ChangeKind.Removed, 1, null), (ChangeKind.Added, null, 2)], change.Elements.Select(e => (e.Kind, e.Was, e.Is)));
        Assert.Equal("a", (string?)change.Elements[1].Beneath!["script"]);
        Assert.Equal("e", (string?)change.Elements[2].Now!["script"]);

        ModChanges.SetBack(mod, Flames, "effects");
        Assert.Empty(ModChanges.Of(mod));
    }

    [Fact]
    public void TheModsOwnRecordsAreAddedAndHaveNothingToGoBackTo()
    {
        var mod = New();
        mod.Set(Id("mm:flag/met"), (JsonObject)Json("""{ "id": "mm:flag/met", "label": "Met", "initial": true }"""));
        var change = Assert.Single(ModChanges.Of(mod));
        Assert.Equal((Id("mm:flag/met"), ChangeKind.Added), (change.Id, change.Kind));
        Assert.Equal(["label Added: none → \"Met\"", "initial Added: none → true"], Lines(mod, change.Id));
        Assert.Equal("mm:flag/met is the mod's own, so there's nothing for label to go back to.", Refused(() => ModChanges.SetBack(mod, change.Id, "label")));
    }

    [Fact]
    public void WhatAPatchSaysThatIsSoAnywayIsNoChange()
    {
        // A change said in two places is one, and the last says it.
        var mod = Open(("a.json", """
            [{ "patch": "aidyn:flag/1", "label": "one" }, { "patch": "aidyn:spell/0x0303", "stamina": 5 }, { "patch": "aidyn:spell/0x0303", "stamina": 6, "range": 4 },
             { "patch": "aidyn:chunk/0/I08", "objects": [{ "index": 0, "radius": 1.0 }] }]
            """));
        // However a number is spelt where a fraction can go. Where only a whole one can, 4.0 is a mistake, and so a change.
        Assert.Equal([(Chunk, 0), (Id("aidyn:flag/1"), 0), (Flames, 1)], ModChanges.Of(mod).Select(c => (c.Id, c.Fields.Count)));
        Assert.Equal(["stamina Changed: 10 → 6"], Lines(mod, Flames));
    }

    /// <summary>What's beneath is what the mod needs, another mod's edits among them, not the base game alone.</summary>
    [Fact]
    public void ItsMeasuredOverWhatTheModNeeds()
    {
        _temp.Add("under", ["aidyn"], ("a.json", """
            [{ "id": "under:flag/a", "label": "a" }, { "patch": "aidyn:spell/0x0303", "stamina": 8 }, { "patch": "aidyn:chunk/0/I08", "objects": [
              { "type": "savePoint", "index": "under:rest", "position": [0, 0, 0], "radius": 1 }
            ] }]
            """));
        var mod = New("under");
        mod.Change(Flames, r => r["stamina"] = 10);
        mod.Change(Id("under:flag/a"), r => r["label"] = "b");
        mod.Change(Chunk, r => ((JsonArray)r["objects"]!)[3]!["radius"] = 2);
        Assert.Equal(["stamina Changed: 8 → 10"], Lines(mod, Flames));
        Assert.Equal(["label Changed: \"a\" → \"b\""], Lines(mod, Id("under:flag/a")));
        Assert.Equal(["objects[under:rest].radius Changed: 1 → 2"], Lines(mod, Chunk));
        foreach (var change in ModChanges.Of(mod))
            ModChanges.SetBack(mod, change.Id, change.Fields[0].Path);
        Assert.Empty(mod.Records);
    }

    [Fact]
    public void SettingAFieldBackLeavesWhatNeverChangingItWould()
    {
        Action<JsonObject>[] edits =
        [
            r => r["stamina"] = 7,
            r => r.Remove("range"),
            r => r["description"] = "Hot.",
            r => ((JsonArray)r["effects"]!).RemoveAt(2),
        ];
        string[] paths = ["stamina", "range", "description", "effects"];
        for (var left = 0; left < edits.Length; left++)
        {
            var (with, without) = (New(), New());
            for (var i = 0; i < edits.Length; i++)
            {
                with.Change(Flames, edits[i]);
                if (i != left)
                    without.Change(Flames, edits[i]);
            }
            ModChanges.SetBack(with, Flames, paths[left]);
            Holds(without.Snapshot().Files!, with);
        }

        // With nothing left to say, the patch goes, and its file with it.
        var mod = New();
        var bare = mod.Snapshot().Files!;
        mod.Change(Flames, edits[0]);
        ModChanges.SetBack(mod, Flames, "stamina");
        Holds(bare, mod);
        Assert.Equal("The mod doesn't change stamina of aidyn:spell/0x0303.", Refused(() => ModChanges.SetBack(mod, Flames, "stamina")));
    }

    [Fact]
    public void ElementsGoBackEachOnItsOwnAndWhereTheyWere()
    {
        var mod = New();
        mod.Change(Chunk, r =>
        {
            var objects = (JsonArray)r["objects"]!;
            objects[2]!["radius"] = 5;
            objects[2]!["position"] = Json("[7, 0, 7]");
            objects.RemoveAt(1);
            objects.RemoveAt(0);
            objects.Add(Json("""{ "type": "savePoint", "index": "mm:rest", "position": [9, 0, 9], "radius": 2 }"""));
        });
        string[] Keys() => [.. ((JsonArray)mod.GetJson(Chunk)!["objects"]!).Select(o => o!["index"]!.ToString())];
        Assert.Equal(["2", "mm:rest"], Keys());

        ModChanges.SetBack(mod, Chunk, "objects[1]");
        Assert.Equal(["1", "2", "mm:rest"], Keys());
        ModChanges.SetBack(mod, Chunk, "objects[0]");
        Assert.Equal(["0", "1", "2", "mm:rest"], Keys());
        // A field of an element, and then an element with all that's left of its changes.
        ModChanges.SetBack(mod, Chunk, "objects[2].radius");
        Assert.Equal(["objects[2].position", "objects[mm:rest]"], ModChanges.Of(mod, Chunk)!.Fields.Select(f => f.Path));
        ModChanges.SetBack(mod, Chunk, "objects[mm:rest]");
        ModChanges.SetBack(mod, Chunk, "objects[2]");
        Assert.Empty(mod.Records);

        // All the objects at once, and one that was the only one.
        mod.Change(Chunk, r => ((JsonArray)r["objects"]!).Clear());
        Assert.Equal(3, ModChanges.Of(mod, Chunk)!.Fields.Count);
        ModChanges.SetBack(mod, Chunk, "objects[1]");
        Assert.Equal(["1"], Keys());
        ModChanges.SetBack(mod, Chunk, "objects");
        Assert.Equal(["0", "1", "2"], Keys());
        Assert.Empty(mod.Records);
    }

    [Fact]
    public async Task ASessionKeepsThemUpAndSetsThemBackAsSteps()
    {
        var session = ModSession.New(_temp.Root, new PluginManifest("mm", "A mod", "1.0.0", ["aidyn"]));
        Assert.Empty(session.Changes);
        session.Create(Id("mm:flag/met"));
        session.Edit("Cheaper Flames", m => m.Change(Flames, r => (r["stamina"], r["range"]) = (7, 5)));
        Assert.Equal([Id("mm:flag/met"), Flames], session.Changes.Select(c => c.Id));
        Assert.Same(session.ChangeTo(Flames), session.ChangeTo(Flames));
        var flames = session.ChangeTo(Flames);

        // An edit elsewhere leaves what's known of it.
        session.Edit("The other flag", m => m.Change(Flag(2), r => r["label"] = "zwei"));
        Assert.Same(flames, session.ChangeTo(Flames));
        Assert.Equal(3, session.Changes.Count);

        var back = session.SetBack(Flames, "stamina");
        Assert.Equal(("Set back stamina of Flames (aidyn:spell/0x0303)", Flames), (back.What, Assert.Single(back.Records)));
        Assert.Equal(["range"], session.ChangeTo(Flames)!.Fields.Select(f => f.Path));
        Assert.Equal(10, (int?)session.Plugins.GetJson(Flames)!["stamina"]);
        session.Undo();
        Assert.Equal(["stamina", "range"], session.ChangeTo(Flames)!.Fields.Select(f => f.Path));
        session.Remove(Flames);
        Assert.Null(session.ChangeTo(Flames));
        Assert.True(await session.CatchUpAsync());
        Assert.Empty(ModSession.Browse(_temp.Root).Changes);
    }
}
