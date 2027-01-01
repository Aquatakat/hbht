using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.Menus.MenuWorld;

namespace HBHT.Core.Tests.Menus;

/// <summary>
/// What a look says of the cursor's row, looks and pictures that go by a name or a flag, and what a property has for each one of a number (docs/systems/menus.md#looks,
/// docs/systems/menus.md#values).
/// </summary>
public sealed class MenuLookByTests : IClassFixture<MenuWorld>, IDisposable
{
    private readonly MenuWorld _world;
    private readonly TempPlugins _temp = new();
    private readonly PluginSet _set;

    private static readonly RecordId Lit = RecordId.Parse("m:menulook/lit"), Night = RecordId.Parse("m:menulook/night");

    public MenuLookByTests(MenuWorld world)
    {
        _world = world;
        _set = PluginSet.Load([world.Folder, _temp.Mod("m", """
            [{ "id": "m:menulook/lit", "color": [10, 10, 10, 255], "slim": "Always", "slices": { "image": "aidyn:image/0x0002", "cuts": { "left": 2, "right": 2, "top": 2, "bottom": 2 } }, "picture": { "tint": [50, 50, 50, 255] },
               "chosen": { "color": [20, 20, 20, 255], "box": { "fill": [1, 2, 3, 255] }, "picture": { "pulse": { "color": [0, 0, 0, 255], "ticks": 10 } } } },
             { "id": "m:menulook/night", "color": [30, 30, 30, 255], "box": { "fill": [4, 5, 6, 255] } },
             { "id": "m:menustyle/dark", "name": "Dark", "lines": 240, "looks": { "aidyn:menulook/slow": "m:menulook/night" } },
             { "id": "m:menu/chip", "kind": "Part", "resolution": "Lines", "parameters": { "on": { "kind": "Flag", "otherwise": false }, "at": { "kind": "Number", "otherwise": 0 } }, "elements": {
                "chip": { "text": "aa", "look": { "bind": "on", "stops": [[0, "aidyn:menulook/slow"], [1, "m:menulook/lit"]] }, "x": { "bind": "at", "from": 3, "each": 10 } } } }]
            """)]);
    }

    public void Dispose() => _temp.Dispose();

    private MenuRun Run(IMenuModel model, MenuRecord menu, MenuStyleRecord? style = null)
    {
        var run = new MenuRun(_set, model, menu, style);
        run.Resize(320, 240);
        run.Update();
        return run;
    }

    private static MenuValue<RecordId> By(string bind, RecordId off, RecordId on) => new(bind, null, [new(0, off), new(1, on)]);

