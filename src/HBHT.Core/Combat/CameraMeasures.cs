using System.Globalization;
using System.Numerics;
using System.Text;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>
/// What rules 22 to 24 and the wait are judged by (docs/systems/battle-camera.md, section 15), measured over one battle drawn from its recording, a
/// drawn tick at a time: for each action with a result, the ticks from its first drawn tick to the driver's arrival in the take that shows
/// it, and the share of that span its actor is in frame (<see cref="Lags"/>); each walk of <see cref="CameraTuning.MomentWalk"/> or more
/// the driver had the picture for (<see cref="Walks"/>), and the shorter ones beside any moment made for them; each wait before a turn,
/// from the last result's hold ending to the turn opening (<see cref="Waits"/>). An observer only: it reads the composer, the driver and
/// the pose shown, and judges with an arena of its own, so stepping it changes no picture.
/// </summary>
/// <remarks>
/// "In frame" is the camera's own frame test (<see cref="CameraArena.Framed"/>) at the planner's lens and aspect, on the body where the
/// composer draws it (<see cref="BattleComposer.BodyAt"/>), against the pose shown (<see cref="BattleCamera.Motion"/>).
/// </remarks>
public sealed class CameraMeasures(BattleDrawing drawing)
{
    /// <summary>For each action with a result, its first result as it struck while the driver had the picture.</summary>
    /// <param name="First">The tick it was measured from: its first drawn tick, or for a party member's own action, the driver's first tick
    /// of the sequence (the commit), its walk being the player's own under the follow camera.</param>
    /// <param name="Arrive">The first tick of the driver's unbroken stay, up to the strike, in a take whose span holds the strike; null where
    /// the driver was travelling at the strike.</param>
    /// <param name="InFrame">The share of the ticks from <paramref name="First"/> to the strike its actor was in frame.</param>
    public sealed record Lag(int Action, Combatant Actor, bool Party, int First, int Strike, int? Arrive, float InFrame, long Session)
    {
        /// <summary>Ticks from the first to the arrival: 0 or less, already there; the strike's, where never arrived.</summary>
        public int Ticks => (Arrive ?? Strike) - First;
    }

    /// <summary>A walk of <see cref="CameraTuning.MomentWalk"/> or more the driver had the picture for most of.</summary>
    public sealed record Walk(Combatant Walker, int Start, int End, float Length, bool EndsInOwnResult, float InFrame, bool FirstInFrame, bool LastInFrame, long Session)
    {
        public int Ticks => End - Start + 1;
    }

    /// <summary>A wait before a turn: from the last result's hold ending to the turn opening.</summary>
    /// <param name="Moved">Whether the driver travelled or changed take in it (else it ran its take on); <paramref name="Cut"/>, cut in it.</param>
    /// <param name="Closed">How far the eye closed on the last result's target: (its distance at the hold's end − the least in the wait)
    /// over its distance at the hold's end.</param>
    public sealed record Wait(Combatant Subject, int From, int To, bool Moved, bool Cut, float EyeFrom, float EyeLeast, long Session)
    {
        public int Ticks => To - From;
        public float Closed => EyeFrom <= 1e-4f ? 0 : (EyeFrom - EyeLeast) / EyeFrom;
    }

    /// <summary>A stretch the driver stayed in the take of a result whose hold had ended while another action's result was still to come
    /// (the withdrawn rule of arriving early: the camera goes on to the next action rather than waiting on what's finished).</summary>
    /// <param name="Held">The drawn tick the hold ended on.</param>
    /// <param name="From">The first drawn tick of the stretch, <paramref name="To"/> its last.</param>
    public sealed record Linger(int Held, int From, int To, long Session)
    {
        public int Ticks => To - From + 1;
    }

    public List<Lag> Lags { get; } = [];
    public List<Linger> Lingers { get; } = [];
    public List<Walk> Walks { get; } = [];
    public List<Wait> Waits { get; } = [];

    /// <summary>Walks of 1 unit up to <see cref="CameraTuning.MomentWalk"/> the driver had the picture for, and those a moment was made for.</summary>
    public int ShortWalks { get; private set; }

    /// <inheritdoc cref="ShortWalks"/>
    public int ShortWalksWithMoment { get; private set; }

