using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Staging;

/// <summary>What a shot does while it's shown.</summary>
public enum ShotMove
{
    Still,
    /// <summary>It comes nearer, to where the still one is.</summary>
    PushIn,
    /// <summary>It goes further off, from where the still one is.</summary>
    PullOut,
    /// <summary>It goes sideways, looking the same way.</summary>
    Drift,
    /// <summary>It goes round what it's aimed at.</summary>
    Orbit,
}

/// <summary>How a moving shot goes: from one place to another, easing in and out.</summary>
/// <param name="Eye">Where the camera starts, and <paramref name="Aim"/> what it looks at there.</param>
/// <param name="ToEye">Where it ends up, and <paramref name="ToAim"/> what it looks at there.</param>
/// <param name="Middle">What a push, a pull or an orbit keeps to: the heads that it's aimed at, or the spot.</param>
/// <param name="Degrees">How far round that it goes, clockwise as seen from above.</param>
/// <param name="Ticks">How long it takes.</param>
public sealed record ShotMotion(ShotMove Move, Vector3 Eye, Vector3 Aim, Vector3 ToEye, Vector3 ToAim, Vector3 Middle, float Degrees, int Ticks)
{
    /// <summary>How many times as far off as the still shot a push starts and a pull ends.</summary>
    private const float Further = 1.35f;

    /// <summary>How far round an orbit goes, in degrees, and how far a drift goes for how far off it is.</summary>
    private const float Round = 30, Across = 0.2f;

    /// <summary>The ways that a still shot could move: both ways for one that goes sideways or round, as one may have something in its way.</summary>
    /// <param name="middle">What it keeps to.</param>
    public static IEnumerable<ShotMotion> Of(ShotMove move, Shot still, Vector3 middle, int ticks)
    {
        var (eye, aim) = (still.Eye, still.Aim);
        switch (move)
        {
            case ShotMove.PushIn or ShotMove.PullOut:
                var far = middle + (eye - middle) * Further;
                yield return move == ShotMove.PushIn ? new ShotMotion(move, far, aim, eye, middle, middle, 0, ticks) : new ShotMotion(move, eye, aim, far, middle, middle, 0, ticks);
                break;
            case ShotMove.Orbit:
                foreach (var way in new[] { 1, -1 })
                    yield return new ShotMotion(move, Turned(eye, middle, -Round / 2 * way), aim, Turned(eye, middle, Round / 2 * way), middle, middle, Round * way, ticks);
                break;
            case ShotMove.Drift:
                foreach (var way in new[] { 1, -1 })
                {
                    var half = still.Right * (way * Across / 2 * still.Distance);
                    yield return new ShotMotion(move, eye - half, aim - half, eye + half, aim + half, middle, 0, ticks);
                }
                break;
        }
    }

    /// <summary>Where the camera is after so long, and what it looks at, as the script's own moves have it (<see cref="CameraRound"/>, <see cref="CameraMove"/>).</summary>
    public (Vector3 Eye, Vector3 Aim) At(float tick)
    {
        var there = Eased(tick / Ticks);
        if (Move == ShotMove.Drift)
            return (Vector3.Lerp(Eye, ToEye, there), Vector3.Lerp(Aim, ToAim, there));
        var (from, to) = (Eye - Middle, ToEye - Middle);
        var (far, farThere) = (new Vector2(from.X, from.Z).Length(), new Vector2(to.X, to.Z).Length());
        var (sin, cos) = MathF.SinCos(MathF.Atan2(from.Z, from.X) + HBHT.Core.Degrees.ToRadians(Degrees * there));
        var off = far + (farThere - far) * there;
        // The aim eases from who it was put on to what it goes round, over the first second.
        return (Middle + new Vector3(cos * off, from.Y + (to.Y - from.Y) * there, sin * off), Vector3.Lerp(Aim, Middle, Eased(tick / Math.Min(CameraRound.EaseTicks, Ticks))));
    }

    /// <summary>A place taken round another, clockwise as seen from above.</summary>
    private static Vector3 Turned(Vector3 at, Vector3 middle, float degrees)
    {
        var (sin, cos) = MathF.SinCos(HBHT.Core.Degrees.ToRadians(degrees));
        var off = at - middle;
        return middle + new Vector3(off.X * cos - off.Z * sin, off.Y, off.X * sin + off.Z * cos);
    }

    private static float Eased(float share) => (1 - MathF.Cos(MathF.PI * Math.Clamp(share, 0, 1))) / 2;
}
