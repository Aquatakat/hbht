using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Physics;

namespace HBHT.Core.Combat;

/// <summary>
/// The composer's answer to whether one shot can hold beats that play at once (<see cref="IBeatFraming"/>), and how long the camera takes
/// between two results. It
/// tries yaws all the way round (<see cref="CameraTuning.BeatYawStep"/>) at pitches from low across the field to near enough straight down
/// (<see cref="CameraTuning.BeatPitches"/>), each framed to hold every subject on the screen, no farther than
/// <see cref="CameraTuning.BeatDistance"/>, its eye on the field and above the ground, and seeing each past the arena's collision. Bodies
/// don't count as hiding anything here: where they'll be drawn is the drawing's to say, and the composer asks of drawn ticks to come. So
/// the answer is quick, the same for the same question, and doesn't depend on what's drawn now.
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
        var answer = Holds(_subjects);
        if (_answers.Count > 8192)
            _answers.Clear();
        _answers[key] = answer;
        return answer;
    }

    /// <summary>
    /// The camera's travel between two results, which the composer spaces them by (docs/systems/cameras.md, "The composer's question"): none where they share a stop; else the ticks the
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
    /// Whether one shot holds every one of <paramref name="must"/> on the screen and sees it past the arena: tried nearest yaw 0 first,
    /// either way round, at each of <see cref="CameraTuning.BeatPitches"/>, framed no farther than <see cref="CameraTuning.BeatDistance"/>.
    /// </summary>
    private bool Holds(IReadOnlyList<ShotSubject> must)
    {
        if (must.Count == 0)
            return false;
        var t = Tuning;
        var lens = t.Lens;
        var steps = Math.Max(1, (int)MathF.Round(360 / MathF.Max(t.BeatYawStep, 1)));
        var middle = ShotFraming.Middle(must);
        foreach (var p in t.BeatPitches)
        {
            var pitch = ShotFinder.Rad(p);
            for (var i = 0; i < steps; i++)
            {
                var k = (i + 1) / 2 * (i % 2 == 0 ? -1 : 1);
                var yaw = Shot.Wrap(MathF.Tau * k / steps);
                var distance = ShotFraming.DistanceToHold(must, middle, yaw, pitch, lens);
                if (distance > t.BeatDistance)
                    continue;
                if (ShotJudge.Serves(new Shot(middle, yaw, pitch, MathF.Max(distance, t.MinDistance)), must, Seen()))
                    return true;
            }
        }
        return false;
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

    /// <summary>
    /// The beats' question (<see cref="ShotJudge"/>): every subject on the screen, the eye on the field and above the ground, each seen
    /// past the arena's collision (the beats' own sight sees past bodies).
    /// </summary>
    private SightQuestion Seen() => new() { Lens = Tuning.Lens, Sight = _finder.Sight, Field = _finder };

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
