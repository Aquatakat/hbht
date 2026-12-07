using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

/// <summary>
/// The original turns drawn from the recording (slice 10): under Camera: Enhanced with the new camera on (<see cref="CameraTuning.Planner"/>
/// 1), a battle of the original turns is run ahead and drawn one action after another, a tick drawn for a tick recorded, so the director
/// films it from a whole timeline. Every frame drawn is the one Camera: Original draws stepped live on that tick, but for what goes by the
/// camera. The scripted players press only in their own turns, never A or Start in another's, where the two settings part by design.
/// </summary>
public sealed partial class StartEarlyTests
{
    [Fact]
    public void TheOriginalTurnsDrawnFromTheRecordingAreDrawnAsLive()
    {
        PartyEnemy Bandit() => new(RecordId.Hex(RecordTypes.Entity, 0x021B), 1, 1);
        var boss = new PartyEnemy(RecordId.Hex(RecordTypes.Entity, 0x021C), 1, 1);
        DrawnAlike(host => Plain(Set, host), Attacking);
        DrawnAlike(host => Plain(Set, host, [Bandit(), Bandit(), Bandit(), boss, Bandit(), Bandit(), Bandit(), Bandit()]), Attacking);
        DrawnAlike(host => InArena(Set, 17, [Spellweaver(), Spellweaver(), Sorceror(), Sorceror()], host), Skipping);
        DrawnAlike(host => InArena(Set, 24, [Skeleton(), Archer(), Skeleton(), Archer()], host), Attacking);
        DrawnAlike(host => InArena(Set, 4, [.. Enumerable.Range(0, 12).Select(_ => Troll())], host), Skipping);
        DrawnAlike(host => InArena(Set, 6, [.. Enumerable.Range(0, 4).Select(_ => Woodsman())], host), Fleeing);
        // The stick read against the original's camera both ways, as Start Early's walks are compared.
        DrawnAlike(host => Plain(Set, host), Walking, hand: false);
    }

    [Fact]
    public void UnderTheOriginalTurnsDrawnFromTheRecordingAInAnAisWalkDrawsItsEnd()
    {
        // A in an AI's walk draws the walk's end at once; the rules keep the whole walk, and what's drawn after it is the recording's.
        var run = Play(host => Plain(Set, host), CombatTurns.Original, Skipping, stopAtWalk: true, begun: NewCamera);
        var drawing = run.Drawing;
        Assert.True(drawing.FromRecording);
        Assert.True(drawing.Walking);
        var was = drawing.Frame.Tick;
        Assert.True(drawing.Press(MenuAction.Accept));
        // The battle was run on till the walk ended in the recording, and is past it.
        var end = was;
        while (drawing.Actions[end + 1].Walking)
            end++;
        Assert.True(end < drawing.Actions.Last);
        // The next frame drawn is the walk's end, the tick after it no longer the walk's.
        drawing.Tick(run.Zone, skyDrawn: false, readInput: null);
        var tick = drawing.Frame.Tick;
        Assert.True(tick > was + 1, $"drawn from {was} to {tick}");
        Assert.True(tick == end || tick == end + 1, $"the walk ends on {end}, drawn {tick}");
        // From the skip on, a drawn tick for a tick recorded: each frame drawn is the next tick of the recording.
        for (var n = 0; n < 200 && !drawing.CaughtUp; n++)
        {
            drawing.Tick(run.Zone, skyDrawn: false, readInput: null);
            Assert.Equal(++tick, drawing.Frame.Tick);
        }
    }

    [Fact]
    public void UnderTheOriginalTurnsDrawnFromTheRecordingStartInAnAisWalkIsTheShortPauses()
    {
        // Start off the player's drawn turn is the session's short pause: the drawing doesn't take it, nor run the battle on.
        var run = Play(host => Plain(Set, host), CombatTurns.Original, Skipping, stopAtWalk: true, begun: NewCamera);
        var drawing = run.Drawing;
        Assert.False(drawing.CaughtUp);
        Assert.True(drawing.PausesShort);
        var (state, last, frame) = (run.Battle.State, drawing.Actions.Last, drawing.Frame);
        Assert.False(drawing.Press(MenuAction.Start));
        Assert.False(drawing.CaughtUp);
        Assert.Equal((state, last), (run.Battle.State, drawing.Actions.Last));
        Assert.Same(frame, drawing.Frame);
    }

    private static void NewCamera(Run run)
    {
        run.Battle.CombatCamera.Style = CameraStyle.Enhanced;
        run.Battle.CombatCamera.Tuning = run.Battle.CombatCamera.Tuning with { Planner = 1 };
    }

