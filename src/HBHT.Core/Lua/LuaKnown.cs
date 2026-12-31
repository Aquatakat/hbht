using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Lua;

/// <summary>
/// What a Lua file has to call, by what it's for: a handler has the game (<see cref="LuaApi"/>), and a menu's own Lua has only its menu (docs/systems/menus.md#a-menus-lua). A test holds the second to what
/// <see cref="MenuLuaHost"/> gives.
/// </summary>
public sealed class LuaKnown
{
    private static LuaFunctionInfo Menu(string name, string? gives, string does, params LuaParameter[] parameters) => new("menu", name, parameters, gives, does);

    private static readonly LuaParameter Name = new("name", LuaArgument.Text), List = new("list", LuaArgument.Text);

    private static readonly IReadOnlyList<LuaFunctionInfo> OfMenu =
    [
        Menu("get", "the value, or nil", "Says what the menu could show for a name: a value of the game's or its own, setting.mymod:hints or flag.mymod:met. A list is a table of its rows, and with a row, from 1, and a name in it, only that.",
            Name, new("row", LuaArgument.Whole, IsOptional: true, Least: 1), new("value", LuaArgument.Text, IsOptional: true)),
        Menu("count", "a number", "Says how many rows a list has.", List),
        Menu("cursor", "a number, or nil", "Says which row of a list the cursor is on, from 1.", List),
        Menu("set", null, "Sets one of the values that the menu has as its own: words, a number, true or false, a picture's ID, or for a list its rows, a list of tables. With nil it's nothing.", Name, new("value", LuaArgument.Any)),
        Menu("ask", null, "Asks the game for one of the menu's commands, as a click would, with a row, from 1, or how far across, from 0 to 1. Only in pressed and pointed.", new("command", LuaArgument.Text), new("row", LuaArgument.Any, IsOptional: true)),
        Menu("ticks", "a number", "Says how many ticks the menu has been up. There are 60 in a second."),
    ];

    private readonly Dictionary<string, LuaFunctionInfo> _byName;
    private readonly bool _isMenus;

    private LuaKnown(IReadOnlyList<LuaFunctionInfo> all, IReadOnlyList<string> tables, bool isMenus)
    {
        (All, Tables, _isMenus) = (all, tables, isMenus);
        AllTables = [.. all.Select(f => f.Table).Where(t => t.Length > 0).Distinct()];
        _byName = all.ToDictionary(f => f.FullName, StringComparer.Ordinal);
    }

    /// <summary>What a handler has.</summary>
    public static LuaKnown Handlers { get; } = new(LuaApi.All, LuaApi.Tables, false);

    /// <summary>What a menu's own Lua has.</summary>
    public static LuaKnown Menus { get; } = new([.. OfMenu, .. LuaApi.All.Where(f => !LuaApi.Tables.Contains(f.Table)).Select(f => f.FullName == "math.random" ? f with { Does = f.Does.Replace("It's the game's own luck, which a save keeps.", "It's luck of the menu's own, and none of the game's.", StringComparison.Ordinal) } : f)], ["menu"], true);

    /// <summary>What a file has, by whether it's a menu's own.</summary>
    public static LuaKnown Of(PluginCatalog catalog, RecordId file) => MenuLuaUses.Of(catalog, file).Count > 0 ? Menus : Handlers;

    public IReadOnlyList<LuaFunctionInfo> All { get; }

    /// <summary>The game's own tables.</summary>
    public IReadOnlyList<string> Tables { get; }

    /// <summary>The tables there are, the game's and the libraries'.</summary>
    public IReadOnlyList<string> AllTables { get; }

    public LuaFunctionInfo? Of(string name) => _byName.GetValueOrDefault(name);

    public IEnumerable<LuaFunctionInfo> In(string table) => All.Where(f => f.Table == table);

    public string About(string table) => _isMenus && table == "menu" ? "The menu whose Lua this is: what it shows, and what it can be asked for." : LuaApi.About(table);

    /// <summary>What a name that's nothing here is done without by, or null for one that's just not there.</summary>
    internal string? Without(string name) => !_isMenus ? LuaApi.Without(name) : name switch
    {
        "os" => "A menu has no clock but menu.ticks(), and no files.",
        "coroutine" => "Each function runs to its end at once: what takes time goes on in tick.",
        "_G" => "There's no table of globals: name them.",
        "io" => "A menu can't read or write files. What's to last goes in a flag, by a command of the menu's.",
        _ when LuaApi.Without(name) is { } why => why.Replace("A handler", "A menu's Lua", StringComparison.Ordinal).Replace("from handlers", "from it", StringComparison.Ordinal),
        _ when LuaApi.Tables.Contains(name) => "A menu's Lua draws, and can't touch the game: a command of the menu's does, and menu.ask asks for it.",
        _ => null,
    };
}
