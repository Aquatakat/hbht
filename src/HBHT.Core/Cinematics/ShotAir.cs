using System.Numerics;
using HBHT.Core.Calendar;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>A composed shot's weather on a tick of it.</summary>
/// <param name="Falls">What falls.</param>
/// <param name="Hard">How hard, from 0 for nothing; 1 is as hard as it ever does in the game, and over that as many times as much falls.</param>
/// <param name="RainSky">How much of the sky is the one it rains from, from 0 for none of it to 1.</param>
/// <param name="Fog">How thick the fog is, from 0 to 1.</param>
/// <param name="Wind">The wind, how far it goes in a tick, as the game's is.</param>
/// <param name="IsFlash">Whether lightning has struck.</param>
public readonly record struct ShotAirNow(Precipitation Falls, float Hard, float RainSky, float Fog, Vector3 Wind, bool IsFlash);

/// <summary>
/// A composed shot's weather, wind and lightning (docs/systems/cinematics.md#weather-wind-and-lightning): what they've come to on any tick, from the keys about it alone. The original's sets in and dies away by itself, at a rate of
/// its own; in a shot the time it takes is what the author has.
/// </summary>
public sealed class ShotAir
{
    /// <summary>How many ticks lightning lights things up for, a frame of the original's at 30 a second.</summary>
    public const int FlashTicks = Cadence.FrameTicks;

    // How far a gust takes the wind down and up from what it is, the most it turns it, in radians, and how many of them there are in a second.
    private const float Lull = 0.9f, Rise = 0.5f, Sway = 0.35f, GustSpeed = 0.35f;

    private readonly WeatherRecord _rules;
    private readonly Vector3 _usual;
    private readonly IReadOnlyList<ShotWeatherKey> _keys;
    private readonly List<(int Tick, ShotWeather Weather, bool IsCut)> _kinds = [];
    private readonly ShotTrack _hard, _sky, _fog, _wind, _way, _gusts;
    private readonly HashSet<int> _flashes = [];
    private readonly bool _isWindy;

    /// <param name="usual">The wind where nothing says: a new game's.</param>
    public ShotAir(WeatherRecord rules, Vector3 usual, ShotRecord shot)
    {
        (_rules, _usual) = (rules, usual);
        _keys = [.. (shot.Weather?.Path ?? []).OrderBy(k => k.Tick)];
        // What the shot begins with is there in its first picture, and goes on from that.
        var first = _keys.Count > 0 ? Math.Min(1, _keys[0].Tick - 1) : 1;
        var from = new ShotWeatherKey(first, shot.Place.Weather ?? ShotWeather.Clear, Wind: rules.WindMaxSpeed > 0 ? usual.Length() / rules.WindMaxSpeed : 0, WindToward: usual with { Y = 0 } is var way && way.Length() > 1e-6f ? way : Vector3.UnitZ, Gusts: 0);
        var all = _keys.Prepend(from).ToList();
        foreach (var key in all)
        {
            if (key.Weather is { } weather)
                _kinds.Add((key.Tick, weather, key.Cut));
        }
        var cuts = all.Where(k => k.Cut).Select(k => k.Tick).ToList();
        _hard = Track(k => k.Weather is { } its ? Falls(its) == Precipitation.None ? 0 : k.Hard ?? 1 : k.Hard);
        _sky = Track(k => k.Weather is { } its ? Falls(its) == Precipitation.None ? 0 : 1 : null);
        _fog = Track(k => k.Fog ?? (k.Weather is { } its ? UsualFog(its) : null));
        _wind = Track(k => k.Wind);
        _gusts = Track(k => k.Gusts);
        _way = Track(Turns());
        _isWindy = _keys.Any(k => k.Wind is not null || k.WindToward is not null || k.Gusts is not null);
        foreach (var stroke in shot.Weather?.Lightning ?? [])
        {
            for (var i = 0; i < FlashTicks; i++)
                _flashes.Add(stroke.Tick + i);
        }

        ShotTrack Track(Func<ShotWeatherKey, float?> of) =>
            new(all.Select(k => (Key: k, Value: of(k))).Where(k => k.Value is not null).Select(k => new TrackKey(k.Key.Tick, new Vector3(k.Value!.Value, 0, 0), k.Key.Cut)), cuts);

        // The ways it blows as angles, each the short way round from the last.
        Func<ShotWeatherKey, float?> Turns()
        {
            var ways = new Dictionary<ShotWeatherKey, float>(ReferenceEqualityComparer.Instance);
            float? last = null;
            foreach (var key in all)
            {
                if (key.WindToward is not { } way || new Vector2(way.X, way.Z).LengthSquared() < 1e-12f)
                    continue;
                var angle = MathF.Atan2(way.X, way.Z);
                if (last is { } was)
                    angle = was + MathF.IEEERemainder(angle - was, 2 * MathF.PI);
                ways[key] = angle;
                last = angle;
            }
            return k => ways.TryGetValue(k, out var angle) ? angle : null;
        }
    }