    /// <summary>A fight played under Camera: Original stepped live and under Camera: Enhanced drawn from the recording, drawn alike.</summary>
    private (Run Live, Run Drawn) DrawnAlike(Func<ICombatHost, Built> build, Action<Run> player, bool hand = true, Action<Run>? meanwhile = null)
    {
        var live = new List<string>();
        var drawn = new List<string>();
        var a = Play(build, CombatTurns.Original, player, meanwhile: meanwhile, begun: r => r.Each = x => live.Add(Digest(x.Drawing.Frame)));
        var b = Play(build, CombatTurns.Original, player, hand: hand, meanwhile: meanwhile, begun: r =>
        {
            NewCamera(r);
            r.Each = x => drawn.Add(Digest(x.Drawing.Frame));
        });
        Assert.False(a.Drawing.FromRecording);
        Assert.True(b.Drawing.FromRecording);
        Assert.Null(b.Battle.CombatCamera.Enhanced);
        TestContext.Current.TestOutputHelper?.WriteLine($"{live.Count} ticks drawn live, {drawn.Count} from the recording, up to {b.MostAhead} ahead; " +
            $"cuts {b.Drawing.Director.Camera.Cuts}");
        for (var i = 0; i < Math.Min(live.Count, drawn.Count); i++)
        {
            var (x, y) = (live[i].Split(Handed)[0], drawn[i].Split(Handed)[0]);
            if (x != y)
                Assert.Fail($"The drawn frames part at drawn tick {i}:\nlive:     {live[i]}\nrecorded: {drawn[i]}");
        }
        Assert.Equal(live.Count, drawn.Count);
        Assert.True(b.MostAhead > 0, "it never ran ahead");
        Assert.Equal(a.Recorded.Count, b.Recorded.Count);
        Assert.Equal(a.Battle.Outcome, b.Battle.Outcome);
        Assert.Equal(a.Battle.Log, b.Battle.Log);
        return (a, b);
    }

    [Fact]
    public void AInAWalkSkipsOnlyTheDrawingInEverySetting()
    {
        // The rats, the party attacking, A pressed in every walk the drawing shows: the rules play tick for tick as with no press, stepped
        // live, drawn from the recording under the original turns, and under Start Early (the user's ruling, Dec 6: the original's skip,
        // which put the walker at its leg's end even where it would have stuck, is fixed).
        var none = Play(host => Plain(Set, host), CombatTurns.Original, Attacking);
        var live = Play(host => Plain(Set, host), CombatTurns.Original, Attacking, meanwhile: PressingInWalks);
        var drawn = Play(host => Plain(Set, host), CombatTurns.Original, Attacking, meanwhile: PressingInWalks, begun: NewCamera);
        var early = Play(host => Plain(Set, host), CombatTurns.StartEarly, Attacking, meanwhile: PressingInWalks);
        foreach (var (run, name) in new[] { (live, "live"), (drawn, "drawn from the recording"), (early, "Start Early") })
        {
            Assert.True(run.Drawing.Skips > 0, $"{name}: A never skipped a walk");
            for (var i = 0; i < Math.Min(none.Recorded.Count, run.Recorded.Count); i++)
            {
                if (none.Recorded[i].Split(Handed)[0] != run.Recorded[i].Split(Handed)[0])
                    Assert.Fail($"{name}: the rules part at tick {i}:\nno press: {none.Recorded[i]}\npressed:  {run.Recorded[i]}");
            }
            Assert.Equal(none.Recorded.Count, run.Recorded.Count);
            Assert.Equal(none.Battle.Log, run.Battle.Log);
            TestContext.Current.TestOutputHelper?.WriteLine($"{name}: {run.Drawing.Skips} walks skipped, drawn in {run.Drawn} ticks against {none.Drawn}");
        }
        Assert.True(live.Drawn < none.Drawn);
    }

    [Fact]
    public void AWalkSkippedLiveAndFromTheRecordingIsDrawnAlike()
    {
        // The same skip both ways: the original turns stepped live and drawn from the recording, A in every walk, drawn frame for frame
        // the same but for the camera.
        var (live, drawn) = DrawnAlike(host => Plain(Set, host), Attacking, meanwhile: PressingInWalks);
        Assert.True(live.Drawing.Skips > 0 && live.Drawing.Skips == drawn.Drawing.Skips, $"skipped {live.Drawing.Skips} live, {drawn.Drawing.Skips} drawn");
    }

    /// <summary>A whenever the drawing shows a walk, while the battle doesn't wait on the player.</summary>
    private static void PressingInWalks(Run run)
    {
        if (run.Drawing.Walking)
            run.Drawing.Press(MenuAction.Accept);
    }
}
