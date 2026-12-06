using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

public static partial class CameraChain
{
    /// <summary>
    /// A chain planned in two parts (docs/battle-camera-design.md, sections 9 and 10): <see cref="Planning.Search"/>, which may run on a
    /// worker, and <see cref="Planning.Finish"/>, on the main thread, which prices the start's transitions from the tick the plan is really
    /// left on. <paramref name="capAt"/>: replaying a tape, the check its search was hurried at as played.
    /// </summary>
    public static Planning Begin(IReadOnlyList<CameraMoment> moments, int now, Shot? present, CameraDice dice, CameraField field, int? capAt = null) =>
        new(moments, now, present, dice, field) { CapAt = capAt };

    /// <summary>
    /// The order: each group's candidates made and judged cheaply; sight up front, every candidate a group keeps judged with sight and the
    /// group thinned again where one rose or was refused, judging only those newly kept, to a fixed point; then the path found backward
    /// from the last moment, so nothing in it hangs on the start; and last, at <see cref="Finish"/>, the start's transitions. Hurried
    /// (<see cref="Hurry"/>), no more candidates are judged and the path is found among those it has (<see cref="Capped"/>).
    /// </summary>
    public sealed class Planning
    {
        private readonly IReadOnlyList<CameraMoment> _moments;
        private readonly int _now;
        private readonly Shot? _present;
        private readonly CameraDice _dice;
        private readonly CameraField _field;
        private readonly CameraTuning _t;
        private readonly List<Group> _groups = [];
        private readonly Dictionary<Group, float[]> _suffix = [];
        private readonly Dictionary<Group, (Group? G, int K)[]> _next = [];
        private readonly Dictionary<(Candidate, Candidate), float> _priced = new(ReferenceEqualityComparer2.Instance);
        private readonly int _tests;
        private readonly LinkScratch _scratch = new();
        private int _evaluated;

        internal Planning(IReadOnlyList<CameraMoment> moments, int now, Shot? present, CameraDice dice, CameraField field)
        {
            (_moments, _now, _present, _dice, _field, _t) = (moments, now, present, dice, field, field.Arena.Tuning);
            _tests = field.Arena.SightTests;
        }

        /// <summary>
        /// The work it counted: a candidate judged cheaply <see cref="CheapWork"/>, a sight test <see cref="SightWork"/>, a transition priced
        /// or a pair the path looks at 1. Not a budget: for measuring what a plan costs (<c>HBHT_TRACE_PLANS</c>).
        /// </summary>
        public long Work { get; private set; }

        /// <summary>The units <see cref="Work"/> counts, as the planner once metered its search by.</summary>
        private const int CheapWork = 25, SightWork = 28;

        /// <summary>Whether it's finished, <see cref="Result"/> the chain.</summary>
        public bool Done { get; private set; }

        /// <summary>Whether it was hurried, and found the path among the candidates it had judged.</summary>
        public bool Capped { get => _capped; private set => _capped = value; }

        // Set by Hurry on the main thread while a worker searches: volatile, so the worker's next check sees it.
        private volatile bool _capped;

        /// <summary>The drawn tick it was begun on, which its groups' spans and dues are measured from.</summary>
        public int Now => _now;

        private volatile bool _cancelled, _searchOver, _searched;
        private Exception? _fault;

        /// <summary>
        /// The search, making, sight and path, run to its end in one call, on whatever thread calls it: stops at its next check once
        /// <see cref="Cancel"/> is called, and sees <see cref="Hurry"/> there. It touches only what the plan was begun with (its field's arena
        /// and places, which the caller gives it alone) and the locked statics. <see cref="SearchOver"/> is set last, so all it wrote is seen
        /// by the thread that reads it true.
        /// </summary>
        public void Search()
        {
            try
            {
                WithMemo(Searching);
            }
            catch (OperationCanceledException) when (_cancelled)
            {
            }
            catch (Exception e)
            {
                _fault = e;
            }
            finally
            {
                _searchOver = true;
            }
        }

        /// <summary>Whether <see cref="Search"/> has returned: searched, cancelled or faulted.</summary>
        public bool SearchOver => _searchOver;

        /// <summary>Stops the search at its next check; a cancelled plan is never finished (<see cref="Finish"/> refuses it).</summary>
        public void Cancel() => _cancelled = true;

        public bool Cancelled => _cancelled;

        /// <summary>What the search threw, given back on the thread that finishes it.</summary>
        public Exception? Fault => _fault;

        /// <summary>Whether the search is done and only finishing is left (the start's transitions, the strikes judged on the chain).</summary>
        public bool Searched => _searched;

        /// <summary>The chain, once <see cref="Done"/>; null where there were no moments.</summary>
        public CameraChainPlan? Result { get; private set; }

