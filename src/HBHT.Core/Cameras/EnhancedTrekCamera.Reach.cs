using System.Numerics;
using HBHT.Core.Movement;
using HBHT.Core.Physics;

namespace HBHT.Core.Cameras;

/// <summary>
/// The reach: a point along where he's going, which the look frames with him and the boom
/// draws out for. The path ahead is an arc from his trajectory alone, his speed and his way's turn rate; how far along it the
/// reach goes grows with how long he has held his course (a held turn counting as steady as a straight road), and the reach
/// is one eased state that every use of it reads, so the look's pan and the draw-out move together and come home together.
/// </summary>
public sealed partial class EnhancedTrekCamera
{
    /// <summary>His way's direction (radians, from +X toward +Z), the way's turn rate (radians a second, eased) and a slow average of it.</summary>
    private float _wayAngle, _turnRate, _turnSlow;
    private bool _wayKnown;

    /// <summary>The arc's curvature (radians a unit) and its start direction, held while he slows so the reach comes home along it.</summary>
    private float _curve, _arcAngle, _arcDir;
    private bool _arcKnown;

    /// <summary>How long he has held his course, seconds, and the reach along the arc, units, with its speed.</summary>
    private float _steady, _reach, _reachSpeed, _pathSpeed;

    /// <summary>Whether the stick moved him last tick.</summary>
    private bool _stick = true;

    /// <summary>Since the stick let go: the way the look was turning then (±1, or 0), and whether it has turned back since.</summary>
    private int _lookSign;
    private bool _released, _reversed;

    /// <summary>The reach point last tick, at head height.</summary>
    private Vector3 _reachPoint;

    /// <summary>How fast the pan is changing, radians a second.</summary>
    private float _panSpeed;

    /// <summary>How far along his path the reach goes now, units.</summary>
    public float Reach => _reach;

    /// <summary>How long he has held his course, seconds (to <see cref="TrekCameraTuning.ReachSteadyMost"/>).</summary>
    public float Steady => _steady;

    /// <summary>The point the look frames with him, at head height.</summary>
    public Vector3 ReachPoint => _reachPoint;

    /// <summary>His way's turn rate, eased, degrees a second.</summary>
    public float PathTurn => _turnRate / Degrees.InRadians;

    /// <summary>
    /// Where he'll be <paramref name="seconds"/> from now along an arc at his present speed and turn rate, from <paramref name="from"/>;
    /// stopped, there. By his way's direction now (its ease made up) and his turn rate now, eased only a little. For the rig and
    /// the tests: the arm's look ahead doesn't carry the pivot along it (<see cref="Envelope"/> says why).
    /// </summary>
    public Vector3 PathAhead(Vector3 from, float seconds)
    {
        var speed = _pathSpeed;
        if (speed <= Tuning.MovingSpeed || seconds <= 0 || !_wayKnown)
            return from;
        return from + Arc(_wayAngle + _turnRate * Tuning.WayEase, _turnRate / speed, speed * seconds);
    }

    /// <summary>The offset along an arc of curvature <paramref name="curve"/> from direction <paramref name="angle"/>, <paramref name="length"/> long.</summary>
    private static Vector3 Arc(float angle, float curve, float length)
    {
        var (sin, cos) = MathF.SinCos(angle);
        var d = new Vector2(cos, sin);
        var n = new Vector2(-sin, cos);
        var turn = curve * length;
        Vector2 at;
        if (MathF.Abs(turn) < 1e-3f)
            at = d * length;
        else
            at = d * (MathF.Sin(turn) / curve) + n * ((1 - MathF.Cos(turn)) / curve);
        return new Vector3(at.X, 0, at.Y);
    }

