using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Db;
using HBHT.Rom.Engine;
using HBHT.Rom.Import;

namespace HBHT.Rom.Tests;

public class CharacterTablesTests
{
    [Theory]
    [MemberData(nameof(TestRoms.Versions), MemberType = typeof(TestRoms))]
    public void LevelsStartAtTheExperienceTheTableHolds(RomVersionId id)
    {
        var tables = CharacterTables.Read(TestRoms.Get(id));

        Assert.Equal(
            [0, 500, 2500, 7000, 15000, 27500, 45500, 70000, 102000, 142500, 192500, 253000, 325000, 409500, 507500, 620000, 748000, 892500,
                1054500, 1235000, 1435000, 1655500, 1897500, 2162000, 2450000, 2762500, 3100500, 3465000, 3857000, 4277500, 4727500, 5208000,
                5720000, 6264500, 6842500, 7455000, 8103000, 8787500, 9509500, 10270000, 11070000],
            tables.LevelExperience);
        Assert.Equal(CharacterTables.MaxLevel + 1, tables.LevelExperience.Count);
    }

    [Theory]
    [MemberData(nameof(TestRoms.Versions), MemberType = typeof(TestRoms))]
    public void StatCapsAreByStatWithTheLevelLast(RomVersionId id)
    {
        var tables = CharacterTables.Read(TestRoms.Get(id));

        Assert.Equal([30, 30, 30, 40, 30, 90, 40], tables.BaseStatCaps);
        Assert.Equal([40, 40, 40, 50, 40, 120, 40], tables.ModdedStatCaps);
    }

    /// <summary>The decomp's source has Merchant 7500 and Ranger 750. The ROMs, and the debug build's machine code, have 750 and 1000.</summary>
    [Theory]
    [MemberData(nameof(TestRoms.Versions), MemberType = typeof(TestRoms))]
    public void TrainingCostsAreTheRomsNotTheDecompsSource(RomVersionId id)
    {
        var tables = CharacterTables.Read(TestRoms.Get(id));

        Assert.Equal([12, 12, 24, 12, 12, 4, 500], tables.StatTrainingCosts);
        Assert.Equal([1500, 500, 1000, 750, 500, 750, 1000, 500, 1000, 1000, 1000, 1500], tables.SkillTrainingCosts);
        Assert.Equal(750, tables.SkillTrainingCosts[5]);
        Assert.Equal(1000, tables.SkillTrainingCosts[6]);
        Assert.Equal([0, 0, 0, 400, 600, 400, 0, 0, 600, 400, 0], tables.WeaponTrainingCosts);
    }

    /// <summary>Common's line numbers for the names are the same in 1.0, 1.1 and the debug build, though 1.1's table is longer.</summary>
    [Theory]
    [MemberData(nameof(TestRoms.Versions), MemberType = typeof(TestRoms))]
    public void StatsSkillsAndWeaponSkillsAreNamedByTheSameCommonLinesInEveryVersion(RomVersionId id)
    {
        var rom = TestRoms.Get(id);
        var db = GameDb.Read(rom);
        var tables = CharacterTables.Read(rom);

        Assert.Equal(["Intelligence", "Willpower", "Dexterity", "Endurance", "Strength", "Stamina", "Level"],
            CharacterImporter.BuildStats(db, tables).Select(s => s.Name));
        Assert.Equal(["Alchemist", "Diplomat", "Healer", "Loremaster", "Mechanic", "Merchant", "Ranger", "Stealth", "Thief", "Troubadour", "Warrior", "Wizard"],
            CharacterImporter.BuildSkills(db, tables).Select(s => s.Name));
        Assert.Equal(["Bite", "Breath", "Claw", "Hafted", "Missile", "Pole", "Spit", "Sting", "Sword", "Thrown", "Tusk", "Shield"],
            CharacterImporter.BuildWeaponSkills(db, tables).Select(s => s.Name));
    }
}

public sealed class CharacterImportTests(Na10Import fixture)
{
    private static readonly RecordId Footsteps2 = RecordId.Decimal(RecordTypes.Footsteps, 2);

