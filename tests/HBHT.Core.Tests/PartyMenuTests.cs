using HBHT.Core.Items;
using HBHT.Core.Ui;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.MenuSteps;

namespace HBHT.Core.Tests;

public class MenuListTests
{
    private static MenuList<int> List(int rows) => new([.. Enumerable.Range(0, rows)]);

    /// <summary>Moving past the last row goes to the first, and back from the first goes to the last.</summary>
    [Fact]
    public void TheCursorWrapsFromTheLastRowToTheFirstAndBack()
    {
        var list = List(5);

        list.Move(-1);
        Assert.Equal(4, list.Cursor);
        list.Move(1);
        Assert.Equal(0, list.Cursor);
        list.Move(7);
        Assert.Equal(2, list.Cursor);
        list.Move(-3);
        Assert.Equal(4, list.Cursor);
    }

    /// <summary>Pointing puts the cursor on a row, held to the rows there are.</summary>
    [Fact]
    public void PointPutsTheCursorOnARowHeldToTheListsEnds()
    {
        var list = List(12);

        list.Point(9);
        Assert.Equal(9, list.Cursor);
        list.Point(40);
        Assert.Equal(11, list.Cursor);
        list.Point(-3);
        Assert.Equal(0, list.Cursor);
    }

    /// <summary>Replacing with fewer rows puts a cursor past the end on the last row.</summary>
    [Fact]
    public void ReplacingWithFewerRowsClampsTheCursorToTheLastRow()
    {
        var list = List(12);
        list.Point(10);

        list.Replace([.. Enumerable.Range(0, 5)], resetPastEnd: false);

        Assert.Equal(4, list.Cursor);
        Assert.Equal(4, list.Current);
    }

    /// <summary>Replacing with fewer rows and resetting past the end puts the cursor back at the top.</summary>
    [Fact]
    public void ReplacingWithFewerRowsCanResetTheCursorToTheTop()
    {
        var list = List(12);
        list.Point(10);

        list.Replace([.. Enumerable.Range(0, 5)], resetPastEnd: true);

        Assert.Equal(0, list.Cursor);
    }

    /// <summary>A cursor still among the new rows stays where it was, whether or not past the end resets.</summary>
    [Fact]
    public void ReplacingKeepsACursorThatIsStillAmongTheRows()
    {
        var list = List(12);
        list.Point(3);

        list.Replace([.. Enumerable.Range(0, 9)], resetPastEnd: true);

        Assert.Equal(3, list.Cursor);
        list.Replace([.. Enumerable.Range(0, 9)], resetPastEnd: false);
        Assert.Equal(3, list.Cursor);
    }

    /// <summary>An empty list has no current row and ignores the cursor's moves.</summary>
    [Fact]
    public void AnEmptyListHasNoCurrentRowAndDoesNotMove()
    {
        var list = List(0);

        list.Move(1);
        list.Point(3);

        Assert.Equal(0, list.Cursor);
        Assert.Equal(0, list.Current);
    }
}

public class InventoryOrderTests
{
    private static Item Named(int n, ItemKind kind, string name) => Item.From(ItemData.NewItem(n, kind) with { Name = name });

    /// <summary>Items come in the order of the kinds list, whatever order they're given in, with potions first and misc last.</summary>
    [Fact]
    public void KindsComeInTheListsOrder()
    {
        var kinds = InventoryOrder.Kinds;
        Assert.Equal(ItemKind.Potion, kinds[0]);
        Assert.Equal(ItemKind.Weapon, kinds[1]);
        Assert.Equal(ItemKind.Wand, kinds[2]);
        Assert.Equal(ItemKind.Scroll, kinds[3]);
        Assert.Equal(ItemKind.Misc, kinds[^1]);

        var items = kinds.Select((k, i) => Named(i, k, "A")).ToList();
        var shuffled = items.OrderBy(i => (int)i.Kind * 7919 % 31).ToList();
        shuffled.Sort(InventoryOrder.Compare);

        Assert.Equal(kinds, shuffled.Select(i => i.Kind));
    }

