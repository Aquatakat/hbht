using System.Numerics;
using System.Text.Json;
using HBHT.Core;
using HBHT.Core.Calendar;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Items;
using HBHT.Core.Magic;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.TestSupport;

namespace HBHT.Rom.Tests;

/// <summary>
/// How a blow lands by the base plugin's hitting (docs/systems/combat-actions.md#an-attack) against the port's code for it before it came out of it, kept here as
/// <see cref="Original"/>: the three chances, a hit's damage before the resistances, protection, the shield defence, the blow from
/// behind and the critical roll, over battles in four arenas whose combatants are moved, turned, rearmed, tired, held and changed in
/// their stats and skills, at every part of the day and in all weather, with many seeds.
/// </summary>
public sealed class HitParityTests(Na10Import fixture)
{
    private const int Scenes = 1500;

    private PluginSet Set => fixture.Data.Set;

    [Fact]
    public void TheImportedHittingTiersAndCastCriticalAre1Point0s()
    {
        Assert.Equal([4, 9, 17, 24, 28, 32, 36, 39], Set.Get<StatRecord>(StatId.Record(Stat.Strength)).Tiers);
        Assert.All(Enum.GetValues<Stat>().Where(s => s != Stat.Strength), s => Assert.Null(Set.Get<StatRecord>(StatId.Record(s)).Tiers));
        // The core's tests' hand-made copy is the import's.
        Assert.Equal(JsonSerializer.Serialize(HitData.Hitting, PluginJson.Options),
            JsonSerializer.Serialize(Set.Singleton<CombatRecord>().Hitting, PluginJson.Options));
        Assert.Equal(HitData.CastCritical, Set.Singleton<MagicRecord>().Chance.Critical);
        Assert.True(Set.Validate().IsClean);
    }

    [Fact]
    public void EveryChanceDamageAndProtectionGivesWhat1Point0sCodeGives()
    {
        var seen = new HashSet<string>();
        foreach (var arena in new[] { 0, 3, 7, 11 })
        {
            var built = TestBattles.InArena(Set, arena, [.. Enumerable.Repeat(new PartyEnemy(TestBattles.Rat, 1, 1), 6)]);
            Check(built.Battle, built.Game, arena, seen);
        }
        Assert.Superset(new HashSet<string>
        {
            "behind True", "behind False", "night True", "night False", "class 0", "class 1", "class 2", "held True", "held False",
            "tired True", "tired False", "own tired True", "own tired False", "still True", "still False", "moved True", "moved False",
            "far True", "far False", "higher", "lower", "level", "rain", "tier 0", "tier 3+", "melee floor", "melee over", "ranged floor",
            "ranged over", "throw floor", "throw over", "critical", "potion protection", "shield", "no shield", "performance",
            "melee damage floor", "melee damage over", "ranged damage over",
        }, seen);
    }

