using System.Numerics;

namespace HBHT.Core.Physics;

/// <summary>A line against a triangle, for the drawn-triangle worlds (<see cref="VisibleWorld"/>, <see cref="LensWorld"/>).</summary>
internal static class RayTriangle
{
    /// <summary>How far along the line it crosses triangle abc, from 0 to 1, or null (Möller–Trumbore, both faces).</summary>
    public static float? Cross(in Vector3 a, in Vector3 b, in Vector3 c, in Vector3 from, in Vector3 delta)
    {
        var ab = b - a;
        var ac = c - a;
        var p = Vector3.Cross(delta, ac);
        var det = Vector3.Dot(ab, p);
        if (MathF.Abs(det) < 1e-9f)
            return null;
        var inverse = 1 / det;
        var s = from - a;
        var u = Vector3.Dot(s, p) * inverse;
        if (u < 0 || u > 1)
            return null;
        var q = Vector3.Cross(s, ab);
        var v = Vector3.Dot(delta, q) * inverse;
        if (v < 0 || u + v > 1)
            return null;
        var share = Vector3.Dot(ac, q) * inverse;
        return share is >= 0 and <= 1 ? share : null;
    }
}
