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
/// How long its speed takes to close most of the way (63%) on a lower speed asked of it, seconds: slowing fades out. The last of a
/// move onto its goal is four times as long, which is what makes the landing critically damped. A long fade is a long, gentle tail.
/// </param>
public readonly record struct EasedLimits(float Speed, float Accel, float Brake, float Jerk, float Fade)
{
    /// <summary>These limits with the speed held to <paramref name="speed"/> at most.</summary>
    public EasedLimits Within(float speed) => this with { Speed = MathF.Min(Speed, speed) };

    /// <summary>
    /// The limits under which something going at <paramref name="speed"/> with <paramref name="left"/> still to go lands on its goal
    /// slowing all the way, never quicker: the brake whose landing (<see cref="Eased.Landing"/>) is that speed with that left, at
    /// <paramref name="fade"/>, or a quicker fade where even its toe is slower than that. A move carried on as what drove it lets go.
    /// </summary>
    public static EasedLimits Landing(float speed, float left, float fade, float jerk)
    {
        speed = MathF.Abs(speed);
        left = MathF.Max(left, 1e-4f);
        // Inside the toe the landing is rate x left: a speed over that needs a quicker fade.
        var rate = MathF.Max(1 / (4 * MathF.Max(fade, Eased.Tick)), speed / left);
        // speed^2 = 2 b (left - b / (2 rate^2)), for the share b of the brake a landing plans on: its smaller root.
        var b = rate * rate * (left - MathF.Sqrt(MathF.Max(0, left * left - speed * speed / (rate * rate))));
        var brake = MathF.Max(b / Eased.LandingShare, 1e-4f);
        return new EasedLimits(speed, brake, brake, jerk, 1 / (4 * rate));
    }
}

/// <summary>
/// One eased quantity of a camera, and the one way any of them moves (docs/systems/trek-camera.md, rules 5, 8 and 11): toward a goal
/// that may move or jump, its speed, its acceleration and its jerk all bounded, fading in and fading out. The speed it wants is toward
/// the goal, the limit at most, and near the goal no more than lands on it: the brake's curve down to a toe, and inside the toe in
/// proportion to what's left. Its speed rises to that as fast as the limits' accel allows and falls to it as a first-order fade within
/// their brake, and either change is itself no faster than their jerk. So a goal that jumps, a limit that drops and a situation that changes all come out as
/// the same motion, and nothing that uses one has a smoother of its own.
/// </summary>
public struct Eased
{
    internal const float Tick = 1f / 60;

    /// <summary>The share of the brake a landing plans on, the rest left for a goal that moves and for the jerk's delay.</summary>
    internal const float LandingShare = 0.7f;

    /// <summary>The rate a rising speed closes on the one asked, a second: two ticks, as quick as stays steady.</summary>
    private const float Rise = 1 / (2 * Tick);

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
    /// whose way round to its goal is the caller's to say. <paramref name="lead"/> is how fast the goal itself is moving, as for
    /// <see cref="Step"/>.
    /// </summary>
    public void StepBy(float off, in EasedLimits limits, float lead = 0)
    {
        var want = Math.Clamp(lead + MathF.Sign(off) * Landing(MathF.Abs(off), limits), -limits.Speed, limits.Speed);
        StepSpeed(want, limits);
    }

    /// <summary>
    /// A tick toward the speed <paramref name="want"/>, with no goal: its speed fades onto it, within the limits' accel, brake and
    /// jerk. With <paramref name="want"/> nothing, it comes to rest where that takes it.
    /// </summary>
    public void StepSpeed(float want, in EasedLimits limits)
    {
        var short_ = want - V;
        // Slowing: its speed falling toward nothing, or turned back.
        var back = want * V < 0;
        var slowing = back || MathF.Abs(want) < MathF.Abs(V);
        var most = slowing ? limits.Brake : limits.Accel;
        // Slowing, its speed fades onto the one asked; quickening, it's there as soon as the accel and the jerk allow. A rise that
        // faded too would be a delay between the stick and the view, which the stick, being the camera's, feeds back.
        var fade = slowing ? 1 / MathF.Max(limits.Fade, Tick) : Rise;
        // The acceleration asked: the fade's, no more than the limit, nor than the jerk could take off again before the speed is there.
        // (Of the gap as it will be a tick on, at the acceleration it has: the jerk acts a tick late.)
        var gap = MathF.Max(0, MathF.Abs(short_) - MathF.Max(0, MathF.Sign(short_) * A) * Tick);
        var toe = limits.Jerk / (fade * fade);
        var asked = MathF.Min(gap <= toe ? fade * gap : MathF.Sqrt(2 * limits.Jerk * (gap - toe / 2)), most);
        // Turned back, the brake only takes it to rest: from there it's a rise, at the accel.
        if (back)
            asked = MathF.Min(asked, MathF.Abs(V) / Tick + limits.Accel);
        // The acceleration it has is within what applies to it now: a brake's isn't carried on into a rise, nor a limit's that fell.
        var within = A * V < 0 ? limits.Brake : limits.Accel;
        A = Math.Clamp(A, -within, within);
        A += Math.Clamp(MathF.Sign(short_) * asked - A, -limits.Jerk * Tick, limits.Jerk * Tick);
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
