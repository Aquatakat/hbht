using System.Numerics;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Items;
using HBHT.Core.Magic;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// What effects do and casting's numbers (docs/systems/magic.md#the-effect-vocabulary), as the importer writes them, against the port's
/// code for them before they came out of it: a cast's cost, targets and reach, a burst's shares, what Cheat Death and Photosynthesis
/// heal, Sense Aura's details, and what the Shadow bars and harms.
/// </summary>
public sealed class EffectRuleParityTests(Na10Import fixture)
{
    private PluginSet Set => fixture.Data.Set;

    private MagicRecord Magic => Set.Singleton<MagicRecord>();

    private static readonly RecordId Shadow = RecordId.Hex(RecordTypes.Entity, 0x0226);

    private static RecordId Spell(int id) => RecordId.Hex(RecordTypes.Spell, id);

    private T Effect<T>(int spell) where T : Effect => Set.Get<SpellRecord>(Spell(spell)).Effects!.OfType<T>().Single();

    [Fact]
    public void EverySpellCostsTakesAndReachesWhatItDid()
    {
        foreach (var spell in Set.All<SpellRecord>(RecordTypes.Spell))
        {
            var teleports = spell.Effects?.Any(e => e is TeleportEffect) == true;
            Assert.Equal(teleports || spell.Targeting.Count == SpellTargetCount.Self && !spell.Targeting.Placed, spell.Targeting.Count == SpellTargetCount.Self);
            Assert.Equal(spell.Effects?.Any(e => e is SenseAuraEffect) == true, spell.Targeting.ReachesAnyDistance);
            for (var level = 0; level <= 20; level++)
            {
                Assert.Equal(Math.Max(1, spell.Stamina - level), Casting.Cost(spell, level, Magic.Cost));
                Assert.Equal(spell.Targeting.Count switch { SpellTargetCount.All => 9, SpellTargetCount.ByLevel => (byte)((level + 1) >> 1), _ => 1 },
                    Casting.TargetCount(spell, level, 9, Magic.LevelsPerTarget));
                // Teleportation's reach was never read: it takes its caster wherever it's put.
                if (!teleports)
                    Assert.Equal(spell.Targeting.Placed ? level : (float)(level * spell.Range), Casting.Reach(spell, level));
                // The aim's marker.
                if (spell.Targeting.Placed)
                    Assert.Equal(teleports ? 1 : level, Casting.Radius(spell, level));
            }
        }
        Assert.Equal(255, Magic.PotionMargin);
    }

    [Fact]
    public void ABurstGivesEachTheShareItDid()
    {
        var flasks = Set.All<ItemRecord>(RecordTypes.Item).SelectMany(i => i.Effects ?? []).OfType<BlastEffect>().ToList();
        Assert.Equal(4, flasks.Count);
        Assert.All(flasks, b => Assert.Equal((BurstFalloff.Square, null), (b.Falloff, b.Reach)));
        var acid = Set.Get<ItemRecord>(PotionId(BasePotion.AcidFlask));
        var corrode = acid.Effects!.OfType<CorrodeEffect>().Single();
        Assert.Equal((BurstFalloff.Square, null, 648000u), (corrode.Falloff, corrode.Reach, acid.Duration!.At(0)));

        for (var dx = 0; dx <= 40; dx++)
        {
            for (var dz = 0; dz <= dx; dz++)
            {
                var squared = (byte)(short)(dx * dx + dz * dz);
                var d = squared > 1 ? squared : 1;
                for (var dice = 0; dice <= 60; dice++)
                {
                    var share = EffectRules.Share(dice, dx * dx + dz * dz, corrode.Falloff, corrode.Reach);
                    Assert.Equal(d <= dice ? dice / d : 0, share);
                    Assert.Equal(-share, corrode.Amount.At(share));
                }
            }
        }
    }

    [Fact]
    public void CheatDeathAndPhotosynthesisHealWhatTheyDid()
    {
        var (cheat, sun) = (Effect<CheatDeathEffect>(0x033F), Effect<HealPerRoundEffect>(0x0339));
        Assert.Equal((null, 1, true), (sun.Amount, sun.PerMargin, sun.DayOnly));
        for (var margin = sbyte.MinValue; ; margin++)
        {
            for (var level = 0; level <= 10; level++)
            {
                var record = new ActiveEffect(Spell(0x033F), [cheat], level, BaseSchools.Necromancy, margin, 1800);
                Assert.Equal((ushort)((margin & 0x7FFF) << 1), (ushort)EffectRules.Saves(cheat, record));
            }
            if (margin == sbyte.MaxValue)
                break;
        }
    }

    /// <summary><c>Battle.ShowAura</c> as it was, for each entity with a sheet's first resistances and the rest, at each level.</summary>
    [Fact]
    public void SenseAuraShowsWhatItDidAtEachLevel()
    {
        var shows = Effect<SenseAuraEffect>(0x0312);
        var text = Set.Singleton<CombatRecord>().Text.Aura;
        var (battle, _, _) = TestBattles.Plain(Set);
        foreach (var target in battle.Combatants)
        {
            for (var level = 0; level <= 12; level++)
            {
                ((IMagicHost)battle).SenseAura(target, level, shows);
                var lines = battle.Aura!.Split('\n');
                var expected = 1 + (level >= 1 ? 1 : 0) + (level >= 3 ? 1 : 0) + (level >= 5 ? 1 : 0)
                    + (level >= 7 ? Math.Min(2, target.Sheet.Sheet.Resistances.Count) : 0) + (level >= 9 ? 1 : 0);
                Assert.Equal((expected, target.Sheet.Name), (lines.Length, lines[0]));
                if (level >= 1)
                    Assert.Contains(lines[1], new[] { text.Leader, text.Follower });
                if (level >= 3)
                    Assert.Equal(text.Hitpoints.Replace("%d", $"{target.Sheet.MaxHp}").Replace("%lu", $"{target.Sheet.MaxHp}"), lines[2]);
                if (level >= 5)
                    Assert.Equal(text.Level.Replace("%d", $"{target.Sheet.Stats.Base(Stat.Level)}").Replace("%lu", $"{target.Sheet.Stats.Base(Stat.Level)}"), lines[3]);
            }
        }
    }

