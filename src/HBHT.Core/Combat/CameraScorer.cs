using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Physics;

namespace HBHT.Core.Combat;

/// <summary>Why a pose or a take isn't allowed (docs/battle-camera-design.md, section 8's first table).</summary>
public enum CameraRefusal
{
    /// <summary>At a strike tick, the target isn't within the lens's margins (rule 3).</summary>
    TargetOutOfFrame,

    /// <summary>At a strike tick, the arena hides the target (rule 3).</summary>
    TargetHiddenByTerrain,

    /// <summary>At a strike tick, another body hides the target (rule 3).</summary>
    TargetHiddenByBody,

    /// <summary>The eye is beyond the battlefield.</summary>
    EyeOffField,

    /// <summary>The eye is under the ground.</summary>
    EyeUnderGround,

    /// <summary>The eye is nearer its aim than <see cref="CameraTuning.TakeNearest"/>.</summary>
    EyeTooNear,

    /// <summary>The pitch is above <see cref="CameraTuning.TakePitchMost"/> (rule 8).</summary>
    TooSteep,

    /// <summary>The take's start and end pose are the same (rule 4).</summary>
    NoMove,
}

/// <summary>One priced preference: its name and its cost in degrees of turn.</summary>
public readonly record struct CameraTerm(string Name, float Cost);

/// <summary>Whether a pose (or a take) is allowed, and what it costs, by term.</summary>
public sealed record CameraJudgement(CameraRefusal? Refusal, IReadOnlyList<CameraTerm> Terms)
{
    public bool Allowed => Refusal is null;

    public float Cost => Terms.Sum(t => t.Cost);
}

/// <summary>A body on the field at a tick, where it's drawn.</summary>
public readonly record struct CameraBody(Combatant Body, Vector3 At, float Radius)
{
    public ShotSubject Sphere => new(At, Radius);
}

/// <summary>A result striking at a tick, with its arc's reach (<see cref="CameraArc.Reach"/>), which the angle term follows.</summary>
public readonly record struct CameraBeat(Combatant Target, Combatant? Source, float Reach);

/// <summary>
/// What a pose is judged against at one drawn tick: the results striking then, the subjects with their weights, and every body on the
/// field where it's drawn then, which hide subjects whether or not they're subjects themselves. With no beats and no subjects only the
/// eye and the pitch are judged (a take's start and end).
/// </summary>
public sealed record CameraInstant(int Tick, IReadOnlyList<CameraBeat> Beats, IReadOnlyList<CameraSubject> Subjects, IReadOnlyList<CameraBody> Bodies);

/// <summary>
/// The arena as the scorer asks it, and the one sight test (docs/battle-camera-design.md, section 8): a body is seen when its centre is
/// within the lens's margins and neither the arena nor another body (<see cref="CameraTuning.BodyOcclusion"/> times its radius) crosses
/// the line from the eye to its middle or its top. That is <see cref="ShotJudge"/> over <see cref="SightLines"/>, asked one way. It
/// counts the sight tests it makes (<see cref="SightTests"/>), which are the planner's work.
/// </summary>
public sealed class CameraArena
{
    private readonly SightLines _sight, _bodiesOnly;
    private readonly ShotFinder _field;

    public CameraArena(CollisionWorld? world, (Vector2 Min, Vector2 Max)? field, CameraTuning tuning)
    {
        Tuning = tuning;
        _sight = new SightLines(world) { Radius = tuning.SightRadius, BodyScale = tuning.BodyOcclusion };
        _bodiesOnly = new SightLines(null) { Radius = tuning.SightRadius, BodyScale = tuning.BodyOcclusion };
        _field = new ShotFinder(_sight, tuning) { Field = field };
    }

    public CameraTuning Tuning { get; }

    public Lens Lens => Tuning.Lens;

    /// <summary>The sight tests made: each a subject's sight lines against the arena and the bodies.</summary>
    public int SightTests { get; set; }

    /// <summary>Whether the eye is beyond the battlefield, or under the ground; null where it's neither.</summary>
    public CameraRefusal? EyeFault(Vector3 eye) =>
        _field.Outside(eye) ? CameraRefusal.EyeOffField : _field.UnderGround(eye) ? CameraRefusal.EyeUnderGround : null;

    /// <summary>Whether <paramref name="s"/>'s centre is within the lens's margins.</summary>
    public bool Framed(Shot shot, ShotSubject s) => ShotJudge.Fault(shot, s, new SightQuestion { Lens = Lens }) is null;

