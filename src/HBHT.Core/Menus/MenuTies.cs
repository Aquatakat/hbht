using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>What the menus that are shown have to do with the program round them besides the player's buttons (<see cref="Controls.ButtonPrompts"/>, which every one is handed): where what a menu's Lua asks for goes, and what's said of it.</summary>
public sealed class MenuTies
{
    /// <summary>Takes a command that a menu's own Lua asks the game for, as a press on an element would (<see cref="MenuPointer"/>), or null where there's no game to ask.</summary>
    public Action<MenuKind, string, int>? Ask { get; set; }

    /// <summary>What the player has set the mods' own settings to, or null for what they are to begin with.</summary>
    public PlayerSwitches? Switches { get; set; }

    /// <summary>Is told of what goes wrong in a menu's Lua, once each.</summary>
    public Action<string>? Warn { get; set; }

    /// <summary>Is told what a menu's Lua prints.</summary>
    public Action<string>? Print { get; set; }
}
