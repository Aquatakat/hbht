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

    /// <summary>1.0's list of the journal's (<c>WSL_UpFunc</c>, <c>WSL_DownFunc</c>), with a press while it moves sending it further in the time of the longer: where the list is from tick to tick.</summary>
    private sealed class ScrollList
    {
        private readonly List<(int Top, int Height)> _items = [];
        private readonly int _total;
        private int _on, _target, _speed = 5, _ticks;

        public int Scroll { get; private set; }

        public ScrollList(IEnumerable<int> heights, int on)
        {
            var y = 0;
            foreach (var height in heights.Prepend(11).Append(11))
            {
                _items.Add((y, height));
                y += height + 4;
            }
            (_total, _on) = (y - 4, on + 1);
            if (_items[_on].Top + _items[_on].Height > 190)
                Scroll = _target = 190 - _total;
        }

        public void Move(int way)
        {
            for (var i = _on + way; i >= 0 && i < _items.Count; i += way)
            {
                var top = _items[i].Top + _target;
                if (way > 0 ? top + _items[i].Height <= 190 : top >= 0)
                    continue;
                _on = i;
                var to = way > 0 ? Math.Max(_target - (top + _items[i].Height - 190), 190 - _total) : Math.Min(_target - top, 0);
                _ticks = Math.Max((Math.Abs(to - _target) + 4) / 5, _ticks);
                _target = to;
                if (_ticks > 0)
                    _speed = Math.Max(5, (Math.Abs(_target - Scroll) + _ticks - 1) / _ticks);
                return;
            }
        }

        public void Step(int held)
        {
            if (Scroll != _target)
            {
                Scroll = Scroll < _target ? Math.Min(Scroll + _speed, _target) : Math.Max(Scroll - _speed, _target);
                _ticks = Scroll != _target ? Math.Max(0, _ticks - 1) : 0;
            }
            else if (held != 0)
                Move(held);
        }

        public int TopOf(int entry) => _items[entry + 1].Top + Scroll;
    }

    /// <summary>Every entry there is, and few, in the journal's list as 1.0 has it, at every tick as it's held and pressed up and down.</summary>
    [Theory]
    [InlineData(1, 240)]
    [InlineData(5, 240)]
    [InlineData(12, 360)]
    [InlineData(71, 240)]
    [InlineData(71, 480)]
    public void TheJournalScrollsAs10sDoes(int count, int lines)
    {
        var font = TextLayout.Main(Set);
        var entries = Set.All<JournalRecord>(RecordTypes.Journal).Take(count).Select(j => j.Text).ToList();
        var random = new Random(count);
        foreach (var hasNew in new[] { true, false })
        {
            var journal = new JournalMenu([.. entries.Select((t, i) => new JournalEntry(t, hasNew && i == count - 1))], "none");
            var list = new ScrollList(entries.Select(t => font.Height(t, 64, 245)), count - 1);
            var run = Show(new JournalModel(journal), lines * 4 / 3, lines);
            // Until it's seen it's put where it's going.
            journal.Step();
            run.Update();
            // Up all the way held, down all the way held, and then whatever.
            for (var tick = 0; tick < 6000; tick++)
            {
                var held = tick < 2000 ? -1 : tick < 4000 ? 1 : tick / 97 % 3 - 1;
                if (tick > 4000 && random.Next(8) == 0)
                {
                    var way = random.Next(2) * 2 - 1;
                    journal.Move(way);
                    list.Move(way);
                }
                journal.Step(held);
                list.Step(held);
                run.Update();
                foreach (var (i, piece) in run.Pieces.Index())
                {
                    if (piece.Element is "entry" or "entry_new")
                        Assert.True(30 + list.TopOf(piece.Row) + (lines - 240) / 2 == run.DrawnOf(i).Box.Top, $"{hasNew}: at {tick}, {piece.Row} is at {run.DrawnOf(i).Box.Top}, not {30 + list.TopOf(piece.Row) + (lines - 240) / 2}");
                }
            }
        }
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