    private static readonly RecordId Alaron = RecordId.Hex(RecordTypes.Entity, 0x023F);

    private PluginSet Set => fixture.Data.Set;

    private T Get<T>(string id) where T : class => Set.Get<T>(RecordId.Parse(id));

    [Fact]
    public void AlaronStartsAtLevelOneWithHisTrueNameFromTheRoogCinematic()
    {
        var alaron = Set.Get<EntityRecord>(Alaron);

        Assert.Equal("Alaron", alaron.Name);
        var sheet = alaron.CharacterSheet;
        Assert.Equal(1, sheet.Level);
        // Intelligence, Willpower, Dexterity, Endurance, Strength, Stamina: stats 0 to 5.
        Assert.Equal([18, 12, 15, 15, 15, 30], Enumerable.Range(0, 6).Select(n => sheet.Attributes[RecordIds.Stat(n)]));
        Assert.Equal(6, sheet.Attributes.Count);
        Assert.False(sheet.TrueName);
        Assert.Equal(RecordId.Decimal(RecordTypes.Flag, 590), sheet.TrueNameLearned);
        Assert.True(sheet.Heavy);
        Assert.Equal(((RecordId?)BaseAspects.Solar, RomIds.School(MagicSchool.Chaos), EntityCategory.Party),
            (sheet.Aspect, sheet.School, sheet.Category));
        Assert.Equal(2, sheet.Damage);
    }

    [Fact]
    public void AlaronIsTheEntityTheCodeNamesByDbPosition()
    {
        var db = GameDb.Read(TestRoms.Get(RomVersionId.Na10));
        Assert.Equal(new ItemId(0x023F), db.Entities[CharacterImporter.AlaronDbPosition].Id);
        Assert.Equal("Alaron", db.Entities[CharacterImporter.AlaronDbPosition].Name);
        Assert.Equal(0x24E, CharacterImporter.AlaronTrueNameFlag);
    }

    /// <summary>
    /// 1.0 gives a dialogue entity at place p of <c>DialogEntityList</c> the sound profile of the entity at place p of
    /// <c>EntityList</c> (<c>Wanderers.Alloc</c> stores <c>GetIdIndex</c>, <c>AudioKeys.ProcessPlayer</c> reads the entities' table with
    /// it). The base data's are all people's steps, kind 2.
    /// </summary>
    [Fact]
    public void ADialogueEntityHasTheProfileOfTheEntityAtItsPlace()
    {
        var db = GameDb.Read(TestRoms.Get(RomVersionId.Na10));
        string Json(BodySounds? s) => System.Text.Json.JsonSerializer.Serialize(s, PluginJson.Options);

        var amann = Set.Get<DbRecord>(DbRecordIds.For(db.DialogEntities[36].Id)!.Value);
        Assert.Equal("Amann", amann.Name);
        Assert.Equal(RecordId.Hex(RecordTypes.Entity, 0x1400), amann.Id);
        var peer = Set.Get<EntityRecord>(DbRecordIds.For(db.Entities[36].Id)!.Value);
        Assert.NotNull(peer.Sounds);
        Assert.Equal(Json(peer.Sounds), Json(amann.Sounds));

        // Every place the dialogue entities fill has a profile of the entities, and every one is people's steps.
        // (A twin is its entity, with the entity's own profile, so it is not at its place's.)
        for (var place = 0; place < db.DialogEntities.Count; place++)
        {
            if (DbRecordIds.Twins.ContainsKey(db.DialogEntities[place].Id.Value))
                continue;
            var talker = Set.Get<DbRecord>(DbRecordIds.For(db.DialogEntities[place].Id)!.Value);
            var entity = Set.Get<EntityRecord>(DbRecordIds.For(db.Entities[place].Id)!.Value);
            Assert.Equal(Json(entity.Sounds), Json(talker.Sounds));
            Assert.True(talker.Sounds is null || talker.Sounds.Footsteps == Footsteps2, $"{talker.Name} steps as {talker.Sounds?.Footsteps}");
        }

        // The dialogue entities that monster parties walk as.
        var walkers = Set.All<ChunkRecord>(RecordTypes.Chunk).SelectMany(m => m.Objects).OfType<PartyObject>()
            .Select(p => p.Entity).Where(e => e.Key.StartsWith("0x14", StringComparison.Ordinal)).Distinct().ToList();
        // (16 of what were 18: two of the walkers were twins, which are their entities now.)
        Assert.Equal(16, walkers.Count);
        Assert.All(walkers, w => Assert.Equal(Footsteps2, Set.Get<DbRecord>(w).Sounds?.Footsteps));
    }

