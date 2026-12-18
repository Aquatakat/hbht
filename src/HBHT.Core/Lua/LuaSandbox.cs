using System.Text;

using HBHT.Core.Rng;

using Lua;
using Lua.IO;
using Lua.Platforms;
using Lua.Runtime;
using Lua.Standard;

namespace HBHT.Core.Lua;

/// <summary>What a handler may spend (docs/systems/lua.md#the-budget).</summary>
public static class LuaLimits
{
    /// <summary>The instructions a handler may run, its file's top level and the handler together, before it's stopped.</summary>
    public const long Budget = 1_000_000;

    /// <summary>How many instructions run between two looks at the budget: where a stopped handler stops is a multiple of it.</summary>
    public const int Slice = 1_000;

    /// <summary>The longest string <c>string.rep</c>, <c>table.concat</c> and <c>gsub</c> make, in characters.</summary>
    public const int MaxString = 1 << 20;

    /// <summary>
    /// How many characters a library function builds for each instruction it's charged: what <c>string.rep</c>, <c>table.concat</c>,
    /// <c>gsub</c>, <c>format</c> and the rest copy in C# counts against the budget, so a loop of them is stopped by it, the same everywhere.
    /// </summary>
    public const int CharactersPerInstruction = 8;

    /// <summary>
    /// What an error caught by <c>pcall</c> or <c>xpcall</c> costs, in instructions: an error is the costliest thing a handler can make
    /// in one instruction, and a loop of them would otherwise reach the memory guard before the budget.
    /// </summary>
    public const int CaughtError = 1_000;

    /// <summary>
    /// What a handler may allocate, in bytes, before the host takes it to be running away with the memory. Unlike the budget, how much a
    /// handler allocates moves with the .NET runtime, so it's set far above what any handler needs, and tripping it switches the plugin's
    /// Lua off for the game, rather than being an outcome a game could depend on. What's left for it to catch is the VM's own <c>..</c>
    /// in a loop over long strings (docs/systems/lua.md#whats-left).
    /// </summary>
    public const long MemoryGuard = 256L << 20;
}

/// <summary>A handler stopped by the host: its budget spent, or the memory guard tripped. Lua's <c>pcall</c> can't catch it.</summary>
internal sealed class LuaStopped(string message, bool memory) : OperationCanceledException(message)
{
    /// <summary>Whether the memory guard stopped it, which switches the plugin's Lua off.</summary>
    public bool Memory { get; } = memory;
}

/// <summary>
/// One sandboxed Lua state (ADR 0008, docs/systems/lua.md#the-sandbox): the allowlisted libraries and the host's API behind read-only
/// proxies, a fresh environment for each call, an instruction budget per call, the pattern functions charged to it, caps on the calls that
/// make a long string in one go, and a <c>tostring</c> that doesn't print where a table lives.
/// </summary>
internal sealed class LuaSandbox
{
    /// <summary>The libraries' functions a handler reaches, by library (<c>""</c> the basic one's, as globals).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Allowed = new Dictionary<string, string[]>
    {
        [""] = ["assert", "error", "getmetatable", "ipairs", "next", "pairs", "pcall", "print", "rawequal", "rawget", "rawlen", "rawset", "select",
            "setmetatable", "tonumber", "tostring", "type", "xpcall", "_VERSION"],
        ["string"] = ["byte", "char", "find", "format", "gmatch", "gsub", "len", "lower", "match", "rep", "reverse", "sub", "upper"],
        ["table"] = ["concat", "insert", "pack", "remove", "sort", "unpack"],
        // Not sin, cos, tan, asin, acos, atan, atan2, sinh, cosh, tanh, exp, log, log10 or pow: .NET hands them to the C runtime, whose
        // last bit can differ between Windows and Linux, which would part a tape from its replay. These are exact everywhere.
        ["math"] = ["abs", "ceil", "deg", "floor", "fmod", "frexp", "huge", "ldexp", "max", "min", "modf", "pi", "rad", "random", "sqrt"],
        ["bit32"] = ["arshift", "band", "bnot", "bor", "btest", "bxor", "extract", "lrotate", "lshift", "replace", "rrotate", "rshift"],
    };

