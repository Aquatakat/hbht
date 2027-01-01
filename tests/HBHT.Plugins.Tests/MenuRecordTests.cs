using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>Menus and their looks as records (docs/systems/menus.md): two mods in one menu, what's refused and in what words, and the form.</summary>
public sealed class MenuRecordTests : IDisposable
{
    private static readonly string Records = $$$"""
        [{ "id": "aidyn:font/0", "sheet": { "image": "aidyn:image/0x001C", "rows": 1, "columns": 1, "cellWidth": 4, "cellHeight": 4, "widths": [4], "glyphs": { "a": 0 } } },
         { "id": "aidyn:menulook/conversation_line", "color": [200, 200, 200, 255] }, { "id": "aidyn:menulook/conversation_box", "box": { "fill": [0, 0, 0, 136] } },
         { "id": "aidyn:menustyle/original", "name": "Original", "lines": 240, "order": 1 },
         { "id": "aidyn:menu/conversation", "kind": "Conversation", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "box" } }, "elements": {
            "box": { "at": [0.5, 1], "width": 288, "stack": "Column", "look": "aidyn:menulook/conversation_box" },
            "line": { "parent": "box", "text": "{line}", "wrap": true, "width": "fill", "look": "aidyn:menulook/conversation_line" },
            "choices": { "parent": "box", "order": 1, "stack": "Column", "width": "fill", "rows": { "bind": "choices", "as": "choice" } },
            "choice": { "parent": "choices", "text": "{choice.text}", "look": "aidyn:menulook/conversation_line" } } },
         { "id": "aidyn:menu/trek_hud", "kind": "TrekHud", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "hud" } }, "elements": {
            "hud": { "width": "100%", "height": "100%" }, "party": { "parent": "hud", "stack": "Row", "rows": { "bind": "party", "as": "member" } },
            "face": { "parent": "party", "image": { "bind": "member.portrait" } }, "needle": { "parent": "hud", "image": "aidyn:image/0x0001" }, "map": { "parent": "hud", "width": 50, "height": 50, "map": {} } } },
         {{{SmallMenus.Records(MenuKind.Conversation, MenuKind.TrekHud)}}},
         { "id": "aidyn:game/0", "help": "aidyn:script/0x0001", "mainFont": "aidyn:font/0", "slimFont": "aidyn:font/0", "menus": {{{SmallMenus.Named}}},
           "memory": { "slots": 19, "lines": 10, "checks": 10, "opened": 10, "beaten": 3, "putOut": 16 } },
         { "id": "aidyn:script/0x0001", "number": 1, "mode": "Conversation", "nodes": [{ "index": 0, "kind": "Line" }] }]
        """;

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private string? _base;

