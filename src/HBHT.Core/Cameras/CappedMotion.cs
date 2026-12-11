using System.Numerics;

namespace HBHT.Core.Cameras;

/// <summary>
/// How fast a camera's motion may change: the aim's acceleration in units a second squared, the turn's (yaw and pitch) in degrees a
/// second squared, and the distance's by its proportion: how fast its logarithm may change, a second squared, so a zoom is even at
/// every scale and a reversal close in costs little ground. Speed isn't capped. <see cref="Settle"/> is how quickly the last of the aim's
/// move closes, a second's share, so it eases onto its goal rather than wobbling round it.
/// </summary>
/// <param name="TurnSettle">The same for the yaw and pitch: quicker than the aim's, so a new shot's angle doesn't trail in after its place.</param>
/// <param name="ZoomSettle">The same for the distance, gentler, so a zoom turned round close in gives up little ground.</param>
public readonly record struct MotionCaps(float Aim, float Turn, float Zoom, float Settle, float TurnSettle, float ZoomSettle);

/// <summary>
/// A camera moved toward a goal shot with its acceleration capped, and its deceleration too, so it neither whips into a move nor stops
/// dead: each of the aim, the yaw, the pitch and the distance speeds up no faster than its cap allows and slows in time to stop on its
/// goal. A move across the field takes as long as the cap makes it, and a short one is quick. A goal that moves
/// is trailed, none of its own speed taken, so one that slides and stops is never overshot.
/// </summary>
/// <remarks>
/// Each tick, each channel's error <c>e</c> gives the speed it wants, <see cref="Approach"/> toward the goal: a curve braking
/// at the cap, eased onto <c>settle·e</c> near the goal. Its velocity then moves toward that by a share of the difference
/// (<see cref="Gain"/>), at most the cap times the tick. So the change in velocity a tick never passes <c>a/60</c>, whatever the goal does,
/// and every speed ends by braking, the brake easing out as it lands (docs/systems/cameras.md, "The mover").
/// </remarks>
public sealed class CappedMotion
{
    private const float Tick = 1f / 60;

    private Vector3 _aimSpeed;
    private float _yawSpeed, _pitchSpeed, _distanceSpeed;

    public CappedMotion(Shot start, MotionCaps caps)
    {
        Current = start;
        Caps = caps;
    }

    /// <summary>The caps.</summary>
    public MotionCaps Caps { get; set; }

    /// <summary>
    /// The fastest the yaw turns, radians a second, whatever speed it was handed with: none by default. The driver sets it to
    /// <see cref="Combat.CameraTuning.StopTurnSpeed"/>, so a turn cruises rather than whipping (docs/systems/cameras.md, "The mover").
    /// </summary>
    public float TurnSpeedMost { get; set; } = float.PositiveInfinity;

    /// <summary>The fastest the pitch moves, radians a second: none by default.</summary>
    public float PitchSpeedMost { get; set; } = float.PositiveInfinity;

    /// <summary>The nearest the eye comes to the aim, so an overshoot never puts it on the subject.</summary>
    public float NearestDistance { get; set; } = 2;

    /// <summary>The shot the camera is at.</summary>
    public Shot Current { get; private set; }

    /// <summary>The aim's velocity, in units a second.</summary>
    public Vector3 AimSpeed => _aimSpeed;

    /// <summary>The yaw's, pitch's and distance's velocities: radians a second, and the distance's logarithm's a second.</summary>
    public (float Yaw, float Pitch, float Distance) Speeds => (_yawSpeed, _pitchSpeed, _distanceSpeed);

    /// <summary>Whether it's still moving, or still short of its last goal.</summary>
    public bool Moving { get; private set; }

    /// <summary>
    /// Where it comes to rest if it slows from here along its landing curve (<see cref="Approach"/>): each of the aim, the yaw, the
    /// pitch and the distance the way that curve needs for its speed. A goal put here stops it without its going past and coming back, which one put where it is
    /// (a shot kept as it is while it moves) doesn't.
    /// </summary>
    public Shot Rest
    {
        get
        {
            var caps = Caps;
            var c = Current;
            var turn = caps.Turn * MathF.PI / 180;
            var speed = _aimSpeed.Length();
            var aim = speed > 1e-6f ? c.Aim + _aimSpeed / speed * Stop(speed, caps.Aim, caps.Settle) : c.Aim;
            return new Shot(aim, Shot.Wrap(c.Yaw + Stop(_yawSpeed, turn, caps.TurnSettle)), c.Pitch + Stop(_pitchSpeed, turn, caps.TurnSettle),
                MathF.Max(c.Distance * MathF.Exp(Stop(_distanceSpeed, caps.Zoom, caps.ZoomSettle)), NearestDistance));

            // Slowing along the landing curve (Approach) from here: the way it needs for the speed it has.
            static float Stop(float v, float most, float settle)
            {
                if (most <= 0 || settle <= 0)
                    return 0;
                var u = MathF.Abs(v);
                return MathF.Sign(v) * (u <= most / settle ? u / settle : u * u / (2 * most) + most / (2 * settle * settle));
            }
        }
    }

    /// <summary>Where it is after <paramref name="ticks"/> more ticks toward <paramref name="goal"/>, held still, its caps and speeds as they are; it isn't moved.</summary>
    public Shot Predict(Shot goal, int ticks)
    {
        var copy = (CappedMotion)MemberwiseClone();
        for (var i = 0; i < ticks; i++)
            copy.Step(goal);
        return copy.Current;
    }

    /// <summary>A copy, its speeds and caps as they are, to be stepped ahead without moving this one (the chain's driver's prediction).</summary>
    public CappedMotion Copy() => (CappedMotion)MemberwiseClone();

