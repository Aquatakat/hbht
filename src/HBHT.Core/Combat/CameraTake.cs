using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>A take's kind of slow move and its direction (docs/battle-camera-design.md, section 7).</summary>
public enum TakeMove
{
    OrbitLeft,
    OrbitRight,

    /// <summary>Distance down, with a slight turn, the turn's way.</summary>
    PushInLeft,
    PushInRight,

    /// <summary>Distance up, with a slight turn, the turn's way.</summary>
    PullOutLeft,
    PullOutRight,

    /// <summary>The aim moves with a walker; the yaw turns slightly, the turn's way.</summary>
    TruckLeft,
    TruckRight,

    /// <summary>
    /// From the two ends of a walker's strike framed where they stand as the take begins to them framed at the strike: the aim and the
    /// distance arrive as the walk ends; the yaw turns slightly, the turn's way, the whole take.
    /// </summary>
    CloseInLeft,
    CloseInRight,
}

/// <summary>
/// A candidate take: a move from a start pose to an end pose over drawn ticks <see cref="Start"/> to <see cref="End"/>, each of aim, yaw
/// and distance going at an even rate the whole take, so it never ends in a rest. <see cref="Turn"/> is the yaw's change, radians, which
/// <see cref="To"/>'s yaw is <see cref="From"/>'s plus, unwrapped. Where <see cref="By"/> is given (a walk's end), the aim and the
/// distance arrive by it and hold after, while the yaw turns on to <see cref="End"/>.
/// </summary>
public sealed record CameraTake(TakeMove Move, Shot From, Shot To, int Start, int End, float Turn, int? By = null)
{
    /// <summary>The pose on drawn tick <paramref name="tick"/>, held at the ends outside the take.</summary>
    public Shot At(int tick)
    {
        var f = End <= Start ? 0 : Math.Clamp((tick - Start) / (float)(End - Start), 0, 1);
        var fd = By is { } by && by > Start ? Math.Clamp((tick - Start) / (float)(by - Start), 0, 1) : f;
        return new Shot(AimAt(tick), From.Yaw + Turn * f, From.Pitch + (To.Pitch - From.Pitch) * f,
            From.Distance + (To.Distance - From.Distance) * fd);
    }

    /// <summary>
    /// The pose on drawn tick <paramref name="tick"/> with the move running on past its ends at the same rates (section 10's "a take
    /// that runs long"), as a take in a chain is held from when the camera arrives to when it leaves. The aim still stops at its end
    /// (<see cref="By"/>, where given), and the distance runs on at most half its change again either way, but never past
    /// <see cref="By"/> (rule 9: a close-in doesn't pass its end framing).
    /// </summary>
    public Shot Running(int tick)
    {
        var f = End <= Start ? 0 : (tick - Start) / (float)(End - Start);
        var span = Math.Max(1, End - Start) / 60f;
        // Where the pitch and the distance start and stop moving, they ease in and out within the watch's limits, so the pose drawn
        // riding the take never jolts (section 10: what's drawn is the plan).
        var l = PathLimits.Default;
        var dp = To.Pitch - From.Pitch;
        var dd = To.Distance - From.Distance;
        var (fz, hi, spanZ) = By is { } by && by > Start ? ((tick - Start) / (float)(by - Start), 1f, (by - Start) / 60f) : (f, 1.5f, span);
        var fd = Soft(fz, -0.5f, hi, MathF.Abs(dd) / (spanZ * spanZ * 2 * l.Zoom * MathF.Max(MathF.Min(From.Distance, To.Distance), 0.5f)));
        return new Shot(AimAt(tick, true), From.Yaw + Turn * f, From.Pitch + dp * Soft(f, 0, 1, MathF.Abs(dp) / (span * span * 2 * l.Pitch)),
            From.Distance + dd * fd);
    }