    private static void Check(Battle battle, GameState game, int arena, HashSet<string> seen)
    {
        var random = new Random(arena * 977 + 13);
        var combatants = battle.Slots.OfType<Combatant>().ToList();
        var catalog = game.Party.Inventory.Catalog;
        var weapons = catalog.All.Where(i => i.Kind == ItemKind.Weapon && i.Weapon is not null).ToList();
        var shields = catalog.All.Where(i => i.Kind == ItemKind.Shield && i.Bonuses.Enchantment is null).ToList();
        var armors = catalog.All.Where(i => i.Kind == ItemKind.Body && i.Bonuses.Enchantment is null).ToList();
        Assert.NotEmpty(weapons);
        Assert.NotEmpty(shields);
        Assert.NotEmpty(armors);

        // A held few and a few with a Defence potion working, for the whole run.
        var hold = game.Plugins.All<SpellRecord>(RecordTypes.Spell).First(s => s.Effects?.Any(e => e is ImmobiliseEffect) == true);
        var defence = game.Rules.Magic.Potions.First(p => p.Effects?.OfType<ProtectionEffect>().Any() == true);
        for (var i = 0; i < combatants.Count; i++)
        {
            if (i % 3 == 1)
                combatants[i].Sheet.AddEffect(hold.Id, [.. hold.Effects!.OfType<ImmobiliseEffect>()], 1, hold.School, 1, ActiveEffect.Never, null,
                    null, null, start: false);
            if (i % 4 == 2)
                combatants[i].Sheet.AddEffect(defence.Id, [.. defence.Effects!.OfType<ProtectionEffect>()], 0, CharacterRules.Unschooled, 0,
                    ActiveEffect.Never, null, null, null, start: false);
        }
        var performance = game.Plugins.Get<SkillRecord>(RecordId.Decimal(RecordTypes.Skill, (int)Skill.Troubadour)).Actions!
            .SelectMany(a => a.Effects ?? []).OfType<PerformanceEffect>().First();

        for (var scene = 0; scene < Scenes; scene++)
        {
            var a = combatants[random.Next(combatants.Count)];
            var t = combatants[random.Next(combatants.Count)];
            if (a == t || Battle.WeaponOf(a) is null)
                continue;
            Vary(a, random, weapons, shields, armors, catalog);
            Vary(t, random, weapons, shields, armors, catalog);
            a.Cell = new Vector2(random.Next(-1, battle.Grid.Width + 1) + (float)random.NextDouble(), random.Next(-1, battle.Grid.Depth + 1) + (float)random.NextDouble());
            t.Cell = random.Next(3) == 0
                ? a.Cell + new Vector2(random.Next(-2, 3), random.Next(-2, 3))
                : new Vector2(random.Next(-1, battle.Grid.Width + 1) + (float)random.NextDouble(), random.Next(-1, battle.Grid.Depth + 1) + (float)random.NextDouble());
            // Aimed at the target half the time, the target facing nearly the same way or not.
            var toward = t.Cell == a.Cell ? new Vector2(1, 0) : Vector2.Normalize(t.Cell - a.Cell);
            a.Facing = random.Next(2) == 0 ? toward : Turn(new Vector2(1, 0), random.NextDouble() * Math.Tau);
            t.Facing = Turn(a.Facing, (random.NextDouble() - 0.5) * (random.Next(2) == 0 ? 1.5 : Math.Tau));
            a.Moves = random.Next(3) == 0 ? random.Next(1, 4) : 0;
            t.Moves = random.Next(2) == 0 ? random.Next(1, 4) : 0;
            a.Flags = random.Next(2) == 0 ? a.Flags | CombatantFlags.Moved : a.Flags & ~CombatantFlags.Moved;
            t.Flags = random.Next(2) == 0 ? t.Flags | CombatantFlags.Moved : t.Flags & ~CombatantFlags.Moved;
            game.Weather.PartOfDay = (PartOfDay)random.Next(Enum.GetValues<PartOfDay>().Length);
            game.Weather.Kind = (WeatherKind)random.Next(3);
            game.Weather.Intensity = random.Next(3) == 0 ? 0 : (float)random.NextDouble();
            battle.Performance = random.Next(5) == 0 ? performance : null;
            battle.TroubadourBonus = battle.Performance is null ? 0 : random.Next(1, 12);

            var behind = Original.IsBehind(a, t);
            Assert.Equal(behind, battle.IsBehind(a, t));
            var distance = (byte)(int)Vector2.Distance(a.Cell, t.Cell);
            var height = Original.HeightDifference(battle, a, t);
            var where = $"arena {arena}, scene {scene}";

            var melee = Original.MeleeChance(battle, a, t, behind);
            Assert.True(melee == battle.MeleeChance(a, t, behind), $"melee, {where}");
            var ranged = Original.RangedChance(battle, a, t, behind);
            Assert.True(ranged == battle.RangedChance(a, t, behind), $"ranged, {where}");
            var thrown = (byte)(float)Vector2.Distance(a.Cell, t.Cell);
            var throwChance = Original.ThrowChance(battle, a, t, thrown);
            Assert.True(throwChance == battle.ThrowChance(a, t, thrown), $"throw, {where}");

            foreach (var from in new[] { false, true })
            {
                Assert.Equal(Original.Protection(t.Sheet, from), battle.Formulas.Protection(t.Sheet, from));
                Assert.Equal(Original.Protection(a.Sheet, from), battle.Formulas.Protection(a.Sheet, from));
            }
            Assert.Equal(Original.ShieldDefence(t.Sheet), battle.Formulas.ShieldDefence(t.Sheet));

            // A hit's damage before the resistances, at a roll the critical may have turned.
            var seed = (uint)(scene * 7919 + arena);
            var roll = random.Next(1, 101);
            foreach (var (rule, chance, tiers) in new[] { (battle.Formulas.Rules.Melee, melee, 1), (battle.Formulas.Rules.Ranged, ranged, 0) })
            {
                var adjusted = Original.AdjustRoll(roll, chance, a.Sheet.Skills.Modified(Skill.Warrior), new Lcg(seed));
                Assert.Equal(adjusted, HitFormulas.Turn(roll, chance, rule.Critical, a.Sheet, new Lcg(seed)));
                if (adjusted >= chance)
                    continue;
                game.Random.Combat.Seed = seed;
                var expected = Original.BlowDamage(battle, a, chance, adjusted, t, tiers, tiers == 1 && behind);
                game.Random.Combat.Seed = seed;
                Assert.True(expected == battle.BlowDamage(a, chance, adjusted, t, rule, behind), $"{(tiers == 1 ? "melee" : "ranged")} damage, {where}");
                seen.Add($"{(tiers == 1 ? "melee" : "ranged")} damage {(expected == 1 ? "floor" : "over")}");
                if (adjusted != roll)
                    seen.Add("critical");
            }
            var cast = Original.AdjustRoll(roll, melee, a.Sheet.Skills.Modified(Skill.Wizard), new Lcg(seed));
            Assert.Equal(cast, HitFormulas.Turn(roll, melee, game.Rules.Magic.Record.Chance.Critical, a.Sheet, new Lcg(seed)));

            seen.Add($"behind {behind}");
            seen.Add($"night {battle.PartOfDay == PartOfDay.Night}");
            seen.Add($"class {battle.WeatherClass}");
            seen.Add($"held {t.IsImmobilised}");
            seen.Add($"tired {t.Sheet.Stats.Modified(Stat.Stamina) == 0}");
            seen.Add($"own tired {a.Sheet.Stats.Modified(Stat.Stamina) == 0}");
            seen.Add($"still {t.Moves == 0}");
            seen.Add($"moved {a.Flags.HasFlag(CombatantFlags.Moved)}");
            seen.Add($"far {distance > 6}");
            seen.Add(height == 0 ? "level" : height > 0 && height != 0x7F ? "higher" : height < 0 ? "lower" : "off");
            if (game.Weather.Intensity > 0)
                seen.Add("rain");
            seen.Add(Original.StrengthTier(a.Sheet.Stats.Modified(Stat.Strength)) is var tier && tier >= 3 ? "tier 3+" : $"tier {tier}");
            seen.Add($"melee {(melee == 5 ? "floor" : "over")}");
            seen.Add($"ranged {(ranged == 5 ? "floor" : "over")}");
            seen.Add($"throw {(throwChance == 5 ? "floor" : "over")}");
            if (t.Sheet.PotionProtection != 0)
                seen.Add("potion protection");
            seen.Add(t.Sheet.Equipment.Shield is null ? "no shield" : "shield");
            if (battle.Performance is not null)
                seen.Add("performance");
        }
    }

