using System.Globalization;
using HBHT.Core.Combat;

namespace HBHT.Rom.Tests;

/// <summary>
/// The five scripted fights under Camera: Enhanced with the original turns, drawn from the recording one action after another
/// (docs/systems/battle-camera.md, sections 13 and 15), every plan searched at once: what the player sees (<see cref="Watched"/>) with
/// today's known misses pinned by name, and the original turns' measures (<see cref="CameraMeasures"/>) no worse than they stand.
/// </summary>
public sealed partial class StartEarlyTests
{
    private static readonly Dictionary<string, PlannerMeasure> OriginalFights = [];

    /// <summary>A scripted fight played under the original turns, measured once and shared by the tests that read it.</summary>
    private PlannerMeasure OriginalTurnsFight(string name)
    {
        lock (OriginalFights)
        {
            if (OriginalFights.TryGetValue(name, out var had))
                return had;
        }
        OriginalTurnsHere.Value = true;
        try
        {
            var m = MeasurePlanner(name);
            lock (OriginalFights)
                return OriginalFights.TryAdd(name, m) ? m : OriginalFights[name];
        }
        finally
        {
            OriginalTurnsHere.Value = false;
        }
    }

    /// <summary>The five fights under the original turns, played side by side.</summary>
    private Dictionary<string, PlannerMeasure> OriginalTurnsFights()
    {
        var names = ScriptedFights;
        var got = new PlannerMeasure[names.Length];
        Parallel.For(0, names.Length, i => got[i] = OriginalTurnsFight(names[i]));
        return names.Zip(got).ToDictionary(p => p.First, p => p.Second);
    }

    /// <summary>
    /// The original turns' measures over the five fights under the original turns, for a slice that moves them to assert against in a line
    /// ("the median lag fell"): the lags, walks and waits of all five together.
    /// </summary>
    private CameraMeasures.Totals OriginalTurnsMeasures() => CameraMeasures.Over(OriginalTurnsFights().Values.Select(m => m.Measures!));

    /// <summary>
    /// What the player sees under the original turns (section 13's <see cref="Watched"/>: every result seen as it strikes, never at rest a
    /// second while watching, the caps between cuts, the eye above ground, the last blow watched, the bridges and arrivals in the limits),
    /// and a turn opening on its own shot, over the five fights. Today's misses are pinned (section 16): the cuts while watching and the
    /// reversals, counted by fight; no other miss is known.
    /// </summary>
    [Fact]
    public void TheOriginalTurnsAreWatchedInTheScriptedFights()
    {
        var fights = OriginalTurnsFights();
        var output = TestContext.Current.TestOutputHelper;
        // The misses known (section 16), each by the fight and the start of what Watched says. Slice 33 mended the class bandits
        // split's aim at 21.9 u/s² at 16648 (and 22.7 at 18690 before slice 34) was of, a soft landing's tail summed with the take's own
        // aim easing in: drawn one after another, the tail ends before the take's aim and pitch stir (CameraTake.Stirs).
        var known = Array.Empty<(string Fight, string Starts, string Has)>();
        var expected = new Dictionary<string, (int Cuts, int Reversals)>
        {
            // Slice 34 (section 2's reading of the wait): wolves 5 to 4 and bandits split 3 to 2, reversals that were moves into a wait's own take.
            // Slice 33 (rule 22 (and the withdrawn rule of arriving early), a take left as its hold ends): wolves 4 to 3 (1416), bandits 2 to 1 (1376), wolves split 3 to 2
            // (5278), each a first take's slow move run long and then left the other way, now left sooner; bandits split 2 to 3, 10265
            // added, the same kind (take 1's push run 51° and left at 10256, its hold's end, for a take turning back, priced against the
            // move left).
            // Slice 26 (rules 23 and 24, a walk followed, and a turn back on the move left dearer drawn one after another,
            // ChainAgainstFromApart 40): wolves 3 to 2, a first take's slow move left the other way now kept going; at 20 a reserve's walk
            // on (bandits 15840) and the aim's ridden pan (bandits split 5257) would each have added one.
            ["wolves"] = (0, 2), ["bandits"] = (1, 1), ["rats"] = (1, 0), ["wolves split"] = (0, 2), ["bandits split"] = (0, 3),
        };
        var misses = new List<string>();
        foreach (var (name, m) in fights)
        {
            output?.WriteLine($"{name}: {m}");
            output?.WriteLine($"{name}: {m.Watch()}; {m.Arrivals()}");
            output?.WriteLine($"{name}: {m.Measures!.Lags.Count} lags; {CameraMeasures.Over([m.Measures])}");
            var found = new List<string>();
            Watched(name, m, (ok, why) => { if (!ok) found.Add(why); });
            foreach (var why in found)
            {
                if (!known.Any(k => k.Fight == name && why.StartsWith(k.Starts, StringComparison.Ordinal) && why.Contains(k.Has, StringComparison.Ordinal)))
                    misses.Add(why);
            }
            foreach (var (fight, starts, _) in known.Where(k => k.Fight == name))
            {
                if (!found.Any(w => w.StartsWith(starts, StringComparison.Ordinal)))
                    misses.Add($"{fight}: the known miss \"{starts}\" is gone: unpin it");
            }
            var e = expected[name];
            if (e.Cuts != m.CutsWatching || e.Reversals != m.Reversals)
                misses.Add($"{name}: cuts while watching {m.CutsWatching}, reversals {m.Reversals}, expected {e}: {string.Join("; ", m.CutNotes)}; {string.Join("; ", m.ReversalNotes)}");
            // A turn opening on its own shot (rule 17): the character seen, the nearest enemy within 15 framed.
            var opened = (m.Opened.Count(o => !o.Seen), m.Opened.Count(o => o.NearestNear && !o.NearestFramed));
            if (opened != (0, 0))
                misses.Add($"{name}: openings unseen, nearest unframed {opened}: {string.Join("; ", m.Opened.Where(o => !o.Seen || o.NearestNear && !o.NearestFramed))}");
        }
        Assert.True(misses.Count == 0, string.Join("\n", misses));
    }

