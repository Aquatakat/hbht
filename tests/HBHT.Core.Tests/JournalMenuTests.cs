using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;

namespace HBHT.Core.Tests;

/// <summary>Which entry of the journal's the player is at, and how it comes and goes.</summary>
public class JournalMenuTests
{
    private static JournalMenu Journal(int entries, int newest = -1) => new([.. Enumerable.Range(0, entries).Select(i => new JournalEntry($"{i}", i == newest))], "none");

    [Theory]
    [InlineData(20, -1, 19)]
    [InlineData(20, 19, 19)]
    [InlineData(20, 7, 7)]
    [InlineData(1, -1, 0)]
    [InlineData(0, -1, 0)]
    public void ItOpensOnTheNewestOrTheLast(int entries, int newest, int on) => Assert.Equal(on, Journal(entries, newest).Cursor);

    [Fact]
    public void UpAndDownGoFromEntryToEntryAndEveryPressCounts()
    {
        var journal = Journal(3);
        journal.Move(1);
        Assert.Equal((2, 1), (journal.Cursor, journal.Steps));
        for (var i = 0; i < 4; i++)
            journal.Move(-1);
        Assert.Equal((0, -3), (journal.Cursor, journal.Steps));
        Assert.False(journal.Point(3));
        Assert.True(journal.Point(1));
        Assert.Equal((1, -3), (journal.Cursor, journal.Steps));

        var none = Journal(0);
        none.Move(-1);
        none.Move(1);
        Assert.Equal(0, none.Cursor);
        Assert.False(none.Point(0));
    }

    [Fact]
    public void OnceClosedItTakesNothingAndIsGoneInFiveTicks()
    {
        var journal = Journal(3);
        for (var i = 0; i < 5; i++)
            journal.Step(-1);
        Assert.Equal((255, -1), (journal.Alpha, journal.Held));
        journal.Close();
        journal.Move(-1);
        Assert.False(journal.Point(0));
        Assert.Equal((2, 0, 0), (journal.Cursor, journal.Steps, journal.Held));
        for (var i = 0; i < 4; i++)
            journal.Step(-1);
        Assert.Equal((false, 0), (journal.Closed, journal.Held));
        journal.Step();
        Assert.True(journal.Closed);
    }

    [Fact]
    public void ItsModelSaysTheEntryItsOnAndTheNoteWhereThereAreNone()
    {
        var journal = Journal(3, newest: 1);
        var model = new JournalModel(journal);
        Assert.Equal(("1", true, 2, ""), (model.Value(MenuModels.ReadText), model.Value(MenuModels.ReadNew), model.Value(MenuModels.ReadNumber), model.Value(MenuModels.NoEntries)));
        var version = model.Version;
        journal.Step();
        Assert.Equal(version, model.Version);
        journal.Move(1);
        Assert.NotEqual(version, model.Version);
        Assert.Equal(("2", false, 3), (model.Value(MenuModels.ReadText), model.Value(MenuModels.ReadNew), model.Value(MenuModels.ReadNumber)));

        var none = new JournalModel(Journal(0));
        Assert.Equal(("", 0, "none", 0), (none.Value(MenuModels.ReadText), none.Value(MenuModels.ReadNumber), none.Value(MenuModels.NoEntries), none.Rows(MenuModels.Entries)));
    }
}
