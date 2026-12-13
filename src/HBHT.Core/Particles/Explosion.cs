using System.Numerics;
using HBHT.Core.Lights;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Particles;

/// <summary>
/// A trapped container going off (<c>Containers.Explode</c>, <c>0x8000ffe4</c> in 1.0), by the explosion record
/// (<see cref="ExplosionRecord"/>): a fire that burns where it stood, smaller ones thrown out of it, and a burst of debris that
/// falls and bounces, each an emitter of the particle pool made by code, with its dynamic light. See
/// docs/systems/map-objects.md#containers.
/// </summary>
/// <remarks>
/// <para>
/// The fires (<c>Explosion.Fire</c>, <c>0x800174f8</c>, over <c>Explosion.MakeFire</c>, <c>0x8001732c</c>, and its spawn
/// <c>Explosion.SpawnFlame</c>, <c>0x80017138</c>) spawn their flames every frame, each fading from its colour to the fade as it
/// rises and grows; a thrown fire is an emitter that moves itself (<see cref="EmitterFlags.Moves"/>), the pool's sphere thrown up
/// and out that falls onto the ground, its flames and its light following it. The burst (<c>Explosion.Burst</c>,
/// <c>0x80016c00</c>) is particles flung every way at once, falling and bouncing off the container's height as they fade out.
/// </para>
/// <para>
/// What stays here is how: the sphere and its gravity, which are the pool's for every emitter that moves; each flame's rates as its
/// record's numbers over its life; the burst fading over its life less one; and the order of the emitters and their draws. An emitter
/// the pool has no room for comes without its light, as in the original. Without a pool the lights come alone
/// (<see cref="DynamicLights.Explosion"/>). The draws are the pool's stream's, the port's own (ADR 0006).
/// </para>
/// </remarks>
public static class Explosion
{
    /// <summary>A thrown fire's sphere's radius and gravity, a tick² (<c>0x800d58e4</c>), the pool's one for every emitter that moves (<c>0x800a7b88</c>).</summary>
    public const float ThrownRadius = 0.25f, ThrownGravity = 0.006f;

    /// <summary>
    /// The explosion at <paramref name="at"/>, the container's place in the world: the fire, the thrown, then the burst, each with its
    /// light, in the pool if there is one.
    /// </summary>
    public static void Start(Vector3 at, DynamicLights lights, ParticleHead? particles, ExplosionRecord look)
    {
        if (particles is null)
        {
            lights.Explosion(at, look);
            return;
        }
        Fire(particles, lights, at, look.Fire.Growth, look.Fire.Ticks, thrown: null, look);
        for (var i = 0; i < look.Thrown.Count; i++)
            Fire(particles, lights, at, look.Thrown.Growth, look.Thrown.Ticks, look.Thrown, look);
        Burst(particles, lights, at, look);
    }

    /// <summary>
    /// A fire (<c>Explosion.Fire</c>, <c>0x800174f8</c>): an emitter of flames for <paramref name="ticks"/>, and its light for
    /// as long. A thrown one moves itself, from where the container stood.
    /// </summary>
    public static Emitter? Fire(ParticleHead head, DynamicLights lights, Vector3 at, float growth, int ticks, ThrownFires? thrown, ExplosionRecord look)
    {
        var flames = look.Flames;
        var fire = new Flames(flames);
        if (head.AllocEmitter(ticks, look.Texture, -flames.PerFrame, spawn: fire.Spawn) is not { } e)
            return null;
        e.Position = at;
        ref var h = ref head[e.Head];
        h.Flags |= ParticleFlags.AddVelocity;
        h.Vector = new Vector4(0, flames.Lift, 0, 1);
        // Every flame grows by the fire's growth over its life, and fades from its colour to the fade.
        var grow = head.AllocModifier(e, ticks);
        head[grow].Flags |= ParticleFlags.AddScale;
        var g = growth / flames.Ticks;
        head[grow].Vector = new Vector4(g, g, g, 0);
        var fade = head.AllocModifier(e, ticks);
        head[fade].Flags |= ParticleFlags.AddColor;
        head[fade].Vector = (Vector(flames.Color) - Vector(flames.Fade)) * (float)(-1.0 / flames.Ticks);
        if (thrown is not null)
        {
            e.Flags |= EmitterFlags.Moves;
            var away = ParticleHead.Direction2(head.Random, thrown.Out);
            e.Sphere = new CollisionSphere
            {
                Radius = ThrownRadius,
                Gravity = new Vector3(0, -ThrownGravity, 0),
                Position = at,
                Velocity = new Vector3(away.X, thrown.Up, away.Y),
            };
        }
        fire.Light = lights.FireLight(at, ticks, look.Fire.Light);
        fire.Lights = lights;
        return e;
    }

