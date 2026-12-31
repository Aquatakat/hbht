using System.Numerics;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.Menus.MenuWorld;

namespace HBHT.Core.Tests.Menus;

/// <summary>A trek HUD's model with whatever a test puts in it. All it has no use for is nothing.</summary>
internal sealed class HudModel : IMenuModel, IMinimap
{
    public MenuKind Kind => MenuKind.TrekHud;
    public int Ticks { get; set; }
    public bool Shown { get; set; } = true;
    public int ShownFrom { get; set; }
    public int StartedFrom { get; set; }
    public int Version { get; set; } = 1;
    public float Heading { get; set; }
    public float Hour { get; set; }
    public bool Raised { get; private set; }
    public int Phase { get; set; }
    public float[] Health { get; private set; } = [1];

    /// <summary>Raises it, or not, which the menu is told of.</summary>
    public void Raise(bool up) => (Raised, Version) = (up, Version + 1);

    public void Hurt(params float[] health) => (Health, Version) = (health, Version + 1);

    public object? Value(string name) => name switch
    {
        MenuModels.Raised => Raised, MenuModels.MoonPhase => Phase, MenuModels.Minimap => Section is not null, MenuModels.Heading or MenuModels.Hour => Moving(name), _ => null,
    };

    public float Moving(string name) => name == MenuModels.Heading ? Heading : Hour;

    public int Rows(string list) => Health.Length;
    public int Cursor(string list) => -1;
    public object? Value(string list, int row, string name) => name == MenuModels.MemberHealth ? Health[row] : null;

    public IMinimap Map => this;
    public MapSetRecord? Set { get; set; }
    public int? Section { get; private set; }
    public bool IsSeen(int section) => section != 3;
    public void Enter(int? section) => (Section, Version) = (section, Version + 1);
}

/// <summary>What goes by a value, what moves without the menu being laid out, and what glides (docs/systems/menus.md#values).</summary>
public sealed class MenuMotionTests(MenuWorld world) : IClassFixture<MenuWorld>
{
    private static MenuSize Px(int pixels) => MenuSize.Pixels(pixels);

    private static MenuRecord Hud(params (string Name, MenuElement Element)[] elements) => Menu(elements) with { Kind = MenuKind.TrekHud };

    /// <summary>One thing at 0 and another at 1 of a value.</summary>
    private static MenuValue<T> By<T>(string bind, T at0, T at1) where T : struct => new(bind, null, [new(0, at0), new(1, at1)]);

    private static MenuElement Picture(string? parent = null) => new(parent, Image: new MenuValue<RecordId>(null, Small));

    private static MenuRect BoxOf(MenuRun run, string element, int row = -1)
    {
        for (var i = 0; i < run.Pieces.Count; i++)
        {
            if ((run.Pieces[i].Element, run.Pieces[i].Row) == (element, row))
                return run.DrawnOf(i).Image;
        }
        throw new ArgumentException($"{element} isn't drawn.");
    }

    private static MenuDrawn Drawn(MenuRun run, string element) => run.DrawnOf(run.Pieces.Select(p => p.Element).ToList().IndexOf(element));

    private static void Tick(MenuRun run, HudModel model, int ticks = 1)
    {
        for (var i = 0; i < ticks; i++)
        {
            model.Ticks++;
            run.Update();
        }
    }

    // ---- Stops ---------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(-5, 10)]
    [InlineData(1, 10)]
    [InlineData(2, 15)]
    [InlineData(3, 20)]
    [InlineData(4, 0)]
    [InlineData(99, 0)]
    public void BetweenTwoStopsItGoesEvenlyAndPastTheEndsItStays(int phase, int x)
    {
        var menu = Hud(("a", Picture() with { X = new MenuValue<int>(MenuModels.MoonPhase, null, [new(1, 10), new(3, 20), new(4, 0)]) }));
        Assert.Equal(x, BoxOf(world.Run(new HudModel { Phase = phase }, menu), "a").Left);
    }