    /// <summary>Results whose action's first result struck while the driver didn't have the picture.</summary>
    public int NotDriven { get; private set; }

    private CameraArena? _arena;
    private int _lastDrawn = int.MinValue;

    // The driver's state a tick of the sequence open: whether it travelled, and the span of the take it was in.
    private readonly List<(int Tick, bool Travelling, int SpanStart, int SpanEnd)> _driven = [];
    private bool _active;
    private int _sequenceBegin;

    private sealed class ActionTrack
    {
        public int Framed, Ticks;
        public bool Done;
    }

    private sealed class WalkTrack
    {
        public required Combatant Walker;
        public int Start, End, Driven, Framed, Ticks;
        public float Length;
        public bool First, Last, Own, Moment;
        public long Session;
    }

    private readonly Dictionary<int, ActionTrack> _actions = [];
    private readonly Dictionary<(int Action, int Part, int Start), WalkTrack> _walks = [];

    // The wait in the sequence open: the result whose hold ends last, the eye's distance from its target then and the least since.
    private ScheduledResult? _last;
    private float? _eyeFrom;
    private float _eyeLeast;
    private bool _waitMoved, _waitCut;
    private CameraTake? _waitTake;
    private Combatant? _waitBody;
    private int _waitFrom;
    private int _cuts;
    private long _waitSession;

    // The latest hold among the results struck in the sequence open (its strike and end), and the linger being counted.
    private (int Strike, int End)? _held;
    private (int Held, int From, int To, long Session)? _linger;

