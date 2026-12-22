using System.Text;
using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>
/// The mod writer (docs/systems/mod-writer.md) over a small base: what it refuses, what it writes and where, the text it leaves alone, and how
/// it saves. Rom.Tests' <c>ModProjectSampleTests</c> makes the sample mod with it, and <c>ModProjectFuzzTests</c> edits the real records at random.
/// </summary>
public sealed class ModProjectTests : IDisposable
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
          { "id": "aidyn:shop/0", "shopkeeper": "aidyn:entity/0x0001", "stock": [{ "item": "aidyn:item/0x0701", "quantity": 1 }, { "item": "aidyn:item/0x0702", "quantity": 2 }] },
          { "id": "aidyn:script/0x0001", "number": 1, "mode": "Conversation", "nodes": [
            { "index": 0, "kind": "Menu", "text": "Well?", "links": [1, 2] },
            { "index": 1, "kind": "Line", "text": "Hm.", "links": [2] },
            { "index": 2, "kind": "Line", "text": "Bye.", "effect": { "op": "script.end" } }
          ] },
          { "id": "aidyn:chunk/0/I08", "mapSet": "aidyn:mapset/0", "row": 9, "column": 8, "terrain": "aidyn:terrain/1", "objects": [
            { "type": "savePoint", "index": 0, "position": [1, 0, 1], "radius": 1 }
          ] }
        ]
        """;

    private static readonly RecordId Flames = Id("aidyn:spell/0x0303"), TheScript = Script(0x0001), Shop = Id("aidyn:shop/0"), Chunk = Id("aidyn:chunk/0/I08");

    public ModProjectTests() => _temp.Add(BasePlugin.Folder, null, ("base.json", Records));

    public void Dispose() => _temp.Dispose();

    private static RecordId Id(string id) => RecordId.Parse(id);

    private static JsonObject Json(string json) => JsonNode.Parse(json)!.AsObject();

    private static PluginManifest Details(string id = "mm", params string[] dependencies) => new(id, "A mod", "1.0.0", ["aidyn", .. dependencies]);

    /// <summary>The base is <c>aidyn</c> in <c>aidyn.base</c>, as the importer writes it.</summary>
    private void Base() => _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");

    private ModProject New(params string[] dependencies)
    {
        Base();
        return ModProject.Create(_temp.Root, Details("mm", dependencies));
    }

    /// <summary>A mod, <c>mm</c>, with these files, open.</summary>
    private ModProject Open(params (string File, string Json)[] files)
    {
        Base();
        _temp.Add("mm", ["aidyn"], files);
        return ModProject.Open(_temp.Root, "mm");
    }

    private string Text(string file) => File.ReadAllText(Path.Combine(_temp.Root, "mm", file));

    private PluginSet Loaded()
    {
        var set = PluginSet.LoadInstalledWithProblems(_temp.Root);
        Assert.True(set.LoadProblems.Count == 0, string.Join('\n', set.LoadProblems));
        return set;
    }

    private static string Refused(Action action) => Assert.Throws<ModEditException>(action).Message;

    /// <summary>The patch a mod has for a record, saved and read back.</summary>
    private JsonObject Patch(ModProject mod, RecordId id)
    {
        mod.Save();
        var file = JsonNode.Parse(Text(Assert.Single(mod.FilesOf(id))), documentOptions: PluginJson.DocumentOptions)!;
        return (file as JsonArray ?? [file.DeepClone()]).Single(o => (string?)o!["patch"] == id.ToString())!.AsObject();
    }

    private static void Says(string expected, JsonNode? actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), actual), $"Expected {expected}\nGot {actual?.ToJsonString()}");

    // ---- Making a mod ----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("")]
    [InlineData("My Mod")]
    [InlineData("my-mod")]
    [InlineData("../mm")]
    [InlineData("aidyn")]
    [InlineData("aidyn.base")]
    [InlineData("con")]
    [InlineData("lpt1")]
    public void AnIdThatCantBeAModsIsRefused(string id)
    {
        Base();
        Refused(() => ModProject.Create(_temp.Root, Details(id)));
    }

    [Fact]
    public void AFolderThatCantBeAModsIsRefused()
    {
        Base();
        _temp.Add("taken", ["aidyn"]);
        Assert.Contains("already something", Refused(() => ModProject.Create(_temp.Root, Details("taken"))), StringComparison.Ordinal);
        // In another plugin's folder, or the base game's.
        Refused(() => ModProject.Create(Path.Combine(_temp.Root, "taken"), Details()));
        Refused(() => ModProject.Create(Path.Combine(_temp.Root, BasePlugin.Folder), Details()));
        Refused(() => ModProject.Create(Path.Combine(_temp.Root, BasePlugin.Folder, "records", "mm"), Details(), []));
        Assert.Contains("named for its ID", Refused(() => ModProject.Create(Path.Combine(_temp.Root, "other"), Details(), [])), StringComparison.Ordinal);
        // The base game's own, however it's asked for.
        Refused(() => ModProject.Open(_temp.Root, "aidyn"));
        Refused(() => ModProject.Open(Path.Combine(_temp.Root, BasePlugin.Folder), []));
        _temp.AddRaw("copy", """{ "id": "copy", "name": "x", "version": "1", "import": { "importer": 1, "rom": "x", "romVersion": "x" } }""");
        Refused(() => ModProject.Open(_temp.Root, "copy"));
        _temp.AddRaw("broken", "{ \"id\": ");
        Assert.Contains("plugin.json can't be read", Refused(() => ModProject.Open(_temp.Root, "broken")), StringComparison.Ordinal);
    }

    [Fact]
    public void AModsDetailsAreChecked()
    {
        Base();
        Assert.Contains("isn't installed", Refused(() => ModProject.Create(_temp.Root, Details("mm", "nowhere"))), StringComparison.Ordinal);
        Refused(() => ModProject.Create(_temp.Root, Details() with { Name = " " }));
        Refused(() => ModProject.Create(_temp.Root, Details("mm", "mm")));
        Refused(() => ModProject.Create(_temp.Root, Details() with { LoadAfter = ["No Such"] }));

        _temp.Add("user", ["mm"]);
        var mod = New();
        Assert.Contains("which needs it", Refused(() => mod.SetManifest(mod.Manifest with { Dependencies = ["aidyn", "user"] })), StringComparison.Ordinal);
        Assert.Contains("stays mm", Refused(() => mod.SetManifest(mod.Manifest with { Id = "nn" })), StringComparison.Ordinal);
    }

    [Fact]
    public void ANewModIsOnDiskOnlyOnceSaved()
    {
        var mod = New();
        mod.Set(Id("mm:flag/met"), Json("""{ "label": "Met" }"""));
        Assert.False(Directory.Exists(mod.Directory));
        Assert.Equal(["plugin.json", "records/flags.json"], mod.Save());
        Assert.Equal("{\n  \"id\": \"mm\",\n  \"name\": \"A mod\",\n  \"version\": \"1.0.0\",\n  \"dependencies\": [\"aidyn\"]\n}\n", Text("plugin.json"));
        Assert.Equal("[\n  { \"id\": \"mm:flag/met\", \"label\": \"Met\" }\n]\n", Text("records/flags.json"));
        Assert.Equal("Met", Loaded().Get<FlagRecord>(Id("mm:flag/met")).Label);
        Assert.Empty(mod.Save());
    }

    [Fact]
    public void TheManifestsOwnTextStays()
    {
        Base();
        _temp.Add("dep", ["aidyn"], ("r.json", """{ "id": "dep:flag/x", "label": "x" }"""));
        _temp.AddRaw("mm", "{\r\n\t// mine\r\n\t\"id\": \"mm\", \"name\": \"Old\", // the name\r\n\t\"version\": \"1\",\r\n\t\"homepage\": \"x\",\r\n}");
        var mod = ModProject.Open(_temp.Root, "mm");
        Assert.Contains("add it to the mod's dependencies", Refused(() => mod.Set(Id("dep:flag/x"), Json("""{ "label": "y" }"""))), StringComparison.Ordinal);
        mod.SetManifest(mod.Manifest with { Name = "New", Dependencies = ["dep"] });
        mod.Change(Id("dep:flag/x"), r => r["label"] = "y");
        mod.Save();
        Assert.Equal("{\r\n\t// mine\r\n\t\"id\": \"mm\", \"name\": \"New\", // the name\r\n\t\"version\": \"1\",\r\n\t\"homepage\": \"x\",\r\n\t\"dependencies\": [\"dep\"],\r\n}", Text("plugin.json"));
        Assert.Equal("y", Loaded().Get<FlagRecord>(Id("dep:flag/x")).Label);
        // A new file is laid out as the mod's others are.
        Assert.Equal("[\r\n\t{ \"patch\": \"dep:flag/x\", \"label\": \"y\" }\r\n]\r\n", Text("records/flags.json"));
    }

    /// <summary>Details with a field written twice load, by the last of them, but which is meant is the author's to say.</summary>
    [Fact]
    public void DetailsWithAFieldWrittenTwiceAreLeftToTheAuthor()
    {
        Base();
        const string twice = """{ "id": "mm", "name": "Old", "name": "Newer", "version": "1" }""";
        _temp.AddRaw("mm", twice);
        var mod = ModProject.Open(_temp.Root, "mm");
        var said = Refused(() => mod.SetManifest(mod.Manifest with { Version = "2" }));
        Assert.Contains("plugin.json", said, StringComparison.Ordinal);
        Assert.Contains("'name'", said, StringComparison.Ordinal);
        Assert.Equal(("1", null), (mod.Manifest.Version, mod.Undoable));
        Assert.Equal(twice, Text("plugin.json"));
    }

    /// <summary>A Lua file saved in Windows' old encoding isn't edited, as every accent in it would be lost, but it can be taken out or given another name.</summary>
    [Fact]
    public void ALuaFileThatIsntUtf8IsntEdited()
    {
        var mod = Open();
        var lua = Path.Combine(mod.Directory, "lua", "old.lua");
        var bytes = Encoding.Latin1.GetBytes("-- caf\u00E9\nfunction go() end\n");
        Directory.CreateDirectory(Path.GetDirectoryName(lua)!);
        File.WriteAllBytes(lua, bytes);
        mod.Refresh();
        var said = Refused(() => mod.SetLua("old.lua", mod.Lua("old.lua") + "x = 1\n"));
        Assert.Contains("lua/old.lua", said, StringComparison.Ordinal);
        Assert.Contains("line 1", said, StringComparison.Ordinal);
        Assert.Contains("save the file as UTF-8", said, StringComparison.Ordinal);
        Assert.Empty(mod.Unsaved);
        mod.SetLua("old.lua", null);
        mod.Undo();
        Assert.Empty(mod.Unsaved);
        Assert.Equal(bytes, File.ReadAllBytes(lua));
    }

    // ---- What's refused --------------------------------------------------------------------------------------------------

    [Fact]
    public void WhatCantBeSaidIsRefusedAndChangesNothing()
    {
        var mod = Open(("a.json", """{ "patch": "aidyn:flag/1", "label": "mine" }"""));
        void Not(string because, Action action) => Assert.Contains(because, Refused(action), StringComparison.Ordinal);

        Not("No plugin the mod needs has aidyn:flag/9", () => mod.Set(Id("aidyn:flag/9"), Json("""{ "label": "x" }""")));
        Not("not aidyn:flag/1", () => mod.Set(Id("aidyn:flag/1"), Json("""{ "id": "aidyn:flag/2", "label": "x" }""")));
        Not("not as a patch", () => mod.Set(Id("aidyn:flag/1"), Json("""{ "patch": "aidyn:flag/1", "label": "x" }""")));
        Not("change the chunk", () => mod.Set(Id("aidyn:mapobject/0/I08/0"), Json("{}")));
        Not("names an asset", () => mod.Set(Id("mm:scene/x"), Json("{}")));
        Not("only the record's definer numbers", () => mod.Change(TheScript, r => r["nodes"]!.AsArray().Add(Json("""{ "index": 3, "kind": "Line", "text": "x" }"""))));
        Not("in other's namespace", () => mod.Change(TheScript, r => r["nodes"]!.AsArray().Add(Json("""{ "index": "other:x", "kind": "Line", "text": "x" }"""))));
        Not("Two elements of nodes are keyed 1", () => mod.Change(TheScript, r => r["nodes"]!.AsArray().Add(Json("""{ "index": 1, "kind": "Line", "text": "x" }"""))));
        Not("has none", () => mod.Change(TheScript, r => r["nodes"]!.AsArray().Add(Json("""{ "kind": "Line", "text": "x" }"""))));
        foreach (var file in new[] { "quest.json", "lua/x.json", "records/../../x.json", "records/x.txt", "records/con.json", "C:/records/x.json", "records/.json", "records/a?.json" })
            Refused(() => mod.Set(Id("mm:flag/x"), Json("""{ "label": "x" }"""), file));
        foreach (var file in new[] { "../x.lua", "x.txt", "nul.lua", "" })
            Refused(() => mod.SetLua(file, "x"));
        Not("The mod has no mm:flag/x", () => mod.Change(Id("mm:flag/x"), _ => { }));
        Assert.Throws<ArgumentException>(() => mod.Set(Id("aidyn:flag/1"), new TerrainLike()));
        Assert.Empty(mod.Unsaved);
        Assert.Null(mod.Undoable);
    }

    private sealed record TerrainLike;

    /// <summary>A file that doesn't parse is the author's to put right, and what's in it isn't written a second time elsewhere.</summary>
    [Fact]
    public void AFileThatCantBeReadIsLeftAlone()
    {
        const string broken = "[ { \"id\": \"mm:flag/x\", \"label\": \"x\" }, { \"patch\": \"aidyn:flag/1\" \"label\": \"y\" } ]";
        var mod = Open(("broken.json", broken), ("twice.json", """[{ "id": "mm:flag/y", "label": "a", "label": "b" }, { "id": "mm:flag/z" }]"""));
        Assert.Contains("records/broken.json has mm:flag/x in it", Refused(() => mod.Set(Id("mm:flag/x"), Json("{}"))), StringComparison.Ordinal);
        Refused(() => mod.Set(Id("aidyn:flag/1"), Json("""{ "label": "z" }""")));
        Assert.Contains("records/twice.json has mm:flag/y", Refused(() => mod.Set(Id("mm:flag/y"), Json("{}"))), StringComparison.Ordinal);
        Refused(() => mod.Set(Id("mm:flag/new"), Json("{}"), "records/broken.json"));
        // Beside the object that can't be read, whose text stays.
        mod.Set(Id("mm:flag/z"), Json("""{ "label": "z" }"""));
        mod.Set(Id("mm:flag/new"), Json("{}"));
        mod.Save();
        Assert.Equal(broken, Text("records/broken.json"));
        Assert.Equal("""[{ "id": "mm:flag/y", "label": "a", "label": "b" }, { "id": "mm:flag/z", "label": "z" }, { "id": "mm:flag/new" }]""", Text("records/twice.json"));
    }

    // ---- The smallest patch ----------------------------------------------------------------------------------------------

    [Fact]
    public void APatchSaysOnlyWhatDiffers()
    {
        var mod = New();
        Assert.False(mod.Set(Flames, mod.GetJson(Flames)!).Changed);
        Assert.True(mod.Change(Flames, r => r["stamina"] = 7).Changed);
        Says("""{ "patch": "aidyn:spell/0x0303", "stamina": 7 }""", Patch(mod, Flames));
        mod.Change(Flames, r => r.Remove("range"));
        Says("""{ "patch": "aidyn:spell/0x0303", "stamina": 7, "range": null }""", Patch(mod, Flames));
        // 0 where the base has nothing is nothing, and so is an empty list.
        Assert.False(mod.Change(Flames, r => r["wizard"] = 0).Changed);
        Assert.False(mod.Change(Chunk, r => r["shows"] = new JsonArray()).Changed);
        // Back, a field at a time, and the patch goes with its file.
        mod.Change(Flames, r => r["stamina"] = 10);
        mod.Change(Flames, r => r["range"] = 4.0);
        Assert.Empty(mod.FilesOf(Flames));
        mod.Save();
        Assert.False(File.Exists(Path.Combine(mod.Directory, "records", "spells.json")));
    }

    /// <summary>
    /// 7.0 is 7, but it isn't read as a whole number, so where the game wants one the loader refuses it: it's changed to 7 as any other mistake is. Where a fraction
    /// can go, the two are the same.
    /// </summary>
    [Theory]
    [InlineData("7.0", "7")]
    [InlineData("7e0", "7")]
    [InlineData("0.0", null)]
    [InlineData("10.0", "10")]
    public void AWholeNumberSpeltAsAFractionCanBePutRight(string spelt, string? right)
    {
        var mod = Open(("a.json", $$"""{ "patch": "aidyn:spell/0x0303", "stamina": {{spelt}}, "range": 5 }"""),
            ("b.json", $$"""{ "id": "mm:spell/s", "name": "S", "stamina": {{spelt}}, "range": 5 }"""),
            ("c.json", $$"""{ "id": "mm:item/i", "name": "I", "weapon": { "damage": {{spelt}} } }"""));
        Assert.Contains(PluginSet.LoadInstalledWithProblems(_temp.Root).Validate().Problems, p => p.Record == Flames);
        // Handed over as it is, it's no change.
        Assert.False(mod.Set(Flames, mod.GetJson(Flames)!).Changed);
        // As the form does it.
        foreach (var id in new[] { Flames, Spell })
            Assert.True(mod.Change(id, r => FormEdits.Set(r, FieldType.Of(typeof(SpellRecord)), FieldPath.Root.Field("stamina"), right is null ? null : JsonNode.Parse(right))).Changed);
        Assert.True(mod.Change(Id("mm:item/i"), r => r["weapon"]!["damage"] = JsonNode.Parse(right ?? "0")).Changed);
        mod.Save();
        Assert.Equal(right switch { "7" => """{ "patch": "aidyn:spell/0x0303", "stamina": 7, "range": 5 }""", _ => right is null
            ? """{ "patch": "aidyn:spell/0x0303", "stamina": null, "range": 5 }""" : """{ "patch": "aidyn:spell/0x0303", "range": 5 }""" }, Text("records/a.json"));
        Assert.DoesNotContain(Loaded().Validate().Problems, p => p.Message.Contains("Int32", StringComparison.Ordinal));
    }

    [Fact]
    public void AKeyedListsElementsAreSaidOneByOne()
    {
        var mod = New();
        mod.Change(TheScript, r =>
        {
            var nodes = r["nodes"]!.AsArray();
            nodes[0]!["links"]!.AsArray().Add("mm:ask");
            nodes[2]!["effect"] = Json("""{ "op": "flag.set", "flag": "aidyn:flag/1" }""");
            nodes.RemoveAt(1);
            nodes.Insert(0, Json("""{ "index": "mm:ask", "kind": "Line", "text": "Any work?", "links": [2] }"""));
        });
        Says("""
            { "patch": "aidyn:script/0x0001", "nodes": [
              { "index": "mm:ask", "kind": "Line", "text": "Any work?", "links": [2] },
              { "index": 0, "links": { "$append": ["mm:ask"] } },
              { "index": 2, "effect": { "op": "flag.set", "flag": "aidyn:flag/1" } },
              { "index": 1, "$remove": true }
            ] }
            """, Patch(mod, TheScript));
        // The mod's own element changed where it's written, and the removed one put back.
        mod.Change(TheScript, r =>
        {
            var nodes = r["nodes"]!.AsArray();
            nodes.Single(n => n!["index"]!.ToString() == "mm:ask")!["text"] = "Any work at all?";
            nodes.Add(mod.GetJsonBeneath(TheScript)!["nodes"]![1]!.DeepClone());
        });
        var patch = Patch(mod, TheScript);
        Assert.Equal(["mm:ask", "0", "2"], patch["nodes"]!.AsArray().Select(n => n!["index"]!.ToString()));
        Assert.Equal("Any work at all?", (string?)patch["nodes"]![0]!["text"]);
    }

    /// <summary>A keyed list's own order can't be patched, which the caller is told.</summary>
    [Fact]
    public void AKeyedListsOrderIsntKept()
    {
        var mod = New();
        var edit = mod.Change(Shop, r => r["stock"]!.AsArray().Insert(0, Json("""{ "item": "aidyn:item/0x0703", "quantity": 1 }""")));
        Assert.Equal(["stock"], edit.OrderNotKept);
        Assert.Empty(mod.Change(Shop, r => r["stock"]![0]!["quantity"] = 5).OrderNotKept);
        // In the mod's own record it's the list as it's written.
        mod.Set(Id("mm:shop/a"), Json("""{ "shopkeeper": "mm:entity/a", "stock": [{ "item": "aidyn:item/0x0701" }, { "item": "aidyn:item/0x0702" }] }"""));
        Assert.True(mod.Set(Id("mm:shop/a"), Json("""{ "shopkeeper": "mm:entity/a", "stock": [{ "item": "aidyn:item/0x0702" }, { "item": "aidyn:item/0x0701" }] }""")) is { Changed: true, OrderNotKept: [] });
        Assert.Equal("aidyn:item/0x0702", (string?)mod.GetJson(Id("mm:shop/a"))!["stock"]![0]!["item"]);
    }

    private static JsonObject Effect(string handler) => new() { ["type"] = "lua", ["script"] = "mm", ["handler"] = handler };

    [Fact]
    public void APlainListIsSaidInOperations()
    {
        void Case(string operations, Action<JsonArray> change)
        {
            var mod = New();
            mod.Change(Flames, r => change(r["effects"]!.AsArray()));
            Says(operations, Patch(mod, Flames)["effects"]);
            Directory.Delete(mod.Directory, recursive: true);
        }
        var x = Effect("x").ToJsonString();
        Case($$"""{ "$append": [{{x}}] }""", e => e.Add(Effect("x")));
        Case($$"""{ "$prepend": [{{x}}] }""", e => e.Insert(0, Effect("x")));
        Case($$"""{ "$after": { "0": [{{x}}] } }""", e => e.Insert(1, Effect("x")));
        Case("""{ "$remove": [0, 2] }""", e => { e.RemoveAt(2); e.RemoveAt(0); });
        Case($$"""{ "$remove": [1], "$after": { "1": [{{x}}] } }""", e => e[1] = Effect("x"));
        Case("""{ "$remove": [0, 1, 2] }""", e => e.Clear());
        // An element changed is one taken out and another in its place.
        Case("""{ "$remove": [2], "$after": { "2": [{ "type": "lua", "script": "c", "handler": "new" }] } }""", e => e[2]!["handler"] = "new");
        // One moved is a list in another order, which no operation says.
        Case(new JsonArray([.. new[] { 1, 2, 0 }.Select(i => JsonNode.Parse(Records)![2]!["effects"]![i]!.DeepClone())]).ToJsonString(), e => { var first = e[0]!.DeepClone(); e.RemoveAt(0); e.Add(first); });
    }

    [Fact]
    public void TheAuthorsOwnOperationsAreEditedWhereTheyAre()
    {
        var mod = Open(("f.json", """
            { "patch": "aidyn:spell/0x0303", "effects": {
                "$before": { "1": [{ "type": "lua", "script": "mm", "handler": "x" }] }, // before the second
                "$append": [{ "type": "lua", "script": "mm", "handler": "y" }]
            } }
            """));
        mod.Change(Flames, r => r["effects"]![1]!["handler"] = "z");
        mod.Change(Flames, r => r["effects"]!.AsArray().Add(Effect("last")));
        mod.Change(Flames, r => r["effects"]!.AsArray().RemoveAt(2));
        mod.Save();
        Assert.Equal("""
            { "patch": "aidyn:spell/0x0303", "effects": {
                "$before": { "1": [{ "type": "lua", "script": "mm", "handler": "z" }] }, // before the second
                "$append": [{ "type": "lua", "script": "mm", "handler": "y" }, { "type": "lua", "script": "mm", "handler": "last" }],
                "$remove": [1]
            } }
            """, Text("records/f.json"));
        // An array the author wrote stays one.
        File.WriteAllText(Path.Combine(mod.Directory, "records", "f.json"), """{ "patch": "aidyn:spell/0x0303", "effects": [{ "type": "lua", "script": "mm", "handler": "x" }] }""");
        Assert.Empty(mod.Refresh());
        mod.Change(Flames, r => r["effects"]!.AsArray().Add(Effect("y")));
        Assert.Equal(2, Patch(mod, Flames)["effects"]!.AsArray().Count);
    }

    /// <summary>What a plugin the mod needs added to a list by an operation has no anchor, so only the whole list can take it out.</summary>
    [Fact]
    public void AnElementThePluginBeneathAddedIsOutOfReach()
    {
        _temp.Mod("dep", """{ "patch": "aidyn:spell/0x0303", "effects": { "$after": { "0": [{ "type": "lua", "script": "dep", "handler": "d" }] } } }""");
        var mod = New("dep");
        mod.Change(Flames, r => r["effects"]!.AsArray().Insert(2, Effect("x")));
        Says("""{ "$after": { "0": [{ "type": "lua", "script": "mm", "handler": "x" }] } }""", Patch(mod, Flames)["effects"]);
        mod.Change(Flames, r => r["effects"]!.AsArray().RemoveAt(1));
        Assert.Equal(4, Patch(mod, Flames)["effects"]!.AsArray().Count);
        Assert.Equal(["b", "d", "x"], Loaded().GetJson(Flames)!["effects"]!.AsArray().Select(e => (string?)e!["handler"]).OfType<string>().Order());
    }

    /// <summary>An object of another kind is written whole, as the old kind's fields mean nothing to it.</summary>
    [Fact]
    public void AnObjectOfAnotherKindIsWrittenWhole()
    {
        var mod = New();
        mod.Change(Chunk, r => r["objects"]![0] = Json("""{ "type": "wanderNode", "index": 0, "position": [1, 0, 1], "wanderRadius": 2 }"""));
        Says("""[{ "type": "wanderNode", "index": 0, "position": [1, 0, 1], "wanderRadius": 2 }]""", Patch(mod, Chunk)["objects"]);
    }

    /// <summary>A mod that writes a record in two places has each thing changed where it's said.</summary>
    [Fact]
    public void ARecordWrittenInTwoPlacesIsChangedInBoth()
    {
        const string person = """
            // The person.
            { "patch": "aidyn:chunk/0/I08", "music": "aidyn:sequence/0x0001",
              "objects": [{ "type": "savePoint", "index": "mm:a", "position": [1, 0, 1], "radius": 1 }] }
            """;
        const string post = """
            // The post.
            { "patch": "aidyn:chunk/0/I08", "music": "aidyn:sequence/0x0002",
              "objects": [{ "type": "savePoint", "index": "mm:b", "position": [2, 0, 2], "radius": 2 }] }
            """;
        var mod = Open(("1.json", person), ("2.json", post));
        JsonNode Object(JsonObject r, string key) => r["objects"]!.AsArray().Single(o => o!["index"]!.ToString() == key)!;
        mod.Change(Chunk, r => Object(r, "mm:a")["radius"] = 3);
        Assert.Equal(["records/1.json"], mod.Save());
        Assert.Equal(person.Replace("\"radius\": 1", "\"radius\": 3", StringComparison.Ordinal), Text("records/1.json"));

        // The last to set a value has the say, and what neither says goes in the last.
        mod.Change(Chunk, r => { r["music"] = "aidyn:sequence/0x0003"; r["extended"] = true; });
        Assert.Equal(["records/2.json"], mod.Save());
        Assert.Contains("\"music\": \"aidyn:sequence/0x0003\"", Text("records/2.json"), StringComparison.Ordinal);
        Assert.Contains("\"extended\": true", Text("records/2.json"), StringComparison.Ordinal);
        // Back to the base's, it's out of both.
        mod.Change(Chunk, r => r.Remove("music"));
        Assert.Equal(["records/1.json", "records/2.json"], mod.Save());
        Assert.False(Loaded().GetJson(Chunk)!.ContainsKey("music"));
        Assert.DoesNotContain("music", Text("records/1.json") + Text("records/2.json"), StringComparison.Ordinal);
        Assert.Contains("// The post.", Text("records/2.json"), StringComparison.Ordinal);
    }

    // ---- What it's measured over -----------------------------------------------------------------------------------------

    /// <summary>
    /// An edit is measured over what the mod needs, so that it holds for a player without the other mods, and what they do to the same fields can be found out.
    /// </summary>
    [Fact]
    public void AnotherModsChangesArentBuiltOn()
    {
        _temp.Mod("early", """{ "patch": "aidyn:spell/0x0303", "stamina": 7, "range": 9, "effects": { "$append": [{ "type": "lua", "script": "e", "handler": "e" }] } }""");
        _temp.Mod("zlate", """{ "patch": "aidyn:spell/0x0303", "stamina": 3, "name": "Late" }""");
        var mod = New();
        Assert.Equal(10, mod.TryGet<SpellRecord>(Flames)!.Stamina);
        mod.Change(Flames, r =>
        {
            r["stamina"] = 7;
            r["range"] = 5;
            r["effects"]!.AsArray().Add(Effect("x"));
        });
        // 7, though a mod that loads first has it 7 already.
        Assert.Equal(7, (int)Patch(mod, Flames)["stamina"]!);
        var contested = mod.Contested(Flames);
        Assert.Equal(["range: early, mm", "stamina: early, mm, zlate"], contested.Select(c => $"{c.Path}: {string.Join(", ", c.Plugins)}"));
        Assert.Equal("zlate", contested[1].Winner);
        Assert.Equal(3, (int)Loaded().GetJson(Flames)!["stamina"]!);

        // A mod it needs is what it's measured over, and isn't against it.
        mod.SetManifest(mod.Manifest with { Dependencies = ["aidyn", "early"] });
        Assert.Equal(7, (int)mod.GetJsonBeneath(Flames)!["stamina"]!);
        Assert.Equal(["stamina"], mod.Contested(Flames).Select(c => c.Path));
    }

    [Fact]
    public void ALaterModsPatchToTheModsOwnRecordIsFound()
    {
        _temp.Add("zlate", ["mm"], ("a.json", """{ "patch": "mm:script/a", "nodes": [{ "index": 0, "text": "Theirs" }] }"""));
        var mod = New();
        mod.Set(Id("mm:script/a"), Json("""{ "number": 0, "mode": "Conversation", "nodes": [{ "index": 0, "kind": "Line", "text": "Mine" }] }"""));
        var contest = Assert.Single(mod.Contested(Id("mm:script/a")));
        Assert.Equal(("nodes[0].text", "zlate"), (contest.Path, contest.Winner));
    }

    // ---- As its class ----------------------------------------------------------------------------------------------------

    [Fact]
    public void ARecordIsHandedOverAsItsClass()
    {
        // Numbers a float doesn't hold, a 0 and a field the class lacks, all the author's.
        var mod = Open(("f.json", """{ "patch": "aidyn:chunk/0/I08", "extra": 1, "row": 9, "objects": [{ "type": "savePoint", "index": "mm:a", "position": [0.123456789012, 0.0, 1e1], "radius": 1 }] }"""));
        var chunk = mod.TryGet<ChunkRecord>(Chunk)!;
        Assert.Equal([0, 1], chunk.Objects.Select(o => o.Index));
        Assert.False(mod.Set(Chunk, chunk).Changed);
        mod.Set(Chunk, chunk with { Extended = true, Objects = [chunk.Objects[0], chunk.Objects[1] with { Radius = 2 }] });
        mod.Save();
        Assert.Equal("""{ "patch": "aidyn:chunk/0/I08", "extra": 1, "row": 9, "extended": true, "objects": [{ "type": "savePoint", "index": "mm:a", "position": [0.123456789012, 0.0, 1e1], "radius": 2 }] }""",
            Text("records/f.json"));
        // A new one has no name to go by.
        Refused(() => mod.Set(Chunk, chunk with { Objects = [.. chunk.Objects, chunk.Objects[0] with { Index = 2 }] }));
    }

    // ---- The author's text -----------------------------------------------------------------------------------------------

    private const string Quest = """
        // The quest.
        [
          // Its flags.
          { "id": "mm:flag/a", "label": "A" }, // the first
          { "label": "B", "id": "mm:flag/b", /* why */ "journal": "mm:journal/b" },

          // A spell.
          {
            "id": "mm:spell/s",
            "name":   "S", // its name
            // What it costs.
            "stamina": 3,
            "effects": [
              // Burns.
              { "type": "lua", "script": "mm", "handler": "x" }, // now
              { "type": "lua", "script": "mm", "handler": "y" }
            ]
          },

          { "id": "mm:flag/c" }
        ] // the end
        """;

    private static readonly RecordId A = Id("mm:flag/a"), B = Id("mm:flag/b"), C = Id("mm:flag/c"), Spell = Id("mm:spell/s");

    /// <summary>Each change to the quest's file, and what its text becomes: the parts to find in it, and what they're replaced with.</summary>
    public static TheoryData<string, Action<ModProject>, string[]> TextChanges => new()
    {
        { "a value", m => m.Change(B, r => r["label"] = "Bee"), ["\"B\"", "\"Bee\""] },
        { "a field's value among comments", m => m.Change(Spell, r => r["stamina"] = 4), ["3,", "4,"] },
        { "a new field in a line", m => m.Change(A, r => r["journal"] = "mm:journal/a"), ["\"label\": \"A\"", "\"label\": \"A\", \"journal\": \"mm:journal/a\""] },
        { "a new field on a line of its own", m => m.Set(Spell, With(m.GetJson(Spell)!, "range", 2, after: "stamina")), ["3,", "3,\n    \"range\": 2,"] },
        { "a new last field", m => m.Change(Spell, r => r["wear"] = "x"), ["\"y\" }\n    ]", "\"y\" }\n    ],\n    \"wear\": \"x\""] },
        { "a field out of a line", m => m.Change(B, r => r.Remove("journal")), [", /* why */ \"journal\": \"mm:journal/b\"", " /* why */"] },
        { "a field's line out, and its comment above left", m => m.Change(Spell, r => r.Remove("stamina")), ["    \"stamina\": 3,\n", ""] },
        { "a field's line out with the comment on it", m => m.Change(Spell, r => r.Remove("name")), ["    \"name\":   \"S\", // its name\n", ""] },
        { "the last element out", m => m.Change(Spell, r => r["effects"]!.AsArray().RemoveAt(1)), ["\"x\" }, // now\n      { \"type\": \"lua\", \"script\": \"mm\", \"handler\": \"y\" }", "\"x\" } // now"] },
        { "the first element out", m => m.Change(Spell, r => r["effects"]!.AsArray().RemoveAt(0)), ["      { \"type\": \"lua\", \"script\": \"mm\", \"handler\": \"x\" }, // now\n", ""] },
        { "an element after one with a comment", m => m.Change(Spell, r => r["effects"]!.AsArray().Insert(1, Effect("z"))), ["// now\n", "// now\n      { \"type\": \"lua\", \"script\": \"mm\", \"handler\": \"z\" },\n"] },
        { "an element first", m => m.Change(Spell, r => r["effects"]!.AsArray().Insert(0, Effect("z"))), ["[\n      // Burns.", "[\n      { \"type\": \"lua\", \"script\": \"mm\", \"handler\": \"z\" },\n      // Burns."] },
        { "every element out", m => m.Change(Spell, r => r["effects"] = new JsonArray()), ["      { \"type\": \"lua\", \"script\": \"mm\", \"handler\": \"x\" }, // now\n      { \"type\": \"lua\", \"script\": \"mm\", \"handler\": \"y\" }\n", "", "3,\n", "3\n"] },
        { "a record out", m => m.Remove(A), ["  { \"id\": \"mm:flag/a\", \"label\": \"A\" }, // the first\n", ""] },
        { "the last record out, with one of the blank lines it's between", m => m.Remove(C), [",\n\n  { \"id\": \"mm:flag/c\" }", ""] },
        { "a record more", m => m.Set(Id("mm:flag/d"), Json("{}")), ["\"mm:flag/c\" }", "\"mm:flag/c\" },\n  { \"id\": \"mm:flag/d\" }"] },
        { "elements in another order, with their comments", m => m.Change(Spell, r => Swap(r["effects"]!.AsArray())), [
            "      // Burns.\n      { \"type\": \"lua\", \"script\": \"mm\", \"handler\": \"x\" }, // now\n      { \"type\": \"lua\", \"script\": \"mm\", \"handler\": \"y\" }\n",
            "      { \"type\": \"lua\", \"script\": \"mm\", \"handler\": \"y\" },\n      // Burns.\n      { \"type\": \"lua\", \"script\": \"mm\", \"handler\": \"x\" } // now\n"] },
    };

    private static JsonObject With(JsonObject o, string field, JsonNode value, string after)
    {
        o.Insert(o.IndexOf(after) + 1, field, value);
        return o;
    }

    private static void Swap(JsonArray list)
    {
        var first = list[0]!.DeepClone();
        list.RemoveAt(0);
        list.Add(first);
    }

    [Theory]
    [MemberData(nameof(TextChanges))]
    public void OnlyTheTextOfWhatChangedIsRewritten(string what, Action<ModProject> change, string[] replaced)
    {
        Assert.NotEmpty(what);
        foreach (var newLine in new[] { "\n", "\r\n" })
        {
            foreach (var mark in new[] { "", "\uFEFF" })
            {
                var text = Quest.ReplaceLineEndings("\n");
                var mod = Open(("quest.json", mark + text.ReplaceLineEndings(newLine)));
                change(mod);
                Assert.Equal(["records/quest.json"], mod.Save());
                var now = Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(mod.Directory, "records", "quest.json")));
                Assert.Equal(mark.Length > 0, now.StartsWith('\uFEFF'));
                if (newLine == "\r\n")
                    Assert.DoesNotContain('\n', now.Replace("\r\n", "", StringComparison.Ordinal));
                if (what == "every element out")
                {
                    // Not a splice of one place: every comment is still there.
                    foreach (var comment in new[] { "// The quest.", "// Its flags.", "// the first", "/* why */", "// A spell.", "// its name", "// What it costs.", "// the end" })
                        Assert.Contains(comment, now, StringComparison.Ordinal);
                }
                else
                {
                    var expected = text;
                    for (var i = 0; i < replaced.Length; i += 2)
                    {
                        Assert.Equal(2, expected.Split(replaced[i]).Length);
                        expected = expected.Replace(replaced[i], replaced[i + 1], StringComparison.Ordinal);
                    }
                    Assert.Equal(mark + expected, now.ReplaceLineEndings("\n"));
                }
                Assert.Empty(PluginSet.LoadInstalledWithProblems(_temp.Root).LoadProblems);
                Directory.Delete(mod.Directory, recursive: true);
            }
        }
    }

    [Fact]
    public void AnElementMovedKeepsTheCommentsInIt()
    {
        var mod = Open(("f.json", """{ "id": "mm:spell/s", "effects": [{ /* one */ "type": "lua", "script": "mm", "handler": "x" }, { /* two */ "type": "lua", "script": "mm", "handler": "y" }] }"""));
        mod.Change(Spell, r => Swap(r["effects"]!.AsArray()));
        mod.Save();
        Assert.Equal("""{ "id": "mm:spell/s", "effects": [{ /* two */ "type": "lua", "script": "mm", "handler": "y" }, { /* one */ "type": "lua", "script": "mm", "handler": "x" }] }""", Text("records/f.json"));
    }

    [Fact]
    public void TabsAndTrailingCommasAndAnotherIndentAreKeptTo()
    {
        var mod = Open(("f.json", "[\n\t{\n\t\t\"id\": \"mm:flag/a\",\n\t\t\"label\": \"A\",\n\t},\n]\n"));
        mod.Change(A, r => r["journal"] = "mm:journal/a");
        mod.Set(B, Json("{}"));
        mod.Save();
        Assert.Equal("[\n\t{\n\t\t\"id\": \"mm:flag/a\",\n\t\t\"label\": \"A\",\n\t\t\"journal\": \"mm:journal/a\",\n\t},\n\t{ \"id\": \"mm:flag/b\" },\n]\n", Text("records/f.json"));
        mod.Change(A, r => { r.Remove("journal"); r.Remove("label"); });
        mod.Remove(B);
        mod.Save();
        Assert.Equal("[\n\t{\n\t\t\"id\": \"mm:flag/a\",\n\t},\n]\n", Text("records/f.json"));
    }

    // ---- Where it goes ---------------------------------------------------------------------------------------------------

    [Fact]
    public void ANewObjectGoesWhereItsSaidOrWhereItsKindIs()
    {
        var mod = Open(("quest.json", "[\n  { \"id\": \"mm:flag/a\" }\n]\n"), ("one.json", "// Alone.\n{ \"id\": \"mm:item/x\", \"name\": \"X\" }\n"), ("journal.json", "{ \"id\": \"mm:loot/a\" }"));
        // Beside the others of its type; in a file of its own for a type with a file each; by its type; not in a file that's another object's alone.
        mod.Set(B, Json("{}"));
        mod.Set(Id("mm:script/talk"), Json("""{ "number": 0, "mode": "Conversation", "nodes": [{ "index": 0, "kind": "Line", "text": "Hi.", "effect": { "op": "script.end" } }] }"""));
        mod.Set(Id("mm:script/con"), Json("""{ "number": 0, "mode": "Conversation", "nodes": [] }"""));
        mod.Change(Chunk, r => r["row"] = 3);
        mod.Change(Flames, r => r["stamina"] = 3);
        mod.Set(Id("mm:journal/a"), Json("""{ "text": "x" }"""));
        // Where it's said, in a file named in another case than the mod has, and after an object that was alone.
        mod.Set(Id("mm:flag/c"), Json("{}"), "records/ONE.json");
        string File(string id) => Assert.Single(mod.FilesOf(Id(id)));
        Assert.Equal("records/quest.json", File("mm:flag/b"));
        Assert.Equal("records/scripts/talk.json", File("mm:script/talk"));
        Assert.Equal("records/scripts/con_.json", File("mm:script/con"));
        Assert.Equal("records/chunks/0/I08.json", File("aidyn:chunk/0/I08"));
        Assert.Equal("records/spells.json", File("aidyn:spell/0x0303"));
        Assert.Equal("records/journal_2.json", File("mm:journal/a"));
        Assert.Equal("records/one.json", File("mm:flag/c"));
        // One that's there stays where it is.
        mod.Set(B, Json("""{ "label": "b" }"""), "records/elsewhere.json");
        Assert.Equal("records/quest.json", File("mm:flag/b"));
        mod.Save();
        Assert.Equal("// Alone.\n[\n{ \"id\": \"mm:item/x\", \"name\": \"X\" },\n  { \"id\": \"mm:flag/c\" }\n]\n", Text("records/one.json"));
        Assert.Equal("{\n  \"id\": \"mm:script/con\",\n  \"number\": 0,\n  \"mode\": \"Conversation\",\n  \"nodes\": []\n}\n", Text("records/scripts/con_.json"));
        Loaded();
    }

    [Fact]
    public void RemovingARecordTakesItsPatchesAndItsFile()
    {
        var mod = Open(("a.json", """{ "id": "mm:flag/a", "label": "A" }"""), ("b.json", """// Mine."""  + "\n" + """{ "patch": "mm:flag/a", "label": "B" }"""),
            ("c.json", """[{ "patch": "aidyn:flag/1", "label": "x" }, { "patch": "aidyn:flag/1", "labels": { "$append": 1 } }]"""));
        Assert.Equal("B", (string?)mod.GetJson(A)!["label"]);
        Assert.True(mod.Remove(A));
        Assert.False(mod.Remove(A));
        Assert.False(mod.Contains(A));
        Assert.True(mod.Remove(Id("aidyn:flag/1")));
        mod.Save();
        Assert.False(File.Exists(Path.Combine(mod.Directory, "records", "a.json")));
        Assert.False(File.Exists(Path.Combine(mod.Directory, "records", "c.json")));
        Assert.Equal("// Mine.\n[]", Text("records/b.json"));
        Loaded();
    }

    // ---- Saving ----------------------------------------------------------------------------------------------------------

    [Fact]
    public void AFileChangedSinceItWasReadIsntWrittenOver()
    {
        var mod = Open(("a.json", """{ "id": "mm:flag/a", "label": "A" }"""), ("b.json", """{ "id": "mm:flag/b", "label": "B" }"""));
        var (a, b) = (Path.Combine(mod.Directory, "records", "a.json"), Path.Combine(mod.Directory, "records", "b.json"));
        mod.Change(A, r => r["label"] = "edited");
        mod.Change(B, r => r["label"] = "edited");
        File.WriteAllText(a, """{ "id": "mm:flag/a", "label": "by hand" }""");
        var refused = Assert.Throws<ModEditException>(() => mod.Save());
        Assert.Equal(["records/a.json"], refused.ChangedOnDisk);
        Assert.Contains("by hand", File.ReadAllText(a), StringComparison.Ordinal);
        Assert.Contains("\"B\"", File.ReadAllText(b), StringComparison.Ordinal);
        // The author chooses: both are there until they do.
        Assert.Equal(["records/a.json"], mod.Refresh());
        Assert.Equal("edited", (string?)mod.GetJson(A)!["label"]);
        mod.Reload();
        Assert.Equal("by hand", (string?)mod.GetJson(A)!["label"]);
        Assert.Empty(mod.Unsaved);
        Assert.Null(mod.Undoable);

        // One with no edits in it is just read again, and a new one, and one that's gone.
        mod.Change(A, r => r["label"] = "edited");
        File.WriteAllText(b, """{ "id": "mm:flag/b", "label": "by hand" }""");
        File.WriteAllText(Path.Combine(mod.Directory, "records", "c.json"), """{ "id": "mm:flag/c" }""");
        Assert.Empty(mod.Refresh());
        Assert.Equal(("by hand", true), ((string?)mod.GetJson(B)!["label"], mod.Contains(C)));
        Assert.Equal(["records/a.json"], mod.Save());
        // A file the mod is to add, that someone has added meanwhile, is theirs.
        mod.Set(Flames, With(mod.GetJson(Flames)!, "wear", "x", "stamina"), "records/new.json");
        File.WriteAllText(Path.Combine(mod.Directory, "records", "new.json"), "{}");
        Assert.Throws<ModEditException>(() => mod.Save());
        Assert.Equal("{}", Text("records/new.json"));
    }

    [Fact]
    public void ASaveThatFailsLeavesEveryFileAsItWas()
    {
        var mod = Open(("a.json", """{ "id": "mm:flag/a", "label": "A" }"""), ("b.json", """{ "id": "mm:flag/b", "label": "B" }"""));
        mod.Change(A, r => r["label"] = "edited");
        mod.Change(B, r => r["label"] = "edited");
        mod.Set(Id("mm:script/new"), Json("""{ "number": 0, "mode": "Conversation", "nodes": [] }"""));
        // What's to be a folder is a file: nothing can be written in it, whatever the system.
        var scripts = Path.Combine(mod.Directory, "records", "scripts");
        File.WriteAllText(scripts, "");
        Assert.StartsWith("Nothing was saved", Refused(() => mod.Save()), StringComparison.Ordinal);
        Assert.Equal(("""{ "id": "mm:flag/a", "label": "A" }""", """{ "id": "mm:flag/b", "label": "B" }"""), (Text("records/a.json"), Text("records/b.json")));
        Assert.Equal(["a.json", "b.json", "scripts"], Directory.EnumerateFileSystemEntries(Path.Combine(mod.Directory, "records")).Select(Path.GetFileName).Order());

        // A file that can't be replaced, after one that was.
        File.Delete(scripts);
        if (OperatingSystem.IsWindows())
        {
            using (new FileStream(Path.Combine(mod.Directory, "records", "b.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.StartsWith("Nothing was saved", Refused(() => mod.Save()), StringComparison.Ordinal);
            Assert.Equal("""{ "id": "mm:flag/a", "label": "A" }""", Text("records/a.json"));
            Assert.Equal(["a.json", "b.json"], Directory.EnumerateFileSystemEntries(Path.Combine(mod.Directory, "records")).Select(Path.GetFileName).Order());
        }
        // The edits are still there to save.
        Assert.Equal(3, mod.Save().Count);
        Assert.Equal("edited", Loaded().Get<FlagRecord>(B).Label);
    }

    [Fact]
    public void EditsAreUndoneAStepAtATime()
    {
        var mod = Open(("a.json", """{ "id": "mm:flag/a", "label": "A" } // mine"""));
        mod.Change(A, r => r["label"] = "B");
        mod.Together("Add a quest", () =>
        {
            mod.Set(B, Json("{}"));
            mod.Change(A, r => r["journal"] = "mm:journal/a");
            mod.SetLua("a/b.lua", "x = 1\n");
        });
        Assert.Equal(("Add a quest", null), (mod.Undoable, mod.Redoable));
        // One that fails partway is none.
        Refused(() => mod.Together("Fail", () =>
        {
            mod.Remove(A);
            mod.Set(Id("aidyn:flag/9"), Json("{}"));
        }));
        Assert.True(mod.Contains(A));
        Assert.Equal("Add a quest", mod.Undoable);
        mod.Save();
        Assert.Equal("x = 1\n", mod.Lua("a/b.lua"));

        // Undone after a save, it's saved as it was.
        Assert.True(mod.Undo());
        Assert.Equal((false, "Change mm:flag/a", "Add a quest"), (mod.Contains(B), mod.Undoable, mod.Redoable));
        Assert.Null(mod.Lua("a/b.lua"));
        mod.Save();
        Assert.False(File.Exists(Path.Combine(mod.Directory, "lua", "a", "b.lua")));
        Assert.True(mod.Redo());
        Assert.False(mod.Redo());
        Assert.True(mod.Undo() && mod.Undo());
        Assert.False(mod.Undo());
        mod.Save();
        Assert.Equal("""{ "id": "mm:flag/a", "label": "A" } // mine""", Text("records/a.json"));
        // Another edit, and what was undone is gone.
        mod.Change(A, r => r["label"] = "C");
        Assert.Null(mod.Redoable);
    }

    /// <summary>A conversation starts as a line of talk, short enough for one line of its file, and as it grows its nodes have a line each, as a new one's would.</summary>
    [Fact]
    public void WhatOutgrowsItsLineIsLaidOutOverLines()
    {
        Base();
        var mod = New();
        var talk = Id("mm:script/talk");
        static JsonNode Node(int n) => JsonNode.Parse($$"""{ "index": {{n}}, "kind": "Line", "text": "Have you seen a goat? Brown, one horn, no manners.", "links": [{{n + 1}}] }""")!;
        mod.Set(talk, Json($$"""{ "id": "mm:script/talk", "number": 0, "mode": "Conversation", "nodes": [{{Node(0).ToJsonString()}}] }"""));
        Assert.Contains("\"nodes\": [{ \"index\": 0", Saved(), StringComparison.Ordinal);
        for (var n = 1; n < 4; n++)
            mod.Change(talk, r => ((JsonArray)r["nodes"]!).Add(Node(n)));
        var text = Saved();
        Assert.Contains("\"nodes\": [\n    { \"index\": 0", text, StringComparison.Ordinal);
        Assert.Equal(4, text.Split('\n').Count(l => l.StartsWith("    { \"index\": ", StringComparison.Ordinal)));

        string Saved()
        {
            mod.Save();
            return Text("records/scripts/talk.json").ReplaceLineEndings("\n");
        }
    }

    /// <summary>What its author wrote on one long line, or with a comment in it, stays as they have it.</summary>
    [Theory]
    [InlineData("""{ "id": "mm:flag/a", "label": "A", "journal": "mm:journal/a" }""", false)]
    [InlineData("""{ "id": "mm:flag/a", /* mine */ "label": "A" }""", true)]
    public void AnAuthorsLineWithACommentStaysOne(string flag, bool stays)
    {
        Base();
        var mod = Open(("a.json", $"[\n  {flag}\n]\n"));
        mod.Change(A, r => r["formula"] = Json("""{ "kind": "Flags", "op": "And", "operand": 1, "inputs": ["aidyn:flag/1", "aidyn:flag/2", "aidyn:flag/3", "aidyn:flag/4"] }"""));
        mod.Save();
        Assert.Equal(stays, Text("records/a.json").ReplaceLineEndings("\n").Split('\n').Length == 4);
        Assert.Equal(stays, Text("records/a.json").Contains("/* mine */", StringComparison.Ordinal));
    }
}
