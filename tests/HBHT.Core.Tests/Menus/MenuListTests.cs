using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.TestSupport;
using static HBHT.Core.Tests.Menus.MenuWorld;

namespace HBHT.Core.Tests.Menus;

/// <summary>A model of its own for what no menu of the game's has yet: a long list with a cursor, whose rows are known by a name, a page's number and what can be asked for.</summary>
internal sealed class ListModel : IMenuModel
{
    public const string List = "entries", Text = "text", Face = "face", Id = "id", Page = "page", Title = "title";

    public static readonly MenuModel Made = new(MenuKind.Popup, "the test's",
        [new(Page, MenuValueKind.Number, "Which page."), new(Title, MenuValueKind.Text, "What's on it.")],
        [new(List, "What there is.", HasCursor: true, [new(Text, MenuValueKind.Text, "What it says."), new(Face, MenuValueKind.Image, "Its picture."), new(Id, MenuValueKind.Text, "Which it is.")], Key: Id)],
        Commands: [new("accept", "Takes the row."), new("take", "Takes a row.", MenuCommandTakes.Row, List), new("volume", "Sets it.", MenuCommandTakes.Share)]);

    public MenuKind Kind => MenuKind.Popup;
    public MenuModel Declared => Made;
    public int Ticks { get; set; }
    public bool Shown { get; private set; } = true;
    public int ShownFrom { get; private set; }
    public int StartedFrom { get; set; }
    public int Version { get; private set; } = 1;
    public int On { get; private set; }
    public int PageOn { get; private set; }
    public string Said { get; private set; } = "a";
    public List<string> Entries { get; private set; } = [];

    public ListModel With(params string[] entries) => With(entries.AsEnumerable());

    public ListModel With(IEnumerable<string> entries)
    {
        (Entries, Version) = ([.. entries], Version + 1);
        return this;
    }

    public ListModel Put(int cursor)
    {
        (On, Version) = (cursor, Version + 1);
        return this;
    }

    private bool _isUsed = true;

    public bool IsUsed(string list) => _isUsed;

    public void Use(bool isUsed) => (_isUsed, Version) = (isUsed, Version + 1);

    public void Turn(int page, string? said = null) => (PageOn, Said, Version) = (page, said ?? Said, Version + 1);

    public void Show(bool shown) => (Shown, ShownFrom, Version) = (shown, Ticks, Version + 1);

    public object? Value(string name) => name switch { Page => PageOn, Title => Said, _ => throw new ArgumentException(name) };
    public int Rows(string list) => Entries.Count;
    public int Cursor(string list) => On;
    public static RecordId FaceOf(string entry) => RecordId.OfEngine(RecordTypes.Image, entry);
    public object? Value(string list, int row, string name) => name switch { Text or Id => Entries[row], Face => FaceOf(Entries[row]), _ => throw new ArgumentException(name) };
}

/// <summary>Lists that scroll, rows that go from place to place and what a press asks for (docs/systems/menus.md#a-list-that-scrolls).</summary>
public sealed class MenuListTests(MenuWorld world) : IClassFixture<MenuWorld>
{
    private static MenuValue<MenuSize> Px(int pixels) => MenuSize.Pixels(pixels);

    /// <summary>A list 100 wide and so tall, at (10, 20), each of whose rows is a text's lines.</summary>
    private static MenuRecord Listed(int? height, MenuScroll? scroll, MenuElement? row = null, int gap = 0, params (string Name, MenuElement Element)[] more) => Menu(
    [
        ("list", new MenuElement(X: 10, Y: 20, Width: Px(100), Height: height is { } tall ? Px(tall) : null, Stack: MenuStack.Column, Gap: gap, Rows: new MenuRows(ListModel.List, "entry"), Scroll: scroll)),
        ("row", (row ?? new MenuElement()) with { Parent = "list", Text = row?.Image is null ? "{entry.text}" : null, Look = Look }),
        .. more,
    ]) with { Kind = MenuKind.Popup };

    private static IEnumerable<string> Many(int count) => Enumerable.Range(0, count).Select(i => new string('a', i % 3 + 1));

    private static void Tick(MenuRun run, ListModel model, int ticks = 1)
    {
        for (var i = 0; i < ticks; i++)
        {
            model.Ticks++;
            run.Update();
        }
    }

