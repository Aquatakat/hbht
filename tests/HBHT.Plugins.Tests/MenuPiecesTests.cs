using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;

namespace HBHT.Plugins.Tests;

/// <summary>Whole elements of a menu, with what's in them: copied, put elsewhere, called something else and taken out (docs/systems/editor.md#editing-a-menu-by-sight).</summary>
public sealed class MenuPiecesTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static JsonObject Menu() => JsonNode.Parse("""
        { "kind": "Conversation", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "box" }, "aidyn:menustyle/smaller": { "height": 360, "root": "box" }, "aidyn:menustyle/smallest": { "height": 480, "root": "other" } },
          "elements": {
            "box": { "at": [0.5, 1], "stack": "Column" },
            "line": { "parent": "box", "text": "{line}", "nonsense": 4 },
            "list": { "parent": "box", "order": 1, "stack": "Column", "rows": { "bind": "choices", "as": "choice" } },
            "choice": { "parent": "list", "x": 3, "text": "{choice.text}" },
            "choice2": { "parent": "list" },
            "other": { "x": { "bind": "speaking", "stops": [[0, 10], [1, 20]] }, "y": -1, "width": "50%", "height": 30, "padding": { "left": 1, "top": 2 }, "orbit": { "angle": 90, "radius": 4 }, "scale": 2 } } }
        """)!.AsObject();

    private static JsonObject Of(JsonObject menu, string name) => menu["elements"]![name]!.AsObject();

    [Fact]
    public void AnotherIsPutAfterItWithAllThatsInItUnderNamesOfTheirOwn()
    {
        var menu = Menu();
        Assert.Equal("list2", MenuPieces.Duplicate(menu, "list", 4));
        Assert.Equal(["box", "line", "list", "choice", "choice2", "other", "list2", "choice3", "choice4"], menu["elements"]!.AsObject().Select(e => e.Key));
        Assert.Equal(("box", "list2", "list2"), ((string?)Of(menu, "list2")["parent"], (string?)Of(menu, "choice3")["parent"], (string?)Of(menu, "choice4")["parent"]));
        // A stack places it, and what's in it is as it was. What can't be read comes along.
        Assert.Null(Of(menu, "list2")["x"]);
        Assert.Equal(3, (int)Of(menu, "choice3")["x"]!);
        Assert.Equal(4, (int)Of(menu, MenuPieces.Duplicate(menu, "line", 4))["nonsense"]!);
        // Anywhere else it's a little way off, where its place is its own to say.
        var other = Of(menu, MenuPieces.Duplicate(menu, "other", 4));
        Assert.Equal((3, "speaking"), ((int)other["y"]!, (string?)other["x"]!["bind"]));
    }

    [Fact]
    public void PastedInAMenuOfAnotherHeightItsAsLargeOnTheScreen()
    {
        var copy = MenuPieces.Copy(Menu(), "other", 240);
        var into = Menu();
        Assert.Equal("other2", MenuPieces.Paste(into, copy, null, 1080));
        var made = Of(into, "other2");
        Assert.Equal("""{"x":{"bind":"speaking","stops":[[0,45],[1,90]]},"y":-5,"width":"50%","height":135,"padding":{"left":5,"top":9},"orbit":{"angle":90,"radius":18},"scale":2}""", made.ToJsonString());
        // A line a unit wide is still one in a smaller menu.
        Assert.Equal(-1, (int)Of(into, MenuPieces.Paste(into, copy with { Height = 1080 }, null, 240))["y"]!);
        // In a stack it has no place of its own, but for one that goes by a value.
        var stacked = Of(into, MenuPieces.Paste(into, copy, "box", 240));
        Assert.Equal(("box", null, "speaking"), ((string?)stacked["parent"], stacked["y"], (string?)stacked["x"]!["bind"]));
        Assert.Throws<ModEditException>(() => MenuPieces.Paste(into, MenuPieces.Copy(into, "list", 240), "choice", 240));
        Assert.Throws<ModEditException>(() => MenuPieces.Paste(into, copy, "nothing", 240));
    }

    [Fact]
    public void AnotherNameIsWhatEverythingThatNamedItSays()
    {
        var menu = Menu();
        MenuPieces.Rename(menu, "box", "band");
        Assert.Equal(["band", "line", "list", "choice", "choice2", "other"], menu["elements"]!.AsObject().Select(e => e.Key));
        Assert.Equal(["band", "band", "other"], menu["styles"]!.AsObject().Select(s => (string?)s.Value!["root"]));
        Assert.Equal(["band", "band"], new[] { "line", "list" }.Select(n => (string?)Of(menu, n)["parent"]));
        foreach (var (to, why) in new[] { ("line", "already"), ("2nd", "starting with a letter"), ("a b", "letters"), ("", "letters") })
            Assert.Contains(why, Assert.Throws<ModEditException>(() => MenuPieces.Rename(menu, "band", to)).Message);
    }

    private const string Dial = """
        { "id": "mymod:menu/dial", "kind": "Part", "resolution": "Lines",
          "parameters": { "wide": { "kind": "Measure" }, "share": { "kind": "Measure" }, "says": { "kind": "Text" } }, "tracks": { "spin": { "stops": { "off": 0, "on": 9 } } },
          "elements": { "ring": { "stack": "Row", "slot": true, "width": { "bind": "wide" }, "opacity": { "bind": "share" } }, "needle": { "parent": "ring", "width": 9, "height": 9, "scene": { "of": "aidyn:scene/0x0001" } } } }
        """;

    /// <summary>What holds the part, by a part between them too, and goes by what's in it.</summary>
    private const string Round = """
        { "id": "mymod:menu/between", "kind": "Part", "resolution": "Lines", "elements": { "in": { "menu": "mymod:menu/dial", "with": { "wide": 5, "share": 1, "says": "" } } } },
        { "id": "mymod:menu/it", "kind": "Pause", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "all" } },
          "tracks": { "up": { "stops": { "away": 0, "there": 9 } } },
          "transitions": { "opening": { "moves": [{ "track": "up", "to": "there" }, { "track": "dial.spin", "to": "on" }, { "track": "far.in.spin", "to": "on" }] } },
          "elements": {
            "all": { "width": "100%", "height": "100%" },
            "dial": { "parent": "all", "width": 50, "menu": "mymod:menu/dial", "with": { "wide": 40, "share": 1, "says": "7" } },
            "far": { "parent": "all", "menu": "mymod:menu/between" },
            "edge": { "parent": "all", "clip": { "left": 3, "right": { "bind": "up", "stops": [[0, 6]], "toward": { "away": [[0, 8]] } }, "follow": { "left": "dial.needle.point", "right": "far.in.needle.point", "top": "own.point" } } },
            "own": { "parent": "edge", "width": 9, "height": 9, "scene": { "of": "aidyn:scene/0x0001" } } } }
        """;

    private ModSession Session()
    {
        _temp.Add(BasePlugin.Folder, null, ("base.json", "[]"));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
        var session = ModSession.New(_temp.Root, new PluginManifest("mymod", "My Mod", "1.0.0", ["aidyn"]));
        foreach (var json in JsonNode.Parse($"[{Dial}, {Round}]")!.AsArray())
            session.Edit("Add it", m => m.Set(RecordId.Parse((string)json!["id"]!), (JsonObject)json.DeepClone()));
        return session;
    }

    private static JsonObject It(ModSession session) => session.GetJson(RecordId.Parse("mymod:menu/it"))!;

    private static IEnumerable<string?> Tracks(JsonObject menu) => menu["transitions"]!["opening"]!["moves"]!.AsArray().Select(m => (string?)m!["track"]);

    [Fact]
    public void AnotherNameReachesTheEdgesAndTheTransitionsThatGoByWhatsInItHereAndInMenusThatHoldIt()
    {
        var session = Session();
        MenuEdits.Rename(new RecordForm(session, RecordId.Parse("mymod:menu/it")), "dial", "clock");
        var it = It(session);
        Assert.Equal(["up", "clock.spin", "far.in.spin"], Tracks(it));
        Assert.Equal("""{"left":"clock.needle.point","right":"far.in.needle.point","top":"own.point"}""", Of(it, "edge")["clip"]!["follow"]!.ToJsonString());

        MenuEdits.Rename(new RecordForm(session, RecordId.Parse("mymod:menu/dial")), "needle", "hand");
        Assert.Equal("""{"left":"clock.hand.point","right":"far.in.hand.point","top":"own.point"}""", Of(It(session), "edge")["clip"]!["follow"]!.ToJsonString());
        MenuEdits.Rename(new RecordForm(session, RecordId.Parse("mymod:menu/between")), "in", "within");
        Assert.Equal(["up", "clock.spin", "far.within.spin"], Tracks(It(session)));
        Assert.Equal("far.within.hand.point", (string?)Of(It(session), "edge")["clip"]!["follow"]!["right"]);
        // Each is one step.
        session.Undo();
        Assert.Equal(("far.in.hand.point", true), ((string?)Of(It(session), "edge")["clip"]!["follow"]!["right"], session.GetJson(RecordId.Parse("mymod:menu/between"))!["elements"]!["in"] is not null));
    }

    /// <summary>A menu's Lua and its ops keep the old name, as it may be something else's there, and where it still is is said.</summary>
    [Fact]
    public void WhereTheMenusLuaAndOpsStillSayTheOldNameIsSaid()
    {
        var session = Session();
        var board = RecordId.Parse("mymod:menu/board");
        session.Edit("Add it", m =>
        {
            m.Set(board, (JsonObject)JsonNode.Parse("""
                { "id": "mymod:menu/board", "kind": "Custom", "resolution": "Lines", "lua": { "file": "mymod:own.lua", "has": ["Tick"] }, "own": { "title": { "kind": "Text" } }, "values": { "words": { "kind": "Text" } },
                  "commands": { "title": { "do": [{ "op": "menu.set", "value": "words", "to": "title" }, { "op": "lua", "file": "mymod:does.lua", "handler": "title" }] } },
                  "styles": { "aidyn:menustyle/original": { "height": 240, "root": "title" } }, "elements": { "title": { } } }
                """)!);
            m.SetLua("own.lua", "function tick()\n  menu.set('title', 'a')\n  menu.set(\"titles\", 'b')\nend");
            m.SetLua("does.lua", "return { title = function() menu.set('words', \"title.a\") end }");
        });
        Assert.Equal(["commands.title.do[0].to", "mymod:own.lua on line 2", "mymod:does.lua on line 1"], MenuEdits.Rename(new RecordForm(session, board), "title", "heading"));
        Assert.Empty(MenuEdits.Rename(new RecordForm(session, board), "heading", "head"));
    }

    [Fact]
    public void ACopyGoesByItsOwnAndEveryLengthOfItIsAsManyTimesAsLarge()
    {
        var session = Session();
        var menu = It(session);
        // Beside what it was copied from, its edges go by the scene that came along, and by the others that didn't.
        Assert.Equal("edge2", MenuPieces.Duplicate(menu, "edge", 4, session.Plugins));
        Assert.Equal("""{"left":"dial.needle.point","right":"far.in.needle.point","top":"own2.point"}""", Of(menu, "edge2")["clip"]!["follow"]!.ToJsonString());
        MenuPieces.Paste(menu, MenuPieces.Copy(menu, "edge", 240), "all", 480, 0, session.Plugins);
        Assert.Equal("""{"left":6,"right":{"bind":"up","stops":[[0,12]],"toward":{"away":[[0,16]]}}}""", new JsonObject(Of(menu, "edge3")["clip"]!.AsObject().Where(c => c.Key != "follow").Select(c => KeyValuePair.Create(c.Key, c.Value?.DeepClone()))).ToJsonString());
        // A part is told how wide it is, but its share and its words are no lengths.
        MenuPieces.Paste(menu, MenuPieces.Copy(menu, "dial", 240), "all", 480, 0, session.Plugins);
        Assert.Equal(("""{"wide":80,"share":1,"says":"7"}""", 100), (Of(menu, "dial2")["with"]!.ToJsonString(), (int)Of(menu, "dial2")["width"]!));
        // What it has for each is as many times as much, whole or not, but a share is one of whatever it's in.
        var bars = JsonNode.Parse("""{ "kind": "TrekHud", "elements": { "bar": { "x": { "bind": "ally.number", "from": -10, "each": 28.5 }, "width": { "bind": "ally.health", "each": "100%" } } } }""")!.AsObject();
        MenuPieces.Paste(bars, MenuPieces.Copy(bars, "bar", 240), null, 360);
        Assert.Equal("""{"x":{"bind":"ally.number","from":-15,"each":42.75},"width":{"bind":"ally.health","each":"100%"}}""", Of(bars, "bar2").ToJsonString());
        // The rest of what's measured in units.
        var list = JsonNode.Parse("""{ "kind": "Popup", "elements": { "list": { "scroll": { "ticks": 8, "step": 14 }, "change": { "on": "page", "ticks": 15, "how": "Slide", "x": 160, "y": -1 } } } }""")!.AsObject();
        MenuPieces.Paste(list, MenuPieces.Copy(list, "list", 240), null, 480);
        Assert.Equal("""{"scroll":{"ticks":8,"step":28},"change":{"on":"page","ticks":15,"how":"Slide","x":320,"y":-2}}""", Of(list, "list2").ToJsonString());
    }

    [Fact]
    public void APartHasOneSlotAndWhatsPutInOneIsPlacedByItsStack()
    {
        var session = Session();
        var dial = session.GetJson(RecordId.Parse("mymod:menu/dial"))!;
        dial["elements"]!["inner"] = JsonNode.Parse("""{ "parent": "ring", "slot": true }""");
        Of(dial, "ring").Remove("slot");
        Assert.Null(Of(dial, MenuPieces.Duplicate(dial, "inner", 4))["slot"]);
        // A second layout, for another style, has its own.
        Assert.NotNull(Of(dial, MenuPieces.Duplicate(dial, "ring", 4))["parent"] ?? Of(dial, "inner3")["slot"]);
        var menu = It(session);
        MenuPieces.Paste(menu, MenuPieces.Copy(dial, "ring", 240), "all", 240, 0, session.Plugins);
        Assert.Equal(("ring", null), ((string?)Of(menu, "inner")["parent"], Of(menu, "inner")["slot"]));
        var made = Of(menu, MenuPieces.Paste(menu, new MenuCopy("words", 240, JsonNode.Parse("""{ "words": { "at": [1, 1], "x": 4 } }""")!.AsObject()), "dial", 240, 0, session.Plugins));
        Assert.Equal((null, null, "dial"), ((object?)made["at"], (object?)made["x"], (string?)made["parent"]));
        // In a list's row there's no 3D scene.
        Of(menu, "all")["rows"] = new JsonObject { ["bind"] = "tabs", ["as"] = "tab" };
        Assert.Contains("a 3D scene", Assert.Throws<ModEditException>(() => MenuPieces.Paste(menu, MenuPieces.Copy(menu, "own", 240), "dial", 240, 0, session.Plugins)).Message);
    }

    /// <summary>The first is the part's top, and the next goes in that, in no style.</summary>
    [Fact]
    public void WhatsAddedToAPartIsInWhatItHasAndMakesItNoStyle()
    {
        var session = Session();
        var form = new RecordForm(session, RecordId.Parse("mymod:menu/dial"));
        form.AddEntry(FieldPath.Root.Field("elements"), "more");
        var dial = session.GetJson(form.Record)!;
        Assert.Equal(("ring", null), ((string?)Of(dial, "more")["parent"], dial["styles"]));
    }

    [Fact]
    public void WhatsInItIsTakenOutWithItButNotWhatAStyleShows()
    {
        var menu = Menu();
        MenuPieces.TakeOut(menu, "list");
        Assert.Equal(["box", "line", "other"], menu["elements"]!.AsObject().Select(e => e.Key));
        Assert.Contains("root", Assert.Throws<ModEditException>(() => MenuPieces.TakeOut(menu, "box")).Message);
    }
}
