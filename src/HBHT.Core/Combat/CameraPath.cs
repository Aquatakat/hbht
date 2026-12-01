using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>
/// The watch's limits on every axis (docs/battle-camera-design.md, section 10), which the chain's path between takes and the driver's
/// bridges stay within by how they're made: the yaw's acceleration and top speed (radians a second, squared), the aim's acceleration
/// (units a second squared), the pitch's acceleration and top speed, and the distance's logarithm's acceleration.
/// </summary>
public readonly record struct PathLimits(float Turn, float TurnSpeed, float Aim, float Pitch, float PitchSpeed, float Zoom)
{
    private const float Deg = MathF.PI / 180;

    public static PathLimits Of(CameraTuning t) => new(t.StopTurnAcceleration * Deg, t.StopTurnSpeed * Deg, MathF.Max(t.TravelAcceleration, t.Caps.Aim),
        t.StopTurnAcceleration * Deg, t.ChainPitchSpeed * Deg, t.ZoomAcceleration);

    public static readonly PathLimits Default = Of(new CameraTuning());

    /// <summary>Seconds to cross <paramref name="d"/> from rest to rest under acceleration <paramref name="a"/> and top speed <paramref name="v"/>.</summary>
    public static float RestToRest(float d, float a, float v)
    {
        d = MathF.Abs(d);
        if (d <= 0 || a <= 0)
            return 0;
        return float.IsPositiveInfinity(v) || d <= v * v / a ? 2 * MathF.Sqrt(d / a) : d / v + v / a;
    }
}

/// <summary>A pose's axes as a path moves them: the aim, the yaw (unwrapped), the pitch and the distance's logarithm.</summary>
public readonly record struct PoseAxes(Vector3 Aim, float Yaw, float Pitch, float Log)
{
    public static PoseAxes Of(Shot s) => new(s.Aim, s.Yaw, s.Pitch, MathF.Log(MathF.Max(s.Distance, 1e-3f)));

    public Shot Shot => new(Aim, Yaw, Pitch, MathF.Exp(Log));

    /// <summary>The change from <paramref name="a"/> to <paramref name="b"/>, the yaw the short way round.</summary>
    public static PoseAxes Between(Shot a, Shot b) => new(b.Aim - a.Aim, Shot.Wrap(b.Yaw - a.Yaw), b.Pitch - a.Pitch,
        MathF.Log(MathF.Max(b.Distance, 1e-3f) / MathF.Max(a.Distance, 1e-3f)));

    public static PoseAxes operator +(PoseAxes a, PoseAxes b) => new(a.Aim + b.Aim, a.Yaw + b.Yaw, a.Pitch + b.Pitch, a.Log + b.Log);

    public static PoseAxes operator *(PoseAxes a, float k) => new(a.Aim * k, a.Yaw * k, a.Pitch * k, a.Log * k);

    /// <summary>A pose moved by these axes.</summary>
    public Shot Onto(Shot s) => new(s.Aim + Aim, s.Yaw + Yaw, s.Pitch + Pitch, s.Distance * MathF.Exp(Log));
}

/// <summary>
/// What a watched move's soft landing (rule 19) is made within, in seconds from leaving: the tick the take is due by (what's left then
/// no more than <see cref="Share"/> of the change), its first strike (what's left then within <see cref="StrikeTurn"/> radians or
/// <see cref="StrikeAim"/> units), and the latest the tail may run to (the take's leaving at its soonest); with the share of the move
/// spent speeding up (<see cref="Rise"/>, at most <see cref="RiseMost"/> seconds) and the most the tail runs past the arrival.
/// </summary>
public readonly record struct PathLanding(float Due, float Strike, float Until, float Share, float Rise, float RiseMost, float TailMost,
    float StrikeTurn, float StrikeAim)
{
    /// <summary>The landing of a transition from <paramref name="leave"/> (drawn ticks), as <paramref name="t"/>'s <c>Float…</c> values have it; null where they're off.</summary>
    public static PathLanding? Of(CameraTuning t, int leave, int due, int strike, int until) => t.Float <= 0 ? null
        : new((due - leave) / 60f, strike == int.MaxValue ? float.PositiveInfinity : (strike - leave) / 60f, (until - leave) / 60f, t.FloatShare,
            t.FloatRise, t.FloatRiseMost, t.FloatTailMost, t.FloatStrikeTurn * MathF.PI / 180, t.FloatStrikeAim);
}

