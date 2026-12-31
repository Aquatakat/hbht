using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.Menus.MenuWorld;

namespace HBHT.Core.Tests.Menus;

/// <summary>What an element showed going as something else comes (docs/systems/menus.md#a-change), and how fast.</summary>
public sealed class MenuChangeTests(MenuWorld world) : IClassFixture<MenuWorld>
{
    private static MenuRecord Changing(MenuChange change, params (string Name, MenuElement Element)[] more) => Menu(
    [
        ("window", new MenuElement(X: 10, Y: 20, Width: MenuSize.Pixels(100), Height: MenuSize.Pixels(50), Clip: new MenuClipping())),
        ("page", new MenuElement("window", Width: MenuSize.Pixels(100), Height: MenuSize.Pixels(50), Change: change)),
        ("text", new MenuElement("page", Width: new MenuSize(MenuSizeKind.Fill, 0), Text: "{title}", Look: Look)),
        .. more,
    ]) with { Kind = MenuKind.Popup };

    private static readonly MenuChange Fading = new([ListModel.Page], 10), Sliding = new([ListModel.Page], 10, MenuChangeHow.Slide, X: 100);

    private static void Tick(MenuRun run, ListModel model, int ticks = 1)
    {
        for (var i = 0; i < ticks; i++)
        {
            model.Ticks++;
            run.Update();
        }
    }

    /// <summary>Every text that's to be seen, how solid it is and where, by what it says.</summary>
    private static List<(string Text, float Opacity, float X)> Seen(MenuRun run)
    {
        var seen = new List<(string, float, float)>();
        for (var i = 0; i < run.Pieces.Count; i++)
        {
            var now = run.DrawnOf(i);
            if (run.Pieces[i].Text is { } text && now.Opacity > 0 && (now.Clip is not { } clip || now.Box.Right > clip.Left && now.Box.Left < clip.Right))
                seen.Add((new string([.. text.Glyphs.Select(g => g.Width switch { 5 => 'a', 6 => 'b', 4 => 'c', _ => 'd' })]), MathF.Round(now.Opacity, 3), MathF.Round(now.Box.Left, 3)));
        }
        return seen;
    }

    [Fact]
    public void OneFadesAsTheOtherComesAndTheyreAlwaysAWholeOne()
    {
        var model = new ListModel();
        var run = world.Run(model, Changing(Fading));
        Assert.Equal([("a", 1f, 10f)], Seen(run));
        model.Turn(1, "b");
        run.Update();
        Assert.Equal([("a", 1f, 10f)], Seen(run));
        Tick(run, model, 3);
        Assert.Equal([("a", 0.7f, 10f), ("b", 0.3f, 10f)], Seen(run));
        model.Turn(2, "c");
        Tick(run, model, 2);
        Assert.Equal([("a", 0.5f, 10f), ("b", 0.3f, 10f), ("c", 0.2f, 10f)], Seen(run));
        Tick(run, model, 5);
        Assert.Equal([("b", 0.3f, 10f), ("c", 0.7f, 10f)], Seen(run));
        Tick(run, model, 3);
        Assert.Equal([("c", 1f, 10f)], Seen(run));
    }

    [Fact]
    public void OnesAnotherAfterTheOtherAsPagesSideBySideAndBackAgain()
    {
        var model = new ListModel();
        var run = world.Run(model, Changing(Sliding));
        model.Turn(1, "b");
        Tick(run, model, 4);
        Assert.Equal([("a", 1f, -30f), ("b", 1f, 70f)], Seen(run));
        // Turned back mid-way, the first comes back from where it is and only once.
        model.Turn(0, "a");
        run.Update();
        Assert.Equal([("a", 1f, -30f), ("b", 1f, 70f)], Seen(run).OrderBy(s => s.Text));
        Tick(run, model, 6);
        Assert.Equal([("a", 1f, -30f), ("b", 1f, 70f)], Seen(run).OrderBy(s => s.Text));
        Tick(run, model, 4);
        Assert.Equal([("a", 1f, 10f)], Seen(run));
        // Down is the other way.
        model.Turn(-1, "c");
        Tick(run, model, 5);
        Assert.Equal([("a", 1f, 60f), ("c", 1f, -40f)], Seen(run));
    }