    [Fact]
    public void OnlyAlaronHasATrueNameFlag()
    {
        var entities = Set.All<EntityRecord>(RecordTypes.Entity).ToList();

        // 221 entities with sheets and the 33 dialogue entities that are not an entity too: 254.
        Assert.Equal(254, entities.Count);
        Assert.Equal([Alaron], entities.Where(e => e.Sheet?.TrueNameLearned is not null).Select(e => e.Id));
    }

    /// <summary>The flags of each recruitable member (<c>Party::CheckFlags</c>), from the engine's table in 1.0, and whose sheets the game keeps.</summary>
    [Fact]
    public void EveryRecruitableMemberHasTheFlagsTheEngineKeepsForThem()
    {
        (string Name, int Joined, int? Left, int Died, bool Kept)[] expected =
        [
            ("Farris", 455, 456, 450, false),
            ("Abrecan", 89, 685, 615, true),
            ("Arturo", 247, 689, 614, true),
            ("Baird", 380, 690, 623, false),
            ("Becan", 375, 697, 618, true),
            ("Brenna", 92, null, 613, false),
            ("Donovan", 382, 691, 620, false),
            ("Dougal", 574, 695, 582, false),
            ("Godric", 90, 686, 616, true),
            ("Keelin", 265, 688, 619, true),
            ("Niesen", 412, 692, 448, false),
            ("Rheda", 91, 687, 617, false),
            ("Sholeh", 523, 694, 622, false),
        ];

        var members = Set.All<EntityRecord>(RecordTypes.Entity).Where(e => e.Member is not null).ToList();
        Assert.Equal(expected.Select(e => e.Name).Order(), members.Select(e => e.Name).Order());
        foreach (var (name, joined, left, died, kept) in expected)
        {
            var member = members.Single(e => e.Name == name).Member!;
            Assert.Equal(RecordId.Decimal(RecordTypes.Flag, joined), member.Joined);
            Assert.Equal(left is { } l ? RecordId.Decimal(RecordTypes.Flag, l) : null, member.Left);
            Assert.Equal(RecordId.Decimal(RecordTypes.Flag, died), member.Died);
            Assert.Equal(kept, member.Kept);
        }

        // Alaron and Trahern are in the party, but not by flags the engine keeps.
        Assert.Null(Set.Get<EntityRecord>(Alaron).Member);
        Assert.Null(Set.Get<EntityRecord>(RecordId.Hex(RecordTypes.Entity, 0x0239)).Member);
    }

    /// <summary>
    /// A recruit joins with one weapon and fights with another (the entity's first and third weapon slots), which the original's
    /// <c>Party::AddMember</c> and enemy build read apart: the five whose two differ.
    /// </summary>
    [Fact]
    public void FiveRecruitsJoinWithOneWeaponAndFightWithAnother()
    {
        string? Name(RecordId? id) => id is { } i ? Set.Get<ItemRecord>(i).Name : null;
        (string? Joins, string? Spare, string? Fights) Weapons(string name)
        {
            var w = Set.All<EntityRecord>(RecordTypes.Entity).Single(e => e.Name == name).CharacterSheet.Weapons;
            return (Name(w.Joins), Name(w.Spare), Name(w.Fights));
        }

        Assert.Equal(("Broadsword", null, "Javelin"), Weapons("Abrecan"));
        Assert.Equal(("Great Axe", null, "Javelin"), Weapons("Baird"));
        Assert.Equal(("Battle Axe", null, "Long Bow"), Weapons("Becan"));
        Assert.Equal(("Short Sword", "Dagger", "Short Bow"), Weapons("Keelin"));
        Assert.Equal(("Sabre", "War Hammer", "Long Bow"), Weapons("Sholeh"));
    }