    /// <summary>
    /// <paramref name="f"/> held within <paramref name="lo"/> to <paramref name="hi"/>, easing onto each bound over <paramref name="w"/>
    /// either side of it (a constant slowing, <c>1/(2w)</c> in <paramref name="f"/>'s units), so a move stops and starts without a jolt.
    /// </summary>
    internal static float Soft(float f, float lo, float hi, float w)
    {
        w = MathF.Min(w, (hi - lo) / 2);
        if (w <= 1e-6f)
            return Math.Clamp(f, lo, hi);
        if (f >= hi + w)
            return hi;
        if (f > hi - w)
            return f - (f - hi + w) * (f - hi + w) / (4 * w);
        if (f <= lo - w)
            return lo;
        if (f < lo + w)
            return f + (lo + w - f) * (lo + w - f) / (4 * w);
        return f;
    }

    // The aim moves from From's to To's over the take, a truck's by By (its walk's end), and holds after; riding, it eases in and out.
    private System.Numerics.Vector3 AimAt(int tick, bool soft = false)
    {
        var by = By ?? End;
        if (by <= Start)
            return To.Aim;
        var raw = (tick - Start) / (float)(by - Start);
        var span = (by - Start) / 60f;
        var f = soft ? Soft(raw, 0, 1, Vector3.Distance(From.Aim, To.Aim) / (span * span * 2 * PathLimits.Default.Aim)) : Math.Clamp(raw, 0, 1);
        return Vector3.Lerp(From.Aim, To.Aim, f);
    }

    /// <summary>Whether it moves at all (rule 4).</summary>
    public bool Moves => MathF.Abs(Turn) > 1e-5f || MathF.Abs(To.Distance - From.Distance) > 1e-4f || Vector3.DistanceSquared(From.Aim, To.Aim) > 1e-8f
        || MathF.Abs(To.Pitch - From.Pitch) > 1e-5f;
}

/// <summary>A candidate take judged: allowed or why not, its cost by term, and whether its sight lines were asked (<see cref="Seen"/>).</summary>
public sealed record CameraCandidate(CameraTake Take, CameraJudgement Judgement, bool Seen)
{
    public bool Allowed => Judgement.Allowed;

    public float Cost => Judgement.Cost;
}

/// <summary>
/// The candidates for one moment and the best of them (<see cref="CameraTakes.Choose"/>), with the work spent.
/// </summary>
/// <param name="Candidates">How many takes were made.</param>
/// <param name="Cheap">How many passed the cheap tests (the eye, the pitch, the targets in frame).</param>
/// <param name="Judged">How many had their sight lines asked.</param>
/// <param name="Allowed">How many of those judged are allowed; with every candidate judged, how many are allowed in all.</param>
/// <param name="SightTests">The sight tests spent.</param>
/// <param name="Refused">The candidates refused, by the test that refused them.</param>
public sealed record CameraChoice(CameraCandidate? Best, int Start, int End, int Candidates, int Cheap, int Judged, int Allowed, int SightTests,
    IReadOnlyDictionary<CameraRefusal, int> Refused);

/// <summary>What candidates are made and judged with: the arena, where bodies are drawn, which bodies there are.</summary>
public sealed record CameraField(CameraArena Arena, BodyPlace Place, IEnumerable<Combatant> Bodies)
{
    /// <summary>Every body on the field at a drawn tick, where it's drawn then.</summary>
    public IReadOnlyList<CameraBody> BodiesAt(int tick)
    {
        var list = new List<CameraBody>();
        foreach (var c in Bodies)
        {
            if (Place(c, tick) is { } at)
                list.Add(new CameraBody(c, at, c.Body.ScaledRadius));
        }
        return list;
    }
}

/// <summary>
/// The planner's own dice (SplitMix64), seeded from the battle's seed and the index of the sequence's first action: never the battle's,
/// so the rules play the same whether or not a camera watches, and a replay makes the same choices.
/// </summary>
public sealed class CameraDice(ulong seed)
{
    private ulong _state = seed;
    private readonly ulong _seed = seed;

