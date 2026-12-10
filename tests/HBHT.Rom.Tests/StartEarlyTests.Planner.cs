using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;

namespace HBHT.Rom.Tests;

/// <summary>
/// The battle camera's slice 5 (docs/systems/battle-camera.md, sections 10 and 13): the chain
/// drives the picture while the player watches. What the player sees, which any camera must pass, held over the scripted fights.
/// </summary>
public sealed partial class StartEarlyTests
{
    /// <summary>What the driven camera is measured by over one battle.</summary>
    private sealed partial class PlannerMeasure
    {
        public string LeadNote = "";
        public int Rode;
        public int Watching, Struck, Seen, RestLongest, CutsWatching, PresentCutsWatching, BelowGround, Openings, OpeningsCut, OpeningsKept, OpeningsOther;
        public float YawRate, PitchRate, YawAccel, PitchAccel, AimAccel;
        public int YawAccelAt, AimAccelAt;
        /// <summary>The farthest the aim measured stood from the origin along an axis, for the float places' allowance.</summary>
        public float AimFar;
        /// <summary>The run's watch: what the player saw of each result as it struck (<see cref="Seen"/>).</summary>
        public Watch? Watched;
        public readonly Dictionary<string, int> Unseen = [];
        public readonly List<string> Notes = [];
        public readonly List<string> OpeningNotes = [];
        public List<string> UnplannedNotes = [], EmptyNotes = [];
        public List<int> FirstLate = [];
        public int Hurried;

        /// <summary>The original turns' measures over the battle (<see cref="CameraMeasures"/>).</summary>
        public CameraMeasures? Measures;

        /// <summary>Plans that landed, and searches cancelled in flight.</summary>
        public int Landed, SearchesCancelled;

        /// <summary>Each plan that landed: the drawn tick begun and landed, the moments it planned, and whether it was hurried.</summary>
        public List<(int Began, int Landed, int Moments, bool Hurried, PlanReason Why)> Landings = [];

        public double Slowest;
        public int Plans, Replans;
        public List<string> Digest = [];
        public List<DriverCut> CutNotes = [];
        public int RanOn, TurnedBack, Predictions, PredictionsMissed;
        public float PredictionOff;
        public string BridgeNote = "";

        /// <summary>Each transition driven, by its take and leaving (<see cref="Arrival"/>).</summary>
        public readonly Dictionary<(int, int), Arrival> Past = [];

        /// <summary>Rule 19: the most left of a change at the tick its take is due (a share of it) and where, and of a tail at a strike.</summary>
        public (float Share, int Tick) LeftAtDue;

        /// <inheritdoc cref="LeftAtDue"/>
        public (float Yaw, float Aim) LeftAtStrike;

        public string Arrivals() => string.Create(CultureInfo.InvariantCulture,
            $"left at due most {LeftAtDue.Share:F3} at {LeftAtDue.Tick}, at a strike most {LeftAtStrike.Yaw:F2}° {LeftAtStrike.Aim:F3}; arrivals {Past.Count}:yaw past 1° {Past.Values.Count(p => p.Yaw > 1)}, aim past a quarter {Past.Values.Count(p => p.Aim > 0.25f)}; most yaw {Past.Values.Select(p => p.Yaw).DefaultIfEmpty().Max():F2}°, aim {Past.Values.Select(p => p.Aim).DefaultIfEmpty().Max():F2}");
        public int BridgeLongest;
        /// <summary>Ticks drawn on a bridge while watching, rule 10's hold apart; and the hold's.</summary>
        public int BridgeTicks, HoldTicks;
        /// <summary>Bridges that don't fit the limits; an axis of a bridge turned back with the plan not going that way; a strike seen
        /// from a bridge worse than its plan has it (farther from the struck by more than a unit, or the attacker hidden where the plan
        /// shows it).</summary>
        public List<string> BridgeUnfit = [], BridgeReversals = [], BridgeStrikesWorse = [];
        public CameraTuning Tuning = new();
        public readonly List<OpeningMeasure> Opened = [];
        public string OpeningCost = "";

        /// <summary>The turns at openings in bins: under 30°, 30° to 60°, 60° to 90°, 90° or more; of those cut.</summary>
        public string Turns() => string.Create(CultureInfo.InvariantCulture,
            $"openings {Opened.Count} ({Opened.Count(o => o.Chained)} straight from another's turn), cut {Opened.Count(o => o.Cut)}: turned <30° {Opened.Count(o => o.Cut && o.Turn < 30)}, 30–60° {Opened.Count(o => o.Cut && o.Turn is >= 30 and < 60)}, 60–90° {Opened.Count(o => o.Cut && o.Turn is >= 60 and < 90)}, ≥90° {Opened.Count(o => o.Cut && o.Turn >= 90)}; "
            + $"character unseen {Opened.Count(o => !o.Seen)}; nearest within reach {Opened.Count(o => o.NearestWithin)}, unframed {Opened.Count(o => o.NearestWithin && !o.NearestFramed)} (within 15 {Opened.Count(o => o.NearestNear)}, unframed {Opened.Count(o => o.NearestNear && !o.NearestFramed)}), a farther one framed in its place {Opened.Count(o => o.FartherOnly)}; "
            + $"a second on, standing: turned ≥10° {Opened.Count(o => o.After >= 10 && o.Moved < 0.1f)} of {Opened.Count(o => o.After is not null && o.Moved < 0.1f)}, median {Median(Opened.Where(o => o.After is not null && o.Moved < 0.1f).Select(o => o.After!.Value))}°; the second after first moving: median {Median(Opened.Where(o => o.AfterMove is not null).Select(o => o.AfterMove!.Value))}°, ≥30° {Opened.Count(o => o.AfterMove >= 30)} of {Opened.Count(o => o.AfterMove is not null)}, most {Opened.Select(o => o.AfterMove ?? 0).DefaultIfEmpty().Max():F0}°; "
            + $"off nearest >30° {Opened.Count(o => o.OffNearest > 30.5f)}, >90° {Opened.Count(o => o.OffNearest > 90)}; eye median {Median(Opened.Select(o => o.Eye)):F0}, least {Opened.Select(o => o.Eye).DefaultIfEmpty().Min():F1}, most {Opened.Select(o => o.Eye).DefaultIfEmpty().Max():F1}; pitch {Opened.Select(o => o.Pitch).DefaultIfEmpty().Min():F0}° to {Opened.Select(o => o.Pitch).DefaultIfEmpty().Max():F0}°; cuts barely changing the picture (under 20°, the aim under 3, the distance changing under 3) {Opened.Count(o => o.Cut && o.Turn < 20 && o.AimMoved < 3 && MathF.Abs(o.DistanceWas - o.Eye) < 3)}");

        private static float Median(IEnumerable<float> xs) => xs.Order().ToList() is { Count: > 0 } l ? MathF.Round(l[l.Count / 2]) : 0;
    }

    /// <summary>How far off the nearest enemy is counted as within reach in the opening's survey (the measure's, not the camera's).</summary>
    private const float OpeningReach = 30;

    /// <summary>
    /// Rule 9's arrival for one transition driven: how far the pose shown went past where it's headed and came back, the way the transition
    /// went (the yaw's turn in degrees, the aim's slide in units along it). Past counts only as far as the picture then comes back: the
    /// lesser of the most the pose shown led the take's own pose for the tick (<see cref="LeadYaw"/>) and the most the pose shown then
    /// stepped back from the farthest it had gone that way (<see cref="BackYaw"/>), within the arrival's window. A lead that never comes back
    /// isn't past; a take that itself turns back after a real overshoot still counts, by the lead.
    /// </summary>
    private sealed class Arrival
    {
        public float LeadYaw, LeadAim, BackYaw, BackAim;
        public float? FarYaw, FarAim;
        public int Arrive;
        public float Slide;

        public float Yaw => MathF.Min(LeadYaw, BackYaw);
        public float Aim => MathF.Min(LeadAim, BackAim);

        /// <summary>A tick of the window: the lead over the take's own pose, and the pose shown along the way it went.</summary>
        public void Add(float leadYaw, float leadAim, float yawAlong, float aimAlong)
        {
            (LeadYaw, LeadAim) = (MathF.Max(LeadYaw, leadYaw), MathF.Max(LeadAim, leadAim));
            FarYaw = FarYaw is { } y ? MathF.Max(y, yawAlong) : yawAlong;
            FarAim = FarAim is { } a ? MathF.Max(a, aimAlong) : aimAlong;
            (BackYaw, BackAim) = (MathF.Max(BackYaw, FarYaw.Value - yawAlong), MathF.Max(BackAim, FarAim.Value - aimAlong));
        }
    }

    private sealed class OpeningMeasure
    {
        public int Tick, Framed;
        public string Who = "";
        public bool Cut, Chained, Seen, NearestWithin, NearestNear, NearestFramed, FartherOnly;
        public float Turn, OffMiddle, Yaw, Moved, Eye, Pitch, AimMoved, DistanceWas;
        public float? OffNearest;
        public float? After, MoveYaw, AfterMove;
        public int? MovedAt;
        public Vector3 At;

        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"opened {Tick} {Who}{(Chained ? " from another's turn" : "")}: {(Cut ? "cut" : "not cut")} {Turn:F0}°, {(Seen ? "seen" : "UNSEEN")} {OffMiddle:F2} off middle, enemies framed {Framed}{(NearestWithin ? NearestFramed ? ", nearest framed" : NearestNear ? ", NEAR NEAREST UNFRAMED" : ", NEAREST UNFRAMED" : "")}{(FartherOnly ? ", a farther framed" : "")}; a second on turned {After:F0}°, moved {Moved:F1}; first moved at {MovedAt}, a second after turned {AfterMove:F0}°; off nearest {OffNearest:F0}°, eye {Eye:F1} at {Pitch:F0}°");
    }

    private sealed partial class PlannerMeasure
    {
        /// <summary>Ticks the driver had the picture while the player had the stick: the drawing in a turn the battle waits in.</summary>
        public int StickDriven;
        public string StickNote = "";

        /// <summary>The battle's last strike: whether the driver had it, and seen.</summary>
        public (int Tick, bool Driven, bool Seen) LastStrike;

        /// <summary>
        /// Section 13's "no going past a goal and coming back": a turn of <see cref="ReverseRun"/>° or more one way while watching, then
        /// more than <see cref="ReverseBack"/>° back within half a second. And the most the pose shown stood past the goal, the way it was
        /// turning, with the goal turning the other way or still.
        /// </summary>
        public int Reversals;

