using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins;
using Json.Schema;

namespace HBHT.Rom.Tests;

/// <summary>
/// The exported JSON Schema (<see cref="RecordSchema.JsonSchema"/>, <c>hbht-cli schema</c>) against the base plugin's records:
/// what the importer writes validates, and what strict reading refuses the schema refuses too.
/// </summary>
public sealed class SchemaRoundTripTests(Na10Import fixture)
{
    private static readonly EvaluationOptions Options = new() { OutputFormat = OutputFormat.List };

    // Draft 2020-12, as the schemas say, allows the annotations it doesn't know (x-refersTo, x-flags).
    private static JsonSchema Schema(Type type, bool patch = false) =>
        JsonSchema.FromText(RecordSchema.JsonSchema(type, patch).ToJsonString(), new BuildOptions { Dialect = Dialect.Draft202012 });

    [Fact]
    public void OneRealRecordOfEachTypeValidatesAndReadsBackTheSame()
    {
        var set = fixture.Data.Set;
        var checkedTypes = 0;
        foreach (var type in RecordTypes.Names)
        {
            if (RecordTypes.ClassOf(type) is not { } cls)
                continue;
            var id = set.Ids.Where(i => i.Type == type).OrderBy(i => i.ToString(), StringComparer.Ordinal).FirstOrDefault();
            if (id == default)
                continue;
            var json = set.GetJson(id)!;
            var result = Schema(cls).Evaluate(Element(json), Options);
            Assert.True(result.IsValid, $"{id}: {string.Join("; ", Failures(result))}");

            // Read strictly and written again, the record is the same JSON, so the schema describes what the type holds.
            var read = json.Deserialize(cls, PluginJson.Strict)!;
            var written = JsonSerializer.SerializeToNode(read, cls, PluginJson.Options)!;
            Assert.True(JsonNode.DeepEquals(json, written), $"{id} changes when read and written");
            checkedTypes++;
        }
        Assert.True(checkedTypes >= 35, $"{checkedTypes} types checked");
    }

    [Fact]
    public void EveryChunkAndScriptValidates()
    {
        var set = fixture.Data.Set;
        foreach (var (type, cls) in new[] { (RecordTypes.Chunk, typeof(Plugins.Records.ChunkRecord)), (RecordTypes.Script, typeof(Plugins.Records.ScriptRecord)) })
        {
            var schema = Schema(cls);
            foreach (var id in set.Ids.Where(i => i.Type == type))
            {
                var result = schema.Evaluate(Element(set.GetJson(id)), Options);
                Assert.True(result.IsValid, $"{id}: {string.Join("; ", Failures(result))}");
            }
        }
    }

    [Fact]
    public void TheSchemaRefusesWhatStrictReadingRefuses()
    {
        var set = fixture.Data.Set;
        // A chunk with objects: some the import made hold only scenery.
        var map = (JsonObject)set.Ids.Where(i => i.Type == RecordTypes.Chunk).Select(i => set.GetJson(i)!)
            .First(c => c["objects"] is JsonArray { Count: > 0 }).DeepClone();
        var schema = Schema(typeof(Plugins.Records.ChunkRecord));
        Assert.True(schema.Evaluate(Element(map), Options).IsValid);

        var first = (JsonObject)map["objects"]![0]!;
        first["radious"] = 3;
        Assert.False(schema.Evaluate(Element(map), Options).IsValid);
        Assert.Throws<JsonException>(() => map.Deserialize<Plugins.Records.ChunkRecord>(PluginJson.Strict));
        first.Remove("radious");

        first["type"] = "chest";
        Assert.False(schema.Evaluate(Element(map), Options).IsValid);
        Assert.Throws<JsonException>(() => map.Deserialize<Plugins.Records.ChunkRecord>(PluginJson.Strict));
    }

