using System.Numerics;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.Menus.MenuWorld;

namespace HBHT.Core.Tests.Menus;

/// <summary>Every rule of where a menu's elements go and how large they are (docs/systems/menus.md#laying-out), over a screen of 320 × 240 unless it says.</summary>
public sealed class MenuLayoutTests(MenuWorld world) : IClassFixture<MenuWorld>
{
    private static MenuSize Px(int pixels) => MenuSize.Pixels(pixels);

    private static MenuValue<RecordId> Of(RecordId image) => new(null, image);

    /// <summary>A box of a size.</summary>
    private static MenuElement Block(int width, int height, string? parent = null, int order = 0) => new(parent, order, Width: Px(width), Height: Px(height), Look: Look);

    private static MenuElement Words(string text, string? parent = null, int order = 0) => new(parent, order, Text: text, Look: Look);

    // ---- Place ---------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(1, 1, 270, 220)]
    [InlineData(0.5f, 1, 135, 220)]
    [InlineData(0.5f, 0.5f, 135, 110)]
    public void AtPutsTheSameShareOfAnElementAtThatShareOfItsParent(float across, float down, int x, int y) =>
        Assert.Equal((x, y, 50, 20), world.Places(Menu(("a", Block(50, 20) with { At = new Vector2(across, down) })))["a"]);

    [Fact]
    public void PivotIsTheShareOfTheElementItself()
    {
        var menu = Menu(("a", Block(50, 20) with { At = new Vector2(0.5f, 0.5f), Pivot = new Vector2(0, 1) }));
        Assert.Equal((160, 100, 50, 20), world.Places(menu)["a"]);
    }

    [Fact]
    public void XAndYMoveItFromThereAndChangeNothingElse()
    {
        var menu = Menu(("p", new(Look: Look)), ("a", Block(50, 20, "p") with { X = 7, Y = -3 }));
        var places = world.Places(menu);
        Assert.Equal((7, -3, 50, 20), places["a"]);
        Assert.Equal((0, 0, 50, 20), places["p"]);
    }

    [Fact]
    public void HalfAPixelGoesLeftAndUp()
    {
        Assert.Equal((134, 109, 51, 21), world.Places(Menu(("a", Block(51, 21) with { At = new Vector2(0.5f, 0.5f) })))["a"]);
        Assert.Equal((-1, 0, 321, 20), world.Places(Menu(("a", Block(321, 20) with { At = new Vector2(0.5f, 0) })))["a"]);
    }

    [Fact]
    public void AWiderScreenMovesWhatsAtItsMiddleAndItsEdge()
    {
        var menu = Menu(("a", Block(50, 20) with { At = new Vector2(0.5f, 1) }), ("b", Block(50, 20) with { At = new Vector2(1, 0) }));
        var places = world.Places(menu, width: 852, height: 480);
        Assert.Equal((401, 460, 50, 20), places["a"]);
        Assert.Equal((802, 0, 50, 20), places["b"]);
    }

    // ---- Size ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void AnElementIsAsLargeAsWhatsInItUnlessItSays()
    {
        var places = world.Places(Menu(
            ("p", new(Look: Look, Padding: new MenuSides(1, 2, 3, 4))), ("a", Block(50, 20, "p") with { Margin = new MenuSides(5, 6, 7, 8) }), ("b", Block(10, 60, "p"))));
        // The largest of them each way, with its margins, in the padding.
        Assert.Equal((0, 0, 1 + 5 + 50 + 7 + 3, 2 + 60 + 4), places["p"]);
        Assert.Equal((1 + 5, 2 + 6, 50, 20), places["a"]);
        Assert.Equal((1, 2, 10, 60), places["b"]);
    }

    [Fact]
    public void ASizeIsAShareOfItsParentWithinItsPaddingOrAllOfItButItsMargin()
    {
        var places = world.Places(Menu(("p", Block(110, 50) with { Padding = new MenuSides(5, 5, 5, 5) }),
            ("half", new("p", Width: MenuSize.Percent(50), Height: MenuSize.Percent(25), Look: Look)),
            ("all", new("p", Width: MenuSize.Fill, Height: MenuSize.Fill, Margin: new MenuSides(1, 2, 3, 4), Look: Look))));
        Assert.Equal((5, 5, 50, 10), places["half"]);
        Assert.Equal((6, 7, 96, 34), places["all"]);
    }

