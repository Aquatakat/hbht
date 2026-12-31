using HBHT.Core.Controls;
using HBHT.Core.Lua;
using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.Menus.MenuWorld;

namespace HBHT.Core.Tests.Menus;

/// <summary>A menu's own Lua (docs/systems/menus.md#a-menus-lua): what it draws with, what it can ask for and when, what it can't reach, and what comes of one that goes wrong.</summary>
public sealed class MenuLuaTests(MenuWorld world, ITestOutputHelper output) : IClassFixture<MenuWorld>, IDisposable
{
    private readonly TempPlugins _temp = new();
    private readonly List<string> _said = [], _printed = [];
    private readonly List<(MenuKind, string, int)> _asked = [];

    public void Dispose() => _temp.Dispose();

    private const string Own = """
        "text": { "kind": "Text", "start": "a" }, "n": { "kind": "Number" }, "on": { "kind": "Flag" }, "face": { "kind": "Image" }, "wide": { "kind": "Measure", "start": 10 },
        "slide": { "kind": "Measure", "moves": true }, "rows": { "kind": "List", "row": { "name": "Text", "n": "Number" } }
        """;

    /// <summary>The conversation's menu with some Lua: a line of the menu's own text, as wide as it says, sliding, over a row for each of its own and each of the model's.</summary>
    private PluginSet With(string lua, string has, string own = Own, string presses = "")
    {
        var folder = _temp.Mod("m", $$"""
            [{ "patch": "aidyn:menu/conversation", "lua": { "file": "m:menu.lua", "has": [{{has}}]{{(presses.Length > 0 ? $", \"presses\": {{ {presses} }}" : "")}} }, "own": { {{own}} },
               "elements": { "a": null, "top": { "stack": "Column", "width": 200, "height": 200 },
                 "said": { "parent": "top", "text": "{{(own == Own ? "{text}" : "a")}}", "look": "aidyn:menulook/slow"{{(own == Own ? ", \"width\": { \"bind\": \"wide\" }, \"shift\": { \"x\": { \"bind\": \"slide\" } }, \"height\": 20" : "")}}{{(presses.Length > 0 ? ", \"press\": \"fold\"" : "")}} },
                 "choices": { "parent": "top", "order": 2, "stack": "Column", "rows": { "bind": "choices", "as": "c" } }, "choice": { "parent": "choices", "text": "{c.text}", "look": "aidyn:menulook/slow" }
                 {{(own == Own ? """, "mine": { "parent": "top", "order": 1, "stack": "Column", "rows": { "bind": "rows", "as": "r" } }, "row": { "parent": "mine", "text": "{r.name}", "look": "aidyn:menulook/slow" } """ : "")}} },
               "styles": { "aidyn:menustyle/original": { "root": "top" } } }]
            """);
        TempPlugins.Lua(folder, "menu.lua", lua);
        return PluginSet.Load([world.Folder, folder]);
    }

    private MenuRun Run(PluginSet set, TestModel model)
    {
        var prompts = new ButtonPrompts();
        (prompts.Ties.Ask, prompts.Ties.Warn, prompts.Ties.Print) = ((kind, command, number) => _asked.Add((kind, command, number)), _said.Add, _printed.Add);
        var run = new MenuRun(set, model, prompts: prompts);
        run.Update();
        return run;
    }

    private static void Step(MenuRun run, TestModel model, int ticks = 1)
    {
        for (var i = 0; i < ticks; i++)
        {
            model.Ticks++;
            run.Update();
        }
    }

    private static MenuPiece Said(MenuRun run) => run.Pieces.Single(p => p.Element == "said");

