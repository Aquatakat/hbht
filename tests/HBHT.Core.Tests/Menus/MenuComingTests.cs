using System.Numerics;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.Menus.MenuWorld;

namespace HBHT.Core.Tests.Menus;

/// <summary>Where things come in from, what goes on whole units, rows with places of their own, colours of an element's own and stops for names (docs/systems/menus.md#values).</summary>
public sealed class MenuComingTests(MenuWorld world) : IClassFixture<MenuWorld>
{
    /// <summary>A model with a list of places, each known by a key, and one of a few names.</summary>
    private sealed class Places : IMenuModel
    {
        public static readonly MenuModel Made = new(MenuKind.Popup, "the test's", [new("kind", MenuValueKind.Choice, "Which.", Names: ["Low", "Mid", "High"]), new("up", MenuValueKind.Flag, "Whether it's up.")],
            [new("spots", "The places.", HasCursor: true, [new("key", MenuValueKind.Number, "Which it is."), new("at", MenuValueKind.Number, "Where."), new("far", MenuValueKind.Measure, "How far.", IsMoving: true)], Key: "key")]);

        public MenuKind Kind => MenuKind.Popup;
        public MenuModel Declared => Made;
        public int Ticks { get; set; }
        public bool Shown => true;
        public int ShownFrom { get; set; }
        public int StartedFrom => 0;
        public int Version { get; private set; } = 1;
        public string Named { get; private set; } = "Low";
        public bool Up { get; private set; }
        public (int Key, int At)[] Spots { get; private set; } = [];
        public float[] Far { get; set; } = [];

        public Places With(params (int Key, int At)[] spots)
        {
            (Spots, Far, Version) = (spots, new float[spots.Length], Version + 1);
            return this;
        }

        public void Call(string name) => (Named, Version) = (name, Version + 1);
        public void Raise(bool up) => (Up, Version) = (up, Version + 1);

        public object? Value(string name) => name == "kind" ? Named : Up;
        public int Rows(string list) => Spots.Length;
        public int Cursor(string list) => 0;
        public object? Value(string list, int row, string name) => name switch { "key" => Spots[row].Key, "at" => Spots[row].At, _ => Far[row] };
        public float Moving(string list, int row, string name) => Far[row];
    }

    private static MenuSize Px(int pixels) => MenuSize.Pixels(pixels);
    private static MenuElement Picture(string? parent = null) => new(parent, Image: new MenuValue<RecordId>(null, Small));
    private static MenuRecord Of(params (string Name, MenuElement Element)[] elements) => Menu(elements) with { Kind = MenuKind.Popup };

    private static int IndexOf(MenuRun run, string element, int row) => run.Pieces.ToList().FindIndex(p => (p.Element, p.Row) == (element, row));
    private static MenuDrawn Drawn(MenuRun run, string element, int row = -1) => run.DrawnOf(IndexOf(run, element, row));

    private static void Tick(MenuRun run, Places model, int ticks = 1)
    {
        for (var i = 0; i < ticks; i++)
        {
            model.Ticks++;
            run.Update();
        }
    }

    // ---- Coming in -----------------------------------------------------------------------------------------------------------

    private static readonly MenuElement Coming = Picture() with
    {
        X = 100, Y = 50, Width = Px(10), Height = Px(10), Glide = 20, Enter = new(X: 20, Y: 10, Width: 30, Opacity: 0), EaseBy = new(X: MenuEase.Out, Width: MenuEase.Even), Ease = MenuEase.InOut,
    };

    [Fact]
    public void WhatComesInSetsOutFromWhereItsSaidToEachWayByItsOwnEase()
    {
        var model = new Places();
        var run = world.Run(model, Of(("a", Coming)));
        Assert.Equal((20f, 10f, 30f, 10f, 0f), At());
        Tick(run, model, 10);
        // Halfway, Out is seven tenths of the way there.
        Assert.Equal((76.5f, 30f, 20f, 10f, 0.5f), At());
        Tick(run, model, 10);
        Assert.Equal((100f, 50f, 10f, 10f, 1f), At());

        (float, float, float, float, float) At() => (Drawn(run, "a").Image.Left, Drawn(run, "a").Image.Top, Drawn(run, "a").Image.Width, Drawn(run, "a").Image.Height, Drawn(run, "a").Opacity);
    }

    [Fact]
    public void AMenuThatsMadeLateIsAsFarOnAndAnotherRecordOfItHasItThere()
    {
        var model = new Places { Ticks = 10 };
        var menu = Of(("a", Coming));
        var run = world.Run(model, menu);
        Assert.Equal(76.5f, Drawn(run, "a").Image.Left);
        run.Reshape(menu with { FadeOut = 1 });
        run.Update();
        Assert.Equal(100, Drawn(run, "a").Image.Left);
    }

    [Fact]
    public void WhatComesToBeThereComesInAndWhatWasThereGoesOn()
    {
        var model = new Places();
        var run = world.Run(model, Of(("still", Picture()), ("a", Coming with { Visible = new MenuGate("up") })));
        Tick(run, model, 40);
        model.Raise(true);
        Tick(run, model, 10);
        Assert.Equal(76.5f, Drawn(run, "a").Image.Left);
        model.Call("Mid");
        Tick(run, model, 10);
        Assert.Equal(100, Drawn(run, "a").Image.Left);
    }

