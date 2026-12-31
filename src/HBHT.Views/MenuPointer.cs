using HBHT.Core.Menus;
using Godot;

namespace HBHT.Views;

/// <summary>
/// The mouse on a menu that's a record (docs/systems/ui.md#input): it puts the cursor on the row it's on, a click asks for what the element says or takes the row, and the wheel turns a list that scrolls.
/// What it comes to goes to whoever shows the menu, which hands it to the game.
/// </summary>
/// <param name="Point">Puts a list's cursor on a row. Whether it could.</param>
/// <param name="Ask">Asks for a command, with its number.</param>
/// <param name="Accept">Presses A.</param>
public sealed record MenuPointer(Func<string, int, bool> Point, Action<string, int> Ask, Action Accept)
{
    /// <summary>Takes an event. Whether it was for the menu, whatever came of it.</summary>
    public bool Take(MenuView view, InputEventMouse e)
    {
        var at = view.Screen!.ToCanvas(e.Position);
        if (UiPointer.Wheel(e) is not 0 and var notches)
        {
            // The rows go by under it, so what it's on is only the cursor's once it moves.
            if (view.Turn(at, notches, out var isList, out var carried) && carried is var (list, row))
                PointAt(view, list, row);
            return isList;
        }
        if (e is InputEventMouseMotion)
            return !UiPointer.Still && Hover(view, at);
        if (!UiPointer.Clicked(e))
            return false;
        if (view.PressAt(at) is { } press)
        {
            if (press.List is { } list)
                PointAt(view, list, press.Row);
            Ask(press.Command, press.Number);
        }
        // With no rows there's nothing to aim at, so that a click anywhere is A.
        else if (Hover(view, at) || view.Menu.Rows.Count == 0)
            Accept();
        return true;
    }

    private bool Hover(MenuView view, Vector2 at) => view.RowAt(at) is { } row && PointAt(view, row.List, row.Row);

    private bool PointAt(MenuView view, string list, int row)
    {
        // A row that's pointed at stays under the pointer.
        view.Menu.Hold(list, row);
        return Point(list, row);
    }
}