    // Runs once in each new state with the real globals, after the host has put its own functions in. Returns the base table every call's
    // environment reads through: an allowlist, with the libraries and the host's API behind read-only proxies, and the string metatable hidden.
    private const string Prelude = """
        local G, api, allowed = ...
        local rawset_, setmetatable_, error_, next_ = rawset, setmetatable, error, next
        local locked = {}
        local function lock(t, name)
          local p = setmetatable_({}, {
            __index = t,
            __newindex = function() error_(name .. ' is read-only', 2) end,
            __pairs = function() local k return function() local v k, v = next_(t, k) return k, v end end,
            __metatable = false,
          })
          locked[p] = true
          return p
        end
        local base = {}
        for name, fields in next_, allowed do
          if name == '' then
            for _, f in ipairs(fields) do base[f] = G[f] end
          else
            local lib = {}
            for _, f in ipairs(fields) do lib[f] = G[name][f] end
            -- The string metatable's __index is the library itself, so ('x'):find(...) reaches the budgeted find.
            if name == 'string' then
              for k in next_, G.string do G.string[k] = nil end
              for k, v in next_, lib do G.string[k] = v end
              lib = G.string
            end
            base[name] = lock(lib, name)
          end
        end
        for name, t in next_, api do base[name] = lock(t, name) end
        base.rawset = function(t, k, v)
          if locked[t] then error_('table is read-only', 2) end
          return rawset_(t, k, v)
        end
        local smt = getmetatable('')
        if type(smt) == 'table' then smt.__metatable = false end
        return base
        """;

    private readonly LuaTable _environmentMeta;
    private readonly LuaFunction _hook;
    private readonly Lcg _random;
    private readonly Dictionary<object, int> _names = new(ReferenceEqualityComparer.Instance);
    private readonly LuaFunction _tostring;
    private long _used, _allocatedAtStart;

    /// <param name="random">The stream <c>math.random</c> draws on.</param>
    /// <param name="api">The host's tables, by name (<c>flag</c>, <c>party</c>, <c>message</c>, <c>battle</c>), which a handler reaches read-only.</param>
    public LuaSandbox(Lcg random, IReadOnlyDictionary<string, LuaTable> api)
    {
        _random = random;
        State = LuaState.Create(Locked.Platform);
        State.OpenBasicLibrary();
        State.OpenStringLibrary();
        State.OpenTableLibrary();
        State.OpenMathLibrary();
        State.OpenBitwiseLibrary();
        var g = State.Environment;
        var str = g["string"].Read<LuaTable>();
        var table = g["table"].Read<LuaTable>();
        var math = g["math"].Read<LuaTable>();

        str["find"] = new LuaFunction("find", (c, ct) => Find(c, find: true));
        str["match"] = new LuaFunction("match", (c, ct) => Find(c, find: false));
        str["gmatch"] = new LuaFunction("gmatch", GMatch);
        str["gsub"] = new LuaFunction("gsub", GSub);
        str["rep"] = new LuaFunction("rep", Rep);
        var concat = table["concat"].Read<LuaFunction>();
        table["concat"] = new LuaFunction("concat", (c, ct) => Concat(c, ct, concat));
        // Lua 5.2 has the global unpack only for 5.1's sake: table.unpack is the one.
        if (table["unpack"].Type == LuaValueType.Nil && g["unpack"].Type == LuaValueType.Function)
            table["unpack"] = g["unpack"];
        math["random"] = new LuaFunction("random", Random);
        // What builds a string in C# is charged by its length.
        foreach (var name in new[] { "format", "lower", "upper", "reverse", "sub", "char" })
        {
            var built = str[name].Read<LuaFunction>();
            str[name] = new LuaFunction(name, (c, ct) => Charged(c, ct, built));
        }
        // A caught error is charged, so a loop of them meets the budget first.
        foreach (var name in new[] { "pcall", "xpcall" })
        {
            var protectedCall = g[name].Read<LuaFunction>();
            g[name] = new LuaFunction(name, (c, ct) => Caught(c, ct, protectedCall));
        }
        _tostring = g["tostring"].Read<LuaFunction>();
        g["tostring"] = new LuaFunction("tostring", ToString);
        g["print"] = new LuaFunction("print", Print);

        var allowed = new LuaTable();
        foreach (var (name, fields) in Allowed)
        {
            var list = new LuaTable();
            for (var i = 0; i < fields.Length; i++)
                list[i + 1] = fields[i];
            allowed[name] = list;
        }
        var apiTable = new LuaTable();
        foreach (var (name, t) in api)
            apiTable[name] = t;
        var prelude = State.Load(Prelude.AsSpan(), "=prelude", null!);
        Base = Sync(State.CallAsync(prelude, [g, apiTable, allowed]))[0].Read<LuaTable>();
        _environmentMeta = new LuaTable { ["__index"] = Base, ["__metatable"] = false };
        // Take the real globals away: the base is all a handler's environment reaches.
        foreach (var key in g.Select(p => p.Key).ToArray())
            g[key] = LuaValue.Nil;

        _hook = new LuaFunction("budget", (c, ct) =>
        {
            Charge(LuaLimits.Slice);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - _allocatedAtStart;
            if (allocated > LuaLimits.MemoryGuard)
                throw new LuaStopped($"it allocated {allocated >> 20} MB, past the memory guard of {LuaLimits.MemoryGuard >> 20} MB", memory: true);
            return new(0);
        });
    }

