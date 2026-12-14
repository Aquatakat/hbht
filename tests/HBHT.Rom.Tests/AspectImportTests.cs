using System.Text.Json;
using HBHT.Core.Calendar;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Magic;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Db;
using HBHT.Rom.Engine;
using HBHT.Rom.Import;

namespace HBHT.Rom.Tests;

/// <summary>
/// The aspects, and what elements and schools say of spells (docs/systems/magic.md#the-records), as the importer writes them: against 1.0's tables, and against
/// the port's code for them before they came out of it.
/// </summary>
public sealed class AspectImportTests(Na10Import fixture)
{
    private PluginSet Set => fixture.Data.Set;

    [Fact]
    public void TheHandMadeKindsTheCoresTestsPlayByAreTheImports()
    {
        Same(Kinds.Aspects.Values, Set.All<AspectRecord>(RecordTypes.Aspect));
        Same(Kinds.Elements.Values, Set.All<ElementRecord>(RecordTypes.Element));
        Same(Kinds.Schools.Values, Set.All<SchoolRecord>(RecordTypes.School));
        Same(Kinds.Containers.Values, Set.All<ContainerKindRecord>(RecordTypes.ContainerKind));

        static void Same<T>(IEnumerable<T> expected, IEnumerable<T> actual) => Assert.Equal(
            expected.Select(e => JsonSerializer.Serialize(e, PluginJson.Options)).Order(StringComparer.Ordinal),
            actual.Select(a => JsonSerializer.Serialize(a, PluginJson.Options)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void OnlyTheUnschooledIsUndispellable()
    {
        var schools = Set.All<SchoolRecord>(RecordTypes.School).ToList();
        Assert.Equal(6, schools.Count);
        Assert.Equal([RecordId.Decimal(RecordTypes.School, 4)], schools.Where(s => s.Undispellable).Select(s => s.Id));
    }

    [Theory]
    [MemberData(nameof(TestRoms.Versions), MemberType = typeof(TestRoms))]
    public void TheAspectsReadTheSameInEveryVersion(RomVersionId id)
    {
        var rom = TestRoms.Get(id);
        var items = ItemTables.Read(rom);
        var aspects = KindImporter.BuildAspects(items, GameDb.Read(rom), CastingFactors.Read(rom));
        Assert.Equal([("Lunar", "Target must have Lunar aspect!", 0x01A3), ("Solar", "Target must have Solar aspect!", 0x01A4)],
            aspects.Select(a => (a.Name, a.Needed, Convert.ToInt32(a.Icon!.Value.Key[2..], 16))));
    }

    /// <summary>Every base entity has an aspect, so 1.0's reading of none as Lunar, for a reserve's morale, is never reached.</summary>
    [Fact]
    public void EveryEntityWithASheetHasAnAspect() =>
        Assert.All(Set.All<EntityRecord>(RecordTypes.Entity).Where(e => e.Sheet is not null), e => Assert.Contains(e.CharacterSheet.Aspect, Kinds.Aspects.Keys.Cast<RecordId?>()));

    /// <summary><c>Battle.AspectScale</c>, <c>Battle.AspectOpposed</c> and <c>Casting.Chance</c>'s factor as they were, in each part of the day.</summary>
    [Fact]
    public void TheAspectsGiveWhatTheCodeTheyCameOutOfGave()
    {
        var (battle, game, _) = TestBattles.Plain(Set);
        var rat = battle.Combatants.First(c => c.Hostile).Sheet;
        var alaron = battle.Slots[0]!.Sheet;
        Assert.Equal((BaseAspects.Lunar, BaseAspects.Solar), (rat.Aspect, alaron.Aspect));
        var rules = Set.Singleton<MagicRecord>().Casting;
        foreach (var part in Enum.GetValues<PartOfDay>())
        {
            game.Weather.PartOfDay = part;
            Assert.Equal(part, battle.PartOfDay);
            foreach (var who in new[] { rat, alaron })
            {
                var lunar = who == rat;
                var favoured = lunar == (part == PartOfDay.Night);
                Assert.Equal(!favoured, Set.Get<AspectRecord>(who.Aspect!.Value).Opposed((int)part));
                for (var chance = -300; chance <= 600; chance++)
                    Assert.Equal((short)(int)(chance * (favoured ? 1.25f : 0.75f)), battle.AspectScale(who, chance));
                for (var moon = 0; moon < 4; moon++)
                {
                    var factor = lunar ? new[] { 0.5f, 0.75f, 1.25f, 1.5f }[moon] : new[] { 0.75f, 1.25f, 1.25f, 0.75f, 0.75f }[(int)part];
                    for (var level = 0; level <= 10; level++)
                    {
                        var sum = (ushort)(who.Stats.Modified(Stat.Intelligence) * 4 + level * 6 + who.Stats.Base(Stat.Level));
                        Assert.Equal(Math.Max(5, (int)(sum * factor)), Casting.Chance(who, level, rules, part, moon, 0, hostile: lunar));
                    }
                }
            }
        }
    }

    /// <summary><c>Casting.Meets</c> as it was, for every element's resistance against every spell.</summary>
    [Fact]
    public void AResistanceMeetsTheSpellsItDid()
    {
        var met = 0;
        foreach (var spell in Set.All<SpellRecord>(RecordTypes.Spell))
        {
            var damage = spell.Effects?.OfType<DamageEffect>().SelectMany(d => d.Elements).ToList() ?? [];
            for (var n = 1; n <= 16; n++)
            {
                var meets = n switch
                {
                    2 => spell.Aspect == BaseAspects.Solar,
                    3 or 14 or 15 or 16 => false,
                    4 => spell.School == BaseSchools.Necromancy,
                    6 => spell.Aspect == BaseAspects.Lunar,
                    7 => spell.School == BaseSchools.Naming,
                    9 => true,
                    11 => spell.School == BaseSchools.Star,
                    12 => spell.School == BaseSchools.Elemental,
                    13 => spell.School == BaseSchools.Chaos,
                    _ => damage.Contains(RecordIds.Element(n)),
                };
                Assert.True(meets == Set.Get<ElementRecord>(RecordIds.Element(n)).Meets(spell, damage), $"{spell.Name} and element {n}");
                met += meets ? 1 : 0;
            }
        }
        Assert.True(met > 59);
    }

    /// <summary>A mod's school, resisted by an element of its own, and an aspect whose hour is the evening, play in a battle.</summary>
    [Fact]
    public void AModsAspectAndElementPlay()
    {
        using var temp = new TempPlugins();
        var set = PluginSet.Load([fixture.Data.Dir, temp.Add("dusk", ["aidyn"], ("dusk.json", $$"""
            [
              { "id": "dusk:aspect/dusk", "name": "Dusk", "needed": "Only dusk will do!", "fighting": { "evening": 2, "morning": 0.5 } },
              { "id": "dusk:school/tide", "name": "Tide" },
              { "id": "dusk:element/tide", "name": "Tide", "school": "dusk:school/tide" },
              { "patch": "{{TestBattles.Rat}}", "sheet": { "aspect": "dusk:aspect/dusk" } }
            ]
            """))]);
        Assert.Empty(set.Validate(unread: false).Problems);
        var (battle, game, _) = TestBattles.Plain(set);
        var rat = battle.Combatants.First(c => c.Hostile).Sheet;
        int At(PartOfDay part)
        {
            game.Weather.PartOfDay = part;
            return battle.AspectScale(rat, 40);
        }
        Assert.Equal([20, 40, 40, 80, 40], Enum.GetValues<PartOfDay>().Select(At));

        var fireball = set.Get<SpellRecord>(RecordId.Hex(RecordTypes.Spell, 0x0305));
        var tide = set.Get<ElementRecord>(RecordId.Parse("dusk:element/tide"));
        Assert.True(tide.Meets(fireball with { School = RecordId.Parse("dusk:school/tide") }, []));
        Assert.False(tide.Meets(fireball, [RecordIds.Element(5)]));
    }
}