    [Fact]
    public void LeastAndMostBoundASizeAndTheLeastWins()
    {
        var places = world.Places(Menu(("a", Block(50, 20) with { MinWidth = 60, MaxHeight = 10 }), ("b", Block(50, 20) with { MinWidth = 60, MaxWidth = 40 }),
            ("c", new(MinWidth: 5, MinHeight: 6, Look: Look)), ("d", new(Width: MenuSize.Fill, Height: Px(1), MaxWidth: 100, Look: Look))));
        Assert.Equal((60, 10), (places["a"].W, places["a"].H));
        Assert.Equal(60, places["b"].W);
        Assert.Equal((5, 6), (places["c"].W, places["c"].H));
        Assert.Equal(100, places["d"].W);
    }

    [Fact]
    public void AMarginBelowNothingHangsOver()
    {
        var places = world.Places(Menu(("p", new(Look: Look)), ("a", Block(50, 20, "p") with { Margin = new MenuSides(Left: -3, Bottom: -4) })));
        Assert.Equal((0, 0, 47, 16), places["p"]);
        Assert.Equal((-3, 0, 50, 20), places["a"]);
    }

    [Fact]
    public void APictureIsItsOwnSizeAndOtherwiseFillsItsElement()
    {
        var run = world.Run(new TestModel(), Menu(("a", new(Image: Of(Big), Padding: new MenuSides(6, 6, 6, 6))), ("b", new(Image: Of(Big), Width: Px(100), Height: Px(10)))));
        Assert.Equal(new ScreenRect(0, 0, 52, 42), run.Pieces[0].Box);
        Assert.Equal(new ScreenRect(6, 6, 46, 36), run.Pieces[0].Inside);
        Assert.Equal(new ScreenRect(0, 0, 100, 10), run.Pieces[1].Inside);
    }

    // ---- Stacks --------------------------------------------------------------------------------------------------------------

    [Fact]
    public void AColumnPutsOneUnderAnotherInOrderAGapApart()
    {
        var places = world.Places(Menu(("p", new(Stack: MenuStack.Column, Gap: 4, Look: Look)),
            ("z", Block(50, 20, "p", 0)), ("a", Block(30, 10, "p", 1) with { Margin = new MenuSides(Top: 3) })));
        Assert.Equal((0, 0, 50, 20 + 4 + 3 + 10), places["p"]);
        Assert.Equal((0, 0, 50, 20), places["z"]);
        Assert.Equal((0, 27, 30, 10), places["a"]);
    }

    [Fact]
    public void WhatsOfOneOrderGoesByName()
    {
        var places = world.Places(Menu(("p", new(Stack: MenuStack.Row, Look: Look)), ("b", Block(1, 1, "p")), ("a", Block(2, 1, "p"))));
        Assert.Equal((0, 2), (places["a"].X, places["b"].X));
    }

    [Fact]
    public void AlignSharesTheRoomLeftBothWays()
    {
        var places = world.Places(Menu(("p", Block(100, 100) with { Stack = MenuStack.Column, Gap = 10, Align = new Vector2(0.5f, 1) }), ("a", Block(50, 20, "p")), ("b", Block(20, 20, "p", 1))));
        Assert.Equal((25, 50, 50, 20), places["a"]);
        Assert.Equal((40, 80, 20, 20), places["b"]);
        var row = world.Places(Menu(("p", Block(100, 100) with { Stack = MenuStack.Row, Align = new Vector2(1, 0.5f) }), ("a", Block(50, 20, "p"))));
        Assert.Equal((50, 40, 50, 20), row["a"]);
    }