    // ---- Whole units ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void WhatSnapsIsOnWholeUnitsAndAnOrbitsAreTowardItsMiddle()
    {
        var model = new Places();
        var menu = Of(("a", Picture() with { X = 10, Snap = true, Glide = 8, Enter = new(X: 0) }), ("b", Picture() with { X = 50, Y = 50, Snap = true, Orbit = new MenuOrbit(225, 5) }), ("c", Picture() with { X = 50, Y = 50, Snap = true, Orbit = new MenuOrbit(90, 5) }));
        var run = world.Run(model, menu);
        Assert.Equal((47f, 53f), (Drawn(run, "b").Image.Left, Drawn(run, "b").Image.Top));
        Assert.Equal((55f, 50f), (Drawn(run, "c").Image.Left, Drawn(run, "c").Image.Top));
        for (var i = 1; i <= 8; i++)
        {
            Tick(run, model);
            Assert.Equal(MathF.Floor(10 * i / 8f), Drawn(run, "a").Image.Left);
        }
    }

    // ---- Rows with places of their own ---------------------------------------------------------------------------------------

    private static readonly MenuRecord Spotted = Of(("list", new(Width: Px(200), Height: Px(100), Rows: new MenuRows("spots", "spot"))), ("dot", Picture("list") with
    {
        X = new MenuValue<int>("spot.at", null), Y = 5, Glide = 10, Opacity = new MenuValue<float>("spot.far", null, [new(0, 1), new(10, 0)]),
    }));

    [Fact]
    public void ARowOfAListWithNoStackHasAllOfItsRoomAndGoesOnByItsKey()
    {
        var model = new Places().With((7, 20), (8, 60));
        var run = world.Run(model, Spotted);
        Assert.Equal((20f, 5f, 60f), (Drawn(run, "dot", 0).Image.Left, Drawn(run, "dot", 0).Image.Top, Drawn(run, "dot", 1).Image.Left));
        // 8 is now the first, on its way from where it was.
        model.With((8, 20), (7, 60));
        Tick(run, model, 5);
        Assert.Equal((40f, 40f), (Drawn(run, "dot", 0).Image.Left, Drawn(run, "dot", 1).Image.Left));
        Tick(run, model, 5);
        Assert.Equal((20f, 60f), (Drawn(run, "dot", 0).Image.Left, Drawn(run, "dot", 1).Image.Left));
        Assert.Equal([(0, 20, 28), (1, 60, 68)], run.Rows.Select(r => (r.Row, r.Place.Left, r.Place.Right)));
    }

    [Fact]
    public void ARowsMovingValueLaysNothingOutAndAllocatesNothing()
    {
        var model = new Places().With((7, 20), (8, 60));
        var run = world.Run(model, Spotted);
        model.Far[1] = 5;
        Tick(run, model, 60);
        Assert.Equal((1f, 0.5f), (Drawn(run, "dot", 0).Opacity, Drawn(run, "dot", 1).Opacity));
        var layouts = run.Layouts;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            model.Far[0] = i % 10;
            Tick(run, model);
        }
        Assert.Equal((0L, layouts), (GC.GetAllocatedBytesForCurrentThread() - before, run.Layouts));
        Assert.Equal(0.1f, Drawn(run, "dot", 0).Opacity, 3);
    }

    // ---- Colours, and stops for names ----------------------------------------------------------------------------------------

    private static readonly Rgba Red = new(200, 0, 0, 255), Blue = new(0, 0, 200, 255);

    [Fact]
    public void AStopForANameIsWhatItIsThereAndTheFirstIsForTheRest()
    {
        var fill = new MenuValue<Rgba>("kind", null, [new("Mid", Red), new("High", Blue)]);
        var model = new Places();
        var run = world.Run(model, Of(("a", new(Width: Px(10), Height: Px(10), Fill: fill, Tint: new Rgba(255, 255, 255, 51))), ("t", new(Text: "a", Look: Look, Ink: new MenuInk(fill)))));
        foreach (var (name, colour) in new[] { ("Low", Red), ("High", Blue), ("Mid", Red) })
        {
            model.Call(name);
            Tick(run, model);
            Assert.Equal((colour with { A = 51 }, colour), (Drawn(run, "a").Fill!.Value, run.Pieces[IndexOf(run, "t", -1)].Look!.Color!.Value));
        }
    }

    [Fact]
    public void AFillGlidesToAnotherColourAndGoesByATrackThatGoesRound()
    {
        var model = new Places();
        var menu = Of(("a", new(Width: Px(10), Height: Px(10), Glide: 10, Fill: new MenuValue<Rgba>("up", null, [new(0, Red), new(1, Blue)]))),
            ("b", new(Width: Px(10), Height: Px(10), Fill: new MenuValue<Rgba>("round", null, [new(0, new(0, 0, 0, 0)), new(10, new(100, 100, 100, 100))])))) with
        { Tracks = new Dictionary<string, MenuTrack> { ["round"] = new(Round: 10) } };
        var run = world.Run(model, menu);
        Assert.Equal((Red, new Rgba(0, 0, 0, 0)), (Drawn(run, "a").Fill!.Value, Drawn(run, "b").Fill!.Value));
        model.Raise(true);
        Tick(run, model, 5);
        Assert.Equal((new Rgba(100, 0, 100, 255), new Rgba(50, 50, 50, 50)), (Drawn(run, "a").Fill!.Value, Drawn(run, "b").Fill!.Value));
        Tick(run, model, 7);
        Assert.Equal((Blue, new Rgba(20, 20, 20, 20)), (Drawn(run, "a").Fill!.Value, Drawn(run, "b").Fill!.Value));
    }
}
