using HBHT.Core.Menus;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.Menus.MenuWorld;

namespace HBHT.Core.Tests.Menus;

/// <summary>A list that's read and goes at a pace (docs/systems/menus.md#a-list-thats-read), and the colours that a model says (docs/systems/menus.md#colours-the-game-says).</summary>
public sealed class MenuReadTests(MenuWorld world) : IClassFixture<MenuWorld>
{
    private static MenuValue<MenuSize> Px(int pixels) => MenuSize.Pixels(pixels);

    private static MenuRecord Journal => Menu(
        ("list", new MenuElement(Width: Px(100), Height: Px(190), Stack: MenuStack.Column, Gap: 4, Rows: new MenuRows(MenuModels.Entries, "entry"), Scroll: new MenuScroll(Keep: MenuKeep.Reading, Pace: 5, Ends: 15))),
        ("row", new MenuElement("list", Text: "{entry.text}", Look: Look, Wrap: true))) with { Kind = MenuKind.Journal };

    /// <summary>The journal with one-line entries, 15 apart with the gap, or so many lines each.</summary>
    private sealed class Reading
    {
        public readonly JournalMenu Journal;
        private readonly MenuRun _run;

        public Reading(MenuWorld world, params int[] lines)
        {
            Journal = new JournalMenu([.. lines.Select((l, i) => new JournalEntry(string.Join('\n', Enumerable.Repeat("a", l)), i == lines.Length - 1))], "none");
            _run = world.Run(new JournalModel(Journal), MenuReadTests.Journal);
        }

        /// <summary>How far down the list the view is, by the first of the rows that are laid out.</summary>
        public int At(int ticks = 0, int held = 0)
        {
            for (var i = 0; i < ticks; i++)
            {
                Journal.Step(held);
                _run.Update();
            }
            _run.Update();
            var piece = _run.Pieces.Index().First(p => p.Item.Row >= 0);
            var above = Journal.Entries.Take(piece.Item.Row).Sum(e => 11 * e.Text.Split('\n').Length + 4);
            return 15 + above - (int)MathF.Round(_run.DrawnOf(piece.Index).Box.Top);
        }

        public int After(int way, int ticks)
        {
            Journal.Move(way);
            return At(ticks);
        }
    }

    private static int[] Lines(int count, int lines = 1) => [.. Enumerable.Repeat(lines, count)];

    [Fact]
    public void ALongOneOpensAtTheFootAndAShortOneAtTheTop()
    {
        Assert.Equal(0, new Reading(world, Lines(3)).At());
        // 20 entries and the room at either end are 326 tall.
        Assert.Equal(136, new Reading(world, Lines(20)).At());
    }

    [Fact]
    public void UpBringsTheFirstEntryAboveDownToItsTopFivePixelsATick()
    {
        var read = new Reading(world, Lines(20));
        Assert.Equal(135, read.After(-1, 1));
        Assert.Equal(125, read.After(-1, 2));
        Assert.Equal(120, read.At(1));
        Assert.Equal(120, read.At(20));
    }

    [Fact]
    public void PressesWhileItMovesSendItFurtherInTheTimeOfOne()
    {
        var read = new Reading(world, Lines(20));
        read.After(-1, 1);
        for (var i = 0; i < 3; i++)
            read.Journal.Move(-1);
        Assert.Equal(90, read.At(3));
        // The next alone goes at its own pace again.
        Assert.Equal(85, read.After(-1, 1));
    }

    [Fact]
    public void DownBringsTheNextEntryBelowUpToItsFootAndTheEndsHaveRoom()
    {
        var read = new Reading(world, Lines(20));
        Assert.Equal(136, read.After(1, 5));
        for (var i = 0; i < 40; i++)
            read.After(-1, 10);
        Assert.Equal(0, read.At());
        Assert.Equal(1, read.After(1, 1));
    }

    [Fact]
    public void AHeldWayKeepsItMovingWithNoWait()
    {
        var read = new Reading(world, Lines(20));
        Assert.Equal(0, read.At(40, held: -1));
        Assert.Equal(136, read.At(45, held: 1));
    }

    /// <summary>One that's taller than there's room for is read from its top to its foot, with nothing of it passed over.</summary>
    [Fact]
    public void AnEntryTallerThanTheRoomIsReadAllTheWay()
    {
        var read = new Reading(world, 1, 40, 1);
        HashSet<int> seen = [];
        for (var i = 0; i < 10; i++)
        {
            read.After(-1, 200);
            seen.Add(read.At());
        }
        Assert.Contains(0, seen);
        var at = 0;
        for (var i = 0; i < 10; i++)
        {
            var next = read.After(1, 200);
            Assert.InRange(next - at, 0, 190);
            at = next;
        }
        Assert.Equal(15 + 11 + 4 + 440 + 4 + 11 + 15 - 190, at);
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
