using System.Numerics;
using HBHT.Core.Physics;

namespace HBHT.Core.Cameras;

/// <summary>
/// The destination (<see cref="TrekCameraTuning.DestinationTime"/>, a battle's follow camera's, rule 20 of
/// docs/systems/battle-camera.md): the yaw's goal answers where he's going, not every step. One mechanism with a shaped response, in
/// place of coming round behind his eased way: the goal is behind the bearing from him to a point ahead along the reach's arc (its
/// slow direction and slow turn rate, so a jink of the stick hardly moves it), which leans into a steady arc, and it pulls by how
/// straight that arc is over <see cref="TrekCameraTuning.DestinationSpan"/> and how far off the point is. A circle that would close
/// on itself, or a point at the edge of his range, pulls little: the goal is then only a share of the way from the yaw, so the view
/// drifts rather than chasing his way round. Leaning into his turn feeds back through the camera-relative stick, so the lean is
/// bounded (<see cref="TrekCameraTuning.DestinationLean"/>) and the pull falls as his arc tightens, which steadies a held stick.
/// </summary>
public sealed partial class EnhancedTrekCamera
{
    /// <summary>How whole the destination's pull was last tick, 0 to 1.</summary>
    public float DestinationPull { get; private set; }

    /// <summary>The way round the destination's goal keeps while it's near dead ahead of the camera: ±1, or 0 with none chosen.</summary>
    private int _destSide;

    /// <summary>His steps summed and their lengths, each fading over <see cref="TrekCameraTuning.DestinationSpan"/>, and where he was last tick.</summary>
    private Vector2 _course;
    private float _coursePath;
    private Vector3 _courseLast;

    /// <summary>How straight his course has been, its length against its path's, as last read while he travelled: 0 to 1.</summary>
    public float Straightness { get; private set; }

    /// <summary>
    /// The yaw's goal while he travels, radians: behind the bearing to the destination, a share of the way from the yaw by its pull;
    /// <paramref name="wayGoal"/>, behind his way, with the destination off.
    /// </summary>
    private float Destination(CollisionWorld world, VisibleWorld? visible, Vector3 player, float wayGoal)
    {
        var t = Tuning;
        DestinationPull = 0;
        if (t.DestinationTime <= 0)
            return wayGoal;
        // The stick let go, the goal stays where it last was while his travel dies away: standing is still.
        if (!_stick && _restGoal is { } rest)
            return rest;
        var speed = _travel.Length();
        if (speed <= t.MovingSpeed || _coursePath < 1e-3f)
        {
            _pullEased = 0;
            return _yaw;
        }
        var straight = Straightness = _course.Length() / _coursePath;
        var pull = Smooth((straight - t.DestinationCircle) / MathF.Max(t.DestinationStraight - t.DestinationCircle, 1e-3f));
        // Where he's going: along his way, leaning on into an arc by a share of how far his way has come round off his course.
        var along = wayGoal - MathF.PI;
        // A run at the lens: his way within LensAt of straight at the camera begins one, and it lasts till the view has come round.
        if (MathF.Abs(Wrap(along - _yaw)) < LensAt * Degree)
            _lensRun = true;
        var bend = Math.Clamp(t.DestinationBend * Wrap(along - MathF.Atan2(_course.Y, _course.X)), -t.DestinationLean * Degree, t.DestinationLean * Degree);
        var head = new Vector3(player.X, _headY, player.Z);
        var (sin, cos) = MathF.SinCos(along + bend);
        var point = head + new Vector3(cos, 0, sin) * speed * t.DestinationTime * Conviction;
        if (t.ReachInRange)
            point = InRange(point, player);
        var off = new Vector2(point.X - head.X, point.Z - head.Z);
        pull *= Smooth(off.Length() / MathF.Max(t.DestinationNear, 1e-3f));
        // Eased over PullEase: his travel, which sets how far off the point is, swings with the 30 fps cadence his body steps at, and
        // taken as it is the pull did too, by up to 0.4 a tick as he set off, stepping the goal 20 degrees each way and the yaw's
        // rate with it.
        pull = _pullEased += (pull - _pullEased) * (1 - MathF.Exp(-Tick / PullEase));
        if (pull <= 1e-3f)
            return _yaw;
        // Behind the bearing, leaning into his arc no more than DestinationLean off behind the arc's own direction.
        var behindArc = along + MathF.PI;
        var bearing = MathF.Atan2(-off.Y, -off.X);
        var lean = Math.Clamp(Wrap(bearing - behindArc), -t.DestinationLean * Degree, t.DestinationLean * Degree);
        var d = Wrap(behindArc + lean - _yaw);
        // Near dead ahead of the camera, the way round is chosen once (the way it's turning, else the roomier side) and kept: the
        // kept way's own angle decides when it's let go, under 150 degrees once the view has come most of the way round, or past 200
        // where he has turned on so far that it would wheel the view past a half turn. Read off the short way's angle, a bearing
        // that crossed dead ahead let the side go at once and took the short way back, the other way round.
        var keptSide = _destSide > 0 && d < 0 ? d + 2 * MathF.PI : _destSide < 0 && d > 0 ? d - 2 * MathF.PI : d;
        if (_destSide != 0 && MathF.Abs(keptSide) >= 150 * Degree && MathF.Abs(keptSide) < 200 * Degree)
        {
            d = keptSide;
        }
        else if (MathF.Abs(d) > 150 * Degree)
        {
            if (_destSide != 0)
            {
                // Past 200 the kept way: the short way now, and it's kept in its turn.
                _destSide = MathF.Sign(d);
            }
            else if (MathF.Abs(_yawSpeed) > 0.05f)
            {
                _destSide = MathF.Sign(_yawSpeed);
            }
            else
            {
                var left = new Vector3(MathF.Cos(_yaw + MathF.PI / 3), 0, MathF.Sin(_yaw + MathF.PI / 3));
                var right = new Vector3(MathF.Cos(_yaw - MathF.PI / 3), 0, MathF.Sin(_yaw - MathF.PI / 3));
                _destSide = Free(world, visible, left, _length) >= Free(world, visible, right, _length) ? 1 : -1;
            }
            if (_destSide > 0 && d < 0)
                d += 2 * MathF.PI;
            else if (_destSide < 0 && d > 0)
                d -= 2 * MathF.PI;
        }
        else
        {
            _destSide = 0;
        }
        DestinationPull = pull;
        return _yaw + pull * d;
    }

