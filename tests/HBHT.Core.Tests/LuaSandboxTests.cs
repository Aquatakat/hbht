using System.Globalization;

using HBHT.Core.Lua;
using HBHT.Core.Rng;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>
/// The Lua host's sandbox and budget (docs/systems/lua.md#the-sandbox): nothing outside the allowlist is reachable and nothing a handler
/// writes outlives it; every runaway is stopped by the budget, the patterns and callbacks included, with the state usable after; the one-call
/// memory bombs are refused by their caps; and what would differ between runs, machines or languages doesn't. These are the interpreter
/// spike's probes (out/reports/lua-s0-spike), kept as tests so that a new version of the interpreter is held to them.
/// </summary>
public sealed class LuaSandboxTests : IDisposable
{
    private readonly LuaTestHost _lua = new();

    public void Dispose() => _lua.Dispose();

    /// <summary>The state still runs a handler after whatever went before.</summary>
    private void StillWorks() => Assert.Equal("42", _lua.Print("print(6 * 7)"));

    [Theory]
    [InlineData("io")]
    [InlineData("os")]
    [InlineData("require")]
    [InlineData("dofile")]
    [InlineData("loadfile")]
    [InlineData("load")]
    [InlineData("loadstring")]
    [InlineData("debug")]
    [InlineData("package")]
    [InlineData("collectgarbage")]
    [InlineData("coroutine")]
    [InlineData("module")]
    [InlineData("setfenv")]
    [InlineData("getfenv")]
    [InlineData("newproxy")]
    [InlineData("_G")]
    [InlineData("unpack")]
    public void NothingOutsideTheAllowlistIsThere(string name) =>
        Assert.Equal("nil", _lua.Print($"print(type(_ENV['{name}']))"));

    [Fact]
    public void TheLibrariesHaveOnlyTheirAllowedFunctions()
    {
        foreach (var (library, fields) in LuaSandbox.Allowed)
        {
            var reach = library.Length == 0 ? "_ENV" : library;
            foreach (var field in fields)
                Assert.NotEqual("nil", _lua.Print($"print(type({reach}['{field}']))"));
        }
        Assert.Equal("nil nil", _lua.Print("print(type(string.dump), type(math.randomseed))").Replace('\t', ' '));
        // The libraries' pairs walk only what's allowed.
        Assert.Equal(LuaSandbox.Allowed["string"].Length.ToString(CultureInfo.InvariantCulture),
            _lua.Print("local n = 0 for k in pairs(string) do n = n + 1 end print(n)"));
    }

    [Fact]
    public void TheLibrariesAndTheApiAreReadOnlyAndNothingWrittenOutlivesAHandler()
    {
        foreach (var write in new[]
        {
            "string.upper = function() return 'pwned' end",
            "rawset(string, 'upper', function() return 'pwned' end)",
            "setmetatable(math, { __index = function() return 'pwned' end })",
            "flag.isSet = function() return 'pwned' end",
            "rawset(party, 'gold', function() return 'pwned' end)",
            "getmetatable('').__index = { upper = function() return 'pwned' end }",
        })
        {
            var result = _lua.Run(write);
            Assert.False(result.Completed, write);
        }
        // A handler's globals are its own, and its environment's metatable can't be changed.
        Assert.True(_lua.Run("leaked = 1").Completed);
        Assert.False(_lua.Run("setmetatable(_ENV, nil)").Completed);
        Assert.Equal("A nil false false", _lua.Print("print(('a'):upper(), leaked, getmetatable(''), getmetatable(string))").Replace('\t', ' '));
        StillWorks();
    }

    [Fact]
    public void AFilesTopLevelRunsAfreshForEveryCall()
    {
        var file = _lua.File("""
            local count = 0
            function bump() count = count + 1 leaked = (leaked or 0) + 1 print(count, leaked) end
            """);
        var op = new ScriptOp.Lua(file, "bump");
        _lua.Host.Run(op, new LuaCall(OpUse.Trigger));
        _lua.Host.Run(op, new LuaCall(OpUse.Trigger));
        Assert.Equal(["1\t1", "1\t1"], _lua.Printed);
    }

