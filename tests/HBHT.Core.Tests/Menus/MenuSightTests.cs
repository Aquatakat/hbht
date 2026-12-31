using System.Numerics;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.Menus.MenuWorld;

namespace HBHT.Core.Tests.Menus;

/// <summary>A menu changed by hand (docs/systems/editor.md#editing-a-menu-by-sight): what each gesture makes of an element, by whatever it goes by, in whatever it's in.</summary>
public sealed class MenuSightTests(MenuWorld world) : IClassFixture<MenuWorld>
{
    private static MenuSize Px(int pixels) => MenuSize.Pixels(pixels);

    private static MenuElement Block(int width, int height, string? parent = null, int order = 0) => new(parent, order, Width: Px(width), Height: Px(height), Look: Look);

    private MenuSight Sight(MenuRecord menu, TestModel? model = null, MenuRecord? beneath = null, int width = 320, int height = 240) =>
        new(world.Set, menu, beneath, MenuStyles.For(world.Set).Offered[0], model ?? new TestModel(), (width, height));

    private MenuSight After(MenuSight sight, MenuTouch touch, TestModel? model = null, int width = 320, int height = 240) => Sight(touch.On(sight.Menu), model, null, width, height);

    private static (int X, int Y, int W, int H) Box(MenuSight sight, string name, int row = -1) =>
        sight.PlaceOf(name, row) is { Box: var b } ? (b.Left, b.Top, b.Right - b.Left, b.Bottom - b.Top) : throw new InvalidOperationException($"{name} isn't there.");

    private static MenuValue<T> Stops<T>(string bind, params (float At, T Value)[] stops) where T : struct => new(bind, null, [.. stops.Select(s => new MenuStop<T>(s.At, s.Value))]);

    // ---- Moving --------------------------------------------------------------------------------------------------------------

    [Fact]
    public void AMoveIsOfItsXAndYWhateverPointItsPlacedBy()
    {
        var sight = Sight(Menu(("p", Block(200, 101)), ("a", Block(51, 20, "p") with { At = new(0.5f, 1), Y = -4 })));
        var touch = sight.Move("a", -1, 7, -3);
        Assert.Equal((7, -7), (touch.Elements["a"].X!.Value.Given, touch.Elements["a"].Y!.Value.Given));
        var (x, y, _, _) = Box(sight, "a");
        Assert.Equal((x + 7, y - 3, 51, 20), Box(After(sight, touch), "a"));
    }

    [Fact]
    public void APlaceThatGoesByStopsHasThemAllMoved()
    {
        var e = Block(10, 10) with { Y = Stops("speaking", (0, 42), (1, -14)) };
        foreach (var speaking in new[] { false, true })
        {
            var model = new TestModel { Speaking = speaking };
            var sight = Sight(Menu(("a", e)), model);
            Assert.True(sight.HoldOf("a").IsAtStop);
            var all = sight.Move("a", -1, 0, 5).Elements["a"].Y!.Value;
            Assert.Equal("speaking", all.Bind);
            Assert.Equal([47, -9], all.Stops!.Select(s => s.Value));
            Assert.Equal(speaking ? [42, -9] : [47, -14], sight.Move("a", -1, 0, 5, onlyStop: true).Elements["a"].Y!.Value.Stops!.Select(s => s.Value));
        }
    }

    [Fact]
    public void AValueAsItIsIsntMadeANumberUnlessThatsAsked()
    {
        var e = Block(10, 10, "p") with { X = new MenuValue<int>("c.number", null) };
        var sight = Sight(Menu(("p", new(Stack: MenuStack.Column, Rows: new MenuRows("choices", "c"))), ("a", e)), new TestModel { Choices = ["a", "b"] });
        var hold = sight.HoldOf("a", 1);
        Assert.Contains("{c.number}", hold.Across);
        Assert.Null(hold.Down);
        var moved = sight.Move("a", 1, 9, 2).Elements["a"];
        Assert.Equal((e.X, 2), (moved.X, moved.Y!.Value.Given));
        // It's what it is in the row it was taken hold of in.
        var given = Assert.Single(hold.Offers).Touch.Elements["a"];
        Assert.Equal(new MenuValue<int>(null, 2), given.X);
    }