    /// <summary>
    /// A tick of his course (with the destination on), the stick walking him or not: his steps summed, and their lengths, each fading
    /// over <see cref="TrekCameraTuning.DestinationSpan"/>. Its length against the path's is how straight he has really gone, whatever
    /// his facing or a turn rate read from it (which a set-off's turn and the way's blend toward his facing filled with turns he never
    /// made): 1 on a run, 1/sqrt(1 + (rate x span)^2) on a held arc, so a circle reads low and a gentle arc high, and a jink, across and
    /// back, hardly lowers it nor turns the course.
    /// </summary>
    private void StepCourse(Vector3 player)
    {
        var t = Tuning;
        if (t.DestinationTime <= 0)
            return;
        var step = new Vector2(player.X - _courseLast.X, player.Z - _courseLast.Z);
        _courseLast = player;
        if (step.Length() > 1 || !_stick)
            step = Vector2.Zero;
        // Standing, the course fades quicker, over DestinationForget, so a walk begun outweighs it sooner: the last one, faded alike in
        // both its sums, kept its straightness, and a run back the way he came read as a circle for a second and more. Not forgotten at
        // once: a circle's pauses then began a fresh run each time, and the view chased him round.
        _courseStill = step == Vector2.Zero ? _courseStill + Tick : 0;
        var fade = MathF.Exp(-Tick / MathF.Max(t.DestinationSpan, 1e-3f));
        if (_courseStill > 0.1f && t.DestinationForget > 0)
            fade *= MathF.Exp(-Tick / t.DestinationForget);
        _course = (_course + step) * fade;
        _coursePath = (_coursePath + step.Length()) * fade;
    }

    private float _courseStill;

    /// <summary>
    /// The fastest the view may come round for a goal <paramref name="e"/> radians off, over the follow's curve: walking at the lens on a
    /// destination pulling whole, up to <see cref="TrekCameraTuning.LensTurn"/>, eased in from <see cref="TrekCameraTuning.LensFrom"/>.
    /// </summary>
    private float LensMost(float e, float most)
    {
        var t = Tuning;
        // Still faster than the curve allows after coming round (the stick let go, or the pull gone), the view is still coming round,
        // braking out of it: by the share of its speed over the curve's.
        var carry = _comingWas > 0 && t.LensTurn * Degree > most
            ? Math.Clamp((MathF.Abs(_yawSpeed) - most) / (t.LensTurn * Degree - most), 0, 1) : 0;
        Coming = _comingWas = carry;
        if (MathF.Abs(e) < t.LensFrom * Degree || DestinationPull <= 0)
            _lensRun = false;
        // Only a run at the lens comes round faster: a stick held well off forward, or a circle, also leaves the goal far off the view,
        // and coming round for those fed back through the camera-relative stick, turning a held 90 degrees from 34 to 50 a second with
        // the view at 55. Eased in, so the allowance never steps.
        _lensGate += ((_lensRun ? 1 : 0) - _lensGate) * (1 - MathF.Exp(-Tick / PullEase));
        if (t.LensTurn <= 0 || DestinationPull <= 0)
            return most;
        var k = Smooth((MathF.Abs(e) / Degree - t.LensFrom) / MathF.Max(t.TurnFrom - t.LensFrom, 1e-3f)) * DestinationPull * _lensGate;
        Coming = _comingWas = MathF.Max(k, carry);
        return MathF.Max(most, most + (t.LensTurn * Degree - most) * k);
    }

    /// <summary>
    /// How far the view was coming round faster than the follow's curve for a run at the lens last tick, 0 to 1, and on while its
    /// speed is still over the curve's after it.
    /// </summary>
    public float Coming { get; private set; }

    private float _comingWas, _pullEased, _lensGate;
    private bool _lensRun;

    /// <summary>How near straight at the camera his way must come to begin a run at the lens, degrees.</summary>
    private const float LensAt = 45;

    /// <summary>How long the destination's pull eases over, seconds: a few of the body's 30 fps steps.</summary>
    private const float PullEase = 0.12f;

    /// <summary>A fresh character's turn, at <paramref name="player"/>: their course begins again from them (with the destination on).</summary>
    private void ForgetPath(Vector3 player)
    {
        if (Tuning.DestinationTime <= 0)
            return;
        (_course, _coursePath, _courseLast, _destSide, _comingWas, _pullEased, _lensGate, _lensRun) = (Vector2.Zero, 0, player, 0, 0, 0, 0, false);
    }
}
