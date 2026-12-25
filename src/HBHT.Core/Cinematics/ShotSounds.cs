using System.Numerics;
using HBHT.Core.Audio;
using HBHT.Core.Calendar;
using HBHT.Core.MapObjects;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>What of a composed shot something is heard of.</summary>
public enum ShotHeardOf
{
    Thunder,
    Steps,
    Voice,
    Effect,
}

/// <summary>Something that's heard once of a composed shot, by itself.</summary>
/// <param name="Which">Which of its sort it is: the stroke, or the effect or the one of the cast by their place, with <paramref name="Time"/> how many they've had before it.</param>
/// <param name="Tick">The tick of the shot it begins on, and <paramref name="Until"/> the one it's stopped on if it isn't over.</param>
/// <param name="Loudness">From 0 to 1, as it's heard from the shot's camera, and <paramref name="Pan"/> from −1 at the left to 1.</param>
public readonly record struct ShotHeard(ShotHeardOf Of, int Which, int Time, int Tick, int Until, RecordId Sound, float Loudness, float Pan);

/// <summary>A sound that a shot's place has, on a tick of it.</summary>
/// <param name="In">The chunk that has it, and <paramref name="Index"/> which of its objects it is.</param>
public readonly record struct ShotPlaceSound(ChunkKey In, SoundObject Its, float Loudness, float Pan)
{
    public int Index => Its.Index;
}

/// <summary>
/// What a composed shot is heard to do by itself (docs/systems/cinematics.md#what-a-composed-shot-is-heard-to-do): its rain and thunder, its cast's steps, voices and weapons, its explosions and spells, and what its place has, each by the
/// tick, from where its camera is. What rolls in it does from numbers of the shot's own.
/// </summary>
public sealed class ShotSounds
{
    /// <summary>How near the camera something is as loud as it gets, about as far as trek's is from the player, and how much further off it's heard to be from.</summary>
    public const float Close = 5, Reach = AudioKeys.Hearing;

    /// <summary>How long after its lightning thunder is heard, where the shot doesn't say.</summary>
    public const int ThunderTicks = 45;

    /// <summary>How soon after another a stroke is only a flicker of it, with no thunder of its own.</summary>
    public const int Flicker = 60;

    // How much later thunder is for each part of its loudness that it has lost, and the least that it has.
    private const float ThunderFades = 600, ThunderLeast = 0.25f;

    // Two effects that begin as near together as this and sound the same are the one thing, as a spell's on whoever casts it and on whom.
    private const int Together = 30;

    private readonly ShotPlay _play;
    private readonly PluginSet _plugins;
    private readonly ShotSilence _silent;
    private readonly List<ShotHeard> _thunder = [];
    private readonly List<ShotHeard>[] _cast;
    private List<ShotHeard>? _effects;
    private List<(ChunkKey In, SoundObject Its, Vector3 At)>? _place;

    internal ShotSounds(ShotPlay play, PluginSet plugins)
    {
        (_play, _plugins, _silent) = (play, plugins, play.Shot.Silent ?? new ShotSilence());
        _cast = [.. play.Cast.Select(_ => new List<ShotHeard>())];
        if (_silent.Thunder || !HasSky)
            return;
        var claps = play.Stage.Game.Sounds?.Thunder ?? [];
        var (seed, last) = (SeedOf(play.Shot.Id.ToString()), int.MinValue / 2);
        foreach (var (stroke, i) in (play.Shot.Weather?.Lightning ?? []).OrderBy(s => s.Tick).Select((s, i) => (s, i)))
        {
            var isFlicker = stroke.Tick - last <= Flicker;
            last = stroke.Tick;
            if (claps.Count == 0 || isFlicker && stroke.Thunder is null)
                continue;
            var (after, clap) = (Math.Max(0, stroke.Thunder ?? ThunderTicks), claps[(int)((seed + (uint)i * 7) % (uint)claps.Count)]);
            _thunder.Add(new ShotHeard(ShotHeardOf.Thunder, i, 0, stroke.Tick + after, stroke.Tick + after + clap.Ticks, clap.Sound, Math.Max(ThunderLeast, 1 - after / ThunderFades), 0));
        }
    }

    private bool HasSky => _play.Stage.Zone?.Sky.Drawn == true;

    /// <summary>A number of something's own to roll from, by what it's called; string's own hash is another in each run of the program.</summary>
    internal static uint SeedOf(string of) => of.Aggregate(2166136261u, (hash, c) => (hash ^ c) * 16777619u);

    /// <summary>How loud something is and how far to the side, from where a camera is: all of it within <see cref="Close"/>, and nothing from as much further off as it reaches.</summary>
    /// <param name="sides">How far off it is wholly to the side that it's on: nearer than that it's more in the middle.</param>
    public static (float Loudness, float Pan) From(ShotView view, Vector3 at, float reach = Reach, float sides = Close)
    {
        var off = Vector3.Distance(at, view.Eye);
        var loudness = Math.Clamp(AudioLevels.Loudness(Math.Max(0, off - Close), reach), 0, 1);
        return (loudness, Math.Clamp(AudioLevels.Pan(at, view.Eye, view.Aim, 1 - Math.Min(1, off / sides)), -1, 1));
    }

