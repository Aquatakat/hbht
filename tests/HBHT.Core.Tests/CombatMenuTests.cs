using HBHT.Core.Ui;

namespace HBHT.Core.Tests;

/// <summary>Combat's held menus: what they have, and the cursor. Where their rows are is their menu's (Rom.Tests' <c>BattleScreenMenuTests</c>).</summary>
public sealed class CombatMenuTests
{
    [Fact]
    public void TheCursorGoesRoundAndIsPutOnlyWhereThereIsARow()
    {
        var menu = new CombatMenu(false, [.. Enumerable.Range(0, 8).Select(i => new CombatMenuRow(CombatMenuChoice.Spell, $"row {i}", null))], "nothing", cursor: 9);
        Assert.Equal((7, "row 7", null), (menu.Cursor, menu.Current!.Text, menu.Empty));
        menu.Move(1);
        Assert.Equal(0, menu.Cursor);
        menu.Move(-1);
        Assert.Equal(7, menu.Cursor);
        menu.Point(3);
        menu.Point(8);
        menu.Point(-1);
        Assert.Equal(3, menu.Cursor);
        var none = new CombatMenu(true, [], "nothing");
        none.Move(1);
        Assert.Equal((0, null, "nothing"), (none.Cursor, none.Current, none.Empty));
    }
}
