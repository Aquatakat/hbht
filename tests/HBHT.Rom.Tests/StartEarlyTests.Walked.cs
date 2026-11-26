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
            if (tick > 40 && Prowl(run, tick) is { } stick)
                run.Input = () => new PlayerInput(stick);
            return;
        }
        Attacking(run);
    }

    /// <summary>
    /// The stick for <paramref name="tick"/> of a prowl round the nearest enemy: in to within 4 of it, round it, away from it from 260, and
    /// back toward it from 330; turned into the stick by the camera drawn (camera-relative, forward its way into the screen).
    /// </summary>
    private static Vector2? Prowl(Run run, int tick)
    {
        var frame = run.Drawing.Frame;
        var who = run.Battle.Current;
        if (run.Drawing.Director.Camera.Motion is not { } m || frame.Bodies.FirstOrDefault(b => b.Combatant == who) is not { Combatant: not null } me)
            return null;
        var enemies = frame.Bodies.Where(b => b.Combatant.Hostile && b.Alpha > 0 && (b.Standing & (BodyState.Dead | BodyState.Freed)) == 0).ToList();
        if (enemies.Count == 0)
            return null;
        var nearest = enemies.MinBy(b => Vector3.Distance(b.Centre, me.Centre))!;
        var to = new Vector2(nearest.Centre.X - me.Centre.X, nearest.Centre.Z - me.Centre.Z);
        if (to.Length() < 1e-3f)
            return null;
        var way = Vector2.Normalize(to);
        var world = tick >= 330 ? way : tick >= 260 ? -way : to.Length() > 4 ? way : new Vector2(-way.Y, way.X);
        var shot = m.Current;
        var forward = new Vector2(shot.Aim.X - shot.Eye.X, shot.Aim.Z - shot.Eye.Z);
        if (forward.Length() < 1e-3f)
            return null;
        forward = Vector2.Normalize(forward);
        var right = new Vector2(-forward.Y, forward.X);
        return new Vector2(Vector2.Dot(world, right), Vector2.Dot(world, forward));
    }

    /// <summary>One walked turn's shot as measured.</summary>
    private sealed record WalkedTurn(string Fight, int From, int Ticks, int Flips, float DistanceStep, float PitchStep, float DistanceLeast,
        float DistanceMost, float PitchLeast, float PitchMost, float FarthestEye)
    {
        public override string ToString() =>
            $"{Fight} {From}+{Ticks}: flips {Flips}, step at a flip distance {DistanceStep:F2} pitch {PitchStep:F1}°; distance {DistanceLeast:F1}–{DistanceMost:F1}, " +
            $"pitch {PitchLeast:F1}–{PitchMost:F1}°, character from the eye at most {FarthestEye:F1}";
    }

    private static List<WalkedTurn> MeasureWalked(string fight, Func<Action<Run>, Run> play)
    {
        var turns = new List<WalkedTurn>();
        var tick = 0;
        Combatant? of = null;
        (int From, int Ticks, int Flips, float DStep, float PStep, float DMin, float DMax, float PMin, float PMax, float Far, string? Kind, Shot? Goal, bool Walked)? cur = null;
        void Close()
        {
            if (cur is { Walked: true, Ticks: > 60 } c)
                turns.Add(new WalkedTurn(fight, c.From, c.Ticks, c.Flips, c.DStep, c.PStep, c.DMin, c.DMax, c.PMin, c.PMax, c.Far));
            cur = null;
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
            cur ??= (tick, 0, 0, 0, 0, float.MaxValue, 0, float.MaxValue, 0, 0, null, null, false);
            var c = cur.Value;
            c.Ticks++;
            if (c.Kind is { } was && was != kind && c.Goal is { } g)
            {
                c.Flips++;
                c.DStep = MathF.Max(c.DStep, MathF.Abs(cam.Goal.Distance - g.Distance));
                c.PStep = MathF.Max(c.PStep, MathF.Abs(cam.Goal.Pitch - g.Pitch) * deg);
            }
            (c.Kind, c.Goal) = (kind, cam.Goal);
            c.Walked |= cam.FollowSpeed is { } v && v.Length() > 0.5f;
            (c.DMin, c.DMax) = (MathF.Min(c.DMin, shot.Distance), MathF.Max(c.DMax, shot.Distance));
            (c.PMin, c.PMax) = (MathF.Min(c.PMin, shot.Pitch * deg), MathF.Max(c.PMax, shot.Pitch * deg));
            // From when the opening has been come to (slice D's rules have it till then).
            if (c.Ticks > 30)
                c.Far = MathF.Max(c.Far, Vector3.Distance(shot.Eye, me));
            cur = c;
        });
        Close();
        return turns;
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
        Assert.True(all.Count >= 10, $"{all.Count} walked turns");
        Assert.Contains(all, w => w.Flips > 0);
        // The character within the shoulder's distance of the eye (a unit over where the camera is still coming in, under its zoom's
        // caps, from a turn that opened farther); the shot low; its distance and pitch not stepping at a flip.
        Assert.All(all, w => Assert.True(w.FarthestEye <= t.ShoulderDistance + 1, $"{w}"));
        // One height: the pitch within a turn rising no more than TurnRise over its lowest (the tape's turn went 12° to 29°).
        Assert.All(all, w => Assert.True(w.PitchMost - w.PitchLeast <= t.TurnRise + 0.5f, $"{w}"));
        Assert.All(all, w => Assert.True(w.DistanceStep <= 1.5f && w.PitchStep <= 3, $"{w}"));
    }
}