    /// <summary>Dice of their own for the <paramref name="n"/>th of something (a chain's group of moments), from the same seed.</summary>
    public CameraDice Fork(int n) => n == 0 ? new(_seed) : new(_seed ^ ((ulong)n * 0xD1B54A32D192ED03));

    /// <summary>The driver's (<see cref="CameraDriver.SeedOf"/>): a battle's cosmetic seed and its sequence's first action.</summary>
    public static CameraDice For(ulong battleSeed, int firstAction) => new(battleSeed ^ ((ulong)(uint)firstAction * 0xD1B54A32D192ED03) ^ 0x9E3779B97F4A7C15);

    public static CameraDice For(int battleSeed, int firstAction) => new(((ulong)(uint)battleSeed << 32) ^ (uint)firstAction ^ 0x9E3779B97F4A7C15);

    /// <summary>A number from 0 up to 1.</summary>
    public float Next()
    {
        var z = _state += 0x9E3779B97F4A7C15;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
        z ^= z >> 31;
        return (z >> 40) / (float)(1 << 24);
    }
}

/// <summary>Candidate takes for one moment (docs/battle-camera-design.md, section 7), and the best of them by the scorer.</summary>
public static class CameraTakes
{
    private const float Deg = MathF.PI / 180;

    /// <summary>
    /// The take's span for a moment alone: from the later of its start and <paramref name="now"/> to its end, and at least
    /// <see cref="CameraTuning.TakeLeast"/> ticks long: the turn's opening is a lower bound, and the take runs on.
    /// </summary>
    public static (int Start, int End) Span(CameraMoment m, int now, CameraTuning t)
    {
        var start = Math.Max(m.Start, now);
        return (start, Math.Max(m.End, start + t.TakeLeast));
    }

    /// <summary>
    /// The base poses for a moment's take (section 7): <see cref="CameraTuning.TakeYaws"/> evenly spaced yaws, the two side-on to the
    /// first strike's source-target line and the two along it, <paramref name="present"/>'s and <paramref name="rest"/>'s yaws, each at
    /// <see cref="CameraTuning.TakePitches"/>; and <see cref="CameraTuning.TakeRandom"/> random yaws each at a random pitch. Each is aimed
    /// at the weighted middle of the subjects at the take's first subject tick, at the nearest distance that fits every subject at every
    /// subject tick (at least <see cref="CameraTuning.StopLeast"/>) and <see cref="CameraTuning.TakeWider"/> times it. And
    /// <paramref name="present"/> itself.
    /// </summary>
    /// <param name="whole">
    /// Aim at the weighted middle of the subjects at every subject tick from <paramref name="start"/> on, not only the first's: a take
    /// over several moments (<see cref="Join"/>).
    /// </param>
    public static IReadOnlyList<Shot> BasePoses(CameraMoment m, int start, Shot? present, Shot? rest, CameraDice dice, CameraField field, bool whole = false)
    {
        var t = field.Arena.Tuning;
        var lens = field.Arena.Lens;
        var groups = SubjectTicks(m, start);
        var aim = Middle(whole ? [.. groups.SelectMany(g => g.Bodies)] : groups.Count > 0 ? groups[0].Bodies : []);
        var spheres = groups.Select(g => g.Bodies.Select(b => new ShotSubject(b.At, b.Body.Body.ScaledRadius, b.Weight)).ToList()).ToList();
        var poses = new List<Shot>();
        if (present is { } p)
            poses.Add(p);
        if (aim is not { } a)
            return poses;

        var yaws = new List<float>();
        for (var i = 0; i < t.TakeYaws; i++)
            yaws.Add(i * MathF.Tau / t.TakeYaws);
        if (m.Strikes.FirstOrDefault(s => s.Tick >= start && s.Source is not null && s.Source != s.Target && s.SourceAt is not null && s.TargetAt is not null)
            is { } strike)
        {
            var line = strike.SourceAt!.Value - strike.TargetAt!.Value;
            if (line.X * line.X + line.Z * line.Z > 1e-6f)
            {
                // The eye toward the source from the target looks along the line with the source behind; the opposite way; and side-on.
                var along = MathF.Atan2(-line.X, -line.Z);
                yaws.AddRange([along, along + MathF.PI, along + MathF.PI / 2, along - MathF.PI / 2]);
            }
        }
        if (present is { } pr)
            yaws.Add(pr.Yaw);
        if (rest is { } re)
            yaws.Add(re.Yaw);
        foreach (var yaw in yaws)
        {
            foreach (var pitch in t.TakePitches)
                AddAt(yaw, pitch * Deg);
        }
        for (var i = 0; i < t.TakeRandom; i++)
        {
            var yaw = dice.Next() * MathF.Tau;
            var pitch = (t.TakeRandomLow + dice.Next() * (t.TakeRandomHigh - t.TakeRandomLow)) * Deg;
            AddAt(yaw, pitch);
        }
        return poses;

        void AddAt(float yaw, float pitch)
        {
            var d = t.StopLeast;
            foreach (var s in spheres)
                d = MathF.Max(d, ShotFraming.DistanceToHold(s, a, yaw, pitch, lens));
            poses.Add(new Shot(a, yaw, pitch, d));
            poses.Add(new Shot(a, yaw, pitch, d * t.TakeWider));
        }
    }

