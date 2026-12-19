namespace HBHT.Core.Cameras;

/// <summary>
/// What the Trek Camera and Combat Camera settings on the options' Enhancements page choose: the original's camera, or the port's
/// enhanced one. Enhanced films a battle with <see cref="Combat.BattleCamera"/>, trek with <see cref="EnhancedTrekCamera"/> and a
/// conversation with <see cref="DialogueCamera"/>.
/// </summary>
public enum CameraStyle
{
    /// <summary>The original's cameras, as 1.0 moves them.</summary>
    Original,

    /// <summary>
    /// A battle's camera directed: the original's shots with slower lead-ins and clear sight lines, the player's character framed with
    /// whom they point at, aiming zoomed out to its whole reach, and its acceleration capped (docs/systems/cameras.md).
    /// </summary>
    Enhanced,
}
