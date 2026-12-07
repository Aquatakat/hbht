using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>
/// A battle's shots for the turn's hold (<see cref="BattleCamera"/>) and the composer's question (<see cref="BeatShots"/>): the arena's
/// sight and field, a throw's aim with its reticle in the middle, and an area placed from above. It only looks: it holds no shot of its
/// own.
/// </summary>
public sealed class ShotFinder(SightLines sight, CameraTuning tuning)
{
    public SightLines Sight { get; } = sight;

    public CameraTuning Tuning { get; set; } = tuning;

    /// <summary>
    /// The battlefield across the ground, its least and most corners, or null for none. An eye beyond it by more than
    /// <see cref="CameraTuning.FieldMargin"/> sees nothing (<see cref="Outside"/>): the arena's walls and cliffs round it are scenery
    /// without collision, which the sight lines can't see through.
    /// </summary>
    public (Vector2 Min, Vector2 Max)? Field { get; set; }

    /// <summary>Whether an eye is beyond the battlefield (<see cref="Field"/>).</summary>
    public bool Outside(Vector3 eye) =>
        Field is var (min, max) && (eye.X < min.X - Tuning.FieldMargin || eye.Z < min.Y - Tuning.FieldMargin
            || eye.X > max.X + Tuning.FieldMargin || eye.Z > max.Y + Tuning.FieldMargin);

    /// <summary>
    /// An aim's shot: the reticle at <paramref name="reticle"/> in the middle of the screen, from <paramref name="yaw"/> and
    /// <paramref name="pitch"/>, <see cref="CameraTuning.AimDistance"/> away, or as far as holds <paramref name="radius"/> round it.
    /// </summary>
    public Shot Aimed(Vector3 reticle, float radius, float yaw, float pitch)
    {
        var t = Tuning;
        var around = ShotFraming.DistanceToHold([new ShotSubject(reticle, radius)], reticle, yaw, pitch, t.Lens);
        return new Shot(reticle, yaw, pitch, MathF.Max(t.AimDistance, around));
    }

    /// <summary>
    /// An area's shot as it's placed: from <paramref name="yaw"/> and <paramref name="pitch"/>, its centre in the middle of the screen, as
    /// near as holds every point of its <paramref name="ring"/>, the nearest coming down to <see cref="CameraTuning.AreaFloor"/> of the
    /// half-height (the conversation box's top), but no nearer than <see cref="CameraTuning.MinDistance"/>.
    /// </summary>
    public Shot Placed(Vector3 centre, IReadOnlyList<ShotSubject> ring, float yaw, float pitch) =>
        new(centre, yaw, pitch, MathF.Max(Tuning.MinDistance, ShotFraming.DistanceToHold(ring, centre, yaw, pitch, Tuning.Lens with { Floor = Tuning.AreaFloor })));

    /// <summary>Whether an eye is below the ground, or less than half the clearance above it.</summary>
    public bool UnderGround(Vector3 eye) =>
        Sight.GroundAt(eye.X, eye.Z, eye.Y + 60) is { } ground && eye.Y < ground + Tuning.FloorClearance * 0.5f;

    internal static float Rad(float degrees) => degrees * MathF.PI / 180;
}
