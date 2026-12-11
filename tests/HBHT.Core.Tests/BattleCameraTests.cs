using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using HBHT.Core.Physics;

namespace HBHT.Core.Tests;

/// <summary>
/// The battle camera's parts, on hand-made worlds: sight past a wall, the turn hold's aims, the acceleration-capped motion and the pan,
/// and the tuning's names (<see cref="ShotFinder"/>, <see cref="CappedMotion"/>, <see cref="ShotPan"/>).
/// </summary>
public sealed class BattleCameraTests
{
    private static readonly CameraTuning T = CameraTuning.Default;

    // ---- The composer's sight lines

    [Fact]
    public void ABodyWhoseUpperHalfIsSeenIsntHidden()
    {
        // A crate-high wall at X = −3, 1 high, in front of a body 1.4 tall standing behind it at the origin: from a low eye on −X its legs
        // are hidden and its middle and top aren't.
        var world = new CollisionWorld();
        world.Add(Worlds.Chunk(Worlds.OwnParts), Worlds.Floor(0, -40, 40, -40, 40), Vector3.Zero);
        world.Add(Worlds.Chunk(Worlds.OwnParts + 1), Worlds.Wall(-3, 0.5f), Vector3.Zero);
        var sight = new SightLines(world);
        var body = new ShotSubject(new Vector3(0, 0.7f, 0), 0.7f);
        Assert.False(sight.Hidden(new Vector3(-10, 1.2f, 0), body));
        // Behind a wall up to its chest, it's hidden.
        var chest = new CollisionWorld();
        chest.Add(Worlds.Chunk(Worlds.OwnParts), Worlds.Floor(0, -40, 40, -40, 40), Vector3.Zero);
        chest.Add(Worlds.Chunk(Worlds.OwnParts + 1), Worlds.Wall(-3, 1.2f), Vector3.Zero);
        Assert.True(new SightLines(chest).Hidden(new Vector3(-10, 1.2f, 0), body));
    }

    // ---- Aiming

    [Fact]
    public void AnAimKeepsTheReticleInTheMiddleOfTheScreen()
    {
        var finder = new ShotFinder(new SightLines(null), T);
        var reticle = new Vector3(30, 0, -12);
        var shot = finder.Aimed(reticle, 1, yaw: 0.4f, pitch: ShotFinder.Rad(T.AimPitch));
        var (x, y, _) = ShotFraming.OnScreen(shot, reticle, T.Lens);
        Assert.True(MathF.Abs(x) < 1e-3f && MathF.Abs(y) < 1e-3f, $"{x}, {y}");
        Assert.Equal(T.AimDistance, shot.Distance);
        // The stick's up is the screen's up: the look across the ground is the yaw's.
        Assert.Equal(new Shot(default, 0.4f, 0, 1).LookXZ, shot.LookXZ);
    }

    [Fact]
    public void AnAreaIsPlacedFromAboveItsRingDownToTheBoxWhateverItsSize()
    {
        // Two rings, 5 and 10 across the ground: each fills the screen above the conversation box, its near side at the box's top, so the
        // two look the same size.
        var finder = new ShotFinder(new SightLines(null), T);
        var centre = new Vector3(5, 0, 5);
        var pitch = ShotFinder.Rad(T.TopDownPitch);
        var lens = T.Lens with { Floor = T.AreaFloor };
        var sizes = new List<float>();
        foreach (var radius in new[] { 5f, 10f })
        {
            var ring = Enumerable.Range(0, 16).Select(i => MathF.SinCos(MathF.Tau * i / 16))
                .Select(a => new ShotSubject(centre + new Vector3(a.Cos, 0, a.Sin) * radius)).ToList();
            var shot = finder.Placed(centre, ring, yaw: 0.3f, pitch);
            Assert.True(shot.Pitch >= ShotFinder.Rad(79));
            var (x, y, _) = ShotFraming.OnScreen(shot, centre, T.Lens);
            Assert.True(MathF.Abs(x) < 1e-3f && MathF.Abs(y) < 1e-3f, $"the centre at {x}, {y}");
            Assert.All(ring, p => Assert.True(ShotFraming.Holds(shot, p, lens)));
            // The nearest of it at the box's top, the rest above.
            var lowest = ring.Min(p => ShotFraming.OnScreen(shot, p.At, lens).Y);
            Assert.InRange(lowest, -1.001f, -0.98f);
            sizes.Add(shot.Distance / radius);
        }
        Assert.Equal(sizes[0], sizes[1], 0.01f);
        // Nearer than the old sphere round it, half again its radius under the frame's margins: the ring nearly twice the size.
        Assert.True(sizes[0] < 4.5f, $"{sizes[0]} times its radius away");
    }