    /// <summary>Steps the measures to the drawing's present tick; a tick already measured is skipped.</summary>
    /// <param name="session">The session tick, for the lines a script reads (the drawn tick where there's none).</param>
    public void Step(long? session = null)
    {
        var c = drawing.Composer;
        var now = c.Drawn;
        if (now == _lastDrawn || !drawing.FromRecording)
            return;
        _lastDrawn = now;
        var at = session ?? now;
        var director = drawing.Director;
        var driver = director.Driver;
        var tuning = director.Tuning;
        _arena ??= new CameraArena(drawing.Battle.Lens, CameraScene.FieldOf(drawing.Battle), tuning);
        var pose = director.Camera.Motion?.Current;
        var cut = director.Camera.Cuts != _cuts;
        _cuts = director.Camera.Cuts;
        var tl = c.Timeline();

        bool InFrame(Combatant body) =>
            pose is { } p && c.BodyAt(body, now) is { } where && _arena.Framed(p, new ShotSubject(where, body.Body.ScaledRadius));

        // The driver's sequence: begun on its first active tick, ended on its first inactive one (a turn opening, or the battle over).
        var active = driver.Active;
        if (active && !_active)
        {
            _sequenceBegin = now;
            _driven.Clear();
            (_last, _eyeFrom, _waitMoved, _waitCut, _waitTake, _waitBody, _waitFrom) = (null, null, false, false, null, null, 0);
            _held = null;
        }
        else if (!active && _active)
            EndSequence(now, drawing.Battle.Over);
        _active = active;
        if (active)
        {
            var plan = driver.Plan;
            var (k, travelling) = driver.Where;
            var take = plan is not null && k >= 0 && k < plan.Takes.Count ? plan.Takes[k].Take : null;
            _driven.Add((now, travelling || take is null, take?.Start ?? int.MaxValue, take?.End ?? int.MinValue));
            // Lingering: past the latest hold, in the take that held it, with a result still to come that the take isn't for.
            var next = tl.Actions.SelectMany(a => a.Results).Where(r => r.Strike >= now).Select(r => r.Strike).DefaultIfEmpty(int.MaxValue).Min();
            var lingering = _held is { } h && now > h.End && !travelling && take is not null && take.Start <= h.Strike && h.Strike <= take.End
                && next != int.MaxValue && next > take.End;
            if (lingering && _linger is { } lg && lg.To == now - 1)
                _linger = lg with { To = now };
            else
            {
                CloseLinger();
                if (lingering)
                    _linger = (_held!.Value.End, now, now, at);
            }
            // The wait: from the last result's hold ending, the eye's distance from the body the camera is on (of the result's target and
            // source, the one nearer the aim then), and whether the driver moves on.
            // A walk drawn meanwhile (of MomentWalk or more, rule 24's line; a recoil or a step is the result's own) isn't the wait: it
            // begins again as the walk ends.
            var walking = tl.Actions.Any(a => !a.Flight && a.Walks.Any(w => w.Start <= now && now <= w.End && w.Length >= tuning.MomentWalk));
            if (walking && _last is not null)
                (_eyeFrom, _waitMoved, _waitCut, _waitBody, _waitFrom) = (null, false, false, null, now + 1);
            else if (_last is { } last && now >= Math.Max(last.HoldEnd, _waitFrom) && pose is { } p)
            {
                if (_waitBody is null)
                {
                    _waitBody = last.Target;
                    if (last.Source is { } src && src != last.Target && c.BodyAt(src, now) is { } s0 && c.BodyAt(last.Target, now) is { } t0
                        && Vector3.Distance(s0, p.Aim) < Vector3.Distance(t0, p.Aim))
                        _waitBody = src;
                }
                if (c.BodyAt(_waitBody, now) is { } t)
                {
                    var d = Vector3.Distance(p.Eye, t);
                    if (_eyeFrom is null)
                        (_eyeFrom, _eyeLeast, _waitTake, _waitSession, _waitFrom) = (d, d, take, at, now);
                    else
                    {
                        _eyeLeast = MathF.Min(_eyeLeast, d);
                        _waitMoved |= travelling || take is null || !Equals(take, _waitTake);
                        _waitCut |= cut;
                    }
                }
            }
        }

        foreach (var a in tl.Actions)
        {
            if (a.Body is not { } actor || a.Flight)
                continue;
            var party = !actor.Hostile;
            var first = a.Results.Where(r => r.Strike >= a.Start).OrderBy(r => r.Strike).FirstOrDefault();
            // The share of the action its actor is in frame, from its first drawn tick (a party member's from the commit) to its first strike.
            if (first is not null && now >= a.Start && now <= first.Strike && (!party || active))
            {
                if (!_actions.TryGetValue(a.Index, out var track))
                    _actions[a.Index] = track = new ActionTrack();
                if (!track.Done)
                {
                    track.Ticks++;
                    if (InFrame(actor))
                        track.Framed++;
                }
            }
            if (first is not null && first.Strike == now && _actions.TryGetValue(a.Index, out var tr) && !tr.Done)
            {
                tr.Done = true;
                if (!active)
                    NotDriven++;
                else
                {
                    var from = party ? Math.Max(a.Start, _sequenceBegin) : a.Start;
                    Lags.Add(new Lag(a.Index, actor, party, from, now, Arrival(now), tr.Ticks == 0 ? 0 : tr.Framed / (float)tr.Ticks, at));
                }
            }
            foreach (var w in a.Walks)
            {
                if (now < w.Start)
                    continue;
                var key = (a.Index, w.Part, w.Start);
                if (!_walks.TryGetValue(key, out var wt))
                {
                    _walks[key] = wt = new WalkTrack { Walker = w.Body, Start = w.Start, Session = at };
                }
                (wt.End, wt.Length) = (w.End, w.Length);
                if (now > w.End)
                    continue;
                wt.Ticks++;
                if (active)
                    wt.Driven++;
                var framed = InFrame(w.Body);
                if (framed)
                    wt.Framed++;
                if (now == w.Start)
                    wt.First = framed;
                if (now == w.End)
                {
                    wt.Last = framed;
                    wt.Own = a.Results.Any(r => r.Source == w.Body && r.Strike >= w.End
                        && !a.Walks.Any(o => o != w && o.Body == w.Body && o.Start > w.End && o.Start <= r.Strike && o.Length >= 1));
                    if (w.Length >= 1 && w.Length < tuning.MomentWalk)
                        wt.Moment = CameraMoments.Of(tl, c.BodyAt, tuning, drawing.Battle.Combatants)
                            .Any(m => m.Approach.Any(x => x.Body == w.Body && x.Start == w.Start));
                }
            }
        }
        // The results struck this tick: the wait runs from the latest hold's end among them.
        if (active)
        {
            foreach (var r in tl.Actions.SelectMany(a => a.Results).Where(r => r.Strike == now))
            {
                if (_last is null || r.HoldEnd >= _last.HoldEnd)
                    (_last, _eyeFrom, _waitMoved, _waitCut, _waitTake, _waitBody, _waitFrom) = (r, null, false, false, null, null, r.HoldEnd);
                if (_held is not { } h || r.HoldEnd >= h.End)
                    _held = (r.Strike, r.HoldEnd);
            }
        }
    }

