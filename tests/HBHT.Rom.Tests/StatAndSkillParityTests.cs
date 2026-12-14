using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Core;
using HBHT.Core.Calendar;
using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Core.Magic;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;
using HBHT.Rom.Rig;

namespace HBHT.Rom.Tests;

/// <summary>
/// The base plugin through characters that hold their stats and skills by record (docs/systems/characters.md#a-mods-own-stats-and-skills), against
/// the port's code from when they held 1.0's seven stats and 24 skills in fixed rows, which this keeps a copy of: every sheet as it starts, the
/// Party tab's, the trainer's and the battle's lists, saves of format 2 and their round trip, a cast's chance and a resist roll's score, what can be
/// wielded and worn, and a script's check of each skill.
/// </summary>
public sealed class StatAndSkillParityTests(Na10Import fixture)
{
    private PluginSet Set => fixture.Data.Set;

    private CharacterRules Rules => _rules ??= CharacterRules.From(Set);

    private CharacterRules? _rules;

    private IEnumerable<EntityRecord> Sheets => Set.All<EntityRecord>(RecordTypes.Entity).Where(e => e.Sheet is not null);

    private Character Create(EntityRecord entity) => Character.Create(entity, Rules, id => Set.Get<SpellRecord>(id));

    // ---- The code as it was ----

    // SkillSlots.Slot: the original's skill 0–11 in slots 0–11, weapon skill 0–11 (the shield 11) in 12–23.
    private static int? OldSlot(RecordId skill) =>
        skill.Namespace != RecordId.BaseNamespace || !int.TryParse(skill.Key, out var n) ? null
            : skill.Type == RecordTypes.Skill && n is >= 0 and < 12 ? n
            : skill.Type == RecordTypes.WeaponSkill && n is >= 0 and < 12 ? 12 + n
            : null;

    // Character.Create's rows: the six attributes by their records and the sheet's level; the 24 skills as SkillSlots.ToArray placed them.
    private static int[] OldStats(EntitySheet sheet) =>
        [.. Enumerable.Range(0, 6).Select(i => sheet.Attribute(RecordId.Decimal(RecordTypes.Stat, i))), sheet.Level];

    private static int?[] OldSkills(EntitySheet sheet)
    {
        var row = new int?[24];
        foreach (var (skill, level) in sheet.Skills.Concat(sheet.WeaponSkills))
        {
            if (OldSlot(skill) is { } slot)
                row[slot] = level;
        }
        return row;
    }

    // PartyMenuRows.Stats and Skills: Enum.GetValues<Stat>() but the Level, and SkillId.All above base 0, an icon for slots below 12.
    private static IEnumerable<(Stat, string, int, int)> OldStatRows(Character c) =>
        Enumerable.Range(0, 6).Select(i => Stat.Original[i]).Select(s => (s, c.Rules[s].Name, c.Stats.Base(s), c.Stats.RawModified(s) - c.Stats.RawBase(s)));

    private static IEnumerable<(SkillId, string, RecordId?, int, int)> OldSkillRows(Character c) =>
        Enumerable.Range(0, 24).Select(slot => (Slot: slot, Skill: SkillId.Original[slot])).Where(s => c.Skills.Base(s.Skill) > 0)
            .Select(s => (s.Skill, c.Rules[s.Skill].Name, s.Slot < 12 ? c.Rules[s.Skill].Icon : null, c.Skills.Base(s.Skill),
                c.Skills.Modified(s.Skill) - c.Skills.Base(s.Skill)));

    // SkillActions.InBattle, by SkillId.All.
    private static IEnumerable<SkillActionChoice> OldInBattle(Character member, PartyInventory inventory)
    {
        for (var slot = 0; slot < 24; slot++)
        {
            var skill = SkillId.Original[slot];
            var level = member.Skills.Modified(skill);
            if (level == 0 || member.Rules[skill].Actions is not { } actions)
                continue;
            foreach (var action in actions)
            {
                if (!action.Places.HasFlag(SkillActionPlaces.Battle) || action.Uses?.All(u => inventory.Count(u.Item) >= u.Count) == false)
                    continue;
                if (action.Offered is { } offered && member.Stats.Modified(Stat.Stamina) < offered.Cost(level))
                    continue;
                yield return new(skill, action);
            }
        }
    }