    /// <summary>
    /// Every move from each base pose over the span: orbits either way at <see cref="CameraTuning.WatchTurn"/> degrees a second scaled by
    /// distance (<see cref="CameraTuning.WatchOrbitAt"/>, <see cref="CameraTuning.WatchOrbitScaleLeast"/>); pushes in and pulls out at
    /// <see cref="CameraTuning.WatchPushRate"/> of the distance a second, at most <see cref="CameraTuning.WatchPushDeep"/> in all, spread
    /// over the whole take, turning <see cref="CameraTuning.WatchPushTurn"/> a second either way; and with a walk in the span, trucks with
    /// its walker turning <see cref="CameraTuning.WatchPanTurn"/> a second either way. Each turn is capped to
    /// <see cref="CameraTuning.TakeSweepMost"/> in all, its rate lowered to fit but not below <see cref="CameraTuning.TakeRateLeast"/>.
    /// A move that doesn't move isn't made.
    /// </summary>
    public static IReadOnlyList<CameraTake> Moves(IReadOnlyList<Shot> bases, CameraMoment m, int start, int end, CameraField field)
    {
        var t = field.Arena.Tuning;
        var takes = new List<CameraTake>();
        if (end <= start)
            return takes;
        var seconds = (end - start) / 60f;
        // The longest walk in the span, for a truck: its aim ends on the base aim as the walk ends (or the span does), and starts back
        // along the walk by the lesser of TakeTruckBack of the walk still to go and TakeTruckBackMost.
        (Vector3 Back, int By)? truck = null;
        if (m.Approach.Where(w => w.End > start && w.Start < end).OrderByDescending(w => w.Length).FirstOrDefault() is { } walk)
        {
            var (a, b) = (Math.Max(start, walk.Start), Math.Min(end, walk.End));
            if (field.Place(walk.Body, a) is { } from && field.Place(walk.Body, b) is { } to)
            {
                var d = new Vector3(to.X - from.X, 0, to.Z - from.Z);
                var length = d.Length();
                if (length > 1e-3f)
                    truck = (d / length * MathF.Min(t.TakeTruckBack * length, t.TakeTruckBackMost), b);
            }
        }
        var close = CloseIn(m, start, end, field);
        foreach (var p in bases)
        {
            var scale = Math.Clamp(p.Distance / t.WatchOrbitAt, t.WatchOrbitScaleLeast, t.WatchOrbitScaleMost);
            var orbit = Sweep(t.WatchTurn * scale);
            var turn = Sweep(t.WatchPushTurn);
            var push = MathF.Min(t.WatchPushRate * seconds, t.WatchPushDeep);
            Add(TakeMove.OrbitLeft, p, orbit, 1, null);
            Add(TakeMove.OrbitRight, p, -orbit, 1, null);
            Add(TakeMove.PushInLeft, p, turn, 1 - push, null);
            Add(TakeMove.PushInRight, p, -turn, 1 - push, null);
            Add(TakeMove.PullOutLeft, p, turn, 1 + push, null);
            Add(TakeMove.PullOutRight, p, -turn, 1 + push, null);
            if (truck is { } k)
            {
                var pan = Sweep(t.WatchPanTurn);
                var back = p with { Aim = p.Aim - k.Back };
                Add(TakeMove.TruckLeft, back, pan, 1, k.Back, k.By);
                Add(TakeMove.TruckRight, back, -pan, 1, k.Back, k.By);
            }
            if (close is { } c)
            {
                // The base pose is the end framing; the start framing looks the same way at the same pitch, aimed at the two where they
                // stand as the take begins, as much wider than the nearest that holds them as the base pose is than its own.
                var lens = field.Arena.Lens;
                var held = t.StopLeast;
                foreach (var g in c.Groups)
                    held = MathF.Max(held, ShotFraming.DistanceToHold(g, p.Aim, p.Yaw, p.Pitch, lens));
                var wider = MathF.Max(1, p.Distance / held);
                var from = new Shot(c.Aim, p.Yaw, p.Pitch, MathF.Max(t.StopLeast, ShotFraming.DistanceToHold(c.Bodies, c.Aim, p.Yaw, p.Pitch, lens) * wider));
                var pan = Sweep(t.WatchPanTurn);
                AddBetween(TakeMove.CloseInLeft, from, p, pan, c.By);
                AddBetween(TakeMove.CloseInRight, from, p, -pan, c.By);
            }
        }
        return takes;

        void AddBetween(TakeMove move, Shot from, Shot to, float turn, int by)
        {
            var take = new CameraTake(move, from, to with { Yaw = from.Yaw + turn }, start, end, turn, by);
            if (take.Moves)
                takes.Add(take);
        }

        // A turn at a rate, degrees a second, over the span, capped in all: radians.
        float Sweep(float rate)
        {
            var all = rate * seconds;
            if (all > t.TakeSweepMost)
                all = MathF.Max(t.TakeSweepMost, t.TakeRateLeast * seconds);
            return MathF.Min(all, rate * seconds) * Deg;
        }

        void Add(TakeMove move, Shot from, float turn, float distance, Vector3? aim, int? by = null)
        {
            var to = new Shot(from.Aim + (aim ?? Vector3.Zero), from.Yaw + turn, from.Pitch, from.Distance * distance);
            var take = new CameraTake(move, from, to, start, end, turn, by);
            if (take.Moves)
                takes.Add(take);
        }
    }