    /// <summary>
    /// All that's heard once, from the shot's first picture to a tick, but for thunder, which is there from the first as it may come when the shot is over. What's heard as long ago as that is there too.
    /// </summary>
    /// <param name="last">The tick of the shot's last picture, after which nothing more is done in it.</param>
    public IEnumerable<ShotHeard> Once(int tick, int last)
    {
        tick = Math.Min(tick, last);
        foreach (var clap in _thunder)
            yield return clap;
        for (var who = 0; who < _cast.Length; who++)
        {
            Play(who, tick);
            foreach (var one in _cast[who])
            {
                if (one.Tick <= tick)
                    yield return one;
            }
        }
        foreach (var one in _effects ??= [.. OfEffects()])
        {
            if (one.Tick <= tick)
                yield return one;
        }
    }

    private void Play(int who, int tick)
    {
        var (sounds, heard) = (_play.Cast[who].SoundsTo(tick), _cast[who]);
        for (var i = heard.Count; i < sounds.Count; i++)
        {
            var one = sounds[i];
            // One that isn't heard has its place all the same, as the sounds are told apart by theirs.
            var isHeard = one.Tick >= 1 && !(one.IsStep ? _silent.Steps : _silent.Voices);
            var (loudness, pan) = isHeard ? From(_play.ViewAt(one.Tick), one.At) : default;
            heard.Add(new ShotHeard(one.IsStep ? ShotHeardOf.Steps : ShotHeardOf.Voice, who, i, one.Tick, int.MaxValue, one.Sound, loudness * one.Loudness, pan));
            // Each has two at once, as in the game: a third stops the first.
            if (i >= 2)
                heard[i - 2] = heard[i - 2] with { Until = one.Tick };
        }
    }

    private List<ShotHeard> OfEffects()
    {
        var all = new List<ShotHeard>();
        if (_silent.Effects)
            return all;
        foreach (var (burst, which) in _play.Particles.Effects.Select((b, i) => (b, i)))
        {
            if (!burst.IsThere || SoundOf(burst.Effect) is not { } sound)
                continue;
            foreach (var (begins, time) in burst.Begins.Select((b, i) => (b, i)))
            {
                if (begins < 1 || all.Exists(o => o.Sound == sound && o.Which != which && Math.Abs(o.Tick - begins) <= Together))
                    continue;
                var (loudness, pan) = From(_play.ViewAt(begins), burst.PlaceAt(begins).At);
                all.Add(new ShotHeard(ShotHeardOf.Effect, which, time, begins, int.MaxValue, sound, loudness, pan));
            }
        }
        return all;
    }

    /// <summary>What an effect is heard to do: an explosion's sound, but for the fire by itself, or that of the spell whose it is. Nothing else has any in the game.</summary>
    private RecordId? SoundOf(ShotEffect effect)
    {
        if (effect.Effect.Type == RecordTypes.Explosion)
            return effect.Part == ShotEffectPart.Fire || _play.Stage.Game.Sounds?.Explosions is not { Count: > 0 } bangs ? null : bangs[(int)(SeedOf(effect.Key) % (uint)bangs.Count)];
        return effect.Effect.Type != RecordTypes.Actor ? null
            : _plugins.All<SpellRecord>(RecordTypes.Spell).Where(s => s.Presentation is { Sound: not null } its && (its.Caster == effect.Effect || its.Target == effect.Effect)).OrderBy(s => s.Id.ToString(), StringComparer.Ordinal).FirstOrDefault()?.Presentation!.Sound;
    }

    /// <summary>How hard it's heard to rain on a tick, as <see cref="ShotAirNow.Hard"/> has it: 0 for none, and none where there's no sky, as nothing falls there.</summary>
    public float RainAt(int tick) => !_silent.Rain && HasSky && _play.Air.At(tick) is { Falls: Precipitation.Rain, Hard: var hard } ? hard : 0;

    /// <summary>What its place is heard to do on a tick: the sounds its map has there, as its hour and what it supposes have them, but for music, and for the few that play once as the player walks up.</summary>
    public IEnumerable<ShotPlaceSound> PlaceAt(int tick)
    {
        if (_silent.Place || _play.Stage.Zone is not { } zone)
            yield break;
        _place ??= [.. zone.Chunks.All.SelectMany(c => c.Map.Objects.OfType<SoundObject>()
            .Where(o => !o.Flags.HasFlag(SoundFlags.Music) && (o.Flags & (SoundFlags.Loop | SoundFlags.Repeat)) != 0 && MapObjectPresence.There(o, f => _play.Stage.Game.Flags.IsSet(f)))
            .Select(o => (c.Map.Key, o, c.Map.Origin + o.Position)))];
        if (_place.Count == 0)
            yield break;
        var view = _play.ViewAt(tick);
        foreach (var (key, its, at) in _place)
        {
            var (loudness, pan) = From(view, at, its.Radius, Math.Max(Close, its.Radius));
            // One that's as loud all over its reach goes quiet only at the edge of it.
            if (its.Flags.HasFlag(SoundFlags.NoFalloff))
                loudness = Math.Min(1, loudness * 10);
            if (loudness > 0)
                yield return new ShotPlaceSound(key, its, loudness * Math.Clamp(its.Volume, 0, 1), its.Flags.HasFlag(SoundFlags.NoPan) ? 0 : pan);
        }
    }
}
