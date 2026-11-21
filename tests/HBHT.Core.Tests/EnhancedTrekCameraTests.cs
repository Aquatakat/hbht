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
        // Eight degrees off forward for a second: the view hardly turns.
        var shallow = new Vector2(MathF.Sin(8 * MathF.PI / 180), MathF.Cos(8 * MathF.PI / 180));
        at = Walk(enhanced, camera, world, at, shallow, 60);
        Assert.True(Off(LookAngle(camera), look) < 3, $"8° off forward turned the view {Off(LookAngle(camera), look):F1}°");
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
        var (last, fastest) = (LookAngle(camera), 0f);
        Stand(enhanced, camera, world, at, facing, 600, () =>
        {
            fastest = MathF.Max(fastest, Off(LookAngle(camera), last) * 60);
            last = LookAngle(camera);
        });
        var behind = MathF.Atan2(z, x) * 180 / MathF.PI;
        Assert.True(Off(LookAngle(camera), behind) < 15, $"the view rests {Off(LookAngle(camera), behind):F0}° off behind his facing");
        Assert.True(fastest <= TrekCameraTuning.Default.StandTurn + 1, $"it came round at {fastest:F0}°/s");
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
        Assert.Equal(0, leaning.Pan, 1f);
        Assert.Equal(0, plain.Pan, 0.1f);
    }

    private sealed class Lean(float degrees) : ITrekCameraLean
    {
        public float Bound => 40;

        float ITrekCameraLean.Lean(Vector3 player, Vector2 travel, float yaw) => degrees;
    }

    /// <summary>In a turn the look leads the boom's, within <see cref="TrekCameraTuning.LeadMost"/>, and the boom draws out; going straight again, he's back in the middle.</summary>
    [Fact]
    public void TurningTheLookLeadsAndGoingStraightHeIsInTheMiddle()
    {
        var world = Worlds.Flat();
        var (enhanced, camera) = Arrived(world, new Vector2(0, 1));
        var at = Walk(enhanced, camera, world, Player, new Vector2(0, 1), 120);
        Assert.Equal(0, enhanced.Pan, 0.1f);
        var arm = enhanced.Arm;
        // Round a circle, his way turning 60° a second, for two seconds.
        var most = 0f;
        for (var i = 0; i < 120; i++)
        {
            var angle = (90 - (i + 1)) * MathF.PI / 180;
            at = Walk(enhanced, camera, world, at, new Vector2(MathF.Cos(angle), MathF.Sin(angle)), 1);
            most = MathF.Max(most, MathF.Abs(enhanced.Pan));
        }
        Assert.InRange(most, 6, TrekCameraTuning.Default.LeadMost + 0.01f);
        Assert.True(Off(LookAngle(camera), 90) > 30, "the view hasn't come round with him");
        Assert.True(enhanced.Arm > arm + 0.3f, $"the boom is {enhanced.Arm:F2} long, from {arm:F2}");
        Walk(enhanced, camera, world, at, new Vector2(MathF.Cos(-30 * MathF.PI / 180), MathF.Sin(-30 * MathF.PI / 180)), 240);
        Assert.Equal(0, enhanced.Pan, 1f);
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
}
