using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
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

        /// <summary>With <c>--chain-json</c>: the sequences written for a picture, shared by every tape's planner.</summary>
        public JsonArray? ChainJson { get; init; }

        // The sequence open.
        private int _chainBegin, _cutsAtBegin;
        private CameraChainPlan? _chainPlan;
        private bool _chainComplete, _chainReplanned;
        private float? _presentYaw, _chainYaw;
        private float? _presentStrikeYaw, _chainStrikeYaw;
        private readonly List<string> _strikeLines = [];
        private SideStats _seqPresent = new(), _seqChain = new();
        private Shot? _presentLast, _chainLast;
        private int _presentRun, _chainRun;
        private JsonArray? _jsonStrikes, _jsonSamples;
        private int _jsonBegin;
        private long _jsonOffset;

        // Over the segment.
        private readonly SideStats _tapePresent = new(), _tapeChain = new();

        /// <summary>The chain's drivers seen (one a battle), whose first plans' lateness the summary gives under CameraTuning.Planner 1.</summary>
        private readonly HashSet<CameraDriver> _drivers = [];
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

            /// <summary>Drawn ticks at rest while watching (the pose as the tick before's, <see cref="Still"/>), and the longest stretch of them.</summary>
            public int Rest, Longest;

            public void Add(SideStats s)
            {
                BetweenStrikes.AddRange(s.BetweenStrikes);
                (Whole, Cuts, Short, Strikes, Unseen) = (Whole + s.Whole, Cuts + s.Cuts, Short + s.Short, Strikes + s.Strikes, Unseen + s.Unseen);
                (Rest, Longest) = (Rest + s.Rest, Math.Max(Longest, s.Longest));
            }

            public string Line(bool shorts) => string.Create(CultureInfo.InvariantCulture,
                $"yaw between strikes {(BetweenStrikes.Count == 0 ? "-" : string.Join(" ", BetweenStrikes.Select(x => x.ToString("F0", CultureInfo.InvariantCulture))))}"
                + $" (largest {(BetweenStrikes.Count == 0 ? 0 : BetweenStrikes.Max()):F0}°); whole yaw {Whole:F0}°; cuts {Cuts}; "
                + $"{(shorts ? $"short of time {Short}; " : "")}strikes {Strikes}, target unseen {Unseen}; at rest {Rest} ticks, longest {Longest}");

            public string Row(bool shorts) => string.Create(CultureInfo.InvariantCulture,
                $"strike pairs {BetweenStrikes.Count}, median {Median(BetweenStrikes):F0}°, largest {(BetweenStrikes.Count == 0 ? 0 : BetweenStrikes.Max()):F0}°, "
                + $"over 30° {BetweenStrikes.Count(x => x > 30)}; whole yaw {Whole:F0}°; cuts {Cuts}; {(shorts ? $"short of time {Short}; " : "")}strikes {Strikes}, target unseen {Unseen}; at rest {Rest} ticks, longest {Longest}");
        }

        // At rest: yaw and pitch within 1e-4 rad (0.006°) of the tick before's, the distance and the aim within 0.001 units.
        private static bool Still(Shot a, Shot b) => MathF.Abs(Shot.Wrap(a.Yaw - b.Yaw)) < 1e-4f && MathF.Abs(a.Pitch - b.Pitch) < 1e-4f
            && MathF.Abs(a.Distance - b.Distance) < 1e-3f && System.Numerics.Vector3.Distance(a.Aim, b.Aim) < 1e-3f;

        private static void Rest(SideStats s, Shot? pose, ref Shot? last, ref int run)
        {
            if (pose is { } p && last is { } l && Still(p, l))
            {
                s.Rest++;
                s.Longest = Math.Max(s.Longest, ++run);
            }
            else
                run = 0;
            last = pose;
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
            (_presentLast, _chainLast, _presentRun, _chainRun) = (null, null, 0, 0);
            _jsonStrikes = _jsonSamples = null;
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
            Rest(_seqPresent, present, ref _presentLast, ref _presentRun);
            if (_chainPlan is not null)
                Rest(_seqChain, chain, ref _chainLast, ref _chainRun);
            if (ChainJson is not null && _shown)
            {
                if (_jsonSamples is null)
                    (_jsonSamples, _jsonStrikes, _jsonBegin, _jsonOffset) = ([], [], tl.Now, offset);
                if ((tl.Now - _jsonBegin) % 6 == 0)
                    _jsonSamples.Add(Sample(drawing, tl, offset, present, chain));
            }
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
            var strikesNow = tl.Actions.SelectMany(a => a.Results).Where(r => r.Strike == tl.Now).ToList();
            var lead = field.Arena.Tuning.ChainLead;
            _recent.Enqueue((tl.Now, present, chain, field.BodiesAt(tl.Now)));
            while (_recent.Count > lead + 1)
                _recent.Dequeue();
            foreach (var r in strikesNow)
            {
                if ((r.TargetAt ?? c.BodyAt(r.Target, tl.Now)) is not { } at)
                    continue;
                var subject = new ShotSubject(at, r.Target.Body.ScaledRadius);
                var bodies = field.BodiesAt(tl.Now);
                _strikeLines.Add(Watch(field, r, at, present, bodies, offset, tl.Now, false));
                if (_chainPlan is not null) _strikeLines.Add(Watch(field, r, at, chain, bodies, offset, tl.Now, true));
                var pSeen = present is { } ps ? field.Arena.Sees(ps, subject, bodies) : CameraRefusal.TargetOutOfFrame;
                var cSeen = chain is { } cs ? field.Arena.Sees(cs, subject, bodies) : CameraRefusal.TargetOutOfFrame;
                Count(_seqPresent, present, pSeen, ref _presentStrikeYaw);
                Count(_seqChain, chain, cSeen, ref _chainStrikeYaw);
                var source = r.Source is null ? "-" : Name(r.Source);
                _jsonStrikes?.Add(new JsonObject
                {
                    ["tick"] = Ticks(tl.Now, offset),
                    ["source"] = r.Source is null ? null : Who(r.Source),
                    ["target"] = Who(r.Target),
                    ["kind"] = r.Kind.ToString(),
                });
                _strikeLines.Add($"    strike {T(tl.Now, offset)} {source} → {Name(r.Target)}: present {Pic(present, at)} {Seen(pSeen)}{(present is { } pv ? $" shows {field.Arena.Showing(pv, subject, bodies).Shows * 7:F0}/7, bystanders {Clutter(pv, bodies, r):F1}°" : "")}; chain {Pic(chain, at)} {Seen(cSeen)}");
                if (cSeen is not null && chain is { } cp2 && _judgedAs.TryGetValue(r.Beat, out var ja))
                {
                    var asPlanned = ja.At is { } pat ? field.Arena.Sees(cp2, new ShotSubject(pat, r.Target.Body.ScaledRadius), ja.Bodies) : null;
                    var moved = string.Join(", ", ja.Bodies.Select(b => (b, now: bodies.FirstOrDefault(x => x.Body == b.Body))).Where(p => p.now.Body is not null && System.Numerics.Vector3.Distance(p.b.At, p.now.At) > 0.05f)
                        .Select(p => string.Create(CultureInfo.InvariantCulture, $"{Name(p.b.Body)} {System.Numerics.Vector3.Distance(p.b.At, p.now.At):F2}")));
                    _strikeLines.Add(string.Create(CultureInfo.InvariantCulture, $"    as planned at {T(ja.Now, offset)} ({ja.Passes} passes): target {(ja.At is { } qa ? System.Numerics.Vector3.Distance(qa, at) : -1):F2} from where it is, {(asPlanned is null ? "seen" : $"unseen ({asPlanned})")} with the bodies as planned; bodies moved since: {moved}"));
                }
                if (cSeen is { } why)
                    _corners.Add($"{segment} {T(tl.Now, offset)}: the chain's pose {Brief(chain)} doesn't see {Name(r.Target)} ({why}) at {source}'s strike");
            }
        }

        // The present poses and the bodies of the last ChainLead ticks, for the attacker through its wind-up.
        private readonly Queue<(int Tick, Shot? Present, Shot? Chain, IReadOnlyList<CameraBody> Bodies)> _recent = new();

        private readonly Dictionary<Beat, (System.Numerics.Vector3? At, IReadOnlyList<CameraBody> Bodies, int Passes, int Now)> _judgedAs = [];

        /// <summary>
        /// A strike as the present camera showed it, for the survey: the eye's distance from the struck, how much of it showed, the
        /// attacker's showing at the strike, and the share of the lead before it (<see cref="CameraTuning.ChainLead"/>) it was unseen.
        /// </summary>
        private string Watch(CameraField field, ScheduledResult r, System.Numerics.Vector3 at, Shot? present, IReadOnlyList<CameraBody> bodies, long offset, int now, bool ofChain)
        {
            var a = field.Arena;
            var I = CultureInfo.InvariantCulture;
            if (present is not { } p)
                return $"    {(ofChain ? "chainwatch" : "watch")} {T(now, offset)} no pose";
            var tShows = a.Showing(p, new ShotSubject(at, r.Target.Body.ScaledRadius), bodies).Shows * 7;
            var line = string.Create(I, $"    {(ofChain ? "chainwatch" : "watch")} {T(now, offset)} {(r.Source is null ? "-" : Name(r.Source))} > {Name(r.Target)}: eye-target {System.Numerics.Vector3.Distance(p.Eye, at):F1} target {tShows:F0}/7");
            if (r.Source is not { } src || src == r.Target)
                return line + " self";
            var srcAt = r.SourceAt ?? field.Place(src, now);
            if (srcAt is not { } s)
                return line + " source -";
            var apart = new System.Numerics.Vector2(s.X - at.X, s.Z - at.Z).Length();
            var radius = src.Body.ScaledRadius;
            string Of(Shot pose, System.Numerics.Vector3 where, IReadOnlyList<CameraBody> bs)
            {
                var sub = new ShotSubject(where, radius);
                if (!a.Framed(pose, sub))
                    return "out";
                return (a.Showing(pose, sub, bs).Shows * 7).ToString("F0", I);
            }
            var atStrike = Of(p, s, bodies);
            var (unseen, n) = (0, 0);
            foreach (var (tick, pp, cp, bs) in _recent)
            {
                if (tick >= now || tick < now - field.Arena.Tuning.ChainLead || (ofChain ? cp : pp) is not { } q)
                    continue;
                var w = bs.FirstOrDefault(b => b.Body == src);
                if (w.Body is null)
                    continue;
                n++;
                var k = Of(q, w.At, bs);
                if (k == "out" || int.Parse(k, I) < 4)
                    unseen++;
            }
            return line + string.Create(I, $" apart {apart:F1} source {atStrike} lead-unseen {(n == 0 ? 0 : unseen / (float)n):F2}");
        }

        private string Clutter(Shot pose, IReadOnlyList<CameraBody> bodies, ScheduledResult r) =>
            string.Join("+", bodies.Where(x => x.Body != r.Target && x.Body != r.Source).Select(x => CameraScorer.Clutter(_arena!.Arena.ShareOfPicture(pose, x), _arena.Arena.Tuning))
                .Where(c => c > 0.05f).OrderByDescending(c => c).Select(c => c.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)));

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
            if (drawing is not null)
                _drivers.Add(drawing.Director.Driver);
            if (ChainJson is not null && _jsonSamples is not null)
                ChainJson.Add(SequenceJson(_chainPlan));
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
            // As the plan judged each strike: its target and the bodies where the composer had them then.
            foreach (var s in moments.SelectMany(m => m.Strikes))
                _judgedAs[s.Beat] = (s.TargetAt ?? field.Place(s.Target, s.Tick), field.BodiesAt(s.Tick), plan.Passes, plan.Now);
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

        /// <summary>A pose at a strike: its yaw, pitch and distance, its aim, and the eye's distance to the target.</summary>
        private static string Pic(Shot? s, System.Numerics.Vector3 at) => s is not { } p ? "none" : string.Create(CultureInfo.InvariantCulture,
            $"[yaw {Shot.Wrap(p.Yaw) * 180 / MathF.PI:F0}° pitch {p.Pitch * 180 / MathF.PI:F0}° d {p.Distance:F1} aim ({p.Aim.X:F1}, {p.Aim.Y:F1}, {p.Aim.Z:F1}) aim to target {System.Numerics.Vector3.Distance(p.Aim, at):F1} eye to target {System.Numerics.Vector3.Distance(p.Eye, at):F1}]");

        private static string Seen(CameraRefusal? why) => why is null ? "sees it" : $"doesn't see it ({why})";

        // --chain-json: what a picture of both cameras from above needs. Ticks are {session, drawn}; yaw and pitch in degrees; takes
        // numbered from 1 as the printout does, 0 the pose the plan starts from.
        private static JsonObject Ticks(int drawn, long offset) => new() { ["session"] = drawn + offset, ["drawn"] = drawn };

        private static JsonObject Who(Combatant c) => new() { ["name"] = c.Sheet.Name, ["slot"] = c.Slot };

        private static JsonArray Vec(System.Numerics.Vector3 v) => [Math.Round(v.X, 3), Math.Round(v.Y, 3), Math.Round(v.Z, 3)];

        private static JsonObject? PoseJson(Shot? s) => s is not { } p ? null : new JsonObject
        {
            ["aim"] = Vec(p.Aim),
            ["yaw"] = Math.Round(Shot.Wrap(p.Yaw) * 180 / MathF.PI, 2),
            ["pitch"] = Math.Round(p.Pitch * 180 / MathF.PI, 2),
            ["distance"] = Math.Round(p.Distance, 3),
            ["eye"] = Vec(p.Eye),
        };

        private JsonObject Sample(BattleDrawing drawing, BattleTimeline tl, long offset, Shot? present, Shot? chain)
        {
            var bodies = new JsonArray();
            foreach (var b in drawing.Battle.Combatants)
            {
                if (drawing.Composer.BodyAt(b, tl.Now) is not { } at)
                    continue;
                bodies.Add(new JsonObject
                {
                    ["name"] = b.Sheet.Name, ["slot"] = b.Slot, ["party"] = b.Party,
                    ["x"] = Math.Round(at.X, 3), ["z"] = Math.Round(at.Z, 3), ["y"] = Math.Round(at.Y, 3),
                });
            }
            var c = PoseJson(chain);
            if (c is not null && _chainPlan is { } plan)
            {
                var n = -1;
                for (var i = 0; i < plan.Transitions.Count; i++)
                {
                    if (plan.Transitions[i].Leave <= tl.Now)
                        n = i;
                }
                if (n < 0)
                    c["in"] = 0;
                else if (!plan.Transitions[n].Cut && tl.Now < plan.Transitions[n].Arrive)
                    c["between"] = new JsonArray(n, n + 1);
                else
                    c["in"] = n + 1;
            }
            else if (c is not null)
                c["unplanned"] = true;
            return new JsonObject { ["tick"] = Ticks(tl.Now, offset), ["bodies"] = bodies, ["present"] = PoseJson(present), ["chain"] = c };
        }

        private JsonObject SequenceJson(CameraChainPlan? plan)
        {
            var o = _jsonOffset;
            var takes = new JsonArray();
            var transitions = new JsonArray();
            if (plan is not null)
            {
                for (var i = 0; i < plan.Takes.Count; i++)
                {
                    var take = plan.Takes[i];
                    var (held, to) = plan.Held(i);
                    takes.Add(new JsonObject
                    {
                        ["take"] = i + 1,
                        ["moments"] = new JsonArray(take.First + 1, take.Last + 1),
                        ["move"] = take.Take.Move.ToString(),
                        ["span"] = new JsonArray(Ticks(take.Take.Start, o), Ticks(take.Take.End, o)),
                        ["held"] = new JsonArray(Ticks(held, o), to is { } x ? Ticks(x, o) : null),
                        ["ready"] = Ticks(take.Ready, o),
                        ["due"] = Ticks(take.Due, o),
                        ["from"] = PoseJson(take.Take.From),
                        ["to"] = PoseJson(take.Take.To),
                        ["cost"] = Math.Round(take.Judgement.Cost, 2),
                    });
                    var tr = plan.Transitions[i];
                    transitions.Add(new JsonObject
                    {
                        ["into"] = i + 1,
                        ["leaves"] = Ticks(tr.Leave, o),
                        ["arrives"] = Ticks(tr.Arrive, o),
                        ["turn"] = Math.Round(tr.Turn, 2),
                        ["travel"] = Math.Round(tr.Travel, 3),
                        ["needs"] = tr.Need,
                        ["there"] = tr.There,
                        ["cut"] = tr.Cut,
                        ["cost"] = Math.Round(tr.Cost, 2),
                    });
                }
            }
            return new JsonObject
            {
                ["segment"] = segment,
                ["sequence"] = _sequence,
                ["begins"] = Ticks(_chainBegin, o),
                ["ends"] = _jsonSamples is { Count: > 0 } s ? s[^1]!["tick"]!.DeepClone() : null,
                ["planned"] = plan is null ? null : Ticks(plan.Now, o),
                ["start"] = PoseJson(plan?.Start),
                ["strikes"] = _jsonStrikes,
                ["takes"] = takes,
                ["transitions"] = transitions,
                ["samples"] = _jsonSamples,
            };
        }

        public static void WriteChainJson(JsonArray sequences, string file) =>
            File.WriteAllText(file, new JsonObject { ["sequences"] = sequences, ["sampleEvery"] = 6 }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

        private void ChainSummary(StringBuilder sb)
        {
            if (!Chain)
                return;
            sb.AppendLine($"  present camera, while watching: {_tapePresent.Row(false)}");
            sb.AppendLine($"  chain:                          {_tapeChain.Row(true)}");
            var late = _drivers.SelectMany(d => d.FirstLate).Order().ToList();
            if (late.Count > 0)
                sb.AppendLine($"  driven camera: first plans late {string.Join(" ", late)} (median {late[late.Count / 2]}); plans {_drivers.Sum(d => d.Plans)}, "
                    + $"none kept for a moment joined to one after {_drivers.Sum(d => d.JoinedDropped)}; most work a tick {(_drivers.Count > 0 ? _drivers.Max(d => d.MostWork.Planned) : 0)} (in a tick nothing hurried {(_drivers.Count > 0 ? _drivers.Max(d => d.MostOrdinary) : 0)}, a step at most {(_drivers.Count > 0 ? _drivers.Max(d => d.MostStep) : 0)}, no path behind kept takes {_drivers.Sum(d => d.NoPath)}); "
                    + $"hurried {_drivers.Sum(d => d.Hurried)} (replans finished late by {string.Join(" ", _drivers.SelectMany(d => d.HurriedLate).Order())}); its cuts: "
                    + string.Join(" | ", _drivers.SelectMany(d => d.CutNotes))
                    + $"; strikes no take was for {_drivers.Sum(d => d.UnplannedNotes.Count)}: " + string.Join(" | ", _drivers.SelectMany(d => d.UnplannedNotes))
                    + $"; plans in place empty {_drivers.Sum(d => d.EmptyNotes.Count)}: " + string.Join(" | ", _drivers.SelectMany(d => d.EmptyNotes))
                    + $"; hurried late {string.Join(" ", _drivers.SelectMany(d => d.HurriedLate))}");
            // Plans searched apart (PlannerThread 1 and 2): a line each as it landed, for measuring.
            foreach (var x in _drivers.SelectMany(d => d.Landings))
                sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"  LANDED began {x.Began} landed {x.Landed} moments {x.Moments} search {x.SearchMs:F2} ms finish {x.FinishMs:F3} ms since {x.SinceMs:F2} ms capped {x.Capped}"));
            if (_drivers.Any(d => d.FreezeMs.Count > 0))
                sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"  apart: searches cancelled {_drivers.Sum(d => d.SearchesCancelled)}, capped {_drivers.Sum(d => d.Capped)}; FREEZE ms {string.Join(" ", _drivers.SelectMany(d => d.FreezeMs).Select(m => m.ToString("F3", CultureInfo.InvariantCulture)))}"));
            lock (CameraChain.Planning.Calibration)
                sb.AppendLine("  planning: largest step by phase " + string.Join(", ", CameraChain.Planning.LargestStep.OrderBy(k => k.Key).Select(k => $"{k.Key}: {k.Value}"))
                    + "; ms by phase " + string.Join(", ", CameraChain.Planning.Calibration.OrderBy(k => k.Key).Select(k => string.Create(CultureInfo.InvariantCulture, $"{k.Key}: {k.Value.Ms:F0} ms {k.Value.Work} work")))
                    + string.Create(CultureInfo.InvariantCulture, $"; slowest tick {(_drivers.Count > 0 ? _drivers.Max(d => d.Slowest.Ms) : 0):F1} ms; planning ticks over 20 ms {_drivers.Sum(d => d.PlanningTicks.Count(x => x.Ms > 20))} of {_drivers.Sum(d => d.PlanningTicks.Count)}"));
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
