using System.Globalization;

namespace HBHT.Plugins.Forms;

// What a LuaSource is made of.

/// <summary>An expression in a Lua file, by where it is in the text.</summary>
public abstract class LuaExpression
{
    public int Start { get; internal init; }

    public int End { get; internal set; }

    /// <summary>The function it's in, or null at the file's top level.</summary>
    public LuaFunction? In { get; internal init; }

    /// <summary>The expression it's a part of, or null for the whole of one.</summary>
    public LuaExpression? Within { get; internal set; }
}

/// <summary>A name by itself: a local, or with none of that name in sight, a global.</summary>
public sealed class LuaName(string name, LuaVariable? local) : LuaExpression
{
    public string Name => name;

    public LuaVariable? Local => local;
}

public sealed class LuaString(LuaToken token) : LuaExpression
{
    public LuaToken Token => token;

    public string Value => token.Value;

    /// <summary>Whether it's a part of a longer one, made with <c>..</c>.</summary>
    public bool IsJoined { get; internal set; }
}

public sealed class LuaNumber(string text) : LuaExpression
{
    /// <summary>What it comes to, or null for one that isn't a number.</summary>
    public double? Value { get; } = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value
        : text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && long.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex) ? hex : null;
}

/// <summary><c>nil</c>, <c>true</c> or <c>false</c>.</summary>
public sealed class LuaConstant(string word) : LuaExpression
{
    public string Word => word;
}

/// <summary>All the arguments there are more of, <c>...</c>.</summary>
public sealed class LuaRest : LuaExpression;

/// <summary>A field of something: <c>flag.set</c>, <c>bounties[e.subject]</c>.</summary>
public sealed class LuaField(LuaExpression of, string? name, int nameAt, LuaExpression? key) : LuaExpression
{
    public LuaExpression Of => of;

    /// <summary>Its name, after a dot or as a string in brackets; empty where it's still to be written, and null where which it is is worked out.</summary>
    public string? Name => name;

    /// <summary>Where the name starts.</summary>
    public int NameAt => nameAt;

    /// <summary>What's in its brackets, or null after a dot.</summary>
    public LuaExpression? Key => key;
}

public sealed class LuaCallExpression(LuaExpression function, string? method) : LuaExpression
{
    public LuaExpression Function => function;

    /// <summary>The method's name in <c>text:upper()</c>, or null for an ordinary call.</summary>
    public string? Method => method;

    public List<LuaExpression> Arguments { get; } = [];

    /// <summary>Where its arguments start, after the bracket.</summary>
    public int ArgumentsAt { get; internal set; }

    /// <summary>Where each comma between its arguments is.</summary>
    public List<int> Commas { get; } = [];

    public bool IsClosed { get; internal set; }

    /// <summary>Whether how many arguments it gives can't be seen, as the last is a call's results or <c>...</c>.</summary>
    public bool HasMore => Arguments is [.., LuaCallExpression or LuaRest];
}

/// <summary>An operator with its two sides, or with one after <c>not</c>, <c>-</c> and <c>#</c>.</summary>
public sealed class LuaOperation(string op, LuaExpression? left, LuaExpression right) : LuaExpression
{
    public string Operator => op;

    public LuaExpression? Left => left;

    public LuaExpression Right => right;
}

public sealed class LuaBrackets(LuaExpression inner) : LuaExpression
{
    public LuaExpression Inner => inner;
}

public sealed class LuaTableOf : LuaExpression
{
    /// <summary>What it holds: the name, where one's written, with where that is, and the value. One whose name is worked out, <c>[name] = 1</c>, has a place and no name, and one of a list neither.</summary>
    public List<(string? Name, int NameAt, LuaExpression Value)> Fields { get; } = [];
}

/// <summary>A function, whatever it's called.</summary>
public sealed class LuaFunction : LuaExpression
{
    /// <summary>What it's defined as, such as <c>onKill</c> or <c>M.onKill</c>, or null for one with no name.</summary>
    public string? Name { get; internal set; }

    /// <summary>Where the name is.</summary>
    public int NameAt { get; internal set; }

    /// <summary>Where what it does starts, after its arguments.</summary>
    public int BodyAt { get; internal set; }

    /// <summary>Its parameters, with <c>self</c> before those that are written where it's a method.</summary>
    public List<LuaVariable> Parameters { get; } = [];

    /// <summary>Whether it's defined with a colon, <c>function M:onKill(e)</c>.</summary>
    public bool IsMethod { get; internal init; }

    /// <summary>The first thing that each of its <c>return</c>s hands back.</summary>
    public List<LuaExpression> Returns { get; } = [];

    public LuaBlock Body { get; internal set; } = null!;
}

/// <summary>Where something's still to be written.</summary>
public sealed class LuaMissing : LuaExpression;

public enum LuaVariableKind
{
    Local,
    Parameter,
    /// <summary>A <c>for</c>'s.</summary>
    Loop,
}

/// <summary>A local of a Lua file.</summary>
public sealed class LuaVariable
{
    public required string Name { get; init; }

    public required LuaVariableKind Kind { get; init; }

    /// <summary>Where it's named.</summary>
    public required int Start { get; init; }

    /// <summary>Where it can be used from.</summary>
    public required int From { get; init; }

    /// <summary>What it starts as, where that's written, else null.</summary>
    public LuaExpression? Value { get; internal set; }

    /// <summary>What a <c>for</c> takes it from, <c>pairs(bounties)</c>, or null for one that counts and what isn't a loop's.</summary>
    public LuaExpression? Over { get; internal init; }

    /// <summary>Which of a <c>for</c>'s it is, from 0.</summary>
    public int Place { get; internal init; }

    /// <summary>Whether it's made something else later.</summary>
    public bool Changes { get; internal set; }
}

/// <summary>Statements together, with locals of their own.</summary>
public sealed class LuaBlock(LuaBlock? outer)
{
    public LuaBlock? Outer => outer;

    public int Start { get; internal init; }

    public int End { get; internal set; }

    public List<LuaVariable> Variables { get; } = [];

    internal List<LuaBlock> Inner { get; } = [];
}
