using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

public static partial class CameraChain
{
    /// <summary>
    /// A chain planned a bounded amount at a time (docs/battle-camera-design.md, sections 9 and 10): <see cref="Pump"/> spends up to a
    /// budget of counted work, never wall time, so a replay plans the same on any machine; <see cref="Finish"/> prices the start's
    /// transitions from the tick the plan is really left on and returns the chain.
    /// </summary>
    public static Planning Begin(IReadOnlyList<CameraMoment> moments, int now, Shot? present, CameraDice dice, CameraField field, long most = 0) =>
        new(moments, now, present, dice, field, most);

    /// <summary>
    /// The work counted is <see cref="CameraTuning.PlannerCheapWork"/> a candidate judged cheaply, <see cref="CameraTuning.PlannerSightWork"/>
    /// a sight test, <see cref="CameraTuning.PlannerPriceWork"/> a transition priced and <see cref="CameraTuning.PlannerStepWork"/> a pair
    /// the path's search looks at. The order: each group's candidates made and judged cheaply; sight up front, every candidate a group
    /// keeps judged with sight and the group thinned again where one rose or was refused, judging only those newly kept, to a fixed point;
    /// then the path found backward from the last moment, so nothing in it hangs on the start; and last, at <see cref="Finish"/>, the
    /// start's transitions. Past <c>most</c> work, no more candidates are judged and the path is found among those it has (<see cref="Capped"/>).
    /// </summary>
    public sealed class Planning
    {
        private readonly IReadOnlyList<CameraMoment> _moments;
        private readonly int _now;
        private readonly Shot? _present;
        private readonly CameraDice _dice;
        private readonly CameraField _field;
        private readonly CameraTuning _t;
        private readonly long _most;
        private readonly IEnumerator<int> _steps;
        private readonly List<Group> _groups = [];
        private readonly Dictionary<Group, float[]> _suffix = [];
        private readonly Dictionary<Group, (Group? G, int K)[]> _next = [];
        private readonly Dictionary<(Candidate, Candidate), float> _priced = new(ReferenceEqualityComparer2.Instance);
        private readonly int _tests;
        private long _total;
        private int _evaluated;

        internal Planning(IReadOnlyList<CameraMoment> moments, int now, Shot? present, CameraDice dice, CameraField field, long most)
        {
            (_moments, _now, _present, _dice, _field, _t, _most) = (moments, now, present, dice, field, field.Arena.Tuning, most);
            _tests = field.Arena.SightTests;
            _steps = Steps().GetEnumerator();
        }

        /// <summary>The work spent so far, and whether it's done (only <see cref="Finish"/> left, which prices the start).</summary>
        public long Work { get; private set; }

        public bool Done { get; private set; }

        /// <summary>Whether it reached its most work and found the path among the candidates it had.</summary>
        public bool Capped { get; private set; }

        /// <summary>The drawn tick it was begun on, which its groups' spans and dues are measured from.</summary>
        public int Now => _now;

        /// <summary>The most work one step has taken.</summary>
        public long Largest { get; private set; }

        /// <summary>
        /// Spends up to <paramref name="budget"/> work (at least one step); returns the work spent. With <paramref name="within"/>, it stops
        /// short where a step as large as the largest yet would pass the budget, and may take none.
        /// </summary>
        public long Pump(long budget, bool within = false)
        {
            long spent = 0;
            while (!Done && (within ? spent + Largest < budget : spent == 0 || spent < budget))
            {
                var t0 = CameraProfile.Now;
                var phase = _phase;
                if (!_steps.MoveNext())
                {
                    Done = true;
                    break;
                }
                spent += _steps.Current;
                Largest = Math.Max(Largest, _steps.Current);
                lock (Calibration)
                {
                    var (ms, w) = Calibration.GetValueOrDefault(phase);
                    Calibration[phase] = (ms + CameraProfile.Ms(CameraProfile.Now - t0), w + _steps.Current);
                }
            }
            Work += spent;
            return spent;
        }

        private int _phase;

        /// <summary>Wall ms and work counted by phase (0 making, 1 sight, 2 path), over every plan: for sizing the work's units only.</summary>
        public static readonly Dictionary<int, (double Ms, long Work)> Calibration = [];

