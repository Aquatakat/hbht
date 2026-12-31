using HBHT.Core.Menus;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.Menus.MenuWorld;

namespace HBHT.Core.Tests.Menus;

/// <summary>A page that's scrolled freely (docs/systems/menus.md#a-list-thats-scrolled-freely), and the colours that a model says (docs/systems/menus.md#ink).</summary>
public sealed class MenuPageTests(MenuWorld world) : IClassFixture<MenuWorld>
{
    private const int Pace = 6, Room = 190;

    private static MenuValue<MenuSize> Px(int pixels) => MenuSize.Pixels(pixels);

    private static MenuRecord Journal => Menu(
        ("list", new MenuElement(Width: Px(100), Height: Px(Room), Stack: MenuStack.Column, Gap: 4, Rows: new MenuRows(MenuModels.Entries, "entry"), Scroll: new MenuScroll(Pace: Pace, Ends: 15))),
        ("row", new MenuElement("list", Text: "{entry.text}", Look: Look, Wrap: true)),
        ("up", new MenuElement(X: 200, Look: Look, Text: "u", Visible: new MenuGate("entries.above"))),
        ("down", new MenuElement(X: 200, Y: 100, Look: Look, Text: "d", Visible: new MenuGate("entries.below")))) with { Kind = MenuKind.Journal };

    /// <summary>The journal with entries of so many lines each, 11 a line and 4 apart.</summary>
    private sealed class Reading
    {
        public readonly JournalMenu Journal;
        public readonly MenuRun Run;
        private readonly int[] _lines;

        public Reading(MenuWorld world, params int[] lines) : this(world, lines.Length - 1, lines)
        {
        }

        public Reading(MenuWorld world, int newest, int[] lines)
        {
            _lines = lines;
            Journal = new JournalMenu([.. lines.Select((l, i) => new JournalEntry(string.Join('\n', Enumerable.Repeat("a", l)), i == newest))], "none");
            Run = world.Run(new JournalModel(Journal), MenuPageTests.Journal);
        }

        public int Furthest => Math.Max(0, 30 + _lines.Sum(l => 11 * l + 4) - 4 - Room);

        /// <summary>How far down the page the view is.</summary>
        public float At
        {
            get
            {
                Run.Update();
                var piece = Run.Pieces.Index().First(p => p.Item.Row >= 0);
                return 15 + _lines.Take(piece.Item.Row).Sum(l => 11 * l + 4) - Run.DrawnOf(piece.Index).Box.Top;
            }
        }

        /// <summary>Where it is after each of so many ticks, from where it is now.</summary>
        public List<float> Go(int ticks, int held = 0)
        {
            List<float> at = [At];
            for (var i = 0; i < ticks; i++)
            {
                Journal.Step(held);
                at.Add(At);
            }
            return at;
        }

        /// <summary>Presses a way and lets it go after so many ticks.</summary>
        public List<float> Tap(int way, int ticks)
        {
            Journal.Move(way);
            var at = Go(ticks, way);
            return [.. at, .. Go(30)[1..]];
        }

        public bool Shows(string element) => Run.Pieces.Any(p => p.Element == element);
    }

    private static int[] Lines(int count, int lines = 1) => [.. Enumerable.Repeat(lines, count)];

    /// <summary>It never goes faster than its pace, nor any faster or slower than it did by more than a whole unit, however it's cut to whole ones.</summary>
    private static void IsSmooth(List<float> at)
    {
        var steps = at.Zip(at.Skip(1), (a, b) => b - a).ToList();
        Assert.All(steps, s => Assert.InRange(s, -Pace, Pace));
        Assert.All(steps.Zip(steps.Skip(1), (a, b) => b - a), change => Assert.InRange(change, -2, 2));
    }

    [Fact]
    public void ItOpensWithTheNewestInSightOrAtItsEnd()
    {
        Assert.Equal(0, new Reading(world, Lines(3)).At);
        // 20 entries and the room at either end are 326 tall.
        Assert.Equal(136, new Reading(world, Lines(20)).At);
        Assert.Equal(136, new Reading(world, -1, Lines(20)).At);
        // The fourth, as far down as the room before the first.
        Assert.Equal(45, new Reading(world, 3, Lines(20)).At);
        // The beginning of one that there's no room for all of.
        Assert.Equal(15, new Reading(world, 1, 40).At);
    }

    [Fact]
    public void HeldItGoesAtItsPaceAndMeetsEitherEndWithNoJolt()
    {
        var read = new Reading(world, Lines(100));
        var up = read.Go(300, held: -1);
        IsSmooth(up);
        Assert.Equal(0, up[^1]);
        Assert.Equal(-Pace, up[100] - up[99]);
        // As long as the way is at its pace, and a moment to start and stop.
        Assert.InRange(up.IndexOf(0), read.Furthest / Pace, read.Furthest / Pace + 12);
        Assert.Equal((false, true), (read.Shows("up"), read.Shows("down")));

        var down = read.Go(300, held: 1);
        IsSmooth(down);
        Assert.Equal(read.Furthest, down[^1]);
        Assert.Equal((true, false), (read.Shows("up"), read.Shows("down")));
        // Held on at the end, it stays there.
        Assert.All(read.Go(20, held: 1), at => Assert.Equal(read.Furthest, at));
    }

    [Fact]
    public void LetGoItStopsWhereItIs()
    {
        var read = new Reading(world, Lines(100));
        read.Go(60, held: -1);
        var after = read.Go(40);
        IsSmooth(after);
        Assert.InRange(after[0] - after[^1], 1, 3 * Pace);
        Assert.Equal(after[6], after[^1]);
        Assert.Equal((true, true), (read.Shows("up"), read.Shows("down")));
    }