    [Fact]
    public void AHandlerCanBeAFieldOfTheTableItsFileReturns()
    {
        var file = _lua.File("""
            local M = {}
            function M.shown(e) print('shown', e.place) end
            return M
            """);
        Assert.True(_lua.Host.Run(new ScriptOp.Lua(file, "shown"), new LuaCall(OpUse.Trigger)).Completed);
        Assert.Equal(["shown\ttrigger"], _lua.Printed);
        var missing = _lua.Host.Run(new ScriptOp.Lua(file, "hidden"), new LuaCall(OpUse.Trigger));
        Assert.Contains("defines no function hidden", missing.Problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("while true do end")]
    [InlineData("for i = 1, 1e15 do end")]
    [InlineData("local function f() return f() end return f()")]
    [InlineData("while true do pcall(function() while true do end end) end")]
    [InlineData("while true do pcall(error, 'x') end")]
    [InlineData("return xpcall(function() error('x') end, function() while true do end end)")]
    [InlineData("local t = {} for i = 1, 100 do t[i] = i end table.sort(t, function(a, b) while true do end end)")]
    [InlineData("return string.gsub('aaa', 'a', function() while true do end end)")]
    [InlineData("local t = setmetatable({}, { __index = function() while true do end end }) return t.x")]
    [InlineData("return tostring(setmetatable({}, { __tostring = function() while true do end end }))")]
    [InlineData("local t = setmetatable({}, { __concat = function() while true do end end }) return t .. 'x'")]
    [InlineData("for w in string.gmatch(string.rep('a', 1000), 'a') do while true do end end")]
    // The patterns, which run in C#: backtracking and a quadratic search, each charged step by step.
    [InlineData("return string.find(string.rep('a', 40), string.rep('a*', 40) .. 'b')")]
    [InlineData("return string.find(string.rep('a', 300000), '.-b')")]
    [InlineData("return string.match(string.rep('a', 300000), '(.-)%1b')")]
    [InlineData("local s = string.rep('a', 100000) for i = 1, 1e9 do s:find('b', 1, true) end")]
    public void ARunawayIsStoppedByItsBudgetAndTheStateRunsOn(string body)
    {
        var result = _lua.Run(body);
        Assert.False(result.Completed);
        Assert.Contains("went over its budget of 1,000,000 instructions", result.Problem, StringComparison.Ordinal);
        Assert.StartsWith("t: t:", result.Problem, StringComparison.Ordinal);
        StillWorks();
    }

    [Theory]
    [InlineData("local function f() return 1 + f() end return f()")]
    [InlineData("local t t = setmetatable({}, { __index = function(s, k) return s[k] end }) return t.x")]
    [InlineData("local t t = setmetatable({}, { __tostring = function(s) return tostring(s) end }) return tostring(t)")]
    public void AStackOverflowIsAnErrorAndTheStateRunsOn(string body)
    {
        var result = _lua.Run(body);
        Assert.False(result.Completed);
        Assert.NotNull(result.Problem);
        StillWorks();
    }

    [Theory]
    [InlineData("return #string.rep('x', 2^30)", "rep: a result of")]
    [InlineData("return #string.rep('x', 1e8, 'yyyy')", "rep: a result of")]
    [InlineData("local t = {} local p = string.rep('x', 10000) for i = 1, 1000 do t[i] = p end return #table.concat(t)", "concat: the result is over the cap")]
    [InlineData("local s = string.rep('x', 100000) for i = 1, 20 do s = s:gsub('x', 'xxxx') end return #s", "gsub: the result is over the cap")]
    [InlineData("local s = string.rep('x', 500000) local t = {} for i = 1, 1e9 do t[1] = s:upper() end", "went over its budget")]
    [InlineData("local t = { string.rep('x', 500000), string.rep('y', 500000) } for i = 1, 1e9 do local u = table.concat(t) end", "went over its budget")]
    [InlineData("local s = string.rep('x', 400000) for i = 1, 1e9 do local u = string.format('%s%s', s, s) end", "went over its budget")]
    [InlineData("local t = {} local i = 0 while true do i = i + 1 t[i] = i end", "went over its budget")]
    public void AMemoryBombIsRefusedBeforeItsMade(string body, string why)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = _lua.Run(body);
        Assert.False(result.Completed);
        Assert.Contains(why, result.Problem, StringComparison.Ordinal);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 256L << 20, "It allocated far more than the caps allow.");
        StillWorks();
    }

    [Fact]
    public void ACallLeavesTheStatesStackAsItFoundItHoweverItEnds()
    {
        StillWorks();
        var state = _lua.Host.Sandbox!.State;
        var (stack, frames) = (state.Stack.Count, state.CallStackFrameCount);
        foreach (var body in new[]
        {
            "while true do end",
            "return string.gsub('aaa', 'a', function() while true do end end)",
            "local t = {} for i = 1, 100 do t[i] = i end table.sort(t, function(a, b) error('x') end)",
            "local function f() return 1 + f() end return f()",
            "error('plain')",
            "flag.set('aidyn:flag/3')",
            "return 1, 2, 3",
        })
        {
            for (var i = 0; i < 20; i++)
                _lua.Run(body);
            Assert.Equal((stack, frames), (state.Stack.Count, state.CallStackFrameCount));
        }
        StillWorks();
    }

    [Fact]
    public void AnErrorRaisedWithATableSaysSoWithoutWhereTheTableLives()
    {
        var result = _lua.Run("error(setmetatable({}, { __tostring = function() while true do end end }))");
        Assert.False(result.Completed);
        Assert.Contains("it raised a table as its error", result.Problem, StringComparison.Ordinal);
        StillWorks();
    }

    [Fact]
    public void AStoppedHandlerStopsOnTheSameInstructionEveryRun()
    {
        string Stop()
        {
            using var lua = new LuaTestHost();
            lua.Run("local i = 0 while true do i = i + 1 if i % 1000 == 0 then print(i) end end");
            return lua.Printed[^1];
        }
        var first = Stop();
        Assert.Equal(first, Stop());
        Assert.Equal(first, Stop());
    }

    [Fact]
    public void TostringNamesReferencesByTheOrderTheCallAskedForThem()
    {
        Assert.Equal("table: 1 table: 2 table: 1 function: 3 hi 1.5 nil true",
            _lua.Print("""
                local a, b = {}, {}
                print(tostring(a), tostring(b), tostring(a), tostring(print), tostring(setmetatable({}, { __tostring = function() return 'hi' end })),
                  tostring(1.5), tostring(nil), tostring(true))
                """).Replace('\t', ' '));
        // Each call counts afresh.
        Assert.Equal("table: 1", _lua.Print("print({})"));
    }

    [Fact]
    public void NumbersReadAndWriteTheSameUnderAnyLanguage()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            using var lua = new LuaTestHost();
            Assert.Equal("1.5 nil 1.5 3 0.1", lua.Print("print(1.5 .. '', tonumber('1,5'), tonumber('1.5'), 10 / 2 - 2, 0.1)").Replace('\t', ' '));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void PairsWalksATableInTheSameOrderInEveryState()
    {
        const string Walk = """
            local t = {}
            local names = { 'alaron', 'brenna', 'dougal', 'niesen', 'sholeh', 'donovan', 'rheda', 'keelin', 'abrecan', 'becan' }
            for i, n in ipairs(names) do t[n] = i end
            for i = 1, 200 do t['flag' .. i] = i end
            t.dougal = nil t.keelin = nil t.flag50 = nil
            t.zed = 99 t.dougal = 3
            t[1.5] = 'f' t[100] = 'n' t[-3] = 'neg' t[true] = 'b'
            local out = {}
            for k in pairs(t) do out[#out + 1] = tostring(k) end
            print(table.concat(out, ','))
            """;
        using var other = new LuaTestHost();
        Assert.Equal(_lua.Print(Walk), other.Print(Walk));
    }

    [Fact]
    public void MathRandomDrawsOnTheGamesStreamAndAFailedHandlerPutsItBack()
    {
        var expected = new Lcg();
        var rolls = Enumerable.Range(0, 5).Select(_ => expected.Range(1, 6).ToString(CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(string.Join("\t", rolls), _lua.Print("local r = {} for i = 1, 5 do r[i] = math.random(1, 6) end print(table.unpack(r))"));
        Assert.Equal(expected.Seed, _lua.Random.Seed);

        var failed = _lua.Run("for i = 1, 5 do math.random(6) end error('no')");
        Assert.False(failed.Completed);
        Assert.Equal(expected.Seed, _lua.Random.Seed);

        Assert.False(_lua.Run("return math.random(2.5)").Completed);
        Assert.False(_lua.Run("return math.random(6, 1)").Completed);
        var unit = _lua.Print("print(math.random())");
        Assert.InRange(double.Parse(unit, CultureInfo.InvariantCulture), 0, 1);
    }

    [Theory]
    [InlineData("math.sin(math.pi / 6)", 0.5)]
    [InlineData("math.cos(math.pi / 3)", 0.5)]
    [InlineData("math.tan(math.pi / 4)", 1)]
    [InlineData("math.asin(1)", Math.PI / 2)]
    [InlineData("math.acos(0)", Math.PI / 2)]
    [InlineData("math.atan(1)", Math.PI / 4)]
    [InlineData("math.atan2(1, -1)", 3 * Math.PI / 4)] // y before x, and the quadrant kept
    [InlineData("math.sinh(1)", 1.1752011936438014)]
    [InlineData("math.cosh(1)", 1.5430806348152437)]
    [InlineData("math.tanh(1)", 0.7615941559557649)]
    [InlineData("math.exp(1)", Math.E)]
    [InlineData("math.log(math.exp(2))", 2)]
    [InlineData("math.log(8, 2)", 3)]
    [InlineData("math.log(1000, 10)", 3)]
    [InlineData("math.pow(2, 0.5)", 1.4142135623730951)]
    public void TheMathFunctionsGiveLuasAnswers(string call, double expected) =>
        Assert.Equal(expected, double.Parse(_lua.Print($"print({call})"), CultureInfo.InvariantCulture), 1e-12);

    [Fact]
    public void AnErrorNamesTheFileAndTheLineAndTheStateRunsOn()
    {
        var result = _lua.Run("local t = nil\nreturn t.field");
        Assert.False(result.Completed);
        Assert.Matches(@"^t: t:f\d+\.lua probe: t/lua/f\d+\.lua:3: attempt to index", result.Problem!);
        Assert.EndsWith("; it changed nothing.", result.Problem, StringComparison.Ordinal);
        Assert.Contains(result.Problem!, _lua.Host.Problems);
        StillWorks();
    }

    [Fact]
    public void AFileThatDoesntCompileIsAProblemOfItsPlugin()
    {
        var file = _lua.File("function ok() return 1 end\n\nfunction broken( return 2 end\n");
        Assert.Contains("t/lua/", _lua.Set.Lua.Get(file).Problem, StringComparison.Ordinal);
        var result = _lua.Host.Run(new ScriptOp.Lua(file, "ok"), new LuaCall(OpUse.Trigger));
        Assert.False(result.Completed);
        Assert.StartsWith("t: ", result.Problem, StringComparison.Ordinal);
    }

    // ---- Patterns, as Lua 5.2 has them --------------------------------------------------------------------------------------

    [Theory]
    [InlineData("string.find('hello world', 'o w')", "5 7")]
    [InlineData("string.find('hello', 'l+')", "3 4")]
    [InlineData("string.find('a.b', '.', 1, true)", "2 2")]
    [InlineData("string.find('a.b', '%.')", "2 2")]
    [InlineData("string.find('abc', 'b', -1)", "nil")]
    [InlineData("string.find('abc', 'c', -1)", "3 3")]
    [InlineData("string.find('abc', '', 10)", "nil")]
    [InlineData("string.find('abc', '', 4)", "4 3")]
    [InlineData("string.find('key = val', '(%w+)%s*=%s*(%w+)')", "1 9 key val")]
    [InlineData("string.match('key = val', '(%w+)%s*=%s*(%w+)')", "key val")]
    [InlineData("string.match('hello', '()ll()')", "3 5")]
    [InlineData("string.match('  trim me  ', '^%s*(.-)%s*$')", "trim me")]
    [InlineData("string.match('x(a(b)c)y', '%b()')", "(a(b)c)")]
    [InlineData("string.match('say \"hi\" now', '([\"\\'])(.-)%1')", "\" hi")]
    [InlineData("string.match('2026-12-17', '(%d+)-(%d+)-(%d+)')", "2026 12 17")]
    [InlineData("string.match('hello', '^h')", "h")]
    [InlineData("string.match('hello', '^e')", "nil")]
    [InlineData("string.match('hello', 'o$')", "o")]
    [InlineData("string.match('a$b', '$b')", "$b")]
    [InlineData("string.match('_id9 x', '[%a_][%w_]*')", "_id9")]
    [InlineData("string.match('abc123', '[^%d]+')", "abc")]
    [InlineData("string.match('a-z', '[a%-z]+')", "a-z")]
    [InlineData("string.match(']x', '[]]')", "]")]
    [InlineData("string.match('caaat', 'ca-t')", "caaat")]
    [InlineData("string.match('ct', 'ca?t')", "ct")]
    [InlineData("string.match('été', '%a+')", "t")]
    [InlineData("string.gsub('hello world', 'o', '0')", "hell0 w0rld 2")]
    [InlineData("string.gsub('abc', '%w', '%0%0')", "aabbcc 3")]
    [InlineData("string.gsub('hello world', '(%w+)', '<%1>')", "<hello> <world> 2")]
    [InlineData("string.gsub('$name is $age', '%$(%w+)', { name = 'Maren', age = 60 })", "Maren is 60 2")]
    [InlineData("string.gsub('abc', '', '-')", "-a-b-c- 4")]
    [InlineData("string.gsub('aaa', '^a', 'b')", "baa 1")]
    [InlineData("string.gsub('abc', 'b', function(x) return nil end)", "abc 1")]
    [InlineData("string.gsub('abc', '%w', function(x) return x:upper() end, 2)", "ABc 2")]
    [InlineData("string.gsub('THE (quick) fox', '%f[%a]%a+', 'W')", "W (W) W 3")]
    [InlineData("string.gsub('100%', '%%', ' percent')", "100 percent 1")]
    [InlineData("('x=1'):match('(%w)=(%d)')", "x 1")]
    public void APatternMatchesAsLua52s(string call, string expected) =>
        Assert.Equal(expected, _lua.Print($"print({call})").Replace('\t', ' '));

    [Fact]
    public void GmatchWalksEachMatchAndItsCaptures()
    {
        Assert.Equal("one two three", _lua.Print("local t = {} for w in string.gmatch('one two three', '%a+') do t[#t + 1] = w end print(table.concat(t, ' '))"));
        Assert.Equal("a1 b2", _lua.Print("local t = {} for k, v in ('a=1, b=2'):gmatch('(%w+)=(%w+)') do t[#t + 1] = k .. v end print(table.concat(t, ' '))"));
        Assert.Equal("4", _lua.Print("local n = 0 for _ in ('abc'):gmatch('') do n = n + 1 end print(n)"));
    }

    [Theory]
    [InlineData("string.find('a', '%')", "malformed pattern (ends with '%')")]
    [InlineData("string.find('a', '[a')", "malformed pattern (missing ']')")]
    [InlineData("string.find('a', '(a')", "unfinished capture")]
    [InlineData("string.match('a', 'a)')", "invalid pattern capture")]
    [InlineData("string.find('a', '%1')", "invalid capture index %1")]
    [InlineData("string.gsub('a', 'a', '%2')", "invalid capture index %2")]
    [InlineData("string.gsub('a', 'a', '%x')", "invalid use of '%' in replacement string")]
    [InlineData("string.gsub('a', 'a', true)", "string/function/table expected")]
    public void AMalformedPatternIsAnError(string call, string message)
    {
        var result = _lua.Run($"return {call}");
        Assert.False(result.Completed);
        Assert.Contains(message, result.Problem, StringComparison.Ordinal);
    }
}
