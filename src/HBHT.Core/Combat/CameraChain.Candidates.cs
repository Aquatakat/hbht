using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

// The chain's candidates (section 9): each moment's group of takes made, judged cheaply, widened and thinned.
public static partial class CameraChain
{
    /// <summary>Pairs of candidates compared by reference.</summary>
    private sealed class ReferenceEqualityComparer2 : IEqualityComparer<(Candidate, Candidate)>
    {
        public static readonly ReferenceEqualityComparer2 Instance = new();

        public bool Equals((Candidate, Candidate) x, (Candidate, Candidate) y) => ReferenceEquals(x.Item1, y.Item1) && ReferenceEquals(x.Item2, y.Item2);

        public int GetHashCode((Candidate, Candidate) x) => HashCode.Combine(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(x.Item1),
            System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(x.Item2));
    }

    private sealed class Candidate(CameraTake take, CameraJudgement cheap, ChainEnd entry, ChainEnd exit, IReadOnlyList<CameraInstant>? windUps = null,
        IReadOnlyList<CameraSubjects>? setsOff = null)
    {
        /// <summary>Drawn one after another, its group's walkers setting off within its span, in tick order (<see cref="LateSetOff"/>).</summary>
        public IReadOnlyList<CameraSubjects> SetsOff { get; } = setsOff ?? [];

        /// <summary>Its group's instants that judge an attacker (rule 12), in tick order.</summary>
        public IReadOnlyList<CameraInstant> WindUps { get; } = windUps ?? [];

        /// <summary>Rule 12's cost at an instant from its own pose (<see cref="Own"/>), and from its pose running as it's left for another
        /// group's (<see cref="AsLeft"/>), each judged once.</summary>
        public Dictionary<CameraInstant, float> Own => _own ??= new(ReferenceEqualityComparer.Instance);

        public Dictionary<CameraInstant, float> AsLeft => _asLeft ??= new(ReferenceEqualityComparer.Instance);

        private Dictionary<CameraInstant, float>? _own, _asLeft;

        /// <summary><see cref="Own"/> for a judgement to fill, where its group has an instant judging an attacker; else null, as it would
        /// stay empty, and none is made.</summary>
        public Dictionary<CameraInstant, float>? OwnToFill => WindUps.Count > 0 ? Own : null;

        public CameraTake Take { get; } = take;

        /// <summary><see cref="CameraTake.Running"/> as a delegate, made once for every transition priced from or into it.</summary>
        public Func<int, Shot> Running => _running ??= Take.Running;

        private Func<int, Shot>? _running;

        public CameraJudgement Judgement { get; set; } = cheap;
        public float Cost { get; set; } = cheap.Cost;
        public bool Judged { get; set; }
        public bool Dead { get; set; }
        public ChainEnd Entry { get; } = entry;
        public ChainEnd Exit { get; } = exit;

        /// <summary>Its place in its group's candidates sorted by cheap cost, and its thinning bins: reached at, left at, by pitch.</summary>
        public int Seq, Entering, Leaving, Pitch;
    }

    private sealed class Group
    {
        public int First, Last, Start, End, Ready, Due, Made;
        public CameraMoment Moment = null!;
        public IReadOnlyList<CameraInstant> Instants = [];
        public List<Candidate> Candidates = [], All = [];
        public IReadOnlyList<HeldBody> AtNow = [], AtDue = [], AtReady = [];
        public IReadOnlyList<CameraInstant> WindUps = [];
        public IReadOnlyList<CameraSubjects> SetsOff = [];
        public int? Otherwise;
        public bool Lull;

        /// <summary>The last drawn tick its strikes' outcome holds need, and its first strike's; null, no strikes.</summary>
        public int? Holds, Strike;

        /// <summary>Drawn one after another, who walks at a tick (<see cref="ChainEnd.Walker"/>); else null.</summary>
        public Func<int, (Vector3 At, Vector3 Velocity, float Radius)?>? Walker;

        /// <summary>The takes outside the near window (<see cref="CameraTuning.TakeNear"/>), made into candidates only if it widens.</summary>
        public List<CameraTake> Wide = [];
    }

