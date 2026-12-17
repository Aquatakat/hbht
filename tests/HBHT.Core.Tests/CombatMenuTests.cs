using HBHT.Core.Ui;

namespace HBHT.Core.Tests;

/// <summary>
/// Combat's held menus laid out as 1.0's <c>ChoicePopup</c> lays them (<c>CreateList</c>, <c>WidgetPulseMenu.Step</c>, <c>Layout</c>,
/// <c>ScrollArrows.Step</c>), checked against the user's captures of Alaron's turn in the rats' battle: <c>roms/combat-cdown.png</c>
/// (Perform, three spells with their schools' icons and four <c>vs.</c> spells without, the last below the list) and
/// <c>roms/combat-cup.png</c> (four potions and Whitefire).
/// </summary>
public sealed class CombatMenuTests
{
    private static CombatMenu Menu(bool items, int rows) =>
        new(items, [.. Enumerable.Range(0, rows).Select(i => new CombatMenuRow(CombatMenuChoice.Spell, $"row {i}", null, CombatMenu.SpellColor))], null);

    /// <summary>Lays the menu out and steps it a tick, as the battle and its view do, so many times.</summary>
    private static CombatMenuLayout Run(CombatMenu menu, IReadOnlyList<int> heights, int ticks)
    {
        for (var i = 0; i < ticks; i++)
        {
            menu.Layout(heights);
            menu.Tick();
        }
        return menu.Layout(heights);
    }

    [Fact]
    public void CDownsRowsAreFourteenApartAndTheEighthScrolls()
    {
        // Main-font text (11 high) after the lute's 10: the text at the row's top, each row 11 high and 3 under it.
        var menu = Menu(items: false, rows: 8);
        var height = menu.RowHeight(iconHeight: 10, textHeight: 11);
        Assert.Equal((11, 0), (height, menu.TextTop(11)));
        var heights = Enumerable.Repeat(height, 8).ToList();
        var layout = menu.Layout(heights);

        // 8 × 14 = 112 is over 95, so the list is 95 high from y 73 (the capture's rows' text tops are 73, 87, …, 157) and the eighth
        // row, at 171, is below its clip.
        Assert.Equal(new ScreenRect(99, 73, 219, 168), layout.List);
        Assert.Equal([0, 14, 28, 42, 56, 70, 84, 98], layout.RowTops);
        Assert.Equal(new ScreenRect(100, 73, 221, 168), layout.Panel);
        Assert.Equal(new ScreenRect(99, 73, 222, 169), layout.Clip);

        // The down arrow fades in from 0 as the menu opens, 20 a tick, to 255 on the thirteenth.
        Assert.Equal((0, 0), (layout.UpArrow, layout.DownArrow));
        Assert.Equal((0, 240), (Run(menu, heights, 12).UpArrow, menu.DownArrowAlpha));
        Assert.Equal((0, 255), (Run(menu, heights, 1).UpArrow, menu.DownArrowAlpha));
    }

    /// <summary>
    /// The wheel scrolls the list a row at a time and holds it there (docs/systems/ui.md#input), the cursor kept among the rows in view, as letting the
    /// button go chooses it; a point is the row under it as the list is scrolled, and the stick moving the cursor lets the list follow it again.
    /// </summary>
    [Fact]
    public void TheWheelScrollsTheListAndAPointIsTheRowUnderIt()
    {
        var menu = Menu(items: false, rows: 10);
        var heights = Enumerable.Repeat(11, 10).ToList();
        Run(menu, heights, 1);

        menu.ScrollBy(2);
        var layout = Run(menu, heights, 5);
        Assert.Equal(28, layout.Scroll);
        Assert.Equal(2, menu.Cursor);
        // The list's top shows the third row, 14 a row.
        Assert.Equal(2, menu.RowAt(CombatMenu.ListLeft, layout.List.Top));
        Assert.Equal(3, menu.RowAt(CombatMenu.ListLeft + 50, layout.List.Top + 14));
        Assert.Null(menu.RowAt(CombatMenu.ListLeft - 1, layout.List.Top));
        menu.Point(4);
        Assert.Equal(28, Run(menu, heights, 5).Scroll);

        // As far as the last row's foot, 10 × 14 − 3 less the 95 shown.
        menu.ScrollBy(10);
        Assert.Equal(42, Run(menu, heights, 5).Scroll);
        menu.Move(-1);
        menu.Move(-1);
        menu.Move(-1);
        menu.Move(-1);
        Assert.Equal(0, Run(menu, heights, 10).Scroll);
    }

