using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Physics;
using HBHT.Core.Staging;
using HBHT.Plugins;
using HBHT.Plugins.Assets;

namespace HBHT.Core.Tests;

/// <summary>The shots that a line could have (docs/systems/editor.md#the-shots-a-line-could-have), found on small stages.</summary>
public class ShotFinderTests
{
    private static readonly RecordId One = Entity(0x023F), Other = Entity(0x0243), Third = Entity(0x0240);

    private static StagePerson At(int actor, RecordId entity, float x, float z, Vector2 heading) =>
        new StagePerson(actor, entity, new Vector3(x, 1.62f, z), new Vector3(x, 0.5f, z), 0.5f, 1.8f, heading, null) is var made ? made with { Aim = new ShotAim(made.Eyes, entity, null, entity) } : null!;

    /// <summary>Two who face each other, three apart.</summary>
    private static readonly StagePerson[] Two = [At(0, One, 0, 0, Vector2.UnitX), At(1, Other, 3, 0, -Vector2.UnitX)];

    private static CollisionWorld Ground(params IEnumerable<CollisionTriangle>[] more) => Worlds.Of([.. Worlds.Floor(0, -40, 40, -40, 40), .. more.SelectMany(t => t)]);

    private static IReadOnlyList<FoundShot> Find(CollisionWorld world, StagePerson[] people, int[] framed, int[] focus, bool hasBox = true) => new ShotFinder(people, world, null, hasBox).Find(framed, focus);

    [Fact]
    public void OneIsSeenCloseOverAShoulderAndWithEveryone()
    {
        var shots = Find(Ground(), Two, [0, 1], [0]);
        Assert.Equal(Enum.GetValues<ShotSize>(), shots.Select(s => s.Size).Distinct());
        Assert.All(shots, s => Assert.Equal((One, null), (s.Aim.Who, s.Aim.And)));
        Assert.All(shots.Where(s => s.Size == ShotSize.Shoulder), s => Assert.True(s.Over == 1 && s.Eye.X > 3, $"{s}"));
        // From the front, and each from somewhere of its own.
        Assert.All(shots.Where(s => s.Size == ShotSize.Close), s => Assert.True(s.Eye.X > 0, $"{s}"));
        Assert.Equal(shots.Count, shots.Select(s => s.Eye).Distinct().Count());
    }

    [Fact]
    public void TwoAreAimedAtByTheMiddleOfThem()
    {
        var shots = Find(Ground(), Two, [0, 1], [0, 1]);
        Assert.Equal([ShotSize.Together, ShotSize.Wide], shots.Select(s => s.Size).Distinct());
        Assert.All(shots, s => Assert.Equal((One, Other), (s.Aim.Who, s.Aim.And)));
    }

    [Fact]
    public void AFaceIsKeptAboveTheBox()
    {
        var lens = new Lens(45, 4f / 3, 1);
        foreach (var shot in Find(Ground(), Two, [0, 1], [0]).Where(s => s.Size is ShotSize.Together or ShotSize.Wide))
            Assert.All(Two, p => Assert.InRange(ShotFraming.OnScreen(Shot.Of(shot.Eye, shot.Aim.At), p.Eyes, lens).Y, -0.45f, 1));
    }

    [Fact]
    public void NothingIsSeenThroughAWall()
    {
        // Two along the wall, which faces them, so nothing's beyond it.
        var shots = Find(Ground(Worlds.Wall(4.2f, 6, -40, 40)), Two, [0, 1], [0]);
        Assert.NotEmpty(shots);
        Assert.All(shots, s => Assert.True(s.Eye.X < 4.2f, $"{s}"));
        Assert.Contains(Find(Ground(), Two, [0, 1], [0]), s => s.Eye.X > 4.2f);
    }

    [Fact]
    public void WhoeverIsLeftOutIsInNone()
    {
        StagePerson[] three = [.. Two, At(2, Third, 1.5f, 3, -Vector2.UnitY)];
        var lens = new Lens(45, 16f / 9, 1);
        bool Sees(FoundShot s) => ShotFraming.OnScreen(Shot.Of(s.Eye, s.Aim.At), three[2].Eyes, lens) is var (x, y, depth) && depth > 0 && Math.Abs(x) < 1 && Math.Abs(y) < 1;
        var without = Find(Ground(), three, [0, 1], [0, 1]);
        Assert.NotEmpty(without);
        Assert.DoesNotContain(without, Sees);
        Assert.All(Find(Ground(), three, [0, 1, 2], [0, 1]), s => Assert.True(Sees(s)));
    }

    [Fact]
    public void WhoWalksIsAimedAtWhereTheyAre()
    {
        var shots = Find(Ground(), [Two[0] with { Aim = null }, Two[1]], [0, 1], [0]);
        Assert.NotEmpty(shots);
        Assert.All(shots, s => Assert.Equal((null, Two[0].Eyes), (s.Aim.Who, s.Aim.At)));
        Assert.Empty(Find(Ground(), Two, [0, 1], []));
    }

    /// <summary>With a height and a distance asked for, every shot has them.</summary>
    [Fact]
    public void ShotsAreAsHighAndAsFarOffAsIsAsked()
    {
        var finder = new ShotFinder(Two, Ground(), null, true);
        float Pitch(FoundShot s) => float.RadiansToDegrees(MathF.Asin((s.Eye.Y - s.Aim.At.Y) / Vector3.Distance(s.Eye, s.Aim.At)));
        float Nearest(ShotWish? wish, ShotSize size) => finder.Find([0, 1], [0], wish: wish).Where(s => s.Size == size).Min(s => Vector3.Distance(s.Eye, s.Aim.At));
        foreach (var pitch in new[] { 0f, 12, 40 })
        {
            var shots = finder.Find([0, 1], [0], wish: new ShotWish(pitch));
            Assert.True(shots.Select(s => s.Size).Distinct().Count() >= 4, $"{pitch}: {string.Join(", ", shots.Select(s => s.Size).Distinct())}");
            Assert.All(shots, s => Assert.Equal(pitch, Pitch(s), 0.1f));
        }
        Assert.Equal(1.5f, Nearest(new ShotWish(Far: 1.5f), ShotSize.Medium) / Nearest(null, ShotSize.Medium), 0.01f);
        Assert.Equal(finder.Find([0, 1], [0]), finder.Find([0, 1], [0], wish: new ShotWish()));
    }

    [Fact]
    public void NoShotCrossesTheLine()
    {
        var finder = new ShotFinder(Two, Ground(), null, true);
        foreach (var (left, right) in new[] { (Two[0], Two[1]), (Two[1], Two[0]) })
        {
            var sides = new ShotSides(left.Eyes, right.Eyes);
            // Whoever's on the left of the picture is so in every shot that has both.
            bool Keeps(FoundShot s) => Shot.Of(s.Eye, s.Aim.At) is var shot && Vector3.Dot(left.Eyes - right.Eyes, shot.Right) < 0.3f;
            var kept = finder.Find([0, 1], [0, 1], sides);
            Assert.NotEmpty(kept);
            Assert.All(kept, s => Assert.True(!s.IsCrossing && Keeps(s), $"{s}"));
            var all = finder.Find([0, 1], [0, 1], sides, crosses: true);
            Assert.Equal(kept, all.Where(s => !s.IsCrossing));
            Assert.Contains(all, s => s.IsCrossing && !Keeps(s));
        }
        // Two on one spot have no sides.
        Assert.Equal(finder.Find([0, 1], [0]), finder.Find([0, 1], [0], new ShotSides(Two[0].Eyes, Two[0].Eyes)));
    }
}