    // Format 2's member, as CharacterSaves.Save wrote it: the stats by name, the skills, weapon skills and shield apart.
    private sealed record OldStats7(int Intelligence, int Willpower, int Dexterity, int Endurance, int Strength, int Stamina, int Level);

    private static JsonNode? Node<T>(T value) => JsonSerializer.SerializeToNode(value, PluginJson.Options);

    private static void ToFormat2(JsonObject sheet, int[] trained, int[] current, int?[] skills)
    {
        static OldStats7 Named(int[] v) => new(v[0], v[1], v[2], v[3], v[4], v[5], v[6]);
        var (named, weapons, shield) = SkillSlots.Split(skills);
        sheet["trained"] = Node(Named(trained));
        sheet["current"] = Node(Named(current));
        sheet["skills"] = Node(named);
        sheet["weaponSkills"] = Node(weapons);
        if (shield is { } level)
            sheet["shieldSkill"] = level;
        else
            sheet.Remove("shieldSkill");
    }

    // Casting.Chance as it was, its weights the magic record's fields of 1.0's 4, 6 and 1.
    private static int OldChance(Character caster, int level, CastChance rules, PartOfDay partOfDay, int moonPhase, int troubadour, bool hostile)
    {
        var factor = caster.Rules.AspectOf(caster.Aspect) switch
        {
            { CastingByMoon: { } moon, Casting: { } day } => moon[moonPhase] * day.At((int)partOfDay),
            { CastingByMoon: { } moon } => moon[moonPhase],
            { Casting: { } day } => day.At((int)partOfDay),
            _ => rules.ByPartOfDay.At((int)partOfDay),
        };
        var sum = (ushort)(caster.Stats.Modified(Stat.Intelligence) * 4 + (byte)level * 6 + caster.Stats.Base(Stat.Level) * 1);
        var chance = Casting.TroubadourScale((short)(int)(sum * factor), troubadour, hostile, null);
        return (ushort)chance < rules.Minimum ? rules.Minimum : (ushort)chance;
    }

    // Casting.Resist's score as it was: Willpower × 3 + Endurance × 1 + Level × 1.
    private static short OldResistScore(Character sheet) =>
        (short)(sheet.Stats.Modified(Stat.Willpower) * 3 + sheet.Stats.Modified(Stat.Endurance) * 1 + sheet.Stats.Base(Stat.Level) * 1);

    // Equipment.CanWield and CanWear as they were.
    private static EquipRefusal OldCanWield(Character owner, Item weapon)
    {
        if (weapon.Weapon is not { } record)
            return EquipRefusal.CantUse;
        if (owner.Stats.Base(Stat.Strength) < weapon.RequiredStrength)
            return EquipRefusal.NeedsStrength;
        if (OldSlot(record.WeaponSkill) is not { } slot || owner.Skills.Modified(SkillId.Original[slot]) == 0)
            return EquipRefusal.CantUse;
        return owner.SoleWeapon is { } sole && sole != weapon.Id ? EquipRefusal.CantUse : EquipRefusal.None;
    }

    private static EquipRefusal OldCanWear(Character owner, Item gear)
    {
        if (owner.Equipment.GearCount == Equipment.GearSlots)
            return EquipRefusal.NoRoom;
        if (owner.Stats.Base(Stat.Strength) < gear.RequiredStrength)
            return EquipRefusal.NeedsStrength;
        return owner.Stats.Base(Stat.Intelligence) < gear.RequiredIntelligence ? EquipRefusal.NeedsIntelligence : EquipRefusal.None;
    }

    // ---- The tests ----

    [Fact]
    public void TheRulesHoldTheOriginalsAloneInTheirNumbers()
    {
        Assert.Equal(Stat.Original, Rules.StatIds);
        Assert.Equal(SkillId.Original, Rules.SkillIds);
        Assert.Equal(SkillId.Original, Rules.SkillsShown);
        for (var i = 0; i < Stat.BaseCount; i++)
            Assert.Equal(i, Rules.IndexOf(Stat.Original[i]));
        for (var i = 0; i < SkillId.BaseCount; i++)
            Assert.Equal(i, Rules.IndexOf(SkillId.Original[i]));
        Assert.All(Rules.Stats.Concat<object>(Rules.Skills), r => Assert.Null(r is StatRecord s ? s.Starts : ((SkillRecord)r).Starts));
    }

