namespace HBHT.Core.Movement;

/// <summary>How a body moves: the Movement setting (docs/systems/movement.md#modern-movement).</summary>
public enum MovementMode
{
    /// <summary>1.0's: moved and collided once a frame, bouncing and sliding as its sphere physics does.</summary>
    Original,

    /// <summary>The port's: a sphere that slides along walls and keeps to the ground, stepped every tick.</summary>
    Modern,
}