        // Every Showing this plan asks is kept for it (CameraArena.Memo): one asked again is answered from there.
        private void WithMemo(Action run)
        {
            var arena = _field.Arena;
            var had = arena.Memo;
            if (_t.PlannerSightMemo != 0 && !SavingsOff)
                arena.Memo = _memo;
            try
            {
                run();
            }
            finally
            {
                arena.Memo = had;
            }
        }

        private void Searching()
        {
            var n = _moments.Count;
            var most = Math.Max(1, _t.ChainGroupMost);
            // Each moment's own group first, then those joining two, then three: a plan hurried while making has a group for every moment,
            // so its path needn't run through a joined take, made first, that spans moments made too late to have any (tape 201640's
            // hurried replan at 1255 chose a wide orbit over three moments, the struck 23 from the eye where the chain has 12). Each group is
            // made as it was, so a plan not hurried is the same.
            for (var len = 1; len <= most; len++)
            {
                for (var i = 0; i + len <= n; i++)
                {
                    // Hurried, a joined group isn't begun: a moment's own group covers it. A moment's own is made whatever, near
                    // candidates only, which are few.
                    if (len > 1 && Over())
                        break;
                    Work += (long)CheapWork * Making(_moments, i, i + len - 1, _now, _present, _dice.Fork(i * most + len - 1), _field, _groups);
                }
            }
            _groups.Sort((a, b) => a.First != b.First ? a.First.CompareTo(b.First) : a.Last.CompareTo(b.Last));
            // Sight up front, near first: a group whose near candidates leave a strike's target or attacker unseen is widened to the
            // rest of its grid and judged again (rules 3 and 12: the camera turns a long way where it must).
            foreach (var g in _groups)
            {
                Settle(g);
                if (g.Wide.Count == 0 || Over())
                    continue;
                var tests = _field.Arena.SightTests;
                var shows = Shows(g, _field.Arena);
                Work += (long)(_field.Arena.SightTests - tests) * SightWork;
                if (shows)
                    continue;
                Widened++;
                Work += (long)CheapWork * Widen(g, _present, _field);
                Settle(g);
            }
            // Hurried, each group is judged with sight, cheapest first, until it has PlannerCappedTake alive (or has none left), so the path
            // is found among candidates looked through the lens, never among a whole group judged only cheaply, about 150, whose every pair
            // with the next group's would be priced. A group judged in full before the hurry keeps all it judged.
            if (Hurried())
            {
                foreach (var g in _groups)
                {
                    var alive = Alive(g);
                    // A group none of whose near candidates is allowed is widened even hurried: a plan with no take for a moment has no path.
                    if (alive == 0 && g.Wide.Count > 0)
                    {
                        Widened++;
                        Work += (long)CheapWork * Widen(g, _present, _field);
                        Alive(g);
                    }
                }
            }
            // The path backward: the cheapest way on from each candidate to the last moment. Each group's candidates are kept in order of
            // that, so the search over the groups after stops at the first that can't better the least found (a transition never costs
            // less than nothing).
            Path(n - 1);
            _searched = true;

            // Judged with sight cheapest first till PlannerCappedTake are alive; where every one kept died, thinned again for more.
            int Alive(Group g)
            {
                while (true)
                {
                    var alive = g.Candidates.Count(c => c.Judged && !c.Dead);
                    foreach (var c in g.Candidates.ToList())
                    {
                        if (alive >= Math.Max(1, _t.PlannerCappedTake))
                            break;
                        if (c.Judged)
                            continue;
                        c.Judged = true;
                        JudgeWithSight(c, g);
                        if (!c.Dead)
                            alive++;
                    }
                    if (alive > 0)
                        return alive;
                    var next = Thin(g.All, _present, _t);
                    if (next.SequenceEqual(g.Candidates))
                        return 0;
                    g.Candidates = next;
                }
            }
        }

