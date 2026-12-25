using System.Numerics;
using HBHT.Core.Audio;
using HBHT.Core.MapObjects;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>What sort of sound something heard in a cinematic is.</summary>
public enum CinematicSoundOf
{
    /// <summary>One that its author put in: <see cref="CinematicSoundId.At"/> is its place in the shot's list.</summary>
    Own,

    /// <summary>One that a composed shot is heard to make once.</summary>
    Shot,
    Rain,
    Place,
}

/// <summary>Which sound it is, by which it's known from one tick to the next. Rain and what a place is heard to do are of no one shot, so they go on over a cut between two that have them.</summary>
public readonly record struct CinematicSoundId(CinematicSoundOf Of, int Shot = -1, int At = 0, int Time = 0, ShotHeardOf? Heard = null, ChunkKey? In = null);

/// <summary>A sound that's heard on a tick of a cinematic.</summary>
/// <param name="Into">How many ticks of it have been.</param>
/// <param name="Loops">Whether it begins again when it's over.</param>
/// <param name="Loudness">From 0 to 1, before the player's volume.</param>
/// <param name="Pan">From −1 at the left to 1 at the right.</param>
public readonly record struct CinematicHeard(CinematicSoundId Id, RecordId Sound, int Into, bool Loops, float Loudness, float Pan)
{
    /// <summary>For one that loops, how many ticks it has gone on for in all, which is what tells where one is that goes round only a part of itself.</summary>
    public int Since { get; init; } = Into;
}

/// <summary>A sound that an author put in, on the clock.</summary>
/// <param name="End">The tick it's over on, which is no later than the cinematic's.</param>
/// <param name="Natural">How long it plays by itself, or null where there's no such sound.</param>
/// <param name="Fault"><see cref="CinematicFault.Never"/> where it's set to begin once its shot is over, and <see cref="CinematicFault.Cut"/> where the cinematic is over first.</param>
public readonly record struct CinematicSpot(int Shot, int At, int First, int End, int? Natural, CinematicFault Fault);

/// <summary>
/// What's heard on any tick of a cinematic beside its music (docs/systems/cinematics.md#sounds): what its author put in, and what its composed shots are heard to do. It's worked out from the tick alone, so any tick is the same whichever
/// way it's come to. <see cref="CinematicSoundMixer"/> has it sound.
/// </summary>
public sealed class CinematicSounds
{
    /// <summary>The longest that something heard once of a shot is followed for.</summary>
    private const int Longest = 900;

    // How many rains there may be over one another, each from another part of the loop, for one that's harder than the game's hardest.
    private const int MostRains = (int)ShotWeatherKey.Hardest, RainsApart = 251;

    // The least that a sound which is cut short dies away over, so that it doesn't click.
    private const int Softens = 2;

    private readonly CinematicTimeline _timeline;
    private readonly Func<RecordId, int?> _lengthOf;
    private readonly RecordId? _rain;
    private readonly int _over;
    private readonly IReadOnlyList<CinematicSpot> _spots;
    private readonly Dictionary<int, List<ShotHeard>> _heard = [];
    private readonly Dictionary<(int, int), (float, float)?> _from = [];
    private readonly Dictionary<(ChunkKey, int), Waits> _waits = [];

    /// <param name="lengthOf">How many ticks a sound plays for once through, or null for none there is (<see cref="LengthsOf"/>).</param>
    public CinematicSounds(PluginSet plugins, CinematicTimeline timeline, Func<RecordId, int?> lengthOf)
    {
        (_timeline, _lengthOf) = (timeline, lengthOf);
        _rain = plugins.All<SoundsRecord>(RecordTypes.Sounds).FirstOrDefault()?.Rain;
        _over = OverAt(timeline);
        _spots = SpotsOf(timeline, lengthOf);
        // What a storm needs is read now, rather than as it breaks.
        if (timeline.Cinematic.Shots.Select(s => s.Shot).OfType<RecordId>().Any(s => plugins.TryGet<ShotRecord>(s) is { } shot && (shot.Weather is not null || shot.Place.Weather is not null)))
        {
            foreach (var sound in plugins.All<SoundsRecord>(RecordTypes.Sounds).SelectMany(s => s.Thunder.Select(t => t.Sound).Prepend(s.Rain)))
                _ = lengthOf(sound);
        }
    }