    public LuaState State { get; }

    /// <summary>What every call's environment reads through.</summary>
    public LuaTable Base { get; }

    /// <summary>Where <c>print</c> writes, if anywhere.</summary>
    public Action<string>? Output { get; set; }

    /// <summary>The instructions the call has spent so far.</summary>
    public long Used => _used;

    /// <summary>A fresh environment: empty, reading through to the base, its metatable hidden.</summary>
    public LuaTable NewEnvironment() => new() { Metatable = _environmentMeta };

    /// <summary>Takes <paramref name="steps"/> from the call's budget, and stops the handler once it's spent.</summary>
    public void Charge(long steps)
    {
        _used += steps;
        if (_used > LuaLimits.Budget)
            throw new LuaStopped($"it went over its budget of {LuaLimits.Budget:N0} instructions", memory: false);
    }

    /// <summary>
    /// Runs a file's code afresh in a new environment, then calls its <paramref name="handler"/> with <paramref name="argument"/>, under one
    /// budget, and returns what the handler returned. The handler is a field of the table the file returns, or else a global it defines.
    /// </summary>
    /// <exception cref="LuaStopped">The budget was spent or the memory guard tripped (wrapped in a <see cref="LuaCanceledException"/>).</exception>
    /// <exception cref="LuaRuntimeException">The handler raised an error, or did something Lua refuses.</exception>
    /// <exception cref="KeyNotFoundException">The file defines no such function.</exception>
    public LuaValue Run(Prototype code, string handler, LuaValue argument)
    {
        _used = 0;
        _names.Clear();
        _allocatedAtStart = GC.GetAllocatedBytesForCurrentThread();
        // Setting the hook resets its count, so every call's budget is counted from its first instruction.
        State.SetHook(_hook, "", LuaLimits.Slice);
        var environment = NewEnvironment();
        var top = State.Stack.Count;
        try
        {
            State.Push(new LuaClosure(State, code, environment));
            var count = Sync(State.CallAsync(top, top));
            var returned = count > 0 ? State.Stack[top] : LuaValue.Nil;
            State.Stack.PopUntil(top);
            var function = returned.TryRead<LuaTable>(out var module) ? module[handler] : environment[handler];
            if (function.Type != LuaValueType.Function)
                throw new KeyNotFoundException($"it defines no function {handler}");
            State.Push(function);
            State.Push(argument);
            count = Sync(State.CallAsync(top, top));
            return count > 0 ? State.Stack[top] : LuaValue.Nil;
        }
        finally
        {
            if (State.Stack.Count > top)
                State.Stack.PopUntil(top);
        }
    }

