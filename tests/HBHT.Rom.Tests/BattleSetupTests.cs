using System.Globalization;
using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Rng;
using HBHT.Core.Trek;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Db;
using HBHT.Rom.Import;

namespace HBHT.Rom.Tests;

/// <summary>
/// A battle's setup and ending as the importer writes them (docs/systems/combat.md#the-arenas, #in-and-out, saves.md#map-objects-memory):
/// Sholeh's spawn, fleeing by where a battle comes from, the chest byte, map objects' memory, the Goblin Ambush's spared loss and whose
/// death loses, and the core's tests' hand-made copies of them.
/// </summary>
public sealed class BattleSetupTests(Na10Import fixture)
{
    private PluginSet Set => fixture.Data.Set;

    private CombatRecord Combat => Set.Singleton<CombatRecord>();

    private SpawnRules Spawns => Combat.Spawns!;

    [Fact]
    public void SholehStartsAtTheLetterDAsShedid()
    {
        var sholeh = Assert.Single(Set.All<EntityRecord>(RecordTypes.Entity), e => e.Combat?.FightsForParty == true);
        Assert.Equal(3, sholeh.Combat!.SpawnLetter![0] - 'a');
    }

    [Fact]
    public void EachSourceMayFleeAsItDid()
    {
        var fleeing = Combat.Fleeing!;
        var party = Set.All<ChunkRecord>(RecordTypes.Chunk).SelectMany(c => c.Objects.OfType<EncounterObject>().Select(o => (c, o))).First();
        var id = ChunkRecord.ObjectId(party.c.Id, party.o.Index);
        // WithParty, CampAmbush and Against allowed, refused and allowed it; Scripted, unless the script was a cut-scene.
        Assert.True(BattleSetup.WithParty(BattleSource.Wanderer, id, party.o, null, null, ambush: true).CanFleeBy(fleeing));
        Assert.True(BattleSetup.WithParty(BattleSource.Encounter, id, party.o, null, null, ambush: false).CanFleeBy(fleeing));
        Assert.False(BattleSetup.CampAmbush(null, null, Set, Core.GameState.NewGame(Set).Party).CanFleeBy(fleeing));
        foreach (var cutScene in new[] { false, true })
        {
            var scripted = BattleSetup.Scripted([], null, 0, 0, cutScene, null);
            Assert.Equal(!cutScene, scripted.CanFleeBy(fleeing));
            Assert.True(scripted.Against(id, party.o, Spawns.Front).CanFleeBy(fleeing));
        }
    }

    [Fact]
    public void EveryEnemysChestIsTheLootTableItsByteNamed()
    {
        var db = GameDb.Read(TestRoms.Get(RomVersionId.Na10));
        var entities = Set.All<EntityRecord>(RecordTypes.Entity).Where(e => e.Sheet is not null).ToDictionary(e => e.Id);
        var chests = 0;
        foreach (var rom in db.Entities)
        {
            var sheet = entities[DbRecordIds.For(rom.Id)!.Value].Sheet!;
            // Battle.ChestOf: the loot record 0x7FF + the byte, for a byte that isn't 0.
            var old = rom.LootCategory != 0 ? Set.TryGet<LootRecord>(RecordId.Hex(RecordTypes.Loot, 0x7FF + rom.LootCategory)) : null;
            var now = sheet.Loot is { } chest ? Set.TryGet<LootRecord>(chest) : null;
            Assert.Same(old, now);
            if (now is not null)
                chests++;
        }
        Assert.True(chests > 100, $"{chests} enemies have a chest.");
    }

    [Fact]
    public void MapObjectsRememberAsLongAsTheyDid()
    {
        var memory = Core.GameState.NewGame(Set).Memory;
        // MapObjectMemory.Slots, Long (lines, checks, containers, and a recall), Short (the beaten) and PutOutLoads as they were.
        Assert.Equal(19, memory.Rules.Slots);
        Assert.Equal([10, 10, 10, 3, 16], new[] { MemoryKind.RandomLine, MemoryKind.SkillCheck, MemoryKind.Opened, MemoryKind.Beaten, MemoryKind.PutOut }
            .Select(memory.Lifetime));
        Assert.Equal(BattleData.Memory, memory.Rules);
    }