    /// <summary>The four dialogue entities that are an entity too have its sheet; every other dialogue entity has none and notices at 10.</summary>
    [Fact]
    public void TheFourTwinsHaveSheetsAndEveryOtherFormerDialogueEntityHasNoneAndPerceptionTen()
    {
        var entities = Set.All<EntityRecord>(RecordTypes.Entity).ToList();
        foreach (var (name, id) in new[] { ("Cadme", 0x02DD), ("Pochanargat", 0x0224), ("Tamberlain", 0x0214), ("Xibid", 0x02DB) })
        {
            var twin = Set.Get<EntityRecord>(RecordId.Hex(RecordTypes.Entity, id));
            Assert.Equal(name, twin.Name);
            Assert.NotNull(twin.Sheet);
        }
        // The twins' own dialogue entity records (0x1404, 0x1406, 0x1418, 0x1419) are not made.
        Assert.DoesNotContain(entities, e => e.Id.Key is "0x1404" or "0x1406" or "0x1418" or "0x1419");

        var speakers = entities.Where(e => e.Id.Key.StartsWith("0x14", StringComparison.Ordinal)).ToList();
        Assert.Equal(33, speakers.Count);
        Assert.All(speakers, e =>
        {
            Assert.Null(e.Sheet);
            Assert.Equal(10, e.Perception);
        });
        // Everything else has a sheet.
        Assert.All(entities.Except(speakers), e => Assert.NotNull(e.Sheet));
    }

    [Fact]
    public void AlaronsSkillsAndGearAreThoseOfTheRecord()
    {
        var alaron = Set.Get<EntityRecord>(Alaron);

        var sheet = alaron.CharacterSheet;
        Assert.Equal((3, 1, 1, 1), (sheet.Skills[RecordIds.Skill(10)], sheet.Skills[RecordIds.Skill(11)], sheet.Skills[RecordIds.Skill(7)], sheet.Skills[RecordIds.Skill(9)]));
        // No natural weapons: a skill missing from the map can never be learnt, as a zero is one that has not been yet.
        Assert.Equal(
            new Dictionary<RecordId, int>
            {
                [RomIds.WeaponSkill(WeaponClass.Hafted)] = 1, [RomIds.WeaponSkill(WeaponClass.Missile)] = 3, [RomIds.WeaponSkill(WeaponClass.Pole)] = 0,
                [RomIds.WeaponSkill(WeaponClass.Sword)] = 3, [RomIds.WeaponSkill(WeaponClass.Thrown)] = 0,
            }.OrderBy(k => k.Key.Key),
            sheet.WeaponSkills.Where(k => k.Key != RecordIds.WeaponSkill(11)).OrderBy(k => k.Key.Key));
        Assert.Equal(3, sheet.WeaponSkills[RecordIds.WeaponSkill(11)]);

        Assert.Equal(new EntityWeapons(RecordId.Hex(RecordTypes.Item, 0x072C), RecordId.Hex(RecordTypes.Item, 0x0711), null), sheet.Weapons);
        Assert.Equal(RecordId.Hex(RecordTypes.Item, 0x0501), sheet.Armor);
        Assert.Equal(RecordId.Hex(RecordTypes.Item, 0x0612), sheet.Shield);
    }

    [Fact]
    public void ACharacterWhoCantLearnASkillHasNoLevelInIt()
    {
        var brenna = Get<EntityRecord>("aidyn:entity/0x0243");
        var farris = Get<EntityRecord>("aidyn:entity/0x0299");

        Assert.Equal("Brenna", brenna.Name);
        Assert.DoesNotContain(RecordIds.WeaponSkill(11), brenna.CharacterSheet.WeaponSkills.Keys);
        Assert.Equal("Farris", farris.Name);
        Assert.DoesNotContain(RecordIds.Skill(11), farris.CharacterSheet.Skills.Keys);
    }