    [Fact]
    public void ItSetsWhatTheMenuShows()
    {
        var set = With("""
            local count = 0
            function opened() menu.set('text', 'ab') menu.set('wide', 60) menu.set('rows', { { name = 'a' }, { name = 'bb', n = 2 } }) menu.set('face', 'aidyn:image/0x0002') menu.set('on', true) end
            function tick()
              count = count + 1
              menu.set('slide', count)
              if count == 3 then
                menu.set('text', menu.get('line') .. #menu.get('choices') .. menu.get('choices')[2].text .. menu.get('choices', 1, 'number') .. menu.cursor('choices') .. menu.count('rows') .. menu.get('rows', 2, 'n'))
              end
            end
            """, """ "Opened", "Tick" """);
        Assert.True(set.Validate().IsClean, set.Validate().Describe());
        var model = new TestModel { Line = "c", Choices = ["d", "a"], CursorOn = 1 };
        var run = Run(set, model);
        Assert.Equal(["said", "row", "row", "choice", "choice"], run.Pieces.Select(p => p.Element));
        Assert.Equal((60, 2), (Said(run).Box.Right - Said(run).Box.Left, Said(run).Text!.Glyphs.Count));
        Assert.Empty(_said);
        Assert.Equal((RecordId?)Small, run.Told.Value("face"));
        // What moves has the menu drawn again and not laid out again.
        var layouts = run.Layouts;
        Step(run, model, 2);
        Assert.Equal((layouts, 2f), (run.Layouts, run.DrawnOf(0).Box.Left));
        Step(run, model);
        Assert.Equal((layouts + 1, "c2a1222"), (run.Layouts, run.Told.Value("text")));
        Assert.Empty(_said);

        // The menu that has come up anew has none of what it had.
        (model.Shown, model.ShownFrom, model.Version) = (false, model.Ticks, 2);
        Step(run, model);
        (model.Shown, model.ShownFrom, model.Version) = (true, model.Ticks, 3);
        Step(run, model);
        Assert.Equal(("ab", 1f), (run.Told.Value("text"), run.Told.Moving("slide")));
        Assert.Same(model, run.Model);
    }

    [Fact]
    public void ItAsksTheGameOnlyInAnswerToThePlayer()
    {
        var set = With("""
            local open = false
            function pressed(what)
              if what.press == 'pick' then menu.ask('accept') menu.set('text', what.values.text .. what.row) return end
              open = not open
              menu.set('on', open)
            end
            function pointed(what) menu.set('text', what and (what.press or what.list .. what.row) or 'none') end
            """, """ "Pressed", "Pointed" """, presses: """ "fold": { "label": "Folds it" }, "pick": { "takes": "Row", "list": "choices" } """);
        Assert.True(set.Validate().IsClean, set.Validate().Describe());
        var model = new TestModel { Line = "c", Choices = ["d", "a"] };
        var run = Run(set, model);
        var press = run.PressAt(2, 2)!.Value;
        Assert.Equal("fold", press.Command);
        Assert.True(run.TakePress(press));
        Assert.Equal((true, 0), (run.Told.Value("on"), _asked.Count));
        run.Point((2, 2));
        Assert.Equal("fold", run.Told.Value("text"));
        run.Point((2, 25));
        Assert.Equal("choices1", run.Told.Value("text"));
        run.Point(null);
        Assert.Equal("none", run.Told.Value("text"));
        Assert.True(run.TakePress(new MenuPress("choice", "pick", 1, "choices", 1)));
        Assert.Equal((MenuKind.Conversation, "accept", 0), Assert.Single(_asked));
        Assert.Equal("a2", run.Told.Value("text"));
        // The game's own, and a row that there isn't, aren't its.
        Assert.False(run.TakePress(new MenuPress("choice", "accept", 0, null, -1)));
        run.TakePress(new MenuPress("choice", "pick", 7, "choices", 7));
        Assert.Single(_asked);
        Assert.Empty(_said);
    }

