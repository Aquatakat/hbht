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
/// The combat AI by the base plugin's AI record (docs/systems/combat-ai.md#the-ai-record) against the port's code for it before it came out of it, kept here as
/// <see cref="Original"/>: every entity's style and arms, with its wits, weapon and boss styles varied; morale, the check to flee and a
/// reserve's flight on arriving over battles whose combatants, leader, counts, time and target are changed scene by scene with many
/// seeds, every condition both ways and the draws compared; the leader; and the scores' weights over every case.
/// </summary>
public sealed class AiParityTests(Na10Import fixture)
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
    public void EveryEntitysArmsAndStyleAreWhat1Point0sCodeGives()
    {
        var built = TestBattles.InArena(Set, 3, [new PartyEnemy(TestBattles.Rat, 1, 1)]);
        var (battle, game) = (built.Battle, built.Game);
        var slot = battle.Combatants.First(c => c.Hostile).Slot;
        var weapons = game.Items.All.Where(i => i.Kind == ItemKind.Weapon && i.Weapon is not null).ToList();
        var random = new Random(44);
        var seen = new HashSet<string>();
        foreach (var entity in Fighters)
        {
            // Arms: the same sheet twice, armed by each.
            var (old, now) = (game.Recruit(entity.Id)!, game.Recruit(entity.Id)!);
            var oldSpare = Original.ArmFromList(old, game.Items);
            var spare = Battle.ArmFromList(now, game.Items, Ai.Arms);
            Assert.Equal(old.Equipment.Weapon?.Item.Id, now.Equipment.Weapon?.Item.Id);
            Assert.Equal(oldSpare?.Item.Id, spare?.Item.Id);
            seen.Add($"spare {spare is not null}");

            for (var variant = 0; variant < 8; variant++)
            {
                var sheet = game.Recruit(entity.Id)!;
                var c = battle.Recast(slot, sheet);
                if (variant is 1 or 2)
                    sheet.Stats.ChangeBase(Stat.Intelligence, (variant == 1 ? 14 : 15) - sheet.Stats.RawBase(Stat.Intelligence));
                if (variant == 3)
                    sheet.Equipment.RemoveWeapon();
                if (variant >= 4)
                {
                    sheet.Equipment.RemoveWeapon();
                    sheet.Equipment.EquipWeapon(new ItemInstance(weapons[random.Next(weapons.Count)]));
                    sheet.Stats.ChangeBase(Stat.Intelligence, random.Next(10, 20) - sheet.Stats.RawBase(Stat.Intelligence));
                }
                foreach (var boss in (bool[])[false, true])
                {
                    var combat = (entity.Combat ?? new EntityCombat()) with { Restyle = boss ? AiData.BossRestyle : null };
                    var ai = EnemyAI.Init(c, null, battle.AllowsMelee, Ai, combat);
                    var (style, kind) = Original.Style(c, battle.AllowsMelee, boss);
                    Assert.True(style == (int)ai.Style && kind == ai.Kind, $"{entity.Id} variant {variant} boss {boss}: {style} {kind}, now {ai.Style} {ai.Kind}");
                    seen.Add($"style {style}");
                    seen.Add($"kind {kind}");
                }
            }
        }
        Assert.Superset(new HashSet<string>([.. Enumerable.Range(0, 11).Select(s => $"style {s}"), "kind Melee", "kind Ranged", "kind Caster", "spare True",
            "spare False"]), seen);
    }

    [Fact]
    public void TheLeaderIsWho1Point0sCodeMakesIt()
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

    [Fact]
    public void MoraleTheCheckToFleeAndAReserveArrivingAreWhat1Point0sCodeGives()
    {
        var fighters = Fighters;
        var seen = new HashSet<string>();
        foreach (var arena in new[] { 0, 5, 12 })
        {
            var enemies = fighters.Where((_, i) => i % 9 == arena % 9).Take(6).Select(e => new PartyEnemy(e.Id, 1, 1)).ToList();
            var built = TestBattles.InArena(Set, arena, enemies, seed: (uint)(arena + 77));
            Scenes(built, fighters, new Random(arena * 131 + 3), seen);
        }
        Assert.Superset(new HashSet<string>
        {
            "aspect True", "aspect False", "weakness True", "weakness False", "tired True", "tired False", "few enemies True",
            "few enemies False", "afflicted True", "afflicted False", "few party True", "few party False", "target tired True",
            "target tired False", "friendly spell", "steady True", "steady False", "leader gone True", "leader gone False", "leader 8-10",
            "leader 11+", "leader under 8", "night True", "night False", "low clamp", "high clamp", "fearless", "byte fearless", "fled",
            "stood", "engaged", "no flee points", "reserve fled", "reserve stayed", "reserve fearless", "own True", "own False",
        }, seen);
    }

    private void Scenes(TestBattles.Built built, List<EntityRecord> fighters, Random random, HashSet<string> seen)
    {
        var (battle, game) = (built.Battle, built.Game);
        var rng = game.Random.Combat;
        var hold = game.Plugins.All<SpellRecord>(RecordTypes.Spell).First(s => s.Effects?.Any(e => e is ImmobiliseEffect) == true);
        var slots = battle.Slots.Select((c, i) => (c, i)).Where(p => p.c is not null).Select(p => p.i).ToList();
        for (var scene = 0; scene < 3000; scene++)
        {
            // A new entity in a slot now and then, an enemy's or a party member's with an AI of its own.
            if (random.Next(6) == 0)
            {
                var at = slots[random.Next(slots.Count)];
                var c = battle.Recast(at, game.Recruit(fighters[random.Next(fighters.Count)].Id)!);
                if (random.Next(3) == 0)
                    c.Sheet.AddEffect(hold.Id, [.. hold.Effects!.OfType<ImmobiliseEffect>()], 1, hold.School, 1, ActiveEffect.Never, null, null, null, start: false);
            }
            var ais = battle.Combatants.Where(c => c.Ai is not null).ToList();
            foreach (var c in ais)
            {
                var ai = c.Ai!;
                ai.Morale = random.Next(8) == 0 ? random.Next(-128, 128) : random.Next(0, 16);
                ai.Flags = (AiFlags)random.Next(32) | AiFlags.Plays;
                ai.Target = random.Next(4) == 0 ? -1 : slots[random.Next(slots.Count)];
                ai.FlightLeft = random.Next(5);
                var stamina = c.Sheet.Stats.RawModified(Stat.Stamina);
                c.Sheet.Stats.ChangeModified(Stat.Stamina, (random.Next(3) == 0 ? 0 : random.Next(1, 20)) - stamina);
                foreach (var effect in c.Sheet.Effects)
                    effect.Harmful = random.Next(2) == 0;
                c.Spell = SpellChoice.None;
                c.Flags = random.Next(5) == 0 ? c.Flags | CombatantFlags.Engaged : c.Flags & ~CombatantFlags.Engaged;
            }
            // Now and then an AI with a spell for its own side has it selected.
            foreach (var c in ais.Where(_ => random.Next(3) == 0))
            {
                if (c.Sheet.Spells.Select((k, i) => (k, i)).FirstOrDefault(p => p.k.Spell.Targeting.Type == SpellTargetType.Party) is ({ } _, var i))
                    c.Spell = new SpellChoice(SpellSourceKind.Known, i);
            }
            battle.ActiveCounts = (0, random.Next(0, battle.PartySize + 1), random.Next(0, battle.EnemiesOnField + 1));
            TestBattles.Poke(battle, "LeaderGone", random.Next(4) == 0);
            TestBattles.Poke(battle, "LeaderSlot", random.Next(5) == 0 ? -1 : slots[random.Next(slots.Count)]);
            TestBattles.Poke(battle, "HasFleePoints", random.Next(6) != 0);
            battle.LeaderMorale = random.Next(8) == 0 ? random.Next(-128, 128) : random.Next(0, 14);
            game.Weather.PartOfDay = (PartOfDay)random.Next(Enum.GetValues<PartOfDay>().Length);
            rng.Seed = (uint)random.Next();

            Note(battle, seen);
            foreach (var c in ais)
            {
                foreach (var own in (bool[])[false, true])
                {
                    var expected = Original.Morale(battle, c, own);
                    var flags = c.Ai!.Flags;
                    var leaderMorale = battle.LeaderMorale;
                    Assert.Equal(expected, battle.Morale(c, own));
                    Assert.Equal(flags & ~AiFlags.CheckDue, c.Ai.Flags);
                    Assert.Equal(own ? leaderMorale : expected, battle.LeaderMorale);
                    c.Ai.Flags = flags;
                    battle.LeaderMorale = leaderMorale;
                    seen.Add($"own {own}");
                    seen.Add(expected == 2 ? "low clamp" : expected == 11 ? "high clamp" : "between");
                }
            }

            // The check to flee, with its draws and what it leaves.
            var c0 = ais[random.Next(ais.Count)];
            var asked = random.Next(5) != 0;
            var before = Snapshot(battle, rng);
            Original.CheckFlee(battle, c0, asked, rng);
            var old = Snapshot(battle, rng);
            Restore(battle, rng, before);
            battle.CheckFlee(c0, asked);
            Assert.Equal(old, Snapshot(battle, rng));
            if (before.Seed != old.Seed)
                seen.Add(c0.Ai!.IsFleeing || c0.Ai.Flags.HasFlag(AiFlags.Fleeing) ? "fled" : "stood");
            if ((byte)c0.Ai!.Morale >= 12)
                seen.Add(c0.Ai.Morale < 0 ? "byte fearless" : "fearless");
            if (c0.Engaged && before.Seed != old.Seed)
                seen.Add("engaged");
            if (!battle.HasFleePoints)
                seen.Add("no flee points");

            // A reserve arriving.
            var entity = fighters[random.Next(fighters.Count)];
            var seed = rng.Seed;
            var flees = Original.ReserveFleesOnArrival(battle, entity, rng);
            var after = rng.Seed;
            rng.Seed = seed;
            Assert.Equal(flees, battle.ReserveFleesOnArrival(entity));
            Assert.Equal(after, rng.Seed);
            if (seed != after)
                seen.Add(flees ? "reserve fled" : "reserve stayed");
            else if ((sbyte)entity.CharacterSheet.Morale > 11)
                seen.Add("reserve fearless");
        }
    }

    /// <summary>Which of morale's conditions hold for the AIs this scene.</summary>
    private static void Note(Battle battle, HashSet<string> seen)
    {
        foreach (var c in battle.Combatants.Where(c => c.Ai is not null))
        {
            var ai = c.Ai!;
            seen.Add($"aspect {Original.AspectOpposed(battle, c.Sheet.Aspect)}");
            seen.Add($"weakness {ai.Flags.HasFlag(AiFlags.HitLately)}");
            seen.Add($"tired {c.Sheet.Stats.Modified(Stat.Stamina) == 0}");
            seen.Add($"few enemies {battle.ActiveCounts.Enemies < battle.EnemiesOnField >> 1}");
            seen.Add($"afflicted {c.Sheet.Effects.Any(e => e.Harmful)}");
            seen.Add($"few party {battle.ActiveCounts.Party < battle.PartySize >> 1}");
            var target = ai.Target >= 0 ? battle.Slots[ai.Target] : null;
            if (target is not null && target.Sheet.Stats.Modified(Stat.Stamina) == 0 && Original.IsFriendlySpell(battle, c))
                seen.Add("friendly spell");
            seen.Add($"target tired {!Original.IsFriendlySpell(battle, c) && target is not null && target.Sheet.Stats.Modified(Stat.Stamina) == 0}");
            seen.Add($"steady {ai.Flags.HasFlag(AiFlags.Steady)}");
        }
        seen.Add($"leader gone {battle.LeaderGone || Original.LeaderNow(battle) is not { Active: true }}");
        seen.Add(battle.LeaderMorale is >= 8 and <= 10 ? "leader 8-10" : (byte)battle.LeaderMorale >= 11 ? "leader 11+" : "leader under 8");
        seen.Add($"night {battle.PartOfDay == PartOfDay.Night}");
    }

    private sealed record State(uint Seed, int LeaderMorale, string Ais);

    private static State Snapshot(Battle battle, Lcg rng) => new(rng.Seed, battle.LeaderMorale,
        string.Join(" ", battle.Combatants.Where(c => c.Ai is not null).Select(c => $"{c.Slot}:{(int)c.Ai!.Flags}:{c.Ai.FlightLeft}:{c.Ai.Morale}")));

    private static void Restore(Battle battle, Lcg rng, State state)
    {
        rng.Seed = state.Seed;
        battle.LeaderMorale = state.LeaderMorale;
        var ais = state.Ais.Split(' ').Select(s => s.Split(':')).ToDictionary(p => int.Parse(p[0]), p => p);
        foreach (var c in battle.Combatants.Where(c => c.Ai is not null))
        {
            var p = ais[c.Slot];
            c.Ai!.Flags = (AiFlags)int.Parse(p[1]);
            c.Ai.FlightLeft = int.Parse(p[2]);
        }
    }

    [Fact]
    public void TheScoresWeightsGiveWhat1Point0sCodeGives()
    {
        var weights = Ai.Scores;
        foreach (var own in (bool[])[false, true])
            foreach (var flanking in (bool[])[false, true])
                foreach (var above in (bool[])[false, true])
                    foreach (var ranged in (bool[])[false, true])
                        for (var hp = 0; hp <= 400; hp++)
                        {
                            var health = MathF.Min((float)hp / 317, 1f);
                            Assert.Equal(Original.CellScore(own, flanking, above, health, ranged), Battle.CellScore(weights, own, flanking, above, health, ranged));
                        }
        for (var score = 0; score < 256; score++)
        {
            foreach (var crowded in (bool[])[false, true])
            {
                var (next, zero) = Original.AllyStep(score, crowded);
                Assert.Equal(zero ? null : next, Battle.AllyStep(score, crowded, weights.Ally));
            }
        }
        for (var value = -40; value < 300; value += 3)
            for (var count = -6; count < 8; count++)
                for (var level = 0; level < 16; level++)
                    Assert.Equal(Original.SpellScore(value, count, level), Battle.SpellScore(weights, value, count, level));
    }

    /// <summary>The port's AI code before it read the AI record (docs/systems/combat-ai.md#the-ai-record), as it was.</summary>
    private static class Original
    {
        public static ItemInstance? ArmFromList(Character sheet, ItemCatalog items)
        {
            var weapons = sheet.Sheet.Weapons;
            var first = weapons.Joins;
            var third = weapons.Fights;
            sheet.Equipment.RemoveWeapon();
            sheet.Spares.Clear();
            if (third is { } t)
                sheet.Equipment.EquipWeapon(new ItemInstance(items[t]));
            if (first is { } f && sheet.Equipment.Weapon is null)
                sheet.Equipment.EquipWeapon(new ItemInstance(items[f]));
            return first is { } spare && third is not null ? new ItemInstance(items[spare]) : null;
        }

        public static (int Style, AiKind Kind) Style(Combatant c, Func<WeaponStats, bool> closeRange, bool boss)
        {
            var sheet = c.Sheet;
            var slots = new RecordId?[EnemyAI.ActionSlots];
            for (var i = 0; i < 5; i++)
                slots[i] = i < sheet.Spells.Count ? sheet.Spells[i].Spell.Id : null;
            slots[5] = SpellOf(sheet.Equipment.Armor);
            slots[6] = SpellOf(sheet.Equipment.Shield);
            var clever = sheet.Stats.Base(Stat.Intelligence) >= 15;
            if (sheet.Equipment.Weapon?.Item.Weapon is not { } weapon)
                return (5, AiKind.Caster);
            slots[7] = SpellOf(sheet.Equipment.Weapon);
            var spells = slots.Any(s => s is not null);
            if (weapon.Range == 0)
                return spells ? (boss ? 9 : 6, AiKind.Caster) : (clever ? 1 : 0, AiKind.Melee);
            var both = closeRange(weapon);
            return spells ? (boss ? 10 : both ? 8 : 7, AiKind.Caster) : (both ? 4 : clever ? 3 : 2, AiKind.Ranged);

            static RecordId? SpellOf(ItemInstance? item) => item?.Item.Bonuses.Spell?.Spell;
        }

        public static bool AspectOpposed(Battle b, RecordId? aspect)
        {
            var night = b.PartOfDay == PartOfDay.Night;
            return aspect == BaseAspects.Lunar ? !night : aspect == BaseAspects.Solar && night;
        }

        public static Combatant? LeaderNow(Battle b) => b.LeaderSlot >= 0 ? b.Slots[b.LeaderSlot] : null;

        public static bool IsFriendlySpell(Battle b, Combatant c) => c.CurrentSpell(b)?.Spell.Targeting.Type == SpellTargetType.Party;

        /// <summary>The morale <c>Battle.Morale</c> gave, without its clearing the check or keeping the leader's.</summary>
        public static int Morale(Battle b, Combatant c, bool own)
        {
            var ai = c.Ai!;
            var m = (int)(sbyte)ai.Morale;
            if (AspectOpposed(b, c.Sheet.Aspect))
                m--;
            if (ai.Flags.HasFlag(AiFlags.HitLately))
                m -= 2;
            if (c.Sheet.Stats.Modified(Stat.Stamina) == 0)
                m--;
            if (b.ActiveCounts.Enemies < b.EnemiesOnField >> 1)
                m--;
            if (c.Sheet.Effects.Any(e => e.Harmful))
                m--;
            if (b.ActiveCounts.Party < b.PartySize >> 1)
                m += 2;
            if (!IsFriendlySpell(b, c) && ai.Target >= 0 && b.Slots[ai.Target] is { } target && target.Sheet.Stats.Modified(Stat.Stamina) == 0)
                m += 3;
            if (ai.Flags.HasFlag(AiFlags.Steady))
                m += 2;
            if (own)
            {
                if (b.LeaderGone || LeaderNow(b) is not { Active: true })
                    m -= 4;
                m += LeaderBonus(b.LeaderMorale);
            }
            return Math.Clamp((int)(sbyte)m, 2, 11);
        }

        private static int LeaderBonus(int leaderMorale) => leaderMorale is >= 8 and <= 10 ? 1 : (byte)leaderMorale >= 11 ? 2 : 0;

        public static void CheckFlee(Battle b, Combatant c, bool asked, Lcg rng)
        {
            var ai = c.Ai!;
            if (!asked || (byte)ai.Morale >= 12 || !b.MayCheckMorale(c))
                return;
            if (!b.LeaderGone && LeaderNow(b) is { Ai: not null } leader)
            {
                var m = Morale(b, leader, own: false);
                leader.Ai.Flags &= ~AiFlags.CheckDue;
                b.LeaderMorale = m;
            }
            var morale = Morale(b, c, own: true);
            ai.Flags &= ~AiFlags.CheckDue;
            if (morale < rng.RollD(2, 6))
            {
                if (c.Engaged || !b.HasFleePoints)
                    return;
                ai.FlightLeft = 4;
                ai.Flags |= AiFlags.Fleeing;
            }
            else
            {
                ai.Flags &= ~AiFlags.Fleeing;
            }
        }

        public static bool ReserveFleesOnArrival(Battle b, EntityRecord entity, Lcg rng)
        {
            if (!b.HasFleePoints)
                return false;
            var morale = (int)(sbyte)entity.CharacterSheet.Morale;
            if (morale > 11 || b.ActiveCounts.Enemies <= b.EnemiesOnField >> 1)
                return false;
            var m = morale;
            if (AspectOpposed(b, entity.CharacterSheet.Aspect == BaseAspects.Solar ? BaseAspects.Solar : BaseAspects.Lunar))
                m--;
            if (b.LeaderGone || LeaderNow(b) is not { Active: true })
                m -= 4;
            m += LeaderBonus(b.LeaderMorale);
            m = Math.Clamp(m, 2, 11);
            return m < rng.RollD(2, 6);
        }

        public static int CellScore(bool own, bool flanking, bool above, float health, bool ranged)
        {
            var s = 0;
            if (own)
                s += 25;
            if (flanking)
                s += 20;
            if (above)
                s += 50;
            s += (int)((1f - health) * 15f);
            s &= 0xFF;
            if (ranged)
                s = (s + 10) & 0xFF;
            return s;
        }

        public static (int Score, bool Zero) AllyStep(int score, bool crowded)
        {
            if (crowded)
                return ((score + 5) & 0xFF, false);
            return score < 5 ? (0, true) : (score - 5, false);
        }

        public static int SpellScore(int value, int count, int level) => (value + count * 10 + level) & 0xFF;
    }
}
