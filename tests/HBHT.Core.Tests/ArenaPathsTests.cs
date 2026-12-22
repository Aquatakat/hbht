using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Core.Physics;
using HBHT.Plugins.Assets;

namespace HBHT.Core.Tests;

/// <summary>The enhanced AI's path finder over made-up ground (docs/systems/combat-paths.md).</summary>
public sealed class ArenaPathsTests
{
    private const float Radius = 0.5f;

    /// <summary>Ground 40 across, with walls standing on it, each a line on the ground.</summary>
    private static ArenaPaths Ground(params (Vector2 From, Vector2 To)[] walls) =>
        new(ArenaFloor.For(Worlds.Of([.. Worlds.Floor(0, 0, 40, 0, 40), .. walls.SelectMany(w => Upright(w.From, w.To))]), Vector3.Zero, Worlds.Chunk()));

    private static IEnumerable<CollisionTriangle> Upright(Vector2 a, Vector2 b)
    {
        Vector3 At(Vector2 p, float y) => new(p.X, y, p.Y);
        yield return Worlds.Triangle(At(a, 0), At(b, 0), At(a, 4));
        yield return Worlds.Triangle(At(a, 4), At(b, 0), At(b, 4));
    }

    private static Walker From(Vector2 at, IReadOnlyList<Standing>? bodies = null, Func<Vector2, float>? cost = null) =>
        new(at, Radius, Radius, bodies ?? [], cost);

    /// <summary>The nearest a way comes to a body's middle, walked in small steps.</summary>
    private static float Nearest(Way way, Vector2 at) =>
        way.Points.Zip(way.Points.Skip(1)).Min(s => MathF.Sqrt(ArenaFloor.ToSegment(at, s.First, s.Second)));

    /// <summary>The nearest a way comes to a wall.</summary>
    private static float Nearest(Way way, (Vector2 From, Vector2 To) wall) =>
        Enumerable.Range(0, 101).Min(i => Nearest(way, Vector2.Lerp(wall.From, wall.To, i / 100f)));

    /// <summary>The sharpest turn between a way's legs, in degrees.</summary>
    private static float Sharpest(Way way)
    {
        var legs = way.Points.Zip(way.Points.Skip(1), (a, b) => Vector2.Normalize(b - a)).ToList();
        return legs.Zip(legs.Skip(1)).Select(l => MathF.Acos(Math.Clamp(Vector2.Dot(l.First, l.Second), -1, 1)) * 180 / MathF.PI).DefaultIfEmpty(0).Max();
    }

    [Fact]
    public void OverOpenGroundTheWayIsStraight()
    {
        var way = Ground().To(From(new(5, 6)), new(30.3f, 21.1f))!;

        Assert.True(way.Arrives);
        Assert.True(Vector2.Distance(way.End, new(30.3f, 21.1f)) < 0.3f, $"ends at {way.End}");
        Assert.InRange(way.Length, 0, Vector2.Distance(new(5, 6), way.End) * 1.001f);
    }

    [Fact]
    public void TheWayRoundABodyIsACurveThatKeepsClearOfIt()
    {
        var body = new Standing(new(20, 20), 1);

        var way = Ground().To(From(new(10, 20.1f), [body]), new(30, 20.1f))!;

        Assert.True(way.Arrives);
        Assert.True(Nearest(way, body.At) >= Radius + body.Radius, $"passes {Nearest(way, body.At)} from it");
        Assert.True(way.Length < 20.8f, $"{way.Length} long");
        Assert.True(Sharpest(way) < 30, $"turns {Sharpest(way)}° at once");
    }

    [Fact]
    public void ATargetRingedByBodiesIsReachedThroughTheOneGap()
    {
        // Eight round a target at 45° apart, all but the one on its far side.
        var target = new Vector2(20, 20);
        List<Standing> ring = [new(target, Radius)];
        for (var i = 1; i < 8; i++)
            ring.Add(new(target + 2.4f * new Vector2(MathF.Cos(i * MathF.PI / 4), MathF.Sin(i * MathF.PI / 4)), 0.8f));

        // The gap is to +X, and the walker comes from −X.
        var way = Ground().ToReach(From(new(8, 20), ring), target, 1.5f)!;

        Assert.True(way.Arrives);
        Assert.True(Vector2.Distance(way.End, target) <= 1.51f, $"ends {Vector2.Distance(way.End, target)} from it");
        Assert.True(way.End.X > target.X, $"ends at {way.End}");
        Assert.All(ring, b => Assert.True(Nearest(way, b.At) >= Radius + b.Radius, $"passes {Nearest(way, b.At)} from {b}"));

        // With the gap closed there's no way in, and it goes to the nearest it can.
        ring.Add(new(target + new Vector2(2.4f, 0), 0.8f));
        var shut = Ground().ToReach(From(new(8, 20), ring), target, 1.5f)!;
        Assert.False(shut.Arrives);
        Assert.InRange(Vector2.Distance(shut.End, target), 1.5f, 4.5f);
    }