    [Fact]
    public void EmptySpellSlotsAreDroppedAndKnownOnesKeepTheirOrder()
    {
        var db = GameDb.Read(TestRoms.Get(RomVersionId.Na10));
        var entities = Set.All<EntityRecord>(RecordTypes.Entity).Where(e => e.Sheet is not null).ToDictionary(e => e.Id);

        foreach (var rom in db.Entities)
        {
            var known = Enumerable.Range(0, 5).Where(i => !rom.Spells[i].IsNone).ToList();
            var spells = entities[DbRecordIds.For(rom.Id)!.Value].Sheet!.Spells;
            Assert.Equal(known.Select(i => DbRecordIds.For(rom.Spells[i])!.Value), spells.Keys);
            Assert.Equal(known.Select(i => (int)rom.SpellLevels[i]), spells.Values);
            Assert.All(spells, s => Assert.Equal(RecordTypes.Spell, s.Key.Type));
        }
        Assert.Contains(entities.Values, e => e.Sheet!.Spells.Count > 0);
        Assert.Contains(entities.Values, e => e.Sheet!.Spells.Count == 0);
    }

    [Fact]
    public void EveryEntitysWeaponSlotsKeepTheirPositions()
    {
        var entities = Set.All<EntityRecord>(RecordTypes.Entity).Where(e => e.Sheet is not null).Select(e => e.Sheet!).ToList();

        Assert.All(entities, e => Assert.Equal(3, e.Weapons.Slots.Count));
        Assert.All(entities, e => Assert.All(e.Weapons.Slots, w => Assert.True(w is null || w.Value.Type == RecordTypes.Item)));
        Assert.Contains(entities, e => e.Weapons.Joins is null && e.Weapons.Fights is not null || e.Weapons.Joins is not null && e.Weapons.Spare is null);
    }

    [Fact]
    public void ResistancesNameAnElementAndMultiplyDamageInQuarters()
    {
        var entities = Set.All<EntityRecord>(RecordTypes.Entity).Where(e => e.Sheet is not null).Select(e => e.Sheet!).ToList();

        Assert.All(entities, e =>
        {
            Assert.InRange(e.Resistances.Count, 0, 2);
            Assert.All(e.Resistances, r =>
            {
                Assert.Equal(RecordTypes.Element, r.Key.Type);
                Assert.True(Set.Contains(r.Key));
                Assert.InRange(r.Value, 0f, 2.5f);
                Assert.Equal(0f, r.Value * 4 % 1f);
            });
        });
        Assert.Contains(entities, e => e.Resistances.Count > 0);
    }

    [Fact]
    public void ExperienceIsFiftyPerPointOfTheRewardByte()
    {
        var db = GameDb.Read(TestRoms.Get(RomVersionId.Na10));
        var entities = Set.All<EntityRecord>(RecordTypes.Entity).Where(e => e.Sheet is not null).ToDictionary(e => e.Id);

        Assert.All(db.Entities, rom =>
        {
            var entity = entities[DbRecordIds.For(rom.Id)!.Value];
            Assert.Equal(rom.ExpReward * 50, entity.Sheet!.Experience);
            // The chest byte names the chest DB's ID 0x7FF + the byte (Combat.AddChestLoot), none for 0.
            Assert.Equal((rom.Unk55, rom.LootCategory == 0 ? null : (RecordId?)RecordId.Hex(RecordTypes.Loot, 0x7FF + rom.LootCategory)),
                (entity.Perception, entity.Sheet.Loot));
        });
    }

    [Fact]
    public void EntitiesAreStillReadableAsDbRecordsByTheirNamesAndPortraits()
    {
        var alaron = Set.Get<DbRecord>(Alaron);
        var entity = Set.Get<EntityRecord>(Alaron);

        Assert.Equal(("Alaron", RecordId.Hex(RecordTypes.Image, 0x0108)), (alaron.Name, alaron.Portrait));
        Assert.Equal((entity.Name, entity.Portrait), (alaron.Name, alaron.Portrait));
    }

