using System.Globalization;
using System.Text;
using HBHT.Core.Combat;
using HBHT.Core.Recording;
using HBHT.Plugins;

/// <summary>
/// <c>hbht camera plan</c>: a recording replayed headless on its own path (<c>camera replay --same-path</c>), printing for each
/// sequence of watching the moments the camera must show (docs/systems/battle-camera.md, section 6), as known when it began and again
/// each time the timeline changed them. With <c>--verify</c>, the timeline's checks over the tape (<see cref="TimelineCheck"/>).
/// </summary>
internal static partial class PlanReport
{
    public const string Usage = """
          hbht camera plan <recording> [--segment <n>] [--from <tick>] [--to <tick>] [--verify] [--score]
                           [--chain [--chain-json <file>]]
                           [--trek-camera ...] [--battle-camera ...]
                                               a recording replayed as camera replay --same-path does, printing for
                                               each stretch of watching (from the player committing an action to
                                               their next turn opening) the moments the battle camera must show, as
                                               known when it began and each time the timeline changed them; every
                                               tick as session/drawn. --from and --to are session ticks.
                                               --battle-camera's numbers set the moments' thresholds (MomentClose,
                                               MomentWalk, MomentFar, MomentWiden). --verify holds the
                                               timeline against what the tape then draws: every result in a bin,
                                               BodyAt at each strike, the version's rises, every result in one moment.
                                               --score prints for each moment the take the planner chooses for it
                                               alone (its move, start and end pose, cost by term), the candidates
                                               made and kept and the sight tests spent; at each strike how the pose the
                                               present camera had scores beside the best candidate's; and a summary.
                                               --battle-camera's Take* numbers set the scorer's.
                                               --chain plans the chain for each sequence (section 9 of
                                               docs/systems/battle-camera.md) once the timeline is complete or 12
                                               ticks in, from the present camera's pose then, and again when it
                                               completes if it wasn't; prints its takes and transitions, at each
                                               strike both cameras' poses and whether each sees the target, a
                                               summary for both and the chain's corners (turns over 60°, short of
                                               time, cuts, targets unseen). --battle-camera's Chain* numbers set
                                               it.
                                               --chain-json <file> (implies --chain) writes for each sequence
                                               shown (--from/--to) its strikes, takes and transitions and a
                                               sample every 6 drawn ticks of every body and both cameras' poses
                                               (aim, yaw, pitch, distance, eye), for a picture from above
        """;

