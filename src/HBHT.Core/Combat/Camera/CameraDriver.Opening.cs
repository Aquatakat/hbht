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
        // The battle's first turn was chosen in its intro, which has pushed in onto it (Intro): the same choice, kept or cut as any.
        var choice = _intro is { } i && i.Who == who ? i.Choice : CameraOpening.Choose(who, last, tick, field, Reserves(battle, who));
        _intro = null;
        // Kept only where the pose shown, both as drawn now and where the mover comes to rest, already is the one chosen to within what
        // the eye can't tell; every other opening cuts, the battle's first turn and a turn straight from another's included.
        var keep = choice is not null && CameraOpening.Keeps(last, choice, t) && CameraOpening.Keeps(now, choice, t);
        _opening = (who, choice, keep ? last : choice?.Pose, keep);
        Log?.Openings.Add((tick, who, choice, keep));
        Log?.Note(choice is { } c
            ? FormattableString.Invariant($"{tick}: {who.Sheet.Name}'s turn opens{(keep ? " on the pose shown" : "")}, the pose chosen turned {Shot.Wrap(c.Pose.Yaw - last.Yaw) / Degrees.InRadians:F0}°, cost {c.Judgement.Cost:F1}{(c.Nearer || c.Outside ? FormattableString.Invariant($", fell back to {c.Pose.Distance:F1} at {Shot.Wrap(c.Pose.Yaw - last.Yaw) / Degrees.InRadians:F0}° ({c.Why})") : "")}{(c.Unseen ? $", NO POSE IN THE BAND SEES THEM ({c.Why})" : "")}{(c.Reserve is { } r ? $", no enemy on the field, looking to {r}, where a reserve will stand" : "")} ({c.Candidates} poses, {c.Judged} judged)")
            : FormattableString.Invariant($"{tick}: {who.Sheet.Name}'s turn opens, no opening shot sees them"));
        return _opening.Value.Pose is { } q ? (q, keep) : null;
    }

    /// <summary>With no living enemy on the field, the spawn of set 0 the nearest reserve to come will take, which the opening of the turn
    /// now held looked to; null otherwise. F3's intent says so.</summary>
    public string? OpeningReserve => _opening is { Choice.Reserve: { } r } ? r : null;

    /// <summary>
    /// Where the next reserves will stand (<see cref="Battle.ReserveSpawns"/>), for <paramref name="who"/>'s opening: read from the battle
    /// only while it's that turn's, as it is at every opening (the hold runs only while the battle waits on the player, and the intro's
    /// first turn is the battle's), so a battle run ahead of the drawing is never read for a later state. Nothing drawn, nothing changed.
    /// </summary>
    private static IReadOnlyList<(string Name, Vector3 At)>? Reserves(Battle battle, Combatant who) =>
        battle.Current == who && battle.ReserveWaits ? battle.ReserveSpawns() : null;

    /// <summary>The intro's push in (<see cref="Intro"/>): whose turn it opens, the opening chosen, its path and its length, drawn ticks.</summary>
    private (Combatant Who, CameraOpeningChoice Choice, CameraPath Path, int Ticks)? _intro;

    /// <summary>
    /// A battle's intro where its first turn is <paramref name="who"/>'s, a party member's (section 11): the battle's start is rule 17's
    /// cut, so the turn's opening is chosen on the intro's first drawn tick, for the bodies as they'll stand as it opens and with no view
    /// had (nothing paid for turning), and the intro is one move onto it: from <see cref="CameraTuning.PlannerIntroPush"/> farther back
    /// along its own line (nearer where the eye there is refused), pushing in and landing softly (rule 19) at rest on the opening's pose
    /// as the fade in ends, <paramref name="left"/> drawn ticks on, so the turn opens on it with no cut. Drawn by what's left of the
    /// fade, so an intro that runs short or long still arrives once, on time. The pose this tick and the next; null where the character
    /// isn't on the field.
    /// </summary>
    public (Shot Pose, Shot Next)? Intro(Combatant who, int left, BattleComposer composer, Battle battle, CameraTuning t)
    {
        left = Math.Max(0, left);
        if (_intro is not { } i || i.Who != who)
        {
            var field = Field(battle, composer, t);
            var tick = composer.Timeline().Now;
            if (CameraOpening.Choose(who, null, tick + left, field, Reserves(battle, who)) is not { } choice)
                return null;
            var to = choice.Pose;
            // Farther back, less far, then nearer (a pull out onto it) where the eye back there is refused.
            var from = to;
            var refused = new List<CameraRefusal>();
            foreach (var share in (ReadOnlySpan<float>)[1, 0.75f, 0.5f, 0.25f, -1, -0.75f, -0.5f, -0.25f])
            {
                var back = to with { Distance = to.Distance * (1 + t.PlannerIntroPush * share) };
                // The eye clear of what's drawn there and the whole way in (rule 21).
                if ((field.Arena.EyeFault(back.Eye) ?? field.Arena.FaultBetween(back, to)) is { } fault)
                {
                    refused.Add(fault);
                    continue;
                }
                from = back;
                break;
            }
            var ticks = Math.Max(1, left);
            var limits = PathLimits.Of(t);
            var path = CameraPath.Between(from, default, to, default, ticks, limits, land: PathLanding.Of(t, 0, ticks, int.MaxValue, ticks));
            if (!path.Fits)
                path = CameraPath.Between(from, default, to, default, ticks, limits, exact: true);
            _intro = i = (who, choice, path, ticks);
            _opening = null;
            Log?.Note(FormattableString.Invariant($"{tick}: the intro pushes in onto {who.Sheet.Name}'s opening over {ticks} ticks, from {from.Distance:F1} to {to.Distance:F1}{(refused.Count > 0 ? $" ({string.Join(", ", refused.Distinct())} farther)" : "")}, cost {choice.Judgement.Cost:F1} ({choice.Candidates} poses, {choice.Judged} judged){(choice.Unseen ? $", NO POSE IN THE BAND SEES THEM ({choice.Why})" : "")}{(choice.Reserve is { } r ? $", no enemy on the field, looking to {r}, where a reserve will stand" : "")}"));
        }
        var at = Math.Clamp(i.Ticks - left, 0, i.Ticks);
        return (i.Path.At(at, i.Choice.Pose), i.Path.At(Math.Min(at + 1, i.Ticks), i.Choice.Pose));
    }
}