    /// <summary>
    /// The drawn ticks a take is judged at, with what is judged then: its start, each strike tick in its span and each subject tick of a
    /// moment with no strikes, and its end.
    /// </summary>
    public static IReadOnlyList<CameraInstant> Instants(CameraMoment m, int start, int end, CameraField field)
    {
        var ticks = new SortedSet<int> { start, end };
        foreach (var s in m.Subjects.Where(s => s.Tick >= start && s.Tick <= end))
            ticks.Add(s.Tick);
        // Rule 12: each strike's source through its wind-up, from when the camera is due in the take (ChainLead before the strike) to the
        // blow, at TakeWindUp ticks evenly spread and the strike's own; those before the span are past, and the rest share the cost.
        var t = field.Arena.Tuning;
        var attackers = new Dictionary<int, List<CameraAttacker>>();
        foreach (var s in m.Strikes.Where(s => t.TakeAttackerUnseen > 0 && s.Tick >= start && s.Tick <= end && s.Source is { } src && src != s.Target && s.TargetAt is not null))
        {
            var samples = new List<int> { s.Tick };
            for (var k = 1; k <= t.TakeWindUp; k++)
            {
                var tick = s.Tick - (int)MathF.Round(t.ChainLead * k / (float)t.TakeWindUp);
                if (tick >= start && !samples.Contains(tick))
                    samples.Add(tick);
            }
            foreach (var tick in samples)
            {
                var place = (tick == s.Tick ? s.SourceAt : null) ?? field.Place(s.Source!, tick) ?? s.SourceAt;
                if (place is not { } at)
                    continue;
                ticks.Add(tick);
                (attackers.TryGetValue(tick, out var l) ? l : attackers[tick] = []).Add(new CameraAttacker(s.Source!, at, 1f / samples.Count));
            }
        }
        var list = new List<CameraInstant>();
        foreach (var tick in ticks)
        {
            var beats = new List<CameraBeat>();
            foreach (var s in m.Strikes.Where(s => s.Tick == tick && s.TargetAt is not null))
                beats.Add(new CameraBeat(s.Target, s.Source, m.Arcs.FirstOrDefault(a => a.Strikes.Contains(s))?.Reach ?? 0));
            var subjects = m.Subjects.FirstOrDefault(s => s.Tick == tick && s.Tick >= start)?.Bodies ?? [];
            list.Add(new CameraInstant(tick, beats, subjects, field.BodiesAt(tick), attackers.GetValueOrDefault(tick)));
        }
        return list;
    }