    /// <summary>Whether anything may be heard in a cinematic beside its music. The game's own have nothing.</summary>
    public static bool HasAny(CinematicRecord cinematic) => cinematic.Shots.Any(s => s.Shot is not null || s.Sounds is { Count: > 0 });

    /// <summary>How long a set's sounds play for, in ticks, each worked out once.</summary>
    public static Func<RecordId, int?> LengthsOf(SoundBank bank)
    {
        var known = new Dictionary<RecordId, int?>();
        return id =>
        {
            if (!known.TryGetValue(id, out var ticks))
                known[id] = ticks = bank.Get(id) is { } sequence ? AudioEngine.StopsAfter(sequence) * Cadence.TicksPerSecond / 1000 + 1 : null;
            return ticks;
        };
    }

    // The last shot's last picture is the last that anything's heard over, as its music is.
    private static int OverAt(CinematicTimeline timeline)
    {
        var over = timeline.Length;
        while (over > 0 && !timeline.Moments[over - 1].Drew)
            over--;
        return over;
    }

    /// <summary>Every sound that was put in a cinematic's shots, in order.</summary>
    public static IReadOnlyList<CinematicSpot> SpotsOf(CinematicTimeline timeline, Func<RecordId, int?> lengthOf)
    {
        var over = OverAt(timeline);
        return [.. timeline.Cinematic.Shots.SelectMany((s, shot) => (s.Sounds ?? []).Select((sound, at) =>
        {
            var (first, natural) = (timeline.TickAt(shot, sound.Start), lengthOf(sound.Sound));
            var end = (int)Math.Min(int.MaxValue / 2, (long)first + Math.Max(1, sound.Length ?? natural ?? 1));
            var isNever = sound.Start > timeline.Shots[shot].Drawn || first >= over;
            return new CinematicSpot(shot, at, first, isNever ? end : Math.Min(end, over), natural, isNever ? CinematicFault.Never : end > over ? CinematicFault.Cut : CinematicFault.None);
        }))];
    }

    /// <summary>What's heard on a tick.</summary>
    /// <param name="playOf">A composed shot as it's played, by its place among the cinematic's, or null for one that isn't made, or has been let go of: what's still heard of that is what there was when it was last asked for.</param>
    public IReadOnlyList<CinematicHeard> At(int tick, Func<int, ShotPlay?> playOf)
    {
        if (tick < 0 || tick >= _over || _timeline.At(tick) is not { Shot: >= 0 } now)
            return [];
        var all = new List<CinematicHeard>();
        var rains = new float[MostRains];
        var places = new Dictionary<CinematicSoundId, CinematicHeard>();
        var on = now.Leaving is { } leaving ? new[] { (now.Shot, now.Time, Seen: 1 - leaving.Seen), (leaving.Shot, leaving.Time, leaving.Seen) } : [(now.Shot, now.Time, 1 - now.GameSeen)];
        foreach (var (shot, time, seen) in on)
        {
            if (playOf(shot) is not { } play)
                continue;
            // A louder one of two that are one is as loud as both: they're put together by their power, which is as the fourth of what a volume is.
            var hard = play.Sounds.RainAt(time - 1);
            for (var i = 0; i < MostRains; i++)
                rains[i] += seen * (i == 0 ? Fourth(Math.Min(1, hard * RainFills)) : Math.Clamp(hard - i, 0, 1));
            foreach (var one in play.Sounds.PlaceAt(time - 1))
            {
                var id = new CinematicSoundId(CinematicSoundOf.Place, At: one.Index, In: one.In);
                if (HeardOfPlace(id, one, tick) is not { } its)
                    continue;
                var power = seen * Fourth(one.Loudness);
                places[id] = places.TryGetValue(id, out var was) ? was with { Loudness = Root(Fourth(was.Loudness) + power), Pan = float.Lerp(was.Pan, one.Pan, seen) } : its with { Loudness = Root(power) };
            }
        }
        if (_rain is { } rain)
        {
            for (var i = 0; i < MostRains; i++)
                Add(new CinematicHeard(new CinematicSoundId(CinematicSoundOf.Rain, At: i), rain, Round(rain, tick + i * RainsApart), true, Root(rains[i]), 0) { Since = tick + i * RainsApart });
        }
        foreach (var one in places.Values)
            Add(one);
        for (var shot = 0; shot < _timeline.Shots.Count; shot++)
        {
            var span = _timeline.Shots[shot];
            if (_timeline.Cinematic.Shots[shot].Shot is null || span.First > tick || span.End + Longest < tick)
                continue;
            // What it makes itself is heard as far as it's seen. Cut away from, it's still heard to its end, and dissolved from, it's gone.
            var share = on.Where(o => o.Shot == shot).Select(o => (float?)o.Seen).FirstOrDefault() ?? (shot + 1 < _timeline.Shots.Count && _timeline.Shots[shot + 1].Dissolve > 0 ? 0 : 1);
            if (playOf(shot) is { } play)
                _heard[shot] = [.. play.Sounds.Once(tick - span.First + 1, span.Drawn).Where(o => o.Loudness > 0 && tick - span.First - o.Tick < Longest)];
            foreach (var one in share > 0 ? _heard.GetValueOrDefault(shot) ?? [] : [])
            {
                var into = tick - (span.First + one.Tick - 1);
                if (into >= 0 && into < one.Until - one.Tick && into < _lengthOf(one.Sound))
                    Add(new CinematicHeard(new CinematicSoundId(CinematicSoundOf.Shot, shot, one.Which, one.Time, one.Of), one.Sound, into, false, one.Loudness * Root(share), one.Pan));
            }
        }
        foreach (var spot in _spots)
        {
            if (spot.Fault == CinematicFault.Never || spot.Natural is not { } natural || tick < spot.First || tick >= spot.End)
                continue;
            var its = _timeline.Cinematic.Shots[spot.Shot].Sounds![spot.At];
            if (FromOf(spot, its, tick, playOf) is var (loudness, pan))
                Add(new CinematicHeard(new CinematicSoundId(CinematicSoundOf.Own, spot.Shot, spot.At), its.Sound, (tick - spot.First) % natural, its.Length > natural, LevelOf(its, tick - spot.First, natural) * loudness, pan) { Since = tick - spot.First });
        }
        return all;

        void Add(CinematicHeard one)
        {
            // Quieter than the least there is.
            if (one.Loudness >= 1 / 255f)
                all.Add(one);
        }
    }