    /// <summary>How far down the screen a row is drawn, or null for one that isn't in the list's window.</summary>
    private static float? TopOf(MenuRun run, int row)
    {
        for (var i = 0; i < run.Pieces.Count; i++)
        {
            if (run.Pieces[i].Row == row && run.DrawnOf(i) is var now && now.Clip is { } clip && now.Box.Bottom > clip.Top && now.Box.Top < clip.Bottom)
                return now.Box.Top;
        }
        return null;
    }

    private static int[] InSight(MenuRun run) => [.. run.Pieces.Select(p => p.Row).Where(r => r >= 0 && TopOf(run, r) is not null).Distinct()];

    [Fact]
    public void AListKeepsToItsRoomWithTheCursorsRowInSight()
    {
        var model = new ListModel().With(Many(20));
        var run = world.Run(model, Listed(44, new MenuScroll()));
        Assert.Equal([0, 1, 2, 3], InSight(run));
        model.Put(3);
        Tick(run, model);
        Assert.Equal(20f, TopOf(run, 0));
        // One further has it go on by just that.
        model.Put(4);
        Tick(run, model);
        Assert.Equal([1, 2, 3, 4], InSight(run));
        Assert.Equal(20f, TopOf(run, 1));
        model.Put(19);
        Tick(run, model);
        Assert.Equal([16, 17, 18, 19], InSight(run));
        model.Put(17);
        Tick(run, model);
        Assert.Equal([16, 17, 18, 19], InSight(run));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(4, 0)]
    [InlineData(5, 1)]
    [InlineData(12, 8)]
    [InlineData(16, 12)]
    [InlineData(19, 12)]
    public void KeptInTheMiddleItGoesFromRowToRow(int cursor, int first)
    {
        var run = world.Run(new ListModel().With(Many(20)).Put(cursor), Listed(88, new MenuScroll(Keep: MenuKeep.Middle, Step: 11)));
        Assert.Equal(first, InSight(run)[0]);
        Assert.Equal(20f, TopOf(run, first));
    }

    [Fact]
    public void ItGlidesThereAndSeveralPressesAddUp()
    {
        var model = new ListModel().With(Many(100));
        var run = world.Run(model, Listed(44, new MenuScroll(Ticks: 10)));
        model.Put(13);
        Tick(run, model, 5);
        // Ten rows on, and half the way. More than two windows is begun from two.
        Assert.Equal(20f + 13 * 11 - (110 - 88 / 2f), TopOf(run, 13) ?? run.DrawnOf(run.Pieces.ToList().FindIndex(p => p.Row == 13)).Box.Top);
        Tick(run, model, 5);
        Assert.Equal(20f + 33, TopOf(run, 13));
        // One row each at two ticks, both half done and a fifth.
        model.Put(14);
        Tick(run, model, 3);
        model.Put(15);
        Tick(run, model, 2);
        Assert.Equal(MathF.Round(132 - 5.5f - 11 * 0.8f), 20 + 14 * 11 - run.DrawnOf(run.Pieces.ToList().FindIndex(p => p.Row == 14)).Box.Top);
        Tick(run, model, 8);
        Assert.Equal([12, 13, 14, 15], InSight(run));
        var layouts = run.Layouts;
        Tick(run, model, 30);
        Assert.Equal(layouts, run.Layouts);
    }

    [Fact]
    public void AListOfNoneOneOrThousandsIsLaidOutAndOnlyWhatsNearIsMade()
    {
        var model = new ListModel();
        var run = world.Run(model, Listed(44, new MenuScroll(Ticks: 6)));
        Assert.Empty(run.Pieces);
        model.With("a").Put(0);
        Tick(run, model);
        Assert.Equal([0], InSight(run));
        model.With(Enumerable.Range(0, 5000).Select(i => $"a{(i % 2 == 0 ? "\na" : "")}")).Put(4999);
        Tick(run, model, 10);
        Assert.Equal(4999, InSight(run)[^1]);
        Assert.InRange(run.Pieces.Count, 2, 20);
        Assert.Equal(20f + 44 - 11, TopOf(run, 4999));
        // And with nothing in it again, with the cursor past its end.
        model.With();
        Tick(run, model);
        Assert.Empty(run.Pieces);
    }