    /// <summary>However short a tap is, down to one that's over within a tick, it's a few lines.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(6)]
    public void ATapGoesAFewLines(int ticks)
    {
        var read = new Reading(world, Lines(100));
        var at = read.Tap(-1, ticks);
        IsSmooth(at);
        Assert.Equal(36, at[0] - at[^1]);
        read.Tap(1, ticks);
        Assert.Equal(at[0], read.At);
    }

    [Fact]
    public void TapsOnTheWayGoOnFromThere()
    {
        var read = new Reading(world, Lines(100));
        var start = read.At;
        for (var i = 0; i < 5; i++)
        {
            read.Journal.Move(-1);
            IsSmooth(read.Go(4, held: -1));
            read.Go(3);
        }
        read.Go(30);
        Assert.InRange(start - read.At, 5 * 36, 7 * 36);
    }

    [Fact]
    public void TheWheelMovesItByAQuarterOfWhatsInSight()
    {
        var read = new Reading(world, Lines(100));
        read.Go(1);
        var start = read.At;
        Assert.True(read.Run.TurnUsed(-1, out var carried));
        Assert.Null(carried);
        var at = read.Go(40);
        Assert.Equal(start - Room / 4f, at[^1], 1f);
        Assert.All(at.Zip(at.Skip(1), (a, b) => a - b), step => Assert.InRange(step, 0, 13));
        // Over the page itself, and further than there is.
        Assert.True(read.Run.Turn(50, 50, 100, out carried));
        Assert.Null(carried);
        Assert.Equal(read.Furthest, read.Go(60)[^1]);
        Assert.False(read.Run.Turn(50, 50, 1, out _));
        Assert.True(read.Run.Turn(50, 50, -100, out _));
        Assert.Equal(0, read.Go(60)[^1]);
    }

    /// <summary>There's no row to be on, so a click anywhere is A's.</summary>
    [Fact]
    public void NoneOfItIsPointedAt()
    {
        var read = new Reading(world, Lines(20));
        read.Go(10);
        Assert.Empty(read.Run.Rows);
        Assert.True(read.Run.ScrollsAt(50, 50));
    }

    /// <summary>It's laid out again only as other rows are about to come in sight, and what's at rest costs nothing.</summary>
    [Fact]
    public void ItsLaidOutAgainOnlyForOtherRows()
    {
        var read = new Reading(world, Lines(100));
        read.Go(10);
        var layouts = read.Run.Layouts;
        read.Go(250, held: -1);
        Assert.InRange(read.Run.Layouts - layouts, 1, read.Furthest / Room + 3);
        Assert.Equal(0, Allocations.Of(() =>
        {
            for (var i = 0; i < 500; i++)
            {
                read.Journal.Step();
                read.Run.Update();
            }
        }));
    }

    private static BackdropModel Page(TextShadow? shadow = null)
    {
        var page = new BackdropPage(new BackdropRecord(RecordId.Decimal(RecordTypes.Backdrop, 1), Big, new Rgba(10, 20, 30, 255), new Rgba(0, 0, 0, 100), new Rgba(100, 100, 100, 200), shadow));
        page.Show(new ScriptPage(new ScriptLine(0, null, "a"), []));
        return new BackdropModel(page);
    }

    [Fact]
    public void ATextIsInTheColoursTheModelSaysAndHasNoShadowWhereThatSaysNone()
    {
        var menu = Menu(("a", new MenuElement(Look: Look, Text: "{text}", Ink: new MenuInk(new MenuValue<Rgba>(MenuModels.PageColor, null), Shadow: new MenuValue<Rgba>(MenuModels.PageShadow, null),
            ShadowX: new MenuValue<int>(MenuModels.PageShadowX, null), ShadowY: new MenuValue<int>(MenuModels.PageShadowY, null))))) with { Kind = MenuKind.Backdrop };
        var run = world.Run(Page(), menu);
        Assert.Equal(new Rgba(10, 20, 30, 255), run.ColorOf(run.Pieces[0]));
        Assert.Null(run.Pieces[0].Look?.Shadow);
        var shadowed = world.Run(Page(new TextShadow(new Rgba(1, 2, 3, 177), 1, -1)), menu);
        Assert.Equal(new MenuShadow(new Rgba(1, 2, 3, 177), 1, -1), shadowed.Pieces[0].Look?.Shadow);
    }

    [Fact]
    public void APictureMayPulseByItselfAsAChosenTextDoes()
    {
        var look = new MenuLookRecord(RecordId.Parse("mymod:menulook/ring"), Picture: new PictureStyle(Tint: new Rgba(0, 0, 0, 255), Pulse: new ColorPulse(new Rgba(100, 200, 50, 255), 20)));
        using var temp = new TempPlugins();
        var set = PluginSet.Load([world.Folder, temp.Mod("mymod", $"[{System.Text.Json.JsonSerializer.Serialize(look, PluginJson.Options)}]")]);
        var model = new TestModel();
        var run = new MenuRun(set, model, Menu(("a", new MenuElement(Image: new MenuValue<RecordId>(null, Small), Look: look.Id))));
        run.Resize(320, 240);
        List<int> greens = [];
        for (model.Ticks = 0; model.Ticks <= 20; model.Ticks += 5)
        {
            run.Update();
            greens.Add(run.DrawnOf(0).Tint.G);
        }
        Assert.Equal([0, 100, 200, 100, 0], greens);
    }
}
