using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.Menus.MenuWorld;

namespace HBHT.Core.Tests.Menus;

/// <summary>What menus can do at once: lists, presses, changes and glides in parts, in their slots and in what moves, fades as one or is cut off by a track (docs/systems/menus.md).</summary>
public sealed class MenuTogetherTests(MenuWorld world) : IClassFixture<MenuWorld>, IDisposable
{
    /// <summary>Two lists with cursors, a number and what can be asked for.</summary>
    private sealed class TwoLists : IMenuModel
    {
        private static readonly MenuListInfo[] Lists =
            [.. new[] { "left", "right" }.Select(n => new MenuListInfo(n, "A list.", HasCursor: true, [new("text", MenuValueKind.Text, "What it says."), new("wide", MenuValueKind.Number, "How wide it is.")], Key: "text"))];

        public MenuModel Declared { get; } = new(MenuKind.Popup, "the test's",
            [new("page", MenuValueKind.Number, "Which page."), new("title", MenuValueKind.Text, "What's on it."), new("place", MenuValueKind.Measure, "Where it is.", IsMoving: true)],
            Lists, Commands: [new("accept", "Takes it."), new("take", "Takes a row.", MenuCommandTakes.Row, "left"), new("volume", "Sets it.", MenuCommandTakes.Share)]);

        public MenuKind Kind => MenuKind.Popup;
        public int Ticks { get; set; }
        public bool Shown => true;
        public int ShownFrom => 0;
        public int StartedFrom => 0;
        public int Version { get; set; } = 1;
        public int Page { get; set; }
        public string Title { get; set; } = "a";
        public float Place { get; set; }
        public Dictionary<string, int> On { get; } = new() { ["left"] = 0, ["right"] = 0 };
        public Dictionary<string, string[]> Rows { get; } = new() { ["left"] = Many(10), ["right"] = Many(10) };

        private static string[] Many(int count) => [.. Enumerable.Range(1, count).Select(i => new string('a', i))];

        public object? Value(string name) => name switch { "page" => Page, "title" => Title, "place" => Place, _ => throw new ArgumentException(name) };
        public float Moving(string name) => Place;
        int IMenuModel.Rows(string list) => Rows[list].Length;
        public int Cursor(string list) => On[list];
        public object? Value(string list, int row, string name) => name == "text" ? Rows[list][row] : 10 * (row + 1);
    }

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>A run of <c>t:menu/it</c>, all of whose records the game would take.</summary>
    private MenuRun Run(TwoLists model, string elements, string more = "", string menu = "")
    {
        var set = PluginSet.Load([world.Folder, _temp.Mod("t", $$"""
            [{{Frame}}, {{Bar}}{{more}}, { "id": "t:menu/it", "kind": "Popup", "resolution": "Lines", {{menu}} "styles": { "aidyn:menustyle/original": { "height": 240, "root": "top" } }, "elements": { {{elements}} } }]
            """)]);
        var record = set.TryGet<MenuRecord>(RecordId.Parse("t:menu/it"))!;
        // The game takes them all.
        Assert.Empty(set.All<MenuRecord>("menu").Where(m => m.Id.Namespace == "t").SelectMany(m => m == record ? MenuRules.Problems(m, set, model.Declared) : MenuRules.Problems(m, set)));
        var run = new MenuRun(set, model, record);
        run.Resize(320, 240);
        run.Update();
        return run;
    }

    /// <summary>A title over a slot of 100 by 33, with a mark while there's more of what's in it.</summary>
    private const string Frame = """
        { "id": "t:menu/frame", "kind": "Part", "resolution": "Lines",
          "parameters": { "title": { "kind": "Text" }, "more": { "kind": "Flag", "otherwise": false }, "asks": { "kind": "Command" } },
          "elements": {
            "whole": { "width": 100, "height": 55, "group": true, "look": "aidyn:menulook/conversation_line" },
            "title": { "parent": "whole", "width": "fill", "text": "{title}", "look": "aidyn:menulook/slow", "press": "asks", "change": { "on": "title", "ticks": 10 } },
            "room": { "parent": "whole", "y": 11, "width": 100, "height": 33, "slot": true, "clip": {} },
            "more": { "parent": "whole", "y": 44, "text": "d", "look": "aidyn:menulook/slow", "visible": { "bind": "more" } } } }
        """;

