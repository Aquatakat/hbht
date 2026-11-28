using System.Globalization;
using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;

namespace HBHT.Rom.Tests;

/// <summary>
/// The goal's steps judged by the keep-question (docs/systems/cameras.md, "The churn"), which the scripted fights' churn
/// (<c>StartEarlyTests.ChurnMeasure</c>), the serving test and the tapes' hook share. A goal step (more than 1.5° of yaw, 0.4 of
/// distance or 0.8 of aim in a tick) is unneeded where the goal before it would have kept the subject after it: everyone who must be
/// seen seen and in frame, and the featured subject within the keep middle. The rest are needed, and each is set beside the least move
/// from the goal before that would have served (<see cref="Least"/>), so the excess is what the camera moved past what it had to.
/// Index 0 of a pair is watching, 1 control.
/// </summary>
internal sealed class GoalSteps
{
    /// <summary>
    /// The keep middle: the featured subject within <see cref="CameraTuning.StopCentre"/> plus this of the frame's half-width times the
    /// lens's margin. The keeper's slice settles it.
    /// </summary>
    public const float KeepMiddle = 0.15f;

    /// <summary>
    /// A move's size in degrees: yaw and pitch as they are, the aim's travel at <see cref="AimDegrees"/> a unit (about what a unit
    /// subtends at the battle's distances), and the distance's change at <see cref="DistanceDegrees"/> a doubling's worth of its log.
    /// </summary>
    public const float AimDegrees = 5, DistanceDegrees = 20;

    private static float Rad(float degrees) => degrees * MathF.PI / 180;

    public int[] Unneeded = new int[2], Needed = new int[2];

    /// <summary>Needed steps no move in the search would have served.</summary>
    public int[] Unreachable = new int[2];

    /// <summary>Over the needed steps the search reached: the move made less the least that served, summed and at most, in degrees.</summary>
    public float[] ExcessSum = new float[2], ExcessMost = new float[2];

    public List<string> Notes { get; } = [];

    /// <summary>Whether a step from one goal to another is a step: more than 1.5° of yaw, 0.4 of distance or 0.8 of aim in a tick.</summary>
    public static bool Steps(Shot a, Shot b) =>
        MathF.Abs(Shot.Wrap(a.Yaw - b.Yaw)) > Rad(1.5f) || MathF.Abs(a.Distance - b.Distance) > 0.4f || Vector3.Distance(a.Aim, b.Aim) > 0.8f;

    /// <summary>
    /// The keep-question: every subject weighing <see cref="CameraTuning.ServeWeight"/> or more in frame and seen (by the arena and the
    /// bodies), and every featured one (weighing 1 or more) within the keep middle. A shot with no subject to keep doesn't keep.
    /// </summary>
    public static bool Keeps(Shot shot, IReadOnlyList<ShotSubject> subjects, EnhancedCamera camera)
    {
        var t = camera.Tuning;
        return camera.Finder is { } finder
            && ShotJudge.Serves(shot, subjects, new SightQuestion { Lens = t.Lens, Sight = finder.Sight, LeastWeight = t.ServeWeight, AnyNeeded = true })
            && ShotJudge.Serves(shot, subjects, new SightQuestion { Lens = t.Lens, LeastWeight = 1, Central = t.StopCentre + KeepMiddle });
    }

    /// <summary>A move's size in degrees (<see cref="AimDegrees"/>, <see cref="DistanceDegrees"/>).</summary>
    public static float Size(Shot a, Shot b) =>
        MathF.Abs(Shot.Wrap(b.Yaw - a.Yaw)) * 180 / MathF.PI + MathF.Abs(b.Pitch - a.Pitch) * 180 / MathF.PI
        + AimDegrees * Vector3.Distance(a.Aim, b.Aim) + DistanceDegrees * MathF.Abs(MathF.Log2(MathF.Max(b.Distance, 1e-3f) / MathF.Max(a.Distance, 1e-3f)));

    /// <summary>
    /// The least move from <paramref name="from"/> that keeps the subjects: the aim panned toward the featured subjects' middle (else
    /// all the kept ones') by quarters, at the same yaw, pitch and distance, or with the yaw turned either way in 5° steps up to 90°, or
    /// raised by 4° steps up to 12°; the least in size. Null where none keeps them.
    /// </summary>
    public static (Shot Shot, float Size)? Least(Shot from, IReadOnlyList<ShotSubject> subjects, EnhancedCamera camera)
    {
        var t = camera.Tuning;
        var featured = subjects.Where(s => s.Weight >= 1).ToList();
        var kept = featured.Count > 0 ? featured : subjects.Where(s => s.Weight >= t.ServeWeight).ToList();
        if (kept.Count == 0)
            return null;
        var middle = ShotFraming.Middle(kept);
        (Shot, float)? best = null;
        for (var rise = 0; rise <= 12; rise += 4)
        {
            for (var turn = 0; turn <= 90; turn += 5)
            {
                foreach (var sign in turn == 0 ? (int[])[1] : [1, -1])
                {
                    for (var pan = 0; pan <= 4; pan++)
                    {
                        var shot = new Shot(Vector3.Lerp(from.Aim, middle, pan / 4f), from.Yaw + Rad(sign * turn),
                            from.Pitch + Rad(rise), from.Distance);
                        var size = Size(from, shot);
                        if (best is { } b && size >= b.Item2)
                            continue;
                        if (Keeps(shot, subjects, camera))
                            best = (shot, size);
                    }
                }
            }
        }
        return best;
    }

    /// <summary>
    /// One goal step, from <paramref name="was"/> to <paramref name="now"/>, with the camera's subjects after it. The caller has decided
    /// it's a step that counts (<see cref="Steps"/>, outside a cut's own, the player's hand, a turn's opening and a mode's edges).
    /// </summary>
    public void Step(int d, int mode, Shot was, Shot now, EnhancedCamera camera, string framed)
    {
        var subjects = camera.Subjects;
        if (Keeps(was, subjects, camera))
        {
            Unneeded[mode]++;
            Notes.Add(string.Create(CultureInfo.InvariantCulture,
                $"unneeded at {d} ({(mode == 0 ? "watching" : "control")}): {Size(was, now):F0} deg moved, framed {framed}, kind {camera.Kind}"));
            return;
        }
        Needed[mode]++;
        if (Least(was, subjects, camera) is not { } least)
        {
            Unreachable[mode]++;
            return;
        }
        var excess = MathF.Max(0, Size(was, now) - least.Size);
        ExcessSum[mode] += excess;
        ExcessMost[mode] = MathF.Max(ExcessMost[mode], excess);
        if (excess > 20)
            Notes.Add(string.Create(CultureInfo.InvariantCulture,
                $"needed at {d} ({(mode == 0 ? "watching" : "control")}): {Size(was, now):F0} deg moved where {least.Size:F0} served, framed {framed}, kind {camera.Kind}"));
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"goal steps unneeded watching {Unneeded[0]}, control {Unneeded[1]}; needed watching {Needed[0]} ({Unreachable[0]} past the search), " +
        $"control {Needed[1]} ({Unreachable[1]}); excess over the least move watching {ExcessSum[0]:F2} deg, most {ExcessMost[0]:F0}, " +
        $"control {ExcessSum[1]:F2}, most {ExcessMost[1]:F0}");
}
