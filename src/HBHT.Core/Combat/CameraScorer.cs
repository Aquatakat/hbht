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

    /// <summary>The eye is under what's drawn: a ground seen from below, or water's surface (<see cref="LensWorld.Under"/>).</summary>
    EyeUnderGround,

    /// <summary>The eye is nearer a drawn solid surface than <see cref="CameraTuning.TakeClearance"/> (rule 21).</summary>
    EyeAgainstScenery,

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

    public float Cost => CameraScorer.Total(Terms);
}

/// <summary>A body on the field at a tick, where it's drawn.</summary>
public readonly record struct CameraBody(Combatant Body, Vector3 At, float Radius)
{
    public ShotSubject Sphere => new(At, Radius);

    /// <summary>How tall it's drawn, from its feet (the bottom of its sphere): its look's height at its scale, never under its sphere.</summary>
    public float Height => MathF.Max(2 * Radius, Body?.Look is { } l ? l.Height * l.Scale : 0);
}

/// <summary>
/// How much of a body a pose shows (<see cref="CameraArena.Showing"/>): the share of its sight points the arena and the other bodies
/// leave clear, and what hid the most of the rest (a body or the arena), null where nothing did.
/// </summary>
public readonly record struct CameraSight(float Shows, CameraRefusal? Hider);

/// <summary>
/// A result striking at a tick, with its arc's reach (<see cref="CameraArc.Reach"/>), which the angle term follows; and for a result with
/// no line (no source, or the struck its own source), the way the struck faces as it lands, which the face term follows (null where
/// unknown).
/// </summary>
public readonly record struct CameraBeat(Combatant Target, Combatant? Source, float Reach, Vector2? Facing = null);

/// <summary>
/// What a pose is judged against at one drawn tick: the results striking then, the subjects with their weights, and every body on the
/// field where it's drawn then, which hide subjects whether or not they're subjects themselves. With no beats and no subjects only the
/// eye and the pitch are judged (a take's start and end).
/// </summary>
/// <param name="Attackers">
/// The strikes' sources to be seen making their attacks at this tick (rule 12): on a strike's tick and through its wind-up
/// (<see cref="CameraTakes.Instants"/>), each with its share of <see cref="CameraTuning.TakeAttackerUnseen"/>.
/// </param>
public sealed record CameraInstant(int Tick, IReadOnlyList<CameraBeat> Beats, IReadOnlyList<CameraSubject> Subjects, IReadOnlyList<CameraBody> Bodies,
    IReadOnlyList<CameraAttacker>? Attackers = null);

/// <summary>A strike's source at a tick of its wind-up or its strike, where it's drawn then, and the share of rule 12's cost this tick carries.</summary>
public readonly record struct CameraAttacker(Combatant Body, Vector3 At, float Share);

/// <summary>
/// A <see cref="CameraArena.Showing"/> asked: the pose, the subject's place and radius (its weight isn't asked), and the bodies, by their
/// contents, each float by its bits, so two keys are equal only where the answer must be.
/// </summary>
public readonly struct SightKey(Shot shot, ShotSubject s, IReadOnlyList<CameraBody> bodies) : IEquatable<SightKey>
{
    private readonly Shot _shot = shot;
    private readonly Vector3 _at = s.At;
    private readonly float _radius = s.Radius;
    private readonly IReadOnlyList<CameraBody> _bodies = bodies;

    private static bool Same(float a, float b) => BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);

    private static bool Same(Vector3 a, Vector3 b) => Same(a.X, b.X) && Same(a.Y, b.Y) && Same(a.Z, b.Z);

    public bool Equals(SightKey o)
    {
        if (!Same(_shot.Aim, o._shot.Aim) || !Same(_shot.Yaw, o._shot.Yaw) || !Same(_shot.Pitch, o._shot.Pitch) || !Same(_shot.Distance, o._shot.Distance)
            || !Same(_at, o._at) || !Same(_radius, o._radius))
            return false;
        if (ReferenceEquals(_bodies, o._bodies))
            return true;
        if (_bodies.Count != o._bodies.Count)
            return false;
        for (var i = 0; i < _bodies.Count; i++)
        {
            var (a, b) = (_bodies[i], o._bodies[i]);
            if (!ReferenceEquals(a.Body, b.Body) || !Same(a.At, b.At) || !Same(a.Radius, b.Radius))
                return false;
        }
        return true;
    }

    public override bool Equals(object? obj) => obj is SightKey k && Equals(k);

    public override int GetHashCode()
    {
        var h = new HashCode();
        h.Add(BitConverter.SingleToInt32Bits(_shot.Aim.X));
        h.Add(BitConverter.SingleToInt32Bits(_shot.Aim.Z));
        h.Add(BitConverter.SingleToInt32Bits(_shot.Yaw));
        h.Add(BitConverter.SingleToInt32Bits(_shot.Pitch));
        h.Add(BitConverter.SingleToInt32Bits(_shot.Distance));
        h.Add(BitConverter.SingleToInt32Bits(_at.X));
        h.Add(BitConverter.SingleToInt32Bits(_at.Z));
        h.Add(_bodies.Count);
        return h.ToHashCode();
    }
}

