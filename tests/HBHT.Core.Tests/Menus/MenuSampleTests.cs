using HBHT.Core.Menus;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.Menus.MenuWorld;

namespace HBHT.Core.Tests.Menus;

/// <summary>What the editor shows a menu with, and how its elements are listed and picked (docs/systems/menus.md#seen-in-the-editor).</summary>
public sealed class MenuSampleTests(MenuWorld world) : IClassFixture<MenuWorld>
{
    private MenuSample Make(string situation) => MenuSituations.Find(MenuKind.Conversation, situation)!.Make(world.Set);

    [Fact]
    public void EverySituationHasAllThatItsKindsModelDeclares()
    {
        foreach (var model in MenuModels.All)
        {
            var situations = MenuSituations.Of(model.Kind);
            Assert.NotEmpty(situations);
            Assert.Equal(situations.Count, situations.Select(s => s.Key).Distinct().Count());
            foreach (var sample in situations.Select(s => s.Make(world.Set)))
            {
                Assert.Equal(model.Kind, sample.Kind);
                Assert.All(model.Values, v => Fits(v, sample.Value(v.Name)));
                foreach (var list in model.Lists)
                {
                    for (var row = 0; row < sample.Rows(list.Name); row++)
                        Assert.All(list.Values, v => Fits(v, sample.Value(list.Name, row, v.Name)));
                }
            }
        }

        static void Fits(MenuValueInfo value, object? has) => Assert.True(value.Kind switch
        {
            MenuValueKind.Text => has is string,
            MenuValueKind.Flag => has is bool,
            MenuValueKind.Number => has is int,
            MenuValueKind.Measure => has is float,
            MenuValueKind.Choice => has is string name && value.Names!.Contains(name),
            MenuValueKind.Color => has is null or Rgba,
            _ => has is null or RecordId { Type: RecordTypes.Image },
        }, $"{value.Name} is {has}");
    }

    /// <summary>What's made up is what the game's box would have, with a page like it.</summary>
    [Theory]
    [InlineData("short-line", false)]
    [InlineData("choices", false)]
    [InlineData("choices-alone", true)]
    [InlineData("most-choices", false)]
    public void ASituationIsOneThatAConversationComesTo(string situation, bool isAlone)
    {
        var sample = Make(situation);
        var speaker = RecordId.Hex(RecordTypes.Entity, 1);
        var box = new DialogueBox(() => speaker);
        var choices = Enumerable.Range(0, sample.Rows(MenuModels.Choices)).Select(i => new ScriptLine(i + 1, isAlone ? speaker : null, (string)sample.Value(MenuModels.Choices, i, MenuModels.ChoiceText)!));
        box.Show(new ScriptPage(new ScriptLine(0, speaker, (string)sample.Value(MenuModels.Line)!), [.. choices]));
        if (isAlone)
            box.ShowChoices();
        var model = new ConversationModel(box, world.Set);
        Assert.Equal(model.Value(MenuModels.Speaking), sample.Value(MenuModels.Speaking));
        Assert.Equal(model.Value(MenuModels.Line), sample.Value(MenuModels.Line));
        Assert.Equal(model.Rows(MenuModels.Choices), sample.Rows(MenuModels.Choices));
        Assert.All(Enumerable.Range(0, model.Rows(MenuModels.Choices)), i => Assert.Equal(model.Value(MenuModels.Choices, i, MenuModels.ChoiceNumber), sample.Value(MenuModels.Choices, i, MenuModels.ChoiceNumber)));
    }

    [Fact]
    public void PointingMovesTheCursorToARowThereIs()
    {
        var sample = Make("choices");
        var version = sample.Version;
        sample.PointAt(MenuModels.Choices, 2);
        Assert.Equal((2, version + 1), (sample.Cursor(MenuModels.Choices), sample.Version));
        foreach (var (list, row) in new[] { (MenuModels.Choices, 2), (MenuModels.Choices, 3), (MenuModels.Choices, -1), ("nothing", 0) })
            sample.PointAt(list, row);
        Assert.Equal((2, version + 1), (sample.Cursor(MenuModels.Choices), sample.Version));
    }