    /// <summary>
    /// A tick of the path ahead and the reach: his way's direction and turn rate, how steady his course is, and the reach eased
    /// toward its goal, kept short of walls.
    /// </summary>
    private void StepReach(CollisionWorld world, Vector3 player, bool auto)
    {
        var t = Tuning;
        // His speed, eased as his turn rate is: his steps come a 30 fps frame at a time, and the arc's curvature (his turn
        // rate over his speed) took the tick-to-tick ripple into the look.
        _pathSpeed += (_travel.Length() - _pathSpeed) * (1 - MathF.Exp(-Tick / MathF.Max(t.ReachTurnEase, 1e-3f)));
        var speed = _pathSpeed;
        var moving = _stick && _way.Length() > t.MovingSpeed;
        var raw = 0f;
        if (moving)
        {
            var angle = MathF.Atan2(_way.Y, _way.X);
            if (_wayKnown)
                raw = Shot.Wrap(angle - _wayAngle) / Tick;
            (_wayAngle, _wayKnown) = (angle, true);
        }
        else
        {
            _wayKnown = false;
        }
        _turnRate += (raw - _turnRate) * (1 - MathF.Exp(-Tick / MathF.Max(t.ReachTurnEase, 1e-3f)));
        _turnSlow += (_turnRate - _turnSlow) * (1 - MathF.Exp(-Tick / MathF.Max(t.ReachSteadyEase, 1e-3f)));
        // Steady: his quick turn rate near its slow average, a held turn as much as a straight road. It grows a second a
        // second, and falls quickly as his course changes, or as he stops.
        if (moving && speed > t.MovingSpeed)
        {
            var change = MathF.Abs(_turnRate - _turnSlow) / Degrees.InRadians / MathF.Max(t.ReachSteadyBand, 1e-3f);
            var grow = 1 - change;
            _steady += (grow >= 0 ? grow : grow * t.ReachSteadyFall) * Tick;
            // The arc: from his way's direction and at his turn rate, both slowly averaged, so a weave or a tap doesn't swing it;
            // the direction's lag in a held turn (its rate times the ease) made up from the slow rate.
            var ease = MathF.Max(t.ReachSteadyEase, 1e-3f);
            if (!_arcKnown)
                (_arcDir, _arcKnown) = (_wayAngle, true);
            _arcDir = Shot.Wrap(_arcDir + Shot.Wrap(_wayAngle - _arcDir) * (1 - MathF.Exp(-Tick / ease)));
            _arcAngle = Shot.Wrap(_arcDir + _turnSlow * (ease + t.WayEase));
            _curve = _turnSlow / speed;
        }
        else
        {
            _steady -= t.ReachSteadyFall * Tick;
        }
        _steady = Math.Clamp(_steady, 0, t.ReachSteadyMost);

        var goal = 0f;
        if (auto && moving && speed > t.MovingSpeed)
        {
            var seconds = t.ReachNear + t.ReachGrow * _steady;
            if (MathF.Abs(_turnSlow) > 1e-3f)
                seconds = MathF.Min(seconds, t.ReachArc * Degrees.InRadians / MathF.Abs(_turnSlow));
            // As far as he's really going: a tap of the stick reaches hardly anywhere.
            goal = speed * seconds * Conviction;
        }
        // Short of a wall along the arc: the reach is pulled in to it as quickly as it grows.
        var head = new Vector3(player.X, _headY, player.Z);
        var free = WallFree(world, head, MathF.Max(goal, _reach));
        var walled = free < goal || free < _reach;
        goal = MathF.Min(goal, free);
        // Out and against a wall quickly; in, while he moves, as his course changes, and slowly home once the stick lets go.
        var rate = SettleRate(goal > _reach || walled ? t.ReachRise : _stick ? t.ReachIn : t.ReachHome);
        Approach(ref _reach, ref _reachSpeed, goal, rate, float.MaxValue, float.MaxValue);
        if (_reach < 0)
            (_reach, _reachSpeed) = (0, MathF.Max(_reachSpeed, 0));
        var round = MathF.Abs(_curve) > 1e-4f ? t.ReachArc * Degrees.InRadians / MathF.Abs(_curve) : float.MaxValue;
        // No further than the wall: the pan's capped change of speed keeps a trunk coming into the sweep from moving the look in a step.
        _reachPoint = head + Arc(_arcAngle, _curve, MathF.Min(MathF.Min(_reach, free), round));
        if (t.ReachInRange)
            _reachPoint = InRange(_reachPoint, player);
    }

