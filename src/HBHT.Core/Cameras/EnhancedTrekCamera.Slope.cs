using System.Numerics;
using HBHT.Core.Physics;

namespace HBHT.Core.Cameras;

public sealed partial class EnhancedTrekCamera
{
    /// <summary>How open the way ahead of him is, 0 (a wall within <see cref="TrekCameraTuning.TiltNear"/>) to 1 (open to <see cref="TrekCameraTuning.TiltFar"/>), eased.</summary>
    private float _open = 1;
    private float _openRaw = 1;

    /// <summary>Where the slope's pitch and the look's tilt are easing to: his last steps' slope.</summary>
    private float _slopeGoal, _tiltGoal;

    /// <summary>The same, for the rig.</summary>
    public float Open => _open;

    /// <summary>
    /// The slope he's on moves the boom's pitch and the look's tilt, eased; standing, both keep to where his last steps put
    /// them (he's on the slope still), so stopping moves neither.
    /// Going up, the boom lowers a little (<see cref="TrekCameraTuning.SlopeShare"/>) and the look tilts up
    /// (<see cref="TrekCameraTuning.TiltShare"/>). Going down in the open, the boom lowers
    /// (<see cref="TrekCameraTuning.DescendShare"/>), the camera resting toward the slope behind him and looking out over
    /// it, never down at it: what he's going to is at the bottom and beyond. Going down
    /// where the way ahead is closed in (a stairwell), there's nothing beyond, and the look tilts down the stair instead.
    /// </summary>
    private void StepSlope(CollisionWorld world, Vector3 player)
    {
        var t = Tuning;
        if (_travel.Length() > t.MovingSpeed)
        {
            // The slope he's on, by how he climbs as he goes, with the ground ahead's where a probe finds it: on a winding
            // stair the point ahead of his travel is often off the stair, and the probe alone found nothing.
            var slope = MathF.Atan2(_climb, MathF.Max(_travel.Length(), 0.5f)) / Degrees.InRadians;
            var way = Vector2.Normalize(_travel);
            if (GroundSlope(world, player, way, t.SlopeAhead) is { } ahead && MathF.Abs(ahead - slope) < 25)
                slope = (slope + ahead) / 2;
            if (Ticks % 4 == 0)
            {
                var free = AheadFree(world, new Vector3(player.X, _headY, player.Z), way, t.TiltFar);
                _openRaw = Smooth((free - t.TiltNear) / MathF.Max(t.TiltFar - t.TiltNear, 1e-3f));
            }
            _open += (_openRaw - _open) * (1 - MathF.Exp(-Tick / 0.5f));
            float tilt, goal;
            if (slope >= 0)
            {
                goal = -MathF.Min(t.SlopeShare * slope, t.SlopeBound);
                tilt = MathF.Min(t.TiltShare * slope, t.TiltUp);
            }
            else
            {
                var down = -slope;
                // In the open the boom lowers, as far as the ground behind him (which rises) lets the camera rest over it;
                // closed in, it rises a little as it did and the look tilts down.
                var lower = -MathF.Min(t.DescendShare * down, t.DescendMost);
                if (_open > 0 && GroundPitch(world, player) is { } floor)
                    lower = MathF.Max(lower, MathF.Min(floor - _basePitch, t.SlopeBound));
                goal = Lerp(MathF.Min(t.SlopeShare * down, t.SlopeBound), lower, _open);
                tilt = -MathF.Min(t.TiltShare * down, t.TiltDown) * (1 - _open);
            }
            (_slopeGoal, _tiltGoal) = (goal, tilt * Conviction);
        }
        _tilt += (_tiltGoal - _tilt) * (1 - MathF.Exp(-Tick / MathF.Max(t.TiltEase, 1e-3f)));
        _slope += (_slopeGoal - _slope) * (1 - MathF.Exp(-Tick / t.SlopeEase));
    }

    /// <summary>
    /// The lowest pitch, in degrees, at which the camera at the boom's length behind him is still
    /// <see cref="TrekCameraTuning.GroundClear"/> over the ground there; null where there's no ground under it.
    /// </summary>
    private float? GroundPitch(CollisionWorld world, Vector3 player)
    {
        var t = Tuning;
        var reach = _length * MathF.Cos(_basePitch * Degrees.InRadians);
        var at = new Vector3(_pivot.X + MathF.Cos(_yaw) * reach, player.Y, _pivot.Z + MathF.Sin(_yaw) * reach);
        if (!SpherePhysics.SweepNearest(world, at + new Vector3(0, 5, 0), at - new Vector3(0, 3, 0), 0.05f, false, 0.5f, out var ground, out _))
            return null;
        return MathF.Atan2(ground.Y + t.GroundClear - _pivot.Y, MathF.Max(reach, 0.1f)) / Degrees.InRadians;
    }

    /// <summary>
    /// The ground's slope from under <paramref name="player"/> to <paramref name="ahead"/> along <paramref name="way"/>, in
    /// degrees, rising positive; null where either has no ground (facing at least half up) within reach.
    /// </summary>
    public static float? GroundSlope(CollisionWorld world, Vector3 player, Vector2 way, float ahead)
    {
        if (GroundAt(world, player) is not { } here)
            return null;
        var there = player + new Vector3(way.X, 0, way.Y) * ahead;
        if (GroundAt(world, there) is not { } far)
            return null;
        return MathF.Atan2(far - here, ahead) / Degrees.InRadians;
    }

    private static float? GroundAt(CollisionWorld world, Vector3 at) =>
        SpherePhysics.SweepNearest(world, at + new Vector3(0, 2, 0), at - new Vector3(0, 4, 0), 0.05f, false, 0.5f, out var point, out _)
            ? point.Y
            : null;
}