/// <summary>
/// The arena as the scorer asks it, and the one sight test (docs/battle-camera-design.md, section 8): a body is seen when its centre is
/// within the lens's margins and most of it shows past the drawn arena and the other bodies (<see cref="Showing"/>, rule 3), and an eye
/// is allowed where it's clear of what's drawn (<see cref="EyeFault"/>, rule 21). What's solid to it is the arena's drawn world
/// (<see cref="LensWorld"/>), never its collision: bare collision, the tub of walls round the playable ground, neither hides a body nor
/// holds the eye in. It counts the sight tests it makes (<see cref="SightTests"/>), which are the planner's work, and the drawn triangles
/// tested (<see cref="LensTested"/>), and measures the share of the picture a body takes (<see cref="ShareOfPicture"/>, rule 18).
/// </summary>
public sealed class CameraArena
{
    private readonly LensWorld? _lens;
    private readonly SightLines _beforeBodies;
    private long _tested;

    /// <summary>How far past the battlefield the drawn world is kept for the lens (<see cref="Battle.Lens"/>): farther than an eye stands
    /// from its aim on the field.</summary>
    public const float Reach = 40;

    /// <param name="lens">What's solid to the lens; null where nothing is (no surface hides a body or stands near the eye).</param>
    /// <param name="field">The battlefield across the ground, for the opening and the aim's own reckoning (<see cref="Field"/>).</param>
    public CameraArena(LensWorld? lens, (Vector2 Min, Vector2 Max)? field, CameraTuning tuning)
    {
        Tuning = tuning;
        _lens = lens;
        Field = field;
        _beforeBodies = new SightLines(null) { Radius = tuning.SightRadius, BodyScale = tuning.BodyOcclusion };
    }

    /// <summary>The battlefield across the ground, its least and most corners, or null.</summary>
    public (Vector2 Min, Vector2 Max)? Field { get; }

    /// <summary>The drawn triangles tested, by sight and by the eye's faults: the lens's share of the planner's work.</summary>
    public long LensTested => _tested;

    public CameraTuning Tuning { get; }

    public Lens Lens => Tuning.Lens;

    /// <summary>The lists the scorer judges with (<see cref="CameraScorer.Judge(Shot, CameraInstant, CameraArena, bool, List{CameraTerm})"/>,
    /// <see cref="CameraTakes.Judge"/>), cleared by each use: the arena's own, as its sight lines are, so never shared between battles.</summary>
    internal JudgeScratch Scratch { get; } = new();

    internal sealed class JudgeScratch
    {
        public readonly List<(Combatant Body, ShotSubject S)> Sphere = new(8);
        public readonly List<Combatant> Targets = new(4);
        public readonly List<ShotSubject> Own = new(4), Values = new(8);
        public readonly List<CameraTerm> Instant = new(16), Take = new(32);
        public readonly List<(string Name, double Sum, float Most)> Groups = new(16);
    }

    /// <summary>The sight tests made: each a subject's sight lines against the arena and the bodies.</summary>
    public int SightTests { get; set; }

    /// <summary>
    /// Whether the eye is under what's drawn, or within <see cref="CameraTuning.TakeClearance"/> of a drawn solid surface (rule 21); null
    /// where it's neither. Nothing else holds it: it may stand beyond the battlefield and its tub of bare collision.
    /// </summary>
    public CameraRefusal? EyeFault(Vector3 eye)
    {
        if (_lens is null)
            return null;
        if (_lens.Under(eye, ref _tested))
            return CameraRefusal.EyeUnderGround;
        var clear = Tuning.TakeClearance;
        return clear > 0 && _lens.LeastClearance(eye, ref _tested) < clear && _lens.Nearest(eye, clear, ref _tested) < clear
            ? CameraRefusal.EyeAgainstScenery : null;
    }