    /// <summary>
    /// A group of moments <paramref name="first"/> to <paramref name="last"/> as one take: its span (slice 3's for a moment alone, from
    /// the later of its first's start and now to its last's end, at least <see cref="CameraTuning.TakeLeast"/>), the tick it may be left
    /// (its last strike's hold ending; with none, its end) and the one it's due by (its first strike less
    /// <see cref="CameraTuning.ChainLead"/>; with none, a lull's end or a walk's subject tick less it; sooner for an approach, by the start
    /// of its walk's last <see cref="CameraTuning.TakeWalkWindow"/> ticks; never before now), and its
    /// candidates through the cheap tests, the eye and pitch at those two ticks too, thinned; the group lands in <paramref name="into"/>.
    /// Only the takes from base poses near <paramref name="present"/>'s yaw are made into candidates (<see cref="CameraTuning.TakeNear"/>);
    /// the rest wait in the group's <see cref="Group.Wide"/> for <see cref="Widen"/>. Returns how many takes were judged cheaply.
    /// </summary>
    private static int Making(IReadOnlyList<CameraMoment> moments, int first, int last, int now, Shot? present, CameraDice dice,
        CameraField field, List<Group> into)
    {
        var t = field.Arena.Tuning;
        var ms = moments.Skip(first).Take(last - first + 1).ToList();
        var m = CameraTakes.Join(ms);
        // From a free start (the battle's own first plan, section 10) the first take is drawn from now, so its span begins now: the
        // ticks before its moment (the intro's) are judged as part of it, not run back from it unjudged.
        var start = present is null && first == 0 ? now : Math.Max(ms[0].Start, now);
        var end = Math.Max(ms[^1].End, start + t.TakeLeast);
        var ready = m.Strikes.Count > 0 ? m.Strikes.Max(s => s.HoldEnd) : ms[^1].End;
        int due;
        if (m.Strikes.Count > 0)
            due = m.Strikes.Min(s => s.Tick) - t.ChainLead;
        else if (ms[0].Lull)
            due = ms[0].End - t.ChainLead;
        else
            due = (ms[0].Subjects.Count > 0 ? ms[0].Subjects.Max(s => s.Tick) : ms[0].End) - t.ChainLead;
        // An approach is due by the start of its walk's last TakeWalkWindow ticks, which the scorer judges against the take's pose.
        // where the window hasn't begun as the plan is made; where the transition can't get there by then, the strike's stands (Otherwise).
        due = Math.Max(due, now);
        int? otherwise = null;
        // Drawn one after another (rule 22), a take is due as its first action begins drawing (its arc's start: a walk's first
        // step or the wind-up's), the actor watched from its beginning; where the transition can't get there by then, the strike's
        // lead stands, as an approach's does. An action already begun (a sequence's first) keeps the strike's. A walk with no strike is
        // due so too (rule 23): its first step.
        if (field.Arena.OneAfterAnother && (m.Strikes.Count > 0 || m.Approach.Count > 0 && !ms[0].Lull) && ms[0].Start > now && ms[0].Start < due)
            (otherwise, due) = (due, ms[0].Start);
        foreach (var w in m.Approach)
        {
            var window = Math.Max(w.Start, w.End - t.TakeWalkWindow);
            if (w.End > start && window > now && window < due)
                (otherwise, due) = (otherwise ?? due, window);
        }
        ready = Math.Max(ready, due);
        var g = new Group { First = first, Last = last, Moment = m, Start = start, End = end, Ready = ready, Due = due, Otherwise = otherwise, Lull = ms[0].Lull };
        if (m.Strikes.Count > 0)
            (g.Holds, g.Strike) = (m.Strikes.Max(s => s.HoldEnd), m.Strikes.Min(s => s.Tick));
        if (field.Arena.OneAfterAnother && m.Approach.Count > 0)
            g.Walker = WalkerAt;
        if (field.Arena.OneAfterAnother)
            g.SetsOff = [.. m.Subjects.Where(s => s.SetsOff && s.Tick >= start && s.Tick <= end).OrderBy(s => s.Tick)];
        g.Instants = CameraTakes.Instants(m, start, end, field);
        g.WindUps = g.Instants.Where(x => x.Attackers is { Count: > 0 }).ToList();
        var bodies = m.Subjects.SelectMany(s => s.Bodies).Select(b => b.Body).Distinct().ToList();
        (g.AtNow, g.AtDue, g.AtReady) = (HeldAt(now), HeldAt(due), HeldAt(ready));
        var near = first == 0 ? t.TakeNear : t.TakeNearLater;
        // Rule 25, under both turn settings: a first group holding a result with no line seen from past the face's band has the poses
        // round toward the struck's front made too, as far as a later group's: the even yaws are 30 degrees apart, so a window cut at
        // the band's edge would hold the grid's nearest yaw short of it, and TakeNearLater is the turn a later take is trusted with.
        if (first == 0 && near < t.TakeNearLater && present is { } seen && FacedAway(seen))
            near = t.TakeNearLater;
        var bases = CameraTakes.BasePoses(m, start, present, dice, field, whole: ms.Count > 1, near: present is null ? 180 : near);
        var takes = CameraTakes.Moves(bases, m, start, end, field);
        if (near < 180 && present is { } p)
        {
            var within = near * Deg + 1e-4f;
            g.Wide = [.. takes.Where(k => MathF.Abs(Shot.Wrap(k.From.Yaw - p.Yaw)) > within)];
            takes = [.. takes.Where(k => MathF.Abs(Shot.Wrap(k.From.Yaw - p.Yaw)) <= within)];
        }
        var cheap = Candidates(g, takes, present, field);
        into.Add(g);
        return cheap;

        // A strike of the group the face is asked of (CameraStrike.Faced) whose struck, as it lands, faces away from the eye of the pose the plan starts from by
        // more than the face's band.
        bool FacedAway(Shot from)
        {
            if (t.TakeFace <= 0)
                return false;
            foreach (var s in m.Strikes)
            {
                if (!s.Faced || s.TargetAt is not { } at || s.Tick < start
                    || field.Facing?.Invoke(s.Target, s.Tick) is not { } facing || facing.LengthSquared() <= 1e-6f)
                    continue;
                var bearing = new Vector2(from.Eye.X - at.X, from.Eye.Z - at.Z);
                if (bearing.LengthSquared() <= 1e-6f)
                    continue;
                var off = MathF.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(bearing), Vector2.Normalize(facing)), -1, 1)) * 180 / MathF.PI;
                if (off > t.TakeFaceBand)
                    return true;
            }
            return false;
        }

        // The longest walk not yet ended at a drawn tick, its walker where it's drawn then and how fast it goes, level; one not yet begun
        // (a take arriving as its first step is taken) where and how it sets off.
        (Vector3 At, Vector3 Velocity, float Radius)? WalkerAt(int tick)
        {
            ScheduledWalk? walk = null;
            foreach (var w in m.Approach)
            {
                if (tick < w.End && (walk is null || w.Length > walk.Length))
                    walk = w;
            }
            if (walk is null)
                return null;
            var on = Math.Max(tick, walk.Start);
            if (field.Place(walk.Body, on) is not { } at || field.Place(walk.Body, on + 1) is not { } next)
                return null;
            return (at, new Vector3(next.X - at.X, 0, next.Z - at.Z) * 60, walk.Body.Body.ScaledRadius);
        }

        List<HeldBody> HeldAt(int tick)
        {
            var list = new List<HeldBody>();
            foreach (var b in bodies)
            {
                if (field.Place(b, tick) is { } at)
                    list.Add(new HeldBody(b, at, b.Body.ScaledRadius));
            }
            return list;
        }
    }

    /// <summary>
    /// <paramref name="takes"/> judged cheaply, the eye and pitch at the group's due and ready ticks too, those allowed added to its
    /// candidates after those it has, and the group thinned. Returns how many were judged.
    /// </summary>
    private static int Candidates(Group g, IReadOnlyList<CameraTake> takes, Shot? present, CameraField field)
    {
        var t = field.Arena.Tuning;
        var none = new CameraInstant(0, [], [], []);
        var added = new List<Candidate>();
        foreach (var take in takes)
        {
            var j = CameraTakes.Judge(take, g.Moment, g.Instants, field, sight: false);
            if (!j.Allowed)
                continue;
            var entry = take.Running(g.Due);
            var exit = take.Running(g.Ready);
            if (!Bare(entry) || !Bare(exit))
                continue;
            added.Add(new Candidate(take, j, new ChainEnd(entry, g.Due, take.Move, g.AtDue, g.Lull, g.Otherwise) { Strike = g.Strike, Walker = g.Walker },
                new ChainEnd(exit, g.Ready, take.Move, g.AtReady) { Holds = g.Holds }, g.WindUps, g.SetsOff));
        }
        added.Sort((x, y) => x.Cost.CompareTo(y.Cost));
        var had = g.All.Count;
        for (var i = 0; i < added.Count; i++)
        {
            var c = added[i];
            (c.Seq, c.Pitch) = (had + i, (int)MathF.Round(c.Take.From.Pitch / Deg));
            (c.Entering, c.Leaving) = (Bin(c.Entry.Pose.Yaw, t), Bin(c.Exit.Pose.Yaw, t));
        }
        g.All = [.. g.All, .. added];
        g.Made += takes.Count;
        g.Candidates = Thin(g.All, present, t);
        return takes.Count;

        // The eye and the pitch alone allow a pose (the scorer at an instant with nothing in it), judged into the arena's own list.
        bool Bare(Shot pose)
        {
            var spare = field.Arena.Scratch.Instant;
            spare.Clear();
            return CameraScorer.Judge(pose, none, field.Arena, false, spare) is null;
        }
    }

    /// <summary>
    /// Whether a group's near candidates will do (section 9's widening): one of them alive sees, at each strike, its target (a refusal
    /// otherwise) and its attacker. A group with none alive won't.
    /// </summary>
    private static bool Shows(Group g, CameraArena arena)
    {
        foreach (var c in g.Candidates)
        {
            if (!c.Judged || c.Dead)
                continue;
            var all = true;
            foreach (var i in g.WindUps)
            {
                if (i.Beats.Count > 0 && CameraScorer.Attackers(c.Take.At(i.Tick), i, arena).Unseen > 0)
                {
                    all = false;
                    break;
                }
            }
            if (all)
                return true;
        }
        return false;
    }

    /// <summary>The rest of a group's grid, its <see cref="Group.Wide"/>, made into candidates. Returns how many were judged cheaply.</summary>
    private static int Widen(Group g, Shot? present, CameraField field)
    {
        var wide = g.Wide;
        g.Wide = [];
        return Candidates(g, wide, present, field);
    }

    /// <summary>
    /// The candidates kept for the path from <paramref name="all"/>, in order of their cost now (cheap, or full once judged), the dead
    /// left out: the cheapest <see cref="CameraTuning.ChainKeepBest"/>, every one from <paramref name="present"/>, and the cheapest
    /// <see cref="CameraTuning.ChainBinKeep"/> in each bin of <see cref="CameraTuning.ChainBin"/> degrees of yaw and each pitch, by the
    /// yaw it's reached at and by the yaw it's left at.
    /// </summary>
    private static List<Candidate> Thin(List<Candidate> all, Shot? present, CameraTuning t)
    {
        var live = new List<Candidate>(all.Count);
        foreach (var c in all)
        {
            if (!c.Dead)
                live.Add(c);
        }
        live.Sort((x, y) => x.Cost != y.Cost ? x.Cost.CompareTo(y.Cost) : x.Seq.CompareTo(y.Seq));
        var keep = new List<Candidate>();
        var bins = new Dictionary<long, int>();
        for (var i = 0; i < live.Count; i++)
        {
            var c = live[i];
            var yes = i < t.ChainKeepBest;
            if (present is { } p && c.Take.From.Yaw == p.Yaw && c.Take.From.Pitch == p.Pitch)
                yes = true;
            yes |= Room(Key(0, c.Entering, c.Pitch));
            yes |= Room(Key(1, c.Leaving, c.Pitch));
            if (yes)
                keep.Add(c);
        }
        return keep;

        static long Key(int side, int bin, int pitch) => ((long)side << 62) | ((long)(uint)bin << 32) | (uint)pitch;

        bool Room(long key)
        {
            var had = bins.GetValueOrDefault(key);
            bins[key] = had + 1;
            return had < t.ChainBinKeep;
        }
    }

    private static int Bin(float yaw, CameraTuning t) => (int)MathF.Floor((Shot.Wrap(yaw) / Deg + 180) / MathF.Max(1, t.ChainBin));
}