    [Theory]
    [InlineData("function tick() while true do end end", "tick: it went over its budget of 100,000 instructions")]
    [InlineData("function tick() error('no') end", "menu.lua:1: no")]
    [InlineData("function tick() error({}) end", "raised a table")]
    [InlineData("function tick() pcall(function() while true do end end) end", "it went over its budget")]
    [InlineData("local kept = {} function tick() for i = 1, 5000 do kept[#kept + 1] = i end end", "keeps more than 200,000 values")]
    [InlineData("kept = '' function tick() local s = string.rep('x', 200000) kept = { kept, s .. menu.ticks() } end", "keeps more than 200,000 values")]
    [InlineData("function tick() menu.ask('accept') end", "menu.ask is only for pressed and pointed")]
    [InlineData("function tick() menu.set('line', 'x') end", "line is the game's to say")]
    [InlineData("function tick() menu.set('wode', 1) end", "Did you mean wide?")]
    [InlineData("function tick() menu.set('n', 1.5) end", "n is a whole number, got number 1.5")]
    [InlineData("function tick() menu.set('wide', 0/0) end", "wide is a number, got number")]
    [InlineData("function tick() menu.set('face', 'aidyn:image/0x0777') end", "there's none called")]
    [InlineData("function tick() menu.set('text', string.rep('x', 5000)) end", "4000 is the most")]
    [InlineData("function tick() menu.set('rows', { { nome = 'a' } }) end", "Row 1 of rows has \"nome\"")]
    [InlineData("function tick() local r = {} for i = 1, 2000 do r[i] = {} end menu.set('rows', r) end", "1000 is the most")]
    [InlineData("function tick() menu.get('nothing') end", "knows nothing called")]
    [InlineData("function tick() menu.get('choices', 9, 'text') end", "choices has no row 9")]
    [InlineData("function tick() flag.set('aidyn:flag/2') end", "flag")]
    [InlineData("function tock() end", "it has no function tick")]
    [InlineData("while true do end", "it went over its budget of 1,000,000")]
    [InlineData("error('at once')", "at once")]
    public void OneThatGoesWrongStopsAndItsMenuGoesOn(string lua, string why)
    {
        var model = new TestModel { Choices = ["a"] };
        var run = Run(With(lua, "\"Tick\""), model);
        Step(run, model, 400);
        var said = Assert.Single(_said);
        output.WriteLine(said);
        Assert.Contains(why, said, StringComparison.Ordinal);
        Assert.Equal(said, run.LuaProblem);
        // Everything it shows is there, the model's among it, and goes on.
        model.Choices = ["a", "b"];
        model.Version++;
        Step(run, model);
        Assert.Equal(2, run.Pieces.Count(p => p.Element == "choice"));
        Assert.Single(_said);
    }

    [Fact]
    public void ATickThatChangesNothingAllocatesNextToNothing()
    {
        var model = new TestModel { Line = "c", Choices = ["d", "a"] };
        var run = Run(With("""
            local last
            function tick()
              local line, on = menu.get('line'), menu.cursor('choices') == 1
              if line ~= last then last = line end
              menu.set('text', line)
              menu.set('on', on)
              menu.set('n', menu.count('choices'))
              menu.set('slide', math.sin(menu.ticks() / 10))
            end
            """, "\"Tick\""), model);
        Step(run, model, 200);
        Assert.Empty(_said);
        var (before, layouts) = (GC.GetAllocatedBytesForCurrentThread(), run.Layouts);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Step(run, model, 600);
        var each = (GC.GetAllocatedBytesForCurrentThread() - before) / 600;
        output.WriteLine($"{each} bytes and {watch.Elapsed.TotalMicroseconds / 600:0.0} µs a tick");
        Assert.True(each < 1500, $"{each} bytes, {watch.Elapsed.TotalMicroseconds / 600:0.0} µs");
        Assert.Equal(layouts, run.Layouts);
    }