    private static Vector2 Turn(Vector2 v, double angle)
    {
        var (sin, cos) = Math.SinCos(angle);
        return new Vector2((float)(v.X * cos - v.Y * sin), (float)(v.X * sin + v.Y * cos));
    }

    /// <summary>Changes a combatant's stats, skills and gear a little, sometimes taking its Stamina to 0.</summary>
    private static void Vary(Combatant c, Random random, List<Item> weapons, List<Item> shields, List<Item> armors, ItemCatalog catalog)
    {
        var sheet = c.Sheet;
        foreach (var stat in new[] { Stat.Intelligence, Stat.Dexterity, Stat.Endurance, Stat.Strength })
        {
            var by = Math.Clamp(sheet.Stats.RawModified(stat) + random.Next(-6, 7), 1, 45) - sheet.Stats.RawModified(stat);
            sheet.Stats.ChangeModified(stat, by);
        }
        var stamina = sheet.Stats.RawModified(Stat.Stamina);
        sheet.Stats.ChangeModified(Stat.Stamina, random.Next(4) == 0 ? -stamina : Math.Max(1, stamina + random.Next(-3, 4)) - stamina);
        sheet.Stats.ChangeBase(Stat.Level, Math.Clamp(sheet.Stats.RawBase(Stat.Level) + random.Next(-3, 4), 1, 40) - sheet.Stats.RawBase(Stat.Level));
        foreach (var skill in new[] { (SkillId)Skill.Warrior, Skill.Thief, Skill.Wizard, SkillId.WeaponSkill(9), SkillId.Shield })
            sheet.Skills.Modify(skill, Math.Clamp(sheet.Skills.RawModified(skill) + random.Next(-2, 3), 0, 10) - sheet.Skills.RawModified(skill));
        sheet.Protection = random.Next(-3, 30);
        if (random.Next(3) == 0)
        {
            var weapon = weapons[random.Next(weapons.Count)];
            sheet.Equipment.Restore(new ItemInstance(weapon));
            if (SkillId.TryFromRecord(weapon.Weapon!.Skill) is { } skill)
                sheet.Skills.Modify(skill, random.Next(0, 9) - sheet.Skills.RawModified(skill));
        }
        if (random.Next(3) == 0)
        {
            if (random.Next(3) == 0)
                sheet.Equipment.RemoveShield();
            else
                sheet.Equipment.Restore(new ItemInstance(shields[random.Next(shields.Count)]));
        }
        if (random.Next(4) == 0)
            sheet.Equipment.Restore(new ItemInstance(armors[random.Next(armors.Count)]));
    }

