using System.Numerics;

namespace HBHT.TestSupport;

/// <summary>
/// A fall for the town guard's model, posed here by hand: struck, he staggers back, his knees go and he slides down to sit slumped, his head on his chest. It's told by which way each part points, as someone at the
/// model's parts in Blender would have it, and nothing of it is the game's.
/// </summary>
public static class GuardFall
{
    /// <summary>How long it takes: to the last of its keys, in seconds.</summary>
    public const float Seconds = 2;

    // Each part by what it's under, the parts that turn. The model faces +Z with its arms out and its left at +X where nothing's turned.
    private static readonly (int Part, int Under)[] Parts = [(3, 0), (6, 3), (11, 6), (21, 11), (9, 6), (17, 9), (22, 17), (10, 6), (19, 10), (23, 19), (4, 3), (7, 4), (15, 7), (5, 3), (8, 5), (16, 8)];

    /// <summary>A moment: where the hips are from where they stand, and which way parts are turned, in the model's space.</summary>
    private sealed record Moment(float At, Vector3 Hips, Dictionary<int, Quaternion> Turned);

    private static Quaternion Turn(float x, float y = 0, float z = 0) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, Radians(y)) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, Radians(x)) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, Radians(z));

    private static float Radians(float degrees) => degrees * MathF.PI / 180;

    /// <summary>An arm pointed down by <paramref name="down"/> degrees and swung forward: the right one's at −X, the left one's at +X.</summary>
    private static Quaternion Arm(bool isRight, float down, float forward) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, Radians(isRight ? forward : -forward)) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, Radians(isRight ? down : -down));

    private static readonly Moment[] Moments =
    [
        new(0.35f, new(0, -0.03f, -0.1f), new()
        {
            [3] = Turn(8), [6] = Turn(22), [11] = Turn(5), [21] = Turn(-10),
            [9] = Arm(true, 40, 20), [17] = Arm(true, 10, 70), [22] = Arm(true, 10, 70), [10] = Arm(false, 35, 10), [19] = Arm(false, 20, 50), [23] = Arm(false, 20, 50),
            [4] = Turn(-20), [7] = Turn(5), [15] = Turn(0), [5] = Turn(12), [8] = Turn(30), [16] = Turn(20),
        }),
        new(0.9f, new(0, -0.45f, -0.25f), new()
        {
            [3] = Turn(-5), [6] = Turn(5, 8), [11] = Turn(20), [21] = Turn(25),
            [9] = Arm(true, 60, 20), [17] = Arm(true, 45, 50), [22] = Arm(true, 45, 50), [10] = Arm(false, 65, 10), [19] = Arm(false, 50, 30), [23] = Arm(false, 50, 30),
            [4] = Turn(-65, 8), [7] = Turn(20, 8), [15] = Turn(0, 8), [5] = Turn(-60, -10), [8] = Turn(25, -10), [16] = Turn(5, -10),
        }),
        new(1.35f, new(0, -0.83f, -0.4f), new()
        {
            [3] = Turn(-28, 0, 4), [6] = Turn(-18, 8, 6), [11] = Turn(5, 8, 6), [21] = Turn(15, 8, 8),
            [9] = Arm(true, 62, 5), [17] = Arm(true, 70, 30), [22] = Arm(true, 70, 30), [10] = Arm(false, 66, 0), [19] = Arm(false, 70, 25), [23] = Arm(false, 70, 25),
            [4] = Turn(-128, 16), [7] = Turn(-32, 16), [15] = Turn(-10, 16), [5] = Turn(-88, -14), [8] = Turn(-82, -14), [16] = Turn(-60, -20),
        }),
        new(1.7f, new(0, -0.8f, -0.4f), new()
        {
            [3] = Turn(-24, 0, 5), [6] = Turn(-10, 10, 10), [11] = Turn(28, 12, 12), [21] = Turn(48, 16, 14),
            [9] = Arm(true, 72, 10), [17] = Arm(true, 58, 40), [22] = Arm(true, 40, 40), [10] = Arm(false, 70, 0), [19] = Arm(false, 78, 20), [23] = Arm(false, 68, 20),
            [4] = Turn(-134, 18), [7] = Turn(-24, 18), [15] = Turn(-4, 18), [5] = Turn(-88, -16), [8] = Turn(-86, -16), [16] = Turn(-52, -34),
        }),
        new(Seconds, new(0, -0.83f, -0.4f), new()
        {
            [3] = Turn(-24, 0, 6), [6] = Turn(-8, 10, 13), [11] = Turn(34, 14, 16), [21] = Turn(58, 18, 18),
            [9] = Arm(true, 74, 12), [17] = Arm(true, 58, 45), [22] = Arm(true, 30, 45), [10] = Arm(false, 68, 0), [19] = Arm(false, 80, 18), [23] = Arm(false, 62, 18),
            [4] = Turn(-136, 20), [7] = Turn(-22, 20), [15] = Turn(-2, 20), [5] = Turn(-89, -17), [8] = Turn(-88, -17), [16] = Turn(-48, -40),
        }),
    ];

    /// <summary>Its keyframes for a file that has the guard's model, as Blender samples them: every frame of the scene, from frame 1.</summary>
    public static IEnumerable<(string Part, string Path, float[] Times, float[] Values)> Channels(BlenderFile file, int framesPerSecond = 24)
    {
        var frames = (int)(Seconds * framesPerSecond) + 1;
        var times = Enumerable.Range(1, frames).Select(f => f / (float)framesPerSecond).ToArray();
        var stands = file.Stands("transform 3", "translation");
        var start = new Vector3(stands[0], stands[1], stands[2]);
        yield return ("transform 3", "translation", times, [.. Enumerable.Range(0, frames).SelectMany(f =>
        {
            var at = start + Between(f / (float)framesPerSecond, _ => Vector3.Zero, m => m.Hips, Vector3.Lerp);
            return new[] { at.X, at.Y, at.Z };
        })]);
        foreach (var (part, under) in Parts)
        {
            var name = $"transform {part}";
            var r = file.Stands(name, "rotation");
            var standing = new Quaternion(r[0], r[1], r[2], r[3]);
            yield return (name, "rotation", times, [.. Enumerable.Range(0, frames).SelectMany(f =>
            {
                var q = Between(f / (float)framesPerSecond, _ => standing, m => (under == 0 ? Quaternion.Identity : Quaternion.Conjugate(m.Turned[under])) * m.Turned[part], Quaternion.Slerp);
                return new[] { q.X, q.Y, q.Z, q.W };
            })]);
        }
    }

    private static T Between<T>(float time, Func<int, T> first, Func<Moment, T> of, Func<T, T, float, T> mix)
    {
        var next = Array.FindIndex(Moments, m => m.At > time);
        if (next < 0)
            return of(Moments[^1]);
        var (from, at) = next == 0 ? (first(0), 0f) : (of(Moments[next - 1]), Moments[next - 1].At);
        var u = (time - at) / (Moments[next].At - at);
        return mix(from, of(Moments[next]), u * u * (3 - 2 * u));
    }
}