    [Fact]
    public void ASizeAColourAndAnOpacityGoByStopsAndAFlagIsNothingOrOne()
    {
        var menu = Hud(("p", new(Width: Px(200), Height: Px(100))), ("a", Picture("p") with
        {
            Width = By(MenuModels.Raised, MenuSize.Percent(10), MenuSize.Percent(50)), Height = By(MenuModels.Raised, Px(4), Px(9)),
            Tint = By(MenuModels.Raised, new Rgba(0, 0, 0, 0), new Rgba(200, 100, 50, 255)), Opacity = By(MenuModels.Raised, 0.25f, 0.5f),
        }));
        var model = new HudModel();
        var run = world.Run(model, menu);
        Assert.Equal((20f, 4f), (BoxOf(run, "a").Width, BoxOf(run, "a").Height));
        Assert.Equal((new Rgba(0, 0, 0, 0), 0.25f), (Drawn(run, "a").Tint, Drawn(run, "a").Opacity));
        model.Raise(true);
        run.Update();
        Assert.Equal((100f, 9f), (BoxOf(run, "a").Width, BoxOf(run, "a").Height));
        Assert.Equal((new Rgba(200, 100, 50, 255), 0.5f), (Drawn(run, "a").Tint, Drawn(run, "a").Opacity));
    }

    [Fact]
    public void StopsOutOfOrderOrAlikeOrOfNoNumberComeToSomethingAllTheSame()
    {
        foreach (var stops in new MenuStop<float>[][]
            { [new(3, 10), new(1, 20)], [new(1, 10), new(1, 20)], [new(float.NaN, 10), new(1, float.NaN)], [new(0, 5)], [], [new(float.NegativeInfinity, 1), new(float.PositiveInfinity, 2)] })
        {
            foreach (var hour in new[] { -1, 0, 1, 2, 5, float.NaN, float.PositiveInfinity })
            {
                var run = world.Run(new HudModel { Hour = hour }, Hud(("a", Picture() with { Shift = new MenuShift(new MenuValue<float>(MenuModels.Hour, null, stops)) })));
                Assert.InRange(BoxOf(run, "a").Left, -100, 100);
            }
        }
    }

    // ---- is ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void AGateGoesByOneOrMoreNumbersAndByHowManyRowsAListHas()
    {
        Assert.Equal([1, 3], Enumerable.Range(0, 4).Where(phase => IsThere(new HudModel { Phase = phase }, new MenuGate(MenuModels.MoonPhase, Is: ["1", "3"]))));
        Assert.Equal([0, 2], Enumerable.Range(0, 4).Where(phase => IsThere(new HudModel { Phase = phase }, new MenuGate(MenuModels.MoonPhase, Inverted: true, Is: ["1", "3"]))));
        var two = new HudModel();
        two.Hurt(1, 1);
        Assert.True(IsThere(two, new MenuGate(MenuModels.Party, Is: ["2"])));
        Assert.False(IsThere(two, new MenuGate(MenuModels.Party, Is: ["0", "1", "3"])));

        bool IsThere(HudModel model, MenuGate gate) => world.Run(model, Hud(("a", Picture() with { Visible = gate }))).Pieces.Count == 1;
    }

    // ---- What moves without laying out ----------------------------------------------------------------------------------------

    [Fact]
    public void AShiftTakesWhatsInItAlongAndTakesNoRoom()
    {
        var run = world.Run(new HudModel(), Hud(("row", new(Stack: MenuStack.Row)), ("a", Picture("row") with { Shift = new MenuShift(5, 6.5f) }), ("b", Picture("row") with { Order = 1 }), ("in", Picture("a") with { X = 1 })));
        Assert.Equal(new MenuRect(5, 6.5f, 13, 14.5f), BoxOf(run, "a"));
        Assert.Equal(new MenuRect(6, 6.5f, 14, 14.5f), BoxOf(run, "in"));
        Assert.Equal(8, BoxOf(run, "b").Left);
    }

    [Theory]
    [InlineData(0, 0, -20)]
    [InlineData(90, 10, 0)]
    [InlineData(180, 0, 20)]
    [InlineData(-90, -10, 0)]
    [InlineData(450, 10, 0)]
    public void AnOrbitGoesClockwiseFromTheTopAndMayBeAnOval(int angle, int x, int y)
    {
        var run = world.Run(new HudModel { Heading = angle }, Hud(("a", Picture() with { X = 50, Y = 50, Orbit = new MenuOrbit(new MenuValue<float>(MenuModels.Heading, null), 10, 20) })));
        Assert.InRange(BoxOf(run, "a").Left - 50 - x, -0.26f, 0.01f);
        Assert.InRange(BoxOf(run, "a").Top - 50 - y, -0.26f, 0.01f);
        Assert.Equal(0, Drawn(run, "a").Turn);
    }