    [Fact]
    public void ReplayedItFadesOutRestsAndComesBack()
    {
        var sample = Make("choices");
        var run = world.Run(sample, Menu(("a", new(Text: "{line}", Look: Look))) with { FadeIn = 4.25f, FadeOut = 8 });
        while (run.IsFading)
            Step();
        sample.PointAt(MenuModels.Choices, 1);
        var from = sample.Ticks;
        sample.Replay();
        var (gone, back) = (0, 0);
        for (var i = 0; i < 100 && back == 0; i++)
        {
            Step();
            if (gone == 0 && run.Opacity == 0)
                gone = sample.Ticks - from;
            else if (gone > 0 && run.Opacity == 1)
                back = sample.Ticks - from;
        }
        Assert.Equal(8, gone);
        Assert.InRange(back, gone + MenuSample.Rest + 5, gone + MenuSample.Rest + 7);
        Assert.Equal((true, 0), (sample.Shown, sample.Cursor(MenuModels.Choices)));
        // It comes back once.
        for (var i = 0; i < 100; i++)
        {
            Step();
            Assert.Equal(1, run.Opacity);
        }

        void Step()
        {
            sample.Step(run.IsFading);
            run.Update();
        }
    }

    /// <summary>The HUD's hour and heading go by themselves until they're held, and it goes from one situation to another by what its menu glides.</summary>
    [Fact]
    public void WhatMovesByItselfCanBeHeldAndAnotherSituationIsComeTo()
    {
        MenuSample Hud(string situation) => MenuSituations.Find(MenuKind.TrekHud, situation)!.Make(world.Set);
        var sample = Hud("day");
        var run = world.Run(sample, Menu(("a", new(Y: new MenuValue<int>(MenuModels.Raised, null, [new(0, 100), new(1, 0)]), Glide: 10, Image: new MenuValue<RecordId>(null, Small),
            Turn: new MenuValue<float>(MenuModels.Heading, null)))) with { Kind = MenuKind.TrekHud });
        var from = sample.Moving(MenuModels.Heading);
        Step(10);
        Assert.True(sample.Moves && sample.Moving(MenuModels.Heading) > from && sample.Moving(MenuModels.Hour) > 10);
        sample.IsHeld = true;
        var held = sample.Moving(MenuModels.Heading);
        Step(10);
        Assert.Equal((held, held), (sample.Moving(MenuModels.Heading), run.DrawnOf(0).Turn));
        sample.HoldAtStart();
        Assert.Equal(from, sample.Moving(MenuModels.Heading));

        sample.Become(Hud("portraits-down"));
        Step(5);
        Assert.Equal(50, run.DrawnOf(0).Image.Top);

        void Step(int ticks)
        {
            for (; ticks > 0; ticks--)
            {
                sample.Step(run.IsFading);
                run.Update();
            }
        }
    }

    // ---- The elements ----------------------------------------------------------------------------------------------------

    private static MenuRecord Nested => Menu(
        ("box", new(X: 10, Y: 10, Stack: MenuStack.Column, Padding: new(2, 2, 2, 2))),
        ("line", new("box", 1, Width: MenuSize.Pixels(50), Text: "a", Look: Look)),
        ("picture", new("box", Image: new MenuValue<RecordId>(null, Small))),
        ("held", new("box", 2, Height: MenuSize.Pixels(5), Opacity: 0)),
        ("inHeld", new("held", Text: "a", Look: Look)),
        ("gone", new("box", 3, Visible: new MenuGate(MenuModels.Speaking), Text: "a", Look: Look)),
        ("over", new(Order: 1, X: 10, Y: 10, Width: MenuSize.Pixels(30), Height: MenuSize.Pixels(6), Look: Look)),
        ("a", new("b")), ("b", new("a")), ("lost", new("nowhere")));

    [Fact]
    public void ElementsAreListedByWhatTheyreInAsTheyreDrawnAndThoseInNothingLast() =>
        Assert.Equal([("box", 0, false), ("picture", 1, false), ("line", 1, false), ("held", 1, false), ("inHeld", 2, false), ("gone", 1, false), ("over", 0, false), ("a", 0, true), ("b", 0, true), ("lost", 0, true)],
            MenuOutline.Of(Nested).Select(r => (r.Name, r.Depth, r.IsLost)));