    // ---- Motion

    [Fact]
    public void ALongMoveKeepsItsAccelerationAndDecelerationWithinTheCap()
    {
        var caps = T.Caps;
        var start = new Shot(new Vector3(0, 1, 0), 0, ShotFinder.Rad(30), 10);
        var goal = new Shot(new Vector3(60, 1, 40), 2.5f, ShotFinder.Rad(70), 45);
        var motion = new CappedMotion(start, caps);
        var aimSpeed = Vector3.Zero;
        var (yawSpeed, pitchSpeed, distanceSpeed) = (0f, 0f, 0f);
        var most = 0f;
        var ticks = 0;
        for (; ticks < 60 * 20 && (motion.Moving || ticks == 0); ticks++)
        {
            motion.Step(goal);
            var (y, p, d) = motion.Speeds;
            Assert.True((motion.AimSpeed - aimSpeed).Length() * 60 <= caps.Aim * 1.001f, $"aim at tick {ticks}");
            Assert.True(MathF.Abs(y - yawSpeed) * 60 <= caps.Turn * MathF.PI / 180 * 1.001f, $"yaw at tick {ticks}");
            Assert.True(MathF.Abs(p - pitchSpeed) * 60 <= caps.Turn * MathF.PI / 180 * 1.001f, $"pitch at tick {ticks}");
            Assert.True(MathF.Abs(d - distanceSpeed) * 60 <= caps.Zoom * 1.001f, $"distance at tick {ticks}");
            most = MathF.Max(most, motion.AimSpeed.Length());
            (aimSpeed, yawSpeed, pitchSpeed, distanceSpeed) = (motion.AimSpeed, y, p, d);
        }
        Assert.True(Vector3.Distance(motion.Current.Aim, goal.Aim) < 0.05f);
        Assert.True(MathF.Abs(Shot.Wrap(motion.Current.Yaw - goal.Yaw)) < 0.01f);
        // 72 units at 12 a second squared: about five seconds there, at about 29 a second at its fastest, so it isn't capped by speed.
        Assert.InRange(ticks, 250, 500);
        Assert.True(most > 25, $"at most {most}");
    }

    [Fact]
    public void AFlightsBrakeEasesOutAsItLands()
    {
        // A flight of 11 units under the travel's cap (the user's 10629: the brake held at the cap to half a unit a second and
        // let go in a tick). On the way in the brake comes off a little at a time, never more than a fifth of the cap in a tick, and the
        // deceleration never passes the cap.
        var t = T;
        var caps = t.Caps with { Aim = t.TravelAcceleration, Settle = t.Settle * MathF.Sqrt(t.TravelAcceleration / t.AimAcceleration) };
        var motion = new CappedMotion(new Shot(Vector3.Zero, 0, 0.3f, 8), caps);
        var goal = new Shot(new Vector3(11, 0, 0), 0, 0.3f, 8);
        var (speed, acc, top, step, decel, over) = (0f, 0f, 0f, 0f, 0f, 0f);
        var ticks = 0;
        for (; ticks < 600 && (motion.Moving || ticks == 0); ticks++)
        {
            motion.Step(goal);
            var v = motion.AimSpeed.X;
            var a = (v - speed) * 60;
            top = MathF.Max(top, v);
            // Arriving: once it's slowed under half its top speed.
            if (v < 0.5f * top)
                step = MathF.Max(step, MathF.Abs(a - acc));
            decel = MathF.Max(decel, -a);
            over = MathF.Max(over, motion.Current.Aim.X - goal.Aim.X);
            (speed, acc) = (v, a);
        }
        TestContext.Current.TestOutputHelper?.WriteLine($"{ticks} ticks, {top:F1} at the most, braking at {decel:F1} at the most, the brake's largest step on arrival {step:F2}");
        Assert.True(step <= 0.2f * caps.Aim, $"the brake let go by {step} in a tick");
        Assert.True(decel <= caps.Aim * 1.001f, $"braked at {decel}");
        Assert.True(over < 0.01f, $"past by {over}");
        // 2√(11/20) is 89 ticks; the landing's tail takes some more, not much.
        Assert.InRange(ticks, 89, 170);
    }

