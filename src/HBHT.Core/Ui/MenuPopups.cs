using HBHT.Plugins;
using HBHT.Core.Characters;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>
/// A message over the menu, which A, B or C-down closes: why something can't be used, or how a task went
/// (<c>TextBox_Centered</c>, <c>WidgetCrafting::TextPopup</c>).
/// </summary>
/// <param name="About">What it's about, which its box goes by (docs/systems/menus.md#the-popup).</param>
public sealed record MenuMessage(string Text, PopupAbout About = PopupAbout.Anything)
{
    /// <summary>Whether it's a crafting popup's result, whose closing closes the crafting popup too (<c>WidgetCrafting_ClosePopup</c>).</summary>
    public bool FromCrafting => About == PopupAbout.Making;

    /// <summary>The widest that what must be taken wraps at, whose box is of a size of its own (<c>TextPopup_New</c>).</summary>
    public const int MustTakeWidth = 155;

    /// <summary>The widest a message wraps at, which its box is fitted to.</summary>
    public const int MaxWidth = 150;

    /// <summary>The message's off-white (<c>COLOR_OFFWHITE</c>).</summary>
    public static readonly Rgba Color = new(225, 225, 225, 255);
}

/// <summary>
/// A question over choices, centred on the screen on a feathered panel (<c>WidgetChoiceDia</c>): the stick
/// moves the cursor, and A chooses.
/// </summary>
/// <param name="About">What it's about, which how it looks goes by (docs/systems/menus.md#the-popup).</param>
public sealed record MenuChoice(string Text, PopupAbout About, MenuList<string> Choices)
{
    /// <summary>A question, such as whether to leave the loot's items (<c>WidgetBarter::BFunc</c>) or to train.</summary>
    public static MenuChoice Question(string text, IReadOnlyList<string> answers, PopupAbout about = PopupAbout.Question) => new(text, about, new MenuList<string>(answers));
}

/// <summary>What a skill's popup is offering (docs/systems/characters.md#skill-actions).</summary>
public enum CraftingTask
{
    /// <summary>A skill's recipes made in the potions' manner (<c>WidgetPotionCraft</c>), its list a row taller.</summary>
    Potions,
    /// <summary>A skill's recipes made in armor's manner (<c>WidgetArmorCraft</c>).</summary>
    Armor,
    /// <summary>A skill's actions, when it has more than one (<c>WidgetMenuHealer</c>, the Healer's three tasks).</summary>
    Actions,
    /// <summary>Whom to use an action at: the living members, but the user for one never at them (Lay On Hands).</summary>
    Members,
    /// <summary>Which of the target's stats to restore.</summary>
    Stats,
}

/// <summary>A row of a skill's popup: a recipe, an action, a member or a stat.</summary>
/// <param name="Member">A member's party slot, whose portrait, name and hit points the row shows.</param>
/// <param name="Health">The member's hit points, as "Health (n / max)".</param>
public sealed record CraftingRow(string Text, RecipeRecord? Recipe = null, SkillAction? Action = null, int? Member = null, string? Health = null,
    Stat? Stat = null);

/// <summary>
/// A skill's popup on the parchment the details use (<c>WidgetCrafting</c>): a title over a list with a
/// cursor. A does the row's task, C-down shows a recipe's product, and B fades it out.
/// </summary>
/// <param name="user">The party slot of the member using the skill.</param>
/// <param name="target">For <see cref="CraftingTask.Stats"/>, the member being restored.</param>
/// <param name="life">
/// The popup's own fade, kept when the Healer's lists change in it, as the original rebuilds its title and list in the same
/// popup (<c>Healer.ClearList</c>, <c>0x80004304</c>); else a new one, fading in from nothing.
/// </param>
public sealed class CraftingMenu(CraftingTask task, string title, IReadOnlyList<CraftingRow> rows, int user, int? target = null,
    PopupLife? life = null)
{
    public CraftingTask Task { get; } = task;

    public string Title { get; } = title;

    public MenuList<CraftingRow> Rows { get; } = new(rows);

    /// <summary>The party slot of the member using the skill.</summary>
    public int User { get; } = user;

    public int? Target { get; } = target;

    /// <summary>The skill whose actions it lists, for <see cref="CraftingTask.Actions"/>.</summary>
    public SkillId? Skill { get; init; }

    /// <summary>The action it's for: the one whose recipes, members or stats it lists.</summary>
    public SkillActionChoice? Action { get; init; }

    /// <summary>How far it's faded in or out: it opens from nothing, and takes presses only once it's open.</summary>
    public PopupFade Fade => Life.Fade;

    /// <summary>When it opened and closed, for its menu.</summary>
    public PopupLife Life { get; } = life ?? new(0);
}