    /// <summary>
    /// Takes up a shot something else moved the camera to, with the speeds it was moving at (the aim's in units a second, the
    /// yaw's and pitch's in radians a second, the distance's logarithm's a second): no cut, so the next goal is moved to from there
    /// as from its own motion. A battle's intro and driver hand the picture on so.
    /// </summary>
    public void Take(Shot shot, Vector3 aimSpeed, float yawSpeed, float pitchSpeed, float distanceSpeed)
    {
        Cut(shot);
        (_aimSpeed, _yawSpeed, _pitchSpeed, _distanceSpeed) = (aimSpeed, yawSpeed, pitchSpeed, distanceSpeed);
        Moving = aimSpeed != Vector3.Zero || yawSpeed != 0 || pitchSpeed != 0 || distanceSpeed != 0;
    }

    /// <summary>
    /// Takes up <paramref name="to"/>, which its owner moved the camera to this tick from <paramref name="from"/>, with the speed of that
    /// step (<see cref="Take"/>): the pose another owner eases itself (a pan, trek's camera), so the next goes on at its speed.
    /// </summary>
    public void TakeStep(Shot from, Shot to) => Take(to, (to.Aim - from.Aim) / Tick, Shot.Wrap(to.Yaw - from.Yaw) / Tick, (to.Pitch - from.Pitch) / Tick,
        MathF.Log(MathF.Max(to.Distance, 1e-3f) / MathF.Max(from.Distance, 1e-3f)) / Tick);

    /// <summary>Jumps to a shot at rest.</summary>
    public void Cut(Shot shot)
    {
        Current = shot;
        _aimSpeed = Vector3.Zero;
        _yawSpeed = _pitchSpeed = _distanceSpeed = 0;
        Moving = false;
    }

    /// <summary>A tick toward <paramref name="goal"/>.</summary>
    public void Step(Shot goal)
    {
        var caps = Caps;
        var c = Current;
        var aim = c.Aim;
        Channel(ref aim, ref _aimSpeed, goal.Aim, caps.Aim, caps.Settle);
        var turn = caps.Turn * MathF.PI / 180;
        var yaw = c.Yaw;
        Channel(ref yaw, ref _yawSpeed, yaw + Shot.Wrap(goal.Yaw - yaw), turn, caps.TurnSettle, TurnSpeedMost);
        var pitch = c.Pitch;
        Channel(ref pitch, ref _pitchSpeed, goal.Pitch, turn, caps.TurnSettle, PitchSpeedMost);
        var log = MathF.Log(MathF.Max(c.Distance, 1e-3f));
        Channel(ref log, ref _distanceSpeed, MathF.Log(MathF.Max(goal.Distance, 1e-3f)), caps.Zoom, caps.ZoomSettle);
        var distance = MathF.Exp(log);
        if (distance < NearestDistance)
        {
            distance = NearestDistance;
            _distanceSpeed = MathF.Max(_distanceSpeed, 0);
        }
        Current = new Shot(aim, Shot.Wrap(yaw), pitch, distance);
        Moving = (goal.Aim - aim).Length() > 0.01f || MathF.Abs(Shot.Wrap(goal.Yaw - yaw)) > 0.002f || MathF.Abs(goal.Pitch - pitch) > 0.002f
            || MathF.Abs(goal.Distance - distance) > 0.01f * MathF.Max(distance, 1) || _aimSpeed.Length() > 0.05f;
    }

    private static void Channel(ref float x, ref float v, float goal, float most, float settle, float top = float.PositiveInfinity)
    {
        var e = goal - x;
        var want = MathF.Sign(e) * MathF.Min(Approach(MathF.Abs(e), most, settle), top);
        v += Math.Clamp((want - v) * Gain * settle * Tick, -most * Tick, most * Tick);
        // The top speed holds outright, whatever speed it was handed with.
        v = Math.Clamp(v, -top, top);
        x += v * Tick;
    }

    private static void Channel(ref Vector3 x, ref Vector3 v, Vector3 goal, float most, float settle)
    {
        var e = goal - x;
        var length = e.Length();
        var want = length > 1e-6f ? e / length * Approach(length, most, settle) : Vector3.Zero;
        var change = (want - v) * Gain * settle * Tick;
        var size = change.Length();
        if (size > most * Tick)
            change *= most * Tick / size;
        v += change;
        x += v * Tick;
    }

    /// <summary>
    /// How quickly the velocity is matched to the speed wanted, times the settle: four times critically damps the landing's last part
    /// (<c>e'' + 4s·e' + 4s²·e = 0</c>), so it doesn't go past its goal, and an acceleration turns over in about a tenth of a second
    /// rather than a tick.
    /// </summary>
    private const float Gain = 4;

    /// <summary>
    /// The speed toward a goal <paramref name="e"/> away: <c>settle·e</c> within <c>a/settle²</c>, and past that
    /// <c>√(2a(e − a/(2·settle²)))</c>, the curve braking at the cap <paramref name="most"/> that meets it there with the same speed and
    /// deceleration. So the deceleration along it is the cap on the way in and falls to none through the last part, and following it
    /// never asks more than the cap: the old <c>min(√(2ae), settle·e)</c> crossed at twice the cap, which the camera couldn't follow, so it
    /// braked at the cap to a tiny error and let go in a tick (the user's 10629, Nov 23).
    /// </summary>
    public static float Approach(float e, float most, float settle)
    {
        if (most <= 0 || settle <= 0)
            return 0;
        var inner = most / (settle * settle);
        return e <= inner ? settle * e : MathF.Sqrt(2 * most * (e - inner / 2));
    }
}
