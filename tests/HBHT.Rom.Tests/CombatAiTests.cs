using System.Text.Json;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Items;
using HBHT.Core.Magic;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The combat AI's record as the importer writes it (docs/systems/combat-ai.md#the-ai-record), the core's tests' hand-made copy of it,
/// and the enemies' leader.
/// </summary>
public sealed class CombatAiTests(Na10Import fixture)
{
    private PluginSet Set => fixture.Data.Set;

    private AiRecord Ai => Set.Get<AiRecord>(Set.Singleton<CombatRecord>().Ai!.Value);

    /// <summary>The entities that can fight on an enemy list's side: a sheet, not a bystander, not Sholeh.</summary>
    private List<EntityRecord> Fighters => [.. Set.All<EntityRecord>(RecordTypes.Entity)
        .Where(e => e.Sheet is not null && e.Combat?.Bystander != true && e.Combat?.FightsForParty != true).OrderBy(e => e.Id.ToString())];

    [Fact]
    public void TheImportedAiIs1Point0sAndTheBossesRestyleTo9And10()
    {
        // The core's tests' hand-made copy is the import's.
        Assert.Equal(JsonSerializer.Serialize(AiData.Ai, PluginJson.Options), JsonSerializer.Serialize(Ai, PluginJson.Options));
        Assert.Equal(AiData.Id, Set.Singleton<CombatRecord>().Ai);
        var restyled = Set.All<EntityRecord>(RecordTypes.Entity).Where(e => e.Combat?.Restyle is not null).ToList();
        Assert.Equal(13, restyled.Count);
        Assert.All(restyled, e => Assert.Equal(AiData.BossRestyle, e.Combat!.Restyle));
        Assert.All(Set.All<EntityRecord>(RecordTypes.Entity), e => Assert.True(e.Combat?.Ai is null && e.Combat?.Style is null));
        // The flight's and the approach's floats and the bounds as the port had them.
        Assert.Equal((4, 1.5f, 2.25f, 8, 2.25f, 12), (Ai.Flight.Turns, Ai.Flight.LeaveWithin, Ai.Flight.WalkWithin, Ai.Flight.Points, Ai.Approach,
            Ai.Morale.Fearless));
        Assert.True(Set.Validate().IsClean);
    }

    [Fact]
    public void TheLeaderIsTheFirstOfTheMostIntelligent()
    {
        var fighters = Fighters;
        var random = new Random(7);
        var seen = new HashSet<string>();
        for (var run = 0; run < 24; run++)
        {
            var list = Enumerable.Range(0, random.Next(1, 5)).Select(_ => new PartyEnemy(fighters[random.Next(fighters.Count)].Id, 1, 1)).ToList();
            var battle = TestBattles.InArena(Set, run % 4 * 3, list, seed: (uint)(run * 31 + 5)).Battle;
            var enemies = battle.Combatants.Where(c => c.Hostile).OrderBy(c => c.Slot).ToList();
            Combatant? leader = null;
            foreach (var e in enemies)
            {
                if (leader is null || e.Sheet.Stats.Base(Stat.Intelligence) > leader.Sheet.Stats.Base(Stat.Intelligence))
                    leader = e;
            }
            Assert.Same(leader, battle.Leader);
            Assert.Equal(leader!.Slot, battle.LeaderSlot);
            seen.Add(leader == enemies[0] ? "first" : "later");
        }
        Assert.Superset(new HashSet<string> { "first", "later" }, seen);
    }
}