    [Fact]
    public void ATurnAndATintAreThePicturesOwnAndTheLooksTintIsTakenTimesIt()
    {
        var menu = Hud(("a", Picture() with { Turn = 30, Tint = new Rgba(255, 128, 0, 128) }), ("in", Picture("a")));
        var run = world.Run(new HudModel(), menu);
        Assert.Equal((30f, new Rgba(255, 128, 0, 128)), (Drawn(run, "a").Turn, Drawn(run, "a").Tint));
        Assert.Equal((0f, new Rgba(255, 255, 255, 255)), (Drawn(run, "in").Turn, Drawn(run, "in").Tint));
    }

    [Fact]
    public void WhatsDrawnAtTheMenusLinesIsOnQuartersOfOneAndWhatsNativeIsWhereItIs()
    {
        var menu = Hud(("a", Picture() with { Shift = new MenuShift(1.3f, -1.3f) }));
        Assert.Equal((1.25f, -1.5f), (BoxOf(world.Run(new HudModel(), menu), "a").Left, BoxOf(world.Run(new HudModel(), menu), "a").Top));
        Assert.Equal(1.3f, BoxOf(world.Run(new HudModel(), menu with { Resolution = MenuResolution.Native }), "a").Left);
    }

    /// <summary>Everything that can go by a moving value does, in a menu that has rows and a clip.</summary>
    [Fact]
    public void AMovingValueLaysNothingOutAndAllocatesNothing()
    {
        var heading = new MenuValue<float>(MenuModels.Heading, null);
        var menu = Hud(("all", new(Width: MenuSize.Fill, Height: MenuSize.Fill, Clip: new MenuClipping())),
            ("a", Picture("all") with
            {
                X = 50, Y = 50, Turn = heading, Orbit = new MenuOrbit(heading, 20), Shift = new MenuShift(new MenuValue<float>(MenuModels.Hour, null)), Opacity = new MenuValue<float>(MenuModels.Heading, null, [new(0, 0.5f), new(360, 1)]),
                Tint = new MenuValue<Rgba>(MenuModels.Heading, null, [new(0, default), new(360, new Rgba(255, 255, 255, 255))]),
            }),
            ("list", new("a", Rows: new MenuRows(MenuModels.Party, "member"), Stack: MenuStack.Row, Glide: 10)), ("row", Picture("list")));
        var model = new HudModel();
        model.Hurt(1, 1, 1, 1);
        var run = world.Run(model, menu);
        Go(200);
        var (layouts, changes) = (run.Layouts, run.Changes);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Go(2000);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal((layouts, changes + 2000), (run.Layouts, run.Changes));
        // And with nothing moved, nothing's to be drawn.
        for (var i = 0; i < 50; i++)
        {
            model.Ticks++;
            Assert.False(run.Update());
        }

        void Go(int ticks)
        {
            for (var i = 0; i < ticks; i++)
            {
                (model.Ticks, model.Heading, model.Hour) = (model.Ticks + 1, (model.Heading + 1.7f) % 360, (model.Hour + 0.31f) % 24);
                run.Update();
            }
        }
    }

    // ---- Glides --------------------------------------------------------------------------------------------------------------

    private static readonly MenuRecord Sliding = Hud(("a", Picture() with { X = By(MenuModels.Raised, 0, 100), Glide = 20 }));

    [Fact]
    public void AGlideGoesEvenlyFromTheTickThatItsValueChanged()
    {
        var model = new HudModel();
        var run = world.Run(model, Sliding);
        Tick(run, model, 5);
        model.Raise(true);
        for (var i = 1; i <= 20; i++)
        {
            Tick(run, model);
            Assert.Equal(5f * i, BoxOf(run, "a").Left);
        }
        var (layouts, changes) = (run.Layouts, run.Changes);
        Tick(run, model, 5);
        Assert.Equal((2, layouts, changes), (layouts, run.Layouts, run.Changes));
    }

