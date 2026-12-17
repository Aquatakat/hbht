using System.Globalization;
using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

// The driver's drawing (docs/systems/battle-camera.md, section 10): the pose put on the mover each tick, the bridges onto a changed path, and a take run long.
public sealed partial class CameraDriver
{
    /// <summary>Takes held past their move's end (a lull, a turn slow to open, the battle over): run on, and turned back (section 10).</summary>
    public int RanOn { get; private set; }

    public int TurnedBack { get; private set; }

    /// <summary>
    /// A take that runs long (section 10): held past its move's end, the move runs on (<see cref="CameraTake.Running"/>) while the pose
    /// <see cref="CameraTuning.PlannerRunOnLook"/> on still passes the scorer's cheap judgement (the eye, the pitch, the take's subjects in
    /// frame) and the eye stays clear of what's drawn on the way there (rule 21, <see cref="CameraTakes.Sweep"/>), judged as it ends and
    /// every <see cref="CameraTuning.PlannerRunOnLook"/> after; else it's turned into the opposite move from
    /// where it is, which the mover's caps ease into. It never stops.
    /// </summary>
    private void RunOn(BattleTimeline tl, CameraField field, CameraTuning t, int now)
    {
        if (Plan is not { } plan || t.PlannerRunOnLook <= 0)
            return;
        var i = Index(plan, now);
        if (i < 0 || i >= plan.Takes.Count)
            return;
        var held = plan.Takes[i];
        var take = held.Take;
        var past = now - take.End;
        if (past < 1 || (past - 1) % t.PlannerRunOnLook != 0 || i + 1 < plan.Transitions.Count && plan.Transitions[i + 1].Leave <= now)
            return;
        if (past == 1)
            RanOn++;
        var look = now + t.PlannerRunOnLook;
        var who = i < TakeBeats.Count
            ? tl.Actions.SelectMany(a => a.Results).Where(r => TakeBeats[i].Contains(r.Beat)).SelectMany(r => (Combatant?[])[r.Target, r.Source]).OfType<Combatant>().Distinct()
            : [];
        var subjects = who.Select(c => field.Place(c, look) is { } at ? new CameraSubject(c, at, 1) : null).OfType<CameraSubject>().ToList();
        var judged = CameraScorer.Judge(take.Running(look), new CameraInstant(look, [], subjects, field.BodiesAt(look)), field.Arena, sight: false);
        // And the eye clear of what's drawn the whole way there (rule 21), not only where it ends.
        var refusal = judged.Refusal ?? CameraTakes.Sweep(take, field.Arena, now, look);
        if (refusal is null)
            return;
        // The opposite move from the pose now, over the take's own length: the turn and the distance's change undone, the aim and the
        // pitch held.
        var pose0 = take.Running(now);
        var span = Math.Max(1, take.End - take.Start);
        var back = new CameraTake(Opposite(take.Move), pose0, pose0 with { Yaw = pose0.Yaw - take.Turn, Distance = MathF.Max(0.5f, pose0.Distance - (take.To.Distance - take.From.Distance)) },
            now, now + span, -take.Turn);
        Reshape(plan with { Takes = [.. plan.Takes.Take(i), held with { Take = back }, .. plan.Takes.Skip(i + 1)] });
        _change = BridgeKind.TurnedBack;
        TurnedBack++;
        Log?.Note(string.Create(CultureInfo.InvariantCulture, $"{now}: take {i + 1} ran long, its pose {t.PlannerRunOnLook} ticks on refused ({refusal}): turned into {back.Move}"));
    }

    private static TakeMove Opposite(TakeMove m) => m switch
    {
        TakeMove.OrbitLeft => TakeMove.OrbitRight,
        TakeMove.OrbitRight => TakeMove.OrbitLeft,
        TakeMove.PushInLeft => TakeMove.PullOutRight,
        TakeMove.PushInRight => TakeMove.PullOutLeft,
        TakeMove.PullOutLeft => TakeMove.PushInRight,
        TakeMove.PullOutRight => TakeMove.PushInLeft,
        TakeMove.TruckLeft => TakeMove.TruckRight,
        TakeMove.CloseInLeft => TakeMove.PullOutRight,
        TakeMove.CloseInRight => TakeMove.PullOutLeft,
        _ => TakeMove.TruckLeft,
    };

