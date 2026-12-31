using HBHT.Core.Lua;
using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests.Menus;

/// <summary>Writing a menu's own Lua, and a handler of its commands' (docs/systems/editor.md#lua): what's offered, what's said to be wrong, and what each has to call.</summary>
public sealed class MenuLuaWritingTests : IDisposable
{
    private static readonly RecordId Own = RecordId.Parse("m:lua/own.lua"), Handlers = RecordId.Parse("m:lua/does.lua"), Board = RecordId.Parse("m:menu/board"), Plain = RecordId.Parse("m:menu/plain");

    private readonly MenuWorld _world = new();
    private readonly ModSession _session;

    public MenuLuaWritingTests()
    {
        var mod = Path.Combine(Path.GetDirectoryName(_world.Folder)!, "m");
        Directory.CreateDirectory(mod);
        File.WriteAllText(Path.Combine(mod, "plugin.json"), TempPlugins.Manifest("m", "aidyn"));
        Directory.CreateDirectory(Path.Combine(mod, "records"));
        File.WriteAllText(Path.Combine(mod, "records", "m.json"), """
            [{ "id": "m:flag/met", "label": "Met" }, { "id": "m:setting/hints", "name": "Hints" },
             { "id": "m:menu/board", "kind": "Custom", "resolution": "Lines", "lua": { "file": "m:own.lua", "has": ["Tick", "Pressed"], "presses": { "fold": { } } }, "own": { "words": { "kind": "Text" } },
               "values": { "title": { "kind": "Text", "start": "a" }, "left": { "kind": "Number" }, "jobs": { "kind": "List", "cursor": true, "row": { "name": "Text" }, "rows": [{ "name": "a" }] } },
               "commands": { "take": { "takes": "Row", "list": "jobs", "do": [{ "op": "lua", "file": "m:does.lua", "handler": "take" }, { "op": "message.show", "text": "Taken" }] } },
               "styles": { "aidyn:menustyle/original": { "height": 240, "root": "a" } }, "elements": { "a": { "text": "{words}{title}", "look": "aidyn:menulook/slow", "visible": { "bind": "flag.m:met" } } } },
             { "id": "m:menu/plain", "label": "The plain one", "kind": "Custom", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "a" } }, "elements": { "a": { } } }]
            """);
        TempPlugins.Lua(mod, "own.lua", "function tick() if menu.get('setting.m:hints') then menu.set('words', 'a') end end function pressed(what) end");
        TempPlugins.Lua(mod, "does.lua", "function take(e) menu.set('title', e.values.name .. e.row .. e.command) end");
        _session = ModSession.Open(Path.GetDirectoryName(_world.Folder)!, "m");
    }

    public void Dispose() => _world.Dispose();

    private IReadOnlyList<string> Offered(RecordId file, string text)
    {
        var at = text.IndexOf('|', StringComparison.Ordinal);
        return [.. (new LuaWriter(_session.Catalog, file).At(text.Remove(at, 1), at)?.Items ?? []).Select(i => i.Shown)];
    }

    private IReadOnlyList<string> Wrong(RecordId file, string text) => [.. LuaCheck.Of(_session.Catalog, file, text).Mistakes.Select(m => m.Message)];

    [Fact]
    public void WhatItHasToCallIsItsMenus()
    {
        Assert.Empty(LuaCheck.OfMod(_session));
        Assert.Empty(_session.CheckRest().Report.All);
        Assert.Equal(["get(name, [row], [value])", "count(list)", "cursor(list)", "set(name, value)", "ask(command, [row])", "ticks()"], Offered(Own, "function tick()\n menu.|\nend"));
        Assert.Contains("open(menu, [values])", Offered(Handlers, "function take(e)\n menu.|\nend"));
        Assert.Empty(Offered(Own, "function tick()\n x = flag.|\nend"));
        Assert.Equal(["words"], Offered(Own, "function tick()\n menu.set('|')\nend"));
        Assert.Equal(["jobs", "party"], Offered(Own, "function tick()\n menu.count('|')\nend"));
        Assert.Contains("take", Offered(Own, "function pressed(what)\n menu.ask('t|')\nend"));
        Assert.Equal(["press", "row", "values", "share"], Offered(Own, "function pressed(what)\n x = what.|\nend"));
        Assert.Contains("values", Offered(Handlers, "function take(e)\n x = e.v|\nend"));
    }

