using System.Numerics;

namespace HBHT.Core.Cinematics;

/// <summary>What the keys that fly a view are held for: each from −1 to 1.</summary>
/// <param name="Widen">The lens, to see more.</param>
/// <param name="Lean">To its right.</param>
public readonly record struct ShotFlying(float Right = 0, float Up = 0, float Ahead = 0, float TurnRight = 0, float TurnUp = 0, float Widen = 0, float Lean = 0, bool IsFast = false)
{
    public bool IsStill => this with { IsFast = false } == default;
}

/// <summary>
/// A composed shot's picture, let go of and flown (docs/systems/editor.md#setting-it-from-the-view): turned about what it looks at, moved and drawn nearer as the editor's other views are, and besides, turned where it
/// stands, with its lens and its lean. Until something's done to it, it's the view it was let go of at.
/// </summary>
public sealed class ShotFlight(ShotView from)
{
    /// <summary>The narrowest and the widest its lens goes by hand. A key may say more.</summary>
    public const float Narrowest = 5, Widest = 120;

    private const float Steepest = 1.55f, PerPixel = 0.01f, InPlace = 0.004f;

    private Vector3 _eye = from.Eye;
    private float _yaw = MathF.Atan2(from.Eye.X - from.Aim.X, from.Eye.Z - from.Aim.Z), _pitch = Math.Clamp(MathF.Asin(Vector3.Normalize(from.Aim - from.Eye).Y), -Steepest, Steepest);
    private float _far = Math.Max(0.05f, Vector3.Distance(from.Eye, from.Aim));
    private bool _isTurned;

    /// <summary>What it sees now.</summary>
    public ShotView View => !HasMoved ? from : new(_eye, _isTurned ? _eye + Way * _far : _eye + (from.Aim - from.Eye), Fov, Roll);

    /// <summary>How much it sees from top to bottom, in degrees.</summary>
    public float Fov { get; private set; } = from.Fov;

    /// <summary>How far it's leant over to its right, in degrees.</summary>
    public float Roll { get; private set; } = from.Roll;

    /// <summary>Whether it's anything but the view it was let go of at.</summary>
    public bool HasMoved => _isTurned || _eye != from.Eye || Fov != from.Fov || Roll != from.Roll;

    /// <summary>Which way it looks, one long.</summary>
    public Vector3 Way => new(-MathF.Sin(_yaw) * MathF.Cos(_pitch), MathF.Sin(_pitch), -MathF.Cos(_yaw) * MathF.Cos(_pitch));

    private Vector3 Right => new(MathF.Cos(_yaw), 0, -MathF.Sin(_yaw));

    private Vector3 Up => Vector3.Cross(Right, Way);

    /// <summary>Turns about what it looks at, by the mouse's pixels.</summary>
    public void Orbit(float x, float y)
    {
        var aim = _eye + Way * _far;
        Turn(x, y, PerPixel);
        _eye = aim - Way * _far;
    }

    /// <summary>Turns where it stands, by the mouse's pixels: the picture goes with the mouse.</summary>
    public void Look(float x, float y) => Turn(-x, -y, InPlace * Fov / ShotPlay.UsualFov);

    /// <summary>Turns where it stands, by degrees to the right and up.</summary>
    public void TurnBy(float right, float up)
    {
        const float Degree = MathF.PI / 180;
        _yaw -= right * Degree;
        _pitch = Math.Clamp(_pitch + up * Degree, -Steepest, Steepest);
        _isTurned = true;
    }

    private void Turn(float x, float y, float by)
    {
        (x, y) = Leant(x, y);
        _yaw -= x * by;
        _pitch = Math.Clamp(_pitch - y * by, -Steepest, Steepest);
        _isTurned = true;
    }

    /// <summary>The mouse's pixels as they'd be were the picture level.</summary>
    private (float X, float Y) Leant(float x, float y)
    {
        var (sin, cos) = MathF.SinCos(Roll * MathF.PI / 180);
        return (x * cos + -y * sin, x * sin + y * cos);
    }

    /// <summary>Slides across what it sees, by the mouse's pixels: the picture goes with the mouse.</summary>
    public void Pan(float x, float y)
    {
        (x, y) = Leant(x, y);
        _eye += (-Right * x + Up * y) * _far * 0.0015f;
    }

    /// <summary>Goes a part of the way to what's under the mouse, or away from it for less than nothing, without turning.</summary>
    /// <param name="ray">Which way the mouse points, one long.</param>
    /// <param name="hit">How far along that there's something, or null for nothing.</param>
    public void Dolly(Vector3 ray, float? hit, float part)
    {
        if (hit is not { } far)
        {
            _eye += ray * _far * part;
            _far = Math.Max(0.05f, _far * (1 - part));
            return;
        }
        var under = _eye + ray * far;
        _eye += (under - _eye) * part;
        _far = Math.Max(0.05f, Vector3.Dot(under - _eye, Way));
    }

    /// <summary>Flies for so many seconds: to its right, straight up, and ahead, each from −1 to 1.</summary>
    public void Fly(float right, float up, float ahead, bool isFast, float seconds)
    {
        var way = Right * right + Vector3.UnitY * up + Way * ahead;
        if (way.LengthSquared() > 1e-6f)
            _eye += Vector3.Normalize(way) * Math.Clamp(_far, 1.5f, 200) * (isFast ? 3 : 1) * seconds;
    }

    /// <summary>Turns where it stands to look at a place.</summary>
    public void LookAt(Vector3 at)
    {
        var way = at - _eye;
        if (way.LengthSquared() < 1e-6f)
            return;
        (_yaw, _pitch) = (MathF.Atan2(-way.X, -way.Z), Math.Clamp(MathF.Asin(way.Y / way.Length()), -Steepest, Steepest));
        (_far, _isTurned) = (way.Length(), true);
    }

    /// <summary>Does what's held on the keyboard for so many seconds.</summary>
    /// <returns>Whether anything was.</returns>
    public bool Step(ShotFlying held, float seconds)
    {
        if (held.IsStill)
            return false;
        // As fast as the lens has it seem.
        const float Turns = 60, Leans = 30, Widens = 6;
        var fast = held.IsFast ? 3 : 1;
        Fly(held.Right, held.Up, held.Ahead, held.IsFast, seconds);
        if (held.TurnRight != 0 || held.TurnUp != 0)
            TurnBy(held.TurnRight * Turns * fast * seconds * Fov / ShotPlay.UsualFov, held.TurnUp * Turns * fast * seconds * Fov / ShotPlay.UsualFov);
        if (held.Widen != 0)
            Widen(held.Widen * Widens * fast * seconds);
        if (held.Lean != 0)
            Lean(held.Lean * Leans * fast * seconds);
        return true;
    }

    /// <summary>Has the lens see more, or for less than nothing, less: a tenth for each.</summary>
    public void Widen(float by) => SetLens(Math.Clamp(Fov * MathF.Pow(1.1f, by), Math.Min(Fov, Narrowest), Math.Max(Fov, Widest)));

    public void SetLens(float degrees) => Fov = Math.Clamp(degrees, 1, 170);

    /// <summary>Leans it to its right, by degrees.</summary>
    public void Lean(float by) => SetLean(Roll + by);

    public void SetLean(float degrees) => Roll = Math.Clamp(degrees, -180, 180);
}
