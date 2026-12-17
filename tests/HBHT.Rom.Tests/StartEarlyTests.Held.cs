using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using HBHT.Core.Controls;
using HBHT.Core.Trek;
using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

/// <summary>
/// Rule 20's follow camera under a stick held still, and a circle and a jink made by hand (docs/systems/battle-camera.md, section 11).
/// No tape has these. They guard the feedback through the camera-relative stick: a view that leans into his turn turns what a held stick
/// means with it, so a held stick must make a smooth arc that neither tightens into a spiral nor wobbles.
/// </summary>
public sealed partial class StartEarlyTests
{
    /// <summary>One way of holding the stick through a party member's turn, from its 41st tick for <paramref name="Ticks"/>.</summary>
    private sealed record Hold(string Name, int Ticks, Func<Run, int, Vector2, Vector2, Func<PlayerInput>> Stick);

    /// <summary>A held stick's measures over its hold: the yaw's and the heading's rates, degrees a second, a tick each.</summary>
    private sealed record Held(string Name, List<float> Yaw, List<float> Heading, List<bool> Moving, bool Done = false, List<Vector2>? At = null)
    {
        float Mean(List<float> xs, int a, int b) => xs.Skip(a).Take(b - a).DefaultIfEmpty(0).Average();

        /// <summary>The yaw's rate changing sign: a run of 10 ticks over 2°/s one way after one the other way.</summary>
        public int YawFlips
        {
            get
            {
                var (last, flips, run, sign) = (0, 0, 0, 0);
                foreach (var v in Yaw)
                {
                    var s = v > 2 ? 1 : v < -2 ? -1 : 0;
                    run = s != 0 && s == sign ? run + 1 : s != 0 ? 1 : 0;
                    sign = s;
                    if (run == 10 && last != 0 && s != last)
                        flips++;
                    if (run >= 10)
                        last = s;
                }
                return flips;
            }
        }

        public float YawMost => Yaw.Select(MathF.Abs).DefaultIfEmpty(0).Max();
        public float YawTravel => Yaw.Sum(MathF.Abs) / 60;
        /// <summary>The yaw's travel over ticks <paramref name="a"/> to <paramref name="b"/> of the hold, degrees.</summary>
        public float YawTravelIn(int a, int b) => Yaw.Skip(a).Take(b - a).Sum(MathF.Abs) / 60;
        public int YawMostAt => Yaw.Select(MathF.Abs).ToList() is { Count: > 0 } y ? y.IndexOf(y.Max()) : -1;
        public int MovingTicks => Moving.Count(m => m);
        /// <summary>The heading's mean turn rate over each second of the hold, degrees a second.</summary>
        public float[] TurnBySecond => Enumerable.Range(0, Heading.Count / 60).Select(k => Mean(Heading, k * 60, k * 60 + 60)).ToArray();
        /// <summary>How far the heading's rate wobbles about its mean in the hold's last second and a half (its 1-second means' spread).</summary>
        public float TurnWobble
        {
            get
            {
                var a = Math.Max(0, Heading.Count - 90);
                var m = Enumerable.Range(a, Math.Max(0, Heading.Count - a - 30)).Select(i => Mean(Heading, i, i + 30)).ToList();
                return m.Count == 0 ? 0 : m.Max() - m.Min();
            }
        }

        public override string ToString() =>
            $"{Name}: moving {MovingTicks} of {Yaw.Count}; yaw most {YawMost:F1}°/s at {YawMostAt}, travel {YawTravel:F0}° (by second [{string.Join(", ", Enumerable.Range(0, (Yaw.Count + 59) / 60).Select(k => YawTravelIn(k * 60, k * 60 + 60).ToString("F0")))}]), flips {YawFlips}; heading's turn by second " +
            $"[{string.Join(", ", TurnBySecond.Select(v => v.ToString("F0")))}]°/s, its 0.5 s means' spread over the last 1.5 s {TurnWobble:F1}°/s";
    }

    /// <summary>The stick held <paramref name="degrees"/> off forward, right of it.</summary>
    private static Func<Run, int, Vector2, Vector2, Func<PlayerInput>> Stick(float degrees) =>
        (_, _, _, _) => () => new PlayerInput(new Vector2(MathF.Sin(degrees / 57.2958f), MathF.Cos(degrees / 57.2958f)));

