using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Physics;

namespace HBHT.Core.Combat;

/// <summary>
/// Start Early's answer to whether one shot can hold beats that play at once (<see cref="IBeatFraming"/>), and the shot that does. It
/// tries yaws all the way round (<see cref="CameraTuning.BeatYawStep"/>) at pitches from low across the field to near enough straight down
/// (<see cref="CameraTuning.BeatPitches"/>), each framed to hold every subject on the screen, no farther than
/// <see cref="CameraTuning.BeatDistance"/>, its eye on the field and above the ground, and seeing each past the arena's collision. Bodies
/// don't count as hiding anything here: where they'll be drawn is the drawing's to say, and the composer asks of drawn ticks to come. So
/// the answer is quick, the same for the same question, and doesn't depend on what's drawn now; the director then frames what it said
/// could be held (<see cref="BattleDirector"/>), the bodies counted where it can.
/// </summary>
public sealed class BeatShots : IBeatFraming
{
    private readonly ShotFinder _finder;
    private readonly Dictionary<Key, bool> _answers = [];
    private readonly List<ShotSubject> _subjects = [];

    /// <param name="world">The arena's collision, which hides what's behind it.</param>
    /// <param name="field">The battlefield across the ground, which the eye stays on.</param>
    public BeatShots(CollisionWorld? world, (Vector2 Min, Vector2 Max)? field, CameraTuning tuning)
    {
        _finder = new ShotFinder(new SightLines(world) { BodyScale = 0, Radius = tuning.SightRadius }, tuning) { Field = field };
    }

    /// <summary>The numbers it frames by.</summary>
    public CameraTuning Tuning
    {
        get => _finder.Tuning;
        set
        {
            if (!ReferenceEquals(value, _finder.Tuning))
                _answers.Clear();
            _finder.Tuning = value;
        }
    }

    /// <summary>How many questions it was asked, and how many it had to look into (the rest were answered before).</summary>
    public int Asked { get; private set; }

    public int Looked { get; private set; }

    public bool CanHold(int drawn, IReadOnlyList<FramedBeat> beats, Vector3? turn)
    {
        Asked++;
        _subjects.Clear();
        foreach (var b in beats)
            _subjects.Add(Subject(b));
        if (turn is { } at)
            _subjects.Add(new ShotSubject(at, Tuning.TurnRadius));
        var key = Key.Of(_subjects);
        if (_answers.TryGetValue(key, out var known))
            return known;
        Looked++;
        var answer = Find(_subjects, null, null, first: true) is not null;
        if (_answers.Count > 8192)
            _answers.Clear();
        _answers[key] = answer;
        return answer;
    }

    /// <summary>
    /// The watch's travel between two results (docs/systems/cameras.md, "The watch"): none where they share a stop; else the ticks the
    /// camera's aim takes to cross from the middle of the one's bodies to the other's under the travel's cap (<see cref="CameraTuning.Flight"/>), plus
    /// <see cref="CameraTuning.WatchArrive"/>, no more than <see cref="CameraTuning.TravelMost"/>. A pure function of their places, so
    /// the composer can ask it for every start it tries.
    /// </summary>
    public int Travel(FramedBeat from, FramedBeat to)
    {
        if (SharesStop(from, to, Tuning))
            return 0;
        var way = Vector2.Distance(Ground(Middle(from)), Ground(Middle(to)));
        return Math.Min(Tuning.TravelMost, Tuning.Flight(way) + Tuning.WatchArrive);
    }

    /// <summary>
    /// Whether one stop holds both results: the bodies of both (each one's subject and source) spread across the ground no more than
    /// <see cref="CameraTuning.StopWiden"/> times the wider of either alone, each counted at least <see cref="CameraTuning.StopNear"/>.
    /// </summary>
    public static bool SharesStop(FramedBeat a, FramedBeat b, CameraTuning t)
    {
        var alone = MathF.Max(t.StopNear, MathF.Max(Spread(a, null), Spread(b, null)));
        return Spread(a, b) <= alone * t.StopWiden;
    }

    /// <summary>The middle of a result's bodies: its subject, and its source where there is one.</summary>
    public static Vector3 Middle(FramedBeat f) => f.Source is { } s ? (f.Subject + s) / 2 : f.Subject;