    [Fact]
    public void AGoalThatLungesAndStopsIsOvershotByLittleAndTheEyeNeverReachesTheAim()
    {
        // The original's camera chasing a far aim: its aim a unit a tick for 20 ticks, its distance shrinking as fast, then still.
        var t = T;
        var motion = new CappedMotion(new Shot(Vector3.Zero, 0, 0.5f, 22), t.Caps) { NearestDistance = t.NearestDistance };
        var goal = new Shot(Vector3.Zero, 0, 0.5f, 22);
        var most = 0f;
        for (var tick = 0; tick < 600; tick++)
        {
            if (tick < 20)
                goal = goal with { Aim = goal.Aim + new Vector3(0.9f, 0, 0), Distance = goal.Distance - 0.9f };
            motion.Step(goal);
            most = MathF.Max(most, motion.Current.Aim.X - goal.Aim.X);
            Assert.True(motion.Current.Distance >= t.NearestDistance);
        }
        // It takes none of the goal's own speed, so it trails the lunge and lands on it.
        Assert.True(most < 1.5f, $"overshot by {most}");
        Assert.True(Vector3.Distance(motion.Current.Aim, goal.Aim) < 0.05f);
    }

    [Fact]
    public void ADirectorsGoalThatMovesAndStopsIsTrailedNeverOvershot()
    {
        // The director follows none of a goal's own speed: a reticle or a framing that slides for two seconds and stops is trailed, closing
        // on it without passing it and swinging back. Its yaw the same.
        var motion = new CappedMotion(new Shot(Vector3.Zero, 0, 0.5f, 12), T.Caps);
        var goal = new Shot(Vector3.Zero, 0, 0.5f, 12);
        var (overshoot, overturn, lag) = (0f, 0f, 0f);
        for (var tick = 0; tick < 600; tick++)
        {
            if (tick < 120)
                goal = goal with { Aim = goal.Aim + new Vector3(0.1f, 0, 0), Yaw = goal.Yaw + 0.01f };
            motion.Step(goal);
            overshoot = MathF.Max(overshoot, motion.Current.Aim.X - goal.Aim.X);
            overturn = MathF.Max(overturn, Shot.Wrap(motion.Current.Yaw - goal.Yaw));
            lag = MathF.Max(lag, goal.Aim.X - motion.Current.Aim.X);
        }
        TestContext.Current.TestOutputHelper?.WriteLine($"overshot by {overshoot:F3} and {overturn * 180 / MathF.PI:F2}°, {lag:F1} behind at most");
        Assert.True(overshoot < 0.01f, $"overshot by {overshoot}");
        Assert.True(overturn < 0.002f, $"turned past by {overturn}");
        Assert.True(Vector3.Distance(motion.Current.Aim, goal.Aim) < 0.05f);
        Assert.True(lag < 4, $"{lag} behind");
    }

    [Fact]
    public void ANewShotsAngleArrivesWithItsPlace()
    {
        // A new shot 6 along and 40° round: the turn lands no later than the aim does, rather than the view orbiting on once it's there.
        var motion = new CappedMotion(new Shot(Vector3.Zero, 0, 0.3f, 10), T.Caps);
        var goal = new Shot(new Vector3(6, 0, 0), ShotFinder.Rad(40), 0.3f, 10);
        int? aimed = null, turned = null;
        for (var tick = 0; tick < 600 && (aimed is null || turned is null); tick++)
        {
            motion.Step(goal);
            if (aimed is null && Vector3.Distance(motion.Current.Aim, goal.Aim) < 6 * 0.05f)
                aimed = tick;
            if (turned is null && MathF.Abs(Shot.Wrap(motion.Current.Yaw - goal.Yaw)) < ShotFinder.Rad(40) * 0.05f)
                turned = tick;
        }
        TestContext.Current.TestOutputHelper?.WriteLine($"the aim within 5% after {aimed} ticks, the turn after {turned}");
        Assert.True(turned <= aimed, $"the turn landed {turned - aimed} ticks after the aim");
    }

