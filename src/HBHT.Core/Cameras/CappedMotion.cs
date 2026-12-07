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
/// goal. A move across the field takes as long as the cap makes it, and a short one is quick. A goal that moves (a walking body) is
/// followed at its own speed, which is read from how it moved, unless it jumped.
/// </summary>
/// <remarks>
/// Each tick, each channel's error <c>e</c> gives the speed it wants, the goal's own plus <see cref="Approach"/> toward it: a curve braking
/// at the cap, eased onto <c>settle·e</c> near the goal. Its velocity then moves toward that by a share of the difference
/// (<see cref="Gain"/>), at most the cap times the tick. So the change in velocity a tick never passes <c>a/60</c>, whatever the goal does,
/// and every speed ends by braking, the brake easing out as it lands (docs/systems/cameras.md, "The mover").
/// </remarks>
public sealed class CappedMotion
{
    private const float Tick = 1f / 60;

    private Vector3 _aimSpeed;
    private float _yawSpeed, _pitchSpeed, _distanceSpeed;
    private Shot? _lastGoal;
    private Vector3 _goalAimSpeed;
    private float _goalYawSpeed, _goalPitchSpeed, _goalDistanceSpeed;
    // What Carry, Turn and Follow moved the goal by this tick (CarryEased): the goal's own speed, which the channels go at with their own.
    private Vector3 _carriedAim;
    private float _carriedYaw, _carriedPitch, _carriedLog;

    public CappedMotion(Shot start, MotionCaps caps)
    {
        Current = start;
        Caps = caps;
    }

    /// <summary>The caps.</summary>
    public MotionCaps Caps { get; set; }

    /// <summary>How far a goal may move in a tick and still be followed; further, it jumped, and its own speed is taken as none.</summary>
    public float GoalJump { get; set; } = 1;

    /// <summary>
    /// The most of a moving goal's own speed that's followed, units a second for the aim and radians a second for the turn and the
    /// distance's logarithm: a running body's, so a goal that lunges and stops (the original's camera chasing an aim) isn't overshot by
    /// more than the cap can stop in.
    /// </summary>
    public (float Units, float Turn) MostFollowed { get; set; } = (8, MathF.PI / 2);

    /// <summary>
    /// The fastest the yaw turns, radians a second, whatever the goal's own speed and with the carry's turn: none by default. The driver and the turn's hold
    /// with no turn open set it to <see cref="Combat.CameraTuning.StopTurnSpeed"/>, so a turn cruises rather than whipping
    /// (docs/systems/cameras.md, "The mover").
    /// </summary>
    public float TurnSpeedMost { get; set; } = float.PositiveInfinity;

    /// <summary>The fastest the pitch moves toward its goal, radians a second, past the goal's own speed: none by default.</summary>
    public float PitchSpeedMost { get; set; } = float.PositiveInfinity;

    /// <summary>
    /// Whether what <see cref="Carry"/>, <see cref="Turn"/> and <see cref="Follow"/> move it by is eased: taken as the goal's own speed
    /// that tick, which each channel goes at along with its own way to the goal, under its one cap. So the view neither starts with a
    /// kick nor stops dead as the body it's carried with does (the user's 3757 and 4826, Nov 23), its acceleration and top turn hold on
    /// the whole of its motion (9833), and nothing it's carried by can run it past its goal unseen by the brake. False, the default, for
    /// at once: the shot is moved as it is.
    /// </summary>
    public bool CarryEased { get; set; }

