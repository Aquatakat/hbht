using HBHT.Core;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// What the editor opens with over the real import when a mod is broken (docs/systems/plugins.md#when-a-mod-is-broken): the catalog, the atlas
/// and a new game, which need the base game's own records whatever the mod did to them.
/// </summary>
public sealed class BrokenModGameTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void ANewGameStartsWithRecordsItNeedsMisreadAndOthersSkipped()
    {
        var set = PluginSet.LoadWithProblems([fixture.Data.Dir, _temp.Add("mm", ["aidyn"],
            ("broken.json", "{ \"id\": \"mm:flag/a\" "),
            ("rules.json", """
                [
                  { "patch": "aidyn:combat/0", "hitting": "no" },
                  { "patch": "aidyn:game/0", "help": null },
                  { "patch": "aidyn:newgame/0", "leader": 5 },
                  { "patch": "aidyn:chunk/0/I08", "objects": [{ "type": "npc", "index": 900 }] },
                  { "id": "mm:flg/a", "label": "misspelt" },
                  { "patch": "aidyn:flag/999999", "label": "nothing" }
                ]
                """))]);
        var report = set.Validate();

        Assert.Equal(4, report.Load.Count);
        Assert.All(report.All, p => Assert.Equal("mm", p.Plugin));
        Assert.All(new[] { "aidyn:combat/0", "aidyn:game/0", "aidyn:newgame/0" }, id => Assert.Contains(report.Problems, p => p.Record == RecordId.Parse(id) && p.File == "records/rules.json"));
        Assert.Equal(fixture.Data.Set.Singleton<CombatRecord>().Hitting!.ToString(), set.Singleton<CombatRecord>().Hitting!.ToString());
        Assert.NotNull(GameState.NewGame(set).Leader);
        _ = QuestIndex.Build(set);
        Assert.True(PluginCatalog.Build(set).Find(RecordId.Parse("aidyn:combat/0"))!.HasRecord);
    }

    [Fact]
    public void WhereAModStopsANewGameOneStartsWithoutIt()
    {
        // A flag read from one that isn't there: it reads as its type, and the flags can't be wired.
        var set = PluginSet.LoadWithProblems([fixture.Data.Dir, _temp.Mod("mm",
            """{ "id": "mm:flag/f", "formula": { "kind": "Value", "operation": "Greater", "operand": 0, "inputs": ["mm:flag/gone"] } }""")]);

        Assert.Equal("mm", Assert.Single(set.Validate(unread: false).All).Plugin);
        Assert.Throws<KeyNotFoundException>(() => GameState.NewGame(set));
        Assert.NotNull(GameState.NewGame(set.Without(["mm"])).Leader);
    }
}
