using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>
/// What the battle camera (<see cref="BattleCamera"/>) was trying to do on its last tick, for the runtime's debug overlay to draw: whom it
/// tried to hold, the shot it moved toward and the one it showed, and who had the picture. It's only read; nothing in the camera depends
/// on it.
/// </summary>
public sealed class CameraIntent
{
    /// <summary>What it tried to hold in its shot, by weight.</summary>
    public List<ShotSubject> Subjects { get; } = [];

    /// <summary>The shot it moved toward, and the one it showed.</summary>
    public Shot Goal { get; set; }

    public Shot Shown { get; set; }

    /// <summary>What it's showing, in words (<see cref="BattleCamera.Kind"/>).</summary>
    public string Kind { get; set; } = "";

    /// <summary>The lens subjects are held within.</summary>
    public Lens Lens { get; set; }

    /// <summary>Whose turn it is.</summary>
    public Combatant? Turn { get; set; }

    /// <summary>The point the character is followed by on their turn's opening (<see cref="FollowPoint"/>).</summary>
    public Vector3? Follow { get; set; }

    /// <summary>The field.</summary>
    public (Vector2 Min, Vector2 Max)? Field { get; set; }

    /// <summary>What last took the picture (the driver's line, the aim's, the follow camera's), and how many ticks ago.</summary>
    public (string Why, int Ago)? Moved { get; set; }

    /// <summary>The move this tick, in words.</summary>
    public string? Move { get; set; }
}
