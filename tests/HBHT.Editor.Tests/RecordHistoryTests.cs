using HBHT.Plugins;

namespace HBHT.Editor.Tests;

public sealed class RecordHistoryTests
{
    private static bool Any(RecordId id) => true;

    [Fact]
    public void BackAndForwardGoOverTheRecordsGoneTo()
    {
        var history = new RecordHistory();
        Assert.Null(history.Go(-1, Any));
        Assert.Null(history.Current);
        foreach (var flag in new[] { 1, 2, 2, 3 })
            history.Visit(Flag(flag));
        Assert.Equal((Flag(2), null), (history.Next(-1, Any), history.Next(1, Any)));
        Assert.Equal(Flag(3), history.Current);
        Assert.Equal(Flag(2), history.Go(-1, Any));
        Assert.Equal(Flag(2), history.Current);
        Assert.Equal(Flag(1), history.Go(-1, Any));
        Assert.Null(history.Go(-1, Any));
        Assert.Equal(Flag(2), history.Go(1, Any));
        // The one that's current is no visit, so what's ahead stays; another is.
        history.Visit(Flag(2));
        Assert.Equal(Flag(3), history.Next(1, Any));
        history.Visit(Flag(4));
        Assert.Null(history.Go(1, Any));
        Assert.Equal(Flag(2), history.Go(-1, Any));
    }

    [Fact]
    public void WhatsRenamedIsGoneBackToByItsNewId()
    {
        var history = new RecordHistory();
        foreach (var flag in new[] { 1, 2, 1, 3 })
            history.Visit(Flag(flag));
        history.Rename(id => id == Flag(1) ? Flag(9) : null);
        Assert.Equal([Flag(9), Flag(2), Flag(9)], new[] { history.Go(-1, Any), history.Go(-1, Any), history.Go(-1, Any) });
    }

    /// <summary>As those of a mod that's been closed since.</summary>
    [Fact]
    public void RecordsThatAreGoneArePassedOver()
    {
        var history = new RecordHistory();
        foreach (var flag in new[] { 1, 2, 3, 4 })
            history.Visit(Flag(flag));
        bool IsThere(RecordId id) => id == Flag(1) || id == Flag(4);
        Assert.Equal(Flag(1), history.Next(-1, IsThere));
        Assert.Equal(Flag(4), history.Current);
        Assert.Equal(Flag(1), history.Go(-1, IsThere));
        Assert.Null(history.Next(-1, IsThere));
        Assert.Equal(Flag(4), history.Go(1, IsThere));
        Assert.Null(history.Go(-1, _ => false));
        Assert.Equal(Flag(4), history.Current);
    }

    [Fact]
    public void TheLastOfAKindIsFound()
    {
        var history = new RecordHistory();
        Assert.Null(history.Last(_ => true));
        foreach (var id in new[] { Flag(1), Entity(2), Flag(3), Entity(4) })
            history.Visit(id);
        Assert.Equal(Flag(3), history.Last(r => r.Type == RecordTypes.Flag));
        Assert.Null(history.Last(r => r.Type == RecordTypes.Chunk));
    }

    [Fact]
    public void ADaysBrowsingIsBounded()
    {
        var history = new RecordHistory();
        for (var i = 0; i < 5000; i++)
            history.Visit(Flag(i));
        var back = 0;
        while (history.Go(-1, Any) is { } id)
            Assert.Equal(Flag(4999 - ++back), id);
        Assert.Equal(999, back);
    }
}