    /// <summary>A call that should never wait: every host function is synchronous, so every call completes as it's made.</summary>
    private static T Sync<T>(ValueTask<T> task) =>
        task.IsCompleted ? task.GetAwaiter().GetResult() : throw new InvalidOperationException("A Lua call went asynchronous.");

    // ---- Arguments -----------------------------------------------------------------------------------------------------------

    /// <summary>A Lua error at the caller's line, as a library function raises one.</summary>
    public static LuaRuntimeException Error(LuaFunctionExecutionContext c, string message) => new(c.State, message);

    /// <summary>A string argument, or a number made one, as Lua's string functions take them.</summary>
    public static string StringArgument(LuaFunctionExecutionContext c, int i, string function)
    {
        var value = i < c.ArgumentCount ? c.GetArgument(i) : LuaValue.Nil;
        if (value.TryRead<string>(out var s))
            return s;
        if (value.Type == LuaValueType.Number)
            return value.ToString();
        throw Error(c, $"bad argument #{i + 1} to '{function}' (string expected, got {Name(value)})");
    }

    /// <summary>A whole-number argument, or <paramref name="fallback"/> if it's left out or nil.</summary>
    public static long IntegerArgument(LuaFunctionExecutionContext c, int i, string function, long? fallback = null)
    {
        var value = i < c.ArgumentCount ? c.GetArgument(i) : LuaValue.Nil;
        if (value.Type == LuaValueType.Nil && fallback is { } f)
            return f;
        double d;
        if (value.Type == LuaValueType.Number)
            d = value.Read<double>();
        else if (!(value.TryRead<string>(out var text) && double.TryParse(text, System.Globalization.NumberStyles.Float,
                     System.Globalization.CultureInfo.InvariantCulture, out d)))
            throw Error(c, $"bad argument #{i + 1} to '{function}' (number expected, got {Name(value)})");
        if (double.IsNaN(d) || double.IsInfinity(d) || d != Math.Floor(d) || Math.Abs(d) > 1L << 53)
            throw Error(c, $"bad argument #{i + 1} to '{function}' (a whole number expected, got {LuaNumber(d)})");
        return (long)d;
    }

    /// <summary>How Lua names a value's type in its messages.</summary>
    public static string Name(LuaValue value) => value.Type switch
    {
        LuaValueType.Nil => "no value",
        LuaValueType.LightUserData or LuaValueType.UserData => "userdata",
        _ => LuaValue.ToString(value.Type),
    };

    /// <summary>A number as Lua spells it.</summary>
    public static string LuaNumber(double d) => new LuaValue(d).ToString();