    [Fact]
    public void WhatFillsAStackSharesWhatsLeft()
    {
        MenuElement Fill(int order) => new("p", order, Width: MenuSize.Fill, Height: MenuSize.Fill, Look: Look);
        var places = world.Places(Menu(("p", Block(101, 40) with { Stack = MenuStack.Row, Gap = 2 }), ("a", Fill(0)), ("b", Block(20, 10, "p", 1)), ("c", Fill(2))));
        // 101 less 20 and two gaps is 77: the odd pixel is the first's.
        Assert.Equal((0, 0, 39, 40), places["a"]);
        Assert.Equal((41, 0, 20, 10), places["b"]);
        Assert.Equal((63, 0, 38, 40), places["c"]);
    }

    [Fact]
    public void WhatFillsAStackThatsAsTallAsItsContentIsItsOwnUntilTheLeastLeavesMore()
    {
        MenuRecord Stack(int least) => Menu(("p", new(Stack: MenuStack.Column, MinHeight: least, Look: Look)), ("a", Words("a", "p") with { Height = MenuSize.Fill }), ("b", Block(5, 10, "p", 1)));
        Assert.Equal((11, 11, 21), (world.Places(Stack(0))["a"].H, world.Places(Stack(0))["b"].Y, world.Places(Stack(0))["p"].H));
        Assert.Equal((38, 38, 48), (world.Places(Stack(48))["a"].H, world.Places(Stack(48))["b"].Y, world.Places(Stack(48))["p"].H));
    }

    [Fact]
    public void ATextInARowHasTheRoomTheRestLeaves()
    {
        // "aa aa" is 23 wide, and has 20.
        var places = world.Places(Menu(("p", new(Width: Px(40), Stack: MenuStack.Row)), ("a", Block(20, 5, "p")), ("t", Words("aa aa", "p", 1) with { Wrap = true })));
        Assert.Equal((20, 0, 20, 22), places["t"]);
    }

    [Fact]
    public void WhatsHiddenLeavesItsPlaceAndItsGapAndWhatsClearDoesnt()
    {
        MenuRecord Stack(MenuElement middle) => Menu(("p", new(Stack: MenuStack.Column, Gap: 4, Look: Look)), ("a", Block(5, 10, "p")), ("b", middle), ("c", Block(5, 10, "p", 2)));
        var gated = Block(5, 10, "p", 1) with { Visible = new MenuGate(MenuModels.Speaking) };
        Assert.Equal(14, world.Places(Stack(gated))["c"].Y);
        Assert.Equal(28, world.Places(Stack(gated), new TestModel { Speaking = true })["c"].Y);
        Assert.Equal(28, world.Places(Stack(gated with { Visible = new MenuGate(MenuModels.Speaking, Inverted: true) }))["c"].Y);
        var clear = world.Places(Stack(Block(5, 10, "p", 1) with { Opacity = 0 }));
        Assert.Equal(28, clear["c"].Y);
        Assert.DoesNotContain("b", clear.Keys);
    }

    [Theory]
    [InlineData(MenuModels.Line)]
    [InlineData(MenuModels.SpeakerPortrait)]
    [InlineData(MenuModels.Choices)]
    public void AGateGoesByWhetherThereIsAny(string name)
    {
        var menu = Menu(("a", Block(1, 1) with { Visible = new MenuGate(name) }));
        Assert.Empty(world.Places(menu));
        Assert.Single(world.Places(menu, new TestModel { Line = "a", Portrait = Big, Choices = ["a"] }));
    }

    // ---- Text ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void ATextIsAsWideAsItsLongestLineAndAnElevenEach()
    {
        var places = world.Places(Menu(("a", Words("aa\nbbb"))));
        Assert.Equal((0, 0, 18, 22), places["a"]);
    }

    [Fact]
    public void ATextWrapsAtItsElementsWidthOrItsMost()
    {
        var text = "aa aa aa";
        // Without a width, it's as wide as it is or as there's room for.
        Assert.Equal((36, 11), Size(Words(text) with { Wrap = true }));
        Assert.Equal((25, 22), Size(Words(text) with { Wrap = true, MaxWidth = 25 }));
        Assert.Equal((30, 22), Size(Words(text) with { Wrap = true, Width = Px(30) }));
        Assert.Equal((12, 33), Size(Words(text) with { Wrap = true, Width = Px(12) }));
        // One that doesn't wrap goes over its edge.
        Assert.Equal((30, 11), Size(Words(text) with { Width = Px(30) }));

        (int, int) Size(MenuElement e) => world.Places(Menu(("a", e)))["a"] is var (_, _, w, h) ? (w, h) : default;
    }