    [Fact]
    public void RowsOfAnyHeightAreEachWhollyInSightAndOneTallerThanTheWindowFromItsTop()
    {
        var model = new ListModel().With("a", "a\na\na", "a", string.Join('\n', Enumerable.Repeat("a", 9)), "a", "a\na");
        var run = world.Run(model, Listed(40, new MenuScroll(), gap: 3));
        model.Put(1);
        Tick(run, model);
        Assert.Equal(20f + 40 - 33, TopOf(run, 1));
        model.Put(3);
        Tick(run, model);
        Assert.Equal(20f, TopOf(run, 3));
        model.Put(5);
        Tick(run, model);
        Assert.Equal(20f + 40 - 22, TopOf(run, 5));
        model.Put(2);
        Tick(run, model);
        Assert.Equal(20f, TopOf(run, 2));
    }

    [Fact]
    public void RowsComeAndGoWithTheCursorOnThem()
    {
        var model = new ListModel().With(Many(10)).Put(9);
        var run = world.Run(model, Listed(44, new MenuScroll()));
        Assert.Equal([6, 7, 8, 9], InSight(run));
        // The core has the cursor past the end until it puts it right.
        model.With(Many(6));
        Tick(run, model);
        Assert.Equal([2, 3, 4, 5], InSight(run));
        model.Put(5);
        Tick(run, model);
        Assert.Equal([2, 3, 4, 5], InSight(run));
        model.Put(-1);
        Tick(run, model);
        Assert.Equal([2, 3, 4, 5], InSight(run));
        model.With(Many(2)).Put(1);
        Tick(run, model);
        Assert.Equal([0, 1], InSight(run));
        Assert.Equal(20f, TopOf(run, 0));
    }

    [Fact]
    public void WhatsAboveAndBelowIsKnownAndMayTakeRoomOfItsOwn()
    {
        var gate = (string name) => new MenuGate($"{ListModel.List}.{name}");
        var model = new ListModel().With(Many(6));
        var run = world.Run(model, Listed(44, new MenuScroll(), more: [("up", new MenuElement(Text: "b", Look: Look, Visible: gate("above"))), ("down", new MenuElement(Text: "b", Look: Look, Visible: gate("below")))]));
        Assert.Equal("down", Arrows());
        model.Put(4);
        Tick(run, model);
        Assert.Equal("down up", Arrows());
        model.Put(5);
        Tick(run, model);
        Assert.Equal("up", Arrows());
        model.With("a").Put(0);
        Tick(run, model);
        Assert.Equal("", Arrows());

        string Arrows() => string.Join(' ', run.Pieces.Select(p => p.Element).Where(e => e is "up" or "down").Order());
    }

    [Fact]
    public void TheCursorsRowIsAValueOfItsOwn()
    {
        var run = world.Run(new ListModel().With("a", "a", "a").Put(1), Listed(44, new MenuScroll(), new MenuElement(Visible: new MenuGate("entry.chosen"))));
        Assert.Equal(1, Assert.Single(run.Pieces).Row);
    }

    /// <summary>A list beside the one that the cursor is in has a cursor too, which is kept in sight, and no row that's chosen.</summary>
    [Fact]
    public void AListThatIsntUsedHasNoRowChosen()
    {
        var model = new ListModel().With(Many(20)).Put(12);
        var run = world.Run(model, Listed(44, new MenuScroll()));
        Assert.Contains(run.Pieces, p => p.IsChosen);
        var sight = InSight(run);
        model.Use(false);
        Tick(run, model);
        Assert.DoesNotContain(run.Pieces, p => p.IsChosen);
        Assert.Equal(sight, InSight(run));
        run = world.Run(model, Listed(44, new MenuScroll(), new MenuElement(Visible: new MenuGate("entry.chosen"))));
        Assert.Empty(run.Pieces);
    }

