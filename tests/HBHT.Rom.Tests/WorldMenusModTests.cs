using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>docs/modding.md's journal and map, as it has them.</summary>
public sealed class WorldMenusModTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private PluginSet With(int example)
    {
        var guide = File.ReadAllText(Path.Combine(TestRoms.RepoRoot(), "docs", "modding.md")).ReplaceLineEndings("\n");
        var section = guide.Split("\n### The map, the journal and books\n")[1].Split("\n### ")[0];
        var set = PluginSet.Load([fixture.Data.Dir, _temp.Mod("mymod", section.Split("```jsonc\n")[example].Split("\n```")[0])]);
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
    public void ItsJournalShowsTheEntryTheCursorIsOn()
    {
        var set = With(1);
        var journal = new JournalMenu([.. Enumerable.Range(1, 40).Select(i => new JournalEntry($"Entry {i} of many.", i == 40))], "none");
        var run = Show(set, new JournalModel(journal));
        Assert.Contains(run.Pieces, p => p.Element == "entry" && p.Row == 39);
        // Nothing is pointed at before it's seen.
        Go(10);
        var box = run.DrawnOf(run.Pieces.Index().Single(p => p.Item.Element == "entry" && p.Item.Row == 36).Index).Box;
        var press = run.PressAt(box.Left + 5, box.Top + 2)!.Value;
        Assert.Equal((MenuModels.ReadEntry, 36, 36), (press.Command, press.Number, press.Row));
        journal.Move(-1);
        journal.Move(-1);
        Go(20);
        Assert.Equal(38, new JournalModel(journal).Value(MenuModels.ReadNumber));
        // The row that the cursor is on is in sight.
        Assert.Contains(run.Rows, r => r.Row == 37);
        Assert.Single(run.Pieces.Index(), p => p.Item.Element == "text" && run.DrawnOf(p.Index).Opacity > 0);

        void Go(int ticks)
        {
            for (var i = 0; i < ticks; i++)
            {
                journal.Step();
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