    /// <summary>
    /// The one sight test: null where <paramref name="shot"/> sees <paramref name="s"/> past the arena and <paramref name="bodies"/>,
    /// else why not (out of frame, hidden by terrain, hidden by a body).
    /// </summary>
    public CameraRefusal? Sees(Shot shot, ShotSubject s, IReadOnlyList<CameraBody> bodies)
    {
        if (!Framed(shot, s))
            return CameraRefusal.TargetOutOfFrame;
        SightTests++;
        _sight.Bodies.Clear();
        foreach (var b in bodies)
            _sight.Bodies.Add(b.Sphere);
        if (ShotJudge.Fault(shot, s, new SightQuestion { Lens = Lens, Sight = _sight }) is null)
            return null;
        // Hidden: by a body where the bodies alone hide it, else by the arena.
        _bodiesOnly.Bodies.Clear();
        _bodiesOnly.Bodies.AddRange(_sight.Bodies);
        return _bodiesOnly.Hidden(shot.Eye, s) ? CameraRefusal.TargetHiddenByBody : CameraRefusal.TargetHiddenByTerrain;
    }
}

/// <summary>
/// The scorer (docs/battle-camera-design.md, section 8): whether a pose is allowed at a tick, and what it costs, by term, in degrees of
/// turn. Pure over its arguments: no composer, no clock, no camera state.
/// </summary>
public static class CameraScorer
{
    // The terms, by name.
    public const string Pitch = "pitch", Distance = "distance", SubjectUnseen = "subject unseen", OffMiddle = "off middle", Angle = "angle",
        WalkerUnseen = "walker unseen", Bystander = "bystander";

    /// <summary>Terms of the pose itself, which a take counts once at their most rather than at each tick it's judged. Distance isn't:
    /// it's measured at each strike against that strike's bodies, and a take pays it at each.</summary>
    public static bool OfPose(string term) => term is Pitch;

