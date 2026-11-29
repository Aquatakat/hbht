using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>An opening shot chosen (<see cref="CameraOpening.Choose"/>): the pose, its judgement, and the work spent choosing it.</summary>
/// <param name="Candidates">Poses made.</param>
/// <param name="Judged">Poses judged with sight.</param>
/// <param name="SightTests">Sight tests spent.</param>
/// <param name="Work">The work counted as the driver counts it (<see cref="CameraTuning.PlannerCheapWork"/>, <see cref="CameraTuning.PlannerSightWork"/>).</param>
public sealed record CameraOpeningChoice(Shot Pose, CameraJudgement Judgement, int Candidates, int Judged, int SightTests, long Work,
    Combatant? Nearest);

/// <summary>
/// The opening shot of a party member's turn (docs/battle-camera-design.md, section 11), under <see cref="CameraTuning.Planner"/>:
/// candidates round the character, judged by the one scorer (<see cref="CameraScorer.Judge"/>) with the character as the one target, so
/// it must see them; each enemy a subject by its nearness (<see cref="CameraTuning.PlannerOpenFall"/>), a reserve like any other; and
/// the opening's own terms: from behind the character more than in front (<see cref="Front"/>), and near the view the player last had
/// (<see cref="Turned"/>, <see cref="Side"/>). A cut is free of the mover, so the whole circle is open.
/// </summary>
public static class CameraOpening
{
    private const float Deg = MathF.PI / 180;

    // The opening's own terms, by name.
    public const string Front = "front", Turned = "turned", Side = "side";

    /// <summary>
    /// The opening pose for <paramref name="who"/> facing <paramref name="heading"/> at drawn tick <paramref name="tick"/>, from the view
    /// last had, <paramref name="last"/>; null where no candidate sees them.
    /// </summary>
    public static CameraOpeningChoice? Choose(Combatant who, Vector2 heading, Shot last, int tick, CameraField field, bool straight = false)
    {
        var t = field.Arena.Tuning;
        var tests = field.Arena.SightTests;
        var bodies = field.BodiesAt(tick);
        if (bodies.FirstOrDefault(b => b.Body == who) is not { Body: not null } me)
            return null;

        // Each enemy on the field by its distance alone: 1 within PlannerOpenNear of the character, falling in a line to nothing at
        // PlannerOpenFall. A far enemy, even the nearest, isn't a threat to turn the player's view for (tape 190122's 2087, note 7065).
        var enemies = bodies.Where(b => b.Body.Hostile && !b.Body.Sheet.IsDead && !b.Body.Freed)
            .Select(b => (b, Far: Flat(b.At - me.At))).Where(e => e.Far < t.PlannerOpenFall).OrderBy(e => e.Far).ToList();
        var subjects = new List<CameraSubject> { new(who, me.At, 1) };
        Combatant? nearest = null;
        if (enemies.Count > 0)
        {
            nearest = enemies[0].b.Body;
            foreach (var (b, far) in enemies)
            {
                var w = Math.Clamp((t.PlannerOpenFall - far) / MathF.Max(1e-3f, t.PlannerOpenFall - t.PlannerOpenNear), 0, 1);
                if (w > 0)
                    subjects.Add(new(b.Body, b.At, w));
            }
        }
        var instant = new CameraInstant(tick, [new CameraBeat(who, null, 0)], subjects, bodies);

        // A follow pose: aimed at the character, at the follow shot's own pitches and distances, the yaw free. Enemies are held by where
        // it looks and how far back it stands; the character is in the middle by construction.
        var aim = me.At;
        var yaws = new List<float> { last.Yaw };
        for (var i = 0; i < t.PlannerOpenYaws; i++)
            yaws.Add(i * MathF.Tau / t.PlannerOpenYaws);
        var poses = new List<Shot>();
        foreach (var yaw in yaws)
        {
            foreach (var p in t.PlannerOpenPitches)
            {
                foreach (var d in t.PlannerOpenDistances)
                    poses.Add(new Shot(aim, yaw, p * Deg, d));
            }
        }

        // Cheap first, with the opening's own terms; then judged with sight cheapest first, till the cheap cost alone passes the best.
        var side = nearest is null ? 0 : SideOf(me.At, enemies[0].b.At, last.Eye);
        var cheap = new List<(Shot Pose, CameraJudgement J, float Cost)>();
        foreach (var pose in poses)
        {
            var j = CameraScorer.Judge(pose, instant, field.Arena, sight: false);
            if (!j.Allowed)
                continue;
            var own = Own(pose, heading, last, side, me.At, nearest is null ? null : enemies[0].b.At, t, straight);
            var judged = j with { Terms = [.. j.Terms, .. own] };
            cheap.Add((pose, judged, judged.Cost));
        }
        cheap.Sort((a, b) => a.Cost.CompareTo(b.Cost));
        (Shot Pose, CameraJudgement J)? best = null;
        var judgedCount = 0;
        foreach (var (pose, cj, cost) in cheap)
        {
            if (best is { } bb && cost >= bb.J.Cost)
                break;
            judgedCount++;
            var j = CameraScorer.Judge(pose, instant, field.Arena);
            if (!j.Allowed)
                continue;
            var full = j with { Terms = [.. j.Terms, .. cj.Terms.Where(x => x.Name is Front or Turned or Side)] };
            if (best is null || full.Cost < best.Value.J.Cost)
                best = (pose, full);
        }
        var sight = field.Arena.SightTests - tests;
        var work = (long)poses.Count * t.PlannerCheapWork + (long)sight * t.PlannerSightWork;
        return best is { } won ? new CameraOpeningChoice(won.Pose, won.J, poses.Count, judgedCount, sight, work, nearest) : null;
    }

