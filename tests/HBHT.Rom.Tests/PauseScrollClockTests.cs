using HBHT.Core;
using HBHT.Core.Actors;
using HBHT.Core.Rng;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>The pause menu's own count of its scroll (<see cref="PauseScroll.Frame"/>) against the scroll's actor, which the view plays by the same cues.</summary>
public sealed class PauseScrollClockTests(Na10Import fixture)
{
    private Na10Import.Loaded Data => fixture.Data;

    [Fact]
    public void TheCoresCountOfTheScrollIsItsActorsHoweverItOpensAndCloses()
    {
        var actor = Data.Set.Get<ActorRecord>(RecordId.Hex(RecordTypes.Actor, 0x0E6B));
        foreach (var (tab, lastTab) in new[] { (0, 2), (1, 2), (2, 2), (0, 1), (1, 1), (0, 0) })
        foreach (var holds in new[] { false, true })
        foreach (var open in new[] { 0, 1, 5, 40, 300 })
        foreach (var closesOn in Enumerable.Range(0, lastTab + 1))
        {
            var how = $"tab {tab} of {lastTab}, holds {holds}, closed on {closesOn} after {open}";
            var scroll = new PauseScroll(tab, holds: holds, lastTab: lastTab);
            var motion = ActorMotion.AsDrawn(Data.Set, actor, new Lcg(1))!;
            var left = -1;
            for (var tick = 0; scroll.Phase != PauseScrollPhase.Closed; tick++)
            {
                Assert.True(tick < 1000, how);
                var cue = scroll.Step();
                if (scroll.StepsScroll)
                    Play(cue);
                Assert.True(motion.Frame == scroll.Frame || !scroll.ShowsMenu, $"{how}: at tick {tick} the actor is at {motion.Frame} and the count at {scroll.Frame}");
                if (scroll.Phase != PauseScrollPhase.Open || left == int.MaxValue || ++left < open)
                    continue;
                left = int.MaxValue;
                Play(scroll.Close(closesOn));
                Assert.Equal(motion.Frame, scroll.Frame);
            }

            void Play(ScrollCue cue)
            {
                if (cue.Join > 0)
                    motion.Join(cue.Request, cue.Join);
                else
                    motion.TickMotion(cue.Request);
            }
        }
    }
}
