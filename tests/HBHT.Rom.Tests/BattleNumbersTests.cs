using System.Text.Json;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The rounds, fields, enemies, rewards and learning by use the importer writes (docs/systems/combat.md#a-turn), against 1.0's tables and the port's code for
/// them before they came out of it; and a mod's.
/// </summary>
public sealed class BattleNumbersTests(Na10Import fixture)
{
    private PluginSet Set => fixture.Data.Set;

    [Theory]
    [MemberData(nameof(TestRoms.Versions), MemberType = typeof(TestRoms))]
    public void TheFieldsAndTheTrimReadTheSameInEveryVersion(RomVersionId id)
    {
        var rom = TestRoms.Get(id);
        Assert.Equal([0, 0, 0, 3, 7, 12, 16, 21, 26, 28, 30, 33, 36, 38], rom.Table(CodeTable.DexterityFields).ToArray());
        Assert.Equal([0.3f, 0.2f, 0.1f, 0f], Be.F32s(rom.Table(CodeTable.LevelTrim)));
    }

    [Fact]
    public void TheImportedNumbersAre1Point0s()
    {
        // The hand-made copies the core's tests play by are the import's.
        var combat = Set.Singleton<CombatRecord>();
        Same(BattleData.Round, combat.Round);
        Same(BattleData.Field, combat.Field);
        Same(BattleData.Enemies, combat.Enemies);
        Same(BattleData.Rewards, combat.Rewards);
        Same(BattleData.Weapon, combat.Improvement);
        Same(BattleData.Spell, Set.Singleton<MagicRecord>().Improvement);
        var performance = Set.Get<SkillRecord>(new SkillId((int)Skill.Troubadour).Record).Actions!
            .SelectMany(a => a.Effects ?? []).OfType<PerformanceEffect>().Single();
        Same(BattleData.Performance, performance.Improvement);
        foreach (var stat in Enum.GetValues<Stat>())
        {
            var record = Set.Get<StatRecord>(StatId.Record(stat));
            Assert.Equal(stat == Stat.Dexterity ? BattleData.DexterityField : null, record.Field);
            Assert.Equal(stat == Stat.Dexterity ? BattleData.DexterityTurns : null, record.Turns);
        }

        static void Same<T>(T expected, T actual) =>
            Assert.Equal(JsonSerializer.Serialize(expected, PluginJson.Options), JsonSerializer.Serialize(actual, PluginJson.Options));
    }

    /// <summary>The port's code from before docs/systems/combat.md#a-turn, over every level and Dexterity.</summary>
    [Fact]
    public void TheNumbersGiveWhatTheCodeTheyCameOutOfGave()
    {
        var combat = Set.Singleton<CombatRecord>();
        var magic = Set.Singleton<MagicRecord>();
        for (var level = 0; level <= 15; level++)
        {
            var weapon = level < 6 ? (byte)((8 - level) * (8 - level)) : 5;
            Assert.Equal((int)(weapon * 0.1f) & 0xFF, combat.Improvement.Chance(level, made: true));
            Assert.Equal((int)((weapon >> 1) * 0.1f) & 0xFF, combat.Improvement.Chance(level, made: false));
            var performed = level < 6 ? (byte)((8 - level) * (8 - level)) : 8;
            Assert.Equal((byte)performed / 10, BattleData.Performance.Chance(level, made: true));
            Assert.Equal((byte)(performed >> 1) / 10, BattleData.Performance.Chance(level, made: false));
            var spell = level < 4 ? (byte)((5 - level) * (5 - level)) : 3;
            Assert.Equal((byte)(int)(spell * 0.1f), magic.Improvement.Chance(level, made: true));
            Assert.Equal((byte)(int)((spell >> 1) * 0.1f), magic.Improvement.Chance(level, made: false));
        }
        var dexterity = Set.Get<StatRecord>(StatId.Record(Stat.Dexterity));
        for (var value = -5; value <= 130; value++)
        {
            foreach (var toggle in new[] { false, true })
                Assert.Equal(value switch { <= 0 => 0, < 18 => 1, <= 24 => toggle ? 2 : 1, <= 29 => 2, <= 34 => toggle ? 3 : 2, _ => 3 },
                    TurnOrder.TurnsPerRound(dexterity, value, toggle));
        }
    }

    [Fact]
    public void EveryEnemyPaysEveryLivingMemberWholeUnlessAModSaysNot()
    {
        using var temp = new TempPlugins();
        // Rats that drop nothing, so the pool is the rats' own experience alone.
        PluginSet Modded(string name, string rewards) => PluginSet.Load([fixture.Data.Dir, temp.Add(name, ["aidyn"],
            ("combat.json", $$"""[{ "patch": "aidyn:combat/0", "rewards": {{rewards}} }]"""),
            ("rats.json", $$"""[{ "patch": "{{TestBattles.Rat}}", "sheet": { "lootCategory": 0 } }]"""))]);
        var rat = Set.Get<EntityRecord>(TestBattles.Rat).CharacterSheet.Experience;

        // 1.0's: all ten, fled or not, whole to each.
        var plain = Modded("plain", "{}");
        Assert.Equal((rat * 10, rat * 10), (Pool(plain, 0).Experience, Pool(plain, 2).Experience));

        var unpaid = Modded("unpaid", """{ "fledPay": false }""");
        Assert.Equal(BattleData.Rewards with { FledPay = false }, unpaid.Singleton<CombatRecord>().Rewards);
        Assert.Equal((rat * 10, rat * 8), (Pool(unpaid, 0).Experience, Pool(unpaid, 2).Experience));

        var (each, living) = Pool(Modded("shared", """{ "shared": true }"""), 0);
        Assert.True(living > 1);
        Assert.Equal(rat * 10 / living, each);
    }

    /// <summary>What each living member gains of the ten rats' battle, won with so many of them fled, and how many are living.</summary>
    private static (int Experience, int Living) Pool(PluginSet set, int fled)
    {
        var built = TestBattles.Plain(set);
        foreach (var rat in built.Battle.Combatants.Where(c => c.Hostile).Take(fled).ToList())
            built.Battle.Leave(rat);
        built.Battle.TallyRewards();
        return (built.Battle.ExperiencePool, built.Game.Party.Slots.Count(m => m is { IsDead: false }));
    }
}
