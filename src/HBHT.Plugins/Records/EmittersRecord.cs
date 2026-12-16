using System.Numerics;

namespace HBHT.Plugins.Records;

/// <summary>
/// A scene's particle emitters (<c>aidyn:emitters/0xHHHH</c>, keyed by the scene's archive index), from the end of its
/// Borg5. An actor of the scene starts the ones for a request when it enters a state for that request.
/// </summary>
/// <param name="Emitters">The scene's emitters.</param>
public sealed record EmittersRecord(RecordId Id, IReadOnlyList<ParticleEmitter> Emitters)
{
    /// <summary>The ID of a scene's emitters, which share its namespace and key: <c>aidyn:emitters/0x2BCB</c> for <c>aidyn:scene/0x2BCB</c>.</summary>
    public static RecordId IdOf(RecordId scene) => RecordId.Parse($"{scene.Namespace}:{RecordTypes.Emitters}/{scene.Key}");
}

/// <summary>A <see cref="ParticleEmitter"/>'s flags (<c>Borg5PartFlag</c>).</summary>
[Flags]
public enum ParticleEmitterFlags
{
    None = 0,
    /// <summary>Particles bounce off height 0, keeping 60% of their speed, turned up.</summary>
    BounceAtZero = 0x1,
    /// <summary>The target jitter is exactly <see cref="ParticleEmitter.TargetJitter"/> long, rather than up to it.</summary>
    ExactTargetJitter = 0x4,
    /// <summary>The spawn jitter is exactly <see cref="ParticleEmitter.SpawnJitter"/> long, rather than up to it.</summary>
    ExactSpawnJitter = 0x8,
    /// <summary>Particles leave along the locator's normal, rather than <see cref="ParticleEmitter.Direction"/>.</summary>
    LocatorNormal = 0x10,
    /// <summary>An actor starts the emitter when it enters a state for <see cref="ParticleEmitter.Request"/>.</summary>
    ActorRequest = 0x20,
    /// <summary>The emitter itself moves from its locator away from the target, colliding with the map.</summary>
    Moves = 0x200,
    /// <summary><see cref="ParticleEmitter.Acceleration2Change"/> changes the second acceleration each tick.</summary>
    Acceleration2Changes = 0x400,
    /// <summary>A second acceleration, <see cref="ParticleEmitter.Acceleration2"/>, applies.</summary>
    Acceleration2 = 0x800,
    /// <summary><see cref="ParticleEmitter.AccelerationChange"/> changes the acceleration each tick.</summary>
    AccelerationChanges = 0x1000,
    /// <summary>Particles are aimed at the target locator as they spawn, to reach it as they die: a velocity added once.</summary>
    Target = 0x2000,
    /// <summary>Particles fade to <see cref="ParticleEmitter.FadeColor"/> as they die.</summary>
    Fade = 0x4000,
    /// <summary>Particles scale to <see cref="ParticleEmitter.EndScale"/> as they die.</summary>
    Scales = 0x8000,
}

/// <summary>
/// Where an emitter or its target sits: locator <see cref="Index"/> (0–7) of its own scene (<see cref="Scene"/> 0),
/// or of a scene attached to it at run time (1 or 2: a spell's caster and target, an attack's victim).
/// </summary>
/// <param name="Index">The locator's number, 0–7.</param>
/// <param name="Scene">Which scene: 0 its own, or 1 or 2 for one attached at run time.</param>
public readonly record struct ParticleLocator([property: KeepZero] int Index, [property: KeepZero] int Scene);

