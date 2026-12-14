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
/// <param name="Places">Where it's offered.</param>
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
/// <param name="Text">What it says as it's carried out (<see cref="ActionText"/>): which lines it needs is by what it is.</param>
public sealed record SkillAction(
    string Key,
    string Name,
    SkillActionPlaces Places,
    ActionTarget? Target = null,
    string? BattleName = null,
    [property: RefersTo(RecordTypes.Image)] RecordId? Icon = null,
    [property: KeyedList(nameof(Ingredient.Item))] IReadOnlyList<Ingredient>? Uses = null,
    SkillStamina? Offered = null,
    SkillStamina? Stamina = null,
    SkillCheck? Check = null,
    IReadOnlyList<Effect>? Effects = null,
    CraftManner? Craft = null,
    ActionText? Text = null);

/// <summary>
/// What a skill's action says (docs/systems/characters.md#skill-actions), in words, with a placeholder in braces for what the engine fills in: <c>{user}</c>, the
/// member who used it; <c>{target}</c>, whom at; <c>{amount}</c>, the hit points it healed or the points it restored; <c>{stat}</c>, the
/// stat chosen to restore; <c>{product}</c>, the name of what a recipe makes; <c>{performer}</c>, who's performing already. The base
/// plugin's are the Common strings' and the combat strings', each <c>%s</c> and <c>%d</c> named for what 1.0 fills it with. Which lines
/// an action needs, and which placeholders each may hold, is by what it is: validation refuses one it needs and lacks, one it never
/// says, and a placeholder the engine has nothing for there.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>An action used at someone in the Party tab: <see cref="Done"/>, <see cref="NotNeeded"/> and <see cref="Failed"/>, with
/// <c>{user}</c> and <c>{target}</c>, <c>{amount}</c> in <see cref="Done"/>, and <c>{stat}</c> in all three for one that chooses which
/// stat to restore.</item>
/// <item>In the battle: <see cref="BattleDone"/> and <see cref="BattleFailed"/>, with <c>{user}</c> and <c>{target}</c>.</item>
/// <item>A performance: <see cref="BattleDone"/>, <see cref="BattleFailed"/>, <see cref="TooWeak"/> and <see cref="Continues"/> with
/// <c>{user}</c>, and <see cref="AlreadyPerforming"/> with <c>{user}</c> and <c>{performer}</c>.</item>
/// <item>A craft: <see cref="Done"/> and <see cref="Failed"/>, and in the potions' manner <see cref="Missing"/>, with <c>{user}</c> and
/// <c>{product}</c>; <see cref="Flask"/> and <see cref="None"/> if it wants them.</item>
/// </list>
/// </remarks>
/// <param name="Done">
/// The Party tab's line when it's done: 1.0's healing "%s heals %s by %d." (Common 440, <c>Party.LayOnHands</c> <c>0x800778A8</c>), as
/// <c>{user} heals {target} by {amount}.</c>; Restore's "%s's %s restored by %d" (446, <c>0x80077E50</c>), the target first; a potion's
/// "Potion successfully created." (456, <c>0x80003414</c>), armor's "Armor successfully created." (464, <c>0x80002D4C</c>).
/// </param>
/// <param name="NotNeeded">
/// When it would do nothing for the target, and nothing is used: "%s already at max health." (439, <c>0x80077800</c>), Restore's
/// "%s's %s at max." (470, <c>0x80077CA0</c>).
/// </param>
/// <param name="Failed">
/// When it fails, or what it uses isn't there: "%s failed to complete the task." (438, <c>0x800778C8</c>), the user's; a craft's when its
/// check fails, the member's level falls short or the stack is full: "You failed to create the Potion." (455, <c>0x800033D4</c>), "You
/// failed to create the armor." (463, <c>0x80002D44</c>).
/// </param>
/// <param name="Missing">
/// The potions' manner's, when the party lacks an ingredient and nothing is used: "You do not have the right components to create that
/// potion." (457, <c>0x80003454</c>). Armor's lists only the recipes whose ingredients are in hand.
/// </param>
/// <param name="Flask">
/// The potions' manner's lines for a product that's thrown, a flask, in place of the others (1.0's 458–460, by the recipe's kind,
/// <c>0x800033E0</c>, <c>0x80003420</c>, <c>0x80003460</c>). None, and a flask's are the others.
/// </param>
/// <param name="None">
/// What the Party tab says, rather than opening an empty list, when the craft offers no recipe: 1.0's Mechanic's "You do not have the
/// components to create any armor." (461, <c>0x800028F0</c>). None, and the empty list opens.
/// </param>
/// <param name="BattleDone">
/// The battle's line when it's done, shown and queued: "%s heals %s" (the combat strings' <c>0x10</c>, <c>Combatant.ResolveHealer</c>
/// <c>0x80065A10</c>), the hit points it gained queued after it in the potions' own line; a performance's "%s performs" (<c>0xCC</c>,
/// <c>Combatant.StartTroubadour</c> <c>0x800665B0</c>).
/// </param>
/// <param name="BattleFailed">
/// When it fails in the battle: "%s fails to perform healing" (<c>0x1C</c>, <c>0x80065A78</c>); "%s fails to perform" (<c>0xC8</c>,
/// <c>0x800664EC</c>), which a performance also says when the battle's bonus is up and no member is performing.
/// </param>
/// <param name="TooWeak">A performance's, by a user with no Stamina: "%s is too weak to perform" (<c>0xC4</c>, <c>0x80066400</c>).</param>
/// <param name="AlreadyPerforming">
/// A performance's, while a member is performing already (one at a time): "%s is already performing" (<c>0xC0</c>, <c>0x80066398</c>),
/// the performer's name.
/// </param>
/// <param name="Continues">
/// A performance's, at the start of each of the performer's turns after: "%s continues to perform" (<c>0xD0</c>, <c>TurnOrder.BeginTurn</c>
/// <c>0x8006AAB0</c>).
/// </param>
public sealed record ActionText(
    string? Done = null,
    string? NotNeeded = null,
    string? Failed = null,
    string? Missing = null,
    CraftLines? Flask = null,
    string? None = null,
    string? BattleDone = null,
    string? BattleFailed = null,
    string? TooWeak = null,
    string? AlreadyPerforming = null,
    string? Continues = null)
{
    /// <summary>The placeholders a line may hold, in braces.</summary>
    public const string User = "{user}", Target = "{target}", Amount = "{amount}", Stat = "{stat}", Product = "{product}", Performer = "{performer}";

    /// <summary>A line with its placeholders filled; one given nothing is left as it is.</summary>
    public static string Fill(string line, string? user = null, string? target = null, int? amount = null, string? stat = null,
        string? product = null, string? performer = null)
    {
        var text = new System.Text.StringBuilder(line);
        Put(User, user);
        Put(Target, target);
        Put(Amount, amount?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Put(Stat, stat);
        Put(Product, product);
        Put(Performer, performer);
        return text.ToString();

        void Put(string placeholder, string? value)
        {
            if (value is not null)
                text.Replace(placeholder, value);
        }
    }

    /// <summary>The placeholders in a line, in braces, in order: <c>{user}</c> and the rest, or a name the engine doesn't fill.</summary>
    public static IEnumerable<string> Placeholders(string line) =>
        System.Text.RegularExpressions.Regex.Matches(line, @"\{[A-Za-z]+\}").Select(m => m.Value);
}

/// <summary>The potions' manner's lines for a flask (<see cref="ActionText.Flask"/>): 1.0's Common 459, 458 and 460.</summary>
/// <param name="Done">"Flask successfully created."</param>
/// <param name="Failed">"You failed to create the Flask."</param>
/// <param name="Missing">"You do not have the right components to create that flask."</param>
public sealed record CraftLines(string Done, string Failed, string Missing);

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
/// <param name="Flat">What the chance is multiplied by at level 0.</param>
/// <param name="PerLevel">What each level of the performance adds to that.</param>
public sealed record ChanceScale(float Flat = 1, float PerLevel = 0)
{
    public float At(int level) => Flat + PerLevel * (byte)level;
}