    [Fact]
    public void CUpsRowsAreNineteenApartAndFiveFillTheList()
    {
        // The flask's 16 square: text 3 down (half the icon less half the text), rows 16 high and 3 under each.
        var menu = Menu(items: true, rows: 5);
        var height = menu.RowHeight(iconHeight: 16, textHeight: 11);
        Assert.Equal((16, 3), (height, menu.TextTop(11)));
        var heights = Enumerable.Repeat(height, 5).ToList();

        // 5 × 19 = 95, the list's most, with the last row's gap: no arrow, and the rows' text at 76, 95, 114, 133 and 152.
        var layout = Run(menu, heights, 20);
        Assert.Equal(new ScreenRect(99, 73, 219, 168), layout.List);
        Assert.Equal([0, 19, 38, 57, 76], layout.RowTops);
        Assert.Equal((0, 0), (layout.UpArrow, layout.DownArrow));
    }

    [Fact]
    public void TheTextFollowsTheIconsAndTheArrowsSitOffTheListsCorners()
    {
        // The text 5 past the icons' width, 10 for spells and 16 for potions, from the list's left at 99.
        Assert.Equal(114, Menu(items: false, rows: 3).Layout([11, 11, 11]).TextX);
        var layout = Menu(items: true, rows: 8).Layout(Enumerable.Repeat(16, 8).ToList());
        Assert.Equal(120, layout.TextX);

        // The arrows 8 left of the list, the up arrow's foot 2 above its top and the down arrow 2 below its foot.
        Assert.Equal((91, 73 - 2 - 7), layout.UpArrowAt(7));
        Assert.Equal((91, 168 + 2), layout.DownArrowAt);

        // The feathered pieces a pixel larger each way than their images, as inclusive rectangles.
        var fitted = new FeatheredPanel(layout.Panel, 6, 6, 8, 8);
        Assert.Equal(fitted with { Top = 7, Bottom = 7, Left = 9, Right = 9 }, CombatMenu.PanelAround(fitted));
    }

    [Fact]
    public void SenseAurasPopupWrapsAtItsLongestLineOrSevenPixelsACharacter()
    {
        // Each character 9 wide: 7 a character of the longest line's 5 wins; at 6 wide, the line's own 30.
        Assert.Equal(35, CombatMenu.AuraWrap("ab\nabcde", s => 9 * s.Length));
        Assert.Equal(30, CombatMenu.AuraWrap("ab\nabcde", s => 6 * s.Length));
    }

    [Fact]
    public void AShortListCountsItsLastGap()
    {
        // Three of C-down's rows: 42 high with the gap under the third, centred on 120.
        var layout = Menu(items: false, rows: 3).Layout([11, 11, 11]);
        Assert.Equal(new ScreenRect(99, 99, 219, 141), layout.List);
    }

    [Fact]
    public void TheLastRowScrollsToTheListsFootWithItsGapBelow()
    {
        var menu = Menu(items: false, rows: 8);
        var heights = Enumerable.Repeat(11, 8).ToList();
        Run(menu, heights, 13);
        menu.Move(-1);
        // The eighth row's foot, 98 + 11, at the list's 95: the goal 14, reached 10 a tick. Its gap stays below the clip, and the down
        // arrow, which looks at the row's foot, fades out.
        Assert.Equal((240, 35), (Run(menu, heights, 13).UpArrow, menu.DownArrowAlpha));
        var layout = Run(menu, heights, 2);
        Assert.Equal(14, layout.Scroll);
        Assert.Equal((255, 0), (layout.UpArrow, layout.DownArrow));
    }
}
