using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;

namespace HBHT.Core.Tests;

/// <summary>Where the journal opens, which way it's scrolled, and how it comes and goes.</summary>
public class JournalMenuTests
{
    private static JournalMenu Journal(int entries, int newest = -1) => new([.. Enumerable.Range(0, entries).Select(i => new JournalEntry($"{i}", i == newest))], "none");

    [Theory]
    [InlineData(20, -1, 19)]
    [InlineData(20, 19, 19)]
    [InlineData(20, 7, 7)]
    [InlineData(1, -1, 0)]
    [InlineData(0, -1, 0)]
    public void ItOpensOnTheNewestOrTheLast(int entries, int newest, int on) => Assert.Equal(on, Journal(entries, newest).Start);

    /// <summary>A press scrolls it for a moment however soon it's let go, and for as long as it's held.</summary>
    [Fact]
    public void ItsScrolledForAsLongAsAWayIsHeldAndForAMomentByATap()
    {
        var journal = Journal(3);
        journal.Move(1);
        Assert.Equal([1, 1, 1, 1, 1, 1, 0, 0], Ways(8, 0));
        journal.Move(-1);
        Assert.Equal([-1, -1], Ways(2, -1));
        Assert.Equal([-1, -1, -1, -1, 0], Ways(5, 0));
        journal.Move(1);
        Assert.Equal(Enumerable.Repeat(1, 20), Ways(20, 1));
        // A key's own repeats are of what's held already.
        journal.Move(1);
        Assert.Equal([0, 0], Ways(2, 0));
        // The other way is the other way at once.
        journal.Move(1);
        Assert.Equal([1, -1, 0], Ways(1, 1).Concat(Ways(1, -1)).Concat(Ways(1, 0)));

        int[] Ways(int ticks, int held) => [.. Enumerable.Range(0, ticks).Select(_ =>
        {
            journal.Step(held);
            return journal.Scrolling;
        })];
    }

    [Fact]
    public void OnceClosedItTakesNothingAndIsGoneInFiveTicks()
    {
        var journal = Journal(3);
        for (var i = 0; i < 5; i++)
            journal.Step(-1);
        Assert.Equal((255, -1), (journal.Alpha, journal.Scrolling));
        journal.Close();
        journal.Move(-1);
        Assert.Equal(0, journal.Scrolling);
        for (var i = 0; i < 4; i++)
            journal.Step(-1);
        Assert.Equal((false, 0), (journal.Closed, journal.Scrolling));
        journal.Step();
        Assert.True(journal.Closed);
    }

    [Fact]
    public void ItsModelSaysWhatsNewAndTheNoteWhereThereAreNone()
    {
        var model = new JournalModel(Journal(3, newest: 1));
        Assert.Equal((3, 1, -1, ""), (model.Rows(MenuModels.Entries), model.Start(MenuModels.Entries), model.Cursor(MenuModels.Entries), model.Value(MenuModels.NoEntries)));
        Assert.Equal([false, true, false], Enumerable.Range(0, 3).Select(i => model.Value(MenuModels.Entries, i, MenuModels.EntryNew)));

        var none = new JournalModel(Journal(0));
        Assert.Equal((0, "none"), (none.Rows(MenuModels.Entries), none.Value(MenuModels.NoEntries)));
    }
}
