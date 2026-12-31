using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>
/// Where one of combat's held menus (<see cref="CombatMenu"/>) has its rows, and how far it has scrolled: a <c>ChoicePopup</c>, a feathered
/// black panel round a list 120 wide centred on the screen, as tall as its rows up to <see cref="MostHeight"/>, the cursor's row
/// pulsing from grey toward its own colour, with arrows while it scrolls. Whatever draws a menu keeps one, and steps it as the menu is
/// (<see cref="Step"/>); it changes nothing of the menu's.
/// </summary>
public sealed class CombatMenuList
{
    /// <summary>A row's colour, by what it does: the skills' blue, the spells' red, the potions' green and the item spells' yellow.</summary>
    public static Rgba ColorOf(CombatMenuChoice choice) => choice switch
    {
        CombatMenuChoice.Skill => new(0, 128, 225, 225),
        CombatMenuChoice.Spell => new(225, 80, 80, 225),
        CombatMenuChoice.Potion => new(0, 200, 0, 225),
        _ => new(200, 200, 0, 225),
    };

    /// <summary>What the cursor's row pulses from (the list's default, <c>WidgetScrollMenu.Create</c>).</summary>
    public static readonly Rgba PulseFrom = new(100, 100, 100, 100);

    /// <summary>The scroll arrows, up and down, 5 × 8.</summary>
    public static readonly RecordId UpArrow = MenuImages.ScrollUp, DownArrow = MenuImages.ScrollDown;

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

    /// <param name="heights">Each row's height (<see cref="RowHeight"/>).</param>
    /// <param name="menu">The menu, whose cursor's row it's scrolled to at once.</param>
    public CombatMenuList(CombatMenu menu, IReadOnlyList<int> heights)
    {
        if (heights.Count != menu.Rows.Count)
            throw new ArgumentException($"{menu.Rows.Count} rows have {heights.Count} heights.", nameof(heights));
        Menu = menu;
        Heights = heights;
        // WidgetPulseMenu.Step (0x80027C98), ChoicePopup.Layout (0x80046488): the rows under one another with the gap under each, in a
        // list as tall as they are up to its most, centred on the screen.
        var tops = new int[heights.Count];
        var content = 0;
        for (var i = 0; i < tops.Length; i++)
        {
            tops[i] = content;
            content += heights[i] + Gap;
        }
        _tops = tops;
        _shown = Math.Min(content, MostHeight);
        _listTop = CentreY - _shown / 2;
        _lastFoot = tops.Length > 0 ? tops[^1] + heights[^1] : 0;
        Follow();
        Scroll = _scrollGoal;
        _moves = menu.Moves;
    }

    /// <summary>A menu's list, each row as tall as its icon's image and the main font's line have it.</summary>
    public static CombatMenuList For(CombatMenu menu, PluginSet plugins)
    {
        var text = TextLayout.Main(plugins).LineHeight();
        return new CombatMenuList(menu, [.. menu.Rows.Select(r => RowHeight(menu.Items, r.Icon is { } icon ? plugins.ImageSize(icon).Height : 0, text))]);
    }

    /// <summary>The menu it's of.</summary>
    public CombatMenu Menu { get; }

    /// <summary>How tall each row is, its icon's or its text's height.</summary>
    public IReadOnlyList<int> Heights { get; }

    /// <summary>The cursor's pulse, 0 to <see cref="PulseSteps"/> − 1, up then back, by how long the menu has been open.</summary>
    public int Pulse
    {
        get
        {
            const int cycle = 2 * (PulseSteps - 1);
            var at = Menu.Ticks % cycle;
            return at < PulseSteps ? at : cycle - at;
        }
    }

    /// <summary>How far the list has scrolled, and where it's scrolling to, in pixels.</summary>
    public int Scroll { get; private set; }

    private int _scrollGoal;

    /// <summary>
    /// The arrows' alphas (<c>ScrollArrows.Step</c>, <c>0x800B1908</c>): the up arrow's fading in while the first row is above the
    /// list's top, the down arrow's while the last row's foot (its gap left out) is below its bottom, <see cref="ArrowFade"/> a tick,
    /// both from 0 as the menu opens.
    /// </summary>
    public int UpArrowAlpha { get; private set; }

    public int DownArrowAlpha { get; private set; }

    /// <summary>How much the arrows' alphas change a tick (<c>ScrollArrows.Create</c>, <c>0x800B1640</c>).</summary>
    public const int ArrowFade = 20;

    // The rows' tops in the list, the list's top on the screen and its height, and its last row's foot.
    private readonly IReadOnlyList<int> _tops;
    private readonly int _listTop, _shown, _lastFoot;

    // The menu's ticks it has stepped for, and the stick's moves of its cursor it has followed.
    private int _ticks, _moves;

    /// <summary>The icon width the rows' text starts after.</summary>
    public int IconWidth => IconWidthOf(Menu.Items);

    private static int IconWidthOf(bool items) => items ? ItemIconWidth : SpellIconWidth;