    [Fact]
    public void GoingBackToNoOffsetIsNoneUnlessItsWrittenBeneath()
    {
        var beneath = Menu(("a", Block(10, 10)), ("b", Block(10, 10) with { X = 0 }));
        var sight = Sight(Menu(("a", Block(10, 10) with { X = 5 }), ("b", Block(10, 10) with { X = 5 })), beneath: beneath);
        Assert.Null(sight.Move("a", -1, -5, 0).Elements["a"].X);
        Assert.Equal(0, sight.Move("b", -1, -5, 0).Elements["b"].X!.Value.Given);
    }

    // ---- Sizing --------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0.5f, 0.5f)]
    [InlineData(1, 1)]
    [InlineData(0.25f, 0.8f)]
    public void ASideIsDraggedAndTheOneAcrossFromItStays(float across, float down)
    {
        var sight = Sight(Menu(("p", Block(203, 157) with { X = 11, Y = 7 }), ("a", Block(51, 20, "p") with { At = new(across, down) })));
        var (x, y, w, h) = Box(sight, "a");
        Assert.Equal((x, y, w + 9, h + 4), Box(After(sight, sight.Size("a", -1, MenuSide.Right | MenuSide.Bottom, 9, 4)), "a"));
        Assert.Equal((x - 5, y + 3, w + 5, h - 3), Box(After(sight, sight.Size("a", -1, MenuSide.Left | MenuSide.Top, -5, 3)), "a"));
        // Never to nothing, and what isn't dragged isn't written.
        Assert.Equal((x + w - 1, y, 1, h), Box(After(sight, sight.Size("a", -1, MenuSide.Left, 500, 40)), "a"));
        Assert.Equal(20, sight.Size("a", -1, MenuSide.Left, 500, 40).Elements["a"].Height!.Value.Given!.Value.Value);
    }

    [Theory]
    [InlineData(200)]
    [InlineData(173)]
    [InlineData(4001)]
    [InlineData(3)]
    public void AShareStaysOneInAsFewDigitsAsSayIt(int room)
    {
        for (var wanted = 1; wanted <= room; wanted += Math.Max(1, room / 200))
        {
            var share = MenuSight.PercentOf(wanted, room, MenuSize.Percent(50), null);
            Assert.Equal(wanted, MenuLayout.Share(share, room));
            Assert.InRange(share, 0, 100);
        }
        Assert.Equal(25, MenuSight.PercentOf(room == 200 ? 50 : MenuLayout.Share(25, room), room, MenuSize.Percent(25), null));
        // What it is without the mod is gone back to, however it was put.
        Assert.Equal(33.25f, MenuSight.PercentOf(MenuLayout.Share(33.25f, room), room, MenuSize.Percent(33), MenuSize.Percent(33.25f)));
        Assert.Equal(100, MenuSight.PercentOf(room + 40, room, MenuSize.Percent(50), null));
    }

    [Fact]
    public void ASizeByStopsHasTheOneItsAtDragged()
    {
        var e = new MenuElement(Width: Stops("speaking", (0, Px(76)), (1, Px(152))), Height: Px(10), Look: Look);
        var sight = Sight(Menu(("a", e)), new TestModel { Speaking = true });
        Assert.Equal([76, 160], sight.Size("a", -1, MenuSide.Right, 8, 0).Elements["a"].Width!.Value.Stops!.Select(s => (int)s.Value.Value));
        // Between two there's none to drag.
        var between = Sight(Menu(("p", new(Stack: MenuStack.Column, Rows: new MenuRows("choices", "c"))), ("a", e with { Parent = "p", Width = Stops("c.number", (0, Px(10)), (2, Px(30))) })), new TestModel { Choices = ["a", "b"] });
        Assert.Contains("between two", between.HoldOf("a", 0).Wide);
        Assert.Null(between.HoldOf("a", 1).Wide);
        Assert.Equal((0, 0, 20, 10), Box(After(between, between.Size("a", 0, MenuSide.Right, 5, 0), new TestModel { Choices = ["a", "b"] }), "a", 0));
    }

