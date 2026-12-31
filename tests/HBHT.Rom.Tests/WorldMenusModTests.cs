using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>docs/modding-menus.md's journal and map, as it has them.</summary>
public sealed class WorldMenusModTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private PluginSet With(int example)
    {
        var set = PluginSet.Load([fixture.Data.Dir, _temp.Mod("mymod", GuideText.Example("The map, the journal and books", example - 1))]);
        Assert.Empty(set.ValidateHeld().Problems);
        return set;
    }

    private static MenuRun Show(PluginSet set, IMenuModel model)
    {
        var run = new MenuRun(set, model);
        run.Resize(run.Height * 16 / 9, run.Height);
        run.Update();
        return run;
    }

    [Fact]
    public void ItsJournalIsAPageWithTheNewestInGold()
    {
        var set = With(1);
        var journal = new JournalMenu([.. Enumerable.Range(1, 40).Select(i => new JournalEntry($"Entry {i} of many.", i == 40))], "none");
        var run = Show(set, new JournalModel(journal));
        Go(10, 0);
        Assert.Equal((true, false, true), (InSight(39), InSight(0), run.PressAt(run.Pieces.First(p => p.Element == "close").Box is var close ? close.Left + 2 : 0, close.Top + 2)?.Command == MenuModels.Back));
        Assert.Equal((new Rgba(255, 210, 120, 255), new Rgba(235, 228, 210, 255)), (run.ColorOf(Row(39)), run.ColorOf(Row(38))));
        Assert.DoesNotContain(run.Pieces, p => p.Element == "more");
        Go(300, -1);
        Assert.Equal((false, true), (InSight(39), InSight(0)));
        Assert.Contains(run.Pieces, p => p.Element == "more");

        MenuPiece Row(int row) => run.Pieces.Single(p => p.Element == "entry" && p.Row == row);

        bool InSight(int row) => run.Pieces.Index().Any(p => p.Item.Element == "entry" && p.Item.Row == row && run.DrawnOf(p.Index) is { ClipInside: { } clip, Box: var box } && box.Top >= clip.Top && box.Bottom <= clip.Bottom);

        void Go(int ticks, int held)
        {
            for (var i = 0; i < ticks; i++)
            {
                journal.Step(held);
                run.Update();
            }
        }
    }

    [Fact]
    public void ItsMapIsAFifthLarger()
    {
        var set = With(2);
        var run = Show(set, MenuSituations.Find(MenuKind.World, "found")!.Make(set));
        var map = set.Singleton<WorldMapRecord>();
        var sheet = run.Pieces.Single(p => p.Element == "sheet").Box;
        foreach (var (i, piece) in run.Pieces.Index().Where(p => p.Item.Element is "piece" or "town"))
        {
            var (x, y) = piece.Element == "piece" ? (map.Pieces[piece.Row].X, map.Pieces[piece.Row].Y) : (map.Towns[piece.Row].X, map.Towns[piece.Row].Y);
            Assert.Equal(sheet.Left + 5.4f * x, run.DrawnOf(i).Image.Left, 1f);
            Assert.Equal(sheet.Top + 5.4f * y, run.DrawnOf(i).Image.Top, 1f);
        }
        Assert.Equal(map.Pieces.Count + map.Towns.Count, run.Pieces.Count(p => p.Element is "piece" or "town"));
        Assert.Equal(2, run.Rows.Count(r => r.List == MenuModels.WorldPlaces));
    }
}
