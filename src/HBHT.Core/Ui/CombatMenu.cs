using HBHT.Core.Magic;
using HBHT.Core.Combat;
using HBHT.Core.Items;
using HBHT.Core.Characters;
using HBHT.Plugins;
using HBHT.Plugins.Records;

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
/// A row of a held menu (<c>CombatMenu.MakeEntry</c>, <c>0x80088714</c>): its icon at its left, its text after, in its colour, and what
/// choosing it does.
/// </summary>
/// <param name="Spell">The spell it selects, for <see cref="CombatMenuChoice.Spell"/> and <see cref="CombatMenuChoice.ItemSpell"/>.</param>
/// <param name="Potion">The potion it holds, for <see cref="CombatMenuChoice.Potion"/>.</param>
/// <param name="Action">The skill's action it takes up, for <see cref="CombatMenuChoice.Skill"/>.</param>
public sealed record CombatMenuRow(CombatMenuChoice Choice, string Text, RecordId? Icon, Rgba Color, SpellChoice Spell = default, Item? Potion = null,
    SkillActionChoice? Action = null);

/// <summary>
/// Combat's held menus (<c>CombatMenu</c>, <c>0x80087C60</c>–<c>0x80089780</c>, states 22 and 23): C-down's spells and skills, C-up's
/// potions and item spells. They open on the button's press, the stick or the D-pad moves the cursor, wrapping, and letting the
/// button go chooses the row under it; nothing else does anything while one is open. The list is a <c>ChoicePopup</c>: a feathered
/// black panel round a list 120 wide centred on the screen, as tall as its rows up to <see cref="MostHeight"/>, the cursor's row
/// pulsing from grey toward its own colour, with arrows while it scrolls. With nothing to list, a message says so instead.
/// </summary>
public sealed class CombatMenu
{
    /// <summary>The rows' colours: the skills' blue, the spells' red, the potions' green and the item spells' yellow.</summary>
    public static readonly Rgba SkillColor = new(0, 128, 225, 225), SpellColor = new(225, 80, 80, 225), PotionColor = new(0, 200, 0, 225),
        ItemSpellColor = new(200, 200, 0, 225);

    /// <summary>What the cursor's row pulses from (the list's default, <c>WidgetScrollMenu.Create</c>).</summary>
    public static readonly Rgba PulseFrom = new(100, 100, 100, 100);

    /// <summary>A potion's icon (a flask). A skill's action shows its own, or its skill's (the Healer's red cross, the Troubadour's lute).</summary>
    public static readonly RecordId PotionIcon = MenuImages.Image(0x35E5);

    /// <summary>The scroll arrows, up and down, 5 × 8.</summary>
    public static readonly RecordId UpArrow = MenuImages.ScrollUp, DownArrow = MenuImages.ScrollDown;

    /// <summary>The schools' icons (<c>Spell.SchoolIcons</c>, <c>0x800DEFC0</c>): none for the unschooled.</summary>
    public static RecordId? SchoolIcon(CharacterRules rules, RecordId school) => rules.Schools.GetValueOrDefault(school)?.Icon;

    /// <summary>The list's width and centre, its tallest (with the Expansion Pak; 55 without), and the screen's middle it's centred on.</summary>
    public const int Width = 120, CentreX = 160, MostHeight = 95, CentreY = 120;

    /// <summary>
    /// The list's left edge, the rows' icons' (<c>ChoicePopup.CreateList</c>, <c>0x80045AF4</c>): a pixel left of the panel's centre
    /// piece, which spans 100 to 220 inclusive (<see cref="PanelLeft"/>, <see cref="PanelRight"/>).
    /// </summary>
    public const int ListLeft = CentreX - (Width + 1) / 2 - 1;

    /// <summary>The panel's centre piece, inclusive at both ends: 121 wide, the feathered edges outside it (<c>ChoicePopup.CreatePanel</c>).</summary>
    public const int PanelLeft = CentreX - (Width + 1) / 2, PanelRight = CentreX + (Width + 1) / 2;