    [Fact]
    public void WhatsAsLargeAsWhatsInItSaysSoAndOffersASizeThatChangesNothing()
    {
        var sight = Sight(Menu(("p", Block(200, 100)), ("a", new("p", Text: "aaaa", Look: Look)), ("b", new("p", 1, Width: MenuSize.Fill, Height: Px(9), Look: Look))));
        var hold = sight.HoldOf("a");
        Assert.Equal(("a is as wide as what's in it.", "a is as tall as what's in it."), (hold.Wide, hold.Tall));
        Assert.Equal(["Give it a width", "Give it a height"], hold.Offers.Select(o => o.Label));
        Assert.Equal(hold.Wide, hold.WhyNot(MenuSide.Left));
        Assert.Contains("fills", sight.HoldOf("b").Wide);
        Assert.Null(sight.HoldOf("b").WhyNot(MenuSide.Left | MenuSide.Top));
        foreach (var offer in hold.Offers)
            Assert.Equal(Box(sight, "a"), Box(After(sight, offer.Touch), "a"));
        Assert.Same(sight.Menu.Elements["a"], sight.Size("a", -1, MenuSide.Right, 9, 0).Elements["a"]);
    }

    [Fact]
    public void ASizeKeepsToItsLeastAndItsMost()
    {
        var sight = Sight(Menu(("a", Block(50, 20) with { MinWidth = 40, MaxWidth = 60 })));
        Assert.Equal((0, 0, 60, 20), Box(After(sight, sight.Size("a", -1, MenuSide.Right, 100, 0)), "a"));
        Assert.Equal(60, sight.Size("a", -1, MenuSide.Right, 100, 0).Elements["a"].Width!.Value.Given!.Value.Value);
        Assert.Equal((10, 0, 40, 20), Box(After(sight, sight.Size("a", -1, MenuSide.Left, 100, 0)), "a"));
    }

    [Fact]
    public void InAStackASideThatsLinedUpInTheMiddleGoesWithThePointer()
    {
        var sight = Sight(Menu(("p", Block(200, 100) with { Stack = MenuStack.Column, Align = new(0.5f, 0) }), ("a", Block(50, 20, "p"))));
        Assert.Equal((65, 0, 70, 20), Box(After(sight, sight.Size("a", -1, MenuSide.Right, 10, 0)), "a"));
        var hold = Sight(Menu(("p", Block(200, 100) with { Stack = MenuStack.Column, Align = new(1, 0) }), ("a", Block(50, 20, "p")))).HoldOf("a");
        Assert.Equal((MenuSide.Left | MenuSide.Bottom, MenuStack.Column), (hold.Sides, hold.Stack));
    }

    // ---- Room, and the points ------------------------------------------------------------------------------------------------

    [Fact]
    public void PaddingMarginAndGapAreDraggedASideAtATime()
    {
        var sight = Sight(Menu(("p", new(Stack: MenuStack.Column, Gap: 4, Padding: new MenuSides(1, 2, 3, 4))), ("a", Block(50, 20, "p"))));
        Assert.Equal(new MenuSides(1, 2, 9, 4), sight.Room("p", MenuRoom.Padding, MenuSide.Right, 6).Elements["p"].Padding);
        Assert.Equal(new MenuSides(0, 2, 3, 4), sight.Room("p", MenuRoom.Padding, MenuSide.Left, -9).Elements["p"].Padding);
        Assert.Equal(0, sight.Room("p", MenuRoom.Gap, MenuSide.None, -9).Elements["p"].Gap);
        Assert.Equal(new MenuSides(Top: -9), sight.Room("a", MenuRoom.Margin, MenuSide.Top, -9).Elements["a"].Margin);
        Assert.Null(After(sight, sight.Room("a", MenuRoom.Margin, MenuSide.Top, 3)).Room("a", MenuRoom.Margin, MenuSide.Top, -3).Elements["a"].Margin);
    }