    /// <summary>A bar that's as wide as it's told, which goes there, and that a press across sets.</summary>
    private const string Bar = """
        { "id": "t:menu/bar", "kind": "Part", "resolution": "Lines", "parameters": { "wide": { "kind": "Number" }, "sets": { "kind": "Command" } },
          "elements": { "bar": { "width": 100, "height": 11, "press": "sets" }, "fill": { "parent": "bar", "width": { "bind": "wide" }, "height": 11, "look": "aidyn:menulook/conversation_line", "glide": 10 } } }
        """;

    private const string Framed = """
        "top": { "width": 320, "height": 240 },
        "one": { "parent": "top", "menu": "t:menu/frame", "with": { "title": { "bind": "title" }, "more": { "bind": "left.below" }, "asks": "accept" } },
        "one_list": { "parent": "one", "width": 100, "height": 33, "stack": "Column", "rows": { "bind": "left", "as": "row" }, "scroll": { "ticks": 10 } },
        "one_row": { "parent": "one_list", "text": "{row.text}", "look": "aidyn:menulook/conversation_line", "press": "take" },
        "two": { "parent": "top", "x": 200, "menu": "t:menu/frame", "with": { "title": "d", "more": { "bind": "right.below" } } },
        "two_list": { "parent": "two", "width": 100, "height": 33, "stack": "Column", "rows": { "bind": "right", "as": "row" }, "scroll": { "ticks": 10 } },
        "two_row": { "parent": "two_list", "text": "{row.text}", "look": "aidyn:menulook/conversation_line" }
        """;

    private static void Tick(MenuRun run, TwoLists model, int ticks = 1)
    {
        for (var i = 0; i < ticks; i++)
        {
            model.Ticks++;
            run.Update();
        }
    }

    /// <summary>The rows of an element that are seen in its list's window, by how many letters they have, and how far down each is drawn.</summary>
    private static List<(int Letters, float Top)> Rows(MenuRun run, string element) =>
        [.. Enumerable.Range(0, run.Pieces.Count).Where(i => run.Pieces[i].Element == element && run.DrawnOf(i) is { Opacity: > 0, Clip: { } clip } now && now.Box.Bottom > clip.Top && now.Box.Top < clip.Bottom)
            .Select(i => (run.Pieces[i].Text!.Glyphs.Count, run.DrawnOf(i).Box.Top))];

    private static bool HasPiece(MenuRun run, string element) => run.Pieces.Any(p => p.Element == element);

    [Fact]
    public void TheSamePartTwiceHasAListOfItsOwnInEachSlot()
    {
        var model = new TwoLists();
        var run = Run(model, Framed);
        Assert.Equal([(1, 11f), (2, 22f), (3, 33f)], Rows(run, "one_row"));
        Assert.Equal(Rows(run, "one_row"), Rows(run, "two_row"));
        Assert.True(HasPiece(run, "one.more") && HasPiece(run, "two.more"));

        // The cursor takes one down, and the wheel the other, each on its way by its own ticks.
        (model.On["left"], model.Version) = (9, 2);
        Tick(run, model, 10);
        Assert.Equal([8, 9, 10], Rows(run, "one_row").Select(r => r.Letters));
        Assert.Equal([1, 2, 3], Rows(run, "two_row").Select(r => r.Letters));
        Assert.False(HasPiece(run, "one.more"));
        Assert.True(HasPiece(run, "two.more"));
        Assert.True(run.Turn(210, 20, 2, out _));
        Assert.False(run.ScrollsAt(150, 20));
        Tick(run, model, 5);
        Assert.Equal([(2, 11f), (3, 22f), (4, 33f)], Rows(run, "two_row"));
        Tick(run, model, 5);
        Assert.Equal([3, 4, 5], Rows(run, "two_row").Select(r => r.Letters));
        Assert.Equal([8, 9, 10], Rows(run, "one_row").Select(r => r.Letters));
    }

