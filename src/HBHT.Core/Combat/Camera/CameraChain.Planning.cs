using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

public static partial class CameraChain
{
    /// <summary>
    /// A chain planned in two parts (docs/systems/battle-camera.md, sections 9 and 10): <see cref="Planning.Search"/>, which may run on a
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

        /// <summary>Whether it's finished, <see cref="Result"/> the chain.</summary>
        public bool Done { get; private set; }

        /// <summary>Whether it was hurried, and found the path among the candidates it had judged.</summary>
        public bool Capped { get => _capped; private set => _capped = value; }

        // Set by Hurry on the main thread while a worker searches: volatile, so the worker's next check sees it.
        private volatile bool _capped;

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
            var began = Recording.WallTimes.Start();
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
                if (began != 0)
                    (SearchTook, SearchThread) = (System.Diagnostics.Stopwatch.GetTimestamp() - began, Environment.CurrentManagedThreadId);
                _searchOver = true;
            }
        }

        /// <summary>For measuring (<see cref="Recording.WallTimes"/>): the search's wall time in stopwatch ticks, and the thread it ran on.</summary>
        public long SearchTook { get; private set; }

        /// <inheritdoc cref="SearchTook"/>
        public int SearchThread { get; private set; }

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
            // so its path needn't run through a joined take, made first, that spans moments made too late to have any (a hurried replan
            // once chose a wide orbit over three moments, the struck 23 from the eye where the chain has 12). Each group is
            // made as it was, so a plan not hurried is the same.
            for (var len = 1; len <= most; len++)
            {
                for (var i = 0; i + len <= n; i++)
                {
                    // Hurried, a joined group isn't begun: a moment's own group covers it. A moment's own is made whatever, near
                    // candidates only, which are few.
                    if (len > 1 && Over())
                        break;
                    Making(_moments, i, i + len - 1, _now, _present, _dice.Fork(i * most + len - 1), _field, _groups);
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
                if (Shows(g, _field.Arena))
                    continue;
                Widened++;
                Widen(g, _present, _field);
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
                        Widen(g, _present, _field);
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
            var j = CameraTakes.Judge(c.Take, g.Moment, g.Instants, _field, sight: true, c.OwnToFill, refuseFirst: true);
            var changed = true;
            if (!j.Allowed)
                c.Dead = true;
            else
            {
                changed = j.Cost > c.Cost + 1e-3f;
                (c.Judgement, c.Cost) = (j, j.Cost);
            }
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
            // A strike the path leaves unseen (a take reached late, a glide past a body) is the driver's net's to cut for (section 10).
            var path = Choose(_from);
            Result = Assemble(path, _now, Present, _from, _field.Arena, _groups.Sum(g => g.Made), _groups.Sum(g => g.Candidates.Count),
                _field.Arena.SightTests - _tests, _evaluated);
        }

        private ChainStart? _from;

        /// <summary>The pose the chain starts from: where finishing says (<see cref="ChainStart.Pose"/>), else the one it was begun with.
        /// Only the first take's choice and the path into it read it; every candidate was made and judged from the pose begun with.</summary>
        private Shot? Present => _from?.Pose ?? _present;
        private readonly Dictionary<(Candidate, int, TakeMove?, (float, System.Numerics.Vector3), Shot?), float> _starts = [];

        private List<List<Group>>? _byStart;
        private readonly Dictionary<Group, int[]> _order = [];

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
                        WayOn(g, k);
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
        /// next.</summary>
        private void WayOn(Group g, int k)
        {
            var n = _moments.Count;
            var (c, sg, ng) = (g.Candidates[k], _suffix[g], _next[g]);
            if (c.Dead || !c.Judged)
            {
                (sg[k], ng[k]) = (float.PositiveInfinity, (null, -1));
                return;
            }
            var (v, via) = (float.PositiveInfinity, ((Group?)null, -1));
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
                        var sum = b + Price(c, q.Candidates[kq]);
                        if (sum < v || sum == v && (qi < vq || qi == vq && kq < vk))
                            (v, via, vq, vk) = (sum, (q, kq), qi, kq);
                    }
                }
            }
            (sg[k], ng[k]) = (v + c.Cost, via);
        }

        /// <summary>Every candidate it made and didn't price out, cheapest first: where the driver's net looks for a pose to cut to.</summary>
        public IEnumerable<CameraTake> ByCost() => _groups.SelectMany(g => g.All).Where(c => !c.Dead).OrderBy(c => c.Cost).Select(c => c.Take);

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
            if (!_priced.TryGetValue((a, b), out var cost))
            {
                _evaluated++;
                _priced[(a, b)] = cost = LinkCost(a, b, _field.Arena, _scratch);
            }
            return cost;
        }

        /// <summary>
        /// The chain: the search run here if it hasn't been, then the start's transitions priced from <paramref name="from"/> (the tick the
        /// plan is really left on, and the move it runs on meanwhile); the cheapest first take with its way on chosen. Null where there are
        /// no moments.
        /// </summary>
        public CameraChainPlan? Finish(ChainStart? from)
        {
            if (_cancelled)
                throw new InvalidOperationException("a cancelled plan is never finished");
            if (Done)
                return Result;
            _from = from;
            WithMemo(() =>
            {
                if (!_searched)
                    Searching();
                Finishing();
            });
            Done = true;
            return Result;
        }

        private readonly Dictionary<SightKey, CameraSight> _memo = [];

        private List<(Group G, Candidate C)> Choose(ChainStart? from)
        {
            var (least, first) = (float.PositiveInfinity, ((Group?)null, -1));
            foreach (var g in _groups.Where(g => g.First == 0))
            {
                var sg = _suffix[g];
                for (var k = 0; k < sg.Length; k++)
                {
                    if (float.IsPositiveInfinity(sg[k]))
                        continue;
                    var key = (g.Candidates[k], from?.Tick ?? _now, from?.Move, from?.Carry ?? default, from?.Pose);
                    if (!_starts.TryGetValue(key, out var start))
                    {
                        _evaluated++;
                        _starts[key] = start = StartCost(g, g.Candidates[k], _now, Present, from, _field.Arena, _scratch);
                    }
                    var v = start + sg[k];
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