    /// <summary>
    /// Judges a take: at each instant, by the scorer, and its walks' last <see cref="CameraTuning.TakeWalkWindow"/> ticks for the share
    /// its walker is out of frame (<see cref="CameraTuning.TakeWalkUnseen"/>). Its cost is every judgement's terms together, those of the
    /// pose at their most (<see cref="CameraScorer.Together"/>).
    /// </summary>
    /// <param name="attackers">Where given, rule 12's cost at each instant that judges an attacker, as judged here (the chain's late
    /// arrivals take it back, <c>CameraChain.LateWindUp</c>).</param>
    public static CameraJudgement Judge(CameraTake take, CameraMoment m, IReadOnlyList<CameraInstant> instants, CameraField field, bool sight,
        Dictionary<CameraInstant, float>? attackers = null, bool refuseFirst = false)
    {
        if (!take.Moves)
            return new(CameraRefusal.NoMove, []);
        // A take its cheap judgement allowed is refused with sight only for a struck target hidden: those tested first, at every instant
        // in turn, find the refusal the whole judgement would, and spend nothing on the rest; the arena's memo answers them again after.
        if (refuseFirst && sight && field.Arena.Memo is not null && field.Arena.Tuning.SightGraded != 0)
        {
            for (var i = 0; i < instants.Count; i++)
            {
                var at = instants[i];
                if (CameraScorer.TargetRefusal(take.At(at.Tick), at, field.Arena) is { } no)
                    return new(no, []);
            }
        }
        // The arena's own lists: the take's terms, and each instant's as the scorer finds them.
        var scratch = field.Arena.Scratch;
        var (terms, one) = (scratch.Take, scratch.Instant);
        terms.Clear();
        for (var i = 0; i < instants.Count; i++)
        {
            var at = instants[i];
            one.Clear();
            if (CameraScorer.Judge(take.At(at.Tick), at, field.Arena, sight, one) is { } refused)
                return new(refused, [.. one]);
            terms.AddRange(one);
            if (attackers is not null && at.Attackers is { Count: > 0 })
            {
                // As Where(...).Sum(...) sums: in a double, in order.
                var sum = 0d;
                for (var k = 0; k < one.Count; k++)
                {
                    if (one[k].Name is CameraScorer.AttackerUnseen or CameraScorer.AttackerHidden)
                        sum += one[k].Cost;
                }
                attackers[at] = (float)sum;
            }
        }
        var t = field.Arena.Tuning;
        for (var wi = 0; wi < m.Approach.Count; wi++)
        {
            var w = m.Approach[wi];
            var (a, b) = (Math.Max(Math.Max(w.Start, w.End - t.TakeWalkWindow), take.Start), Math.Min(w.End, take.End));
            if (b < a)
                continue;
            var (outside, samples) = (0, 0);
            for (var tick = a; ; tick = Math.Min(b, tick + 6))
            {
                if (field.Place(w.Body, tick) is { } at)
                {
                    samples++;
                    if (!field.Arena.Framed(take.At(tick), new ShotSubject(at, w.Body.Body.ScaledRadius)))
                        outside++;
                }
                if (tick >= b)
                    break;
            }
            if (outside > 0)
                terms.Add(new(CameraScorer.WalkerUnseen, t.TakeWalkUnseen * outside / samples));
        }
        return new(null, CameraScorer.Together(terms, scratch.Groups));
    }

