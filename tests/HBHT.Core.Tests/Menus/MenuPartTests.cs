using System.Text.Json;
using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.Menus.MenuWorld;

namespace HBHT.Core.Tests.Menus;

/// <summary>Parts that menus hold, and what fades as one picture (docs/systems/menus.md#parts).</summary>
public sealed class MenuPartTests(MenuWorld world) : IClassFixture<MenuWorld>, IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>A run of the menu <c>aidyn:menu/conversation</c> once a mod with some records is over the base.</summary>
    private MenuRun Run(string records, IMenuModel model)
    {
        var run = new MenuRun(PluginSet.Load([world.Folder, _temp.Mod("m", records)]), model);
        run.Resize(320, 240);
        run.Update();
        return run;
    }

    private const string Card = """
        { "id": "m:menu/card", "kind": "Part", "resolution": "Lines",
          "parameters": { "title": { "kind": "Text" }, "wide": { "kind": "Number", "otherwise": 50 }, "lit": { "kind": "Flag", "otherwise": false }, "face": { "kind": "Image" } },
          "elements": {
            "box": { "look": "aidyn:menulook/conversation_line", "width": { "bind": "wide" }, "stack": "Column" },
            "name": { "parent": "box", "text": "{title}", "look": "aidyn:menulook/slow" },
            "face": { "parent": "box", "order": 1, "image": { "bind": "face" }, "visible": { "bind": "face" } },
            "light": { "parent": "box", "order": 2, "text": "a", "look": "aidyn:menulook/slow", "visible": { "bind": "lit" } },
            "room": { "parent": "box", "order": 3, "slot": true } } }
        """;

    private static string Menu(string elements) => $$"""{ "patch": "aidyn:menu/conversation", "elements": { "a": null, {{elements}} }, "styles": { "aidyn:menustyle/original": { "root": "top" } } }""";

    private static (int, int, int, int) At(MenuPiece p) => (p.Box.Left, p.Box.Top, p.Box.Right - p.Box.Left, p.Box.Bottom - p.Box.Top);

    [Fact]
    public void APartIsLaidOutInEachElementThatHoldsItWithWhatThatTellsIt()
    {
        var run = Run($$"""
            [{{Card}}, {{Menu("""
                "top": { "stack": "Column", "width": 200, "height": 200 },
                "one": { "parent": "top", "menu": "m:menu/card", "with": { "title": "ab", "wide": 80 } },
                "two": { "parent": "top", "order": 1, "menu": "m:menu/card", "with": { "title": { "bind": "speaker.name" }, "face": { "bind": "speaker.portrait" }, "lit": { "bind": "speaking" } } },
                "inside": { "parent": "two", "text": "{line}", "look": "aidyn:menulook/slow" }
                """)}}]
            """, new TestModel { Name = "c", Portrait = Small, Speaking = true, Line = "dd" });
        Assert.Equal(["one.box", "one.name", "two.box", "two.name", "two.face", "two.light", "inside"], run.Pieces.Select(p => p.Element));
        var by = run.Pieces.ToDictionary(p => p.Element);
        Assert.Equal((0, 0, 80, 11), At(by["one.box"]));
        // Its name, its picture, 8 tall, its light and what's in its slot, each a line of 11 but the picture.
        Assert.Equal((0, 11, 50, 41), At(by["two.box"]));
        Assert.Equal((0, 41), (by["inside"].Box.Left, by["inside"].Box.Top));
        Assert.Equal(2, by["inside"].Text!.Glyphs.Count);
        Assert.Single(by["two.name"].Text!.Glyphs);
    }

    [Fact]
    public void APartInAListsRowIsToldOfItsRowAndCanHoldAnother()
    {
        var run = Run($$"""
            [{{Card}}, { "id": "m:menu/row", "kind": "Part", "resolution": "Lines", "parameters": { "says": { "kind": "Text" } }, "elements": {
                "card": { "menu": "m:menu/card", "with": { "title": { "bind": "says" } } }, "more": { "parent": "card", "slot": true } } }, {{Menu("""
                "top": { "width": 200, "height": 200, "stack": "Column", "rows": { "bind": "choices", "as": "choice" } },
                "row": { "parent": "top", "menu": "m:menu/row", "with": { "says": { "bind": "choice.text" } } },
                "number": { "parent": "row", "text": "{choice.text}{choice.text}", "look": "aidyn:menulook/slow" }
                """)}}]
            """, new TestModel { Choices = ["a", "bb"] });
        Assert.Equal([("row.card.box", 0, 0), ("row.card.name", 0, 1), ("number", 0, 2), ("row.card.box", 1, 0), ("row.card.name", 1, 2), ("number", 1, 4)],
            run.Pieces.Select(p => (p.Element, p.Row, p.Text?.Glyphs.Count ?? 0)));
        Assert.Equal(22, run.Pieces.First(p => p.Row == 1).Box.Top);
    }

    [Fact]
    public void AMovingValueReachesWhatGoesByItThroughEveryPart()
    {
        var parts = """
            { "id": "n:menu/needle", "kind": "Part", "resolution": "Lines", "parameters": { "way": { "kind": "Measure", "moves": true } }, "elements": {
                "it": { "image": "aidyn:image/0x0002", "turn": { "bind": "way" }, "opacity": { "bind": "way", "stops": [[0, 0], [100, 1]] } } } },
            { "id": "n:menu/dial", "kind": "Part", "resolution": "Lines", "parameters": { "angle": { "kind": "Measure", "moves": true } }, "elements": { "needle": { "menu": "n:menu/needle", "with": { "way": { "bind": "angle" } } } } }
            """;
        var set = PluginSet.Load([world.Folder, _temp.Mod("n", $"[{parts}]")]);
        var hud = new HudModel();
        var run = new MenuRun(set, hud, MenuWorld.Menu(("live", new(Menu: Dial, With: Told(new("heading", null)))), ("still", new(Menu: Dial, With: Told(new(null, 25f))))) with { Kind = MenuKind.TrekHud });
        run.Resize(320, 240);
        hud.Heading = 50;
        run.Update();
        var (live, still) = (run.DrawnOf(0), run.DrawnOf(1));
        Assert.Equal((50, 0.5f), (live.Turn, live.Opacity));
        Assert.Equal((25, 0.25f), (still.Turn, still.Opacity));
        var laid = run.Layouts;
        hud.Heading = 75;
        Assert.True(run.Update());
        Assert.Equal((75, 0.75f), (run.DrawnOf(0).Turn, run.DrawnOf(0).Opacity));
        Assert.Equal(laid, run.Layouts);

        static Dictionary<string, MenuValue<MenuGiven>> Told(MenuValue<MenuGiven> angle) => new() { ["angle"] = angle };
    }

    private static readonly RecordId Dial = RecordId.Parse("n:menu/dial");

    /// <summary>What the game refuses, which the editor shows what it can of.</summary>
    [Fact]
    public void ARingOfPartsEndsAndSoDoOnesThatWouldBeEndlesslyMany()
    {
        // Each holds the next eight times over, twelve deep.
        var many = string.Join(", ", Enumerable.Range(0, 12).Select(i => $$"""{ "id": "r:menu/p{{i}}", "kind": "Part", "resolution": "Lines", "elements": { {{string.Join(", ", Enumerable.Range(0, 8).Select(n => $$"""
            "e{{n}}": { "text": "a", "look": "aidyn:menulook/slow", "menu": "r:menu/p{{i + 1}}" }
            """))}} } }"""));
        var set = PluginSet.Load([world.Folder, _temp.Mod("r", $$"""
            [{{many}}, { "id": "r:menu/p12", "kind": "Part", "resolution": "Lines", "elements": { "e": { "text": "a", "look": "aidyn:menulook/slow" } } },
             { "id": "r:menu/ring", "kind": "Part", "resolution": "Lines", "elements": { "e": { "text": "a", "look": "aidyn:menulook/slow" }, "again": { "menu": "r:menu/ring" } } }]
            """)]);
        foreach (var (id, count) in new[] { ("r:menu/p0", MenuRecord.MostInAll), ("r:menu/ring", 1) })
        {
            var run = new MenuRun(set, new TestModel(), MenuWorld.Menu(("in", new(Menu: RecordId.Parse(id)))));
            run.Update();
            Assert.InRange(run.Pieces.Count, 1, count);
        }
    }

    [Fact]
    public void WhatsInAGroupIsDrawnSolidAndTheGroupFades()
    {
        var hud = new HudModel { Heading = 50 };
        var half = new MenuValue<float>("heading", null, [new(0, 0), new(100, 1)]);
        var run = world.Run(hud, MenuWorld.Menu(
            ("all", new(Opacity: new(null, 0.5f))),
            ("group", new("all", Group: true, Look: Look, Width: MenuSize.Pixels(40), Height: MenuSize.Pixels(40), Opacity: half)),
            ("in", new("group", Look: Look, Width: MenuSize.Pixels(10), Height: MenuSize.Pixels(10), Opacity: new(null, 0.8f), Glide: 4)),
            ("nested", new("group", 1, Group: true, Look: Look, Width: MenuSize.Pixels(10), Height: MenuSize.Pixels(10), Opacity: half)),
            ("after", new("all", 1, Look: Look, Width: MenuSize.Pixels(10), Height: MenuSize.Pixels(10)))) with { Kind = MenuKind.TrekHud });
        Assert.Equal(["group", "in", "nested", "after"], run.Pieces.Select(p => p.Element));
        var group = run.Pieces[0].Group;
        Assert.NotNull(group);
        Assert.Equal(("group", 0.25f), (group.Element, group.Opacity));
        Assert.Equal([group, group, group, null], run.Pieces.Select(p => p.Group));
        Assert.Equal([1, 0.8f, 0.5f, 0.5f], Enumerable.Range(0, 4).Select(i => run.DrawnOf(i).Opacity));
        hud.Heading = 100;
        Assert.True(run.Update());
        Assert.Equal(0.5f, group.Opacity);
        Assert.Equal([1, 0.8f, 1, 0.5f], Enumerable.Range(0, 4).Select(i => run.DrawnOf(i).Opacity));
    }
}
