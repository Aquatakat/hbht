namespace HBHT.Core.Cameras;

/// <summary>
/// What an <see cref="Eased"/> may do this tick: the fastest it may go, how fast its speed may rise and fall, how fast that change may
/// itself change, and how long its speed takes to fade onto the speed it's asked for. Whatever is steering a channel gives it a
/// goal and these, and nothing else: the shape of the motion is always its own.
/// </summary>
/// <param name="Speed">The fastest it may go, a second. A limit that falls under its speed slows it at the brake; it never stops it at once.</param>
/// <param name="Accel">How fast its speed may rise, a second squared.</param>
/// <param name="Brake">How fast its speed may fall, a second squared.</param>
/// <param name="Jerk">How fast its acceleration may change, a second cubed: every change of speed eases in.</param>
/// <param name="Fade">
/// How long its speed takes to close most of the way (63%) on the speed asked of it, seconds: every change of speed eases out. The
/// last of a move onto its goal is four times as long, which is what makes the landing critically damped.
/// </param>
public readonly record struct EasedLimits(float Speed, float Accel, float Brake, float Jerk, float Fade)
{
    /// <summary>These limits with the speed held to <paramref name="speed"/> at most.</summary>
    public EasedLimits Within(float speed) => this with { Speed = MathF.Min(Speed, speed) };
}

/// <summary>
/// One eased quantity of a camera, and the one way any of them moves (docs/systems/trek-camera.md, rules 5, 8 and 11): toward a goal
/// that may move or jump, its speed, its acceleration and its jerk all bounded, fading in and fading out. The speed it wants is toward
/// the goal, the limit at most, and near the goal no more than lands on it: the brake's curve down to a toe, and inside the toe in
/// proportion to what's left. Its speed closes on that as a first-order fade, changing no faster than the limits' accel or brake, and
/// that change itself no faster than their jerk. So a goal that jumps, a limit that drops and a situation that changes all come out as
/// the same motion, and nothing that uses one has a smoother of its own.
/// </summary>
public struct Eased
{
    private const float Tick = 1f / 60;

    /// <summary>The share of the brake a landing plans on, the rest left for a goal that moves and for the jerk's delay.</summary>
    private const float LandingShare = 0.7f;

    /// <summary>Where it is.</summary>
    public float X;

    /// <summary>How fast it's going, a second.</summary>
    public float V;

    /// <summary>How fast that's changing, a second squared.</summary>
    public float A;

    /// <summary>At <paramref name="x"/>, at rest.</summary>
    public Eased(float x) => X = x;

    /// <summary>Put at <paramref name="x"/> at rest: a cut, or something else having moved it.</summary>
    public void Rest(float x) => (X, V, A) = (x, 0, 0);

    /// <summary>
    /// A tick toward <paramref name="goal"/> within <paramref name="limits"/>. <paramref name="lead"/> is how fast the goal itself is
    /// moving, where that's known: the speed wanted is the goal's and the landing's together, so a goal that glides is ridden
    /// rather than trailed.
    /// </summary>
    public void Step(float goal, in EasedLimits limits, float lead = 0)
    {
        var off = goal - X;
        var want = lead + MathF.Sign(off) * Landing(MathF.Abs(off), limits);
        StepSpeed(Math.Clamp(want, -limits.Speed, limits.Speed), limits);
    }

    /// <summary>
    /// A tick toward a goal <paramref name="off"/> away, signed, within <paramref name="limits"/>: for a quantity that wraps (a yaw),
    /// whose way round to its goal is the caller's to say.
    /// </summary>
    public void StepBy(float off, in EasedLimits limits)
    {
        var want = MathF.Sign(off) * MathF.Min(limits.Speed, Landing(MathF.Abs(off), limits));
        StepSpeed(want, limits);
    }

    /// <summary>
    /// A tick toward the speed <paramref name="want"/>, with no goal: its speed fades onto it, within the limits' accel, brake and
    /// jerk. With <paramref name="want"/> nothing, it comes to rest where that takes it.
    /// </summary>
    public void StepSpeed(float want, in EasedLimits limits)
    {
        var fade = 1 / MathF.Max(limits.Fade, Tick);
        var short_ = want - V;
        // Slowing: its speed falling toward nothing, or turned back.
        var slowing = MathF.Abs(want) < MathF.Abs(V) || want * V < 0;
        var most = slowing ? limits.Brake : limits.Accel;
        // The acceleration asked: the fade's, no more than the limit, nor than the jerk could take off again before the speed is there.
        var gap = MathF.Abs(short_);
        var toe = limits.Jerk / (fade * fade);
        var asked = gap <= toe ? fade * gap : MathF.Sqrt(2 * limits.Jerk * (gap - toe / 2));
        asked = MathF.Sign(short_) * MathF.Min(asked, most);
        A += Math.Clamp(asked - A, -limits.Jerk * Tick, limits.Jerk * Tick);
        V += A * Tick;
        X += V * Tick;
    }

    /// <summary>
    /// The fastest it may be going <paramref name="left"/> short of its goal and still land on it: inside the toe a share of what's
    /// left (a quarter of the fade's rate, the critically damped landing), and beyond it the brake's curve that meets the toe at the
    /// same speed and slope. Never more than reaches the goal this tick.
    /// </summary>
    public static float Landing(float left, in EasedLimits limits)
    {
        var rate = 1 / (4 * MathF.Max(limits.Fade, Tick));
        var brake = limits.Brake * LandingShare;
        var toe = brake / (rate * rate);
        var speed = left <= toe ? rate * left : MathF.Sqrt(2 * brake * (left - toe / 2));
        return MathF.Min(speed, left / Tick);
    }

    /// <summary>How far it goes before it's at rest, slowing at <paramref name="brake"/> from the speed it has, signed.</summary>
    public readonly float StopsIn(float brake) => MathF.Sign(V) * V * V / (2 * MathF.Max(brake, 1e-6f));
}