    // How far into it one is that goes round and round, so that there's no more to be gone through than once.
    private int Round(RecordId sound, int ticks) => _lengthOf(sound) is { } length ? ticks % length : 0;

    // The game's rain is as loud as it gets from two thirds of its hardest on (Weather.RainLoopLevel).
    private const float RainFills = 1.5f;

    private static float Fourth(float v) => v * v * v * v;

    private static float Root(float power) => MathF.Sqrt(MathF.Sqrt(power));

    /// <summary>How loud a sound is when so much of it has been, by its volume and how it comes in and dies away.</summary>
    /// <param name="natural">How many ticks it plays for by itself.</param>
    public static float LevelOf(CinematicSound sound, int into, int natural)
    {
        var length = Math.Max(1, sound.Length ?? natural);
        var level = Math.Clamp(sound.Volume ?? 1, 0, 1);
        if (into < sound.FadeIn)
            level *= (into + 1f) / (sound.FadeIn + 1);
        // One that's over by itself has died away as it was made to.
        var dies = sound.Length is { } its && its != natural ? Math.Max(Softens, sound.FadeOut) : sound.FadeOut;
        if (length - into <= dies)
            level *= (length - into) / (dies + 1f);
        return level;
    }

    /// <summary>How loud one is by where it's put, and how far to the side; or null while whoever it's on isn't there.</summary>
    private (float Loudness, float Pan)? FromOf(CinematicSpot spot, CinematicSound its, int tick, Func<int, ShotPlay?> playOf)
    {
        if (its is { On: null, Position: null } || _timeline.Cinematic.Shots[spot.Shot].Shot is null)
            return (1, 0);
        var key = (spot.Shot, spot.At);
        // Once its shot is over it stays as it was heard last.
        if (playOf(spot.Shot) is { } play)
            _from[key] = PlaceOf(play, its, _timeline.PosedAt(spot.Shot, tick) is { } time ? time - 1 : _timeline.Shots[spot.Shot].Drawn) is { } at ? ShotSounds.From(at.View, at.At) : null;
        return _from.TryGetValue(key, out var from) ? from : (1, 0);
    }

