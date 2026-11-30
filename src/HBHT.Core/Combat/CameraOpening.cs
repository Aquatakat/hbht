using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>An opening shot chosen (<see cref="CameraOpening.Choose"/>): the pose, its costs, and the work spent choosing it.</summary>
/// <param name="Candidates">Poses made.</param>
/// <param name="Judged">Poses judged with sight.</param>
/// <param name="SightTests">Sight tests spent.</param>
/// <param name="Work">The work counted as the driver counts it (<see cref="CameraTuning.PlannerCheapWork"/>, <see cref="CameraTuning.PlannerSightWork"/>).</param>
/// <param name="Nearest">The nearest living enemy across the ground, whose bearing the look is held to; null with none.</param>
/// <param name="Nearer">Brought nearer than <see cref="CameraTuning.PlannerOpenDistance"/>, as no pose in the band at it was allowed.</param>
/// <param name="Why">Where brought nearer or unseen, what refused the poses at the set distance, by refusal.</param>
/// <param name="Unseen">No pose in the band saw the character even brought nearer: the band's middle at the set distance, unseen.</param>
public sealed record CameraOpeningChoice(Shot Pose, CameraJudgement Judgement, int Candidates, int Judged, int SightTests, long Work,
    Combatant? Nearest, bool Nearer = false, bool Unseen = false, string? Why = null);

/// <summary>
/// The opening shot of a party member's turn (docs/battle-camera-design.md, section 11, rule 17), under <see cref="CameraTuning.Planner"/>:
/// one constructed shot, the follow camera's own pose, aimed at the character's centre from <see cref="CameraTuning.PlannerOpenDistance"/>
/// back and <see cref="CameraTuning.PlannerOpenPitch"/> up, looking within <see cref="CameraTuning.PlannerOpenBand"/> of the nearest living
/// enemy's bearing at any distance (no enemy: the yaw of the view last had). The yaw inside the band is the one free number: the pose must
/// see the character; then the nearest enemy out of frame or behind a body (<see cref="NearestHidden"/>), the others out of frame by
/// nearness (<see cref="OthersOut"/>), and the turn from the view last had (<see cref="Turned"/>) are small costs. Terrain between the eye
/// and an enemy costs nothing. Where no yaw at the set distance is allowed, the same yaws nearer (<see cref="CameraTuning.PlannerOpenNearer"/>).
/// </summary>
public static class CameraOpening
{
    private const float Deg = MathF.PI / 180;

    // The opening's terms, by name.
    public const string NearestHidden = "nearest hidden", OthersOut = "others out", Turned = "turned";

