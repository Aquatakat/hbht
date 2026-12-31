using System.Globalization;
using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>
/// A session (docs/systems/editor.md#the-session) taken through random edits, good and broken: after each, the plugins are what saving and loading the mod
/// would give, the catalog is what building it again would, and the check that went over only what the edit could affect says what a whole one does.
/// The small base has a record for each way one record's problems hang on another. The seeds are fixed; set <c>HBHT_FUZZ</c> to a number of rounds
/// to run that many instead.
/// </summary>
public sealed class ModSessionFuzzTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static int Rounds => int.TryParse(Environment.GetEnvironmentVariable("HBHT_FUZZ"), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 40;

    private const string Records = """
        [
          { "id": "aidyn:flag/1", "label": "one" }, { "id": "aidyn:flag/2", "label": "two", "journal": "aidyn:journal/0" },
          { "id": "aidyn:flag/3", "formula": { "kind": "Flags", "op": "And", "operand": 1, "inputs": ["aidyn:flag/1", "aidyn:flag/2"] } },
          { "id": "aidyn:journal/0", "text": "An entry." },
          { "id": "aidyn:mapset/0", "label": "Overworld", "originRow": 0, "originColumn": 0 },
          { "id": "aidyn:spell/0x0303", "name": "Flames", "stamina": 10, "range": 4, "effects": [
            { "type": "damage", "diceCount": { "flat": 2 }, "elements": ["aidyn:element/5"] }
          ] },
          { "id": "aidyn:shop/0", "shopkeeper": "aidyn:entity/0x0001", "stock": [{ "item": "aidyn:item/0x0701", "quantity": 1 }] },
          { "id": "aidyn:shop/1", "shopkeeper": "aidyn:entity/0x0002", "stock": [] },
          { "id": "aidyn:calendar/0", "timeScale": 24, "daysPerWeek": 7, "weeksPerSeason": 4, "seasons": ["a", "b", "c", "d"] },
          { "id": "aidyn:weather/0", "seasons": [{}, {}, {}, {}] },
          { "id": "aidyn:newgame/0", "leader": "aidyn:entity/0x0001" },
          { "id": "aidyn:trigger/0", "on": "script.ended", "subject": "aidyn:script/0x0001", "do": [{ "op": "flag.set", "flag": "aidyn:flag/1" }] },
          { "id": "aidyn:trigger/1", "on": "chunk.entered", "subject": "aidyn:chunk/0/I08", "do": [{ "op": "flag.set", "flag": "aidyn:flag/2" }] },
          { "id": "aidyn:menulook/conversation_box", "color": [1, 2, 3, 255], "box": { "fill": [0, 0, 0, 9], "feather": { "left": 1 } } },
          { "id": "aidyn:menustyle/original", "name": "Original", "lines": 240, "order": 1 },
          { "id": "aidyn:menu/conversation", "kind": "Conversation", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "box" } }, "elements": {
            "box": { "stack": "Column", "at": [0.5, 1], "width": 20, "look": "aidyn:menulook/conversation_box" }, "line": { "parent": "box", "text": "{line}", "look": "aidyn:menulook/conversation_box" },
            "face": { "parent": "box", "image": { "bind": "speaker.portrait", "otherwise": "aidyn:image/0x0001" }, "padding": { "left": 2 } } } }
        ]
        """;

    private static readonly (string File, string Json)[] BaseFiles =
    [
        ("base.json", Records),
        ("scripts/0x0001.json", """
            { "id": "aidyn:script/0x0001", "number": 1, "mode": "Conversation", "label": "Talk", "nodes": [
              { "index": 0, "kind": "Menu", "text": "Well?", "links": [1, 2] },
              { "index": 1, "kind": "Line", "speaker": "aidyn:entity/0x0001", "text": "Hm.", "links": [2] },
              { "index": 2, "kind": "Line", "text": "Bye.", "effect": { "op": "script.end" } }
            ] }
            """),
        ("entities/0x0001.json", """{ "id": "aidyn:entity/0x0001", "name": "Alaron" }"""),
        ("entities/0x0002.json", """{ "id": "aidyn:entity/0x0002", "name": "Abrecan" }"""),
        ("chunks/0/I08.json", """
            { "id": "aidyn:chunk/0/I08", "mapSet": "aidyn:mapset/0", "row": 9, "column": 8, "terrain": "aidyn:terrain/1", "objects": [
              { "type": "savePoint", "index": 0, "position": [1, 0, 1], "radius": 1 },
              { "type": "savePoint", "index": 1, "position": [1, 0, 1], "radius": 1, "link": "aidyn:mapobject/0/I08/0" }
            ] }
            """),
        ("chunks/0/I09.json", """
            { "id": "aidyn:chunk/0/I09", "mapSet": "aidyn:mapset/0", "row": 9, "column": 9, "terrain": "aidyn:terrain/1", "objects": [
              { "type": "savePoint", "index": 0, "position": [1, 0, 1], "radius": 1, "link": "aidyn:mapobject/0/I08/1" }
            ] }
            """),
    ];

    [Fact]
    public void ASessionComesToWhatSavingAndLoadingWouldGive()
    {
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, Rounds, seed =>
        {
            try
            {
                Round(seed);
            }
            catch (Exception e)
            {
                failures.Add($"Seed {seed}: {e}");
            }
        });
        Assert.True(failures.IsEmpty, string.Join("\n\n", failures.Take(30)) + $"\n\n{failures.Count} failed.");
    }

    private void Round(int seed)
    {
        var random = new Random(seed);
        using var plugins = new TempPlugins();
        plugins.Add(BasePlugin.Folder, null, BaseFiles);
        plugins.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
        var model = Path.Combine(plugins.Root, BasePlugin.Folder, "assets", "aidyn", "scene", "0x0001.glb");
        Directory.CreateDirectory(Path.GetDirectoryName(model)!);
        File.WriteAllText(model, "");
        // One the mod needs, and one it doesn't, which mustn't show.
        plugins.Add("dep", ["aidyn"], ("a.json", """
            [ { "id": "dep:flag/a" }, { "id": "dep:entity/sam", "name": "Sam" }, { "patch": "aidyn:flag/1", "label": "uno" }, { "patch": "aidyn:shop/1", "stock": { "$append": [{ "item": "dep:item/x", "quantity": 1 }] } },
              { "patch": "aidyn:chunk/0/I08", "objects": [{ "type": "savePoint", "index": "dep:spot", "position": [1, 0, 1], "radius": 1 }, { "index": 1, "radius": 2 }] } ]
            """));
        plugins.Add("other", ["aidyn"], ("a.json", """[ { "id": "other:flag/a" }, { "patch": "aidyn:flag/1", "label": "eins" } ]"""));
        var proof = Path.Combine(plugins.Root, "..", Path.GetFileName(plugins.Root) + "-saved");
        try
        {
            var session = ModSession.New(plugins.Root, new PluginManifest("mm", "Mod", "1", random.Next(3) > 0 ? ["aidyn", "dep"] : ["aidyn"]));
            Prove(session, proof);
            session.Save();
            var said = new List<string>();
            for (var step = 0; step < 40; step++)
            {
                try
                {
                    said.Add(Step(session, random));
                }
                catch (ModEditException e) when (!e.IsWriters)
                {
                    said.Add($"refused: {e.Message}");
                }
                try
                {
                    Prove(session, proof);
                    if (random.Next(3) > 0)
                    {
                        Assert.True(session.CatchUpAsync().GetAwaiter().GetResult());
                        Assert.True(session.Check.IsWhole);
                        Prove(session, proof);
                    }
                }
                catch (Exception e)
                {
                    throw new InvalidOperationException($"After {string.Join("\n", said.TakeLast(6))}", e);
                }
            }
        }
        finally
        {
            if (Directory.Exists(proof))
                Directory.Delete(proof, recursive: true);
        }
    }

    private static void Prove(ModSession session, string folder)
    {
        var saved = SessionProof.Saved(session.Mod!, folder);
        SessionProof.Same(saved, session.Plugins);
        SessionProof.Same(PluginCatalog.Build(saved), session.Catalog);
        SessionProof.Same(saved.Validate(), session.Check);
    }

    // ---- The edits -------------------------------------------------------------------------------------------------------

    private static readonly string[] Bases =
    [
        "aidyn:flag/1", "aidyn:flag/2", "aidyn:flag/3", "aidyn:journal/0", "aidyn:spell/0x0303", "aidyn:shop/0", "aidyn:shop/1", "aidyn:calendar/0", "aidyn:weather/0", "aidyn:newgame/0",
        "aidyn:trigger/0", "aidyn:trigger/1", "aidyn:script/0x0001", "aidyn:entity/0x0001", "aidyn:entity/0x0002", "aidyn:chunk/0/I08", "aidyn:chunk/0/I09", "aidyn:mapset/0",
        "aidyn:menu/conversation", "aidyn:menulook/conversation_box", "aidyn:menustyle/original",
    ];

    private static readonly string[] Owns =
    [
        "mm:flag/a", "mm:flag/b", "mm:journal/a", "mm:entity/a", "mm:entity/b", "mm:script/a", "mm:trigger/a", "mm:shop/a", "mm:shop/b", "mm:chunk/isle", "mm:chunk/rock", "mm:spell/a", "mm:mapset/a", "mm:menu/a", "mm:menulook/a", "mm:menustyle/a",
    ];

    private static readonly string[] Others =
    [
        "dep:flag/a", "dep:entity/sam", "other:flag/a", "aidyn:flag/99", "aidyn:mapobject/0/I08/0", "aidyn:mapobject/0/I08/1", "aidyn:mapobject/0/I08/dep:spot", "aidyn:mapobject/0/I08/mm:a",
        "aidyn:mapobject/0/I09/mm:a", "mm:mapobject/isle/0", "mm:mapobject/rock/0", "mm:scene/a", "aidyn:scene/0x0001", "aidyn:element/5", "mm:image/a",
    ];

    private static readonly byte[][] Huts = [TestArt.Hut(), TestArt.Hut(image: TestArt.Png(4, 4))];

    private static string Any(Random random) => random.Next(3) switch { 0 => Pick(random, Bases), 1 => Pick(random, Owns), _ => Pick(random, Others) };

    private static T Pick<T>(Random random, IReadOnlyList<T> from) => from[random.Next(from.Count)];

    private static string Step(ModSession session, Random random)
    {
        var mod = session.Mod!;
        switch (random.Next(17))
        {
            case 16:
                var (asset, model) = (RecordId.Parse(Pick(random, ["mm:scene/a", "aidyn:scene/0x0001"])), random.Next(4) == 0 ? null : Pick(random, Huts));
                session.Edit("model", m => m.SetAsset(asset, model));
                return $"model {asset} {model?.Length}";
            case 0:
                return $"undo {session.Undo()?.What}";
            case 1:
                return $"redo {session.Redo()?.What}";
            case 2:
                return $"save {string.Join(' ', session.Save())}";
            case 3 or 8:
                return OnDisk(session, random);
            case 9 or 10 or 11:
                return Aim(session, random);
            case 4 or 5:
                var gone = RecordId.Parse(random.Next(4) == 0 ? Pick(random, Bases) : mod.Records is { Count: > 0 } records ? Pick(random, records).ToString() : Pick(random, Owns));
                session.Remove(gone);
                return $"remove {gone}";
            case 6:
                var file = Pick(random, ["a.lua", "b/c.lua"]);
                var source = Pick<string?>(random, ["function go() end", "function go(", "-- nothing", null]);
                session.Edit("lua", m => m.SetLua(file, source));
                return $"lua {file} {source}";
            case 7:
                // A step of several, which may touch what it makes.
                var ids = new[] { Edited(random), Edited(random), Edited(random) };
                session.Edit("several", m =>
                {
                    foreach (var one in ids)
                        Change(m, one, random);
                });
                return $"several {string.Join(' ', ids)}";
            default:
                var id = Edited(random);
                session.Edit($"change {id}", m => Change(m, id, random));
                return $"change {id}: {mod.GetJson(id)?.ToJsonString()}";
        }
    }

    /// <summary>An edit that reads well and hangs on something another edit may change: a flag, a Lua file, a map object.</summary>
    private static string Aim(ModSession session, Random random)
    {
        var what = random.Next(4);
        var (id, change) = what switch
        {
            0 => (Pick(random, ["aidyn:trigger/0", "aidyn:trigger/1"]), (JsonObject r) =>
                r["do"] = new JsonArray(new JsonObject { ["op"] = "flag.set", ["flag"] = Pick(random, ["aidyn:flag/1", "mm:flag/a", "mm:flag/b", "mm:flag/hand", "mm:flag/lost"]) })),
            1 => (Pick(random, ["aidyn:trigger/0", "aidyn:trigger/1"]), r =>
                r["do"] = new JsonArray(new JsonObject { ["op"] = "lua", ["file"] = Pick(random, ["mm:a.lua", "mm:b/c.lua"]), ["handler"] = "go" })),
            2 => ("aidyn:chunk/0/I09", r =>
                r["objects"] = new JsonArray(new JsonObject
                {
                    ["type"] = "savePoint", ["index"] = 0, ["position"] = new JsonArray(0, 0, 0), ["radius"] = 1,
                    ["link"] = Pick(random, ["aidyn:mapobject/0/I08/0", "aidyn:mapobject/0/I08/1", "aidyn:mapobject/0/I08/mm:a", "aidyn:mapobject/0/I08/mm:late"]),
                })),
            _ => ("aidyn:shop/0", (Action<JsonObject>)(r => r["shopkeeper"] = Pick(random, ["aidyn:entity/0x0001", "aidyn:entity/0x0002", "mm:entity/a"]))),
        };
        session.Edit("aim", m => m.Change(RecordId.Parse(id), change));
        return $"aim {id}: {session.Mod!.GetJson(RecordId.Parse(id))!.ToJsonString()}";
    }

    private static RecordId Edited(Random random) => RecordId.Parse(Pick(random, random.Next(2) == 0 ? Bases : Owns));

    /// <summary>One of the mod's own made as the base's of its type, or a record changed somewhere.</summary>
    private static void Change(ModProject mod, RecordId id, Random random)
    {
        if (mod.GetJson(id) is not { } record)
        {
            var like = Bases.Select(RecordId.Parse).Where(b => b.Type == id.Type).ToList();
            record = mod.GetJson(Pick(random, like))!;
            record["id"] = id.ToString();
            if (id.Type == RecordTypes.Chunk)
                record["objects"] = new JsonArray((record["objects"] as JsonArray ?? []).OfType<JsonObject>().Where(o => o!["index"]!.GetValueKind() == System.Text.Json.JsonValueKind.Number).Select(o => o.DeepClone()).ToArray());
            if (id.Type == RecordTypes.Chunk && random.Next(2) == 0)
                record["column"] = random.Next(8, 12);
        }
        if (id.Type == RecordTypes.Chunk && random.Next(2) == 0)
        {
            if (record["objects"] is not JsonArray objects)
                record["objects"] = objects = [];
            if (objects.Count > 0 && random.Next(2) == 0)
                objects.RemoveAt(random.Next(objects.Count));
            else if (objects.All(o => o!["index"]!.ToString() != "mm:a"))
                objects.Add(new JsonObject { ["type"] = "savePoint", ["index"] = "mm:a", ["position"] = new JsonArray(0, 0, 0), ["radius"] = 1, ["link"] = Any(random) });
        }
        else
        {
            Mutate(record, random);
        }
        mod.Set(id, record);
    }

    /// <summary>Changes, adds or takes out something at any depth, with no thought for whether it makes sense.</summary>
    private static void Mutate(JsonObject o, Random random)
    {
        var fields = o.Select(f => f.Key).Where(f => f is not ("id" or "index" or "type" or "op")).ToList();
        if (fields.Count == 0 || random.Next(12) == 0)
        {
            o[Pick(random, ["link", "label", "typo", "subject", "journal", "flag"])] = Value(random);
            return;
        }
        var field = Pick(random, fields);
        switch (o[field])
        {
            case JsonObject inner when random.Next(4) > 0:
                Mutate(inner, random);
                break;
            case JsonArray { Count: > 0 } list when random.Next(4) > 0:
                var at = random.Next(list.Count);
                if (list[at] is JsonObject element && random.Next(4) > 0)
                    Mutate(element, random);
                else if (random.Next(2) == 0)
                    list.RemoveAt(at);
                else
                    list[at] = list[at] is JsonObject ? list[at]!.DeepClone() : Value(random);
                break;
            case JsonValue when field is "effect" or "setup" || random.Next(8) == 0:
                o.Remove(field);
                break;
            default:
                o[field] = Value(random);
                break;
        }
    }

    private static JsonNode? Value(Random random) => random.Next(9) switch
    {
        0 => JsonNode.Parse("1.0"),
        1 => JsonValue.Create(1),
        2 => null,
        3 => JsonValue.Create("text"),
        4 => new JsonObject { ["op"] = "lua", ["file"] = Pick(random, ["mm:a.lua", "mm:b/c.lua", "dep:a.lua"]), ["handler"] = "go" },
        5 => new JsonArray(new JsonObject { ["op"] = "lua", ["file"] = Pick(random, ["mm:a.lua", "mm:b/c.lua"]), ["handler"] = "go" }),
        _ => JsonValue.Create(Any(random)),
    };

    /// <summary>The mod's folder changed by something else: files that can't be read, ones that can, ones gone and an asset.</summary>
    private static string OnDisk(ModSession session, Random random)
    {
        var mod = session.Mod!;
        var path = Path.Combine(mod.Directory, "records", Pick(random, ["hand.json", "flags.json", "late/z.json"]));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // One of the mod's own, and one in the place of the base game's.
        var asset = Path.Combine(mod.Directory, "assets", Pick(random, ["mm/scene/a.glb", "aidyn/scene/0x0001.glb"]));
        string said;
        switch (random.Next(8))
        {
            case 6 or 7:
                // The same number, but one of them isn't a whole one as it's read.
                var number = Pick(random, ["3", "3.0"]);
                File.WriteAllText(path, $$$"""[ { "patch": "aidyn:flag/3", "formula": { "operand": {{{number}}} } } ]""");
                said = $"operand {number}";
                break;
            case 0:
                File.WriteAllText(path, "[ { \"id\": \"mm:flag/lost\" }, { \"id\": \"mm:flag/hand\" }, { \"id\": \"mm:entity/a\" \"name\": 1 } ]");
                said = "broken";
                break;
            case 1:
                File.WriteAllText(path, """[ { "id": "mm:flag/hand", "label": "x", "label": "y" }, { "patch": "aidyn:flag/2", "label": "by hand" }, { "id": "mm:flg/b" } ]""");
                said = "half broken";
                break;
            case 2:
                File.WriteAllText(path, """
                    // By hand.
                    { "patch": "aidyn:chunk/0/I08", "objects": [{ "type": "savePoint", "index": "mm:late", "position": [0, 0, 0], "radius": 1 }, { "index": 5, "radius": 1 }] }
                    """);
                said = "a refused patch";
                break;
            case 3:
                File.Delete(path);
                said = "gone";
                break;
            case 4 when File.Exists(asset):
                File.Delete(asset);
                said = "no asset";
                break;
            case 4:
                Directory.CreateDirectory(Path.GetDirectoryName(asset)!);
                File.WriteAllBytes(asset, random.Next(3) == 0 ? [] : Pick(random, Huts));
                said = "an asset";
                break;
            default:
                File.WriteAllText(path, """[ { "id": "mm:flag/hand" } ]""");
                said = "fine";
                break;
        }
        var conflicts = session.Refresh();
        if (conflicts.Count > 0)
            session.Settle(conflicts, keepEdits: random.Next(2) == 0);
        return $"{said} {path}, {conflicts.Count} both ways";
    }
}
