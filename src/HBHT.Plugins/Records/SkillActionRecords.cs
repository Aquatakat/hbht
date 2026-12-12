using System.Text.Json.Serialization;

namespace HBHT.Plugins.Records;

/// <summary>
/// Something a skill lets a member do (docs/systems/characters.md#skill-actions): the Healer's Lay On Hands, Heal With Herbs and Restore, the Troubadour's Perform,
/// the Alchemist's and the Mechanic's crafting. It's offered in the battle's skill list (C-down), the Party tab's popup of the skill,
/// or both; a member uses it at someone (<see cref="Target"/>), or makes one of its skill's recipes (<see cref="Craft"/>).
/// </summary>
/// <remarks>
/// Used at someone, the order is 1.0's: an action whose effects would do nothing to the target is refused, with nothing used; then
/// <see cref="Uses"/> is taken (it's lost if anything after fails); the check's Stamina, if it's paid first, is found; an action that
/// heals is barred where healing is (the Shadow's battle); its own <see cref="Stamina"/> is found and paid; the check is made, and
/// its step is the effects' level; and the effects land, through the one place spells' and potions' do (docs/systems/magic.md#how-effects-land). Without a check,
/// the level is the skill's modified level.
/// </remarks>
/// <param name="Key">Names it within its skill, for a patch: <c>layOnHands</c>.</param>
/// <param name="Name">Its row's words in the Party tab's popup, and the title of the list it opens there; and in the battle's.</param>
/// <param name="In">Where it's offered.</param>
/// <param name="Target">Whom it's used at; none for a craft.</param>
/// <param name="BattleName">Its row's words in the battle's skill list, where they aren't <see cref="Name"/>.</param>
/// <param name="Icon">Its row's icon in the battle's skill list; none, and the skill's own.</param>
/// <param name="Uses">What it uses up from the party's inventory as it's tried: the Healer's herb. The battle lists it only with them in hand.</param>
/// <param name="Offered">
/// The least Stamina a member needs for the battle's skill list to list it, at their level: 1.0's Lay On Hands max(1, 11 − Healer),
/// though it costs 3. Its <c>paid</c> isn't read.
/// </param>
/// <param name="Stamina">What it costs of its own, found after the bar and paid before the check: without it, it fails.</param>
/// <param name="Check">
/// What the member rolls (docs/systems/characters.md#skill-checks), who must be <see cref="SkillCheckWho.Chosen"/>: a pass's step is the effects' level, and a
/// failure ends it. None, and it always works, at the skill's level.
/// </param>
/// <param name="Effects">What it does to the target, in the effect vocabulary of spells and potions (ADR 0020), happening once.</param>
/// <param name="Craft">
/// It makes its skill's recipes (<see cref="RecipeRecord.Skill"/>) in this manner, each made by the skill's <c>craft</c> check, in
/// place of a target and effects.
/// </param>
/// <param name="None">
/// A craft's: what the Party tab says, rather than opening an empty list, when no recipe is offered (1.0's Mechanic, "You do not
/// have the components to create any armor.").
/// </param>
public sealed record SkillAction(
    string Key,
    string Name,
    SkillActionPlaces In,
    ActionTarget? Target = null,
    string? BattleName = null,
    RecordId? Icon = null,
    [property: KeyedList(nameof(Ingredient.Item))] IReadOnlyList<Ingredient>? Uses = null,
    SkillStamina? Offered = null,
    SkillStamina? Stamina = null,
    SkillCheck? Check = null,
    IReadOnlyList<Effect>? Effects = null,
    CraftManner? Craft = null,
    string? None = null);

/// <summary>Where a skill's action is offered.</summary>
[Flags]
public enum SkillActionPlaces
{
    None = 0,
    /// <summary>
    /// The pause menu's Party tab, in trek: A on the skill opens its popup, and a popup of its actions under the skill's
    /// <see cref="SkillRecord.ActionsTitle"/> when it has more than one (<c>get_crafting_menu</c>).
    /// </summary>
    Menu = 1,
    /// <summary>
    /// The battle's skill list (C-down, <c>CombatMenu.BuildSpellsMenu</c>, <c>0x80088B58</c>), before the spells, for a member whose
    /// modified level isn't 0, with what it uses in hand and the Stamina <see cref="SkillAction.Offered"/> asks.
    /// </summary>
    Battle = 2,
}

/// <summary>Whom a skill's action is used at.</summary>
public enum ActionTarget
{
    /// <summary>
    /// The member using it, in the battle through the Troubadour's prompt (state 25), where A starts it. A performance's alone.
    /// </summary>
    Self,
    /// <summary>
    /// A living member, the user among them: in the Party tab picked from the living; in the battle one of the user's side within melee
    /// reach and sight, whom its effects would do something for (Heal With Herbs).
    /// </summary>
    Ally,
    /// <summary>As <see cref="Ally"/>, but never the user (Lay On Hands).</summary>
    OtherAlly,
}

/// <summary>How a crafting action makes its recipes: 1.0's two ways, its potions' and its armor's.</summary>
public enum CraftManner
{
    /// <summary>
    /// The potions' (<c>potionCraft.cpp</c>, <c>Party::CraftPotion</c>): offered by the member's modified level, ingredients in hand or
    /// not; a full stack is refused, then the ingredients are used up, a member whose level falls short fails, and the check makes one
    /// if its step reaches the recipe's. The result says potion, or flask for a flask. The list is <c>WidgetPotionCraft</c>'s, a row taller.
    /// </summary>
    Potion,
    /// <summary>
    /// Armor's (<c>Armorcraft.cpp</c>, <c>Party::CraftArmor</c>): offered by the member's base level, with the ingredients in hand; the
    /// check is made first, then the ingredients are used up, and it's made if the step reaches the recipe's. The result says armor.
    /// </summary>
    Armor,
}

/// <summary>
/// A battle's chance scaled by a performance: <see cref="Flat"/> + <see cref="PerLevel"/> × the performance's level (its step, a byte),
/// in single precision, as 1.0's <c>Combatant.TroubadourScale</c> (<c>0x80062C58</c>) works it.
/// </summary>
public sealed record ChanceScale(float Flat = 1, float PerLevel = 0)
{
    public float At(int level) => Flat + PerLevel * (byte)level;
}