    /// <summary>
    /// The best take for one moment alone, from drawn tick <paramref name="now"/>: every candidate through the cheap tests, then in order
    /// of their cheap cost through the sight lines, stopping once a cheap cost can't beat the best found (unless
    /// <paramref name="exhaustive"/>, which judges every one). <paramref name="present"/> is the pose the camera has now, always among the
    /// base poses; <paramref name="rest"/> the one it's coming to rest on, if it is.
    /// </summary>
    public static CameraChoice Choose(CameraMoment m, int now, Shot? present, Shot? rest, CameraDice dice, CameraField field, bool exhaustive = false)
    {
        var (start, end) = Span(m, now, field.Arena.Tuning);
        var refused = new Dictionary<CameraRefusal, int>();
        var bases = BasePoses(m, start, present, rest, dice, field);
        var takes = Moves(bases, m, start, end, field);
        if (takes.Count == 0)
        {
            refused[CameraRefusal.NoMove] = bases.Count;
            return new(null, start, end, 0, 0, 0, 0, 0, refused);
        }
        var instants = Instants(m, start, end, field);
        var tests = field.Arena.SightTests;
        var cheap = new List<(CameraTake Take, CameraJudgement J)>();
        foreach (var take in takes)
        {
            var j = Judge(take, m, instants, field, sight: false);
            if (j.Allowed)
                cheap.Add((take, j));
            else
                refused[j.Refusal!.Value] = refused.GetValueOrDefault(j.Refusal!.Value) + 1;
        }
        cheap.Sort((x, y) => x.J.Cost.CompareTo(y.J.Cost));
        CameraCandidate? best = null;
        var (judged, allowed) = (0, 0);
        foreach (var (take, cj) in cheap)
        {
            if (!exhaustive && best is not null && cj.Cost >= best.Cost)
                break;
            judged++;
            var j = Judge(take, m, instants, field, sight: true);
            if (!j.Allowed)
            {
                refused[j.Refusal!.Value] = refused.GetValueOrDefault(j.Refusal!.Value) + 1;
                continue;
            }
            allowed++;
            if (best is null || j.Cost < best.Cost)
                best = new CameraCandidate(take, j, true);
        }
        return new(best, start, end, takes.Count, cheap.Count, judged, allowed, field.Arena.SightTests - tests, refused);
    }

