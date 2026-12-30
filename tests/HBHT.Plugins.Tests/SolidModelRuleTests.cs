using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>Scenery that blocks the way (docs/systems/plugins.md#solid-models) as it's placed, in its form, and in what's worth a look.</summary>
public sealed class SolidModelRuleTests : IDisposable
{
    private static readonly RecordId Chunk = RecordId.Parse("aidyn:chunk/0/A01"), Hut = RecordId.Parse("mymod:scene/hut"), Glass = RecordId.Parse("mymod:scene/glass"), Old = RecordId.Parse("aidyn:scene/0x0001");

    private readonly TempPlugins _temp = new();
    private readonly ModSession _session;

    public SolidModelRuleTests()
    {
        var dir = _temp.Add(BasePlugin.Folder, null, ("a.json", """
            [
              { "id": "aidyn:mapset/0", "label": "Overworld", "cellSize": 100 },
              { "id": "aidyn:actor/0x0001", "scene": "aidyn:scene/0x0001", "rootTransform": 0, "initialState": 0, "states": [{ "index": 0, "animation": "aidyn:animation/0x0001", "branches": [] }] }
            ]
            """), ("chunks/0/A01.json", """{ "id": "aidyn:chunk/0/A01", "mapSet": "aidyn:mapset/0", "row": 1, "column": 1, "terrain": "aidyn:terrain/1", "objects": [] }"""));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
        var scenes = Directory.CreateDirectory(Path.Combine(dir, "assets", "aidyn", "scene")).FullName;
        File.WriteAllBytes(Path.Combine(scenes, "0x0001.glb"), TestArt.Hut());
        _session = ModSession.New(_temp.Root, new PluginManifest("mymod", "Mine", "1.0.0", ["aidyn"]));
        _session.Save();
        Bring(Hut, TestArt.Hut());
        Bring(Glass, TestArt.Hut(SeeThrough));
    }

    public void Dispose() => _temp.Dispose();

    private static void SeeThrough(JsonObject json)
    {
        json["materials"]![0]!["alphaMode"] = "BLEND";
        json["materials"]![1]!["alphaMode"] = "MASK";
    }

    private void Bring(RecordId id, byte[] model)
    {
        var path = Path.Combine(_temp.Root, "desktop", $"{id.Key}.glb");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, model);
        BringIn.Bring(_session, path, id);
    }

    private RecordId Place(RecordId model) => MapEdits.Scenery(_session, new MapSpot(Chunk, new(50, 0, 50)), model);

    private SceneObject Placed(RecordId id) => (SceneObject)ChunkRecord.Find(_session.Plugins, id)!;

    [Fact]
    public void AModsOwnModelIsPlacedSolidIfItHasOpaqueFaces()
    {
        Assert.True(Placed(Place(Hut)).Blocks);
        foreach (var other in new[] { Glass, Old, RecordId.Parse("aidyn:actor/0x0001") })
        {
            var id = Place(other);
            Assert.False(Placed(id).Blocks);
            Assert.Null(MapObjects(id)["blocks"]);
        }
    }

    private JsonObject MapObjects(RecordId id) => _session.Plugins.GetJson(Chunk)!["objects"]!.AsArray().Select(o => o!.AsObject()).Single(o => o["index"]!.ToString() == ChunkRecord.KeyOf(id));

    [Fact]
    public void ItsFieldsAreInTheFormAndAreSet()
    {
        Assert.Equal(("Blocks the way", "Shape"), (FieldWords.Label("blocks"), FieldWords.Label("shape")));
        var id = Place(Old);
        var form = new RecordForm(_session, id);
        FieldPath Field(string name) => FieldPath.Find($"objects[{ChunkRecord.KeyOf(id)}].{name}", form.Json!, form.Type.Type);
        form.Write(Field("blocks"), "true");
        form.Write(Field("shape"), "mymod:scene/glass");
        Assert.Equal((true, Glass), (Placed(id).Blocks, Placed(id).Shape));
        form.Set(Field("shape"), null);
        form.Set(Field("blocks"), null);
        Assert.Equal((false, null), (Placed(id).Blocks, Placed(id).Shape));
    }

    [Fact]
    public void WhatIsntSolidAsItSaysIsWorthALook()
    {
        IReadOnlyList<ModNote> Notes() => [.. ModNotes.Of(_session).Where(n => n.Record == Chunk)];
        var id = Place(Hut);
        void Now(Action<JsonObject> change) => _session.Edit("Change it", mod => mod.Change(Chunk, json => change(json["objects"]!.AsArray().Select(o => o!.AsObject()).Single(o => o["index"]!.ToString() == ChunkRecord.KeyOf(id)))));
        void Says(string field, string words)
        {
            var note = Assert.Single(Notes());
            Assert.Equal($"objects[{ChunkRecord.KeyOf(id)}].{field}", note.Path);
            Assert.Contains(words, note.Says);
        }
        void Model(string model) => Now(o => o["models"] = new JsonArray(new JsonObject { ["model"] = model, ["drawDistance"] = 50 }));

        Assert.Empty(Notes());
        Model("mymod:scene/glass");
        Says("blocks", "no opaque faces");
        // Every face of a shape blocks.
        Now(o => o["shape"] = "mymod:scene/glass");
        Assert.Empty(Notes());
        Now(o => o["blocks"] = false);
        Says("shape", "Blocks the way is off");
        Now(o => (o["blocks"], o["models"]) = (true, new JsonArray()));
        Assert.Empty(Notes());
        Now(o => o.Remove("shape"));
        Says("blocks", "shows no model");
        Model("aidyn:actor/0x0001");
        Says("blocks", "doesn't move with it");
        Model("mymod:scene/many");
        Bring(RecordId.Parse("mymod:scene/many"), TestArt.Hut(j => j["scenes"]![0]!["nodes"] = new JsonArray([.. Enumerable.Range(0, 200).Select(i =>
        {
            // The hut 200 times over, each a little aside.
            var nodes = j["nodes"]!.AsArray();
            nodes.Add(new JsonObject { ["mesh"] = 0, ["translation"] = new JsonArray(i * 5, 0, 0) });
            nodes.Add(new JsonObject { ["mesh"] = 1, ["translation"] = new JsonArray(i * 5, 0, 0) });
            return new[] { nodes.Count - 2, nodes.Count - 1 };
        }).SelectMany(n => n).Select(n => (JsonNode)n)])));
        Says("shape", "2,400 triangles");
    }

    /// <summary>What a mod beneath has as it is isn't this mod's to change.</summary>
    [Fact]
    public void AnotherModsIsntToldOf()
    {
        var id = Place(Glass);
        _session.Edit("Block", mod => mod.Change(Chunk, json => json["objects"]!.AsArray().Single()!["blocks"] = true));
        Assert.Single(ModNotes.Of(_session), n => n.Record == Chunk);
        _session.Save();
        var over = ModSession.New(_temp.Root, new PluginManifest("other", "Other", "1.0.0", ["aidyn", "mymod"]));
        over.Edit("Lift it", mod => mod.Change(Chunk, json => json["objects"]!.AsArray().Single(o => o!["index"]!.ToString() == ChunkRecord.KeyOf(id))!["position"] = new JsonArray(50, 1, 50)));
        Assert.DoesNotContain(ModNotes.Of(over), n => n.Record == Chunk);
    }
}
