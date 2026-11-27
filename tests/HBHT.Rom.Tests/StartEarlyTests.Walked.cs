using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using HBHT.Core.Trek;
using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

/// <summary>
/// The shot of a turn the player walks (docs/systems/cameras.md, "A walked turn's height"): one shot of the character through it, its
/// distance and pitch not stepping as the shot goes between the pack over the shoulder and trailing them, low and near throughout.
/// </summary>
public sealed partial class StartEarlyTests
{
    /// <summary>
    /// The player walking about near the enemies as the user did in the goblins' fight (Nov 25, note 11200): forward a moment, then round
    /// in a wide circle, the stick turning steadily (camera-relative, so the walk turns toward the pack and away from it), then attacks.
    /// </summary>
    private static Action<Run> Circling(int turns)
    {
        var circled = 0;
        return run => Circle(run, ref circled, turns);
    }

    private static void Circle(Run run, ref int circled, int turns)
    {
        var battle = run.Battle;
        run.Input = null;
        if (battle.Fade.Fading)
            return;
        if (run.Acting.Turn != battle.Current)
        {
            run.Acting = (battle.Current, false);
            run.TurnTicks = 0;
            circled++;
        }
        if (circled <= turns && battle.State == CombatState.Turn && run.TurnTicks < 400)
        {
            var tick = ++run.TurnTicks;
            if (tick > 40)
                run.Input = Steering(run, b => Prowl(b, tick));
            return;
        }
        Attacking(run);
    }

    /// <summary>
    /// The stick for <paramref name="tick"/> of a prowl round the nearest enemy: in to within 4 of it, round it, away from it from 260, and
    /// back toward it from 330: a way in the world, which <see cref="Steering"/> turns into the stick.
    /// </summary>
    private static Vector2? Prowl(Battle battle, int tick)
    {
        if (NearestEnemyWay(battle) is not { } to || to.Length() < 1e-3f)
            return null;
        var way = Vector2.Normalize(to);
        return tick >= 330 ? way : tick >= 260 ? -way : to.Length() > 4 ? way : new Vector2(-way.Y, way.X);
    }

    /// <summary>One walked turn's shot as measured.</summary>
    private sealed record WalkedTurn(string Fight, int From, int Ticks, int Flips, float DistanceStep, float PitchStep, float DistanceLeast,
        float DistanceMost, float PitchLeast, float PitchMost, float FarthestEye, string? Reversal = null, int Above = 0)
    {
        public override string ToString() =>
            $"{Fight} {From}+{Ticks}: flips {Flips}, step at a flip distance {DistanceStep:F2} pitch {PitchStep:F1}°; distance {DistanceLeast:F1}–{DistanceMost:F1}, " +
            $"pitch {PitchLeast:F1}–{PitchMost:F1}°, character from the eye at most {FarthestEye:F1}, above 18° {Above} ticks{(Reversal is { } r ? $"; {r}" : "")}";
    }

