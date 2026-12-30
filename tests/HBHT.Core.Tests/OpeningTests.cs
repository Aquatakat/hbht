using System.Numerics;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;

namespace HBHT.Core.Tests;

/// <summary>Openings cut through a chunk's collision (<see cref="CollisionWorld.Open"/>, docs/systems/plugins.md#openings), on small worlds.</summary>
public class OpeningTests
{
    private static readonly SteadyMotion Run = new(0.06f);
    private static readonly ChunkKey Key = Worlds.Chunk(), Beside = Worlds.Chunk(1);

    private const CollisionFlags Edges = CollisionFlags.EdgeAB | CollisionFlags.EdgeBC | CollisionFlags.EdgeCA,
        Corners = CollisionFlags.VertexA | CollisionFlags.VertexB | CollisionFlags.VertexC;

    private static OpeningBox Box(float x, float z, float width = 2, float turn = 0, float height = 3) =>
        new(new Vector3(x, 0, z), new Vector3(width, height, 2), Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn));

    /// <summary>Ground with a wall across X = 5 that faces −X, 4 high, whose edges and corners all collide.</summary>
    private static CollisionTriangle[] Walled() => [.. Worlds.Floor(0, -30, 30, -30, 30), .. Worlds.Wall(5, 4, flags: Edges | Corners)];

    private static float Area(IEnumerable<CollisionTriangle> triangles) => triangles.Sum(t => Vector3.Cross(t.B - t.A, t.C - t.A).Length() / 2);

    /// <summary>How far along X someone gets who walks at the wall from X = 0.</summary>
    private static float Walk(CollisionWorld world, float z, MovementMode movement)
    {
        var player = new PlayerMotion(new Vector3(0, 0.5f, z), Vector2.UnitX) { Movement = movement };
        for (var tick = 0; tick < 200; tick++)
            player.Step(world, new MoveInput(new Vector2(0, 1)), Vector2.UnitX, Run);
        Assert.InRange(player.Sphere.Position.Y, 0.3f, 0.8f);
        return player.Sphere.Position.X;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.5f)]
    [InlineData(MathF.PI / 2)]
    public void WhatsLeftOfAWallIsTheWallWithoutTheBox(float turn)
    {
        var wall = Worlds.Wall(5, 4).ToArray();
        var box = Box(5, 0.3f, turn: turn);
        var seams = new OpeningBox.Seams();
        CollisionTriangle[] left = [.. wall.SelectMany(t => OpeningBox.Cut(t, [box], seams) ?? [t])];
        // As wide as the turned box is where the wall goes through its middle.
        var width = MathF.Min(2 / MathF.Max(MathF.Abs(MathF.Cos(turn)), 1e-6f), 2 / MathF.Max(MathF.Abs(MathF.Sin(turn)), 1e-6f));
        Assert.Equal(160 - 3 * width, Area(left), 0.01f);
        Assert.All(left, t => Assert.True(Vector3.Dot(Vector3.Cross(t.B - t.A, t.C - t.A), -Vector3.UnitX) > 0));
        Assert.DoesNotContain(left, t => (t.A + t.B + t.C) / 3 is var m && MathF.Abs(m.Z - 0.3f) < width / 2 - 0.01f && m.Y < 2.99f);
    }

    [Theory]
    [InlineData(MovementMode.Original)]
    [InlineData(MovementMode.Modern)]
    public void SomeoneWalksThroughItAndNotBesideIt(MovementMode movement)
    {
        var world = Worlds.Of(Walled());
        Assert.True(Walk(world, 0.3f, movement) < 5);
        Assert.Equal([Key], world.Open([Box(5, 0.3f)]));
        Assert.True(world.HasOpenings);
        Assert.True(Walk(world, 0.3f, movement) > 8);
        Assert.True(Walk(world, 6.3f, movement) < 5);
        // Half in the way of its side, someone is stopped or slides through, and never ends up in the wall.
        Assert.True(Walk(world, 1.3f, movement) < 5.5f || Walk(world, 1.3f, movement) > 8);
        Assert.Empty(world.Open([Box(5, 0.3f)]));
        Assert.Equal([Key], world.Open([]));
        Assert.Equal(Walled().Length, world.Count);
        Assert.True(Walk(world, 0.3f, movement) < 5);
    }

    [Fact]
    public void TheFloorStaysAndTheTopOfALowWallGoes()
    {
        var seams = new OpeningBox.Seams();
        OpeningBox[] box = [Box(0, 0)];
        Assert.All(Worlds.Floor(0, -9, 9, -9, 9), t => Assert.Null(OpeningBox.Cut(t, box, seams)));
        // A slope up through it, and ground a step above its foot.
        Assert.Null(OpeningBox.Cut(Worlds.Triangle(new(-9, -4, -9), new(-9, -4, 9), new(9, 4, 0)), box, seams));
        Assert.All(Worlds.Floor(0.5f, -9, 9, -9, 9), t => Assert.Null(OpeningBox.Cut(t, box, seams)));
        Assert.All(Worlds.Floor(1.2f, -9, 9, -9, 9), t => Assert.NotNull(OpeningBox.Cut(t, box, seams)));
        // A plain face is a barrier unless it's level (docs/systems/movement.md).
        Assert.NotNull(OpeningBox.Cut(Worlds.Triangle(new(-9, -4, -9), new(-9, -4, 9), new(9, 4, 0), surface: 1), box, seams));
        // One that only touches it, or that's over it, is whole.
        Assert.All(Worlds.Wall(1, 4), t => Assert.Null(OpeningBox.Cut(t, box, seams)));
        Assert.All(Worlds.Floor(3.5f, -9, 9, -9, 9), t => Assert.Null(OpeningBox.Cut(t, box, seams)));
    }

    [Fact]
    public void EachEdgeAndCornerOfWhatsLeftIsCollidedWithOnce()
    {
        var seams = new OpeningBox.Seams();
        CollisionTriangle[] left = [.. Worlds.Wall(5, 4, flags: Edges | Corners).SelectMany(t => OpeningBox.Cut(t, [Box(5, 0.3f)], seams) ?? [t])];
        var corners = new List<Vector3>();
        foreach (var t in left)
        {
            corners.AddRange(new[] { (t.A, CollisionFlags.VertexA), (t.B, CollisionFlags.VertexB), (t.C, CollisionFlags.VertexC) }.Where(c => t.Flags.HasFlag(c.Item2)).Select(c => c.Item1));
        }
        Assert.Equal(corners.Count, corners.Select(c => (MathF.Round(c.Y, 2), MathF.Round(c.Z, 2))).Distinct().Count());
        // The opening's own upper corners, which someone can catch on, are among them.
        Assert.Contains(corners, c => Vector3.Distance(c, new Vector3(5, 3, -0.7f)) < 0.01f);
        Assert.Contains(corners, c => Vector3.Distance(c, new Vector3(5, 3, 1.3f)) < 0.01f);
    }

    /// <summary>What's drawn is cut whichever side it's drawn from, and what the cut makes is on the triangle, by shares of its corners that come to 1.</summary>
    [Fact]
    public void WhatsDrawnIsCutAsTheCollisionIs()
    {
        OpeningBox[] box = [Box(5, 0.3f)];
        foreach (var t in Worlds.Wall(5, 4))
        {
            foreach (var (b, c) in new[] { (t.B, t.C), (t.C, t.B) })
            {
                var pieces = OpeningBox.CutDrawn(t.A, b, c, box)!.ToList();
                Assert.NotEmpty(pieces);
                foreach (var piece in pieces)
                {
                    Assert.True(Vector3.Dot(Vector3.Cross(piece.B - piece.A, piece.C - piece.A), Vector3.Cross(b - t.A, c - t.A)) > 0);
                    foreach (var corner in new[] { piece.A, piece.B, piece.C })
                    {
                        var share = OpeningBox.Share(corner, t.A, b, c);
                        Assert.InRange(MathF.Min(share.X, MathF.Min(share.Y, share.Z)), -0.001f, 1);
                        Assert.True(Vector3.Distance(corner, t.A * share.X + b * share.Y + c * share.Z) < 0.001f);
                    }
                }
            }
        }
        Assert.All(Worlds.Floor(0, -9, 9, -9, 9), t => Assert.Null(OpeningBox.CutDrawn(t.A, t.C, t.B, box)));
    }

    /// <summary>Where chunks overlap a wall is in both, and in one that loads later.</summary>
    [Fact]
    public void ANeighboursCopyIsOpenedToo()
    {
        var world = Worlds.Of(Walled());
        world.Open([Box(5, 0.3f)]);
        world.Add(Beside, Worlds.Wall(5 - 100, 4), new Vector3(100, 0, 0));
        Assert.True(Walk(world, 0.3f, MovementMode.Modern) > 8);
        Assert.True(world.Remove(Beside));
        Assert.Equal([Key], world.Open([]));
        Assert.Equal(Walled().Length, world.Count);
    }

    /// <summary>A gate that's opened as a tripwire goes off is open whether or not a mod's opening cuts it, there and in a neighbour's copy, and models that block stay beside it.</summary>
    [Fact]
    public void AGateAndModelsAreAsTheyWereAsAnOpeningComesAndGoes()
    {
        CollisionTriangle[] gate = [.. Worlds.Wall(5, 4).Select(t => t with { Role = CollisionRole.Toggle, Target = 3 })];
        var world = Worlds.Of([.. Worlds.Floor(0, -30, 30, -30, 30), .. gate]);
        world.Add(Beside, Worlds.Wall(5, 4), Vector3.Zero);
        world.Place(Key, Worlds.Wall(20, 2), Vector3.Zero);
        world.Open([Box(5, 0.3f)]);
        Assert.True(world.HasPlaced);
        Assert.True(Walk(world, 9.3f, MovementMode.Modern) < 5);
        Assert.Equal(2, world.ChangeToggles(Key, 3, ~0, (int)CollisionFlags.Passable));
        Assert.Equal(0, world.ChangeToggles(Key, 3, ~0, (int)CollisionFlags.Passable));
        Assert.True(Walk(world, 9.3f, MovementMode.Modern) > 8);
        world.Open([]);
        Assert.Equal(8, world.Count);
        Assert.True(Walk(world, 9.3f, MovementMode.Modern) > 8);
        world.Place(Key, [], Vector3.Zero);
        Assert.Equal(6, world.Count);
        Assert.False(world.HasPlaced);
    }
}
