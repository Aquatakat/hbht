using HBHT.Plugins;
using System.Globalization;
using HBHT.Core.Characters;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

public class SpellOrderTests
{
    private static CharacterRules Rules => Characters.Rules;

    private static LearnedSpell Learn(int id, RecordId school, int? position) =>
        new(Characters.Spell(id, school, wizard: 1, cost: 100) with { Position = position }, 1);

    private static IEnumerable<int> Ids(IEnumerable<LearnedSpell> spells) =>
        spells.Select(s => int.Parse(s.Spell.Id.Key[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture));

    [Fact]
    public void AStarCharacterKeepsTheUnschooledSpellsThenStarsInTheSpellTablesOrder()
    {
        LearnedSpell[] learnt =
        [
            Learn(0x0501, BaseSchools.Star, 20),
            Learn(0x0401, BaseSchools.Unschooled, 50),
            Learn(0x0502, BaseSchools.Star, 10),
            Learn(0x0402, BaseSchools.Unschooled, 5),
        ];

        Assert.Equal([0x0402, 0x0401, 0x0502, 0x0501], Ids(CharacterSaves.SpellOrder(Rules, learnt, BaseSchools.Star)));
    }

    [Fact]
    public void AChaosAlaronKeepsStarThenTheElementalNamingAndNecromancySpells()
    {
        LearnedSpell[] learnt =
        [
            Learn(0x0301, BaseSchools.Necromancy, 1),
            Learn(0x0201, BaseSchools.Naming, 1),
            Learn(0x0101, BaseSchools.Elemental, 9),
            Learn(0x0102, BaseSchools.Elemental, 3),
            Learn(0x0501, BaseSchools.Star, 7),
            Learn(0x0401, BaseSchools.Unschooled, 30),
        ];

        Assert.Equal([0x0401, 0x0501, 0x0102, 0x0101, 0x0201, 0x0301],
            Ids(CharacterSaves.SpellOrder(Rules, learnt, BaseSchools.Chaos)));
    }

    [Fact]
    public void ASpellWithNoPlaceInTheTableGoesAfterThoseWithOneInItsSchool()
    {
        LearnedSpell[] learnt =
        [
            Learn(0x0402, BaseSchools.Unschooled, null),
            Learn(0x0401, BaseSchools.Unschooled, 40),
            Learn(0x0502, BaseSchools.Star, null),
            Learn(0x0501, BaseSchools.Star, 2),
        ];

        Assert.Equal([0x0401, 0x0402, 0x0501, 0x0502], Ids(CharacterSaves.SpellOrder(Rules, learnt, BaseSchools.Star)));
    }

    [Fact]
    public void ASpellOfAnotherSchoolGoesLastWhereTheOriginalWouldDropIt()
    {
        LearnedSpell[] learnt =
        [
            Learn(0x0101, BaseSchools.Elemental, 1),
            Learn(0x0501, BaseSchools.Star, 2),
            Learn(0x0401, BaseSchools.Unschooled, 3),
            Learn(0x0301, BaseSchools.Necromancy, 4),
        ];

        // A mod's school that has no record keeps its own alone.
        Assert.Equal([0x0401, 0x0101, 0x0501, 0x0301], Ids(CharacterSaves.SpellOrder(Rules, learnt, RecordId.Parse("mod:school/tide"))));
        // A Necromancy character's own school comes after the unschooled spells, and the Star spell goes last.
        Assert.Equal([0x0401, 0x0301, 0x0101, 0x0501], Ids(CharacterSaves.SpellOrder(Rules, learnt, BaseSchools.Necromancy)));
    }
}
