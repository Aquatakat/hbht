namespace HBHT.Core.Combat;

/// <summary>
/// Whose the battle camera is (docs/systems/cameras.md, "The mover"), which sets the turn's hold's caps: the player watching (no turn of theirs live: cinematic
/// motion), in control (their turn live: a still camera when they stand), or their hand on it (the original's shot as they turn it).
/// </summary>
public enum ViewMode
{
    Watch,
    Control,
    Hand,
}
