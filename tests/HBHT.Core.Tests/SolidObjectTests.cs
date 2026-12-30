using System.Numerics;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>Scene objects that block the way (<see cref="SceneObject.Blocks"/>, docs/systems/plugins.md#solid-models), on small worlds.</summary>
public class SolidObjectTests
{
    private static readonly SteadyMotion Run = new(0.06f);

    private static SceneObject Object(Vector3 position, Vector3? scale = null, float turn = 0) =>
        new(0, position, 30, null, [], new Vector3(0, turn, 0), scale ?? Vector3.One, default, SceneObjectFlags.None) { Blocks = true };

    /// <summary>The test hut, 4 units across, its middle at the origin, its roof's peak at 4.</summary>
    private static CollisionTriangle[] Hut() => SolidShape.Of(SceneMesh.Read(OrdinaryModel.Read(TestArt.Hut())), made: false);

    /// <summary>Flat ground with the hut on it, turned and scaled.</summary>
    private static CollisionWorld World(Vector3 scale, float turn, bool isPlaced = true)
    {
        var world = Worlds.Flat();
        if (isPlaced)
            world.Place(Worlds.Chunk(Worlds.OwnParts), Hut().Placed(Object(Vector3.Zero, scale, turn)), Vector3.Zero);
        return world;
    }

    [Fact]
    public void EachEdgeAndCornerIsCollidedWithOnce()
    {
        var hut = Hut();
        Assert.Equal(12, hut.Length);
        Assert.All(hut, t => Assert.True(t.Flags.HasFlag(CollisionFlags.Callback) && t.Role == CollisionRole.Normal));
        int Count(params CollisionFlags[] flags) => hut.Sum(t => flags.Count(f => t.Flags.HasFlag(f)));
        // The walls' 8 corners and the roof's 5; the walls' 4 + 4 + 4 edges and 4 diagonals, and the roof's 8.
        Assert.Equal(13, Count(CollisionFlags.VertexA, CollisionFlags.VertexB, CollisionFlags.VertexC));
        Assert.Equal(24, Count(CollisionFlags.EdgeAB, CollisionFlags.EdgeBC, CollisionFlags.EdgeCA));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(-1, 1)]
    [InlineData(-1.5f, -1)]
    [InlineData(1, -2)]
    public void ItsFacesFaceOutHoweverItsMirrored(float x, float z)
    {
        foreach (var t in Hut().Placed(Object(new Vector3(10, 0, 10), new Vector3(x, 1, z), 0.7f)))
        {
            var normal = Vector3.Cross(t.B - t.A, t.C - t.A);
            Assert.True(Vector3.Dot(normal, (t.A + t.B + t.C) / 3 - new Vector3(10, 1, 10)) > 0);
        }
    }

    [Fact]
    public void AMirroringNodeTurnsNoFaceIn()
    {
        var glb = TestArt.Hut(json => json["nodes"]![0]!["scale"] = new System.Text.Json.Nodes.JsonArray(-1, 1, 1));
        Assert.All(SolidShape.Of(SceneMesh.Read(OrdinaryModel.Read(glb)), made: false),
            t => Assert.True(Vector3.Dot(Vector3.Cross(t.B - t.A, t.C - t.A), (t.A + t.B + t.C) / 3 - new Vector3(0, 1, 0)) > 0));
    }

    [Fact]
    public void WhatsDrawnWithHolesIsPassedThroughUnlessItsAShapeMadeForIt()
    {
        SceneTriangle Drawn(SurfaceBlend blend) => new(Vector3.Zero, Vector3.UnitX, Vector3.UnitY, blend);
        SceneTriangle[] three = [Drawn(SurfaceBlend.Opaque), Drawn(SurfaceBlend.CutOut), Drawn(SurfaceBlend.Translucent)];
        Assert.Single(SolidShape.Of(three, made: false));
        Assert.Equal(3, SolidShape.Of(three, made: true).Length);
    }

    /// <summary>Walked at from all round, straight at its middle and past it, in either movement, nobody gets in or up it.</summary>
    [Theory]
    [InlineData(MovementMode.Original, 1, 0)]
    [InlineData(MovementMode.Original, -1, 0.6f)]
    [InlineData(MovementMode.Modern, 1, 0)]
    [InlineData(MovementMode.Modern, -1, 0.6f)]
    public void NobodyWalksIntoIt(MovementMode movement, float scale, float turn)
    {
        var world = World(new Vector3(scale, 1, 1), turn);
        // Going straight at a corner, the original's has him a little into it before it slides him out along a wall, as at any corner of 1.0's.
        var wall = movement == MovementMode.Modern ? 2 : 1.7f;
        for (var i = 0; i < 48; i++)
        {
            var angle = i * MathF.Tau / 48;
            var from = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 7;
            var way = Vector2.Normalize(new Vector2(0.4f * MathF.Sin(i), 0.4f * MathF.Cos(i)) - from);
            var player = new PlayerMotion(new Vector3(from.X, 0.5f, from.Y), way) { Movement = movement };
            for (var tick = 0; tick < 400; tick++)
            {
                player.Step(world, new MoveInput(new Vector2(0, 1)), way, Run);
                var at = player.Sphere.Position;
                // In the hut's own axes, its walls are 2 from its middle.
                var own = Vector3.Transform(at, Quaternion.Inverse(Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn)));
                Assert.False(MathF.Max(MathF.Abs(own.X), MathF.Abs(own.Z)) < wall && at.Y < 2.4f, $"way {i}, tick {tick}: inside at {at}");
                Assert.True(at.Y < 1, $"way {i}, tick {tick}: climbed to {at}");
            }
        }
    }

    [Fact]
    public void SomeoneIsSetDownOnTheRoofOrTheFloorByTheirHeight()
    {
        var world = World(Vector3.One, 0);
        var (inside, outside) = (new Vector3(0.7f, 0, 0.3f), new Vector3(9, 0, 3));
        Assert.Equal(0.51f, Body.SetDown(world, inside, 0.5f, null).Position.Y, 0.01f);
        Assert.Equal(0.51f, Body.SetDown(world, inside, 0.5f, null, 0).Position.Y, 0.01f);
        Assert.True(Body.SetDown(world, inside with { Y = 5 }, 0.5f, null).Position.Y > 3);
        Assert.Equal(0.51f, Body.SetDown(world, outside, 0.5f, null).Position.Y, 0.01f);
        // From on high it's the roof, whatever's first in the grid's order.
        Assert.True(SpherePhysics.Sweep(world, inside with { Y = 50 }, inside with { Y = -50 }, 0.1f, false, out var hit, out _));
        Assert.True(hit.Y > 3);
    }

    /// <summary>A chunk's opened gate stays open as scenery comes and goes, and the chunk is left as it was.</summary>
    [Fact]
    public void WhatATriggerOpenedStaysOpenAsSceneryComesAndGoes()
    {
        var key = Worlds.Chunk();
        CollisionTriangle[] own = [.. Worlds.Floor(0, -20, 20, -20, 20), .. Worlds.Wall(5, 3).Select(t => t with { Role = CollisionRole.Toggle, Target = 3 })];
        var world = Worlds.Of(own);
        Assert.Equal(2, world.ChangeToggles(key, 3, ~0, (int)CollisionFlags.Passable));
        bool IsOpen() => world.ChangeToggles(key, 3, ~0, (int)CollisionFlags.Passable) == 0;

        world.Place(key, Hut().Placed(Object(new Vector3(10, 0, 0))), Vector3.Zero);
        Assert.Equal(own.Length + 12, world.Count);
        Assert.True(world.HasPlaced);
        Assert.True(IsOpen());
        world.Place(key, [], Vector3.Zero);
        Assert.Equal(own.Length, world.Count);
        Assert.False(world.HasPlaced);
        Assert.True(IsOpen());

        world.Place(key, Hut().Placed(Object(new Vector3(10, 0, 0))), Vector3.Zero);
        world.Remove(key);
        Assert.False(world.HasPlaced);
        Assert.Equal(0, world.Count);
    }
}
