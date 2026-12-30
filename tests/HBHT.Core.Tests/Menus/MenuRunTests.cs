using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.Menus.MenuWorld;

namespace HBHT.Core.Tests.Menus;

/// <summary>A menu over its model as time goes by (docs/systems/menus.md#fades-and-pulses).</summary>
public sealed class MenuRunTests(MenuWorld world) : IClassFixture<MenuWorld>
{
    private static MenuRecord Plain(float fadeIn = 0, float fadeOut = 0) => Menu(("a", new(Text: "{line}", Style: Style))) with { FadeIn = fadeIn, FadeOut = fadeOut };

    private static int Alpha(MenuRun run) => (int)Math.Round(run.Opacity * 255);

    [Fact]
    public void ItFadesASixtyATickAsTheOriginalsWidgetsDo()
    {
        var model = new TestModel { Line = "a" };
        var run = world.Run(model, Plain(4.25f, 4.25f));
        var alphas = new List<int>();
        for (var i = 0; i < 5; i++)
        {
            Assert.True(run.IsFading);
            model.Ticks++;
            Assert.True(run.Update());
            alphas.Add(Alpha(run));
        }
        Assert.Equal([60, 120, 180, 240, 255], alphas);
        Assert.False(run.IsFading);
        model.Ticks++;
        Assert.False(run.Update());

        (model.Shown, model.ShownFrom) = (false, model.Ticks);
        alphas.Clear();
        for (var i = 0; i < 5; i++)
        {
            model.Ticks++;
            Assert.True(run.Update());
            alphas.Add(Alpha(run));
        }
        Assert.Equal([195, 135, 75, 15, 0], alphas);
        Assert.False(run.IsFading);
    }

    [Fact]
    public void OneShownAgainAsItFadesOutFadesBackInFromThere()
    {
        var model = new TestModel { Line = "a", Ticks = 100 };
        var run = world.Run(model, Plain(4.25f, 4.25f));
        Assert.Equal(255, Alpha(run));
        (model.Shown, model.ShownFrom) = (false, 100);
        model.Ticks += 2;
        run.Update();
        (model.Shown, model.ShownFrom) = (true, 102);
        model.Ticks++;
        run.Update();
        Assert.Equal(135 + 60, Alpha(run));
    }

    [Fact]
    public void SeveralTicksAtOnceEndWhereTheyWouldOneByOne()
    {
        var model = new TestModel { Line = "a", Ticks = 100, ShownFrom = 0 };
        var run = world.Run(model, Plain(20, 20));
        // Gone at 103, and looked at next at 106: three ticks of it have it gone.
        (model.Shown, model.ShownFrom, model.Ticks) = (false, 103, 106);
        run.Update();
        Assert.Equal(1 - 3 / 20f, run.Opacity, 3);
    }

    [Fact]
    public void WithNoFadeItsThereAndGoneAtOnce()
    {
        var model = new TestModel { Line = "a" };
        var run = world.Run(model, Plain());
        model.Ticks++;
        run.Update();
        Assert.Equal(1, run.Opacity);
        (model.Shown, model.ShownFrom) = (false, model.Ticks);
        model.Ticks++;
        run.Update();
        Assert.Equal(0, run.Opacity);
    }

    [Fact]
    public void OneMadeLateIsAsSolidAsItWouldBe()
    {
        Assert.Equal(120, Alpha(world.Run(new TestModel { Ticks = 12, ShownFrom = 10 }, Plain(4.25f, 4.25f))));
        Assert.Equal(135, Alpha(world.Run(new TestModel { Ticks = 12, ShownFrom = 10, Shown = false }, Plain(4.25f, 4.25f))));
        Assert.Equal(0, Alpha(world.Run(new TestModel { Ticks = 1000, ShownFrom = 10, Shown = false }, Plain(4.25f, 4.25f))));
        // One that's never had anything to show.
        Assert.Equal(0, Alpha(world.Run(new TestModel { Version = 0, Shown = false }, Plain(4.25f, 4.25f))));
    }

