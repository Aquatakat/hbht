using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>
/// What the core tells a menu: the values and lists its kind's model declares (<see cref="MenuModels"/>), and when it came up. It's filled from the core's own state and never
/// written to by a menu, which asks for things by presses and by pointing at a row (docs/systems/menus.md).
/// </summary>
public interface IMenuModel
{
    MenuKind Kind { get; }

    /// <summary>How many ticks the game has stepped it for, which everything that moves in its menu goes by.</summary>
    int Ticks { get; }

    /// <summary>Whether it's up. One that's gone keeps what it had, for its menu to fade out on.</summary>
    bool Shown { get; }

    /// <summary>The value of <see cref="Ticks"/> when it last came up or went.</summary>
    int ShownFrom { get; }

    /// <summary>The value of <see cref="Ticks"/> when what it shows last started over, as at a new page, which the cursor's pulse starts over with.</summary>
    int StartedFrom { get; }

    /// <summary>Goes up whenever anything below changes, so that a menu is laid out again only then. 0 for one with nothing to show yet.</summary>
    int Version { get; }

    /// <summary>A value: a string for text, a bool for a flag, an int for a number, and a <see cref="RecordId"/> or null for a picture.</summary>
    object? Value(string name);

    /// <summary>How many rows a list has.</summary>
    int Rows(string list);

    /// <summary>The row of a list the cursor is on.</summary>
    int Cursor(string list);

    /// <summary>A row's value.</summary>
    object? Value(string list, int row, string name);
}
