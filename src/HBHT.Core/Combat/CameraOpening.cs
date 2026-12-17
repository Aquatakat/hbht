using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>An opening shot chosen (<see cref="CameraOpening.Choose"/>): the pose, its costs, and what choosing it judged.</summary>
/// <param name="Candidates">Poses made.</param>
/// <param name="Judged">Poses judged with sight.</param>
/// <param name="SightTests">Sight tests spent.</param>
/// <param name="Nearest">The nearest living enemy across the ground, whose bearing the look is held to; null with none.</param>
/// <param name="Nearer">Brought nearer than <see cref="CameraTuning.PlannerOpenDistance"/>, as no pose in the band at it was allowed.</param>
/// <param name="Why">Where brought nearer or unseen, what refused the poses at the set distance, by refusal.</param>
/// <param name="Reserve">With no living enemy on the field, the spawn the nearest reserve to come will take, which the look was held to instead. <c>ReserveAt</c>: the body of the character's size taken to stand there.</param>
/// <param name="Unseen">No pose in the band saw the character even brought nearer: the band's middle at the set distance, unseen.</param>
public sealed record CameraOpeningChoice(Shot Pose, CameraJudgement Judgement, int Candidates, int Judged, int SightTests,
    Combatant? Nearest, bool Nearer = false, bool Unseen = false, string? Why = null, bool Outside = false, string? Reserve = null, ShotSubject? ReserveAt = null);

/// <summary>
/// The opening shot of a party member's turn (docs/systems/battle-camera.md, section 11, rule 17):
/// one constructed shot, the follow camera's own pose, aimed at the character's centre from <see cref="CameraTuning.PlannerOpenDistance"/>
/// back and <see cref="CameraTuning.PlannerOpenPitch"/> up, looking within <see cref="CameraTuning.PlannerOpenBand"/> of the nearest living
/// enemy's bearing at any distance (no enemy: the nearest spawn a reserve to come will take; with none to come, the yaw of the view last had). The yaw inside the band is the one free number: the pose must
/// see the character; it would rather look over the character's shoulder, <see cref="CameraTuning.PlannerOpenShoulder"/> off the bearing
/// on either side, paying <see cref="CameraTuning.PlannerOpenShoulderCost"/> a degree off that (<see cref="Shoulder"/>); then the nearest enemy out of frame or behind a body (<see cref="NearestHidden"/>), the others out of frame by
/// nearness (<see cref="OthersOut"/>), and the turn from the view last had (<see cref="Turned"/>) are small costs. Terrain between the eye
/// and an enemy costs nothing. Seeing the character outranks the band: yaws all the way round and the nearer distances
/// (<see cref="CameraTuning.PlannerOpenNearer"/>) are candidates too, at <see cref="CameraTuning.PlannerOpenOutside"/> a degree past
/// the band and <see cref="CameraTuning.PlannerOpenNearerCost"/> a unit nearer.
/// </summary>
public static class CameraOpening
{

    // The opening's terms, by name.
    public const string NearestHidden = "nearest hidden", Shoulder = "shoulder", OthersOut = "others out", Turned = "turned", Outside = "outside", Nearer = "nearer";

