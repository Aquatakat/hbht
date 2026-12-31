using HBHT.Core;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Engine;

namespace HBHT.Rom.Tests;

/// <summary>docs/modding.md's save screen with every save on it, and its options in two columns, as it has them.</summary>
public sealed class SystemGuideTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>The import with the so-many-eth example of the section.</summary>
    private PluginSet With(int example)
    {
        var guide = File.ReadAllText(Path.Combine(TestRoms.RepoRoot(), "docs", "modding.md")).ReplaceLineEndings("\n");
        var section = guide.Split("\n### Saves, options and the title\n")[1].Split("\n### ")[0];
        var set = PluginSet.Load([fixture.Data.Dir, _temp.Mod("mymod", section.Split("```jsonc\n")[example].Split("\n```")[0])]);
        Assert.Empty(set.ValidateHeld().Problems);
        return set;
    }

    private static MenuRun Show(PluginSet set, IMenuModel model, int width, int height)
    {
        var run = new MenuRun(set, model);
        run.Resize(width, height);
        run.Update();
        return run;
    }

    /// <summary>Six saves are in sight, the one that's picked among them wherever it is, and pressing one asks for that.</summary>
    [Fact]
    public void EverySaveIsOnTheList()
    {
        var set = With(1);
        var sample = MenuSituations.Find(MenuKind.Saves, "many")!.Make(set);
        var run = Show(set, sample, 1920, 1080);
        foreach (var at in new[] { 0, 30, 59 })
        {
            sample.PointAt(MenuModels.Saves, at);
            for (var i = 0; i < 40; i++)
            {
                sample.Step(run.IsFading);
                run.Update();
            }
            var picked = Enumerable.Range(0, run.Pieces.Count).Where(i => run.Pieces[i].Element == "picked").Select(i => run.DrawnOf(i).Box).Single();
            Assert.InRange(picked.Top, 150, 150 + 660 - 102 + 1);
            Assert.Equal((MenuModels.ShowSave, at), run.PressAt(960, picked.Top + 50) is { } press ? (press.Command, press.Number) : default);
        }
        Assert.Equal(3, run.Pieces.Count(p => p.Element == "action"));
    }

    /// <summary>Every option is in one column or the other, across from its neighbour, and what it's set to can be pressed.</summary>
    [Fact]
    public void TheVideoPageIsInTwoColumns()
    {
        var set = With(2);
        var menu = SystemMenu.ForTrek(set, new Settings(), GameState.NewGame(set).Party, "", _ => []);
        menu.Point(menu.Items.Rows.ToList().IndexOf(SystemItem.Options));
        menu.Accept();
        var options = menu.Options!;
        options.Show(OptionsPage.Video, "");
        for (var i = 0; i < 20; i++)
            menu.Step();
        var run = Show(set, new OptionsModel(options), 320, 240);
        for (var row = 0; row < options.Rows.Rows.Count; row++)
        {
            Assert.True(run.Has(MenuModels.Options, row));
            var name = run.Pieces.Single(p => p.Element == (row % 2 == 0 ? "first_name" : "second_name") && p.Row == row);
            Assert.Equal(row % 2 == 0 ? 66 : 180, name.Box.Left);
            Assert.InRange(name.Box.Bottom, 0, 216);
            var value = run.Pieces.Single(p => p.Element == (row % 2 == 0 ? "first_value" : "second_value") && p.Row == row).Box;
            Assert.Equal((MenuModels.StepValue, row), run.PressAt(value.Left + 1, value.Top + 1) is { } press ? (press.Command, press.Row) : default);
        }
        // The game's own pages are as they were.
        Assert.False(set.Get<MenuRecord>(SystemMenus.Options).Elements.ContainsKey("paper_video_rows"));
        Assert.True(set.Get<MenuRecord>(SystemMenus.Options).Elements.ContainsKey("paper_main_rows"));
    }
}