    /// <summary>
    /// The first fault of the eye on the way from <paramref name="a"/> to <paramref name="b"/>, each axis going evenly (the aim and the
    /// pitch straight, the yaw the short way round, the distance by its log): <paramref name="b"/> judged in full (<see cref="EyeFault"/>),
    /// and the way there for the clearance alone, since the eye can't pass under a surface without coming within it. The way is halved
    /// until a stretch's middle stands clear of everything by more than the stretch's reach (its eyes' distance apart, with room for the
    /// yaw's arc), or it's shorter than <see cref="SweepStep"/>; <paramref name="a"/> itself isn't judged. Null where it's clear.
    /// </summary>
    /// <param name="end">Whether <paramref name="b"/> is judged too: not where it's a take's pose its own judgement swept already.</param>
    public CameraRefusal? FaultBetween(Shot a, Shot b, bool end = true)
    {
        if (_lens is null)
            return null;
        if (end && EyeFault(b.Eye) is { } atEnd)
            return atEnd;
        var clear = Tuning.TakeClearance;
        if (clear <= 0)
            return null;
        var turn = Shot.Wrap(b.Yaw - a.Yaw);
        var zoom = MathF.Log(MathF.Max(b.Distance, 1e-3f) / MathF.Max(a.Distance, 1e-3f));
        Vector3 EyeAt(float f) => new Shot(Vector3.Lerp(a.Aim, b.Aim, f), a.Yaw + turn * f, a.Pitch + (b.Pitch - a.Pitch) * f, a.Distance * MathF.Exp(zoom * f)).Eye;
        return Span(0, 1, a.Eye, b.Eye, 0) ? CameraRefusal.EyeAgainstScenery : null;

        bool Span(float f0, float f1, Vector3 e0, Vector3 e1, int depth)
        {
            var length = Vector3.Distance(e0, e1);
            var fm = (f0 + f1) / 2;
            var em = EyeAt(fm);
            var reach = clear + length * 0.6f + Vector3.Distance(em, (e0 + e1) / 2);
            // A stretch too long for the lattice to clear at once is halved first; the lattice's bound, where it clears the stretch,
            // spares listing what's near.
            if (reach > LensWorld.LatticeCap - 1 && length > SweepStep && depth < 12)
                return Span(f0, fm, e0, em, depth + 1) || Span(fm, f1, em, e1, depth + 1);
            if (_lens.LeastClearance(em, ref _tested) >= reach)
                return false;
            var d = _lens.Nearest(em, reach, ref _tested);
            if (d >= reach)
                return false;
            if (d < clear)
                return true;
            if (length <= SweepStep || depth >= 12)
                return false;
            return Span(f0, fm, e0, em, depth + 1) || Span(fm, f1, em, e1, depth + 1);
        }
    }

    /// <summary>How near the eye's places along a move are judged at the finest, units: half <see cref="CameraTuning.TakeClearance"/>,
    /// so nothing as thick as the clearance slips between.</summary>
    public float SweepStep => MathF.Max(0.1f, Tuning.TakeClearance * 0.5f);