    /// <summary>
    /// The opening pose for <paramref name="who"/> at drawn tick <paramref name="tick"/>, from the view last had, <paramref name="last"/>;
    /// null only where the character isn't on the field.
    /// </summary>
    public static CameraOpeningChoice? Choose(Combatant who, Shot last, int tick, CameraField field)
    {
        var t = field.Arena.Tuning;
        var arena = field.Arena;
        var tests = arena.SightTests;
        var bodies = field.BodiesAt(tick);
        if (bodies.FirstOrDefault(b => b.Body == who) is not { Body: not null } me)
            return null;

        // Every living enemy by its distance across the ground, a reserve like any other.
        var enemies = bodies.Where(b => b.Body.Hostile && !b.Body.Sheet.IsDead && !b.Body.Freed)
            .Select(b => (b, Far: Flat(b.At - me.At))).OrderBy(e => e.Far).ToList();
        var nearest = enemies.Count > 0 ? enemies[0].b : (CameraBody?)null;
        var centre = nearest is { } n && Flat(n.At - me.At) > 1e-3f
            ? Shot.YawOf(Vector2.Normalize(new Vector2(n.At.X - me.At.X, n.At.Z - me.At.Z)))
            : last.Yaw;

        // The band's yaws, evenly from one edge to the other, and the view last had's where it's inside.
        var band = t.PlannerOpenBand * Deg;
        var yaws = new List<float>();
        var count = Math.Max(1, t.PlannerOpenBandYaws);
        for (var i = 0; i < count; i++)
            yaws.Add(Shot.Wrap(centre + (count == 1 ? 0 : -band + 2 * band * i / (count - 1))));
        if (MathF.Abs(Shot.Wrap(last.Yaw - centre)) <= band)
            yaws.Add(last.Yaw);

        var pitch = t.PlannerOpenPitch * Deg;
        var candidates = 0;
        var judged = 0;
        var distances = new List<float> { t.PlannerOpenDistance };
        distances.AddRange(t.PlannerOpenNearer.Where(d => d < t.PlannerOpenDistance));
        // What refused the poses at each distance, for the log where it's brought nearer or none sees them.
        var refused = new Dictionary<(CameraRefusal, float), int>();
        foreach (var distance in distances)
        {
            (Shot Pose, List<CameraTerm> Terms, float Cost)? best = null;
            foreach (var yaw in yaws)
            {
                candidates++;
                var pose = new Shot(me.At, yaw, pitch, distance);
                if (arena.EyeFault(pose.Eye) is { } fault)
                {
                    Refuse(fault, distance);
                    continue;
                }
                // The cheap terms first, the turn and the others out of frame, so a pose that can't win isn't sight-tested.
                var terms = new List<CameraTerm>();
                var turned = MathF.Abs(Shot.Wrap(yaw - last.Yaw)) / Deg * t.PlannerOpenTurnCost;
                if (turned > 0)
                    terms.Add(new(Turned, turned));
                var others = 0f;
                for (var i = 1; i < enemies.Count; i++)
                {
                    if (!arena.Framed(pose, enemies[i].b.Sphere))
                        others += t.PlannerOpenOthers * t.PlannerOpenNear / (t.PlannerOpenNear + enemies[i].Far);
                }
                if (others > 0)
                    terms.Add(new(OthersOut, others));
                var cheap = turned + others;
                if (best is { } bb && cheap >= bb.Cost)
                    continue;
                judged++;
                if (arena.Sees(pose, me.Sphere, bodies) is { } hidden)
                {
                    Refuse(hidden, distance);
                    continue;
                }
                if (nearest is { } ne && arena.Sees(pose, ne.Sphere, bodies) is CameraRefusal.TargetOutOfFrame or CameraRefusal.TargetHiddenByBody)
                    terms.Add(new(NearestHidden, t.PlannerOpenNearestHidden));
                var cost = terms.Sum(x => x.Cost);
                if (best is null || cost < best.Value.Cost)
                    best = (pose, terms, cost);
            }
            if (best is { } won)
                return Made(won.Pose, won.Terms, distance < t.PlannerOpenDistance, false);
        }
        // Nothing in the band sees them even brought nearer: the band's middle at the set distance all the same, pointing them at the enemy.
        return Made(new Shot(me.At, centre, pitch, t.PlannerOpenDistance), [], false, true);

        void Refuse(CameraRefusal r, float distance)
        {
            refused[(r, distance)] = refused.GetValueOrDefault((r, distance)) + 1;
        }

        CameraOpeningChoice Made(Shot pose, List<CameraTerm> terms, bool nearer, bool unseen)
        {
            var sight = arena.SightTests - tests;
            var work = (long)candidates * t.PlannerCheapWork + (long)sight * t.PlannerSightWork;
            var why = nearer || unseen ? string.Join(", ", refused.Select(r => FormattableString.Invariant($"{r.Key.Item1} at {r.Key.Item2:F1} {r.Value}"))) : null;
            return new CameraOpeningChoice(pose, new CameraJudgement(null, terms), candidates, judged, sight, work, nearest?.Body, nearer, unseen, why);
        }
    }

    /// <summary>
    /// Whether the opening keeps <paramref name="shown"/> rather than cutting to <paramref name="chosen"/>: only where the picture already is
    /// that shot to within what the eye can't tell (<see cref="CameraTuning.PlannerOpenSameYaw"/>, <see cref="CameraTuning.PlannerOpenSameAim"/>,
    /// <see cref="CameraTuning.PlannerOpenSameDistance"/>, <see cref="CameraTuning.PlannerOpenSamePitch"/>).
    /// </summary>
    public static bool Keeps(Shot shown, CameraOpeningChoice chosen, CameraTuning t)
    {
        var c = chosen.Pose;
        return MathF.Abs(Shot.Wrap(shown.Yaw - c.Yaw)) <= t.PlannerOpenSameYaw * Deg
            && Vector3.Distance(shown.Aim, c.Aim) <= t.PlannerOpenSameAim
            && MathF.Abs(shown.Distance - c.Distance) <= t.PlannerOpenSameDistance
            && MathF.Abs(shown.Pitch - c.Pitch) <= t.PlannerOpenSamePitch * Deg;
    }

    private static float Flat(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Z * v.Z);
}
