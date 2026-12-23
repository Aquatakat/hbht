using System.Numerics;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cameras;

/// <summary>
/// A cut-scene's camera going round something (<see cref="ScriptOp.CameraGoRound"/>, docs/systems/scripts.md#going-round): the port's, as 1.0's moves go in a line between points. It starts from
/// wherever the camera is, keeps it aimed at the middle and goes with the middle as that moves.
/// </summary>
/// <param name="middle">Where what it goes round is now.</param>
/// <param name="ticks">How long the turn takes, or where it loops, how long each one does.</param>
/// <param name="distance">How far off across the ground it comes to be, or null for as far as it is.</param>
/// <param name="height">How far over the middle it comes to be, or null for as high as it is.</param>
/// <param name="steady">At a steady speed from the start, rather than easing in, and out where it ends.</param>
/// <param name="loops">It goes on until something takes the camera from it.</param>
public sealed class CameraRound(Func<Vector3> middle, float degrees, int ticks, float? distance, float? height, bool steady, bool loops)
{
    /// <summary>How long it takes to come up to speed where it doesn't end, and to turn its aim to the middle: a second.</summary>
    public const int EaseTicks = 60;

    /// <summary>The share of the way it goes to a middle that moves each tick, so that someone's step isn't the camera's.</summary>
    private const float Chase = 1f / 8;

    /// <summary>The nearest it is to the middle, across the ground, so that there's always a way round.</summary>
    private const float Nearest = 0.25f;

    private readonly int _ticks = Math.Max(1, ticks);
    private bool _begun;
    private int _tick;
    private Vector3 _middle, _aimOff;
    private float _from, _distance, _height;

    /// <summary>What it's going round, where the camera has it.</summary>
    public Vector3 Middle => _middle;

    /// <summary>Whether it still has the camera's place, which another move can take from it.</summary>
    public bool HasPlace { get; private set; } = true;

    /// <summary>Whether it still has the camera's aim.</summary>
    public bool HasAim { get; private set; } = true;

    /// <summary>Whether it ends by itself, and so can be waited for.</summary>
    public bool Ends => !loops;

    public bool IsOver => !HasPlace && !HasAim || !loops && _tick >= _ticks;

    /// <summary>Another move takes the camera's place or its aim. It goes on with what's left.</summary>
    public void GiveUp(bool place, bool aim)
    {
        HasPlace &= !place;
        HasAim &= !aim;
    }

    /// <summary>One tick, after the script's other moves, so that it starts from a cut that came with it.</summary>
    public void Step(FollowCamera camera)
    {
        var now = middle();
        if (_begun)
        {
            _middle += (now - _middle) * Chase;
        }
        else
        {
            _begun = true;
            _middle = now;
            var off = camera.Position - now;
            // From right over the middle it backs off the way it looks.
            var flat = new Vector2(off.X, off.Z) is var across && across.Length() >= Nearest ? across : -camera.LookXZ * Nearest;
            (_from, _distance, _height, _aimOff) = (MathF.Atan2(flat.Y, flat.X), flat.Length(), off.Y, camera.Aim - now);
        }
        _tick++;
        camera.Hold();
        if (HasPlace)
        {
            var there = Eased(Math.Min(1, (float)_tick / _ticks));
            var angle = _from + (float)(degrees * Math.PI / 180 * Turned());
            var far = _distance + (MathF.Max(distance ?? _distance, Nearest) - _distance) * there;
            // Towards +Z from +X, which is clockwise as seen from above.
            camera.Position = _middle + new Vector3(MathF.Cos(angle) * far, _height + ((height ?? _height) - _height) * there, MathF.Sin(angle) * far);
        }
        if (HasAim)
            camera.Aim = _middle + _aimOff * (1 - Eased(Math.Min(1, (float)_tick / (loops ? EaseTicks : Math.Min(EaseTicks, _ticks)))));
        camera.Orient();
    }

    /// <summary>How many times it has gone its degrees round.</summary>
    private double Turned()
    {
        if (!loops)
            return steady ? (double)_tick / _ticks : Eased((float)_tick / _ticks);
        // Its speed rises over the first second as a cosine does, and this is how far that has brought it.
        var gone = steady ? _tick : _tick < EaseTicks ? _tick / 2.0 - EaseTicks / (2 * Math.PI) * Math.Sin(Math.PI * _tick / EaseTicks) : _tick - EaseTicks / 2.0;
        return gone / _ticks;
    }

    private static float Eased(float share) => (1 - MathF.Cos(MathF.PI * share)) / 2;
}