    [Fact]
    public void EverySheetStartsWithTheRowsItDid()
    {
        var count = 0;
        foreach (var entity in Sheets)
        {
            var c = Create(entity);
            var who = $"{entity.Name} ({entity.Id})";
            Assert.True(OldStats(entity.CharacterSheet).SequenceEqual(Stat.Original.Select(c.Stats.Trained)), who);
            Assert.True(OldSkills(entity.CharacterSheet).Select(l => l ?? CharacterSkills.CantLearn).SequenceEqual(SkillId.Original.Select(c.Skills.RawBase)), who);
            Assert.True(OldSkills(entity.CharacterSheet).Select(l => Math.Max(l ?? -1, 0)).SequenceEqual(SkillId.Original.Select(c.Skills.RawModified)), who);
            count++;
        }
        Assert.Equal(221, count);
    }

    [Fact]
    public void ThePartyTabTheTrainerAndTheBattleListAsTheyDid()
    {
        foreach (var entity in Sheets)
        {
            var c = Create(entity);
            Assert.Equal(OldStatRows(c), PartyMenuRows.Stats(c).Select(r => (r.Stat, r.Name, r.Value, r.Change)));
            Assert.Equal(OldSkillRows(c), PartyMenuRows.Skills(c).Select(r => (r.Skill, r.Name, r.Icon, r.Value, r.Change)));
            Assert.Equal(OldSkillRows(c).Select(r => r.Item1), Trainer.From(entity, Rules, id => Set.Get<SpellRecord>(id)).SkillsOffered);
            Assert.Equal(OldSkillRows(c).Select(r => r.Item1), Training.SkillsOffered(c, null));
        }
        foreach (var slot in "ABCD")
        {
            var game = StorySaves.Game(Set, slot);
            foreach (var member in game.Party.Members)
                Assert.Equal(OldInBattle(member, game.Party.Inventory), SkillActions.InBattle(member, game.Party.Inventory));
        }
    }

    [Theory]
    [MemberData(nameof(TestRoms.Checkpoints), MemberType = typeof(TestRoms))]
    public void ACheckpointsFormat2SaveLoadsAsItDidAndWritesBackAsFormat3(string name)
    {
        Format2LoadsAsItDid(CheckpointSave.Convert(TestRoms.Checkpoint(name), Set, CheckpointSave.Label(name), []));
    }

    [Theory]
    [InlineData('A')]
    [InlineData('B')]
    [InlineData('C')]
    [InlineData('D')]
    public void AStorySavesFormat2SaveLoadsAsItDidAndWritesBackAsFormat3(char slot) => Format2LoadsAsItDid(StorySaves.Save(Set, slot));