    // ---- Patterns ------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// <c>string.find</c> and <c>string.match</c> (<c>str_find_aux</c>): a plain find looks for its text, and a pattern is matched from each
    /// place in turn, every step charged to the budget.
    /// </summary>
    private ValueTask<int> Find(LuaFunctionExecutionContext c, bool find)
    {
        var name = find ? "find" : "match";
        var s = StringArgument(c, 0, name);
        var p = StringArgument(c, 1, name);
        var init = Relative(IntegerArgument(c, 2, name, 1), s.Length);
        if (init < 1)
            init = 1;
        else if (init > s.Length + 1)
            return new(c.Return(LuaValue.Nil));
        var plain = c.ArgumentCount > 3 && c.GetArgument(3).ToBoolean();
        if (find && (plain || LuaPattern.IsPlain(p)))
        {
            Charge((s.Length - (init - 1)) / LuaLimits.CharactersPerInstruction + 1);
            var at = s.IndexOf(p, (int)init - 1, StringComparison.Ordinal);
            return new(at < 0 ? c.Return(LuaValue.Nil) : c.Return(at + 1, at + p.Length));
        }
        var anchor = p.Length > 0 && p[0] == '^';
        var pattern = new LuaPattern(s, p, Charge);
        var start = (int)init - 1;
        try
        {
            do
            {
                var e = pattern.Match(start, anchor ? 1 : 0);
                if (e != -1)
                {
                    if (find)
                    {
                        var captures = pattern.Captures(wholeIfNone: false);
                        var results = c.GetReturnBuffer(2 + captures);
                        results[0] = start + 1;
                        results[1] = e;
                        for (var i = 0; i < captures; i++)
                            results[2 + i] = pattern.Capture(i, start, e);
                        return new(2 + captures);
                    }
                    return new(PushCaptures(c, pattern, start, e));
                }
            }
            while (start++ < s.Length && !anchor);
        }
        catch (LuaPattern.PatternException e)
        {
            throw Error(c, e.Message);
        }
        return new(c.Return(LuaValue.Nil));
    }

    /// <summary><c>string.gmatch</c>: an iterator over the matches, each search charged to the budget of the call that iterates.</summary>
    private ValueTask<int> GMatch(LuaFunctionExecutionContext c, CancellationToken ct)
    {
        var s = StringArgument(c, 0, "gmatch");
        var p = StringArgument(c, 1, "gmatch");
        var position = 0;
        var iterator = new LuaFunction("gmatch_iterator", (ic, ict) =>
        {
            var pattern = new LuaPattern(s, p, Charge);
            try
            {
                for (var start = position; start <= s.Length; start++)
                {
                    var e = pattern.Match(start, 0);
                    if (e == -1)
                        continue;
                    // An empty match moves on at least one place.
                    position = e == start ? e + 1 : e;
                    return new(PushCaptures(ic, pattern, start, e));
                }
            }
            catch (LuaPattern.PatternException e)
            {
                throw Error(ic, e.Message);
            }
            position = s.Length + 1;
            return new(ic.Return(LuaValue.Nil));
        });
        return new(c.Return(iterator));
    }

    /// <summary>
    /// <c>string.gsub</c> (<c>str_gsub</c>): each match replaced by a string with <c>%0</c>–<c>%9</c>, a table's value for its first capture,
    /// or a function's result, where false or nil keeps the match. The result is held to <see cref="LuaLimits.MaxString"/>.
    /// </summary>
    private async ValueTask<int> GSub(LuaFunctionExecutionContext c, CancellationToken ct)
    {
        var s = StringArgument(c, 0, "gsub");
        var p = StringArgument(c, 1, "gsub");
        var replacement = c.ArgumentCount > 2 ? c.GetArgument(2) : LuaValue.Nil;
        if (replacement.Type is not (LuaValueType.Number or LuaValueType.String or LuaValueType.Function or LuaValueType.Table))
            throw Error(c, $"bad argument #3 to 'gsub' (string/function/table expected, got {Name(replacement)})");
        var max = IntegerArgument(c, 3, "gsub", s.Length + 1L);
        var anchor = p.Length > 0 && p[0] == '^';
        var pattern = new LuaPattern(s, p, Charge);
        var result = new StringBuilder();
        var source = 0;
        long n = 0;
        try
        {
            while (n < max)
            {
                var e = pattern.Match(source, anchor ? 1 : 0);
                if (e != -1)
                {
                    n++;
                    await Replace(c, ct, pattern, replacement, source, e, s, result);
                }
                if (e != -1 && e > source)
                    source = e;
                else if (source < s.Length)
                    result.Append(s[source++]);
                else
                    break;
                if (result.Length > LuaLimits.MaxString)
                    throw Error(c, $"gsub: the result is over the cap of {LuaLimits.MaxString:N0} characters");
                if (anchor)
                    break;
            }
        }
        catch (LuaPattern.PatternException e)
        {
            throw Error(c, e.Message);
        }
        result.Append(s, source, s.Length - source);
        if (result.Length > LuaLimits.MaxString)
            throw Error(c, $"gsub: the result is over the cap of {LuaLimits.MaxString:N0} characters");
        Charge(result.Length / LuaLimits.CharactersPerInstruction);
        return c.Return(result.ToString(), n);
    }