    /// <summary>
    /// Moves to <paramref name="shot"/> with the speed that took it there this tick: an aim's pan, eased by the caller, so where the pan
    /// ends or gives way the caps brake what speed it had rather than dropping it.
    /// </summary>
    public void PanTo(Shot shot)
    {
        var c = Current;
        Cut(shot);
        _aimSpeed = (shot.Aim - c.Aim) / Tick;
        _yawSpeed = Shot.Wrap(shot.Yaw - c.Yaw) / Tick;
        _pitchSpeed = (shot.Pitch - c.Pitch) / Tick;
        _distanceSpeed = MathF.Log(MathF.Max(shot.Distance, 1e-3f) / MathF.Max(c.Distance, 1e-3f)) / Tick;
        Moving = true;
    }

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
    /// pitch and the distance the way that curve needs for its speed, and what the carry still owes. A goal put here stops it without its going past and coming back, which one put where it is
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
    /// as from its own motion. A battle's follow camera hands the picture back so (<c>BattleFollow</c>).
    /// </summary>
    public void Take(Shot shot, Vector3 aimSpeed, float yawSpeed, float pitchSpeed, float distanceSpeed)
    {
        Cut(shot);
        (_aimSpeed, _yawSpeed, _pitchSpeed, _distanceSpeed) = (aimSpeed, yawSpeed, pitchSpeed, distanceSpeed);
        Moving = aimSpeed != Vector3.Zero || yawSpeed != 0 || pitchSpeed != 0 || distanceSpeed != 0;
    }

    /// <summary>Jumps to a shot at rest.</summary>
    public void Cut(Shot shot)
    {
        Current = shot;
        _aimSpeed = Vector3.Zero;
        _yawSpeed = _pitchSpeed = _distanceSpeed = 0;
        _lastGoal = null;
        _goalAimSpeed = Vector3.Zero;
        _goalYawSpeed = _goalPitchSpeed = _goalDistanceSpeed = 0;
        _carriedAim = Vector3.Zero;
        _carriedYaw = _carriedPitch = _carriedLog = 0;
        Moving = false;
    }

    /// <summary>
    /// Moves the shot by <paramref name="by"/> as it is, its speeds kept: carried along with the body it follows, so only what's left of
    /// the way to the goal past that is capped. The goal's own motion is measured from there.
    /// </summary>
    public void Carry(Vector3 by)
    {
        if (CarryEased)
            _carriedAim += by;
        else
            Current = Current with { Aim = Current.Aim + by };
        if (_lastGoal is { } last)
            _lastGoal = last with { Aim = last.Aim + by };
    }

    /// <summary>
    /// Turns the shot by <paramref name="by"/> radians about its aim as it is, its speeds kept: turned along with what it looks over the
    /// shoulder at as the body walks round it, so only what's left of the turn past that is capped.
    /// </summary>
    public void Turn(float by)
    {
        if (CarryEased)
            _carriedYaw += by;
        else
            Current = Current with { Yaw = Shot.Wrap(Current.Yaw + by) };
        if (_lastGoal is { } last)
            _lastGoal = last with { Yaw = Shot.Wrap(last.Yaw + by) };
    }

    /// <summary>
    /// Moves the shot by a goal's own change from <paramref name="from"/> to <paramref name="to"/> (its aim, yaw and pitch by theirs, its
    /// distance in proportion), as it is, its speeds kept: carried along with a goal that moves with a body, so only what's left of the way
    /// to it past that is capped.
    /// </summary>
    public void Follow(Shot from, Shot to)
    {
        if (CarryEased)
        {
            _carriedAim += to.Aim - from.Aim;
            _carriedYaw += Shot.Wrap(to.Yaw - from.Yaw);
            _carriedPitch += to.Pitch - from.Pitch;
            _carriedLog += MathF.Log(to.Distance / from.Distance);
        }
        else
            Current = Moved(Current);
        if (_lastGoal is { } last)
            _lastGoal = Moved(last);

        Shot Moved(Shot s) => new(s.Aim + (to.Aim - from.Aim), Shot.Wrap(s.Yaw + Shot.Wrap(to.Yaw - from.Yaw)), s.Pitch + (to.Pitch - from.Pitch),
            s.Distance * (to.Distance / from.Distance));
    }