    [Fact]
    public void OneListInTwoPlacesScrollsInEachAndHasMoreIfEitherDoes()
    {
        var model = new TwoLists();
        var run = Run(model, Framed.Replace("\"bind\": \"right", "\"bind\": \"left"));
        Assert.True(run.Turn(10, 20, 7, out _));
        Tick(run, model, 10);
        Assert.Equal([8, 9, 10], Rows(run, "one_row").Select(r => r.Letters));
        Assert.Equal([1, 2, 3], Rows(run, "two_row").Select(r => r.Letters));
        Assert.True(HasPiece(run, "one.more"));
        // Pointed at in one, the other goes there.
        run.Hold("left", 7);
        (model.On["left"], model.Version) = (7, 2);
        Tick(run, model, 10);
        Assert.Equal([8, 9, 10], Rows(run, "one_row").Select(r => r.Letters));
        Assert.Equal([6, 7, 8], Rows(run, "two_row").Select(r => r.Letters));
        Assert.True(run.Turn(210, 20, 7, out _));
        Tick(run, model, 10);
        Assert.False(HasPiece(run, "one.more"));
    }

    [Fact]
    public void APressInAPartAsksForWhatThePartIsToldAndOneInItsSlotForItsOwn()
    {
        var model = new TwoLists();
        var run = Run(model, Framed + """
            , "loud": { "parent": "top", "y": 100, "menu": "t:menu/bar", "with": { "wide": { "bind": "page" }, "sets": "volume" } }
            """);
        Assert.Equal(new MenuPress("one.title", "accept", 0, null, -1), run.PressAt(5, 5));
        // The second is told nothing to ask for.
        Assert.Null(run.PressAt(205, 5));
        Assert.Equal(new MenuPress("one_row", "take", 1, "left", 1), run.PressAt(3, 25));
        Assert.Equal(new MenuPress("loud.bar", "volume", 250, null, -1), run.PressAt(25, 105));
        // Cut off by the list's window, the fourth row is there and can't be pressed.
        Assert.Null(run.PressAt(3, 46));
    }

    [Fact]
    public void ARowThatHoldsAPartHasItsOwnPressAndGlidesWithIt()
    {
        var model = new TwoLists();
        var run = Run(model, """
            "top": { "width": 320, "height": 240 },
            "list": { "parent": "top", "width": 100, "height": 33, "stack": "Column", "rows": { "bind": "left", "as": "row" }, "scroll": { "ticks": 10 } },
            "holder": { "parent": "list", "menu": "t:menu/bar", "with": { "wide": { "bind": "row.wide" }, "sets": "take" }, "glide": 10 }
            """);
        Assert.Equal([10, 20, 30], run.Pieces.Take(3).Select(p => p.Box.Right));
        Assert.Equal(new MenuPress("holder.bar", "take", 2, "left", 2), run.PressAt(50, 25));
        // Two change places, and what each holds goes with it, and grows by a glide of its own.
        (model.Rows["left"][0], model.Rows["left"][1], model.Version) = (model.Rows["left"][1], model.Rows["left"][0], 2);
        run.Update();
        Assert.Equal([(11f, 20f), (0f, 10f)], run.Pieces.Take(2).Select((_, i) => (run.DrawnOf(i).Box.Top, run.DrawnOf(i).Box.Right)));
        Tick(run, model, 5);
        Assert.Equal([(5.5f, 15f), (5.5f, 15f)], run.Pieces.Take(2).Select((_, i) => (run.DrawnOf(i).Box.Top, run.DrawnOf(i).Box.Right)));
        Tick(run, model, 5);
        Assert.Equal([(0f, 10f), (11f, 20f)], run.Pieces.Take(2).Select((_, i) => (run.DrawnOf(i).Box.Top, run.DrawnOf(i).Box.Right)));
    }

    [Fact]
    public void ARowsHeightGoesByWhatThePartInItIsToldAndByWhatsInItsSlot()
    {
        var model = new TwoLists();
        model.Rows["left"] = ["a", "a", "a"];
        var run = Run(model, """
            "top": { "width": 320, "height": 240 },
            "list": { "parent": "top", "width": 20, "height": 100, "stack": "Column", "rows": { "bind": "left", "as": "row" }, "scroll": {} },
            "told": { "parent": "list", "width": "fill", "menu": "t:menu/says", "with": { "says": { "bind": "row.text" } } },
            "slotted": { "parent": "told", "width": "fill", "wrap": true, "text": "{title}", "look": "aidyn:menulook/slow" }
            """, """
            , { "id": "t:menu/says", "kind": "Part", "resolution": "Lines", "parameters": { "says": { "kind": "Text" } }, "elements": {
                "says": { "width": "fill", "stack": "Column" }, "words": { "parent": "says", "width": "fill", "wrap": true, "text": "{says}", "look": "aidyn:menulook/slow" }, "rest": { "parent": "says", "order": 1, "width": "fill", "slot": true } } }
            """);
        Assert.Equal([0, 22, 44], Tops());
        (model.Rows["left"][0], model.Version) = ("aaa aaa", 2);
        Tick(run, model);
        Assert.Equal([0, 33, 55], Tops());
        // Every row has it, and none says anything of its own that's otherwise.
        (model.Title, model.Version) = ("bb bb bb", 3);
        Tick(run, model);
        Assert.Equal([0, 55, 99], Tops());

        IEnumerable<int> Tops() => run.Pieces.Where(p => p.Element == "told.words").Select(p => p.Box.Top);
    }