        private IEnumerable<int> Steps()
        {
            var n = _moments.Count;
            var most = Math.Max(1, _t.ChainGroupMost);
            for (var i = 0; i < n; i++)
            {
                for (var len = 1; len <= most && i + len <= n; len++)
                {
                    foreach (var w in Making(_moments, i, i + len - 1, _now, _present, _dice.Fork(i * most + len - 1), _field, true, _groups, Over))
                    {
                        _total += w;
                        yield return w;
                    }
                }
            }
            // Sight up front.
            _phase = 1;
            foreach (var g in _groups)
            {
                while (!Over())
                {
                    var changed = false;
                    foreach (var c in g.Candidates)
                    {
                        if (c.Judged)
                            continue;
                        if (Over())
                            break;
                        c.Judged = true;
                        var tests = _field.Arena.SightTests;
                        var j = CameraTakes.Judge(c.Take, g.Moment, g.Instants, _field, sight: true);
                        if (!j.Allowed)
                            (c.Dead, changed) = (true, true);
                        else
                        {
                            changed |= j.Cost > c.Cost + 1e-3f;
                            (c.Judgement, c.Cost) = (j, j.Cost);
                        }
                        var w = Math.Max(1, (_field.Arena.SightTests - tests) * _t.PlannerSightWork);
                        _total += w;
                        yield return w;
                    }
                    if (!changed)
                        break;
                    var next = Thin(g.All, _present, _t);
                    if (next.SequenceEqual(g.Candidates))
                        break;
                    g.Candidates = next;
                }
            }
            // The path backward: the cheapest way on from each candidate to the last moment. Each group's candidates are kept in order of
            // that, so the search over the groups after stops at the first that can't better the least found (a transition never costs
            // less than nothing).
            _phase = 2;
            foreach (var w in Path())
                yield return w;
        }

        private readonly HashSet<(Candidate, Candidate)> _banned = new(ReferenceEqualityComparer2.Instance);
        private readonly HashSet<Candidate> _bannedFromStart = new(ReferenceEqualityComparer.Instance);

        /// <summary>The path backward, from the last moment.</summary>
        private IEnumerable<int> Path()
        {
            var n = _moments.Count;
            var byStart = Enumerable.Range(0, n).Select(j => _groups.Where(g => g.First == j).ToList()).ToList();
            var order = new Dictionary<Group, int[]>();
            for (var j = n - 1; j >= 0; j--)
            {
                foreach (var g in byStart[j])
                {
                    var cs = g.Candidates;
                    var sg = new float[cs.Count];
                    var ng = new (Group? G, int K)[cs.Count];
                    for (var k = 0; k < cs.Count; k++)
                    {
                        var c = cs[k];
                        if (c.Dead || !c.Judged && !Capped)
                        {
                            sg[k] = float.PositiveInfinity;
                            continue;
                        }
                        var (v, via, looked, priced) = (float.PositiveInfinity, ((Group?)null, -1), 0, _evaluated);
                        if (g.Last == n - 1)
                            v = 0;
                        else
                        {
                            var after = byStart[g.Last + 1];
                            var (vq, vk) = (int.MaxValue, int.MaxValue);
                            for (var qi = 0; qi < after.Count; qi++)
                            {
                                var q = after[qi];
                                var sq = _suffix[q];
                                foreach (var kq in order[q])
                                {
                                    var b = sq[kq];
                                    if (b > v || float.IsPositiveInfinity(b))
                                        break;
                                    looked++;
                                    var sum = b + Price(c, q.Candidates[kq]);
                                    if (sum < v || sum == v && (qi < vq || qi == vq && kq < vk))
                                        (v, via, vq, vk) = (sum, (q, kq), qi, kq);
                                }
                            }
                        }
                        sg[k] = v + c.Cost;
                        ng[k] = via;
                        var w = Math.Max(1, looked * _t.PlannerStepWork + (_evaluated - priced) * _t.PlannerPriceWork);
                        _total += w;
                        yield return w;
                    }
                    (_suffix[g], _next[g]) = (sg, ng);
                    var o = Enumerable.Range(0, sg.Length).ToArray();
                    Array.Sort(o, (x, y) => sg[x] != sg[y] ? sg[x].CompareTo(sg[y]) : x.CompareTo(y));
                    order[g] = o;
                }
            }
        }

        /// <summary>
        /// The cheapest candidate it made, in cost order, whose pose as it runs at <paramref name="tick"/> sees <paramref name="subject"/>,
        /// judged with sight one by one up to <paramref name="most"/> (a repair's cut lands only on a pose verified to see its strike).
        /// </summary>
        public (CameraTake? Take, int Tried) Seeing(ShotSubject subject, int tick, int most)
        {
            var tried = 0;
            foreach (var c in _groups.SelectMany(g => g.All).Where(c => !c.Dead).OrderBy(c => c.Cost))
            {
                if (tried++ >= most)
                    break;
                if (_field.Arena.Sees(c.Take.Running(tick), subject, _field.BodiesAt(tick)) is null)
                    return (c.Take, tried);
            }
            return (null, tried);
        }

