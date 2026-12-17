using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Controls;
using HBHT.Core.Movement;
using HBHT.Core.Trek;

namespace HBHT.Core.Tests;

public class PlayerMotionTests
{
    [Fact]
    public void TurnsTwentyDegreesAFrame()
    {
        var heading = new Vector2(0, 1);
        var ticks = 0;
        while (Vector2.Distance(heading, new Vector2(0, -1)) > 1e-4f)
        {
            heading = Facing.Turn(heading, new Vector2(0, -1), Cadence.PerTick(Body.TurnPerFrame));
            ticks++;
        }
        // 180° at 10° a tick.
        Assert.Equal(18, ticks);
    }

    [Fact]
    public void WalksWhereTheCameraLooks()
    {
        var world = Worlds.Flat();
        var player = new PlayerMotion(new Vector3(0, 0.5f, 0), new Vector2(1, 0));
        var camera = new FollowCamera(player.Sphere.Position, new Vector2(0, 1));
        var motion = new SteadyMotion(0.02f);
        for (var i = 0; i < 120; i++)
        {
            camera.Step(world, player.Sphere.Position, player.Heading);
            TrekLoop.StepPlayer(world, player, new PlayerInput(new Vector2(0, 1)), camera, motion);
        }
        Assert.Equal(Body.Run, player.Request);
        Assert.True(player.Sphere.Position.Z > 2, $"Only got to {player.Sphere.Position}.");
        Assert.Equal(0.5f, player.Sphere.Position.Y, 0.01f);
        Assert.Equal(0, player.Heading.X, 0.05f);
    }

    /// <summary>
    /// A way 0.65 wide between two walls from x = 2 to 6: someone smaller gets through where the base game's sphere can't (docs/systems/movement.md).
    /// Modern movement slips past walls' edges at 0.75 of the radius (<see cref="ModernRules.WallEdge"/>), so 0.8 would let both through.
    /// </summary>
    [Theory]
    [InlineData(MovementMode.Original, 0.5f, false)]
    [InlineData(MovementMode.Original, 0.3f, true)]
    [InlineData(MovementMode.Modern, 0.5f, false)]
    [InlineData(MovementMode.Modern, 0.3f, true)]
    public void ASmallerSphereFitsANarrowerWay(MovementMode movement, float radius, bool through)
    {
        var world = Worlds.Flat();
        const float half = 0.325f;
        world.Add(Worlds.Chunk(1), Worlds.Wall(2, 4, -20, -half), Vector3.Zero);
        world.Add(Worlds.Chunk(2), Worlds.Wall(2, 4, half, 20), Vector3.Zero);
        world.Add(Worlds.Chunk(3),
        [
            Worlds.Triangle(new(2, 0, -half), new(2, 4, -half), new(6, 0, -half)), Worlds.Triangle(new(6, 0, -half), new(2, 4, -half), new(6, 4, -half)),
            Worlds.Triangle(new(2, 0, half), new(6, 0, half), new(2, 4, half)), Worlds.Triangle(new(6, 0, half), new(6, 4, half), new(2, 4, half)),
        ], Vector3.Zero);
        var player = new PlayerMotion(new Vector3(0, radius, 0), Vector2.UnitX, radius) { Movement = movement };
        for (var i = 0; i < 200; i++)
            player.Step(world, new MoveInput(new Vector2(0, 1)), Vector2.UnitX, new SteadyMotion(0.04f));
        Assert.Equal(radius, player.Sphere.Radius);
        Assert.Equal(through, player.Sphere.Position.X > 6);
        if (through)
            Assert.Equal(0, player.Feet.Y, 0.02f);
    }

    [Fact]
    public void AnotherSizeKeepsThePlayersFeetWhereTheyAre()
    {
        var player = new PlayerMotion(new Vector3(3, 1.5f, 4), Vector2.UnitX);
        var feet = player.Feet;
        player.Resize(0.9f);
        Assert.Equal((0.9f, 1.9f), (player.Sphere.Radius, player.Sphere.Position.Y));
        Assert.Equal(feet.Y, player.Feet.Y, 1e-5f);
    }

    [Theory]
    [InlineData(0.5f, Body.Walk)]
    [InlineData(0.79f, Body.Walk)]
    [InlineData(0.8f, Body.Run)]
    [InlineData(0.04f, Body.Idle)]
    public void TiltPicksTheGait(float tilt, int request)
    {
        var world = Worlds.Flat();
        var player = new PlayerMotion(new Vector3(0, 0.5f, 0), new Vector2(0, 1));
        var camera = new FollowCamera(player.Sphere.Position, new Vector2(0, 1));
        player.Step(world, new MoveInput(new Vector2(0, tilt)), camera.LookXZ, new SteadyMotion(0));
        Assert.Equal(request, player.Request);
    }

    [Fact]
    public void FasterPaceMovesFurther()
    {
        var world = Worlds.Flat();
        float Distance(float pace)
        {
            var player = new PlayerMotion(new Vector3(0, 0.5f, 0), new Vector2(0, 1)) { Pace = pace };
            var camera = new FollowCamera(player.Sphere.Position, new Vector2(0, 1));
            for (var i = 0; i < 120; i++)
                player.Step(world, new MoveInput(new Vector2(0, 1)), camera.LookXZ, new SteadyMotion(0.02f));
            return player.Sphere.Position.Z;
        }
        Assert.Equal(Distance(1) * 1.5f, Distance(1.5f), 0.05f);
    }
}