/// <summary>
/// A soft landing (rule 19) on one axis, as its lag behind the take arrived into: the take's pose run back linearly from the arrival
/// (<c>Y1 + VT (s - T)</c>) plus a lag <c>e</c> from the pose left to nothing. The lag's closing speed rises evenly over <c>R</c> to a
/// peak, then the lag falls as <c>E (1 - u)³</c> over the rest to <c>D</c>, so its speed and its slowing come to nothing together, and
/// past the arrival what's left of it is added to the take's own pose as it runs. The lag never changes sign, so the camera never passes
/// the take's pose and comes back (rule 9), and the arrival is as the chain priced it; the tail is only where there's time for it.
/// </summary>
internal readonly struct SoftLanding
{
    public readonly Vector3 Y1, VT, E0, W0, E, Wp;
    public readonly float T, R, D;

    private SoftLanding(Vector3 y1, Vector3 vt, Vector3 e0, Vector3 w0, Vector3 e, Vector3 wp, float t, float r, float d) =>
        (Y1, VT, E0, W0, E, Wp, T, R, D) = (y1, vt, e0, w0, e, wp, t, r, d);

    /// <summary>The lag <paramref name="s"/> seconds from leaving.</summary>
    public Vector3 Lag(float s)
    {
        if (s >= D)
            return Vector3.Zero;
        if (s <= R)
            return E0 + W0 * s + (Wp - W0) * (s * s / (2 * R));
        var k = 1 - (s - R) / (D - R);
        return E * (k * k * k);
    }

    /// <summary>The axis <paramref name="s"/> seconds from leaving, the take's pose run on linearly.</summary>
    public Vector3 At(float s) => Y1 + VT * (s - T) + Lag(s);

    /// <summary>
    /// The softest landing from <paramref name="x0"/> moving at <paramref name="v0"/> onto <paramref name="x1"/> moving at
    /// <paramref name="vt"/> as reached after <paramref name="t"/> seconds, within acceleration <paramref name="a"/> and top speed
    /// <paramref name="vmax"/> and <paramref name="l"/>'s deadlines (<paramref name="strikeTol"/> what's left at the strike): the
    /// longest that fits of a handful from the most the tail may run down to the arrival itself; null where none does, or where the
    /// take's move goes back the way the camera came (the even glide's own case).
    /// </summary>
    public static SoftLanding? Make(Vector3 x0, Vector3 v0, Vector3 x1, Vector3 vt, float t, float a, float vmax, PathLanding l, float strikeTol)
    {
        var d = x1 - x0;
        var change = d.Length();
        if (t <= 0 || a <= 0 || change < 1e-4f || Vector3.Dot(vt, d) < -1e-6f)
            return null;
        var e0 = x0 - (x1 - vt * t);
        var w0 = v0 - vt;
        var most = MathF.Max(t, MathF.Min(l.Until, t + l.TailMost));
        const int tries = 12;
        for (var i = 0; i < tries; i++)
        {
            var dd = most - (most - t) * i / (tries - 1);
            var r = MathF.Min(l.Rise * dd, l.RiseMost);
            if (r <= 0 || dd - r <= 1e-4f)
                continue;
            var e = (e0 + w0 * (r / 2)) / (1 + 1.5f * r / (dd - r));
            var wp = e * (-3 / (dd - r));
            if (Vector3.Dot(e, e0) <= 0 || Vector3.Dot(vt + wp, d) < 0)
                continue;
            if ((wp - w0).Length() / r > a * 1.001f || 6 * e.Length() / ((dd - r) * (dd - r)) > a * 1.001f || (vt + wp).Length() > vmax * 1.001f)
                continue;
            var f = new SoftLanding(x1, vt, e0, w0, e, wp, t, r, dd);
            var due = MathF.Max(l.Due, t);
            if (due < dd && f.Lag(due).Length() > l.Share * change)
                continue;
            if (l.Strike < dd && (l.Strike < t ? dd > t : f.Lag(l.Strike).Length() > strikeTol))
                continue;
            return f;
        }
        return null;
    }
}

