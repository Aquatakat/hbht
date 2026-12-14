using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>
/// A record's field is left out where it's none, nothing, zero or false, and reads back as that (ADR 0051,
/// docs/systems/plugins.md#how-records-are-written).
/// </summary>
public sealed class RecordWritingTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static readonly RecordId Kind = RecordId.Parse("aidyn:containerkind/0");

    private static ContainerObject Chest(int index = 0, int gold = 0, float reach = 2) =>
        new(index, new Vector3(0, 1, 0), 0, null, Kind, null, null, 0, 0, null, gold, null, reach);

    [Fact]
    public void FalseNullEmptyAndAZeroThatMeansNoneAreLeftOut()
    {
        var chunk = new ChunkRecord(RecordId.Parse("aidyn:chunk/0/0_13"), RecordId.Parse("aidyn:mapset/0"), 0, 13, RecordId.Parse("aidyn:terrain/1"), []);
        var json = JsonSerializer.SerializeToNode(chunk, PluginJson.Options)!.AsObject();
        // Row 0 is a row (KeepZero); the empty objects and the false extended are left out.
        Assert.Equal(["id", "mapSet", "row", "column", "terrain"], json.Select(p => p.Key));
        Assert.Equal(0, (int)json["row"]!);

        var chest = JsonSerializer.SerializeToNode<MapObject>(Chest(), PluginJson.Options)!.AsObject();
        // A keyed list's key is written at 0, a zero radius, lock, trap and gold aren't, and the reach's default of 2 is written.
        Assert.Equal(["type", "index", "position", "kind", "reach"], chest.Select(p => p.Key));
        Assert.Equal(2, (float)chest["reach"]!);
    }

    [Fact]
    public void WhatsLeftOutReadsBackAsItWas()
    {
        var chunk = new ChunkRecord(RecordId.Parse("aidyn:chunk/0/I08"), RecordId.Parse("aidyn:mapset/0"), 9, 8, RecordId.Parse("aidyn:terrain/1"),
            [Chest(), Chest(1, gold: 5, reach: 0)]);
        var text = JsonSerializer.Serialize(chunk, PluginJson.Options);
        // Read strictly, as validation does: nothing left out is a missing field.
        var read = JsonSerializer.Deserialize<ChunkRecord>(text, PluginJson.Strict)!;
        Assert.Equal(JsonSerializer.Serialize(chunk, PluginJson.Complete), JsonSerializer.Serialize(read, PluginJson.Complete));
        // A reach of 0 isn't its default, so it's written.
        Assert.Equal(0, ((ContainerObject)read.Objects[1]).Reach);

        // A list that isn't nullable reads as empty where it's left out; one that is reads as none.
        var bare = JsonSerializer.Deserialize<ChunkRecord>("""{ "id": "aidyn:chunk/0/I08", "mapSet": "aidyn:mapset/0", "row": 9, "column": 8, "terrain": "aidyn:terrain/1" }""",
            PluginJson.Strict)!;
        Assert.NotNull(bare.Objects);
        Assert.Empty(bare.Objects);
        Assert.Null(bare.Shows);
    }

    [Fact]
    public void AFieldWithNoDefaultIsStillRequired()
    {
        // The terrain is an ID, which nothing leaves out.
        var e = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ChunkRecord>(
            """{ "id": "aidyn:chunk/0/I08", "mapSet": "aidyn:mapset/0", "row": 9, "column": 8 }""", PluginJson.Strict));
        Assert.Contains("'terrain'", e.Message, StringComparison.Ordinal);
        var schema = RecordSchema.JsonSchema(typeof(ChunkRecord));
        Assert.Equal(["id", "mapSet", "row", "column", "terrain"], schema["required"]!.AsArray().Select(r => (string)r!));
    }

    [Fact]
    public void APatchAddsToAKeyedListTheRecordLeftOut()
    {
        var set = PluginSet.Load([
            _temp.Add("aidyn", null, ("chunks.json", """[{ "id": "aidyn:chunk/0/I08", "mapSet": "aidyn:mapset/0", "row": 9, "column": 8, "terrain": "aidyn:terrain/1" }]"""),
                ("kinds.json", """[{ "id": "aidyn:containerkind/0", "name": "Chest" }]""")),
            _temp.Add("mymod", ["aidyn"], ("chest.json", """
                { "patch": "aidyn:chunk/0/I08", "objects": [
                  { "type": "container", "index": "mymod:chest", "position": [0, 0, 0], "kind": "aidyn:containerkind/0", "gold": 7 },
                  { "index": "mymod:gone", "$remove": true },
                ] }
                """)),
        ]);
        var chunk = set.Get<ChunkRecord>(RecordId.Parse("aidyn:chunk/0/I08"));
        Assert.Equal(7, Assert.IsType<ContainerObject>(Assert.Single(chunk.Objects)).Gold);
        Assert.Equal(["mymod"], set.Setters(chunk.Id, "objects[mymod:chest]"));
        Assert.Empty(set.ValidateHeld().Problems.Select(p => p.ToString()));
    }
}
