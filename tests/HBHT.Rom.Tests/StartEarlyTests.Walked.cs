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

    /// <summary>The ticks of <see cref="Note921"/>'s turn: walking from 60, standing from 130, walking on from 250 to 340.</summary>
    private const int SetOff = 60, Resume = 210, End = 300;

    /// <summary>
    /// The user's note 921 built (the goblins, Nov 26, 190508's tick 921): the first turn of the player's, its character set where it
    /// stands with the four enemies on the field placed as the tape had them from Alaron, a pack 12 to 19 off to one side of the way he
    /// walks (the nearest 11.7 away 40° off it, the farthest 19.0 away 25° off); then a walk of 70 ticks, a stand of two seconds and a
    /// walk on the same way, each the same in the world whatever the camera does, then attacks. Its turn's ticks go to <paramref name="each"/>.
    /// </summary>
    private static Action<Run> Note921(Action<Run, int, int> each)
    {
        Combatant? of = null, first = null, tried = null;
        Vector2? way = null;
        var walkFor = 0;
        var done = false;
        var t = CameraTuning.Default;
        return run =>
        {
            var battle = run.Battle;
            run.Input = null;
            if (battle.Fade.Fading)
                return;
            // The first turn of the player's is drawn behind the battle's opening, watched; the later ones are played as they're drawn.
            if (first is null && battle.State == CombatState.Turn && battle.Current is { Controlled: false } one)
                first = one;
            if (!done && of is null && first is not null && battle.State == CombatState.Turn && battle.Current is { Controlled: false } me && me != first
                && me != tried && run.Drawing.Composer.Live is not null)
                (of, tried, way, run.TurnTicks) = (me, me, null, 0);
            if (of is not null && battle.Current == of && battle.State == CombatState.Turn && run.TurnTicks < End)
            {
                var tick = ++run.TurnTicks;
                done |= way is not null && tick >= End - 1;
                if (tick == SetOff)
                {
                    way = Pick(run, of, out walkFor);
                    if (way is null)
                    {
                        // No such pair in this turn: it attacks, and the next turn of the player's is tried.
                        of = null;
                        Attacking(run);
                        return;
                    }
                }
                if (way is { } go && (tick > SetOff && tick <= SetOff + walkFor || tick > Resume && tick <= End))
                    run.Input = Steering(run, _ => go);
                if (way is not null)
                    each(run, tick, walkFor);
                return;
            }
            of = null;
            Attacking(run);
        };

        // The tape's pair: the target the turn holds, and a farther enemy the cone would take in its place once it had been the likeliest
        // HoldTicks (TargetCone.Pick): straight ahead of a walk toward it, the one held still in its cone. The walk is as long as leaves
        // 20 ticks of those to go, so the cone takes it during the stand only if standing counts.
        Vector2? Pick(Run run, Combatant me, out int ticks)
        {
            ticks = 0;
            var battle = run.Battle;
            if (run.Drawing.Director.Camera.Target is not Combatant held || held.Hostile == me.Hostile)
                return null;
            var at = me.Body.Sphere.Position;
            Vector2 Flat(Combatant c) => new(c.Body.Sphere.Position.X - at.X, c.Body.Sphere.Position.Z - at.Z);
            var foes = battle.Slots.OfType<Combatant>().Where(c => c.Hostile != me.Hostile && !c.Freed && !c.Sheet.IsDead).ToList();
            float? Score(Combatant c, Vector2 heading)
            {
                var v = Flat(c);
                var d = v.Length();
                var angle = MathF.Acos(Math.Clamp(Vector2.Dot(heading, v / d), -1, 1)) * 180 / MathF.PI;
                var ahead = t.AngleWeight * (1 - MathF.Pow(angle / t.ConeAngle, 2));
                if (c == held && d <= t.HoldNear && angle <= t.HoldNearAngle)
                    return MathF.Max(0, ahead) + MathF.Exp(-d / t.NearScale);
                if (d <= t.StrikeRange || angle > (c == held ? t.ConeHold : t.ConeAngle) || d > (c == held ? t.TargetRangeHold : t.TargetRange))
                    return null;
                return ahead + MathF.Exp(-d / t.NearScale);
            }
            foreach (var c in foes.Where(c => c != held && Flat(c).Length() > Flat(held).Length() + 1).OrderBy(c => Flat(c).Length()))
            {
                var hold = TargetCone.HoldTicks(Flat(c).Length(), t);
                if (hold - 20 < 15)
                    continue;
                // Toward it, or a little round toward the one held, so that one stays in its cone.
                for (var k = 0f; k <= 15; k += 3)
                {
                    foreach (var sign in (float[])[1, -1])
                    {
                        var r = sign * k * MathF.PI / 180;
                        var to = Vector2.Normalize(Flat(c));
                        var heading = new Vector2(to.X * MathF.Cos(r) + to.Y * MathF.Sin(r), -to.X * MathF.Sin(r) + to.Y * MathF.Cos(r));
                        if (Score(held, heading) is not { } h || Score(c, heading) is not { } s || s < h + t.TargetMargin + 0.1f)
                            continue;
                        // No other enemy as likely.
                        if (foes.Any(o => o != c && o != held && Score(o, heading) is { } so && so > s - 0.05f))
                            continue;
                        ticks = hold - 20;
                        return heading;
                    }
                }
            }
            return null;
        }
    }

    [Fact]
    public void AWalkTowardAPackThatStandsAndWalksOnKeepsOneView()
    {
        // The user's note 921 (Nov 26): as Alaron set off the view swung 23° to −5°, then as he stood −5° to +16.6°, the pitch climbing
        // 18° to 24° and the distance 11.2 to 13.1, the cone's target going from the goblin 11.7 away to one 19.0 away 45 ticks into the
        // stand. Now through the walk, the stand and the walk on the view turns one way (no more than 4° back against its way), the pitch
        // stays at or under 18.5°, and the target shown doesn't change while he stands.
        var yaws = new List<(int Tick, float Yaw)>();
        var pitches = new List<float>();
        var targets = new List<(int Tick, object? Target)>();
        var stand = 0;
        Bandits(Note921((run, tick, walkFor) =>
        {
            stand = SetOff + walkFor;
            if (run.Drawing.Director.Camera is not { Watch: false, Motion: { } m } cam)
                return;
            yaws.Add((tick, m.Current.Yaw * 180 / MathF.PI));
            pitches.Add(m.Current.Pitch * 180 / MathF.PI);
            targets.Add((tick, cam.Target));
        }));
        var output = TestContext.Current.TestOutputHelper;
        Assert.True(stand > 0 && yaws.Count >= (End - SetOff) * 3 / 4, $"{yaws.Count} ticks of the turn filmed, standing from {stand}");
        // Back against the way the view goes over the walk, the stand and the walk on.
        var net = MathF.Sign(Unwrap(yaws[^1].Yaw - yaws[0].Yaw));
        var (most, path, back, at) = (0f, 0f, 0f, 0);
        for (var i = 1; i < yaws.Count; i++)
        {
            path += Unwrap(yaws[i].Yaw - yaws[i - 1].Yaw) * (net == 0 ? 1 : net);
            most = MathF.Max(most, path);
            if (most - path > back)
                (back, at) = (most - path, yaws[i].Tick);
        }
        var stood = targets.Where(x => x.Tick > stand && x.Tick <= Resume).Select(x => x.Target).Distinct().Count();
        var changes = string.Join(", ", targets.Where((x, i) => i > 0 && !Equals(x.Target, targets[i - 1].Target)).Select(x => $"{x.Tick} to {(x.Target as Combatant)?.Slot}"));
        output?.WriteLine($"standing {stand}–{Resume}; yaw {yaws[0].Yaw:F1}° to {yaws[^1].Yaw:F1}°, back {back:F1}° at {at}; pitch at most {pitches.Max():F1}°; target changes {changes}");
        Assert.True(back <= 4, $"the view turned {back:F1}° back against its way, at the turn's tick {at}");
        Assert.True(pitches.Max() <= 18.5f, $"the pitch rose to {pitches.Max():F1}°");
        Assert.True(stood == 1, $"the target shown changed while he stood: {changes}");
        // Walking on a steady line, the view doesn't orbit to keep the target over the shoulder: no more than 3° (the tape's 28° as
        // Alaron walked past the pack).
        var walkedOn = yaws.Where(x => x.Tick > Resume).Select(x => x.Yaw).ToList();
        var orbit = walkedOn.Count == 0 ? 0 : walkedOn.Max(y => MathF.Abs(Unwrap(y - walkedOn[0])));
        Assert.True(orbit <= 3, $"walking on a steady line the view orbited {orbit:F1}°");

        static float Unwrap(float d) => d - 360 * MathF.Round(d / 360);
    }
}