    [Fact]
    public void APointIsPickedAndTheElementStaysWhereItIs()
    {
        var shares = new[] { 0, 0.5f, 1 };
        var points = shares.SelectMany(y => shares.Select(x => new Vector2(x, y))).ToList();
        var sight = Sight(Menu(("p", Block(203, 157) with { X = 11 }), ("a", Block(51, 20, "p") with { X = 30, Y = Stops("speaking", (0, 5), (1, 50)) })));
        var was = Box(sight, "a");
        foreach (var at in points)
        {
            var placed = After(sight, sight.Point("a", -1, at, null));
            Assert.Equal(was, Box(placed, "a"));
            Assert.Null(placed.Menu.Elements["a"].Pivot);
            foreach (var pivot in points)
            {
                var both = After(placed, placed.Point("a", -1, null, pivot));
                Assert.Equal(was, Box(both, "a"));
                Assert.Equal(pivot == at ? null : pivot, both.Menu.Elements["a"].Pivot);
            }
        }
        Assert.Contains("align", Sight(Menu(("p", new(Stack: MenuStack.Row)), ("a", Block(1, 1, "p")))).WhyNoPoints("a"));
        Assert.Equal(["top left", "bottom", "middle", "right"], new Vector2[] { new(0, 0), new(0.5f, 1), new(0.5f, 0.5f), new(1, 0.5f) }.Select(MenuSight.WordsOf));
    }

    // ---- Lines to go by ------------------------------------------------------------------------------------------------------

    [Fact]
    public void WhatsDraggedIsBroughtToTheEdgesAndMiddlesNearIt()
    {
        var sight = Sight(Menu(("p", Block(200, 100)), ("a", Block(51, 20, "p") with { X = 10, Y = 60 }), ("b", Block(40, 30, "p") with { X = 120, Y = 10 })));
        // Its middle to the parent's, which at an odd size is half a unit off, to the left as the layout has it.
        var drag = new MenuDrag(sight, "a", -1, new(MenuGripKind.Move), 0, 0);
        Assert.True(drag.To(66, 0, true, 3));
        Assert.Equal((74, 60, 51, 20), Box(After(sight, drag.Touch), "a"));
        Assert.Contains(drag.Guides, g => g is { IsDown: true, At: 100 });
        Assert.False(drag.To(66, 0, true, 3));
        // Not with the key held that stops it.
        Assert.True(drag.To(66, 0, false));
        Assert.Equal((76, 60, 51, 20), Box(After(sight, drag.Touch), "a"));
        Assert.Empty(drag.Guides);
        // A side goes to the other's.
        var side = new MenuDrag(sight, "a", -1, new(MenuGripKind.Side, MenuSide.Right), 0, 0);
        side.To(57, 0, true, 3);
        Assert.Equal((10, 60, 110, 20), Box(After(sight, side.Touch), "a"));
    }

    // ---- Among the others ----------------------------------------------------------------------------------------------------

    [Fact]
    public void InAStackItTakesAnotherTurnWhereItsLetGoOf()
    {
        var sight = Sight(Menu(("p", new(Stack: MenuStack.Column, Look: Look)), ("a", Block(50, 20, "p")), ("b", Block(50, 20, "p", 1)), ("gone", Block(5, 5, "p", 1) with { Visible = new MenuGate("speaking") }), ("c", Block(50, 20, "p", 2))));
        var drag = new MenuDrag(sight, "a", -1, new(MenuGripKind.Turn), 5, 5);
        drag.To(5, 12, true);
        Assert.False(drag.IsChange);
        drag.To(5, 45, true);
        Assert.Equal(["b", "gone", "a", "c"], After(sight, drag.Touch).In("p"));
        Assert.Equal(40, drag.Slot!.Value.Line.Top);
        drag.To(5, 300, true);
        Assert.Equal(["b", "gone", "c", "a"], After(sight, drag.Touch).In("p"));
        drag.To(5, -300, true);
        Assert.False(drag.IsChange);
    }

