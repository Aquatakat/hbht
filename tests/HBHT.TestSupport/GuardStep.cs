using System.Numerics;

namespace HBHT.TestSupport;

/// <summary>
/// A step back for the town guard's model, worked out here: his left foot goes back, he shifts his weight onto it, and his right comes after. A foot that's down stays where it is on the ground while <c>transform 2</c>, the whole of
/// him, goes back over it, as someone at the model in Blender would have it. Nothing of it is the game's.
/// </summary>
public static class GuardStep
{
    /// <summary>How long it takes, in seconds, and how far back it goes.</summary>
    public const float Seconds = 1, Back = 0.55f;

    /// <summary>How many ticks it lasts, both its ends shown.</summary>
    public const int Ticks = (int)(Seconds * 60) + 1;

    /// <summary>The transforms that are his ankles, with when each foot is off the ground.</summary>
    public static readonly (int Ankle, float Up, float Down)[] Feet = [(15, 0.1f, 0.5f), (16, 0.5f, 0.9f)];

    private static float Smooth(float u) => Math.Clamp(u, 0, 1) is var x ? x * x * (3 - 2 * x) : 0;

    /// <summary>How far back he is by a time.</summary>
    public static float BackBy(float time) => Back * Smooth((time - 0.15f) / 0.75f);

    private static Quaternion About(Vector3 axis, float angle) => Quaternion.CreateFromAxisAngle(axis, angle);

    /// <summary>Its keyframes for a file that has the guard's model, one a tick.</summary>
    /// <param name="across">How far to his left he goes as well by the end, and <paramref name="turn"/> how far he turns to it, in radians, all by <c>transform 2</c>.</param>
    public static IEnumerable<(string Part, string Path, float[] Times, float[] Values)> Channels(BlenderFile file, float across = 0, float turn = 0)
    {
        var times = Enumerable.Range(0, Ticks).Select(i => i / 60f).ToArray();
        Vector3 Place(int part) => file.Stands($"transform {part}", "translation") is var p ? new Vector3(p[0], p[1], p[2]) : default;
        float[] Places(Func<float, Vector3> of) => [.. times.SelectMany(t => of(t) is var v ? new[] { v.X, v.Y, v.Z } : [])];
        float[] Turns(Func<float, Quaternion> of) => [.. times.SelectMany(t => of(t) is var q ? new[] { q.X, q.Y, q.Z, q.W } : [])];

        yield return ("transform 2", "translation", times, Places(t => Place(2) + new Vector3(across * BackBy(t) / Back, 0, -BackBy(t))));
        if (turn != 0)
            yield return ("transform 2", "rotation", times, Turns(t => About(Vector3.UnitY, turn * BackBy(t) / Back)));
        // A little down, so that his knees have something to give.
        const float Give = 0.05f;
        yield return ("transform 3", "translation", times, Places(_ => Place(3) - new Vector3(0, Give, 0)));
        yield return ("transform 3", "rotation", times, Turns(_ => Quaternion.Identity));
        foreach (var part in new[] { 6, 11, 21 })
            yield return ($"transform {part}", "rotation", times, Turns(_ => Quaternion.Identity));
        foreach (var (upper, lower, hand, side) in new[] { (9, 17, 22, 1), (10, 19, 23, -1) })
        {
            yield return ($"transform {upper}", "rotation", times, Turns(_ => About(Vector3.UnitZ, side * 1.35f)));
            yield return ($"transform {lower}", "rotation", times, Turns(_ => About(Vector3.UnitY, side * 0.3f)));
            yield return ($"transform {hand}", "rotation", times, Turns(_ => Quaternion.Identity));
        }
        foreach (var (thigh, shin, foot) in new[] { (4, 7, 0), (5, 8, 1) })
        {
            var (ankle, up, down) = Feet[foot];
            var (hip, knee, end) = (Place(thigh), Place(shin), Place(ankle));
            var stands = hip.Y + knee.Y + end.Y;
            (float Thigh, float Shin) Bent(float t)
            {
                var u = (t - up) / (down - up);
                var at = new Vector2(hip.Z + knee.Z + end.Z - Back * Smooth(u) + BackBy(t), stands + 0.09f * MathF.Sin(MathF.PI * Math.Clamp(u, 0, 1)));
                var to = at - new Vector2(hip.Z, hip.Y - Give);
                var (a, b) = (new Vector2(knee.Y, knee.Z).Length(), new Vector2(end.Y, end.Z).Length());
                var d = MathF.Min(to.Length(), (a + b) * 0.9999f);
                var bend = MathF.Acos(Math.Clamp((a * a + d * d - b * b) / (2 * a * d), -1, 1));
                var first = Angle(to.X, to.Y) - bend;
                var mid = new Vector2(-a * MathF.Sin(first), -a * MathF.Cos(first));
                return (first - Angle(knee.Z, knee.Y), Angle(to.X - mid.X, to.Y - mid.Y) - Angle(end.Z, end.Y));
            }
            yield return ($"transform {thigh}", "rotation", times, Turns(t => About(Vector3.UnitX, Bent(t).Thigh)));
            yield return ($"transform {shin}", "rotation", times, Turns(t => Bent(t) is var b ? About(Vector3.UnitX, b.Shin - b.Thigh) : default));
            yield return ($"transform {ankle}", "rotation", times, Turns(t => About(Vector3.UnitX, -Bent(t).Shin)));
        }

        // How far something that points down is turned about X to point another way.
        static float Angle(float z, float y) => MathF.Atan2(-z, -y);
    }
}