    /// <summary>The widest two of a result's bodies (and another's, if given) stand apart across the ground.</summary>
    private static float Spread(FramedBeat a, FramedBeat? b)
    {
        Span<Vector2> points = stackalloc Vector2[4];
        var n = 0;
        points[n++] = Ground(a.Subject);
        if (a.Source is { } sa)
            points[n++] = Ground(sa);
        if (b is { } other)
        {
            points[n++] = Ground(other.Subject);
            if (other.Source is { } sb)
                points[n++] = Ground(sb);
        }
        var most = 0f;
        for (var i = 0; i < n; i++)
        {
            for (var j = i + 1; j < n; j++)
                most = MathF.Max(most, Vector2.Distance(points[i], points[j]));
        }
        return most;
    }

    private static Vector2 Ground(Vector3 v) => new(v.X, v.Z);

    /// <summary>A beat's subject as a shot holds it: the body it lands on, where it's drawn.</summary>
    public static ShotSubject Subject(FramedBeat b) => new(b.Subject, b.Beat.Subject.Body.ScaledRadius);

    /// <summary>
    /// The shot holding every one of <paramref name="must"/> on the screen and seeing it past the arena (and past the bodies in
    /// <paramref name="sight"/>, if given), or null if none does. Of those that do, given <paramref name="from"/>: the one turning least
    /// from it, the lowest and nearest, seeing <paramref name="also"/> best (an action's combatant beside the result it deals); else the
    /// first found.
    /// </summary>
    /// <param name="first">Take the first that holds them all: whether there is one is all that's asked.</param>
    public Shot? Find(IReadOnlyList<ShotSubject> must, float? from, IReadOnlyList<ShotSubject>? also, bool first = false, SightLines? sight = null)
    {
        if (must.Count == 0)
            return null;
        var t = Tuning;
        var lens = t.Lens;
        var steps = Math.Max(1, (int)MathF.Round(360 / MathF.Max(t.BeatYawStep, 1)));
        var start = from ?? 0;
        var middle = ShotFraming.Middle(must);
        (Shot Shot, float Score)? best = null;
        foreach (var p in t.BeatPitches)
        {
            var pitch = ShotFinder.Rad(p);
            for (var i = 0; i < steps; i++)
            {
                // Nearest the view's yaw first, either way round.
                var k = (i + 1) / 2 * (i % 2 == 0 ? -1 : 1);
                var yaw = Shot.Wrap(start + MathF.Tau * k / steps);
                var distance = ShotFraming.DistanceToHold(must, middle, yaw, pitch, lens);
                if (distance > t.BeatDistance)
                    continue;
                var shot = new Shot(middle, yaw, pitch, MathF.Max(distance, t.MinDistance));
                if (!Sees(shot, must, sight))
                    continue;
                if (first)
                    return shot;
                var score = -t.TurnCost * MathF.Abs(Shot.Wrap(yaw - start)) - t.PitchCost * MathF.Abs(pitch - ShotFinder.Rad(t.BeatPitch))
                    - t.DistanceCost * shot.Distance;
                if (also is not null)
                {
                    foreach (var s in also)
                    {
                        if (!ShotFraming.Holds(shot, s with { Radius = 0 }, lens) || (sight ?? _finder.Sight).Hidden(shot.Eye, s))
                            score -= t.OcclusionPenalty * s.Weight;
                    }
                }
                if (best is not { } b || score > b.Score)
                    best = (shot, score);
            }
        }
        return best?.Shot;
    }

    /// <summary>How many stops with a far source found no shot showing one, and fell back to the sources' side (<see cref="FindStop"/>).</summary>
    public int DepthFallbacks { get; private set; }

    /// <summary>How many stops with a far source were found in depth (<see cref="FindStop"/>).</summary>
    public int DepthShots { get; private set; }

