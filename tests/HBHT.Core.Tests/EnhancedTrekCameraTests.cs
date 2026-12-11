using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Physics;
using HBHT.Plugins.Assets;

namespace HBHT.Core.Tests;

/// <summary>The enhanced trek camera (<see cref="EnhancedTrekCamera"/>) on small worlds: its spring arm, its arrival and its wait after input.</summary>
public class EnhancedTrekCameraTests
{
    private static readonly Vector3 Player = new(0, 0.5f, 0);

    private static (EnhancedTrekCamera Enhanced, FollowCamera Camera) Arrived(CollisionWorld world, Vector2 heading, VisibleWorld? visible = null,
        bool interior = false)
    {
        var camera = new FollowCamera(Player, heading);
        var enhanced = new EnhancedTrekCamera();
        enhanced.Arrive(camera, world, visible, Player, heading, interior, kept: false);
        return (enhanced, camera);
    }

    private static CollisionWorld FlatWith(IEnumerable<Plugins.Assets.CollisionTriangle> wall)
    {
        var world = Worlds.Flat();
        world.Add(Worlds.Chunk(1), wall, Vector3.Zero);
        return world;
    }

    [Fact]
    public void ArrivingItIsBehindHimLookingHisWayAtTheBoomsLength()
    {
        var (enhanced, camera) = Arrived(Worlds.Flat(), new Vector2(0, 1));
        Assert.Equal(TrekCameraTuning.Default.OutdoorLength, enhanced.Arm, 3);
        Assert.True(camera.Position.Z < -4.5f);
        Assert.Equal(0, camera.Position.X, 3);
        Assert.Equal(0, camera.LookXZ.X, 3);
        Assert.Equal(1, camera.LookXZ.Y, 3);
        Assert.True(camera.TakeCut());

        var (indoors, _) = Arrived(Worlds.Flat(), new Vector2(0, 1), interior: true);
        Assert.Equal(TrekCameraTuning.Default.InteriorLength, indoors.Arm, 3);
    }

    [Theory]
    // A wall at X = -2 facing -X, met by the arm from behind: one a one-sided sweep out from the pivot never sees.
    [InlineData(-2f, 1f)]
    // The same wall met from in front, at X = 2, behind a player facing -X.
    [InlineData(2f, -1f)]
    public void TheArmStopsShortOfAWallFromEitherSide(float wallX, float headingX)
    {
        var world = FlatWith(Worlds.Wall(wallX, 10));
        var (enhanced, camera) = Arrived(world, new Vector2(headingX, 0));
        var t = TrekCameraTuning.Default;
        Assert.True(MathF.Abs(camera.Position.X) < MathF.Abs(wallX) - t.Radius, $"the camera at {camera.Position} is past the wall at {wallX}");
        // Behind him the arm can't reach the length nor the close floor; round in the rear band it takes a close frame against
        // the wall rather than going round to his side.
        Assert.True(enhanced.Arrival.Close && MathF.Abs(enhanced.Arrival.Off) is > 0 and <= 60, $"{enhanced.Arrival}");
        Assert.True(enhanced.Arm >= t.CloseFloor);
        // Stepping on, standing, it stays inside.
        for (var i = 0; i < 120; i++)
        {
            enhanced.Step(camera, world, null, Player, new Vector2(headingX, 0), interior: false, Vector2.Zero);
            Assert.True(MathF.Abs(camera.Position.X) < MathF.Abs(wallX) - t.Radius);
        }
    }

    [Fact]
    public void TheArmStopsUnderACeilingOnlyTheDrawnWorldHas()
    {
        var world = Worlds.Flat();
        var visible = new VisibleWorld();
        // A ceiling 2.5 above the floor, drawn but with no collision.
        visible.Add(Worlds.Chunk(1), Worlds.Floor(3, -50, 60, -50, 60).Drawn(), Vector3.Zero);
        var tuning = TrekCameraTuning.Default with { OutdoorPitch = 45 };
        var camera = new FollowCamera(Player, Vector2.UnitX);
        var enhanced = new EnhancedTrekCamera { Tuning = tuning };
        enhanced.Arrive(camera, world, visible, Player, Vector2.UnitX, interior: false, kept: false);
        Assert.True(camera.Position.Y < 3 - tuning.Radius, $"the camera at {camera.Position} is through the ceiling");
        Assert.True(enhanced.Arm < tuning.OutdoorLength - 1);
        // A light shaft, which absorbs, doesn't stop it.
        var shafts = new VisibleWorld();
        shafts.Add(Worlds.Chunk(1), Worlds.Floor(3, -50, 60, -50, 60).Drawn(absorbs: true), Vector3.Zero);
        var open = new EnhancedTrekCamera { Tuning = tuning };
        open.Arrive(new FollowCamera(Player, Vector2.UnitX), world, shafts, Player, Vector2.UnitX, interior: false, kept: false);
        Assert.Equal(tuning.OutdoorLength, open.Arm, 3);
    }