/// <summary>
/// One axis's glide between two states over a fixed time (section 9, "the path"): its velocity speeds or slows evenly from where it
/// starts to a peak, holds it and changes evenly to where it ends, over the largest share (a half at most) that keeps the peak within the
/// top speed and both changes within the acceleration, and the peak never the other way from the change (so it never passes where it's
/// headed and comes back). It arrives into the take's own move at that move's speed where the move goes on the way it came; where it
/// doesn't (<see cref="Late"/>), it arrives at rest a little short and the move eases off from there over <see cref="Te"/> seconds onto
/// the take's own pose.
/// </summary>
public readonly struct Glide
{
    public readonly float X0, V0, X1, V1, T, R1, R2, Vp, Late, Te;
    public readonly bool Fits;

    private readonly SoftLanding? _land;

    private Glide(float x0, float v0, float x1, float v1, float t, float r1, float r2, float vp, float late, float te, bool fits) =>
        (X0, V0, X1, V1, T, R1, R2, Vp, Late, Te, Fits, _land) = (x0, v0, x1, v1, t, r1, r2, vp, late, te, fits, null);

    private Glide(SoftLanding f, float x0, float v0) =>
        (X0, V0, X1, V1, T, R1, R2, Vp, Late, Te, Fits, _land) = (x0, v0, f.Y1.X, f.VT.X, f.T, f.R, f.D - f.R, (f.VT + f.Wp).X, 0, f.D - f.T, true, f);

    /// <summary>What's left of the axis's lag behind the take's own pose <paramref name="tau"/> seconds past the arrival: a soft
    /// soft landing's tail, or the ease off onto a move that went back the way the camera came, (Te - τ)²/2Te of its speed.</summary>
    public float After(float tau)
    {
        if (_land is { } f)
            return f.Lag(T + tau).X;
        return Te > tau ? Late * (Te - tau) * (Te - tau) / (2 * Te) : 0;
    }

    /// <summary>From <paramref name="x0"/> moving at <paramref name="v0"/> to <paramref name="x1"/> over <paramref name="t"/> seconds,
    /// arriving into a move at <paramref name="vTake"/>; with <paramref name="land"/>, landing softly where it can
    /// (<see cref="SoftLanding"/>, <paramref name="strikeTol"/> what's left at the strike).</summary>
    public static Glide Make(float x0, float v0, float x1, float vTake, float t, float a, float vmax, bool once = true, bool exact = false,
        PathLanding? land = null, float strikeTol = 0)
    {
        if (land is { } l && !exact && SoftLanding.Make(new(x0, 0, 0), new(v0, 0, 0), new(x1, 0, 0), new(vTake, 0, 0), t, a, vmax, l, strikeTol) is { } f)
            return new Glide(f, x0, v0);
        if (t <= 0)
            return new(x0, v0, x1, vTake, 0, 0, 0, 0, 0, 0, true);
        if ((exact || vTake * (x1 - x0) > 0) && Fit(x0, v0, x1, vTake, t, a, vmax, once) is { } with)
            return new(x0, v0, x1, vTake, t, with.R1, with.R2, with.Vp, 0, 0, true);
        // A bridge joins the path at its own speed, with no ease off after.
        if (exact)
        {
            var (er1, er2, evp) = Loose(x1 - x0, v0, vTake, t);
            return new(x0, v0, x1, vTake, t, er1, er2, evp, 0, 0, false);
        }
        var te = a > 0 && vTake != 0 ? MathF.Abs(vTake) / a : 0;
        var x1s = x1 + vTake * te / 2;
        var rest = Fit(x0, v0, x1s, 0, t, a, vmax, once);
        var (r1, r2, vp) = rest ?? Loose(x1s - x0, v0, 0, t);
        return new(x0, v0, x1s, 0, t, r1, r2, vp, te > 0 ? vTake : 0, te, rest is not null);
    }

    // The even shape first: both changes of speed over the same share of the time, the largest that fits, so it eases as gently as it
    // can; else the changes at the limit itself, each as long as its change needs, the peak found by halving (the distance covered grows
    // with it), which fits wherever anything does.
    private static (float R1, float R2, float Vp)? Fit(float x0, float v0, float x1, float v1, float t, float a, float vmax, bool once)
    {
        var d = x1 - x0;
        var top = float.IsPositiveInfinity(vmax) ? float.MaxValue : vmax;
        for (var i = 0; i < 25; i++)
        {
            var q = 0.5f - i * 0.02f;
            var v = (d / t - q * (v0 + v1) / 2) / (1 - q);
            var acc = MathF.Max(MathF.Abs(v - v0), MathF.Abs(v - v1)) / (q * t);
            if ((!once || v * d >= 0 || MathF.Abs(d) < 1e-6f) && acc <= a * 1.001f && MathF.Abs(v) <= top * 1.001f)
                return (q * t, q * t, v);
        }
        if (a <= 0)
            return null;
        // At the limit: the peak's range is where both changes fit in the time.
        var (lo, hi) = (MathF.Max(-top, MathF.Min(v0, v1) - a * t), MathF.Min(top, MathF.Max(v0, v1) + a * t));
        float Area(float vp)
        {
            var (r1, r2) = (MathF.Abs(vp - v0) / a, MathF.Abs(vp - v1) / a);
            return r1 * (v0 + vp) / 2 + (t - r1 - r2) * vp + r2 * (vp + v1) / 2;
        }
        bool Within(float vp) => (MathF.Abs(vp - v0) + MathF.Abs(vp - v1)) / a <= t * 1.0001f;
        // The feasible peaks are an interval about the speeds either end; narrow lo and hi into it.
        var mid = (v0 + v1) / 2;
        if (!Within(mid))
            return null;
        (lo, hi) = (Edge(mid, lo), Edge(mid, hi));
        if (d < Area(lo) - 1e-6f || d > Area(hi) + 1e-6f)
            return null;
        for (var i = 0; i < 40; i++)
        {
            var m = (lo + hi) / 2;
            if (Area(m) < d)
                lo = m;
            else
                hi = m;
        }
        var peak = (lo + hi) / 2;
        // Slowing to a stop and resting there is a peak of nothing, which halving finds only to within a hair either side.
        if (once && peak * d < 0 && MathF.Abs(d) > 1e-6f)
        {
            if (MathF.Abs(peak) > 1e-3f * (1 + MathF.Abs(v0) + MathF.Abs(v1)))
                return null;
            peak = 0;
            // Resting covers only what the two changes do: where that isn't the distance (a speed to arrive at needing more room to
            // reach than there is, bandits split's 13441: 0.1° into an orbit at 4.2°/s, which needs 0.145° from rest), the shape
            // would stand and then jump onto the move's speed in a tick; none fits, and the move is eased onto past the arrival instead.
            if (MathF.Abs(Area(0) - d) > 1e-4f * (1 + MathF.Abs(d)))
                return null;
        }
        return (MathF.Abs(peak - v0) / a, MathF.Abs(peak - v1) / a, peak);

        float Edge(float inside, float outside)
        {
            if (Within(outside))
                return outside;
            for (var i = 0; i < 30; i++)
            {
                var m = (inside + outside) / 2;
                if (Within(m))
                    inside = m;
                else
                    outside = m;
            }
            return inside;
        }
    }

    // Nothing fits: the even shape at a half, which keeps the ends and the distance.
    private static (float, float, float) Loose(float d, float v0, float v1, float t) => (t / 2, t / 2, (d / t - (v0 + v1) / 4) / 0.5f);

    /// <summary>Its value <paramref name="s"/> seconds from leaving; past the end, the ease off onto the move (or held where none).</summary>
    public float At(float s)
    {
        if (_land is { } f)
            return f.At(s).X;
        if (T <= 0)
            return X1;
        if (s >= T)
        {
            var tau = MathF.Min(s - T, Te);
            return Te > 0 ? X1 + Late * tau * tau / (2 * Te) : X1;
        }
        if (s <= R1 && R1 > 0)
            return X0 + V0 * s + (Vp - V0) * s * s / (2 * R1);
        var r = T - s;
        if (r <= R2 && R2 > 0)
            return X1 - V1 * r - (Vp - V1) * r * r / (2 * R2);
        return X0 + R1 * (V0 + Vp) / 2 + Vp * (s - R1);
    }
}
/// <summary>
/// The aim's glide: <see cref="Glide"/> in three dimensions, its acceleration's length within the aim's cap: the even shape in the
/// vector where it fits, else each component at the limit over √3, which keeps the length within it.
/// </summary>
public readonly struct AimGlide
{
    public readonly Vector3 X0, V0, X1, V1, Vp, Late;
    public readonly float T, P, Te;
    public readonly bool Fits;
    private readonly bool _split;
    private readonly Glide _x, _y, _z;

    private AimGlide(Vector3 x0, Vector3 v0, Vector3 x1, Vector3 v1, float t, float p, Vector3 vp, Vector3 late, float te, bool fits)
    {
        (X0, V0, X1, V1, T, P, Vp, Late, Te, Fits) = (x0, v0, x1, v1, t, p, vp, late, te, fits);
        (_split, _x, _y, _z) = (false, default, default, default);
    }

    private readonly bool _line;
    private readonly Vector3 _along;

    private AimGlide(Glide g, Vector3 x0, Vector3 along, Vector3 x1, Vector3 late, float t, float te)
    {
        (X0, V0, X1, V1, T, P, Vp, Late, Te, Fits) = (x0, default, x1, default, t, 0, default, late, te, g.Fits);
        (_split, _x, _y, _z, _line, _along) = (true, g, default, default, true, along);
    }

    private AimGlide(Glide x, Glide y, Glide z, Vector3 x1, Vector3 late, float t, float te)
    {
        (X0, V0, X1, V1, T, P, Vp, Late, Te, Fits) = (default, default, x1, default, t, 0, default, late, te, x.Fits && y.Fits && z.Fits);
        (_split, _x, _y, _z) = (true, x, y, z);
    }

    private readonly SoftLanding? _land;

    private AimGlide(SoftLanding f, Vector3 x0, Vector3 v0)
    {
        (X0, V0, X1, V1, T, P, Vp, Late, Te, Fits) = (x0, v0, f.Y1, f.VT, f.T, f.R / f.D, f.VT + f.Wp, Vector3.Zero, f.D - f.T, true);
        (_split, _x, _y, _z, _land) = (false, default, default, default, f);
    }

    /// <summary>What's left of the aim's lag behind the take's own pose <paramref name="tau"/> seconds past the arrival (<see cref="Glide.After"/>).</summary>
    public Vector3 After(float tau)
    {
        if (_land is { } f)
            return f.Lag(T + tau);
        return Te > tau ? Late * ((Te - tau) * (Te - tau) / (2 * Te)) : Vector3.Zero;
    }

    public static AimGlide Make(Vector3 x0, Vector3 v0, Vector3 x1, Vector3 vTake, float t, float a, bool once = true, bool exact = false,
        PathLanding? land = null)
    {
        if (land is { } l && !exact && SoftLanding.Make(x0, v0, x1, vTake, t, a, float.PositiveInfinity, l, l.StrikeAim) is { } f)
            return new AimGlide(f, x0, v0);
        if (t <= 0)
            return new(x0, v0, x1, vTake, 0, 0.5f, Vector3.Zero, Vector3.Zero, 0, true);
        var d = x1 - x0;
        if ((exact || Vector3.Dot(vTake, d) > 0) && Fit(x0, v0, x1, vTake, t, a, once, out var p, out var vp))
            return new(x0, v0, x1, vTake, t, p, vp, Vector3.Zero, 0, true);
        if (exact)
        {
            var each0 = a / MathF.Sqrt(3);
            return new(Glide.Make(x0.X, v0.X, x1.X, vTake.X, t, each0, float.PositiveInfinity, once, true), Glide.Make(x0.Y, v0.Y, x1.Y, vTake.Y, t, each0, float.PositiveInfinity, once, true),
                Glide.Make(x0.Z, v0.Z, x1.Z, vTake.Z, t, each0, float.PositiveInfinity, once, true), x1, Vector3.Zero, t, 0);
        }
        var speed = vTake.Length();
        var te = a > 0 && speed > 0 ? speed / a : 0;
        var x1s = x1 + vTake * te / 2;
        var late = te > 0 ? vTake : Vector3.Zero;
        if (Fit(x0, v0, x1s, Vector3.Zero, t, a, once, out p, out vp))
            return new(x0, v0, x1s, Vector3.Zero, t, p, vp, late, te, true);
        // Along a line (a slide slowing to a stop, or onto a move along it): the one-axis glide, at the limit itself.
        var u = d.LengthSquared() > 1e-10f ? Vector3.Normalize(d) : v0.LengthSquared() > 1e-10f ? Vector3.Normalize(v0) : Vector3.UnitX;
        if ((v0 - u * Vector3.Dot(v0, u)).Length() < 1e-3f)
        {
            var g = Glide.Make(0, Vector3.Dot(v0, u), Vector3.Dot(x1s - x0, u), 0, t, a, float.PositiveInfinity, once);
            if (g.Fits)
                return new(g, x0, u, x1s, late, t, te);
        }
        var each = a / MathF.Sqrt(3);
        return new(Glide.Make(x0.X, v0.X, x1s.X, 0, t, each, float.PositiveInfinity, once), Glide.Make(x0.Y, v0.Y, x1s.Y, 0, t, each, float.PositiveInfinity, once),
            Glide.Make(x0.Z, v0.Z, x1s.Z, 0, t, each, float.PositiveInfinity, once), x1s, late, t, te);
    }

    private static bool Fit(Vector3 x0, Vector3 v0, Vector3 x1, Vector3 v1, float t, float a, bool once, out float p, out Vector3 vp)
    {
        var d = x1 - x0;
        for (var i = 0; i < 25; i++)
        {
            var q = 0.5f - i * 0.02f;
            var v = (d / t - q * (v0 + v1) / 2) / (1 - q);
            var acc = MathF.Max((v - v0).Length(), (v - v1).Length()) / (q * t);
            if ((!once || Vector3.Dot(v, d) >= 0 || d.LengthSquared() < 1e-10f) && acc <= a * 1.001f)
            {
                (p, vp) = (q, v);
                return true;
            }
        }
        (p, vp) = (0.5f, Vector3.Zero);
        return false;
    }

    public Vector3 At(float s)
    {
        if (_land is { } f)
            return f.At(s);
        if (T <= 0)
            return X1;
        if (s >= T)
        {
            var tau = MathF.Min(s - T, Te);
            return Te > 0 ? X1 + Late * (tau * tau / (2 * Te)) : X1;
        }
        if (_line)
            return X0 + _along * _x.At(s);
        if (_split)
            return new(_x.At(s), _y.At(s), _z.At(s));
        var ramp = P * T;
        if (s <= ramp)
            return X0 + V0 * s + (Vp - V0) * (s * s / (2 * ramp));
        var r = T - s;
        if (r <= ramp)
            return X1 - V1 * r - (Vp - V1) * (r * r / (2 * ramp));
        return X0 + (V0 + Vp) * (ramp / 2) + Vp * (s - ramp);
    }
}
/// <summary>
/// A path between two states of every axis over a fixed number of drawn ticks (section 9): the chain's transition from the pose a take
/// is left at, moving at its move's speeds, into the next take's pose for the tick it's reached, moving at its; or the driver's bridge,
/// an error from the path drawn and its speed taken to nothing. Each axis glides on its own (<see cref="Glide"/>).
/// </summary>
public readonly struct CameraPath
{
    private readonly AimGlide _aim;
    private readonly Glide _yaw, _pitch, _log;

    /// <summary>The ticks it takes, and the longest any axis's ease off onto the take's move lasts past them.</summary>
    public readonly int Ticks;

    public readonly int EaseTicks;

    /// <summary>Whether every axis fit within its limits.</summary>
    public bool Fits => _aim.Fits && _yaw.Fits && _pitch.Fits && _log.Fits;

    private CameraPath(AimGlide aim, Glide yaw, Glide pitch, Glide log, int ticks)
    {
        (_aim, _yaw, _pitch, _log, Ticks) = (aim, yaw, pitch, log, ticks);
        EaseTicks = (int)MathF.Ceiling(MathF.Max(MathF.Max(aim.Te, yaw.Te), MathF.Max(pitch.Te, log.Te)) * 60);
    }

    /// <summary>From <paramref name="from"/> moving at <paramref name="v0"/> (a second) to <paramref name="to"/> moving at
    /// <paramref name="v1"/>, over <paramref name="ticks"/>: the yaw the short way round.</summary>
    public static CameraPath Between(Shot from, PoseAxes v0, Shot to, PoseAxes v1, int ticks, PathLimits l, bool once = true, bool exact = false,
        PathLanding? land = null)
    {
        var s = ticks / 60f;
        var d = PoseAxes.Between(from, to);
        var x0 = PoseAxes.Of(from);
        // What's left of the distance at a strike, as the eye's own move along it.
        var logTol = (land?.StrikeAim ?? 0) / MathF.Max(to.Distance, 1);
        return new CameraPath(AimGlide.Make(from.Aim, v0.Aim, to.Aim, v1.Aim, s, l.Aim, once, exact, land),
            Glide.Make(from.Yaw, v0.Yaw, from.Yaw + d.Yaw, v1.Yaw, s, l.Turn, l.TurnSpeed, once, exact, land, land?.StrikeTurn ?? 0),
            Glide.Make(from.Pitch, v0.Pitch, to.Pitch, v1.Pitch, s, l.Pitch, l.PitchSpeed, once, exact, land, land?.StrikeTurn ?? 0),
            Glide.Make(x0.Log, v0.Log, x0.Log + d.Log, v1.Log, s, l.Zoom, float.PositiveInfinity, once, exact, land, logTol), ticks);
    }

    /// <summary>The axes <paramref name="ticks"/> drawn ticks from leaving, past the end the eases off (as axes; the yaw unwrapped).</summary>
    public PoseAxes At(int ticks)
    {
        var s = ticks / 60f;
        return new PoseAxes(_aim.At(s), _yaw.At(s), _pitch.At(s), _log.At(s));
    }

    /// <summary>The pose on the path <paramref name="ticks"/> from leaving: during it, its own; once arrived, the take's pose
    /// <paramref name="into"/> but where an axis that arrived at rest still eases off onto its move.</summary>
    public Shot At(int ticks, Shot into)
    {
        var s = ticks / 60f;
        if (ticks < Ticks)
            return new Shot(_aim.At(s), _yaw.At(s), _pitch.At(s), MathF.Exp(_log.At(s)));
        // What's left of each axis's lag behind the take's own pose, taken to nothing (a soft landing's tail, or the ease off onto a move
        // going back), so the take's own move (a soft stop among them) carries on under it and nothing jumps where it ends.
        var tau = s - Ticks / 60f;
        return new Shot(into.Aim + _aim.After(tau), into.Yaw + _yaw.After(tau), into.Pitch + _pitch.After(tau),
            into.Distance * MathF.Exp(_log.After(tau)));
    }
}
