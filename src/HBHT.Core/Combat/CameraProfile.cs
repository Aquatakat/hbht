using System.Diagnostics;

namespace HBHT.Core.Combat;

/// <summary>
/// Wall time by phase of the driver's planning, for measuring only (docs/battle-camera-design.md, section 10's work budget): nothing the
/// camera does reads it, so a replay is the same whatever it holds. Per thread, since the tests run battles side by side.
/// </summary>
public static class CameraProfile
{
    public const int Candidates = 0, Cheap = 1, Pricing = 2, Sight = 3, Path = 4, Thinning = 5, Check = 6, Moments = 7, Count = 8;

    public static readonly string[] Names = ["making candidates", "cheap judgements", "pricing", "sight", "path's passes", "thinning", "driver's check", "moments"];

    [ThreadStatic] private static long[]? _ticks;

    public static long[] Ticks => _ticks ??= new long[Count];

    public static long Now => Stopwatch.GetTimestamp();

    public static void Add(int phase, long since) => Ticks[phase] += Stopwatch.GetTimestamp() - since;

    public static void Reset() => Array.Clear(Ticks);

    public static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
}
