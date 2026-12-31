using HBHT.Core.Menus;
using HBHT.Core.Ui;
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
    /// <summary>The one that hands what it comes to on by <see cref="UiPointer"/>.</summary>
    /// <param name="rows">What a tape calls the rows of each of the menu's lists, by the list's name, or null for one it has no cursor to put on.</param>
    public static MenuPointer For(MenuView view, Func<string, Pointed?> rows) =>
        new((list, row) => rows(list) is { } on && UiPointer.Point(on, row), (command, number) => UiPointer.Ask(view.Model.Kind, command, number), UiPointer.Accept);

    /// <summary>Takes an event, whose place is a point of the window. Whether it was for the menu, whatever came of it.</summary>
    public bool Take(MenuView view, InputEventMouse e)
    {
        var at = view.FromWindow(e.Position);
        if (UiPointer.Wheel(e) is not 0 and var notches)
        {
            // The rows go by under it, and the cursor is on whichever it's on then, as what's said of that and what a click takes are to be the same.
            if (view.Turn(at, notches, out var isList, out var carried) && carried is var (list, row))
                PointAt(view, list, row);
            return isList;
        }
        if (e is InputEventMouseMotion)
        {
            if (UiPointer.Still)
                return false;
            view.Menu.Point((at.X, at.Y));
            return Hover(view, at);
        }
        if (!UiPointer.Clicked(e))
            return false;
        if (view.PressAt(at) is { } press)
        {
            if (press.List is { } list)
                PointAt(view, list, press.Row);
            if (!view.Menu.TakePress(press))
                Ask(press.Command, press.Number);
        }
        // With nothing to aim at, a click anywhere is A. The game's own menus have their rows for that, whatever else of them asks for something.
        else if (Hover(view, at) || view.Menu.Rows.Count == 0 && !(view.Model.Kind == Plugins.Records.MenuKind.Custom && view.Menu.HasPresses))
            Accept();
        return true;
    }

    /// <summary>The wheel where the pointer is on no list: it turns the one that the cursor moves in, and leaves the cursor alone but where the list carries it.</summary>
    public bool TurnUsed(MenuView view, int notches)
    {
        if (!view.TurnUsed(notches, out var carried))
            return false;
        if (carried is var (list, row))
            PointAt(view, list, row);
        return true;
    }

    private bool Hover(MenuView view, Vector2 at) => view.RowAt(at) is { } row && PointAt(view, row.List, row.Row);

    private bool PointAt(MenuView view, string list, int row)
    {
        if (!Point(list, row))
            return false;
        // A row that's pointed at stays under the pointer.
        view.Menu.Hold(list, row);
        return true;
    }
}
