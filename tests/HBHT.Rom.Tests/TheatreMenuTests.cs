using HBHT.Core;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Engine;

namespace HBHT.Rom.Tests;

/// <summary>The Theatre's page, a menu of the base game's (<see cref="Menus.TheatreMenu"/>), against 1.0's own arithmetic (<c>Theatre.Build</c>, <c>0x80044444</c>), and one with a mod's cinematics.</summary>
public sealed class TheatreMenuTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static MenuRun Show(PluginSet plugins, TheatreMenu theatre, int width = 320, int height = 240)
    {
        var run = new MenuRun(plugins, new TheatreModel(theatre), style: MenuStyles.For(plugins).Offered.First(s => s.Lines == height));
        run.Resize(width, height);
        run.Update();
        return run;
    }

    /// <summary>The rows are 16 apart from y 90, each centred on x 160 of the frame, by whole pixels, with the space its title ends with.</summary>
    [Fact]
    public void ItsRowsAreWhere10HasThem()
    {
        var (set, font) = (fixture.Data.Set, TextLayout.Main(fixture.Data.Set));
        foreach (var seen in Enumerable.Range(0, 16))
        {
            foreach (var (sx, sy) in new[] { (320, 240), (427, 240), (640, 360), (853, 480) })
            {
                var theatre = new TheatreMenu(set, f => set.All<CinematicRecord>(RecordTypes.Cinematic).Index().Any(c => c.Item.Done == f && (seen >> c.Index & 1) != 0), fades: false);
                var run = Show(set, theatre, sx, sy);
                var (x, y) = ((sx - 320) / 2, (sy - 240) / 2);
                var rows = run.Pieces.Where(p => p.Element == "film").ToList();
                Assert.Equal(4, rows.Count);
                Assert.Equal(["title", "film", "film", "film", "film"], run.Pieces.Select(p => p.Element));
                Assert.Equal(y + 50, run.Pieces[0].Box.Top);
                for (var i = 0; i < 4; i++)
                {
                    var label = theatre.Items.Rows[i] is { Seen: true } row ? row.Label + " " : TheatreRow.Dashes;
                    var left = x + 160 - font.Width(label) / 2;
                    Assert.Equal(font.Print(label, left, y + 90 + 16 * i, new ScreenRect(0, 0, 999, 999), default).Glyphs.Select(g => (g.X, g.Y, g.SourceX, g.SourceY, g.Width, g.Height)),
                        rows[i].Text!.Glyphs.Select(g => (g.X + rows[i].Inside.Left, g.Y + rows[i].Inside.Top, g.SourceX, g.SourceY, g.Width, g.Height)));
                    Assert.Equal(i == 0 ? new Rgba(103, 64, 64, 255) : new Rgba(103, 70, 60, 255), run.ColorOf(rows[i]));
                }
            }
        }
    }

    /// <summary>It fades in with the page, 60 of 255 a tick, and goes as that does once it's left, by the menu's clock; reopened on it after a cinematic, it's there at once.</summary>
    [Fact]
    public void ItComesAndGoesWithThePage()
    {
        var theatre = new TheatreMenu(fixture.Data.Set, _ => true, new MenuClock());
        var clock = (MenuClock)theatre.Clock;
        var run = Show(fixture.Data.Set, theatre);
        var alpha = 0;
        for (var i = 0; i < 8; i++)
        {
            Assert.Equal(alpha, (int)MathF.Round(run.Opacity * 255));
            clock.Step();
            run.Update();
            alpha = WidgetFade.In(alpha, 60);
        }
        Assert.Equal(1, Show(fixture.Data.Set, new TheatreMenu(fixture.Data.Set, _ => true, fades: false)).Opacity);
    }

    /// <summary>As many cinematics as mods add can be reached, seven at a time, with an arrow where there are more, and the pointer has only those in sight.</summary>
    [Fact]
    public void MoreThanFitScroll()
    {
        var plugin = _temp.Mod("mymod", "[" + string.Join(",", Enumerable.Range(1, 30).Select(i => $$"""{ "id": "mymod:cinematic/film_{{i}}", "name": "Film {{i}}", "done": "aidyn:flag/{{i}}", "shots": [] }""")) + "]");
        var set = PluginSet.Load([fixture.Data.Dir, plugin]);
        var theatre = new TheatreMenu(set, _ => true, fades: false);
        Assert.Equal(34, theatre.Items.Rows.Count);
        var clock = (MenuClock)theatre.Clock;
        var run = Show(set, theatre);
        Assert.Equal((false, true), Arrows());
        theatre.MoveCursor(-1);
        for (var i = 0; i < 20; i++)
        {
            clock.Step();
            run.Update();
        }
        Assert.Equal((true, false), Arrows());
        Assert.Equal(33, run.RowAt(160, 190)?.Row);
        Assert.Equal(27, run.RowAt(160, 94)?.Row);
        Assert.Null(run.RowAt(160, 86));

        (bool, bool) Arrows() => (run.Pieces.Any(p => p.Element == "above"), run.Pieces.Any(p => p.Element == "below"));
    }
}