    /// <summary>A look's text is in the slim font always, or only where it's wider than its element's <c>maxWidth</c> in the main one.</summary>
    [Theory]
    [InlineData("slim", 4, 30, 12)]
    [InlineData("slim", 4, null, 12)]
    [InlineData("fitting", 6, 30, 30)]
    [InlineData("fitting", 7, 30, 21)]
    [InlineData("fitting", 20, null, 100)]
    public void ATextIsInTheSlimFontWhereItsLookSays(string look, int letters, int? room, int wide)
    {
        var run = world.Run(new TestModel { Line = new string('a', letters) }, Menu(("a", Words("{line}") with { Look = RecordId.Named(RecordTypes.MenuLook, look), MaxWidth = room })));
        var piece = run.Pieces.Single(p => p.Text is not null);
        Assert.Equal((wide, RecordId.Decimal(RecordTypes.Font, wide == letters * 5 ? 0 : 1)), (piece.Box.Right - piece.Box.Left, piece.Font));
    }

    [Fact]
    public void AnEllipsisCutsATextShort()
    {
        var run = world.Run(new TestModel(), Menu(("a", Words("aaaaaaaaaa") with { Ellipsis = true, Width = Px(30) }))).Pieces[0];
        Assert.True(run.Text!.Glyphs.Max(g => g.X + g.Width) <= 30);
        Assert.True(run.Text.Glyphs.Count < 10);
    }

    /// <summary>A name before a number is what's cut short, as the number can't be, whichever of them comes first.</summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public void ATextThatCanBeCutShortLeavesTheRestTheirRoom(int name, int number)
    {
        var places = world.Places(Menu(("row", new MenuElement(Width: Px(40), Stack: MenuStack.Row)),
            ("name", Words("aaaaaaaaaa") with { Parent = "row", Order = name, Ellipsis = true }), ("number", Words("bb") with { Parent = "row", Order = number })));
        Assert.Equal(12, places["number"].W);
        Assert.InRange(places["name"].W, 1, 28);
        Assert.InRange(places["number"].X + 12, 12, 40);
    }

    [Theory]
    [InlineData(MenuTextAlign.Left, 0, 0)]
    [InlineData(MenuTextAlign.Center, 45, 42)]
    [InlineData(MenuTextAlign.Right, 90, 85)]
    public void EachLineIsLinedUpByItself(MenuTextAlign align, int first, int second)
    {
        var run = world.Run(new TestModel(), Menu(("a", Words("aa\naaa") with { Width = Px(100), TextAlign = align }))).Pieces[0].Text!;
        Assert.Equal([first, second], run.Glyphs.GroupBy(g => g.Y).Select(l => l.Min(g => g.X)));
    }

    [Fact]
    public void NamesInATextAreWhatTheModelKnows()
    {
        var model = new TestModel { Line = "ab", Name = "c", Choices = ["a", "bb"] };
        var run = world.Run(model, Menu(("a", Words("{line} {speaker.name}a"))));
        Assert.Equal(new TextLayout(TextLayoutTests.Font()).Print("ab ca", 0, 0, new ScreenRect(0, 0, 999, 999), new Rgba(255, 255, 255, 255)).Glyphs, run.Pieces[0].Text!.Glyphs);
    }

    [Fact]
    public void AnEmptyTextTakesNoRoomAndDrawsNothing() => Assert.Equal((0, 0, 0, 0), world.Places(Menu(("a", Words("{line}"))))["a"]);

    // ---- Lists ---------------------------------------------------------------------------------------------------------------