    /// <summary>The goal's speeds from its pose this tick to the next's, as <see cref="CappedMotion.Take"/> takes them.</summary>
    internal static (Vector3 Aim, float Yaw, float Pitch, float Distance) Speeds(Shot a, Shot b) =>
        ((b.Aim - a.Aim) * 60, Shot.Wrap(b.Yaw - a.Yaw) * 60, (b.Pitch - a.Pitch) * 60, MathF.Log(MathF.Max(b.Distance, 1e-3f) / MathF.Max(a.Distance, 1e-3f)) * 60);

    /// <summary>The pose held while no plan is in place: the lead-in's end, or where the camera came to rest as the sequence began.</summary>
    private Shot _hold;

    /// <summary>What the pose drawn last tick was on (the plan, the lead-in, the hold): a change under the camera bridges.</summary>
    private object? _drawnOf;

    private static readonly object Leading = new(), Holding = new();

    /// <summary>The bridge in flight: the tick it began, its path, and the path's pose and the next where it joins.</summary>
    private (int Begin, CameraPath Path, (Shot Pose, Shot Next) Joins)? _bridge;

    /// <summary>The longest a bridge is looked for over, drawn ticks.</summary>
    private const int BridgeMost = 180;

    /// <summary>Whether the pose drawn this tick is on a bridge, not the path itself.</summary>
    public bool Bridging { get; private set; }

    // What last put a plan in place: the planning's reason, or a take turned back.
    private BridgeKind _change;

    // The path on drawn tick k: the lead-in while it's ridden, the plan, or the pose held.
    private Shot PathAt(int k) => LeadAt(k, Plan) ?? Plan?.At(k) ?? _hold;

    /// <summary>The pose drawn on drawn tick <paramref name="k"/> as things stand: the path, and the bridge onto it while one is in flight.</summary>
    private Shot DrawnAt(int k) => _bridge is { } b && k - b.Begin < b.Path.Ticks + b.Path.EaseTicks ? b.Path.At(k - b.Begin, PathAt(k)) : PathAt(k);

    /// <summary>
    /// Draws this tick (section 10): the pose is the path's, the plan's pose for the tick (<see cref="CameraChainPlan.At"/>), the lead-in's
    /// or the pose held, put on the mover with its speeds (<see cref="CappedMotion.Take"/>) as the follow camera and the aim
    /// put theirs, so nothing chases it. Where the path under the camera changed since the last tick (a first plan, a replan
    /// that changed the take shown or the transition in flight, a take turned back), a bridge takes the pose and speeds drawn onto it
    /// within the watch's limits; a cut is a cut.
    /// </summary>
    private Shot Draw(CappedMotion motion, int now, bool cut, CameraTuning t)
    {
        object on = LeadAt(now, Plan) is not null ? Leading : (object?)Plan ?? Holding;
        // The aim's pan ridden in is the aim's own path going on (section 12): taken up as it is, at its own rate, as before.
        if (cut || on == Leading && _drawnOf is null)
            _bridge = null;
        else if (!ReferenceEquals(on, _drawnOf))
        {
            // A plan from the camera, not yet left: it starts where the camera comes to rest, so its first transition leaves once the
            // bridge has slowed it there (never both moving it at once, which no bridge onto a path speeding up at the limit can join).
            if (Plan is { Start: { } start } pl && ReferenceEquals(on, pl) && pl.Transitions.Count > 0 && pl.Transitions[0] is { Cut: false } tr0 && now <= tr0.Leave)
            {
                var l = PathLimits.Of(t);
                var (y0, p0, d0) = motion.Speeds;
                var v = new PoseAxes(motion.AimSpeed, y0, p0, d0);
                var c = (v * (1f / Cadence.TicksPerSecond)).Onto(motion.Current);
                for (var n = 1; n <= 60; n++)
                {
                    if (!CameraPath.Between(c, v, start, default, n, l).Fits)
                        continue;
                    var later = now + n;
                    if (later > tr0.Leave && later + tr0.Ticks <= (pl.Transitions.Count > 1 ? pl.Transitions[1].Leave : int.MaxValue))
                    {
                        Reshape(pl with { Transitions = [tr0 with { Leave = later, There = tr0.There - (later - tr0.Leave) }, .. pl.Transitions.Skip(1)] });
                        on = Plan;
                    }
                    break;
                }
            }
            Bridge(motion, now, t, on == Leading ? BridgeKind.LeadIn : on == Holding ? BridgeKind.Hold : _drawnOf is not CameraChainPlan ? BridgeKind.FirstPlan
                : _change);
        }
        // A transition whose own path wouldn't fit the watch's limits (its time given was short for the moves either end) is taken
        // over by a bridge into the take, given the time it needs: more time, never a limit broken.
        if (!cut && _bridge is null && Plan is { } fp && ReferenceEquals(on, fp) && Index(fp, now) is var fi and >= 0 && fp.Transitions[fi] is { Cut: false, Need: > 0 } ft
            && now >= ft.Leave && now < ft.Arrive && !fp.Path(fi).Fits)
            Bridge(motion, now, t, BridgeKind.Short, ft.Arrive - now);
        _drawnOf = on;
        Riding = on == Leading;
        var goal = DrawnAt(now);
        var next = DrawnAt(now + 1);
        Bridging = _bridge is { } b && now - b.Begin < b.Path.Ticks + b.Path.EaseTicks;
        if (_bridge is { } e && now + 1 - e.Begin >= e.Path.Ticks + e.Path.EaseTicks)
            _bridge = null;
        var (aim, yaw, pitch, distance) = Speeds(goal, next);
        motion.Take(goal, aim, yaw, pitch, distance);
        _ahead = (now + 1, next, DrawnAt(now + 2));
        return goal;
    }