    private async ValueTask Replace(LuaFunctionExecutionContext c, CancellationToken ct, LuaPattern pattern, LuaValue replacement, int s, int e,
        string source, StringBuilder result)
    {
        LuaValue value;
        switch (replacement.Type)
        {
            case LuaValueType.Function:
            {
                var count = pattern.Captures(wholeIfNone: true);
                var arguments = new LuaValue[count];
                for (var i = 0; i < count; i++)
                    arguments[i] = pattern.Capture(i, s, e);
                var returned = await State.CallAsync(replacement, arguments, ct);
                value = returned.Length > 0 ? returned[0] : LuaValue.Nil;
                break;
            }
            case LuaValueType.Table:
                value = await State.GetTableAsync(replacement, pattern.Capture(0, s, e), ct);
                break;
            default:
            {
                var text = replacement.Type == LuaValueType.Number ? replacement.ToString() : replacement.Read<string>();
                for (var i = 0; i < text.Length; i++)
                {
                    if (text[i] != '%')
                    {
                        result.Append(text[i]);
                        continue;
                    }
                    i++;
                    if (i >= text.Length || !char.IsAsciiDigit(text[i]))
                    {
                        if (i >= text.Length || text[i] != '%')
                            throw Error(c, "invalid use of '%' in replacement string");
                        result.Append('%');
                    }
                    else if (text[i] == '0')
                    {
                        result.Append(source, s, e - s);
                    }
                    else
                    {
                        result.Append(pattern.Capture(text[i] - '1', s, e).ToString());
                    }
                }
                return;
            }
        }
        if (!value.ToBoolean())
            result.Append(source, s, e - s);
        else if (value.Type is LuaValueType.String or LuaValueType.Number)
            result.Append(value.ToString());
        else
            throw Error(c, $"invalid replacement value (a {Name(value)})");
    }

    private static int PushCaptures(LuaFunctionExecutionContext c, LuaPattern pattern, int s, int e)
    {
        var count = pattern.Captures(wholeIfNone: true);
        var results = c.GetReturnBuffer(count);
        for (var i = 0; i < count; i++)
            results[i] = pattern.Capture(i, s, e);
        return count;
    }

    /// <summary>A string position counted from the end when negative (<c>posrelat</c>).</summary>
    private static long Relative(long position, int length) => position >= 0 ? position : -position > length ? 0 : length + position + 1;

    // ---- Caps ----------------------------------------------------------------------------------------------------------------

    /// <summary><c>string.rep</c>, held to <see cref="LuaLimits.MaxString"/> before anything is made.</summary>
    private ValueTask<int> Rep(LuaFunctionExecutionContext c, CancellationToken ct)
    {
        var piece = StringArgument(c, 0, "rep");
        var n = IntegerArgument(c, 1, "rep");
        var separator = c.ArgumentCount > 2 && c.GetArgument(2).Type != LuaValueType.Nil ? StringArgument(c, 2, "rep") : "";
        if (n <= 0)
            return new(c.Return(""));
        var total = piece.Length * n + separator.Length * (n - 1);
        if (total > LuaLimits.MaxString)
            throw Error(c, $"rep: a result of {total:N0} characters is over the cap of {LuaLimits.MaxString:N0}");
        Charge(total / LuaLimits.CharactersPerInstruction);
        var built = new StringBuilder((int)total);
        for (long i = 0; i < n; i++)
        {
            if (i > 0)
                built.Append(separator);
            built.Append(piece);
        }
        return new(c.Return(built.ToString()));
    }