    /// <summary>
    /// The gap under every row, the last's too (<c>Widget.SetSpacing</c>, <c>0x800B2098</c>, on the list as the menus are built:
    /// <c>WidgetScrollMenu</c>'s <c>+0x22</c>, which <c>WidgetPulseMenu.Step</c> adds after each row). The captures pin it: C-down's
    /// rows 14 apart, C-up's 19.
    /// </summary>
    public const int Gap = 3;

    /// <summary>The icons' widths the rows' text starts after: the spells' menu's (the lute's) and the items' (the flask's).</summary>
    public const int SpellIconWidth = 10, ItemIconWidth = 16;

    /// <summary>The pulse's length, up and back (<c>WidgetPulseMenu.Step</c>), and how fast the list scrolls to the cursor.</summary>
    public const int PulseSteps = 20, ScrollSpeed = 10;

    /// <summary>The message's width.</summary>
    public const int MessageWidth = 150;

    public CombatMenu(bool items, IReadOnlyList<CombatMenuRow> rows, string? empty, int cursor = -1)
    {
        Items = items;
        Rows = rows;
        Empty = rows.Count == 0 ? empty ?? "" : null;
        if (cursor >= 0 && rows.Count > 0)
            Cursor = Math.Min(cursor, rows.Count - 1);
        _jump = true;
    }

    /// <summary>Whether it's C-up's potions and item spells, rather than C-down's spells and skills.</summary>
    public bool Items { get; }

    public IReadOnlyList<CombatMenuRow> Rows { get; }

    /// <summary>The message shown in its place when there's nothing to list (<c>CombatMenu.MakeEmptyMessage</c>), or null.</summary>
    public string? Empty { get; }

    /// <summary>The row the cursor is on.</summary>
    public int Cursor { get; private set; }

    /// <summary>The row the cursor is on, or null for an empty menu.</summary>
    public CombatMenuRow? Current => Rows.Count == 0 ? null : Rows[Cursor];

    /// <summary>The cursor's pulse, 0 to <see cref="PulseSteps"/> − 1, up then back.</summary>
    public int Pulse { get; private set; }

    private int _pulseWay = 1;

    /// <summary>How far the list has scrolled, and where it's scrolling to, in pixels.</summary>
    public int Scroll { get; private set; }

    private int _scrollGoal;

    // The remembered row is put on the cursor with the scroll at its goal at once.
    private bool _jump;

    /// <summary>
    /// The arrows' alphas (<c>ScrollArrows.Step</c>, <c>0x800B1908</c>): the up arrow's fading in while the first row is above the
    /// list's top, the down arrow's while the last row's foot (its gap left out) is below its bottom, <see cref="ArrowFade"/> a tick,
    /// both from 0 as the menu opens.
    /// </summary>
    public int UpArrowAlpha { get; private set; }

    public int DownArrowAlpha { get; private set; }

    /// <summary>How much the arrows' alphas change a tick (<c>ScrollArrows.Create</c>, <c>0x800B1640</c>).</summary>
    public const int ArrowFade = 20;

    // The last layout's list height and its last row's foot, for the arrows' step.
    private int _shown, _lastFoot;

    /// <summary>The icon width the rows' text starts after.</summary>
    public int IconWidth => Items ? ItemIconWidth : SpellIconWidth;

    /// <summary>Moves the cursor a row up (−1) or down (+1), round from the end to the start (<c>FUN_80027BE0</c>, <c>FUN_80027C10</c>).</summary>
    public void Move(int by)
    {
        if (Rows.Count == 0 || by == 0)
            return;
        Cursor = ((Cursor + Math.Sign(by)) % Rows.Count + Rows.Count) % Rows.Count;
        _held = false;
    }

    /// <summary>Whether the wheel or the pointer has put the list's view (docs/systems/ui.md#input), which then stays where it was put until the stick moves the cursor.</summary>
    private bool _held;

    // The last layout's rows' tops and heights, and its list's top, which a point is found among.
    private IReadOnlyList<int> _tops = [], _heights = [];
    private int _listTop;

    /// <summary>
    /// Puts the cursor on a row, as the pointer over it does, holding the list where it is: following a row half in view would
    /// scroll the next one under a still pointer.
    /// </summary>
    public void Point(int row)
    {
        if (row < 0 || row >= Rows.Count)
            return;
        Cursor = row;
        _held = true;
    }