    [Fact]
    public void AGlideTurnedBackGoesAtItsPaceFromWhereItIs()
    {
        var model = new HudModel();
        var run = world.Run(model, Sliding);
        model.Raise(true);
        Tick(run, model, 8);
        Assert.Equal(40, BoxOf(run, "a").Left);
        model.Raise(false);
        Tick(run, model);
        Assert.Equal(35, BoxOf(run, "a").Left);
        // And back again, as if it had never turned.
        Tick(run, model, 2);
        model.Raise(true);
        Tick(run, model, 15);
        Assert.Equal(100, BoxOf(run, "a").Left);
        // Once there, going back is a way of its own.
        model.Raise(false);
        Tick(run, model, 10);
        Assert.Equal(50, BoxOf(run, "a").Left);
        Tick(run, model, 9);
        Assert.Equal(5, BoxOf(run, "a").Left);
        Tick(run, model);
        Assert.Equal(0, BoxOf(run, "a").Left);
    }

    /// <summary>One that's sent on before it's there goes by both ways at once, each in its own time.</summary>
    [Fact]
    public void TheWaysOfAGlideSentOnBeforeItsThereAddUp()
    {
        var model = new HudModel();
        var run = world.Run(model, Hud(("a", Picture() with { X = new MenuValue<int>(MenuModels.MoonPhase, null, [new(0, 0), new(1, 100), new(2, 240)]), Glide = 20 })));
        Phase(1);
        Tick(run, model, 8);
        Phase(2);
        Tick(run, model, 5);
        Assert.Equal(65 + 35, BoxOf(run, "a").Left);
        // Back to where it was at first, which isn't where it last set out from.
        Phase(0);
        Tick(run, model, 10);
        Assert.Equal(100 + 105 - 120, BoxOf(run, "a").Left);
        Tick(run, model, 9);
        Assert.Equal(12, BoxOf(run, "a").Left);
        Tick(run, model);
        Assert.Equal(0, BoxOf(run, "a").Left);

        void Phase(int phase) => (model.Phase, model.Version) = (phase, model.Version + 1);
    }

    /// <summary>With an ease that starts and ends slowly, one that's sent on again and again keeps going, and as it goes nothing's allocated.</summary>
    [Fact]
    public void AGlideWithAnEaseDoesntStopAsItsSentOn()
    {
        var model = new HudModel();
        var run = world.Run(model, Hud(("a", Picture() with { X = new MenuValue<int>(MenuModels.MoonPhase, null, [new(0, 0), new(100, 10000)]), Glide = 15, Ease = MenuEase.InOut })));
        float at = 0, slowest = float.MaxValue;
        for (var press = 1; press <= 12; press++)
        {
            (model.Phase, model.Version) = (press, model.Version + 1);
            for (var i = 0; i < 4; i++)
            {
                Tick(run, model);
                if (press > 3)
                    slowest = Math.Min(slowest, BoxOf(run, "a").Left - at);
                at = BoxOf(run, "a").Left;
            }
        }
        // It's sent on 100 every 4 ticks, and goes as fast.
        Assert.InRange(slowest, 23, 27);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 14; i++)
        {
            model.Ticks++;
            run.Update();
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(1200, BoxOf(run, "a").Left);
    }

    [Fact]
    public void WhatsInAGlideGoesWithItAndGlidesInIt()
    {
        var menu = Hud(("a", Picture() with { X = By(MenuModels.Raised, 0, 100), Glide = 20 }), ("in", Picture("a") with { X = By(MenuModels.Raised, 10, 50), Glide = 10 }), ("still", Picture("a") with { X = 3 }));
        var model = new HudModel();
        var run = world.Run(model, menu);
        model.Raise(true);
        Tick(run, model, 5);
        Assert.Equal((25f, 25 + 30f, 28f), (BoxOf(run, "a").Left, BoxOf(run, "in").Left, BoxOf(run, "still").Left));
        Tick(run, model, 10);
        Assert.Equal((75f, 75 + 50f, 78f), (BoxOf(run, "a").Left, BoxOf(run, "in").Left, BoxOf(run, "still").Left));
    }