    private static (ShotView View, Vector3 At)? PlaceOf(ShotPlay play, CinematicSound its, int tick)
    {
        var place = its.Position ?? Vector3.Zero;
        if (its.On is not { } who)
            return (play.ViewAt(tick), play.Stage.Origin + place);
        if (play.Cast.FirstOrDefault(a => a.Key == who) is not { IsThere: true } on)
            return null;
        var pose = on.At(tick);
        return (play.ViewAt(tick), pose.Feet + Vector3.Transform(place, Matrix4x4.CreateRotationY(MathF.Atan2(pose.Heading.X, pose.Heading.Y))));
    }

    /// <summary>When a place's sound that comes now and then does, on the cinematic's clock, so that it's the same whichever tick is gone to.</summary>
    private sealed class Waits(uint seed, int least, int most)
    {
        private readonly Lcg _rolls = new(seed);
        private readonly List<int> _starts = [];

        /// <summary>The last it began on by a tick, or null for none yet.</summary>
        public int? By(int tick)
        {
            // It isn't at the start that all of them begin.
            if (_starts.Count == 0)
                _starts.Add((int)_rolls.Below((uint)Wait()));
            while (_starts[^1] <= tick)
                _starts.Add(_starts[^1] + Wait());
            return _starts.FindLastIndex(s => s <= tick) is >= 0 and var at ? _starts[at] : null;
        }

        private int Wait() => Math.Max(1, _rolls.Range(Math.Min(least, most), Math.Max(least, most)));
    }

    private CinematicHeard? HeardOfPlace(CinematicSoundId id, ShotPlaceSound one, int tick)
    {
        if (!one.Its.Flags.HasFlag(SoundFlags.Repeat))
            return new CinematicHeard(id, one.Its.Sound, Round(one.Its.Sound, tick), true, one.Loudness, one.Pan) { Since = tick };
        if (!_waits.TryGetValue((one.In, one.Index), out var waits))
            _waits[(one.In, one.Index)] = waits = new Waits(ShotSounds.SeedOf($"{one.In} {one.Index}"), one.Its.MinWait, one.Its.MaxWait);
        return waits.By(tick) is { } from && tick - from < _lengthOf(one.Its.Sound) ? new CinematicHeard(id with { Time = from }, one.Its.Sound, tick - from, false, one.Loudness, one.Pan) : null;
    }
}

/// <summary>
/// Has a game's audio play what's heard on each tick of a cinematic (<see cref="CinematicSounds"/>): what comes on starts, as far in as it is, what's there still goes on at how loud it is by now, and what's gone stops. Nothing else that the
/// audio plays is touched.
/// </summary>
public sealed class CinematicSoundMixer(GameAudio audio)
{
    /// <summary>The most ticks that are taken as gone on by, and not gone straight to, so that what began among them is heard from its beginning.</summary>
    private const int Follows = 8;

    private readonly Dictionary<CinematicSoundId, SoundHandle> _playing = [];
    private int? _last;

    /// <summary>How many sounds are playing.</summary>
    public int Playing => _playing.Count;

    /// <summary>Whether one of them is.</summary>
    public bool IsPlaying(CinematicSoundId id) => _playing.ContainsKey(id);

    public void Hear(int tick, IReadOnlyList<CinematicHeard> now)
    {
        var since = _last is { } last && tick > last && tick - last <= Follows ? tick - last : 0;
        _last = tick;
        foreach (var gone in _playing.Keys.Except(now.Select(h => h.Id)).ToList())
        {
            audio.Stop(_playing[gone]);
            _playing.Remove(gone);
        }
        foreach (var one in now)
        {
            var (volume, pan) = (AudioLevels.Volume(one.Loudness, 1, audio.SoundVolume), AudioLevels.PanByte(one.Pan));
            if (_playing.TryGetValue(one.Id, out var handle))
                audio.Set(handle, volume, pan);
            else
                _playing[one.Id] = audio.StartMidway(one.Sound, volume, pan, !one.Loops && one.Into < since ? 0 : one.Loops && audio.IsRecording(one.Sound) ? one.Since : one.Into, one.Loops);
        }
    }

    /// <summary>Stops all of it.</summary>
    public void Stop()
    {
        foreach (var handle in _playing.Values)
            audio.Stop(handle);
        _playing.Clear();
        _last = null;
    }
}