    /// <summary>
    /// The original turns' measures over the five fights under the original turns, no worse than they stand on Dec 7 (section 15). The
    /// slices that move them (33 the beginnings, 26 the walks, 34 the wait) tighten these to what they reach.
    /// </summary>
    [Fact]
    public void TheOriginalTurnsMeasuresStandWhereTheyStood()
    {
        var t = OriginalTurnsMeasures();
        TestContext.Current.TestOutputHelper?.WriteLine(t.ToString());
        foreach (var line in t.Lines())
            TestContext.Current.TestOutputHelper?.WriteLine(line);
        // Dec 7, slice 32 (every plan searched at once): enemy actions 25, lag median 10, 90th 108, worst 174, 12 already there, the actor
        // in frame 0.92 of its span; walks of MomentWalk or more 77 (the reserves walking on among them), the walker in frame 0.91, on
        // the first tick 53, the stop on the last 76; walks of a unit up to MomentWalk 44, none with a moment (rule 24); waits 74, the eye
        // closing on the body over 18% in 5, at most 33%. Slice 34 (section 2's reading of the wait: the wait keeps its shot, no take of its own): waits moved
        // 8 to 2, neither closing; over 18% 5 to 2, at most 20%, both the rats' last take's own running push; the worst lag 174 to 162
        // and the actor in frame 0.93, the chain no longer spending a take on each wait. Slice 33 (rule 22 (and the withdrawn rule of arriving early): a take due as its
        // first action begins drawing, left as its hold ends): the enemy lag's median 10 to 0, worst 162 to 154, already there 12 to 13,
        // the actor in frame 0.93 to 0.967, walkers in frame on their first tick 53 to 56; no stretch waited in a finished action's take
        // with another still to come (2 before, 45 ticks; on the three tapes 7, 740 ticks). Slice 26 (rules 23 and 24: a walk of
        // MomentWalk or more a subject from its first step, priced out of frame over the whole of it): walkers in frame 0.92 to 0.94, on
        // their first tick 56 to 60, the stop on the last 76; the actor in frame 0.967 to 0.954, the bandits' boss at 10460 (a turn back
        // dearer, the take before kept going, his wind-up 0.68 in frame where it was whole). Slice 35 (rule 25: a result with no line
        // seen toward the struck's face): the 90th percentile 108 to 133, the bandits' boss's two self-casts (bandits 2476, bandits split
        // 3160) reached 39 ticks later (lag 94 to 133) as the camera comes round 59° toward his face from 172° behind, in frame throughout.
        var (median, p90, worst, there, count) = t.EnemyLag;
        Assert.True(count == 25, t.ToString());
        Assert.True(median <= 0 && p90 <= 133 && worst <= 154 && there >= 13, t.ToString());
        Assert.True(t.EnemyInFrame >= 0.95f, t.ToString());
        Assert.True(t.Lingers.Count == 0, string.Join("; ", t.Lingers));
        Assert.True(t.Walks.Count == 77 && t.WalkInFrame >= 0.94f && t.Walks.Count(w => w.FirstInFrame) >= 60 && t.Walks.Count(w => w.LastInFrame) >= 76, t.ToString());
        Assert.True(t.ShortWalksWithMoment == 0, t.ToString());
        Assert.True(t.Waits.Count == 74 && t.Waits.Count(w => w.Moved) <= 2 && t.WaitsClosing(0.18f) <= 2 && t.WaitClosedMost <= 0.21f, t.ToString());
    }
}
