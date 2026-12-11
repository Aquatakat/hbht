using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>
/// A pan in targeting (rule 5, docs/systems/battle-camera.md section 12): from <see cref="From"/> to a pose, quick off the mark and
/// landing softly in about the same short time however far (<see cref="TicksFor"/>), setting off at the speed the camera had and at rest
/// at its end. The aim's pans between bodies and the turn's hold's into and out of a reticle aim are both this one.
/// </summary>
/// <param name="From">The pose it sets off from.</param>
/// <param name="Ticks">How long it takes.</param>
/// <param name="Speed">The speeds it sets off with: the aim's in units a second, the yaw's and pitch's in radians a second, the distance's logarithm's a second.</param>
public readonly record struct ShotPan(Shot From, int Ticks, (Vector3 Aim, float Yaw, float Pitch, float Distance) Speed)
{
    private const float Deg = MathF.PI / 180;

    /// <summary>A pan from where <paramref name="motion"/> is, at its speeds, to <paramref name="to"/>.</summary>
    public static ShotPan Of(CappedMotion motion, Shot to, CameraTuning t)
    {
        var (yaw, pitch, distance) = motion.Speeds;
        return new ShotPan(motion.Current, TicksFor(motion.Current, to, t), (motion.AimSpeed, yaw, pitch, distance));
    }

    /// <summary>
    /// Its pose <paramref name="done"/> ticks in, toward <paramref name="to"/>, which may move as it goes (a reticle under the stick). The
    /// speed goes as s(1−s)³, peaking a quarter of the way: smootherstep's slow start read as lag after the press. The speed it set off
    /// with is carried by the quintic's start tangent, gone by its end, so it isn't dropped.
    /// </summary>
    public Shot At(int done, Shot to)
    {
        var s = Math.Clamp((float)done / Ticks, 0, 1);
        var e = s * s * (10 + s * (-20 + s * (15 - 4 * s)));
        var lead = s * (1 + s * s * (-6 + s * (8 - 3 * s))) * Ticks / 60f;
        var v = Speed;
        return new Shot(Vector3.Lerp(From.Aim, to.Aim, e) + v.Aim * lead, Shot.Wrap(From.Yaw + Shot.Wrap(to.Yaw - From.Yaw) * e + v.Yaw * lead),
            From.Pitch + (to.Pitch - From.Pitch) * e + v.Pitch * lead, From.Distance * MathF.Pow(to.Distance / From.Distance, e) * MathF.Exp(v.Distance * lead));
    }

    /// <summary>
    /// Puts <paramref name="motion"/> on the pose <paramref name="done"/> ticks in, toward <paramref name="to"/>, with the speed of the
    /// step there; at the end at rest, so the next move sets off from none of it. Whether it has ended.
    /// </summary>
    public bool Show(CappedMotion motion, int done, Shot to)
    {
        var shot = At(done, to);
        var ended = done >= Ticks;
        motion.TakeStep(ended ? shot : motion.Current, shot);
        return ended;
    }

    /// <summary>
    /// The ticks a pan takes from <paramref name="from"/> to <paramref name="to"/>: <see cref="CameraTuning.PlannerAimPanTicks"/>
    /// and <see cref="CameraTuning.PlannerAimPanPerUnit"/> a unit of aim, or <see cref="CameraTuning.PlannerAimPanPerDegree"/> a degree
    /// of yaw or pitch, whichever is more, eased under <see cref="CameraTuning.PlannerAimPanMost"/> (n/(1 + (n/most)³)^⅓).
    /// </summary>
    public static int TicksFor(Shot from, Shot to, CameraTuning t)
    {
        var turn = MathF.Max(MathF.Abs(Shot.Wrap(to.Yaw - from.Yaw)), MathF.Abs(to.Pitch - from.Pitch)) / Deg;
        var travel = Vector3.Distance(from.Aim, to.Aim);
        var n = MathF.Max(t.PlannerAimPanTicks, MathF.Max(turn * t.PlannerAimPanPerDegree, t.PlannerAimPanTicks + travel * t.PlannerAimPanPerUnit));
        var most = MathF.Max(t.PlannerAimPanTicks, t.PlannerAimPanMost);
        return Math.Clamp((int)MathF.Round(n / MathF.Cbrt(1 + MathF.Pow(n / most, 3))), 1, (int)most);
    }
}