    /// <summary>
    /// The opening pose for <paramref name="who"/> at drawn tick <paramref name="tick"/>, from the view last had, <paramref name="last"/>;
    /// null only where the character isn't on the field. With no view had (<paramref name="last"/> null: the battle's first turn, chosen
    /// in its intro), nothing is paid for turning, so the shoulder's own cost picks the side. <paramref name="reserves"/>: where the next
    /// reserves will stand (<see cref="Battle.ReserveSpawns"/>), looked to only where no living enemy is on the field.
    /// </summary>
    public static CameraOpeningChoice? Choose(Combatant who, Shot? last, int tick, CameraField field,
        IReadOnlyList<(string Name, Vector3 At)>? reserves = null)
    {
        var t = field.Arena.Tuning;
        var arena = field.Arena;
        var tests = arena.SightTests;
        var bodies = field.BodiesAt(tick);
        if (bodies.FirstOrDefault(b => b.Body == who) is not { Body: not null } me)
            return null;

        // Every living enemy by its distance across the ground, a reserve like any other.
        var living = bodies.Where(b => b.Body.Hostile && !b.Body.Sheet.IsDead && !b.Body.Freed)
            .Select(b => (b, Far: Flat(b.At - me.At))).OrderBy(e => e.Far).ToList();
        var nearest = living.Count > 0 ? living[0].b : (CameraBody?)null;
        // No living enemy, and reserves to come: the points they'll take stand for the enemies, each a body of the character's size
        // standing on it, framed or not (a point has no body to hide behind, nor to hide another).
        var enemies = living.Select(e => (Sphere: e.b.Sphere, e.Far)).ToList();
        string? reserve = null;
        if (living.Count == 0 && reserves is { Count: > 0 })
        {
            var spots = reserves.Select(r => (r.Name, Sphere: new ShotSubject(r.At + Vector3.UnitY * me.Radius, me.Radius)))
                .Select(r => (r.Name, r.Sphere, Far: Flat(r.Sphere.At - me.At))).OrderBy(r => r.Far).ToList();
            enemies = spots.Select(r => (r.Sphere, r.Far)).ToList();
            reserve = spots[0].Name;
        }
        var near = enemies.Count > 0 ? enemies[0].Sphere : (ShotSubject?)null;
        var centre = near is { } n && Flat(n.At - me.At) > 1e-3f
            ? Shot.YawOf(Vector2.Normalize(new Vector2(n.At.X - me.At.X, n.At.Z - me.At.Z)))
            : last?.Yaw ?? 0;

        // The yaws all the way round in the band's step, from its middle: those inside it free, those past its edge costing
        // PlannerOpenOutside a degree past it; and the view last had's where it's inside.
        var band = t.PlannerOpenBand * Degrees.InRadians;
        var count = Math.Max(2, t.PlannerOpenBandYaws);
        var step = 2 * band / (count - 1);
        var yaws = new List<(float Yaw, float Past)>();
        for (var k = 0; k * step < MathF.PI + 1e-4f; k++)
        {
            var off = k * step;
            var past = MathF.Max(0, off - band - 1e-4f) / Degrees.InRadians;
            yaws.Add((Shot.Wrap(centre + off), past));
            if (k > 0 && off < MathF.PI - 1e-4f)
                yaws.Add((Shot.Wrap(centre - off), past));
        }
        if (last is { } had && MathF.Abs(Shot.Wrap(had.Yaw - centre)) <= band)
            yaws.Add((had.Yaw, 0));
        // Over either shoulder: the nearest enemy just beside the character in the picture, where the shot would rather stand.
        var shoulder = Math.Clamp(t.PlannerOpenShoulder, 0, t.PlannerOpenBand) * Degrees.InRadians;
        if (near is not null && shoulder > 0)
        {
            yaws.Add((Shot.Wrap(centre + shoulder), 0));
            yaws.Add((Shot.Wrap(centre - shoulder), 0));
        }

        // Every pose, at the set distance and nearer: coming nearer costs PlannerOpenNearerCost a unit. Cheap terms first; sight
        // tested cheapest first, till the cheap cost alone passes the best seen.
        var pitch = t.PlannerOpenPitch * Degrees.InRadians;
        var judged = 0;
        var distances = new List<float> { t.PlannerOpenDistance };
        distances.AddRange(t.PlannerOpenNearer.Where(d => d < t.PlannerOpenDistance));
        var refused = new Dictionary<(CameraRefusal, float), int>();
        var cheap = new List<(Shot Pose, List<CameraTerm> Terms, float Cost, bool Outside)>();
        var candidates = 0;
        foreach (var distance in distances)
        {
            foreach (var (yaw, past) in yaws)
            {
                candidates++;
                var pose = new Shot(me.At, yaw, pitch, distance);
                if (arena.EyeFault(pose.Eye) is { } fault)
                {
                    Refuse(fault, distance);
                    continue;
                }
                var terms = new List<CameraTerm>();
                var turned = last is { } from ? MathF.Abs(Shot.Wrap(yaw - from.Yaw)) / Degrees.InRadians * t.PlannerOpenTurnCost : 0;
                if (turned > 0)
                    terms.Add(new(Turned, turned));
                // Inside the band, each degree off the shoulder (PlannerOpenShoulder), further out or nearer the line, costs; the turn
                // from the view last had then only picks the side.
                if (near is not null && past == 0
                    && MathF.Abs(MathF.Abs(Shot.Wrap(yaw - centre)) - shoulder) / Degrees.InRadians * t.PlannerOpenShoulderCost is var sh and > 1e-4f)
                    terms.Add(new(Shoulder, sh));
                var others = 0f;
                for (var i = 1; i < enemies.Count; i++)
                {
                    if (!arena.Framed(pose, enemies[i].Sphere))
                        others += t.PlannerOpenOthers * t.PlannerOpenNear / (t.PlannerOpenNear + enemies[i].Far);
                }
                if (others > 0)
                    terms.Add(new(OthersOut, others));
                if (past > 0)
                    terms.Add(new(Outside, past * t.PlannerOpenOutside));
                if (distance < t.PlannerOpenDistance)
                    terms.Add(new(Nearer, (t.PlannerOpenDistance - distance) * t.PlannerOpenNearerCost));
                cheap.Add((pose, terms, terms.Sum(x => x.Cost), past > 0));
            }
        }
        // Equal costs (most in a band where nothing costs) broken by what they mean, the band's middle first, then the set distance,
        // so the same field gives the same shot: List.Sort isn't stable, and the first judged at a cost is the one kept.
        cheap.Sort((a, b) => a.Cost != b.Cost ? a.Cost.CompareTo(b.Cost) : Tie(a.Pose, b.Pose));
        (Shot Pose, List<CameraTerm> Terms, float Cost, bool Outside)? best = null;
        foreach (var c in cheap)
        {
            if (best is { } bb && c.Cost >= bb.Cost)
                break;
            judged++;
            if (arena.Sees(c.Pose, me.Sphere, bodies) is { } hidden)
            {
                Refuse(hidden, c.Pose.Distance);
                continue;
            }
            var terms = c.Terms;
            if (nearest is { } ne ? arena.Sees(c.Pose, ne.Sphere, bodies) is CameraRefusal.TargetOutOfFrame or CameraRefusal.TargetHiddenByBody
                : near is { } spot && !arena.Framed(c.Pose, spot))
                terms = [.. terms, new(NearestHidden, t.PlannerOpenNearestHidden)];
            var cost = terms.Sum(x => x.Cost);
            if (best is null || cost < best.Value.Cost || cost == best.Value.Cost && Tie(c.Pose, best.Value.Pose) < 0)
                best = (c.Pose, terms, cost, c.Outside);
        }
        if (best is { } won)
            return Made(won.Pose, won.Terms, won.Pose.Distance < t.PlannerOpenDistance, won.Outside, false);
        // No pose at any yaw down to the nearest distance sees them: the band's middle at the set distance, unseen, and logged.
        return Made(new Shot(me.At, centre, pitch, t.PlannerOpenDistance), [], false, false, true);

        int Tie(Shot a, Shot b)
        {
            var mid = near is null ? 0 : shoulder;
            var off = MathF.Abs(MathF.Abs(Shot.Wrap(a.Yaw - centre)) - mid).CompareTo(MathF.Abs(MathF.Abs(Shot.Wrap(b.Yaw - centre)) - mid));
            if (off != 0)
                return off;
            var far = b.Distance.CompareTo(a.Distance);
            return far != 0 ? far : Shot.Wrap(a.Yaw - centre).CompareTo(Shot.Wrap(b.Yaw - centre));
        }

        void Refuse(CameraRefusal r, float distance)
        {
            refused[(r, distance)] = refused.GetValueOrDefault((r, distance)) + 1;
        }

        CameraOpeningChoice Made(Shot pose, List<CameraTerm> terms, bool nearer, bool outside, bool unseen)
        {
            var sight = arena.SightTests - tests;
            var why = nearer || outside || unseen ? string.Join(", ", refused.Select(r => FormattableString.Invariant($"{r.Key.Item1} at {r.Key.Item2:F1} {r.Value}"))) : null;
            return new CameraOpeningChoice(pose, new CameraJudgement(null, terms), candidates, judged, sight, nearest?.Body, nearer, unseen, why, outside, reserve, reserve is null ? null : near);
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
        return MathF.Abs(Shot.Wrap(shown.Yaw - c.Yaw)) <= t.PlannerOpenSameYaw * Degrees.InRadians
            && Vector3.Distance(shown.Aim, c.Aim) <= t.PlannerOpenSameAim
            && MathF.Abs(shown.Distance - c.Distance) <= t.PlannerOpenSameDistance
            && MathF.Abs(shown.Pitch - c.Pitch) <= t.PlannerOpenSamePitch * Degrees.InRadians;
    }

    private static float Flat(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Z * v.Z);
}
