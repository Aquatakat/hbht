using System.Globalization;
using System.Numerics;
using System.Text;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;

/// <summary><c>camera plan --score</c>: the scorer and candidate takes (docs/systems/battle-camera.md, sections 7 and 8) over a tape.</summary>
internal static partial class PlanReport
{
    private sealed partial class Planner
    {
        public bool Score { get; init; }

        private CameraField? _arena;
        private readonly Dictionary<CameraMoment, ChainTake> _choices = [];

        // Counts over the segment.
        private int _scored, _noneAllowed, _noneLulls, _made, _kept, _sight, _strikes, _presentRefused;
        private readonly Dictionary<CameraRefusal, int> _presentWhy = [];
        private readonly List<float> _bestCosts = [], _presentCosts = [], _bestAtStrike = [];
        private readonly Dictionary<string, float> _bestTerms = [], _presentTerms = [];
        private readonly Dictionary<int, int> _pitches = [];

        private static Shot? Shown(BattleDrawing drawing) => drawing.Director.Camera.Motion?.Current;

        private CameraField Field(BattleDrawing drawing)
        {
            if (_arena is { } f)
                return f;
            var battle = drawing.Battle;
            var c = drawing.Composer;
            var arena = new CameraArena(battle.Lens, CameraScene.FieldOf(battle), tuning) { OneAfterAnother = !c.Overlaps };
            return _arena = new CameraField(arena, c.BodyAt, battle.Combatants);
        }

