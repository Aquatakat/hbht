using HBHT.Core.Actors;
using HBHT.Plugins;

namespace HBHT.Core.Tests;

/// <summary>What's on a face as things go, and when it blinks (docs/formats/actors.md#expressions).</summary>
public sealed class ExpressionTests
{
    private static readonly RecordId Smile = RecordId.Parse("hbht:expression/smile"), Angry = RecordId.Parse("hbht:expression/angry");

    [Fact]
    public void OneEasesIntoTheNextAndNoneIsAsItWas()
    {
        ExpressionCue[] cues = [new(10, 20, Smile, 1), new(40, 20, Angry, 0.5f), new(80, 10, null, 1)];
        Assert.Null(ExpressionCues.At(cues, 10));
        Assert.InRange(ExpressionCues.At(cues, 12)!.Of(Smile), 0.001f, 0.1f);
        Assert.Equal(0.5f, ExpressionCues.At(cues, 20)!.Of(Smile), 0.001f);
        // One that's come to is the same each tick, so that nothing's worked out again for it.
        Assert.Same(ExpressionCues.At(cues, 30), ExpressionCues.At(cues, 39));
        Assert.Equal(1, ExpressionCues.At(cues, 35)!.Of(Smile));
        var between = ExpressionCues.At(cues, 50)!;
        Assert.Equal((0.5f, 0.25f), (between.Of(Smile), between.Of(Angry)));
        Assert.Equal((0, 0.5f), (ExpressionCues.At(cues, 60)!.Of(Smile), ExpressionCues.At(cues, 60)!.Of(Angry)));
        Assert.Equal(0.25f, ExpressionCues.At(cues, 85)!.Of(Angry), 0.001f);
        Assert.Null(ExpressionCues.At(cues, 90));
    }

    /// <summary>Told as it goes, what has been forgotten makes no difference, and one that's told again goes on.</summary>
    [Fact]
    public void ToldAsItGoesItsAsTheTicksHaveIt()
    {
        ExpressionCue[] cues = [new(3, 15, Smile, 1), new(9, 15, Angry, 0.5f), new(60, 10, null, 1)];
        var shown = new FaceShown();
        for (var tick = 0; tick < 90; tick++)
        {
            foreach (var cue in cues.Where(c => c.Tick == tick || c.Tick == tick - 4 && tick > 20))
                shown.Tell(cue.Expression, cue.Strength, cue.Ticks);
            if (tick == 30)
                shown.Tell(Angry, 0.5f, 15);
            shown.Step();
            var wanted = ExpressionCues.At(cues, tick);
            Assert.Equal(wanted is null, shown.Now is null);
            Assert.Equal(wanted?.Of(Smile) ?? 0, shown.Now?.Of(Smile) ?? 0, 0.0001f);
            Assert.Equal(wanted?.Of(Angry) ?? 0, shown.Now?.Of(Angry) ?? 0, 0.0001f);
        }
    }

    [Fact]
    public void NoTwoBlinkTogetherAndNoneInTime()
    {
        var starts = new List<List<int>>();
        for (var n = 0; n < 8; n++)
        {
            var seed = Blinking.SeedOf(n);
            var shut = Enumerable.Range(0, 36_000).Select(t => Blinking.At(seed, t)).ToList();
            Assert.All(shut, s => Assert.InRange(s, 0, 1));
            var its = Enumerable.Range(1, shut.Count - 1).Where(t => shut[t] > 0 && shut[t - 1] == 0).ToList();
            // Ten minutes of it: about one every four seconds, each shut for a moment, and never at a steady beat.
            Assert.InRange(its.Count, 140, 160);
            Assert.All(its.SkipLast(1), t => Assert.Contains(1f, shut.Skip(t).Take(12)));
            var gaps = its.Zip(its.Skip(1), (a, b) => b - a).ToList();
            Assert.InRange(gaps.Min(), 13, 80);
            Assert.InRange(gaps.Max(), 350, 480);
            starts.Add(its);
            // The same on a tick whenever it's asked, and before the first too.
            Assert.Equal(shut[777], Blinking.At(seed, 777));
            Assert.InRange(Blinking.At(seed, -50), 0, 1);
        }
        for (var a = 0; a < starts.Count; a++)
        {
            for (var b = a + 1; b < starts.Count; b++)
                Assert.InRange(starts[a].Count(t => starts[b].Any(o => Math.Abs(o - t) < 4)), 0, 15);
        }
        Assert.NotEqual(Blinking.SeedOf("ana 0"), Blinking.SeedOf("ana 1"));
    }
}
