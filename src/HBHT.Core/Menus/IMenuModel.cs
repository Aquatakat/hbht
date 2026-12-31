using HBHT.Core.Ui;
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

    /// <summary>What there is of it, which its kind says.</summary>
    MenuModel Declared => MenuModels.Of(Kind);

    /// <summary>How many ticks the game has stepped it for, which everything that moves in its menu goes by.</summary>
    int Ticks { get; }

    /// <summary>Whether its ticks stand still while it's up, as the game does under a menu of a mod's own. What it shows is still read, and nothing in it moves.</summary>
    bool IsStill => false;

    /// <summary>Whether it's up. One that's gone keeps what it had, for its menu to fade out on.</summary>
    bool Shown { get; }

    /// <summary>The value of <see cref="Ticks"/> when it last came up or went.</summary>
    int ShownFrom { get; }

    /// <summary>The value of <see cref="Ticks"/> when what it shows last started over, as at a new page, which the cursor's pulse starts over with.</summary>
    int StartedFrom { get; }

    /// <summary>Goes up whenever anything below changes, so that a menu is laid out again only then. 0 for one with nothing to show yet.</summary>
    int Version { get; }

    /// <summary>A value: a string for text, a bool for a flag, an int for a number, a float for a measure, and a <see cref="RecordId"/> or null for a picture.</summary>
    object? Value(string name);

    /// <summary>
    /// A moving value as it is now (<see cref="MenuValueInfo.IsMoving"/>), which <see cref="Version"/> doesn't go up for: it's asked for as the menu is drawn, and so isn't boxed.
    /// </summary>
    float Moving(string name) => throw new ArgumentException($"Nothing called {name} moves.", nameof(name));

    /// <summary>A moving value of a row's as it is now. The row is there still: that there's another in its place, or none, is a new <see cref="Version"/>.</summary>
    float Moving(string list, int row, string name) => throw new ArgumentException($"Nothing called {name} moves in {list}.", nameof(name));

    /// <summary>
    /// Where the menu's tracks are, for one whose opening and closing are the core's, as the pause menu's are. Null for one that only its menu has any use for, which steps its own (<see cref="MenuRun"/>).
    /// </summary>
    MenuTracks? Tracks => null;

    /// <summary>The transitions that bring its menu up, or take it away, the first of them that the menu has: <c>opening_party</c>, and then <c>opening</c>.</summary>
    string[] Transitions(bool isClosing) => isClosing ? MenuTracks.Closing : MenuTracks.Opening;

    /// <summary>The minimap, for a kind of menu that has one.</summary>
    IMinimap? Map => null;

    /// <summary>The file of a picture that's the engine's own (<see cref="RecordId.OfEngine"/>), such as a save's, or null for any other.</summary>
    string? FileOf(RecordId image) => null;

    /// <summary>How large the engine's own pictures are drawn where a menu doesn't say, in the original's pixels: as the save screens have a save's.</summary>
    static (int Width, int Height) PictureSize => (104, 78);

    /// <summary>Whether one of the game's flags is set, or null for a kind of menu that doesn't know them (<see cref="MenuModels.KnowsFlags"/>).</summary>
    bool? Flag(RecordId flag) => null;

    /// <summary>How many rows a list has.</summary>
    int Rows(string list);

    /// <summary>The row of a list the cursor is on.</summary>
    int Cursor(string list);

    /// <summary>Whether a list's cursor is one that the player moves now. In a list that isn't used, no row is the one chosen, though the cursor's is kept in sight.</summary>
    bool IsUsed(string list) => true;

    /// <summary>
    /// How many times the player has gone down a list, less how many they've gone up, whether or not its cursor had anywhere to go. It's for a list whose view goes by that and not by the cursor
    /// (<see cref="MenuKeep.Reading"/>).
    /// </summary>
    int Steps(string list) => 0;

    /// <summary>Which way the player is holding to go along such a list: 1 is down, −1 up and 0 neither.</summary>
    int Held(string list) => 0;

    /// <summary>A row's value.</summary>
    object? Value(string list, int row, string name);
}
