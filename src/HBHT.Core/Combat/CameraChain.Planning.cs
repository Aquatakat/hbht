using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

public static partial class CameraChain
{
    /// <summary>
    /// A chain planned a bounded amount at a time (docs/battle-camera-design.md, sections 9 and 10): <see cref="Pump"/> spends up to a
    /// budget of counted work, never wall time, so a replay plans the same on any machine; <see cref="Finish"/> prices the start's
    /// transitions from the tick the plan is really left on and returns the chain.
    /// </summary>
    public static Planning Begin(IReadOnlyList<CameraMoment> moments, int now, Shot? present, CameraDice dice, CameraField field, long most = 0,
        bool apart = false, int? capAt = null) =>
        new(moments, now, present, dice, field, most) { Apart = apart, CapAt = capAt };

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
        private readonly LinkScratch _scratch = new();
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
        public bool Capped { get => _capped; private set => _capped = value; }

        // Set by Hurry on the main thread while a worker searches: volatile, so the worker's next step sees it.
        private volatile bool _capped;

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
                spent += Step();
            Work += spent;
            return spent;
        }

        /// <summary>One step of the search or the finishing: its work.</summary>
        private long Step()
        {
            var t0 = CameraProfile.Now;
            var phase = _phase;
            long step;
            // Every Showing this plan asks is kept for it (CameraArena.Memo): one asked again counts no work.
            var arena = _field.Arena;
            var had = arena.Memo;
            if (_t.PlannerSightMemo != 0 && !SavingsOff)
                arena.Memo = _memo;
            if (_steps.MoveNext())
                step = _steps.Current;
            else
                (step, _last, Done) = (_last, 0, true);
            arena.Memo = had;
            ByPhase[phase] += step;
            PlanMs[phase] += CameraProfile.Ms(CameraProfile.Now - t0);
            Largest = Math.Max(Largest, step);
            lock (Calibration)
            {
                var (ms, w) = Calibration.GetValueOrDefault(phase);
                Calibration[phase] = (ms + CameraProfile.Ms(CameraProfile.Now - t0), w + step);
                LargestStep[phase] = Math.Max(LargestStep.GetValueOrDefault(phase), step);
            }
            return step;
        }

        /// <summary>
        /// Set before the first step, for a plan searched apart from its finishing (<see cref="CameraTuning.PlannerThread"/> 1 and 2): the
        /// search stops as the path is found (<see cref="Searched"/>), and finishing waits for <see cref="Finish"/> or a <see cref="Pump"/>
        /// on the tick it lands. Unset, the search runs on into finishing within a step, as ever.
        /// </summary>
        public bool Apart { get; init; }

        private volatile bool _cancelled, _searchOver;
        private Exception? _fault;

        /// <summary>
        /// The search, making, sight and path, run to its end in one call, on whatever thread calls it: stops between steps once
        /// <see cref="Cancel"/> is called, and sees <see cref="Hurry"/> at its next step. It touches only what the plan was begun with
        /// (its field's arena and places, which the caller gives it alone) and the locked statics. <see cref="SearchOver"/> is set last,
        /// so all it wrote is seen by the thread that reads it true.
        /// </summary>
        public void Search()
        {
            var t0 = CameraProfile.Now;
            try
            {
                if (!Apart)
                    throw new InvalidOperationException("a plan searched apart is begun with Apart");
                long spent = 0;
                while (!Searched && !Done && !_cancelled)
                    spent += Step();
                Work += spent;
            }
            catch (Exception e)
            {
                _fault = e;
            }
            finally
            {
                SearchMs = CameraProfile.Ms(CameraProfile.Now - t0);
                _searchOver = true;
            }
        }

        /// <summary>The wall ms <see cref="Search"/> took, for measuring only.</summary>
        public double SearchMs { get; private set; }

        /// <summary>Whether <see cref="Search"/> has returned: searched, cancelled or faulted.</summary>
        public bool SearchOver => _searchOver;

        /// <summary>Stops the search at its next step; a cancelled plan is never finished (<see cref="Finish"/> refuses it).</summary>
        public void Cancel() => _cancelled = true;

        public bool Cancelled => _cancelled;

        /// <summary>What the search threw, given back on the thread that finishes it.</summary>
        public Exception? Fault => _fault;

        private int _phase;

        /// <summary>This plan's work by phase (0 making, 1 sight, 2 path, 3 finishing), and its path's repairs.</summary>
        public long[] ByPhase { get; } = new long[4];

        /// <summary>This plan's wall ms by phase, for measuring only.</summary>
        public double[] PlanMs { get; } = new double[4];

        /// <summary>Wall ms and work counted by phase (0 making, 1 sight, 2 path), over every plan: for sizing the work's units only.</summary>
        public static readonly Dictionary<int, (double Ms, long Work)> Calibration = [];

        /// <summary>The largest single step by phase, over every plan: what bounds how far a tick may pass its budget.</summary>
        public static readonly Dictionary<int, long> LargestStep = [];

        private IEnumerable<int> Steps()
        {
            var n = _moments.Count;
            var most = Math.Max(1, _t.ChainGroupMost);
            // Each moment's own group first, then those joining two, then three: a plan capped while making (a hurried replan) has a
            // group for every moment, so its path needn't run through a joined take, made first, that spans moments made too late to have
            // any (tape 201640's hurried replan at 1255 chose a wide orbit over three moments, the struck 23 from the eye where the chain
            // has 12). Each group is made as it was, so a plan not capped is the same.
            for (var len = 1; len <= most; len++)
            {
                for (var i = 0; i + len <= n; i++)
                {
                    // Capped, a joined group isn't begun: its making's setup counts no work, and a moment's own group covers it.
                    if (len > 1 && Over())
                        break;
                    foreach (var w in Making(_moments, i, i + len - 1, _now, _present, _dice.Fork(i * most + len - 1), _field, true, _groups, Over))
                    {
                        _total += w;
                        yield return w;
                    }
                }
            }
            _groups.Sort((a, b) => a.First != b.First ? a.First.CompareTo(b.First) : a.Last.CompareTo(b.Last));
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
                        var j = CameraTakes.Judge(c.Take, g.Moment, g.Instants, _field, sight: true, c.OwnToFill, refuseFirst: _t.PlannerRefuseFirst != 0 && !SavingsOff);
                        if (!j.Allowed)
                            (c.Dead, changed) = (true, true);
                        else
                        {
                            changed |= j.Cost > c.Cost + 1e-3f;
                            (c.Judgement, c.Cost) = (j, j.Cost);
                        }
                        if (CheckExact)
                            Check(c, g, j);
                        _judged++;
                        if (c.Dead)
                            (_died, _testsDead) = (_died + 1, _testsDead + _field.Arena.SightTests - tests);
                        else
                            _testsLive += _field.Arena.SightTests - tests;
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
            // Capped (out of work, or hurried), each group is judged with sight, cheapest first, until it has PlannerCappedTake alive
            // (or has none left): past the cap but bounded, so the path is found among candidates looked through the lens, as ever, and
            // never among a whole group judged only cheaply, about 150, whose every pair with the next group's was priced (80 to 119
            // thousand transitions, metered out at PlannerHurryMost a tick: the hitch of the Dec 1 tapes). A group judged in full before
            // the cap keeps all it judged.
            if (Hurried())
            {
                foreach (var g in _groups)
                {
                    var alive = g.Candidates.Count(c => c.Judged && !c.Dead);
                    foreach (var c in g.Candidates.ToList())
                    {
                        if (alive >= Math.Max(1, _t.PlannerCappedTake))
                            break;
                        if (c.Judged)
                            continue;
                        c.Judged = true;
                        var tests = _field.Arena.SightTests;
                        var j = CameraTakes.Judge(c.Take, g.Moment, g.Instants, _field, sight: true, c.OwnToFill, refuseFirst: _t.PlannerRefuseFirst != 0 && !SavingsOff);
                        if (!j.Allowed)
                            (c.Dead, _died, _testsDead) = (true, _died + 1, _testsDead + _field.Arena.SightTests - tests);
                        else
                            (c.Judgement, c.Cost, _testsLive, alive) = (j, j.Cost, _testsLive + _field.Arena.SightTests - tests, alive + 1);
                        _judged++;
                        var w = Math.Max(1, (_field.Arena.SightTests - tests) * _t.PlannerSightWork);
                        _total += w;
                        yield return w;
                    }
                }
            }
            foreach (var w in Path(n - 1))
                yield return w;
            Searched = true;
            // Searched apart, finishing waits for the tick the plan lands, on the main thread.
            if (Apart)
                yield return 0;
            if (n == 0)
                yield break;
            // Finishing (section 10): the start's transitions priced from the tick the plan is really left on, as the last Leaving said,
            // and every strike judged from the chain assembled; where one is unseen, what showed it is priced out and the path found
            // again behind it, a candidate a step like the search, so finishing keeps to the budget too.
            _phase = 3;
            // A strike unseen on the way from the start bans only that first take's start, which needs no path found again, so those
            // don't use up PlannerPathRepairs: every first take may be tried (tape 181521's 3386, Abrecan on Goblin Scout 4, hidden on
            // every one of the nine first takes eight rounds allowed, all glides from a start that hid it).
            var starts = _groups.Where(g => g.First == 0).Sum(g => g.Candidates.Count);
            List<(Group G, Candidate C)>? seen = null;
            for (var (round, passes) = (0, 1); ; passes++)
            {
                var (path, priced) = Choose(_from);
                // Every way priced out: the last path found stands, its strike unseen, for the driver's repair to take (bandits split's
                // 5417, which tried every first take and none saw the Human Bandit struck at 5430).
                var spent = path.Count == 0 && seen is not null;
                if (spent)
                    path = seen!;
                seen = path;
                var plan = Assemble(path, _now, _present, _from, _field.Arena, _groups.Sum(g => g.Made), _groups.Sum(g => g.Candidates.Count),
                    _field.Arena.SightTests - _tests, _evaluated, passes);
                var (hidden, judged) = spent || round >= _t.PlannerPathRepairs || passes > _t.PlannerPathRepairs + starts || path.Count == 0 ? (null, 0) : Hidden(plan, _shown);
                var w = Math.Max(1, priced * _t.PlannerPriceWork + judged * _t.PlannerSightWork);
                if (hidden is not { } tick)
                {
                    // Put in place on the step that made it, so the start it's priced from is the one this step was given.
                    Result = plan;
                    if (PlansFile is not null)
                        TracePlan(plan);
                    _last = w;
                    yield break;
                }
                yield return w;
                PathRepairs++;
                var i = -1;
                for (var x = 0; x < plan.Transitions.Count; x++)
                {
                    if (plan.Transitions[x].Leave <= tick)
                        i = x;
                }
                // Only the groups the change reaches are found again: a group's way on hangs only on the groups after it.
                (Group G, Candidate C)? again = null;
                if (i < 0)
                    _bannedFromStart.Add(path[0].C);
                else if (!plan.Transitions[i].Cut && tick < plan.Transitions[i].Arrive)
                {
                    if (i == 0)
                        _bannedFromStart.Add(path[0].C);
                    else
                        (_, again) = (_banned.Add((path[i - 1].C, path[i].C)), path[i - 1]);
                }
                else
                    (path[i].C.Dead, again) = (true, path[i]);
                if (again is { } seed)
                {
                    round++;
                    foreach (var pw in Repath(seed.G, seed.C))
                        yield return pw;
                }
            }
        }

        private ChainStart? _from;
        private readonly Dictionary<(Candidate, int, TakeMove?, ChainWay?), float> _starts = [];
        private Func<CameraChainPlan, int, Shot?>? _shown;
        private long _last;

        /// <summary>Whether the search is done and only finishing is left (the start's transitions, the strikes judged on the chain).</summary>
        public bool Searched { get => _searched; private set => _searched = value; }

        private volatile bool _searched;

        /// <summary>The chain, once <see cref="Done"/>; null where there were no moments.</summary>
        public CameraChainPlan? Result { get; private set; }

        /// <summary>
        /// Where the plan will be left from (the tick it's really left on) and, given <paramref name="shown"/>, where the mover following
        /// it will be: what finishing prices the start from and judges the strikes by. Set before each <see cref="Pump"/> that may finish.
        /// </summary>
        public void Leaving(ChainStart? from, Func<CameraChainPlan, int, Shot?>? shown = null) => (_from, _shown) = (from, shown);

        private List<List<Group>>? _byStart;
        private readonly Dictionary<Group, int[]> _order = [];

        private readonly HashSet<(Candidate, Candidate)> _banned = new(ReferenceEqualityComparer2.Instance);
        private readonly HashSet<Candidate> _bannedFromStart = new(ReferenceEqualityComparer.Instance);

        /// <summary>The path backward, from the groups beginning at moment <paramref name="from"/> to the first.</summary>
        private IEnumerable<int> Path(int from)
        {
            var n = _moments.Count;
            var byStart = _byStart ??= Enumerable.Range(0, n).Select(j => _groups.Where(g => g.First == j).ToList()).ToList();
            for (var j = from; j >= 0; j--)
            {
                foreach (var g in byStart[j])
                {
                    var cs = g.Candidates;
                    var sg = new float[cs.Count];
                    var ng = new (Group? G, int K)[cs.Count];
                    (_suffix[g], _next[g]) = (sg, ng);
                    for (var k = 0; k < cs.Count; k++)
                    {
                        var w = WayOn(g, k);
                        if (w > 0)
                            yield return w;
                    }
                    Sort(g);
                }
            }
        }

        /// <summary>
        /// The path found again after <paramref name="seed"/>'s way on was priced out (a transition banned, or it dead): a suffix only rises
        /// as ways are taken away, so only the seed and the candidates whose way on ran through one that rose can change. Exactly what
        /// <see cref="Path"/> from the seed's group finds, at a fraction of its work.
        /// </summary>
        private IEnumerable<int> Repath(Group seedGroup, Candidate seed)
        {
            var byStart = _byStart!;
            var risen = new HashSet<Candidate>(ReferenceEqualityComparer.Instance) { seed };
            for (var j = seedGroup.First; j >= 0; j--)
            {
                foreach (var g in byStart[j])
                {
                    var (cs, sg, ng) = (g.Candidates, _suffix[g], _next[g]);
                    var any = false;
                    for (var k = 0; k < cs.Count; k++)
                    {
                        if (!ReferenceEquals(cs[k], seed) && !(ng[k].G is { } q && ng[k].K >= 0 && risen.Contains(q.Candidates[ng[k].K])))
                            continue;
                        var was = sg[k];
                        var w = WayOn(g, k);
                        if (sg[k] != was || ReferenceEquals(cs[k], seed))
                            (_, any) = (risen.Add(cs[k]), true);
                        yield return Math.Max(1, w);
                    }
                    if (any)
                        Sort(g);
                }
            }
        }

        private void Sort(Group g)
        {
            var sg = _suffix[g];
            var o = Enumerable.Range(0, sg.Length).ToArray();
            Array.Sort(o, (x, y) => sg[x] != sg[y] ? sg[x].CompareTo(sg[y]) : x.CompareTo(y));
            _order[g] = o;
        }

        /// <summary>The cheapest way on from <paramref name="g"/>'s <paramref name="k"/>th candidate to the last moment, into its suffix and
        /// next; returns the work (0 for one not taken).</summary>
        private int WayOn(Group g, int k)
        {
            var n = _moments.Count;
            var (c, sg, ng) = (g.Candidates[k], _suffix[g], _next[g]);
            if (c.Dead || !c.Judged)
            {
                (sg[k], ng[k]) = (float.PositiveInfinity, (null, -1));
                return 0;
            }
            var (v, via, looked, priced, sight) = (float.PositiveInfinity, ((Group?)null, -1), 0, _evaluated, _field.Arena.SightTests);
            if (g.Last == n - 1)
                v = 0;
            else
            {
                var after = _byStart![g.Last + 1];
                var (vq, vk) = (int.MaxValue, int.MaxValue);
                for (var qi = 0; qi < after.Count; qi++)
                {
                    var q = after[qi];
                    var sq = _suffix[q];
                    foreach (var kq in _order[q])
                    {
                        var b = sq[kq];
                        if (b > v || float.IsPositiveInfinity(b))
                            break;
                        looked++;
                        if (PlansFile is not null)
                            _looked.Add(q.Candidates[kq]);
                        var sum = b + Price(c, q.Candidates[kq]);
                        if (sum < v || sum == v && (qi < vq || qi == vq && kq < vk))
                            (v, via, vq, vk) = (sum, (q, kq), qi, kq);
                    }
                }
            }
            (sg[k], ng[k]) = (v + c.Cost, via);
            _pairs += looked;
            // A late arrival's wind-up judged on the chain (LateWindUp) is sight tests too.
            var w = Math.Max(1, looked * _t.PlannerStepWork + (_evaluated - priced) * _t.PlannerPriceWork + (_field.Arena.SightTests - sight) * _t.PlannerSightWork);
            _total += w;
            return w;
        }

        /// <summary>
        /// The cheapest candidate it made, in cost order, whose pose as it runs at <paramref name="tick"/> sees <paramref name="subject"/>,
        /// judged with sight one by one up to <paramref name="most"/> (a repair's cut lands only on a pose verified to see its strike).
        /// </summary>
        public (CameraTake? Take, int Tried) Seeing(ShotSubject subject, int tick, int most, CameraField? on = null)
        {
            // A plan searched apart judged on places frozen as it was begun: the driver's cut asks the field as it is now.
            var field = on ?? _field;
            var tried = 0;
            foreach (var c in _groups.SelectMany(g => g.All).Where(c => !c.Dead).OrderBy(c => c.Cost))
            {
                if (tried++ >= most)
                    break;
                if (field.Arena.Sees(c.Take.Running(tick), subject, field.BodiesAt(tick)) is null)
                    return (c.Take, tried);
            }
            return (null, tried);
        }

        /// <summary>No more candidates judged: the path is found among those it has, at once (a repair due within the lead).</summary>
        public void Hurry() => Capped = true;

        private bool Over()
        {
            // What this check answers is what Hurried found, never the flag read again: a hurry set between the two would cap the search
            // here and be counted at the next check, and a replay capped there would part from it.
            var capped = Hurried();
            if (_most > 0 && _total >= _most)
                Capped = capped = true;
            return capped;
        }

        /// <summary>
        /// Every check the search makes of whether it's capped, counted: the first that finds it hurried (<see cref="Hurry"/>, set on the main
        /// thread while a worker searches) is <see cref="HurriedAt"/>, which a tape keeps; replaying, <see cref="CapAt"/> caps it at that
        /// same check, so the same search capped at the same point finds the same path. Unhurried and untaped, it changes nothing.
        /// </summary>
        private bool Hurried()
        {
            _checks++;
            if (CapAt is { } at && _checks >= at)
                return Capped = true;
            // The flag is another thread's to set: read once, so the check that answers capped is the check counted.
            var capped = Capped;
            if (capped && HurriedAt is null)
                HurriedAt = _checks;
            return capped;
        }

        private int _checks;

        /// <summary>The check at which the search first found itself capped (hurried, or out of work at the check before), if any.</summary>
        public int? HurriedAt { get; private set; }

        /// <summary>Replaying a tape (<see cref="CameraTuning.PlannerThread"/> 1): the check at which the search as played found itself hurried.</summary>
        public int? CapAt { get; init; }

        private float Price(Candidate a, Candidate b)
        {
            if (_banned.Contains((a, b)))
                return float.PositiveInfinity;
            if (!_priced.TryGetValue((a, b), out var cost))
            {
                _evaluated++;
                var t0 = PlansFile is null ? 0 : CameraProfile.Now;
                var sight = _field.Arena.SightTests;
                _priced[(a, b)] = cost = LinkCost(a, b, _field.Arena, _scratch);
                if (PlansFile is not null)
                    (_linkMs, _linkSight) = (_linkMs + CameraProfile.Ms(CameraProfile.Now - t0), _linkSight + _field.Arena.SightTests - sight);
            }
            return cost;
        }

        /// <summary>
        /// The chain: the rest planned at once if it isn't done, then the start's transitions priced from <paramref name="from"/> (the tick
        /// the plan is really left on), the cheapest first take with its way on chosen. Null where there are no moments.
        /// </summary>
        public CameraChainPlan? Finish(ChainStart? from, Func<CameraChainPlan, int, Shot?>? shown = null)
        {
            if (_cancelled)
                throw new InvalidOperationException("a cancelled plan is never finished");
            Leaving(from, shown);
            while (!Done)
                Pump(long.MaxValue);
            return Result;
        }

        /// <summary>The times a found path left a strike unseen and was found again.</summary>
        public int PathRepairs { get; private set; }

        private (int? Tick, int Judged) Hidden(CameraChainPlan plan, Func<CameraChainPlan, int, Shot?>? shown)
        {
            var judged = 0;
            foreach (var s in _moments.SelectMany(m => m.Strikes).OrderBy(s => s.Tick))
            {
                if ((s.TargetAt ?? _field.Place(s.Target, s.Tick)) is not { } at || (shown is null ? plan.At(s.Tick) : shown(plan, s.Tick)) is not { } pose)
                    continue;
                judged++;
                if (_field.Arena.Sees(pose, new ShotSubject(at, s.Target.Body.ScaledRadius), _field.BodiesAt(s.Tick)) is not null)
                    return (s.Tick, judged);
            }
            return (null, judged);
        }

        /// <summary>For measuring (env <c>HBHT_TRACE_PLANS</c>): every plan finished, appended to the file it names: what it was asked
        /// (its tick, moments, start pose and where it's left from), its work by phase and what was judged, and the chain it found take
        /// for take, so two builds' plans can be set side by side.</summary>
        private static readonly string? PlansFile = Environment.GetEnvironmentVariable("HBHT_TRACE_PLANS");

        /// <summary>Counts for <see cref="TracePlan"/>: candidates judged with sight, those refused, and the sight tests each took.</summary>
        private int _judged, _died, _testsDead, _testsLive;

        private readonly HashSet<Candidate> _looked = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<SightKey, CameraSight> _memo = [];
        private double _linkMs;
        private long _pairs;
        private long _linkSight;

        /// <summary>For measuring (env <c>HBHT_CHECK_EXACT</c>): each judgement with sight made again as before the savings, without the
        /// memo or the targets first, and set beside it; <see cref="Inexact"/> counts those that differ in what's allowed, a term or rule
        /// 12's cost at an instant.</summary>
        /// <summary>For measuring (env <c>HBHT_SAVINGS_OFF</c>): the planner's exact savings switched off whatever the tuning says, so a
        /// test's pins can be found again as they were.</summary>
        private static readonly bool SavingsOff = Environment.GetEnvironmentVariable("HBHT_SAVINGS_OFF") is not null;

        private static readonly bool CheckExact = Environment.GetEnvironmentVariable("HBHT_CHECK_EXACT") is not null;

        public static int Inexact, Checked;

        private void Check(Candidate c, Group g, CameraJudgement j)
        {
            var arena = _field.Arena;
            var (memo, tests) = (arena.Memo, arena.SightTests);
            arena.Memo = null;
            var own = new Dictionary<CameraInstant, float>(ReferenceEqualityComparer.Instance);
            var was = CameraTakes.Judge(c.Take, g.Moment, g.Instants, _field, sight: true, own);
            (arena.Memo, arena.SightTests) = (memo, tests);
            Interlocked.Increment(ref Checked);
            var same = was.Allowed == j.Allowed;
            if (same && was.Allowed)
            {
                same = was.Terms.Count == j.Terms.Count && was.Terms.Zip(j.Terms).All(x => x.First.Name == x.Second.Name
                    && BitConverter.SingleToInt32Bits(x.First.Cost) == BitConverter.SingleToInt32Bits(x.Second.Cost))
                    && own.Count == c.Own.Count && own.All(kv => c.Own.TryGetValue(kv.Key, out var v) && BitConverter.SingleToInt32Bits(v) == BitConverter.SingleToInt32Bits(kv.Value));
            }
            if (!same)
                Interlocked.Increment(ref Inexact);
        }

        private void TracePlan(CameraChainPlan plan)
        {
            static string P(Shot s) => string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{s.Aim.X:F4},{s.Aim.Y:F4},{s.Aim.Z:F4},{s.Yaw:F5},{s.Pitch:F5},{s.Distance:F4}");
            var ic = System.Globalization.CultureInfo.InvariantCulture;
            var key = string.Create(ic, $"now {_now} n {_moments.Count} m {string.Join(";", _moments.Select(m => $"{m.Start}-{m.End}:{string.Join(".", m.Strikes.Select(s => s.Tick))}"))} present {(_present is { } p ? P(p) : "-")} from {_from?.Tick}/{_from?.Move} most {_most}");
            var kept = _groups.Sum(g => g.Candidates.Count);
            var judgedLooked = _groups.SelectMany(g => g.Candidates).Count(c => c.Judged && !c.Dead && _looked.Contains(c));
            var work = string.Create(ic, $"capped {Capped} work {Work + _last} phases {string.Join(",", ByPhase)} made {_groups.Sum(g => g.Made)} all {_groups.Sum(g => g.All.Count)} kept {kept} judged {_judged} died {_died} testsDead {_testsDead} testsLive {_testsLive} looked {judgedLooked} priced {_evaluated} repairs {PathRepairs} pairs {_pairs} linkms {_linkMs:F1} linksight {_linkSight} pathms {PlanMs[2]:F1} sightms {PlanMs[1]:F1} makems {PlanMs[0]:F1} memo {_memo.Count} checked {Checked} inexact {Inexact}");
            var chain = string.Join(" | ", plan.Takes.Select((x, i) => string.Create(ic,
                $"{x.First}-{x.Last} {x.Take.Move} {P(x.Take.From)} {x.Take.Start}-{x.Take.End} [{string.Join(" ", x.Judgement.Terms.Select(t => $"{t.Name}={t.Cost:F4}"))}] tr [{string.Join(" ", plan.Transitions[i].Terms.Select(t => $"{t.Name}={t.Cost:F4}"))}] at {plan.Transitions[i].Leave}+{plan.Transitions[i].Need}/{plan.Transitions[i].Early}->{plan.Transitions[i].Arrive} land {plan.Transitions[i].Land}")));
            lock (PlansFile!)
                File.AppendAllText(PlansFile, $"PLAN {key} || {work} || {chain}{Environment.NewLine}");
        }

        /// <summary>For research (env <c>HBHT_TRACE_MEMORY</c>): every first take the start's memory of the way the camera came (rule 9)
        /// changed, appended to the file it names with the angle between the take priced out's aim slide and the camera's last slide.</summary>
        private static readonly string? MemoryFile = Environment.GetEnvironmentVariable("HBHT_TRACE_MEMORY");
        private static bool MemoryTrace => MemoryFile is not null;

        private void TraceMemory(ChainStart start, ChainWay way, Candidate chosen, float least)
        {
            var bare = start with { Last = null };
            var (alt, altC) = (float.PositiveInfinity, (Candidate?)null);
            foreach (var g in _groups.Where(g => g.First == 0))
            {
                for (var k = 0; k < _suffix[g].Length; k++)
                {
                    if (float.IsPositiveInfinity(_suffix[g][k]) || _bannedFromStart.Contains(g.Candidates[k]))
                        continue;
                    var v = StartCost(g, g.Candidates[k], _now, _present, bare, _field.Arena, _scratch) + _suffix[g][k];
                    if (v < alt)
                        (alt, altC) = (v, g.Candidates[k]);
                }
            }
            if (altC is null || ReferenceEquals(altC, chosen) || _present is not { } p)
                return;
            var slide = altC.Take.From.Aim - p.Aim;
            var angle = slide.Length() > 1e-3f && way.Slide != System.Numerics.Vector3.Zero
                ? MathF.Acos(Math.Clamp(System.Numerics.Vector3.Dot(System.Numerics.Vector3.Normalize(slide), way.Slide), -1, 1)) / Deg : float.NaN;
            var turn = Shot.Wrap(altC.Take.From.Yaw - p.Yaw) / Deg;
            var line = string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"MEMORY now {_now} start {start.Tick} last yaw {way.Yaw}@{way.YawTick} slide@{way.SlideTick}: chosen {chosen.Take.Move} {least:F1} over {altC.Take.Move} {alt:F1} (slide {slide.Length():F1} at {angle:F0}° to the last, turn {turn:F1}°)");
            lock (MemoryFile!)
                File.AppendAllText(MemoryFile, line + Environment.NewLine);
        }

        private (List<(Group G, Candidate C)> Path, int Priced) Choose(ChainStart? from)
        {
            var (least, first, priced) = (float.PositiveInfinity, ((Group?)null, -1), 0);
            foreach (var g in _groups.Where(g => g.First == 0))
            {
                var sg = _suffix[g];
                for (var k = 0; k < sg.Length; k++)
                {
                    if (float.IsPositiveInfinity(sg[k]) || _bannedFromStart.Contains(g.Candidates[k]))
                        continue;
                    if (PlansFile is not null)
                        _looked.Add(g.Candidates[k]);
                    var key = (g.Candidates[k], from?.Tick ?? _now, from?.Move, from?.Last);
                    if (!_starts.TryGetValue(key, out var start))
                    {
                        _evaluated++;
                        priced++;
                        _starts[key] = start = StartCost(g, g.Candidates[k], _now, _present, from, _field.Arena, _scratch);
                    }
                    var v = start + sg[k];
                    if (v < least)
                        (least, first) = (v, (g, k));
                }
            }
            if (MemoryTrace && from?.Last is { } way && first.Item1 is { } fg)
                TraceMemory(from, way, fg.Candidates[first.Item2], least);
            var path = new List<(Group G, Candidate C)>();
            for (var at = first; at.Item1 is { } g;)
            {
                path.Add((g, g.Candidates[at.Item2]));
                at = _next[g][at.Item2];
            }
            return (path, priced);
        }
    }
}