    [Fact]
    public void AnotherParentKeepsItWhereItIsOrTakesItIn()
    {
        var sight = Sight(Menu(("s", Block(320, 240)), ("free", Block(100, 100, "s") with { X = 40, Y = 30 }), ("stack", new("s", 1, X: 7, Stack: MenuStack.Row)), ("a", Block(20, 20, "stack")), ("b", new("stack", 1, Height: MenuSize.Fill, Width: Px(5), Look: Look)),
            ("c", Block(9, 9, "s", 2) with { At = new(1, 1), X = -3 })));
        var put = sight.Put("a", -1, "free", 0);
        Assert.Equal(Box(sight, "a"), Box(After(sight, put.Touch!), "a"));
        Assert.Equal("a goes in free. It stays where it is on the screen.", put.Says);
        var within = sight.Put("c", -1, "stack", 1);
        Assert.Equal((null, null, null), (within.Touch!.Elements["c"].At, within.Touch.Elements["c"].Pivot, within.Touch.Elements["c"].X));
        Assert.Equal(["a", "c", "b"], After(sight, within.Touch).In("stack"));
        Assert.Equal("c goes in stack, after a. stack puts what's in it side by side, so it takes its turn there, and the place it had is let go of.", within.Says);
        // Where it can't.
        Assert.Contains("can't be in itself", sight.Put("stack", -1, "stack", 0).Says);
        Assert.Contains("a is in stack, so stack can't go in it", sight.Put("stack", -1, "a", 0).Says);
        Assert.Null(sight.Put("a", -1, null, 0).Touch);
        // What it's taken out of the stack by leaves it where it is.
        var offer = sight.HoldOf("a").Offers.Single(o => o.Label == "Take it out of stack");
        Assert.Equal(Box(sight, "a"), Box(After(sight, offer.Touch), "a"));
        Assert.Equal(["free", "stack", "a", "c"], After(sight, offer.Touch).In("s"));
    }

    [Fact]
    public void WhatARowKnowsIsSaidToBeLostOutsideIt()
    {
        var sight = Sight(Menu(("s", Block(320, 240)), ("list", new("s", Stack: MenuStack.Column, Rows: new MenuRows("choices", "c"))), ("row", new("list", Text: "{c.text}", Look: Look)), ("other", new("s", 1, Stack: MenuStack.Column, Rows: new MenuRows("choices", "d")))),
            new TestModel { Choices = ["aa", "bb"] });
        Assert.EndsWith("row goes by what a row of list's has, which there's none of there, so give it something else.", sight.Put("row", -1, "s", 0).Says);
        Assert.Contains("which can't be in another's row", sight.Put("other", -1, "list", 0).Says);
    }

    [Fact]
    public void OrdersChangeAsLittleAsTheyCanAndGoBackToWhatTheyWere()
    {
        Parallel.For(0, 3000, seed =>
        {
            var random = new Random(seed);
            var count = random.Next(2, 9);
            var beneath = Menu([("p", new(Stack: MenuStack.Column)), .. Enumerable.Range(0, count).Select(i => ($"e{i}", Block(5, 5, "p", random.Next(-1, 3))))]);
            var sight = Sight(beneath, beneath: beneath);
            var was = sight.In("p");
            for (var step = 0; step < 4; step++)
            {
                var (now, name) = (sight.In("p"), $"e{random.Next(count)}");
                var to = random.Next(count);
                List<string> wanted = [.. now.Where(n => n != name)];
                wanted.Insert(to, name);
                var touch = sight.Put(name, -1, "p", to).Touch!;
                sight = Sight(touch.On(sight.Menu), beneath: beneath);
                Assert.Equal(wanted, sight.In("p"));
                Assert.InRange(touch.Elements.Count(e => e.Value.Order != sight.Menu.Elements[e.Key].Order), 0, 0);
            }
            // Each back in its turn, and nothing of it is left.
            for (var i = 0; i < count; i++)
                sight = Sight(sight.Put(was[i], -1, "p", i).Touch!.On(sight.Menu), beneath: beneath);
            Assert.Equal(was, sight.In("p"));
            Assert.All(was, n => Assert.Equal(beneath.Elements[n].Order, sight.Menu.Elements[n].Order));
        });
    }

    // ---- Over random menus -----------------------------------------------------------------------------------------------------

