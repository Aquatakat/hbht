using System.Globalization;
using System.Text;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;

/// <summary>
/// <c>camera plan --chain</c>: the chain (docs/battle-camera-design.md, section 9) for each sequence of watching, dry, beside what the
/// present camera did at each strike, with a summary for both.
/// </summary>
internal static partial class PlanReport
{
    private sealed partial class Planner
    {
        public bool Chain { get; init; }

        /// <summary>Plan each chain unthinned too, and count where the two differ.</summary>
        public bool ThinCheck { get; init; }

        // The sequence open.
        private int _chainBegin, _cutsAtBegin;
        private CameraChainPlan? _chainPlan;
        private bool _chainComplete, _chainReplanned;
        private float? _presentYaw, _chainYaw;
        private float? _presentStrikeYaw, _chainStrikeYaw;
        private readonly List<string> _strikeLines = [];
        private SideStats _seqPresent = new(), _seqChain = new();

        // Over the segment.
        private readonly SideStats _tapePresent = new(), _tapeChain = new();
        private readonly List<int> _takesPerSeq = [], _momentsPerTake = [];
        private readonly Dictionary<TakeMove, int> _moves = [];
        private readonly Dictionary<int, int> _chainPitches = [];
        private readonly Dictionary<string, float> _chainTerms = [];
        private readonly List<int> _chainSight = [], _chainEvaluated = [], _chainPasses = [];
        private readonly List<string> _corners = [];
        private int _plans, _replansDiffering, _thinSame, _thinDiffer;
        private float _thinWorst;

        private sealed class SideStats
        {
            public readonly List<float> BetweenStrikes = [];
            public float Whole;
            public int Cuts, Short, Strikes, Unseen;

            public void Add(SideStats s)
            {
                BetweenStrikes.AddRange(s.BetweenStrikes);
                (Whole, Cuts, Short, Strikes, Unseen) = (Whole + s.Whole, Cuts + s.Cuts, Short + s.Short, Strikes + s.Strikes, Unseen + s.Unseen);
            }

            public string Line(bool shorts) => string.Create(CultureInfo.InvariantCulture,
                $"yaw between strikes {(BetweenStrikes.Count == 0 ? "-" : string.Join(" ", BetweenStrikes.Select(x => x.ToString("F0", CultureInfo.InvariantCulture))))}"
                + $" (largest {(BetweenStrikes.Count == 0 ? 0 : BetweenStrikes.Max()):F0}°); whole yaw {Whole:F0}°; cuts {Cuts}; "
                + $"{(shorts ? $"short of time {Short}; " : "")}strikes {Strikes}, target unseen {Unseen}");

            public string Row(bool shorts) => string.Create(CultureInfo.InvariantCulture,
                $"strike pairs {BetweenStrikes.Count}, median {Median(BetweenStrikes):F0}°, largest {(BetweenStrikes.Count == 0 ? 0 : BetweenStrikes.Max()):F0}°, "
                + $"over 30° {BetweenStrikes.Count(x => x > 30)}; whole yaw {Whole:F0}°; cuts {Cuts}; {(shorts ? $"short of time {Short}; " : "")}strikes {Strikes}, target unseen {Unseen}");
        }

        private void ChainBegin(BattleDrawing drawing, BattleTimeline tl)
        {
            if (!Chain)
                return;
            _chainBegin = tl.Now;
            _cutsAtBegin = drawing.Director.Camera.Cuts;
            _chainPlan = null;
            _chainComplete = _chainReplanned = false;
            _presentYaw = _chainYaw = _presentStrikeYaw = _chainStrikeYaw = null;
            _strikeLines.Clear();
            (_seqPresent, _seqChain) = (new(), new());
        }