    [Fact]
    public void AZoomInReversedHalfWayDoesntDiveAtTheGround()
    {
        // Zooming in from 55 toward a framing 7 away, the next turn asks for 22 and then a throw's 70: the battle's case. The zoom turns
        // round by proportion, so it gives up only a share of the distance it's at, never most of it.
        var motion = new CappedMotion(new Shot(Vector3.Zero, 0, 0.8f, 55), T.Caps);
        var nearest = float.MaxValue;
        var atSwitch = 0f;
        for (var tick = 0; tick < 400; tick++)
        {
            if (tick == 45)
                atSwitch = motion.Current.Distance;
            var goal = tick < 45 ? 7 : tick < 75 ? 22.5f : 70;
            motion.Step(new Shot(Vector3.Zero, 0, 0.8f, goal));
            if (tick >= 45)
                nearest = MathF.Min(nearest, motion.Current.Distance);
        }
        TestContext.Current.TestOutputHelper?.WriteLine($"{atSwitch:F1} as it turned, {nearest:F1} at the nearest");
        Assert.True(nearest > atSwitch * 0.5f, $"{atSwitch} then down to {nearest}");
        Assert.True(MathF.Abs(motion.Current.Distance - 70) < 0.5f);
    }

    [Fact]
    public void APanSetsOffAtTheCamerasSpeedAndLandsAtRestOnAGoalThatMoves()
    {
        // The camera turning at 40°/s and drifting as a reticle aim opens 90° round, the reticle sliding on under the stick as it pans
        // (rule 5): the first step goes on at the speed it had, the pan lands on the reticle where it then is, at rest, within its time.
        var motion = new CappedMotion(new Shot(Vector3.Zero, 0, 0.3f, 10), T.Caps);
        var turning = ShotFinder.Rad(40);
        motion.Take(motion.Current, new Vector3(1, 0, 0), turning, 0, 0);
        var goal = new Shot(new Vector3(6, 0, 4), ShotFinder.Rad(90), ShotFinder.Rad(55), 20);
        var pan = ShotPan.Of(motion, goal, T);
        Assert.InRange(pan.Ticks, T.PlannerAimPanTicks, T.PlannerAimPanMost);
        // Its first tick's speed of its own, the ease's share aside: the turn it had.
        Assert.Equal(turning / 60, pan.At(1, pan.From).Yaw, 0.0005f);
        var ended = false;
        for (var done = 1; !ended; done++)
        {
            goal = goal with { Aim = goal.Aim + new Vector3(0.02f, 0, 0) };
            ended = pan.Show(motion, done, goal);
            Assert.True(done <= pan.Ticks);
        }
        Assert.True(Vector3.Distance(motion.Current.Aim, goal.Aim) < 1e-4f && MathF.Abs(Shot.Wrap(motion.Current.Yaw - goal.Yaw)) < 1e-4f);
        Assert.True(motion.AimSpeed == Vector3.Zero && motion.Speeds == (0, 0, 0), "a pan ends at rest");
    }

    // ---- Tuning

    [Fact]
    public void TheTuningIsSetByName()
    {
        var t = CameraTuning.Default.Parse("aimacceleration=20, ConeAngle=30,TakePitches=30;60,TakeYaws=5");
        Assert.Equal(20, t.AimAcceleration);
        Assert.Equal(30, t.ConeAngle);
        Assert.Equal([30, 60], t.TakePitches);
        Assert.Equal(5, t.TakeYaws);
        Assert.Equal("AimAcceleration=20,ConeAngle=30,TakeYaws=5,TakePitches=30;60", t.ToString());
        Assert.Throws<FormatException>(() => CameraTuning.Default.Parse("Nope=1"));
        // The new camera's old switch, which command lines and tapes from before still give, is read and ignored.
        Assert.Equal(t.ToString(), t.Parse("Planner=1").ToString());
    }

    [Fact]
    public void AShotsLookAcrossTheGroundIsTheWayItsEyeLooks()
    {
        var shot = Shot.Of(new Vector3(3, 4, -2), new Vector3(0, 1, 1));
        Assert.Equal(Vector3.Distance(new Vector3(3, 4, -2), new Vector3(0, 1, 1)), shot.Distance, 4);
        Assert.True(Vector3.Distance(new Vector3(3, 4, -2), shot.Eye) < 1e-4f);
        var flat = Vector2.Normalize(new Vector2(-3, 3));
        Assert.True(Vector2.Distance(flat, shot.LookXZ) < 1e-5f);
        Assert.Equal(shot.Yaw, Shot.YawOf(shot.LookXZ), 4);
        // Its right is the screen's: the stick's right, as Body.Drive turns it by the look.
        var right = Facing.Rotate(new Vector2(-1, 0), shot.LookXZ.X, shot.LookXZ.Y);
        Assert.True(Vector2.Distance(right, new Vector2(shot.Right.X, shot.Right.Z)) < 1e-5f);
    }
}
