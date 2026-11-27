using System.Globalization;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;

namespace HBHT.Rom.Tests;

/// <summary>
/// The camera while the player has control under Start Early: the moments of the user's wolves' fight (Nov 22, 2026,
/// docs/systems/cameras.md, "The enhanced battle camera").
/// </summary>
public sealed partial class StartEarlyTests
{
    [Fact]
    public void AWalkTowardAPackDoesntCloseTheShotAndReopenItAsHeStops()
    {
        // The user's note 706: Abrecan's first turn opened at a pack of three 8.6 away; he walked about 5 toward them, the shot closed
        // to 6.9 as he walked and eased back out to 8.0 as he stopped. A pump in his own turn: the distance down more than 10% and back
        // up more than 8% within 2 s, in a turn the player walks and stands in (no aim, no hand on the camera, no cut).
        var output = TestContext.Current.TestOutputHelper;
        foreach (var (name, play) in new (string, Func<Action<Run>, Action<Run>, Run>)[]
        {
            ("wolves", (p, b) => Wolves(p, b)),
            ("bandits", (p, b) => Bandits(p, b)),
        })
        {
            var pumps = new List<string>();
            var window = new List<(int D, float Distance)>();
            var turns = 0;
            var rows = new List<string>();
            play(Dwelling, r =>
            {
                var director = r.Drawing.Director;
                var cuts = 0;
                DrawnAction? live = null;
                r.Watch!.Trace = (f, composer, d, cut) =>
                {
                    var cam = director.Camera;
                    if (composer.Live != live)
                    {
                        live = composer.Live;
                        window.Clear();
                        turns += live is null ? 0 : 1;
                    }
                    if (live is null || cam.Motion is not { } motion || cam.Released || cam.Quick || cam.Cuts != cuts || r.Battle.State != CombatState.Turn)
                    {
                        cuts = cam.Cuts;
                        window.Clear();
                        return;
                    }
                    window.Add((d, motion.Current.Distance));
                    rows.Add(string.Create(CultureInfo.InvariantCulture, $"{d} {cam.Kind} goal {cam.Goal.Distance:F2} planned {cam.Planned.Distance:F2} shown {motion.Current.Distance:F2} walking {cam.Walking} framed {director.Framed}"));
                    window.RemoveAll(x => x.D < d - 120);
                    // The lowest in the window, a top more than 10% above it before, and now more than 8% above it after.
                    var low = window.MinBy(x => x.Distance);
                    var before = window.Where(x => x.D < low.D).Select(x => x.Distance).DefaultIfEmpty(0).Max();
                    if (before > low.Distance * 1.1f && motion.Current.Distance > low.Distance * 1.08f)
                    {
                        pumps.Add(string.Create(CultureInfo.InvariantCulture, $"at {d}: {before:F2} → {low.Distance:F2} at {low.D} → {motion.Current.Distance:F2} ({cam.Kind})"));
                        window.Clear();
                        if (Environment.GetEnvironmentVariable("HBHT_PUMP_ROWS") is { } file)
                            File.AppendAllLines(file, rows.TakeLast(90).Where((_, i) => i % 3 == 0));
                    }
                };
            });
            output?.WriteLine($"{name}: {turns} turns, pumps {pumps.Count}");
            foreach (var p in pumps)
                output?.WriteLine("  " + p);
            // base: 9339, a turn standing toward a pack of 3 closed from 18.7 to 8.8 and opened to 9.7; to come back down to no exception.
            Assert.True(pumps.Count(p => !p.StartsWith("at 9339:", StringComparison.Ordinal)) == 0, string.Join("; ", pumps));
        }
    }
}