    [Fact]
    public void TheWheelTurnsTheViewAndTheKeysBringItBack()
    {
        var model = new ListModel().With(Many(20));
        var run = world.Run(model, Listed(44, new MenuScroll()));
        Assert.False(run.Turn(5, 5, 1, out _));
        Assert.True(run.ScrollsAt(15, 25));
        Assert.False(run.Turn(15, 25, -1, out _));
        Assert.True(run.Turn(15, 25, 1, out _));
        Assert.True(run.Turn(15, 25, 5, out _));
        run.Update();
        Assert.Equal([6, 7, 8, 9], InSight(run));
        // Whatever else changes leaves it there.
        model.Turn(1);
        Tick(run, model);
        Assert.Equal([6, 7, 8, 9], InSight(run));
        // The pointer puts the cursor on a row there, and the keys take it on.
        run.Hold(ListModel.List, 9);
        model.Put(9);
        Tick(run, model);
        Assert.Equal([6, 7, 8, 9], InSight(run));
        model.Put(10);
        Tick(run, model);
        Assert.Equal([7, 8, 9, 10], InSight(run));
        Assert.True(run.Turn(15, 25, 100, out _));
        run.Update();
        Assert.Equal([16, 17, 18, 19], InSight(run));
        Assert.False(run.Turn(15, 25, 1, out _));
        model.Put(11);
        Tick(run, model);
        Assert.Equal(11, InSight(run)[0]);
    }

    /// <summary>Where the editor's wheel looks closer: beside a list, and on one that's all in sight.</summary>
    [Fact]
    public void AListHasMoreOnlyWhereItsRowsAreOutOfSight()
    {
        var run = world.Run(new ListModel().With(Many(20)), Listed(44, new MenuScroll()));
        Assert.Equal((false, true), (run.HasMoreAt(5, 5), run.HasMoreAt(15, 25)));
        // At its end it's still a list to turn, so that one notch too many looks no closer.
        run.Turn(15, 25, 100, out _);
        run.Update();
        Assert.True(run.HasMoreAt(15, 25));
        var all = world.Run(new ListModel().With(Many(3)), Listed(44, new MenuScroll()));
        Assert.Equal((true, false), (all.ScrollsAt(15, 25), all.HasMoreAt(15, 25)));
    }

    /// <summary>With the pointer kept still over a list, the wheel says which row has come under it, for the cursor to go there, and so what a click takes: on its way there, over rows of any height, and past a gap.</summary>
    [Fact]
    public void TheWheelSaysWhichRowIsUnderThePointerThen()
    {
        var model = new ListModel().With(Many(20));
        var run = world.Run(model, Listed(44, new MenuScroll()));
        var (pointed, before) = (run.RowAt(15, 45)!.Value.Row, InSight(run)[0]);
        Assert.True(run.Turn(15, 45, 1, out var carried));
        Assert.Equal(new MenuCarried(ListModel.List, pointed + 1), carried);
        Put(carried);
        Assert.Equal((pointed + 1, before + 1), (run.RowAt(15, 45)!.Value.Row, InSight(run)[0]));
        // Twice before the core has heard of the first, and to the end.
        Assert.True(run.Turn(15, 45, 1, out _));
        Assert.True(run.Turn(15, 45, 100, out carried));
        Put(carried);
        Assert.Equal((run.RowAt(15, 45)!.Value.Row, 19), (carried!.Value.Row, InSight(run)[^1]));
        // At the end there's nowhere for it to go.
        Assert.False(run.Turn(15, 45, 1, out carried));
        Assert.Null(carried);

        // One that takes a while says where it'll be.
        run = world.Run(model.Put(0), Listed(44, new MenuScroll(20)));
        Assert.True(run.Turn(15, 45, 3, out carried));
        Put(carried, ticks: 5);
        Assert.NotEqual(carried!.Value.Row, run.RowAt(15, 45)!.Value.Row);
        Tick(run, model, 20);
        Assert.Equal(carried.Value.Row, run.RowAt(15, 45)!.Value.Row);

        void Put(MenuCarried? to, int ticks = 1)
        {
            model.Put(to!.Value.Row);
            run.Hold(to.Value.List, to.Value.Row);
            Tick(run, model, ticks);
        }
    }

