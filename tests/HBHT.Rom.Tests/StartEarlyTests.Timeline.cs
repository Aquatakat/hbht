using System.Globalization;
using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Core.Ui;
using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

public sealed partial class StartEarlyTests
{
    /// <summary>
    /// The composer's timeline (docs/battle-camera-design.md, section 5), held each drawn tick against what is then drawn, over the five
    /// fights the churn is measured over and the rats' fight twice more, A pressed to skip every hold and every AI's walk: every result
    /// that strikes was in it with its drawn strike tick and its target's place from the tick its action was scheduled, and neither
    /// changed but with the version; every walk of 3 units or more was in it before its first step; BodyAt, asked ahead, says where every
    /// body is drawn as each result strikes; and the version rises exactly when what the timeline reports changes.
    /// </summary>
    [Fact]
    public void TheTimelineForetellsWhatIsDrawn()
    {
        var output = TestContext.Current.TestOutputHelper;
        var failures = new List<string>();
        // A press, noted for the check: the meanwhile's own, run before the drawn tick it changes.
        Action<Run> Noting(TimelineCheck check, Func<Run, bool> press) => r => check.Pressed |= press(r);
        (string Name, Func<TimelineCheck, Run> Play)[] fights =
        [
            .. ChurnBaseline.Keys.Select(name => (name, (Func<TimelineCheck, Run>)(check => ChurnPlay(name).Play(ChurnPlay(name).Player ?? (Action<Run>)Dwelling, r => r.Each = check.Step)))),
            ("rats skipping holds", check => Play(host => Plain(Set, host), CombatTurns.StartEarly, Attacking, begun: r => r.Each = check.Step,
                meanwhile: Noting(check, r => (r.Drawing.Composer.Pending is not null || r.Drawing.AimHeld) && r.Drawing.Press(MenuAction.Accept)))),
            // A hold skipped only every 40th drawn tick it waits, so forecasts made after a press have strikes to come.
            ("rats skipping some holds", check => Play(host => Plain(Set, host), CombatTurns.StartEarly, Attacking, begun: r => r.Each = check.Step,
                meanwhile: Noting(check, r => r.Drawing.Composer.Pending is not null && r.Drawing.Composer.Drawn % 40 == 0 && r.Drawing.Press(MenuAction.Accept)))),
            ("rats skipping walks", check => Play(host => Plain(Set, host), CombatTurns.StartEarly, Attacking, begun: r => r.Each = check.Step,
                meanwhile: Noting(check, r => r.Drawing.Walking && r.Drawing.Press(MenuAction.Accept)))),
        ];
        var skippedRises = 0;
        foreach (var (name, play) in fights)
        {
            var check = new TimelineCheck(name);
            play(check);
            check.Finish();
            output?.WriteLine(check.ToString());
            failures.AddRange(check.Failures.Take(8));
            if (name.Contains("skipping", StringComparison.Ordinal))
                skippedRises += check.PressRises;
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
        // The hard case happened: A re-timed what the timeline had given.
        Assert.True(skippedRises > 0, "no press re-timed the timeline");
    }

    /// <summary>The timeline's checks over one fight, a drawn tick at a time.</summary>
    private sealed class TimelineCheck(string fight)
    {
        public List<string> Failures { get; } = [];

        private BattleTimeline? _was;
        private readonly Dictionary<Beat, (int Strike, Vector3? At, int Version, int Seen)> _latest = [];
        private readonly Dictionary<Beat, int> _listedAt = [], _bins = [], _drawnBefore = [];
        private readonly HashSet<DrawnAction> _scheduled = [];
        private readonly Dictionary<int, Dictionary<Combatant, (Vector3? At, int Asked, int Version, bool AfterPress)>> _asked = [];
        private bool _pressRise;
        private int _lastPress = int.MinValue;
        private Battle? _battle;
        private BattleComposer? _composer;

        public int ComparedAfterPress, StrikesAfterPress, CompleteUndecided;
        public int[] Bins = new int[7];

        /// <summary>Whether the fight's meanwhile pressed before this drawn tick.</summary>
        public bool Pressed { get; set; }

        public List<string> CarriedAhead { get; } = [];
        public Dictionary<string, int> NeverWhy { get; } = [];
        public List<string> OpenTurn { get; } = [];

        /// <summary>Rises on watching ticks complete before and after, without and with a press or catch-up, by cause; and the first few of those without.</summary>
        public Dictionary<TimelineChange, int> CompleteRises { get; } = [];

        public Dictionary<TimelineChange, int> CompletePressRises { get; } = [];
        public List<string> CompleteRiseNotes { get; } = [];
        private readonly Dictionary<Combatant, Vector3> _drawnWas = [];
        private readonly Dictionary<Combatant, (int First, int LastStep, float Length, bool Foreseen, bool Live)> _walking = [];
        private int _forwarded, _resolved;
        private readonly Dictionary<Combatant, string> _why = [];

        public int Results, Struck, Walks, WalksForeseen, Compared, Voided, Rises, WatchingRises, Watching, PressRises, Spurious, Retimed;
        public float Worst;
        public int WorstLead, WorstAt;
        public string WorstBody = "";
        public List<int> Notice { get; } = [];
        public Dictionary<TimelineChange, int> ByCause { get; } = [];

        /// <summary>How many drawn ticks ahead of its strike each forecast compared was made.</summary>
        public List<int> Leads { get; } = [];

        public void Step(Run run)
        {
            var c = run.Drawing.Composer;
            var f = run.Drawing.Frame;
            var d = c.Drawn;
            var tl = c.Timeline();
            // Watching: no turn of the player's drawn on the present (one opened, or the battle's first, which is never opened).
            var watching = c.Live is null && !(tl.Ending?.Turn is not null && c.Actions.Actions[^1].Start is not null);
            if (watching)
                Watching++;
            (_battle, _composer) = (run.Battle, c);
            _pressRise = false;
            // Complete as the old rule had it, with a listed action's part undecided.
            if (tl.Ending is { } end && tl.Actions.Any(x => c.Actions.Actions[x.Index].Parts.Any(p => p.Shift is null))
                && c.Actions.Actions.Where(a => end.Turn is null || a != c.Actions.Actions[^1]).All(a => a.Start is not null))
                CompleteUndecided++;

            // The version: it stands exactly while what the timeline reports does.
            if (_was is { } was)
            {
                var differs = Differs(was, tl);
                if (tl.Version == was.Version && differs is { } what)
                    Failures.Add($"{fight}: at drawn tick {d} the timeline changed ({what}) with its version standing at {tl.Version}");
                if (tl.Version != was.Version)
                {
                    Rises++;
                    var cause = c.TimelineChanged;
                    if (watching)
                    {
                        WatchingRises++;
                        ByCause[cause] = ByCause.GetValueOrDefault(cause) + 1;
                    }
                    if (differs is null && cause != TimelineChange.Departed)
                        Spurious++;
                    _pressRise = Pressed || c.Forwarded != _forwarded || c.Resolved != _resolved;
                    if (_pressRise)
                        PressRises++;
                    if (watching && was.Complete && tl.Complete)
                    {
                        var by = _pressRise ? CompletePressRises : CompleteRises;
                        by[cause] = by.GetValueOrDefault(cause) + 1;
                        if (!_pressRise && CompleteRiseNotes.Count < 6)
                            CompleteRiseNotes.Add($"{d} {cause}: {differs ?? c.TimelineDeparture}");
                    }
                }
            }
            (_forwarded, _resolved) = (c.Forwarded, c.Resolved);

            // Each action as it's scheduled: every result of it already recorded is in the timeline from then.
            var entries = tl.Actions.ToDictionary(a => a.Index);
            foreach (var a in c.Actions.Actions)
            {
                if (a.Start is null || !_scheduled.Add(a) || !entries.TryGetValue(a.Index, out var entry))
                    continue;
                foreach (var beat in a.Beats)
                {
                    if (a.Decided(beat.Part) && entry.Results.All(x => x.Beat != beat))
                        Failures.Add($"{fight}: {beat} not in the timeline as its action was scheduled at drawn tick {d}");
                }
            }

            // Each result's latest forecast; on every rise, and at set distances, BodyAt asked again for every strike to come.
            var rose = _was is { } w0 && w0.Version != tl.Version;
            if (rose && _pressRise)
                _lastPress = d;
            foreach (var entry in tl.Actions)
            {
                foreach (var r in entry.Results)
                {
                    if (!_latest.TryGetValue(r.Beat, out var known))
                    {
                        Results++;
                        _listedAt[r.Beat] = d;
                    }
                    else if (known.Strike != r.Strike || !Near(known.At, r.TargetAt))
                    {
                        Retimed++;
                        if (known.Version == tl.Version)
                            Failures.Add($"{fight}: {r.Beat}'s strike or place changed at drawn tick {d}, the version standing");
                    }
                    if (known.Strike != r.Strike || !Near(known.At, r.TargetAt) || !_latest.ContainsKey(r.Beat))
                        _latest[r.Beat] = (r.Strike, r.TargetAt, tl.Version, d);
                    // Asked as the strike is first known and again whenever the version rises, never between: the forecast compared is
                    // the earliest made under the version that stands as it strikes.
                    if (r.Strike > d && (rose || !_asked.ContainsKey(r.Strike)))
                        Ask(c, r.Strike, d, tl.Version, _lastPress >= _listedAt[r.Beat]);
                }
            }

            // Struck, by the drawing: the first drawn tick its target is drawn from its strike's tick or past it.
            foreach (var a in c.Actions.Actions)
            {
                foreach (var beat in a.Beats)
                {
                    if (_bins.ContainsKey(beat))
                        continue;
                    var cursor = c.DrawnTickOf(beat.Subject);
                    if (cursor is null || cursor < beat.From)
                    {
                        if (cursor is not null)
                            _drawnBefore[beat] = cursor.Value;
                        continue;
                    }
                    Struck++;
                    var r = tl.Actions.SelectMany(x => x.Results).FirstOrDefault(x => x.Beat == beat);
                    if (r is null && tl.Ending?.Turn is not null && a == c.Actions.Actions[^1])
                    {
                        // A result in the player's turn while it's still open: drawn on the present, and not the timeline's.
                        _bins[beat] = 3;
                        OpenTurn.Add($"{beat} by {beat.Source}, recorded {Describe(c, a, beat)}");
                        continue;
                    }
                    if (!_latest.TryGetValue(beat, out var forecast))
                    {
                        _bins[beat] = 4;
                        Failures.Add($"{fight}: {beat} drawn struck at {d}, never in the timeline");
                        continue;
                    }
                    if (forecast.Strike == d)
                    {
                        _bins[beat] = 1;
                        Notice.Add(d - _listedAt[beat]);
                        var target = f.Bodies.Where(b => b.Combatant == beat.Subject && !c.Departing(b.Combatant)).Select(b => (Vector3?)b.Centre).FirstOrDefault();
                        if (!Near(target, forecast.At))
                            Failures.Add($"{fight}: {beat}'s target drawn at {target} as it struck at {d}, the timeline saying {forecast.At}");
                    }
                    else if (forecast.Strike > d && rose && _pressRise)
                    {
                        // A press carried the target past its result while the result's action was still to reach it.
                        _bins[beat] = 6;
                        CarriedAhead.Add($"{beat} at {d}, its action to strike at {forecast.Strike}");
                    }
                    else if (forecast.Strike < d && rose && _pressRise)
                    {
                        // A press carried the target past its strike: the forecast moved with it, onto a tick already passed.
                        _bins[beat] = 5;
                    }
                    else
                    {
                        _bins[beat] = 2;
                        Failures.Add($"{fight}: {beat} drawn struck at {d}, its latest forecast {forecast.Strike} (made at {forecast.Seen}, drawn from {_drawnBefore.GetValueOrDefault(beat)} the tick before)");
                    }
                }
            }
            if (_asked.Remove(d, out var asked))
            {
                var any = false;
                foreach (var (body, (at, when, version, afterPress)) in asked)
                {
                    if (version != tl.Version)
                    {
                        Voided++;
                        continue;
                    }
                    Compared++;
                    Leads.Add(d - when);
                    if (afterPress)
                    {
                        ComparedAfterPress++;
                        any = true;
                    }
                    var drawn = f.Bodies.Where(b => b.Combatant == body && !c.Departing(body)).Select(b => (Vector3?)b.Centre).FirstOrDefault();
                    var error = at is { } x && drawn is { } y ? Vector3.Distance(x, y) : at is null && drawn is null ? 0 : float.PositiveInfinity;
                    if (error > Worst)
                        (Worst, WorstLead, WorstAt, WorstBody) = (error, d - when, d, body.ToString() ?? "");
                    if (error > 0.01f)
                        Failures.Add($"{fight}: BodyAt({body}, {d}) asked at {when} said {at}, drawn at {drawn}");
                }
                if (any)
                    StrikesAfterPress++;
            }
            // Walks drawn: each of 3 units or more was in the timeline the tick before its first step.
            foreach (var b in f.Bodies)
            {
                var body = b.Combatant;
                if (c.Departing(body))
                    continue;
                var moved = _drawnWas.TryGetValue(body, out var before) ? Vector3.Distance(before, b.Centre) : 0;
                _drawnWas[body] = b.Centre;
                var step = moved > BattleActions.MoveEpsilon && moved < 1;
                var live = c.Live?.Current == body || _was?.Ending?.Turn == body && c.Actions.Actions[^1].Current == body;
                if (_walking.TryGetValue(body, out var w))
                {
                    if (step)
                        _walking[body] = w with { LastStep = d, Length = w.Length + moved, Live = w.Live || live };
                    else if (moved >= 1 || d - w.LastStep > BattleActions.Gap)
                        EndWalk(body);
                }
                else if (step && _was is { } prev)
                {
                    var foreseen = prev.Actions.SelectMany(a => a.Walks).Any(x => x.Body == body && x.Start <= d && x.End >= d);
                    _walking[body] = (d, d, moved, foreseen, live);
                    if (!foreseen)
                        _why[body] = $"live {c.Live}, ending {prev.Ending?.Turn}, listed [{string.Join(",", prev.Actions.Select(a => $"{a.Index}@{a.Start}"))}], episodes " +
                            string.Join("; ", c.Actions.EpisodesOf(body).Take(4).Select(e => $"{e} start {e.Action.Start} opened {e.Action.Opened}")) + $", drawn from {c.DrawnTickOf(body)}";
                }
            }
            _was = tl;
            Pressed = false;
        }

        private void EndWalk(Combatant body)
        {
            var w = _walking[body];
            _walking.Remove(body);
            if (w.Length < 3 || w.Live)
                return;
            Walks++;
            if (w.Foreseen)
                WalksForeseen++;
            else
                Failures.Add(string.Create(CultureInfo.InvariantCulture, $"{fight}: {body}'s walk of {w.Length:F1} from drawn tick {w.First} wasn't in the timeline before its first step ({_why.GetValueOrDefault(body)})"));
        }

        public void Finish()
        {
            foreach (var body in _walking.Keys.ToList())
                EndWalk(body);
            // Every beat recorded, in one bin.
            foreach (var a in _composer!.Actions.Actions)
            {
                foreach (var beat in a.Beats)
                {
                    if (!_bins.TryGetValue(beat, out var bin))
                    {
                        bin = 4;
                        var why = (_latest.ContainsKey(beat) ? "listed, " : "never listed, ") + (_drawnBefore.TryGetValue(beat, out var t)
                            ? $"its target last drawn {beat.From - t} ticks before its strike, then gone" : "its target never drawn after it was recorded");
                        NeverWhy[why] = NeverWhy.GetValueOrDefault(why) + 1;
                        if (_latest.ContainsKey(beat) && !why.Contains("gone", StringComparison.Ordinal))
                            Failures.Add($"{fight}: {beat} listed and never drawn struck: {why}");
                    }
                    Bins[bin]++;
                }
            }
        }

        private static string Describe(BattleComposer c, DrawnAction a, Beat beat)
        {
            var states = new List<string>();
            for (var t = Math.Max(a.First, c.Actions.Kept); t <= Math.Min(beat.From, c.Actions.Last); t++)
            {
                var s = c.Actions[t].State.ToString();
                if (states.Count == 0 || states[^1] != s)
                    states.Add(s);
            }
            return $"at {beat.From} in action {a.Index} from {a.First}, its states {string.Join(" > ", states)}";
        }

        /// <summary>BodyAt for every body at a strike to come, kept while its version stands: a later version's ask takes its place.</summary>
        private void Ask(BattleComposer c, int strike, int now, int version, bool afterPress)
        {
            if (!_asked.TryGetValue(strike, out var asks))
                _asked[strike] = asks = [];
            foreach (var body in c.Actions.Bodies)
            {
                if (!asks.TryGetValue(body, out var had) || had.Version != version)
                    asks[body] = (c.BodyAt(body, strike), now, version, afterPress);
            }
        }

        private static int Sum(Dictionary<TimelineChange, int> d) => d.Values.Sum();

        private static string Causes(Dictionary<TimelineChange, int> d) => string.Join(", ", d.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}"));

        private static bool Near(Vector3? a, Vector3? b) => a is { } x && b is { } y ? Vector3.Distance(x, y) <= 0.01f : a is null && b is null;

        /// <summary>What differs in what the timeline reports, entries the drawing has finished with aside; null if nothing.</summary>
        private static string? Differs(BattleTimeline was, BattleTimeline now)
        {
            if (was.Recorded != now.Recorded)
                return "recorded";
            if (was.Complete != now.Complete || !Equals(was.Ending, now.Ending))
                return "ending";
            var old = was.Actions.ToDictionary(a => a.Index);
            foreach (var a in now.Actions)
            {
                if (!old.TryGetValue(a.Index, out var o))
                    return $"action {a.Index} listed";
                if (!o.Equals(a))
                    return $"action {a.Index}";
            }
            return null;
        }

        public override string ToString()
        {
            var notice = Notice.Order().ToList();
            string Q(double q) => notice.Count == 0 ? "-" : notice[(int)Math.Min(notice.Count - 1, q * notice.Count)].ToString(CultureInfo.InvariantCulture);
            var leads = Leads.Order().ToList();
            var ahead = leads.Count == 0 ? "-" : $"min {leads[0]}, median {leads[leads.Count / 2]}, most {leads[^1]}";
            return string.Create(CultureInfo.InvariantCulture,
                $"{fight}: beats {Bins.Sum()}: struck on the forecast {Bins[1]}, off it {Bins[2]}, in an open turn {Bins[3]}, its forecast carried past by a press {Bins[5]}, its target carried ahead of its action by a press {Bins[6]} [{string.Join("; ", CarriedAhead.Take(4))}], never drawn struck {Bins[4]} ({string.Join("; ", NeverWhy.Select(k => $"{k.Key} {k.Value}"))}); results listed {Results}, struck {Struck} (notice drawn ticks min {Q(0)}, tenth {Q(0.1)}, median {Q(0.5)}), re-timed {Retimed}; " +
                $"walks of 3+ {Walks}, foreseen {WalksForeseen}; BodyAt compared {Compared} (asked drawn ticks ahead: {ahead}), {ComparedAfterPress} after a press at {StrikesAfterPress} strikes, voided by a rise {Voided}, worst {Worst:F4} " +
                $"({WorstBody} at {WorstAt}, asked {WorstLead} ahead); version rose {Rises} times, {WatchingRises} of {Watching} watching ticks " +
                $"({string.Join(", ", ByCause.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}"))}), {PressRises} with a press or catch-up, " +
                $"{Spurious} with nothing reported changed; complete before and after: {Sum(CompleteRises)} with no press ({Causes(CompleteRises)}) [{string.Join("; ", CompleteRiseNotes)}], {Sum(CompletePressRises)} with ({Causes(CompletePressRises)}); complete with a part undecided {CompleteUndecided} ticks; open-turn results: {string.Join(" | ", OpenTurn)}; failures {Failures.Count}");
        }
    }
}