    /// <summary>
    /// Whether the opening keeps <paramref name="shown"/> rather than cutting to <paramref name="chosen"/> (section 10, "Ending a
    /// sequence"): within <see cref="CameraTuning.PlannerOpenKeepAim"/> and <see cref="CameraTuning.PlannerOpenKeepTurn"/> of it, seeing
    /// the character, holding them inside <see cref="CameraTuning.TakeMiddle"/> of the middle, and framing the nearest enemy within
    /// <see cref="CameraTuning.PlannerOpenFall"/>.
    /// </summary>
    public static bool Keeps(Shot shown, CameraOpeningChoice chosen, Combatant who, int tick, CameraField field)
    {
        var t = field.Arena.Tuning;
        if (Vector3.Distance(shown.Aim, chosen.Pose.Aim) > t.PlannerOpenKeepAim || MathF.Abs(Shot.Wrap(shown.Yaw - chosen.Pose.Yaw)) > t.PlannerOpenKeepTurn * Deg)
            return false;
        var bodies = field.BodiesAt(tick);
        if (bodies.FirstOrDefault(b => b.Body == who) is not { Body: not null } me || field.Arena.Sees(shown, me.Sphere, bodies) is not null
            || !field.Arena.Framed(shown, me.Sphere))
            return false;
        // Held about where a follow shot would hold them: inside the middle zone the scorer charges nothing for (TakeMiddle), not merely
        // in frame (tape 190122's 2391 kept Abrecan at 0.99 off the middle).
        var (x, y, _) = ShotFraming.OnScreen(shown, me.At, field.Arena.Lens);
        if (MathF.Max(MathF.Abs(x), MathF.Abs(y)) > t.TakeMiddle)
            return false;
        return chosen.Nearest is not { } n || bodies.FirstOrDefault(b => b.Body == n) is not { Body: not null } e || field.Arena.Framed(shown, e.Sphere);
    }

    // The opening's own terms for a pose.
    private static IEnumerable<CameraTerm> Own(Shot pose, Vector2 heading, Shot last, int side, Vector3 me, Vector3? nearest, CameraTuning t, bool straight)
    {
        // Straight from another party member's turn the player's picture of the field is the last view's compass direction, so the turn
        // from it may weigh more there, and the face less (PlannerOpenTurnStraight, PlannerOpenFrontStraight).
        var (turnW, frontW) = straight ? (t.PlannerOpenTurnStraight, t.PlannerOpenFrontStraight) : (t.PlannerOpenTurn, t.PlannerOpenFront);
        if (heading.LengthSquared() > 1e-6f)
        {
            // The look along the heading is from behind: (1 + cos) / 2 of the angle between the look and the way they face, flipped.
            var cos = Vector2.Dot(Vector2.Normalize(heading), pose.LookXZ);
            var front = (1 - cos) / 2 * frontW;
            if (front > 0)
                yield return new(Front, front);
        }
        var turned = MathF.Abs(Shot.Wrap(pose.Yaw - last.Yaw)) / Deg * turnW;
        if (turned > 0)
            yield return new(Turned, turned);
        if (nearest is { } n && side != 0 && SideOf(me, n, pose.Eye) == -side)
            yield return new(Side, t.PlannerOpenSide);
    }

    // Which side of the line from a to b across the ground the eye is on: 1, -1, or 0 on it.
    private static int SideOf(Vector3 a, Vector3 b, Vector3 eye)
    {
        var cross = (b.X - a.X) * (eye.Z - a.Z) - (b.Z - a.Z) * (eye.X - a.X);
        return MathF.Abs(cross) < 1e-4f ? 0 : MathF.Sign(cross);
    }

    private static float Flat(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Z * v.Z);

    private static float RadiusOf(Combatant c, IReadOnlyList<CameraBody> bodies) =>
        bodies.FirstOrDefault(b => b.Body == c) is { Body: not null } b ? b.Radius : c.Body.ScaledRadius;
}