    /// <summary>
    /// The wheel: scrolls the list a row up or down, as far as its first row's top or its last row's foot, and holds it there until
    /// the stick moves the cursor (docs/systems/pause-menu.md#controls). The cursor stays where it was but kept among the rows in view, as letting the menu's
    /// button go chooses it.
    /// </summary>
    public void ScrollBy(int rows)
    {
        if (_tops.Count == 0 || rows == 0)
            return;
        var first = _tops.Count(t => t < _scrollGoal);
        var to = Math.Clamp(first + rows, 0, _tops.Count - 1);
        _scrollGoal = Math.Clamp(_tops[to], 0, Math.Max(0, _lastFoot - _shown));
        _held = true;
        // Letting the button go chooses the cursor's row, so it stays among the rows in view.
        var firstShown = Enumerable.Range(0, _tops.Count).Where(i => _tops[i] >= _scrollGoal).DefaultIfEmpty(_tops.Count - 1).First();
        var lastShown = Enumerable.Range(0, _tops.Count).Last(i => i == firstShown || _tops[i] + _heights[i] <= _scrollGoal + _shown);
        Cursor = Math.Clamp(Cursor, firstShown, lastShown);
    }

    /// <summary>The row under a point in the frame, as the last layout placed the rows and the list is scrolled, or null.</summary>
    public int? RowAt(float x, float y)
    {
        if (x < ListLeft || x >= PanelRight || y < _listTop || y >= _listTop + _shown)
            return null;
        for (var i = 0; i < _tops.Count; i++)
        {
            var top = _listTop + _tops[i] - Scroll;
            if (y >= top && y < top + _heights[i] + Gap)
                return i;
        }
        return null;
    }

    /// <summary>A tick (<c>CombatMenu.Step</c>, <c>WidgetPulseMenu.Step</c>): the pulse steps, and the scroll follows its goal.</summary>
    public void Tick()
    {
        Pulse += _pulseWay;
        if (Pulse >= PulseSteps - 1 || Pulse <= 0)
            _pulseWay = -_pulseWay;
        // The arrows judge the rows as they were laid out this tick, before the scroll moves.
        UpArrowAlpha = Scroll > 0 ? WidgetFade.In(UpArrowAlpha, ArrowFade) : WidgetFade.Out(UpArrowAlpha, ArrowFade);
        DownArrowAlpha = _lastFoot - Scroll > _shown ? WidgetFade.In(DownArrowAlpha, ArrowFade) : WidgetFade.Out(DownArrowAlpha, ArrowFade);
        if (Scroll < _scrollGoal)
            Scroll = Math.Min(_scrollGoal, Scroll + ScrollSpeed);
        else if (Scroll > _scrollGoal)
            Scroll = Math.Max(_scrollGoal, Scroll - ScrollSpeed);
    }

    /// <summary>The cursor's row's colour this tick: from grey toward its own (<c>Color.Mix</c>, <c>0x80027F1C</c>).</summary>
    public Rgba CursorColor(Rgba own)
    {
        var t = (float)Pulse / PulseSteps;
        return new Rgba(Mix(PulseFrom.R, own.R), Mix(PulseFrom.G, own.G), Mix(PulseFrom.B, own.B), Mix(PulseFrom.A, own.A));

        byte Mix(byte from, byte to) => (byte)(from + (int)((to - from) * t));
    }

