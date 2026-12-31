using HBHT.Core;
using HBHT.Core.Calendar;
using HBHT.Core.Controls;
using HBHT.Core.Menus;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using HBHT.Rom.Engine;

namespace HBHT.Rom.Tests;

/// <summary>The World tab, the journal, and the page of books and help, menus of the base game's (<see cref="WorldMenus"/>), against 1.0's own arithmetic, in each style and at both shapes.</summary>
public sealed class WorldMenusTests(Na10Import fixture)
{
    private static readonly (int Width, int Height)[] Shapes = [(320, 240), (427, 240), (480, 360), (640, 360), (640, 480), (853, 480)];

    private PluginSet Set => fixture.Data.Set;

    private MenuRun Show(IMenuModel model, int width = 320, int height = 240)
    {
        var run = new MenuRun(Set, model, style: MenuStyles.For(Set).Offered.First(s => s.Lines == height));
        run.Resize(width, height);
        run.Update();
        return run;
    }

    /// <summary>Where an element's picture is drawn, in the original's frame.</summary>
    private static (int X, int Y)? At(MenuRun run, string element, int row = -1)
    {
        foreach (var (i, piece) in run.Pieces.Index())
        {
            if (piece.Element == element && (row < 0 || piece.Row == row))
                return ((int)run.DrawnOf(i).Image.Left - Corner(run).X, (int)run.DrawnOf(i).Image.Top - Corner(run).Y);
        }
        return null;
    }

    /// <summary>Where the original's frame is.</summary>
    private static (int X, int Y) Corner(MenuRun run) => run.Pieces.First(p => p.Element is "page" or "book").Box is var box ? (box.Left, box.Top) : default;

    private sealed class NoHost : IPauseMenuHost
    {
        void IPauseMenuHost.Cue(PauseMenuCue cue) { }
        string? IPauseMenuHost.Save(string path) => null;
    }

    private PauseMenu Open(GameState game, string? place = null)
    {
        var menu = new PauseMenu(game, new Settings(), "", () => (place is null ? null : Ids.Chunk(0, place), true), new NoHost(), new StickRepeat());
        menu.Open(PauseTab.World);
        return menu;
    }

    private static readonly HashSet<int> OneLeft = [4, 8, 9, 11, 12, 13, 14, 15, 16, 17, 18, 21, 23, 26, 28, 29];

    /// <summary>Today is on its square of the calendar's (<c>calendar_func</c>, <c>0x8004069c</c>, with the table at <c>0x800d0b50</c>), all year.</summary>
    [Fact]
    public void TodayIsOnItsSquareEveryDayOfTheYear()
    {
        var game = GameState.NewGame(Set);
        for (var day = 0; day < 4 * 56; day++)
        {
            game.Clock.Time = (uint)day * GameClock.Day;
            var cell = day % 28 + 3;
            Assert.Equal((160 + 14 * (cell % 7) - (OneLeft.Contains(cell) ? 1 : 2), 65 + 14 * (cell / 7)), At(Show(new WorldModel(Open(game))), "today"));
        }
    }

    /// <summary>The map's pieces, the towns and the ring are where the map's record has them, each alone and all at once.</summary>
    [Fact]
    public void TheMapIsAsItsRecordHasIt()
    {
        var map = Set.Singleton<WorldMapRecord>();
        foreach (var found in Enumerable.Range(0, map.Pieces.Count).Select(i => new[] { i }).Append([.. Enumerable.Range(0, map.Pieces.Count)]).Append([]))
        {
            var game = GameState.NewGame(Set);
            foreach (var piece in map.Pieces)
                game.Flags.Set(piece.Flag, false);
            foreach (var i in found)
                game.Flags.Set(map.Pieces[i].Flag, true);
            var shown = map.Pieces.Where(p => game.Flags.IsSet(p.Flag)).ToList();
            foreach (var (width, height) in Shapes)
            {
                var run = Show(new WorldModel(Open(game, "M06")), width, height);
                Assert.Equal(((width - 320) / 2, (height - 240) / 2), Corner(run));
                Assert.Equal(shown.Count, run.Pieces.Count(p => p.Element == "piece"));
                Assert.All(shown.Index(), p => Assert.Equal((p.Item.X, p.Item.Y), At(run, "piece", p.Index)));
                Assert.All(map.Towns.Index(), t => Assert.Equal((t.Item.X, t.Item.Y), At(run, "town", t.Index)));
                Assert.Equal((108, 42), At(run, "ring"));
                Assert.Equal((215, 155), At(run, "camp_chosen"));
                Assert.Equal((192, 174), At(run, "journal_title"));
            }
        }
    }

