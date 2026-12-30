using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

public class DialogueBoxTests
{
    private static readonly RecordId Player = RecordId.Hex(RecordTypes.Entity, 0x023F);
    private static readonly RecordId Trahern = RecordId.Hex(RecordTypes.Entity, 0x0239);
    private static readonly RecordId Brenna = RecordId.Hex(RecordTypes.Entity, 0x0240);

    private static DialogueBox Box() => new(() => Player);

    private static ScriptLine Line(string text, RecordId? speaker) => new(0, speaker, text);

    /// <summary>Choices from one speaker under a line from another.</summary>
    private static ScriptPage Page(string line, params string[] choices) =>
        new(Line(line, Trahern), [.. choices.Select(c => Line(c, Brenna))]);

    [Fact]
    public void ALineShowsWithTheChoicesOfAnother()
    {
        var box = Box();
        box.Show(Page("a", "a", "b"));

        Assert.False(box.ShowsLineBeforeChoices);
        Assert.True(box.LineShown);
        Assert.Equal(Trahern, box.Speaker);
        Assert.Equal(2, box.Choices.Count);
    }

    [Fact]
    public void ALineBeforeItsOwnSpeakersChoicesShowsAlone()
    {
        var box = Box();
        box.Show(new ScriptPage(Line("a", Trahern), [Line("a", Trahern), Line("b", Trahern)]));
        Assert.True(box.ShowsLineBeforeChoices);
        Assert.True(box.LineShown);
        Assert.Empty(box.Choices);
        Assert.Equal(Trahern, box.Speaker);

        box.ShowChoices();

        Assert.False(box.ShowsLineBeforeChoices);
        Assert.False(box.LineShown);
        Assert.Equal(Player, box.Speaker);
        Assert.Equal(2, box.Choices.Count);

        box.Show(new ScriptPage(Line("a", null), []));
        Assert.True(box.LineShown);
        Assert.Null(box.Speaker);
    }

    [Fact]
    public void ShowChoicesNeedsChoicesWaitingBehindTheLine()
    {
        var box = Box();
        Assert.Throws<InvalidOperationException>(() => box.ShowChoices());

        box.Show(new ScriptPage(Line("a", Trahern), []));
        Assert.Throws<InvalidOperationException>(() => box.ShowChoices());

        box.Show(Page("a", "a"));
        Assert.Throws<InvalidOperationException>(() => box.ShowChoices());

        box.Show(new ScriptPage(Line("a", Trahern), [Line("a", Trahern)]));
        box.ShowChoices();
        Assert.Throws<InvalidOperationException>(() => box.ShowChoices());
    }

    [Fact]
    public void TheCursorStopsAtTheFirstAndLastChoice()
    {
        var box = Box();
        box.Show(Page("a", "a", "b", "c"));

        box.MoveCursor(-1);
        Assert.Equal(0, box.Highlight);
        box.MoveCursor(1);
        Assert.Equal(1, box.Highlight);
        box.MoveCursor(5);
        Assert.Equal(2, box.Highlight);
        box.MoveCursor(-9);
        Assert.Equal(0, box.Highlight);
    }

    [Fact]
    public void TheCursorDoesNothingWithoutChoices()
    {
        var box = Box();
        box.MoveCursor(1);
        Assert.Equal(0, box.Highlight);

        box.Show(new ScriptPage(Line("a", Trahern), [Line("a", Trahern), Line("b", Trahern)]));
        box.MoveCursor(1);
        Assert.Equal(0, box.Highlight);

        box.ShowChoices();
        box.MoveCursor(1);
        Assert.Equal(1, box.Highlight);
    }

    [Fact]
    public void ANewPageResetsTheCursorAndSaysWhenItCameUp()
    {
        var box = Box();
        box.Show(Page("a", "a", "b"));
        box.MoveCursor(1);
        for (var i = 0; i < 5; i++)
            box.Step();

        box.Show(Page("a", "a", "b"));

        Assert.Equal((0, 5, 5), (box.Highlight, box.Ticks, box.PageFrom));
        // The box was up already.
        Assert.Equal(0, box.ShownFrom);
    }

    [Fact]
    public void ABoxThatsGoneKeepsItsPageAndSaysWhenItWent()
    {
        var box = Box();
        Assert.Equal((false, 0), (box.Shown, box.Version));
        box.Show(Page("a"));
        box.Step();
        box.Step();
        box.Hide();

        Assert.Equal((false, 2, "a"), (box.Shown, box.ShownFrom, box.Page!.Line.Text));
        box.Step();
        box.Hide();
        Assert.Equal(2, box.ShownFrom);
        box.Show(Page("b"));
        Assert.Equal((true, 3), (box.Shown, box.ShownFrom));
    }

    [Fact]
    public void ItsVersionChangesWithWhatItShowsAndNotWithTheTicks()
    {
        var box = Box();
        box.Show(new ScriptPage(Line("a", Trahern), [Line("a", Trahern), Line("b", Trahern)]));
        var version = box.Version;
        box.Step();
        // No choice is up yet for the cursor to move over.
        box.MoveCursor(1);
        Assert.Equal(version, box.Version);
        box.ShowChoices();
        Assert.NotEqual(version, version = box.Version);
        box.MoveCursor(1);
        Assert.NotEqual(version, box.Version);
    }
}