    private static List<WalkedTurn> MeasureWalked(string fight, Func<Action<Run>, Run> play)
    {
        var turns = new List<WalkedTurn>();
        var tick = 0;
        Combatant? of = null;
        (int From, int Ticks, int Flips, float DStep, float PStep, float DMin, float DMax, float PMin, float PMax, float Far, string? Kind, Shot? Goal, bool Walked, int Above)? cur = null;
        // The turn's view yaw and the character's heading, unwrapped, degrees, a tick at a time.
        var path = new List<(float Yaw, float Heading)>();
        void Close()
        {
            if (cur is { Walked: true, Ticks: > 60 } c)
                turns.Add(new WalkedTurn(fight, c.From, c.Ticks, c.Flips, c.DStep, c.PStep, c.DMin, c.DMax, c.PMin, c.PMax, c.Far, Reversal(c.From), c.Above));
            cur = null;
            path.Clear();
        }
        // A turn of the view of more than 10° one way and back more than 10° within two seconds, the heading steady (within 10°) meanwhile.
        string? Reversal(int from)
        {
            for (var i = 0; i < path.Count; i++)
            {
                var (top, bottom) = (i, i);
                for (var j = i + 1; j < path.Count && j <= i + 120; j++)
                {
                    if (path[j].Yaw > path[top].Yaw)
                        top = j;
                    if (path[j].Yaw < path[bottom].Yaw)
                        bottom = j;
                    var heading = path.Skip(i).Take(j - i + 1).Select(p => p.Heading).ToList();
                    if (heading.Max() - heading.Min() > 10)
                        break;
                    foreach (var peak in (int[])[top, bottom])
                    {
                        if (MathF.Abs(path[peak].Yaw - path[i].Yaw) > 10 && MathF.Abs(path[peak].Yaw - path[j].Yaw) > 10)
                            return $"reversed at {from + i}: {path[i].Yaw:F0}° to {path[peak].Yaw:F0}° and back to {path[j].Yaw:F0}° by {from + j}, the heading within 10°";
                    }
                }
            }
            return null;
        }
        play(r => r.Each = run =>
        {
            tick++;
            var cam = run.Drawing.Director.Camera;
            var who = run.Drawing.Composer.Live?.Current ?? run.Battle.Current;
            // A turn of the player's in control, at its turn's own shot (not an aim, a menu or the action).
            var control = cam.Watch == false && who is { Controlled: false } && cam.Kind is var k
                && (k.StartsWith("over the shoulder", StringComparison.Ordinal) || k.StartsWith("no enemy ahead", StringComparison.Ordinal));
            if (!control || who != of)
            {
                Close();
                of = control ? who : null;
                if (!control)
                    return;
            }
            if (cam.Motion is not { } m || !run.Drawing.Frame.Bodies.Any(b => b.Combatant == who))
                return;
            var shot = m.Current;
            var me = run.Drawing.Frame.Bodies.First(b => b.Combatant == who).Centre;
            var kind = cam.Kind.StartsWith("over the shoulder", StringComparison.Ordinal) ? "shoulder" : "trailing";
            var deg = 180 / MathF.PI;
            cur ??= (tick, 0, 0, 0, 0, float.MaxValue, 0, float.MaxValue, 0, 0, null, null, false, 0);
            var c = cur.Value;
            c.Ticks++;
            if (c.Kind is { } was && was != kind && c.Goal is { } g)
            {
                c.Flips++;
                c.DStep = MathF.Max(c.DStep, MathF.Abs(cam.Goal.Distance - g.Distance));
                c.PStep = MathF.Max(c.PStep, MathF.Abs(cam.Goal.Pitch - g.Pitch) * deg);
            }
            (c.Kind, c.Goal) = (kind, cam.Goal);
            var turned = run.Drawing.Frame.Bodies.First(b => b.Combatant == who).Heading;
            var (yawNow, headingNow) = (shot.Yaw * deg, MathF.Atan2(turned.X, turned.Y) * deg);
            path.Add(path.Count == 0 ? (yawNow, headingNow)
                : (path[^1].Yaw + Unwrap(yawNow - path[^1].Yaw), path[^1].Heading + Unwrap(headingNow - path[^1].Heading)));
            c.Walked |= cam.FollowSpeed is { } v && v.Length() > 0.5f;
            (c.DMin, c.DMax) = (MathF.Min(c.DMin, shot.Distance), MathF.Max(c.DMax, shot.Distance));
            (c.PMin, c.PMax) = (MathF.Min(c.PMin, shot.Pitch * deg), MathF.Max(c.PMax, shot.Pitch * deg));
            c.Above += shot.Pitch * deg > 18.5f ? 1 : 0;
            // From when the opening has been come to (slice D's rules have it till then).
            if (c.Ticks > 30)
                c.Far = MathF.Max(c.Far, Vector3.Distance(shot.Eye, me));
            cur = c;
        });
        Close();
        return turns;

        static float Unwrap(float d) => d - 360 * MathF.Round(d / 360);
    }

    [Fact]
    public void AWalkedTurnIsOneLowNearShotOfTheCharacter()
    {
        // The user's note 11200 (the goblins, Nov 25): Brenna walking about near a standing pack, the shot went between the pack over the
        // shoulder and trailing her eight times, its distance 7 to 14, its pitch 12° to 29°, and she 16.8 from the eye.
        var t = CameraTuning.Default;
        var output = TestContext.Current.TestOutputHelper;
        var all = new List<WalkedTurn>();
        foreach (var (name, play) in new (string, Func<Action<Run>, Run>)[]
        {
            ("wolves circling", b => Wolves(Circling(8), b)),
            ("bandits circling", b => Bandits(Circling(8), b)),
            ("rats circling", b => Play(host => Plain(Set, host), CombatTurns.StartEarly, Circling(8), begun: b)),
        })
            all.AddRange(MeasureWalked(name, play));
        foreach (var w in all)
            output?.WriteLine(w.ToString());
        output?.WriteLine($"above 18°: {all.Sum(w => w.Above)} of {all.Sum(w => w.Ticks)} walked turns' ticks");
        Assert.True(all.Count >= 10, $"{all.Count} walked turns");
        Assert.Contains(all, w => w.Flips > 0);
        // The character within the shoulder's distance of the eye (a unit over where the camera is still coming in, under its zoom's
        // caps, from a turn that opened farther); the shot low; its distance and pitch not stepping at a flip.
        Assert.All(all, w => Assert.True(w.FarthestEye <= t.ShoulderDistance + 1, $"{w}"));
        // One height: the pitch within a turn rising no more than TurnRise over its lowest (the tape's turn went 12° to 29°).
        Assert.All(all, w => Assert.True(w.PitchMost - w.PitchLeast <= t.TurnRise + 0.5f, $"{w}"));
        // Steady stick, steady view (the user's note 921, Nov 26: 28° one way and 21° back within three seconds as Alaron walked and
        // stood): no turn of more than 10° reversed within two seconds while the character's heading held within 10°.
        Assert.All(all, w => Assert.True(w.Reversal is null, $"{w}"));
        Assert.All(all, w => Assert.True(w.DistanceStep <= 1.5f && w.PitchStep <= 3, $"{w}"));
    }
}