    /// <summary>
    /// The burst (<c>Explosion.Burst</c>, <c>0x80016c00</c>): particles flung from the container every way at once, falling and
    /// bouncing off its height and fading out over their life, then its light.
    /// </summary>
    public static Emitter? Burst(ParticleHead head, DynamicLights lights, Vector3 at, ExplosionRecord look)
    {
        var burst = look.Burst;
        if (head.AllocEmitter(burst.Ticks, look.Texture, 0) is not { } e)
            return null;
        e.Position = at;
        e.Floor = at.Y;
        e.Flags |= EmitterFlags.Bounces;
        ref var h = ref head[e.Head];
        h.Flags |= ParticleFlags.AddVelocity;
        h.Vector = new Vector4(0, -burst.Gravity, 0, 1);
        var fade = head.AllocModifier(e, burst.Ticks);
        head[fade].Flags |= ParticleFlags.AddColor;
        var color = Vector(burst.Color);
        // Over its life less one (Particles.InverseLife, 0x800a8e6c).
        head[fade].Vector = -color * (1f / (burst.Ticks - 1));
        for (var i = 0; i < burst.Count; i++)
        {
            var id = head.AllocParticle(e, burst.Ticks);
            ref var p = ref head[id];
            p.Scale = new Vector2(burst.Scale, burst.Scale);
            p.Position = at;
            p.Color = color;
            p.Velocity = head.Direction(head.FloatRange(burst.Slowest, burst.Fastest));
        }
        lights.BurstLight(at, burst);
        return e;
    }

    private static Vector4 Vector(FloatColor c) => new(c.R, c.G, c.B, c.A);

    /// <summary>A fire's flames, and its light, which follows a thrown fire while it's lit (the emitter's <c>+0x1C4</c>).</summary>
    private sealed class Flames(ExplosionFlames look)
    {
        private readonly Vector4 _color = Vector(look.Color), _warmth = Vector(look.Warmth);

        public PointLight? Light;
        public DynamicLights? Lights;

        /// <summary>A flame (<c>Explosion.SpawnFlame</c>, <c>0x80017138</c>).</summary>
        public void Spawn(ParticleHead head, Emitter e)
        {
            var id = head.AllocParticle(e, look.Ticks);
            ref var p = ref head[id];
            p.Scale = new Vector2(look.Scale, look.Scale);
            var from = e.Flags.HasFlag(EmitterFlags.Moves) && e.Sphere is { } sphere ? sphere.Position : e.Position;
            if (Light is not null)
            {
                if (Lights!.IsLit(Light))
                    Light.Position = from;
                else
                    Light = null;
            }
            var random = head.Random;
            var spread = ParticleHead.Direction2(random, random.Float(look.Spread));
            p.Position = from + new Vector3(spread.X, 0, spread.Y);
            var drift = ParticleHead.Direction2(random, random.Float(look.Drift));
            var rise = random.Float(look.Rise / look.Ticks);
            p.Velocity = new Vector3(drift.X, rise, drift.Y);
            p.Color = _color;
            p.Vector = new Vector4(random.Float(_warmth.X / look.Ticks), random.Float(_warmth.Y / look.Ticks),
                random.Float(_warmth.Z / look.Ticks), random.Float(_warmth.W / look.Ticks));
            p.Target = p.Id;
            p.Flags |= ParticleFlags.AddColor;
        }
    }
}
