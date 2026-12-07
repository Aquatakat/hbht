using System.Globalization;
using System.Text.RegularExpressions;
using HBHT.Core.Combat;

namespace HBHT.Rom.Tests;

/// <summary>
/// The scripted player steers by the world (docs/systems/cameras.md, "The scripted fights steer by the world"): its stick is worked out against the camera the
/// battle reads, so the fight it plays is the same whatever the camera does.
/// </summary>
public sealed partial class StartEarlyTests
{
    [Fact]
    public void TheScriptedFightIsTheSameBattleWhateverTheCamera()
    {
        // The wolves, dwelling: once as tuned, once with the intro's push off and the turns' openings higher and farther.
        var (pitches, changedPitches) = (new List<float>(), new List<float>());
        var plain = Wolves(Dwelling, run => run.Each = r => pitches.Add(r.Drawing.Director.Camera.Motion?.Current.Pitch ?? 0));
        var changed = Wolves(Dwelling, run =>
        {
            run.Built.Battle.CombatCamera.Tuning = run.Built.Battle.CombatCamera.Tuning with { PlannerIntroPush = 0, PlannerOpenPitch = 24, PlannerOpenDistance = 10 };
            run.Each = r => changedPitches.Add(r.Drawing.Director.Camera.Motion?.Current.Pitch ?? 0);
        });
        var (a, b) = (plain.Recorded, changed.Recorded);
        Assert.Equal(a.Count, b.Count);
        // Tick for tick the same: states, turns, rolls, hits, the log and the cues exactly; the bodies' places and headings to a float's
        // last bit, where the stick turned back from another camera rounds otherwise (232 ticks of the wolves' 7335 differ by 1.2e-7).
        var (rounded, most) = (0, 0f);
        for (var i = 0; i < a.Count; i++)
        {
            Assert.True(Rest(a[i]) == Rest(b[i]), $"tick {i} apart:\n{Rest(a[i])}\n{Rest(b[i])}");
            if (a[i] == b[i])
                continue;
            rounded++;
            var (x, y) = (Numbers(a[i]), Numbers(b[i]));
            Assert.Equal(x.Count, y.Count);
            most = MathF.Max(most, x.Zip(y).Max(p => MathF.Abs(p.First - p.Second)));
        }
        var apart = pitches.Zip(changedPitches).Count(p => MathF.Abs(p.First - p.Second) > 0.02f);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{a.Count} recorded ticks, {rounded} with a body a rounding apart (at most {most:G2}); the camera's pitch apart on {apart} of {pitches.Count} drawn ticks");
        Assert.True(most <= 1e-4f, $"a body {most} apart");
        // And the camera did differ.
        Assert.True(apart > pitches.Count / 4, $"the camera's pitch apart on {apart} of {pitches.Count}");

        // What the rules did on a tick, but the bodies' numbers: the digest up to its camera's part.
        static string Rules(string digest) => digest[..digest.IndexOf(" | emitters", StringComparison.Ordinal)];
        static string Rest(string digest)
        {
            var d = Rules(digest);
            var (from, to) = (d.IndexOf("| bodies", StringComparison.Ordinal), d.IndexOf("| visuals", StringComparison.Ordinal));
            return d[..from] + Regex.Replace(d[from..to], @"-?\d+\.\d+(E-?\d+)?", "#") + d[to..];
        }
        static List<float> Numbers(string digest)
        {
            var d = Rules(digest);
            var body = d[d.IndexOf("| bodies", StringComparison.Ordinal)..d.IndexOf("| visuals", StringComparison.Ordinal)];
            return [.. Regex.Matches(body, @"-?\d+\.\d+(E-?\d+)?").Select(m => float.Parse(m.Value, CultureInfo.InvariantCulture))];
        }
    }
}