public sealed partial class StartEarlyTests
{
    /// <summary>
    /// The player as in the user's note 921 (Nov 26): stands a second as the turn opens, then walks a steady line, stands a second and a half, and walks on, the same way in the
    /// world (<paramref name="elsewhere"/>: off at 90° from it instead), then attacks. The way is set as the turn's walk begins: 60° off
    /// the way to the nearest enemy, toward the pack and past it.
    /// </summary>
    private static Action<Run> Pausing(bool elsewhere, List<(int From, int Stand, int Resume, int End)> marks)
    {
        var counted = 0;
        Vector2? way = null;
        return run =>
        {
            var battle = run.Battle;
            run.Input = null;
            if (battle.Fade.Fading)
                return;
            if (run.Acting.Turn != battle.Current)
            {
                run.Acting = (battle.Current, false);
                (run.TurnTicks, way) = (0, null);
                counted++;
            }
            if (counted <= 8 && battle.State == CombatState.Turn && run.TurnTicks < 360)
            {
                var tick = ++run.TurnTicks;
                if (tick == 60 && NearestEnemyWay(battle) is { } to && to.Length() > 1e-3f)
                {
                    // 60° off the way to it: past the pack, which stands off to the side of the shot over the shoulder.
                    var w = Vector2.Normalize(to);
                    way = Vector2.Normalize(w + 1.7f * new Vector2(-w.Y, w.X));
                    marks.Add((run.Drawn, run.Drawn + 90, run.Drawn + 180, run.Drawn + 270));
                }
                if (way is { } go && tick is > 60 and <= 150 or > 240 and <= 330)
                {
                    var g = tick > 240 && elsewhere ? new Vector2(-go.Y, go.X) : go;
                    run.Input = Steering(run, _ => g, 0.7f);
                }
                return;
            }
            Attacking(run);
        };
    }

    [Fact]
    public void AWalkedTurnThatStandsAndWalksOnKeepsItsView()
    {
        // The user's note 921 (Nov 26): Alaron walked a steady line, stood, and the view swung 28° one way and 21° back, to a far goblin.
        // Standing, the view turns no more than 10°; setting off again the same way it doesn't turn back the way it went; setting off
        // elsewhere, it follows the steering.
        var bad = new List<string>();
        var output = TestContext.Current.TestOutputHelper;
        foreach (var (name, elsewhere) in new[] { ("on", false), ("elsewhere", true) })
        {
            var marks = new List<(int From, int Stand, int Resume, int End)>();
            var yaws = new Dictionary<int, float>();
            Bandits(Pausing(elsewhere, marks), r => r.Each = run =>
            {
                if (run.Drawing.Director.Camera is { Watch: false, Motion: { } m })
                    yaws[run.Drawn] = m.Current.Yaw * 180 / MathF.PI;
            });
            foreach (var (from, stand, resume, end) in marks)
            {
                List<float> Yaws(int a, int b) => [.. Enumerable.Range(a, b - a + 1).Where(yaws.ContainsKey).Select(d => yaws[d])];
                // Standing, the view stays: no more than 10° all told.
                var stood = Yaws(stand, resume);
                if (stood.Count < (resume - stand) / 2)
                    continue;
                var turned = stood.Max(y => MathF.Abs(Unwrap(y - stood[0])));
                // From the first walk's start (the opening's glide come to rest) through the stand and the walk on the same way, it may
                // come round behind them on its leash, but not back the way it went: no turn of more than 5° against the way the view
                // goes over it all (the tape's 18° toward the pack as Alaron stood, given back as he set off).
                var on = Yaws(from, elsewhere ? resume : end);
                var back = 0f;
                if (on.Count > 1)
                {
                    var net = MathF.Sign(Unwrap(on[^1] - on[0]));
                    var (most, path) = (0f, 0f);
                    for (var i = 1; i < on.Count; i++)
                    {
                        path += Unwrap(on[i] - on[i - 1]) * net;
                        most = MathF.Max(most, path);
                        back = MathF.Max(back, most - path);
                    }
                }
                output?.WriteLine($"{name} {stand}–{end}: turned {turned:F1}° standing, {back:F1}° back walking on");
                if (turned > 10 || back > 5)
                    bad.Add($"{name} {stand}–{end}: the view turned {turned:F1}° standing and {back:F1}° back walking on");
            }
            Assert.True(marks.Count >= 4, $"{name}: {marks.Count} walks");
        }
        Assert.True(bad.Count == 0, string.Join("; ", bad));

        static float Unwrap(float d) => d - 360 * MathF.Round(d / 360);
    }
}
