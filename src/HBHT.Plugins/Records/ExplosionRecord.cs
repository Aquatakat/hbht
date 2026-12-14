namespace HBHT.Plugins.Records;

/// <summary>
/// What a trap does as it goes off, a container's or a door's, and how a container's explosion is drawn (<c>aidyn:explosion/0</c>, the
/// only one; <c>Containers.Explode</c>, <c>0x8000ffe4</c> in 1.0): a fire where it stood, fires thrown out of it and a burst of debris,
/// each an emitter of the particle pool with its dynamic light (docs/systems/map-objects.md#containers). How the pool moves, bounces and
/// fades them, and how a light flickers by its kind, are the engine's.
/// </summary>
/// <param name="Texture">
/// What its fires' flames and its burst's debris are drawn with, or null to draw none: the particle texture slot (2) the code names, looked
/// up in the engine's particle list (<c>partTextInds</c>).
/// </param>
/// <param name="Trap">How it hurts, and how dangerous the trap's menu says it is.</param>
/// <param name="Fire">The fire that burns where it stood.</param>
/// <param name="Thrown">The fires thrown out of it.</param>
/// <param name="Flames">What every fire's flames are.</param>
/// <param name="Burst">The burst of debris.</param>
public sealed record ExplosionRecord(
    RecordId Id,
    [property: RefersTo(RecordTypes.Texture)] RecordId? Texture,
    SprungTrap Trap,
    ExplosionFire Fire,
    ThrownFires Thrown,
    ExplosionFlames Flames,
    ExplosionBurst Burst);

/// <summary>
/// How a trap hurts (<c>TrapMenu.Damage</c>, docs/systems/items.md#containers): each living member loses its level × a die from
/// Endurance, at least 1, and never their last point.
/// </summary>
/// <param name="Die">The die's sides: 4.</param>
/// <param name="ModerateFrom">The level from which the trap's menu calls it moderately dangerous, and slightly under it: 3.</param>
/// <param name="VeryFrom">The level from which it's very dangerous: 6.</param>
public sealed record SprungTrap(int Die, int ModerateFrom, int VeryFrom);

/// <summary>
/// The fire that burns where the container stood (<c>Explosion.Fire</c>, <c>0x800174f8</c>, given its life and growth by
/// <c>Containers.Explode</c>), and the light every fire has for as long as it burns, which follows a thrown one.
/// </summary>
/// <param name="Ticks">How long it burns: 600.</param>
/// <param name="Growth">How much its flames grow over their life: 1.</param>
/// <param name="Light">Every fire's light: drifting at random (speed 0.75) between a dark red and yellow, within 5.</param>
public sealed record ExplosionFire(int Ticks, float Growth, ExplosionLight Light);

/// <summary>
/// The fires thrown out of the one that stays (<c>Containers.Explode</c>'s loop; <c>Explosion.Fire</c>): each an emitter that moves itself,
/// leaving the container every way across the ground and up as the pool's sphere of every emitter, which the pool's one gravity pulls down
/// onto the ground.
/// </summary>
/// <param name="Count">How many: 3.</param>
/// <param name="Ticks">How long each burns: 60.</param>
/// <param name="Growth">How much its flames grow over their life: 0.35.</param>
/// <param name="Out">How fast it leaves across the ground, a tick: 0.036.</param>
/// <param name="Up">How fast it leaves upward, a tick: 0.12.</param>
public sealed record ThrownFires(int Count, int Ticks, float Growth, float Out, float Up);

/// <summary>
/// A fire's flames (<c>Explosion.Fire</c>'s arguments to <c>Explosion.MakeFire</c>, <c>0x8001732c</c>, and its spawn <c>Explosion.SpawnFlame</c>,
/// <c>0x80017138</c>): each born near the fire, rising, drifting and pulled up, growing by its fire's growth over its life and fading from
/// <paramref name="Color"/> to <paramref name="Fade"/>, with up to <paramref name="Warmth"/> of its own added over its life.
/// </summary>
/// <param name="Ticks">A flame's life: 120.</param>
/// <param name="PerFrame">How many are born a frame: 2 (an interval of −2).</param>
/// <param name="Scale">Its scale as it's born: 0.1.</param>
/// <param name="Spread">How far from the fire across the ground it's born, at most: 0.05.</param>
/// <param name="Rise">How far it rises over its life, at most: 0.4.</param>
/// <param name="Drift">How fast it drifts across the ground, a tick, at most: 0.0025.</param>
/// <param name="Lift">What pulls it up, a tick²: 6 × 10⁻⁵.</param>
/// <param name="Color">Its colour as it's born: yellow.</param>
/// <param name="Fade">The colour it fades to over its life: a clear dark red.</param>
/// <param name="Warmth">The most of each channel it adds over its life, drawn for each flame: 0.2 of red and 0.1 of green.</param>
public sealed record ExplosionFlames(
    int Ticks,
    int PerFrame,
    float Scale,
    float Spread,
    float Rise,
    float Drift,
    float Lift,
    FloatColor Color,
    FloatColor Fade,
    FloatColor Warmth);

/// <summary>
/// The burst (<c>Explosion.Burst</c>, <c>0x80016c00</c>, given its numbers by <c>Containers.Explode</c>): particles flung from the
/// container every way at once, falling and bouncing off its height and fading to nothing over their life less one, then its light.
/// </summary>
/// <param name="Count">How many: 75.</param>
/// <param name="Ticks">Their life: 420.</param>
/// <param name="Scale">Their scale: 0.25.</param>
/// <param name="Slowest">The slowest they leave, a tick: 0.04.</param>
/// <param name="Fastest">The fastest: 0.06.</param>
/// <param name="Gravity">What pulls them down, a tick²: 6/7000.</param>
/// <param name="Color">Their colour: a grey.</param>
/// <param name="Light">Its light: orange fading to nothing (alternate, speed 4), within 10.</param>
/// <param name="LightTicks">How long its light lasts: 120.</param>
public sealed record ExplosionBurst(
    int Count,
    int Ticks,
    float Scale,
    float Slowest,
    float Fastest,
    float Gravity,
    FloatColor Color,
    ExplosionLight Light,
    int LightTicks);

/// <summary>A dynamic light an explosion adds (<c>AllocDynamicLight</c>, <c>0x8004db1c</c>), which lights bodies and actors as a light map object does.</summary>
/// <param name="Radius">How far it reaches.</param>
/// <param name="Kind">How it changes between its colours (<see cref="LightKind"/>).</param>
/// <param name="Period">How long it takes to change, in ticks, by its kind (<see cref="LightObject.Period"/>).</param>
/// <param name="From">One colour.</param>
/// <param name="To">The other.</param>
public sealed record ExplosionLight(float Radius, LightKind Kind, int Period, Rgba From, Rgba To);