    /// <summary>What an element showed goes on being on the picture that it's on now, and in the order it's drawn in, so that a view has one picture for each.</summary>
    [Fact]
    public void WhatChangesInAGroupGoesOnInItAndAGroupThatChangesHasAPictureForEach()
    {
        var model = new TwoLists();
        var run = Run(model, Framed);
        (model.Title, model.Version) = ("bb", 2);
        Tick(run, model, 4);
        List<int> titles = [.. Enumerable.Range(0, run.Pieces.Count).Where(i => run.Pieces[i].Element == "one.title")];
        Assert.Equal([0.6f, 0.4f], titles.Select(i => MathF.Round(run.DrawnOf(i).Opacity, 3)));
        var group = run.Pieces.First(p => p.Element == "one.whole").Group;
        Assert.All(titles, i => Assert.Same(group, run.Pieces[i].Group));

        model = new TwoLists();
        run = Run(model, """
            "top": { "width": 320, "height": 240, "opacity": 0.5 },
            "page": { "parent": "top", "change": { "on": "page", "ticks": 10 }, "group": true },
            "text": { "parent": "page", "text": "{title}", "look": "aidyn:menulook/conversation_line" },
            "still": { "parent": "page", "order": 1, "opacity": 0.5, "text": "d", "look": "aidyn:menulook/conversation_line" }
            """);
        (model.Page, model.Title, model.Version) = (1, "bb", 2);
        Tick(run, model, 4);
        var groups = run.Pieces.Select(p => p.Group!).Distinct().ToList();
        Assert.Equal(["text", "still", "text", "still"], run.Pieces.Select(p => p.Element));
        Assert.Equal([0.3f, 0.2f], groups.Select(g => MathF.Round(g.Opacity, 3)));
        Assert.Equal([1, 0.5f, 1, 0.5f], run.Pieces.Select((_, i) => run.DrawnOf(i).Opacity));
        Tick(run, model, 6);
        Assert.Equal([0f, 0.5f], groups.Select(g => MathF.Round(g.Opacity, 3)));
    }

    /// <summary>A tab that slides under an edge that a track moves, with a list in it that scrolls and changes.</summary>
    private const string Tabs = """
        "top": { "width": 320, "height": 240 },
        "paper": { "parent": "top", "width": 320, "height": 240, "group": true, "clip": { "left": { "bind": "unroll" }, "right": { "bind": "unroll" } } },
        "tabs": { "parent": "paper", "width": 320, "height": 240, "shift": { "x": { "bind": "place", "stops": [[0, 0], [1, -320]] } } },
        "list": { "parent": "tabs", "x": 100, "y": 50, "width": 120, "height": 33, "stack": "Column", "rows": { "bind": "left", "as": "row" }, "scroll": { "ticks": 10 } },
        "row": { "parent": "list", "width": "fill", "text": "{row.text}", "look": "aidyn:menulook/conversation_line", "press": "take" }
        """, Unrolls = """
        "tracks": { "unroll": { "stops": { "open": 0, "shut": 160 } } }, "transitions": { "opening": { "moves": [{ "track": "unroll", "from": "shut", "to": "open" }] } },
        """;

