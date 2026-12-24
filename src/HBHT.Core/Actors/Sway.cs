using System.Numerics;

namespace HBHT.Core.Actors;

/// <summary>
/// How something that hangs from a hand sways as the hand goes about (<c>ItemRecord.Hangs</c>), stepped a tick at a time: a weight on a cord, which lags as the hand starts and swings on as it stops. It's only drawn, so
/// nothing in the game goes by it.
/// </summary>
public sealed class Sway
{
    // A cord of half a unit, whose swing dies away in two or three. An arm drawn walking throws its hand about as nobody's who carried something would, so a fifth of the swing is shown, and never more than 12 degrees.
    private const float Cord = 0.5f, Pull = 9.8f / Cord / (60 * 60), Drag = 2.6f / 60, Shown = 0.2f, Most = 12 * MathF.PI / 180;

    /// <summary>How far a hand goes in a tick when it's been put somewhere else, rather than moved there.</summary>
    private const float Jump = 0.5f;

    private Vector2? _hand;
    private Vector2 _off, _speed, _moved;

    /// <summary>The turn from hanging straight down, with the hand at <paramref name="hand"/> a tick after the last.</summary>
    public Quaternion Step(Vector3 hand)
    {
        var now = new Vector2(hand.X, hand.Z);
        var move = _hand is { } last ? now - last : Vector2.Zero;
        if (_hand is null || move.Length() > Jump)
            (_off, _speed, move, _moved) = (Vector2.Zero, Vector2.Zero, Vector2.Zero, Vector2.Zero);
        _hand = now;
        _speed += -(move - _moved) - _off * Pull - _speed * Drag;
        _off += _speed;
        _moved = move;
        var far = _off.Length();
        if (far < 1e-5f)
            return Quaternion.Identity;
        // Its foot goes the way it lags, about the level axis across that.
        var way = _off / far;
        return Quaternion.CreateFromAxisAngle(new Vector3(-way.Y, 0, way.X), MathF.Min(Most, far / Cord * Shown));
    }
}