    /// <summary>What falls in a weather.</summary>
    public static Precipitation Falls(ShotWeather weather) => weather switch { ShotWeather.Rain => Precipitation.Rain, ShotWeather.Snow => Precipitation.Snow, _ => Precipitation.None };

    /// <summary>How thick the fog is in a weather where nothing says: the middle of what the game rolls.</summary>
    private float UsualFog(ShotWeather weather) => weather switch
    {
        ShotWeather.Clear => 0,
        ShotWeather.Fog => (_rules.Fog.Min + _rules.Fog.Max) / 2,
        _ => (_rules.FallFog.Min + _rules.FallFog.Max) / 2,
    };

    /// <summary>Whether anything falls on any tick.</summary>
    public bool EverFalls => _kinds.Exists(k => Falls(k.Weather) != Precipitation.None);

    /// <summary>The ticks on which the weather is all at once another, and so is what's in the air.</summary>
    public IEnumerable<int> Cuts => _keys.Where(k => k.Cut).Select(k => k.Tick);

    /// <summary>Whether the shot says anything of the wind.</summary>
    public bool IsWindy => _isWindy;

    public ShotAirNow At(int tick)
    {
        var (falls, share) = FallingAt(tick);
        return new ShotAirNow(falls, falls == Precipitation.None ? 0 : Math.Clamp(_hard.At(tick).X * share, 0, ShotWeatherKey.Hardest), Math.Clamp(_sky.At(tick).X, 0, 1), Math.Clamp(_fog.At(tick).X, 0, 1), WindAt(tick), _flashes.Contains(tick));
    }

    /// <summary>The weather on a tick by its name: what it last came to.</summary>
    public ShotWeather WeatherAt(int tick) => _kinds.LastOrDefault(k => k.Tick <= tick, _kinds[0]).Weather;

    /// <summary>How strong the wind is on a tick, without its gusts, from 0 to 1.</summary>
    public float StrengthAt(int tick) => Math.Clamp(_wind.At(tick).X, 0, 1);

    /// <summary>The way it blows then, without its gusts, one long.</summary>
    public Vector3 WayAt(int tick) => new(MathF.Sin(_way.At(tick).X), 0, MathF.Cos(_way.At(tick).X));

    /// <summary>How much it comes and goes then, from 0 to 1.</summary>
    public float GustsAt(int tick) => Math.Clamp(_gusts.At(tick).X, 0, 1);

    /// <summary>What falls on a tick, and how much of what the keys about it have. Of rain that turns to snow, the one has died away half-way there, and then the other sets in.</summary>
    private (Precipitation Falls, float Share) FallingAt(int tick)
    {
        var next = _kinds.FindIndex(k => k.Tick > tick);
        var at = next < 0 ? _kinds.Count - 1 : Math.Max(0, next - 1);
        var now = Falls(_kinds[at].Weather);
        if (next <= 0 || _kinds[next].IsCut)
            return (now, 1);
        var then = Falls(_kinds[next].Weather);
        if (now == then || then == Precipitation.None)
            return (now, 1);
        if (now == Precipitation.None)
            return (tick == _kinds[at].Tick ? now : then, 1);
        var u = (tick - _kinds[at].Tick) / (float)(_kinds[next].Tick - _kinds[at].Tick);
        return u < 0.5f ? (now, 1 - 2 * u) : (then, 2 * u - 1);
    }

    /// <summary>The wind on a tick, as far as it goes in one: gusts come and go in it by the tick alone.</summary>
    public Vector3 WindAt(int tick)
    {
        if (!_isWindy)
            return _usual;
        var (speed, angle, gusts) = (StrengthAt(tick) * _rules.WindMaxSpeed, _way.At(tick).X, GustsAt(tick));
        if (gusts > 0)
        {
            var swings = tick / 60f * GustSpeed * 2;
            var gust = ShotShaking.Way(swings, 21);
            speed *= 1 + gusts * gust * (gust < 0 ? Lull : Rise);
            angle += gusts * Sway * ShotShaking.Way(swings * 0.7f + 0.5f, 22);
        }
        return new Vector3(MathF.Sin(angle), 0, MathF.Cos(angle)) * speed;
    }

    /// <summary>Whether two shots have the same weather all through, lightning and all.</summary>
    internal static bool IsSame(ShotRecord a, ShotRecord b) => ReferenceEquals(a, b) || a.Place.Weather == b.Place.Weather && (a.Weather?.Path ?? []).SequenceEqual(b.Weather?.Path ?? [])
        && (a.Weather?.Lightning ?? []).SequenceEqual(b.Weather?.Lightning ?? []);
}