    [Fact]
    public void TheGoblinAmbushSparesThePartyAsItDid()
    {
        var game = Core.GameState.NewGame(Set);
        var strings = Set.All<StringsRecord>(RecordTypes.Strings).Single(s => s.Key == "Combat");
        var script = Set.Get<ScriptRecord>(RecordId.Hex(RecordTypes.Script, 0x0365)).BattleRules!;
        var npcs = Set.All<ChunkRecord>(RecordTypes.Chunk).SelectMany(c => c.Objects.OfType<NpcObject>())
            .Where(n => n.Won == RecordId.Decimal(RecordTypes.Flag, 978)).Select(n => n.BattleRules!).ToList();
        Assert.Equal(3, npcs.Count);
        foreach (var rules in npcs.Prepend(script))
        {
            // Battle.SparedLine (the combat strings' 0x74), Battle.SparedFrames, and GameState.WakeNextMorning's 6:00.
            Assert.Equal((strings.Lines[0x74 / 4], 120, 6), (rules.SparedLine, rules.SparedFrames, rules.Wakes));
        }

        // WakeNextMorning as it was, at each hour of a year.
        var clock = game.Clock;
        for (var time = 0u; time < clock.Year; time += Core.Calendar.GameClock.Hour * 5 + 7)
        {
            clock.Time = time;
            var old = (uint)((time - time % Core.Calendar.GameClock.Day + Core.Calendar.GameClock.Day + 6 * (ulong)Core.Calendar.GameClock.Hour) % clock.Year);
            game.WakeNextDay(script.Wakes!.Value);
            Assert.Equal(old, clock.Time);
        }
    }

    [Fact]
    public void ABattleHangsOnTheLeaderAndTheHandMadeRecordsAreTheImports()
    {
        Assert.Equal(BattleLoss.Leader, Combat.Loses);
        Assert.Equal(BattleData.Fleeing, Combat.Fleeing);
        Assert.Equal(BattleData.Spawns.KeyTemplate, Spawns.KeyTemplate);
        Assert.Equal((BattleData.Spawns.Party, BattleData.Spawns.Enemies), (Spawns.Party, Spawns.Enemies));
        Assert.Equal(BattleData.Spawns.Sets, Spawns.Sets);
        Assert.Equal(BattleData.Spawns.Paces, Spawns.Paces);
        Assert.Equal(BattleData.Spawns.Reserves, Spawns.Reserves);
        Assert.Equal(BattleData.Spawns.Approaches, Spawns.Approaches);
        Assert.Equal((BattleData.Spawns.Front, BattleData.Spawns.Behind, BattleData.Spawns.Ambush), (Spawns.Front, Spawns.Behind, Spawns.Ambush));
        Assert.Equal(BattleData.Spawns.RangerShifts, Spawns.RangerShifts);
    }

    [Fact]
    public void AModsBattleLostOnlyWithEveryoneFightsOnPastItsLeader()
    {
        using var temp = new TempPlugins();
        var everyone = PluginSet.Load([fixture.Data.Dir, temp.Add("everyone", ["aidyn"],
            ("combat.json", """[{ "patch": "aidyn:combat/0", "loses": "Everyone" }]"""))]);
        Assert.Equal(BattleLoss.Everyone, everyone.Singleton<CombatRecord>().Loses);

        foreach (var (plugins, loses) in new[] { (Set, BattleLoss.Leader), (everyone, BattleLoss.Everyone) })
        {
            var built = TestBattles.Plain(plugins);
            var battle = built.Battle;
            var members = battle.Combatants.Where(c => !c.Hostile).ToList();
            Assert.True(members.Count > 1);
            var leader = Assert.Single(members, c => c.Sheet == built.Game.Party.Leader);

            Kill(battle, leader);
            battle.EndTurn(battle.Current!);
            if (loses == BattleLoss.Leader)
            {
                Assert.Equal(CombatState.Defeat, battle.State);
                continue;
            }
            Assert.NotEqual(CombatState.Defeat, battle.State);
            foreach (var member in members.Where(m => m != leader))
                Kill(battle, member);
            battle.EndTurn(battle.Current!);
            Assert.Equal(CombatState.Defeat, battle.State);
        }
    }

    private static void Kill(Battle battle, Combatant c)
    {
        c.Sheet.TakeDamage(1000, c);
        battle.Death(c);
        battle.FreeBody(c);
    }
}
