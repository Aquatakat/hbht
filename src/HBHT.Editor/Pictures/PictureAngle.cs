using System.Numerics;

namespace HBHT.Editor;

/// <summary>A triangle of a model as it stands for its picture.</summary>
/// <param name="IsTwoSided">Whether it's seen from behind too.</param>
public readonly record struct PictureTriangle(Vector3 A, Vector3 B, Vector3 C, bool IsTwoSided);

/// <summary>
/// Where a model is looked at from for its picture: from in front and a little to the side and above, unless it's far better seen from elsewhere, as a wall is that has only one side, or a floor. And from
/// as near as has all of it in.
/// </summary>
/// <param name="Yaw">How far round it, in radians: 0 is in front, from where +Z is.</param>
/// <param name="Pitch">How far up, in radians, negative as it's looked down on.</param>
/// <param name="Eye">Where the camera is.</param>
/// <param name="Near">How far off the nearest of it is, and <paramref name="Far"/> the furthest.</param>
public readonly record struct PictureAngle(float Yaw, float Pitch, Vector3 Eye, float Near, float Far)
{
    /// <summary>How much the camera sees, up and down and across, in degrees. Little, as a wide one near a thing bends it.</summary>
    public const float Fov = 28;

    // How much better a side has to be than the one before it, so that things of a kind are all seen from the same one.
    private const float FarBetter = 1.6f;

    /// <summary>Which way the camera faces, looking from a side.</summary>
    public static Quaternion Facing(float yaw, float pitch) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch);

    private static readonly (float Yaw, float Pitch)[] AsThings =
    [
        (0.6f, -0.4f), (-0.6f, -0.4f), (0.6f, -0.95f), (0.6f + MathF.PI, -0.4f), (-0.6f + MathF.PI, -0.4f), (0.6f + MathF.PI, -0.95f), (0, -0.2f), (MathF.PI / 2, -0.2f), (MathF.PI, -0.2f), (-MathF.PI / 2, -0.2f),
        (0.6f, 0.6f),
    ];

    private static readonly (float Yaw, float Pitch)[] AsSomeone = [(0.45f, -0.12f), (0, -0.12f), .. AsThings];

    /// <summary>The way to look at something.</summary>
    /// <param name="points">What else is to be in the picture, such as particles.</param>
    /// <param name="isSomeone">Whether it's a body, which is looked at as a person would: in the face.</param>
    /// <returns>Null where there's nothing to look at.</returns>
    public static PictureAngle? Of(IReadOnlyList<PictureTriangle> triangles, IReadOnlyList<Vector3> points, bool isSomeone)
    {
        if (triangles.Count == 0 && points.Count == 0)
            return null;
        var ways = isSomeone ? AsSomeone : AsThings;
        var (best, most) = (ways[0], -1f);
        foreach (var way in ways)
        {
            var seen = Seen(triangles, Vector3.Transform(Vector3.UnitZ, Facing(way.Yaw, way.Pitch)));
            if (most >= 0 && seen <= most * FarBetter)
                continue;
            (best, most) = (way, seen);
        }
        return From(triangles, points, best.Yaw, best.Pitch);
    }

    /// <summary>How much of it faces a way, as it's seen from there.</summary>
    private static float Seen(IReadOnlyList<PictureTriangle> triangles, Vector3 toward)
    {
        var seen = 0f;
        foreach (var t in triangles)
        {
            var facing = Vector3.Dot(Vector3.Cross(t.B - t.A, t.C - t.A), toward);
            seen += t.IsTwoSided ? MathF.Abs(facing) : MathF.Max(0, facing);
        }
        return seen;
    }

    /// <summary>Looks from a side, as near as has in all that's seen from there.</summary>
    private static PictureAngle From(IReadOnlyList<PictureTriangle> triangles, IReadOnlyList<Vector3> points, float yaw, float pitch)
    {
        var facing = Facing(yaw, pitch);
        var (toward, back) = (Vector3.Transform(Vector3.UnitZ, facing), Quaternion.Conjugate(facing));
        // A little more than the camera sees, for a margin.
        var slope = MathF.Tan(Fov / 2 * MathF.PI / 180) * 0.94f;
        var (right, left, up, down, nearest, furthest) = (float.MinValue, float.MinValue, float.MinValue, float.MinValue, float.MinValue, float.MaxValue);
        foreach (var t in triangles)
        {
            if (!t.IsTwoSided && Vector3.Dot(Vector3.Cross(t.B - t.A, t.C - t.A), toward) <= 0)
                continue;
            Take(t.A);
            Take(t.B);
            Take(t.C);
        }
        foreach (var p in points)
            Take(p);
        // All of it faces away, so there's nothing to see, from as far as any.
        if (right == float.MinValue)
        {
            foreach (var t in triangles)
                Take(t.A);
        }
        // Each side of what's seen is a plane through the eye, so where the eye is follows from what's the furthest out on each.
        var distance = MathF.Max(MathF.Max((right + left) / 2, (up + down) / 2) / slope, nearest + 0.001f);
        var eye = new Vector3((right - left) / 2, (up - down) / 2, distance);
        return new PictureAngle(yaw, pitch, Vector3.Transform(eye, facing), distance - nearest, distance - furthest);

        void Take(Vector3 point)
        {
            var p = Vector3.Transform(point, back);
            if (!float.IsFinite(p.X + p.Y + p.Z))
                return;
            (right, left) = (MathF.Max(right, p.X + p.Z * slope), MathF.Max(left, -p.X + p.Z * slope));
            (up, down) = (MathF.Max(up, p.Y + p.Z * slope), MathF.Max(down, -p.Y + p.Z * slope));
            (nearest, furthest) = (MathF.Max(nearest, p.Z), MathF.Min(furthest, p.Z));
        }
    }
}
