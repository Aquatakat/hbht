using System.Text.Json.Serialization;

namespace HBHT.Plugins.Records;

// What a menu of a mod's own says of itself (docs/systems/menus.md#a-menu-of-a-mods-own): its values and its commands, where the game's kinds have a model.

/// <summary>What sort of thing a value that a menu declares is.</summary>
public enum MenuOwnKind
{
    /// <summary>Words, which a text shows.</summary>
    Text,
    /// <summary>A whole number.</summary>
    Number,
    /// <summary>Something that's so or not.</summary>
    Flag,
    /// <summary>A picture, by its ID, or none.</summary>
    Image,
    /// <summary>A number that needn't be whole, such as a share or an angle.</summary>
    Measure,
    /// <summary>Rows, each with the values that <see cref="MenuOwnValue.Row"/> names.</summary>
    List,
}

/// <summary>A button that has a menu do one of its commands (<see cref="MenuOwnCommand.Button"/>), by what the game's own menus use it for.</summary>
public enum MenuOwnButton
{
    /// <summary>A, or whatever Accept is bound to.</summary>
    Accept,
    /// <summary>C-down's, which the game's menus show details with.</summary>
    Details,
    /// <summary>C-up's.</summary>
    Appraise,
    /// <summary>The stick or a key to the left.</summary>
    Left,
    /// <summary>The stick or a key to the right.</summary>
    Right,
    /// <summary>What goes to the tab before.</summary>
    TabPrevious,
    /// <summary>What goes to the next tab.</summary>
    TabNext,
}

/// <summary>A value that a menu declares for itself: in one of the kind <see cref="MenuKind.Custom"/>, what an op gives it, and for a menu's Lua, what that sets.</summary>
/// <param name="Kind">What sort of thing it is.</param>
/// <param name="Label">What it is, for whoever changes the menu.</param>
/// <param name="Start">What it is as the menu comes up. Left out, it's nothing: no words, 0, or false.</param>
/// <param name="Moves">Whether it may change at every tick, which only what a menu's Lua sets can. What goes by it is then only what a moving value can be in, and the menu isn't laid out again for it.</param>
/// <param name="Row">For a list, what each row has, by name.</param>
/// <param name="Cursor">For a list, whether one of its rows is the one chosen, which the stick moves and the pointer goes to.</param>
/// <param name="Key">For a list, the value that no two rows share and a row keeps wherever it goes, so that it can glide there.</param>
/// <param name="Rows">For a list, its rows as the menu comes up.</param>
public sealed record MenuOwnValue(
    MenuOwnKind Kind,
    string? Label = null,
    MenuGiven? Start = null,
    bool Moves = false,
    IReadOnlyDictionary<string, MenuOwnKind>? Row = null,
    bool Cursor = false,
    string? Key = null,
    IReadOnlyList<IReadOnlyDictionary<string, MenuGiven>>? Rows = null)
{
    /// <summary>The most rows that a list has, and the longest that any words are.</summary>
    public const int MostRows = 1000, MostLetters = 4000;

    /// <summary>The most values, commands, and values of a row that a menu declares.</summary>
    public const int Most = 100;

    /// <summary>What a kind is to a menu's model.</summary>
    public static MenuValueKind KindOf(MenuOwnKind kind) => kind switch
    {
        MenuOwnKind.Number => MenuValueKind.Number,
        MenuOwnKind.Flag => MenuValueKind.Flag,
        MenuOwnKind.Image => MenuValueKind.Image,
        MenuOwnKind.Measure => MenuValueKind.Measure,
        _ => MenuValueKind.Text,
    };
}

/// <summary>Something that a menu of a mod's own does as it's asked to: ops that the game runs, as a trigger's <c>do</c> has them.</summary>
/// <param name="Do">What it does, in order.</param>
/// <param name="If">Every one must hold for it to be done, as a trigger's.</param>
/// <param name="Label">What it does, for whoever changes the menu.</param>
/// <param name="Takes">What goes with it: a row of <see cref="List"/>, or how far across an element it was pressed. The Lua among its ops is given it.</param>
/// <param name="List">For one that takes a row, the list it's a row of.</param>
/// <param name="Button">The button that does it, with the row that the cursor is on. Without one, only a press on an element does.</param>
public sealed record MenuOwnCommand(
    [property: OpPlace(OpUse.Trigger)] IReadOnlyList<ScriptOp> Do,
    [property: OpPlace(OpUse.Condition)] IReadOnlyList<ScriptOp>? If = null,
    string? Label = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] MenuCommandTakes Takes = MenuCommandTakes.Nothing,
    string? List = null,
    MenuOwnButton? Button = null);

/// <summary>What a menu of a mod's own sounds like. Whatever it leaves out is the game's own menus' sound, and one that's there and names none is silent.</summary>
/// <param name="Opens">As it comes up. The game's is that of a popup's.</param>
/// <param name="Closes">As it goes, and as B does the command <c>back</c>.</param>
/// <param name="Cursor">As the stick moves the cursor, or goes to another list.</param>
/// <param name="Choice">As a command is done.</param>
/// <param name="Refused">As one isn't, by its <c>if</c> or for something in it that can't be. The game's is that of a wrong cheat code.</param>
public sealed record MenuOwnSounds(MenuOwnSound? Opens = null, MenuOwnSound? Closes = null, MenuOwnSound? Cursor = null, MenuOwnSound? Choice = null, MenuOwnSound? Refused = null);

/// <summary>One of a menu's sounds.</summary>
/// <param name="Sound">What's played, or null for nothing.</param>
public sealed record MenuOwnSound([property: RefersTo(RecordTypes.Sequence)] RecordId? Sound = null);