    /// <summary>One that's cut at its own edges as it changes is cut there while anything's on its way, the page that's going too, and at rest it runs on past them.</summary>
    [Fact]
    public void WhatsCutAsItChangesIsWholeAtRest()
    {
        var model = new ListModel();
        var menu = Changing(Sliding with { Clip = true });
        var run = world.Run(model, menu with { Elements = new Dictionary<string, MenuElement>(menu.Elements) { ["window"] = menu.Elements["window"] with { Clip = null } } });
        Assert.Empty(Cuts());
        model.Turn(1, "b");
        Tick(run, model, 4);
        Assert.Equal([(10f, 110f), (10f, 110f)], Cuts());
        model.Turn(2, "c");
        Tick(run, model, 9);
        Assert.Equal([(10f, 110f), (10f, 110f)], Cuts());
        Tick(run, model);
        Assert.Empty(Cuts());

        // The sides of what's cut, for each text that's to be seen.
        List<(float, float)> Cuts() => [.. Enumerable.Range(0, run.Pieces.Count).Where(i => run.Pieces[i].Text is not null).Select(i => run.DrawnOf(i)).Where(d => d.Opacity > 0 && d.Clip is { Right: < 1000 } cut && d.Box.Right > cut.Left && d.Box.Left < cut.Right).Select(d => (d.Clip!.Value.Left, d.Clip.Value.Right))];
    }

    [Theory]
    [InlineData(MenuChangeHow.Fade)]
    [InlineData(MenuChangeHow.Slide)]
    public void ChangedTenTimesInTenTicksItGoesSmoothlyToTheLast(MenuChangeHow how)
    {
        var model = new ListModel();
        var run = world.Run(model, Changing(how == MenuChangeHow.Fade ? Fading : Sliding));
        var last = 0f;
        for (var i = 1; i <= 30; i++)
        {
            if (i <= 10)
                model.Turn(i, i % 2 == 0 ? "a" : "b");
            Tick(run, model);
            var seen = Seen(run);
            if (how == MenuChangeHow.Fade)
                Assert.Equal(1, seen.Sum(s => s.Opacity), 0.01f);
            else
            {
                // There's always enough of them to fill the window, a page apart.
                Assert.InRange(seen.Count, 1, 3);
                Assert.All(seen.Zip(seen.Skip(1)), p => Assert.Equal(100, MathF.Abs(p.Second.X - p.First.X)));
                Assert.True(seen.Min(s => s.X) <= 10);
            }
            last = seen[^1].X;
        }
        Assert.Equal(10, last);
        Assert.Equal([("a", 1f, 10f)], Seen(run));
    }

    [Fact]
    public void WhatWentGoesOnAsItWasWithItsListWhereThatWas()
    {
        var model = new ListModel().With("a", "b", "c", "d", "aa").Put(4);
        var run = world.Run(model, Changing(Fading, ("list", new MenuElement("page", Y: 10, Width: MenuSize.Pixels(50), Height: MenuSize.Pixels(22), Stack: MenuStack.Column, Rows: new(ListModel.List, "entry"), Scroll: new())),
            ("row", new MenuElement("list", Text: "{entry.text}", Look: Look))));
        Assert.Equal(["d", "aa"], InWindow());
        model.With("cc", "c", "c").Put(0);
        model.Turn(1);
        Tick(run, model, 5);
        Assert.Equal(["d", "aa", "cc", "c"], InWindow());
        Tick(run, model, 5);
        Assert.Equal(["cc", "c"], InWindow());

        IEnumerable<string> InWindow() => Enumerable.Range(0, run.Pieces.Count).Where(i => run.Pieces[i].Row >= 0 && run.DrawnOf(i) is { Opacity: > 0 } now && now.Box.Top < now.Clip!.Value.Bottom && now.Box.Bottom > now.Clip.Value.Top)
            .Select(i => new string([.. run.Pieces[i].Text!.Glyphs.Select(g => g.Width switch { 5 => 'a', 6 => 'b', 4 => 'c', _ => 'd' })]));
    }