    [Fact]
    public void EveryElementThatsThereHasItsPlaceWhetherOrNotItDrawsAnything()
    {
        var run = new MenuRun(world.Set, new TestModel(), Nested, keepsPlaces: true);
        run.Update();
        Assert.Equal([("box", true), ("picture", true), ("line", true), ("held", false), ("inHeld", false), ("over", true)], run.Places.Select(p => (p.Element, p.IsSeen)));
        // As wide as the line and as tall as all three, with its padding.
        Assert.Equal(new ScreenRect(10, 10, 64, 10 + 2 + 8 + 11 + 5 + 2), run.Places[0].Box);
        Assert.All(run.Pieces, p => Assert.Contains(run.Places, l => (l.Element, l.Row, l.Box) == (p.Element, p.Row, p.Box)));
        // Nobody else pays for it.
        Assert.Empty(world.Run(new TestModel(), Nested).Places);
    }

    [Fact]
    public void AnElementInAListHasAPlaceInEachRow()
    {
        var menu = Menu(("list", new(Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Choices, "choice"))), ("row", new("list", Text: "{choice.text}", Look: Look)));
        var run = new MenuRun(world.Set, new TestModel { Choices = ["a", "b"] }, menu, keepsPlaces: true);
        run.Update();
        Assert.Equal([("list", -1), ("row", 0), ("row", 1)], run.Places.Select(p => (p.Element, p.Row)));
    }

    [Fact]
    public void AClickIsForWhatsInFrontAndTheNextInTheSamePlaceForWhatsBehind()
    {
        MenuPlace At(string name, int left, int right, bool isSeen = true, int row = -1) => new(name, row, new ScreenRect(left, 0, right, 10), isSeen);
        MenuPlace[] places = [At("screen", 0, 100), At("list", 0, 50), At("row", 0, 50, row: 0), At("row", 0, 50, row: 1), At("ghost", 0, 50, false)];
        var picker = new MenuPicker();
        string? picked = null;
        List<string?> went = [];
        for (var i = 0; i < 5; i++)
            went.Add(picked = picker.At(places, 20 + i % 2, 5, picked)?.Element);
        Assert.Equal(["row", "list", "screen", "ghost", "row"], went);
        // What's behind goes by the place, not by what's picked.
        Assert.Equal("row", picker.At(places, 40, 5, "row")!.Element);
        Assert.Equal(1, picker.At(places, 30, 5, null)!.Row);
        Assert.Equal("screen", picker.At(places, 70, 5, "row")!.Element);
        Assert.Null(picker.At(places, 70, 15, "screen"));
    }

    // ---- A look ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void ALookIsShownInASituationThatHasIt()
    {
        var menu = Menu(("alone", new(Text: "{line}", Look: Look, Visible: new MenuGate(MenuModels.Speaking, Inverted: true))));
        Assert.Equal("choices-alone", MenuSituations.With(world.Set, menu, Look).Key);
        Assert.Equal(MenuSituations.Of(MenuKind.Conversation)[0], MenuSituations.With(world.Set, menu, RecordId.Named(RecordTypes.MenuLook, "other")));
    }

    [Fact]
    public void ALookThatNoMenuUsesIsShownByItself()
    {
        var look = world.Set.Get<MenuLookRecord>(Look);
        Assert.Null(MenuSituations.PlainOf(look with { Box = null, Color = null }));
        Assert.Equal(["line", "row0", "row1", "row2"], Drawn(look with { Box = null }));
        Assert.Equal(["box", "line", "row0", "row1", "row2"], Drawn(look));
        Assert.Equal(["box", "picture", "line", "row0", "row1", "row2"], Drawn(look with { Picture = new PictureStyle(BoxCorners.All(4)) }));
        Assert.Equal(["picture"], Drawn(look with { Box = null, Color = null, Picture = new PictureStyle() }));

        IEnumerable<string> Drawn(MenuLookRecord of) => world.Run(Make("choices"), MenuSituations.PlainOf(of)!).Pieces.Select(p => p.Row < 0 ? p.Element : $"{p.Element}{p.Row}");
    }
}