    /// <summary>
    /// Whatever an element goes by, and whatever it's in: after a move by so much it's so much further on, in each row, with all that's in it, and nothing else has moved; a side that's dragged is as far on as it can be, and the one
    /// across from it is where it was in what it's in; another point leaves it where it is; and so does another parent that's no stack.
    /// </summary>
    [Fact]
    public void EveryGestureDoesWhatItSaysInRandomMenus()
    {
        var done = new int[5];
        Parallel.For(0, 4000, seed =>
        {
            var random = new Random(seed);
            var count = random.Next(2, 12);
            var names = Enumerable.Range(0, count).Select(i => $"e{i}").ToArray();
            var elements = new List<(string Name, MenuElement Element)>();
            for (var i = 0; i < count; i++)
                elements.Add((names[i], Element(random, elements, i)));
            var menu = Menu([.. elements]);
            var model = new TestModel { Line = "aab cad bab", Speaking = random.Next(2) == 0, Choices = [.. Enumerable.Range(0, random.Next(4)).Select(i => new string('a', i + 2))] };
            var (width, height) = (random.Next(100, 900), random.Next(100, 700));
            var sight = Sight(menu, model, null, width, height);
            MenuSight Then(MenuTouch touch) => After(sight, touch, model, width, height);
            foreach (var place in sight.Places.Where(_ => random.Next(2) == 0).Take(4))
            {
                var (name, e) = (place.Element, menu.Elements[place.Element]);
                var hold = sight.HoldOf(name, place.Row);
                var (a, b) = (random.Next(-60, 61), random.Next(-60, 61));

                // Moved.
                var moved = Then(sight.Move(name, place.Row, a, b));
                var (dx, dy) = (hold.Across is null ? a : 0, hold.Down is null ? b : 0);
                Assert.Equal(sight.Places.Count, moved.Places.Count);
                var inIt = sight.Within(name);
                foreach (var (before, after) in sight.Places.Zip(moved.Places))
                {
                    var (x, y) = inIt.Contains(before.Element) ? (dx, dy) : (0, 0);
                    Assert.True((before.Box.Left + x, before.Box.Top + y, before.Box.Right + x, before.Box.Bottom + y) == (after.Box.Left, after.Box.Top, after.Box.Right, after.Box.Bottom), $"seed {seed}: {name} by {a}, {b}: {before} is {after}");
                }
                Interlocked.Increment(ref done[0]);

                // Sized, by a side it has.
                var sides = (random.Next(2) == 0 ? MenuSide.Left : MenuSide.Right) | (random.Next(2) == 0 ? MenuSide.Top : MenuSide.Bottom);
                if (hold.Stack is null)
                {
                    var sized = Then(sight.Size(name, place.Row, sides, a, b)).PlaceOf(name, place.Row)!;
                    Check(hold.Wide, (sides & MenuSide.Left) != 0, a, place.Box.Left, place.Box.Right, place.Room.Left, sized.Box.Left, sized.Box.Right, sized.Room.Left, e.MinWidth, e.MaxWidth, e.X, e.Width, place.Room.Right - place.Room.Left);
                    Check(hold.Tall, (sides & MenuSide.Top) != 0, b, place.Box.Top, place.Box.Bottom, place.Room.Top, sized.Box.Top, sized.Box.Bottom, sized.Room.Top, e.MinHeight, e.MaxHeight, e.Y, e.Height, place.Room.Bottom - place.Room.Top);
                }

                // Placed by another point, and put in another.
                if (sight.WhyNoPoints(name) is null)
                {
                    var point = new Vector2(random.Next(3) / 2f, random.Next(3) / 2f);
                    Assert.True(place.Box == Then(sight.Point(name, place.Row, random.Next(2) == 0 ? point : null, point)).PlaceOf(name, place.Row)!.Box, $"seed {seed}: {name} by {point}");
                    Interlocked.Increment(ref done[2]);
                }
                var other = names[random.Next(count)];
                if (hold is { Across: null, Down: null } && e.Parent is not null && menu.Elements[other] is { Stack: null } && sight.Put(name, place.Row, other, random.Next(5)) is { Touch: { } touch } put
                    && Then(touch).PlaceOf(name, place.Row) is { } there && there.Row == place.Row && other != e.Parent)
                {
                    Assert.True((place.Box.Left, place.Box.Top) == (there.Box.Left, there.Box.Top), $"seed {seed}: {name} in {other}: {place} is {there}. {put.Says}");
                    Interlocked.Increment(ref done[3]);
                }

                void Check(string? why, bool isNear, int by, int near, int far, int room, int near2, int far2, int room2, MenuValue<int>? least, MenuValue<int>? most, MenuValue<int>? offset, MenuValue<MenuSize>? size, int large)
                {
                    if (why is not null)
                        return;
                    var wanted = Math.Max(far - near + (isNear ? -by : by), Math.Min(far - near, 1));
                    if (size!.Value is { Given.Kind: MenuSizeKind.Share } or { Stops: [{ Value.Kind: MenuSizeKind.Share }, ..] })
                        wanted = Math.Min(wanted, Math.Max(large, 0));
                    wanted = Math.Max(Math.Min(wanted, most?.Given ?? int.MaxValue), least?.Given ?? 0);
                    Assert.True(wanted == far2 - near2, $"seed {seed}: {name} {sides} by {a}, {b} is {far2 - near2}, not {wanted}");
                    if (offset is null or { Bind: null })
                        Assert.True((isNear ? far - room : near - room) == (isNear ? far2 - room2 : near2 - room2), $"seed {seed}: {name} {sides} by {a}, {b}: the other side has moved");
                    Interlocked.Increment(ref done[1]);
                }
            }
        });
        Assert.All(done[..4], n => Assert.True(n > 500, string.Join(", ", done)));
    }