    /// <summary>The port's code for a blow before it came out into the hitting record, as it was.</summary>
    private static class Original
    {
        public static readonly IReadOnlyList<byte> StrengthTiers = [4, 9, 17, 24, 28, 32, 36, 39];

        public const int LeastChance = 5;

        public static int StrengthTier(int strength)
        {
            for (var i = 0; i < StrengthTiers.Count; i++)
            {
                if (strength <= StrengthTiers[i])
                    return i;
            }
            return StrengthTiers.Count;
        }

        public static bool IsBehind(Combatant attacker, Combatant target)
        {
            if (!IsAimedAt(attacker, target.Cell))
                return false;
            var dot = Vector2.Dot(attacker.Facing, target.Facing) * 1e6f;
            dot = dot >= 0 ? MathF.Floor(dot + 0.5f) : -MathF.Floor(0.5f - dot);
            return dot / 1e6f >= 0.7071f;
        }

        private static bool IsAimedAt(Combatant attacker, Vector2 at)
        {
            var distance = Vector2.Distance(attacker.Cell, at);
            if (distance == 0)
                return true;
            var x = attacker.Facing.X * distance + attacker.Cell.X;
            var z = attacker.Facing.Y * distance + attacker.Cell.Y;
            return x >= at.X - 0.5f && x <= at.X + 0.5f && z >= at.Y - 0.5f && z <= at.Y + 0.5f;
        }

        public static int ShieldDefence(Character c) =>
            (byte)(c.Equipment.ShieldDefense * c.Skills.Modified(SkillId.Shield) + c.Skills.Modified(Skill.Warrior));

        public static int Protection(Character c, bool behind)
        {
            var total = c.Protection + (c.Equipment.Armor?.Item.Protection ?? 0) + c.Skills.Modified(Skill.Warrior) / 5 + c.PotionProtection;
            total = total < 1 ? 0 : total & 0xFF;
            if (!behind && c.Equipment.Shield?.Item is { } shield)
                total += shield.Protection;
            return total & 0xFF;
        }

        public static int HeightDifference(Battle b, Combatant a, Combatant t) =>
            b.Grid.HeightDifference(ArenaGrid.CellOf(t.Cell.X), ArenaGrid.CellOf(t.Cell.Y), ArenaGrid.CellOf(a.Cell.X), ArenaGrid.CellOf(a.Cell.Y));

        public static int MeleeChance(Battle b, Combatant a, Combatant t, bool behind)
        {
            var (sheet, target) = (a.Sheet, t.Sheet);
            var weapon = Battle.WeaponOf(a)!;
            var s = (short)(sheet.Stats.Modified(Stat.Strength) + sheet.Stats.Modified(Stat.Endurance) + sheet.Stats.Base(Stat.Level));
            s = (short)(s + weapon.Hit + 6 * Battle.WeaponSkill(sheet, weapon) + 2 * sheet.Skills.Modified(Skill.Warrior));
            var held = t.IsImmobilised;
            var defence = 2 * (held ? 0 : target.Stats.Modified(Stat.Dexterity)) + target.Stats.Base(Stat.Level) + (held ? 0 : ShieldDefence(target));
            var raw = (short)(s - defence);
            int c = (short)((short)(raw + 20 * (behind ? 1 : 0)) + sheet.Skills.Modified(Skill.Thief) * 10);
            if (target.Stats.Modified(Stat.Stamina) == 0)
                c = (short)(int)(c * 1.15f);
            var height = HeightDifference(b, a, t);
            c = (short)(int)(height * 0.05f * c + c);
            if (sheet.Stats.Modified(Stat.Stamina) == 0)
                c = (short)(int)(c * 0.8f);
            if (b.PartOfDay == PartOfDay.Night)
                c = (short)(int)(c * 0.9f);
            c = b.AspectScale(sheet, c);
            c = Casting.TroubadourScale((short)c, b.TroubadourBonus, a.Hostile, b.Performance);
            return Math.Max(LeastChance, (int)(short)c);
        }