        /// <summary>Of <see cref="Reversals"/>, those whose run ended within half a second of the driver arriving into a take: a pan that
        /// arrives and comes back (note 6982's overshoot). The rest are a slow move that a pan then leaves the other way.</summary>
        public int ReversalsArriving;

        /// <summary>At each strike, the bodies in frame that are neither its target nor its source (section 8's bystander term).</summary>
        public readonly List<int> Bystanders = [];
        public readonly List<string> ReversalNotes = [];
        public float PastGoal;
        public const float ReverseRun = 4, ReverseBack = 0.5f;

        /// <summary>Replans that kept nothing because a moment of their takes joined one after.</summary>
        public int JoinedDropped;

        /// <summary>The whole yaw turned while watching, the largest turn between two strikes in a sequence, and the eye's distance to the target at strikes.</summary>
        public float YawWhole, StrikeTurnMost;
        public readonly List<float> EyeToTarget = [];

        public string Watch() => string.Create(CultureInfo.InvariantCulture,
            $"reversals {Reversals} (on arrival {ReversalsArriving}), bystanders at strikes median {Median(Bystanders.Select(b => (float)b).ToList()):F0}, most {Bystanders.DefaultIfEmpty().Max()}, past the goal most {PastGoal:F2}°; joined drops {JoinedDropped}; yaw whole {YawWhole:F0}°, most between strikes {StrikeTurnMost:F0}°; eye to target median {Median(EyeToTarget):F0}, most {EyeToTarget.DefaultIfEmpty().Max():F1}");

        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"watching {Watching} ticks (in the player's turn {StickDriven}); last strike {LastStrike}; struck {Struck}, seen {Seen}, unseen {string.Join(", ", Unseen.Select(k => $"{k.Key} {k.Value}"))}; "
            + $"longest rest {RestLongest}; cuts watching {CutsWatching} (present camera's {PresentCutsWatching}); yaw rate {YawRate:F1}°/s, pitch rate {PitchRate:F1}°/s, yaw accel {YawAccel:F0}°/s², "
            + $"pitch accel {PitchAccel:F0}°/s², aim accel {AimAccel:F1} u/s²; eye below ground {BelowGround}; openings {Openings} (cut {OpeningsCut}, kept {OpeningsKept}, glided {OpeningsOther}); "
            + $"plans {Plans}, replans {Replans}; slowest tick {Slowest:F1} ms; first plans late {string.Join(" ", FirstLate.Order())}; hurried {Hurried}; ran on {RanOn}, turned back {TurnedBack}; ticks drawn on the plan checked {Predictions}, off {PredictionsMissed} (most {PredictionOff:F4}); {BridgeNote}");
    }

    private static readonly Dictionary<string, PlannerMeasure> PlannerFights = [];

    /// <summary>What the drawn pose may pass the watch's accelerations by, measured tick to tick: 5%, a step's rounding where a path or a
    /// bridge sets off from the speed it estimates between the step drawn and the next (section 10).</summary>
    private const float PlannerLimitSlack = 1.05f;

    /// <summary>For proving a change exact (env <c>HBHT_PLANNER_POSES</c>): every drawn tick's pose of each fight measured, appended to the file it names.</summary>
    private static readonly string? PosesFile = Environment.GetEnvironmentVariable("HBHT_PLANNER_POSES");

    /// <summary>
    /// For rule 25 (env <c>HBHT_PLANNER_FACES</c>): every result with no line (no source, or the struck its own) of each fight measured,
    /// appended to the file it names, with the bearing from the struck's facing to the eye (0 its front) as the driver's sequence began,
    /// at the result and at its hold's end, the yaw turned between, and the cuts.
    /// </summary>
    private static readonly string? FacesFile = Environment.GetEnvironmentVariable("HBHT_PLANNER_FACES");

    private sealed class FaceWatch
    {
        private readonly Dictionary<(Combatant, int), (int HoldEnd, float? Began, float? At, float? Held, float Turned, int Cuts, int From)> _seen = [];
        private readonly List<(Combatant Who, int Strike, int HoldEnd)> _open = [];
        private (int Tick, Shot Pose)? _began;
        private Shot? _last;
        private bool _driving;

        public void Step(int d, Shot shot, bool cut, bool driving, BattleComposer composer)
        {
            if (driving && !_driving)
                _began = (d, shot);
            _driving = driving;
            var turned = _last is { } l && !cut ? MathF.Abs(Shot.Wrap(shot.Yaw - l.Yaw)) * 180 / MathF.PI : 0;
            _last = shot;
            foreach (var res in composer.Timeline().Actions.SelectMany(a => a.Results))
            {
                if (res.Source is not null && res.Source != res.Target || _seen.ContainsKey((res.Target, res.Strike)) || res.Strike < d)
                    continue;
                var began = _began is { } b && driving ? Off(res.Target, b.Pose, b.Tick) : null;
                _seen[(res.Target, res.Strike)] = (res.HoldEnd, began, null, null, 0, 0, _began is { } b2 && driving ? b2.Tick : d);
                _open.Add((res.Target, res.Strike, res.HoldEnd));
            }
            foreach (var (who, strike, hold) in _open)
            {
                var k = (who, strike);
                var s = _seen[k];
                if (d > hold)
                    continue;
                if (s.Began is null && _began is { } b && driving && d < strike)
                    (s.Began, s.From) = (Off(who, b.Pose, b.Tick), b.Tick);
                s.Turned += turned;
                s.Cuts += cut ? 1 : 0;
                if (d == strike)
                    s.At = Off(who, shot, d);
                if (d == hold)
                    s.Held = Off(who, shot, d);
                _seen[k] = s;
            }

            float? Off(Combatant who, Shot pose, int tick)
            {
                if (composer.BodyAt(who, tick) is not { } at || composer.FacingAt(who, tick) is not { } f || f.LengthSquared() < 1e-6f)
                    return null;
                var e = new Vector2(pose.Eye.X - at.X, pose.Eye.Z - at.Z);
                return e.LengthSquared() < 1e-6f ? null : MathF.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(e), Vector2.Normalize(f)), -1, 1)) * 180 / MathF.PI;
            }
        }

        public IEnumerable<string> Lines(string name) => _seen.OrderBy(k => k.Key.Item2).Select(k => string.Create(CultureInfo.InvariantCulture,
            $"FACE {name} {k.Key.Item2} {k.Key.Item1.Sheet.Name} ({(k.Key.Item1.Hostile ? "enemy" : "party")}) from {k.Value.From}: began {k.Value.Began:F0} at {k.Value.At:F0} held {k.Value.Held:F0} (hold to {k.Value.HoldEnd}), turned {k.Value.Turned:F0}, cuts {k.Value.Cuts}"));
    }

    /// <summary>The scripted fights the driven camera is measured over; HBHT_PLANNER_FIGHTS (comma-separated) narrows them while surveying.</summary>
    private static string[] PlannerFightNames => Environment.GetEnvironmentVariable("HBHT_PLANNER_FIGHTS") is { Length: > 0 } only
        ? only.Split(',') : ["wolves", "bandits", "rats", "wolves split", "bandits split"];

    private PlannerMeasure PlannerFight(string name)
    {
        lock (PlannerFights)
        {
            if (!PlannerFights.TryGetValue(name, out var m))
                PlannerFights[name] = m = MeasurePlanner(name);
            return m;
        }
    }

    /// <summary>
    /// Measures the driven camera over a battle: one of the scripted fights by its name, or any other given as <paramref name="fight"/>
    /// (the name then only labels it).
    /// </summary>
    private PlannerMeasure MeasurePlanner(string name, string? tuning = null, SearchTape? searches = null,
        (Func<Action<Run>, Action<Run>, Run> Play, Action<Run>? Player)? fight = null)
    {
        var m = new PlannerMeasure();
        var (play, player) = fight ?? ChurnPlay(name);
        CameraArena? arena = null;
        Shot? last = null;
        // The bridge in flight: its begin tick, and the last step drawn and the plan's, an axis each (yaw, pitch, distance's log, aim).
        (int Begin, float[] Was, float[] PlanWas)? bridgeAt = null;
        (float Yaw, float Pitch, Vector3 Aim)? speed = null;
        var (run0, wasDriving, wasLive) = (0, false, false);
        Shot? beforeOpen = null;
        DrawnAction? liveWas = null;
        var kindWas = "";
        (int Way, float Run, (int From, float Deg, float RunDeg)? Back) rev = (0, 0, null);
        Shot? goalWas = null;
        float? strikeYaw = null;
        // The last tick the driver arrived into a take from travelling to it, for reversals on arrival.
        var arrived = int.MinValue / 2;
        var travelling = false;
        var rodeWas = false;
        // HBHT_PLANNER_PROBE=name:tick,tick… notes the pose, the plan's start and the coming results at those drawn ticks.
        var probe = (Environment.GetEnvironmentVariable("HBHT_PLANNER_PROBE") ?? "").Split(';').Where(p => p.StartsWith(name + ":", StringComparison.Ordinal))
            .SelectMany(p => p[(name.Length + 1)..].Split(',')).Select(int.Parse).ToHashSet();
        // Every plan searched at once (PlannerThread 2), unless the tuning given says otherwise.
        tuning = "PlannerThread=2," + (tuning ?? Environment.GetEnvironmentVariable("HBHT_PLANNER_TUNING") ?? "");
        var paced = tuning.Contains("PlannerThread=1", StringComparison.Ordinal);
        var frame = System.Diagnostics.Stopwatch.GetTimestamp();
        var poses = new List<string>();
        var faces = new FaceWatch();
        var run = play(player ?? Dwelling, r =>
        {
            r.Battle.CombatCamera.Tuning = r.Battle.CombatCamera.Tuning.Parse(tuning);
            if (searches is not null)
                r.Battle.Searches = searches;
            var director = r.Drawing.Director;
            var measures = m.Measures = new CameraMeasures(r.Drawing);
            r.Watch!.Trace = (f, composer, d, cut) =>
            {
                measures.Step();
                // A worker's search (PlannerThread 1) is given a frame's time, as it has in play, rather than the run's own pace, which
                // steps hundreds of ticks while one search runs: a tick waits up to 1/60 s from the last while a search is in flight.
                if (paced)
                {
                    var next = frame + System.Diagnostics.Stopwatch.Frequency / 60;
                    while (director.Driver.Searching && System.Diagnostics.Stopwatch.GetTimestamp() < next)
                        Thread.Yield();
                    frame = System.Diagnostics.Stopwatch.GetTimestamp();
                }
                var cam = director.Camera;
                if (cam.Motion is not { } motion || cam.Finder is not { } finder)
                    return;
                var shot = motion.Current;
                if (PosesFile is not null)
                    poses.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{name} {d} {cut} {shot.Aim.X:R},{shot.Aim.Y:R},{shot.Aim.Z:R},{shot.Yaw:R},{shot.Pitch:R},{shot.Distance:R}"));
                var driving = director.Driver.Active;
                if (FacesFile is not null)
                    faces.Step(d, shot, cut, driving, composer);
                var live = composer.Live is not null;
                // Every turn opening, a turn straight into another's among them: the turn shown, the character seen, the nearest enemy
                // within OpeningReach framed, a farther one framed where the nearest isn't; the look's angle from the nearest's bearing, the
                // eye's distance from the character and its pitch; and a second on, how far the view has turned.
                var liveNow = composer.Live;
                if (liveNow is { Current: { } opener } && (!wasLive || !ReferenceEquals(liveNow, liveWas)) && beforeOpen is { } b0)
                {
                    arena ??= new CameraArena(r.Battle.Lens, CameraScene.FieldOf(r.Battle), director.Tuning);
                    var of = new CameraField(arena, composer.BodyAt, r.Battle.Combatants);
                    var bodies = of.BodiesAt(d);
                    var drawnNow = Shot.Of(f.Camera.Position, f.Camera.Aim, shot.Yaw);
                    var turned = MathF.Abs(Shot.Wrap(shot.Yaw - b0.Yaw)) * 180 / MathF.PI;
                    var o = new OpeningMeasure { Tick = d, Who = opener.Sheet.Name, Cut = cut, Chained = wasLive, Turn = turned, AimMoved = Vector3.Distance(shot.Aim, b0.Aim), DistanceWas = b0.Distance };
                    if (bodies.FirstOrDefault(x => x.Body == opener) is { Body: not null } me)
                    {
                        o.Seen = arena.Sees(drawnNow, me.Sphere, bodies) is null;
                        o.OffMiddle = ShotFraming.OnScreen(drawnNow, me.At, arena.Lens) is var (x, y, _) ? MathF.Max(MathF.Abs(x), MathF.Abs(y)) : 0;
                        var enemies = bodies.Where(x => x.Body.Hostile && !x.Body.Sheet.IsDead && !x.Body.Freed)
                            .OrderBy(x => Vector2.Distance(new(x.At.X, x.At.Z), new(me.At.X, me.At.Z))).ToList();
                        if (enemies.Count > 0)
                        {
                            var to = new Vector2(enemies[0].At.X - me.At.X, enemies[0].At.Z - me.At.Z);
                            if (to.Length() > 1e-3f)
                                o.OffNearest = MathF.Abs(Shot.Wrap(drawnNow.Yaw - Shot.YawOf(Vector2.Normalize(to)))) * 180 / MathF.PI;
                        }
                        o.Eye = Vector3.Distance(drawnNow.Eye, me.At);
                        o.Pitch = drawnNow.Pitch * 180 / MathF.PI;
                        if (enemies.Count > 0 && Vector2.Distance(new(enemies[0].At.X, enemies[0].At.Z), new(me.At.X, me.At.Z)) < OpeningReach)
                        {
                            o.NearestWithin = true;
                            o.NearestNear = Vector2.Distance(new(enemies[0].At.X, enemies[0].At.Z), new(me.At.X, me.At.Z)) < 15;
                            o.NearestFramed = arena.Framed(drawnNow, enemies[0].Sphere);
                            o.FartherOnly = !o.NearestFramed && enemies.Skip(1).Any(x => arena.Framed(drawnNow, x.Sphere));
                        }
                        o.Framed = enemies.Count(x => arena.Framed(drawnNow, x.Sphere));
                        o.At = me.At;
                    }
                    o.Yaw = shot.Yaw;
                    m.Opened.Add(o);
                }
                foreach (var o in m.Opened.Where(o => o.After is null && d == o.Tick + 60))
                {
                    o.After = MathF.Abs(Shot.Wrap(shot.Yaw - o.Yaw)) * 180 / MathF.PI;
                    o.Moved = r.Battle.Combatants.FirstOrDefault(c => c.Sheet.Name == o.Who) is { } w && composer.BodyAt(w, d) is { } wAt
                        ? Vector2.Distance(new(wAt.X, wAt.Z), new(o.At.X, o.At.Z)) : 0;
                }
                foreach (var o in m.Opened.Where(o => o.MovedAt is null || o.AfterMove is null))
                {
                    if (o.MovedAt is null && d > o.Tick && d <= o.Tick + 1200 && r.Battle.Combatants.FirstOrDefault(c => c.Sheet.Name == o.Who) is { } mw
                        && composer.BodyAt(mw, d) is { } mAt && Vector2.Distance(new(mAt.X, mAt.Z), new(o.At.X, o.At.Z)) > 0.05f && ReferenceEquals(liveNow, composer.Live) && liveNow is not null)
                        (o.MovedAt, o.MoveYaw) = (d, shot.Yaw);
                    else if (o.MovedAt is { } ma && o.AfterMove is null && d == ma + 60)
                        o.AfterMove = MathF.Abs(Shot.Wrap(shot.Yaw - o.MoveYaw!.Value)) * 180 / MathF.PI;
                }
                liveWas = liveNow;
                if (live && !wasLive && beforeOpen is { } b)
                {
                    m.Openings++;
                    var to = cam.Goal;
                    var near = Near(to, b);
                    m.OpeningNotes.Add(string.Create(CultureInfo.InvariantCulture,
                        $"opening at {d}: from {(wasDriving ? "driven" : "present")} pose, {Vector3.Distance(to.Aim, b.Aim):F1} u, {MathF.Abs(Shot.Wrap(to.Yaw - b.Yaw)) * 180 / MathF.PI:F0}°, {(near ? "inside" : "outside")} the keep range, {(cut ? "cut" : "not cut")}"));
                    if (cut)
                        m.OpeningsCut++;
                    else if (Near(shot, b))
                        m.OpeningsKept++;
                    else
                        m.OpeningsOther++;
                }
                wasLive = live;
                beforeOpen = shot;
                if (driving && !wasDriving)
                    m.OpeningNotes.Add(string.Create(CultureInfo.InvariantCulture, $"sequence at {d} from {kindWas}: pose yaw {shot.Yaw * 180 / MathF.PI:F0}°, pitch {shot.Pitch * 180 / MathF.PI:F0}°, distance {shot.Distance:F1}, aim {shot.Aim:F1}, speeds {motion.Speeds}"));
                kindWas = cam.Kind;
                if (probe.Contains(d))
                {
                    var tl = composer.Timeline();
                    var pf = new CameraField(arena ??= new CameraArena(r.Battle.Lens, CameraScene.FieldOf(r.Battle), director.Tuning), composer.BodyAt, r.Battle.Combatants);
                    var from = director.Driver.Plan?.Start ?? shot;
                    m.OpeningNotes.Add(string.Create(CultureInfo.InvariantCulture, $"probe {d}: shown yaw {shot.Yaw * 180 / MathF.PI:F0}° pitch {shot.Pitch * 180 / MathF.PI:F0}° distance {shot.Distance:F1} aim {shot.Aim:F1}; plan start yaw {from.Yaw * 180 / MathF.PI:F0}° pitch {from.Pitch * 180 / MathF.PI:F0}° distance {from.Distance:F1} eye {from.Eye:F1}; {director.Driver.Line}"));
                    foreach (var res in tl.Actions.SelectMany(a => a.Results).Where(x => x.Strike >= d && x.Strike <= d + 60))
                    {
                        var at = res.TargetAt ?? composer.BodyAt(res.Target, res.Strike);
                        var bodies = pf.BodiesAt(res.Strike);
                        var hiders = at is { } a0 ? bodies.Where(bd => bd.Body != res.Target && pf.Arena.Sees(from, new ShotSubject(a0, res.Target.Body.ScaledRadius), [bd]) is CameraRefusal.TargetHiddenByBody).Select(bd => bd.Body.Sheet.Name + (bd.Body == res.Source ? " (the attacker)" : "")) : [];
                        m.OpeningNotes.Add(string.Create(CultureInfo.InvariantCulture, $"  result {res.Kind} at {res.Strike}: {res.Source?.Sheet.Name ?? "-"} ({(res.Source?.Hostile == true ? "enemy" : "party")}) at {res.SourceAt?.ToString("F1", CultureInfo.InvariantCulture) ?? "-"} on {res.Target.Sheet.Name} ({(res.Target.Hostile ? "enemy" : "party")}) at {at?.ToString("F1", CultureInfo.InvariantCulture) ?? "-"}; from the plan's start {(at is { } a1 ? pf.Arena.Sees(from, new ShotSubject(a1, res.Target.Body.ScaledRadius), bodies)?.ToString() ?? "seen" : "-")}, hidden by {string.Join(", ", hiders)}"));
                    }
                    foreach (var e in director.Driver.Log!.Events)
                        m.OpeningNotes.Add("  pending event " + e);
                }
                if (!driving && director.Watching && !live && cut)
                    m.PresentCutsWatching++;
                // A bridge's every axis (yaw, pitch, the distance's log, the aim along its step) moves one way, unless the plan it joins goes
                // the other way there.
                var drv = director.Driver;
                if (driving && drv.Bridging && drv.Log!.Bridges.Count > 0)
                {
                    if (drv.Log!.Bridges[^1].Kind == BridgeKind.Hold)
                        m.HoldTicks++;
                    else
                        m.BridgeTicks++;
                }
                if (driving && drv.Bridging && !cut && drv.Log!.Bridges.Count > 0 && last is { } lb && drv.Plan?.At(d) is { } pb && drv.Plan.At(d - 1) is { } pb0)
                {
                    var kind = drv.Log!.Bridges[^1].Kind;
                    float[] Steps(Shot a, Shot b) => [Shot.Wrap(b.Yaw - a.Yaw) * 60, (b.Pitch - a.Pitch) * 60, MathF.Log(b.Distance / a.Distance) * 60, 0];
                    var step = Steps(lb, shot);
                    var planStep = Steps(pb0, pb);
                    var aimStep = (shot.Aim - lb.Aim) * 60;
                    var planAim = (pb.Aim - pb0.Aim) * 60;
                    if (bridgeAt is not { } ba || ba.Begin != drv.Log!.Bridges[^1].Tick)
                        bridgeAt = (drv.Log!.Bridges[^1].Tick, [.. step, aimStep.X, aimStep.Y, aimStep.Z], [.. planStep, planAim.X, planAim.Y, planAim.Z]);
                    else
                    {
                        // Under a degree a second, a twenty-fifth of the distance or a quarter unit a second either way is a hair of speed: a
                        // bridge set off already a hair past the path it joins.
                        var least = new[] { MathF.PI / 180, MathF.PI / 180, 0.04f, 0.25f };
                        var names = new[] { "yaw", "pitch", "distance", "aim" };
                        for (var i = 0; i < 4; i++)
                        {
                            float was, now0, plan0;
                            if (i < 3)
                                (was, now0, plan0) = (ba.Was[i], step[i], planStep[i]);
                            else
                            {
                                var w = new Vector3(ba.Was[4], ba.Was[5], ba.Was[6]);
                                var u = w.LengthSquared() > 1e-8f ? Vector3.Normalize(w) : Vector3.Zero;
                                (was, now0, plan0) = (w.Length(), Vector3.Dot(aimStep, u), Vector3.Dot(planAim, u));
                            }
                            if (MathF.Abs(was) > least[i] && now0 * was < 0 && MathF.Abs(now0) > least[i] && plan0 * was >= 0)
                                m.BridgeReversals.Add(string.Create(CultureInfo.InvariantCulture, $"{kind} from {ba.Begin}: the {names[i]} turned back at {d}"));
                        }
                        // Only the axes moving count as the way they went.
                        for (var i = 0; i < 3; i++)
                            if (MathF.Abs(step[i]) > least[i])
                                ba.Was[i] = step[i];
                        if (aimStep.Length() > least[3])
                            (ba.Was[4], ba.Was[5], ba.Was[6]) = (aimStep.X, aimStep.Y, aimStep.Z);
                    }
                }
                else
                    bridgeAt = null;
                // What's drawn is the plan (section 10): every tick the driver has the picture on a plan, riding no lead-in and no bridge in
                // flight, the pose shown is the plan's pose for the tick.
                if (driving && !director.Driver.Bridging && !director.Driver.Riding && director.Driver.Plan?.At(d) is { } planned)
                {
                    m.Predictions++;
                    var off = MathF.Max(MathF.Abs(Shot.Wrap(planned.Yaw - shot.Yaw)) + MathF.Abs(planned.Pitch - shot.Pitch), Vector3.Distance(planned.Aim, shot.Aim) + MathF.Abs(planned.Distance - shot.Distance));
                    m.PredictionOff = MathF.Max(m.PredictionOff, off);
                    if (off > 1e-3f)
                    {
                        m.PredictionsMissed++;
                        m.Notes.Add($"drawn off the plan at {d} by {off}");
                    }
                }
                // Rule 9's arrival: from leaving to a second after arriving, how far the pose shown stands past the take's own pose for the
                // tick, the way the transition went (the yaw's turn, the aim's slide), and how far it then comes back (Arrival).
                if (driving && director.Driver.Plan is { } ap && director.Driver.Where.Take is var an and >= 0 && an < ap.Transitions.Count
                    && ap.Transitions[an] is { Cut: false } atr && d >= atr.Leave && d <= atr.Arrive + 60 && ap.At(atr.Leave) is { } from0)
                {
                    var into = ap.Takes[an].Take;
                    var to0 = into.Running(atr.Arrive);
                    // Travelling, against where it's headed; arrived, against the take's pose running on.
                    var now0 = d < atr.Arrive ? to0 : into.Running(d);
                    var turnWay = Shot.Wrap(to0.Yaw - from0.Yaw);
                    var yawPast = MathF.Abs(turnWay) > MathF.PI / 180 ? Shot.Wrap(shot.Yaw - now0.Yaw) * MathF.Sign(turnWay) * 180 / MathF.PI : 0;
                    var slide = to0.Aim - from0.Aim;
                    var aimPast = slide.Length() > 0.5f ? Vector3.Dot(shot.Aim - now0.Aim, Vector3.Normalize(slide)) : 0;
                    var yawAlong = MathF.Abs(turnWay) > MathF.PI / 180 ? Shot.Wrap(shot.Yaw - from0.Yaw) * MathF.Sign(turnWay) * 180 / MathF.PI : 0;
                    var aimAlong = slide.Length() > 0.5f ? Vector3.Dot(shot.Aim - from0.Aim, Vector3.Normalize(slide)) : 0;
                    var key = (RuntimeHelpers.GetHashCode(ap.Takes[an]), atr.Leave);
                    if (!m.Past.TryGetValue(key, out var arrival))
                        m.Past[key] = arrival = new Arrival { Arrive = atr.Arrive, Slide = slide.Length() };
                    arrival.Add(yawPast, aimPast, yawAlong, aimAlong);
                }
                // Rule 19's arriving: by the tick a take is due, what's left of the change is no more than FloatShare of it (and the
                // strike's hair, the aim's least slide, beside it for a change too small to share).
                if (driving && !director.Driver.Bridging && director.Driver.Plan is { } dp && director.Driver.Where.Take is var dn and >= 0 && dn < dp.Transitions.Count
                    && dp.Transitions[dn] is { Cut: false, Need: > 0 } dtr && d == Math.Max(dp.Takes[dn].Due, dtr.Arrive) && dp.At(dtr.Leave) is { } dfrom)
                {
                    var own = dp.Takes[dn].Take.Running(d);
                    var to1 = dp.Takes[dn].Take.Running(dtr.Arrive);
                    var turn = MathF.Abs(Shot.Wrap(to1.Yaw - dfrom.Yaw));
                    var yawLeft = MathF.Abs(Shot.Wrap(shot.Yaw - own.Yaw));
                    var aimLeft = Vector3.Distance(shot.Aim, own.Aim);
                    var share = MathF.Max(yawLeft / MathF.Max(turn, m.Tuning.FloatStrikeTurn * MathF.PI / 180 / m.Tuning.FloatShare),
                        aimLeft / MathF.Max(Vector3.Distance(to1.Aim, dfrom.Aim), m.Tuning.FloatStrikeAim / m.Tuning.FloatShare));
                    if (share > m.LeftAtDue.Share)
                        m.LeftAtDue = (share, d);
                }
                // The stick is the player's once the turn is opened in the drawing (live): a turn the battle waits in while earlier
                // actions still draw (Start Early's pending turn) is watched.
                if (driving && live && f.State == CombatState.Turn && r.Battle.State == CombatState.Turn)
                {
                    if (m.StickDriven++ == 0)
                        m.StickNote = $"first at {d}: {director.Driver.Line}";
                }
                if (driving)
                {
                    m.Watching++;
                    var nowTravelling = director.Driver.Where.Travelling;
                    if (travelling && !nowTravelling)
                        arrived = d;
                    travelling = nowTravelling;
                    if (cut)
                    {
                        m.CutsWatching++;
                        m.Notes.Add($"cut while watching at {d}: {director.Driver.Log!.Cuts.LastOrDefault()}");
                    }
                    // Riding the aim's pan, committed mid-way (section 12), is the pan's rate, not the watch's.
                    if (director.Driver.Riding)
                        m.Rode++;
                    if (last is { } p && wasDriving && !cut)
                    {
                        var still = MathF.Abs(Shot.Wrap(shot.Yaw - p.Yaw)) < 1e-4f && MathF.Abs(shot.Pitch - p.Pitch) < 1e-4f
                            && MathF.Abs(shot.Distance - p.Distance) < 1e-3f && Vector3.Distance(shot.Aim, p.Aim) < 1e-3f;
                        run0 = still ? run0 + 1 : 0;
                        m.RestLongest = Math.Max(m.RestLongest, run0);
                        var ys = Shot.Wrap(shot.Yaw - p.Yaw) * 60 / (MathF.PI / 180);
                        var ps = (shot.Pitch - p.Pitch) * 60 / (MathF.PI / 180);
                        var aims = (shot.Aim - p.Aim) * 60;
                        var capped = !director.Driver.Riding && !rodeWas;
                        if (capped)
                        {
                            m.YawRate = MathF.Max(m.YawRate, MathF.Abs(ys));
                            m.PitchRate = MathF.Max(m.PitchRate, MathF.Abs(ps));
                        }
                        if (speed is { } s && capped)
                        {
                            if (MathF.Abs(ys - s.Yaw) * 60 > m.YawAccel)
                                (m.YawAccel, m.YawAccelAt) = (MathF.Abs(ys - s.Yaw) * 60, d);
                            m.PitchAccel = MathF.Max(m.PitchAccel, MathF.Abs(ps - s.Pitch) * 60);
                            m.AimFar = MathF.Max(m.AimFar, MathF.Max(MathF.Abs(shot.Aim.X), MathF.Max(MathF.Abs(shot.Aim.Y), MathF.Abs(shot.Aim.Z))));
                            if ((aims - s.Aim).Length() * 60 > m.AimAccel)
                                (m.AimAccel, m.AimAccelAt) = ((aims - s.Aim).Length() * 60, d);
                        }
                        if (Environment.GetEnvironmentVariable("HBHT_TRACE_YAW") is { } yawFile)
                            File.AppendAllText(yawFile, $"{name} {d} yaw/s {ys:F3} bridging {director.Driver.Bridging} planyaw {(director.Driver.Plan?.At(d)?.Yaw ?? 0) * 180 / MathF.PI:F4} drawn {shot.Yaw * 180 / MathF.PI:F4} fits {(director.Driver.Plan is { } yp && director.Driver.Where.Take >= 0 && !yp.Transitions[director.Driver.Where.Take].Cut ? yp.Path(director.Driver.Where.Take).Fits : null)} {director.Driver.Line}{Environment.NewLine}");
                        speed = (ys, ps, aims);
                        // A turn one way and back: the run's way, how far it went, and, once it's turned, how far back since.
                        var dy = Shot.Wrap(shot.Yaw - p.Yaw) * 180 / MathF.PI;
                        m.YawWhole += MathF.Abs(dy);
                        var way = MathF.Abs(dy) < 0.3f / 60 ? 0 : MathF.Sign(dy);
                        if (way != 0 && way == rev.Way)
                            rev.Run += MathF.Abs(dy);
                        else if (way != 0)
                        {
                            if (rev.Run >= PlannerMeasure.ReverseRun)
                                rev.Back = (d, 0f, rev.Run);
                            rev.Way = way;
                            rev.Run = MathF.Abs(dy);
                        }
                        if (rev.Back is { } bk)
                        {
                            if (d - bk.From > 30)
                                rev.Back = null;
                            else if (way == rev.Way)
                            {
                                var got = bk.Deg + MathF.Abs(dy);
                                if (got > PlannerMeasure.ReverseBack)
                                {
                                    m.Reversals++;
                                    var onArrival = Math.Abs(bk.From - arrived) <= 30;
                                    if (onArrival)
                                        m.ReversalsArriving++;
                                    m.ReversalNotes.Add(string.Create(CultureInfo.InvariantCulture, $"reversal{(onArrival ? $" on arrival ({arrived})" : "")} at {bk.From}: {bk.RunDeg:F1}° then back; {director.Driver.Line}; {(director.Driver.Plan is { } rp && director.Driver.Where.Take is var wt and >= 0 && wt < rp.Transitions.Count ? $"into it {rp.Transitions[wt].Turn:F1}° leaving {rp.Transitions[wt].Leave} need {rp.Transitions[wt].Need}: {string.Join(", ", rp.Transitions[wt].Terms.Select(x => $"{x.Name} {x.Cost:F0}"))}" : "")}"));
                                    rev.Back = null;
                                }
                                else
                                    rev.Back = bk with { Deg = got };
                            }
                        }
                        var goal = director.Driver.Goal;
                        if (goalWas is { } gw)
                        {
                            var gway = MathF.Sign(Shot.Wrap(goal.Yaw - gw.Yaw));
                            var ahead = Shot.Wrap(shot.Yaw - goal.Yaw) * 180 / MathF.PI * way;
                            if (way != 0 && gway != way && ahead > 0)
                                m.PastGoal = MathF.Max(m.PastGoal, ahead);
                        }
                        goalWas = goal;
                    }
                    else
                    {
                        speed = null;
                        rev = (0, 0, null);
                        goalWas = null;
                    }
                    var eye = shot.Eye;
                    if (finder.Sight.GroundAt(eye.X, eye.Z, MathF.Max(eye.Y, shot.Aim.Y) + 30) is { } ground && f.Camera.Position.Y < ground + 0.05f)
                        m.BelowGround++;
                }
                else
                {
                    speed = null;
                    run0 = 0;
                    rev = (0, 0, null);
                    goalWas = null;
                    strikeYaw = null;
                }
                wasDriving = driving;
                rodeWas = director.Driver.Riding;
                last = shot;
                // Every result as it strikes, by the one sight test: seen, or why not, and whose camera had it.
                arena ??= new CameraArena(r.Battle.Lens, CameraScene.FieldOf(r.Battle), director.Tuning);
                var field = new CameraField(arena, composer.BodyAt, r.Battle.Combatants);
                var drawn = Shot.Of(f.Camera.Position, f.Camera.Aim, shot.Yaw);
                foreach (var res in composer.Timeline().Actions.SelectMany(a => a.Results).Where(x => x.Strike == d))
                {
                    if ((res.TargetAt ?? composer.BodyAt(res.Target, d)) is not { } at)
                        continue;
                    m.Struck++;
                    // Rule 19: what's left of a soft landing's tail at the strike, against the take's own pose.
                    if (driving && !director.Driver.Bridging && !director.Driver.Where.Travelling && director.Driver.Plan is { } lp && director.Driver.Where.Take is var lt and >= 0 && lt < lp.Takes.Count)
                    {
                        var own = lp.Takes[lt].Take.Running(d);
                        m.LeftAtStrike = (MathF.Max(m.LeftAtStrike.Yaw, MathF.Abs(Shot.Wrap(shot.Yaw - own.Yaw)) * 180 / MathF.PI),
                            MathF.Max(m.LeftAtStrike.Aim, Vector3.Distance(shot.Aim, own.Aim)));
                    }
                    var why = arena.Sees(drawn, new ShotSubject(at, res.Target.Body.ScaledRadius), field.BodiesAt(d));
                    m.LastStrike = (d, driving, why is null);
                    if (driving)
                    {
                        m.EyeToTarget.Add(Vector3.Distance(drawn.Eye, at));
                        m.Bystanders.Add(field.BodiesAt(d).Count(x => x.Body != res.Target && x.Body != res.Source && arena.Framed(drawn, new ShotSubject(x.At, x.Radius))));
                        if (strikeYaw is { } sy)
                            m.StrikeTurnMost = MathF.Max(m.StrikeTurnMost, MathF.Abs(Shot.Wrap(shot.Yaw - sy)) * 180 / MathF.PI);
                        strikeYaw = shot.Yaw;
                    }
                    // A strike seen from a bridge in flight no worse than the plan has it.
                    if (driving && director.Driver.Bridging && director.Driver.Log!.Bridges.Count > 0 && director.Driver.Log!.Bridges[^1].Kind != BridgeKind.Hold && director.Driver.Plan?.At(d) is { } pl)
                    {
                        var farther = Vector3.Distance(drawn.Eye, at) - Vector3.Distance(pl.Eye, at);
                        var src = res.Source is { } sc && sc != res.Target && composer.BodyAt(sc, d) is { } sat ? new ShotSubject(sat, sc.Body.ScaledRadius) : (ShotSubject?)null;
                        var hidden = src is { } ss && arena.Sees(drawn, ss, field.BodiesAt(d)) is not null && arena.Sees(pl, ss, field.BodiesAt(d)) is null;
                        var targetWorse = why is not null && arena.Sees(pl, new ShotSubject(at, res.Target.Body.ScaledRadius), field.BodiesAt(d)) is null;
                        if (farther > 1 || hidden || targetWorse)
                            m.BridgeStrikesWorse.Add(string.Create(CultureInfo.InvariantCulture, $"{director.Driver.Log!.Bridges[^1].Kind} from {director.Driver.Log!.Bridges[^1].Tick}: {res.Target.Sheet.Name} struck at {d}, {farther:F1} farther{(hidden ? ", the attacker hidden" : "")}{(targetWorse ? ", the struck unseen" : "")}"));
                    }
                    if (why is null)
                    {
                        m.Seen++;
                        continue;
                    }
                    var bin = $"{(driving ? "driven" : live ? "in a turn" : "present camera")}: {why}";
                    m.Unseen[bin] = m.Unseen.GetValueOrDefault(bin) + 1;
                    m.Notes.Add($"struck unseen at {d}: {res.Target.Sheet.Name} ({bin}); {director.Driver.Line}");
                }
            };
        });
        if (PosesFile is not null)
            lock (PlannerFights)
                File.AppendAllLines(PosesFile, poses);
        if (FacesFile is not null)
            lock (PlannerFights)
                File.AppendAllLines(FacesFile, faces.Lines(name));
        m.Watched = run.Watch;
        m.Measures?.Done();
        var dr = run.Drawing.Director.Driver;
        m.LeadNote = $"lead-ins {dr.Log!.LeadIns.Count}, ending after the first strike {dr.Log!.LeadIns.Count(x => x.Strike is { } s && s <= x.End)}, longest {dr.Log!.LeadIns.Select(x => x.End - x.Tick + 1).DefaultIfEmpty().Max()} ticks";
        (m.Slowest, m.Plans, m.Replans) = (run.Slowest, dr.Plans, dr.Replans);
        m.Digest = run.Recorded;
        (m.CutNotes, m.Tuning) = (dr.Log!.Cuts, run.Drawing.Director.Tuning);
        (m.UnplannedNotes, m.EmptyNotes) = (dr.Log!.UnplannedNotes, dr.Log!.EmptyNotes);
        (m.RanOn, m.TurnedBack, m.JoinedDropped) = (dr.RanOn, dr.TurnedBack, dr.JoinedDropped);
        m.BridgeLongest = dr.Log!.Bridges.Select(b => b.Ticks).DefaultIfEmpty().Max();
        m.BridgeNote = $"bridges {dr.Log!.Bridges.Count(b => b.Kind != BridgeKind.Hold)} over {m.BridgeTicks} ticks of {m.Watching} watching, holds {dr.Log!.Bridges.Count(b => b.Kind == BridgeKind.Hold)} over {m.HoldTicks}; "
            + string.Join(", ", dr.Log!.Bridges.GroupBy(b => b.Kind).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()} (ticks median {g.Select(b => b.Ticks).Order().ElementAt(g.Count() / 2)}, most {g.Max(b => b.Ticks)})"));
        m.BridgeUnfit = [.. dr.Log!.Bridges.Where(b => !b.Fits).Select(b => $"{b.Kind} at {b.Tick}")];
        m.Notes.Add("bridges: " + string.Join(", ", dr.Log!.Bridges.Select(b => $"{b.Tick}+{b.Ticks} {b.Kind}{(b.Fits ? "" : " unfit")}")));
        m.Notes.AddRange(m.BridgeReversals.Select(x => "bridge reversal: " + x));
        m.Notes.AddRange(m.BridgeStrikesWorse.Select(x => "bridge strike worse: " + x));
        m.Notes.AddRange(m.ReversalNotes);
        (m.FirstLate, m.Hurried) = (dr.Log!.FirstLate, dr.Hurried);
        (m.Landed, m.SearchesCancelled, m.Landings) = (dr.Log!.Landings.Count, dr.SearchesCancelled, [.. dr.Log!.Landings]);
        m.Notes.AddRange(dr.Log!.Events.Select(e => "event " + e));
        foreach (var o in m.Opened.Where(o => !o.Seen || o.NearestWithin && !o.NearestFramed || o.OffMiddle > m.Tuning.TakeMiddle))
        {
            foreach (var c in dr.Log!.Openings.Where(c => Math.Abs(c.Tick - o.Tick) <= 2 && c.Who.Sheet.Name == o.Who))
                m.Notes.Add(string.Create(CultureInfo.InvariantCulture, $"opening {c.Tick} {o.Who}: kept {c.Kept}; {(c.Choice is { } ch ? $"pose yaw {ch.Pose.Yaw * 180 / MathF.PI:F0}° pitch {ch.Pose.Pitch * 180 / MathF.PI:F0}° distance {ch.Pose.Distance:F1}, nearest {ch.Nearest?.Sheet.Name}, cost {ch.Judgement.Cost:F1}: {string.Join(", ", ch.Judgement.Terms.Select(x => $"{x.Name} {x.Cost:F2}"))}" : "none")}"));
        }
        var chosen = dr.Log!.Openings.Where(o => o.Choice is not null).ToList();
        m.OpeningCost = chosen.Count == 0 ? $"opening shots chosen 0 of {dr.Log!.Openings.Count}" : string.Create(CultureInfo.InvariantCulture,
            $"opening shots chosen {chosen.Count} of {dr.Log!.Openings.Count}: sight tests most {chosen.Max(o => o.Choice!.SightTests)}");
        return m;

        static bool Near(Shot a, Shot b) => Vector3.Distance(a.Aim, b.Aim) <= 8 && MathF.Abs(Shot.Wrap(a.Yaw - b.Yaw)) <= 30 * MathF.PI / 180;
    }

    [Fact]
    public void TheChainDrivesWatchingInTheScriptedFights()
    {
        var output = TestContext.Current.TestOutputHelper;
        var file = Environment.GetEnvironmentVariable("HBHT_PLANNER_OUT");
        foreach (var name in PlannerFightNames)
        {
            var m = PlannerFight(name);
            output?.WriteLine($"{name}: {m}");
            output?.WriteLine($"{name}: {m.Turns()}; {m.OpeningCost}");
            output?.WriteLine($"{name}: {m.Watch()}; {m.Arrivals()}");
            if (file is { Length: > 0 })
                File.AppendAllLines(file, [$"{name}: {m}", $"{name}: {m.Turns()}; {m.OpeningCost}", $"{name}: {m.Watch()}; {m.Arrivals()}", .. m.Opened.Select(o => "  " + o), .. m.OpeningNotes.Select(n => "  " + n), .. m.Notes.Select(n => "  " + n)]);
        }
    }

    /// <summary>
    /// The driven camera's guarantees over one scripted fight, whatever thread plans (section 10): what the player sees of it
    /// (<see cref="Watched"/>), and the chain's own contract: every strike planned for, no plan put in place empty, what's drawn the
    /// plan's pose, and its cuts the chain's opening or the net's.
    /// </summary>
    private static void Guarantees(string name, PlannerMeasure m, Action<bool, string> Check)
    {
        Watched(name, m, Check);
        // Every strike while watching has a take planned for it as it strikes, and no plan is put in place without one (section 10).
        Check(m.UnplannedNotes.Count == 0, $"{name}: strikes no take was for: {string.Join("; ", m.UnplannedNotes)}");
        Check(m.EmptyNotes.Count == 0, $"{name}: plans put in place empty: {string.Join("; ", m.EmptyNotes)}");
        Check(m.Predictions > 0 && m.PredictionsMissed == 0, $"{name}: of {m.Predictions} ticks drawn on a plan, {m.PredictionsMissed} off the plan's pose (most {m.PredictionOff})");
        var bad = m.CutNotes.Where(n => !n.ByTheNet && n.Into != 1).ToList();
        Check(bad.Count == 0, $"{name}: cuts not the chain's opening or the net's: {string.Join("; ", bad)}");
    }

    /// <summary>
    /// What the player sees of the driven camera over any battle (section 13): every result seen as it strikes by the one sight test,
    /// never at rest for a second while watching, the turn, the pitch and the travel within the mover's caps between cuts (the aim's pan
    /// ridden aside, section 12), the eye above ground, the picture never the driver's in a turn opened to the player, the last blow
    /// watched, and the bridges and arrivals in the limits.
    /// </summary>
    private static void Watched(string name, PlannerMeasure m, Action<bool, string> Check)
    {
        var t = m.Tuning;
        Check(m.Struck == m.Seen + m.Unseen.Values.Sum(), $"{name}: the bins don't add up: {m}");
        Check(m.Unseen.Count == 0, $"{name}: unseen {string.Join(", ", m.Unseen)}; {string.Join("; ", m.Notes.Where(n => n.StartsWith("struck", StringComparison.Ordinal)))}");
        Check(m.RestLongest < 60, $"{name}: at rest {m.RestLongest} ticks while watching");
        Check(m.YawRate <= t.StopTurnSpeed * 1.01f, $"{name}: yaw rate {m.YawRate}°/s (rode {m.Rode}, {m.LeadNote})");
        Check(m.PitchRate <= t.ControlPitchRate * 1.01f, $"{name}: pitch rate {m.PitchRate}°/s");
        Check(m.YawAccel <= t.StopTurnAcceleration * PlannerLimitSlack, $"{name}: yaw acceleration {m.YawAccel}°/s² at {m.YawAccelAt}");
        Check(m.PitchAccel <= t.StopTurnAcceleration * PlannerLimitSlack, $"{name}: pitch acceleration {m.PitchAccel}°/s²");
        // Slack for the mover's stepping, 20.1 to 20.2 against 20 since slice 5; and the aim's float places, which the acceleration's second
        // difference reads to two of their steps a tick: half a u/s² near the origin, 1.8 at arena 24's 2,275 (21.4 there on Dec 7).
        var places = 2 * (MathF.BitIncrement(m.AimFar) - m.AimFar) * 3600;
        Check(m.AimAccel <= MathF.Max(t.TravelAcceleration, t.Caps.Aim) * PlannerLimitSlack + places,
            $"{name}: aim acceleration {m.AimAccel} u/s² at {m.AimAccelAt} (the places' allowance {places:F2})");
        Check(m.BelowGround == 0, $"{name}: below ground {m.BelowGround}");
        // Section 4: the driver has the picture only while nobody has the stick, and the battle's last blow is watched under it.
        Check(m.StickDriven == 0, $"{name}: driven {m.StickDriven} ticks of the player's turn, {m.StickNote}");
        Check(m.LastStrike.Driven && m.LastStrike.Seen, $"{name}: the last strike at {m.LastStrike.Tick}, driven {m.LastStrike.Driven}, seen {m.LastStrike.Seen}");
        // Every change of path under the camera is bridged within the limits, moving each axis one way unless its new plan goes the
        // other, and no strike is seen from a bridge worse than its plan has it (section 10).
        Check(m.BridgeUnfit.Count == 0, $"{name}: bridges not fitting the limits: {string.Join(", ", m.BridgeUnfit)}");
        Check(m.BridgeReversals.Count == 0, $"{name}: bridges turning back: {string.Join("; ", m.BridgeReversals)}");
        Check(m.BridgeStrikesWorse.Count == 0, $"{name}: strikes seen worse from a bridge: {string.Join("; ", m.BridgeStrikesWorse)}");
        // Rule 9: a move arrives once, neither the turn nor the slide past where it's headed.
        Check(!m.Past.Values.Any(p => p.Yaw > 1 || p.Aim > 0.25f), $"{name}: {m.Arrivals()}: {string.Join("; ", m.Past.Where(p => p.Value.Yaw > 1 || p.Value.Aim > 0.25f).Select(p => $"arriving {p.Value.Arrive}: {p.Value.Yaw:F2}°, {p.Value.Aim:F2} of {p.Value.Slide:F1}"))}");
        // Rule 19: arriving is in substance by the tick due (what's left no more than FloatShare of the change), and what a soft
        // landing leaves at a strike is too little to tell. Slack for the mover's stepping, as the limits'.
        Check(m.LeftAtDue.Share <= t.FloatShare * PlannerLimitSlack, $"{name}: {m.Arrivals()}");
        Check(m.LeftAtStrike.Yaw <= t.FloatStrikeTurn * PlannerLimitSlack && m.LeftAtStrike.Aim <= t.FloatStrikeAim * PlannerLimitSlack, $"{name}: {m.Arrivals()}");
    }

    /// <summary>
    /// What the driven camera guarantees over the five scripted fights (section 13), every plan searched at once (PlannerThread 2), at
    /// what it does now: every result seen, binned by why where not; never a second at rest; the turn, the pitch and the travel within the
    /// mover's caps between cuts; the eye above the ground; its cuts while watching counted, each the chain's opening cut or the net's;
    /// reversals counted; a sequence's first plan covering what the timeline holds up to the horizon; and the battle the same as under the
    /// present camera.
    /// </summary>
    [Fact]
    public void TheDrivenCameraKeepsItsGuaranteesInTheScriptedFights()
    {
        // Cuts while watching, and reversals, by fight, every plan searched at once (re-derived so on Dec 4, the pumped planner gone).
        var expected = new Dictionary<string, (int Cuts, int Reversals)>
        {
            // Cuts: bandits' the chain's own cut into a sequence's first take at 4847, 10 ticks in (Alaron struck at 4877 hidden by a body
            // from the start pose, the take that sees him 164° round). Reversals, none a bridge's: wolves' 2135, 3668 and 4645 (turns of
            // 2° to 4° into a first take, priced against the move left and still the cheapest), 3751 (12° into a push-in) and 3958 (on
            // arriving into a push-in over two moments); bandits' 11170 (a replan's push-in) and 11482 (a 63° turn into a take over three
            // moments, priced against); wolves split's 3108 (31° into a push-in) and 5232 (the pan ridden, turned back into a pull-out);
            // bandits split's 5154 (2° into a push-in, short of time). Pumped, the same fights had 3, 1, 0, 2 and 0, with bandits' cut at
            // 4856: a plan searched at once lands on the tick it's begun and covers the horizon, so the sequences open and replan otherwise
            // from their first plan on.
            // Slice 19's near-first search (Dec 4): bandits' 11170 is gone, its replan choosing another
            // take; bandits split gains 7710, a 70° run ending as the camera leaves for a pull-out turned 0.2° the other way at 7692.
            // Slice 22 (Dec 6): wolves' 3751 and bandits split's 7710 are gone, with the moves the turn's opening would cut off no longer begun (plans and strikes unchanged).
            // Slice 25 (Dec 6, rule 21): rats gain the chain's own cut at 12623, out of a pose the watch took from the aim 0.30 from a
            // rock, the glide past it priced as through scenery; bandits split gains 8494, a 47° pull-out's run turned back on its way.
            ["wolves"] = (0, 4), ["bandits"] = (1, 1), ["rats"] = (1, 0), ["wolves split"] = (0, 2), ["bandits split"] = (0, 2),
        };
        // Every fight's every guarantee is checked and the misses reported together, so one run surveys all five.
        var misses = new List<string>();
        void Check(bool ok, string why) { if (!ok) misses.Add(why); }
        foreach (var name in PlannerFightNames)
        {
            var m = PlannerFight(name);
            Guarantees(name, m, Check);
            Check(m.Tuning.PlannerThread == 2 && m.Landed > 0, $"{name}: no plan landed");
            // At once, a search is never in flight to be cancelled, nor late to be hurried.
            Check(m.SearchesCancelled == 0 && m.Hurried == 0, $"{name}: cancelled {m.SearchesCancelled}, hurried {m.Hurried}");
            if (expected.TryGetValue(name, out var e))
            {
                Check(e.Cuts == m.CutsWatching && m.CutNotes.Count == m.CutsWatching, $"{name}: cuts while watching {m.CutsWatching} ({m.CutNotes.Count} noted), expected {e.Cuts} ({m.LeadNote}): {string.Join("; ", m.CutNotes)}");
                Check(e.Reversals == m.Reversals, $"{name}: reversals {m.Reversals}, expected {e.Reversals}: {string.Join("; ", m.ReversalNotes)}");
            }
            // The opening shot (section 11): the character seen, the nearest enemy within reach framed, and no farther one framed in its
            // place where one is within PlannerOpenFall and a follow pose (6 to 14 units back, 10 to 18 degrees up) sees it: rats' Rheda at
            // 12004 and 13516 have none, the nearest rat 27 units off behind a rise in the ground from every follow pose and seen only from 24
            // units back at 30 degrees up, which the opening doesn't go to (rule 8); and the view still a second on with the character standing.
            var opened = new Dictionary<string, (int Unseen, int Unframed, int Farther, int Turned)>
            {
                // With the enemy weighed by its distance alone, a kept pose only one holding the character inside TakeMiddle, and the opener's
                // pose never reframed by the director: unseen 0 (rats' Alaron at 7885 was reframed behind a rat) and a farther framed 0 (rats'
                // 7583, reframed too). Bandits split's Brenna at 6535, the Bandit Boss near and unframed, is the weights as found: the pose
                // chosen pays 45 and 39 for the bandits unseen and 30 for her face, cheaper than any pose framing them that was judged.
                // Turned standing: bandits' and wolves split's one each.
                // Bandits split's Rheda at 15137 joins Brenna's 6535 with the turn against the moves priced, opening from where watching
                // now ends with every enemy unframed: the opening's weights again.
                // Wolves' 0 to 2 with the transitions' turn against the moves priced: Sholeh at 3333 and Brenna at 4159 open on cuts of
                // 35° and 28° from where watching now ends, and the present camera's follow shot (slice 7's to replace) turns 12° and 21° after.
                // Back to 0 with the per-strike distance, watching ending elsewhere again.
                // TakeBystander 2: wolves split's Rheda at 4598 opens with the nearest wolf unframed and its one turned standing gone, the
                // opening's weights from where watching now ends; bandits split's unframed 1 to 2 (Brenna's 6535 and one more) and its
                // turned standing gone, the same way.
                // The follow camera: turned standing rats 1 to 0, and bandits split 0 to 3 (Rheda at 15137 and 15557 among them, each
                // with the nearest within 15 unframed and the view turning 46° to 52° a second after they first move): moved with the
                // follow camera, not traced further.
                // The aim (slice 8): bandits split's unframed 2 to 0 and turned standing 3 to 2, wolves split's unframed 1 to 2 (Rheda at
                // 4598 and 5826), watching ending elsewhere.
                // The graded sight test (Nov 29's rule 3): wolves split's unframed 2 to 0 and turned standing 0 to 1, the openings' weights
                // from where watching now ends, the opening's own subjects seen or not by the stricter test. Not traced further: the opening
                // is being rebuilt to rule 17's one shot.
                // Rule 12's attacker and the distance from the struck (section 8): bandits' turned standing 0 to 4 (Rheda at 13691 among them,
                // the nearest unframed), wolves split's Rheda at 4598 unframed again and its one turned standing gone, each from where watching
                // now ends. Not traced further: the opening is being rebuilt.
                // Rule 17's opening: wolves split's unframed 2 to 0 (the look within 30° of the nearest wolf), bandits split's turned
                // standing 2 to 0 (the opener's pose held standing without the director's reframe).
                                // Slice 25: rats' turned standing 0 to 1, an opening from the pose the cut at 12623 left.
                ["wolves"] = (0, 0, 0, 0), ["bandits"] = (0, 0, 0, 0), ["rats"] = (0, 0, 0, 1), ["wolves split"] = (0, 0, 0, 0), ["bandits split"] = (0, 0, 0, 0),
            };
            if (opened.TryGetValue(name, out var oe))
            {
                var got = (m.Opened.Count(o => !o.Seen), m.Opened.Count(o => o.NearestNear && !o.NearestFramed), m.Opened.Count(o => o.FartherOnly),
                    m.Opened.Count(o => o.After >= 10 && o.Moved < 0.1f));
                Check(got == oe, $"{name}: openings unseen, nearest unframed, a farther framed, turned standing {got}, expected {oe}: {string.Join("; ", m.Opened.Where(o => !o.Seen || o.NearestWithin && !o.NearestFramed))}");
            }
        }
        Assert.True(misses.Count == 0, string.Join("\n", misses));
        // The rules play the same whatever the camera: the wolves under the present camera, tick for tick but the bodies' numbers.
        if (PlannerFightNames.Contains("wolves"))
        {
            var (play, player) = ChurnPlay("wolves");
            var plain = play(player ?? Dwelling, _ => { }).Recorded;
            var driven = PlannerFight("wolves").Digest;
            Assert.Equal(plain.Count, driven.Count);
            for (var i = 0; i < plain.Count; i++)
                Assert.True(RulesAlone(plain[i]) == RulesAlone(driven[i]), $"tick {i} apart: {RulesAlone(plain[i])} / {RulesAlone(driven[i])}");
        }
    }

    /// <summary>A tick's digest with the bodies' numbers masked: the rules alone.</summary>
    private static string RulesAlone(string digest)
    {
        var d = digest[..digest.IndexOf(" | emitters", StringComparison.Ordinal)];
        var (from, to) = (d.IndexOf("| bodies", StringComparison.Ordinal), d.IndexOf("| visuals", StringComparison.Ordinal));
        return d[..from] + System.Text.RegularExpressions.Regex.Replace(d[from..to], @"-?\d+\.\d+(E-?\d+)?", "#") + d[to..];
    }

    /// <summary>
    /// Where the bodies are drawn, frozen for a plan searched apart (<see cref="BattleComposer.Frozen"/>), is what the composer forecasts
    /// on the tick it's frozen, for every tick to come and long past the forecast's end, and nothing for a tick gone by.
    /// </summary>
    [Fact]
    public void PlacesFrozenAreTheComposersForecastOnTheTickFrozen()
    {
        var (play, player) = ChurnPlay("wolves");
        var (asked, frozen, misses) = (0, 0, new List<string>());
        play(player ?? Dwelling, r =>
        {
            var bodies = r.Battle.Combatants;
            r.Watch!.Trace = (f, composer, d, cut) =>
            {
                if (d % 37 != 0)
                    return;
                var now = composer.Timeline().Now;
                var place = composer.Frozen([.. bodies]);
                frozen++;
                foreach (var b in bodies)
                {
                    for (var k = now - 3; k < now + 900; k++)
                    {
                        asked++;
                        var (want, got) = (k < now ? null : composer.BodyAt(b, k), place(b, k));
                        if (want != got && misses.Count < 10)
                            misses.Add($"{b} at {k} frozen on {now}: {got}, forecast {want}");
                    }
                }
            };
        });
        Assert.True(frozen > 20 && asked > 100_000, $"frozen {frozen} times, {asked} asked");
        Assert.True(misses.Count == 0, string.Join("\n", misses));
    }

    /// <summary>
    /// A tape's account of the worker (section 10, <see cref="SearchTape"/>): a scripted fight under PlannerThread 1, its plans searched on
    /// the worker and landed as the machine got to them, recorded with its landings; played again twice from them, every search run at once
    /// and landed on the look it landed on, it draws the same pose every tick, to the bit, with no wall time in it.
    /// </summary>
    [Fact]
    public void AFightOnTheWorkerReplaysToTheBitFromItsLandings()
    {
        var (play, player) = ChurnPlay("bandits");
        List<(Vector3 Aim, float Yaw, float Pitch, float Distance)> Run(SearchTape log, bool paced)
        {
            var poses = new List<(Vector3, float, float, float)>();
            var frame = System.Diagnostics.Stopwatch.GetTimestamp();
            play(player ?? Dwelling, r =>
            {
                r.Battle.CombatCamera.Tuning = r.Battle.CombatCamera.Tuning.Parse("PlannerThread=1");
                r.Battle.Searches = log;
                var director = r.Drawing.Director;
                r.Watch!.Trace = (f, composer, d, cut) =>
                {
                    // As played: a frame's time for the worker while a search is in flight (APlanSearchedOnAWorkerKeepsTheGuarantees).
                    if (paced)
                    {
                        var next = frame + System.Diagnostics.Stopwatch.Frequency / 60;
                        while (director.Driver.Searching && System.Diagnostics.Stopwatch.GetTimestamp() < next)
                            Thread.Yield();
                        frame = System.Diagnostics.Stopwatch.GetTimestamp();
                    }
                    if (director.Camera.Motion is { } m)
                        poses.Add((m.Current.Aim, m.Current.Yaw, m.Current.Pitch, m.Current.Distance));
                };
            });
            return poses;
        }
        var recorded = new SearchTape { Recording = true };
        var played = Run(recorded, paced: true);
        var landed = recorded.Take().ToDictionary(s => s.Plan);
        Assert.True(landed.Count > 10, $"only {landed.Count} plans landed");
        for (var again = 0; again < 2; again++)
        {
            var replayed = Run(new SearchTape { Replay = landed }, paced: false);
            Assert.Equal(played.Count, replayed.Count);
            var apart = Enumerable.Range(0, played.Count).FirstOrDefault(i => played[i] != replayed[i], -1);
            Assert.True(apart < 0, $"replay {again + 1} parts from the fight as played at its {apart}th pose: {(apart < 0 ? "" : $"{played[apart]} / {replayed[apart]}")}");
        }
    }

    /// <summary>
    /// A plan searched apart that lands late (section 10, the rail): every plan of a scripted fight landed 40 looks after it's begun, through
    /// a tape's landings (<see cref="SearchTape.Replay"/>, any tick begun), as a slow worker would. A plan from the mover that lands so
    /// starts from where the camera is as it lands, its first take chosen from there (<see cref="ChainStart.Pose"/>), so it doesn't jump
    /// the picture: the camera never moves a cut's worth in a tick it didn't count as a cut (tape 181708's 1450 and 1488 under
    /// PlannerThread 1, a plan priced from where the camera was 75 ticks before).
    /// </summary>
    [Fact]
    public void APlanThatLandsLateStartsFromWhereTheCameraIs()
    {
        var (play, player) = ChurnPlay("bandits");
        var late = Enumerable.Range(0, 5000).ToDictionary(n => n, n => new TapedSearch(n, -1, 150, null));
        var jumps = new List<string>();
        CameraDriver? driver = null;
        play(player ?? Dwelling, r =>
        {
            r.Battle.CombatCamera.Tuning = r.Battle.CombatCamera.Tuning.Parse("PlannerThread=1");
            r.Battle.Searches = new SearchTape { Replay = late };
            var director = r.Drawing.Director;
            driver = director.Driver;
            (Shot Pose, int Cuts, int Tick)? was = null;
            r.Watch!.Trace = (f, composer, d, cut) =>
            {
                if (director.Camera.Motion is not { } m || !director.Driver.Active)
                {
                    was = null;
                    return;
                }
                var now = (m.Current, director.Driver.Cuts, d);
                if (was is { } w && w.Tick == d - 1 && now.Cuts == w.Cuts)
                {
                    var turn = MathF.Abs(Shot.Wrap(now.Current.Yaw - w.Pose.Yaw)) * 180 / MathF.PI;
                    var moved = Math.Max(Vector3.Distance(now.Current.Eye, w.Pose.Eye), Vector3.Distance(now.Current.Aim, w.Pose.Aim));
                    if (turn > 5 || moved > 2)
                        jumps.Add($"{d}: {turn:F1}° {moved:F2} units, no cut counted");
                }
                was = now;
            };
        });
        Assert.True(driver is { Log.Landings.Count: > 10 }, $"plans landed: {driver?.Log?.Landings.Count}");
        Assert.True(jumps.Count == 0, string.Join("\n", jumps));
    }

    /// <summary>
    /// The net (section 10): bandits' Alaron, struck at 4877, is hidden by a body from the pose the camera rests at after the commit, and
    /// the take that sees him is too far round to reach; the plan lands leaving him unseen. Within <see cref="CameraTuning.ChainLead"/> of
    /// the strike the driver cuts, once, to a pose wider than the one it leaves, the aim it left still in frame, that sees him as he's struck.
    /// </summary>
    [Fact]
    public void TheNetCutsWiderForAStrikeThePlanLeavesUnseen()
    {
        var (play, player) = ChurnPlay("bandits");
        var cuts = new List<(int Tick, Shot Was, Shot Now, int Strike, string Note)>();
        var seen = new Dictionary<int, string>();
        CameraArena? arena = null;
        CameraTuning? tuning = null;
        play(player ?? Dwelling, r =>
        {
            r.Battle.CombatCamera.Tuning = r.Battle.CombatCamera.Tuning.Parse("PlannerThread=2");
            var director = r.Drawing.Director;
            (Shot Pose, int Notes)? was = null;
            r.Watch!.Trace = (f, composer, d, cut) =>
            {
                if (director.Camera.Motion is not { } m)
                    return;
                arena ??= new CameraArena(r.Battle.Lens, CameraScene.FieldOf(r.Battle), director.Tuning);
                tuning = director.Tuning;
                var notes = director.Driver.Log!.Cuts;
                if (was is { } w && notes.Count > w.Notes && notes[^1] is { ByTheNet: true, Strike: { } struck } note)
                    cuts.Add((d, w.Pose, m.Current, struck, note.Note));
                was = (m.Current, notes.Count);
                foreach (var res in composer.Timeline().Actions.SelectMany(a => a.Results).Where(x => x.Strike == d && cuts.Any(c => c.Strike == d)))
                {
                    var at = (res.TargetAt ?? composer.BodyAt(res.Target, d))!.Value;
                    var field = new CameraField(arena, composer.BodyAt, r.Battle.Combatants);
                    seen[d] = arena.Sees(Shot.Of(f.Camera.Position, f.Camera.Aim, m.Current.Yaw), new ShotSubject(at, res.Target.Body.ScaledRadius), field.BodiesAt(d))?.ToString() ?? "seen";
                }
            };
        });
        // Since slice 25 (the drawn world for sight) the plan sees Alaron at 4877, so the net no longer fires here: the scripted fights no
        // longer exercise it, and where it does fire it holds to the rest.
        Assert.True(cuts.Count <= 1, $"the net's cuts: {string.Join("; ", cuts.Select(c => c.Note))}");
        foreach (var c in cuts)
        {
            Assert.True(c.Strike > c.Tick && c.Strike - c.Tick <= tuning!.ChainLead, $"cut at {c.Tick} for a strike at {c.Strike}");
            Assert.True(c.Now.Distance >= c.Was.Distance * tuning.PlannerCutWider, $"cut at {c.Tick} not wider by PlannerCutWider: {c.Was.Distance:F2} to {c.Now.Distance:F2} units ({c.Note})");
            Assert.True(arena!.Framed(c.Now, new ShotSubject(c.Was.Aim)), $"cut at {c.Tick} loses the aim it left ({c.Note})");
            Assert.True(seen.GetValueOrDefault(c.Strike) == "seen", $"the strike at {c.Strike} after the cut at {c.Tick}: {seen.GetValueOrDefault(c.Strike) ?? "not drawn"}");
        }
    }

    /// <summary>
    /// No move the turn's opening would cut off (section 10, slice 22): over the scripted fights, with the timeline complete, every move
    /// into a take the camera sets off on arrives by the soonest the turn may open (<see cref="BattleTimeline.TurnOpensBy"/>), and moves
    /// that can arrive by then are still begun; a move that can't isn't, and the camera goes on moving instead.
    /// </summary>
    [Fact]
    public void AMoveTheTurnsOpeningWouldCutOffIsNotBegun()
    {
        var (begun, late, stopped) = (0, new List<string>(), 0);
        foreach (var name in PlannerFightNames)
        {
            var (play, player) = ChurnPlay(name);
            CameraDriver? driver = null;
            play(player ?? Dwelling, r =>
            {
                r.Battle.CombatCamera.Tuning = r.Battle.CombatCamera.Tuning.Parse("PlannerThread=2");
                var director = r.Drawing.Director;
                driver = director.Driver;
                r.Watch!.Trace = (f, composer, d, cut) =>
                {
                    if (director.Driver.Plan is not { } plan || !director.Driver.Active)
                        return;
                    var tl = composer.Timeline();
                    for (var i = 0; i < plan.Transitions.Count; i++)
                    {
                        if (plan.Transitions[i] is not { Cut: false, Need: > 0 } x || x.Leave != d || plan.Takes[i].Last < plan.Takes[i].First || !tl.Complete || tl.TurnOpensBy is not { } opens)
                            continue;
                        begun++;
                        if (x.Arrive > opens)
                            late.Add($"{name} {d}: a move into take {i + 1} needing {x.Need} ticks begun, arriving {x.Arrive}, the turn opening by {opens}");
                    }
                };
            });
            stopped += driver!.Log!.NotBegun.Count;
            Assert.All(driver.Log.NotBegun, n => Assert.True(n.Need > n.Had, $"{name} {n.Tick}: a move needing {n.Need} ticks with {n.Had} left not begun"));
        }
        Assert.True(late.Count == 0, string.Join("; ", late));
        Assert.True(begun > 0, "no move begun with the timeline complete");
        Assert.True(stopped > 0, "no move the turn's opening would cut off in the scripted fights");
    }

    /// <summary>
    /// A long sequence planned whole (section 10, slice 21): a plan covers all the timeline holds, so a sequence of more moments than the
    /// four a plan once stopped at is one search, every take after the fourth chosen in it from where the takes before leave the camera,
    /// not extended behind them as the camera reaches the last, from a pose it has left. Over the scripted fights every plan is begun for
    /// a sequence's start, the timeline's version rising or completing, or the net's cut, never to extend one.
    /// </summary>
    [Fact]
    public void ALongSequenceIsPlannedWhole()
    {
        var most = 0;
        foreach (var name in PlannerFightNames)
        {
            var m = PlannerFight(name);
            most = Math.Max(most, m.Landings.Select(l => l.Moments).DefaultIfEmpty().Max());
            var others = m.Landings.Where(l => l.Why.Cause is not (PlanCause.Begun or PlanCause.Replanned or PlanCause.AfterTheNetsCut))
                .Select(l => $"{l.Why} begun at {l.Began}").ToList();
            Assert.True(others.Count == 0, $"{name}: plans begun for other reasons: {string.Join("; ", others)}");
        }
        // The scripted fights' sequences hold four moments at most, which the old horizon planned whole too; the tapes hold the longer
        // ones (201451's five from 6768, one plan).
        Assert.True(most >= 4, $"the longest plan covered {most} moments");
    }

    /// <summary>
    /// The slowest worker (<see cref="SearchTape.Stalled"/>): no plan searched at all until it's due, then hurried from its first check and
    /// landed on that tick, with no wall time in it. A sequence's first plan is due before its first strike (bandits' strike 45 ticks after
    /// a commit), so every strike still has a take, every result is seen, and every other guarantee holds, the scripted fights over.
    /// </summary>
    [Fact]
    public void APlanOnTheSlowestWorkerLandsATakeForEveryStrike()
    {
        var misses = new List<string>();
        void Check(bool ok, string why) { if (!ok) misses.Add(why); }
        foreach (var name in PlannerFightNames)
        {
            var m = MeasurePlanner(name, "PlannerThread=1", new SearchTape { Stalled = true });
            Check(m.Landed > 0 && m.Hurried == m.Landed, $"{name}: landed {m.Landed}, hurried {m.Hurried}");
            Guarantees(name, m, Check);
            if (Environment.GetEnvironmentVariable("HBHT_PLANNER_OUT") is { Length: > 0 } file)
                File.AppendAllLines(file, [$"stalled {name}: {m}", .. m.CutNotes.Select(n => "  " + n)]);
        }
        Assert.True(misses.Count == 0, string.Join("\n", misses));
    }

    /// <summary>
    /// A scripted fight with every plan searched on a worker thread (PlannerThread 1), which lands a plan on whichever tick the search is
    /// found done, so nothing is pinned to a tick: it runs through with the guarantees kept and the battle the same.
    /// </summary>
    [Fact]
    public void APlanSearchedOnAWorkerKeepsTheGuarantees()
    {
        var misses = new List<string>();
        void Check(bool ok, string why) { if (!ok) misses.Add(why); }
        var m = MeasurePlanner("bandits", "PlannerThread=1");
        Check(m.Tuning.PlannerThread == 1 && m.Landed > 0, "no plan searched on the worker landed");
        Guarantees("bandits", m, Check);
        var (play, player) = ChurnPlay("bandits");
        var plain = play(player ?? Dwelling, _ => { }).Recorded;
        Check(plain.Count == m.Digest.Count && plain.Zip(m.Digest).All(x => RulesAlone(x.First) == RulesAlone(x.Second)), "the battle differs from the present camera's");
        Assert.True(misses.Count == 0, string.Join("\n", misses));
    }
}