    [Fact]
    public void TheAutomaticYawWaitsTwoSecondsAfterThePlayerTurnsIt()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, Vector2.UnitX);
        var player = Player;
        void Walk(int ticks, Vector2 turn = default)
        {
            for (var i = 0; i < ticks; i++)
            {
                player += new Vector3(0.06f, 0, 0);
                enhanced.Step(camera, world, null, player, Vector2.UnitX, interior: false, turn);
            }
        }

        Walk(30);
        Assert.Equal(180, MathF.Abs(enhanced.Yaw), 1f);
        // Turning it: the yaw moves at once, 1.5° a tick with the stick full over.
        Walk(20, new Vector2(1, 0));
        var turned = enhanced.Yaw;
        Assert.Equal(180 - 30, MathF.Abs(turned), 1f);
        Assert.True(enhanced.Waiting);
        // For two seconds it holds where he left it, though he walks on.
        Walk(110);
        Assert.Equal(turned, enhanced.Yaw, 0.5f);
        // Then it trails behind him again.
        Walk(240);
        Assert.False(enhanced.Waiting);
        // To within the follow's shallow angles, where it turns hardly at all.
        Assert.Equal(180, MathF.Abs(enhanced.Yaw), 10f);
    }

    [Fact]
    public void ACameraMovedByAnotherIsTakenUpFromWhereItIs()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, Vector2.UnitX);
        // A camera object puts it off to the side, then lets go.
        camera.PlaceAt(new Vector3(0, 3, 6));
        camera.AimAt(Player + new Vector3(0, 1.05f, 0));
        var before = camera.Position;
        enhanced.Step(camera, world, null, Player, Vector2.UnitX, interior: false, Vector2.Zero);
        // It glides from there rather than snapping back behind him.
        Assert.True(Vector3.Distance(before, camera.Position) < 0.2f, $"it jumped from {before} to {camera.Position}");
    }

    [Theory]
    // In front of him, looking back at him, and behind him: an authored frame either way.
    [InlineData(6f)]
    [InlineData(-6f)]
    public void ATeleportersCameraPointIsKeptWhereItFramesHim(float pointX)
    {
        var camera = new FollowCamera(Player, Vector2.UnitX);
        camera.PlaceAt(new Vector3(pointX, 3, 1));
        var enhanced = new EnhancedTrekCamera();
        enhanced.Arrive(camera, Worlds.Flat(), null, Player, Vector2.UnitX, interior: false, kept: true);
        Assert.Equal(pointX, camera.Position.X, 3);
        Assert.Equal(TrekArrivalKind.Authored, enhanced.Arrival.Kind);
        // One looking away from him is only where the original's camera starts: the arrival frame instead.
        camera.PlaceAt(new Vector3(pointX, 3, 1));
        camera.AimAt(new Vector3(pointX, 3, 20));
        enhanced.Arrive(camera, Worlds.Flat(), null, Player, Vector2.UnitX, interior: false, kept: true);
        Assert.Equal(TrekArrivalKind.Behind, enhanced.Arrival.Kind);
        Assert.True(camera.Position.X < -4);
    }

    [Fact]
    public void AViewHeDidntChooseSwingsBehindHimQuicklyEvenOutdoors()
    {
        var world = Worlds.Flat();
        var camera = new FollowCamera(Player, Vector2.UnitX);
        var enhanced = new EnhancedTrekCamera();
        enhanced.Step(camera, world, null, Player, Vector2.UnitX, interior: false, Vector2.Zero);
        // A camera object leaves the camera in front of him, looking back at him, and lets go.
        camera.PlaceAt(new Vector3(5, 2, 0));
        camera.AimAt(Player + new Vector3(0, 1.05f, 0));
        var player = Player;
        var ticks = 0;
        for (; ticks < 300 && MathF.Abs(enhanced.Yaw) < 170; ticks++)
        {
            player += new Vector3(0.06f, 0, 0);
            enhanced.Step(camera, world, null, player, Vector2.UnitX, interior: false, Vector2.Zero);
        }
        Assert.True(ticks < 90, $"it took {ticks} ticks to come round behind him");
    }

    [Fact]
    public void ItsNumbersAreSetByName()
    {
        var tuning = TrekCameraTuning.Default.Parse("TurnMost=75, interiorlength=3");
        Assert.Equal(75, tuning.TurnMost);
        Assert.Equal(3, tuning.InteriorLength);
        Assert.Equal(TrekCameraTuning.Default.OutdoorLength, tuning.OutdoorLength);
        Assert.Throws<FormatException>(() => TrekCameraTuning.Default.Parse("Nothing=1"));
    }

    [Fact]
    public void BackedAgainstADoorItFramesHimFromTheSideAndSwingsBehindTheOpenWay()
    {
        // A wall 0.6 behind him, as at the door he came through, with a drawn ceiling 4.8 up.
        var world = FlatWith(Worlds.Wall(-0.6f, 10));
        var visible = new VisibleWorld();
        visible.Add(Worlds.Chunk(1), Worlds.Floor(4.8f, -50, 60, -50, 60).Drawn(), Vector3.Zero);
        var (enhanced, camera) = Arrived(world, Vector2.UnitX, visible, interior: true);
        Assert.Equal(TrekArrivalKind.Side, enhanced.Arrival.Kind);
        Assert.True(enhanced.Arrival.Reached);
        Assert.True(camera.Position.X > -0.6f + 0.25f, $"the camera at {camera.Position} is past the wall");
        // Walking off, it comes round behind him without going through the wall's side, where the arm would close up.
        var player = Player;
        var lifted = 0;
        for (var i = 0; i < 120; i++)
        {
            player += new Vector3(0.06f, 0, 0);
            enhanced.Step(camera, world, visible, player, Vector2.UnitX, interior: true, Vector2.Zero);
            Assert.True(camera.Position.X > -0.6f + 0.25f, $"the camera at {camera.Position} is past the wall");
            if (enhanced.Pivot.Y > player.Y + 1.05f + 0.5f)
                lifted++;
        }
        Assert.Equal(180, MathF.Abs(enhanced.Yaw), 15f);
        Assert.True(lifted < 10, $"lifted over his head for {lifted} ticks of the swing");
    }

    [Fact]
    public void StandingWithHisBackToAWallItRestsBesideHimNotOnHisHead()
    {
        // A wall 0.8 behind him, a ceiling 4.8 up; he takes a few steps away from it and stops, his back to it.
        var world = FlatWith(Worlds.Wall(-0.8f, 10));
        var visible = new VisibleWorld();
        visible.Add(Worlds.Chunk(1), Worlds.Floor(4.8f, -50, 60, -50, 60).Drawn(), Vector3.Zero);
        var (enhanced, camera) = Arrived(world, Vector2.UnitX, visible, interior: true);
        var player = Player;
        for (var i = 0; i < 20; i++)
        {
            player += new Vector3(0.02f, 0, 0);
            enhanced.Step(camera, world, visible, player, Vector2.UnitX, interior: true, Vector2.Zero);
        }
        float lastYaw = enhanced.Yaw, most = 0;
        for (var i = 0; i < 600; i++)
        {
            enhanced.Step(camera, world, visible, player, Vector2.UnitX, interior: true, Vector2.Zero, walking: false);
            most = MathF.Max(most, MathF.Abs(enhanced.Yaw - lastYaw));
            lastYaw = enhanced.Yaw;
            Assert.True(camera.Position.X > -0.8f + 0.25f, $"the camera at {camera.Position} is past the wall");
        }
        // Beside him or at a rear three-quarter, at least the close floor out, not lifted over his head.
        Assert.True(MathF.Abs(enhanced.WhiskerPush) > 30, $"pushed {enhanced.WhiskerPush:F0}°");
        Assert.True(enhanced.Arm >= TrekCameraTuning.Default.CloseFloor - 0.1f, $"arm {enhanced.Arm:F2}");
        Assert.True(enhanced.Pivot.Y - player.Y - 1.05f < 0.3f, "lifted over his head");
        // And it got there smoothly: no tick's turn over 2°.
        Assert.True(most < 2, $"a tick turned {most:F1}°");
    }

    [Fact]
    public void InAClosetItRisesOverHisHead()
    {
        // Walls 0.6 from him on every side, with a drawn ceiling 4.8 up: no angle has room.
        var world = Worlds.Flat();
        var across = Worlds.Wall(-0.6f, 10).Concat(Worlds.Wall(0.6f, 10)).ToList();
        world.Add(Worlds.Chunk(1), across.Concat(across.Select(t => t with { A = Swap(t.A), B = Swap(t.B), C = Swap(t.C) })), Vector3.Zero);
        var visible = new VisibleWorld();
        visible.Add(Worlds.Chunk(1), Worlds.Floor(4.8f, -50, 60, -50, 60).Drawn(), Vector3.Zero);
        var (enhanced, camera) = Arrived(world, Vector2.UnitX, visible, interior: true);
        Assert.True(enhanced.Arrival.Kind == TrekArrivalKind.Lifted, $"{enhanced.Arrival}");
        for (var i = 0; i < 60; i++)
            enhanced.Step(camera, world, visible, Player, Vector2.UnitX, interior: true, Vector2.Zero);
        var head = Player + new Vector3(0, 1.05f, 0);
        Assert.True(camera.Position.Y - head.Y > 1, $"the camera at {camera.Position} isn't over his head");
        Assert.True(camera.Position.Y < 4.8f - 0.25f);

        static Vector3 Swap(Vector3 v) => new(v.Z, v.Y, v.X);
    }

    [Fact]
    public void HisModelFadesAsTheCameraComesClose()
    {
        var enhanced = new EnhancedTrekCamera();
        var head = Player + new Vector3(0, 1.05f, 0);
        Assert.Equal(1, enhanced.Fade(head + new Vector3(-2, 0, 0), Player));
        Assert.Equal(0, enhanced.Fade(head + new Vector3(-0.3f, 0, 0), Player));
        Assert.InRange(enhanced.Fade(head + new Vector3(-0.85f, 0, 0), Player), 0.4f, 0.6f);
    }

    /// <summary>The player walked from <paramref name="from"/> a way, a tick at a time, the camera stepped after each step.</summary>
    private static Vector3 Walk(EnhancedTrekCamera enhanced, FollowCamera camera, CollisionWorld world, Vector3 from, Vector2 way, int ticks,
        float speed = 4.5f, Action? each = null)
    {
        var at = from;
        for (var i = 0; i < ticks; i++)
        {
            at += new Vector3(way.X, 0, way.Y) * (speed / 60);
            enhanced.Step(camera, world, null, at, way, interior: false, Vector2.Zero);
            each?.Invoke();
        }
        return at;
    }

    private static void Stand(EnhancedTrekCamera enhanced, FollowCamera camera, CollisionWorld world, Vector3 at, Vector2 heading, int ticks, Action? each = null)
    {
        for (var i = 0; i < ticks; i++)
        {
            enhanced.Step(camera, world, null, at, heading, interior: false, Vector2.Zero, walking: false);
            each?.Invoke();
        }
    }

    private static float LookAngle(FollowCamera camera) => MathF.Atan2(camera.LookXZ.Y, camera.LookXZ.X) * 180 / MathF.PI;

    private static float Off(float a, float b) => MathF.Abs(MathF.IEEERemainder(a - b, 360));

    /// <summary>
    /// The follow's curve (the user's notes of Nov 21, 2026): going a few degrees off forward doesn't turn the view, going
    /// well off it turns it quickly, and as he stops and it has come round behind the way he faces, it rests.
    /// </summary>
    [Fact]
    public void TheViewTurnsByHowFarOffForwardHeGoes()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, new Vector2(0, 1));
        var at = Walk(enhanced, camera, world, Player, new Vector2(0, 1), 120);
        var look = LookAngle(camera);
        // Eight degrees off forward for a second: the boom hardly turns. (The look itself is panned a little toward the reach
        // along his path, which this walker holds off the view's.)
        var shallow = new Vector2(MathF.Sin(8 * MathF.PI / 180), MathF.Cos(8 * MathF.PI / 180));
        var yaw = enhanced.Yaw;
        at = Walk(enhanced, camera, world, at, shallow, 60);
        Assert.True(Off(enhanced.Yaw, yaw) < 3, $"8° off forward turned the boom {Off(enhanced.Yaw, yaw):F1}°");
        // Across it for a second: it comes well round, and no faster than the curve's top.
        look = LookAngle(camera);
        var (last, fastest) = (look, 0f);
        at = Walk(enhanced, camera, world, at, new Vector2(1, 0), 60, each: () =>
        {
            fastest = MathF.Max(fastest, Off(LookAngle(camera), last) * 60);
            last = LookAngle(camera);
        });
        Assert.True(Off(LookAngle(camera), look) > 35, $"a second across the view turned it {Off(LookAngle(camera), look):F0}°");
        Assert.True(fastest <= TrekCameraTuning.Default.TurnMost + 1, $"it turned at {fastest:F0}°/s");
        // He stops: four seconds on the view is at rest.
        Stand(enhanced, camera, world, at, new Vector2(1, 0), 240);
        var rest = LookAngle(camera);
        Stand(enhanced, camera, world, at, new Vector2(1, 0), 60);
        Assert.True(Off(LookAngle(camera), rest) < 1, $"standing, the view turned {Off(LookAngle(camera), rest):F1}° more");
    }

    /// <summary>The curve itself: nothing within the dead angle, the most from the full angle on, and slow for longer than a straight line between.</summary>
    [Fact]
    public void TheFollowsCurveKeepsShallowAnglesSlow()
    {
        var enhanced = new EnhancedTrekCamera();
        var t = enhanced.Tuning;
        float At(float degrees) => enhanced.Follow(degrees * MathF.PI / 180) * 180 / MathF.PI;
        Assert.Equal(0, At(t.TurnDead), 3);
        Assert.Equal(0, At(-2), 3);
        Assert.Equal(t.TurnMost, At(t.TurnFull), 2);
        Assert.Equal(t.TurnMost, At(180), 2);
        Assert.Equal(At(30), At(-30), 3);
        Assert.True(At(10) < 5, $"10° off turns it {At(10):F1}°/s");
        Assert.True(At(30) > 25, $"30° off turns it {At(30):F1}°/s");
        for (var d = 0f; d < 180; d += 1)
            Assert.True(At(d + 1) >= At(d), $"the curve falls at {d}°");
    }

    /// <summary>A weave either side of forward, or a blip of the stick, doesn't move the view.</summary>
    [Fact]
    public void AWeaveOrABlipDoesntTurnTheView()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, new Vector2(0, 1));
        var at = Walk(enhanced, camera, world, Player, new Vector2(0, 1), 120);
        var look = LookAngle(camera);
        var furthest = 0f;
        void Watch() => furthest = MathF.Max(furthest, Off(LookAngle(camera), look));
        Vector2 Way(float degrees) => new(MathF.Sin(degrees * MathF.PI / 180), MathF.Cos(degrees * MathF.PI / 180));
        // 30° either side of forward, changing every sixth of a second, for two seconds.
        for (var k = 0; k < 12; k++)
            at = Walk(enhanced, camera, world, at, Way(k % 2 == 0 ? 30 : -30), 10, each: Watch);
        Assert.True(furthest < 4, $"a weave turned the view {furthest:F1}°");
        // A tenth of a second at 60° off, then forward again.
        at = Walk(enhanced, camera, world, at, new Vector2(0, 1), 60);
        (look, furthest) = (LookAngle(camera), 0);
        at = Walk(enhanced, camera, world, at, Way(60), 6, each: Watch);
        Walk(enhanced, camera, world, at, new Vector2(0, 1), 60, each: Watch);
        Assert.True(furthest < 4, $"a blip turned the view {furthest:F1}°");
    }

    /// <summary>A step on the spot hardly turns the view while he makes it: it comes round behind him only as far as he's really going.</summary>
    [Fact]
    public void AStepOnTheSpotHardlyTurnsTheView()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, new Vector2(0, 1));
        var at = Walk(enhanced, camera, world, Player, new Vector2(0, 1), 120);
        Stand(enhanced, camera, world, at, new Vector2(0, 1), 60);
        var look = LookAngle(camera);
        // A third of a unit back the way he came, at the lens.
        Walk(enhanced, camera, world, at, new Vector2(0, -1), 6, speed: 3);
        Assert.True(Off(LookAngle(camera), look) < 10, $"a step turned the view {Off(LookAngle(camera), look):F0}°");
    }

    /// <summary>
    /// Standing, it comes round behind the way he faces, from in front of him or from beside him, the short way and no
    /// faster than <see cref="TrekCameraTuning.StandTurn"/>.
    /// </summary>
    [Theory]
    [InlineData(0, -1)]
    [InlineData(1, 0)]
    public void StandingItComesRoundBehindTheWayHeFaces(float x, float z)
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, new Vector2(0, 1));
        var at = Walk(enhanced, camera, world, Player, new Vector2(0, 1), 120);
        // A step that way and he stands, facing it.
        var facing = new Vector2(x, z);
        at = Walk(enhanced, camera, world, at, facing, 6, speed: 3);
        // No faster than StandTurn, or than the boom was turning as the stick let go (it carries on, never quicker).
        var (last, fastest, first) = (enhanced.Yaw, 0f, -1f);
        Stand(enhanced, camera, world, at, facing, 600, () =>
        {
            var speed = Off(enhanced.Yaw, last) * 60;
            if (first < 0)
                first = speed;
            fastest = MathF.Max(fastest, speed);
            last = enhanced.Yaw;
        });
        var behind = MathF.Atan2(z, x) * 180 / MathF.PI;
        Assert.True(Off(LookAngle(camera), behind) < 15, $"the view rests {Off(LookAngle(camera), behind):F0}° off behind his facing");
        Assert.True(fastest <= MathF.Max(TrekCameraTuning.Default.StandTurn, first) + 1, $"it came round at {fastest:F0}°/s, from {first:F0}°/s");
        Assert.Equal(0, enhanced.Pan, 0.5f);
    }

    /// <summary>
    /// Walking at the lens it comes round behind him whatever is ahead: with a wall a few units on as with the way open
    /// (the rule that held it there hid a hallway's end and a cave's corners, the user's notes of Nov 21, 2026).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WalkingAtTheLensItComesRoundWhateverIsAhead(bool wall)
    {
        // He runs along +X to 9, the camera trailing at 4, then turns back a little aside of the way he came. The wall stands
        // across that way 5 on, beside the line he came along (from Z = 0.6), so neither he nor the camera has crossed it.
        var world = wall ? FlatWith(Worlds.Wall(4, 10, minZ: 0.6f)) : Worlds.Flat();
        var (enhanced, camera) = Arrived(world, new Vector2(1, 0));
        var at = Walk(enhanced, camera, world, Player, new Vector2(1, 0), 120);
        var look = LookAngle(camera);
        Walk(enhanced, camera, world, at, Vector2.Normalize(new Vector2(-1, 0.3f)), 60);
        Assert.True(Off(LookAngle(camera), look) > 40, $"a second at the lens turned the view {Off(LookAngle(camera), look):F0}°");
    }

    /// <summary>
    /// A lean moves the yaw's goal, as a stick held that far off forward would: the view comes round to it, he stays in the
    /// middle of it, and going straight the look doesn't lead.
    /// </summary>
    [Fact]
    public void ALeanTurnsTheViewAsAStickHeldOffForwardWould()
    {
        var world = Worlds.Flat();
        var (plain, plainCamera) = Arrived(world, new Vector2(0, 1));
        var (leaning, camera) = Arrived(world, new Vector2(0, 1));
        leaning.Leans.Add(new Lean(30));
        Walk(plain, plainCamera, world, Player, new Vector2(0, 1), 360);
        Walk(leaning, camera, world, Player, new Vector2(0, 1), 360);

        Assert.InRange(Off(LookAngle(camera), LookAngle(plainCamera)), 18, 31);
        // A lean shows where the way goes; the pan toward his trajectory, which would pull the look back off it, gives way.
        Assert.Equal(0, leaning.Pan, 1f);
        Assert.Equal(0, plain.Pan, 0.1f);
    }

    private sealed class Lean(float degrees) : ITrekCameraLean
    {
        public float Bound => 40;

        float ITrekCameraLean.Lean(Vector3 player, Vector2 travel, float yaw) => degrees;
    }

    /// <summary>Standing, the reach is on him and the look isn't panned.</summary>
    [Fact]
    public void StandingTheReachIsOnHim()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, new Vector2(0, 1));
        Stand(enhanced, camera, world, Player, new Vector2(0, 1), 120);
        Assert.Equal(0, enhanced.Reach, 3);
        Assert.Equal(0, enhanced.Pan, 3);
        Assert.True(Vector3.Distance(enhanced.ReachPoint, Player + new Vector3(0, 1.05f, 0)) < 0.01f);
    }

    /// <summary>Running straight, the reach grows with how long he has held his course, to about 2.2 s of his path; the look stays on him.</summary>
    [Fact]
    public void RunningStraightTheReachGrowsWithTime()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, new Vector2(0, 1));
        var at = Walk(enhanced, camera, world, Player, new Vector2(0, 1), 40);
        var early = enhanced.Reach;
        at = Walk(enhanced, camera, world, at, new Vector2(0, 1), 260);
        var t = TrekCameraTuning.Default;
        var most = 4.5f * (t.ReachNear + t.ReachGrow * t.ReachSteadyMost);
        Assert.True(early < most / 3, $"early reach {early:F2}");
        Assert.InRange(enhanced.Reach, most * 0.85f, most * 1.02f);
        Assert.True(enhanced.ReachPoint.Z > at.Z + most * 0.8f, "the reach isn't ahead of him");
        Assert.Equal(0, enhanced.Pan, 0.5f);
    }

    /// <summary>A steady turn: the way round a circle, at <paramref name="degrees"/> a second, a tick at a time.</summary>
    private static Vector3 Circle(EnhancedTrekCamera enhanced, FollowCamera camera, CollisionWorld world, Vector3 at, ref float angle, float degrees, int ticks,
        Action? each = null)
    {
        for (var i = 0; i < ticks; i++)
        {
            angle += degrees / 60;
            var way = new Vector2(MathF.Cos(angle * MathF.PI / 180), MathF.Sin(angle * MathF.PI / 180));
            at = Walk(enhanced, camera, world, at, way, 1);
            each?.Invoke();
        }
        return at;
    }

    /// <summary>
    /// Beginning a turn brings the reach in; holding the turn lets it out again along the arc (as steady as a straight road),
    /// and the look frames him and the point: panned toward it, within its most, and the boom drawn out.
    /// </summary>
    [Fact]
    public void BeginningATurnBringsTheReachInAndHoldingItLetsItOutAlongTheArc()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, new Vector2(1, 0));
        var at = Walk(enhanced, camera, world, Player, new Vector2(1, 0), 240);
        var straight = enhanced.Reach;
        var angle = 0f;
        var least = float.MaxValue;
        at = Circle(enhanced, camera, world, at, ref angle, 60, 60, () => least = MathF.Min(least, enhanced.Reach));
        Assert.True(least < straight * 0.7f, $"beginning the turn left the reach {least:F2} of {straight:F2}");
        at = Circle(enhanced, camera, world, at, ref angle, 60, 240);
        Assert.True(enhanced.Steady > 2, $"a held turn is steady for {enhanced.Steady:F1} s");
        // Out along the arc, as far as its most round (90° of a 60°/s turn: 1.5 s).
        Assert.True(enhanced.Reach > 4.5f * 1.3f, $"held, the reach is {enhanced.Reach:F2}");
        var radius = 4.5f / (60 * MathF.PI / 180);
        var centre = at + new Vector3(-MathF.Sin(angle * MathF.PI / 180), 0, MathF.Cos(angle * MathF.PI / 180)) * radius;
        var flat = new Vector2(enhanced.ReachPoint.X - centre.X, enhanced.ReachPoint.Z - centre.Z).Length();
        Assert.True(MathF.Abs(flat - radius) < 0.8f, $"the reach point is {flat:F2} from the turn's centre, its radius {radius:F2}");
        // The look is panned toward it, the way he turns, and the boom drawn out.
        Assert.InRange(enhanced.Pan, 3, TrekCameraTuning.Default.ReachPanMost + 0.01f);
        Assert.True(enhanced.Arm > TrekCameraTuning.Default.OutdoorLength + 0.2f, $"the boom is {enhanced.Arm:F2} long");
    }

    /// <summary>A tap of the stick, a sixth of a second aside, doesn't pan the look.</summary>
    [Fact]
    public void ATapDoesntPanTheLook()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, new Vector2(0, 1));
        Stand(enhanced, camera, world, Player, new Vector2(0, 1), 60);
        var most = 0f;
        var at = Walk(enhanced, camera, world, Player, new Vector2(1, 0), 10, speed: 3, each: () => most = MathF.Max(most, MathF.Abs(enhanced.Pan)));
        Stand(enhanced, camera, world, at, new Vector2(1, 0), 120, () => most = MathF.Max(most, MathF.Abs(enhanced.Pan)));
        Assert.True(most < 2, $"a tap panned the look {most:F1}°");
    }

    /// <summary>A wall ahead stops the reach short of it.</summary>
    [Fact]
    public void AWallAheadStopsTheReachShort()
    {
        // He runs along +X toward a wall at X = 8 for a second and a half, to 6.75: the reach, wanting several units, stops short of it.
        var world = FlatWith(Worlds.Wall(8, 10));
        var (enhanced, camera) = Arrived(world, new Vector2(1, 0));
        Walk(enhanced, camera, world, Player, new Vector2(1, 0), 90);
        Assert.True(enhanced.ReachPoint.X < 8 - TrekCameraTuning.Default.Radius + 0.01f, $"the reach point at {enhanced.ReachPoint} is past the wall");
        Assert.True(enhanced.ReachPoint.X > 6.75f, $"the reach point at {enhanced.ReachPoint} isn't ahead of him");
    }

    /// <summary>
    /// His path ahead (<see cref="EnhancedTrekCamera.PathAhead"/>), the model of where he's going, follows his arc in a held turn
    /// rather than going straight on.
    /// </summary>
    [Fact]
    public void ThePathAheadFollowsTheArcInABend()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, new Vector2(1, 0));
        var angle = 0f;
        var at = Circle(enhanced, camera, world, Player, ref angle, 90, 240);
        var radius = 4.5f / (90 * MathF.PI / 180);
        var centre = at + new Vector3(-MathF.Sin(angle * MathF.PI / 180), 0, MathF.Cos(angle * MathF.PI / 180)) * radius;
        var ahead = enhanced.PathAhead(at, 0.6f);
        var flat = new Vector2(ahead.X - centre.X, ahead.Z - centre.Z).Length();
        Assert.True(MathF.Abs(flat - radius) < 0.3f, $"0.6 s ahead is {flat:F2} from the turn's centre, its radius {radius:F2}");
        Assert.True(Vector3.Distance(ahead, at) > 2, "the path ahead didn't go anywhere");
    }

    /// <summary>
    /// The walker the player is: the stick held <paramref name="degrees"/> off forward, forward being the view's look, for
    /// <paramref name="ticks"/> on open ground. The view's turn rate, degrees a second, over the last half second.
    /// </summary>
    private static float HeldStick(TrekCameraTuning tuning, float degrees, int ticks = 300)
    {
        var world = Worlds.Flat();
        var camera = new FollowCamera(Player, new Vector2(0, 1));
        var enhanced = new EnhancedTrekCamera { Tuning = tuning };
        enhanced.Arrive(camera, world, null, Player, new Vector2(0, 1), interior: false, kept: false);
        var at = Player;
        var (sin, cos) = MathF.SinCos(degrees * MathF.PI / 180);
        var looks = new List<float>();
        for (var i = 0; i < ticks; i++)
        {
            var look = Vector2.Normalize(camera.LookXZ);
            var way = new Vector2(look.X * cos - look.Y * sin, look.X * sin + look.Y * cos);
            at += new Vector3(way.X, 0, way.Y) * (4.5f / 60);
            enhanced.Step(camera, world, null, at, way, interior: false, Vector2.Zero);
            looks.Add(LookAngle(camera));
        }
        return Off(looks[^1], looks[^31]) * 2;
    }

    /// <summary>
    /// The stick being the look's, the pan toward the reach sharpens a held shallow stick (the boom's error is the stick's angle
    /// plus the pan): bounded, so a stick held 10° off turns the view under 12°/s, and 20° off under 45°/s, after five seconds.
    /// </summary>
    [Fact]
    public void AHeldShallowStickStaysGentleWithTheReach()
    {
        var on = TrekCameraTuning.Default;
        // Measured Nov 21, 2026 (ReachShare 0.4): held 10°, 20°, 30° turn the view 8.1, 35.0, 51.5°/s with the reach;
        // 2.4, 12.1, 25.9°/s without it.
        Assert.True(HeldStick(on, 10) < 12, $"held 10°: {HeldStick(on, 10):F1}°/s");
        Assert.True(HeldStick(on, 20) < 45, $"held 20°: {HeldStick(on, 20):F1}°/s");
    }

    /// <summary>
    /// Coming to rest is one motion: from the tick the stick lets go the boom's turn never quickens and slows by no more than its
    /// brake a tick; the look turns back at most once, and slowly; the pan and the draw-out come home together.
    /// </summary>
    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    public void ComingToRestIsOneMotion(float degrees)
    {
        var world = Worlds.Flat();
        var t = TrekCameraTuning.Default;
        var camera = new FollowCamera(Player, new Vector2(0, 1));
        var enhanced = new EnhancedTrekCamera();
        enhanced.Arrive(camera, world, null, Player, new Vector2(0, 1), interior: false, kept: false);
        var at = Player;
        var (sin, cos) = MathF.SinCos(degrees * MathF.PI / 180);
        var way = Vector2.UnitY;
        for (var i = 0; i < 150; i++)
        {
            var look = Vector2.Normalize(camera.LookXZ);
            way = new Vector2(look.X * cos - look.Y * sin, look.X * sin + look.Y * cos);
            at += new Vector3(way.X, 0, way.Y) * (4.5f / 60);
            enhanced.Step(camera, world, null, at, way, interior: false, Vector2.Zero);
        }
        Assert.True(MathF.Abs(enhanced.Pan) > 0.3f, $"it wasn't panned as the stick let go ({enhanced.Pan:F2})");
        var (yaw, look0) = (enhanced.Yaw, LookAngle(camera));
        float? speed = null;
        int? sign = null;
        var changes = 0;
        var fastestBack = 0f;
        for (var i = 0; i < 360; i++)
        {
            enhanced.Step(camera, world, null, at, way, interior: false, Vector2.Zero, walking: false);
            var v = MathF.IEEERemainder(enhanced.Yaw - yaw, 360) * 60;
            if (speed is { } before)
            {
                Assert.True(MathF.Abs(v) <= MathF.Abs(before) + 0.05f, $"tick {i}: the yaw quickened from {before:F1} to {v:F1}°/s");
                Assert.True(MathF.Abs(v - before) <= t.StopBrake / 60 + 0.05f, $"tick {i}: the yaw's speed stepped {MathF.Abs(v - before):F1}°/s");
            }
            speed = v;
            yaw = enhanced.Yaw;
            var l = MathF.IEEERemainder(LookAngle(camera) - look0, 360) * 60;
            look0 = LookAngle(camera);
            if (MathF.Abs(l) > 0.05f)
            {
                var s = MathF.Sign(l);
                if (sign is { } was && s != was)
                    changes++;
                if (sign is not null && s != sign || changes > 0)
                    fastestBack = MathF.Max(fastestBack, MathF.Abs(l));
                sign = s;
            }
        }
        Assert.True(changes <= 1, $"the look turned back {changes} times");
        Assert.True(fastestBack <= t.ReachBack + 0.5f, $"it turned back at {fastestBack:F1}°/s");
        Assert.True(MathF.Abs(enhanced.Pan) < 0.5f && enhanced.Reach < 0.1f, $"pan {enhanced.Pan:F2}°, reach {enhanced.Reach:F2} six seconds on");
        Assert.Equal(t.OutdoorLength, enhanced.Arm, 0.1f);
    }

    /// <summary>
    /// A turn coming to rest lands: the stick let go with the view turning gently, the yaw's speed fades out over a quarter of
    /// a second and more rather than stopping dead in a tick or two (the fifth round: "just needs a tad more deceleration right
    /// at the end"), each tick's fall no more than its landing allows.
    /// </summary>
    [Theory]
    [InlineData(12)]
    [InlineData(18)]
    public void ATurnComingToRestLands(float degrees)
    {
        var world = Worlds.Flat();
        var t = TrekCameraTuning.Default;
        var camera = new FollowCamera(Player, new Vector2(0, 1));
        var enhanced = new EnhancedTrekCamera();
        enhanced.Arrive(camera, world, null, Player, new Vector2(0, 1), interior: false, kept: false);
        var at = Player;
        var (sin, cos) = MathF.SinCos(degrees * MathF.PI / 180);
        var way = Vector2.UnitY;
        var yaw = enhanced.Yaw;
        var speed = 0f;
        for (var i = 0; i < 240; i++)
        {
            var look = Vector2.Normalize(camera.LookXZ);
            way = new Vector2(look.X * cos - look.Y * sin, look.X * sin + look.Y * cos);
            at += new Vector3(way.X, 0, way.Y) * (4.5f / 60);
            enhanced.Step(camera, world, null, at, way, interior: false, Vector2.Zero);
            speed = MathF.Abs(MathF.IEEERemainder(enhanced.Yaw - yaw, 360)) * 60;
            yaw = enhanced.Yaw;
        }
        Assert.True(speed is > 3 and < 30, $"the view was turning at {speed:F1}°/s as the stick let go");
        var from = speed;
        var ticks = 0;
        for (var i = 0; i < 180; i++)
        {
            enhanced.Step(camera, world, null, at, way, interior: false, Vector2.Zero, walking: false);
            var v = MathF.Abs(MathF.IEEERemainder(enhanced.Yaw - yaw, 360)) * 60;
            yaw = enhanced.Yaw;
            // No harder than the landing: the stop's brake, or under it the fade's share of its speed.
            var most = MathF.Min(t.StopBrake, speed / t.StopFade);
            Assert.True(speed - v <= most / 60 + 0.05f, $"tick {i}: from {speed:F2} to {v:F2}°/s, a fall of {(speed - v) * 60:F0}°/s² where its landing is {most:F0}");
            Assert.True(v <= speed + 0.05f, $"tick {i}: it quickened from {speed:F2} to {v:F2}°/s");
            if (v > 0.5f)
                ticks++;
            speed = v;
        }
        Assert.True(speed < 0.05f, $"it was still turning at {speed:F2}°/s three seconds on");
        Assert.True(ticks >= 12, $"from {from:F1}°/s it was under half a degree a second in {ticks} ticks");
    }

    /// <summary>
    /// Where a settle carries the boom on behind the way he faces as the stick lets go, the look slows once with it: the pan
    /// comes home in step with the boom's turn, so the look doesn't stop while the pan is spent and then go on with the boom.
    /// </summary>
    [Fact]
    public void ASettleCarriedOnSlowsTheLookOnce()
    {
        var world = Worlds.Flat();
        var t = TrekCameraTuning.Default;
        var camera = new FollowCamera(Player, new Vector2(0, 1));
        var enhanced = new EnhancedTrekCamera();
        enhanced.Arrive(camera, world, null, Player, new Vector2(0, 1), interior: false, kept: false);
        var at = Player;
        var (sin, cos) = MathF.SinCos(27 * MathF.PI / 180);
        var way = Vector2.UnitY;
        var yaw = enhanced.Yaw;
        var boom = 0f;
        for (var i = 0; i < 300; i++)
        {
            var look = Vector2.Normalize(camera.LookXZ);
            way = new Vector2(look.X * cos - look.Y * sin, look.X * sin + look.Y * cos);
            at += new Vector3(way.X, 0, way.Y) * (4.5f / 60);
            enhanced.Step(camera, world, null, at, way, interior: false, Vector2.Zero);
            boom = MathF.Abs(MathF.IEEERemainder(enhanced.Yaw - yaw, 360)) * 60;
            yaw = enhanced.Yaw;
        }
        Assert.True(boom > 15 && MathF.Abs(enhanced.Pan) > 3, $"the boom turned at {boom:F1}°/s with the look panned {enhanced.Pan:F1}° as the stick let go");
        var look0 = LookAngle(camera);
        var rates = new List<float>();
        for (var i = 0; i < 300; i++)
        {
            enhanced.Step(camera, world, null, at, way, interior: false, Vector2.Zero, walking: false);
            rates.Add(MathF.Abs(MathF.IEEERemainder(LookAngle(camera) - look0, 360)) * 60);
            look0 = LookAngle(camera);
        }
        // The look's speed, a tenth of a second at a time, never picks up again by more than a degree a second.
        var least = float.MaxValue;
        for (var i = 0; i + 6 <= rates.Count; i += 6)
        {
            var mean = rates.Skip(i).Take(6).Average();
            Assert.True(mean <= least + 1, $"{i / 60f:F2} s on the look turned at {mean:F1}°/s, having slowed to {least:F1}");
            least = MathF.Min(least, mean);
        }
        Assert.True(rates[^1] < 0.05f && MathF.Abs(enhanced.Pan) < 0.5f, $"five seconds on the look turned at {rates[^1]:F2}°/s, panned {enhanced.Pan:F2}°");
    }

    /// <summary>
    /// Standing beside furniture (a wall 2.5 off the way round), the settle behind the way he faces doesn't take the boom round
    /// through it at the cost of its length: the view stays where it is.
    /// </summary>
    [Fact]
    public void StandingBesideFurnitureTheSettleDoesntRunTheBoomThroughIt()
    {
        // A wall along Z = -2.5, beside the line he walks along +X; he stops facing +Z, so behind the way he faces is toward it.
        var world = Worlds.Flat();
        world.Add(Worlds.Chunk(1), Worlds.Wall(-2.5f, 10).Select(t => t with { A = Swap(t.A), B = Swap(t.B), C = Swap(t.C) }), Vector3.Zero);
        var (enhanced, camera) = Arrived(world, new Vector2(1, 0));
        var at = Walk(enhanced, camera, world, Player, new Vector2(1, 0), 120);
        at = Walk(enhanced, camera, world, at, new Vector2(0, 1), 3, speed: 2);
        var least = float.MaxValue;
        Stand(enhanced, camera, world, at, new Vector2(0, 1), 300, () => least = MathF.Min(least, enhanced.Arm));
        Assert.True(Off(enhanced.Yaw, 180) < 30, $"the view went round to {enhanced.Yaw:F0}°");
        Assert.True(least > 3.5f, $"the arm came in to {least:F2}");

        static Vector3 Swap(Vector3 v) => new(v.Z, v.Y, v.X);
    }

    /// <summary>A ramp falling 1 in 2 (27°) along +Z from the origin, with walls across it every 3 units or none.</summary>
    private static CollisionWorld Descent(bool closedIn)
    {
        var world = new CollisionWorld();
        var triangles = new List<Plugins.Assets.CollisionTriangle>
        {
            Worlds.Triangle(new(-20, 10, -20), new(-20, -30, 60), new(20, 10, -20)),
            Worlds.Triangle(new(20, 10, -20), new(-20, -30, 60), new(20, -30, 60)),
        };
        if (closedIn)
            for (var z = 3f; z < 60; z += 3)
            {
                triangles.Add(Worlds.Triangle(new(-20, -40, z), new(-20, 20, z), new(20, -40, z)));
                triangles.Add(Worlds.Triangle(new(20, -40, z), new(-20, 20, z), new(20, 20, z)));
            }
        world.Add(Worlds.Chunk(1), triangles, Vector3.Zero);
        return world;
    }

    /// <summary>
    /// Going down a slope in the open the boom lowers, the camera resting toward the slope behind him, and the look isn't
    /// tilted down at it (the user's design of Nov 21, 2026); closed in, as in a stairwell, the look tilts down the stair.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GoingDownTheBoomLowersInTheOpenAndTheLookTiltsDownOnlyClosedIn(bool closedIn)
    {
        var world = Descent(closedIn);
        var camera = new FollowCamera(new Vector3(0, 0.9f, 0), new Vector2(0, 1));
        var enhanced = new EnhancedTrekCamera { Tuning = TrekCameraTuning.Default with { BoomLimits = "none" } };
        var at = new Vector3(0, 0.9f, 0);
        enhanced.Arrive(camera, new CollisionWorld(), null, at, new Vector2(0, 1), interior: false, kept: false);
        for (var i = 0; i < 180; i++)
        {
            at += new Vector3(0, -0.5f, 1) * (4f / 60);
            enhanced.Step(camera, world, null, at, new Vector2(0, 1), interior: false, Vector2.Zero);
        }
        var t = TrekCameraTuning.Default;
        if (closedIn)
        {
            Assert.True(enhanced.Tilt < -8, $"closed in, the look tilted {enhanced.Tilt:F1}°");
            Assert.True(enhanced.Tilt >= -t.TiltDown - 0.01f);
            Assert.True(enhanced.SlopePitch >= 0, $"closed in, the boom's pitch went {enhanced.SlopePitch:F1}°");
        }
        else
        {
            Assert.Equal(0, enhanced.Tilt, 1f);
            Assert.True(enhanced.SlopePitch < 0, $"in the open the boom's pitch went {enhanced.SlopePitch:F1}°");
            Assert.True(enhanced.SlopePitch >= -t.DescendMost - 0.01f);
            // And the camera is over the slope behind him: the slope there is a half of how far back it is above his feet.
            var back = at.Z - camera.Position.Z;
            Assert.True(camera.Position.Y > at.Y - 0.9f + back / 2 + 0.3f, "the camera is in the slope behind him");
        }
    }

    /// <summary>
    /// The pan's dead zone (the user's note of Nov 21, 2026: "two systems fighting... left and then right when I'm just running
    /// in a straight line"): a weave of a few degrees either side of forward on a straight run barely moves the look, where the
    /// pan as it was, a share of the reach's angle at once, swung it to and fro.
    /// </summary>
    [Fact]
    public void AWeaveOnAStraightRunHardlyPansTheLook()
    {
        float Weave(TrekCameraTuning tuning)
        {
            var world = Worlds.Flat();
            var camera = new FollowCamera(Player, new Vector2(0, 1));
            var enhanced = new EnhancedTrekCamera { Tuning = tuning };
            enhanced.Arrive(camera, world, null, Player, new Vector2(0, 1), interior: false, kept: false);
            var at = Walk(enhanced, camera, world, Player, new Vector2(0, 1), 180);
            var most = 0f;
            for (var i = 0; i < 240; i++)
            {
                // Six degrees either way, a 0.7 s correction each.
                var a = 6 * MathF.PI / 180 * MathF.Sin(i * 2 * MathF.PI / 84);
                var look = Vector2.Normalize(camera.LookXZ);
                var way = new Vector2(look.X * MathF.Cos(a) - look.Y * MathF.Sin(a), look.X * MathF.Sin(a) + look.Y * MathF.Cos(a));
                at += new Vector3(way.X, 0, way.Y) * (4.5f / 60);
                enhanced.Step(camera, world, null, at, way, interior: false, Vector2.Zero);
                most = MathF.Max(most, MathF.Abs(enhanced.Pan));
            }
            return most;
        }
        var now = Weave(TrekCameraTuning.Default);
        var without = Weave(TrekCameraTuning.Default with { ReachPanDead = 0, ReachPanFull = 0.001f });
        Assert.True(now < 0.5f, $"the weave panned the look {now:F2}°");
        Assert.True(without > 3 * now, $"without the dead zone it panned {without:F2}° against {now:F2}°");
    }

    /// <summary>The pan's curve: nothing inside the dead zone, the whole share from the full angle, rising between.</summary>
    [Fact]
    public void ThePansCurveHasADeadZone()
    {
        var enhanced = new EnhancedTrekCamera();
        var t = enhanced.Tuning;
        float At(float degrees) => enhanced.PanCurve(degrees * MathF.PI / 180) * 180 / MathF.PI;
        Assert.Equal(0, At(t.ReachPanDead - 1), 3);
        Assert.Equal(t.ReachShare * 40, At(40), 2);
        Assert.Equal(-At(20), At(-20), 3);
        Assert.True(At(25) >= 0.8f * t.ReachShare * 25, $"25° pans {At(25):F1}°");
        for (var d = 0f; d < 60; d += 1)
            Assert.True(At(d + 1) >= At(d), $"the curve falls at {d}°");
    }

    /// <summary>
    /// The lock-in (the user's note of Nov 21, 2026: "locked into an angle following Alaron, and that lock in angle felt a tad
    /// hard"): with the stick held and eased back to near forward after a wide turn, the boom's turn eases down to what the curve
    /// asks rather than stopping with it, braking no harder than <see cref="TrekCameraTuning.TurnHeldBrake"/>, and doesn't turn
    /// back past forward.
    /// </summary>
    [Fact]
    public void TheBoomEasesIntoItsArrival()
    {
        var world = Worlds.Flat();
        var t = TrekCameraTuning.Default;
        var camera = new FollowCamera(Player, new Vector2(0, 1));
        var enhanced = new EnhancedTrekCamera();
        enhanced.Arrive(camera, world, null, Player, new Vector2(0, 1), interior: false, kept: false);
        var at = Walk(enhanced, camera, world, Player, new Vector2(0, 1), 120);
        Vector2 Off(float degrees)
        {
            var look = Vector2.Normalize(camera.LookXZ);
            var (sin, cos) = MathF.SinCos(degrees * MathF.PI / 180);
            return new Vector2(look.X * cos - look.Y * sin, look.X * sin + look.Y * cos);
        }
        // Held 60° off for a second, then eased to 2° off: the view turns quickly, then comes down to rest.
        for (var i = 0; i < 60; i++)
        {
            var way = Off(60);
            at += new Vector3(way.X, 0, way.Y) * (4.5f / 60);
            enhanced.Step(camera, world, null, at, way, interior: false, Vector2.Zero);
        }
        var yaw = enhanced.Yaw;
        float? speed = null;
        var (fastest, hardest, fallTicks, reversed, offLater) = (0f, 0f, 0, false, 0f);
        for (var i = 0; i < 120; i++)
        {
            var way = Off(2);
            at += new Vector3(way.X, 0, way.Y) * (4.5f / 60);
            enhanced.Step(camera, world, null, at, way, interior: false, Vector2.Zero);
            var v = MathF.IEEERemainder(enhanced.Yaw - yaw, 360) * 60;
            yaw = enhanced.Yaw;
            if (speed is { } before)
            {
                hardest = MathF.Max(hardest, (MathF.Abs(before) - MathF.Abs(v)) * 60);
                reversed |= MathF.Abs(before) > 1 && MathF.Sign(v) != MathF.Sign(before) && MathF.Abs(v) > 3;
            }
            fastest = MathF.Max(fastest, MathF.Abs(v));
            if (fastest > 40 && MathF.Abs(v) > 5)
                fallTicks++;
            speed = v;
            if (i == 40)
                offLater = enhanced.YawOff;
        }
        // Two thirds of a second on it has arrived, inside the curve's dead angle: the old brake stopped it 8° short and left it there.
        Assert.True(offLater < t.TurnDead, $"{offLater:F1}° off its goal two thirds of a second on");
        Assert.True(fastest > 40, $"the wide turn turned at {fastest:F0}°/s");
        Assert.True(hardest <= t.TurnHeldBrake + 2, $"it braked at {hardest:F0}°/s²");
        Assert.True(fallTicks >= 10, $"it fell from 40°/s to under 5 in {fallTicks} ticks");
        Assert.False(reversed, "it turned back past its goal");
    }

    /// <summary>Flat ground with a tall round hill at the origin, <paramref name="radius"/> across, its sides facing both ways.</summary>
    private static CollisionWorld Hill(float radius, int sides = 24)
    {
        var world = Worlds.Flat();
        var tris = new List<CollisionTriangle>();
        var up = new Vector3(0, 12, 0);
        for (var k = 0; k < sides; k++)
        {
            var (a0, a1) = (k * 2 * MathF.PI / sides, (k + 1) * 2 * MathF.PI / sides);
            var p0 = new Vector3(MathF.Cos(a0) * radius, 0, MathF.Sin(a0) * radius);
            var p1 = new Vector3(MathF.Cos(a1) * radius, 0, MathF.Sin(a1) * radius);
            tris.Add(Worlds.Triangle(p0, p1, p0 + up));
            tris.Add(Worlds.Triangle(p0 + up, p1, p1 + up));
            tris.Add(Worlds.Triangle(p0, p0 + up, p1));
            tris.Add(Worlds.Triangle(p0 + up, p1 + up, p1));
        }
        world.Add(Worlds.Chunk(1), tris, Vector3.Zero);
        return world;
    }

    /// <summary>
    /// Round a ring <paramref name="radius"/> about the origin, counter-clockwise, his path given (not steered) for
    /// <paramref name="ticks"/>: the sight lean's most, the share of the second half the reach's point was hidden, and the lean at the end.
    /// </summary>
    private static (float Most, float Hidden, float Final) RoundTheHill(TrekCameraTuning tuning, CollisionWorld world, float radius, int ticks)
    {
        var start = new Vector3(radius, 0.5f, 0);
        var camera = new FollowCamera(start, new Vector2(0, 1));
        var enhanced = new EnhancedTrekCamera { Tuning = tuning };
        enhanced.Arrive(camera, world, null, start, new Vector2(0, 1), interior: false, kept: false);
        var (most, hidden) = (0f, 0);
        for (var i = 0; i < ticks; i++)
        {
            var a = i * 4.5f / 60 / radius;
            var at = new Vector3(MathF.Cos(a) * radius, 0.5f, MathF.Sin(a) * radius);
            var way = new Vector2(-MathF.Sin(a), MathF.Cos(a));
            enhanced.Step(camera, world, null, at, way, interior: false, Vector2.Zero);
            most = MathF.Max(most, MathF.Abs(enhanced.SightLean));
            if (i >= ticks / 2 && enhanced.ReachHidden)
                hidden++;
        }
        return (most, hidden / (ticks / 2f), enhanced.SightLean);
    }

    /// <summary>
    /// The sight lean (the user's note of Nov 21, 2026: the look ahead's point "occluded by the hill to the left... if the camera
    /// were shifted around Alaron so that we could see where it landed"): running round a hill's foot, the hill on the inside of
    /// his bend hides where he's going, and the boom comes round toward the outside of the bend, within its bound, so the point
    /// is hidden less.
    /// </summary>
    [Fact]
    public void RoundAHillTheBoomComesRoundToSeeWhereHesGoing()
    {
        var world = Hill(10);
        var t = TrekCameraTuning.Default;
        var without = RoundTheHill(t with { SightBound = 0.001f }, world, 12, 600);
        var with = RoundTheHill(t, world, 12, 600);
        Assert.True(without.Hidden > 0.3f, $"the hill hid the point {without.Hidden:P0} of the time without the lean");
        Assert.True(with.Most > 5, $"the sight lean came to {with.Most:F1}°");
        Assert.True(with.Most <= t.SightBound + 0.01f, $"the sight lean passed its bound: {with.Most:F1}°");
        // Counter-clockwise his travel turns toward +angle, and the outside of the bend is the same sign.
        Assert.True(with.Final > 0, $"it leaned {with.Final:F1}°, toward the inside of the bend");
        Assert.True(with.Hidden < without.Hidden - 0.15f, $"hidden {with.Hidden:P0} with it, {without.Hidden:P0} without");
    }

    /// <summary>On a straight road past posts that hide the point for a moment, and round a ring in the open, the sight lean never starts.</summary>
    [Fact]
    public void TheSightLeanIsntAskedOnAStraightRoadOrForAPost()
    {
        var world = Worlds.Flat();
        var posts = new List<CollisionTriangle>();
        foreach (var z in new[] { 12f, 24f, 36f })
            posts.AddRange(Worlds.Wall(0.8f, 4, z - 0.3f, z + 0.3f).Concat(Worlds.Wall(-0.8f, 4, z - 0.3f, z + 0.3f)));
        world.Add(Worlds.Chunk(2), posts, Vector3.Zero);
        var (enhanced, camera) = Arrived(world, new Vector2(0, 1));
        var most = 0f;
        Walk(enhanced, camera, world, Player, new Vector2(0, 1), 540, each: () => most = MathF.Max(most, MathF.Abs(enhanced.SightLean)));
        Assert.Equal(0, most, 3);
        var open = RoundTheHill(TrekCameraTuning.Default, Worlds.Flat(), 7.5f, 600);
        Assert.Equal(0, open.Most, 3);
    }

    // The yaw's states (TrekCameraState), each entered as the doc's section 3 says, driven through Arrive and Step.

    /// <summary>An arrival holds till he walks; setting off with the view behind him, it trails; letting go, it stops, and at rest it stands.</summary>
    [Fact]
    public void AnArrivalHoldsThenTrailsStopsAndStands()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, Vector2.UnitX);
        Stand(enhanced, camera, world, Player, Vector2.UnitX, 60);
        Assert.Equal(TrekCameraState.Hold, enhanced.State);
        var at = Walk(enhanced, camera, world, Player, Vector2.UnitX, 60);
        Assert.Equal(TrekCameraState.Trail, enhanced.State);
        Stand(enhanced, camera, world, at, Vector2.UnitX, 1);
        Assert.Equal(TrekCameraState.Stop, enhanced.State);
        var ticks = 0;
        for (; ticks < 120 && enhanced.State == TrekCameraState.Stop; ticks++)
            Stand(enhanced, camera, world, at, Vector2.UnitX, 1);
        // The view was already at rest behind him: it stands at once, having been at rest StandWait.
        Assert.Equal(TrekCameraState.Stand, enhanced.State);
        Assert.InRange(ticks, 1, 2);
        Walk(enhanced, camera, world, at, Vector2.UnitX, 30);
        Assert.Equal(TrekCameraState.Trail, enhanced.State);
    }

    /// <summary>A view he didn't choose, far off behind where he goes, swings as he sets off and trails once it's behind him.</summary>
    [Fact]
    public void AnUnchosenViewSwingsThenTrails()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, Vector2.UnitX);
        camera.PlaceAt(new Vector3(5, 2, 0));
        camera.AimAt(Player + new Vector3(0, 1.05f, 0));
        var at = Player;
        var states = new List<TrekCameraState>();
        var most = 0f;
        var yaw = 0f;
        for (var i = 0; i < 300; i++)
        {
            at = Walk(enhanced, camera, world, at, Vector2.UnitX, 1);
            states.Add(enhanced.State);
            // The first tick takes the camera up where it was put: a cut, not a turn.
            if (i > 0)
                most = MathF.Max(most, MathF.Abs(MathF.IEEERemainder(enhanced.Yaw - yaw, 360)) * 60);
            yaw = enhanced.Yaw;
        }
        Assert.Contains(TrekCameraState.Swing, states);
        Assert.Equal(TrekCameraState.Trail, states[^1]);
        // Hold, then the swing, then the trail: it changes hands twice.
        Assert.Equal([TrekCameraState.Hold, TrekCameraState.Swing, TrekCameraState.Trail], states.Prepend(TrekCameraState.Hold).Distinct());
        Assert.True(Off(enhanced.Yaw, 180) < 10, $"it came round to {enhanced.Yaw:F0}°");
        // Rule 2: never past the yaw's most.
        Assert.True(most <= TrekCameraTuning.Default.TurnMost + 0.5f, $"it turned at {most:F1}°/s");
    }

    /// <summary>Stopping in the middle of a swing, the swing ends: the view stops with him, and walking on again it trails.</summary>
    [Fact]
    public void StoppingMidSwingStopsTheSwing()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, Vector2.UnitX);
        camera.PlaceAt(new Vector3(5, 2, 0));
        camera.AimAt(Player + new Vector3(0, 1.05f, 0));
        var at = Player;
        for (var i = 0; i < 80 && enhanced.State != TrekCameraState.Swing; i++)
            at = Walk(enhanced, camera, world, at, Vector2.UnitX, 1);
        at = Walk(enhanced, camera, world, at, Vector2.UnitX, 10);
        Assert.Equal(TrekCameraState.Swing, enhanced.State);
        Stand(enhanced, camera, world, at, Vector2.UnitX, 1);
        Assert.Equal(TrekCameraState.Stop, enhanced.State);
        Walk(enhanced, camera, world, at, Vector2.UnitX, 10);
        Assert.Equal(TrekCameraState.Trail, enhanced.State);
    }

    /// <summary>
    /// His travel turning far from where a swing was going, the turn is his own: the swing hands over to the trail, and the way round
    /// it chose is kept.
    /// </summary>
    [Fact]
    public void HisOwnTurnDuringASwingIsATrail()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, Vector2.UnitX);
        camera.PlaceAt(new Vector3(5, 2, 0));
        camera.AimAt(Player + new Vector3(0, 1.05f, 0));
        var at = Player;
        for (var i = 0; i < 80 && enhanced.State != TrekCameraState.Swing; i++)
            at = Walk(enhanced, camera, world, at, Vector2.UnitX, 1);
        Assert.Equal(TrekCameraState.Swing, enhanced.State);
        var states = new List<TrekCameraState>();
        // Off to his left and back: his travel turns 120° from where the swing was going.
        Walk(enhanced, camera, world, at, new Vector2(-0.5f, 0.866f), 60, each: () => states.Add(enhanced.State));
        Assert.Contains(TrekCameraState.Trail, states);
        Assert.DoesNotContain(TrekCameraState.Stop, states);
    }

    /// <summary>His hand on the camera takes it at once; the wait up, the view he set holds while he stands and trails once he walks.</summary>
    [Fact]
    public void HisHandHoldsTheViewHeSet()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, Vector2.UnitX);
        var at = Walk(enhanced, camera, world, Player, Vector2.UnitX, 60);
        enhanced.Step(camera, world, null, at, Vector2.UnitX, interior: false, new Vector2(1, 0), walking: false);
        Assert.Equal(TrekCameraState.Hand, enhanced.State);
        for (var i = 0; i < 20; i++)
            enhanced.Step(camera, world, null, at, Vector2.UnitX, interior: false, new Vector2(1, 0), walking: false);
        var set = enhanced.Yaw;
        Stand(enhanced, camera, world, at, Vector2.UnitX, (int)(TrekCameraTuning.Default.InputWait * 60) + 120);
        Assert.Equal(TrekCameraState.Hold, enhanced.State);
        Assert.Equal(set, enhanced.Yaw, 0.01f);
        Walk(enhanced, camera, world, at, Vector2.UnitX, 30);
        Assert.Equal(TrekCameraState.Trail, enhanced.State);
    }

    /// <summary>
    /// Letting go mid-turn with behind the way he faces ahead of the turn, the stop carries on there, slowing all the way; letting go
    /// with the view at rest and him facing well round, the stand settles behind him from rest within StandTurn.
    /// </summary>
    [Fact]
    public void AStopCarriesOnAndAStandSettles()
    {
        var world = Worlds.Flat();
        var t = TrekCameraTuning.Default;
        var (enhanced, camera) = Arrived(world, Vector2.UnitX);
        var at = Walk(enhanced, camera, world, Player, Vector2.UnitX, 90);
        // A sharp turn to +Z: the view turns after him; let go while it's still turning.
        at = Walk(enhanced, camera, world, at, Vector2.UnitY, 12);
        Assert.True(MathF.Abs(enhanced.TurnAccel) > 0 || enhanced.TurnCap > t.StopTurning);
        var speeds = new List<float>();
        var yaw = enhanced.Yaw;
        // It carries on from the speed it had, slowing evenly all the way: from a slow turn, a long way.
        Stand(enhanced, camera, world, at, Vector2.UnitY, 600, () =>
        {
            speeds.Add(MathF.Abs(MathF.IEEERemainder(enhanced.Yaw - yaw, 360)) * 60);
            yaw = enhanced.Yaw;
        });
        Assert.True((enhanced.Hands & 32) != 0 || enhanced.State == TrekCameraState.Stand);
        Assert.True(Off(enhanced.Yaw, -90) < 3, $"it came to rest at {enhanced.Yaw:F0}°, not behind the way he faces");
        // One motion that only slows.
        for (var i = 1; i < speeds.Count; i++)
            Assert.True(speeds[i] <= speeds[i - 1] + 0.5f, $"its speed rose from {speeds[i - 1]:F1} to {speeds[i]:F1}°/s at {i}");

        // A fresh walk along +X, and a last step or two to face +Z: the view at rest behind his travel, he faces a quarter turn round,
        // and once it has been at rest a while the stand settles behind him, no faster than StandTurn.
        (enhanced, camera) = Arrived(world, Vector2.UnitX);
        at = Walk(enhanced, camera, world, Player, Vector2.UnitX, 120);
        at = Walk(enhanced, camera, world, at, Vector2.UnitY, 3, speed: 2);
        var most = 0f;
        var states = new List<TrekCameraState>();
        yaw = enhanced.Yaw;
        Stand(enhanced, camera, world, at, Vector2.UnitY, 300, () =>
        {
            states.Add(enhanced.State);
            most = MathF.Max(most, MathF.Abs(MathF.IEEERemainder(enhanced.Yaw - yaw, 360)) * 60);
            yaw = enhanced.Yaw;
        });
        Assert.Equal([TrekCameraState.Stop, TrekCameraState.Stand], states.Distinct());
        Assert.True((enhanced.Hands & 32) != 0, "the stand didn't settle");
        // To within the follow's shallow angles, where it turns hardly at all.
        Assert.True(Off(enhanced.Yaw, -90) < 8, $"it settled at {enhanced.Yaw:F0}°");
        Assert.True(most <= t.StandTurn + 0.5f, $"it settled at {most:F1}°/s");
    }
}