    /// <summary>The first tick of the driver's unbroken stay, up to <paramref name="strike"/>, in a take whose span holds it.</summary>
    private int? Arrival(int strike)
    {
        int? arrive = null;
        for (var i = _driven.Count - 1; i >= 0; i--)
        {
            var (tick, travelling, from, to) = _driven[i];
            if (travelling || strike < from || strike > to)
                break;
            arrive = tick;
        }
        return arrive;
    }

    private void CloseLinger()
    {
        if (_linger is { } lg)
            Lingers.Add(new Linger(lg.Held, lg.From, lg.To, lg.Session));
        _linger = null;
    }

    private void EndSequence(int now, bool over)
    {
        CloseLinger();
        if (!over && _last is { } last && _eyeFrom is { } from && now > _waitFrom)
            Waits.Add(new Wait(_waitBody ?? last.Target, _waitFrom, now, _waitMoved, _waitCut, from, _eyeLeast, _waitSession));
        (_last, _eyeFrom, _waitBody) = (null, null, null);
    }

    /// <summary>Ends the battle: the walks drawn are counted, and a sequence still open ended.</summary>
    public void Done()
    {
        if (_active)
        {
            _active = false;
            _last = null;
            CloseLinger();
        }
        foreach (var w in _walks.Values.OrderBy(w => w.Start))
        {
            // Walks the driver had the picture for most of.
            if (w.Ticks == 0 || w.Driven * 2 <= w.Ticks)
                continue;
            if (w.Length < drawing.Director.Tuning.MomentWalk)
            {
                if (w.Length >= 1)
                {
                    ShortWalks++;
                    if (w.Moment)
                        ShortWalksWithMoment++;
                }
                continue;
            }
            Walks.Add(new Walk(w.Walker, w.Start, w.End, w.Length, w.Own, w.Framed / (float)w.Ticks, w.First, w.Last, w.Session));
        }
        _walks.Clear();
    }

    /// <summary>The measures of several battles together.</summary>
    public static Totals Over(IEnumerable<CameraMeasures> battles)
    {
        var all = battles.ToList();
        return new Totals([.. all.SelectMany(b => b.Lags)], [.. all.SelectMany(b => b.Walks)], [.. all.SelectMany(b => b.Waits)],
            all.Sum(b => b.ShortWalks), all.Sum(b => b.ShortWalksWithMoment), all.Sum(b => b.NotDriven)) { Lingers = [.. all.SelectMany(b => b.Lingers)] };
    }

    /// <summary>The measures' totals, which the slices after 32 assert against (section 15).</summary>
    public sealed record Totals(IReadOnlyList<Lag> Lags, IReadOnlyList<Walk> Walks, IReadOnlyList<Wait> Waits, int ShortWalks, int ShortWalksWithMoment, int NotDriven)
    {
        /// <summary>The stretches waited in a finished action's take with another still to come (the withdrawn rule of arriving early).</summary>
        public IReadOnlyList<Linger> Lingers { get; init; } = [];

        public IReadOnlyList<Lag> Enemy => [.. Lags.Where(l => !l.Party)];
        public IReadOnlyList<Lag> Party => [.. Lags.Where(l => l.Party)];

        /// <summary>The enemy actions' lag: median, 90th percentile, worst, and how many were already there (0 or less).</summary>
        public (int Median, int P90, int Worst, int There, int Count) EnemyLag => Spread(Enemy);

        /// <inheritdoc cref="EnemyLag"/>
        public (int Median, int P90, int Worst, int There, int Count) PartyLag => Spread(Party);

        /// <summary>The mean share of their span the enemy actors were in frame.</summary>
        public float EnemyInFrame => Enemy.Count == 0 ? 1 : Enemy.Average(l => l.InFrame);