    [Fact]
    public void TheWayOutOfAConcaveWallGoesBackFirst()
    {
        // A pocket open to −X, with the walker in it and the goal behind its back wall.
        (Vector2, Vector2)[] walls = [(new(20, 14), new(20, 26)), (new(12, 14), new(20, 14)), (new(12, 26), new(20, 26))];

        var way = Ground(walls).To(From(new(18, 20)), new(25, 20))!;

        Assert.True(way.Arrives);
        Assert.True(Vector2.Distance(way.End, new(25, 20)) < 0.3f, $"ends at {way.End}");
        Assert.True(way.Points.Min(p => p.X) < 12, "it leaves by the open side");
        Assert.All(walls, w => Assert.True(Nearest(way, w) >= Radius, $"passes {Nearest(way, w)} from {w}"));
        Assert.True(Sharpest(way) < 45, $"turns {Sharpest(way)}° at once");
    }

    [Fact]
    public void AGoalWalledOffIsComeAsNearToAsCanBe()
    {
        // A closed room round the goal.
        (Vector2, Vector2)[] walls = [(new(20, 15), new(20, 25)), (new(30, 15), new(30, 25)), (new(20, 15), new(30, 15)), (new(20, 25), new(30, 25))];

        var way = Ground(walls).To(From(new(8, 20)), new(22, 20))!;

        Assert.False(way.Arrives);
        Assert.InRange(way.End.X, 18.5f, 19.5f);
    }

    [Fact]
    public void AGapAWideBodyCantPassIsGoneRound()
    {
        (Vector2, Vector2)[] walls = [(new(20, 10), new(20, 19)), (new(20, 21), new(20, 30))];
        var paths = Ground(walls);

        var narrow = paths.To(From(new(10, 20)), new(30, 20))!;
        var wide = paths.To(new Walker(new(10, 20), 1.2f, 1.2f, []), new(30, 20))!;

        Assert.True(narrow.Arrives);
        Assert.InRange(narrow.Length, 20, 20.5f);
        Assert.True(wide.Arrives);
        Assert.True(wide.Length > 26, $"{wide.Length} long");
    }

    [Fact]
    public void TheCallersCostBendsTheWay()
    {
        var feared = new Vector2(20, 20);
        float Fear(Vector2 at) => 3 * MathF.Max(0, 1 - Vector2.Distance(at, feared) / 5);

        var plain = Ground().To(From(new(8, 20)), new(32, 20))!;
        var wary = Ground().To(From(new(8, 20), cost: Fear), new(32, 20))!;

        Assert.True(Nearest(plain, feared) < 0.2f);
        Assert.True(Nearest(wary, feared) > 3, $"passes {Nearest(wary, feared)} from it");
        Assert.True(Sharpest(wary) < 30, $"turns {Sharpest(wary)}° at once");
    }

    [Fact]
    public void EveryPlaceReachableIsFoundWithItsCostAndItsWay()
    {
        // The wall's far side is within the field, but only reached by going round its end.
        var wall = (new Vector2(20, 0), new Vector2(20, 22));
        var from = new Vector2(18, 18);

        var reachable = Ground(wall).Reaches(From(from), from, 8);

        var near = reachable.IndexOf(new(15, 18));
        var behind = reachable.IndexOf(new(22, 20));
        Assert.InRange(reachable[near].Cost, 2.9f, 3.5f);
        Assert.InRange(reachable[behind].Cost, 6, 11);
        Assert.Equal(-1, reachable.IndexOf(new(30, 30)));
        Assert.All(Enumerable.Range(0, reachable.Count), i => Assert.True(Vector2.Distance(reachable[i].At, from) <= 8.01f));
        var way = reachable.WayTo(behind);
        Assert.True(way.Arrives);
        Assert.True(Vector2.Distance(way.End, new(22, 20)) < 0.2f, $"ends at {way.End}");
        Assert.True(Nearest(way, wall) >= Radius);
    }

    [Fact]
    public void TheSameQuestionHasTheSameAnswer()
    {
        List<Standing> bodies = [new(new(15, 20), 1), new(new(20, 18), 0.7f), new(new(22, 23), 1.3f)];

        var ways = Enumerable.Range(0, 3).Select(_ => Ground((new(25, 10), new(25, 24))).To(From(new(8, 20), bodies), new(31, 19))!).ToList();

        Assert.All(ways, w => Assert.Equal(ways[0].Points, w.Points));
    }

    [Fact]
    public void ALegIsCutWhereItLeavesACircle()
    {
        var way = new Way([new(0, 0), new(10, 0)], Arrives: true);

        var leg = way.Within(Vector2.Zero, 4);

        Assert.False(leg.Arrives);
        Assert.Equal(4, leg.End.X, 3);
        Assert.Equal(7, way.Outside(new(10, 0), 3).End.X, 3);
        Assert.True(way.Within(Vector2.Zero, 11).Arrives);
    }
}