    /// <summary><c>table.concat</c>, held to <see cref="LuaLimits.MaxString"/> before anything is made.</summary>
    private async ValueTask<int> Concat(LuaFunctionExecutionContext c, CancellationToken ct, LuaFunction concat)
    {
        if (c.ArgumentCount < 1 || !c.GetArgument(0).TryRead<LuaTable>(out var t))
            throw Error(c, $"bad argument #1 to 'concat' (table expected, got {(c.ArgumentCount < 1 ? "no value" : Name(c.GetArgument(0)))})");
        var separator = c.ArgumentCount > 1 && c.GetArgument(1).Type != LuaValueType.Nil ? StringArgument(c, 1, "concat").Length : 0;
        var first = IntegerArgument(c, 2, "concat", 1);
        var last = IntegerArgument(c, 3, "concat", t.ArrayLength);
        long total = 0;
        for (var i = first; i <= last; i++)
        {
            var piece = t[i];
            total += (piece.TryRead<string>(out var text) ? text.Length : 32) + separator;
            if (total > LuaLimits.MaxString)
                throw Error(c, $"concat: the result is over the cap of {LuaLimits.MaxString:N0} characters");
        }
        Charge(Math.Max(0, last - first + 1) + total / LuaLimits.CharactersPerInstruction);
        var returned = await State.CallAsync(concat, c.Arguments.ToArray(), ct);
        return c.Return(returned.Length > 0 ? returned[0] : LuaValue.Nil);
    }

    /// <summary>A library function that builds a string, charged by its length.</summary>
    private async ValueTask<int> Charged(LuaFunctionExecutionContext c, CancellationToken ct, LuaFunction function)
    {
        var returned = await State.CallAsync(function, c.Arguments.ToArray(), ct);
        if (returned.Length > 0 && returned[0].TryRead<string>(out var s))
            Charge(s.Length / LuaLimits.CharactersPerInstruction);
        return c.Return(returned);
    }

    /// <summary><c>pcall</c> or <c>xpcall</c>, charging <see cref="LuaLimits.CaughtError"/> for an error caught.</summary>
    private async ValueTask<int> Caught(LuaFunctionExecutionContext c, CancellationToken ct, LuaFunction protectedCall)
    {
        var returned = await State.CallAsync(protectedCall, c.Arguments.ToArray(), ct);
        if (returned.Length > 0 && !returned[0].ToBoolean())
            Charge(LuaLimits.CaughtError);
        return c.Return(returned);
    }

    // ---- What else differs ---------------------------------------------------------------------------------------------------

    /// <summary>
    /// <c>math.random</c> from the game's Lua stream (ADR 0006): with no arguments a number from 0 up to 1, with one from 1 to it, with two from
    /// the first to the second, each whole.
    /// </summary>
    private ValueTask<int> Random(LuaFunctionExecutionContext c, CancellationToken ct)
    {
        switch (c.ArgumentCount)
        {
            case 0:
                return new(c.Return(_random.Next() / 4294967296.0));
            case 1:
            {
                var high = IntegerArgument(c, 0, "random");
                if (high < 1)
                    throw Error(c, "bad argument #1 to 'random' (interval is empty)");
                return new(c.Return(Draw(1, high)));
            }
            case 2:
            {
                var low = IntegerArgument(c, 0, "random");
                var high = IntegerArgument(c, 1, "random");
                if (low > high)
                    throw Error(c, "bad argument #2 to 'random' (interval is empty)");
                return new(c.Return(Draw(low, high)));
            }
            default:
                throw Error(c, "wrong number of arguments to 'random'");
        }
    }

    /// <summary>A whole number from <paramref name="low"/> to <paramref name="high"/>, by the original's range (<c>Random::Range</c>) where it fits.</summary>
    private double Draw(long low, long high)
    {
        var span = high - low + 1;
        if (span <= uint.MaxValue)
            return low + (long)_random.Below((uint)span);
        // Wider than one draw reaches: two, as one 64-bit number.
        var wide = ((ulong)_random.Next() << 32) | _random.Next();
        return low + (long)(wide % (ulong)span);
    }

