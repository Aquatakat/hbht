namespace HBHT.Plugins.Records;

/// <summary>
/// What a trap does as it goes off, a container's or a door's, and how a container's explosion is drawn (<c>aidyn:explosion/0</c>, the
/// only one; <c>Containers.Explode</c>, <c>0x8000ffe4</c> in 1.0): its particles' texture, the particle texture slot (2) the code names, looked up in the engine's
/// particle list (<c>partTextInds</c>). Its fires, burst and lights are the engine's (<c>HBHT.Core.Particles.Explosion</c>,
/// docs/systems/map-objects.md#containers).
/// </summary>
/// <param name="Texture">What its fires' flames and its burst's debris are drawn with, or null to draw none.</param>
/// <param name="Trap">How it hurts, and how dangerous the trap's menu says it is.</param>
public sealed record ExplosionRecord(RecordId Id, RecordId? Texture, SprungTrap Trap);

/// <summary>
/// How a trap hurts (<c>TrapMenu.Damage</c>, docs/systems/items.md#containers): each living member loses its level × a die from
/// Endurance, at least 1, and never their last point.
/// </summary>
/// <param name="Die">The die's sides: 4.</param>
/// <param name="ModerateFrom">The level from which the trap's menu calls it moderately dangerous, and slightly under it: 3.</param>
/// <param name="VeryFrom">The level from which it's very dangerous: 6.</param>
public sealed record SprungTrap(int Die, int ModerateFrom, int VeryFrom);
