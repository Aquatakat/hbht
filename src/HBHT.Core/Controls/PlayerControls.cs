using System.Numerics;
using HBHT.Core.Trek;

namespace HBHT.Core.Controls;

/// <summary>
/// The player's controls as the runtime reads them in one tick, before they're combined into a <see cref="PlayerInput"/>
/// (<see cref="PlayerControls.Combine"/>). Each direction is as Godot gives it, each axis −1 to 1 with up negative.
/// </summary>
/// <param name="Own">Move's own sources: what moves him and never turns the camera.</param>
/// <param name="SharedKeys">The keyboard's sources Move and Camera share, which move him, or turn the camera under Camera Hold.</param>
/// <param name="SharedPad">The controller's sources Move and Camera share.</param>
/// <param name="Look">The keyboard's sources Camera takes alone.</param>
/// <param name="LookPad">The controller's sources Camera takes alone, which Invert Camera Y turns.</param>
/// <param name="CameraTurn">Camera Left and Right, −1 to 1.</param>
/// <param name="Drag">How far the captured mouse moved since the last tick, in pixels, down positive.</param>
/// <param name="Hold">Camera Hold held, as the N64's R.</param>
/// <param name="Walk">Walk held.</param>
/// <param name="Sneak">Sneak held.</param>
/// <param name="MouseSteers">Whether the mouse turns the camera this tick (mouse look, captured).</param>
/// <param name="Aiming">Whether a battle's thrown weapon or area spell is aiming its free cursor, which takes the mouse instead.</param>
public readonly record struct ControlReading(Vector2 Own, Vector2 SharedKeys, Vector2 SharedPad, Vector2 Look, Vector2 LookPad,
    float CameraTurn, Vector2 Drag, bool Hold, bool Walk, bool Sneak, bool MouseSteers, bool Aiming);

/// <summary>
/// What the controls mean (ADR 0026): the stick walks under 80% tilt and runs above, and R with the stick orbits the camera, holding
/// him still. On a PC, Walk holds the stick to half and Sneak sneaks, and the camera turns by the sources Camera takes alone, by Camera
/// Left and Right, and, while Camera Hold is held, by the sources Move and Camera share (instead of moving him) and the mouse; with the
/// mouse on Camera, the mouse always turns it, but for a thrown weapon's or an area spell's free cursor, which takes it instead.
/// </summary>
public static class PlayerControls
{
    /// <summary>Mouse drag in pixels to stick units at Mouse Sensitivity 1x: about 0.075° of orbit, and 0.005 of height, a pixel.</summary>
    public static readonly Vector2 DragToStick = new(0.05f, 0.1f);

    /// <summary>The mouse's movement in pixels to a free cursor's frames of the stick's step at Mouse Sensitivity 1x: 160 pixels a unit of the arena.</summary>
    public const float AimPerPixel = 1 / 128f;

    /// <summary>The controls read this tick as the player's input, by the settings' Invert Camera Y, Invert Mouse Y and Mouse Sensitivity.</summary>
    public static PlayerInput Combine(ControlReading read, Settings settings)
    {
        var shared = LimitLength(read.SharedKeys + read.SharedPad);
        // Invert Camera Y turns the controller's up and down on the camera, not his walking.
        var padY = settings.InvertCameraY ? new Vector2(1, -1) : Vector2.One;
        var move = read.Hold ? read.Own : LimitLength(read.Own + shared);
        var stick = new Vector2(move.X, -move.Y);
        if (read.Walk && stick.Length() > 0.5f)
            stick = Vector2.Normalize(stick) * 0.5f;

        var orbit = false;
        var orbitStick = Vector2.Zero;
        // What turns the camera while what moves him still does: Camera's own sources and its turning keys.
        var look = read.Look + read.LookPad * padY + new Vector2(read.CameraTurn, 0);
        if (look != Vector2.Zero)
        {
            orbit = true;
            orbitStick += new Vector2(look.X, -look.Y);
        }
        // Camera Hold, as the N64's R: what moves him and Camera shares steers instead.
        if (read.Hold)
        {
            orbit = true;
            var steer = LimitLength(read.SharedKeys + read.SharedPad * padY);
            orbitStick += new Vector2(steer.X, -steer.Y);
        }
        // A thrown weapon's or an area spell's free cursor takes the mouse instead of the camera, which the battle holds as it aims.
        var aim = Vector2.Zero;
        if (read.MouseSteers && read.Aiming)
        {
            aim = new Vector2(read.Drag.X, -read.Drag.Y) * AimPerPixel * settings.MouseSensitivity;
        }
        else if (read.MouseSteers)
        {
            orbit = true;
            var scale = DragToStick * settings.MouseSensitivity * (settings.InvertMouseY ? new Vector2(1, -1) : Vector2.One);
            orbitStick += new Vector2(read.Drag.X * scale.X, read.Drag.Y * scale.Y);
        }
        // He stands still only while what would move him steers, as with R; a source of Move's alone still walks him.
        var free = !(read.Hold && shared != Vector2.Zero) || read.Own != Vector2.Zero;
        return new PlayerInput(stick, read.Sneak, orbit, orbitStick, Free: free, Aim: aim, Held: read.Hold);
    }

    /// <summary>
    /// A vector no longer than <paramref name="length"/>, by Godot's own arithmetic (<c>Vector2.LimitLength</c>), so what the runtime
    /// combined with Godot's vectors comes out the same to the bit.
    /// </summary>
    public static Vector2 LimitLength(Vector2 v, float length = 1)
    {
        var l = MathF.Sqrt(v.X * v.X + v.Y * v.Y);
        if (l > 0 && length < l)
        {
            v = new Vector2(v.X / l, v.Y / l);
            v = new Vector2(v.X * length, v.Y * length);
        }
        return v;
    }
}