        /// <summary>The walks' mean share of their ticks the walker was in frame, and how many had it on the first tick and the stop on the last.</summary>
        public float WalkInFrame => Walks.Count == 0 ? 1 : Walks.Average(w => w.InFrame);

        /// <summary>Waits in which the eye closed on the body by more than <paramref name="share"/>.</summary>
        public int WaitsClosing(float share) => Waits.Count(w => w.Closed > share);

        public float WaitClosedMost => Waits.Count == 0 ? 0 : Waits.Max(w => w.Closed);

        private static (int, int, int, int, int) Spread(IReadOnlyList<Lag> lags)
        {
            if (lags.Count == 0)
                return (0, 0, 0, 0, 0);
            var t = lags.Select(l => Math.Max(0, l.Ticks)).Order().ToList();
            return (t[t.Count / 2], t[Math.Max(0, (int)Math.Ceiling(0.9 * t.Count) - 1)], t[^1], lags.Count(l => l.Ticks <= 0), lags.Count);
        }

        private static string F(float x) => x.ToString("F2", CultureInfo.InvariantCulture);

        public override string ToString()
        {
            var (em, e9, ew, et, en) = EnemyLag;
            var (pm, p9, pw, pt, pn) = PartyLag;
            return $"enemy actions {en}: lag median {em}, 90th {e9}, worst {ew}, already there {et}, actor in frame {F(EnemyInFrame)}; "
                + $"party actions {pn} (from the commit): lag median {pm}, 90th {p9}, worst {pw}, already there {pt}; not driven {NotDriven}; "
                + $"walks of MomentWalk or more {Walks.Count}: ending in their own result {Walks.Count(w => w.EndsInOwnResult)}, walker in frame {F(WalkInFrame)}, "
                + $"in frame on the first tick {Walks.Count(w => w.FirstInFrame)}, the stop on the last {Walks.Count(w => w.LastInFrame)}; "
                + $"shorter walks of a unit or more {ShortWalks}, with a moment {ShortWalksWithMoment}; "
                + $"waits {Waits.Count}: ran on {Waits.Count(w => !w.Moved)}, moved {Waits.Count(w => w.Moved)}, cut {Waits.Count(w => w.Cut)}; "
                + $"the eye closed over 18% {WaitsClosing(0.18f)}, most {F(WaitClosedMost)}";
        }

        /// <summary>A line each item, for a script: <c>MEASURE lag|walk|wait …</c>, ticks drawn and session.</summary>
        public IEnumerable<string> Lines()
        {
            var I = CultureInfo.InvariantCulture;
            foreach (var l in Lags)
                yield return string.Create(I, $"MEASURE lag {l.Session} {(l.Party ? "party" : "enemy")} {l.Actor.Sheet.Name.Replace(' ', '_')}_{l.Actor.Slot} first {l.First} strike {l.Strike} arrive {(l.Arrive?.ToString(I) ?? "-")} lag {l.Ticks} inframe {l.InFrame:F3}");
            foreach (var w in Walks)
                yield return string.Create(I, $"MEASURE walk {w.Session} {w.Walker.Sheet.Name.Replace(' ', '_')}_{w.Walker.Slot} start {w.Start} end {w.End} ticks {w.Ticks} length {w.Length:F2} own {(w.EndsInOwnResult ? 1 : 0)} inframe {w.InFrame:F3} first {(w.FirstInFrame ? 1 : 0)} last {(w.LastInFrame ? 1 : 0)}");
            foreach (var g in Lingers)
                yield return string.Create(I, $"MEASURE linger {g.Session} held {g.Held} from {g.From} to {g.To} ticks {g.Ticks}");
            foreach (var w in Waits)
                yield return string.Create(I, $"MEASURE wait {w.Session} {w.Subject.Sheet.Name.Replace(' ', '_')}_{w.Subject.Slot} from {w.From} to {w.To} ticks {w.Ticks} {(w.Cut ? "cut" : w.Moved ? "moved" : "ranon")} eye {w.EyeFrom:F2} least {w.EyeLeast:F2} closed {w.Closed:F3}");
        }
    }
}
