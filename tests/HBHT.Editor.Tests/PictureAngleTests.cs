using System.Numerics;

namespace HBHT.Editor.Tests;

public class PictureAngleTests
{
    /// <summary>A rectangle of two triangles, seen from the side its corners go round against the clock.</summary>
    private static PictureTriangle[] Wall(Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool isTwoSided = false) => [new(a, b, c, isTwoSided), new(a, c, d, isTwoSided)];

    private static PictureTriangle[] Box(Vector3 least, Vector3 most)
    {
        Vector3 P(int i) => new((i & 1) == 0 ? least.X : most.X, (i & 2) == 0 ? least.Y : most.Y, (i & 4) == 0 ? least.Z : most.Z);
        return [.. Wall(P(4), P(5), P(7), P(6)), .. Wall(P(1), P(0), P(2), P(3)), .. Wall(P(5), P(1), P(3), P(7)), .. Wall(P(0), P(4), P(6), P(2)), .. Wall(P(6), P(7), P(3), P(2)), .. Wall(P(0), P(1), P(5), P(4))];
    }

    /// <summary>Where a point is in the picture, from -1 to 1 each way.</summary>
    private static Vector2 Seen(PictureAngle from, Vector3 point)
    {
        var p = Vector3.Transform(point - from.Eye, Quaternion.Conjugate(PictureAngle.Facing(from.Yaw, from.Pitch)));
        // How far off the furthest is, is of what's seen, and not of the corners behind that.
        Assert.True(-p.Z >= from.Near * 0.999f);
        return new Vector2(p.X, p.Y) / (-p.Z * MathF.Tan(PictureAngle.Fov / 2 * MathF.PI / 180));
    }

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(0.1f, 9, 0.1f)]
    [InlineData(400, 30, 250)]
    [InlineData(0.02f, 0.01f, 0.05f)]
    public void AllOfItIsInAndFillsThePicture(float x, float y, float z)
    {
        var box = Box(new Vector3(5, -3, 2), new Vector3(5 + x, -3 + y, 2 + z));
        var from = PictureAngle.Of(box, [], isSomeone: false)!.Value;
        var at = box.SelectMany(t => new[] { t.A, t.B, t.C }).Select(p => Seen(from, p)).ToList();
        var furthest = at.Max(p => MathF.Max(MathF.Abs(p.X), MathF.Abs(p.Y)));
        Assert.InRange(furthest, 0.85f, 0.95f);
        // In the middle, whichever way it's the larger.
        Assert.True(MathF.Abs(at.Max(p => p.X) + at.Min(p => p.X)) < 0.02f || MathF.Abs(at.Max(p => p.Y) + at.Min(p => p.Y)) < 0.02f);
    }

    [Fact]
    public void AThingIsSeenFromAboveAndSomeoneInTheFace()
    {
        var box = Box(-Vector3.One, Vector3.One);
        Assert.True(PictureAngle.Of(box, [], isSomeone: false)!.Value.Pitch < -0.3f);
        var face = PictureAngle.Of(box, [], isSomeone: true)!.Value;
        Assert.InRange(face.Pitch, -0.2f, 0);
        Assert.True(face.Eye.Z > 3);
    }

    /// <summary>A wall with one side is seen from that side, and a floor from well above.</summary>
    [Fact]
    public void WhatsBetterSeenFromElsewhereIs()
    {
        var away = Wall(new(1, 0, 0), new(-1, 0, 0), new(-1, 2, 0), new(1, 2, 0));
        Assert.True(PictureAngle.Of(away, [], false)!.Value.Eye.Z < 0);
        Assert.True(PictureAngle.Of(away, [], true)!.Value.Eye.Z < 0);
        // One that's seen from both is left where things are.
        Assert.True(PictureAngle.Of([.. away.Select(t => t with { IsTwoSided = true })], [], false)!.Value.Eye.Z > 0);
        var floor = Wall(new(-9, 0, 9), new(9, 0, 9), new(9, 0, -9), new(-9, 0, -9));
        Assert.True(PictureAngle.Of(floor, [], false)!.Value.Pitch < -0.8f);
        var ceiling = Wall(new(-9, 0, -9), new(9, 0, -9), new(9, 0, 9), new(-9, 0, 9));
        Assert.True(PictureAngle.Of(ceiling, [], false)!.Value.Eye.Y < 0);
    }

    [Fact]
    public void ThereMayBeNothingToLookAt()
    {
        Assert.Null(PictureAngle.Of([], [], false));
        var sparks = PictureAngle.Of([], [new(0, 1, 0), new(1, 2, 0)], false);
        Assert.InRange(Seen(sparks!.Value, new(0, 1, 0)).Length(), 0, 1.4f);
        // A corner that isn't anywhere is left out.
        Assert.True(float.IsFinite(PictureAngle.Of([.. Box(-Vector3.One, Vector3.One), new(new(float.NaN), Vector3.One, Vector3.Zero, true)], [], false)!.Value.Eye.X));
    }
}