    [Fact]
    public void ASpellsTrainingCostIsItsExperienceByteTimesFifty()
    {
        var immolation = Get<SpellRecord>("aidyn:spell/0x033D");

        Assert.Equal("Immolation", immolation.Name);
        Assert.Equal((RomIds.School(MagicSchool.Elemental), 4, 8, 200), (immolation.School, immolation.Wizard, immolation.Stamina, immolation.TrainingCost));

        var db = GameDb.Read(TestRoms.Get(RomVersionId.Na10));
        var spells = Set.All<SpellRecord>(RecordTypes.Spell).ToDictionary(s => s.Id);
        Assert.Equal(db.Spells.Count, spells.Count);
        Assert.All(db.Spells, rom =>
        {
            var spell = spells[DbRecordIds.For(rom.Id)!.Value];
            Assert.Equal(rom.ExpModifier * 50, spell.TrainingCost);
            // 3 and 4, the two for an aspect, are the aspect the target needs (docs/systems/magic.md#the-records): Aura of Death a Solar one and Solar Wrath a Lunar.
            Assert.Equal((rom.Special is 3 or 4 ? 0 : (int)rom.Special, rom.Special switch { 3 => BaseAspects.Solar, 4 => BaseAspects.Lunar, _ => (RecordId?)null }),
                ((int)spell.Special, spell.NeedsAspect));
            // The DB has Teleportation as one of the party's, and CanCast (0x80060C38) its caster's alone, by its kind.
            Assert.Equal(spell.Name == "Teleportation" ? SpellTargetCount.Self : (SpellTargetCount)(int)rom.TargetCount, spell.Targeting.Targets);
        });
    }

    [Fact]
    public void TheSevenStatsHaveNamesCapsAndCosts()
    {
        var stats = Enumerable.Range(0, 7).Select(n => Get<StatRecord>($"aidyn:stat/{n}")).ToList();

        Assert.Equal(["Intelligence", "Willpower", "Dexterity", "Endurance", "Strength", "Stamina", "Level"], stats.Select(s => s.Name));
        Assert.Equal([30, 30, 30, 40, 30, 90, 40], stats.Select(s => s.BaseCap));
        Assert.Equal([40, 40, 40, 50, 40, 120, 40], stats.Select(s => s.Cap));
        Assert.Equal([12, 12, 24, 12, 12, 4, null], stats.Select(s => s.TrainingCost));
        Assert.All(stats.Take(6), s => Assert.False(string.IsNullOrWhiteSpace(s.Description)));
        Assert.Null(stats[6].Description);
        Assert.Equal(Set.Get<StringsRecord>(RecordId.Decimal(RecordTypes.Strings, (int)RomStringTable.Stats)).Lines, stats.Take(6).Select(s => s.Description));
    }

    [Fact]
    public void TheTwelveSkillsHaveNamesDescriptionsAndCosts()
    {
        var skills = Enumerable.Range(0, 12).Select(n => Get<SkillRecord>($"aidyn:skill/{n}")).ToList();

        Assert.Equal(["Alchemist", "Diplomat", "Healer", "Loremaster", "Mechanic", "Merchant", "Ranger", "Stealth", "Thief", "Troubadour", "Warrior", "Wizard"],
            skills.Select(s => s.Name));
        Assert.Equal([1500, 500, 1000, 750, 500, 750, 1000, 500, 1000, 1000, 1000, 1500], skills.Select(s => s.TrainingCost));
        Assert.Equal(750, skills[5].TrainingCost);
        Assert.Equal(1000, skills[6].TrainingCost);
        Assert.All(skills, s => Assert.Equal((10, 15), (s.BaseCap, s.Cap)));
        var lines = Set.Get<StringsRecord>(RecordId.Decimal(RecordTypes.Strings, (int)RomStringTable.Skills)).Lines;
        Assert.Equal(lines.Take(12), skills.Select(s => s.Description));
    }

