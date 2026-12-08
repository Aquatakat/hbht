using System.Globalization;
using HBHT.Core.Combat;

namespace HBHT.Rom.Tests;

/// <summary>
/// The five scripted fights under Camera: Enhanced with the original turns, drawn from the recording one action after another
/// (docs/systems/battle-camera.md, sections 13 and 15), every plan searched at once: what the player sees (<see cref="Watched"/>) with
/// today's known misses pinned by name, and rules 22 to 26's measures (<see cref="CameraMeasures"/>) no worse than they stand.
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
    /// Rules 22 to 26's measures over the five fights under the original turns, for a slice that moves them to assert against in a line
    /// ("the median lag fell"): the lags, walks and waits of all five together.
    /// </summary>
    private CameraMeasures.Totals OriginalTurnsMeasures() => CameraMeasures.Over(OriginalTurnsFights().Values.Select(m => m.Measures!));

    /// <summary>
    /// What the player sees under the original turns (section 13's <see cref="Watched"/>: every result seen as it strikes, never at rest a
    /// second while watching, the caps between cuts, the eye above ground, the last blow watched, the bridges and arrivals in the limits),
    /// and a turn opening on its own shot, over the five fights. Today's misses are pinned by name (section 16): bandits split's aim at
    /// 21.9 u/s² at 16648; and the cuts while watching and the reversals, counted by fight.
    /// </summary>
    [Fact]
    public void TheOriginalTurnsAreWatchedInTheScriptedFights()
    {
        var fights = OriginalTurnsFights();
        var output = TestContext.Current.TestOutputHelper;
        // The misses known (section 16), each by the fight and the start of what Watched says.
        // Slice 34 (rule 26) moved bandits split's pictures: its aim at 22.7 u/s² at 18690 went and one at 21.9 at 16648 came, the
        // sequence begun from the turn's still opening at 16527, by its shape the same summed eases (section 16), which slice 33 mends.
        var known = new (string Fight, string Starts, string Has)[]
        {
            ("bandits split", "bandits split: aim acceleration 21.9", "at 16648"),
        };
        var expected = new Dictionary<string, (int Cuts, int Reversals)>
        {
            // Slice 34 (rule 26): wolves 5 to 4 and bandits split 3 to 2, reversals that were moves into a wait's own take.
            ["wolves"] = (0, 4), ["bandits"] = (1, 2), ["rats"] = (1, 0), ["wolves split"] = (0, 3), ["bandits split"] = (0, 2),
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
    /// Rules 22 to 26's measures over the five fights under the original turns, no worse than they stand on Dec 7 (section 15). The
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
        // the first tick 53, the stop on the last 76; walks of a unit up to MomentWalk 44, none with a moment (rule 25); waits 74, the eye
        // closing on the body over 18% in 5, at most 33%. Slice 34 (rule 26: the wait keeps its shot, no take of its own): waits moved
        // 8 to 2, neither closing; over 18% 5 to 2, at most 20%, both the rats' last take's own running push; the worst lag 174 to 162
        // and the actor in frame 0.93, the chain no longer spending a take on each wait.
        var (median, p90, worst, there, count) = t.EnemyLag;
        Assert.True(count == 25, t.ToString());
        Assert.True(median <= 10 && p90 <= 108 && worst <= 162 && there >= 12, t.ToString());
        Assert.True(t.EnemyInFrame >= 0.92f, t.ToString());
        Assert.True(t.Walks.Count == 77 && t.WalkInFrame >= 0.90f && t.Walks.Count(w => w.FirstInFrame) >= 53 && t.Walks.Count(w => w.LastInFrame) >= 76, t.ToString());
        Assert.True(t.ShortWalksWithMoment == 0, t.ToString());
        Assert.True(t.Waits.Count == 74 && t.Waits.Count(w => w.Moved) <= 2 && t.WaitsClosing(0.18f) <= 2 && t.WaitClosedMost <= 0.21f, t.ToString());
    }
}
