using System.Text.Json.Nodes;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>The JSON Schema <see cref="RecordSchema.JsonSchema"/> exports: its shape, which the real-data tests validate records by.</summary>
public sealed class SchemaTests
{
    [Fact]
    public void ARecordsSchemaRequiresWhatHasNoDefaultAndRefusesOtherFields()
    {
        var schema = RecordSchema.JsonSchema(typeof(ShopRecord));
        Assert.Equal("https://json-schema.org/draft/2020-12/schema", (string)schema["$schema"]!);
        // A shop with no stock leaves its stock out, as an empty list (docs/systems/plugins.md#how-records-are-written).
        Assert.Equal(["id", "shopkeeper"], schema["required"]!.AsArray().Select(r => (string)r!));
        Assert.False((bool)schema["additionalProperties"]!);
        var properties = schema["properties"]!.AsObject();
        Assert.Equal(["$schema", "id", "shopkeeper", "stock"], properties.Select(p => p.Key));

        // IDs are strings with the ID's pattern, not the "anything" a custom converter exports as.
        Assert.Equal("string", (string)properties["id"]!["type"]!);
        Assert.Equal(RecordSchema.IdPattern, (string)properties["id"]!["pattern"]!);
        var stock = properties["stock"]!["items"]!;
        Assert.Equal(["item"], stock["required"]!.AsArray().Select(r => (string)r!));
        Assert.Equal(1, (int)stock["properties"]!["priceMultiplier"]!["default"]!);
        Assert.Null(stock["properties"]!["$remove"]);
    }

    [Fact]
    public void VectorsColoursAndKindsAreSpelledOut()
    {
        var schema = RecordSchema.JsonSchema(typeof(ChunkRecord));
        var kinds = schema["properties"]!["objects"]!["items"]!["anyOf"]!.AsArray();
        Assert.Equal(MapObjectKinds.All.Select(k => k.Discriminator), kinds.Select(k => (string)k!["properties"]!["type"]!["const"]!));
        var light = kinds.First(k => (string)k!["properties"]!["type"]!["const"]! == "light")!["properties"]!;
        Assert.Equal("array", (string)light["position"]!["type"]!);
        Assert.Equal(3, (int)light["position"]!["maxItems"]!);
        Assert.Equal("number", (string)light["position"]!["items"]!["type"]!);
        Assert.Equal(4, (int)light["from"]!["maxItems"]!);
        Assert.Equal(255, (int)light["from"]!["items"]!["maximum"]!);
        Assert.Equal(["Static", "Alternate", "Sine", "Random"], light["kind"]!["enum"]!.AsArray().Select(e => (string)e!));
        // An ID may be null only where the type allows it.
        Assert.Equal("string", (string)light["visible"]!["properties"]!["flag"]!["type"]!);
        var container = kinds.First(k => (string)k!["properties"]!["type"]!["const"]! == "container")!["properties"]!;
        Assert.Equal(["string", "null"], container["loot"]!["type"]!.AsArray().Select(t => (string)t!));
    }

    [Fact]
    public void APatchsSchemaRequiresOnlyThePatchAndAllowsRemovals()
    {
        var schema = RecordSchema.JsonSchema(typeof(ChunkRecord), patch: true);
        Assert.Equal(["patch"], schema["required"]!.AsArray().Select(r => (string)r!));
        var properties = schema["properties"]!.AsObject();
        Assert.False(properties.ContainsKey("id"));
        Assert.Equal("string", (string)properties["patch"]!["type"]!);
        Assert.Equal(["array", "null"], properties["objects"]!["type"]!.AsArray().Select(t => (string)t!));
        foreach (var kind in properties["objects"]!["items"]!["anyOf"]!.AsArray())
        {
            Assert.Null(kind!["required"]);
            Assert.Equal("boolean", (string)kind["properties"]!["$remove"]!["type"]!);
            Assert.Equal(["number", "null"], kind["properties"]!["radius"]!["type"]!.AsArray().Select(t => (string)t!));
        }
        // An unkeyed list's elements have no $remove, and its own fields stay as they are but for null.
        var models = properties["objects"]!["items"]!["anyOf"]!.AsArray().First(k => (string)k!["properties"]!["type"]!["const"]! == "scene")!["properties"]!["models"]!["anyOf"]![0]!;
        Assert.Null(models["items"]!["properties"]!["$remove"]);
        Assert.Null(models["items"]!["required"]);
    }

    [Fact]
    public void AFieldCarriesItsDescriptionTargetsAndFlagMembers()
    {
        var schema = RecordSchema.JsonSchema(typeof(EntityRecord));
        Assert.StartsWith("An entity (aidyn:entity/", (string)schema["description"]!);
        var portrait = schema["properties"]!["portrait"]!;
        // A nullable ID keeps its type, and its pattern holds it to its targets in any namespace.
        Assert.Equal(["string", "null"], portrait["type"]!.AsArray().Select(t => (string)t!));
        Assert.Equal("^[a-z0-9_]+:(image)/.+$", (string)portrait["pattern"]!);
        Assert.Equal(["image"], portrait[RecordSchema.RefersToKeyword]!.AsArray().Select(t => (string)t!));
        Assert.False(string.IsNullOrEmpty((string?)portrait["description"]));
        // A map keyed by IDs holds its keys to its targets.
        var skills = schema["properties"]!["sheet"]!["properties"]!["skills"]!;
        Assert.Equal("^[a-z0-9_]+:(skill)/.+$", (string)skills["propertyNames"]!["pattern"]!);

        var chunk = RecordSchema.JsonSchema(typeof(ChunkRecord));
        var kinds = chunk["properties"]!["objects"]!["items"]!["anyOf"]!.AsArray();
        var sound = kinds.First(k => (string)k!["properties"]!["type"]!["const"]! == "sound")!["properties"]!["flags"]!;
        Assert.Equal(["None", "Loop", "Repeat", "NoFalloff", "NoPan", "Music"], sound[RecordSchema.FlagsKeyword]!.AsArray().Select(t => (string)t!));
        var pattern = new System.Text.RegularExpressions.Regex((string)sound["pattern"]!);
        Assert.Matches(pattern, "Loop, Repeat");
        Assert.DoesNotMatch(pattern, "Loop, Repet");
        var models = kinds.First(k => (string)k!["properties"]!["type"]!["const"]! == "scene")!["properties"]!["models"]!["items"]!["properties"]!["model"]!;
        Assert.Equal("^[a-z0-9_]+:(scene|actor)/.+$", (string)models["pattern"]!);
    }

    [Fact]
    public void AFieldIsFoundByItsPath()
    {
        var model = RecordSchema.Field(RecordTypes.Chunk, "objects<scene>.models.model")!;
        Assert.Equal([RecordTypes.Scene, RecordTypes.Actor], model.Targets);
        Assert.False(string.IsNullOrEmpty(model.Description));
        // A setter path reads, and a kind is found by its field without one.
        Assert.Equal(typeof(System.Numerics.Vector3), RecordSchema.Field(RecordTypes.Chunk, "objects[12].position")!.Type);
        var flags = RecordSchema.Field(RecordTypes.Chunk, "objects<sound>.flags")!;
        Assert.True(flags.Flags);
        Assert.Contains("Repeat", flags.Members!);
        Assert.Equal([RecordTypes.Skill], RecordSchema.Field(RecordTypes.Entity, "sheet.skills.aidyn:skill/1")!.Targets);
        Assert.Null(RecordSchema.Field(RecordTypes.Chunk, "objects<scene>.nothing"));
        Assert.Null(RecordSchema.Field(RecordTypes.Scene, "anything"));
    }
}