    public static int Run(PluginSet plugins, string[] args)
    {
        if (args.Length == 0)
            return Fail(Usage);
        var path = args[0];
        int? segment = null;
        long from = long.MinValue, to = long.MaxValue;
        var verify = false;
        var score = false;
        var chain = false;
        string? chainJson = null;
        var tuning = CameraTuning.Default;
        Func<HBHT.Core.SessionSettings, HBHT.Core.SessionSettings>? retune = null;
        for (var i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--segment" when i + 1 < args.Length && int.TryParse(args[i + 1], CultureInfo.InvariantCulture, out var n):
                    segment = n;
                    i++;
                    break;
                case "--from" when i + 1 < args.Length && long.TryParse(args[i + 1], CultureInfo.InvariantCulture, out var t):
                    from = t;
                    i++;
                    break;
                case "--to" when i + 1 < args.Length && long.TryParse(args[i + 1], CultureInfo.InvariantCulture, out var t):
                    to = t;
                    i++;
                    break;
                case "--verify":
                    verify = true;
                    break;
                case "--score":
                    score = true;
                    break;
                case "--chain":
                    chain = true;
                    break;
                case "--chain-json" when i + 1 < args.Length:
                    chain = true;
                    chainJson = args[++i];
                    break;
                case "--trek-camera" or "--battle-camera" when i + 1 < args.Length:
                    if (args[i] == "--battle-camera")
                        tuning = tuning.Parse(ReplayReport.BattleSpec(args[i + 1]).Numbers);
                    retune = ReplayReport.Retune(retune, args[i], args[++i]);
                    break;
                default:
                    return Fail(Usage);
            }
        }
        var tapes = ReplayReport.Tapes(path, segment);
        if (tapes.Count == 0)
            return Fail($"{path} has no tapes{(segment is null ? "" : $" for segment {segment}")}.");
        var failed = false;
        var json = chainJson is null ? null : new System.Text.Json.Nodes.JsonArray();
        foreach (var tape in tapes)
        {
            var plan = new Planner(Path.GetFileName(tape)[..^SessionTape.TapeSuffix.Length], tuning, from, to, verify) { Score = score, Chain = chain, ChainJson = json };
            var result = TapeReplay.Run(plugins, tape, visit: ReplayPace.Wrap(plan.Visit), retune: retune, samePath: true);
            plan.Done();
            Console.WriteLine(result);
            Console.WriteLine(plan.Summary());
            failed |= plan.Failed || result.PlayerOff > 0;
        }
        if (json is not null)
            Planner.WriteChainJson(json, chainJson!);
        return failed ? 2 : 0;
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }

    /// <summary>One segment's sequences and moments, a session tick at a time.</summary>
    private sealed partial class Planner(string segment, CameraTuning tuning, long from, long to, bool verify)
    {
        private BattleDrawing? _drawing;
        private TimelineCheck? _check;
        private int _battles, _lastDrawn, _skips;
        private readonly List<TimelineCheck> _checks = [];

        // The sequence open, if one is.
        private bool _watching;
        private int _sequence, _version, _changes;
        private string _sign = "";
        private IReadOnlyList<CameraMoment> _plan = [];
        private bool _shown;

        // Counts over the segment.
        private readonly List<int> _perSequence = [];
        private readonly Dictionary<string, int> _shapes = [], _why = [];
        private int _walkedBefore;
        private int _joined, _results, _inOne, _notInOne, _changedSequences;

        public bool Failed => _notInOne > 0 || _checks.Any(c => c.Failures.Count > 0);

        public void Visit(HBHT.Core.Playthrough.PlaythroughHost host, TapeTick tick)
        {
            var drawing = host.Session.Drawing;
            if (drawing != _drawing)
            {
                EndBattle();
                _drawing = drawing;
                if (drawing is null)
                    return;
                _battles++;
                (_liveWas, _shownWas, _aimOpen) = (null, null, null);
                _lastDrawn = int.MinValue;
                _skips = drawing.Skips;
                // The driver's log, asked for on the battle's first tick, which its intro puts before any sequence.
                drawing.Director.Driver.Log ??= new CameraDriverLog();
                if (verify)
                    _check = new TimelineCheck($"{segment} battle {_battles}") { Moments = tuning };
            }
            if (drawing is null || !drawing.FromRecording)
                return;
            var c = drawing.Composer;
            if (c.Drawn == _lastDrawn)
                return;
            _lastDrawn = c.Drawn;
            if (Chain)
                (_measures ??= new CameraMeasures(drawing)).Step(tick.Tick);
            if (_check is { } check)
            {
                check.Pressed = drawing.Skips != _skips;
                check.Step(drawing);
            }
            _skips = drawing.Skips;

            var tl = c.Timeline();
            var offset = tick.Tick - tl.Now;
            // Watching till the next turn's drawing begins. Drawn one after another (the original turns) every action, the turn waited
            // on among them, has its drawn start as soon as it's recorded, ahead of the drawing; so the turn ends the watching only once
            // the drawing has reached its start (under Start Early the turn's start is never ahead of the drawing).
            var watching = c.Live is null && !(tl.Ending?.Turn is not null && c.Actions.Actions[^1].Start is { } turnStart && turnStart <= c.Drawn);
            var shown = tick.Tick >= from && tick.Tick <= to;
            AimTick(drawing, tl, offset);
            OpeningTick(drawing, tl, offset, shown);
            if (watching && !_watching)
            {
                _watching = true;
                _sequence++;
                _changes = 0;
                _version = tl.Version;
                _plan = CameraMoments.Of(tl, c.BodyAt, tuning, drawing.Battle.Combatants);
                _sign = Sign(_plan);
                _shown = shown;
                // The player's own action, walked in their turn: an approach only if its walks still counted.
                _walkedBefore += tl.Actions.Count(a => a.Opened && a.Results.Any(r => r.HoldEnd >= tl.Now)
                    && a.Walks.Any(w => w.Length >= tuning.MomentWalk) && a.Walks.Where(w => w.Length >= tuning.MomentWalk).All(w => w.End < tl.Now));
                if (shown)
                {
                    Console.WriteLine($"sequence {_sequence} ({segment}, battle {_battles}): watching from {T(tl.Now, offset)}, version {tl.Version}"
                        + $"{(tl.Complete ? ", complete" : "")}{Ending(tl)}");
                    Print(_plan, offset);
                }
                ScorePlan(drawing, tl, _plan, offset, _shown);
                ChainBegin(drawing, tl);
            }
            else if (watching && tl.Version != _version)
            {
                _version = tl.Version;
                var plan = CameraMoments.Of(tl, c.BodyAt, tuning, drawing.Battle.Combatants);
                var sign = Sign(plan);
                if (sign != _sign)
                {
                    _changes++;
                    var why = c.TimelineChanged.ToString();
                    _why[why] = _why.GetValueOrDefault(why) + 1;
                    if (_shown)
                    {
                        Console.WriteLine($"  changed at {T(tl.Now, offset)}: version {tl.Version}, {why}{(drawing.Skips != _skipsAtPlan ? ", after a press" : "")}"
                            + $"{(tl.Complete ? ", complete" : "")}{Ending(tl)}");
                        Print(plan, offset);
                    }
                    ScorePlan(drawing, tl, plan, offset, _shown);
                    (_plan, _sign) = (plan, sign);
                }
                _skipsAtPlan = drawing.Skips;
            }
            else if (!watching && _watching)
            {
                EndSequence(tl.Now, offset);
            }
            if (watching)
                ChainTick(drawing, tl, offset);
            if (watching)
            {
                // Each result on the drawn tick the timeline has it strike: in exactly one moment of the plan standing.
                foreach (var r in tl.Actions.SelectMany(a => a.Results).Where(r => r.Strike == tl.Now))
                {
                    _results++;
                    var n = _plan.Sum(m => m.Strikes.Count(s => s.Beat == r.Beat));
                    if (n == 1)
                        _inOne++;
                    else
                        _notInOne++;
                    var moment = _plan.FirstOrDefault(m => m.Strikes.Any(s => s.Beat == r.Beat));
                    if (moment is not null && moment.Arcs.Count(a => a.Strikes.Count > 0) > 1)
                        _joined++;
                    if (moment is not null)
                        ScoreStrike(drawing, tl, moment, r, offset);
                }
            }
        }

        private int _skipsAtPlan;

        // With --chain: the original turns' measures, a battle each (CameraMeasures).
        private CameraMeasures? _measures;
        private readonly List<CameraMeasures> _measured = [];

        private void EndSequence(int now, long offset)
        {
            _watching = false;
            _perSequence.Add(_plan.Count(m => !m.Lull));
            if (_changes > 0)
                _changedSequences++;
            foreach (var m in _plan)
            {
                var shape = m.Lull ? "lull" : m.Shape == CameraShape.None ? "none" : m.Shape.ToString();
                _shapes[shape] = _shapes.GetValueOrDefault(shape) + 1;
            }
            ChainEnd(_drawing, offset);
            if (_shown)
                Console.WriteLine($"  ends at {T(now, offset)}; {_changes} changes\n");
        }

        private void EndBattle()
        {
            if (_watching && _drawing is not null)
                EndSequence(_drawing.Composer.Drawn, 0);
            _arena = null;
            if (_measures is { } measures)
            {
                measures.Done();
                _measured.Add(measures);
                _measures = null;
            }
            if (_check is { } check)
            {
                check.Finish();
                _checks.Add(check);
                _check = null;
            }
        }

        public void Done() => EndBattle();

        public string Summary()
        {
            var sb = new StringBuilder();
            var dist = string.Join(", ", _perSequence.GroupBy(n => n).OrderBy(g => g.Key).Select(g => $"{g.Key}: {g.Count()}"));
            sb.AppendLine($"{segment}: {_battles} battles, {_sequences} sequences; moments by shape (the plan standing at each sequence's end): "
                + string.Join(", ", _shapes.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value}")));
            sb.AppendLine(CultureInfo.InvariantCulture, $"  moments a sequence (lull aside): {dist}");
            sb.AppendLine(CultureInfo.InvariantCulture, $"  results reaching their strike while watching {_results}: in exactly one moment {_inOne}, not {_notInOne}; in a moment with another arc's results {_joined}");
            sb.AppendLine(CultureInfo.InvariantCulture, $"  the player's own actions whose walks ended before the sequence began (no longer approaches): {_walkedBefore}");
            sb.AppendLine($"  moments changed inside a sequence {_why.Values.Sum()} times, in {_changedSequences} sequences: "
                + string.Join(", ", _why.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value}")));
            foreach (var check in _checks)
            {
                sb.AppendLine("  verify " + check);
                foreach (var f in check.Failures.Take(30))
                    sb.AppendLine("    " + f);
                if (check.Failures.Count > 30)
                    sb.AppendLine($"    … and {check.Failures.Count - 30} more");
            }
            ScoreSummary(sb);
            ChainSummary(sb);
            OpeningSummary(sb);
            AimSummary(sb);
            return sb.ToString().TrimEnd();
        }

        private int _sequences => _sequence;

        private static string Ending(BattleTimeline tl) =>
            tl.Ending is null ? "" : tl.Ending.BattleOver ? "; ends: the battle over" : $"; ends: {Name(tl.Ending.Turn!)}'s turn"
            + (tl.TurnOpensBy is { } t ? $", by drawn {t} at the soonest" : "");

        private static string T(int drawn, long offset) => $"{drawn + offset}/{drawn}";

        private static string Name(Combatant c) => $"{c.Sheet.Name} {c.Slot}";

        private static string Sign(IReadOnlyList<CameraMoment> plan)
        {
            var sb = new StringBuilder();
            foreach (var m in plan)
            {
                sb.Append(CultureInfo.InvariantCulture, $"{m.Start}-{m.End} {m.Shape} {m.Lull}|");
                foreach (var s in m.Strikes)
                    sb.Append(CultureInfo.InvariantCulture, $"{s.Tick} {s.Beat.GetHashCode()} {s.Kind};");
                foreach (var w in m.Approach)
                    sb.Append(CultureInfo.InvariantCulture, $"{w.Body.Slot} {w.Start}-{w.End};");
                sb.Append('\n');
            }
            return sb.ToString();
        }

        private static void Print(IReadOnlyList<CameraMoment> plan, long offset)
        {
            var i = 0;
            foreach (var m in plan)
            {
                i++;
                if (m.Lull)
                {
                    Console.WriteLine($"    {i}. lull {T(m.Start, offset)} to {T(m.End, offset)}; subjects {Subjects(m.Subjects.FirstOrDefault())}");
                    continue;
                }
                var arcs = string.Join(", ", m.Arcs.Select(a => $"{a.Action} {(a.Body is null ? "intro" : Name(a.Body))} {(a.Shape == CameraShape.None ? "none" : a.Shape.ToString())}"));
                Console.WriteLine($"    {i}. {(m.Shape == CameraShape.None ? "none" : m.Shape.ToString())}  {T(m.Start, offset)} to {T(m.End, offset)}  (actions {arcs})");
                foreach (var w in m.Approach)
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"       walk   {Name(w.Body)} {T(w.Start, offset)} to {T(w.End, offset)}, {w.Length:F1} units"));
                foreach (var s in m.Strikes)
                {
                    var apart = s.TargetAt is { } ta && s.SourceAt is { } sa ? string.Create(CultureInfo.InvariantCulture, $", {Vector(ta, sa):F1} apart") : "";
                    Console.WriteLine($"       strike {T(s.Tick, offset)} {(s.Source is null ? "-" : Name(s.Source))} → {Name(s.Target)}, {s.Kind}{apart}");
                }
                foreach (var s in m.Subjects)
                    Console.WriteLine($"       at {T(s.Tick, offset)}: {Subjects(s)}");
            }
        }

        private static float Vector(System.Numerics.Vector3 a, System.Numerics.Vector3 b) =>
            System.Numerics.Vector2.Distance(new(a.X, a.Z), new(b.X, b.Z));

        private static string Subjects(CameraSubjects? s) =>
            s is null || s.Bodies.Count == 0 ? "none" : string.Join(", ", s.Bodies.OrderByDescending(b => b.Weight)
                .Select(b => string.Create(CultureInfo.InvariantCulture, $"{Name(b.Body)} {b.Weight:0.#}")));
    }
}
