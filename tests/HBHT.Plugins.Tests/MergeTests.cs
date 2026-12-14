using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>What a patch does to a nested object, a kind and a script's nodes (docs/systems/plugins.md#conflicts).</summary>
public sealed class MergeTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private const string Sword = """
        [{ "id": "aidyn:item/0x0713", "name": "Sword", "icon": "aidyn:image/0x0001", "price": 10, "kind": "Weapon",
           "weapon": { "skill": "aidyn:weaponskill/3", "damage": 3, "range": 0, "hit": 0, "animation": "aidyn:request/12" } }]
        """;

    [Fact]
    public void TwoModsPatchingDifferentFieldsOfANestedObjectDontConflictAndTheSameFieldDoesByItsPath()
    {
        var a = _temp.Add("amod", ["aidyn"], ("p.json", """{ "patch": "aidyn:item/0x0713", "weapon": { "damage": 5 } }"""));
        var b = _temp.Add("bmod", ["aidyn"], ("p.json", """{ "patch": "aidyn:item/0x0713", "weapon": { "hit": 20 } }"""));
        var c = _temp.Add("cmod", ["aidyn"], ("p.json", """{ "patch": "aidyn:item/0x0713", "weapon": { "hit": 30 } }"""));
        var set = PluginSet.Load([_temp.Add("aidyn", null, ("items.json", Sword)), a, b]);
        Assert.Empty(set.Conflicts);
        var weapon = set.Get<ItemRecord>(RecordId.Parse("aidyn:item/0x0713")).Weapon!;
        Assert.Equal((5, 20), (weapon.Damage, weapon.Hit));
        Assert.Equal(["aidyn", "amod"], set.Setters(RecordId.Parse("aidyn:item/0x0713"), "weapon.damage"));

        var conflict = Assert.Single(PluginSet.Load([_temp.Add("aidyn", null, ("items.json", Sword)), a, b, c]).Conflicts);
        Assert.Equal("weapon.hit", conflict.Path);
        Assert.Equal(["bmod", "cmod"], conflict.Plugins);
    }

    [Fact]
    public void APatchThatChangesAKindReplacesTheObject()
    {
        var chunk = _temp.Add("aidyn", null, ("chunks.json", """
            [{ "id": "aidyn:chunk/0/I08", "mapSet": "aidyn:mapset/0", "row": 9, "column": 8, "terrain": "aidyn:terrain/1", "objects": [
              { "type": "savePoint", "index": 0, "position": [1, 0, 1], "radius": 1 },
              { "type": "sound", "index": 1, "position": [0, 0, 0], "radius": 1, "sound": "aidyn:sequence/0x0001", "volume": 1, "flags": "Loop" }
            ] }]
            """));
        var mod = _temp.Add("mymod", ["aidyn"], ("p.json", """
            { "patch": "aidyn:chunk/0/I08", "objects": [{ "index": 1, "type": "savePoint", "position": [2, 0, 2], "radius": 3 }] }
            """));
        var set = PluginSet.Load([chunk, mod]);
        Assert.DoesNotContain(set.ValidateHeld().Problems, p => p.Kind == ProblemKind.Read);
        var saved = Assert.IsType<SavePointObject>(set.Get<ChunkRecord>(RecordId.Parse("aidyn:chunk/0/I08")).Object(1));
        Assert.Equal(3, saved.Radius);
        // A patch of the same kind still merges.
        var same = _temp.Add("samemod", ["aidyn"], ("p.json", """
            { "patch": "aidyn:chunk/0/I08", "objects": [{ "index": 1, "type": "sound", "volume": 0.5 }] }
            """));
        var sound = Assert.IsType<SoundObject>(PluginSet.Load([chunk, same]).Get<ChunkRecord>(RecordId.Parse("aidyn:chunk/0/I08")).Object(1));
        Assert.Equal((0.5f, SoundFlags.Loop), (sound.Volume, sound.Flags));
    }

    [Fact]
    public void RemovingAScriptsNodeIsAProblemOfTheModThatRemovedIt()
    {
        var script = _temp.Add("aidyn", null, ("scripts.json", """
            [{ "id": "aidyn:script/0x0001", "number": 1, "mode": "Conversation", "nodes": [
              { "index": 0, "kind": "Line", "text": "One." }, { "index": 1, "kind": "Line", "text": "Two." }, { "index": 2, "kind": "Line", "text": "Three." }
            ] }]
            """));
        var mod = _temp.Add("mymod", ["aidyn"], ("p.json", """{ "patch": "aidyn:script/0x0001", "nodes": [{ "index": 1, "$remove": true }] }"""));
        var problem = Assert.Single(PluginSet.Load([script, mod]).ValidateHeld().Problems);
        Assert.Equal(("nodes[1]", "mymod", ProblemKind.Rule), (problem.Path, problem.Plugin, problem.Kind));
        Assert.Contains("can't be removed", problem.Message, StringComparison.Ordinal);
    }
}