    /// <summary>Where the camera would have been drawn next tick and the tick after, as things stood: what a change of path bridges from.</summary>
    private (int Tick, Shot Pose, Shot Next)? _ahead;

    // A bridge from where the camera was going this tick, at the speeds it had, onto the path now, if they're apart by more than a hair;
    // a path the same where the camera is (a replan keeping the takes it's in) keeps any bridge in flight.
    private void Bridge(CappedMotion motion, int now, CameraTuning t, BridgeKind why, int least = 1)
    {
        Shot on;
        PoseAxes v;
        if (_ahead is { } a && a.Tick == now)
            // Its speed at this tick, between the step drawn and the one it was to take.
            (on, v) = (a.Pose, PoseAxes.Between(motion.Current, a.Next) * 30);
        else
        {
            var (y0, p0, d0) = motion.Speeds;
            v = new PoseAxes(motion.AimSpeed, y0, p0, d0);
            on = (v * (1f / Cadence.TicksPerSecond)).Onto(motion.Current);
        }
        // A bridge in flight goes on where the path it joins is the same where it joins it.
        if (_bridge is { } inFlight && now - inFlight.Begin < inFlight.Path.Ticks + inFlight.Path.EaseTicks)
        {
            var end = inFlight.Begin + inFlight.Path.Ticks;
            if (Hair(inFlight.Joins.Pose, PathAt(end), PoseAxes.Between(inFlight.Joins.Pose, inFlight.Joins.Next), PoseAxes.Between(PathAt(end), PathAt(end + 1))))
                return;
        }
        _bridge = null;
        var (p, p1) = (PathAt(now), PathAt(now + 1));
        if (least <= 1 && Hair(on, p, v * (1f / Cadence.TicksPerSecond), PoseAxes.Between(p, p1)))
            return;
        // A path of its own from the pose and speeds drawn to the path's pose and speeds some ticks on, within the watch's limits: the
        // least ticks that fit without passing where it's headed, else (the camera already moving past it) the least that fit at all;
        // so a slow move goes on onto the path's.
        var l = PathLimits.Of(t);
        var unfit = Plan is { } up
            ? up.Transitions.Select((tr, i) => (tr, i)).Where(x => x.tr is { Cut: false, Need: > 0 } && x.tr.Arrive > now && !up.Path(x.i).Fits).Select(x => (x.tr.Leave, x.tr.Arrive)).ToList()
            : [];
        // A cut ahead ends any bridge: one joins before it or not at all.
        var barrier = Plan?.Transitions.Where(x => x.Cut && x.Leave > now).Select(x => x.Leave).DefaultIfEmpty(int.MaxValue).Min() ?? int.MaxValue;
        CameraPath? found = null;
        // Without passing where it's headed within a second; else (a hair of speed the other way, or the camera already going past) the
        // least that fits at all.
        for (var n = least; n <= Math.Max(60, least + 60) && found is null; n++)
            Try(n, true, out found);
        var most = Math.Max(BridgeMost, Plan is { } bp && Index(bp, now) is var bi and >= 0 && bi < bp.Transitions.Count ? bp.Transitions[bi].Arrive - now + 60 : 0);
        for (var n = least; n <= Math.Max(most, least + 60) && found is null; n++)
            Try(n, false, out found);
        // Nothing joins the path before the plan cuts: the camera slows to rest at the limits, and the cut takes it from there.
        if (found is null && barrier < int.MaxValue)
        {
            var ticks = (int)MathF.Ceiling(MathF.Max(MathF.Max(v.Aim.Length() / l.Aim, MathF.Abs(v.Yaw) / l.Turn), MathF.Max(MathF.Abs(v.Pitch) / l.Pitch, MathF.Abs(v.Log) / l.Zoom)) * 60) + 1;
            // Every axis slowing evenly over the slowest's time: each within its limit, and none turning back.
            var rest = (v * (ticks / 120f)).Onto(on);
            for (var n = ticks; n <= ticks + 30 && found is null; n++)
                found = CameraPath.Between(on, v, rest, default, n, l, true, exact: true) is { Fits: true } c ? c : null;
        }
        var path = found ?? Path(BridgeMost, false);
        _bridge = (now, path, (PathAt(now + path.Ticks), PathAt(now + path.Ticks + 1)));
        Log?.Bridges.Add((now, path.Ticks, why, found is not null));

        bool Try(int n, bool once, out CameraPath? fit)
        {
            fit = null;
            // Never joining inside a transition whose own path doesn't fit the limits: past its arrival.
            if (now + n >= barrier || unfit.Any(u => now + n > u.Leave && now + n < u.Arrive))
                return false;
            var c = Path(n, once);
            fit = c.Fits ? c : null;
            return c.Fits;
        }

        CameraPath Path(int n, bool once)
        {
            var (to, to1) = (PathAt(now + n), PathAt(now + n + 1));
            return CameraPath.Between(on, v, to, PoseAxes.Between(to, to1) * 60, n, l, once, exact: true);
        }
    }