    /// <summary>Of a long list's pictures that are files of the player's, those in sight are read, one at a time, and those long out of it are let go of.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyThePicturesInSightAreRead(bool isScrolled)
    {
        var model = new ListModel().With(Enumerable.Range(0, 300).Select(i => $"{i}"));
        // One that doesn't scroll has every row there, and most of them off the screen.
        var run = world.Run(model, Listed(isScrolled ? 44 : null, isScrolled ? new MenuScroll() : null, new MenuElement(Width: Px(10), Height: Px(11), Image: new MenuValue<RecordId>("entry." + ListModel.Face, null))));
        var pictures = new MenuPictures();
        List<int> left = [];
        var had = Read();
        Assert.Equal(Enumerable.Range(0, isScrolled ? 4 : 20), had);
        if (!isScrolled)
            return;
        for (var i = 0; i < 100; i++)
        {
            run.Turn(ListModel.List, 1, out _);
            run.Update();
            Read();
        }
        Assert.Equal(Enumerable.Range(0, 100 - MenuPictures.Kept), left);
        Assert.Equal([.. Enumerable.Range(100 - MenuPictures.Kept, 4 + MenuPictures.Kept)], Enumerable.Range(0, 300).Where(i => pictures.Has(ListModel.FaceOf($"{i}"))));

        // What's read before there's no more to wait for, a picture at a time.
        List<int> Read()
        {
            List<int> read = [];
            do
            {
                var before = Has();
                pictures.Look(run);
                left.AddRange(pictures.Left.Select(p => int.Parse(p.Key)));
                var now = Has().Except(before).ToList();
                Assert.True(now.Count <= 1);
                read.AddRange(now);
            }
            while (pictures.IsWaiting);
            return read;
        }
        List<int> Has() => [.. Enumerable.Range(0, 300).Where(i => pictures.Has(ListModel.FaceOf($"{i}")))];
    }

    /// <summary>Where the rows are otherwise once the first is out of sight, as the game's Enhancements page has a gap under it only while it's there, it's the row that's there then.</summary>
    [Fact]
    public void TheWheelSaysWhichRowItIsWhereTheRowsChangeAsItTurns()
    {
        var model = new ListModel().With(Many(20));
        var run = world.Run(model, Listed(66, new MenuScroll(), new MenuElement(Width: MenuSize.Fill, Height: Px(11)), more: ("gap", new MenuElement("list", 1, Height: Px(10), Margin: new MenuSides(Top: 11), Visible: new MenuGate(ListModel.List + ".above", Inverted: true)))));
        for (var y = 25; y < 80; y += 5)
        {
            run = world.Run(model, run.Menu!);
            Assert.True(run.Turn(15, y, 1, out var carried));
            Tick(run, model);
            Assert.Equal(run.RowAt(15, y)?.Row, carried?.Row);
        }
    }

    /// <summary>As the game's Controls page has the device it's of above the list of the rest, a row that's pointed at where another element shows it leaves the list that has it out where it is.</summary>
    [Fact]
    public void ARowThatsLeftOutIsntGoneToAsItsPointedAt()
    {
        var model = new ListModel().With([.. Many(20)]).Put(5);
        model.Entries[0] = "";
        var run = world.Run(model, Listed(44, new MenuScroll(), new MenuElement(Visible: new MenuGate("entry.text"))));
        Assert.True(run.Turn(15, 25, 6, out _));
        Tick(run, model);
        var first = run.RowAt(15, 25)?.Row;
        Assert.True(first > 1);
        run.Hold(ListModel.List, 0);
        model.Put(0);
        Tick(run, model);
        Assert.Equal(first, run.RowAt(15, 25)?.Row);
    }

    /// <summary>With the pointer on no list, the wheel turns the one that the cursor is in and leaves the cursor alone.</summary>
    [Fact]
    public void TheWheelBesideAListTurnsTheOneThatsUsedAndLeavesTheCursor()
    {
        var model = new ListModel().With(Many(20)).Put(2);
        var run = world.Run(model, Listed(44, new MenuScroll()));
        Assert.True(run.TurnUsed(3, out var carried));
        Assert.Null(carried);
        Tick(run, model);
        Assert.Equal((3, 2), (InSight(run)[0], model.On));
        model.Use(false);
        Tick(run, model);
        Assert.False(run.TurnUsed(3, out _));
        Assert.False(world.Run(new ListModel().With(Many(3)), Listed(44, new MenuScroll())).TurnUsed(1, out _));
    }