        public static int RangedChance(Battle b, Combatant a, Combatant t, bool behind)
        {
            var (sheet, target) = (a.Sheet, t.Sheet);
            var weapon = Battle.WeaponOf(a)!;
            var distance = (byte)(int)Vector2.Distance(a.Cell, t.Cell);
            var s = (short)(sheet.Stats.Modified(Stat.Intelligence) + sheet.Stats.Modified(Stat.Dexterity) + sheet.Stats.Base(Stat.Level));
            s = (short)(s + weapon.Hit + 6 * Battle.WeaponSkill(sheet, weapon) + 2 * sheet.Skills.Modified(Skill.Warrior));
            if (distance > 6)
                s = (short)(s - (distance - 5));
            s = (short)(s - target.Stats.Base(Stat.Level));
            if (!t.IsImmobilised)
                s = (short)((short)(s - 2 * target.Stats.Modified(Stat.Dexterity)) - ShieldDefence(target));
            int c = (short)(s + 20 * (behind ? 1 : 0));
            if (t.Moves == 0)
                c = (short)(int)(c * 1.2f);
            if (target.Stats.Modified(Stat.Stamina) == 0)
                c = (short)(int)(c * 1.15f);
            c = (short)(int)(c * (HeightDifference(b, a, t) * 0.05f + 1.0f));
            if (sheet.Stats.Modified(Stat.Stamina) == 0)
                c = (short)(int)(c * 0.9f);
            c = (short)(int)(c * (1.0f - b.Game.Weather.Intensity * 0.3f));
            if (b.PartOfDay == PartOfDay.Night)
                c = (short)(int)(c * 0.7f);
            if (t.Moves != 0)
                c = (short)(int)(c * 0.8f);
            c = b.AspectScale(sheet, c);
            c = Casting.TroubadourScale((short)c, b.TroubadourBonus, a.Hostile, b.Performance);
            return Math.Max(LeastChance, (int)(short)c);
        }

        public static int ThrowChance(Battle b, Combatant a, Combatant t, int distance)
        {
            var (sheet, target) = (a.Sheet, t.Sheet);
            var s = (short)(sheet.Stats.Modified(Stat.Intelligence) + sheet.Stats.Modified(Stat.Dexterity) + sheet.Stats.Base(Stat.Level));
            s = (short)(s + sheet.Skills.Modified(SkillId.WeaponSkill(9)) * 6 + sheet.Skills.Modified(Skill.Warrior) * 2 + 40);
            s = (short)(s - (((ShieldDefence(target) >> 1) & 0xFF) + target.Stats.Modified(Stat.Dexterity) + target.Stats.Base(Stat.Level)));
            if (distance > 6)
                s = (short)(s - (distance - 5));
            int c = (short)(s + 20 * (IsBehind(a, t) ? 1 : 0));
            if (target.Stats.Modified(Stat.Stamina) == 0)
                c = (short)(c + 10);
            if (t.Moves != 0)
                c = (short)(c - 20);
            if (a.Flags.HasFlag(CombatantFlags.Moved))
                c = (short)(c - 25);
            if (b.PartOfDay == PartOfDay.Night)
                c = (short)(c - 30);
            if (b.WeatherClass is 1 or 2)
            {
                c = (short)(c - (b.WeatherClass == 2 ? 20 : 10));
                if (distance > 6)
                    c = (short)(c - (short)(distance - 5));
            }
            c = b.AspectScale(sheet, c);
            c = Casting.TroubadourScale((short)c, b.TroubadourBonus, a.Hostile, b.Performance);
            return Math.Max(LeastChance, (int)(short)c);
        }

        public static int AdjustRoll(int roll, int chance, int skill, IRandom random)
        {
            var threshold = MathF.Min(skill, (short)chance * 0.2f);
            return (short)roll <= threshold ? (short)(roll - (byte)random.RollD(1, 100)) : (short)roll;
        }

        /// <summary><c>Battle.Damage</c> up to the resistances: <paramref name="tiers"/> 1 for melee, 0 for a shot, which is never from behind.</summary>
        public static int BlowDamage(Battle b, Combatant a, int chance, int adjusted, Combatant t, int tiers, bool behind)
        {
            var weapon = Battle.WeaponOf(a)!;
            var dice = (sbyte)(weapon.Damage + StrengthTier(a.Sheet.Stats.Modified(Stat.Strength)) * tiers);
            var sum = (ushort)b.Game.Random.Combat.RollD(dice, 6);
            var step = b.Game.Rules.Checks.Step((short)(chance - adjusted));
            var d = (short)(sum + (step + a.Sheet.Stats.Base(Stat.Level) - Protection(t.Sheet, behind)));
            d = (short)(d + a.Sheet.Skills.Modified(Skill.Thief) * 2 * (behind ? 1 : 0));
            return Math.Max((short)1, d);
        }
    }
}