    [Fact]
    public void TheChosenRowPulsesAndTheRestDont()
    {
        var model = new TestModel { Choices = ["a", "b"], CursorOn = 1, Ticks = 100, StartedFrom = 100 };
        var run = world.Run(model, Menu(("list", new(Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Choices, "c"))), ("row", new("list", Text: "{c.text}", Style: Style))));
        var reds = new List<int>();
        for (var i = 0; i < 12; i++)
        {
            Assert.Equal(255, run.ColorOf(run.Pieces[0]).R);
            reds.Add(run.ColorOf(run.Pieces[1]).R);
            model.Ticks++;
            Assert.True(run.Update());
        }
        // All the way there and back in the style's 10 ticks, another colour at each.
        Assert.Equal([255, 204, 153, 102, 51, 0, 51, 102, 153, 204, 255, 204], reds);
        // With no tick gone by there's nothing to draw again.
        Assert.False(run.Update());
    }

    /// <summary>A pulse between two colours that are near each other has ticks at which nothing changes, and isn't drawn again at those.</summary>
    [Fact]
    public void APulseIsDrawnAgainOnlyForAnotherColour()
    {
        var model = new TestModel { Choices = ["a"], CursorOn = 0, Ticks = 100, StartedFrom = 100 };
        var run = world.Run(model, Menu(("list", new(Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Choices, "c"))), ("row", new("list", Text: "{c.text}", Style: MenuWorld.Slow))));
        var (was, drawn) = (run.ColorOf(run.Pieces[0]), 0);
        for (var i = 0; i < 40; i++)
        {
            model.Ticks++;
            var again = run.Update();
            Assert.Equal(run.ColorOf(run.Pieces[0]) != was, again);
            (was, drawn) = (run.ColorOf(run.Pieces[0]), drawn + (again ? 1 : 0));
        }
        // From 100 to 104 and back.
        Assert.Equal((new Rgba(100, 100, 100, 255), 8), (was, drawn));
    }

    [Fact]
    public void ItsLaidOutAgainOnlyForAChange()
    {
        var model = new TestModel { Line = "a" };
        var run = world.Run(model, Plain());
        model.Ticks++;
        run.Update();
        var piece = run.Pieces[0];
        for (var i = 0; i < 10; i++, model.Ticks++)
            Assert.False(run.Update());
        Assert.Same(piece, run.Pieces[0]);
        (model.Line, model.Version) = ("aa", 2);
        Assert.True(run.Update());
        Assert.Equal(10, run.Pieces[0].Box.Right);
        run.Resize(640, 480);
        Assert.True(run.Update());
    }

    [Fact]
    public void OneThatStandsStillOrPulsesAllocatesNothing()
    {
        var model = new TestModel { Choices = ["a", "b"], Line = "a", Speaking = true };
        var run = world.Run(model, Menu(("t", new(Text: "{line}", Style: Style)), ("list", new(Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Choices, "c"))),
            ("row", new("list", Text: "{c.text}", Style: Style))) with { FadeIn = 4.25f, FadeOut = 4.25f });
        Go(300);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Go(3000);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());

        void Go(int ticks)
        {
            for (var i = 0; i < ticks; i++)
            {
                if (i % 40 == 0)
                    (model.Shown, model.ShownFrom) = (!model.Shown, model.Ticks);
                model.Ticks++;
                run.Update();
                for (var p = 0; p < run.Pieces.Count; p++)
                    _ = run.ColorOf(run.Pieces[p]);
                _ = run.RowAt(2, 2);
            }
        }
    }

    [Fact]
    public void AMenuOfAKindIsTheGamesOrTheBasesOwn()
    {
        // This base names none, as one with a broken game record would, so its own is used.
        Assert.Equal(RecordId.Named(RecordTypes.Menu, "conversation"), new MenuRun(world.Set, new TestModel()).Menu?.Id);
    }

    [Fact]
    public void AButtonInATextKeepsItsOwnColour()
    {
        var glyphs = world.Run(new TestModel { Line = "a\u007F" }, Plain()).Pieces[0].Text!.Glyphs;
        Assert.Equal([false, true], glyphs.Select(g => g.HasOwnColor));
        Assert.Equal(new Rgba(0, 0, 164, 255), glyphs[1].Color);
    }
}
