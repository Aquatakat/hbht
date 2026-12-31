using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.TestSupport;
using static HBHT.Core.Tests.Menus.MenuWorld;

namespace HBHT.Core.Tests.Menus;

/// <summary>A menu over its model as time goes by (docs/systems/menus.md#fades-and-pulses).</summary>
public sealed class MenuRunTests(MenuWorld world) : IClassFixture<MenuWorld>
{
    private static MenuRecord Plain(int fadeIn = 0, int fadeOut = 0) => Menu(("a", new(Text: "{line}", Look: Look))) with { FadeIn = fadeIn, FadeOut = fadeOut };

    private static int Alpha(MenuRun run) => (int)Math.Round(run.Opacity * 255);

    [Fact]
    public void ItFadesEvenlyAndTakesItsTicks()
    {
        var model = new TestModel { Line = "a" };
        var run = world.Run(model, Plain(5, 5));
        var alphas = new List<int>();
        for (var i = 0; i < 5; i++)
        {
            Assert.True(run.IsFading);
            model.Ticks++;
            Assert.True(run.Update());
            alphas.Add(Alpha(run));
        }
        Assert.Equal([51, 102, 153, 204, 255], alphas);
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
        Assert.Equal([204, 153, 102, 51, 0], alphas);
        Assert.False(run.IsFading);
    }

    [Fact]
    public void OneShownAgainAsItFadesOutFadesBackInFromThere()
    {
        var model = new TestModel { Line = "a", Ticks = 100 };
        var run = world.Run(model, Plain(5, 5));
        Assert.Equal(255, Alpha(run));
        (model.Shown, model.ShownFrom) = (false, 100);
        model.Ticks += 2;
        run.Update();
        (model.Shown, model.ShownFrom) = (true, 102);
        model.Ticks++;
        run.Update();
        Assert.Equal(153 + 51, Alpha(run));
    }

    /// <summary>However many ticks it's said to take, it's whole after just those and not one sooner, and gone likewise.</summary>
    [Fact]
    public void AFadeOfAnyLengthTakesJustItsTicks()
    {
        foreach (var ticks in new[] { 1, 2, 3, 5, 7, 13, 49, 60, 1000, MenuRecord.Longest })
        {
            var model = new TestModel { Line = "a" };
            var run = world.Run(model, Plain(ticks, ticks));
            foreach (var shown in new[] { true, false })
            {
                (model.Shown, model.ShownFrom) = (shown, model.Ticks);
                model.Ticks += ticks - 1;
                run.Update();
                Assert.True(run.IsFading);
                model.Ticks++;
                run.Update();
                Assert.Equal((shown ? 1 : 0, false), (run.Opacity, run.IsFading));
            }
        }
    }

    /// <summary>How long it takes can go by something the menu knows, which is asked as it fades.</summary>
    [Fact]
    public void AFadeCanGoByAValue()
    {
        var model = new TestModel { Line = "a", Speaking = true };
        var run = world.Run(model, Plain() with { FadeIn = new(MenuModels.Speaking, null, [new(0, 0), new(1, 10)]), FadeOut = new(MenuModels.Speaking, null, [new(0, 0), new(1, 4)]) });
        Go(5);
        Assert.Equal(0.5f, run.Opacity, 4);
        Go(5);
        Assert.Equal(1, run.Opacity);
        (model.Shown, model.ShownFrom) = (false, model.Ticks);
        Go(1);
        Assert.Equal(0.75f, run.Opacity, 4);
        (model.Speaking, model.Version) = (false, 2);
        Go(1);
        Assert.Equal(0, run.Opacity);

        void Go(int ticks)
        {
            model.Ticks += ticks;
            run.Update();
        }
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
        Assert.Equal(102, Alpha(world.Run(new TestModel { Ticks = 12, ShownFrom = 10 }, Plain(5, 5))));
        Assert.Equal(153, Alpha(world.Run(new TestModel { Ticks = 12, ShownFrom = 10, Shown = false }, Plain(5, 5))));
        Assert.Equal(0, Alpha(world.Run(new TestModel { Ticks = 1000, ShownFrom = 10, Shown = false }, Plain(5, 5))));
        // One that's never had anything to show.
        Assert.Equal(0, Alpha(world.Run(new TestModel { Version = 0, Shown = false }, Plain(5, 5))));
    }

    [Fact]
    public void TheChosenRowPulsesAndTheRestDont()
    {
        var model = new TestModel { Choices = ["a", "b"], CursorOn = 1, Ticks = 100, StartedFrom = 100 };
        var run = world.Run(model, Menu(("list", new(Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Choices, "c"))), ("row", new("list", Text: "{c.text}", Look: Look))));
        var reds = new List<int>();
        for (var i = 0; i < 12; i++)
        {
            Assert.Equal(255, run.ColorOf(run.Pieces[0]).R);
            reds.Add(run.ColorOf(run.Pieces[1]).R);
            model.Ticks++;
            Assert.True(run.Update());
        }
        // All the way there and back in the look's 10 ticks, another colour at each.
        Assert.Equal([255, 204, 153, 102, 51, 0, 51, 102, 153, 204, 255, 204], reds);
        // With no tick gone by there's nothing to draw again.
        Assert.False(run.Update());
    }

    /// <summary>A pulse between two colours that are near each other has ticks at which nothing changes, and isn't drawn again at those.</summary>
    [Fact]
    public void APulseIsDrawnAgainOnlyForAnotherColour()
    {
        var model = new TestModel { Choices = ["a"], CursorOn = 0, Ticks = 100, StartedFrom = 100 };
        var run = world.Run(model, Menu(("list", new(Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Choices, "c"))), ("row", new("list", Text: "{c.text}", Look: MenuWorld.Slow))));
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
        var run = world.Run(model, Menu(("t", new(Text: "{line}", Look: Look)), ("list", new(Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Choices, "c"))),
            ("row", new("list", Text: "{c.text}", Look: Look))) with { FadeIn = 5, FadeOut = 5 });
        Go(300);
        Assert.Equal(0, Allocations.Of(() => Go(3000)));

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
