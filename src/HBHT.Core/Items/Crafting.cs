using HBHT.Core.Characters;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Items;

/// <summary>What making something from a recipe did.</summary>
public enum CraftResult
{
    Made,
    /// <summary>The check failed: the ingredients are used up all the same.</summary>
    Failed,
    /// <summary>The party lacks an ingredient. Nothing is used.</summary>
    MissingIngredients,
    /// <summary>The party's stack of the potion is full. Nothing is used.</summary>
    StackFull,
    /// <summary>The member's skill is below the recipe's level.</summary>
    TooLow,
}

/// <summary>How a skill's action at someone went (docs/systems/characters.md#skill-actions; <c>Party::PrintHeal</c>, <c>HerbHeal</c>, <c>HealingFunc2</c>).</summary>
public enum HealOutcome
{
    /// <summary>It was done: the target gained <see cref="HealResult.Amount"/>.</summary>
    Healed,
    /// <summary>Its effects would do nothing: the target's hit points are full, or the stat isn't hurt. Nothing is used.</summary>
    AlreadyWell,
    /// <summary>The user lacked the Stamina, or the check failed, or it healed nothing. What it uses is used up all the same.</summary>
    Failed,
    /// <summary>Something it uses (the Healer's herb) isn't in the inventory.</summary>
    Missing,
    /// <summary>
    /// Healing is barred in a battle with the Shadow (Common line 437, "The Shadow's presence prevents all healing."): once what it
    /// uses is taken and its check's Stamina found, before its own Stamina, so Lay On Hands is refused before its cost and Heal With
    /// Herbs after its herb is used up.
    /// </summary>
    Barred,
}

public readonly record struct HealResult(HealOutcome Outcome, int Amount = 0);

/// <summary>
/// Making a recipe (<c>potionCraft.cpp</c>, <c>Armorcraft.cpp</c>): a skill whose action crafts (<see cref="SkillAction.Craft"/>,
/// docs/systems/characters.md#skill-actions) makes the recipes that name it, in its manner, the potions' or armor's, each by the skill's craft check.
/// </summary>
public static class Crafting
{
    /// <summary>The base game's crafting skills: the Alchemist's potions, the Mechanic's armor.</summary>
    public static readonly RecordId Alchemist = ((SkillId)Skill.Alchemist).Record;
    public static readonly RecordId Mechanic = ((SkillId)Skill.Mechanic).Record;

    /// <summary>
    /// The recipes a member is offered, in order, by each recipe's skill's craft manner: a potion's whose level the member's modified
    /// level reaches (<c>WidgetPotionCraft</c>), armor's whose ingredients the party has and whose level their base level reaches
    /// (<c>WidgetArmorCraft</c>). A recipe of a skill that crafts nothing isn't offered.
    /// </summary>
    public static IEnumerable<RecipeRecord> Offered(Party party, Character member, IEnumerable<RecipeRecord> recipes) => recipes.Where(r =>
        SkillId.TryFromRecord(r.Skill) is { } skill && SkillActions.Craft(member.Rules, skill) switch
        {
            CraftManner.Potion => r.Level <= member.Skills.Modified(skill),
            CraftManner.Armor => r.Level <= member.Skills.Base(skill) && r.Ingredients.All(i => party.Inventory.Count(i.Item) >= i.Count),
            _ => false,
        });

    /// <summary>Makes something from a recipe in its skill's manner; a skill that crafts nothing makes nothing.</summary>
    public static CraftResult Make(Party party, Character member, RecipeRecord recipe, IRandom random) =>
        SkillId.TryFromRecord(recipe.Skill) is { } skill ? SkillActions.Craft(member.Rules, skill) switch
        {
            CraftManner.Potion => Brew(party, member, recipe, random),
            CraftManner.Armor => MakeArmor(party, member, recipe, random),
            _ => CraftResult.TooLow,
        } : CraftResult.TooLow;

    /// <summary>
    /// Brews in the potions' manner (<c>WidgetPotionCraft::AFunc</c>, <c>Party::CraftPotion</c>): the ingredients are used up, then
    /// the member makes the recipe's skill's craft check (<see cref="SkillChecks.Craft"/>; 1.0's Alchemist rolls d100 against
    /// Intelligence × 3 + Alchemist × 6, free), and makes one if the step reaches the recipe's.
    /// </summary>
    public static CraftResult Brew(Party party, Character member, RecipeRecord recipe, IRandom random)
    {
        var inventory = party.Inventory;
        if (recipe.Ingredients.Any(i => inventory.Count(i.Item) < i.Count))
            return CraftResult.MissingIngredients;
        if (inventory.Count(recipe.Product) >= inventory.Catalog.Rules.StackLimit)
            return CraftResult.StackFull;
        foreach (var ingredient in recipe.Ingredients)
            inventory.Take(ingredient.Item, ingredient.Count);
        if (SkillId.TryFromRecord(recipe.Skill) is not { } skill || member.Skills.Modified(skill) < recipe.Level)
            return CraftResult.TooLow;
        var step = CraftCheck(member, skill, random);
        if (step == 0 || step < recipe.Step)
            return CraftResult.Failed;
        return inventory.Add(recipe.Product) ? CraftResult.Made : CraftResult.Failed;
    }

    /// <summary>
    /// Makes in armor's manner (<c>WidgetArmorCraft::AFunc</c>, <c>Party::CraftArmor</c>): the member first makes the recipe's
    /// skill's craft check (<see cref="SkillChecks.Craft"/>; 1.0's Mechanic rolls d100 against (Mechanic × 5 + Intelligence +
    /// Dexterity) × 2 and pays 5 less their level in Stamina, at least 1, if they pass and can, <c>ArmorCraftCheck</c>); then the
    /// ingredients (1.0's hide) are used up, and the armor is made if the step reaches the recipe's.
    /// </summary>
    public static CraftResult MakeArmor(Party party, Character member, RecipeRecord recipe, IRandom random)
    {
        var inventory = party.Inventory;
        // 1.0 masks the sum to 15 bits before it's doubled, which leaves the doubled sum's 16 bits, the check's total, as they are.
        var step = SkillId.TryFromRecord(recipe.Skill) is { } skill ? CraftCheck(member, skill, random) : 0;
        if (recipe.Ingredients.Any(i => inventory.Count(i.Item) < i.Count))
            return CraftResult.MissingIngredients;
        foreach (var ingredient in recipe.Ingredients)
            inventory.Take(ingredient.Item, ingredient.Count);
        if (step < recipe.Step)
            return CraftResult.Failed;
        inventory.Add(recipe.Product);
        return CraftResult.Made;
    }

    // The recipe's skill's craft check (SkillChecks.Craft), made by the member the menu picked; 0 for a skill with none.
    private static int CraftCheck(Character member, SkillId skill, IRandom random) =>
        member.Rules.Checks is var checks && checks.Of(skill, CheckUse.Craft) is { } check ? checks.Check(member, skill, check, random) : 0;
}