    /// <summary>The distance from the eye to the nearest drawn solid surface, at most <paramref name="within"/>.</summary>
    public float Clearance(Vector3 eye, float within) => _lens is null ? within : _lens.Nearest(eye, within, ref _tested);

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
        if (Tuning.SightGraded == 0)
            return Before(shot, s, bodies);
        var g = Showing(shot, s, bodies);
        return g.Shows >= Tuning.SightShowsLeast ? null : g.Hider ?? CameraRefusal.TargetHiddenByTerrain;
    }

    /// <summary>
    /// The test before Nov 29's rule 3 (<see cref="CameraTuning.SightGraded"/> 0): <see cref="ShotJudge"/> over the bodies'
    /// <see cref="SightLines"/>, and the drawn arena hiding a body where it crosses both its middle and its top line.
    /// </summary>
    private CameraRefusal? Before(Shot shot, ShotSubject s, IReadOnlyList<CameraBody> bodies)
    {
        SightTests++;
        _beforeBodies.Bodies.Clear();
        for (var i = 0; i < bodies.Count; i++)
            _beforeBodies.Bodies.Add(bodies[i].Sphere);
        var eye = shot.Eye;
        var drawn = _lens is not null && _lens.Blocked(eye, s.At, ref _tested) && _lens.Blocked(eye, s.At + new Vector3(0, s.Radius, 0), ref _tested);
        if (!drawn && ShotJudge.Fault(shot, s, new SightQuestion { Lens = Lens, Sight = _beforeBodies }) is null)
            return null;
        return _beforeBodies.Hidden(eye, s) ? CameraRefusal.TargetHiddenByBody : CameraRefusal.TargetHiddenByTerrain;
    }

    /// <summary>
    /// How much of <paramref name="s"/> <paramref name="shot"/> shows, framing aside: the share of its sight points (<see cref="Points"/>,
    /// over its outline as the lens sees it, from its feet to near its head) that neither another body nor the arena hides. Its height
    /// is the body's standing at it in <paramref name="bodies"/>, else its sphere's. Once too few points are left for it to show
    /// <see cref="CameraTuning.SightShowsLeast"/>, it stops, the share so far standing. Each counts one toward <see cref="SightTests"/>.
    /// </summary>
    /// <summary>
    /// Where set (a plan being made sets its own), what <see cref="Showing"/> found for each pose, subject and bodies asked
    /// already: asked again, it's answered from here and counts no sight tests. Showing is a pure function of those, so the answer is the
    /// same to the bit; only the work counted falls.
    /// </summary>
    public Dictionary<SightKey, CameraSight>? Memo { get; set; }

    /// <summary>Showings answered from <see cref="Memo"/>, for measuring.</summary>
    public long MemoHits { get; set; }

    public CameraSight Showing(Shot shot, ShotSubject s, IReadOnlyList<CameraBody> bodies)
    {
        if (Memo is null)
            return Show(shot, s, bodies);
        var key = new SightKey(shot, s, bodies);
        if (Memo.TryGetValue(key, out var known))
        {
            MemoHits++;
            return known;
        }
        return Memo[key] = Show(shot, s, bodies);
    }

    private CameraSight Show(Shot shot, ShotSubject s, IReadOnlyList<CameraBody> bodies)
    {
        SightTests++;
        var eye = shot.Eye;
        var height = 2 * s.Radius;
        for (var k = 0; k < bodies.Count; k++)
        {
            var b = bodies[k];
            if (Vector3.Distance(b.At, s.At) <= s.Radius + 0.05f)
            {
                height = MathF.Max(height, b.Height);
                break;
            }
        }
        var feet = s.At.Y - s.Radius;
        var right = shot.Right;
        var (clear, byBody, byWorld) = (0, 0, 0);
        var needed = (int)MathF.Ceiling(Tuning.SightShowsLeast * Points.Length - 1e-4f);
        for (var i = 0; i < Points.Length; i++)
        {
            // Under the share seen whatever the rest show: the share so far stands, a lower bound, under it all the same.
            if (clear + Points.Length - i < needed)
                break;
            var (across, up) = Points[i];
            var p = new Vector3(s.At.X, feet + up * height, s.At.Z) + right * (across * s.Radius);
            // Just inside the body's near side, so a wall it stands against doesn't hide its own far half.
            var way = p - eye;
            var length = way.Length();
            if (length > 1e-3f)
                p -= way / length * MathF.Min(s.Radius * 0.6f, length * 0.5f);
            if (BodyAcross(eye, p, s, bodies))
                byBody++;
            else if (_lens is not null && Vector3.Distance(eye, p) > Tuning.SightRadius * 2 && _lens.Blocked(eye, p, ref _tested))
                byWorld++;
            else
                clear++;
        }
        var shows = clear / (float)Points.Length;
        return new(shows, byBody + byWorld == 0 ? null : byBody >= byWorld ? CameraRefusal.TargetHiddenByBody : CameraRefusal.TargetHiddenByTerrain);
    }

    /// <summary>
    /// A body's sight points: across, as parts of its radius along the lens's right, and up, as parts of its height from its feet. The
    /// middle column low, middle and high, and either side at its middle and its chest.
    /// </summary>
    private static readonly (float Across, float Up)[] Points =
        [(0, 0.5f), (0, 0.82f), (0, 0.2f), (-0.7f, 0.45f), (0.7f, 0.45f), (-0.6f, 0.72f), (0.6f, 0.72f)];

    /// <summary>
    /// Whether another body, taken as an upright capsule from its sphere up to its height, <see cref="CameraTuning.SightBodyWidth"/>
    /// times its radius across, is drawn across the line from the eye to <paramref name="p"/>. The subject itself, or one standing where
    /// it does, doesn't hide it.
    /// </summary>
    private bool BodyAcross(Vector3 eye, Vector3 p, ShotSubject s, IReadOnlyList<CameraBody> bodies)
    {
        var width = Tuning.SightBodyWidth;
        if (width <= 0)
            return false;
        for (var k = 0; k < bodies.Count; k++)
        {
            var b = bodies[k];
            if (Vector3.Distance(b.At, s.At) <= s.Radius + 0.05f)
                continue;
            var r = b.Radius * width;
            var top = b.At + new Vector3(0, MathF.Max(0, b.Height - 2 * b.Radius), 0);
            if (SegmentDistanceSquared(eye, p, b.At, top) < r * r)
                return true;
        }
        return false;
    }

    /// <summary>The least squared distance between segments <paramref name="p0"/>–<paramref name="p1"/> and <paramref name="q0"/>–<paramref name="q1"/>.</summary>
    private static float SegmentDistanceSquared(Vector3 p0, Vector3 p1, Vector3 q0, Vector3 q1)
    {
        var (d1, d2, r) = (p1 - p0, q1 - q0, p0 - q0);
        var (a, e, f) = (Vector3.Dot(d1, d1), Vector3.Dot(d2, d2), Vector3.Dot(d2, r));
        float s, t;
        if (a < 1e-8f && e < 1e-8f)
            return r.LengthSquared();
        if (a < 1e-8f)
            (s, t) = (0, Math.Clamp(f / e, 0, 1));
        else
        {
            var c = Vector3.Dot(d1, r);
            if (e < 1e-8f)
                (s, t) = (Math.Clamp(-c / a, 0, 1), 0);
            else
            {
                var b = Vector3.Dot(d1, d2);
                var denom = a * e - b * b;
                s = denom > 1e-8f ? Math.Clamp((b * f - c * e) / denom, 0, 1) : 0;
                t = (b * s + f) / e;
                if (t < 0)
                    (t, s) = (0, Math.Clamp(-c / a, 0, 1));
                else if (t > 1)
                    (t, s) = (1, Math.Clamp((b - c) / a, 0, 1));
            }
        }
        return (p0 + d1 * s - (q0 + d2 * t)).LengthSquared();
    }

    /// <summary>
    /// The share of the picture <paramref name="b"/> takes from <paramref name="shot"/>: the box round it (its radius either side, its
    /// height from its feet) as the lens sees it at its depth, clipped to the whole picture, over the picture.
    /// </summary>
    public float ShareOfPicture(Shot shot, CameraBody b)
    {
        var v = b.At - shot.Eye;
        var depth = Vector3.Dot(v, shot.Forward);
        if (depth <= 0)
            return 0;
        depth = MathF.Max(depth, ShotFraming.Near);
        var tan = MathF.Tan(Lens.FieldOfView * MathF.PI / 360);
        var (half, halfH) = (tan * depth, tan * Lens.Aspect * depth);
        var x = Vector3.Dot(v, shot.Right);
        var y = Vector3.Dot(v, shot.Up) - b.Radius;
        var w = MathF.Max(0, MathF.Min(x + b.Radius, halfH) - MathF.Max(x - b.Radius, -halfH));
        var h = MathF.Max(0, MathF.Min(y + b.Height, half) - MathF.Max(y, -half));
        return w * h / (4 * half * halfH);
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
        WalkerUnseen = "walker unseen", Bystander = "bystander", StruckHidden = "struck hidden", AttackerUnseen = "attacker unseen",
        AttackerHidden = "attacker hidden", Face = "face";

    /// <summary>
    /// What a body a strike isn't about costs for taking <paramref name="share"/> of the picture (rule 18): <see cref="CameraTuning.TakeBystander"/>
    /// at <see cref="CameraTuning.TakeBystanderShare"/>, an ordinary body at an ordinary take's distance, in proportion to its share.
    /// </summary>
    public static float Clutter(float share, CameraTuning t) => share <= 0 ? 0 : t.TakeBystander * share / MathF.Max(1e-4f, t.TakeBystanderShare);

    /// <summary>Terms of the pose itself, which a take counts once at their most rather than at each tick it's judged. Distance isn't:
    /// it's measured at each strike against that strike's bodies, and a take pays it at each.</summary>
    public static bool OfPose(string term) => term is Pitch;

    /// <summary>
    /// Rule 12 at one instant: the shares of its attackers unseen from <paramref name="pose"/> (out of frame, or under
    /// <see cref="CameraTuning.SightShowsLeast"/>) and hidden (the share hidden of those seen, with <paramref name="sight"/>).
    /// </summary>
    public static (float Unseen, float Hidden) Attackers(Shot pose, CameraInstant at, CameraArena arena, bool sight = true)
    {
        var (unseen, hidden) = (0f, 0f);
        var attackers = at.Attackers ?? [];
        for (var i = 0; i < attackers.Count; i++)
        {
            var a = attackers[i];
            var s = new ShotSubject(a.At, RadiusOf(a.Body, at));
            if (!arena.Framed(pose, s))
                unseen += a.Share;
            else if (sight)
            {
                var g = arena.Showing(pose, s, at.Bodies);
                if (g.Shows < arena.Tuning.SightShowsLeast)
                    unseen += a.Share;
                else if (g.Shows < 1)
                    hidden += a.Share * (1 - g.Shows);
            }
        }
        return (unseen, hidden);
    }

    /// <summary>What <see cref="Attackers"/> costs, in degrees.</summary>
    public static float AttackerCost(Shot pose, CameraInstant at, CameraArena arena, bool sight = true)
    {
        var (u, h) = Attackers(pose, at, arena, sight);
        return u * arena.Tuning.TakeAttackerUnseen + h * arena.Tuning.TakeStruckHidden;
    }

    /// <summary>
    /// Judges <paramref name="pose"/> at <paramref name="at"/>. With <paramref name="sight"/> false, only the cheap tests: the eye, the
    /// pitch, the targets within frame, and every cost but a subject's being hidden (a subject out of frame is still costed). The full
    /// judgement only adds to a cheap one's refusals and costs, so the cheap cost is a lower bound. With subjects and no strikes (a
    /// moment with none), the heaviest subject stands in for a target for the off-middle term, and none is a refusal.
    /// </summary>
    public static CameraJudgement Judge(Shot pose, CameraInstant at, CameraArena arena, bool sight = true)
    {
        var terms = new List<CameraTerm>();
        return new(Judge(pose, at, arena, sight, terms), terms);
    }

    /// <summary>
    /// <see cref="Judge(Shot, CameraInstant, CameraArena, bool)"/>, its terms added to <paramref name="terms"/> in their order (those
    /// found before a refusal too), and its refusal returned: null, allowed. What it works with is the arena's own lists
    /// (<see cref="CameraArena.Scratch"/>), so it makes nothing.
    /// </summary>
    internal static CameraRefusal? Judge(Shot pose, CameraInstant at, CameraArena arena, bool sight, List<CameraTerm> terms)
    {
        var t = arena.Tuning;
        var pitch = pose.Pitch * 180 / MathF.PI;
        if (pitch > t.TakePitchMost)
            return CameraRefusal.TooSteep;
        if (pose.Distance < t.TakeNearest)
            return CameraRefusal.EyeTooNear;
        var eye = pose.Eye;
        if (arena.EyeFault(eye) is { } fault)
            return fault;
        var pitchCost = PitchCost(pitch, t);
        if (pitchCost > 0)
            terms.Add(new(Pitch, pitchCost));
        // Rule 12: the attacker seen making the attack, from the wind-up to the blow. Unseen, a strong rule's cost; partly hidden, its
        // share hidden as the struck body's is. Each tick judged carries its share, so an attacker hidden throughout pays it once.
        if (at.Attackers is { Count: > 0 })
        {
            var (unseen, hidden) = Attackers(pose, at, arena, sight);
            if (unseen > 0)
                terms.Add(new(AttackerUnseen, unseen * t.TakeAttackerUnseen));
            if (hidden > 0)
                terms.Add(new(AttackerHidden, hidden * t.TakeStruckHidden));
        }
        if (at.Subjects.Count == 0)
            return null;

        // The subjects by body, in the order first met, a body met again taking its last place and weight (as a dictionary's would);
        // the targets struck among them, in the order first struck; the arena's lists, cleared, hold them.
        var scratch = arena.Scratch;
        var sphere = scratch.Sphere;
        sphere.Clear();
        var subjects = at.Subjects;
        for (var i = 0; i < subjects.Count; i++)
        {
            var s = subjects[i];
            var sub = new ShotSubject(s.At, RadiusOf(s.Body, at), s.Weight);
            var k = IndexOf(sphere, s.Body);
            if (k < 0)
                sphere.Add((s.Body, sub));
            else
                sphere[k] = (s.Body, sub);
        }
        var beats = at.Beats;
        var targets = scratch.Targets;
        targets.Clear();
        for (var i = 0; i < beats.Count; i++)
        {
            var target = beats[i].Target;
            if (IndexOf(sphere, target) >= 0 && !targets.Contains(target))
                targets.Add(target);
        }
        for (var i = 0; i < targets.Count; i++)
        {
            if (!arena.Framed(pose, sphere[IndexOf(sphere, targets[i])].S))
                return CameraRefusal.TargetOutOfFrame;
        }

        // Distance beyond the nearest that fits every subject from this aim, yaw and pitch.
        // At a strike, against the nearest that holds that strike's own bodies (its target and source), so a wide take over several
        // strikes pays at each for standing far from the body struck (the user's notes 5140 and 8449).
        // At a strike, the eye's distance from that strike's own bodies (its target and source) against the nearest that would hold them
        // aimed at their middle from this yaw and pitch, whatever this pose aims at: a pose aimed away from the body struck pays for
        // standing far from it (rule 11, the user's notes 3742 of tape 173347 and 3312 of 180651). Two ends far apart, or large bodies,
        // need a far eye to hold, and pay nothing for it.
        var own = scratch.Own;
        own.Clear();
        if (beats.Count > 0)
        {
            for (var i = 0; i < sphere.Count; i++)
            {
                var key = sphere[i].Body;
                for (var j = 0; j < beats.Count; j++)
                {
                    if (beats[j].Target == key || beats[j].Source == key)
                    {
                        own.Add(sphere[i].S);
                        break;
                    }
                }
            }
        }
        float nearest, from;
        if (own.Count > 0 && t.TakeDistanceFromStruck == 0)
        {
            nearest = MathF.Max(t.StopLeast, ShotFraming.DistanceToHold(own, pose.Aim, pose.Yaw, pose.Pitch, arena.Lens));
            from = pose.Distance;
        }
        else if (own.Count > 1)
        {
            var sum = Vector3.Zero;
            for (var i = 0; i < own.Count; i++)
                sum += own[i].At;
            var mid = sum / own.Count;
            nearest = MathF.Max(t.StopLeast, ShotFraming.DistanceToHold(own, mid, pose.Yaw, pose.Pitch, arena.Lens));
            from = Vector3.Distance(eye, mid);
        }
        else
        {
            // A result on one body alone (an opening's character, a self-cast) and a moment with no strike: from the pose's own aim.
            var held = own;
            if (own.Count == 0)
            {
                held = scratch.Values;
                held.Clear();
                for (var i = 0; i < sphere.Count; i++)
                    held.Add(sphere[i].S);
            }
            nearest = MathF.Max(t.StopLeast, ShotFraming.DistanceToHold(held, pose.Aim, pose.Yaw, pose.Pitch, arena.Lens));
            from = pose.Distance;
        }
        if (from > nearest * 1.001f)
            terms.Add(new(Distance, MathF.Log2(from / nearest) * t.TakeDistance));

        var lens = arena.Lens;
        // The targets, or with none the heaviest subject (the first of the heaviest, as MaxBy has it).
        var middled = targets.Count > 0 ? targets.Count : 1;
        Combatant? heaviest = null;
        if (targets.Count == 0)
        {
            var most = subjects[0];
            for (var i = 1; i < subjects.Count; i++)
            {
                if (subjects[i].Weight.CompareTo(most.Weight) > 0)
                    most = subjects[i];
            }
            heaviest = most.Body;
        }
        for (var m = 0; m < middled; m++)
        {
            var body = heaviest ?? targets[m];
            var target = sphere[IndexOf(sphere, body)].S;
            var struck = heaviest is null;
            if (sight && struck && t.SightGraded == 0)
            {
                if (arena.Sees(pose, target, at.Bodies) is { } hidden)
                    return hidden;
            }
            else if (sight && struck)
            {
                // Rule 3: most of the struck body showing, and what of it is hidden paid for above that.
                var g = arena.Showing(pose, target, at.Bodies);
                if (g.Shows < t.SightShowsLeast)
                    return g.Hider ?? CameraRefusal.TargetHiddenByTerrain;
                if (g.Shows < 1)
                    terms.Add(new(StruckHidden, (1 - g.Shows) * t.TakeStruckHidden));
            }
            var (x, y, _) = ShotFraming.OnScreen(pose, target.At, lens);
            var off = MathF.Max(MathF.Abs(x), MathF.Abs(y));
            if (off > t.TakeMiddle)
                terms.Add(new(OffMiddle, t.TakeOffMiddle * MathF.Min(1, (off - t.TakeMiddle) / (1 - t.TakeMiddle))));
        }
        // Every other subject (a source, a walker, another arc's body) unseen costs its weight.
        var attackers = at.Attackers;
        for (var i = 0; i < sphere.Count; i++)
        {
            var (body, s) = sphere[i];
            if (targets.Contains(body) || attackers is not null && Attacks(attackers, body))
                continue;
            var unseen = sight ? arena.Sees(pose, s, at.Bodies) is not null : !arena.Framed(pose, s);
            if (unseen)
                terms.Add(new(SubjectUnseen, t.TakeSubjectUnseen * s.Weight));
        }
        for (var i = 0; i < beats.Count; i++)
        {
            var b = beats[i];
            if (b.Source is not { } src || src == b.Target)
            {
                // A result with no line (a potion drunk, a spell on oneself): the side it's seen from, by the way the struck faces as it
                // lands, priced past a band off its front (the user's note of 195247 9551: a healing potion watched from behind).
                if (t.TakeFace > 0 && b.Facing is { } facing && facing.LengthSquared() > 1e-6f && IndexOf(sphere, b.Target) is var fi and >= 0)
                {
                    var struckAt = sphere[fi].S.At;
                    var bearing = new Vector2(eye.X - struckAt.X, eye.Z - struckAt.Z);
                    if (bearing.LengthSquared() > 1e-6f)
                    {
                        var off = MathF.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(bearing), Vector2.Normalize(facing)), -1, 1)) * 180 / MathF.PI;
                        if (off > t.TakeFaceBand)
                            terms.Add(new(Face, (off - t.TakeFaceBand) * t.TakeFace));
                    }
                }
                continue;
            }
            var (si, ti) = (IndexOf(sphere, src), IndexOf(sphere, b.Target));
            if (si < 0 || ti < 0)
                continue;
            var (source, target) = (sphere[si].S, sphere[ti].S);
            var line = new Vector2(source.At.X - target.At.X, source.At.Z - target.At.Z);
            if (line.LengthSquared() > 1e-6f)
            {
                var actual = MathF.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(line), pose.LookXZ), -1, 1)) * 180 / MathF.PI;
                terms.Add(new(Angle, MathF.Abs(actual - Wanted(b.Reach, t)) * t.TakeAngle));
            }
        }
        // Rule 18, the user's "shots that frame irrelevant actors": at each strike, every body that's neither its target nor its source,
        // by the share of the picture it takes, so one near the lens costs many times one in the background.
        if (t.TakeBystander > 0)
        {
            var bodies = at.Bodies;
            for (var i = 0; i < beats.Count; i++)
            {
                var b = beats[i];
                var cost = 0f;
                for (var j = 0; j < bodies.Count; j++)
                {
                    var x = bodies[j];
                    if (x.Body == b.Target || x.Body == b.Source)
                        continue;
                    if (t.SightGraded == 0)
                        cost += arena.Framed(pose, new ShotSubject(x.At, x.Radius)) ? t.TakeBystander : 0;
                    else
                        cost += Clutter(arena.ShareOfPicture(pose, x), t);
                }
                if (cost > 0)
                    terms.Add(new(Bystander, cost));
            }
        }
        return null;
    }

    private static int IndexOf(List<(Combatant Body, ShotSubject S)> sphere, Combatant body)
    {
        for (var i = 0; i < sphere.Count; i++)
        {
            if (sphere[i].Body == body)
                return i;
        }
        return -1;
    }

    private static bool Attacks(IReadOnlyList<CameraAttacker> attackers, Combatant body)
    {
        for (var i = 0; i < attackers.Count; i++)
        {
            if (attackers[i].Body == body)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Whether sight alone refuses <paramref name="pose"/> at <paramref name="at"/> (rule 3: a struck target hidden), tested in the order
    /// <see cref="Judge"/> tests them, so the refusal is the one it would find; null where none is. It judges nothing else.
    /// </summary>
    public static CameraRefusal? TargetRefusal(Shot pose, CameraInstant at, CameraArena arena)
    {
        var t = arena.Tuning;
        if (at.Beats.Count == 0 || at.Subjects.Count == 0)
            return null;
        var targets = arena.Scratch.Own;
        var seen = arena.Scratch.Targets;
        targets.Clear();
        seen.Clear();
        for (var i = 0; i < at.Beats.Count; i++)
        {
            var target = at.Beats[i].Target;
            if (seen.Contains(target))
                continue;
            seen.Add(target);
            CameraSubject? subject = null;
            for (var k = 0; k < at.Subjects.Count; k++)
            {
                var x = at.Subjects[k];
                if (x.Body == target)
                    subject = x;
            }
            if (subject is not null)
                targets.Add(new ShotSubject(subject.At, RadiusOf(target, at), subject.Weight));
        }
        for (var i = 0; i < targets.Count; i++)
        {
            if (!arena.Framed(pose, targets[i]))
                return CameraRefusal.TargetOutOfFrame;
        }
        for (var i = 0; i < targets.Count; i++)
        {
            var sphere = targets[i];
            if (t.SightGraded == 0)
            {
                if (arena.Sees(pose, sphere, at.Bodies) is { } hidden)
                    return hidden;
            }
            else if (arena.Showing(pose, sphere, at.Bodies) is var g && g.Shows < t.SightShowsLeast)
                return g.Hider ?? CameraRefusal.TargetHiddenByTerrain;
        }
        return null;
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
        var bodies = at.Bodies;
        for (var i = 0; i < bodies.Count; i++)
        {
            if (bodies[i].Body == body)
                return bodies[i].Radius;
        }
        return body.Body.ScaledRadius;
    }

    /// <summary>
    /// Terms' costs summed as <c>Terms.Sum(t => t.Cost)</c> sums them (in a double, in their order, the total then a float), to the bit,
    /// without an enumerator: what <see cref="CameraJudgement.Cost"/> and a transition's cost are.
    /// </summary>
    public static float Total(IReadOnlyList<CameraTerm> terms)
    {
        var sum = 0d;
        for (var i = 0; i < terms.Count; i++)
            sum += terms[i].Cost;
        return (float)sum;
    }

    /// <summary>Terms summed by name, those of the pose (<see cref="OfPose"/>) at their most.</summary>
    /// <summary>
    /// <see cref="Together(IEnumerable{CameraTerm})"/> to the bit, without LINQ: the names in the order first met, each summed as
    /// <c>Sum</c> sums (a double, in order) or at its most as <c>Max</c> has it (a NaN first giving way to the next), then ordered by cost,
    /// most first, ties as met (a stable sort, as <c>OrderByDescending</c>). <paramref name="groups"/> is a list to reuse.
    /// </summary>
    internal static CameraTerm[] Together(List<CameraTerm> terms, List<(string Name, double Sum, float Most)> groups)
    {
        groups.Clear();
        for (var i = 0; i < terms.Count; i++)
        {
            var (name, cost) = (terms[i].Name, terms[i].Cost);
            var k = 0;
            while (k < groups.Count && !string.Equals(groups[k].Name, name))
                k++;
            if (k == groups.Count)
                groups.Add((name, 0d + cost, cost));
            else
            {
                var g = groups[k];
                groups[k] = (name, g.Sum + cost, float.IsNaN(g.Most) || cost > g.Most ? cost : g.Most);
            }
        }
        var all = new CameraTerm[groups.Count];
        for (var i = 0; i < groups.Count; i++)
        {
            var (name, sum, most) = groups[i];
            var x = new CameraTerm(name, OfPose(name) ? most : (float)sum);
            var j = i;
            while (j > 0 && all[j - 1].Cost.CompareTo(x.Cost) < 0)
            {
                all[j] = all[j - 1];
                j--;
            }
            all[j] = x;
        }
        return all;
    }

    public static IReadOnlyList<CameraTerm> Together(IEnumerable<CameraTerm> terms) =>
        [.. terms.GroupBy(x => x.Name).Select(g => new CameraTerm(g.Key, OfPose(g.Key) ? g.Max(x => x.Cost) : g.Sum(x => x.Cost)))
            .OrderByDescending(x => x.Cost)];
}
