using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>
/// The skills' actions carried out from their records (docs/systems/characters.md#skill-actions): what a mod can change, beyond the base game's numbers the parity
/// test holds them to.
/// </summary>
public class SkillActionTests
{
    /// <summary>The test rules with skill slot <paramref name="slot"/>'s record changed.</summary>
    private static CharacterRules With(int slot, Func<SkillRecord, SkillRecord> change)
    {
        var rules = Characters.Rules;
        return new CharacterRules(rules.Stats, [.. rules.Skills.Select((s, i) => i == slot ? change(s) : s)], rules.Progression)
        {
            Magic = rules.Magic,
            Schools = rules.Schools,
            Elements = rules.Elements,
        };
    }

    private static Character Member(CharacterRules rules, SkillLevels skills) =>
        Character.Create(Characters.Alaron().WithAttributes(new Attributes(18, 12, 15, 15, 15, 30)).WithSkills(skills), rules, _ => Characters.Fireball);

    /// <summary>
    /// A mod's crafting skill lists its own recipes: Loremaster given a craft in the potions' manner and a craft check offers the
    /// recipes that name it by its modified level, and brews them by its check.
    /// </summary>
    [Fact]
    public void AModsCraftingSkillListsAndMakesItsOwnRecipes()
    {
        var lore = ((SkillId)Skill.Loremaster).Record;
        var rules = With((int)Skill.Loremaster, s => s with
        {
            Actions = [new SkillAction("scribing", "Scribe", SkillActionPlaces.Menu, Craft: CraftManner.Potion)],
            Checks = new SkillChecks(Craft: new SkillCheck(SkillCheckWho.Chosen, PerLevel: 10)),
        });
        var member = Member(rules, new SkillLevels(Loremaster: 3));
        var party = TradeData.PartyOf(TradeData.Catalog(), null, member);
        var recipes = new[]
        {
            TradeData.Recipe(1, lore, TradeData.Potion.Id, 3, 0),
            TradeData.Recipe(2, lore, TradeData.Potion.Id, 4, 0),
            TradeData.Recipe(3, Crafting.Alchemist, TradeData.Potion.Id, 1, 0),
        };

        Assert.Equal([recipes[0]], Crafting.Offered(party, member, recipes));
        // Loremaster 3 × 10 is 30; a roll of 10 leaves 20, step 1.
        Assert.Equal(CraftResult.Made, Crafting.Make(party, member, recipes[0], new ScriptedRandom(RandomFor.D(100, 10))));
        Assert.Equal(1, party.Inventory.Count(TradeData.Potion.Id));
    }

    /// <summary>A skill without a craft action offers none of its recipes, and makes nothing of them.</summary>
    [Fact]
    public void ASkillWithoutACraftOffersNothing()
    {
        var rules = With((int)Skill.Alchemist, s => s with { Actions = null });
        var member = Member(rules, new SkillLevels(Alchemist: 5));
        var party = TradeData.PartyOf(TradeData.Catalog(), null, member);
        var recipe = TradeData.Recipe(1, Crafting.Alchemist, TradeData.Potion.Id, 1, 0);

        Assert.Empty(Crafting.Offered(party, member, [recipe]));
        Assert.Equal(CraftResult.TooLow, Crafting.Make(party, member, recipe, new ScriptedRandom()));
    }

    /// <summary>
    /// The battle lists each skill's battle actions in slot order, for a level that isn't 0, with what they use in hand and the Stamina
    /// they're offered at: the Healer's Lay On Hands from max(1, 11 − Healer), Heal With Herbs with a herb, then Perform.
    /// </summary>
    [Fact]
    public void TheBattleListsTheActionsOfferedInSlotOrder()
    {
        var member = Member(Characters.Rules, new SkillLevels(Healer: 4, Troubadour: 1));
        var party = TradeData.PartyOf(TradeData.Catalog(), null, member);

        Assert.Equal(["layOnHands", "perform"], SkillActions.InBattle(member, party.Inventory).Select(c => c.Action.Key));
        party.Inventory.Add(SkillActionData.Herb);
        Assert.Equal(["layOnHands", "healWithHerbs", "perform"], SkillActions.InBattle(member, party.Inventory).Select(c => c.Action.Key));
        // 11 − 4 is 7 for Lay On Hands; 6 is under it.
        member.Stats.ChangeCurrent(Stat.Stamina, 6 - member.Stats.Modified(Stat.Stamina));
        Assert.Equal(["healWithHerbs", "perform"], SkillActions.InBattle(member, party.Inventory).Select(c => c.Action.Key));
    }

    /// <summary>A check that passes at its total (Perform's) passes when the roll is the total, at the first step; others fail there.</summary>
    [Fact]
    public void ACheckThatPassesAtItsTotalPassesOnIt()
    {
        var member = Member(Characters.Rules, new SkillLevels(Troubadour: 2));
        // (2 × 5 + 18) × 2 is 56.
        var check = SkillActionData.Perform.Check!;
        Assert.Equal(1, Characters.Rules.Checks.Check(member, Skill.Troubadour, check, new ScriptedRandom(RandomFor.D(100, 56))));
        Assert.Equal(0, Characters.Rules.Checks.Check(member, Skill.Troubadour, check, new ScriptedRandom(RandomFor.D(100, 57))));
        Assert.Equal(0, Characters.Rules.Checks.Check(member, Skill.Troubadour, check with { PassesAtTotal = false }, new ScriptedRandom(RandomFor.D(100, 56))));
    }

    /// <summary>A restore of one stat restores it without asking, and a heal with no check heals at the skill's level.</summary>
    [Fact]
    public void ARestoreOfOneStatAndAHealWithoutACheck()
    {
        var mend = new SkillAction("mend", "Mend", SkillActionPlaces.Menu, ActionTarget.Ally,
            Effects: [new RestoreStatEffect(new Magnitude(3), [RecordIds.Stat(4)]), new HealEffect(Amount: new Magnitude(0, 1))]);
        Assert.Empty(SkillActions.StatChoice(mend));
        var healer = Member(Characters.Rules, new SkillLevels(Healer: 6));
        var target = TradeData.Member(1);
        var party = TradeData.PartyOf(TradeData.Catalog(), null, healer, target);
        target.TakeDamage(10);
        target.Stats.ChangeCurrent(Stat.Strength, -5);
        var (hp, strength) = (target.Hp, target.Stats.Modified(Stat.Strength));

        var result = SkillActions.Use(party, healer, new SkillActionChoice(Skill.Healer, mend), target, new ScriptedRandom());

        Assert.Equal((HealOutcome.Healed, hp + 6, strength + 3), (result.Outcome, target.Hp, target.Stats.Modified(Stat.Strength)));
        Assert.Equal(6 + 3, result.Amount);
    }
}
