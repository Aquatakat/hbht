using System.Diagnostics;

namespace HBHT.Core.Combat;

/// <summary>
/// Wall time, for measuring only (docs/battle-camera-design.md, section 10's work budget): the driver's ticks and the cost of a unit of
/// work by planning phase (<see cref="CameraChain.Planning.Calibration"/>). Nothing the camera does reads it, so a replay is the same.
/// </summary>
public static class CameraProfile
{
    public static long Now => Stopwatch.GetTimestamp();

    public static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
}