        private void ChainTick(BattleDrawing drawing, BattleTimeline tl, long offset)
        {
            if (!Chain)
                return;
            var c = drawing.Composer;
            if (_chainPlan is null && (tl.Complete || tl.Now - _chainBegin >= 12))
            {
                _chainPlan = MakeChain(drawing, tl, offset, "plan");
                _chainComplete = tl.Complete;
            }
            else if (_chainPlan is not null && !_chainComplete && !_chainReplanned && tl.Complete)
            {
                _chainReplanned = true;
                var again = MakeChain(drawing, tl, offset, null);
                if (again is not null && Signature(again) != Signature(_chainPlan))
                {
                    _replansDiffering++;
                    if (_shown)
                        PrintChain(again, offset, $"replanned at {T(tl.Now, offset)}, the timeline complete; it differs");
                }
                _chainPlan = again ?? _chainPlan;
            }
            var present = Shown(drawing);
            var chain = _chainPlan?.At(tl.Now) ?? present;
            if (present is { } p)
            {
                if (_presentYaw is { } y)
                    _seqPresent.Whole += MathF.Abs(Shot.Wrap(p.Yaw - y)) * 180 / MathF.PI;
                _presentYaw = p.Yaw;
            }
            if (chain is { } q)
            {
                if (_chainYaw is { } y)
                    _seqChain.Whole += MathF.Abs(Shot.Wrap(q.Yaw - y)) * 180 / MathF.PI;
                _chainYaw = q.Yaw;
            }
            if (_arena is not { } field)
                return;
            foreach (var r in tl.Actions.SelectMany(a => a.Results).Where(r => r.Strike == tl.Now))
            {
                if ((r.TargetAt ?? c.BodyAt(r.Target, tl.Now)) is not { } at)
                    continue;
                var subject = new ShotSubject(at, r.Target.Body.ScaledRadius);
                var bodies = field.BodiesAt(tl.Now);
                var pSeen = present is { } ps ? field.Arena.Sees(ps, subject, bodies) : CameraRefusal.TargetOutOfFrame;
                var cSeen = chain is { } cs ? field.Arena.Sees(cs, subject, bodies) : CameraRefusal.TargetOutOfFrame;
                Count(_seqPresent, present, pSeen, ref _presentStrikeYaw);
                Count(_seqChain, chain, cSeen, ref _chainStrikeYaw);
                var source = r.Source is null ? "-" : Name(r.Source);
                _strikeLines.Add($"    strike {T(tl.Now, offset)} {source} → {Name(r.Target)}: present {Brief(present)} {Seen(pSeen)}; chain {Brief(chain)} {Seen(cSeen)}");
                if (cSeen is { } why)
                    _corners.Add($"{segment} {T(tl.Now, offset)}: the chain's pose {Brief(chain)} doesn't see {Name(r.Target)} ({why}) at {source}'s strike");
            }
        }

        private static void Count(SideStats s, Shot? pose, CameraRefusal? seen, ref float? last)
        {
            s.Strikes++;
            if (seen is not null)
                s.Unseen++;
            if (pose is not { } p)
                return;
            if (last is { } y)
                s.BetweenStrikes.Add(MathF.Abs(Shot.Wrap(p.Yaw - y)) * 180 / MathF.PI);
            last = p.Yaw;
        }

        private void ChainEnd(BattleDrawing? drawing, long offset)
        {
            if (!Chain)
                return;
            if (drawing is not null)
                _seqPresent.Cuts = drawing.Director.Camera.Cuts - _cutsAtBegin;
            if (_chainPlan is { } plan)
            {
                _seqChain.Cuts = plan.Transitions.Count(x => x.Cut);
                _seqChain.Short = plan.Transitions.Count(x => x.Short > 0 && !x.Cut);
                _takesPerSeq.Add(plan.Takes.Count);
                foreach (var take in plan.Takes)
                {
                    _momentsPerTake.Add(take.Last - take.First + 1);
                    _moves[take.Take.Move] = _moves.GetValueOrDefault(take.Take.Move) + 1;
                    var deg = (int)MathF.Round(take.Take.From.Pitch * 180 / MathF.PI);
                    _chainPitches[deg] = _chainPitches.GetValueOrDefault(deg) + 1;
                }
                foreach (var term in plan.Terms)
                    _chainTerms[term.Name] = _chainTerms.GetValueOrDefault(term.Name) + term.Cost;
                for (var i = 0; i < plan.Transitions.Count; i++)
                {
                    var tr = plan.Transitions[i];
                    if (tr.Turn > 60 || tr.Short > 0 || tr.Cut)
                        _corners.Add(string.Create(CultureInfo.InvariantCulture,
                            $"{segment} {T(tr.Leave, offset)}: transition into take {i + 1} of sequence {_sequence}, {Transition(tr)}"));
                }
            }
            _tapePresent.Add(_seqPresent);
            _tapeChain.Add(_seqChain);
            if (!_shown)
                return;
            foreach (var line in _strikeLines)
                Console.WriteLine(line);
            Console.WriteLine($"    present: {_seqPresent.Line(false)}");
            Console.WriteLine($"    chain:   {_seqChain.Line(true)}");
        }