    private static MenuRecord List(MenuStack stack = MenuStack.Column, int gap = 4) => Menu(
        ("list", new(X: 10, Y: 20, Width: stack == MenuStack.Column ? Px(100) : null, Stack: stack, Gap: gap, Rows: new MenuRows(MenuModels.Choices, "choice"))),
        ("row", Words("{choice.number}{choice.text}", "list") with { Wrap = true }));

    [Fact]
    public void AListHasWhatsInItOnceARow()
    {
        var places = world.Places(List(), new TestModel { Choices = ["a", "a\nb", "c"] });
        // Digits have no glyph here, and take no room.
        Assert.Equal((10, 20, 5, 11), places["row0"]);
        Assert.Equal((10, 35, 6, 22), places["row1"]);
        Assert.Equal((10, 61, 4, 11), places["row2"]);
        var across = world.Places(List(MenuStack.Row), new TestModel { Choices = ["a", "b"] });
        Assert.Equal((19, 20, 6, 11), across["row1"]);
    }

    [Fact]
    public void ARowIsPointedAtAcrossTheListAndTheGapUnderItIsItsOwn()
    {
        var run = world.Run(new TestModel { Choices = ["a", "a\nb", "c"] }, List());
        Assert.Equal([new ScreenRect(10, 20, 110, 35), new(10, 35, 110, 61), new(10, 61, 110, 72)], run.Rows.Select(r => r.Place));
        Assert.Equal((0, 0, 1, 2), (run.RowAt(10, 20)?.Row, run.RowAt(109.9f, 34.9f)?.Row, run.RowAt(50, 35)?.Row, run.RowAt(50, 71)?.Row));
        Assert.Null(run.RowAt(9.9f, 30));
        Assert.Null(run.RowAt(110, 30));
        Assert.Null(run.RowAt(50, 72));
        Assert.Equal(MenuModels.Choices, run.RowAt(50, 50)?.List);
    }

    [Fact]
    public void OnlyTheCursorsRowIsChosen()
    {
        var run = world.Run(new TestModel { Choices = ["a", "b", "c"], CursorOn = 1 }, List());
        Assert.Equal([false, true, false], run.Pieces.Select(p => p.IsChosen));
    }

    [Fact]
    public void AListThatsClearIsntPointedAt()
    {
        var menu = List();
        menu = menu with { Elements = menu.Elements.ToDictionary(e => e.Key, e => e.Key == "list" ? e.Value with { Opacity = 0 } : e.Value) };
        Assert.Empty(world.Run(new TestModel { Choices = ["a"] }, menu).Rows);
    }

    // ---- What's drawn --------------------------------------------------------------------------------------------------------

    [Fact]
    public void AnElementIsDrawnBeforeWhatsInItAndOpacityGoesDown()
    {
        var run = world.Run(new TestModel(), Menu(("p", Block(50, 50) with { Opacity = 0.5f }), ("a", Block(5, 5, "p", 2)), ("b", Block(5, 5, "p", 1) with { Opacity = 0.5f }), ("z", Block(5, 5) with { Order = -1 })));
        Assert.Equal([("z", 1f), ("p", 0.5f), ("b", 0.25f), ("a", 0.5f)], run.Pieces.Select(p => (p.Element, p.Opacity)));
    }