    /// <summary>The pointer has Camp and Journal by their rows, the arrow, and the tabs at either side of the page.</summary>
    [Fact]
    public void WhatsUnderThePointer()
    {
        var run = Show(new WorldModel(Open(GameState.NewGame(Set))), 427, 240);
        const int x = 53;
        Assert.Equal((0, 0, 1, 1), (run.RowAt(x + 215, 155)?.Row, run.RowAt(x + 256, 171)?.Row, run.RowAt(x + 192, 174)?.Row, run.RowAt(x + 257, 194)?.Row));
        Assert.Null(run.RowAt(x + 191, 160));
        Assert.Null(run.RowAt(x + 230, 154));
        Assert.Equal((MenuModels.TabPrevious, MenuModels.TabPrevious, MenuModels.TabNext), (run.PressAt(x + 150, 200)?.Command, run.PressAt(20, 100)?.Command, run.PressAt(x + 330, 100)?.Command));
        Assert.Null(run.PressAt(20, 20));
        Assert.Null(run.PressAt(x + 100, 100));
    }

    /// <summary>Every entry there is, and few, in the journal's book: it opens at its end, where 1.0's does, and each entry is where it was in 1.0's from there, at every tick as it's scrolled up and down.</summary>
    [Theory]
    [InlineData(1, 240)]
    [InlineData(5, 240)]
    [InlineData(12, 360)]
    [InlineData(71, 240)]
    [InlineData(71, 480)]
    public void TheJournalIsAPageThatsScrolled(int count, int lines)
    {
        var font = TextLayout.Main(Set);
        var entries = Set.All<JournalRecord>(RecordTypes.Journal).Take(count).Select(j => j.Text).ToList();
        // A blank line and the gap before the first and after the last.
        var tops = new List<int>();
        var total = 15;
        foreach (var entry in entries)
        {
            tops.Add(total);
            total += font.Height(entry, 64, 245) + 4;
        }
        total += 11;
        foreach (var hasNew in new[] { true, false })
        {
            var journal = new JournalMenu([.. entries.Select((t, i) => new JournalEntry(t, hasNew && i == count - 1))], "none");
            var run = Show(new JournalModel(journal), lines * 4 / 3, lines);
            var furthest = Math.Max(0, total - 190);
            Assert.Equal(furthest, Down());
            // As it opens, before the arrows have come in.
            for (var i = 0; i < 20; i++)
                Step(0);
            Assert.Equal((furthest > 0 ? 1 : 0, 0f), (Arrow("above"), Arrow("below")));
            var ticks = 0;
            for (; Down() > 0; ticks++)
                Step(-1);
            // All of it goes by in 10 seconds, held.
            Assert.InRange(ticks, furthest / 6, Math.Min(furthest / 6 + 15, 620));
            for (var i = 0; i < 20; i++)
                Step(-1);
            Assert.Equal((0f, furthest > 0 ? 1 : 0), (Arrow("above"), Arrow("below")));
            var random = new Random(count);
            for (var tick = 0; tick < 2000; tick++)
            {
                if (random.Next(8) == 0)
                    journal.Move(random.Next(2) * 2 - 1);
                Step(tick / 97 % 3 - 1);
            }
            Assert.InRange(Down(), 0, furthest);

            void Step(int held)
            {
                journal.Step(held);
                run.Update();
                Down();
            }

            // All of them are as far down as each other.
            float Down() => run.Pieces.Index().Where(p => p.Item.Element is "entry" or "entry_new").Select(p => 30 + tops[p.Item.Row] + (lines - 240) / 2 - run.DrawnOf(p.Index).Box.Top).Distinct().Single();

            float Arrow(string name) => run.DrawnOf(run.Pieces.Index().First(p => p.Item.Element == name).Index).Opacity;
        }
    }

