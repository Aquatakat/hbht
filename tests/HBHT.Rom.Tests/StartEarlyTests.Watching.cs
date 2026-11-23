using System.Globalization;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

/// <summary>
/// How Start Early's director films what the player only watches (docs/systems/cameras.md, "The watch"): measured over the wolves'
/// fight, the user's recording of Nov 22, 2026, and the other Start Early battles, played by the dwelling player.
/// </summary>
public sealed partial class StartEarlyTests
{
    /// <summary>The user's fight of Nov 22: four Wolves against story save A's party in arena 3, under Start Early.</summary>
    private Run Wolves(Action<Run> player, Action<Run>? begun = null)
    {
        PartyEnemy Wolf() => new(RecordId.Hex(RecordTypes.Entity, 0x0279), 1, 1);
        return Play(host => InArena(Set, 3, [Wolf(), Wolf(), Wolf(), Wolf()], host), CombatTurns.StartEarly, player, begun: begun);
    }

    /// <summary>What the watch is measured by over one battle.</summary>
    private sealed class WatchMeasure
    {
        public List<string> Late { get; } = [];

        public int Watching, AtRest, StillRuns, StillRunTicks, Struck, Featured, HoldTicks, HoldFeatured, WatchCuts, TurnCuts, Widenings, Drawn;

        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"{Drawn} drawn ticks; watching {Watching}, at rest {100f * AtRest / Math.Max(1, Watching):F0}%, still a second or more {StillRunTicks / 60f:F1} s " +
            $"in {StillRuns}; results featured as they struck {Featured} of {Struck}, through their hold {100f * HoldFeatured / Math.Max(1, HoldTicks):F0}%; " +
            $"cuts while watching {WatchCuts}, as a turn opened {TurnCuts}; widenings past 1.5x in 2 s while watching {Widenings}; " +
            $"beats struck in a later player's turn {Late.Count}");
    }

    /// <summary>
    /// Measures the watch through a battle: the share of watching ticks the camera is at rest (under 0.3 units a second and 2 degrees a
    /// second), each result featured as it strikes (its subject within the middle 0.6 of the half-width, on the screen, and the shot no
    /// farther than 1.6 times a shot of it alone), and for how much of its outcome hold; cuts while watching against cuts as a turn
    /// opens; the view widening 1.5 times within 2 s while watching; the battle's length in drawn ticks.
    /// </summary>
    private WatchMeasure Measure(Func<Action<Run>, Action<Run>, Run> play)
    {
        var m = new WatchMeasure();
        var still = 0;
        var holds = new List<(ShotSubject Subject, int Until)>();
        var distances = new Queue<(int D, float Distance)>();
        var lastWiden = int.MinValue;
        var wasLive = false;
        var liveSince = int.MinValue;
        var run = play(Dwelling, r =>
        {
            var director = r.Drawing.Director;
            r.Watch!.Trace = (f, composer, d, cut) =>
            {
                var cam = director.Camera;
                if (cam.Motion is not { } motion)
                    return;
                var shot = motion.Current;
                var lens = director.Tuning.Lens;
                var live = composer.Live is not null;
                if (live && !wasLive)
                    liveSince = d;
                wasLive = live;
                var watching = !live && !r.Battle.Over;
                if (cut)
                {
                    if (d - liveSince <= 2)
                        m.TurnCuts++;
                    else if (watching)
                        m.WatchCuts++;
                }
                if (watching)
                {
                    m.Watching++;
                    var (ys, _, _) = motion.Speeds;
                    var rest = motion.AimSpeed.Length() < 0.3f && MathF.Abs(ys) * 180 / MathF.PI < 2;
                    if (rest)
                    {
                        m.AtRest++;
                        still++;
                    }
                    else
                    {
                        if (still >= 60)
                            (m.StillRuns, m.StillRunTicks) = (m.StillRuns + 1, m.StillRunTicks + still);
                        still = 0;
                    }
                    distances.Enqueue((d, shot.Distance));
                    while (distances.Peek().D < d - 120)
                        distances.Dequeue();
                    if (d - lastWiden > 120 && shot.Distance > 1.5f * distances.Min(x => x.Distance))
                        (m.Widenings, lastWiden) = (m.Widenings + 1, d);
                }
                else
                {
                    distances.Clear();
                    if (still >= 60)
                        (m.StillRuns, m.StillRunTicks) = (m.StillRuns + 1, m.StillRunTicks + still);
                    still = 0;
                }
                foreach (var p in composer.PlayingNow())
                {
                    if (p.Tick != p.Beat.From)
                        continue;
                    // A beat of an earlier action striking once a later turn of the player's has opened (the user's 11745).
                    if (composer.Live is { } open)
                    {
                        if (open.Index > p.Beat.Action.Index)
                            m.Late.Add($"{p.Beat.Kind} of action {p.Beat.Action.Index} ({p.Beat.Action.Current?.Sheet.Name}) on {p.Beat.Subject.Sheet.Name}, " +
                                $"{p.Beat.From - p.Beat.Action.First} ticks after its first, in action {open.Index}'s turn opened {d - liveSince} before");
                        continue;
                    }
                    m.Struck++;
                    var subject = BeatShots.Subject(p);
                    List<ShotSubject> alone = p.Source is { } src && p.Beat.Source is { } who
                        ? [subject, new ShotSubject(src, who.Body.ScaledRadius)] : [subject];
                    var single = director.Framing.Find(alone, shot.Yaw, null);
                    if (Central(shot, subject.At, lens) && (single is null || shot.Distance <= 1.6f * single.Value.Distance))
                        m.Featured++;
                    holds.Add((subject, d + composer.Pacing.OutcomeHold));
                }
                holds.RemoveAll(h => h.Until < d);
                foreach (var (s, _) in holds)
                {
                    m.HoldTicks++;
                    if (Central(shot, s.At, lens))
                        m.HoldFeatured++;
                }
            };
        });
        m.Drawn = run.Drawn;
        return m;

        static bool Central(Shot shot, System.Numerics.Vector3 at, Lens lens)
        {
            var (x, y, depth) = ShotFraming.OnScreen(shot, at, lens);
            return depth > 0 && MathF.Abs(x) <= 0.6f && y >= -1 && y <= 1;
        }
    }

    [Fact]
    public void TheWatchIsMeasuredThroughTheStartEarlyBattles()
    {
        var output = TestContext.Current.TestOutputHelper;
        foreach (var (name, play) in new (string, Func<Action<Run>, Action<Run>, Run>)[]
        {
            ("wolves", (p, b) => Wolves(p, b)),
            ("bandits", (p, b) => Bandits(p, b)),
            ("rats", (p, b) => Play(host => Plain(Set, host), CombatTurns.StartEarly, p, begun: b)),
        })
        {
            var m = Measure(play);
            output?.WriteLine($"{name}: {m}");
            foreach (var late in m.Late)
                output?.WriteLine("  late: " + late);
            Assert.True(m.Struck > 0);
            // Before the watch (Nov 22): at rest on 83%, 64% and 76% of watching ticks (wolves, bandits, rats). The drift keeps it moving.
            Assert.True(m.AtRest <= 0.5f * m.Watching, $"at rest on {m.AtRest} of {m.Watching} watching ticks");
        }
    }
}