    /// <summary>An element that the game would take, but for its text's look: any way of placing and sizing, in any of those before it.</summary>
    private static MenuElement Element(Random random, List<(string Name, MenuElement Element)> before, int index)
    {
        var parent = index == 0 ? ((string Name, MenuElement Element)?)null : before[random.Next(before.Count)];
        var isInRow = parent is { } p && IsInRow(p.Element);
        var isStacked = parent is { Element: { Stack: not null, Rows: null } };
        var stack = random.Next(3) switch { 0 => MenuStack.Row, 1 => MenuStack.Column, _ => (MenuStack?)null };
        Vector2? Point() => isStacked || random.Next(3) == 0 ? null : new(random.Next(5) / 4f, random.Next(3) == 0 ? 0.3f : random.Next(3) / 2f);
        MenuSides? Sides(int least) => random.Next(3) == 0 ? new(random.Next(least, 9), random.Next(least, 9), random.Next(least, 9), random.Next(least, 9)) : null;
        return new MenuElement(parent?.Name, random.Next(3), Point(), Point(), Offset(), Offset(), Size(true), Size(false), random.Next(5) == 0 ? random.Next(40) : null, random.Next(5) == 0 ? random.Next(40, 90) : null,
            random.Next(5) == 0 ? random.Next(40) : null, random.Next(5) == 0 ? random.Next(40, 90) : null, stack, stack is null ? 0 : random.Next(6), stack is null || random.Next(2) == 0 ? null : new(random.Next(3) / 2f, random.Next(3) / 2f),
            Sides(0), Sides(-6), Glide: random.Next(4) == 0 ? 20 : 0, Rows: stack is not null && !isInRow && random.Next(3) == 0 ? new MenuRows("choices", "c") : null, Visible: random.Next(8) == 0 ? new MenuGate("speaking") : null,
            Opacity: random.Next(9) == 0 ? 0f : null, Look: Look, Text: random.Next(3) == 0 ? "{line}" : null, Wrap: random.Next(2) == 0)
        {
            Shift = random.Next(6) == 0 ? new MenuShift(2.5f, Stops("speaking", (0, 1f), (1, 7.5f))) : null, Orbit = random.Next(9) == 0 ? new MenuOrbit(30f, 12f) : null,
        };

        // What's in a row, or in what is.
        bool IsInRow(MenuElement e) => e.Rows is not null || e.Parent is { } above && IsInRow(before.First(b => b.Name == above).Element);

        MenuValue<int>? Offset() => random.Next(8) switch
        {
            0 => null, 1 => Stops("speaking", (0, random.Next(-40, 40)), (1, random.Next(-40, 40))), 2 when isInRow => new MenuValue<int>("c.number", null), _ => random.Next(-50, 50),
        };

        MenuValue<MenuSize>? Size(bool isAcross)
        {
            var isGiven = parent is not { } holder || (holder.Element.Rows is null || holder.Element.Stack == (isAcross ? MenuStack.Column : MenuStack.Row))
                && (isAcross ? holder.Element.Width : holder.Element.Height) is { } its && (its.Stops?[0].Value.Kind ?? its.Given!.Value.Kind) != MenuSizeKind.Content;
            return random.Next(isGiven ? 7 : 4) switch
            {
                0 => null, 1 => Stops("speaking", (0, Px(random.Next(80))), (1, Px(random.Next(80)))), 2 or 3 => Px(random.Next(120)), 4 => MenuSize.Percent(random.Next(1, 201) / 2f),
                5 => Stops("speaking", (0, MenuSize.Percent(random.Next(101))), (1, MenuSize.Percent(random.Next(101)))), _ => MenuSize.Fill,
            };
        }
    }