    /// <summary>A click anywhere on the journal closes it, on an entry too.</summary>
    [Fact]
    public void AClickAnywhereClosesTheJournal()
    {
        var journal = new JournalMenu([new JournalEntry("One.", false), new JournalEntry("Two.", true)], "none");
        var run = Show(new JournalModel(journal), 427, 240);
        journal.Step();
        run.Update();
        foreach (var (x, y) in new[] { (5, 5), (150, 50), (150, 65), (420, 235) })
            Assert.Equal((MenuModels.Accept, null), (run.PressAt(x, y)?.Command, run.RowAt(x, y)?.Row));
    }

    /// <summary>
    /// Every page of every book, sign and help there is, with each of its choices chosen, has its words where 1.0 does (<c>Backdrop.Node</c>, <c>0x80047e14</c>), but that 1.0 keeps how far a list was moved for the pages after it.
    /// </summary>
    [Fact]
    public void EveryPageIsWhere10HasIt()
    {
        var font = TextLayout.Main(Set);
        var count = 0;
        foreach (var script in Set.All<ScriptRecord>(RecordTypes.Script).Where(s => s.Mode is ScriptMode.Backdrop or ScriptMode.Help))
        {
            var look = Set.Get<BackdropRecord>(script.Backdrop!.Value);
            var page = new BackdropPage(look, script.Mode == ScriptMode.Help);
            var shape = Shapes[count % Shapes.Length];
            var run = Show(new BackdropModel(page), shape.Width, shape.Height);
            foreach (var node in script.Nodes)
            {
                var choices = node.Kind is ScriptNodeKind.Menu or ScriptNodeKind.Case ? (node.Links ?? []).Select(l => new ScriptLine(l, null, script.Nodes[l].Text)).ToList() : [];
                page.Show(new ScriptPage(new ScriptLine(node.Index, null, node.Text), choices));
                for (var on = 0; on < Math.Max(choices.Count, 1); on++)
                {
                    for (var i = 0; i < 20; i++)
                        page.Step();
                    run.Update();
                    count++;
                    var bottom = new ScreenRect(0, 0, 999, 999);
                    if (node.Text != "")
                        Same(font.Print(node.Text, 64, 30, bottom with { Right = look.Narrow ? 240 : 256, Left = 64 }, default), "text", -1);
                    var top = Math.Max(55, 34 + font.Height(node.Text, 64, look.Narrow ? 240 : 256));
                    var tops = choices.Select((c, i) => top + choices.Take(i).Sum(b => font.Height(b.Text, 75, 256) + 4)).ToList();
                    if (tops.Count > 0 && tops[on] + font.Height(choices[on].Text, 75, 256) is > 205 and var foot)
                        tops = [.. tops.Select(t => t - (foot - 205))];
                    for (var i = 0; i < choices.Count; i++)
                    {
                        if (tops[i] >= top && tops[i] + font.Height(choices[i].Text, 75, 256) <= 205)
                            Same(font.Print(choices[i].Text, 75, tops[i], bottom with { Left = 75, Right = 256 }, default), i == on ? "choice_chosen" : "choice", i);
                    }
                    page.MoveCursor(1);
                }

                void Same(TextRun print, string element, int row)
                {
                    var (index, piece) = run.Pieces.Index().Single(p => p.Item.Element == element && p.Item.Row == row);
                    var drawn = run.DrawnOf(index).Inside;
                    var (x, y) = ((int)drawn.Left - Corner(run).X, (int)drawn.Top - Corner(run).Y);
                    Assert.Equal(print.Glyphs.Select(g => (g.X, g.Y, g.SourceX, g.SourceY)), piece.Text!.Glyphs.Select(g => (g.X + x, g.Y + y, g.SourceX, g.SourceY)));
                }
            }
        }
        Assert.True(count > 300, $"{count}");
    }

    /// <summary>The importer writes the page that the tab fades into.</summary>
    [Fact]
    public void ThePlainPageIsAnAsset() => Assert.NotNull(Set.FindAsset(MenuImages.WorldTabPlain, "png"));
}