    /// <summary>
    /// <c>tostring</c> that names a table, function or other reference by the order the call first asked for it, <c>table: 1</c>, where
    /// the interpreter's gives a hash code that changes from run to run. A <c>__tostring</c> metamethod is honoured.
    /// </summary>
    private async ValueTask<int> ToString(LuaFunctionExecutionContext c, CancellationToken ct)
    {
        if (c.ArgumentCount < 1)
            throw Error(c, "bad argument #1 to 'tostring' (value expected)");
        return c.Return(await Text(c.GetArgument(0), ct));
    }

    private async ValueTask<string> Text(LuaValue value, CancellationToken ct)
    {
        if (value.TryRead<LuaTable>(out var table) && table.Metatable is { } meta && meta["__tostring"] is { Type: not LuaValueType.Nil } metamethod)
        {
            var returned = await State.CallAsync(metamethod, [value], ct);
            return returned.Length > 0 && returned[0].TryRead<string>(out var s) ? s : throw new LuaRuntimeException(State, "'__tostring' must return a string");
        }
        object? reference = value.Type switch
        {
            LuaValueType.Table => value.Read<LuaTable>(),
            LuaValueType.Function => value.Read<LuaFunction>(),
            _ => null,
        };
        if (reference is not null)
        {
            if (!_names.TryGetValue(reference, out var n))
                _names[reference] = n = _names.Count + 1;
            return $"{LuaValue.ToString(value.Type)}: {n}";
        }
        var text = await State.CallAsync(_tostring, [value], ct);
        return text.Length > 0 ? text[0].ToString() : "nil";
    }

    /// <summary><c>print</c>: its arguments as <c>tostring</c> gives them, a tab apart, to the host's output, if it has one.</summary>
    private async ValueTask<int> Print(LuaFunctionExecutionContext c, CancellationToken ct)
    {
        var parts = new string[c.ArgumentCount];
        for (var i = 0; i < parts.Length; i++)
            parts[i] = await Text(c.GetArgument(i), ct);
        Output?.Invoke(string.Join('\t', parts));
        return c.Return();
    }

    /// <summary>A platform with no files, no environment, no standard streams and a clock stopped at 0, so nothing opened by mistake reaches the machine.</summary>
    private static class Locked
    {
        public static readonly LuaPlatform Platform = new(new NoFiles(), new NoOs(), new NoStandardIO(), new StoppedClock());

        private static InvalidOperationException Refused() => new("A plugin's Lua reaches no files, streams or environment.");

        private sealed class NoFiles : ILuaFileSystem
        {
            public string DirectorySeparator => "/";
            public string GetTempFileName() => throw Refused();
            public bool IsReadable(string path) => false;
            public ValueTask<ILuaStream> Open(string path, LuaFileOpenMode mode, CancellationToken cancellationToken) => throw Refused();
            public ValueTask<ILuaStream> OpenTempFileStream(CancellationToken cancellationToken) => throw Refused();
            public ValueTask Remove(string path, CancellationToken cancellationToken) => throw Refused();
            public ValueTask Rename(string oldName, string newName, CancellationToken cancellationToken) => throw Refused();
        }

        private sealed class NoOs : ILuaOsEnvironment
        {
            public ValueTask Exit(int exitCode, CancellationToken cancellationToken) => throw Refused();
            public string GetEnvironmentVariable(string name) => throw Refused();
            public double GetTotalProcessorTime() => 0;
        }

        private sealed class NoStandardIO : ILuaStandardIO
        {
            public ILuaStream Error => throw Refused();
            public ILuaStream Input => throw Refused();
            public ILuaStream Output => throw Refused();
        }

        private sealed class StoppedClock : TimeProvider
        {
            public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch;
            public override long GetTimestamp() => 0;
        }
    }
}