    [Fact]
    public void AMenuThatHasComeUpAgainHasItThereAtOnceAndNoneOfWhatWasThere()
    {
        var model = new ListModel();
        var run = world.Run(model, Changing(Fading) with { FadeOut = 4 });
        model.Show(false);
        Tick(run, model, 2);
        model.Turn(3, "d");
        model.Show(true);
        Tick(run, model);
        Assert.Equal([("d", 1f, 10f)], Seen(run));
    }

    [Fact]
    public void OneInAnotherThatChangesGoesWithThat()
    {
        var model = new ListModel();
        var run = world.Run(model, Menu(
            ("out", new MenuElement(Change: new([ListModel.Page], 10))),
            ("in", new MenuElement("out", Change: new([ListModel.Title], 10))),
            ("text", new MenuElement("in", Text: "{title}", Look: Look))) with { Kind = MenuKind.Popup });
        model.Turn(0, "b");
        Tick(run, model, 5);
        Assert.Equal([("a", 0.5f, 0f), ("b", 0.5f, 0f)], Seen(run));
        // Both go, the one still on its way to the other, and what's new is all there.
        model.Turn(1, "c");
        Tick(run, model, 2);
        Assert.Equal([("a", 0.24f, 0f), ("b", 0.56f, 0f), ("c", 0.2f, 0f)], Seen(run));
        Tick(run, model, 8);
        Assert.Equal([("c", 1f, 0f)], Seen(run));
    }

    [Fact]
    public void OneThatsChangingAllocatesNothing()
    {
        var model = new ListModel();
        var run = world.Run(model, Changing(new([ListModel.Page], 200, MenuChangeHow.Slide, X: 100)));
        for (var i = 1; i < 6; i++)
        {
            model.Turn(i);
            Tick(run, model, 2);
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        Tick(run, model, 100);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    // ---- Eases ---------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(MenuEase.Even, 25, 50, 75)]
    [InlineData(MenuEase.Out, 38.268f, 70.711f, 92.388f)]
    [InlineData(MenuEase.InOut, 14.645f, 50, 85.355f)]
    public void AGlideGoesByItsEaseAndTurnedBackItGoesOnFromWhereItIs(MenuEase ease, float first, float second, float third)
    {
        var model = new ListModel();
        var run = world.Run(model, Menu(("text", new MenuElement(X: new MenuValue<int>(ListModel.Page, null, [new(0, 0), new(1, 100)]), Text: "a", Look: Look, Glide: 40, Ease: ease))) with { Kind = MenuKind.Popup, Resolution = MenuResolution.Native });
        model.Turn(1);
        foreach (var x in new[] { first, second, third })
        {
            Tick(run, model, 10);
            Assert.Equal(x, run.DrawnOf(0).Box.Left, 0.01f);
        }
        model.Turn(0);
        run.Update();
        Assert.Equal(third, run.DrawnOf(0).Box.Left, 0.01f);
        Tick(run, model, 40);
        Assert.Equal(0, run.DrawnOf(0).Box.Left);
    }

    [Fact]
    public void TheEasesAreTheOnesOfTheGamesOwnTweens()
    {
        for (var tick = 0; tick <= 15; tick++)
        {
            Assert.Equal(1 - MenuTween.Ease(tick, 15), MenuEasing.Left(MenuEase.InOut, 1, tick, 15), 0.0001f);
            Assert.Equal(1 - MenuTween.EaseOut(tick, 15), MenuEasing.Left(MenuEase.Out, 1, tick, 15), 0.0001f);
        }
    }
}