        private void ScorePlan(BattleDrawing drawing, BattleTimeline tl, IReadOnlyList<CameraMoment> plan, long offset, bool shown)
        {
            if (!Score)
                return;
            _choices.Clear();
            var field = Field(drawing);
            _arena = field;
            var present = Shown(drawing);
            // The planner's own dice: the battle's number in the segment (a battle has no seed of its own), and the sequence's first action.
            var first = tl.Actions.Count > 0 ? tl.Actions[0].Index : 0;
            var i = 0;
            foreach (var m in plan)
            {
                i++;
                // The planner asked for this moment alone.
                var alone = CameraChain.Plan([m], tl.Now, present, CameraDice.For(_battles, first), field);
                _scored++;
                _made += alone?.Made ?? 0;
                _kept += alone?.Kept ?? 0;
                _sight += alone?.SightTests ?? 0;
                if (alone is { Takes: [var best, ..] })
                {
                    _choices[m] = best;
                    _bestCosts.Add(best.Judgement.Cost);
                    var deg = (int)MathF.Round(best.Take.From.Pitch * 180 / MathF.PI);
                    _pitches[deg] = _pitches.GetValueOrDefault(deg) + 1;
                    foreach (var term in best.Judgement.Terms)
                        _bestTerms[term.Name] = _bestTerms.GetValueOrDefault(term.Name) + term.Cost;
                }
                else
                {
                    _noneAllowed++;
                    if (m.Lull && m.End - Math.Max(m.Start, tl.Now) <= 1)
                        _noneLulls++;
                }
                if (!shown)
                    continue;
                var counts = $"{alone?.Made ?? 0} candidates made, {alone?.Kept ?? 0} kept, {alone?.SightTests ?? 0} sight tests";
                if (alone is not { Takes: [var b, ..] })
                {
                    Console.WriteLine($"       take {i}: none allowed; {counts}");
                    continue;
                }
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"       take {i}: {b.Take.Move} {T(b.Take.Start, offset)} to {T(b.Take.End, offset)}, {Pose(b.Take.From)} → {Pose(b.Take.To)}; cost {b.Judgement.Cost:F0}: {Terms(b.Judgement.Terms)}"));
                Console.WriteLine($"              {counts}");
            }
        }

        private void ScoreStrike(BattleDrawing drawing, BattleTimeline tl, CameraMoment m, ScheduledResult r, long offset)
        {
            if (!Score || _arena is not { } field || Shown(drawing) is not { } shot)
                return;
            var at = CameraTakes.Instants(m, tl.Now, tl.Now, field).FirstOrDefault(x => x.Tick == tl.Now);
            if (at is null || at.Beats.Count == 0)
                return;
            _strikes++;
            var j = CameraScorer.Judge(shot, at, field.Arena);
            if (j.Allowed)
            {
                _presentCosts.Add(j.Cost);
                foreach (var term in j.Terms)
                    _presentTerms[term.Name] = _presentTerms.GetValueOrDefault(term.Name) + term.Cost;
            }
            else
            {
                _presentRefused++;
                _presentWhy[j.Refusal!.Value] = _presentWhy.GetValueOrDefault(j.Refusal!.Value) + 1;
            }
            CameraJudgement? bj = null;
            if (_choices.GetValueOrDefault(m) is { } best)
            {
                bj = CameraScorer.Judge(best.Take.At(tl.Now), at, field.Arena);
                if (j.Allowed && bj.Allowed)
                    _bestAtStrike.Add(bj.Cost);
            }
            if (!_shown)
                return;
            var source = r.Source is null ? "-" : Name(r.Source);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  strike {T(tl.Now, offset)} {source} → {Name(r.Target)}: present {Pose(shot)} {Judged(j)}; best take then {(bj is null ? "none" : Judged(bj))}"));
        }

        private static string Judged(CameraJudgement j) =>
            j.Allowed ? string.Create(CultureInfo.InvariantCulture, $"cost {j.Cost:F0} ({Terms(j.Terms)})") : $"not allowed: {j.Refusal}";

        private static string Pose(Shot s) => string.Create(CultureInfo.InvariantCulture,
            $"[aim {s.Aim.X:F1},{s.Aim.Z:F1} yaw {Shot.Wrap(s.Yaw) * 180 / MathF.PI:F0}° pitch {s.Pitch * 180 / MathF.PI:F0}° d {s.Distance:F1}]");

        private static string Terms(IEnumerable<CameraTerm> terms)
        {
            var list = terms.Where(t => t.Cost >= 0.5f).OrderByDescending(t => t.Cost).ToList();
            return list.Count == 0 ? "nothing" : string.Join(", ", list.Select(t => string.Create(CultureInfo.InvariantCulture, $"{t.Name} {t.Cost:F0}")));
        }

        private static string Refusals(IReadOnlyDictionary<CameraRefusal, int> refused) =>
            string.Join(", ", refused.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value}"));

        private void ScoreSummary(StringBuilder sb)
        {
            if (!Score)
                return;
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"  scored {_scored} moments (each plan's, taken alone): {(_scored == 0 ? 0 : _made / _scored)} candidates made a moment, {(_scored == 0 ? 0 : _kept / _scored)} kept; "
                + $"sight tests a moment {(_scored == 0 ? 0 : _sight / _scored)}");
            sb.AppendLine($"  moments with no take: {_noneAllowed} ({_noneLulls} of them lulls a tick long)");
            sb.AppendLine(CultureInfo.InvariantCulture, $"  best candidates' costs: median {Median(_bestCosts):F0}, worst {(_bestCosts.Count == 0 ? 0 : _bestCosts.Max()):F0}; by term in all: {Share(_bestTerms)}");
            sb.AppendLine(CultureInfo.InvariantCulture, $"  the present camera at {_strikes} strikes: not allowed at {_presentRefused} ({Refusals(_presentWhy)}); "
                + $"allowed, cost median {Median(_presentCosts):F0}, worst {(_presentCosts.Count == 0 ? 0 : _presentCosts.Max()):F0}, by term {Share(_presentTerms)}");
            sb.AppendLine("  best takes' start pitches: " + string.Join(", ", _pitches.OrderBy(k => k.Key).Select(k => $"{k.Key}° {k.Value}")));
            sb.AppendLine(CultureInfo.InvariantCulture, $"  the best take at the same strikes: cost median {Median(_bestAtStrike):F0}");
        }

        private static float Median(List<float> v)
        {
            if (v.Count == 0)
                return 0;
            var s = v.OrderBy(x => x).ToList();
            return s[s.Count / 2];
        }

        private static string Share(Dictionary<string, float> terms)
        {
            var all = terms.Values.Sum();
            return all <= 0 ? "nothing" : string.Join(", ", terms.OrderByDescending(k => k.Value)
                .Select(k => string.Create(CultureInfo.InvariantCulture, $"{k.Key} {100 * k.Value / all:F0}%")));
        }
    }
}
