using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Lua;

/// <summary>What an argument of one of the game's functions has to be.</summary>
public enum LuaArgument
{
    /// <summary>Anything Lua has: a library's.</summary>
    Any,
    /// <summary>A record's ID, as text.</summary>
    Id,
    Text,
    /// <summary>A whole number.</summary>
    Whole,
    Truth,
    Table,
}

/// <summary>An argument of a function a handler can call.</summary>
/// <param name="Types">The types of record it may be the ID of, for an <see cref="LuaArgument.Id"/>.</param>
/// <param name="Declared">Whether the op has to list the record in its <c>reads</c> or <c>writes</c>.</param>
/// <param name="Writes">Whether it's one the function changes, which has to be in the op's <c>writes</c>.</param>
/// <param name="Least">The least a number may be, and <paramref name="Most"/> the most.</param>
public sealed record LuaParameter(string Name, LuaArgument Is, bool IsOptional = false, IReadOnlyList<string>? Types = null, bool Declared = false, bool Writes = false, long Least = 0, long Most = int.MaxValue);

/// <summary>A function a handler can call, or a number or a text it can use.</summary>
/// <param name="Table">What it's in, <c>flag</c> or <c>string</c>, or empty for a global.</param>
/// <param name="TakesMore">Whether it takes any number of arguments after those named.</param>
/// <param name="Gives">What it gives back, or null for nothing.</param>
/// <param name="Does">What it does, as a sentence.</param>
public sealed record LuaFunctionInfo(string Table, string Name, IReadOnlyList<LuaParameter> Parameters, string? Gives, string Does, bool TakesMore = false, bool IsValue = false)
{
    public string FullName => Table.Length == 0 ? Name : $"{Table}.{Name}";

    /// <summary>The op it asks for, by its name, where it's one: it can be called where that can run (<see cref="ScriptOp.Use"/>). Null for what only reads.</summary>
    public string? Op => IsOp ? FullName : null;

    private bool IsOp => LuaApi.Tables.Contains(Table) && Ops.Contains(FullName);

    private static readonly HashSet<string> Ops = [.. RecordSchema.DerivedTypes(typeof(ScriptOp)).Select(d => d.Discriminator)];