        /// <summary>
        /// A group's kept candidates judged with sight and the group thinned again where one rose or was refused, judging only those newly
        /// kept, to a fixed point; stopped where hurried.
        /// </summary>
        private void Settle(Group g)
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
                    changed |= JudgeWithSight(c, g);
                }
                if (!changed)
                    break;
                var next = Thin(g.All, _present, _t);
                if (next.SequenceEqual(g.Candidates))
                    break;
                g.Candidates = next;
            }
        }

        /// <summary>Groups whose near candidates didn't show their strikes, made from the whole grid.</summary>
        public int Widened { get; private set; }

        /// <summary>A candidate judged with sight: refused, it's dead. Whether it was refused or rose.</summary>
        private bool JudgeWithSight(Candidate c, Group g)
        {
            var tests = _field.Arena.SightTests;
            var j = CameraTakes.Judge(c.Take, g.Moment, g.Instants, _field, sight: true, c.OwnToFill, refuseFirst: _t.PlannerRefuseFirst != 0 && !SavingsOff);
            var changed = true;
            if (!j.Allowed)
                c.Dead = true;
            else
            {
                changed = j.Cost > c.Cost + 1e-3f;
                (c.Judgement, c.Cost) = (j, j.Cost);
            }
            if (CheckExact)
                Check(c, g, j);
            _judged++;
            if (c.Dead)
                (_died, _testsDead) = (_died + 1, _testsDead + _field.Arena.SightTests - tests);
            else
                _testsLive += _field.Arena.SightTests - tests;
            Work += Math.Max(1, (_field.Arena.SightTests - tests) * SightWork);
            return changed;
        }

        /// <summary>
        /// Finishing (section 10): the start's transitions priced from the tick the plan is really left on, as the last Leaving said, and
        /// every strike judged from the chain assembled; where one is unseen, what showed it is priced out and the path found again behind it.
        /// </summary>
        private void Finishing()
        {
            if (_moments.Count == 0)
                return;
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
                var plan = Assemble(path, _now, Present, _from, _field.Arena, _groups.Sum(g => g.Made), _groups.Sum(g => g.Candidates.Count),
                    _field.Arena.SightTests - _tests, _evaluated, passes);
                var (hidden, judged) = spent || round >= _t.PlannerPathRepairs || passes > _t.PlannerPathRepairs + starts || path.Count == 0 ? (null, 0) : Hidden(plan, _shown);
                Work += Math.Max(1, priced + judged * SightWork / 2);
                if (hidden is not { } tick)
                {
                    Result = plan;
                    if (PlansFile is not null)
                        TracePlan(plan);
                    return;
                }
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
                    Repath(seed.G, seed.C);
                }
            }
        }

        private ChainStart? _from;

        /// <summary>The pose the chain starts from: where finishing says (<see cref="ChainStart.Pose"/>), else the one it was begun with.
        /// Only the first take's choice and the path into it read it; every candidate was made and judged from the pose begun with.</summary>
        private Shot? Present => _from?.Pose ?? _present;
        private readonly Dictionary<(Candidate, int, TakeMove?, ChainWay?, Shot?), float> _starts = [];
        private Func<CameraChainPlan, int, Shot?>? _shown;

        private List<List<Group>>? _byStart;
        private readonly Dictionary<Group, int[]> _order = [];

        private readonly HashSet<(Candidate, Candidate)> _banned = new(ReferenceEqualityComparer2.Instance);
        private readonly HashSet<Candidate> _bannedFromStart = new(ReferenceEqualityComparer.Instance);

        /// <summary>The path backward, from the groups beginning at moment <paramref name="from"/> to the first.</summary>
        private void Path(int from)
        {
            var n = _moments.Count;
            var byStart = _byStart ??= Enumerable.Range(0, n).Select(j => _groups.Where(g => g.First == j).ToList()).ToList();
            for (var j = from; j >= 0; j--)
            {
                foreach (var g in byStart[j])
                {
                    if (_cancelled)
                        throw new OperationCanceledException();
                    var cs = g.Candidates;
                    (_suffix[g], _next[g]) = (new float[cs.Count], new (Group? G, int K)[cs.Count]);
                    for (var k = 0; k < cs.Count; k++)
                        Work += WayOn(g, k);
                    Sort(g);
                }
            }
        }

        /// <summary>
        /// The path found again after <paramref name="seed"/>'s way on was priced out (a transition banned, or it dead): a suffix only rises
        /// as ways are taken away, so only the seed and the candidates whose way on ran through one that rose can change. Exactly what
        /// <see cref="Path"/> from the seed's group finds, at a fraction of its work.
        /// </summary>
        private void Repath(Group seedGroup, Candidate seed)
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
                        Work += Math.Max(1, WayOn(g, k));
                        if (sg[k] != was || ReferenceEquals(cs[k], seed))
                            (_, any) = (risen.Add(cs[k]), true);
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
        private long WayOn(Group g, int k)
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
            return Math.Max(1, looked + (_evaluated - priced) + (long)(_field.Arena.SightTests - sight) * SightWork);
        }

        /// <summary>
        /// The cheapest candidate it made, in cost order, whose pose as it runs at <paramref name="tick"/> sees <paramref name="subject"/>,
        /// judged with sight one by one up to <paramref name="most"/> (a repair's cut lands only on a pose verified to see its strike).
        /// </summary>
        public (CameraTake? Take, int Tried) Seeing(ShotSubject subject, int tick, int most, CameraField? on = null)
        {
            // A plan judged on places frozen as it was begun: the driver's cut asks the field as it is now.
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

        /// <summary>No more candidates judged: the path is found among those it has (a plan not done when it's due).</summary>
        public void Hurry() => Capped = true;

        private bool Over()
        {
            if (_cancelled)
                throw new OperationCanceledException();
            return Hurried();
        }

        /// <summary>
        /// Every check the search makes of whether it's hurried, counted: the first that finds it hurried (<see cref="Hurry"/>, set on the
        /// main thread while a worker searches) is <see cref="HurriedAt"/>, which a tape keeps; replaying, <see cref="CapAt"/> hurries it at
        /// that same check, so the same search hurried at the same point finds the same path. Unhurried and untaped, it changes nothing.
        /// </summary>
        private bool Hurried()
        {
            _checks++;
            if (CapAt is { } at && _checks >= at)
                return Capped = true;
            // The flag is another thread's to set: read once, so the check that answers hurried is the check counted.
            var capped = Capped;
            if (capped && HurriedAt is null)
                HurriedAt = _checks;
            return capped;
        }

        private int _checks;

        /// <summary>The check at which the search first found itself hurried, if it was.</summary>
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
                _priced[(a, b)] = cost = LinkCost(a, b, _field.Arena, _scratch);
            }
            return cost;
        }

        /// <summary>
        /// The chain: the search run here if it hasn't been, then the start's transitions priced from <paramref name="from"/> (the tick the
        /// plan is really left on, and the move it runs on meanwhile) and, given <paramref name="shown"/>, every strike judged from where the
        /// mover following it will be; the cheapest first take with its way on chosen. Null where there are no moments.
        /// </summary>
        public CameraChainPlan? Finish(ChainStart? from, Func<CameraChainPlan, int, Shot?>? shown = null)
        {
            if (_cancelled)
                throw new InvalidOperationException("a cancelled plan is never finished");
            if (Done)
                return Result;
            (_from, _shown) = (from, shown);
            WithMemo(() =>
            {
                if (!_searched)
                    Searching();
                Finishing();
            });
            Done = true;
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
        /// (its tick, moments, start pose and where it's left from), what was judged, and the chain it found take for take, so two builds'
        /// plans can be set side by side.</summary>
        private static readonly string? PlansFile = Environment.GetEnvironmentVariable("HBHT_TRACE_PLANS");

        /// <summary>Counts for <see cref="TracePlan"/>: candidates judged with sight, those refused, and the sight tests each took.</summary>
        private int _judged, _died, _testsDead, _testsLive;

        private readonly HashSet<Candidate> _looked = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<SightKey, CameraSight> _memo = [];
        private long _pairs;

        /// <summary>For measuring (env <c>HBHT_SAVINGS_OFF</c>): the planner's exact savings switched off whatever the tuning says, so a
        /// test's pins can be found again as they were.</summary>
        private static readonly bool SavingsOff = Environment.GetEnvironmentVariable("HBHT_SAVINGS_OFF") is not null;

        /// <summary>For measuring (env <c>HBHT_CHECK_EXACT</c>): each judgement with sight made again as before the savings, without the
        /// memo or the targets first, and set beside it; <see cref="Inexact"/> counts those that differ in what's allowed, a term or rule
        /// 12's cost at an instant.</summary>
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
            var key = string.Create(ic, $"now {_now} n {_moments.Count} m {string.Join(";", _moments.Select(m => $"{m.Start}-{m.End}:{string.Join(".", m.Strikes.Select(s => s.Tick))}"))} present {(_present is { } p ? P(p) : "-")} from {_from?.Tick}/{_from?.Move}");
            var kept = _groups.Sum(g => g.Candidates.Count);
            var judgedLooked = _groups.SelectMany(g => g.Candidates).Count(c => c.Judged && !c.Dead && _looked.Contains(c));
            var work = string.Create(ic, $"work {Work} capped {Capped} widened {Widened} made {_groups.Sum(g => g.Made)} all {_groups.Sum(g => g.All.Count)} kept {kept} judged {_judged} died {_died} testsDead {_testsDead} testsLive {_testsLive} looked {judgedLooked} priced {_evaluated} repairs {PathRepairs} pairs {_pairs} memo {_memo.Count} checked {Checked} inexact {Inexact}");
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
                    var v = StartCost(g, g.Candidates[k], _now, Present, bare, _field.Arena, _scratch) + _suffix[g][k];
                    if (v < alt)
                        (alt, altC) = (v, g.Candidates[k]);
                }
            }
            if (altC is null || ReferenceEquals(altC, chosen) || Present is not { } p)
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
                    var key = (g.Candidates[k], from?.Tick ?? _now, from?.Move, from?.Last, from?.Pose);
                    if (!_starts.TryGetValue(key, out var start))
                    {
                        _evaluated++;
                        priced++;
                        _starts[key] = start = StartCost(g, g.Candidates[k], _now, Present, from, _field.Arena, _scratch);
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