    [Fact]
    public void APatchValidatesByThePatchSchema()
    {
        var schema = Schema(typeof(Plugins.Records.ChunkRecord), patch: true);
        var patch = JsonNode.Parse("""{ "patch": "aidyn:chunk/0/I08", "$schema": "chunk.patch.schema.json", "objects": [{ "index": 3, "radius": 2 }, { "index": 4, "$remove": true }], "grid": null }""");
        var result = schema.Evaluate(Element(patch), Options);
        Assert.True(result.IsValid, string.Join("; ", Failures(result)));
        Assert.False(schema.Evaluate(Element(JsonNode.Parse("""{ "id": "aidyn:map/0x0E87" }""")), Options).IsValid);
        Assert.False(schema.Evaluate(Element(JsonNode.Parse("""{ "patch": "aidyn:map/0x0E87", "objects": [{ "index": 3, "radious": 2 }] }""")), Options).IsValid);
    }

    [Theory]
    // A mod's node by name, a link to it appended, an op prepended and anchored.
    [InlineData(true, """{ "patch": "aidyn:script/0x0001", "nodes": [{ "index": "mymod:offerWork", "kind": "Line", "text": "Work?" }, { "index": 0, "links": { "$append": ["mymod:offerWork", 3] } }] }""")]
    [InlineData(true, """{ "patch": "aidyn:script/0x0001", "nodes": [{ "index": 4, "setup": { "$prepend": [{ "op": "camera.time", "ticks": 20 }], "$before": { "0": [] }, "$after": { "1": [] }, "$remove": [0] } }] }""")]
    [InlineData(true, """{ "patch": "aidyn:script/0x0001", "nodes": [{ "index": 4, "links": [1, "mymod:x"] }] }""")]
    [InlineData(false, """{ "patch": "aidyn:script/0x0001", "nodes": [{ "index": 4, "setup": { "$insert": [] } }] }""")]
    [InlineData(false, """{ "patch": "aidyn:script/0x0001", "nodes": [{ "index": 4, "setup": { "$before": { "first": [] } } }] }""")]
    [InlineData(false, """{ "patch": "aidyn:script/0x0001", "nodes": [{ "index": 4, "setup": { "$remove": [-1] } }] }""")]
    [InlineData(false, """{ "patch": "aidyn:script/0x0001", "nodes": { "$append": [] } }""")]
    [InlineData(false, """{ "patch": "aidyn:script/0x0001", "nodes": [{ "index": "offerWork" }] }""")]
    [InlineData(false, """{ "patch": "aidyn:script/0x0001", "nodes": [{ "index": 0, "links": ["offerWork"] }] }""")]
    public void AScriptPatchsSchemaTakesNodeNamesAndListOperations(bool valid, string patch)
    {
        var result = Schema(typeof(Plugins.Records.ScriptRecord), patch: true).Evaluate(Element(JsonNode.Parse(patch)), Options);
        Assert.True(valid == result.IsValid, string.Join("; ", Failures(result)));
    }

    [Theory]
    [InlineData(true, """{ "patch": "aidyn:trigger/0", "priority": 5, "disabled": true, "do": { "$append": [{ "op": "flag.set", "flag": "aidyn:flag/1" }] }, "if": { "$remove": [0] } }""")]
    [InlineData(false, """{ "patch": "aidyn:trigger/0", "do": { "$append": [{ "op": "flag.set", "flag": "aidyn:flag/1" }], "extra": 1 } }""")]
    [InlineData(false, """{ "patch": "aidyn:trigger/0", "priority": "high" }""")]
    public void ATriggerPatchsSchemaTakesItsOrderItsSwitchAndListOperations(bool valid, string patch)
    {
        var result = Schema(typeof(Plugins.Records.TriggerRecord), patch: true).Evaluate(Element(JsonNode.Parse(patch)), Options);
        Assert.True(valid == result.IsValid, string.Join("; ", Failures(result)));
    }

    private static JsonElement Element(JsonNode? node) => JsonSerializer.SerializeToElement(node);

    private static IEnumerable<string> Failures(EvaluationResults result) =>
        (result.Details ?? []).Where(d => !d.IsValid && d.Errors is { Count: > 0 }).Select(d => $"{d.InstanceLocation}: {string.Join(", ", d.Errors!.Values)}");
}
