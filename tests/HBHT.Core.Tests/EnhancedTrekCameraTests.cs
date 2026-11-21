using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Physics;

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
        Assert.Equal(180, MathF.Abs(enhanced.Yaw), 2f);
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
        var tuning = TrekCameraTuning.Default.Parse("OpenTurn=60, interiorlength=3");
        Assert.Equal(60, tuning.OpenTurn);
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
        Assert.Equal(180, MathF.Abs(enhanced.Yaw), 10f);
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
    /// The leash: as he runs across the view the camera's place stays about where it is and the view turns after him at once,
    /// and as he stops it comes to rest within a second or so rather than finishing a swing behind him.
    /// </summary>
    [Fact]
    public void RunningAcrossTheViewTurnsItAfterHimAndItRestsAsHeStops()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, new Vector2(0, 1));
        // Run on a while first, so the view is his.
        var at = Walk(enhanced, camera, world, Player, new Vector2(0, 1), 120);
        var (eye, look) = (camera.Position, LookAngle(camera));
        // Then across it for half a second.
        at = Walk(enhanced, camera, world, at, new Vector2(1, 0), 30);
        var moved = new Vector2(camera.Position.X - eye.X, camera.Position.Z - eye.Z).Length();
        Assert.True(moved < 1.2f, $"he ran 2.25 across and the camera's place went {moved:F2} with him");
        Assert.True(Off(LookAngle(camera), look) > 8, "the view hasn't turned after him");
        // He stops: two seconds on the view is at rest, not still swinging round behind his last steps.
        Stand(enhanced, camera, world, at, new Vector2(1, 0), 120);
        var rest = LookAngle(camera);
        Stand(enhanced, camera, world, at, new Vector2(1, 0), 60);
        Assert.True(Off(LookAngle(camera), rest) < 1, $"standing, the view turned {Off(LookAngle(camera), rest):F1}° more");
    }

    /// <summary>A step on the spot hardly turns the view: it comes round behind him only as far as he's really going.</summary>
    [Fact]
    public void AStepOnTheSpotHardlyTurnsTheView()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, new Vector2(0, 1));
        var at = Walk(enhanced, camera, world, Player, new Vector2(0, 1), 120);
        Stand(enhanced, camera, world, at, new Vector2(0, 1), 60);
        var look = LookAngle(camera);
        // A third of a unit back the way he came, at the lens, and he stands again.
        at = Walk(enhanced, camera, world, at, new Vector2(0, -1), 6, speed: 3);
        Stand(enhanced, camera, world, at, new Vector2(0, -1), 20);
        Assert.True(Off(LookAngle(camera), look) < 10, $"a step turned the view {Off(LookAngle(camera), look):F0}°");
    }

    /// <summary>
    /// Standing with the camera in front of him, it comes round behind the way he faces, the short way and no faster than
    /// <see cref="TrekCameraTuning.StandTurn"/>; beside or behind him it stays.
    /// </summary>
    [Fact]
    public void StandingWithTheCameraInFrontOfHimItComesRoundBehindHisFacing()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, new Vector2(0, 1));
        var at = Walk(enhanced, camera, world, Player, new Vector2(0, 1), 120);
        // A step at the lens and he stands, facing it.
        at = Walk(enhanced, camera, world, at, new Vector2(0, -1), 6, speed: 3);
        var (last, fastest) = (LookAngle(camera), 0f);
        Stand(enhanced, camera, world, at, new Vector2(0, -1), 480, () =>
        {
            fastest = MathF.Max(fastest, Off(LookAngle(camera), last) * 60);
            last = LookAngle(camera);
        });
        Assert.True(Off(LookAngle(camera), -90) < 15, $"the view rests {Off(LookAngle(camera), -90):F0}° off behind his facing");
        Assert.True(fastest <= TrekCameraTuning.Default.StandTurn + 1, $"it came round at {fastest:F0}°/s");

        // Facing across the view instead, it stays.
        (enhanced, camera) = Arrived(world, new Vector2(0, 1));
        at = Walk(enhanced, camera, world, Player, new Vector2(0, 1), 120);
        var look = LookAngle(camera);
        Stand(enhanced, camera, world, at, new Vector2(1, 0), 240);
        Assert.True(Off(LookAngle(camera), look) < 2, "the view turned though it was beside him");
    }

    /// <summary>
    /// Walking at the lens with a wall a few units on, the view doesn't come round behind him: he's at the wall before it would
    /// be. With the way open, it does.
    /// </summary>
    [Fact]
    public void WalkingAtTheLensItComesRoundOnlyWhereHeIsGoingSomewhere()
    {
        // He runs along +X to 9, the camera trailing at 4, then turns back a little aside of the way he came for a second.
        // The wall stands across that way 5 on, beside the line he came along (from Z = 0.6), so neither he nor the camera
        // has crossed it.
        float Turned(bool wall)
        {
            var world = wall ? FlatWith(Worlds.Wall(4, 10, minZ: 0.6f)) : Worlds.Flat();
            var (enhanced, camera) = Arrived(world, new Vector2(1, 0));
            var at = Walk(enhanced, camera, world, Player, new Vector2(1, 0), 120);
            var look = LookAngle(camera);
            Walk(enhanced, camera, world, at, Vector2.Normalize(new Vector2(-1, 0.3f)), 60);
            return Off(LookAngle(camera), look);
        }
        var (open, walled) = (Turned(false), Turned(true));
        // His step aside turns it either way, as the leash does; only with the way open does it come round as well.
        Assert.True(walled < 22, $"with a wall 5 on it swung {walled:F0}°");
        Assert.True(open > walled + 10, $"with the way open it turned {open:F0}°, with a wall {walled:F0}°");
    }

    /// <summary>
    /// A lean turns the look, not the camera's place: the camera stays behind his travel, and the look pans no further than
    /// <see cref="TrekCameraTuning.PanMost"/>.
    /// </summary>
    [Fact]
    public void ALeanPansTheLookAndLeavesTheCameraWhereItIs()
    {
        var world = Worlds.Flat();
        var (plain, plainCamera) = Arrived(world, new Vector2(0, 1));
        var (leaning, camera) = Arrived(world, new Vector2(0, 1));
        leaning.Leans.Add(new Lean(30));
        Walk(plain, plainCamera, world, Player, new Vector2(0, 1), 240);
        Walk(leaning, camera, world, Player, new Vector2(0, 1), 240);
        Assert.True(Vector3.Distance(camera.Position, plainCamera.Position) < 0.05f, "the lean moved the camera's place");
        Assert.Equal(TrekCameraTuning.Default.PanMost, MathF.Abs(leaning.Pan), 1);
        Assert.Equal(TrekCameraTuning.Default.PanMost, Off(LookAngle(camera), LookAngle(plainCamera)), 1);
    }

    private sealed class Lean(float degrees) : ITrekCameraLean
    {
        public float Bound => 40;

        float ITrekCameraLean.Lean(Vector3 player, Vector2 travel, float yaw) => degrees;
    }

    /// <summary>Going down a slope the look tilts down, apart from the boom; on the flat it's level with the boom's.</summary>
    [Fact]
    public void GoingDownTheLookTiltsDown()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, new Vector2(0, 1));
        var at = Walk(enhanced, camera, world, Player, new Vector2(0, 1), 120);
        Assert.Equal(0, enhanced.Tilt, 1);
        // Down a 27° slope (a unit down for two along) for two seconds.
        for (var i = 0; i < 120; i++)
        {
            at += new Vector3(0, -0.5f, 1) * (4f / 60);
            enhanced.Step(camera, world, null, at, new Vector2(0, 1), interior: false, Vector2.Zero);
        }
        Assert.True(enhanced.Tilt < -8, $"the look tilted {enhanced.Tilt:F1}°");
        Assert.True(enhanced.Tilt >= -TrekCameraTuning.Default.TiltDown - 0.01f);
    }
}