    /// <summary>One element is all that a row needs: in the cursor's its box, its picture and its words are what the look says of that, and what it doesn't say is as elsewhere.</summary>
    [Fact]
    public void TheCursorsRowHasItsOwnBoxPictureAndColour()
    {
        var model = new TestModel { Choices = ["a", "b"], CursorOn = 1, Ticks = 100, StartedFrom = 97 };
        var run = Run(model, Menu(("list", new(Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Choices, "c"))), ("row", new("list", Text: "{c.text}", Look: Lit)), ("face", new("row", Image: new MenuValue<RecordId>(null, Small), Look: Lit))));
        Rgba Tint(MenuPiece piece) => run.DrawnOf(run.Pieces.ToList().IndexOf(piece)).Tint;
        MenuPiece Of(string name, int row) => run.Pieces.Single(p => p.Element == name && p.Row == row);
        Assert.Equal((null, true), (Of("row", 0).Look!.Box, Of("row", 0).Look!.Slices is not null));
        Assert.Equal((new Rgba(1, 2, 3, 255), null), (Of("row", 1).Look!.Box!.Fill, Of("row", 1).Look!.Slices));
        Assert.Equal((new Rgba(10, 10, 10, 255), new Rgba(20, 20, 20, 255)), (run.ColorOf(Of("row", 0)), run.ColorOf(Of("row", 1))));
        // The picture's pulse starts as the cursor comes, and elsewhere there's none.
        Assert.Equal((new Rgba(50, 50, 50, 255), new Rgba(102, 102, 102, 255)), (Tint(Of("face", 0)), Tint(Of("face", 1))));
        (model.CursorOn, model.StartedFrom, model.Version) = (0, 100, 2);
        run.Update();
        Assert.Equal((new Rgba(255, 255, 255, 255), new Rgba(50, 50, 50, 255)), (Tint(Of("face", 0)), Tint(Of("face", 1))));
    }

    [Fact]
    public void AnInksChosenIsTheColourInTheCursorsRow()
    {
        var model = new TestModel { Choices = ["a", "b"], CursorOn = 1, Speaking = true };
        var ink = new MenuInk(Color: new Rgba(1, 1, 1, 255), Chosen: new MenuValue<Rgba>(MenuModels.Speaking, null, [new(0, new(2, 2, 2, 255)), new(1, new(3, 3, 3, 255))]));
        // The one look has a colour there that it's in place of, and the other nothing.
        foreach (var look in new[] { Lit, Night })
        {
            var run = Run(model, Menu(("list", new(Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Choices, "c"))), ("row", new("list", Text: "{c.text}", Look: look, Ink: ink))));
            Assert.Equal([new Rgba(1, 1, 1, 255), new Rgba(3, 3, 3, 255)], run.Pieces.Select(run.ColorOf));
        }
    }

    /// <summary>A look by a flag has its font measured too, and a style's looks are in place of whichever it comes to.</summary>
    [Fact]
    public void ALookGoesByAFlagInAnyStyle()
    {
        var model = new TestModel { Line = "aa" };
        var menu = Menu(("t", new(Text: "{line}", Look: By(MenuModels.Speaking, Slow, Lit))));
        var run = Run(model, menu);
        Assert.Equal((Slow, 10), (run.Pieces[0].Look!.Id, run.Pieces[0].Box.Right));
        (model.Speaking, model.Version) = (true, 2);
        run.Update();
        // It's slim.
        Assert.Equal((Lit, 6), (run.Pieces[0].Look!.Id, run.Pieces[0].Box.Right));
        (model.Speaking, model.Version) = (false, 3);
        var dark = _set.Get<MenuStyleRecord>(RecordId.Parse("m:menustyle/dark"));
        Assert.Equal(Night, Run(model, menu, dark).Pieces[0].Look!.Id);
        // Each it can have counts as one it has.
        Assert.Contains("t", MenuStyles.WordsOn(_set, menu, dark), StringComparison.Ordinal);
    }

    [Fact]
    public void ALookAndAPictureGoByOneOfAFewNames()
    {
        foreach (var (phase, expected) in new[] { ("New", Slow), ("Crescent", Lit), ("Quarter", Slow), ("Full", Night) })
        {
            var stops = new MenuStop<RecordId>[] { new(0, Slow, "New"), new(0, Lit, "Crescent"), new(0, Night, "Full") };
            var run = Run(new NamedModel { Phase = phase }, Menu(("a", new(Width: MenuSize.Pixels(5), Height: MenuSize.Pixels(5), Look: new MenuValue<RecordId>(MenuModels.MoonPhase, null, stops),
                Image: new MenuValue<RecordId>(MenuModels.MoonPhase, null, [new(0, Small, "New"), new(0, Big, "Full")])))) with { Kind = MenuKind.TrekHud });
            // One that's left out is as the first.
            Assert.Equal((expected, phase == "Full" ? Big : Small), (run.Pieces[0].Look!.Id, run.Pieces[0].Image));
        }
    }

    [Fact]
    public void ALookGoesByAPartsFlagAndARowsOwn()
    {
        var model = new TestModel { Choices = ["a", "b"], CursorOn = 1, Speaking = true };
        var run = Run(model, Menu(("list", new(Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Choices, "c"))), ("row", new("list", Text: "{c.text}", Look: By("c.chosen", Slow, Night))),
            ("held", new("row", Menu: RecordId.Parse("m:menu/chip"), With: new Dictionary<string, MenuValue<MenuGiven>> { ["on"] = new("c.chosen", null), ["at"] = new("c.number", null) }))));
        Assert.Equal([Slow, Slow, Night, Lit], run.Pieces.OrderBy(p => p.Row).ThenBy(p => p.Element != "row").Select(p => p.Look!.Id));
        Assert.Equal([13, 23], run.Pieces.Where(p => p.Element != "row").OrderBy(p => p.Row).Select(p => p.Box.Left));
    }

    /// <summary>So much for each: a place, whole however the numbers fall, and a size, in pixels or as a share.</summary>
    [Fact]
    public void AnythingButAColourCanHaveSoMuchForEach()
    {
        var model = new TestModel { Choices = ["a", "b", "c"] };
        var run = Run(model, Menu(("list", new(Width: MenuSize.Pixels(100), Height: MenuSize.Pixels(100), Rows: new MenuRows(MenuModels.Choices, "c"))),
            ("row", new("list", X: new MenuValue<int>("c.number", null, From: -10, Each: 28), Y: new MenuValue<int>("c.number", null, Each: 1.5f), Width: new MenuValue<MenuSize>("c.number", null, Each: new MenuAmount(25, true)),
                Height: new MenuValue<MenuSize>("c.number", null, From: 1, Each: 2), Look: Look))));
        Assert.Equal([(18, 2, 25, 3), (46, 3, 50, 5), (74, 5, 75, 7)], run.Pieces.Where(p => p.Element == "row").Select(p => (p.Box.Left, p.Box.Top, p.Box.Right - p.Box.Left, p.Box.Bottom - p.Box.Top)));
    }

    /// <summary>What moves goes by it too, without the menu being laid out for it.</summary>
    [Fact]
    public void WhatMovesCanHaveSoMuchForEach()
    {
        var model = new NamedModel { Heading = 10 };
        var run = Run(model, Menu(("a", new(Image: new MenuValue<RecordId>(null, Small)) { Turn = new MenuValue<float>(MenuModels.Heading, null, From: 90, Each: -2) })) with { Kind = MenuKind.TrekHud });
        Assert.Equal(70, run.DrawnOf(0).Turn, 3);
        model.Heading = 20;
        run.Update();
        Assert.Equal(50, run.DrawnOf(0).Turn, 3);
    }

    /// <summary>One of a few names goes forward to a later of them, so a page that slides by it goes back the other way.</summary>
    [Fact]
    public void APageThatSlidesByANameGoesBackToAnEarlierOne()
    {
        var model = new NamedModel { Phase = "Crescent" };
        var run = Run(model, Menu(("a", new(Width: MenuSize.Pixels(10), Height: MenuSize.Pixels(10), Look: Look, Change: new MenuChange([MenuModels.MoonPhase], 10, MenuChangeHow.Slide, X: 100)))) with { Kind = MenuKind.TrekHud });
        Assert.True(Comes("Full") > 0);
        Assert.True(Comes("New") < 0);

        // Where what comes is on its way in.
        float Comes(string phase)
        {
            model.Ticks += 100;
            run.Update();
            (model.Phase, model.Version) = (phase, model.Version + 1);
            model.Ticks++;
            run.Update();
            return run.DrawnOf(run.Pieces.Count - 1).Box.Left;
        }
    }

    /// <summary>How long a change takes goes by a value too, as what that is once it changes.</summary>
    [Theory]
    [InlineData("New", 4)]
    [InlineData("Full", 20)]
    public void AChangeTakesAsLongAsAValueSays(string phase, int ticks)
    {
        var model = new NamedModel { Phase = "Crescent" };
        var run = Run(model, Menu(("a", new(Width: MenuSize.Pixels(10), Height: MenuSize.Pixels(10), Look: Look,
            Change: new MenuChange([MenuModels.MoonPhase], new MenuValue<int>(MenuModels.MoonPhase, null, [new("New", 4), new("Full", 20)]))))) with { Kind = MenuKind.TrekHud });
        model.Ticks += 100;
        run.Update();
        (model.Phase, model.Version) = (phase, model.Version + 1);
        run.Update();
        for (var i = 0; i <= ticks; i++)
        {
            Assert.Equal(i / (float)ticks, run.DrawnOf(run.Pieces.Count - 1).Opacity, 3);
            model.Ticks++;
            run.Update();
        }
    }

    private sealed class NamedModel : IMenuModel
    {
        public MenuKind Kind => MenuKind.TrekHud;
        public int Ticks { get; set; }
        public bool Shown => true;
        public int ShownFrom => 0;
        public int StartedFrom => 0;
        public int Version { get; set; } = 1;
        public string Phase { get; set; } = "New";
        public float Heading { get; set; }
        public object? Value(string name) => name switch { MenuModels.MoonPhase => Phase, MenuModels.Heading => Heading, _ => null };
        public float Moving(string name) => Heading;
        public int Rows(string list) => 0;
        public int Cursor(string list) => -1;
        public object? Value(string list, int row, string name) => null;
    }
}
