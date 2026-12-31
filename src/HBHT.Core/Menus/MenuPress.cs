using HBHT.Core.Ui;
using HBHT.Plugins;

namespace HBHT.Core.Menus;

/// <summary>What a press on a menu asks the game for (docs/systems/menu-models.md#what-a-menu-asks-for).</summary>
/// <param name="Element">The element that was pressed.</param>
/// <param name="Command">What it asks for, which the menu's model declares.</param>
/// <param name="Number">The row, the share in thousandths (<see cref="MenuCommandInfo.Whole"/>), or 0 for what takes nothing.</param>
/// <param name="List">The list whose row it's in, or null.</param>
/// <param name="Row">That row, which the cursor goes to first.</param>
public readonly record struct MenuPress(string Element, string Command, int Number, string? List, int Row);

/// <summary>The row that the wheel brings a list's cursor to (<see cref="MenuRun.Turn(float, float, int, out MenuCarried?)"/>). The menu only says so: whoever shows it has the core put it there.</summary>
public readonly record struct MenuCarried(string List, int Row);

/// <summary>Where an element that asks for something can be pressed.</summary>
/// <param name="Box">All of it.</param>
/// <param name="Inside">It within its padding, which a share is across.</param>
internal readonly record struct MenuPressPlace(string Element, MenuCommandInfo Command, string? List, int Row, ScreenRect Box, ScreenRect Inside, MenuMover? Mover, bool MovesItself, ScreenRect? Clip, MenuClip? Cut)
{
    /// <summary>What a press on a point asks for, where it's drawn now, or null for a point that isn't on it.</summary>
    public MenuPress? At(float x, float y)
    {
        if (Mover is { Opacity: <= 0 } || !IsIn(MenuDrawn.Moved(Box, Mover, MovesItself, onQuarters: false)) || (Cut?.Now ?? (Clip is { } clip ? MenuRect.Of(clip) : null)) is { } cut && !IsIn(cut))
            return null;
        var across = MenuDrawn.Moved(Inside, Mover, MovesItself, onQuarters: false);
        var number = Command.Takes switch
        {
            MenuCommandTakes.Row => Row,
            MenuCommandTakes.Share => across.Width > 0 ? (int)MathF.Round(Math.Clamp((x - across.Left) / across.Width, 0, 1) * MenuCommandInfo.Whole) : 0,
            _ => 0,
        };
        return new MenuPress(Element, Command.Name, number, List, Row);

        bool IsIn(in MenuRect r) => x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom;
    }
}