    /// <summary>Potions come before weapons, weapons before wands, wands before scrolls, and misc last.</summary>
    [Fact]
    public void PotionsPrecedeWeaponsWhichPrecedeWandsWhichPrecedeScrollsAndMiscIsLast()
    {
        Assert.True(InventoryOrder.Compare(Named(1, ItemKind.Potion, "Z"), Named(2, ItemKind.Weapon, "A")) < 0);
        Assert.True(InventoryOrder.Compare(Named(1, ItemKind.Weapon, "Z"), Named(2, ItemKind.Wand, "A")) < 0);
        Assert.True(InventoryOrder.Compare(Named(1, ItemKind.Wand, "Z"), Named(2, ItemKind.Scroll, "A")) < 0);
        Assert.True(InventoryOrder.Compare(Named(1, ItemKind.Key, "Z"), Named(2, ItemKind.Misc, "A")) < 0);
        Assert.True(InventoryOrder.Compare(Named(1, ItemKind.Misc, "A"), Named(2, ItemKind.Potion, "Z")) > 0);
    }

    /// <summary>Within a kind, names compare ordinally, so capitals come before lower case.</summary>
    [Fact]
    public void WithinAKindNamesAreInByteOrder()
    {
        Assert.True(InventoryOrder.Compare(Named(1, ItemKind.Weapon, "Apple"), Named(2, ItemKind.Weapon, "Zebra")) < 0);
        Assert.True(InventoryOrder.Compare(Named(1, ItemKind.Weapon, "Zebra"), Named(2, ItemKind.Weapon, "apple")) < 0);
        Assert.True(InventoryOrder.Compare(Named(1, ItemKind.Weapon, "apple"), Named(2, ItemKind.Weapon, "Zebra")) > 0);
        Assert.Equal(0, InventoryOrder.Compare(Named(1, ItemKind.Weapon, "Same"), Named(2, ItemKind.Weapon, "Same")));
    }
}

public class PartyMenuMotionTests
{
    private static PartyMenu Menu(int members = 3)
    {
        var party = ItemData.NewParty();
        for (var n = 0; n < members; n++)
            Assert.True(party.Add(PotionData.Member($"Member {n}", n)));
        return new PartyMenu(party, new MenuText([]), _ => null, _ => null);
    }

    /// <summary>The menu's curve eases in and out: none of the way at first, half at the middle, all of it at the end.</summary>
    [Fact]
    public void TheTweensCurveStartsAndEndsSlowly()
    {
        Assert.Equal(0, MenuTween.Ease(0, 20), 5);
        Assert.Equal(0.5f, MenuTween.Ease(10, 20), 5);
        Assert.Equal(1, MenuTween.Ease(20, 20), 5);
        Assert.True(MenuTween.Ease(1, 20) < 0.01f);
        // Truncated each step, as the original's shorts and bytes are.
        Assert.Equal(228, MenuTween.Value(160, 300, MenuTween.Ease(10, 20) - 0.01f));
    }

    /// <summary>
    /// A click on a small portrait shows that member in one change (docs/systems/ui.md#input): two round the party at once.
    /// </summary>
    [Fact]
    public void AClickedPortraitShowsItsMemberInOneChange()
    {
        var menu = Menu();

        menu.ChangeMember(2);

        Assert.Equal((2, 1), (menu.Member, menu.NumberChanges));
        Assert.Equal([2, 0, 1], menu.PortraitOrder);
    }

    /// <summary>The lists are gone through on past the last to the first again, and the number of them goes on, so that the lists slide the same way.</summary>
    [Fact]
    public void TheListsGoOnToTheNextAndWrap()
    {
        var menu = Menu();

        menu.ChangeList(1);
        Assert.Equal((PartyList.Spells, 1), (menu.List, menu.ListNumber));
        for (var i = 0; i < 3; i++)
            menu.ChangeList(1);
        menu.ChangeMember(1);
        Assert.Equal((PartyList.Inventory, 1, 4), (menu.List, menu.Member, menu.ListNumber));
        menu.ChangeList(-1);
        Assert.Equal((PartyList.Stats, 3), (menu.List, menu.ListNumber));
        for (var i = 0; i < 4; i++)
            menu.ChangeList(-1);
        Assert.Equal((PartyList.Stats, -1), (menu.List, menu.ListNumber));
    }

    /// <summary>The list can change while the header does, as the original's guard on lists looks only at the lists.</summary>
    [Fact]
    public void TheListCanChangeWhileTheMemberDoes()
    {
        var menu = Menu();

        menu.ChangeMember(1);
        menu.ChangeList(1);

        Assert.Equal(PartyList.Spells, menu.List);
    }
}