    /// <summary>
    /// The range he can still walk, a sphere (a battle's turn: <c>Body.Field</c>), or none: with <see cref="TrekCameraTuning.ReachInRange"/>,
    /// the reach's point and the destination are kept inside it.
    /// </summary>
    public (Vector3 Centre, float Radius)? Range { get; set; }

    /// <summary>
    /// <paramref name="point"/> put back across the ground inside <see cref="Range"/> at <paramref name="player"/>'s height, as the body is
    /// held in it (its X and Z onto the sphere along the way it's off); as it is with no range.
    /// </summary>
    private Vector3 InRange(Vector3 point, Vector3 player)
    {
        if (Range is not var (centre, radius))
            return point;
        var dy = player.Y - centre.Y;
        var across = MathF.Sqrt(MathF.Max(0, radius * radius - dy * dy));
        var off = new Vector2(point.X - centre.X, point.Z - centre.Z);
        var length = off.Length();
        if (length <= across)
            return point;
        off *= across / length;
        return new Vector3(centre.X + off.X, point.Y, centre.Z + off.Y);
    }

    /// <summary>How far along the arc from <paramref name="head"/> is open against what stops him walking, up to <paramref name="length"/>, less a margin.</summary>
    private float WallFree(CollisionWorld world, Vector3 head, float length)
    {
        if (length < 0.05f)
            return length;
        const int Chords = 3;
        var last = head;
        for (var k = 1; k <= Chords; k++)
        {
            var s = length * k / Chords;
            var at = head + Arc(_arcAngle, _curve, s);
            if (SpherePhysics.SweepBarriers(world, last, at, Tuning.Radius, ModernRules.Default.FloorUp, ModernRules.Default.PlainLevelUp) is { } hit)
                return MathF.Max(0, length * (k - 1 + hit) / Chords - Tuning.Radius);
            last = at;
        }
        return length;
    }

    /// <summary>
    /// The pan's curve of the reach's angle (radians, signed): nothing under <see cref="TrekCameraTuning.ReachPanDead"/>, the whole
    /// <see cref="TrekCameraTuning.ReachShare"/> of it from <see cref="TrekCameraTuning.ReachPanFull"/>, a smoothstep between, as
    /// the boom answers the stick by <see cref="Follow"/>: a point the frame already holds close to him draws no pan.
    /// </summary>
    public float PanCurve(float angle)
    {
        var t = Tuning;
        var x = (MathF.Abs(angle) / Degrees.InRadians - t.ReachPanDead) / MathF.Max(t.ReachPanFull - t.ReachPanDead, 1e-3f);
        return t.ReachShare * angle * Smooth(x);
    }