    [Fact]
    public void TheWeaponSkillsAreTheClassesAndTheShield()
    {
        var skills = Enumerable.Range(0, 12).Select(n => Get<SkillRecord>($"aidyn:weaponskill/{n}")).ToList();

        Assert.Equal(["Bite", "Breath", "Claw", "Hafted", "Missile", "Pole", "Spit", "Sting", "Sword", "Thrown", "Tusk", "Shield"], skills.Select(s => s.Name));
        Assert.Equal([0, 0, 0, 400, 600, 400, 0, 0, 600, 400, 0, 500], skills.Select(s => s.TrainingCost));
        Assert.All(skills, s => Assert.Equal((10, 15), (s.BaseCap, s.Cap)));

        var lines = Set.Get<StringsRecord>(RecordId.Decimal(RecordTypes.Strings, (int)RomStringTable.Skills)).Lines;
        Assert.Equal([null, null, null, lines[12], lines[13], lines[14], null, null, lines[15], lines[16], null, lines[17]], skills.Select(s => s.Description));
    }

    [Fact]
    public void ProgressionHoldsTheLevelsTheAwardAndTheTrainingPrices()
    {
        var rom = TestRoms.Get(RomVersionId.Na10);
        var progression = Get<ProgressionRecord>("aidyn:progression/0");
        var db = GameDb.Read(rom);

        Assert.Equal(CharacterTables.Read(rom).LevelExperience, progression.Levels);
        Assert.Equal(41, progression.Levels.Count);
        Assert.Equal(1.5f, progression.ExperienceAward);
        Assert.Equal((200, 40, 0.8f, 10), (progression.Training.FirstLevelGold, progression.Training.GoldPerLevel, progression.Training.TrainerExp, progression.Training.SpellMaxLevel));

        var oriana = Assert.Single(Set.All<EntityRecord>(RecordTypes.Entity), e => e.TrainsFree);
        Assert.Equal(RecordId.Hex(RecordTypes.Entity, 0x0236), oriana.Id);
        Assert.Equal("Oriana", oriana.Name);
        // shopkeepNotOriana adds 0x200 to entityList[144].
        Assert.Equal(new ItemId((ushort)(0x200 + rom.Table(CodeTable.EntityList)[CharacterImporter.OrianaDbPosition])), db.Entities[CharacterImporter.OrianaDbPosition].Id);
    }

    [Fact]
    public void TheCatalogSummarisesTheNewRecordsAndFindsWhatTheEntitiesName()
    {
        var catalog = PluginCatalog.Build(Set);

        Assert.Equal("Alaron", catalog.Find(Alaron)!.Summary);
        Assert.Equal("Immolation", catalog.Find(RecordId.Hex(RecordTypes.Spell, 0x033D))!.Summary);
        Assert.Contains("Intelligence", catalog.Find(RecordId.Decimal(RecordTypes.Stat, 0))!.Summary);
        Assert.Contains("Merchant", catalog.Find(RecordId.Decimal(RecordTypes.Skill, 5))!.Summary);
        Assert.Contains("41 levels", catalog.Find(RecordId.Decimal(RecordTypes.Progression, 0))!.Summary);

        Assert.Contains(catalog.ReferencesTo(RecordId.Hex(RecordTypes.Item, 0x072C)), r => r.From == Alaron && r.Path == "sheet.weapons.joins");
        Assert.Contains(catalog.ReferencesTo(RecordId.Hex(RecordTypes.Item, 0x0612)), r => r.From == Alaron && r.Path == "sheet.shield");
        Assert.Contains(catalog.ReferencesTo(RecordId.Decimal(RecordTypes.Flag, 590)), r => r.From == Alaron && r.Path == "sheet.trueNameLearned");
        // The progression no longer names Oriana: she trains free by her own entity (TrainsFree).
        Assert.DoesNotContain(catalog.ReferencesTo(RecordId.Hex(RecordTypes.Entity, 0x0236)), r => r.From == RecordId.Decimal(RecordTypes.Progression, 0));
        Assert.Equal("Oriana", catalog.Find(RecordId.Hex(RecordTypes.Entity, 0x0236))!.Summary);
    }