    /// <summary>
    /// Goes on to where the menu is: after the cursor if the stick has moved it, and a step for each tick the menu has had since
    /// (<c>CombatMenu.Step</c>, <c>WidgetPulseMenu.Step</c>). Asked more often it does nothing.
    /// </summary>
    public void Step()
    {
        if (_moves != Menu.Moves)
        {
            _moves = Menu.Moves;
            Follow();
        }
        for (; _ticks < Menu.Ticks; _ticks++)
        {
            // The arrows judge the rows as they stand this tick, before the scroll moves.
            UpArrowAlpha = Scroll > 0 ? WidgetFade.In(UpArrowAlpha, ArrowFade) : WidgetFade.Out(UpArrowAlpha, ArrowFade);
            DownArrowAlpha = _lastFoot - Scroll > _shown ? WidgetFade.In(DownArrowAlpha, ArrowFade) : WidgetFade.Out(DownArrowAlpha, ArrowFade);
            Scroll += Math.Clamp(_scrollGoal - Scroll, -ScrollSpeed, ScrollSpeed);
        }
    }

    /// <summary>
    /// The wheel: scrolls the list a row up or down, as far as its first row's top or its last row's foot, and holds it there until
    /// the stick moves the cursor (docs/systems/pause-menu.md#controls). Letting the menu's button go chooses the cursor's row, so the cursor is to be
    /// kept among the rows in view: the row to put it on, or null where it's in view already.
    /// </summary>
    public int? ScrollBy(int rows)
    {
        Step();
        if (_tops.Count == 0 || rows == 0)
            return null;
        var first = _tops.Count(t => t < _scrollGoal);
        var to = Math.Clamp(first + rows, 0, _tops.Count - 1);
        _scrollGoal = Math.Clamp(_tops[to], 0, Math.Max(0, _lastFoot - _shown));
        var firstShown = Enumerable.Range(0, _tops.Count).Where(i => _tops[i] >= _scrollGoal).DefaultIfEmpty(_tops.Count - 1).First();
        var lastShown = Enumerable.Range(0, _tops.Count).Last(i => i == firstShown || _tops[i] + Heights[i] <= _scrollGoal + _shown);
        var row = Math.Clamp(Menu.Cursor, firstShown, lastShown);
        return row == Menu.Cursor ? null : row;
    }

    /// <summary>The row under a point in the frame, as the list is scrolled, or null.</summary>
    public int? RowAt(float x, float y)
    {
        if (x < ListLeft || x >= PanelRight || y < _listTop || y >= _listTop + _shown)
            return null;
        for (var i = 0; i < _tops.Count; i++)
        {
            var top = _listTop + _tops[i] - Scroll;
            if (y >= top && y < top + Heights[i] + Gap)
                return i;
        }
        return null;
    }

    /// <summary>The scroll's goal, moved as little as shows the cursor's row.</summary>
    private void Follow()
    {
        if (_tops.Count == 0)
            return;
        if (_tops[Menu.Cursor] < _scrollGoal)
            _scrollGoal = _tops[Menu.Cursor];
        else if (_tops[Menu.Cursor] + Heights[Menu.Cursor] > _scrollGoal + _shown)
            _scrollGoal = _tops[Menu.Cursor] + Heights[Menu.Cursor] - _shown;
    }

    /// <summary>The cursor's row's colour this tick: from grey toward its own (<c>Color.Mix</c>, <c>0x80027F1C</c>).</summary>
    public Rgba CursorColor(Rgba own)
    {
        var t = (float)Pulse / PulseSteps;
        return new Rgba(Mix(PulseFrom.R, own.R), Mix(PulseFrom.G, own.G), Mix(PulseFrom.B, own.B), Mix(PulseFrom.A, own.A));

        byte Mix(byte from, byte to) => (byte)(from + (int)((to - from) * t));
    }

    /// <summary>Where it draws in the original's 320 × 240 frame as it stands. Asking changes nothing.</summary>
    public CombatMenuLayout Layout() =>
        new(new ScreenRect(ListLeft, _listTop, ListLeft + Width, _listTop + _shown), _tops, Scroll,
            UpArrow: UpArrowAlpha, DownArrow: DownArrowAlpha, TextX: ListLeft + IconWidth + 5,
            Panel: new ScreenRect(PanelLeft, _listTop, PanelRight + 1, _listTop + _shown),
            Clip: new ScreenRect(ListLeft, _listTop, PanelRight + 2, _listTop + _shown + 1));

    /// <summary>
    /// A row's height (<c>CombatMenu.MakeEntry</c>): its icon's, or its text's below the text's start, half the menu's icon width less
    /// half the text's height.
    /// </summary>
    public static int RowHeight(bool items, int iconHeight, int textHeight) =>
        Math.Max(iconHeight, IconWidthOf(items) / 2 - textHeight / 2 + textHeight);

    /// <summary>Where a row's text starts below its top (<c>CombatMenu.MakeEntry</c>).</summary>
    public int TextTop(int textHeight) => IconWidth / 2 - textHeight / 2;

    /// <summary>
    /// The feathered pieces round a <c>ChoicePopup</c>'s centre piece, each a pixel larger than its image (<paramref name="fitted"/>), as
    /// <c>ChoicePopup.CreatePanel</c> (<c>0x80045F24</c>) sizes them to inclusive rectangles: the top and bottom one taller, the sides one
    /// wider and a pixel further out.
    /// </summary>
    public static FeatheredPanel PanelAround(FeatheredPanel fitted) =>
        fitted with { Top = fitted.Top + 1, Bottom = fitted.Bottom + 1, Left = fitted.Left + 1, Right = fitted.Right + 1 };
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