    /// <summary>
    /// The look: panned off the boom's own by a share of the angle, seen from the eye, between him and the reach point, within
    /// <see cref="TrekCameraTuning.ReachPanMost"/>; the view's whole turn no faster than the follow's most. From the tick the stick
    /// lets go the look turns back at most once, and slowly: while the boom still turns the way it was going, the pan gives way
    /// to it so the look holds; what's left comes home at <see cref="TrekCameraTuning.ReachBack"/>.
    /// </summary>
    private void StepLook(bool auto)
    {
        var t = Tuning;
        var goal = 0f;
        var eye = _pivot + Direction * _arm;
        var toHim = new Vector2(_pivot.X - eye.X, _pivot.Z - eye.Z);
        // The point as far from the pivot as it is from his head: with the reach at nothing, the pivot itself, so a pivot still
        // gliding onto its place over him doesn't pan the look.
        var point = _pivot + (_reachPoint - new Vector3(_lastPlayer.X, _headY, _lastPlayer.Z));
        var toPoint = new Vector2(point.X - eye.X, point.Z - eye.Z);
        if (auto && (_stick || !t.ReachPanWalking) && toHim.LengthSquared() > 1e-4f && toPoint.LengthSquared() > 1e-4f)
        {
            var angle = Shot.Wrap(MathF.Atan2(toPoint.Y, toPoint.X) - MathF.Atan2(toHim.Y, toHim.X));
            // Where a lean turns the view toward where the way goes (the path's bend among trees, a nudge), the lean shows it:
            // the pan toward his own trajectory would pull the look back off it, and with the stick the look's, steer a
            // forward-holder off a forest path's bend. The gate is a smoothstep of the lean, and the pan's own approach eases
            // whatever it lets go, so the hand-over has no corner.
            var leaned = 1 - Smooth(MathF.Abs(_leanNow) / MathF.Max(t.ReachLeanFull, 1e-3f));
            goal = Math.Clamp(PanCurve(angle), -t.ReachPanMost * Degrees.InRadians, t.ReachPanMost * Degrees.InRadians) * (1 - Sneak.Weight) * leaned;
        }
        // Critically damped toward its goal (ReachPanTime), its speed no more than ReachPanTurn and changing by no more than
        // ReachPanAccel: it eases in and out, and a goal that moves at once never turns the view in a step.
        var (pan, speed) = (_pan, _panSpeed);
        Approach(ref pan, ref speed, goal, SettleRate(t.ReachPanTime), t.ReachPanTurn * Degrees.InRadians, t.ReachPanAccel * Degrees.InRadians);
        var step = pan - _pan;
        // The view turns no faster than the follow, the boom's turn and the pan together: the pan gives way.
        var cap = t.TurnMost * Degrees.InRadians * Tick;
        step = Math.Clamp(step, MathF.Min(0, -cap - _turned), MathF.Max(0, cap - _turned));
        if (!_stick && auto)
        {
            if (!_released)
            {
                _released = true;
                _reversed = false;
                var rate = _turned + step;
                // A settle from rest is a motion of its own: the look turns with the boom, and only the pan is held to ReachBack.
                _lookSign = _state == TrekCameraState.Stand && _settle ? 0
                    : MathF.Abs(_yawSpeed) > 1 * Degrees.InRadians ? MathF.Sign(_yawSpeed) : MathF.Abs(rate) > 1e-5f ? MathF.Sign(rate) : 0;
            }
            var back = t.ReachBack * Degrees.InRadians * Tick;
            if (_lookSign == 0)
            {
                step = Math.Clamp(step, -back, back);
            }
            else
            {
                // The look's bearing this tick, the way it was turning.
                var s = _lookSign;
                var forward = s * (_turned + step);
                var stillTurning = s * _yawSpeed > 1 * Degrees.InRadians;
                // While the boom still turns the way it was going, the look goes on with it. Where a settle carries the boom
                // on behind the way he faces, the pan comes home over the whole of that turn, in step with it, so the look
                // slows once with the boom; let home at once it held the look still until it was spent and then let it go on.
                var share = _carried > MathF.Abs(_pan) ? 1 - MathF.Abs(_pan) / _carried : 0;
                var low = !_reversed && stillTurning ? share * s * _turned : -back;
                var high = _reversed ? (s * (goal - _pan) > 0 && !stillTurning ? back : 0) : float.MaxValue;
                forward = Math.Clamp(forward, low, MathF.Max(low, high));
                if (forward < -1e-5f)
                    _reversed = true;
                step = s * forward - _turned;
            }
        }
        else
        {
            _released = false;
        }
        // Never past its most, whatever the boom does under a look held still.
        var most = t.ReachPanMost * Degrees.InRadians;
        step = Math.Clamp(_pan + step, -most, most) - _pan;
        _pan += step;
        _panSpeed = step / Tick;
    }
}