    [Fact]
    public void ASizeATintAnOpacityAndAnOrbitGlideToo()
    {
        var menu = Hud(("a", Picture() with
        {
            Width = By(MenuModels.Raised, Px(10), Px(30)), Height = Px(10), Tint = By(MenuModels.Raised, new Rgba(0, 0, 0, 255), new Rgba(200, 100, 50, 255)), Opacity = By(MenuModels.Raised, 0f, 1f),
            Turn = By(MenuModels.Raised, 0f, 90f), Glide = 10,
        }));
        var model = new HudModel();
        var run = world.Run(model, menu);
        model.Raise(true);
        Tick(run, model, 5);
        Assert.Equal((20f, new Rgba(100, 50, 25, 255), 0.5f, 45f), (BoxOf(run, "a").Width, Drawn(run, "a").Tint, Drawn(run, "a").Opacity, Drawn(run, "a").Turn));
    }

    [Fact]
    public void AStyleOrAPageHasItThereAtOnceAndAnotherWindowLeavesItOnItsWay()
    {
        var model = new HudModel();
        var run = world.Run(model, Hud(("a", Picture() with { At = new Vector2(1, 0), X = By(MenuModels.Raised, 0, -100), Glide = 20 })));
        model.Raise(true);
        Tick(run, model, 10);
        Assert.Equal(312 - 50, BoxOf(run, "a").Left);
        run.Resize(400, 240);
        run.Update();
        Assert.Equal(392 - 50, BoxOf(run, "a").Left);
        Tick(run, model, 5);
        Assert.Equal(392 - 75, BoxOf(run, "a").Left);
        run.Restyle(MenuStyles.TheGames.Offered[1]);
        run.Update();
        Assert.Equal(392 - 100, BoxOf(run, "a").Left);

        model.Raise(false);
        Tick(run, model, 10);
        Assert.Equal(392 - 50, BoxOf(run, "a").Left);
        // The model started over, as a page does.
        (model.StartedFrom, model.Version) = (model.Ticks, model.Version + 1);
        run.Update();
        Assert.Equal(392, BoxOf(run, "a").Left);
    }

    [Fact]
    public void WhileItsGoneAGlideWaitsAndWhatChangesIsThereAtOnce()
    {
        var model = new HudModel();
        var run = world.Run(model, Sliding);
        model.Raise(true);
        Tick(run, model, 10);
        (model.Shown, model.ShownFrom) = (false, model.Ticks);
        Tick(run, model, 50);
        Assert.Equal(0, run.Opacity);
        (model.Shown, model.ShownFrom, model.Version) = (true, model.Ticks, model.Version + 1);
        run.Update();
        Assert.Equal((1f, 50f), (run.Opacity, BoxOf(run, "a").Left));
        Tick(run, model);
        Assert.Equal(55, BoxOf(run, "a").Left);

        (model.Shown, model.ShownFrom) = (false, model.Ticks);
        Tick(run, model);
        model.Raise(false);
        (model.Shown, model.ShownFrom) = (true, model.Ticks);
        Tick(run, model);
        Assert.Equal(0, BoxOf(run, "a").Left);
    }

    [Fact]
    public void EachOfAListsRowsGlidesByItselfAndANewOneIsThereAtOnce()
    {
        var bar = Picture("row") with { Width = new MenuValue<MenuSize>("member.health", null, [new(0, Px(0)), new(1, Px(40))]), Height = Px(4), Glide = 10 };
        var menu = Hud(("list", new(Rows: new MenuRows(MenuModels.Party, "member"), Stack: MenuStack.Column)), ("row", new("list")), ("bar", bar));
        var model = new HudModel();
        model.Hurt(1, 1);
        var run = world.Run(model, menu);
        model.Hurt(1, 0.5f, 0.5f);
        Tick(run, model, 5);
        Assert.Equal([40, 30, 20], Enumerable.Range(0, 3).Select(row => BoxOf(run, "bar", row).Width));
    }

    [Fact]
    public void ARowIsUnderThePointerWhereItsDrawn()
    {
        var menu = Hud(("list", new(Rows: new MenuRows(MenuModels.Party, "member"), Stack: MenuStack.Column, Shift: new MenuShift(100, 50))), ("row", Picture("list")));
        var run = world.Run(new HudModel(), menu);
        Assert.Equal(0, run.RowAt(104, 54)!.Value.Row);
        Assert.Null(run.RowAt(4, 4));
    }

