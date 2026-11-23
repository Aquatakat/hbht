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
        /// <summary>Beats of an earlier action striking once a later turn of the player's has opened or its action begun drawing.</summary>
        public List<string> Late { get; } = [];

        /// <summary>Lines for the measure's file: each result not featured, each still stretch, by cause.</summary>
        public List<string> Notes { get; } = [];

        /// <summary>The still stretches of a second or more, ticks, by what held the camera still.</summary>
        public Dictionary<string, int> StillBy { get; } = [];

        public int Watching, AtRest, StillRuns, StillRunTicks, Struck, Featured, HoldTicks, HoldFeatured, WatchCuts, TurnCuts, Widenings, Drawn;

        /// <summary>Results struck soon after another action's somewhere else (the user's 7587 and 10259), and of those, featured as they struck and through their hold.</summary>
        public int Across, AcrossFeatured, AcrossHoldTicks, AcrossHeld;

        /// <summary>Actions started later for the camera's travel, and the drawn ticks they were delayed in all.</summary>
        public int TravelDelays, TravelDelayed;

        /// <summary>The most a watching shot widened within 2 s, times.</summary>
        public float MostWidening;

        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"{Drawn} drawn ticks; watching {Watching}, at rest {100f * AtRest / Math.Max(1, Watching):F0}%, still a second or more {StillRunTicks / 60f:F1} s " +
            $"in {StillRuns} ({string.Join(", ", StillBy.Select(k => $"{k.Key} {k.Value / 60f:F1} s"))}); results featured as they struck {Featured} of {Struck}, " +
            $"through their hold {100f * HoldFeatured / Math.Max(1, HoldTicks):F0}%; across the field {AcrossFeatured} of {Across}, held " +
            $"{100f * AcrossHeld / Math.Max(1, AcrossHoldTicks):F0}%; cuts while watching {WatchCuts}, as a turn opened {TurnCuts}; widenings past 1.5x " +
            $"in 2 s while watching {Widenings} (most {MostWidening:F2}x); delayed for travel {TravelDelays} actions, {TravelDelayed / 60f:F1} s; " +
            $"beats struck late {Late.Count}");
    }

    /// <summary>
    /// Measures the watch through a battle: the share of watching ticks the camera is at rest (the shot drawn moving under 0.3 units a
    /// second and turning under 2 degrees a second), and its still stretches by cause; each result featured as it strikes (its subject within the middle 0.6 of the half-width,
    /// on the screen, and the shot no farther than 1.6 times a shot of it alone), and for how much of its outcome hold; cuts while watching
    /// against cuts as a turn opens; the view widening 1.5 times within 2 s while watching; the battle's length in drawn ticks, and the
    /// composer's delays for the camera's travel. <paramref name="tune"/> changes the director's numbers from the battle's start.
    /// </summary>
    private WatchMeasure Measure(Func<Action<Run>, Action<Run>, Run> play, Func<CameraTuning, CameraTuning>? tune = null)
    {
        var m = new WatchMeasure();
        var still = 0;
        var stillWhy = new Dictionary<string, int>();
        var holds = new List<(ShotSubject Subject, int Until, bool Across)>();
        var distances = new Queue<(int D, float Distance)>();
        var lastWiden = int.MinValue / 2;
        var wasLive = false;
        var liveSince = int.MinValue;
        var players = new List<DrawnAction>();
        (FramedBeat Beat, int D)? lastStrike = null;
        BattleComposer? composed = null;
        Shot? last = null;
        var run = play(Dwelling, r =>
        {
            var director = r.Drawing.Director;
            if (tune is not null)
                r.Battle.CombatCamera.Tuning = tune(r.Battle.CombatCamera.Tuning);
            r.Watch!.Trace = (f, composer, d, cut) =>
            {
                composed = composer;
                var cam = director.Camera;
                if (cam.Motion is not { } motion)
                    return;
                var shot = motion.Current;
                var t = director.Tuning;
                var lens = t.Lens;
                var live = composer.Live is not null;
                if (composer.Live is { } turn && !players.Contains(turn))
                    players.Add(turn);
                if (live && !wasLive)
                    liveSince = d;
                wasLive = live;
                var watching = !live && !r.Battle.Over;
                var previous = last;
                last = shot;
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
                    // By the shot drawn, tick to tick: a camera carried along an AI's walk rail moves though its own speeds are nought.
                    var rest = previous is { } was && (shot.Aim - was.Aim).Length() * 60 < 0.3f
                        && MathF.Abs(Shot.Wrap(shot.Yaw - was.Yaw)) * 60 * 180 / MathF.PI < 2;
                    if (rest)
                    {
                        m.AtRest++;
                        still++;
                        var why = !cam.Watching ? "no drift"
                            : cam.DriftBlocked ? "drift blocked"
                            : MathF.Abs(cam.DriftAngle) >= ShotFinder.Rad(t.WatchMost) - 0.02f ? "drift at its most"
                            : cam.Holding ? "outcome hold"
                            : "other";
                        stillWhy[why] = stillWhy.GetValueOrDefault(why) + 1;
                        if (still == 60)
                            m.Notes.Add(string.Create(CultureInfo.InvariantCulture, $"still from {d - 60}: {why}, framed {director.Framed}, stop {director.Stop?.Kind}, " +
                                $"drift {cam.DriftRate * 180 / MathF.PI:F1} deg/s at {cam.DriftAngle * 180 / MathF.PI:F0}, kind {cam.Kind}, pitch {shot.Pitch * 180 / MathF.PI:F0}"));
                    }
                    else
                    {
                        EndStill();
                    }
                    // A cut isn't a widening: the window starts again from the shot cut to.
                    if (cut)
                        distances.Clear();
                    distances.Enqueue((d, shot.Distance));
                    while (distances.Peek().D < d - 120)
                        distances.Dequeue();
                    var widening = shot.Distance / distances.Min(x => x.Distance);
                    m.MostWidening = MathF.Max(m.MostWidening, widening);
                    if (d - lastWiden > 120 && widening > 1.5f)
                    {
                        (m.Widenings, lastWiden) = (m.Widenings + 1, d);
                        m.Notes.Add(string.Create(CultureInfo.InvariantCulture, $"widened {widening:F2}x by {d}: framed {director.Framed}, stop " +
                            $"{director.Stop?.Kind} of {string.Join("/", director.Stop?.Names ?? [])}, rise {director.Rise:F2}, travelling {director.Travelling}"));
                    }
                }
                else
                {
                    distances.Clear();
                    EndStill();
                }
                foreach (var p in composer.PlayingNow())
                {
                    if (p.Tick != p.Beat.From)
                        continue;
                    // A beat of an earlier action striking once a later turn of the player's has opened, or its action begun drawing
                    // (the user's 11745).
                    if (players.FirstOrDefault(a => a.Index > p.Beat.Action.Index && (a == composer.Live || a.Start <= d)) is { } later)
                    {
                        m.Late.Add($"{p.Beat.Kind} of action {p.Beat.Action.Index} ({p.Beat.Action.Current?.Sheet.Name}) on {p.Beat.Subject.Sheet.Name}, " +
                            $"{p.Beat.From - p.Beat.Action.First} ticks after its first, in action {later.Index}'s " +
                            (later == composer.Live ? $"turn opened {d - liveSince} before" : $"drawing begun {d - later.Start} before"));
                        if (composer.Live is not null)
                            continue;
                    }
                    if (composer.Live is not null)
                        continue;
                    m.Struck++;
                    var subject = BeatShots.Subject(p);
                    List<ShotSubject> alone = p.Source is { } src && p.Beat.Source is { } who
                        ? [subject, new ShotSubject(src, who.Body.ScaledRadius)] : [subject];
                    var single = director.Framing.Find(alone, shot.Yaw, null);
                    var featured = Central(shot, subject.At, lens) && (single is null || shot.Distance <= 1.6f * single.Value.Distance);
                    if (featured)
                        m.Featured++;
                    else
                        m.Notes.Add(string.Create(CultureInfo.InvariantCulture, $"not featured at {d}: {p.Beat.Kind} on {p.Beat.Subject.Sheet.Name}, " +
                            $"distance {shot.Distance:F1} (alone {single?.Distance:F1}), on screen {ShotFraming.OnScreen(shot, subject.At, lens)}, framed {director.Framed}"));
                    // Struck within 2 s of another action's result that doesn't share its stop: the cases of the user's 7587 and 10259.
                    var across = lastStrike is { } prior && prior.Beat.Beat.Action != p.Beat.Action && d - prior.D <= 120
                        && !BeatShots.SharesStop(prior.Beat, p, t);
                    if (across)
                    {
                        m.Across++;
                        if (featured)
                            m.AcrossFeatured++;
                    }
                    lastStrike = (p, d);
                    holds.Add((subject, d + composer.Pacing.OutcomeHold, across));
                }
                holds.RemoveAll(h => h.Until < d);
                foreach (var (s, _, across) in holds)
                {
                    m.HoldTicks++;
                    var held = Central(shot, s.At, lens);
                    if (held)
                        m.HoldFeatured++;
                    if (across)
                        (m.AcrossHoldTicks, m.AcrossHeld) = (m.AcrossHoldTicks + 1, m.AcrossHeld + (held ? 1 : 0));
                }
            };
        });
        EndStill();
        m.Drawn = run.Drawn;
        if (composed is { } c)
            (m.TravelDelays, m.TravelDelayed) = (c.TravelDelays, c.TravelDelayed);
        return m;

        void EndStill()
        {
            if (still >= 60)
            {
                (m.StillRuns, m.StillRunTicks) = (m.StillRuns + 1, m.StillRunTicks + still);
                var why = stillWhy.MaxBy(k => k.Value).Key;
                m.StillBy[why] = m.StillBy.GetValueOrDefault(why) + still;
            }
            still = 0;
            stillWhy.Clear();
        }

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
        var file = Environment.GetEnvironmentVariable("HBHT_WATCH_OUT");
        // Each battle with the cuts it made while watching before the watch's stops (Nov 22).
        foreach (var (name, play, cutsBefore) in new (string, Func<Action<Run>, Action<Run>, Run>, int)[]
        {
            ("wolves", (p, b) => Wolves(p, b), 0),
            ("bandits", (p, b) => Bandits(p, b), 11),
            ("rats", (p, b) => Play(host => Plain(Set, host), CombatTurns.StartEarly, p, begun: b), 6),
        })
        {
            var m = Measure(play);
            output?.WriteLine($"{name}: {m}");
            foreach (var late in m.Late)
                output?.WriteLine("  late: " + late);
            // HBHT_WATCH_OUT names a file the measures are added to, for comparing tunings, with the battle measured again without the
            // composer's spacing for the camera's travel, for its cost.
            if (file is { Length: > 0 })
            {
                var spaced = Measure(play, t => t with { TravelMost = 0 });
                File.AppendAllLines(file, [$"{name}: {m}", .. m.Late.Select(l => "  late: " + l), .. m.Notes.Select(l => "  " + l),
                    $"  without travel's spacing: {spaced}"]);
            }
            Assert.True(m.Struck > 0);
            // Before the watch (Nov 22): at rest on 83%, 64% and 76% of watching ticks (wolves, bandits, rats), by the camera's own speeds;
            // after the drift, 30%, 22%, 36%. With the stops, by the shot drawn (which counts a camera carried along a walk's rail as
            // moving), 5%, 5% and 6%, and no still stretch of a second.
            Assert.True(m.AtRest <= 0.1f * m.Watching, $"at rest on {m.AtRest} of {m.Watching} watching ticks");
            Assert.True(m.StillRunTicks <= 60, $"still for a second or more {m.StillRunTicks} ticks");
            // Results featured as they strike: before the watch 8 of 11, 16 of 24, 6 of 7; after the drift 11 of 13, 20 of 26, 7 of 8; with
            // the stops 12 of 12, 26 of 29, 8 of 9, the rest a spell's or a pack's stop holding bodies wider apart than one result's shot.
            Assert.True(m.Featured >= 0.85f * m.Struck, $"featured {m.Featured} of {m.Struck}: {string.Join("; ", m.Notes)}");
            Assert.True(m.HoldFeatured >= 0.95f * m.HoldTicks, $"featured through the hold on {m.HoldFeatured} of {m.HoldTicks} ticks");
            // A result soon after another's across the field (the user's 7587 and 10259) is featured as it strikes and through its hold.
            // The composer now spaces such results by the camera's travel, so the dwelling player's battles have none left to show.
            Assert.True(m.AcrossFeatured == m.Across && m.AcrossHeld >= 0.9f * m.AcrossHoldTicks,
                $"across the field {m.AcrossFeatured} of {m.Across}, held {m.AcrossHeld} of {m.AcrossHoldTicks}");
            Assert.True(m.WatchCuts <= cutsBefore, $"{m.WatchCuts} cuts while watching, {cutsBefore} before");
            // Widening past 1.5 times within 2 s: a few, each a stop wider than the shot before it (walkers where they are and where they
            // end, a spell at several targets) or the enhanced camera's own shot between stops; the travel's rise alone stays under 1.3.
            Assert.True(m.Widenings <= 4, $"{m.Widenings} widenings: {string.Join("; ", m.Notes)}");
            Assert.True(m.Late.Count == 0, string.Join("; ", m.Late));
        }
    }
}
