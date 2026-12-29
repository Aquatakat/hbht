using System.Numerics;
using HBHT.Core.Physics;

namespace HBHT.Core.Tests;

/// <summary>What's behind what the chunks draw, from an eye (<see cref="VisibleWorld.Hides"/>).</summary>
public class VisibleWorldTests
{
    private static VisibleWorld World(IEnumerable<DrawnTriangle> triangles)
    {
        var world = new VisibleWorld();
        world.Add(Worlds.Chunk(), triangles, Vector3.Zero);
        return world;
    }

    [Fact]
    public void TheGroundHidesWhatsUnderIt()
    {
        var world = World(Worlds.Floor(0, -10, 10, -10, 10).Drawn().Select(t => t with { OneSided = true }));
        var eye = new Vector3(3, 8, 6);
        Assert.True(world.Hides(eye, new Vector3(0, -1, 0)));
        Assert.False(world.Hides(eye, new Vector3(0, 1, 0)));
        // On the ground, or in it by a hair.
        Assert.False(world.Hides(eye, new Vector3(0, -0.05f, 0)));
        // From under it, ground that's drawn from above alone isn't there.
        Assert.False(world.Hides(new Vector3(3, -8, 6), new Vector3(0, 1, 0)));
        Assert.False(world.Hides(eye, eye));
        // Off its edge.
        Assert.False(world.Hides(new Vector3(30, 8, 6), new Vector3(20, -1, 0)));
    }

    [Fact]
    public void AWallHidesFromBothSidesUnlessItsDrawnFromOne()
    {
        // It faces −X.
        var (left, right) = (new Vector3(0, 1, 0), new Vector3(10, 1, 1));
        var both = World(Worlds.Wall(5, 4).Drawn());
        Assert.True(both.Hides(left, right));
        Assert.True(both.Hides(right, left));
        var one = World(Worlds.Wall(5, 4).Drawn().Select(t => t with { OneSided = true }));
        Assert.True(one.Hides(left, right));
        Assert.False(one.Hides(right, left));
        // Leaves and water are seen through, and lava isn't.
        Assert.False(World(Worlds.Wall(5, 4).Drawn(absorbs: true)).Hides(left, right));
        Assert.True(World(Worlds.Wall(5, 4).Drawn(absorbs: true).Select(t => t with { Scrolls = true })).Hides(left, right));
    }
}