    private void Format2LoadsAsItDid(SaveGame save)
    {
        var game = GameState.Load(Set, save);
        var format3 = SaveFile.Serialize(game.Save());

        // Format 2, as the port wrote it before: each member from its sheet, each kept sheet from its save, the memories' skills numbered.
        var json = JsonNode.Parse(format3)!.AsObject();
        json["format"] = 2;
        var party = json["party"]!.AsObject();
        var members = party["members"]!.AsArray();
        var sheets = game.Party.Members.ToList();
        for (var i = 0; i < sheets.Count; i++)
        {
            var m = sheets[i];
            ToFormat2(members[i]!.AsObject(), [.. Stat.Original.Select(m.Stats.Trained)], [.. Stat.Original.Select(m.Stats.Current)],
                [.. SkillId.Original.Select(s => m.Skills.RawBase(s) is var level and >= 0 ? level : (int?)null)]);
        }
        if (party["kept"] is JsonArray kept)
        {
            var saved = game.Save().Party.Kept;
            for (var i = 0; i < saved.Count; i++)
                ToFormat2(kept[i]!.AsObject(), SaveStats.Original(saved[i].Trained), SaveStats.Original(saved[i].Current), SkillSlots.ToArray(saved[i].Skills));
        }
        foreach (var memory in (json["memories"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (memory["skill"] is JsonValue skill && skill.TryGetValue(out string? id))
                memory["skill"] = int.Parse(RecordId.Parse(id).Key, System.Globalization.CultureInfo.InvariantCulture);
        }

        var upconverted = SaveFile.Parse(json.ToJsonString(), Set);
        Assert.Equal(2, upconverted.Upconverted!.From);
        Assert.Empty(upconverted.Upconverted.Dropped);
        var loaded = GameState.Load(Set, upconverted);
        Assert.Equal(game.Problems, loaded.Problems);
        Assert.Equal(sheets.Count, loaded.Party.Members.Count());
        foreach (var (was, now) in sheets.Zip(loaded.Party.Members))
        {
            foreach (var stat in Stat.Original)
            {
                Assert.Equal((was.Stats.Trained(stat), was.Stats.Current(stat), was.Stats.RawBase(stat), was.Stats.RawModified(stat)),
                    (now.Stats.Trained(stat), now.Stats.Current(stat), now.Stats.RawBase(stat), now.Stats.RawModified(stat)));
            }
            foreach (var skill in SkillId.Original)
                Assert.Equal((was.Skills.RawBase(skill), was.Skills.RawModified(skill)), (now.Skills.RawBase(skill), now.Skills.RawModified(skill)));
        }
        Assert.Equal(format3, SaveFile.Serialize(loaded.Save()));
        // And format 3 reads as it's written.
        Assert.Equal(format3, SaveFile.Serialize(GameState.Load(Set, SaveFile.Parse(format3, Set)).Save()));
    }

    [Fact]
    public void ACastsChanceAndAResistRollsScoreAreAsTheFieldsMadeThem()
    {
        var magic = Set.Singleton<MagicRecord>();
        var random = new Lcg(7);
        var tried = 0;
        foreach (var entity in Sheets)
        {
            var c = Create(entity);
            for (var hurt = 0; hurt < 3; hurt++)
            {
                for (var level = 0; level <= 12; level++)
                {
                    foreach (var part in Enum.GetValues<PartOfDay>())
                    {
                        for (var moon = 0; moon < 4; moon++)
                        {
                            foreach (var (troubadour, hostile) in new[] { (0, false), (5, false), (5, true) })
                            {
                                Assert.Equal(OldChance(c, level, magic.Casting, part, moon, troubadour, hostile),
                                    Casting.Chance(c, level, magic.Casting, part, moon, troubadour, hostile));
                                tried++;
                            }
                        }
                    }
                }
                Assert.Equal(OldResistScore(c), (short)Casting.Weighed(c, magic.Resist.Stats, magic.Resist.BaseStats));
                // Hurt it some, and spell it up some, for the next round.
                foreach (var stat in Stat.Original)
                {
                    c.Stats.ChangeCurrent(stat, -(int)random.RollD(1, 6));
                    c.Stats.ChangeBase(stat, (int)random.RollD(1, 4));
                }
            }
        }
        Assert.True(tried > 100_000);
    }

    [Fact]
    public void WhatCanBeWieldedAndWornIsAsItWas()
    {
        var items = ItemCatalog.From(Set);
        var all = Set.All<ItemRecord>(RecordTypes.Item).Select(r => items[r.Id]).ToList();
        foreach (var entity in Sheets)
        {
            var c = Create(entity);
            foreach (var item in all)
            {
                if (item.Record.Kind == ItemKind.Weapon)
                    Assert.Equal(OldCanWield(c, item), c.Equipment.CanWield(item));
                else
                    Assert.Equal(OldCanWear(c, item), c.Equipment.CanWear(item));
            }
        }
    }

    [Fact]
    public void AScriptsCheckOfEachSkillIsAsItWas()
    {
        foreach (var slot in "ABCD")
        {
            for (var seed = 1u; seed <= 40; seed++)
            {
                var game = StorySaves.Game(Set, slot);
                IScriptWorld world = game;
                for (var i = 0; i < SkillId.BaseCount; i++)
                {
                    var skill = SkillId.Original[i];
                    // GameState's check of slot n, and ScriptOps' 0 for a weapon skill without asking.
                    var (old, now) = (new Lcg(seed), new Lcg(seed));
                    var was = i < 12 ? game.Party.SkillCheck(skill, old) : 0;
                    Assert.Equal(was, world.SkillCheck(skill.Record, now));
                    Assert.Equal(old.Seed, now.Seed);
                    Assert.Equal(i != (int)Skill.Troubadour, world.RemembersSkillCheck(skill.Record));
                }
            }
        }
    }
}
