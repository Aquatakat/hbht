using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Physics;
using HBHT.TestSupport;

namespace HBHT.Core.Tests;

public class RoomRingTests
{
    private const float Length = 5;

    /// <summary>Flat ground with a wall across X = 2, the pivot 1.5 up at the origin.</summary>
    private static (RoomRing Ring, CollisionWorld World) WallAhead(Vector3 ahead = default)
    {
        var world = Worlds.Flat();
        world.Add(Worlds.Chunk(Worlds.OwnParts + 1), Worlds.Wall(2, 10), Vector3.Zero);
        var ring = new RoomRing();
        ring.Take(new Vector3(0, 1.5f, 0), ahead, 0, 0, (pivot, way) =>
            (SpherePhysics.SweepEitherSide(world, pivot, pivot + way * Length, 0.01f, skipSeeThrough: true) ?? 1) * Length);
        return (ring, world);
    }

    [Fact]
    public void TheRoomAtABearingIsHowFarTheBoomIsFreeThere()
    {
        var (ring, _) = WallAhead();
        Assert.Equal(2, ring.At(0), 0.02f);
        Assert.Equal(Length, ring.At(MathF.PI), 0.02f);
        // Off square to the wall it's further: 2 / cos.
        Assert.Equal(2 / MathF.Cos(30 * MathF.PI / 180), ring.At(30 * MathF.PI / 180), 0.05f);
    }

    [Fact]
    public void BetweenBearingsItIsInterpolatedAndEachBearingIsSweptOnce()
    {
        var (ring, _) = WallAhead();
        var half = RoomRing.Spacing / 2;
        var between = ring.At(MathF.PI + half);
        Assert.Equal(Length, between, 0.02f);
        Assert.Equal(2, ring.Sweeps);
        ring.At(MathF.PI + half);
        ring.At(MathF.PI);
        Assert.Equal(2, ring.Sweeps);
        // Between two bearings, the mean of the two.
        var (a, b) = (ring.At(10 * RoomRing.Spacing), ring.At(11 * RoomRing.Spacing));
        Assert.Equal((a + b) / 2, ring.At(10.5f * RoomRing.Spacing), 1e-4f);
        // A yaw a whole turn on is the same bearing.
        Assert.Equal(ring.At(0.3f), ring.At(0.3f + 2 * MathF.PI), 1e-4f);
    }

    [Fact]
    public void TheLeastAlongAnArcIsWhereItMeetsTheWall()
    {
        var (ring, _) = WallAhead();
        // From behind (toward −X), round a half turn either way, it comes to face the wall square at the end.
        var (least, at) = ring.Least(MathF.PI, 1, MathF.PI);
        Assert.Equal(2, least, 0.05f);
        Assert.Equal(MathF.PI, at, 0.01f);
        // A quarter turn round from behind never meets it.
        Assert.Equal(Length, ring.Least(MathF.PI, -1, MathF.PI / 2).Least, 0.05f);
        // The other way round, the least is the same, the wall being square ahead.
        Assert.Equal(2, ring.Least(MathF.PI, -1, MathF.PI).Least, 0.05f);
    }

    [Fact]
    public void WhereThePivotIsGoingCountsOnlyWhenAsked()
    {
        // Going 1.5 toward the wall: from there, square ahead, it has 0.5.
        var (ring, _) = WallAhead(new Vector3(1.5f, 0, 0));
        Assert.Equal(2, ring.At(0), 0.02f);
        Assert.Equal(0.5f, ring.At(0, ahead: true), 0.02f);
        Assert.Equal(0.5f, ring.Least(MathF.PI, 1, MathF.PI, ahead: true).Least, 0.05f);
    }
}