    [Fact]
    public void EveryEntityHasTheBodyTheRomsModelTableGivesIt()
    {
        var models = EntityModels.Read(TestRoms.Get(RomVersionId.Na10)).Entities.ToDictionary(m => DbRecordIds.For(m.Entity)!.Value);
        var entities = Set.All<EntityRecord>(RecordTypes.Entity).ToList();

        Assert.Equal(254, entities.Count);
        entities = [.. entities.Where(e => e.Sheet is not null)];
        Assert.Equal(221, entities.Count);
        Assert.Equal(entities.Count, models.Count);
        Assert.All(entities, e =>
        {
            var model = models[e.Id];
            // The body also says whether its weapons are in its model, which hand it holds a bow in and whether it falls straight, which come from
            // the code, not the model table.
            Assert.Equal(new EntityBody(RecordId.Hex(RecordTypes.Actor, model.Actor), model.Radius, model.Scale, model.Height, model.Strike, Alpha: model.Alpha),
                e.Body! with { WeaponsModelled = false, BowHand = BowHand.Usual, FallsStraight = false });
            Assert.NotNull(Set.TryGet<ActorRecord>(e.Body!.Actor));
            Assert.Equal(e.Body, Set.Get<DbRecord>(e.Id).Body);
        });
    }

    // EntityBody.ShadowAlpha (0x8006C798) gives the entity list's places 0xAF-0xB5 and 0xC0 an alpha of 0x7F, and every other 0xFF.
    [Fact]
    public void TheSevenBossesAndTheSpiritWolfHaveBodiesOfHalfAlphaAndEveryOtherIsWhole()
    {
        var rom = TestRoms.Get(RomVersionId.Na10);
        var list = rom.Table(CodeTable.EntityList).ToArray();
        var half = new[] { 0xAF, 0xB0, 0xB1, 0xB2, 0xB3, 0xB4, 0xB5, 0xC0 }.Select(place => DbRecordIds.For(ItemId.Of(DbType.Entity, list[place]))!.Value).ToHashSet();
        Assert.Equal(8, half.Count);
        // Their places are the seven who fight on actor 0x33DB and the Spirit Wolf (entity 0x0287).
        Assert.Contains(RecordId.Hex(RecordTypes.Entity, 0x0287), half);

        var entities = Set.All<EntityRecord>(RecordTypes.Entity).ToList();
        Assert.Equal(8, entities.Count(e => e.Body!.Alpha == 127));
        Assert.All(entities, e => Assert.Equal(half.Contains(e.Id) ? 127 : 255, e.Body!.Alpha));
        Assert.All(entities.Where(e => half.Contains(e.Id) && e.Id != RecordId.Hex(RecordTypes.Entity, 0x0287)),
            e => Assert.Equal(RecordId.Hex(RecordTypes.Actor, 0x33DB), e.Body!.Actor));
    }

    [Fact]
    public void DialogueEntitiesHaveTheirTableBodiesWithTheCodesRadiusAndTheBatWhereTheTableLacksThem()
    {
        var rom = TestRoms.Get(RomVersionId.Na10);
        var models = EntityModels.Read(rom).DialogEntities.ToDictionary(m => DbRecordIds.For(m.Entity)!.Value);
        // The four twins are entities with sheets, and their bodies are the entities'.
        var records = GameDb.Read(rom).DialogEntities.Where(e => !DbRecordIds.Twins.ContainsKey(e.Id.Value)).Select(e => DbRecordIds.For(e.Id)).Where(id => id is not null)
            .Select(id => id!.Value).Distinct().ToList();

        Assert.Equal(33, records.Count);
        var fallback = new EntityBody(RecordId.Hex(RecordTypes.Actor, 0x2D4A), 0.55f, 1, 1);
        var without = new List<RecordId>();
        foreach (var id in records)
        {
            var body = Set.Get<DbRecord>(id).Body;
            if (models.TryGetValue(id, out var model))
                Assert.Equal(new EntityBody(RecordId.Hex(RecordTypes.Actor, model.Actor), 0.55f, model.Scale, model.Height), body);
            else
            {
                without.Add(id);
                Assert.Equal(fallback, body);
            }
            Assert.NotNull(Set.TryGet<ActorRecord>(body!.Actor));
        }
        // Two of the five without a table body were twins, whose bodies are their entities'.
        Assert.Equal(3, without.Count);
        Assert.Equal(30, records.Count - without.Count);
    }
}