    /// <summary>A tick toward <paramref name="goal"/>.</summary>
    public void Step(Shot goal)
    {
        // The goal's own motion, eased over a few ticks, unless it jumped.
        if (_lastGoal is { } last)
        {
            var moved = goal.Aim - last.Aim;
            var jumped = moved.Length() > GoalJump || MathF.Abs(Shot.Wrap(goal.Yaw - last.Yaw)) > 0.1f
                || MathF.Abs(goal.Pitch - last.Pitch) > 0.1f || MathF.Abs(MathF.Log(goal.Distance / last.Distance)) > 0.1f;
            if (jumped)
            {
                _goalAimSpeed = Vector3.Zero;
                _goalYawSpeed = _goalPitchSpeed = _goalDistanceSpeed = 0;
            }
            else
            {
                const float k = 0.25f;
                _goalAimSpeed += (moved / Tick - _goalAimSpeed) * k;
                _goalYawSpeed += (Shot.Wrap(goal.Yaw - last.Yaw) / Tick - _goalYawSpeed) * k;
                _goalPitchSpeed += ((goal.Pitch - last.Pitch) / Tick - _goalPitchSpeed) * k;
                _goalDistanceSpeed += (MathF.Log(goal.Distance / last.Distance) / Tick - _goalDistanceSpeed) * k;
            }
        }
        _lastGoal = goal;

        var (units, turnSpeed) = MostFollowed;
        if (_goalAimSpeed.Length() > units)
            _goalAimSpeed *= units / _goalAimSpeed.Length();
        _goalYawSpeed = Math.Clamp(_goalYawSpeed, -turnSpeed, turnSpeed);
        _goalPitchSpeed = Math.Clamp(_goalPitchSpeed, -turnSpeed, turnSpeed);
        _goalDistanceSpeed = Math.Clamp(_goalDistanceSpeed, -turnSpeed, turnSpeed);
        Move(goal);
    }

    /// <summary>
    /// A tick toward <paramref name="goal"/>, which moves at <paramref name="speeds"/> (as <see cref="Speeds"/> are given): a goal that
    /// glides (<see cref="ShotGlide"/>), so it's followed at its own speed, which needn't be guessed from how it moved, and never stops dead.
    /// </summary>
    /// <param name="lands">
    /// Where the goal is gliding to, if that's known (<see cref="ShotGlide.Landing"/>): the camera goes toward it no faster than its caps
    /// can stop it there (<c>√(2a|e|)</c>), whatever the goal's own speed; from ahead of the goal, no faster than they could stop it in the
    /// goal's own way left, so a camera riding a little ahead isn't braked before the goal slows. A glide slows as hard as its springs make it, which may be harder than the caps
    /// allow, and a camera that had fallen behind one and was catching up went past where it landed and came back.
    /// </param>
    public void Step(Shot goal, (Vector3 Aim, float Yaw, float Pitch, float Distance) speeds, Shot? lands = null)
    {
        _lastGoal = goal;
        (_goalAimSpeed, _goalYawSpeed, _goalPitchSpeed, _goalDistanceSpeed) = speeds;
        Move(goal, lands);
    }