    /// <summary>All that a menu's Lua can reach. Something added here is a choice: none of it is to change the game, tell the time by anything but the menu's ticks, or touch a file.</summary>
    [Fact]
    public void WhatItCanReach()
    {
        var model = new TestModel();
        Run(With("""
            function opened()
              local names = {}
              for name, value in pairs(getmetatable('') == false and {} or {}) do names[#names + 1] = name end
              for _, name in ipairs({ 'io', 'os', 'require', 'load', 'loadstring', 'dofile', 'loadfile', 'debug', 'package', 'coroutine', 'collectgarbage', '_G', 'flag', 'party', 'character', 'message', 'world', 'battle' }) do
                if _ENV[name] ~= nil then print(name) end
              end
              for name in pairs(menu) do names[#names + 1] = name end
              table.sort(names)
              print(table.concat(names, ' '))
            end
            """, "\"Opened\""), model);
        Assert.Empty(_said);
        Assert.Equal(["ask count cursor get set ticks"], _printed);
        var set = With("function opened() end", "\"Opened\"");
        var own = (OwnModel)new MenuRun(set, model).Told;
        Assert.Equal([.. new[] { "ask", "count", "cursor", "get", "set", "ticks" }.Select(f => $"menu.{f}"),
            "assert", "error", "getmetatable", "ipairs", "next", "pairs", "pcall", "print", "rawequal", "rawget", "rawlen", "rawset", "select", "setmetatable", "tonumber", "tostring", "type", "xpcall", "_VERSION",
            .. new[] { "byte", "char", "find", "format", "gmatch", "gsub", "len", "lower", "match", "rep", "reverse", "sub", "upper" }.Select(f => $"string.{f}"),
            .. new[] { "concat", "insert", "pack", "remove", "sort", "unpack" }.Select(f => $"table.{f}"),
            .. new[] { "abs", "acos", "asin", "atan", "atan2", "ceil", "cos", "cosh", "deg", "exp", "floor", "fmod", "frexp", "huge", "ldexp", "log", "max", "min", "modf", "pi", "pow", "rad", "random", "sin", "sinh", "sqrt", "tan", "tanh" }.Select(f => $"math.{f}"),
            .. new[] { "arshift", "band", "bnot", "bor", "btest", "bxor", "extract", "lrotate", "lshift", "replace", "rrotate", "rshift" }.Select(f => $"bit32.{f}")],
            own.Lua!.Names().Order(StringComparer.Ordinal).OrderBy(n => n.Split('.')[0] switch { "menu" => 0, "string" => 2, "table" => 3, "math" => 4, "bit32" => 5, _ => 1 }).ThenBy(n => n == "_VERSION"));
    }

    [Theory]
    [InlineData("\"Tick\"", "\"line\": { \"kind\": \"Text\" }", "", "own.line")]
    [InlineData("\"Tick\"", "\"x\": { \"kind\": \"Number\", \"moves\": true }", "", "Only a Measure can change at every tick")]
    [InlineData("\"Tick\"", "\"x\": { \"kind\": \"List\", \"row\": { \"a\": \"Text\" }, \"cursor\": true }", "", "has no cursor")]
    [InlineData("", "\"x\": { \"kind\": \"Text\" }", "", "says which functions the file has")]
    [InlineData("\"Tick\", \"Tick\"", "\"x\": { \"kind\": \"Text\" }", "", "is there twice")]
    [InlineData("\"Tick\"", "\"x\": { \"kind\": \"Text\" }", "\"fold\": {}", "add Pressed to that")]
    [InlineData("\"Pressed\"", "\"x\": { \"kind\": \"Text\" }", "\"fold\": {}, \"accept\": {}", "is something the game does already")]
    [InlineData("\"Pressed\"", "\"x\": { \"kind\": \"Text\" }", "\"fold\": { \"button\": \"Details\" }", "only for a pointer")]
    [InlineData("\"Pressed\"", "\"x\": { \"kind\": \"Text\" }", "\"fold\": { \"takes\": \"Row\", \"list\": \"chices\" }", "Did you mean choices?")]
    public void WhatsWrongWithItsRecordIsSaid(string has, string own, string presses, string why) =>
        Assert.Contains(why, With("function tick() end function pressed() end", has, own, presses).Validate().Describe(), StringComparison.Ordinal);
}