    /// <summary>The functions that are described are those that a menu's Lua has.</summary>
    [Fact]
    public void EverythingItCanCallIsDescribed()
    {
        var run = new MenuRun(_session.Plugins, MenuSituations.Of(MenuKind.Custom)[0].MakeOf(_session.Plugins, _session.Plugins.Get<MenuRecord>(Board)), _session.Plugins.Get<MenuRecord>(Board));
        run.Update();
        Assert.Null(run.LuaProblem);
        Assert.Equal(((OwnModel)run.Told).Lua!.Names().Order(StringComparer.Ordinal), LuaKnown.Menus.All.Select(f => f.FullName).Order(StringComparer.Ordinal));
        Assert.All(LuaKnown.Menus.AllTables, t => Assert.NotEmpty(LuaKnown.Menus.About(t)));
    }

    [Theory]
    [InlineData("function tick() menu.set('title', 'b') end function pressed() end", "title is the game's to say")]
    [InlineData("function tick() menu.set('word', 'b') end function pressed() end", "no value called “word”. Did you mean words?")]
    [InlineData("function tick() end function pressed() menu.ask('tak') end", "no command called “tak”")]
    [InlineData("function tick() x = menu.count('title') end function pressed() end", "no list called “title”")]
    [InlineData("function tick() x = menu.get('setting.m:hint') end function pressed() end", "no value called")]
    [InlineData("function tick() flag.set('m:flag/met') end function pressed() end", "can't touch the game")]
    [InlineData("function tick() x = os.clock() end function pressed() end", "no clock but menu.ticks()")]
    [InlineData("function tick() end function pressed() end function opened() end", "doesn't say in its lua that this has Opened")]
    public void WhatWouldGoWrongIsSaid(string text, string says) => Assert.Contains(Wrong(Own, text), m => m.Contains(says, StringComparison.Ordinal));

    [Fact]
    public void OneFileIsntBoth()
    {
        _session.SetJson(Plain, """{ "id": "m:menu/plain", "kind": "Custom", "resolution": "Lines", "opens": [{ "op": "lua", "file": "m:own.lua", "handler": "tick" }], "styles": { "aidyn:menustyle/original": { "height": 240, "root": "a" } }, "elements": { "a": { } } }""");
        Assert.Contains(LuaCheck.OfMod(_session), p => p.Message.Contains("files of their own"));
    }

    /// <summary>A menu that has none is given a file with what it says it has in it, as one step.</summary>
    [Fact]
    public void AMenuIsGivenAFile()
    {
        var file = MenuLuaUses.Begin(_session, Plain);
        Assert.Equal("m:lua/plain.lua", file.ToString());
        Assert.Equal(Plain, Assert.Single(MenuLuaUses.Of(_session.Catalog, file)).Id);
        Assert.Empty(LuaCheck.OfMod(_session));
        Assert.Empty(_session.CheckRest().Report.All);
        Assert.Throws<ModEditException>(() => MenuLuaUses.Begin(_session, Plain));
        _session.Undo();
        Assert.Null(_session.Catalog.Find(file));
        // A file that's called something else is named so by its menu.
        LuaEdits.Rename(_session, Own, "other.lua");
        Assert.Equal("m:other.lua", _session.Plugins.Get<MenuRecord>(Board).Lua!.File);
    }

    /// <summary>A flag or a setting that's called something else is so in the menus that go by it, and in their Lua, and each says what names it.</summary>
    [Fact]
    public void AMenuFollowsWhatItNames()
    {
        Assert.Contains(_session.Catalog.ReferencesTo(RecordId.Parse("m:flag/met")), r => r.From == Board && r.Path == "elements.a.visible.bind");
        new RecordRename(_session, RecordId.Parse("m:flag/met")).Do("known");
        new RecordRename(_session, RecordId.Parse("m:setting/hints")).Do("helps");
        Assert.Equal("flag.m:known", _session.Plugins.Get<MenuRecord>(Board).Elements["a"].Visible!.Bind);
        Assert.Contains("setting.m:helps", _session.Plugins.Lua.SourceOf(Own));
        Assert.Empty(_session.CheckRest().Report.All);
        Assert.Empty(LuaCheck.OfMod(_session));
    }

    [Fact]
    public void WhatACommandWouldDoIsSaid()
    {
        var menu = _session.Plugins.Get<MenuRecord>(Board);
        Assert.Equal("It asks the game for take with row 2 of jobs, which would do this: Call take in m:does.lua; Show a message (Taken).", MenuMadeUp.WordsOf(menu, "take", 1));
        Assert.Contains("close", MenuMadeUp.WordsOf(menu, MenuModels.Close, 0));
        var there = MenuMadeUp.Of(_session.Plugins, menu).Select(v => v.Name).ToList();
        Assert.Equal(["title", "left", "flag.m:met", "setting.m:hints"], there.Take(4));
        Assert.Contains("gold", there.Skip(4));
    }
}