    /// <summary>
    /// Where it draws in the original's 320 × 240 frame, its rows as tall as <paramref name="heights"/> says, each its icon's or its
    /// text's, with <see cref="Gap"/> under each (<c>WidgetPulseMenu.Step</c>, <c>0x80027C98</c>; <c>ChoicePopup.Layout</c>,
    /// <c>0x80046488</c>): the list as tall as its rows and gaps up to <see cref="MostHeight"/>, centred on the screen, its scroll kept
    /// so the cursor's row shows.
    /// </summary>
    public CombatMenuLayout Layout(IReadOnlyList<int> heights)
    {
        var tops = new int[Rows.Count];
        var content = 0;
        for (var i = 0; i < Rows.Count; i++)
        {
            tops[i] = content;
            content += (i < heights.Count ? heights[i] : 0) + Gap;
        }
        var height = Math.Min(content, MostHeight);
        var top = CentreY - height / 2;
        if (Rows.Count > 0 && !_held)
        {
            var cursorTop = tops[Cursor];
            var cursorBottom = cursorTop + heights[Cursor];
            if (cursorTop < _scrollGoal)
                _scrollGoal = cursorTop;
            else if (cursorBottom > _scrollGoal + height)
                _scrollGoal = cursorBottom - height;
        }
        if (_jump)
        {
            Scroll = _scrollGoal;
            _jump = false;
        }
        _shown = height;
        _lastFoot = Rows.Count > 0 ? tops[^1] + heights[^1] : 0;
        (_tops, _heights, _listTop) = (tops, [.. heights], top);
        return new CombatMenuLayout(new ScreenRect(ListLeft, top, ListLeft + Width, top + height), tops, Scroll,
            UpArrow: UpArrowAlpha, DownArrow: DownArrowAlpha, TextX: ListLeft + IconWidth + 5,
            Panel: new ScreenRect(PanelLeft, top, PanelRight + 1, top + height),
            Clip: new ScreenRect(ListLeft, top, PanelRight + 2, top + height + 1));
    }

    /// <summary>
    /// A row's height (<c>CombatMenu.MakeEntry</c>): its icon's, or its text's below the text's start, half the menu's icon width less
    /// half the text's height.
    /// </summary>
    public int RowHeight(int iconHeight, int textHeight) => Math.Max(iconHeight, IconWidth / 2 - textHeight / 2 + textHeight);

    /// <summary>Where a row's text starts below its top (<c>CombatMenu.MakeEntry</c>).</summary>
    public int TextTop(int textHeight) => IconWidth / 2 - textHeight / 2;

    /// <summary>
    /// The feathered pieces round a <c>ChoicePopup</c>'s centre piece, each a pixel larger than its image (<paramref name="fitted"/>), as
    /// <c>ChoicePopup.CreatePanel</c> (<c>0x80045F24</c>) sizes them to inclusive rectangles: the top and bottom one taller, the sides one
    /// wider and a pixel further out.
    /// </summary>
    public static FeatheredPanel PanelAround(FeatheredPanel fitted) =>
        fitted with { Top = fitted.Top + 1, Bottom = fitted.Bottom + 1, Left = fitted.Left + 1, Right = fitted.Right + 1 };

    /// <summary>
    /// How wide Sense Aura's popup wraps (<c>Entity.SenseAura</c>'s message box, the Party tab's): as wide as its longest line, up to
    /// seven pixels a character of the longest.
    /// </summary>
    public static int AuraWrap(string aura, Func<string, int> width)
    {
        var lines = aura.Split('\n');
        return Math.Min(7 * lines.Max(l => l.Length), lines.Max(width));
    }
}

/// <summary>
/// Where a held menu draws: its list (the rows' left edge and the visible height), each row's top in the list, the scroll, the
/// arrows' alphas, the panel's centre piece the feathered edges go round, and what the rows are cut to (<c>ChoicePopup.CreateList</c>'s
/// clip, x 99 to 221 and the list's top to its bottom, inclusive), and where the rows' text starts, past the icons.
/// </summary>
public sealed record CombatMenuLayout(ScreenRect List, IReadOnlyList<int> RowTops, int Scroll, int UpArrow, int DownArrow, ScreenRect Panel,
    ScreenRect Clip, int TextX)
{
    // The arrows' places are set as the menu is built, 8 left of the list and 2 off its top and bottom (BuildSpellsMenu, BuildItemsMenu).

    /// <summary>The up arrow's top-left, for an arrow <paramref name="height"/> tall: 8 left of the list, its foot 2 above it.</summary>
    public (int X, int Y) UpArrowAt(int height) => (List.Left - 8, List.Top - 2 - height);

    /// <summary>The down arrow's top-left: 8 left of the list, 2 below it.</summary>
    public (int X, int Y) DownArrowAt => (List.Left - 8, List.Bottom + 2);
}