    /// <summary>
    /// Consecutive moments as one, for a take over them all (section 7's "a wider shot first"): one span from the first's start to the
    /// last's end, every arc, strike, walk and subject, the subjects of one tick together (each body at the most it weighed). A lull
    /// joined to a moment isn't a lull.
    /// </summary>
    public static CameraMoment Join(IReadOnlyList<CameraMoment> ms)
    {
        if (ms.Count == 1)
            return ms[0];
        var subjects = ms.SelectMany(m => m.Subjects).GroupBy(s => s.Tick).OrderBy(g => g.Key)
            .Select(g => new CameraSubjects(g.Key, [.. g.SelectMany(s => s.Bodies).GroupBy(b => b.Body).Select(b => b.MaxBy(x => x.Weight)!)]))
            .ToList();
        return new CameraMoment(ms.Min(m => m.Start), ms.Max(m => m.End), ms.Aggregate(CameraShape.None, (s, m) => s | m.Shape),
            [.. ms.SelectMany(m => m.Arcs)], [.. ms.SelectMany(m => m.Strikes).OrderBy(s => s.Tick)], [.. ms.SelectMany(m => m.Approach).OrderBy(w => w.Start)],
            subjects, ms.All(m => m.Lull));
    }

    /// <summary>
    /// A close-in's start framing (<see cref="TakeMove.CloseInLeft"/>), for a moment whose walker walks into a strike of his own from more
    /// than <see cref="CameraTuning.MomentClose"/> apart (the first such strike from <paramref name="start"/> on): the walker and whom he
    /// strikes where they stand at <paramref name="start"/>, weighted as at the strike, their weighted middle, and the tick the move
    /// arrives by, his last walk's end before the strike. Also the moment's subject groups, which a base pose holds. Null for a moment
    /// with no such walk in the span, one with another's strike left in the span (a take over several moments of different
    /// attackers), or with <see cref="CameraTuning.TakeWalkFramings"/> 0.
    /// </summary>
    private static (List<ShotSubject> Bodies, Vector3 Aim, int By, List<List<ShotSubject>> Groups)? CloseIn(CameraMoment m, int start, int end, CameraField field)
    {
        var t = field.Arena.Tuning;
        if (t.TakeWalkFramings == 0)
            return null;
        var left = m.Strikes.Where(s => s.Tick >= start).ToList();
        foreach (var s in left.Where(s => s.Source is not null && CameraMoments.Apart(s) > t.MomentClose))
        {
            // A take of one walker's approach into his own strikes: a take over others' strikes too frames them, not his walk.
            if (left.Any(x => x.Source != s.Source))
                return null;
            var walks = m.Approach.Where(w => w.Body == s.Source && w.End > start && w.End <= s.Tick && CameraMoments.OwnStrike(m.Strikes, w) == s).ToList();
            if (walks.Count == 0)
                continue;
            var by = Math.Min(end, walks.Max(w => w.End));
            if (field.Place(s.Source!, start) is not { } walker || field.Place(s.Target, start) is not { } struck)
                continue;
            List<CameraSubject> two = [new(s.Source!, walker, CameraMoments.WalkerWeight), new(s.Target, struck, CameraMoments.TargetWeight)];
            var groups = SubjectTicks(m, start).Select(g => g.Bodies.Select(b => new ShotSubject(b.At, b.Body.Body.ScaledRadius, b.Weight)).ToList()).ToList();
            return ([.. two.Select(b => new ShotSubject(b.At, b.Body.Body.ScaledRadius, b.Weight))], Middle(two)!.Value, by, groups);
        }
        return null;
    }

    /// <summary>A moment's subject groups from <paramref name="start"/> on; with none left, its last (a strike already struck, still held).</summary>
    private static List<CameraSubjects> SubjectTicks(CameraMoment m, int start)
    {
        var left = m.Subjects.Where(s => s.Tick >= start).OrderBy(s => s.Tick).ToList();
        return left.Count > 0 ? left : m.Subjects.Count > 0 ? [m.Subjects.MaxBy(s => s.Tick)!] : [];
    }

    private static Vector3? Middle(IReadOnlyList<CameraSubject> bodies)
    {
        var w = bodies.Sum(b => b.Weight);
        return w <= 0 ? null : bodies.Aggregate(Vector3.Zero, (sum, b) => sum + b.At * b.Weight) / w;
    }
}
