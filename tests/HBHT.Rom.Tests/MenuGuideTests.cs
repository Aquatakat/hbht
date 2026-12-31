using HBHT.Core;
using HBHT.Core.MapObjects;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>docs/modding.md's list that scrolls, line that fades and cross to click, as it has them.</summary>
public sealed class MenuGuideTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>The import with the so-many-eth example of the section.</summary>
    private PluginSet With(int example)
    {
        var guide = File.ReadAllText(Path.Combine(TestRoms.RepoRoot(), "docs", "modding.md")).ReplaceLineEndings("\n");
        var section = guide.Split("\n### Long lists, and things to click\n")[1].Split("\n### ")[0];
        var set = PluginSet.Load([fixture.Data.Dir, _temp.Mod("mymod", section.Split("```jsonc\n")[example].Split("\n```")[0])]);
        Assert.Empty(set.ValidateHeld().Problems);
        return set;
    }

    private static MenuRun Show(PluginSet set, IMenuModel model)
    {
        var run = new MenuRun(set, model);
        run.Resize(320, 240);
        run.Update();
        return run;
    }

    private static MenuSample Sample(PluginSet set, string situation) => MenuSituations.Find(MenuKind.Conversation, situation)!.Make(set);

    [Fact]
    public void ItsChoicesScrollAndSayWhereThereAreMore()
    {
        var set = With(1);
        var sample = Sample(set, "most-choices");
        var run = Show(set, sample);
        Assert.InRange(run.Rows.Count, 3, 7);
        Assert.Contains(run.Pieces, p => p.Element == "more");
        var at = run.Rows[0].Place;
        Assert.True(sample.PointAt(MenuSample.MostRows));
        for (var i = 0; i < 60; i++)
        {
            sample.Step(run.IsFading);
            run.Update();
        }
        Assert.DoesNotContain(run.Pieces, p => p.Element == "more");
        Assert.Contains(sample.Rows(MenuModels.Choices) - 1, Enumerable.Range(0, 240).Select(y => run.RowAt(at.Left + 1, y)?.Row ?? -1));
    }

    [Fact]
    public void ItsLineFadesInOverTheLast()
    {
        var set = With(1);
        var sample = Sample(set, "short-line");
        var run = Show(set, sample);
        for (var i = 0; i < 20; i++)
            sample.Step(false);
        run.Update();
        sample.Become(Sample(set, "long-line"));
        run.Update();
        for (var i = 0; i < 5; i++)
            sample.Step(false);
        run.Update();
        var lines = Enumerable.Range(0, run.Pieces.Count).Where(i => run.Pieces[i].Element == "line").Select(i => run.DrawnOf(i).Opacity).ToList();
        Assert.Equal([0.5f, 0.5f], lines.Select(o => MathF.Round(o, 3)));
    }

    [Fact]
    public void ItsCrossAsksToClose()
    {
        var set = With(2);
        var popup = TrekPopup.Message("There's nothing in it.");
        var run = Show(set, new PopupModel(popup));
        var cross = run.Pieces.Single(p => p.Element == "cross").Box;
        Assert.Equal((MenuModels.Back, 0), (run.PressAt(cross.Left + 1, cross.Top + 1)!.Value.Command, run.PressAt(cross.Left + 1, cross.Top + 1)!.Value.Number));
        Assert.Null(run.PressAt(cross.Left - 5, cross.Top + 1));
    }
}
