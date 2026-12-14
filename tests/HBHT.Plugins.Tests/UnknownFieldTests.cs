using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>
/// A mod's field that its record's type lacks is refused by Validate wherever it is (a record's top level, a keyed list's element, a map
/// object by its type, a script's node or op) and whether the record is lazily indexed or not (docs/systems/plugins.md#validation), even
/// when something read the record leniently first: Validate reads strictly what TryGet had already kept.
/// </summary>
public sealed class UnknownFieldTests : IDisposable
{
    private readonly TempPlugins _temp = new();
    public void Dispose() => _temp.Dispose();

    private string Base() => _temp.Add("aidyn", null,
        ("mapsets.json", """[{ "id": "aidyn:mapset/8", "label": "Gwernia", "cellSize": 100, "spawns": [{ "portal": 1, "row": 0, "column": 0, "position": [0, 0] }] }]"""),
        ("chunks/8/C05.json", """{ "id": "aidyn:chunk/8/C05", "mapSet": "aidyn:mapset/8", "row": 3, "column": 5, "terrain": "aidyn:terrain/1", "objects": [{ "type": "teleporter", "index": 0, "position": [0, 0, 0], "radius": 1, "lockLevel": 0, "trapLevel": 0, "secretLevel": 0, "label": "door" }] }"""),
        ("scripts/0x0362.json", """{ "id": "aidyn:script/0x0362", "number": 1, "mode": "Conversation", "nodes": [{ "index": 0, "kind": "Line", "setup": [{ "op": "battle.pace", "pace": 4 }] }] }"""));

    public static TheoryData<string, string> Variants => new()
    {
        { "eager top", """{ "patch": "aidyn:mapset/8", "bogus": 1 }""" },
        { "eager keyed element", """{ "patch": "aidyn:mapset/8", "spawns": [{ "portal": 1, "bogus": 1 }] }""" },
        { "lazy top", """{ "patch": "aidyn:chunk/8/C05", "bogus": 1 }""" },
        { "lazy map object", """{ "patch": "aidyn:chunk/8/C05", "objects": [{ "index": 0, "bogus": 1 }] }""" },
        { "lazy map object typed", """{ "patch": "aidyn:chunk/8/C05", "objects": [{ "index": 0, "type": "teleporter", "bogus": 1 }] }""" },
        { "lazy new map object", """{ "patch": "aidyn:chunk/8/C05", "objects": [{ "type": "savePoint", "index": "MOD:shrine", "position": [1, 0, 1], "radius": 1, "bogus": 1 }] }""" },
        { "script node", """{ "patch": "aidyn:script/0x0362", "nodes": [{ "index": 0, "bogus": 1 }] }""" },
        { "script op", """{ "patch": "aidyn:script/0x0362", "nodes": [{ "index": 0, "setup": [{ "op": "battle.pace", "pace": 4, "bogus": 1 }] }] }""" },
    };

    [Theory, MemberData(nameof(Variants))]
    public void AModsUnknownFieldIsRefused(string name, string patch)
    {
        var basePath = Base();
        var id = RecordId.Parse(patch.Split('"')[3]);
        foreach (var readFirst in new[] { false, true })
            foreach (var unread in new[] { true, false })
            {
                var mod = $"mod{(readFirst ? 1 : 0)}{(unread ? 1 : 0)}";
                var set = PluginSet.Load([basePath, _temp.Add(mod, ["aidyn"], ("p.json", patch.Replace("MOD:", mod + ":", StringComparison.Ordinal)))]);
                if (readFirst)
                    _ = id.Type switch { "mapset" => (object?)set.TryGet<MapSetRecord>(id), "chunk" => set.TryGet<ChunkRecord>(id), _ => set.TryGet<ScriptRecord>(id) };
                var problem = Assert.Single(set.ValidateHeld(unread).Problems, p => p.Message.Contains("bogus", StringComparison.Ordinal));
                Assert.True(problem.Record == id && problem.Plugin.StartsWith("mod", StringComparison.Ordinal), $"{name}, read first {readFirst}, unread {unread}: {problem}");
            }
    }
}