    /// <summary>A row that has nothing in it that's visible has no gap either, whether the list scrolls or not.</summary>
    [Fact]
    public void ARowThatIsntThereHasNoGap()
    {
        var model = new ListModel().With("a", "", "b", "", "", "c", "");
        var row = new MenuElement(Visible: new MenuGate("entry.text"));
        foreach (var scroll in new[] { null, new MenuScroll() })
        {
            var run = world.Run(model, Listed(scroll is null ? null : 100, scroll, row, gap: 4));
            var tops = run.Pieces.Select(p => (p.Row, p.Box.Top - run.Pieces[0].Box.Top)).ToList();
            var tall = run.Pieces[0].Box.Bottom - run.Pieces[0].Box.Top;
            Assert.Equal([(0, 0), (2, tall + 4), (5, 2 * (tall + 4))], tops);
            // What's between two rows is the one's above it, and past the last there's none.
            var left = run.Pieces[0].Box.Left + 1;
            Assert.Equal((0, 2, null), (run.RowAt(left, run.Pieces[1].Box.Top - 1)?.Row, run.RowAt(left, run.Pieces[1].Box.Top)?.Row, run.RowAt(left, run.Pieces[2].Box.Bottom)?.Row));
        }
        // A list as tall as its rows is as tall as those that are there.
        var all = new MenuRun(world.Set, model, Listed(null, null, row, gap: 4), keepsPlaces: true);
        all.Update();
        Assert.Equal(all.Pieces[^1].Box.Bottom, all.Places.First(p => p.Element == "list").Box.Bottom);
    }

    /// <summary>The wheel brings the cursor along to the nearest row still in sight, where the list says so and no pointer is on it, and says which for the core to put it there.</summary>
    [Fact]
    public void AListThatCarriesItsCursorKeepsItInSightAsTheWheelTurns()
    {
        var model = new ListModel().With(Many(20)).Put(1);
        var run = world.Run(model, Listed(44, new MenuScroll(8, CarriesCursor: true)));
        // Still in sight, so it stays.
        Assert.True(run.Turn(ListModel.List, 1, out var carried));
        Assert.Null(carried);
        // Two notches before the core has heard of the first.
        Assert.True(run.Turn(ListModel.List, 1, out carried));
        Assert.Equal(new MenuCarried(ListModel.List, 2), carried);
        Assert.True(run.Turn(ListModel.List, 3, out carried));
        Assert.Equal(new MenuCarried(ListModel.List, 5), carried);
        Put(carried);
        Tick(run, model, 20);
        Assert.Equal([5, 6, 7, 8], InSight(run));
        Assert.True(run.Turn(ListModel.List, 100, out carried));
        Put(carried);
        Tick(run, model, 20);
        Assert.Equal((16, 16), (carried!.Value.Row, InSight(run)[0]));
        Assert.False(run.Turn(ListModel.List, 1, out carried));
        Assert.Null(carried);
        Assert.True(run.Turn(ListModel.List, -5, out carried));
        Put(carried);
        Tick(run, model, 20);
        Assert.Equal((14, 14), (carried!.Value.Row, InSight(run)[^1]));
        Assert.False(run.Turn("others", 1, out _));
        // One the core doesn't put there is seen where it is.
        Assert.True(run.Turn(ListModel.List, -5, out carried));
        Tick(run, model, 20);
        model.Put(14);
        Tick(run, model, 20);
        Assert.Contains(14, InSight(run));

        void Put(MenuCarried? to)
        {
            run.Hold(to!.Value.List, to.Value.Row);
            model.Put(to.Value.Row);
        }
    }

    /// <summary>With a row taller than the window, the cursor goes to the one that's there.</summary>
    [Fact]
    public void AListThatCarriesItsCursorPutsItOnARowTallerThanItsWindow()
    {
        var model = new ListModel().With("a", string.Join(' ', Enumerable.Repeat("aaa", 60)), "b", "c");
        var run = world.Run(model, Listed(30, new MenuScroll(CarriesCursor: true), new MenuElement(Width: MenuSize.Fill, Wrap: true)));
        Assert.True(run.Turn(ListModel.List, 1, out var carried));
        Assert.Equal(1, carried!.Value.Row);
        for (var i = 0; i < 100 && run.Turn(ListModel.List, 1, out carried); i++)
            if (carried is { } to)
                model.Put(to.Row);
        Assert.InRange(model.On, 2, 3);
    }