    private static Vector2? Me(Battle b) => b.Current is { } me ? new Vector2(me.Body.Sphere.Position.X, me.Body.Sphere.Position.Z) : null;

    private static List<Held> HoldTheStick(StartEarlyTests t, Hold[] holds)
    {
        var deg = 180 / MathF.PI;
        var held = new List<Held>();
        Held? cur = null;
        var index = -1;
        Vector2 start = default, startWay = default;
        Shot? last = null;
        float? headingWas = null;
        Vector3 meWas = default;
        var (unmoved, cutsWas) = (0, 0);
        t.Bandits(run =>
        {
            var battle = run.Battle;
            run.Input = null;
            if (battle.Fade.Fading)
                return;
            if (run.Acting.Turn != battle.Current)
            {
                run.Acting = (battle.Current, false);
                run.TurnTicks = 0;
                if (battle.Current is { Controlled: false })
                    index++;
            }
            if (index >= 0 && index < holds.Length && battle.State == CombatState.Turn && run.TurnTicks < 40 + holds[index].Ticks)
            {
                var tick = ++run.TurnTicks;
                if (tick == 40 && Me(battle) is { } p)
                {
                    start = p;
                    var look = battle.Camera.LookXZ;
                    startWay = Vector2.Normalize(new Vector2(look.X, look.Y));
                }
                if (tick > 40)
                    run.Input = holds[index].Stick(run, tick - 40, start, startWay);
                return;
            }
            Attacking(run);
        }, begun: r =>
        {
            r.Battle.CombatCamera.Tuning = (r.Battle.CombatCamera.Tuning with { PlannerThread = 2 }).Parse(Environment.GetEnvironmentVariable("HBHT_PLANNER_TUNING") ?? "");
            r.Each = run =>
            {
                var director = run.Drawing.Director;
                var who = run.Battle.Current;
                var on = index >= 0 && index < holds.Length && run.TurnTicks > 40 && run.Drawing.Frame.State == CombatState.Turn && who is { Controlled: false }
                    && director.PlayerHasStick(run.Drawing.Composer) && run.Drawing.Frame.Bodies.Any(b => b.Combatant == who)
                    && director.Camera.TurnOf == who && !director.Camera.Opening && !director.Camera.Released;
                // A cut ends the hold's measure: his range spent, the turn's shot after it isn't the follow's.
                if (on && cur is { } was && was.Yaw.Count > 0 && director.Camera.Cuts != cutsWas)
                    cur = was with { Done = true };
                cutsWas = director.Camera.Cuts;
                if (!on)
                {
                    if (cur is { } c)
                        held.Add(c);
                    (cur, last, headingWas) = (null, null, null);
                    return;
                }
                cur ??= new Held(holds[index].Name, [], [], [], At: []);
                var fc = director.Camera.Camera;
                var shot = Shot.Of(fc.Position, fc.Aim, last?.Yaw ?? 0);
                var body = run.Drawing.Frame.Bodies.First(b => b.Combatant == who);
                var heading = MathF.Atan2(body.Heading.X, body.Heading.Y) * deg;
                // Only while he walks: his range this turn (Body.Field) stops him in about two seconds, and the turn's shot after it isn't
                // the follow's.
                var moved = Vector3.Distance(body.Centre, meWas) > 0.002f;
                unmoved = moved ? 0 : unmoved + 1;
                var stopped = cur.Moving.Count > 10 && unmoved >= 20;
                if (stopped)
                    cur = cur with { Done = true };
                if (last is { } l && headingWas is { } hw && !cur.Done && (moved || cur.Moving.Count > 0))
                {
                    cur.Yaw.Add(Shot.Wrap(shot.Yaw - l.Yaw) * deg * 60);
                    cur.Heading.Add((heading - hw - 360 * MathF.Round((heading - hw) / 360)) * 60);
                    cur.Moving.Add(Vector3.Distance(body.Centre, meWas) > 0.002f);
                    cur.At?.Add(new Vector2(body.Centre.X, body.Centre.Z));
                }
                (last, headingWas, meWas) = (shot, heading, body.Centre);
            };
        });
        if (cur is { } done)
            held.Add(done);
        // A turn its hold spans more than once (the follow handed back a moment): the longest.
        return held.GroupBy(h => h.Name).Select(g => g.MaxBy(h => h.Moving.Count)!).ToList();
    }