    [Fact]
    public void AListInAMovingTabIsOnlyUnderThePointerWhereTheEdgesHaveIt()
    {
        var model = new TwoLists();
        var run = Run(model, Tabs, menu: Unrolls);
        // Shut, there's nothing to point at, though the list is all there.
        Assert.Null(run.RowAt(150, 55));
        Tick(run, model, 30);
        var edge = 160 - 30;
        Assert.Null(run.RowAt(edge - 2, 55));
        Assert.Equal(0, run.RowAt(edge + 2, 55)?.Row);
        Assert.Null(run.PressAt(edge - 2, 55));
        Assert.Equal(0, run.PressAt(edge + 2, 55)?.Row);
        Assert.False(run.ScrollsAt(edge - 2, 55));
        Assert.True(run.ScrollsAt(edge + 2, 55));

        // Slid a quarter of the way, it's 80 to the left, and what's of it past the edge isn't there.
        model.Place = 0.25f;
        run.Update();
        Assert.Null(run.RowAt(edge - 2, 55));
        Assert.Equal(0, run.RowAt(edge + 2, 55)?.Row);
        Assert.Null(run.RowAt(145, 55));
        // It scrolls as it goes.
        (model.On["left"], model.Version) = (4, 2);
        Tick(run, model, 5);
        Assert.Equal((edge - 5f, 50f, 140f, 83f), run.DrawnOf(Enumerable.Range(0, run.Pieces.Count).First(i => run.Pieces[i].Element == "row")).Clip is { } c ? (c.Left, c.Top, c.Right, c.Bottom) : default);
        Assert.Equal(1, run.RowAt(edge, 51)?.Row);
        Tick(run, model, 5);
        Assert.Equal(2, run.RowAt(edge, 51)?.Row);
    }

    /// <summary>A page that's going, whose list, tab and paper are all on their way, allocates nothing as it does.</summary>
    [Fact]
    public void AllOfItAtOnceAllocatesNothing()
    {
        var model = new TwoLists();
        var run = Run(model, Tabs.Replace("\"scroll\": { \"ticks\": 10 }", "\"scroll\": { \"ticks\": 300 }").Replace("\"y\": 50,", "\"y\": 50, \"group\": true, \"change\": { \"on\": \"page\", \"ticks\": 300, \"how\": \"Slide\", \"x\": 200 },"), menu: Unrolls);
        for (var i = 1; i < 4; i++)
        {
            (model.Page, model.On["left"], model.Version) = (i, i * 3, i + 1);
            Tick(run, model, 3);
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            model.Place = i / 100f;
            Tick(run, model);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private sealed class Rollers : IMenuScenes
    {
        public float At { get; set; }
        public List<(string Element, int Copy)> Asked { get; } = [];

        public System.Numerics.Vector2? PlaceOf(MenuShownScene scene, string part)
        {
            Asked.Add((scene.Element, scene.Copy));
            return new(At + 10 * scene.Copy, 0);
        }
    }

    /// <summary>Each of them is posed by itself, and an edge that goes by one goes by the one it was laid out with.</summary>
    [Fact]
    public void ASceneInWhatChangesGoesOnByACopyOfItsOwn()
    {
        var model = new TwoLists();
        var run = Run(model, """
            "top": { "width": 320, "height": 240 },
            "page": { "parent": "top", "width": 100, "height": 100, "change": { "on": "page", "ticks": 10 } },
            "end": { "parent": "page", "width": 100, "height": 100, "scene": { "of": "aidyn:scene/0x0001" } },
            "cut": { "parent": "page", "order": 1, "width": 100, "height": 100, "clip": { "follow": { "left": "end.roller" } } },
            "text": { "parent": "cut", "text": "{title}", "look": "aidyn:menulook/conversation_line" }
            """);
        var rollers = new Rollers { At = 20 };
        run.Scenes = rollers;
        (model.Page, model.Title, model.Version) = (1, "bb", 2);
        Tick(run, model, 2);
        Assert.Equal([0, 1], Copies());
        Assert.Equal([20f, 30f], Lefts());
        // Changed again, the third has another, and once they're over the last has the first's.
        (model.Page, model.Title, model.Version) = (2, "c", 3);
        Tick(run, model, 2);
        Assert.Equal([0, 1, 2], Copies());
        Tick(run, model, 20);
        model.Version++;
        Tick(run, model);
        Assert.Equal([0], Copies());
        Assert.Equal([20f], Lefts());

        IEnumerable<int> Copies() => run.Pieces.Where(p => p.Scene is not null).Select(p => p.Scene!.Copy);
        IEnumerable<float> Lefts() => Enumerable.Range(0, run.Pieces.Count).Where(i => run.Pieces[i].Element == "text").Select(i => run.DrawnOf(i).Clip!.Value.Left);
    }
}
