using System.Text.Json.Serialization;

namespace HBHT.Plugins.Records;

// A menu's Lua (docs/systems/menus.md#a-menus-lua): what it draws with that no record says, and that the game never hears of.

/// <summary>A function that a menu's Lua can have, by when it's called. Its name in the file is the same in small letters.</summary>
public enum MenuLuaCall
{
    /// <summary><c>opened()</c>: the menu has come up.</summary>
    Opened,
    /// <summary><c>tick()</c>: a sixtieth of a second has gone by while it's up.</summary>
    Tick,
    /// <summary><c>pressed(what)</c>: something was pressed that asks for one of <see cref="MenuLua.Presses"/>.</summary>
    Pressed,
    /// <summary><c>pointed(what)</c>: the pointer has come to be on something else.</summary>
    Pointed,
}

/// <summary>The Lua that a menu has for itself.</summary>
/// <param name="File">The file, as a <c>lua</c> op names one: <c>my_mod:hud.lua</c>.</param>
/// <param name="Has">Which functions there are in it to call.</param>
/// <param name="Presses">What elements can ask it for by their <c>press</c>, as they ask the game for a command.</param>
public sealed record MenuLua(string File, IReadOnlyList<MenuLuaCall> Has, IReadOnlyDictionary<string, MenuOwnPress>? Presses = null)
{
    /// <summary>What a call's function is called in the file.</summary>
    public static string NameOf(MenuLuaCall call) => call.ToString().ToLowerInvariant();
}

/// <summary>Something that a press asks a menu's own Lua for.</summary>
/// <param name="Label">What it does, for whoever changes the menu.</param>
/// <param name="Takes">What goes with it: a row of <see cref="List"/>, or how far across an element it was pressed.</param>
/// <param name="List">For one that takes a row, the list it's a row of.</param>
/// <param name="Button">In a menu of a mod's own, the button that does it, with the row that the cursor is on.</param>
public sealed record MenuOwnPress(string? Label = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] MenuCommandTakes Takes = MenuCommandTakes.Nothing, string? List = null, MenuOwnButton? Button = null);
