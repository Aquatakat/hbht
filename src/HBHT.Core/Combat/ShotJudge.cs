using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>
/// What a shot is asked to do for its subjects (docs/systems/cameras.md, "Whether a shot serves"): the one test of whether it sees
/// them, the question given as data. Each site asks one of a few named questions (<see cref="SightQuestion"/>), so where two differ the
/// difference is written in the question, not in a test of its own.
/// </summary>
public readonly record struct SightQuestion
{
    public SightQuestion()
    {
    }

    /// <summary>The frame each subject must be held in (its margins), the subject's centre taken as a point.</summary>
    public required Lens Lens { get; init; }

    /// <summary>What may hide a subject, the arena's collision and the bodies drawn, at its body scale; null asks only the framing.</summary>
    public SightLines? Sight { get; init; }

    /// <summary>The field the eye must stand on and above the ground of (<see cref="ShotFinder.Outside"/>, <see cref="ShotFinder.UnderGround"/>), if asked.</summary>
    public ShotFinder? Field { get; init; }

    /// <summary>Subjects weighing less are left out of the question; and with <see cref="AnyNeeded"/>, at least one must be left in.</summary>
    public float LeastWeight { get; init; } = float.NegativeInfinity;

    /// <summary>Whether a question with no subject in it fails (a shot serving no one doesn't serve).</summary>
    public bool AnyNeeded { get; init; }

    /// <summary>
    /// How many subjects past the first another body may hide, the arena never (a body moves; <see cref="ShotFinder.Serves"/>): 0 for
    /// none hidden at all.
    /// </summary>
    public int BodyHidesAllowed { get; init; }

    /// <summary>Subjects weighing this or less needn't be seen, only framed (the drift's own: what weighs nothing may pass behind).</summary>
    public float SeenAbove { get; init; } = float.NegativeInfinity;

    /// <summary>
    /// Instead of the lens's margins, each subject in front of the eye and within this much of the frame's half-width times the lens's
    /// margin (a stop's results, central: <see cref="CameraTuning.StopCentre"/>).
    /// </summary>
    public float? Central { get; init; }
}

/// <summary>Whether a shot serves its subjects, by a <see cref="SightQuestion"/>.</summary>
public static class ShotJudge
{
    /// <summary>
    /// The keep-question (docs/systems/cameras.md, "Keeping a stop's shot"), which the camera asks of a result stop's incumbent and the
    /// churn's yardstick asks of every goal step: every subject weighing <see cref="CameraTuning.ServeWeight"/> or more in frame and seen
    /// (by the arena and the bodies, <paramref name="sight"/>), and every featured one (weighing 1 or more) within
    /// <see cref="CameraTuning.StopKeepMiddle"/>. A shot with no subject to keep doesn't keep.
    /// </summary>
    public static bool Keeps(Shot shot, IReadOnlyList<ShotSubject> subjects, CameraTuning t, SightLines sight) =>
        Serves(shot, subjects, new SightQuestion { Lens = t.Lens, Sight = sight, LeastWeight = t.ServeWeight, AnyNeeded = true })
        && Serves(shot, subjects, new SightQuestion { Lens = t.Lens, LeastWeight = 1, Central = t.StopKeepMiddle });

    /// <summary>Whether <paramref name="shot"/> holds every subject <paramref name="q"/> asks about, and sees them as it asks.</summary>
    public static bool Serves(Shot shot, IReadOnlyList<ShotSubject> subjects, in SightQuestion q)
    {
        var eye = shot.Eye;
        var asked = 0;
        foreach (var s in subjects)
        {
            if (s.Weight < q.LeastWeight)
                continue;
            asked++;
            if (!Framed(shot, s, q))
                return false;
        }
        if (q.AnyNeeded && asked == 0)
            return false;
        if (q.Field is { } field && (field.Outside(eye) || field.UnderGround(eye)))
            return false;
        if (q.Sight is not { } sight)
            return true;
        var (index, byBodies) = (0, 0);
        foreach (var s in subjects)
        {
            if (s.Weight < q.LeastWeight)
                continue;
            var first = index++ == 0;
            if (s.Weight <= q.SeenAbove)
                continue;
            if (q.BodyHidesAllowed > 0)
            {
                if (sight.HiddenByWorld(eye, s) || sight.Hidden(eye, s) && (first || ++byBodies > q.BodyHidesAllowed))
                    return false;
            }
            else if (sight.Hidden(eye, s))
                return false;
        }
        return true;
    }

    /// <summary>Why <paramref name="shot"/> fails one subject: null where it serves it, else out of frame or hidden.</summary>
    public static string? Fault(Shot shot, ShotSubject s, in SightQuestion q) =>
        !Framed(shot, s, q) ? "out of frame" : q.Sight is { } sight && sight.Hidden(shot.Eye, s) ? "hidden" : null;

    private static bool Framed(Shot shot, ShotSubject s, in SightQuestion q)
    {
        if (q.Central is not { } within)
            return ShotFraming.Holds(shot, s with { Radius = 0 }, q.Lens);
        var (x, _, depth) = ShotFraming.OnScreen(shot, s.At, q.Lens);
        return depth > 0 && MathF.Abs(x) * q.Lens.Margin <= within;
    }
}