        /// <summary>No more candidates judged: the path is found among those it has, at once (a repair due within the lead).</summary>
        public void Hurry() => Capped = true;

        private bool Over()
        {
            if (_most > 0 && _total >= _most)
                Capped = true;
            return Capped;
        }

        private float Price(Candidate a, Candidate b)
        {
            if (_banned.Contains((a, b)))
                return float.PositiveInfinity;
            if (!_priced.TryGetValue((a, b), out var cost))
            {
                _evaluated++;
                _priced[(a, b)] = cost = Link(a, b, _t).Cost;
            }
            return cost;
        }

        /// <summary>
        /// The chain: the rest planned at once if it isn't done, then the start's transitions priced from <paramref name="from"/> (the tick
        /// the plan is really left on), the cheapest first take with its way on chosen. Null where there are no moments.
        /// </summary>
        public CameraChainPlan? Finish(ChainStart? from, Func<CameraChainPlan, int, Shot?>? shown = null)
        {
            while (!Done)
                Pump(long.MaxValue);
            if (_moments.Count == 0)
                return null;
            // Every strike judged from the pose the assembled chain has as it falls, a blend between two takes or a take reached late
            // among them, or, given shown, from where the mover following the chain will really be then (its caps make a glide lag the
            // blend): where one is unseen, what showed it is priced out (the transition blending then, or the take) and the path
            // found again, up to PlannerPathRepairs times.
            CameraChainPlan plan;
            for (var round = 0; ; round++)
            {
                var path = Choose(from);
                plan = Assemble(path, _now, _present, from, _t, _groups.Sum(g => g.Made), _groups.Sum(g => g.Candidates.Count),
                    _field.Arena.SightTests - _tests, _evaluated, round + 1);
                if (round >= _t.PlannerPathRepairs || path.Count == 0 || Hidden(plan, shown) is not { } tick)
                    break;
                PathRepairs++;
                var i = -1;
                for (var x = 0; x < plan.Transitions.Count; x++)
                {
                    if (plan.Transitions[x].Leave <= tick)
                        i = x;
                }
                if (i < 0)
                    _bannedFromStart.Add(path[0].C);
                else if (!plan.Transitions[i].Cut && tick < plan.Transitions[i].Arrive)
                {
                    if (i == 0)
                        _bannedFromStart.Add(path[0].C);
                    else
                        _banned.Add((path[i - 1].C, path[i].C));
                }
                else
                    path[i].C.Dead = true;
                foreach (var w in Path())
                    Work += w;
            }
            return plan;
        }

        /// <summary>The times a found path left a strike unseen and was found again.</summary>
        public int PathRepairs { get; private set; }

        private int? Hidden(CameraChainPlan plan, Func<CameraChainPlan, int, Shot?>? shown)
        {
            foreach (var s in _moments.SelectMany(m => m.Strikes).OrderBy(s => s.Tick))
            {
                if ((s.TargetAt ?? _field.Place(s.Target, s.Tick)) is not { } at || (shown is null ? plan.At(s.Tick) : shown(plan, s.Tick)) is not { } pose)
                    continue;
                Work += _t.PlannerSightWork;
                if (_field.Arena.Sees(pose, new ShotSubject(at, s.Target.Body.ScaledRadius), _field.BodiesAt(s.Tick)) is not null)
                    return s.Tick;
            }
            return null;
        }

        private List<(Group G, Candidate C)> Choose(ChainStart? from)
        {
            var (least, first) = (float.PositiveInfinity, ((Group?)null, -1));
            foreach (var g in _groups.Where(g => g.First == 0))
            {
                var sg = _suffix[g];
                for (var k = 0; k < sg.Length; k++)
                {
                    if (float.IsPositiveInfinity(sg[k]) || _bannedFromStart.Contains(g.Candidates[k]))
                        continue;
                    _evaluated++;
                    var v = StartOf(g, g.Candidates[k], _now, _present, from, _t).Cost + sg[k];
                    if (v < least)
                        (least, first) = (v, (g, k));
                }
            }
            var path = new List<(Group G, Candidate C)>();
            for (var at = first; at.Item1 is { } g;)
            {
                path.Add((g, g.Candidates[at.Item2]));
                at = _next[g][at.Item2];
            }
            return path;
        }
    }
}
