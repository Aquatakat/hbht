using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>
/// What a shot is asked to do for its subjects (docs/systems/cameras.md, "The composer's question"): the one test of whether it sees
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
}

/// <summary>Whether a shot serves its subjects, by a <see cref="SightQuestion"/>.</summary>
public static class ShotJudge
{
    /// <summary>Whether <paramref name="shot"/> holds every subject <paramref name="q"/> asks about, and sees them as it asks.</summary>
    public static bool Serves(Shot shot, IReadOnlyList<ShotSubject> subjects, in SightQuestion q)
    {
        var eye = shot.Eye;
        foreach (var s in subjects)
        {
            if (!Framed(shot, s, q))
                return false;
        }
        if (q.Field is { } field && (field.Outside(eye) || field.UnderGround(eye)))
            return false;
        if (q.Sight is not { } sight)
            return true;
        foreach (var s in subjects)
        {
            if (sight.Hidden(eye, s))
                return false;
        }
        return true;
    }

    /// <summary>Why <paramref name="shot"/> fails one subject: null where it serves it, else out of frame or hidden.</summary>
    public static string? Fault(Shot shot, ShotSubject s, in SightQuestion q) =>
        !Framed(shot, s, q) ? "out of frame" : q.Sight is { } sight && sight.Hidden(shot.Eye, s) ? "hidden" : null;

    private static bool Framed(Shot shot, ShotSubject s, in SightQuestion q) => ShotFraming.Holds(shot, s with { Radius = 0 }, q.Lens);
}