    [Fact]
    public void AClipCutsWhatsInItAndNotItsOwnBox()
    {
        var run = world.Run(new TestModel { Choices = ["a", "a", "a"] }, Menu(("p", Block(50, 20) with { Clip = new MenuClipping(), Text = "a" }), ("a", Block(500, 500, "p") with { Clip = new MenuClipping(), X = 10 }),
            ("list", new("a", Width: Px(60), Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Choices, "c"))), ("row", Words("a", "list"))));
        Assert.Equal((null, new ScreenRect(0, 0, 50, 20)), (run.Pieces[0].Clip, run.Pieces[0].ClipInside));
        Assert.Equal((new ScreenRect(0, 0, 50, 20), new ScreenRect(10, 0, 50, 20)), (run.Pieces[1].Clip, run.Pieces[1].ClipInside));
        // The third row is past it, and the second half is.
        Assert.Equal([new ScreenRect(10, 0, 50, 11), new(10, 11, 50, 20)], run.Rows.Select(r => r.Place));
    }

    // ---- What validation would refuse, and never throws or hangs ---------------------------------------------------------------

    [Fact]
    public void WhatsInNothingOrInItselfIsLeftOut()
    {
        var places = world.Places(Menu(("a", Block(5, 5)), ("gone", Block(5, 5, "nothing")), ("self", Block(5, 5, "self")), ("x", Block(5, 5, "y")), ("y", Block(5, 5, "x"))));
        Assert.Equal(["a"], places.Keys);
    }

    [Fact]
    public void AShareOfWhatGoesByItsContentIsNothing() =>
        Assert.Equal((0, 0, 0, 7), world.Places(Menu(("p", new(Look: Look)), ("a", new("p", Width: MenuSize.Percent(50), Height: Px(7), Look: Look))))["p"]);

    [Fact]
    public void RandomMenusAndTextsAreAlwaysLaidOutAndSoon()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Parallel.For(0, 4000, seed =>
        {
            var random = new Random(seed);
            var count = random.Next(1, seed % 50 == 0 ? 300 : 14);
            var names = Enumerable.Range(0, count).Select(i => $"e{i}").ToArray();
            var isSane = seed % 2 == 0;
            var menu = Menu([.. names.Select((n, i) => (n, Element(random, names, i, isSane)))]) with { FadeIn = random.Next(-5, 5000), FadeOut = random.Next(3) == 0 ? new MenuValue<int>("speaking", null, From: Real(random), Each: Real(random)) : random.Next(-5, 5000) };
            var model = new TestModel
            {
                Line = Text(random), Name = Text(random), Speaking = random.Next(2) == 0, Portrait = random.Next(3) switch { 0 => null, 1 => Big, _ => RecordId.Parse("no:image/x") },
                Choices = [.. Enumerable.Range(0, random.Next(9)).Select(_ => Text(random))], CursorOn = random.Next(-1, 9),
            };
            var run = world.Run(model, menu, random.Next(5) == 0 ? random.Next(-5, 5) : random.Next(100, 4000), random.Next(100, 3000));
            for (var i = 0; i < 4; i++)
            {
                (model.Ticks, model.Shown) = (model.Ticks + random.Next(200), random.Next(2) == 0);
                run.Update();
                Assert.InRange(run.Opacity, 0, 1);
            }
            foreach (var piece in run.Pieces)
            {
                Assert.True(piece.Box.Right >= piece.Box.Left && piece.Box.Bottom >= piece.Box.Top, $"seed {seed}");
                Assert.InRange(piece.Opacity, 0, 1);
                _ = run.ColorOf(piece);
            }
            // What's in a stack keeps its order, and rows are where they can be pointed at.
            foreach (var row in run.Rows.Where(r => r.Mover is null && r.Cut is null))
                Assert.NotNull(run.RowAt(row.Place.Left, row.Place.Top));
        });
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(60), $"{watch.Elapsed}");
    }

    [Fact]
    public void TheDeepestAndLargestMenuIsLaidOutSoon()
    {
        // As deep as goes, twice over at each step, each as large as what's in it and wrapping: what would double with every step if a size were worked out afresh for each asker.
        var elements = new List<(string, MenuElement)>();
        for (var i = 0; i < MenuRecord.MostElements; i++)
            elements.Add(($"e{i}", new(i == 0 ? null : $"e{(i - 1) / (i < 200 ? 2 : 200) + (i < 200 ? 0 : i % 100 + 90)}", i, Stack: (MenuStack)(i % 2), Text: "aa bb cc dd", Wrap: true, Look: Look,
                Width: i % 3 == 0 ? MenuSize.Fill : null, Rows: i == 3 ? new MenuRows(MenuModels.Choices, "c") : null)));
        for (var i = 0; i < MenuRecord.MostDeep * 2; i++)
            elements[^(i + 1)] = ($"d{i}", new(i == 0 ? null : $"d{i - 1}", Stack: (MenuStack)(i % 2), Text: "aa bb cc dd", Wrap: true, Look: Look));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        world.Run(new TestModel { Choices = [.. Enumerable.Repeat("aaaa bbbb", 200)] }, Menu([.. elements]));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"{watch.Elapsed}");
    }

    private static string Text(Random random) => new([.. Enumerable.Range(0, random.Next(3) == 0 ? 0 : random.Next(120)).Select(_ => "aabbccdd   \n\u007F{}é"[random.Next(16)])]);

    private static float Real(Random random) => random.Next(12) switch { 0 => float.NaN, 1 => float.PositiveInfinity, 2 => float.MaxValue, 3 => -1, 4 => 0, _ => random.NextSingle() * 10 };

    private static MenuElement Element(Random random, string[] names, int index, bool isSane)
    {
        int Whole() => random.Next(isSane ? 1000 : 12) switch { 0 => int.MaxValue, 1 => int.MinValue, 2 => -random.Next(50), _ => random.Next(80) };
        Vector2? Point() => random.Next(2) == 0 ? null : isSane ? new(random.NextSingle(), random.NextSingle()) : new(Real(random), Real(random));
        MenuSides? Sides() => random.Next(3) == 0 ? new(Whole(), Whole(), Whole(), Whole()) : null;
        MenuSize? Size() => random.Next(6) switch { 0 => Px(Whole()), 1 => isSane ? MenuSize.Percent(random.Next(101)) : new MenuSize(MenuSizeKind.Share, Real(random)), 2 => MenuSize.Fill, 3 => MenuSize.Content, _ => null };
        // The values a model has, a row's in and out of one, and names of nothing.
        string Name() => new[] { "line", "speaking", "speaker.name", "speaker.portrait", "choices", "c.text", "c.number", "nothing", "c.x" }[random.Next(9)];
        return new MenuElement(random.Next(4) == 0 ? null : isSane ? index == 0 ? null : names[random.Next(index)] : random.Next(9) == 0 ? "nothing" : names[random.Next(names.Length)],
            random.Next(3), Point(), Point(), Whole(), Whole(), Size(), Size(), Whole() / 2, random.Next(4) == 0 ? Whole() : null, Whole() / 2, random.Next(4) == 0 ? Whole() : null,
            random.Next(3) switch { 0 => MenuStack.Row, 1 => MenuStack.Column, _ => null }, Whole(), Point(), Sides(), Sides(),
            Rows: random.Next(4) == 0 ? new MenuRows(random.Next(4) == 0 ? Name() : "choices", "c") : null, Visible: random.Next(5) == 0 ? new MenuGate(Name(), random.Next(2) == 0, random.Next(3) == 0 ? ["0", "1", "MustTake"] : null) : null,
            Opacity: random.Next(5) == 0 ? Moving() : null, Look: random.Next(3) == 0 ? null : Look,
            Image: random.Next(4) switch { 0 => new MenuValue<RecordId>(Name(), Big), 1 => Of(Small), _ => null },
            Text: random.Next(2) == 0 ? null : random.Next(2) == 0 ? "{" + Name() + "}" : Text(random), Wrap: random.Next(2) == 0, Ellipsis: random.Next(4) == 0, TextAlign: (MenuTextAlign)random.Next(3), Clip: random.Next(5) == 0 ? new MenuClipping() : null)
        {
            Shift = random.Next(5) == 0 ? new MenuShift(Moving(), Moving()) : null, Orbit = random.Next(5) == 0 ? new MenuOrbit(Moving(), Moving()) : null, Turn = random.Next(5) == 0 ? Moving() : null,
            Glide = random.Next(3) == 0 ? Whole() : 0, Scale = random.Next(5) == 0 ? Real(random) : null,
        };

        // Given, or by a flag or a number of a row's, with stops in any order.
        MenuValue<float> Moving() => random.Next(3) == 0 ? new MenuValue<float>("speaking", null, [new(Real(random), Real(random)), new(Real(random), Real(random))]) : random.Next(2) == 0 ? new MenuValue<float>("c.number", null) : Real(random);
    }
}
