using System.Reflection;
using System.Text.Json.Serialization;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>What the record types say their IDs refer to (<see cref="RefersToAttribute"/>, docs/systems/plugins.md#references).</summary>
public sealed class ReferenceTests
{
    /// <summary>Every type of the records' namespace that's read as a JSON object.</summary>
    internal static IEnumerable<Type> RecordObjectTypes() => typeof(ChunkRecord).Assembly.GetTypes()
        .Where(t => t.Namespace == typeof(ChunkRecord).Namespace && !t.IsGenericTypeDefinition && !t.IsEnum && !t.IsInterface
            && !typeof(Attribute).IsAssignableFrom(t) && !(t.IsAbstract && t.IsSealed))
        .Where(t => PluginJson.Options.GetTypeInfo(t).Kind == System.Text.Json.Serialization.Metadata.JsonTypeInfoKind.Object);

    [Fact]
    public void EveryPropertyThatHoldsIdsSaysWhatTheyReferTo()
    {
        var missing = new List<string>();
        var count = 0;
        foreach (var type in RecordObjectTypes())
        {
            var own = RecordTypes.Registry.Any(r => r.Reads(type));
            foreach (var p in RecordSchema.Properties(type).Values)
            {
                if (!p.HoldsIds || p.Member?.GetCustomAttribute<JsonIgnoreAttribute>() is { Condition: JsonIgnoreCondition.Always })
                    continue;
                if (own && p.Name == "id")
                    continue;
                count++;
                if (p.Targets is null)
                    missing.Add($"{type.Name}.{p.Member?.Name ?? p.Name}");
            }
        }
        Assert.True(missing.Count == 0, "Say what these refer to with [RefersTo]: " + string.Join(", ", missing.Distinct()));
        Assert.True(count > 250, $"{count} properties");
    }

    [Fact]
    public void AnIdNamesItsTypesOnce()
    {
        var model = RecordSchema.Find(typeof(SceneModel), "model")!;
        Assert.Equal([RecordTypes.Scene, RecordTypes.Actor], model.Targets);
        // A map keyed by IDs refers by its keys.
        Assert.Equal([RecordTypes.Skill], RecordSchema.Find(typeof(EntitySheet), "skills")!.Targets);
        Assert.Null(RecordSchema.Find(typeof(EntitySheet), "level")?.Targets);
    }
}

/// <summary>What <see cref="PluginSet.Validate"/> says of references (docs/systems/plugins.md#references).</summary>
public sealed class ReferenceValidationTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private string Base()
    {
        var dir = _temp.Add("aidyn", null, ("world.json", """
            [
              { "id": "aidyn:mapset/0", "label": "Overworld", "cellSize": 100, "music": ["aidyn:sequence/0x0002"] },
              { "id": "aidyn:terrain/1", "skyImage": "aidyn:image/0x0001", "camera": "Outdoor" }
            ]
            """));
        var image = Path.Combine(dir, "assets", "aidyn", "image", "0x0001.png");
        Directory.CreateDirectory(Path.GetDirectoryName(image)!);
        File.WriteAllBytes(image, []);
        return dir;
    }

    private string Mod() => _temp.Add("mymod", ["aidyn"], ("chunks.json", """
        [{ "id": "mymod:chunk/isle", "mapSet": "aidyn:mapset/0", "row": 1, "column": 1, "terrain": "aidyn:terrain/1",
           "scene": "aidyn:image/0x0001", "collision": "aidyn:collision/0x0009", "objects": [
          { "type": "sound", "index": 0, "position": [0, 0, 0], "radius": 1, "sound": "aidyn:sequence/0x0001", "volume": 1,
            "flags": "Loop, Repet", "link": "mymod:mapobject/isle/5" },
          { "type": "savePoint", "index": 1, "position": [0, 0, 0], "radius": 1, "link": "mymod:mapobject/isle/0" }
        ] }]
        """));

    [Fact]
    public void AModsDanglingReferenceItsWrongTypeAndAMisspeltFlagAreRefusedWithTheFieldAndThePlugin()
    {
        var set = PluginSet.Load([Base(), Mod()]);
        var problems = set.Validate(unread: false).Problems.Where(p => p.Record.ToString() == "mymod:chunk/isle").ToList();
        Assert.All(problems, p => Assert.Equal("mymod", p.Plugin));

        var wrong = Assert.Single(problems, p => p.Path == "scene");
        Assert.Equal(ProblemKind.Reference, wrong.Kind);
        Assert.Equal("aidyn:image/0x0001 is an image, where scene names a scene.", wrong.Message);

        var dangling = Assert.Single(problems, p => p.Path == "objects[0].sound");
        Assert.Equal(ProblemKind.Dangling, dangling.Kind);
        Assert.Equal("aidyn:sequence/0x0001 names a record no plugin has.", dangling.Message);
        Assert.Equal("records/chunks.json:1: mymod:chunk/isle objects[0].sound: aidyn:sequence/0x0001 names a record no plugin has.", dangling.ToString());

        // A map object its chunk lacks, and an asset no plugin has a file of; the image the terrain shows is one.
        Assert.Equal(ProblemKind.Dangling, Assert.Single(problems, p => p.Path == "objects[0].link").Kind);
        Assert.Equal("aidyn:collision/0x0009 names an asset no plugin has.", Assert.Single(problems, p => p.Path == "collision").Message);
        Assert.DoesNotContain(problems, p => p.Path == "objects[1].link");

        var flag = Assert.Single(problems, p => p.Path == "objects[0].flags");
        Assert.Equal(ProblemKind.Read, flag.Kind);
        Assert.Equal("\"Loop, Repet\" isn't SoundFlags' members, separated by commas: None, Loop, Repeat, NoFalloff, NoPan, Music.", flag.Message);
    }

    [Fact]
    public void ABaseRecordNoModSetIsCheckedAsTheImportEndsAndAgainOnceAModPatchesIt()
    {
        var music = (RecordId.Parse("aidyn:mapset/0"), "music[0]");
        Assert.DoesNotContain(music, PluginSet.Load([Base()]).Validate(unread: false).Problems.Select(p => (p.Record, p.Path)));
        Assert.Contains(music, PluginSet.Load([Base()]).Validate().Problems.Select(p => (p.Record, p.Path)));

        var patch = _temp.Add("patcher", ["aidyn"], ("p.json", """{ "patch": "aidyn:mapset/0", "label": "The Overworld" }"""));
        var problem = Assert.Single(PluginSet.Load([Base(), patch]).Validate(unread: false).Problems, p => p.Path == "music[0]");
        // Blamed on whoever set the field, which the patch didn't.
        Assert.Equal("aidyn", problem.Plugin);
    }
}