    [Fact]
    public void ARowThatHasScrolledOutOfSightIsntUnderThePointer()
    {
        var model = new ListModel().With(Many(20)).Put(10);
        var run = world.Run(model, Listed(40, new MenuScroll(Ticks: 20)));
        Assert.Equal(10, run.RowAt(15, 59)!.Value.Row);
        Assert.Equal(7, run.RowAt(15, 20)!.Value.Row);
        Assert.Null(run.RowAt(15, 19));
        Assert.Null(run.RowAt(15, 60));
        // On the way, it's what's drawn there now.
        model.Put(14);
        Tick(run, model, 10);
        var at = run.RowAt(15, 40)!.Value.Row;
        Assert.InRange(40 - TopOf(run, at)!.Value, 0, 11);
    }

    [Fact]
    public void ARowGlidesFromWhereItWasInTheListWhereverThatHasScrolled()
    {
        var model = new ListModel().With("a", "b", "c", "d", "aa", "bb");
        var run = world.Run(model, Listed(44, new MenuScroll(), new MenuElement(Glide: 10)));
        model.With("b", "c", "a", "d", "aa", "bb");
        Tick(run, model, 5);
        Assert.Equal([20f + 5.5f, 20 + 16.5f, 20 + 11f, 20 + 33f], Enumerable.Range(0, 4).Select(i => TopOf(run, i)!.Value));
        // Turned back, it takes as long as it had been going.
        model.With("a", "b", "c", "d", "aa", "bb");
        Tick(run, model, 5);
        Assert.Equal([20f, 31, 42, 53], Enumerable.Range(0, 4).Select(i => TopOf(run, i)!.Value));
        // One that's new is there at once.
        model.With("dd", "a", "b", "c");
        Tick(run, model);
        Assert.Equal(20f, TopOf(run, 0));
        Assert.Equal(21.1f, TopOf(run, 1)!.Value, 0.3f);
        Tick(run, model, 10);
        // And the list scrolls under them all.
        model.With("a", "b", "c", "d", "aa", "bb").Put(5);
        Tick(run, model, 11);
        Assert.Equal([20f, 31, 42, 53], Enumerable.Range(2, 4).Select(i => TopOf(run, i)!.Value));
    }

    [Fact]
    public void APressAsksForWhatTheElementSaysAndABarForAShare()
    {
        var run = world.Run(new ListModel().With(Many(20)).Put(10), Listed(44, new MenuScroll(), new MenuElement(Press: "take"), more:
        [
            ("bar", new MenuElement(X: 200, Y: 100, Width: Px(60), Height: Px(8), Padding: new MenuSides(5, 0, 5), Press: "volume")),
            ("ok", new MenuElement(X: 200, Y: 50, Width: Px(20), Height: Px(8), Press: "accept")),
            ("no", new MenuElement(X: 200, Y: 150, Width: Px(20), Height: Px(8), Press: "gone")),
            ("lost", new MenuElement(X: 200, Y: 170, Width: Px(20), Height: Px(8), Press: "take")),
        ]));
        Assert.Equal(new MenuPress("ok", "accept", 0, null, -1), run.PressAt(210, 55));
        Assert.Equal(new MenuPress("row", "take", 10, ListModel.List, 10), run.PressAt(11, 60));
        Assert.Null(run.PressAt(11, 65));
        Assert.Null(run.PressAt(210, 155));
        Assert.Null(run.PressAt(210, 175));
        Assert.Equal([0, 0, 500, 1000, 1000], new[] { 200, 205, 230, 255, 259 }.Select(x => run.PressAt(x, 104)!.Value.Number));
    }

    [Fact]
    public void AStillListAllocatesNothingAndOneThatsMovingNothingEither()
    {
        var model = new ListModel().With(Many(3000));
        var run = world.Run(model, Listed(44, new MenuScroll(Ticks: 100), new MenuElement(Glide: 100)));
        Tick(run, model, 300);
        Assert.Equal(0, Allocations.Of(() => Tick(run, model, 200)));
        model.Put(50);
        Tick(run, model);
        Assert.Equal(0, Allocations.Of(() => Tick(run, model, 9)));
    }
}