    /// <summary>
    /// Judges <paramref name="pose"/> at <paramref name="at"/>. With <paramref name="sight"/> false, only the cheap tests: the eye, the
    /// pitch, the targets within frame, and every cost but a subject's being hidden (a subject out of frame is still costed). The full
    /// judgement only adds to a cheap one's refusals and costs, so the cheap cost is a lower bound. With subjects and no strikes (a
    /// moment with none), the heaviest subject stands in for a target for the off-middle term, and none is a refusal.
    /// </summary>
    public static CameraJudgement Judge(Shot pose, CameraInstant at, CameraArena arena, bool sight = true)
    {
        var t = arena.Tuning;
        var terms = new List<CameraTerm>();
        var pitch = pose.Pitch * 180 / MathF.PI;
        if (pitch > t.TakePitchMost)
            return new(CameraRefusal.TooSteep, terms);
        if (pose.Distance < t.TakeNearest)
            return new(CameraRefusal.EyeTooNear, terms);
        var eye = pose.Eye;
        if (arena.EyeFault(eye) is { } fault)
            return new(fault, terms);
        var pitchCost = PitchCost(pitch, t);
        if (pitchCost > 0)
            terms.Add(new(Pitch, pitchCost));
        if (at.Subjects.Count == 0)
            return new(null, terms);

        var sphere = new Dictionary<Combatant, ShotSubject>();
        foreach (var s in at.Subjects)
            sphere[s.Body] = new ShotSubject(s.At, RadiusOf(s.Body, at), s.Weight);
        var targets = new HashSet<Combatant>(at.Beats.Select(b => b.Target).Where(sphere.ContainsKey));
        foreach (var target in targets)
        {
            if (!arena.Framed(pose, sphere[target]))
                return new(CameraRefusal.TargetOutOfFrame, terms);
        }

        // Distance beyond the nearest that fits every subject from this aim, yaw and pitch.
        // At a strike, against the nearest that holds that strike's own bodies (its target and source), so a wide take over several
        // strikes pays at each for standing far from the body struck (the user's notes 5140 and 8449).
        var own = at.Beats.Count > 0
            ? sphere.Where(kv => at.Beats.Any(b => b.Target == kv.Key || b.Source == kv.Key)).Select(kv => kv.Value).ToList()
            : [.. sphere.Values];
        var nearest = MathF.Max(t.StopLeast, ShotFraming.DistanceToHold(own.Count > 0 ? own : sphere.Values, pose.Aim, pose.Yaw, pose.Pitch, arena.Lens));
        if (pose.Distance > nearest * 1.001f)
            terms.Add(new(Distance, MathF.Log2(pose.Distance / nearest) * t.TakeDistance));

        var lens = arena.Lens;
        var middled = targets.Count > 0 ? targets.ToList() : [at.Subjects.MaxBy(s => s.Weight)!.Body];
        foreach (var body in middled)
        {
            var target = sphere[body];
            if (sight && targets.Contains(body) && arena.Sees(pose, target, at.Bodies) is { } hidden)
                return new(hidden, terms);
            var (x, y, _) = ShotFraming.OnScreen(pose, target.At, lens);
            var off = MathF.Max(MathF.Abs(x), MathF.Abs(y));
            if (off > t.TakeMiddle)
                terms.Add(new(OffMiddle, t.TakeOffMiddle * MathF.Min(1, (off - t.TakeMiddle) / (1 - t.TakeMiddle))));
        }
        // Every other subject (a source, a walker, another arc's body) unseen costs its weight.
        foreach (var (body, s) in sphere)
        {
            if (targets.Contains(body))
                continue;
            var unseen = sight ? arena.Sees(pose, s, at.Bodies) is not null : !arena.Framed(pose, s);
            if (unseen)
                terms.Add(new(SubjectUnseen, t.TakeSubjectUnseen * s.Weight));
        }
        foreach (var b in at.Beats)
        {
            if (b.Source is not { } src || src == b.Target || !sphere.TryGetValue(src, out var source) || !sphere.TryGetValue(b.Target, out var target))
                continue;
            var line = new Vector2(source.At.X - target.At.X, source.At.Z - target.At.Z);
            if (line.LengthSquared() > 1e-6f)
            {
                var actual = MathF.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(line), pose.LookXZ), -1, 1)) * 180 / MathF.PI;
                terms.Add(new(Angle, MathF.Abs(actual - Wanted(b.Reach, t)) * t.TakeAngle));
            }
        }
        // The user's "shots that frame irrelevant actors": at each strike, every body in frame that's neither its target nor its source.
        if (t.TakeBystander > 0)
        {
            foreach (var b in at.Beats)
            {
                var n = at.Bodies.Count(x => x.Body != b.Target && x.Body != b.Source && arena.Framed(pose, new ShotSubject(x.At, x.Radius)));
                if (n > 0)
                    terms.Add(new(Bystander, n * t.TakeBystander));
            }
        }
        return new(null, terms);
    }

    /// <summary>
    /// A pitch's cost, degrees of turn: <see cref="CameraTuning.TakePitchLow"/> a degree above <see cref="CameraTuning.TakePitchLiked"/>,
    /// up to <see cref="CameraTuning.TakePitchFrom"/>, and <see cref="CameraTuning.TakePitchCost"/> a degree above that.
    /// </summary>
    public static float PitchCost(float pitchDeg, CameraTuning t) =>
        MathF.Max(0, MathF.Min(pitchDeg, t.TakePitchFrom) - t.TakePitchLiked) * t.TakePitchLow + MathF.Max(0, pitchDeg - t.TakePitchFrom) * t.TakePitchCost;

    /// <summary>
    /// The angle round from the line from target to source the view should look along, degrees: side-on (90) at a reach of
    /// <see cref="CameraTuning.MomentClose"/> or less, along the line with the source behind the target (0) at
    /// <see cref="CameraTuning.MomentFar"/> or more, in proportion between.
    /// </summary>
    public static float Wanted(float reach, CameraTuning t) =>
        90 * Math.Clamp((t.MomentFar - reach) / MathF.Max(1e-3f, t.MomentFar - t.MomentClose), 0, 1);

    private static float RadiusOf(Combatant body, CameraInstant at)
    {
        foreach (var b in at.Bodies)
        {
            if (b.Body == body)
                return b.Radius;
        }
        return body.Body.ScaledRadius;
    }

    /// <summary>Terms summed by name, those of the pose (<see cref="OfPose"/>) at their most.</summary>
    public static IReadOnlyList<CameraTerm> Together(IEnumerable<CameraTerm> terms) =>
        [.. terms.GroupBy(x => x.Name).Select(g => new CameraTerm(g.Key, OfPose(g.Key) ? g.Max(x => x.Cost) : g.Sum(x => x.Cost)))
            .OrderByDescending(x => x.Cost)];
}