    // ---- The minimap ---------------------------------------------------------------------------------------------------------

    /// <summary>Two groups: three pieces of the one, the last unseen, and one of the other.</summary>
    private static readonly MapSetRecord Plan = new(RecordId.Decimal(RecordTypes.MapSet, 99), "Plan", 100, Minimap: new MinimapPlan(
        [new(1, 1, 1, Small, 10, 10), new(1, 2, 1, Small, 40, 30), new(3, 1, 2, Big, 0, 0), new(1, 3, 1, Small, 70, 10)], []));

    private static MenuRecord Mapped(float? scale = null) => Hud(("a", new(Width: Px(60), Height: Px(60), Scale: scale, Map: new MenuMap(new MenuValue<bool>(MenuModels.Raised, null)))));

    private static List<MenuMapPiece> Pieces(MenuRun run) => [.. run.Pieces.SelectMany(MenuRun.MapOf)];

    [Fact]
    public void TheMinimapIsWholeFromItsTopLeftOrHasThePlayersPieceInTheMiddle()
    {
        var model = new HudModel { Set = Plan };
        model.Enter(0);
        var run = world.Run(model, Mapped());
        Tick(run, model, 60);
        // The piece is 8 square, and the others are where they are from it. The one that's not been seen isn't there.
        Assert.Equal([(26 + 30, 26 + 20), (26, 26)], Pieces(run).Select(p => ((int)p.Place.Left, (int)p.Place.Top)));
        Assert.Equal((255, 128), (Pieces(run)[1].Color.A, Pieces(run)[0].Color.A));
        model.Raise(true);
        Tick(run, model, 14);
        Assert.Equal((18f, 18f), (Pieces(run)[1].Place.Left, Pieces(run)[1].Place.Top));
        Tick(run, model, 14);
        Assert.Equal([(40, 30), (10, 10)], Pieces(run).Select(p => ((int)p.Place.Left, (int)p.Place.Top)));

        // Twice the size, the middle of the piece stays in the middle.
        model.Raise(false);
        var large = world.Run(model, Mapped(2));
        Tick(large, model, 60);
        Assert.Equal(new MenuRect(22, 22, 38, 38), Pieces(large)[1].Place);
    }

    [Fact]
    public void AnotherPieceSlidesInAndAnotherGroupIsThereAtOnceAsTheOldFadesWhereItWas()
    {
        var model = new HudModel { Set = Plan };
        model.Enter(0);
        var run = world.Run(model, Mapped());
        Tick(run, model, 60);
        model.Enter(1);
        Tick(run, model, 14);
        Assert.Equal(26 + 15, Pieces(run)[0].Place.Left);
        Tick(run, model, 60);
        Assert.Equal((26f, 26 - 30f), (Pieces(run)[0].Place.Left, Pieces(run)[1].Place.Left));
        model.Enter(2);
        Tick(run, model, 4);
        Assert.Equal([Small, Small, Big], Pieces(run).Select(p => p.Image));
        Assert.Equal((26f, 10f), (Pieces(run)[0].Place.Left, Pieces(run)[2].Place.Left));
        Tick(run, model, 60);
        Assert.Equal([Big], Pieces(run).Select(p => p.Image));
        // Settled, it's still.
        var changes = run.Changes;
        Tick(run, model, 60);
        Assert.Equal(changes, run.Changes);
    }

    [Fact]
    public void ARunMadeLateHasItsPiecesAsBrightAsTheyWouldBe()
    {
        var model = new HudModel { Set = Plan, Ticks = 200 };
        model.Enter(0);
        Assert.Equal([128, 255], Pieces(world.Run(model, Mapped())).Select(p => (int)p.Color.A));
    }

    [Fact]
    public void WhereTheresNoMinimapTheresNothingOfIt()
    {
        var model = new HudModel();
        var run = world.Run(model, Mapped());
        Tick(run, model, 10);
        Assert.Empty(Pieces(run));
        (model.Set, model.Version) = (Plan, model.Version + 1);
        Tick(run, model, 10);
        Assert.Empty(Pieces(run));
        // In a conversation's, which none of them can be in, it's nothing too.
        Assert.Empty(Pieces(world.Run(new TestModel(), Mapped() with { Kind = MenuKind.Conversation })));
    }
}