    /// <summary>
    /// A watch stop's shot (docs/systems/cameras.md, "The watch"): low, side-on and near. Tried at <see cref="CameraTuning.StopPitches"/>
    /// and every <see cref="CameraTuning.StopYawStep"/> round, aimed at the middle of <paramref name="must"/>, no nearer than
    /// <see cref="CameraTuning.StopLeast"/>, holding and seeing them all. Of those within <see cref="CameraTuning.StopFar"/>, the one
    /// turning least from <paramref name="from"/>, nearest <see cref="CameraTuning.StopPitch"/>, nearest, setting the widest two bodies
    /// side by side, and reachable in the <paramref name="seconds"/> before its first strike: the turn under
    /// <see cref="CameraTuning.StopTurnAcceleration"/> and the pitch from <paramref name="fromPitch"/> at <see cref="CameraTuning.StopPitchRate"/>,
    /// each second past that costing <see cref="CameraTuning.StopRushCost"/>, so a higher pitch isn't taken for want of time to go round. Where none
    /// within that holds them, the results' subjects alone (each body weighing 1) seen from their sources' side, so a spell cast across
    /// the field is shot along its line rather than from far above; then any within <see cref="CameraTuning.BeatDistance"/>. Null if none.
    /// </summary>
    /// <param name="turning">The camera's present turn, radians a second: a turn against it costs <see cref="CameraTuning.StopAgainst"/> times more.</param>
    /// <param name="inDepth">A result's stop: a far source is shot in depth, from the subjects' far side. Walkers' stops and the director's
    /// own framing aren't: a body walked at past StopFar took a walkers' stop round to its far side.</param>
    public Shot? FindStop(IReadOnlyList<ShotSubject> must, float from, float fromPitch, float? seconds, SightLines? sight = null, float turning = 0,
        bool inDepth = false)
    {
        if (must.Count == 0)
            return null;
        var t = Tuning;
        // No higher than StopHigh where a shot that low holds the stop at all: short of time to go round, a nearer shot a little higher is
        // taken, not one from above (the user's 4643 replayed went to 39° for want of time).
        var highest = t.StopHigh;
        if (Best(must, Axis(must), false, t.StopFar) is { } near)
            return InTime(near) ? near : Best(must, Axis(must), false, t.StopFar, fine: true) ?? near;
        highest = float.PositiveInfinity;
        if (Best(must, Axis(must), false, t.StopFar) is { } nearHigh)
            return InTime(nearHigh) ? nearHigh : Best(must, Axis(must), false, t.StopFar, fine: true) ?? nearHigh;
        var subjects = must.Where(s => s.Weight >= 1).ToList();
        if (subjects.Count > 0 && subjects.Count < must.Count)
        {
            // A source too far to hold beside its subject (past StopFar from the subjects' middle): the shot from the subjects' far side,
            // looking past them toward it, the near bodies setting the distance and the far sources in the frame beyond, seen, as many as
            // can be (the user's 8111). Else as below, counted (DepthFallbacks).
            var centre = Ground2(ShotFraming.Middle(subjects));
            var depth = must.Where(s => s.Weight < 1 && Vector2.Distance(Ground2(s.At), centre) > t.StopFar).ToList();
            if (inDepth && depth.Count > 0)
            {
                var held = must.Where(s => !depth.Contains(s)).ToList();
                var beyond = Ground2(ShotFraming.Middle(depth)) - centre;
                if (Best(held, beyond.LengthSquared() > 1e-4f ? -Vector2.Normalize(beyond) : null, true, t.StopFar, depth) is { } deep)
                {
                    DepthShots++;
                    return deep;
                }
                DepthFallbacks++;
            }
            // From the sources' side toward the subjects: the way from the subjects' middle to the sources' middle is the eye's way.
            var sources = ShotFraming.Middle(must.Where(s => s.Weight < 1).ToList());
            var way = new Vector2(sources.X, sources.Z) - Ground2(ShotFraming.Middle(subjects));
            if (Best(subjects, way.LengthSquared() > 1e-4f ? Vector2.Normalize(way) : null, true, t.StopFar) is { } along)
                return along;
        }
        return Best(must, Axis(must), false, t.BeatDistance);

        // Whether a shot is reached, in turn and in pitch, before the stop's first strike (always, with no time given).
        bool InTime(Shot shot) => seconds is not { } s || MathF.Max(TurnTime(MathF.Abs(Shot.Wrap(shot.Yaw - from)), t), PitchTime(shot.Pitch)) <= s;

        // The pitch at the goal's rate, and the view's lag behind that goal (StopPitchLag) where it changes at all.
        float PitchTime(float pitch)
        {
            var change = MathF.Abs(pitch - fromPitch);
            return change / ShotFinder.Rad(MathF.Max(t.StopPitchRate, 1e-3f)) + (change > ShotFinder.Rad(1) ? t.StopPitchLag : 0);
        }

        Shot? Best(IReadOnlyList<ShotSubject> held, Vector2? axis, bool along, float far, IReadOnlyList<ShotSubject>? depth = null, bool fine = false)
        {
            var depthMost = depth is null ? 0 : t.StopDepthCost * depth.Count;
            // Well inside the frame: the camera arrives near the stop, not on it, and a source at its edge goes out.
            var lens = t.Lens;
            var inDepthLens = lens with { Margin = MathF.Min(lens.Margin, 0.6f) };
            var steps = Math.Max(1, (int)MathF.Round(360 / MathF.Max(t.StopYawStep, 1)));
            var middle = ShotFraming.Middle(held);
            var featured = held.Where(h => h.Weight >= 1).Select(h => h with { Radius = 0 }).ToList();
            var centre = lens with { Margin = t.StopCentre, Floor = lens.Floor };
            (Shot Shot, float Score)? best = null;
            foreach (var p in t.StopPitches)
            {
                if (p > highest)
                    break;
                var pitch = ShotFinder.Rad(p);
                var pitchCost = t.StopPitchCost * MathF.Abs(pitch - ShotFinder.Rad(t.StopPitch));
                if (best is { } b0 && -pitchCost < b0.Score)
                    continue;
                // Every StopYawStep round; and where the best of those is out of time (fine), within the first step either side a third of
                // a step apart too: the shot a little round from where the camera looks, reachable in the time left, which the coarse steps
                // passed over (the bandits' 12232: cut to from a 28° stop the view couldn't climb to in time).
                for (var i = 0; i < steps + (fine ? 4 : 0); i++)
                {
                    var close = i >= steps;
                    var k = (i + 1) / 2 * (i % 2 == 0 ? -1 : 1);
                    var yaw = close
                        ? Shot.Wrap(from + MathF.Tau / steps / 3 * ((i - steps) switch { 0 => -1, 1 => 1, 2 => -2, _ => 2 }))
                        : Shot.Wrap(from + MathF.Tau * k / steps);
                    var distance = MathF.Max(t.StopLeast, ShotFraming.DistanceToHold(held, middle, yaw, pitch, lens));
                    // The results' subjects within the middle of the frame (StopCentre), a source beside one out toward the edge.
                    if (featured.Count > 0 && featured.Count < held.Count)
                        distance = MathF.Max(distance, ShotFraming.DistanceToHold(featured, middle, yaw, pitch, centre));
                    if (distance > far)
                        continue;
                    var signed = Shot.Wrap(yaw - from);
                    var turn = MathF.Abs(signed);
                    var against = MathF.Abs(turning) > ShotFinder.Rad(2) && signed * turning < 0 ? t.StopAgainst : 1;
                    var score = -t.TurnCost * against * turn - pitchCost - t.StopDistanceCost * (distance - t.StopLeast);
                    if (axis is { } a)
                    {
                        // Across: the screen's right along the bodies' line. Along: the eye on the sources' side of the subjects.
                        var fit = along ? Vector2.Dot(new Vector2(MathF.Sin(yaw), MathF.Cos(yaw)), a)
                            : MathF.Abs(Vector2.Dot(new Vector2(MathF.Cos(yaw), -MathF.Sin(yaw)), a));
                        score -= t.StopSideCost * (1 - fit);
                    }
                    if (seconds is { } s)
                    {
                        // The time to turn there from rest under the cap (2√(θ/a)), and to pitch there at the stop's rate.
                        var turnTime = TurnTime(turn, t);
                        var pitching = PitchTime(pitch);
                        score -= t.StopRushCost * MathF.Max(0, MathF.Max(turnTime, pitching) - s);
                        // One that can't be reached before its result strikes at all, in turn or in pitch, pays StopLateCost besides: the
                        // watch would cut to it or arrive after the strike, where a nearer shot a little higher, or lower, is in the frame
                        // as it lands.
                        if (MathF.Max(turnTime, pitching) > s)
                            score -= t.StopLateCost;
                    }
                    if (best is { } b && score + depthMost <= b.Score)
                        continue;
                    var shot = new Shot(middle, yaw, pitch, distance);
                    if (!Sees(shot, held, sight))
                        continue;
                    if (depth is not null)
                    {
                        // Each far source in the frame and seen counts StopDepthCost; one at least.
                        var shown = 0;
                        foreach (var d in depth)
                        {
                            if (ShotFraming.Holds(shot, d with { Radius = 0 }, inDepthLens) && !(sight ?? _finder.Sight).Hidden(shot.Eye, d))
                                shown++;
                        }
                        if (shown == 0)
                            continue;
                        score += t.StopDepthCost * shown;
                    }
                    if (best is not { } kept || score > kept.Score)
                        best = (shot, score);
                }
            }
            return best?.Shot;
        }
    }