    private void Move(Shot goal, Shot? lands = null)
    {
        var caps = Caps;
        var c = Current;
        var aim = c.Aim;
        // What carried the goal this tick is its own speed too: the channels go at it with their way to the goal, under the one cap. And
        // the goal carried may stop as the body does, so toward it each channel goes no faster than it could stop on it, as toward where
        // a glide lands: it trails a body carried at v by v²/2a (0.67 at 4 u/s), and never runs past one that stops.
        if (lands is null && (_carriedAim != Vector3.Zero || _carriedYaw != 0 || _carriedPitch != 0 || _carriedLog != 0))
            lands = goal;
        Channel(ref aim, ref _aimSpeed, goal.Aim, _goalAimSpeed + _carriedAim / Tick, caps.Aim, caps.Settle, lands?.Aim);
        var turn = caps.Turn * MathF.PI / 180;
        var yaw = c.Yaw;
        Channel(ref yaw, ref _yawSpeed, yaw + Shot.Wrap(goal.Yaw - yaw), _goalYawSpeed + _carriedYaw / Tick, turn, caps.TurnSettle,
            lands is { } l ? yaw + Shot.Wrap(l.Yaw - yaw) : null, TurnSpeedMost, true);
        var pitch = c.Pitch;
        Channel(ref pitch, ref _pitchSpeed, goal.Pitch, _goalPitchSpeed + _carriedPitch / Tick, turn, caps.TurnSettle, lands?.Pitch, PitchSpeedMost, true);
        var log = MathF.Log(MathF.Max(c.Distance, 1e-3f));
        Channel(ref log, ref _distanceSpeed, MathF.Log(MathF.Max(goal.Distance, 1e-3f)), _goalDistanceSpeed + _carriedLog / Tick, caps.Zoom, caps.ZoomSettle,
            lands is { } to ? MathF.Log(MathF.Max(to.Distance, 1e-3f)) : null);
        _carriedAim = Vector3.Zero;
        _carriedYaw = _carriedPitch = _carriedLog = 0;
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

    private static void Channel(ref float x, ref float v, float goal, float goalSpeed, float most, float settle, float? lands = null,
        float top = float.PositiveInfinity, bool outright = false)
    {
        var e = goal - x;
        var want = goalSpeed + MathF.Sign(e) * MathF.Min(Approach(MathF.Abs(e), most, settle), top);
        // Toward where the goal lands, no faster than lands there, or than the goal itself has room to: a camera a little ahead of its
        // goal isn't braked on the landing ahead of the goal's own slowing onto it.
        if (lands is { } rest && want * (rest - x) > 0)
            want = MathF.Sign(want) * MathF.Min(MathF.Abs(want), Stops(MathF.Max(MathF.Abs(rest - x), MathF.Abs(rest - goal)), most));
        v += Math.Clamp((want - v) * Gain * settle * Tick, -most * Tick, most * Tick);
        // The top speed holds outright, whatever the goal's own speed (a glide's pitch carried the view to 24°/s, a glide's turn the walk's
        // past 38°/s to 53).
        if (outright)
            v = Math.Clamp(v, -top, top);
        x += v * Tick;
    }

    private static void Channel(ref Vector3 x, ref Vector3 v, Vector3 goal, Vector3 goalSpeed, float most, float settle, Vector3? lands = null)
    {
        var e = goal - x;
        var length = e.Length();
        var want = goalSpeed + (length > 1e-6f ? e / length * Approach(length, most, settle) : Vector3.Zero);
        // Toward where the goal lands, no faster than lands there, or than the goal itself has room to: only its speed that way is held
        // back.
        if (lands is { } rest && (rest - x).Length() is > 1e-6f and var room)
        {
            var way = (rest - x) / room;
            var along = Vector3.Dot(want, way);
            var fastest = Stops(MathF.Max(room, (rest - goal).Length()), most);
            if (along > fastest)
                want -= way * (along - fastest);
        }
        var change = (want - v) * Gain * settle * Tick;
        var size = change.Length();
        if (size > most * Tick)
            change *= most * Tick / size;
        v += change;
        x += v * Tick;
    }

    /// <summary>
    /// The fastest from which slowing by <paramref name="most"/> a second squared, a tick at a time, still stops within
    /// <paramref name="room"/>: what a camera riding a glide goes toward where the glide lands no faster than. Not the landing curve: the
    /// glide's own easing lands it, and held to the curve's slow last part the camera trailed a standing character's glide.
    /// </summary>
    private static float Stops(float room, float most)
    {
        var step = most * Tick;
        return step <= 0 ? 0 : step * (MathF.Sqrt(0.25f + 2 * room / (step * Tick)) - 0.5f);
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
