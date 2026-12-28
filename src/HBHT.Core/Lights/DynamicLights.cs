using System.Numerics;
using HBHT.Plugins.Records;

namespace HBHT.Core.Lights;

/// <summary>
/// Lights the game adds for a while, which light bodies and actors as light map objects do (the original's manager at
/// 0x800d8900 in 1.0, <c>AllocDynamicLight</c> 0x8004db1c, <c>FreeDynamicLight</c> 0x8004dbe0,
/// <c>DynamicLights.Step</c> 0x8004dc74).
/// </summary>
/// <remarks>
/// <para>
/// There are 16 slots. A new light goes in the slot numbered by how many are lit, not in a free one: the original
/// keeps a list of the slots it frees but never reads it. So when a light goes out before one in a later slot, the
/// next new light takes that later slot's place while it's still lit. The port does as the original does.
/// </para>
/// <para>
/// In 1.0 only a trapped container's explosion adds any (<see cref="Explosion"/>): spells, torches and scripts add
/// none. Combat's spells will come through here too if they turn out to.
/// </para>
/// </remarks>
public sealed class DynamicLights
{
    public const int Slots = 16;

    private readonly PointLight?[] _lights = new PointLight?[Slots];
    private readonly int[] _life = new int[Slots];

    /// <summary>How many are lit, which is also the slot the next goes in.</summary>
    public int Count { get; private set; }

    /// <summary>The lights that are lit, in slot order.</summary>
    public IEnumerable<PointLight> Lit => _lights.OfType<PointLight>();

    /// <summary>
    /// Adds a light for <paramref name="ticks"/> ticks, or for good with 0, or does nothing when all 16 are lit
    /// (the original stops on an assert, "Out of Dynamic Lights").
    /// </summary>
    public PointLight? Add(int ticks, Vector3 position, float radius, LightKind kind, int period, Rgba from, Rgba to)
    {
        if (Count >= Slots)
            return null;
        var light = new PointLight(position, radius, kind, period, from, to);
        _lights[Count] = light;
        _life[Count] = ticks;
        Count++;
        return light;
    }

    /// <summary>Counts each light's life down by a frame's <paramref name="ticks"/>, and puts out those it ends.</summary>
    public void Step(int ticks)
    {
        for (var i = 0; i < Slots; i++)
        {
            if (_lights[i] is null || _life[i] <= 0)
                continue;
            _life[i] -= ticks;
            if (_life[i] <= 0)
            {
                _lights[i] = null;
                Count--;
            }
        }
    }

    /// <summary>Whether a light is still lit in its slot: its life hasn't run out, and no new light has taken its place.</summary>
    public bool IsLit(PointLight light) => Array.IndexOf(_lights, light) >= 0;

    public void Clear()
    {
        Array.Clear(_lights);
        Count = 0;
    }

    /// <summary>Has only these lit, as far as there's room, for as long as nothing else is asked for: a composed shot's, which says each tick what's lit.</summary>
    internal void Show(IEnumerable<PointLight> lights)
    {
        Clear();
        foreach (var light in lights.Take(Slots))
            (_lights[Count], _life[Count++]) = (light, 0);
    }

    /// <summary>
    /// A trapped container going off (<c>Containers.Explode</c>, 0x8000ffe4) where there are no particles to go with its
    /// lights, by its record: a light for the fire that stays and each thrown one, as long as each burns (<see cref="FireLight"/>),
    /// then the burst's (<see cref="BurstLight"/>), all where the container is. With particles, <see cref="Particles.Explosion"/>
    /// adds the same lights, each with its emitter, and the flying fires' follow them.
    /// </summary>
    public void Explosion(Vector3 at, ExplosionRecord look)
    {
        FireLight(at, look.Fire.Ticks, look.Fire.Light);
        for (var i = 0; i < look.Thrown.Count; i++)
            FireLight(at, look.Thrown.Ticks, look.Fire.Light);
        BurstLight(at, look.Burst);
    }

    /// <summary>A fire's light (<c>Explosion.Fire</c>, 0x800174f8), for as long as it burns: in 1.0, drifting at random (speed 0.75) between dark red and yellow, within 5.</summary>
    public PointLight? FireLight(Vector3 at, int ticks, ExplosionLight light) =>
        Add(ticks, at, light.Radius, light.Kind, light.Period, light.From, light.To);

    /// <summary>A burst's light (<c>Explosion.Burst</c>, 0x80016c00): in 1.0, orange fading to nothing (alternate, speed 4) over 120 ticks, within 10.</summary>
    public PointLight? BurstLight(Vector3 at, ExplosionBurst burst) =>
        Add(burst.LightTicks, at, burst.Light.Radius, burst.Light.Kind, burst.Light.Period, burst.Light.From, burst.Light.To);
}