    private string Base()
    {
        if (_base is not null)
            return _base;
        _base = _temp.Add(BasePlugin.Folder, null, ("a.json", Records));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
        foreach (var (id, size) in new[] { ("0x001C", 4), ("0x0001", 30) })
        {
            var path = Path.Combine(_base, "assets", "aidyn", "image", id + ".png");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, TestArt.Png(size, size, 0xFFFFFFFF));
        }
        return _base;
    }

    private static readonly RecordId Conversation = RecordId.Named(RecordTypes.Menu, "conversation"), Line = RecordId.Named(RecordTypes.MenuLook, "conversation_line");

    private PluginSet With(params string[] mods) => PluginSet.Load([Base(), .. mods.Select((m, i) => _temp.Mod($"mod{(char)('a' + i)}", m))]);

    private static string Patch(string elements) => $$"""{ "patch": "aidyn:menu/conversation", "elements": {{elements}} }""";

    // ---- Merging -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void TwoModsThatChangeOneElementsFieldsBothHoldAndDontConflict()
    {
        var set = With(Patch("""{ "box": { "y": -20 } }"""), Patch("""{ "box": { "width": 300 }, "name": { "parent": "box", "text": "{speaker.name}", "look": "aidyn:menulook/conversation_line" } }"""));
        Assert.Empty(set.Conflicts);
        Assert.Empty(set.ValidateHeld().Problems);
        var menu = set.Get<MenuRecord>(Conversation);
        Assert.Equal((-20, MenuSize.Pixels(300), MenuStack.Column), (menu.Elements["box"].Y, menu.Elements["box"].Width!.Value, menu.Elements["box"].Stack!.Value));
        Assert.Equal(5, menu.Elements.Count);
        Assert.Equal(["aidyn", "modb"], set.Setters(Conversation, "elements.box.width"));
    }

    [Fact]
    public void TwoModsThatChangeOneFieldConflictByItsPath()
    {
        var conflict = Assert.Single(With(Patch("""{ "box": { "y": -20, "x": 1 } }"""), Patch("""{ "box": { "y": -30, "width": 300 } }""")).Conflicts);
        Assert.Equal((Conversation, "elements.box.y"), (conflict.Record, conflict.Path));
        Assert.Equal(["moda", "modb"], conflict.Plugins);
    }

    [Fact]
    public void AnElementIsTakenOutByNull()
    {
        var set = With(Patch("""{ "choice": null, "choices": null }"""));
        Assert.Empty(set.ValidateHeld().Problems);
        Assert.Equal(["box", "line"], set.Get<MenuRecord>(Conversation).Elements.Keys.Order());
    }

    [Fact]
    public void TheWritersPatchIsTheChangeAlone()
    {
        Base();
        var session = ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"]));
        session.Edit("Move it", mod => mod.Change(Conversation, json => json["elements"]!["box"]!["y"] = -30));
        var change = Assert.Single(Assert.Single(session.Changes).Fields);
        Assert.Equal(("elements.box.y", "-30"), (change.Path, change.Now!.ToJsonString()));
        session.Edit("Put it back", mod => mod.Change(Conversation, json => json["elements"]!["box"]!.AsObject().Remove("y")));
        Assert.Empty(session.Changes);
    }

    // ---- What's refused ------------------------------------------------------------------------------------------------------

    public static TheoryData<string, string, string> Broken => new()
    {
        { """{ "line": { "parent": "bxo" } }""", "line.parent", "line is in \"bxo\", and the menu has no element called that." },
        { """{ "box": { "parent": "box" } }""", "box.parent", "box can't be in itself." },
        { """{ "my box": {} }""", "my box", "\"my box\" can't be an element's name: it's letters, digits and _, starting with a letter." },
        { """{ "line": { "at": [0, 1] } }""", "line.at", "box is a stack, which places what's in it one after another, so line has no at of its own: box's align places them all, and x and y move this one." },
        { """{ "box": { "at": [160, 1] } }""", "box.at", "box's at is a share of the way across and down, each from 0 to 1, such as [0.5, 1] for the middle of the bottom. x and y are the pixels." },
        { """{ "box": { "x": 5000 } }""", "box.x", "box's x is at most 4096 pixels either way." },
        { """{ "box": { "padding": { "left": -1 } } }""", "box.padding.left", "box's padding.left can't be below 0. A margin can." },
        { """{ "box": { "width": "150%" } }""", "box.width", "box's width is a share of its parent, from \"0%\" to \"100%\"." },
        { """{ "box": { "minWidth": 50, "maxWidth": 40 } }""", "box.maxWidth", "box's maxWidth, 40, is less than its minWidth, 50." },
        { """{ "line": { "height": "50%" } }""", "line.height", "line's height is \"50%\" of box, and box is as tall as what's in it, so neither can be worked out. Give box a height, or line a number or \"content\"." },
        { """{ "choice": { "height": "fill" } }""", "choice.height", "choice's height is \"fill\" of a row of choices's, and a row is as tall as what's in it. Give choice a number, or \"content\"." },
        { """{ "line": { "gap": 4 } }""", "line.gap", "line isn't a stack, so it has no gap: give it a stack, Row or Column." },
        { """{ "line": { "align": [0, 1] } }""", "line.align", "line isn't a stack, so it lines nothing up: give it a stack, Row or Column, or what's in it an at." },
        { """{ "choices": { "rows": { "bind": "choice" } } }""", "choices.rows.bind", "The conversation box has no list called \"choice\". Did you mean choices?" },
        { """{ "choices": { "rows": { "as": "speaker" } } }""", "choices.rows.as", "\"speaker\" already means something in the conversation box, so a row can't be called that." },
        { """{ "more": { "parent": "choice", "stack": "Row", "rows": { "bind": "choices", "as": "c" } } }""", "more.rows", "more is in a row of choices's, and a list can't be in another's row." },
        { """{ "line": { "visible": { "bind": "speeking" } } }""", "line.visible.bind", "line goes by \"speeking\", and the conversation box knows nothing called that. There's line, speaking, speaker.name, speaker.portrait, choices." },
        { """{ "line": { "visible": { "bind": "choice.text" } } }""", "line.visible.bind", "line goes by choice.text, which is a row's: only what's in the element that draws choices has it." },
        { """{ "line": { "opacity": 2 } }""", "line.opacity", "line's opacity is from 0, for nothing of it, to 1." },
        { """{ "box": { "image": { "bind": "line" } } }""", "box.image.bind", "line isn't a picture, so box's image can't be it. There's speaker.portrait." },
        { """{ "line": { "text": "{lin}" } }""", "line.text", "line goes by \"lin\", and the conversation box knows nothing called that. There's line, speaker.name." },
        { """{ "line": { "text": "{speaker.portrait}" } }""", "line.text", "{speaker.portrait} is a picture, which goes in image, not text." },
        { """{ "line": { "text": "{line" } }""", "line.text", "A { has no } after it. Braces go round the name of something the menu knows, such as {line}." },
        { """{ "line": { "look": null } }""", "line.look", "line has text, so it needs a look with a color to draw it in." },
        { """{ "line": { "look": "aidyn:menulook/conversation_box" } }""", "line.look", "line has text, and aidyn:menulook/conversation_box has no color to draw it in." },
        { """{ "choices": { "rows": { "as": "choices" } } }""", "choices.rows.as", "\"choices\" is a list of the conversation box's, so a row can't be called that." },
        { """{ "line": { "scroll": {} } }""", "line.scroll", "line draws no list's rows, so there's nothing to scroll: put scroll on the element that has rows." },
        { """{ "choices": { "width": 50, "scroll": { "ticks": 5 } } }""", "choices.scroll", "choices is as tall as its rows, so none is ever out of sight: give it a height or a maxHeight." },
        { """{ "choices": { "width": 50, "height": 50, "stack": "Row", "scroll": {} } }""", "choices.scroll", "choices puts its rows side by side, and only a list with one row under another scrolls: make its stack Column." },
        { """{ "choices": { "width": null, "maxHeight": 50, "scroll": {} } }""", "choices.scroll", "choices is as wide as its rows, and those out of sight aren't there to go by: give it a width, such as \"fill\"." },
        { """{ "choices": { "width": 50, "maxHeight": 50, "scroll": { "ticks": -1 } } }""", "choices.scroll.ticks", "choices takes from 0 to 3600 ticks to scroll, and there are 60 in a second." },
        { """{ "choices": { "width": 50, "maxHeight": 50, "scroll": { "step": 0 } } }""", "choices.scroll.step", "choices stops at every so many units, from 1 to 4096." },
        { """{ "choices": { "width": 50, "maxHeight": 50, "scroll": { "pace": 6 } } }""", "choices.scroll.pace", "choices has a cursor, and choices follows it, in so many ticks: a pace is for a list with none, which up and down scroll freely. Give it ticks." },
        { """{ "line": { "change": { "on": "lin", "ticks": 5 } } }""", "line.change.on", "line goes by \"lin\", and the conversation box knows nothing called that. There's line, speaking, speaker.name, speaker.portrait, choices." },
        { """{ "line": { "change": { "on": [], "ticks": 5 } } }""", "line.change.on", "line changes for from 1 to 16 values, and this names 0." },
        { """{ "line": { "change": { "on": ["line", "choices"], "ticks": 0 } } }""", "line.change.ticks", "line takes more than 0 ticks to change, and at most 3600. There are 60 in a second." },
        { """{ "line": { "change": { "on": "line", "ticks": { "bind": "speaking", "stops": [[0, 5], [1, 0]] } } } }""", "line.change.ticks.stops", "Stop 2 of line's change.ticks is out of range: it's more than 0 ticks, and at most 3600." },
        { """{ "line": { "change": { "on": "line", "ticks": 5, "how": "Slide" } } }""", "line.change.how", "line slides, so it needs to know how far: give its change an x, a y or both." },
        { """{ "line": { "change": { "on": "line", "ticks": 5, "x": 50 } } }""", "line.change.how", "line fades where it is, so its change's x and y do nothing: take them out, or have it Slide." },
        { """{ "line": { "press": "acept" } }""", "line.press", "line asks for \"acept\", and the conversation box can't ask for that. Did you mean accept?" },
        { """{ "line": { "ellipsis": true } }""", "line.ellipsis", "line's text goes on under itself (wrap) or is cut short (ellipsis), not both." },
    };

    [Theory]
    [MemberData(nameof(Broken))]
    public void AProblemNamesTheElementAndSaysWhatToWrite(string elements, string path, string message)
    {
        // What goes by a row's name is wrong too once that is.
        var problem = With(Patch(elements)).ValidateHeld().Problems.Where(p => !p.Path.StartsWith("elements.choice.text")).DefaultIfEmpty().Single()!;
        Assert.Equal((Conversation, $"elements.{path}", "moda"), (problem.Record, problem.Path, problem.Plugin));
        Assert.Equal(message, problem.Message);
    }

    /// <summary>What's refused of a value that something goes by, in the trek HUD, which has some that move.</summary>
    public static TheoryData<string, string, string> BrokenValues => new()
    {
        { """{ "hud": { "x": { "bind": "heading" } } }""", "hud.x.bind", "heading changes all the time, and the menu isn't laid out again for it, so x can't go by it. What can is opacity, tint, fill, shift, orbit, turn, clip, scene and screen." },
        { """{ "hud": { "visible": { "bind": "time.hour" } } }""", "hud.visible.bind", "time.hour changes all the time, and the menu isn't laid out again for it, so visible can't go by it. What can is opacity, tint, fill, shift, orbit, turn, clip, scene and screen." },
        { """{ "map": { "map": { "whole": { "bind": "heading" } } } }""", "map.map.whole.bind", "heading changes all the time, and the menu isn't laid out again for it, so map.whole can't go by it. What can is opacity, tint, fill, shift, orbit, turn, clip, scene and screen." },
        { """{ "hud": { "x": { "bind": "date" } } }""", "hud.x.bind", "date is no number, so hud's x can't go by it. There's raised, outdoors, sky, minimap, moon.phase, moon.waxing, gold." },
        { """{ "hud": { "x": { "bind": "rasied" } } }""", "hud.x.bind", "hud goes by \"rasied\", and the trek HUD knows nothing called that. There's raised, outdoors, sky, minimap, moon.phase, moon.waxing, gold." },
        { """{ "hud": { "x": { "bind": "raised", "stops": [[1, 5], [0, 6]] } } }""", "hud.x.stops", "Stop 2 of hud's x is at 0, and the one before it at 1: they go from the least to the most, and no two are alike." },
        { """{ "hud": { "x": { "bind": "raised", "stops": [[1, 5], [1, 6]] } } }""", "hud.x.stops", "Stop 2 of hud's x is at 1, and the one before it at 1: they go from the least to the most, and no two are alike." },
        { """{ "hud": { "x": { "bind": "raised", "stops": [[1, 5]] } } }""", "hud.x.stops", "hud's x has from 2 to 64 stops, and this has 1." },
        { """{ "hud": { "x": { "bind": "raised", "stops": [[0, 5], [1, 9999]] } } }""", "hud.x.stops", "Stop 2 of hud's x is out of range: it's at most 4096 pixels either way." },
        { """{ "hud": { "width": { "bind": "raised", "stops": [[0, 5], [1, "50%"]] } } }""", "hud.width.stops", "Stop 2 of hud's width is a share, and the first is in pixels: they're all one or the other." },
        { """{ "hud": { "width": { "bind": "raised", "stops": [[0, 5], [1, "fill"]] } } }""", "hud.width.stops", "Stop 2 of hud's width is \"fill\", and there's nothing between that and another: stops are pixels, or shares such as \"50%\"." },
        { """{ "needle": { "tint": { "bind": "raised" } } }""", "needle.tint.stops", "raised is a number, and needle's tint is a colour: give it stops, such as [[0, [255, 0, 0, 255]], [1, [255, 255, 255, 255]]]." },
        { """{ "hud": { "turn": 5 } }""", "hud.turn", "hud has no picture of its own, which is all that turn is for: give it an image, or have turn on the element that has one." },
        { """{ "hud": { "tint": [1, 2, 3, 4] } }""", "hud.tint", "hud has no picture of its own and no fill, which is all that tint is for: give it an image, or have tint on the element that has one." },
        { """{ "hud": { "enter": { "x": 5 } } }""", "hud.enter", "hud has no glide, so it's where it's to be at once: give it one, for how many ticks it takes, or take its enter out." },
        { """{ "hud": { "easeBy": { "x": "Out" } } }""", "hud.easeBy", "hud has no glide, so it's where it's to be at once: give it one, for how many ticks it takes, or take its easeBy out." },
        { """{ "hud": { "glide": 5, "enter": { "x": 5000 } } }""", "hud.enter.x", "hud's enter.x is at most 4096 pixels either way." },
        { """{ "hud": { "glide": 5, "enter": { "opacity": 2 } } }""", "hud.enter.opacity", "hud comes in from 0, for nothing of it, to 1." },
        { """{ "hud": { "ink": { "color": [1, 2, 3, 4] } } }""", "hud.ink", "hud has no text of its own, which is all that ink is for: have it on the element that has one. What its box is filled with is fill." },
        { """{ "hud": { "x": { "bind": "raised", "stops": [["Yes", 5], [1, 6]] } } }""", "hud.x.stops", "Stop 1 of hud's x is at \"Yes\", and raised is a number: its stops are at numbers." },
        { """{ "hud": { "press": "accept" } }""", "hud.press", "hud asks for \"accept\", and there's nothing that the trek HUD can ask for." },
        { """{ "hud": { "change": { "on": "heading", "ticks": 5 } } }""", "hud.change.on", "heading changes all the time, so hud would never have done changing. Name something that doesn't." },
        { """{ "hud": { "glide": -1 } }""", "hud.glide", "hud's glide takes from 0 to 3600 ticks, and there are 60 in a second." },
        { """{ "needle": { "scale": 0.5, "width": 10 } }""", "needle.scale", "needle has a width, which its picture is drawn at, so its scale does nothing: take one of them out." },
        { """{ "hud": { "visible": { "bind": "date", "is": 1 } } }""", "hud.visible.is", "date is no number, so it can't be one of those in is. There's raised, outdoors, sky, minimap, moon.phase, moon.waxing, gold." },
        { """{ "party": { "width": 50, "height": 50, "stack": "Column", "scroll": {} } }""", "party.scroll.pace", "party has no cursor for party to follow, so it's scrolled freely: give it a pace, which is how many units it goes in a tick while up or down is held." },
        { """{ "party": { "width": 50, "height": 50, "stack": "Column", "scroll": { "pace": 0 } } }""", "party.scroll.pace", "party goes more than 0 of the menu's units in a tick, and at most 4096." },
        { """{ "party": { "width": 50, "height": 50, "stack": "Column", "scroll": { "pace": 6, "ticks": 8 } } }""", "party.scroll.ticks", "party has no cursor, and party is scrolled freely, so ticks is nothing to it: take it out." },
        { """{ "party": { "width": 50, "height": 50, "stack": "Column", "scroll": { "pace": 6, "keep": "Middle" } } }""", "party.scroll.keep", "party has no cursor, and party is scrolled freely, so keep is nothing to it: take it out." },
        { """{ "party": { "width": 50, "height": 50, "stack": "Column", "scroll": { "pace": 6, "step": 11 } } }""", "party.scroll.step", "party has no cursor, and party is scrolled freely, so step is nothing to it: take it out." },
        { """{ "party": { "width": 50, "height": 50, "stack": "Column", "scroll": { "pace": 6, "carriesCursor": true } } }""", "party.scroll.carriesCursor", "party has no cursor, and party is scrolled freely, so carriesCursor is nothing to it: take it out." },
        { """{ "hud": { "visible": { "bind": "party", "is": "two" } } }""", "hud.visible.is", "party is a number, and never \"two\"." },
        { """{ "hud": { "visible": { "bind": "party", "is": [] } } }""", "hud.visible.is", "hud's visible has nothing in its is, so it would never be there. Take it out, or give it at least one." },
        { """{ "map": { "width": null } }""", "map.map", "map shows the minimap, which has no size of its own: give map a width." },
        { """{ "face": { "map": {}, "width": 5, "height": 5 } }""", "face.map", "face is in a list's row, and there's one minimap: put it outside the list." },
        { """{ "face": { "text": "{member.health}", "look": "aidyn:menulook/conversation_line" } }""", "face.text",
            "{member.health} is a number for a size, a place or a colour to go by, and no text shows it. There's time, date, gold, member.name, member.health.now, member.health.most, member.number." },
    };

    [Theory]
    [MemberData(nameof(BrokenValues))]
    public void AProblemWithAValueSaysWhereItCanGo(string elements, string path, string message)
    {
        var problem = Assert.Single(With($$"""{ "patch": "aidyn:menu/trek_hud", "elements": {{elements}} }""").ValidateHeld().Problems);
        Assert.Equal(($"elements.{path}", message), (problem.Path, problem.Message));
    }

    /// <summary>What's refused of a value that's one of a few names, in the popup.</summary>
    public static TheoryData<string, string, string> BrokenNames => new()
    {
        { """{ "bind": "about" }""", "stops", "about is one of a few names, so box's x needs stops for them, each as [name, what it is then]. There's Anything, Trap, Making, MustTake, Question, Warning, Save, Amount." },
        { """{ "bind": "about", "stops": [[0, 5], ["Trap", 6]] }""", "stops", "Stop 1 of box's x is at a number, and about is one of a few names: Anything, Trap, Making, MustTake, Question, Warning, Save, Amount." },
        { """{ "bind": "about", "stops": [["Trapp", 5]] }""", "stops", "about is never \"Trapp\". Did you mean Trap?" },
        { """{ "bind": "about", "stops": [["Trap", 5], ["Trap", 6]] }""", "stops", "box's x has two stops for Trap: take one of them out." },
    };

    [Theory]
    [MemberData(nameof(BrokenNames))]
    public void AStopForANameIsForOneThatTheValueCanBe(string x, string field, string message)
    {
        var problem = Assert.Single(With($$"""{ "id": "moda:menu/popup", "kind": "Popup", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "box" } }, "elements": { "box": { "x": {{x}} } } }""").ValidateHeld().Problems);
        Assert.Equal(($"elements.box.x.{field}", message), (problem.Path, problem.Message));
    }

    /// <summary>What goes round by itself is sent nowhere, and what's for names is written as it's read.</summary>
    [Fact]
    public void StopsForNamesAndATrackThatGoesRoundAreWrittenAsTheyreRead()
    {
        const string Popup = """
            { "id": "moda:menu/popup", "kind": "Popup", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "box" } }, "tracks": { "round": { "round": 40 } },
              "elements": { "box": { "width": 10, "height": 10, "fill": { "bind": "about", "stops": [["Anything", [1, 2, 3, 4]], ["Trap", [5, 6, 7, 8]]] }, "tint": { "bind": "round", "stops": [[0, [0, 0, 0, 0]], [40, [9, 9, 9, 9]]] },
                "glide": 9, "easeBy": { "x": "Out" }, "enter": { "x": 5, "opacity": 0 }, "snap": true } } }
            """;
        var set = With(Popup);
        Assert.Empty(set.ValidateHeld().Problems);
        var written = JsonSerializer.SerializeToNode(set.Get<MenuRecord>(RecordId.Parse("moda:menu/popup")), PluginJson.Options)!;
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Popup)!["elements"], written["elements"]), written.ToJsonString());
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Popup)!["tracks"], written["tracks"]), written.ToJsonString());
        Assert.Contains(With(Popup.Replace("\"round\": 40", "\"round\": 40, \"stops\": { \"a\": 0 }")).ValidateHeld().Problems, p => p.Message == "round goes round by itself, so nothing sends it to a stop: take its stops out, or its round.");
    }

    // ---- Parts ---------------------------------------------------------------------------------------------------------------

    private const string Card = """
        { "id": "moda:menu/card", "kind": "Part", "resolution": "Lines",
          "parameters": { "title": { "kind": "Text", "label": "Its name" }, "size": { "kind": "Number", "otherwise": 5 }, "way": { "kind": "Measure", "otherwise": 0, "moves": true }, "face": { "kind": "Image" } },
          "elements": { "box": { "stack": "Column" }, "name": { "parent": "box", "text": "{title}", "look": "aidyn:menulook/conversation_line" }, "room": { "parent": "box", "order": 1, "slot": true } } }
        """;

    /// <summary>What's refused of an element that holds a part, in the trek HUD.</summary>
    public static TheoryData<string, string, string> BrokenHolders => new()
    {
        { """{ "h": { "menu": "moda:menu/card" } }""", "h.with", "moda:menu/card needs to be told title (Its name), words: give h's with one." },
        { """{ "h": { "menu": "moda:menu/card", "with": { "titel": "a", "title": "a" } } }""", "h.with.titel", "moda:menu/card has no parameter called \"titel\". Did you mean title?" },
        { """{ "h": { "menu": "moda:menu/card", "with": { "title": true } } }""", "h.with.title", "title is words, and \"true\" isn't." },
        { """{ "h": { "menu": "moda:menu/card", "with": { "title": "a", "size": 1.5 } } }""", "h.with.size", "size is a whole number, and \"1.5\" isn't." },
        { """{ "h": { "menu": "moda:menu/card", "with": { "title": "a", "size": { "bind": "heading" } } } }""", "h.with.size.bind", "heading changes all the time, and moda:menu/card doesn't say that size may: its parameter needs moves to be true." },
        { """{ "h": { "menu": "moda:menu/card", "with": { "title": { "bind": "raised" } } } }""", "h.with.title.bind", "title is words, and raised is a flag, true or false. There's time, date, gold." },
        { """{ "h": { "menu": "moda:menu/card", "with": { "title": { "bind": "tiem" } } } }""", "h.with.title.bind", "h goes by \"tiem\", and the trek HUD knows nothing called that. There's time, date, gold." },
        { """{ "h": { "menu": "moda:menu/card", "with": { "title": "a", "face": "aidyn:image/0x0999" } } }""", "h.with.face", "There's no picture aidyn:image/0x0999." },
        { """{ "h": { "with": { "title": "a" } } }""", "h.with", "h holds no part to tell anything: give it a menu, which names one." },
        { """{ "h": { "menu": "aidyn:menu/popup" } }""", "h.menu", "aidyn:menu/popup is a popup, which can't be in another menu. What can is a menu whose kind is Part." },
        { """{ "h": { "slot": true } }""", "h.slot", "Only a part has a slot, for what the menu that holds it puts there, and this is the trek HUD." },
        { """{ "h": { "menu": "moda:menu/bare" }, "in": { "parent": "h" } }""", "h.menu", "in is in h, and moda:menu/bare has no slot to put it in: have one of the part's elements be its slot, or put in elsewhere." },
        { """{ "h": { "menu": "moda:menu/wide" } }""", "h.width", "moda:menu/wide's e is as wide as the room it's given, and h as what's in it, so neither can be worked out. Give h a width." },
        { """{ "party": { "menu": "moda:menu/bare" } }""", "party.menu", "party draws a list's rows, so what's in each is an element in it: have one in party hold the part." },
    };

    [Theory]
    [MemberData(nameof(BrokenHolders))]
    public void AProblemWithAPartIsSaidWhereItsHeld(string elements, string path, string message)
    {
        var problems = With($$"""
            [{{Card}}, { "id": "moda:menu/bare", "kind": "Part", "resolution": "Lines", "elements": { "e": {} } }, { "id": "moda:menu/wide", "kind": "Part", "resolution": "Lines", "elements": { "e": { "width": "50%" } } },
             { "patch": "aidyn:menu/trek_hud", "elements": {{elements}} }]
            """).ValidateHeld().Problems.Where(p => !p.Message.StartsWith("face is in party", StringComparison.Ordinal));
        var problem = Assert.Single(problems);
        Assert.Equal(($"elements.{path}", message), (problem.Path, problem.Message));
    }

    [Theory]
    [InlineData("""{ "a": { "kind": "Number", "otherwise": "x" } }""", "a.otherwise", "a is a whole number, and \"x\" isn't.")]
    [InlineData("""{ "a": { "kind": "Text", "moves": true } }""", "a.moves", "Only a Measure changes all the time, and a is a Text: take moves out, or make it a Measure.")]
    [InlineData("""{ "button": { "kind": "Text" } }""", "button", "\"button\" can't be a parameter's name: it's letters, digits and _, starting with a letter, and not \"button\".")]
    public void AParameterThatCantBeIsRefused(string parameters, string path, string message)
    {
        var problem = Assert.Single(With($$"""{ "id": "moda:menu/p", "kind": "Part", "resolution": "Lines", "parameters": {{parameters}}, "elements": { "e": {} } }""").ValidateHeld().Problems);
        Assert.Equal(($"parameters.{path}", message), (problem.Path, problem.Message));
    }

    /// <summary>What's refused of tracks, transitions, clips and scenes, in the trek HUD.</summary>
    public static TheoryData<string, string, string> BrokenTracks => new()
    {
        { """ "tracks": { "raised": { "stops": { "a": 0 } } } """, "tracks.raised", "\"raised\" already means something in the trek HUD, so a track can't be called that." },
        { """ "tracks": { "t": { "stops": {} } } """, "tracks.t.stops", "t has nowhere to stop: give it at least one, such as { \"shut\": 0, \"open\": 30 }, or round, for how many ticks it goes round in by itself." },
        { """ "tracks": { "t": { "stops": { "a": 0 }, "out": [{ "at": 0 }] } } """, "tracks.t.out[0]", "It plays either what a request asks of an actor or an animation: give it one of request and animation." },
        { """ "transitions": { "opened": {} } """, "transitions.opened", "The trek HUD has no transition called \"opened\". There's opening, closing." },
        { """ "transitions": { "opening": { "moves": [{ "track": "t", "to": "a" }] } } """, "transitions.opening.moves[t]", "Neither the menu nor a part in it has a track called \"t\"." },
        { """ "tracks": { "t": { "stops": { "shut": 0 } } }, "transitions": { "opening": { "moves": [{ "track": "t", "to": "shutt" }] } } """, "transitions.opening.moves[t].to", "t has no stop called \"shutt\". Did you mean shut?" },
        { """ "tracks": { "t": { "stops": { "a": 0, "b": 601 } } }, "transitions": { "opening": { "moves": [{ "track": "t", "from": "a", "to": "b" }] } } """, "transitions.opening.moves[t]",
            "It would take more than 600 ticks, ten seconds, which is the most: the menu is open or closed by then wherever its tracks are." },
        { """ "transitions": { "opening": { "input": 601 } } """, "transitions.opening.input", "A menu takes presses within 600 ticks of coming up, and there are 60 in a second." },
        { """ "elements": { "hud": { "opacity": { "bind": "heading", "toward": { "a": [[0, 1], [1, 0]] } } } } """, "elements.hud.opacity.toward", "Only a track goes toward a stop, and heading is none: take toward out." },
        { """ "tracks": { "t": { "stops": { "a": 0 } } }, "elements": { "hud": { "opacity": { "bind": "t", "toward": { "b": [[0, 1], [1, 0]] } } } } """, "elements.hud.opacity.toward.b", "t has no stop called \"b\". Did you mean a?" },
        { """ "elements": { "hud": { "clip": { "follow": { "left": "map" } } } } """, "elements.hud.clip.follow.left", "\"map\" is no part of a scene here: it's the name of an element with a scene, a dot, and the part's name, such as left_end.roller." },
        { """ "elements": { "hud": { "clip": { "follow": { "left": "map.x" } } } } """, "elements.hud.clip.follow.left", "map has no scene, so there's no x to go by." },
        { """ "elements": { "hud": { "clip": { "left": 5000 } } } """, "elements.hud.clip.left", "hud's clip.left is at most 4096 pixels either way." },
        { """ "elements": { "s": { "height": 5, "scene": { "of": "moda:scene/x" } } } """, "elements.s.scene", "s shows a scene, which has no size of its own: give s a width." },
        { """ "elements": { "s": { "width": 5, "height": 5, "scene": { "of": "moda:scene/x", "request": "aidyn:request/2" } } } """, "elements.s.scene.request", "Only an actor takes requests, and moda:scene/x is a scene: give it an animation." },
        { """ "elements": { "s": { "width": 5, "height": 5, "scene": { "of": "moda:scene/x", "camera": { "at": [0, 0, 0] } } } } """, "elements.s.scene.camera.at", "The camera is where it's looking, so there's no telling which way that is: move one of them." },
        { """ "tracks": { "t": { "stops": { "a": 0 } } }, "elements": { "s": { "width": 5, "height": 5, "scene": { "of": "moda:scene/x", "track": "t" } } } """, "elements.s.scene.track", "t says no animations for s to play along it: give it an out." },
        { """ "elements": { "s": { "parent": "party", "width": 5, "height": 5, "scene": { "of": "moda:scene/x" } } } """, "elements.s.scene", "s is in a list's row, and a scene is drawn by itself, not for each: put it outside the list." },
    };

    [Theory]
    [MemberData(nameof(BrokenTracks))]
    public void AProblemWithATrackOrASceneSaysWhatToWrite(string fields, string path, string message)
    {
        var problem = Assert.Single(With($$"""{ "patch": "aidyn:menu/trek_hud", {{fields}} }""").ValidateHeld().Problems, p => !p.Message.Contains("moda:scene/x isn't", StringComparison.Ordinal));
        Assert.Equal((path, message), (problem.Path, problem.Message));
    }

    [Fact]
    public void WhatGoesTowardAStopReadsBackAsItsWritten()
    {
        var json = JsonNode.Parse("""{ "bind": "t", "stops": [[2, 0.5], [13, 1]], "toward": { "below": [[0, 0], [12, 1]] } }""")!;
        Assert.True(JsonNode.DeepEquals(json, JsonSerializer.SerializeToNode(json.Deserialize<MenuValue<float>>(PluginJson.Options), PluginJson.Options)));
        var type = FieldType.Of(typeof(MenuValue<float>));
        Assert.True(JsonNode.DeepEquals(json, FieldText.Read(FieldText.Of(json, type), type)));
    }

    [Fact]
    public void PartsInARingOrWithTooMuchInThemAreRefusedAndOnlyThose()
    {
        static string Part(string name, string elements) => $$"""{ "id": "moda:menu/{{name}}", "kind": "Part", "resolution": "Lines", "elements": { {{elements}} } }""";
        static string Eight(int next) => string.Join(", ", Enumerable.Range(0, 8).Select(i => $$"""
            "e{{i}}": { "menu": "moda:menu/p{{next}}" }
            """));
        Assert.Equal(["e holds moda:menu/b, which holds moda:menu/a, and so would go on without end. Take one of them out.", "e holds moda:menu/a, which holds moda:menu/b, and so would go on without end. Take one of them out."],
            Messages($"[{Part("a", """ "e": { "menu": "moda:menu/b" } """)}, {Part("b", """ "e": { "menu": "moda:menu/a" } """)}]"));
        Assert.Equal(["e holds moda:menu/a, which is this part itself."], Messages(Part("a", """ "e": { "menu": "moda:menu/a" } """)));
        // 16 elements with those in them, 136, and then 1,096.
        var many = With($"[{Part("p0", """ "e": {} """)}, {string.Join(", ", Enumerable.Range(1, 3).Select(i => Part($"p{i}", Eight(i - 1))))}]").ValidateHeld().Problems;
        Assert.Equal("moda:menu/p3", Assert.Single(many.Select(p => p.Record.ToString()).Distinct()));
        Assert.Contains(many, p => p.Message == "With the parts in it, it has more than 1024 elements, which is the most.");
    }

    [Fact]
    public void AMenuForTheGameIsNoPartAndWhatAPartIsToldIsTypedOnOneLine()
    {
        Assert.Empty(With($$"""[{{Card}}, { "patch": "aidyn:menu/trek_hud", "elements": { "h": { "menu": "moda:menu/card", "with": { "title": { "bind": "gold" }, "way": { "bind": "heading" }, "face": "aidyn:image/0x0001" } } } }]""").ValidateHeld().Problems);
        var told = FieldType.Of(typeof(MenuValue<MenuGiven>));
        foreach (var (typed, json) in new[] { ("ab", "\"ab\""), ("12", "12"), ("true", "true"), ("\"12\"", "\"12\""), ("{gold}", """{"bind":"gold"}"""), ("{a.b} or none", """{"bind":"a.b","otherwise":"none"}""") })
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(json), FieldText.Read(typed, told)), typed);
    }

    [Fact]
    public void OnlyAMenuOfAKindWithAMinimapShowsIt() =>
        Assert.Equal(["The conversation box has no minimap to show. Only the trek HUD has one."], Messages(Patch("""{ "m": { "width": 5, "height": 5, "map": {} } }""")));

    /// <summary>What can go by a value is all sound, in an element, in a row and in a gate.</summary>
    [Fact]
    public void WhatGoesByAValueIsSoundAndReadsBack()
    {
        var set = With("""
            { "patch": "aidyn:menu/trek_hud", "elements": {
              "party": { "y": { "bind": "raised", "stops": [[0, 56], [1, 0]] }, "glide": 28, "visible": { "bind": "party", "is": [2, 3, 4] } },
              "bar": { "parent": "party", "width": { "bind": "member.health", "stops": [[0, 0], [1, 30]] }, "height": 3, "minWidth": { "bind": "member.dead", "stops": [[0, 1], [1, 0]] } },
              "needle": { "turn": { "bind": "heading" }, "orbit": { "angle": { "bind": "heading" }, "radius": 25, "radiusDown": 10 }, "shift": { "x": { "bind": "heading.north" }, "y": 0.5 }, "scale": 0.8,
                "tint": { "bind": "time.hour", "stops": [[5, [0, 0, 0, 0]], [7, [255, 255, 255, 255]]] }, "opacity": { "bind": "heading.north", "stops": [[-1, 0.2], [1, 1]] } },
              "map": { "map": { "whole": { "bind": "raised" } }, "scale": 2 } } }
            """);
        Assert.Empty(set.ValidateHeld().Problems);
        var hud = RecordId.Named(RecordTypes.Menu, "trek_hud");
        var menu = set.Get<MenuRecord>(hud);
        Assert.Equal(["2", "3", "4"], menu.Elements["party"].Visible!.Is!);
        Assert.True(JsonNode.DeepEquals(set.GetJson(hud), JsonSerializer.SerializeToNode(menu, PluginJson.Options)));
        // One number is as good as a list of it.
        Assert.Equal(["2"], With("""{ "patch": "aidyn:menu/trek_hud", "elements": { "party": { "visible": { "bind": "party", "is": 2 } } } }""").Get<MenuRecord>(hud).Elements["party"].Visible!.Is!);
    }

    /// <summary>So much for each, a look, a picture and a fade by a name or a flag, and what a row's box is with the cursor on it, are all sound, and read back as they were.</summary>
    [Fact]
    public void SoMuchForEachAndLooksByNameAreSoundAndReadBack()
    {
        var look = RecordId.Parse("moda:menulook/lit");
        var set = With("""
            [{ "id": "moda:menulook/lit", "color": [1, 2, 3, 255], "box": { "fill": [0, 0, 0, 255] }, "chosen": { "box": { "fill": [9, 9, 9, 255], "border": 1, "borderColor": [1, 1, 1, 255] },
                 "picture": { "corners": { "topLeft": 3 }, "pulse": { "color": [255, 0, 0, 255], "ticks": 30 } } } },
             { "patch": "aidyn:menu/trek_hud", "fadeIn": { "bind": "raised", "stops": [[0, 5], [1, 13]] }, "fadeOut": { "bind": "moon.phase", "stops": [["New", 5], ["Full", 13]] }, "elements": {
               "party": { "x": { "bind": "gold", "from": -10, "each": 28 }, "look": { "bind": "raised", "stops": [[0, "aidyn:menulook/conversation_line"], [1, "moda:menulook/lit"]] } },
               "line": { "parent": "party", "width": 30 }, "bar": { "parent": "line", "width": { "bind": "member.health", "each": "100%" }, "height": { "bind": "member.number", "from": 3, "each": 0.5 } },
               "needle": { "turn": { "bind": "heading", "from": 90, "each": -1 }, "image": { "bind": "moon.phase", "stops": [["New", "aidyn:image/0x0001"], ["Full", "aidyn:image/0x0001"]] },
                 "look": { "bind": "moon.phase", "stops": [["Quarter", "aidyn:menulook/conversation_line"], ["Full", "moda:menulook/lit"]] } } } }]
            """);
        Assert.Empty(set.ValidateHeld().Problems);
        var hud = RecordId.Named(RecordTypes.Menu, "trek_hud");
        foreach (var (id, record) in new (RecordId, object)[] { (hud, set.Get<MenuRecord>(hud)), (look, set.Get<MenuLookRecord>(look)) })
            Assert.True(JsonNode.DeepEquals(set.GetJson(id), JsonSerializer.SerializeToNode(record, record.GetType(), PluginJson.Options)));
        // Every look that it can have is one it uses.
        Assert.Equal(["elements.needle.look.stops[0][1]", "elements.needle.look.stops[1][1]", "elements.party.look.stops[0][1]", "elements.party.look.stops[1][1]"],
            RecordSchema.References(set.GetJson(hud)!, typeof(MenuRecord)).Where(r => r.Path.Contains(".look", StringComparison.Ordinal)).Select(r => r.Path).Order());
        Assert.Equal([Line, look], set.Get<MenuRecord>(hud).Elements["party"].Look.All());
    }

    public static TheoryData<string, string, string> BrokenEach => new()
    {
        { """{ "hud": { "x": { "bind": "gold", "from": 5 } } }""", "hud.x.from", "hud's x says what it is while gold is 0, and not how much more for each: give it each too, or take from out." },
        { """{ "hud": { "x": { "bind": "gold", "each": 5, "stops": [[0, 1]] } } }""", "hud.x.each", "hud's x has so much for each of gold, or goes by stops, not both: take one of them out, by null in a patch." },
        { """{ "hud": { "x": { "bind": "gold", "each": 1e9 } } }""", "hud.x.each", "hud's x has at most 36000 for each, and from as far, either way." },
        { """{ "hud": { "x": { "bind": "moon.phase", "each": 5 } } }""", "hud.x.each", "moon.phase is one of a few names, so there's no so much for each of it: hud's x needs stops, each as [name, what it is then]. There's New, Crescent, Quarter, Full." },
        { """{ "hud": { "height": { "bind": "gold", "from": 5, "each": "10%" } } }""", "hud.height.from", "hud's height is from 5, and has 10% for each of gold: they're both pixels or both shares." },
        { """{ "hud": { "look": { "bind": "raised" } } }""", "hud.look.stops",
            "raised is a flag, so hud's look needs stops, what it is while that's off and while it's on: [[0, \"my_mod:menulook/plain\"], [1, \"my_mod:menulook/plain\"]]." },
        { """{ "hud": { "look": { "bind": "raised", "stops": [[0, "aidyn:menulook/conversation_line"], [0.5, "aidyn:menulook/conversation_line"]] } } }""", "hud.look.stops",
            "Stop 2 of hud's look is at 0.5, and raised is a flag, which is 0 while it's off and 1 while it's on." },
        { """{ "hud": { "look": { "bind": "gold", "stops": [[0, "aidyn:menulook/conversation_line"], [1, "aidyn:menulook/conversation_line"]] } } }""", "hud.look.bind",
            "gold is neither a flag nor one of a few names, so hud's look can't go by it. There's raised, outdoors, sky, minimap, moon.phase, moon.waxing." },
        { """{ "hud": { "look": { "bind": "moon.phase", "stops": [["Ful", "aidyn:menulook/conversation_line"]] } } }""", "hud.look.stops", "moon.phase is never \"Ful\". Did you mean Full?" },
        { """{ "face": { "image": { "bind": "member.portrait", "stops": [[0, "aidyn:image/0x0001"], [1, "aidyn:image/0x0001"]] } } }""", "face.image.bind",
            "member.portrait is neither a flag nor one of a few names, so face's image can't go by it. There's raised, outdoors, sky, minimap, moon.phase, moon.waxing, member.there, member.dead." },
        { """{ "hud": { "text": "a", "look": "aidyn:menulook/conversation_line", "ink": { "chosen": [1, 2, 3, 255] } } }""", "hud.ink.chosen",
            "hud isn't in the rows of a list with a cursor, so it's never in the cursor's row: its color is all it needs." },
    };

    [Theory]
    [MemberData(nameof(BrokenEach))]
    public void AProblemWithSoMuchForEachOrALookByNameSaysWhatToWrite(string elements, string path, string message)
    {
        var problem = Assert.Single(With($$"""{ "patch": "aidyn:menu/trek_hud", "elements": {{elements}} }""").ValidateHeld().Problems);
        Assert.Equal(($"elements.{path}", message), (problem.Path, problem.Message));
    }

    /// <summary>What a look has in the cursor's row is held to what it has elsewhere.</summary>
    [Theory]
    [InlineData("""{ "chosen": { "box": { "fill": [0, 0, 0, 0], "border": 1 } } }""", "chosen.box.borderColor")]
    [InlineData("""{ "chosen": { "box": { "fill": [0, 0, 0, 0], "corners": { "topLeft": -1 } } } }""", "chosen.box.corners")]
    [InlineData("""{ "chosen": { "picture": { "pulse": { "color": [0, 0, 0, 255], "ticks": 1 } } } }""", "chosen.picture.pulse.ticks")]
    [InlineData("""{ "chosen": { "picture": { "feather": { "left": 5000 } } } }""", "chosen.picture.feather")]
    public void WhatALookHasInTheCursorsRowIsHeldToTheSame(string fields, string path)
    {
        var problem = Assert.Single(With($$"""{ "id": "moda:menulook/x", {{fields[1..]}}""").ValidateHeld().Problems);
        Assert.Equal(path, problem.Path);
    }

    [Theory]
    [InlineData("""{ "box": { "look": { "bind": "speaking", "stops": [[0, "aidyn:menulook/conversation_line"], [1, "aidyn:menulook/missing"]] } } }""", "elements.box.look.stops[1][1]")]
    [InlineData("""{ "box": { "look": { "bind": "speaking", "stops": [[0, "aidyn:menulook/conversation_line"], [1, "aidyn:font/0"]] } } }""", "elements.box.look.stops[1][1]")]
    [InlineData("""{ "box": { "image": { "bind": "speaking", "stops": [[0, "aidyn:image/0x0999"], [1, "aidyn:image/0x0001"]] } } }""", "elements.box.image.stops[0][1]")]
    public void ARecordAtAStopThatIsntThereIsRefusedAsAnywhere(string elements, string path) =>
        Assert.Equal(path, Assert.Single(With(Patch(elements)).Validate().Problems, p => p.Plugin == "moda").Path);

    /// <summary>A list that scrolls, a change and a press are sound, and read back as they were.</summary>
    [Fact]
    public void AListThatScrollsAChangeAndAPressAreSoundAndReadBack()
    {
        var set = With(Patch("""
            { "choices": { "width": 90, "maxHeight": 40, "scroll": { "ticks": 8, "keep": "Middle", "step": 11 }, "ease": "Out", "change": { "on": "line", "ticks": 12 } },
              "up": { "text": "{line}", "look": "aidyn:menulook/conversation_line", "visible": { "bind": "choices.above" }, "press": "accept", "change": { "on": ["speaker.name", "choices"], "ticks": 9, "how": "Slide", "y": -20 } },
              "mark": { "parent": "choices", "width": 3, "height": 3, "visible": { "bind": "choice.chosen" } } }
            """));
        Assert.Empty(set.ValidateHeld().Problems);
        var menu = set.Get<MenuRecord>(Conversation);
        Assert.Equal(["line"], menu.Elements["choices"].Change!.On);
        Assert.True(JsonNode.DeepEquals(set.GetJson(Conversation), JsonSerializer.SerializeToNode(menu, PluginJson.Options)));
    }

    [Theory]
    [InlineData("""{ "line": { "look": "aidyn:menulook/missing" } }""", "elements.line.look")]
    [InlineData("""{ "box": { "look": "aidyn:font/0" } }""", "elements.box.look")]
    [InlineData("""{ "box": { "image": "aidyn:image/0x0999" } }""", "elements.box.image")]
    [InlineData("""{ "box": { "image": { "bind": "speaker.portrait", "otherwise": "aidyn:image/0x0999" } } }""", "elements.box.image.otherwise")]
    public void ARecordThatIsntThereIsRefusedAsAnywhere(string elements, string path) => 
        Assert.Equal(path, Assert.Single(With(Patch(elements)).Validate().Problems, p => p.Plugin == "moda").Path);

    [Theory]
    [InlineData("""{ "box": { "width": "wide" } }""", "50%")]
    [InlineData("""{ "box": { "width": 2.5 } }""", "whole number of pixels")]
    [InlineData("""{ "box": { "image": { "otherwise": "aidyn:image/0x0001" } } }""", "bind")]
    [InlineData("""{ "box": { "wdith": 3 } }""", "wdith")]
    public void WhatCantBeReadSaysSo(string elements, string says)
    {
        var problems = PluginSet.LoadWithProblems([Base(), _temp.Mod("moda", Patch(elements))]).Validate().Problems;
        Assert.Contains(problems, p => p.Record == Conversation && p.Message.Contains(says, StringComparison.Ordinal));
    }

    [Fact]
    public void ARingAndWhatsTooMuchAreRefused()
    {
        Assert.Contains("b is in a, which is in b in its turn, so neither is anywhere.", Messages(Patch("""{ "a": { "parent": "b" }, "b": { "parent": "a" } }""")));
        var many = string.Join(", ", Enumerable.Range(0, 260).Select(i => $"\"e{i}\": {{}}"));
        Assert.Equal(["A menu has at most 256 elements, and this has 264."], Messages(Patch($"{{ {many} }}")));
        var deep = string.Join(", ", Enumerable.Range(0, 26).Select(i => $"\"e{i}\": {{{(i == 0 ? "" : $" \"parent\": \"e{i - 1}\" ")}}}"));
        Assert.Equal(["e24 is 25 elements deep, and 24 is the most.", "e25 is 26 elements deep, and 24 is the most."], Messages(Patch($"{{ {deep} }}")));
        Assert.Equal(["The menu's fadeIn is from 0 to 3600 whole ticks, and there are 60 in a second."], Messages("""{ "patch": "aidyn:menu/conversation", "fadeIn": -1 }"""));
    }

    private IEnumerable<string> Messages(string mod) => With(mod).ValidateHeld().Problems.Select(p => p.Message);

    [Theory]
    [InlineData("""{ "slices": { "image": "aidyn:image/0x0001" }, "box": { "fill": [0, 0, 0, 0] } }""", "slices", "not both")]
    [InlineData("""{ "slices": { "image": "aidyn:image/0x0001", "cuts": { "left": 20, "right": 11 } } }""", "slices.cuts", "30 × 30")]
    [InlineData("""{ "box": { "fill": [0, 0, 0, 0], "border": 1 } }""", "box.borderColor", "needs a colour")]
    [InlineData("""{ "box": { "fill": [0, 0, 0, 0], "feather": { "left": -1 } } }""", "box.feather", "from 0")]
    [InlineData("""{ "box": { "fill": [0, 0, 0, 0], "ramp": [0, 2] } }""", "box.ramp[1]", "from 0 to 1")]
    [InlineData("""{ "picture": { "feather": { "left": -1 } } }""", "picture.feather", "from 0")]
    [InlineData("""{ "slices": { "image": "aidyn:image/0x0001" }, "picture": { "corners": { "topLeft": 257 } } }""", "picture.corners", "to 256")]
    [InlineData("""{ "box": { "fill": [0, 0, 0, 0] }, "picture": { "ramp": [2] } }""", "picture.ramp[0]", "of the picture")]
    [InlineData("""{ "picture": { "ramp": [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0] } }""", "picture.ramp", "at most 16")]
    [InlineData("""{ "shadow": { "color": [0, 0, 0, 0] } }""", "shadow", "no color for any")]
    [InlineData("""{ "color": [0, 0, 0, 0], "shadow": { "color": [0, 0, 0, 0], "x": 257 } }""", "shadow", "at most 256")]
    [InlineData("""{ "buttons": { "height": 0 } }""", "buttons.height", "from 1 to 1000")]
    [InlineData("""{ "buttons": { "colors": { "pad.lbb": [0, 0, 0, 0] } } }""", "buttons.colors.pad.lbb", "Did you mean pad.lb")]
    [InlineData("""{ "buttons": { "pictures": { "mouse.lefty": "aidyn:image/0x0001" } } }""", "buttons.pictures.mouse.lefty", "Did you mean mouse.left")]
    [InlineData("""{ "buttons": { "pictures": { "Key:E": "aidyn:image/0x0001" } } }""", "buttons.pictures.Key:E", "such as pad.a, mouse.left or key.e")]
    [InlineData("""{ "chosen": { "pulse": { "color": [0, 0, 0, 0], "ticks": 1 } } }""", "chosen.pulse.ticks", "from 2")]
    [InlineData("""{ "chosen": { "pulse": { "color": [0, 0, 0, 0], "ticks": 3601 } } }""", "chosen.pulse.ticks", "to 3600")]
    public void ALooksNumbersAreChecked(string look, string path, string says)
    {
        var problem = Assert.Single(With($$"""{ "id": "moda:menulook/x", {{look.TrimStart('{')}}""").ValidateHeld().Problems);
        Assert.Equal(path, problem.Path);
        Assert.Contains(says, problem.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "size": 20 }""", "The game's main font, aidyn:font/0, is a picture of its letters, so it's always the size it is. Take the size out, or give the look a font made from a font file.")]
    [InlineData("""{ "font": "aidyn:font/0", "size": 20 }""", "aidyn:font/0 is a picture of its letters, so it's always the size it is. Take the size out, or give the look a font made from a font file.")]
    [InlineData("""{ "size": 0 }""", "A text's size is from 1 to 1000 of the menu's units.")]
    [InlineData("""{ "size": 1001 }""", "A text's size is from 1 to 1000 of the menu's units.")]
    public void OnlyAFontFilesTextHasASize(string look, string message)
    {
        var problem = Assert.Single(With($$"""{ "id": "moda:menulook/x", {{look.TrimStart('{')}}""").ValidateHeld().Problems);
        Assert.Equal(("size", message), (problem.Path, problem.Message));
    }

    /// <summary>A control that isn't one is refused, with those there are, and what was probably meant.</summary>
    [Fact]
    public void ATextsButtonsAreTheGamesControls()
    {
        Assert.Empty(Messages(Patch("""{ "line": { "text": "{button.use} {button.menu_accept}{line}" } }""")));
        var message = Assert.Single(Messages(Patch("""{ "line": { "text": "{button.menu_acept}" } }""")));
        Assert.StartsWith("line has {button.menu_acept}, and the game has no control called \"menu_acept\". Did you mean menu_accept? There's move, camera, camera_hold,", message, StringComparison.Ordinal);
        Assert.EndsWith("battle_ranged_right, battle_pause.", message, StringComparison.Ordinal);
        Assert.Equal(["line's text has 33 different buttons, and 32 is the most."], Messages(Patch($$"""{ "line": { "text": "{{string.Concat(MenuButtonNames.Actions.Select(a => $"{{button.{a.Id}}}"))}}" } }""")));
        Assert.Contains("{button.use} is the button for a control, so a row can't be called \"button\".", Messages(Patch("""{ "choices": { "rows": { "bind": "choices", "as": "button" } } }""")));
    }

    /// <summary>What one name or number stands for a list of is typed on a line in the form, and one alone stays alone.</summary>
    [Theory]
    [InlineData("is", "MustTake", "\"MustTake\"")]
    [InlineData("is", "3", "3")]
    [InlineData("is", "MustTake, Making", """["MustTake","Making"]""")]
    [InlineData("is", "2, 3", "[2,3]")]
    [InlineData("on", "line, party", """["line","party"]""")]
    public void NamesAndNumbersAreTypedOnALine(string field, string typed, string json)
    {
        var type = FieldType.Of(RecordSchema.Find(field == "is" ? typeof(MenuGate) : typeof(MenuChange), field)!);
        Assert.Equal(FieldKind.Names, type.Kind);
        var value = FieldText.Read(typed, type);
        Assert.Equal(json, value!.ToJsonString());
        Assert.Equal(typed, FieldText.Of(value, type));
        Assert.Equal(json, TypedPath.Value(json.StartsWith('[') ? json : typed, type)!.ToJsonString());
    }

    [Fact]
    public void StopsForNamesAreTypedOnALine()
    {
        var type = FieldType.Of(RecordSchema.Find(typeof(MenuElement), "x")!);
        const string Typed = "{about} Trap: 5; Save: -3";
        var value = FieldText.Read(Typed, type);
        Assert.Equal("""{"bind":"about","stops":[["Trap",5],["Save",-3]]}""", value!.ToJsonString());
        Assert.Equal(Typed, FieldText.Of(value, type));
    }

    /// <summary>A colour that's given where one could be bound is typed as any colour is.</summary>
    [Fact]
    public void AGivenColourReadsBackWhereOneCouldBeBound()
    {
        var type = FieldType.Of(RecordSchema.Find(typeof(MenuElement), "tint")!);
        var text = FieldText.Of(new JsonArray(103, 70, 60, 255), type);
        Assert.Equal("103, 70, 60, 255", text);
        Assert.Equal("[103,70,60,255]", FieldText.Read(text, type)!.ToJsonString());
    }

    /// <summary>A value that's one of a few names is gone by with those alone.</summary>
    [Fact]
    public void AGateGoesByTheNamesThatAValueMayBe()
    {
        static string Popup(string visible) => $$"""{ "patch": "aidyn:menu/popup", "elements": { "a": { "visible": {{visible}} } } }""";
        Assert.Empty(Messages(Popup("""{ "bind": "about", "is": ["MustTake", "Making"] }""")));
        Assert.Equal(["about is never \"MustTak\". Did you mean MustTake?"], Messages(Popup("""{ "bind": "about", "is": "MustTak" }""")));
        Assert.Single(Messages(Popup("""{ "bind": "about", "is": 3 }""")));
    }

    [Fact]
    public void TheGameNeedsAMenuForEveryKind()
    {
        Assert.Equal(SmallMenus.Kinds.Select(k => $"The game needs a menu for {MenuModels.Of(k).What}: menus.{k} names it."), Messages("""{ "patch": "aidyn:game/0", "menus": null }"""));
        var replaced = With("""[{ "id": "moda:menu/talk", "kind": "Conversation", "resolution": "Native", "styles": { "aidyn:menustyle/original": { "height": 1080, "root": "a" } }, "elements": { "a": { "text": "{line}", "look": "aidyn:menulook/conversation_line" } } }, { "patch": "aidyn:game/0", "menus": { "Conversation": "moda:menu/talk" } }]""");
        Assert.Empty(replaced.ValidateHeld().Problems);
    }

    // ---- Styles --------------------------------------------------------------------------------------------------------------

    private static string Styles(string styles) => $$"""{ "patch": "aidyn:menu/conversation", "styles": {{styles}} }""";

    [Theory]
    [InlineData("""{ "aidyn:menustyle/original": null }""", "styles", "It's in none of the styles the player can pick, so there's nothing to show of it: give it at least one, with its height and the element that's its root.")]
    [InlineData("""{ "aidyn:menustyle/original": { "root": "bxo" } }""", "styles.aidyn:menustyle/original.root", "The menu has no element called \"bxo\". Did you mean box?")]
    [InlineData("""{ "aidyn:menustyle/original": { "root": "line" } }""", "styles.aidyn:menustyle/original.root", "line is in box, and the root is an element that's in no other: box.")]
    [InlineData("""{ "aidyn:menustyle/original": { "height": 1081 } }""", "styles.aidyn:menustyle/original.height", "A menu whose resolution is Lines is from 240 to 1080 lines tall, and this is 1081. One that's Native can have a height of up to 4096.")]
    [InlineData("""{ "aidyn:menustyle/original": { "height": 200 } }""", "styles.aidyn:menustyle/original.height", "A menu whose resolution is Lines is from 240 to 1080 lines tall, and this is 200. One that's Native can have a height of up to 4096.")]
    public void AMenusStylesAreChecked(string styles, string path, string message)
    {
        var problem = Assert.Single(With(Styles(styles)).ValidateHeld().Problems);
        Assert.Equal((Conversation, path, message), (problem.Record, problem.Path, problem.Message));
    }

    [Fact]
    public void ANativeMenusHeightIsAnyThatsSensible()
    {
        const string Native = """{ "patch": "aidyn:menu/conversation", "resolution": "Native", "styles": { "aidyn:menustyle/original": { "height": HEIGHT } } }""";
        Assert.Empty(Messages(Native.Replace("HEIGHT", "2160")));
        Assert.Equal(["A menu is from 100 to 4096 units tall, and this is 5000."], Messages(Native.Replace("HEIGHT", "5000")));
        Assert.Equal(["A menu is from 100 to 4096 units tall, and this is 0."], Messages(Native.Replace("HEIGHT", "0")));
    }

    [Theory]
    [InlineData("""{ "name": " ", "lines": 240 }""", "name", "The player picks a style by its name, so it needs one.")]
    [InlineData("""{ "name": "Fine", "lines": 2160 }""", "lines", "A style's lines are from 240 to 1080. The game's three are 240, 360 and 480, and more is smaller.")]
    [InlineData("""{ "name": "Blue", "lines": 240, "looks": { "aidyn:menulook/conversation_line": "aidyn:menulook/conversation_line" } }""", "looks.aidyn:menulook/conversation_line",
        "aidyn:menulook/conversation_line is in place of itself, which changes nothing: name another look, or take this out.")]
    [InlineData("""{ "name": "Blue", "lines": 240, "looks": { "aidyn:menulook/conversation_line": "aidyn:menulook/conversation_box" } }""", "looks.aidyn:menulook/conversation_line",
        "aidyn:menulook/conversation_box has no color, and aidyn:menulook/conversation_line has one for its text: give aidyn:menulook/conversation_box a color as well.")]
    public void AStyleIsChecked(string style, string path, string message)
    {
        var problem = Assert.Single(With($$"""{ "id": "moda:menustyle/x", {{style.TrimStart('{')}}""").ValidateHeld().Problems);
        Assert.Equal((path, message), (problem.Path, problem.Message));
    }

    [Fact]
    public void LooksThatGiveWayToEachOtherInARingAreRefused()
    {
        var messages = Messages("""
            [{ "id": "moda:menulook/a", "color": [0, 0, 0, 255] }, { "id": "moda:menulook/b", "color": [0, 0, 0, 255] }, { "id": "moda:menulook/c", "color": [0, 0, 0, 255] },
             { "id": "moda:menustyle/x", "name": "X", "lines": 240, "looks": { "moda:menulook/a": "moda:menulook/b", "moda:menulook/b": "moda:menulook/a", "moda:menulook/c": "moda:menulook/a" } }]
            """).ToList();
        Assert.Equal(2, messages.Count);
        Assert.Contains("moda:menulook/a gives way to moda:menulook/b, which gives way to moda:menulook/a, so there's no telling which is used. Take one of them out.", messages);
    }

    [Theory]
    [InlineData("""{ "aidyn:menulook/gone": "aidyn:menulook/conversation_line" }""", "looks.aidyn:menulook/gone")]
    [InlineData("""{ "aidyn:menulook/conversation_line": "moda:menulook/gone" }""", "looks.aidyn:menulook/conversation_line")]
    [InlineData("""{ "aidyn:menulook/conversation_line": "aidyn:font/0" }""", "looks.aidyn:menulook/conversation_line")]
    public void ALookThatIsntThereCantBeReplacedOrTakeAPlace(string looks, string path) =>
        Assert.Equal(path, Assert.Single(With($$"""{ "id": "moda:menustyle/x", "name": "X", "lines": 240, "looks": {{looks}} }""").Validate().Problems, p => p.Plugin == "moda").Path);

    [Fact]
    public void AMenuInAStyleThatIsntThereIsRefused() =>
        Assert.Equal("styles.moda:menustyle/gone", Assert.Single(With(Styles("""{ "moda:menustyle/gone": { "height": 240, "root": "box" } }""")).Validate().Problems, p => p.Plugin == "moda").Path);

    [Fact]
    public void AStyleOfAMenusWithNoRootOrHeightIsRefused()
    {
        foreach (var (its, missing) in new[] { ("""{ "height": 240 }""", "root"), ("""{ "root": "box" }""", "height") })
        {
            var problems = PluginSet.LoadWithProblems([Base(), _temp.Mod("moda", $$"""[{ "id": "moda:menustyle/x", "name": "X", "lines": 240 }, {{Styles($$"""{ "moda:menustyle/x": {{its}} }""")}}]""")]).Validate().Problems;
            Assert.Contains(problems, p => p.Record == Conversation && p.Message.Contains(missing, StringComparison.Ordinal));
        }
    }

    /// <summary>Two mods that each give a menu a style, or each change another field of one, don't conflict.</summary>
    [Fact]
    public void TwoModsStylesOfOneMenuBothHold()
    {
        string Mod(string id) => $$"""[{ "id": "{{id}}:menustyle/x", "name": "X", "lines": 240 }, {{Styles($$"""{ "{{id}}:menustyle/x": { "height": 240, "root": "box" } }""")}}]""";
        var set = With(Mod("moda"), Mod("modb"));
        Assert.Empty(set.Conflicts);
        Assert.Empty(set.ValidateHeld().Problems);
        Assert.Equal(["aidyn:menustyle/original", "moda:menustyle/x", "modb:menustyle/x"], set.Get<MenuRecord>(Conversation).Styles!.Keys.Select(k => k.ToString()).Order());
    }

    /// <summary>What's on the screen itself and is in no style is never shown, which a mod is told of and isn't stopped for.</summary>
    [Fact]
    public void AnElementThatNoStyleShowsIsWorthALook()
    {
        Base();
        var session = ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"]));
        session.Edit("Add one", mod => mod.Change(Conversation, json => json["elements"]!["extra"] = new JsonObject { ["width"] = 5, ["height"] = 5 }));
        Assert.Empty(session.Check.Report.All);
        var note = Assert.Single(ModNotes.Of(session));
        Assert.Equal((Conversation, "elements.extra", "extra is never shown: it's in no other element, and none of the menu's styles has it as its root. Put it in box, or give it to a style."), (note.Record, note.Path, note.Says));
        session.Edit("Put it in the box", mod => mod.Change(Conversation, json => json["elements"]!["extra"]!["parent"] = "box"));
        Assert.Empty(ModNotes.Of(session));
    }

    // ---- The schema ----------------------------------------------------------------------------------------------------------

    [Fact]
    public void TheSchemaSpellsOutASizeAndWhatCanBeBound()
    {
        var element = RecordSchema.JsonSchema(typeof(MenuRecord))["properties"]!["elements"]!["additionalProperties"]!["properties"]!;
        Assert.Equal("^(content|fill|\\d+(\\.\\d+)?%)$", (string)element["width"]!["anyOf"]![0]!["pattern"]!);
        var stop = element["width"]!["anyOf"]![1]!["properties"]!["stops"]!["items"]!["prefixItems"]!;
        Assert.Equal(("number,string", "^(content|fill|\\d+(\\.\\d+)?%)$"), (string.Join(",", stop[0]!["type"]!.AsArray()), (string)stop[1]!["pattern"]!));
        // Numbers and flags are what a size can go by, a row's too.
        var by = (string)element["width"]!["anyOf"]![1]!["properties"]!["bind"]!["description"]!;
        Assert.Contains("raised", by, StringComparison.Ordinal);
        Assert.Contains("a row of party's health", by, StringComparison.Ordinal);
        Assert.DoesNotContain("speaker.name", by, StringComparison.Ordinal);
        Assert.Equal(["integer", "string", "array", "null"], element["visible"]!["properties"]!["is"]!["type"]!.AsArray().Select(t => (string)t!));
        var image = element["image"]!["anyOf"]!.AsArray();
        Assert.Equal(["image"], image[0]!["x-refersTo"]!.AsArray().Select(t => (string)t!));
        Assert.Contains("speaker.portrait", (string)image[1]!["properties"]!["bind"]!["description"]!, StringComparison.Ordinal);
        // A look goes by stops alone, each a look's ID, and only a size has a share for each.
        var look = element["look"]!["anyOf"]!.AsArray();
        Assert.Equal(["bind", "stops"], look[1]!["properties"]!.AsObject().Select(p => p.Key));
        foreach (var id in new[] { look[0]!, look[1]!["properties"]!["stops"]!["items"]!["prefixItems"]![1]! })
            Assert.Equal(["menulook"], id["x-refersTo"]!.AsArray().Select(t => (string)t!));
        Assert.Contains("moon.phase", (string)look[1]!["properties"]!["bind"]!["description"]!, StringComparison.Ordinal);
        Assert.Contains("string", element["width"]!["anyOf"]![1]!["properties"]!["each"]!["type"]!.AsArray().Select(t => (string)t!));
        Assert.Equal(["number", "null"], element["x"]!["anyOf"]![1]!["properties"]!["from"]!["type"]!.AsArray().Select(t => (string)t!));
        Assert.Null(element["tint"]!["anyOf"]![1]!["properties"]!["each"]);
        var patch = RecordSchema.JsonSchema(typeof(MenuRecord), patch: true)["properties"]!["elements"]!["additionalProperties"]!;
        Assert.Contains("null", patch["type"]!.AsArray().Select(t => (string)t!));
        Assert.Null(patch["properties"]!["rows"]!["required"]);
    }

    // ---- The form ------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("elements.box.width", "50%", "\"50%\"")]
    [InlineData("elements.box.width", "120", "120")]
    [InlineData("elements.box.width", "Fill", "\"fill\"")]
    [InlineData("elements.box.stack", "Row", "\"Row\"")]
    [InlineData("elements.box.at", "0.5, 0", "[0.5,0]")]
    [InlineData("elements.box.image", "aidyn:image/0x0001", "\"aidyn:image/0x0001\"")]
    [InlineData("elements.box.image", "{speaker.portrait}", "{\"bind\":\"speaker.portrait\"}")]
    [InlineData("elements.box.image", "{speaker.portrait} or aidyn:image/0x0001", "{\"bind\":\"speaker.portrait\",\"otherwise\":\"aidyn:image/0x0001\"}")]
    [InlineData("elements.choices.rows.bind", "choices", "\"choices\"")]
    [InlineData("elements.box.x", "12", "12")]
    [InlineData("elements.box.x", "{speaking} 0: 56; 1: -4", "{\"bind\":\"speaking\",\"stops\":[[0,56],[1,-4]]}")]
    [InlineData("elements.box.opacity", "{speaking}", "{\"bind\":\"speaking\"}")]
    [InlineData("elements.box.width", "{speaking} 0: 10%; 1: 50%", "{\"bind\":\"speaking\",\"stops\":[[0,\"10%\"],[1,\"50%\"]]}")]
    [InlineData("elements.box.x", "{choices} from -10 each 28", "{\"bind\":\"choices\",\"from\":-10,\"each\":28}")]
    [InlineData("elements.box.x", "{choices} each -0.5", "{\"bind\":\"choices\",\"each\":-0.5}")]
    [InlineData("elements.box.width", "{choices} from 10% each 12.5%", "{\"bind\":\"choices\",\"from\":\"10%\",\"each\":\"12.5%\"}")]
    [InlineData("elements.box.look", "aidyn:menulook/conversation_line", "\"aidyn:menulook/conversation_line\"")]
    [InlineData("elements.box.look", "{speaking} 0: aidyn:menulook/conversation_line; 1: aidyn:menulook/conversation_line",
        "{\"bind\":\"speaking\",\"stops\":[[0,\"aidyn:menulook/conversation_line\"],[1,\"aidyn:menulook/conversation_line\"]]}")]
    [InlineData("fadeIn", "13", "13")]
    [InlineData("fadeIn", "{speaking} 0: 5; 1: 13", "{\"bind\":\"speaking\",\"stops\":[[0,5],[1,13]]}")]
    [InlineData("elements.box.tint", "{speaking} 0: 1, 2, 3, 4; 0.5: 5, 6, 7, 8", "{\"bind\":\"speaking\",\"stops\":[[0,[1,2,3,4]],[0.5,[5,6,7,8]]]}")]
    public void AFieldIsTypedOnOneLine(string path, string typed, string written)
    {
        var form = Form();
        var field = FieldPath.Find(path, form.Json!, typeof(MenuRecord));
        form.Write(field, typed);
        var value = field.In(form.Json);
        Assert.Equal(written, value!.ToJsonString());
        // What it's shown as can be typed.
        var type = FormEdits.TypeOf(form.Json, form.Type, field)!;
        Assert.Equal(value.ToJsonString(), FieldText.Read(FieldText.Of(value, type), type)!.ToJsonString());
    }

    [Theory]
    [InlineData("elements.box.width", "wide")]
    [InlineData("elements.box.image", "{speaker.portrait")]
    [InlineData("elements.box.image", "aidyn:font/0")]
    [InlineData("elements.box.x", "{speaking} 0; 1")]
    [InlineData("elements.box.x", "{speaking} or 5")]
    [InlineData("elements.box.visible.bind", "{speaking}")]
    [InlineData("elements.box.x", "{speaking} each 50%")]
    [InlineData("elements.box.x", "{speaking} from 5")]
    [InlineData("elements.box.x", "{speaking} from 5 each")]
    [InlineData("elements.box.width", "{speaking} each wide")]
    [InlineData("elements.box.tint", "{speaking} each 5")]
    [InlineData("elements.box.look", "{speaking} each 5")]
    [InlineData("elements.box.look", "{speaking} 0: aidyn:font/0; 1: aidyn:menulook/conversation_line")]
    public void WhatIsntOneIsRefusedAsItsTyped(string path, string typed)
    {
        var form = Form();
        Assert.Throws<ModEditException>(() => form.Write(FieldPath.Find(path, form.Json!, typeof(MenuRecord)), typed));
    }

    /// <summary>A look's pulse and its picture's edges are given field by field in the form, and are in the mod's files as the guide has them.</summary>
    [Fact]
    public void ALooksPulseAndPictureAreWrittenByTheForm()
    {
        Base();
        _session = ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"]));
        var form = new RecordForm(_session, Line);
        foreach (var (path, typed) in new[] { ("chosen.pulse.color", "255, 120, 60, 255"), ("chosen.pulse.ticks", "60"), ("picture.corners.topLeft", "4"), ("picture.feather.left", "8") })
        {
            var at = FieldPath.Root;
            foreach (var name in path.Split('.'))
            {
                // Each group is made as it's opened.
                if (!at.IsRoot && at.In(form.Json) is null)
                    form.Make(at);
                at = at.Field(name);
            }
            form.Write(at, typed);
        }
        var look = _session.Plugins.Get<MenuLookRecord>(Line);
        Assert.Equal(new ColorPulse(new Rgba(255, 120, 60, 255), 60), look.Chosen!.Pulse);
        Assert.Equal(new PictureStyle(new BoxCorners(TopLeft: 4), new BoxSides(Left: 8)), look.Picture);
        Assert.Empty(_session.Plugins.ValidateHeld().Problems);
        // The cursor's row can have a picture of its own, which comes first and which the look's is written as.
        var schema = RecordSchema.JsonSchema(typeof(MenuLookRecord))["properties"]!["chosen"]!["properties"]!["picture"]!["properties"]!.AsObject();
        Assert.Equal(["corners", "feather", "ramp", "tint", "pulse"], schema.Select(p => p.Key));
        Assert.Equal(["topLeft", "topRight", "bottomRight", "bottomLeft"], schema["corners"]!["properties"]!.AsObject().Select(p => p.Key));
    }

    /// <summary>A look is picked as any link is, one that goes by something names all it can be, and a look given another ID is followed to each.</summary>
    [Fact]
    public void ALookThatGoesByAFlagIsPickedNamedAndFollowed()
    {
        var form = Form();
        var at = FieldPath.Find("elements.box.look", form.Json!, typeof(MenuRecord));
        form.Link(at, new LinkPick(Line));
        Assert.Equal(("\"aidyn:menulook/conversation_line\"", null), (at.In(form.Json)!.ToJsonString(), form.Broken(form.At(at)!)));
        Assert.Throws<ModEditException>(() => form.Link(at, new LinkPick(RecordId.Parse("aidyn:font/0"))));
        var own = RecordId.Parse("mm:menulook/own");
        _session!.Edit("Add it", m => m.Set(own, new JsonObject { ["id"] = own.ToString(), ["color"] = new JsonArray(1, 2, 3, 255) }));
        form.Write(at, "{speaking} 0: aidyn:menulook/conversation_line; 1: mm:menulook/own");
        Assert.Equal([Line, own], RecordForm.LinksIn(form.At(at)!));
        _session.Edit("Rename it", m => m.Rename(new NewIds(new Dictionary<RecordId, RecordId> { [own] = RecordId.Parse("mm:menulook/mine") })));
        Assert.Equal([Line, RecordId.Parse("mm:menulook/mine")], RecordForm.LinksIn(form.At(at)!));
        Assert.Empty(_session.Plugins.ValidateHeld().Problems);
    }

    /// <summary>Two mods that each change a picture's edges are both seen, as each field is its own.</summary>
    [Fact]
    public void APicturesEdgesMergeByTheField()
    {
        const string Of = "\"patch\": \"aidyn:menulook/conversation_line\", \"picture\": ";
        var set = With($$"""{ {{Of}}{ "corners": { "topLeft": 4 } } }""", $$"""{ {{Of}}{ "corners": { "topRight": 6 }, "feather": { "top": 2 } } }""");
        Assert.Empty(set.Conflicts);
        Assert.Equal(new PictureStyle(new BoxCorners(4, 6), new BoxSides(Top: 2)), set.Get<MenuLookRecord>(Line).Picture);
    }

    [Fact]
    public void AnElementIsAddedByItsName()
    {
        var form = Form();
        var name = form.AddEntry(FieldPath.Find("elements", form.Json!, typeof(MenuRecord)), "name");
        // It's in what the menu shows, until it's put elsewhere.
        Assert.Equal("box", _session!.Plugins.Get<MenuRecord>(Conversation).Elements["name"].Parent);
        form.Write(name.Field("parent"), "box");
        Assert.Equal("box", _session!.Plugins.Get<MenuRecord>(Conversation).Elements["name"].Parent);
        Assert.Equal(["elements.name"], Assert.Single(_session.Changes).Fields.Select(f => f.Path));
    }

    /// <summary>A menu that's made in the editor is in a style from the first, and what's added to it is in what that shows, so that there's never one that's sound and shows nothing.</summary>
    [Fact]
    public void ANewMenuHasAStyleAndWhatsAddedToItIsSeen()
    {
        Base();
        _session = ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"]));
        var id = RecordId.Parse("mm:menu/mine");
        _session.Create(id);
        var form = new RecordForm(_session, id);
        FieldPath At(string path) => FieldPath.Find(path, form.Json!, typeof(MenuRecord));
        form.AddEntry(At("elements"), "box");
        var menu = _session.Plugins.Get<MenuRecord>(id);
        Assert.Equal(new MenuElement(Width: MenuSize.Percent(100), Height: MenuSize.Percent(100)), menu.Elements["screen"]);
        Assert.Equal(new MenuElement("screen"), menu.Elements["box"]);
        Assert.Equal([KeyValuePair.Create(RecordId.Named(RecordTypes.MenuStyle, "original"), new MenuInStyle(240, "screen"))], menu.Styles!);

        // A style of its own, which is new too, shows the same until it's told otherwise.
        var style = RecordId.Parse("mm:menustyle/tall");
        _session.Create(style, name: "Tall");
        Assert.Equal(new MenuStyleRecord(style, "Tall", 240), _session.Plugins.Get<MenuStyleRecord>(style));
        new RecordForm(_session, style).Write(FieldPath.Root.Field("lines"), "480");
        form.AddEntry(At("styles"), style.ToString());
        Assert.Equal(new MenuInStyle(480, "screen"), _session.Plugins.Get<MenuRecord>(id).Styles![style]);
        Assert.Empty(_session.Check.Report.All);
        Assert.Empty(ModNotes.Of(_session));

        // One written by hand with neither gets both with its first element, and the next is in that.
        var bare = RecordId.Parse("mm:menu/bare");
        _session.SetJson(bare, """{ "id": "mm:menu/bare", "kind": "Conversation", "resolution": "Lines", "elements": {} }""");
        form = new RecordForm(_session, bare);
        form.AddEntry(At("elements"), "a");
        form.AddEntry(At("elements"), "b");
        menu = _session.Plugins.Get<MenuRecord>(bare);
        Assert.Equal((null, "a", "a", 240), (menu.Elements["a"].Parent, menu.Elements["b"].Parent, Assert.Single(menu.Styles!).Value.Root, menu.Styles!.Values.First().Height));
    }

    private ModSession? _session;

    private RecordForm Form()
    {
        Base();
        return new(_session = ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"])), Conversation);
    }

    /// <summary>docs/systems/menus.md's tables name every value a menu can show, and every field an element has.</summary>
    [Fact]
    public void TheDocsTablesHaveEveryValueAndField()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "HBHT.slnx")))
            root = Path.GetDirectoryName(root)!;
        string Doc(string file) => File.ReadAllText(Path.Combine(root, "docs", "systems", file));
        var (models, format) = (Doc("menu-models.md"), Doc("menus.md"));
        foreach (var model in MenuModels.All)
        {
            // To the end, as what the Party tab's windows share comes after them.
            var from = models.IndexOf($"\n## `{model.Kind}`", StringComparison.Ordinal);
            Assert.True(from > 0, $"{model.Kind} has no table");
            var section = models[from..];
            Assert.All(model.Values, v => Assert.Contains($"| `{Slotless(v.Name)}` | {(v.Kind == MenuValueKind.Image ? "picture" : v.Kind.ToString().ToLowerInvariant())} |", section, StringComparison.Ordinal));
            // Lists that have the same are in one row together.
            Assert.All(model.Lists, l => Assert.All(l.Values, v => Assert.Matches($@"\| (`[^`]+`, )*`{Regex.Escape(l.Name)}`(, `[^`]+`)*: `{Regex.Escape(Slotless(v.Name))}` \|", section)));
        }
        Assert.All(RecordSchema.Properties(typeof(MenuElement)).Keys, f => Assert.Contains($"`{f}`", format, StringComparison.Ordinal));

        // What's worn is said once, for the weapon's slot.
        static string Slotless(string name) => MenuModels.Slots.Aggregate(name, (n, slot) => n.Replace(MenuModels.Worn + slot, MenuModels.Worn + MenuModels.Slots[0], StringComparison.Ordinal));
    }

    // ---- Values --------------------------------------------------------------------------------------------------------------

    [Fact]
    public void AMenuReadsBackAsItsWritten()
    {
        var set = With();
        var menu = set.Get<MenuRecord>(Conversation);
        Assert.Equal(new Vector2(0.5f, 1), menu.Elements["box"].At);
        Assert.True(JsonNode.DeepEquals(set.GetJson(Conversation), JsonSerializer.SerializeToNode(menu, PluginJson.Options)));
    }

    [Fact]
    public void RenamingALookRenamesItInItsMenus()
    {
        Base();
        var session = ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"]));
        session.Create(RecordId.Parse("mm:menulook/a"), RecordId.Named(RecordTypes.MenuLook, "conversation_line"));
        session.Edit("Use it", mod => mod.Change(Conversation, json => json["elements"]!["line"]!["look"] = "mm:menulook/a"));
        Assert.Contains(session.Catalog.ReferencesTo(RecordId.Parse("mm:menulook/a")), r => r.From == Conversation);
    }

    // ---- In the editor -------------------------------------------------------------------------------------------------------

    /// <summary>What can't be read is left out field by field, so that the rest can be shown.</summary>
    [Fact]
    public void WhatCantBeReadOfAMenuIsLeftOutOfWhatsShown()
    {
        var menu = MenuRecord.WhatReads(JsonNode.Parse("""
            { "id": "mm:menu/a", "kind": "Conversation", "resolution": "Big", "fadeIn": 3,
              "styles": { "mm:menustyle/a": { "height": 240, "root": "box" }, "mm:menustyle/b": { "height": "tall", "root": "box" }, "nonsense": { "height": 240, "root": "box" }, "mm:menustyle/c": 5, "mm:menustyle/d": { "height": 240 } }, "elements": {
              "box": { "width": "wide", "x": 5, "at": [0.5, "x"], "padding": { "left": 4 } }, "line": { "parent": "box", "text": "{line}", "stack": "Pile" }, "none": 7 } }
            """)!.AsObject())!;
        Assert.Equal((MenuResolution.Lines, 3), (menu.Resolution, menu.FadeIn?.Given));
        Assert.Equal(["box", "line"], menu.Elements.Keys);
        Assert.Equal([KeyValuePair.Create(RecordId.Parse("mm:menustyle/a"), new MenuInStyle(240, "box")), KeyValuePair.Create(RecordId.Parse("mm:menustyle/d"), new MenuInStyle(240, null!))], menu.Styles!);
        Assert.Equal(new MenuElement(X: 5, Padding: new MenuSides(Left: 4)), menu.Elements["box"]);
        Assert.Equal(new MenuElement("box", Text: "{line}"), menu.Elements["line"]);
        foreach (var kind in new[] { "", "\"kind\": \"Nothing\",", "\"kind\": 77,", "\"kind\": {}," })
            Assert.Null(MenuRecord.WhatReads(JsonNode.Parse($$"""{ {{kind}} "id": "mm:menu/a", "elements": {} }""")!.AsObject()));
    }

    [Fact]
    public void ASoundMenuReadsWhole()
    {
        var set = With();
        Assert.Equal(JsonSerializer.Serialize(set.Get<MenuRecord>(Conversation), PluginJson.Options), JsonSerializer.Serialize(MenuRecord.WhatReads(set.GetJson(Conversation)!), PluginJson.Options));
    }

    [Fact]
    public void AnElementFoldedUpSaysWhatItsIn()
    {
        Base();
        var session = ModSession.Browse(_temp.Root);
        var form = new RecordForm(session, Conversation);
        var words = form.Words.Of(form.At(FieldPath.Root.Field("elements").Entry("line"))!.Value, FieldType.Of(typeof(MenuElement)));
        Assert.StartsWith("in box, width fill", words, StringComparison.Ordinal);
        // With each folded up at first, as the menu's page has them, there's a row for each.
        var rows = new FormRows(form) { StartsFolded = f => f.Path.Parent?.Text == "elements" };
        rows.OpenSome();
        Assert.True(rows.IsOpen(FieldPath.Root.Field("elements")));
        Assert.All(form.In(form.At(FieldPath.Root.Field("elements"))!), e => Assert.False(rows.IsOpen(e.Path)));
    }
}