    /// <summary>What would let something be dragged changes nothing by itself.</summary>
    [Fact]
    public void AnOfferLeavesEverythingWhereItIs()
    {
        var done = 0;
        Parallel.For(0, 1500, seed =>
        {
            var random = new Random(seed);
            var elements = new List<(string Name, MenuElement Element)>();
            for (var i = 0; i < 8; i++)
                elements.Add(($"e{i}", Element(random, elements, i) with { Rows = null }));
            var sight = Sight(Menu([.. elements]), new TestModel { Line = "aab cad", Speaking = true });
            foreach (var place in sight.Places)
            {
                foreach (var offer in sight.HoldOf(place.Element).Offers)
                {
                    var after = After(sight, offer.Touch, new TestModel { Line = "aab cad", Speaking = true });
                    // Out of its stack it may be as wide as what's in it asks, or another share.
                    var (was, now) = (place.Box, after.PlaceOf(place.Element)!.Box);
                    var isStacked = sight.HoldOf(place.Element).Stack is not null;
                    // In a stack that's as large as what's in it, one that filled it has the others make room for what it says now.
                    Assert.True(offer.Label.StartsWith("Take", StringComparison.Ordinal) ? (was.Left, was.Top) == (now.Left, now.Top)
                        : isStacked ? offer.Label.EndsWith("width", StringComparison.Ordinal) ? was.Right - was.Left == now.Right - now.Left : was.Bottom - was.Top == now.Bottom - now.Top : was == now, $"seed {seed}: {place.Element}, {offer.Label}: {place.Box} is {after.PlaceOf(place.Element)!.Box}");
                    if (offer.Label == "Give it a width")
                        Assert.Null(after.HoldOf(place.Element).Wide);
                    Interlocked.Increment(ref done);
                }
            }
        });
        Assert.True(done > 1000);
    }

    [Fact]
    public void TheLargestMenuIsDraggedSoon()
    {
        var elements = new List<(string, MenuElement)> { ("e0", Block(1920, 1080)) };
        for (var i = 1; i < MenuRecord.MostElements; i++)
            elements.Add(($"e{i}", new($"e{(i - 1) / 4}", i, new(0.5f, 0.5f), null, i, i, i < 60 ? MenuSize.Percent(50) : Px(20), Px(20), Look: Look, Text: "aa bb cc dd", Wrap: true)));
        var sight = Sight(Menu([.. elements]), width: 1920, height: 1080);
        var drag = new MenuDrag(sight, "e9", -1, new(MenuGripKind.Side, MenuSide.Left | MenuSide.Top), 0, 0);
        drag.To(1, 1, true, 4);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 100; i++)
            drag.To(i % 37 + 2, i % 23, true, 4);
        // A move of the pointer takes a few milliseconds of a frame's, with room for a busy machine.
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(4), $"{watch.Elapsed}");
    }
}