    // Two poses and their steps a tick apart within a hair of each other.
    private static bool Hair(Shot a, Shot b, PoseAxes va, PoseAxes vb)
    {
        var e = PoseAxes.Between(b, a);
        var ev = va + vb * -1;
        return e.Aim.Length() < 1e-3f && MathF.Abs(e.Yaw) < 1e-4f && MathF.Abs(e.Pitch) < 1e-4f && MathF.Abs(e.Log) < 1e-4f
            && ev.Aim.Length() < 0.02f / 60 && MathF.Abs(ev.Yaw) < 2e-3f / 60 && MathF.Abs(ev.Pitch) < 2e-3f / 60 && MathF.Abs(ev.Log) < 2e-3f / 60;
    }

    /// <summary>Where the camera comes to rest from the pose drawn and its speeds, each axis slowing at the watch's limit, and the ticks it takes.</summary>
    private static (Shot Pose, int Ticks) Stop(CappedMotion motion, CameraTuning t)
    {
        var l = PathLimits.Of(t);
        // From where it goes on to next tick, as the bridge sets off from there.
        var (y, p, d) = motion.Speeds;
        var a = motion.AimSpeed;
        var c = (new PoseAxes(a, y, p, d) * (1f / Cadence.TicksPerSecond)).Onto(motion.Current);
        var pose = new Shot(c.Aim + a * (a.Length() / (2 * l.Aim)), c.Yaw + y * MathF.Abs(y) / (2 * l.Turn), c.Pitch + p * MathF.Abs(p) / (2 * l.Pitch),
            c.Distance * MathF.Exp(d * MathF.Abs(d) / (2 * l.Zoom)));
        var ticks = (int)MathF.Ceiling(MathF.Max(MathF.Max(a.Length() / l.Aim, MathF.Abs(y) / l.Turn), MathF.Max(MathF.Abs(p) / l.Pitch, MathF.Abs(d) / l.Zoom)) * 60) + 1;
        return (pose, ticks);
    }
}