        private CameraChainPlan? MakeChain(BattleDrawing drawing, BattleTimeline tl, long offset, string? print)
        {
            var field = Field(drawing);
            _arena = field;
            var c = drawing.Composer;
            var moments = CameraMoments.Of(tl, c.BodyAt, tuning, drawing.Battle.Combatants);
            var first = tl.Actions.Count > 0 ? tl.Actions[0].Index : 0;
            var present = Shown(drawing);
            var plan = CameraChain.Plan(moments, tl.Now, present, CameraDice.For(_battles, first), field);
            if (plan is null)
                return null;
            _plans++;
            _chainSight.Add(plan.SightTests);
            _chainEvaluated.Add(plan.TransitionsEvaluated);
            _chainPasses.Add(plan.Passes);
            if (ThinCheck)
            {
                var all = CameraChain.Plan(moments, tl.Now, present, CameraDice.For(_battles, first), field, thin: false);
                if (all is not null && MathF.Abs(all.Cost - plan.Cost) < 0.5f)
                    _thinSame++;
                else if (all is not null)
                {
                    _thinDiffer++;
                    _thinWorst = MathF.Max(_thinWorst, plan.Cost - all.Cost);
                    if (_shown)
                        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"    thinning changed the chain: {plan.Cost:F0} thinned, {all.Cost:F0} with all {all.Kept}"));
                }
            }
            if (print is not null && _shown)
                PrintChain(plan, offset, $"chain planned at {T(tl.Now, offset)}{(tl.Complete ? ", the timeline complete" : ", the timeline not yet complete")}");
            return plan;
        }

        private static string Signature(CameraChainPlan p) =>
            string.Join("|", p.Takes.Select(x => $"{x.First}-{x.Last} {x.Take}"));

        private static void PrintChain(CameraChainPlan plan, long offset, string head)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  {head}: {plan.Takes.Count} takes, cost {plan.Cost:F0} ({Terms(plan.Terms)}); {plan.Made} candidates made, {plan.Kept} kept, "
                + $"{plan.SightTests} sight tests, {plan.TransitionsEvaluated} transitions priced, {plan.Passes} passes"));
            if (plan.Start is { } s)
                Console.WriteLine($"    from {Pose(s)}");
            for (var i = 0; i < plan.Takes.Count; i++)
            {
                var tr = plan.Transitions[i];
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"    → {Transition(tr)}; leaves {T(tr.Leave, offset)}, arrives {T(tr.Arrive, offset)}"));
                var take = plan.Takes[i];
                var (held, to) = plan.Held(i);
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"    take {i + 1}: moments {take.First + 1}{(take.Last > take.First ? $"–{take.Last + 1}" : "")}, {take.Take.Move}, span {T(take.Take.Start, offset)} to {T(take.Take.End, offset)}, "
                    + $"held {T(held, offset)} to {(to is { } x ? T(x, offset) : "the end")}; {Pose(take.Take.From)} → {Pose(take.Take.To)}; cost {take.Judgement.Cost:F0}: {Terms(take.Judgement.Terms)}"));
            }
        }

        private static string Transition(CameraTransition tr) => string.Create(CultureInfo.InvariantCulture,
            $"turn {tr.Turn:F0}°, travel {tr.Travel:F1}, pitch {tr.PitchChange:F0}°, needs {tr.Need} ticks of {tr.There}{(tr.Cut ? ", a CUT" : tr.Short > 0 ? $", {tr.Short} short" : "")}; cost {tr.Cost:F0}: {Terms(tr.Terms)}");

        private static string Brief(Shot? s) => s is not { } p ? "none" : string.Create(CultureInfo.InvariantCulture,
            $"[yaw {Shot.Wrap(p.Yaw) * 180 / MathF.PI:F0}° pitch {p.Pitch * 180 / MathF.PI:F0}° d {p.Distance:F1}]");

        private static string Seen(CameraRefusal? why) => why is null ? "sees it" : $"doesn't see it ({why})";

        private void ChainSummary(StringBuilder sb)
        {
            if (!Chain)
                return;
            sb.AppendLine($"  present camera, while watching: {_tapePresent.Row(false)}");
            sb.AppendLine($"  chain:                          {_tapeChain.Row(true)}");
            sb.AppendLine(CultureInfo.InvariantCulture, $"  chain plans {_plans} ({_replansDiffering} replanned on completing and differing); takes a sequence: {Dist(_takesPerSeq)}; moments a take: {Dist(_momentsPerTake)}");
            sb.AppendLine("  moves: " + string.Join(", ", _moves.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value}")));
            sb.AppendLine("  start pitches: " + string.Join(", ", _chainPitches.OrderBy(k => k.Key).Select(k => $"{k.Key}° {k.Value}")));
            var all = _chainTerms.Values.Sum();
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"  the plans' cost by term, in all {all:F0}: ") + string.Join(", ", _chainTerms.OrderByDescending(k => k.Value)
                .Select(k => string.Create(CultureInfo.InvariantCulture, $"{k.Key} {k.Value:F0}"))));
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"  a plan: sight tests median {Median([.. _chainSight.Select(x => (float)x)]):F0}, most {(_chainSight.Count == 0 ? 0 : _chainSight.Max())}; ")
                + string.Create(CultureInfo.InvariantCulture, $"transitions priced median {Median([.. _chainEvaluated.Select(x => (float)x)]):F0}, most {(_chainEvaluated.Count == 0 ? 0 : _chainEvaluated.Max())}; passes most {(_chainPasses.Count == 0 ? 0 : _chainPasses.Max())}"));
            if (ThinCheck)
                sb.AppendLine(CultureInfo.InvariantCulture, $"  thinning: the same chain cost in {_thinSame} plans, different in {_thinDiffer} (worst {_thinWorst:F1} more)");
            sb.AppendLine($"  the chain's corners ({_corners.Count}):");
            foreach (var c in _corners)
                sb.AppendLine("    " + c);
        }

        private static string Dist(List<int> v) => string.Join(", ", v.GroupBy(n => n).OrderBy(g => g.Key).Select(g => $"{g.Key}: {g.Count()}"));
    }
}