    /// <summary>
    /// Seconds the watch takes to turn <paramref name="angle"/> radians about its aim from rest to rest: accelerating under
    /// <see cref="CameraTuning.StopTurnAcceleration"/>, cruising at <see cref="CameraTuning.StopTurnSpeed"/>, braking.
    /// </summary>
    public static float TurnTime(float angle, CameraTuning t)
    {
        var a = ShotFinder.Rad(MathF.Max(t.StopTurnAcceleration, 1e-3f));
        var v = ShotFinder.Rad(MathF.Max(t.StopTurnSpeed, 1e-3f));
        return angle <= v * v / a ? 2 * MathF.Sqrt(angle / a) : angle / v + v / a;
    }

    /// <summary>The line through the widest two of the bodies across the ground, a unit long; null where they stand within 1.5.</summary>
    private static Vector2? Axis(IReadOnlyList<ShotSubject> bodies)
    {
        var most = 1.5f;
        Vector2? axis = null;
        for (var i = 0; i < bodies.Count; i++)
        {
            for (var j = i + 1; j < bodies.Count; j++)
            {
                var d = Ground2(bodies[j].At) - Ground2(bodies[i].At);
                if (d.Length() > most)
                    (most, axis) = (d.Length(), Vector2.Normalize(d));
            }
        }
        return axis;
    }

