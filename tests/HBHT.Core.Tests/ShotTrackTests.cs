using System.Numerics;
using HBHT.Core.Cinematics;

namespace HBHT.Core.Tests;

/// <summary>What a composed shot's keys come to between them (docs/systems/cinematics.md#composed-shots).</summary>
public sealed class ShotTrackTests
{
    private static TrackKey Key(int tick, float x, bool cut = false, bool steady = false) => new(tick, new Vector3(x, 0, 0), cut, steady);

    [Fact]
    public void ItGoesThroughEveryKeyFromRestToRest()
    {
        var track = new ShotTrack([Key(10, 0), Key(40, 3), Key(100, 5), Key(130, 5)]);
        Assert.Equal([0, 0, 3, 5, 5, 5], new[] { -5, 10, 40, 100, 130, 500 }.Select(t => track.At(t).X));
        // It sets off gently, and never goes back or past what it's to come to.
        Assert.True(track.At(11).X < track.At(25).X - track.At(24).X);
        Assert.All(Enumerable.Range(10, 119), t => Assert.True(track.At(t + 1).X >= track.At(t).X - 1e-5f && track.At(t).X <= 5.00001f));
        // And at the key between it isn't stopped.
        Assert.True(track.At(41).X - track.At(39).X > 0.05f);
    }

    [Fact]
    public void ASteadyKeyIsComeToInAStraightLine()
    {
        var track = new ShotTrack([Key(0, 0), Key(10, 5, steady: true), Key(20, 5)]);
        Assert.All(Enumerable.Range(0, 11), t => Assert.Equal(t * 0.5f, track.At(t).X, 1e-5f));
    }

    [Fact]
    public void ACutIsThereAtOnceAndNothingLeadsUpToIt()
    {
        var track = new ShotTrack([Key(0, 1), Key(50, 9, cut: true), Key(100, 11)]);
        Assert.Equal([1, 1, 9], new[] { 0, 49, 50 }.Select(t => track.At(t).X));
        Assert.InRange(track.At(75).X, 9.5f, 10.5f);
    }

    [Fact]
    public void WhatACutSaysNothingOfStaysAndGoesOnFromThere()
    {
        var track = new ShotTrack([Key(0, 1), Key(100, 3)], cuts: [50]);
        Assert.Equal([1, 1, 1, 3], new[] { 0, 49, 50, 100 }.Select(t => track.At(t).X));
        Assert.Equal(2, track.At(75).X, 1e-4f);
    }

    [Fact]
    public void AKeyThatMovesIsWhereItIsOnTheTick()
    {
        var track = new ShotTrack([new TrackKey(0, t => new Vector3(t, 0, 0)), Key(100, 0)]);
        Assert.Equal((-7, 0), (track.At(-7).X, track.At(100).X));
        Assert.Equal(25, track.At(50).X, 1e-4f);
    }
}
