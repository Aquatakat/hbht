using HBHT.Plugins;

namespace HBHT.Editor.Tests;

public sealed class RecordHistoryTests
{
    [Fact]
    public void BackAndForwardGoOverTheRecordsGoneTo()
    {
        var history = new RecordHistory();
        Assert.Null(history.Go(-1));
        Assert.Null(history.Current);
        foreach (var flag in new[] { 1, 2, 2, 3 })
            history.Visit(Flag(flag));
        Assert.Equal((true, false), (history.CanGoBack, history.CanGoForward));
        Assert.Equal(Flag(3), history.Current);
        Assert.Equal(Flag(2), history.Go(-1));
        Assert.Equal(Flag(2), history.Current);
        Assert.Equal(Flag(1), history.Go(-1));
        Assert.Null(history.Go(-1));
        Assert.Equal(Flag(2), history.Go(1));
        // The one that's current is no visit, so what's ahead stays; another is.
        history.Visit(Flag(2));
        Assert.True(history.CanGoForward);
        history.Visit(Flag(4));
        Assert.Null(history.Go(1));
        Assert.Equal(Flag(2), history.Go(-1));
        history.Clear();
        Assert.Equal((false, false), (history.CanGoBack, history.CanGoForward));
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
        while (history.Go(-1) is { } id)
            Assert.Equal(Flag(4999 - ++back), id);
        Assert.Equal(999, back);
    }
}