    /// <summary>How it's called: <c>battle.heal([member [, amount]])</c>.</summary>
    public string Signature
    {
        get
        {
            if (IsValue)
                return FullName;
            var (said, optional) = ("", 0);
            for (var i = 0; i < Parameters.Count; i++)
            {
                optional += Parameters[i].IsOptional ? 1 : 0;
                said += $"{(Parameters[i].IsOptional ? i == 0 ? "[" : " [, " : i == 0 ? "" : ", ")}{Parameters[i].Name}";
            }
            return $"{FullName}({said}{(TakesMore ? Parameters.Count > 0 ? ", …" : "…" : "")}{new string(']', optional)})";
        }
    }
}

/// <summary>
/// Everything a handler can call, described, for whoever writes one: the editor, the command line and the docs' reader (docs/systems/lua.md#the-api). <see cref="LuaHost"/> has the functions and
/// <see cref="LuaSandbox.Allowed"/> the libraries; a test holds this to both, so one that's added there is asked for here.
/// </summary>
public static class LuaApi
{
    /// <summary>The game's own tables.</summary>
    public static IReadOnlyList<string> Tables { get; } = ["flag", "party", "character", "message", "world", "menu", "battle"];

    private static LuaParameter Reads(string name, string type) => new(name, LuaArgument.Id, Types: [type], Declared: true);

    private static LuaParameter Writes(string name, string type) => new(name, LuaArgument.Id, Types: [type], Declared: true, Writes: true);

    private static LuaParameter Rule(string name, params string[] types) => new(name, LuaArgument.Id, Types: types);

    private static LuaParameter Text(string name) => new(name, LuaArgument.Text);

    private static LuaParameter Whole(string name, long least, long most = int.MaxValue) => new(name, LuaArgument.Whole, Least: least, Most: most);

    private static LuaParameter Maybe(LuaParameter parameter) => parameter with { IsOptional = true };

    private static LuaFunctionInfo Game(string name, string? gives, string does, params LuaParameter[] parameters) => new(name[..name.IndexOf('.')], name[(name.IndexOf('.') + 1)..], parameters, gives, does);

    /// <summary>A library's, its arguments as Lua's manual writes them.</summary>
    private static LuaFunctionInfo Library(string name, string arguments, string? gives, string does)
    {
        var (parameters, optional) = (new List<LuaParameter>(), false);
        foreach (var word in arguments.Split([' ', ',', ']'], StringSplitOptions.RemoveEmptyEntries))
        {
            optional |= word.StartsWith('[');
            if (word.Trim('[') is { Length: > 0 } named && named != "…")
                parameters.Add(new LuaParameter(named, LuaArgument.Any, optional));
        }
        var dot = name.IndexOf('.');
        return new(dot < 0 ? "" : name[..dot], name[(dot + 1)..], parameters, gives, does, arguments.Contains('…'));
    }

    private static LuaFunctionInfo Value(string name, string is_) => new(name.Contains('.') ? name[..name.IndexOf('.')] : "", name[(name.IndexOf('.') + 1)..], [], is_, $"It's {is_}.", IsValue: true);

    private const string Who = "who", Entity = RecordTypes.Entity;

    public static IReadOnlyList<LuaFunctionInfo> All { get; } =
    [
        Game("flag.isSet", "true or false", "Asks whether a flag is set, with what this handler has set and cleared so far.", Reads("flag", RecordTypes.Flag)),
        Game("flag.set", null, "Sets a flag. One that's worked out from others can't be.", Writes("flag", RecordTypes.Flag)),
        Game("flag.clear", null, "Clears a flag. One that's worked out from others can't be.", Writes("flag", RecordTypes.Flag)),

        Game("party.gold", "a number", "Says how much gold the party has."),
        Game("party.addGold", null, "Gives the party gold.", Whole("amount", 0)),
        Game("party.takeGold", null, "Takes gold from the party: all of the amount, or none where they haven't that much, so ask party.gold() first.", Whole("amount", 0)),
        Game("party.hasItem", "true or false", "Asks whether the party has an item, carried or worn.", Reads("item", RecordTypes.Item)),
        Game("party.itemCount", "a number", "Says how many of an item the party has, carried and worn.", Reads("item", RecordTypes.Item)),
        Game("party.addItem", null, "Gives the party an item.", Writes("item", RecordTypes.Item)),
        Game("party.takeItem", null, "Takes one of an item from the party. It can't inside a battle, where someone may hold it.", Writes("item", RecordTypes.Item)),

        Game("character.isPresent", "true or false", "Asks whether someone is in the party, or in the battle. Anything else asked of someone who isn't is an error.", Reads(Who, Entity)),
        Game("character.hp", "a number", "Says someone's hit points, as they stand.", Reads(Who, Entity)),
        Game("character.maxHp", "a number", "Says the most hit points someone can have.", Reads(Who, Entity)),
        Game("character.protection", "a number", "Says someone's protection, with what they wear and what's on them.", Reads(Who, Entity)),
        Game("character.stat", "a number", "Says someone's attribute as the rules read it, with what's on them.", Reads(Who, Entity), Rule("stat", RecordTypes.Stat)),
        Game("character.baseStat", "a number", "Says someone's attribute by itself, as their sheet shows it.", Reads(Who, Entity), Rule("stat", RecordTypes.Stat)),
        Game("character.skills", "a list of IDs", "Lists the skills someone can learn, weapon skills among them.", Reads(Who, Entity)),
        Game("character.skill", "a number", "Says someone's level in a skill as the rules read it, with what's on them.", Reads(Who, Entity), Rule("skill", RecordTypes.Skill, RecordTypes.WeaponSkill)),
        Game("character.baseSkill", "a number, or nil", "Says someone's level in a skill by itself, or nil for one they can never learn.", Reads(Who, Entity), Rule("skill", RecordTypes.Skill, RecordTypes.WeaponSkill)),
        Game("character.spells", "a list of IDs", "Lists the spells someone knows, in the order they learnt them.", Reads(Who, Entity)),
        Game("character.spell", "a number", "Says the level someone knows a spell at, 0 for one they don't.", Reads(Who, Entity), Rule("spell", RecordTypes.Spell)),
        Game("character.raiseStat", null, "Raises an attribute for good. It can't raise a member's Level.", Writes(Who, Entity), Rule("stat", RecordTypes.Stat), Whole("by", 0, 255)),
        Game("character.raiseSkill", null, "Raises a skill for good. It does nothing for one they can never learn.", Writes(Who, Entity), Rule("skill", RecordTypes.Skill, RecordTypes.WeaponSkill), Whole("by", 0, 255)),
        Game("character.raiseSpell", null, "Raises a spell they know for good, or teaches one they don't.", Writes(Who, Entity), Rule("spell", RecordTypes.Spell), Whole("by", 0, 255)),
        Game("character.raiseProtection", null, "Raises someone's protection for good.", Writes(Who, Entity), Whole("by", 0, 255)),

        Game("message.show", null, "Shows a message: in a battle its log's line, on the map the box, and in a window its help.", Text("text")),
        Game("world.regate", null, "Goes by the flags again for what's on the map, so that something a flag lets in or keeps out comes or goes while the player's near."),

        Game("menu.open", null, "Has a menu of a mod's own come up, with a table of what its values are to be, if there's one: once nothing else is showing, or from a menu's command over that menu.",
            Rule("menu", RecordTypes.Menu), Maybe(new LuaParameter("values", LuaArgument.Table))),
        Game("menu.close", null, "Closes the menu, or the one that's still to come up."),
        Game("menu.set", null, "Has one of the menu's values be something else: words, a picture's ID, a number, true or false, or for a list its rows, a list of tables. With nil it's nothing.", Text("name"), new LuaParameter("value", LuaArgument.Any)),
        Game("menu.get", "the value, or nil", "Says what one of the menu's values is, with what this handler has set so far. A list is a list of tables.", Text("name")),

        Game("battle.heal", null, "Heals a member who's fighting, or the leader with none named, in full or by an amount. It never stands up one who has fallen.", Maybe(Writes("member", Entity)), Maybe(Whole("amount", 1))),
        Game("battle.lockLine", null, "Holds a line in the battle's log for the rest of it, under a speaker's portrait if one's named.", Text("text"), Maybe(Reads("speaker", Entity))),
        Game("battle.victoryLine", null, "Writes a line in place of the victory's, as a battle is won, or with none keeps the win quiet.", Maybe(Text("text"))),
        Game("battle.spare", null, "Spares the party, as a battle is lost, so that the game isn't over. They may wake at an hour of the next day, 0 to 23.", Maybe(Whole("wakes", 0, 23))),
        Game("battle.hold", null, "Holds the field for some frames, 30 to a second, before it fades, as a battle is lost.", Whole("frames", 0)),
        Game("battle.damage", null, "Has the blow that's about to land take so many hit points, 1 to 255.", Whole("amount", 1, 255)),
        Game("battle.keelOver", null, "Has whoever the blow is about to land on keel over, alive."),
        Game("battle.aura", null, "Has someone's aura hurt those near it, as a round is ending: by how far in they are, or the square of that.", Reads("entity", Entity), Maybe(new LuaParameter("squared", LuaArgument.Truth))),
        Game("battle.interrupt", null, "Ends the battle with no winner: at once, or with a table of a text to show, the frames to hold it and the entity whose ending it is.", Maybe(new LuaParameter("how", LuaArgument.Table))),
        Game("battle.seek", null, "Has the enemy who's joining walk at someone, whatever they'd do otherwise.", Reads("target", Entity)),

        Library("assert", "value [, message]", "the value", "Stops with the message where the value is nil or false."),
        Library("error", "message [, level]", null, "Stops the handler, which then changes nothing, and says why."),
        Library("getmetatable", "table", "a table, or nil", "Gives a table's metatable."),
        Library("ipairs", "list", "what a for goes over", "Goes over a list from 1 until there's nothing: for i, value in ipairs(list) do."),
        Library("next", "table [, key]", "a key and its value", "Gives what comes after a key in a table, or the first with none."),
        Library("pairs", "table", "what a for goes over", "Goes over everything in a table: for key, value in pairs(table) do."),
        Library("pcall", "function …", "whether it worked, then what it gave or what went wrong", "Calls a function and goes on where it fails."),
        Library("print", "…", null, "Says something to whoever tries the handler. The game shows it to no one."),
        Library("rawequal", "a, b", "true or false", "Asks whether two things are the same one, past any metatable."),
        Library("rawget", "table, key", "a value", "Gives a table's value, past any metatable."),
        Library("rawlen", "value", "a number", "Says how long a list or a text is, past any metatable."),
        Library("rawset", "table, key, value", "the table", "Sets a table's value, past any metatable."),
        Library("select", "from …", "the rest", "Gives the arguments from one on, or how many there are for '#'."),
        Library("setmetatable", "table, metatable", "the table", "Gives a table a metatable."),
        Library("tonumber", "value [, base]", "a number, or nil", "Makes a text a number, or gives nil where it isn't one."),
        Library("tostring", "value", "text", "Makes anything text."),
        Library("type", "value", "text", "Says what kind of thing something is: 'nil', 'number', 'string', 'boolean', 'table' or 'function'."),
        Library("xpcall", "function, handler …", "whether it worked, then what it gave", "Calls a function, and another with what went wrong where it fails."),
        Value("_VERSION", "'Lua 5.2'"),

        Library("string.byte", "text [, from [, to]]", "numbers", "Gives the characters' numbers."),
        Library("string.char", "…", "text", "Makes text of characters' numbers."),
        Library("string.find", "text, pattern [, from [, plain]]", "where it starts and ends, or nil", "Finds a pattern in a text, or the pattern's letters as they are where plain is true."),
        Library("string.format", "format …", "text", "Puts values in a text: %d a whole number, %s anything, %.1f a number with one decimal."),
        Library("string.gmatch", "text, pattern", "what a for goes over", "Goes over every match of a pattern in a text."),
        Library("string.gsub", "text, pattern, with [, most]", "the text, and how many", "Puts something in place of each match of a pattern."),
        Library("string.len", "text", "a number", "Says how many characters a text has, as #text does."),
        Library("string.lower", "text", "text", "Makes a text small letters."),
        Library("string.match", "text, pattern [, from]", "what matched, or nil", "Gives the first match of a pattern in a text."),
        Library("string.rep", "text, times [, between]", "text", "Repeats a text."),
        Library("string.reverse", "text", "text", "Turns a text round."),
        Library("string.sub", "text, from [, to]", "text", "Gives part of a text, counted from 1, or from the end with numbers below 0."),
        Library("string.upper", "text", "text", "Makes a text capitals."),

        Library("table.concat", "list [, between [, from [, to]]]", "text", "Joins a list's texts."),
        // Its place in the middle may be left out, so what comes after it may too.
        Library("table.insert", "list, at [, value]", null, "Adds a value to the end of a list, or at a place in it: table.insert(list, value)."),
        Library("table.pack", "…", "a table", "Makes a table of its arguments, with how many in n."),
        Library("table.remove", "list [, at]", "what was there", "Takes the last out of a list, or the one at a place."),
        Library("table.sort", "list [, before]", null, "Puts a list in order, by a function that says whether one comes before another if there's one."),
        Library("table.unpack", "list [, from [, to]]", "what's in it", "Gives a list's values as so many arguments."),

        Library("math.abs", "x", "a number", "Gives a number without its sign."),
        Library("math.acos", "x", "a number", "Gives the arc cosine, in radians."),
        Library("math.asin", "x", "a number", "Gives the arc sine, in radians."),
        Library("math.atan", "x", "a number", "Gives the arc tangent, in radians."),
        Library("math.atan2", "y, x", "a number", "Gives the angle to a point, in radians."),
        Library("math.ceil", "x", "a number", "Rounds up."),
        Library("math.cos", "x", "a number", "Gives the cosine of an angle in radians."),
        Library("math.cosh", "x", "a number", "Gives the hyperbolic cosine."),
        Library("math.deg", "x", "a number", "Makes radians degrees."),
        Library("math.exp", "x", "a number", "Gives e to a power."),
        Library("math.floor", "x", "a number", "Rounds down, as gold and hit points want."),
        Library("math.fmod", "x, y", "a number", "Gives what's left of one number divided by another."),
        Library("math.frexp", "x", "two numbers", "Takes a number apart into a fraction and a power of two."),
        Value("math.huge", "a number larger than any other"),
        Library("math.ldexp", "x, power", "a number", "Multiplies by a power of two."),
        Library("math.log", "x [, base]", "a number", "Gives the logarithm."),
        Library("math.max", "x …", "a number", "Gives the largest of some numbers."),
        Library("math.min", "x …", "a number", "Gives the smallest of some numbers."),
        Library("math.modf", "x", "two numbers", "Gives a number's whole part and the rest."),
        Value("math.pi", "3.14159…"),
        Library("math.pow", "x, y", "a number", "Gives one number to the power of another, as x ^ y does."),
        Library("math.rad", "x", "a number", "Makes degrees radians."),
        Library("math.random", "[least [, most]]", "a number", "Gives a whole number from least to most, from 1 with only one given, or with none a fraction from 0 to 1. It's the game's own luck, which a save keeps."),
        Library("math.sin", "x", "a number", "Gives the sine of an angle in radians."),
        Library("math.sinh", "x", "a number", "Gives the hyperbolic sine."),
        Library("math.sqrt", "x", "a number", "Gives the square root."),
        Library("math.tan", "x", "a number", "Gives the tangent of an angle in radians."),
        Library("math.tanh", "x", "a number", "Gives the hyperbolic tangent."),

        Library("bit32.arshift", "x, by", "a number", "Moves a number's bits right, keeping its sign."),
        Library("bit32.band", "…", "a number", "Gives the bits that all have."),
        Library("bit32.bnot", "x", "a number", "Turns every bit over."),
        Library("bit32.bor", "…", "a number", "Gives the bits that any has."),
        Library("bit32.btest", "…", "true or false", "Asks whether all have a bit in common."),
        Library("bit32.bxor", "…", "a number", "Gives the bits that an odd number have."),
        Library("bit32.extract", "x, from [, width]", "a number", "Gives some of a number's bits."),
        Library("bit32.lrotate", "x, by", "a number", "Turns a number's bits left, round the end."),
        Library("bit32.lshift", "x, by", "a number", "Moves a number's bits left."),
        Library("bit32.replace", "x, with, from [, width]", "a number", "Puts other bits in place of some of a number's."),
        Library("bit32.rrotate", "x, by", "a number", "Turns a number's bits right, round the end."),
        Library("bit32.rshift", "x, by", "a number", "Moves a number's bits right."),
    ];

    private static readonly Dictionary<string, LuaFunctionInfo> ByName = All.ToDictionary(f => f.FullName, StringComparer.Ordinal);

    /// <summary>What's called something, <c>flag.set</c> or <c>print</c>, or null.</summary>
    public static LuaFunctionInfo? Of(string name) => ByName.GetValueOrDefault(name);

    /// <summary>The tables there are, the game's and the libraries'.</summary>
    public static IReadOnlyList<string> AllTables { get; } = [.. All.Select(f => f.Table).Where(t => t.Length > 0).Distinct()];

    public static IEnumerable<LuaFunctionInfo> In(string table) => All.Where(f => f.Table == table);

    /// <summary>What each of the game's tables is for.</summary>
    public static string About(string table) => table switch
    {
        "flag" => "The game's flags: asked, set and cleared.",
        "party" => "The party's gold and items.",
        "character" => "The sheets of the party's members, and in a battle of everyone in it: read, and raised.",
        "message" => "Saying something to the player.",
        "world" => "What's on the map.",
        "menu" => "The menu that a mod has up, or is having come up.",
        "battle" => "The battle that the event is in.",
        "string" => "Lua's functions for text, which a text has as methods too: name:upper().",
        "table" => "Lua's functions for lists.",
        "math" => "Lua's functions for numbers.",
        "bit32" => "Lua's functions for a number's bits.",
        _ => throw new ArgumentException($"There's no table {table}.", nameof(table)),
    };

    /// <summary>What a name that other Luas have, and the game's hasn't, is done without by, or null for one no Lua has.</summary>
    internal static string? Without(string name) => name switch
    {
        "unpack" => "In this Lua it's table.unpack.",
        "require" or "dofile" or "loadfile" or "package" => "A handler can't use another file: what it needs goes in its own.",
        "load" or "loadstring" => "A handler can't make code as it runs.",
        "os" => "A handler has no clock and no files, so that the game plays the same each time. math.random is the game's own luck.",
        "io" => "A handler can't read or write files: what's to last goes in a flag.",
        "coroutine" => "A handler runs to its end at once, so there's nothing to wait for.",
        "debug" or "collectgarbage" => "The game keeps it from handlers.",
        "_G" => "Nothing a handler sets outlives it, so there's no table of globals.",
        _ => null,
    };
}
