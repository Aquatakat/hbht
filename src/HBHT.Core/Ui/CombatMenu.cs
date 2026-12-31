using HBHT.Core.Combat;
using HBHT.Core.Items;
using HBHT.Core.Characters;
using HBHT.Plugins;
using HBHT.Plugins.Assets;

namespace HBHT.Core.Ui;

/// <summary>What a row of combat's held menus does as it's chosen.</summary>
public enum CombatMenuChoice
{
    /// <summary>
    /// A skill's action (docs/systems/characters.md#skill-actions): one used at an ally aims at one in reach (state 9), the Healer's Lay On Hands and Heal With Herbs;
    /// one used on its user prompts for A (state 25), the Troubadour's Perform.
    /// </summary>
    Skill,

    /// <summary>A spell the combatant knows (state 10 or 11).</summary>
    Spell,

    /// <summary>A potion to drink (state 9, the drinker alone).</summary>
    Potion,

    /// <summary>A worn item's spell (state 10 or 11).</summary>
    ItemSpell,
}

/// <summary>
/// A row of a held menu (<c>CombatMenu.MakeEntry</c>, <c>0x80088714</c>): its icon, its text, and what choosing it does, which its colour
/// goes by too.
/// </summary>
/// <param name="Spell">The spell it selects, for <see cref="CombatMenuChoice.Spell"/> and <see cref="CombatMenuChoice.ItemSpell"/>.</param>
/// <param name="Potion">The potion it holds, for <see cref="CombatMenuChoice.Potion"/>.</param>
/// <param name="Action">The skill's action it takes up, for <see cref="CombatMenuChoice.Skill"/>.</param>
public sealed record CombatMenuRow(CombatMenuChoice Choice, string Text, RecordId? Icon, SpellChoice Spell = default, Item? Potion = null,
    SkillActionChoice? Action = null);

/// <summary>
/// Combat's held menus (<c>CombatMenu</c>, <c>0x80087C60</c>–<c>0x80089780</c>, states 22 and 23): C-down's spells and skills, C-up's
/// potions and item spells. They open on the button's press, the stick or the D-pad moves the cursor, wrapping, and letting the
/// button go chooses the row under it; nothing else does anything while one is open. With nothing to list, a message says so instead.
/// It has the rows and which the cursor is on; where the rows are, and which are in view, is <see cref="CombatMenuList"/>'s.
/// </summary>
/// <param name="items">Whether it's C-up's.</param>
/// <param name="empty">The message with nothing to list.</param>
/// <param name="cursor">The row it opens on.</param>
public sealed class CombatMenu(bool items, IReadOnlyList<CombatMenuRow> rows, string? empty, int cursor = -1)
{
    /// <summary>A potion's icon (a flask). A skill's action shows its own, or its skill's (the Healer's red cross, the Troubadour's lute).</summary>
    public static readonly RecordId PotionIcon = MenuImages.Potion;

    /// <summary>The schools' icons (<c>Spell.SchoolIcons</c>, <c>0x800DEFC0</c>): none for the unschooled.</summary>
    public static RecordId? SchoolIcon(CharacterRules rules, RecordId school) => rules.Schools.GetValueOrDefault(school)?.Icon;

    /// <summary>Whether it's C-up's potions and item spells, rather than C-down's spells and skills.</summary>
    public bool Items { get; } = items;

    public IReadOnlyList<CombatMenuRow> Rows { get; } = rows;

    /// <summary>The message shown in its place when there's nothing to list (<c>CombatMenu.MakeEmptyMessage</c>), or null.</summary>
    public string? Empty { get; } = rows.Count == 0 ? empty ?? "" : null;

    /// <summary>The row the cursor is on.</summary>
    public int Cursor { get; private set; } = rows.Count == 0 ? 0 : Math.Clamp(cursor, 0, rows.Count - 1);

    /// <summary>The row the cursor is on, or null for an empty menu.</summary>
    public CombatMenuRow? Current => Rows.Count == 0 ? null : Rows[Cursor];

    /// <summary>The ticks it has been open for.</summary>
    public int Ticks { get; private set; }

    /// <summary>
    /// How many times the stick has moved the cursor, and not the pointer. A list follows a cursor the stick moves, and holds still under
    /// one the pointer does.
    /// </summary>
    public int Moves { get; private set; }

    /// <summary>Moves the cursor a row up (−1) or down (+1), round from the end to the start (<c>FUN_80027BE0</c>, <c>FUN_80027C10</c>).</summary>
    public void Move(int by)
    {
        if (Rows.Count == 0 || by == 0)
            return;
        Cursor = (Cursor + Math.Sign(by) + Rows.Count) % Rows.Count;
        Moves++;
    }

    /// <summary>Puts the cursor on a row, as the pointer over it does, or the wheel that has scrolled the one it was on out of view.</summary>
    public void Point(int row)
    {
        if (row >= 0 && row < Rows.Count)
            Cursor = row;
    }

    /// <summary>A tick it's open for (<c>CombatMenu.Step</c>).</summary>
    public void Tick() => Ticks++;
}