    private static Vector2 Ground2(Vector3 v) => new(v.X, v.Z);

    /// <summary>
    /// Whether a shot holds every one of <paramref name="subjects"/> on the screen, its eye on the field and above the ground, and sees
    /// each past the arena's collision (and past the bodies in <paramref name="sight"/>, if given).
    /// </summary>
    public bool Sees(Shot shot, IReadOnlyList<ShotSubject> subjects, SightLines? sight = null)
    {
        var lens = Tuning.Lens;
        foreach (var s in subjects)
        {
            if (!ShotFraming.Holds(shot, s with { Radius = 0 }, lens))
                return false;
        }
        var eye = shot.Eye;
        if (_finder.Outside(eye) || _finder.UnderGround(eye))
            return false;
        var lines = sight ?? _finder.Sight;
        foreach (var s in subjects)
        {
            if (lines.Hidden(eye, s))
                return false;
        }
        return true;
    }

    /// <summary>A question asked before: its subjects' spheres.</summary>
    private readonly struct Key : IEquatable<Key>
    {
        private readonly ShotSubject[] _subjects;
        private readonly int _hash;

        private Key(ShotSubject[] subjects)
        {
            _subjects = subjects;
            var h = new HashCode();
            foreach (var s in subjects)
                h.Add(s);
            _hash = h.ToHashCode();
        }

        public static Key Of(List<ShotSubject> subjects) => new([.. subjects]);

        public bool Equals(Key other) => _subjects.AsSpan().SequenceEqual(other._subjects);

        public override bool Equals(object? obj) => obj is Key k && Equals(k);

        public override int GetHashCode() => _hash;
    }
}
