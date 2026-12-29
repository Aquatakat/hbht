namespace HBHT.Views;

/// <summary>Between Godot's vectors and <see cref="System.Numerics"/>, which the plugins and the core use. The axes are the same.</summary>
public static class Vectors
{
    public static Godot.Vector3 ToGodot(this System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

    public static Godot.Quaternion ToGodot(this System.Numerics.Quaternion q) => new(q.X, q.Y, q.Z, q.W);

    public static System.Numerics.Vector3 ToNumerics(this Godot.Vector3 v) => new(v.X, v.Y, v.Z);

    /// <summary>A move, by the rows of a matrix that takes what's on its left.</summary>
    public static Godot.Transform3D ToGodot(this System.Numerics.Matrix4x4 m) => new(new Godot.Basis(new(m.M11, m.M12, m.M13), new(m.M21, m.M22, m.M23), new(m.M31, m.M32, m.M33)), new(m.M41, m.M42, m.M43));

    public static Godot.Vector2 ToGodot(this System.Numerics.Vector2 v) => new(v.X, v.Y);

    public static System.Numerics.Quaternion ToNumerics(this Godot.Quaternion q) => new(q.X, q.Y, q.Z, q.W);

    public static System.Numerics.Vector2 ToNumerics(this Godot.Vector2 v) => new(v.X, v.Y);
}