    [Fact]
    public void TheShadowAloneBarsHealingAndTeleportationAndHarmsAllButChaos()
    {
        var entities = Set.All<EntityRecord>(RecordTypes.Entity).ToList();
        var bars = Assert.Single(entities, e => e.Combat?.Bars is not null);
        Assert.Equal(Shadow, bars.Id);
        Assert.Equal(["heal", "teleport"], bars.Combat!.Bars!.Effects);
        Assert.Equal("The Shadow's presence prevents all healing.", bars.Combat.Bars.Says);
        var harms = Set.Singleton<CombatRecord>().Shadow!.Harms;
        Assert.Equal([EntityCategory.Chaos], harms!.NotCategories);
        Assert.Null(harms.Entities);
    }

    /// <summary>
    /// A mod's: a flask whose blast everyone within 3 cells takes whole, one that saps protection by the distance for a while, an entity
    /// that bars it, and a fire as wide at any level.
    /// </summary>
    [Fact]
    public void AModsBurstsBarsAndAreasPlay()
    {
        using var temp = new TempPlugins();
        var set = PluginSet.Load([fixture.Data.Dir, temp.Add("boom", ["aidyn"], ("boom.json", $$"""
            [
              { "patch": "{{PotionId(BasePotion.FireFlask)}}", "effects": [ { "type": "blast", "dice": { "count": 0, "flat": 5 }, "falloff": "None", "reach": 3 } ] },
              { "patch": "{{PotionId(BasePotion.AcidFlask)}}", "duration": { "flat": 1200 },
                "effects": [ { "type": "corrode", "radius": { "count": 0, "flat": 6 }, "amount": { "perLevel": -2 }, "falloff": "Distance" } ] },
              { "patch": "aidyn:spell/0x0305", "targeting": { "radius": { "flat": 3, "perLevel": 0 } } }
            ]
            """))]);
        Assert.Empty(set.Validate(unread: false).Problems);
        var fireball = set.Get<SpellRecord>(Spell(0x0305));
        Assert.Equal((3, 3), (Casting.Radius(fireball, 1), Casting.Radius(fireball, 10)));

        var (battle, _, _) = TestBattles.Plain(set);
        var (thrower, rat) = (battle.Slots[0]!, battle.Combatants.First(c => c.Hostile));
        foreach (var c in battle.Combatants)
            c.Cell = rat.Cell + new Vector2(20, 0);
        rat.Cell -= new Vector2(20, 0);
        var near = battle.Slots[1]!;
        var edge = battle.Slots[2]!;
        (near.Cell, edge.Cell) = (rat.Cell + new Vector2(3, 0), rat.Cell + new Vector2(4, 0));

        Throw(PotionId(BasePotion.AcidFlask));
        Assert.Equal((-12, -4, -2), (rat.Sheet.PotionProtection, near.Sheet.PotionProtection, edge.Sheet.PotionProtection));
        Assert.Equal(1200u, near.Sheet.PotionEffects.Single().Timer);

        var (hp, past) = (near.Sheet.Hp, edge.Sheet.Hp);
        Throw(PotionId(BasePotion.FireFlask));
        Assert.Equal((hp - 5, past), (near.Sheet.Hp, edge.Sheet.Hp));

        void Throw(RecordId flask)
        {
            var record = set.Get<ItemRecord>(flask);
            var landing = new Landing(flask, BaseSchools.Unschooled, 0, 255, new EffectTarget(thrower.Sheet, thrower, battle),
                new EffectTarget(rat.Sheet, rat, battle), battle.Game.Random.Combat) { RecordMargin = 0 };
            EffectLanding.Land(record.Effects!, record.Duration, landing);
        }
    }

    /// <summary>A mod's creature bars an effect type of its own choosing, while it's on the field and no longer.</summary>
    [Fact]
    public void AModsCreatureBarsAnEffectWhileItsInTheBattle()
    {
        using var temp = new TempPlugins();
        var set = PluginSet.Load([fixture.Data.Dir, temp.Add("ward", ["aidyn"], ("ward.json", $$"""
            [ { "patch": "{{TestBattles.Rat}}", "combat": { "bars": { "effects": ["stat", "heal"] } } } ]
            """))]);
        Assert.Empty(set.Validate(unread: false).Problems);
        var (battle, game, _) = TestBattles.Plain(set);
        var alaron = battle.Slots[0]!;
        var potion = set.Get<ItemRecord>(PotionId(BasePotion.Strength));
        var strength = alaron.Sheet.Stats.Base(Stat.Strength);
        Assert.Equal(0, Drink());

        foreach (var rat in battle.Combatants.Where(c => c.Hostile))
            rat.Freed = true;
        Assert.Null(battle.Barring(potion.Effects));
        Assert.True(Drink() > 0);

        int Drink()
        {
            game.Party.Inventory.Add(potion.Id);
            Assert.Equal(DrinkResult.Drunk, Potions.Drink(game.Party, alaron.Sheet, game.Party.Inventory.Catalog[potion.Id], game.Random.Combat, alaron, battle));
            return alaron.Sheet.Stats.Base(Stat.Strength) - strength;
        }
    }
}