/// <summary>
/// A particle emitter (<c>Borg5_particle</c>, run by <c>particles.cpp</c>), its fields as the Borg5 holds them. Times are
/// in 60 Hz ticks and distances in scene units. Each <c>Vector4</c>'s W multiplies its XYZ.
/// </summary>
/// <param name="Locator">Where it sits.</param>
/// <param name="Target">Where its particles are aimed, with <see cref="ParticleEmitterFlags.Target"/>.</param>
/// <param name="Request">The Borg7 request that starts it, with <see cref="ParticleEmitterFlags.ActorRequest"/>.</param>
/// <param name="Flags">What the emitter does.</param>
/// <param name="Lifetime">How long it spawns for after its delay.</param>
/// <param name="ParticleLifetime">How long each particle lives.</param>
/// <param name="Delay">How long it waits before its burst.</param>
/// <param name="Interval">One particle every this many ticks, or −this many every tick if negative, or none if 0.</param>
/// <param name="Burst">How many it spawns at once after its delay.</param>
/// <param name="Texture">What its particles are drawn with: the engine's particle texture for the Borg5's slot.</param>
/// <param name="EmitterSpeed">How fast the emitter moves, with <see cref="ParticleEmitterFlags.Moves"/>.</param>
/// <param name="Position">Where it starts, before its locator places it.</param>
/// <param name="SpawnJitter">
/// How far from <paramref name="Position"/> a particle starts, up to this or exactly with <see
/// cref="ParticleEmitterFlags.ExactSpawnJitter"/>.
/// </param>
/// <param name="TargetPosition">
/// Where its particles are aimed, from the target locator's place, with <see cref="ParticleEmitterFlags.Target"/>.
/// </param>
/// <param name="TargetJitter">
/// How far off <paramref name="TargetPosition"/> a particle is aimed, up to this or exactly with <see
/// cref="ParticleEmitterFlags.ExactTargetJitter"/>.
/// </param>
/// <param name="VelocityJitter">A random velocity of this length added to each particle's.</param>
/// <param name="Acceleration">What it adds to each particle's velocity every tick, ×<paramref name="AccelerationScale"/>.</param>
/// <param name="AccelerationScale">What <paramref name="Acceleration"/> is multiplied by.</param>
/// <param name="AccelerationChange">
/// What the acceleration changes by each tick, with <see cref="ParticleEmitterFlags.AccelerationChanges"/>, ×<paramref
/// name="AccelerationChangeScale"/>.
/// </param>
/// <param name="AccelerationChangeScale">What <paramref name="AccelerationChange"/> is multiplied by.</param>
/// <param name="Acceleration2">
/// A second acceleration, with <see cref="ParticleEmitterFlags.Acceleration2"/>, ×<paramref name="Acceleration2Scale"/>.
/// </param>
/// <param name="Acceleration2Scale">What <paramref name="Acceleration2"/> is multiplied by.</param>
/// <param name="Acceleration2Change">
/// What the second acceleration changes by each tick, with <see cref="ParticleEmitterFlags.Acceleration2Changes"/>,
/// ×<paramref name="Acceleration2ChangeScale"/>.
/// </param>
/// <param name="Acceleration2ChangeScale">What <paramref name="Acceleration2Change"/> is multiplied by.</param>
/// <param name="Direction">The way particles leave, unless <see cref="ParticleEmitterFlags.LocatorNormal"/> gives it.</param>
/// <param name="Speed">How fast they leave along <paramref name="Direction"/>, per tick.</param>
/// <param name="MinScale">The least a particle starts at.</param>
/// <param name="MaxScale">The most a particle starts at.</param>
/// <param name="EndScale">What a particle scales to as it dies, with <see cref="ParticleEmitterFlags.Scales"/>.</param>
/// <param name="MinColor">The least each channel of a particle's colour starts at.</param>
/// <param name="MaxColor">The most each channel of a particle's colour starts at.</param>
/// <param name="FadeColor">What a particle fades to as it dies, with <see cref="ParticleEmitterFlags.Fade"/>.</param>
public sealed record ParticleEmitter(
    ParticleLocator Locator,
    ParticleLocator Target,
    [property: RefersTo(RecordTypes.Request)] RecordId? Request,
    ParticleEmitterFlags Flags,
    int Lifetime,
    int ParticleLifetime,
    int Delay,
    int Interval,
    int Burst,
    [property: RefersTo(RecordTypes.Texture)] RecordId? Texture,
    float EmitterSpeed,
    Vector3 Position,
    float SpawnJitter,
    Vector3 TargetPosition,
    float TargetJitter,
    float VelocityJitter,
    Vector3 Acceleration,
    float AccelerationScale,
    Vector3 AccelerationChange,
    float AccelerationChangeScale,
    Vector3 Acceleration2,
    float Acceleration2Scale,
    Vector3 Acceleration2Change,
    float Acceleration2ChangeScale,
    Vector3 Direction,
    float Speed,
    float MinScale,
    float MaxScale,
    float EndScale,
    Rgba MinColor,
    Rgba MaxColor,
    Rgba FadeColor);
