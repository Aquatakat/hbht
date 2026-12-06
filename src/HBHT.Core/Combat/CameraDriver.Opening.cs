using System.Globalization;
using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

// The opening shot's choice (section 11), made by the driver, which keeps it for the turn.
public sealed partial class CameraDriver
{
    private (Combatant Who, CameraOpeningChoice? Choice, Shot? Pose, bool Keep)? _opening;

    /// <summary>
    /// The opening shot of <paramref name="who"/>'s turn (section 11, <see cref="CameraOpening"/>), from the view last had,
    /// <paramref name="last"/>; chosen once a turn, on the tick it's first asked for, and kept till another's turn or a sequence of
    /// watching. Null where no candidate sees them, which leaves the present camera's own.
    /// </summary>
    public (Shot Pose, bool Keep)? Opening(Combatant who, Shot last, Shot now, BattleComposer composer, Battle battle, CameraTuning t)
    {
        if (_opening is { } o && o.Who == who)
            return o.Pose is { } p ? (p, o.Keep) : null;
        var field = Field(battle, composer, t);
        var tick = composer.Timeline().Now;
        var choice = CameraOpening.Choose(who, last, tick, field);
        // Kept only where the pose shown, both as drawn now and where the mover comes to rest, already is the one chosen to within what
        // the eye can't tell; every other opening cuts, the battle's first turn and a turn straight from another's included.
        var keep = choice is not null && CameraOpening.Keeps(last, choice, t) && CameraOpening.Keeps(now, choice, t);
        _opening = (who, choice, keep ? last : choice?.Pose, keep);
        Log?.Openings.Add((tick, who, choice, keep));
        Log?.Note(choice is { } c
            ? FormattableString.Invariant($"{tick}: {who.Sheet.Name}'s turn opens{(keep ? " on the pose shown" : "")}, the pose chosen turned {Shot.Wrap(c.Pose.Yaw - last.Yaw) / Deg:F0}°, cost {c.Judgement.Cost:F1}{(c.Nearer || c.Outside ? FormattableString.Invariant($", fell back to {c.Pose.Distance:F1} at {Shot.Wrap(c.Pose.Yaw - last.Yaw) / Deg:F0}° ({c.Why})") : "")}{(c.Unseen ? $", NO POSE IN THE BAND SEES THEM ({c.Why})" : "")} ({c.Candidates} poses, {c.Judged} judged)")
            : FormattableString.Invariant($"{tick}: {who.Sheet.Name}'s turn opens, no opening shot sees them"));
        return _opening.Value.Pose is { } q ? (q, keep) : null;
    }
}