    /// <summary>
    /// The stick turned to keep him on a circle of <paramref name="radius"/>, the hold's start on it and the way the camera looked then its
    /// tangent, centred to his right.
    /// </summary>
    private static Func<Run, int, Vector2, Vector2, Func<PlayerInput>> HandCircle(float radius) => (run, _, start, way) => Steering(run, b =>
    {
        if (Me(b) is not { } p)
            return null;
        var centre = start + new Vector2(-way.Y, way.X) * radius;
        var r = p - centre;
        var tangent = Vector2.Normalize(new Vector2(r.Y, -r.X));
        return tangent + Vector2.Normalize(r) * (radius - r.Length()) * 0.8f;
    });

    /// <summary>A straight run the way the camera looked as the hold began, the stick thrown across and back over 20 ticks at <paramref name="at"/>.</summary>
    private static Func<Run, int, Vector2, Vector2, Func<PlayerInput>> Jink(int at) => (run, k, _, way) => Steering(run, _ =>
        k > at && k <= at + 20 ? (k <= at + 10 ? new Vector2(-way.Y, way.X) : way) : way);
    [Fact]
    public void AHeldStickMakesASmoothArcUnderTheFollowCamera()
    {
        var output = TestContext.Current.TestOutputHelper;
        Hold[] holds =
        [
            new("30°", 240, Stick(30)), new("45°", 240, Stick(45)), new("60°", 240, Stick(60)), new("90°", 240, Stick(90)),
            new("at the lens", 180, Stick(180)),
            // Forward along a straight course after a turn: 60° for a second, then forward.
            new("forward after a turn", 240, (run, k, s, w) => k <= 60 ? Stick(60)(run, k, s, w) : Stick(0)(run, k, s, w)),
            new("a hand-made circle", 300, HandCircle(2.8f)),
            new("a jink", 180, Jink(90)),
        ];
        var held = HoldTheStick(this, holds);
        foreach (var h in held)
            output?.WriteLine(h.ToString());
        Assert.Equal(holds.Length, held.Count);
        var by = held.ToDictionary(h => h.Name);
        // Held 30° to 90° off forward: a smooth arc. The yaw turns one way only, within the walk's cap, and his rate of turn settles: its
        // half-second means within 7°/s of each other over the last second and a half (45° rides between the curve's 25°/s and the
        // cap's 34, 6.7 apart; the others within 0.3), the last second no faster than the one before (a spiral tightens), on the
        // follow's own curve as before rule 20 (60° and 90° at 34°/s, the view's turn at its cap).
        foreach (var n in new[] { "30°", "45°", "60°", "90°" })
        {
            var h = by[n];
            var s = h.TurnBySecond;
            Assert.True(h.YawFlips == 0 && h.YawMost <= CameraTuning.Default.WalkTurnMost + 1 && h.TurnWobble <= 7
                && MathF.Abs(s[^1]) <= MathF.Abs(s[^2]) + 3, $"{h}");
        }
        // Straight at the lens: the view comes round, inside 60°/s, one way.
        var lens = by["at the lens"];
        Assert.True(lens.YawFlips == 0 && lens.YawMost <= CameraTuning.Default.FollowLensTurn + 1 && lens.YawTravel >= 90, $"{lens}");
        // Forward after a turn: the course stays straight, within 5°/s of no turn in its last second.
        var straight = by["forward after a turn"];
        Assert.True(MathF.Abs(straight.TurnBySecond[^1]) <= 5, $"{straight}");
        // A circle of radius 2.8 made by hand, the stick turned to keep it: once it has shown itself a circle (its first second, whose
        // arc reads straight still), the view hardly moves, 31° over the next four seconds as measured, where before rule 20 it followed
        // him round at its cap (137° in all against 63°).
        var circle = by["a hand-made circle"];
        Assert.True(circle.YawTravelIn(60, circle.Yaw.Count) <= 32 && circle.YawTravel <= 75, $"{circle}; {circle.YawTravelIn(60, circle.Yaw.Count):F1}° after its first second");
        // A jink, the stick across and back within a third of a second on a straight run (its ticks 90 to 110): the view hardly moves,
        // 2° to 5° a second about it as measured.
        var jink = by["a jink"];
        Assert.True(jink.YawTravelIn(85, 150) <= 6 && jink.YawMost <= 15, $"{jink}");
    }
}
