using System.Numerics;
using HBHT.Core.Audio;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>Something that one of a composed shot's cast is heard to do.</summary>
/// <param name="Tick">The tick it's heard from.</param>
/// <param name="At">Where they are then, in the map set, which it doesn't follow them from.</param>
/// <param name="Loudness">How loud it is beside what else is heard of anyone.</param>
/// <param name="IsStep">Whether it's a step, rather than their voice or what they hold.</param>
internal readonly record struct ShotActorSound(int Tick, RecordId Sound, Vector3 At, float Loudness, bool IsStep);

// What they're heard to do (docs/systems/cinematics.md#what-a-composed-shot-is-heard-to-do): the keys that trek and battles play by as someone's animation passes them (AudioKeys), each time it's moved on.
public sealed partial class ShotActor
{
    // The surfaces that steps are told apart on; those under are walls and what's under nobody's feet, which leave the last.
    private const int LeastSurface = 3;

    private readonly List<ShotActorSound> _sounds = [];
    private BodySounds? _voice;
    private FootstepsRecord? _steps;
    private Func<Vector3, int>? _surface;
    // When any ground has a step heard, so that what's underfoot is only asked for then.
    private IReadOnlyList<SoundKey> _treads = [];
    private Lcg? _picks;
    private int _latched, _under;

    private void Hear(PluginSet plugins, BodySounds? sounds, Func<Vector3, int> surface)
    {
        if (sounds is null || Member.Silent)
            return;
        (_voice, _surface) = (sounds, surface);
        // Of their own, so that whether they're heard changes nothing of what they do.
        _picks = new Lcg(Seed ^ 0x5bd1e995);
        if (_onFoot && sounds.Footsteps is { } id && plugins.TryGet<FootstepsRecord>(id) is { } steps)
            (_steps, _treads) = (steps, [.. steps.Surfaces.SelectMany(s => s.Keys).DistinctBy(k => (k.Request, k.At))]);
    }

    /// <summary>What they're heard to do from their first tick to another, in order.</summary>
    internal IReadOnlyList<ShotActorSound> SoundsTo(int tick)
    {
        At(tick);
        return _sounds;
    }

    /// <summary>What their animation has come to is heard, having been asked for something (<c>AudioKeys.ProcessPlayer</c>).</summary>
    private void Sound(int request)
    {
        if (_voice is not { } voice)
            return;
        var (frame, length) = (_motion!.Frame, _motion.StateLength);
        if (frame == 1)
            _latched = request;
        if (_steps is { } steps && _treads.Any(k => AudioKeys.Steps(k, _latched, frame, length, _motion)))
        {
            if (_surface!(_feet) is >= LeastSurface and var under)
                _under = under;
            foreach (var key in steps.Surfaces.ElementAtOrDefault(_under)?.Keys ?? [])
            {
                if (AudioKeys.Steps(key, _latched, frame, length, _motion))
                    Add(key.Sounds, steps.Loudness, true);
            }
        }
        foreach (var key in voice.Keys)
        {
            if (!AudioKeys.Reached(key, _latched, frame, length))
                continue;
            // A key with none of its own is for what they hold, as they swing it.
            Add(key.Sounds.Count > 0 ? key.Sounds : WeaponAt(_now) ?? [], 1, false);
            break;
        }

        void Add(IReadOnlyList<RecordId> choices, float loudness, bool isStep)
        {
            if (choices.Count > 0)
                _sounds.Add(new ShotActorSound(_now, choices[(int)_picks!.Below((uint)choices.Count)], _feet, loudness, isStep));
        }
    }

    private IReadOnlyList<RecordId>? WeaponAt(int tick) =>
        (Member.Holds ?? []).Where(h => h.Tick <= tick).MaxBy(h => h.Tick)?.Item is { } item ? _plugins.TryGet<ItemRecord>(item)?.Weapon?.Sounds : null;
}
