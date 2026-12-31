using System.Numerics;
using HBHT.Core.Calendar;
using HBHT.Core.Particles;
using HBHT.Core.Rng;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>
/// The rain or snow of a composed shot (docs/systems/cinematics.md#weather-wind-and-lightning), by the game's own (<see cref="WeatherParticles"/>), about where the shot's camera is, tick by tick, from the shot's
/// beginning or a cut to the next: each is another's, which has been falling already in its first picture.
/// </summary>
internal sealed class ShotRain : ShotRun
{
    private const uint Seed = 15485863;

    /// <summary>What a frame of it goes by.</summary>
    private readonly record struct Fall(Precipitation Falls, float Hard, Vector3 Wind, Vector3 Aim, Vector2 Look);

    // As far ahead of the camera as what it looks at is taken to be, as the game's follows whoever it looks at from about so far: what's looked at from afar would have it rain there alone.
    private const float Ahead = 8;

    // How hard it falls before its drops are as many as the game's gentlest rain has, which never has less.
    private const float Gentlest = 0.25f;

    public override bool IsAllAbout => true;

    private readonly WeatherParticles _fall;
    private readonly WeatherRecord _rules;
    private readonly List<Fall> _played = [];
    private ShotPlay? _of;
    private float _density;
    private Precipitation _falling;
    private Fall _now;

    // Through a view that's flown there's no way it came by, so it isn't kept, and falls about wherever that is.
    private readonly bool _isFlown;
    private int _shown = int.MinValue;
    private Vector3 _about;

    public ShotRain(ShotStage stage, int first, bool isFlown = false) : base(first, Seed, null, WeatherParticles.PoolCapacity)
    {
        (_isFlown, _rules) = (isFlown, stage.Game.Weather.Rules);
        _fall = new WeatherParticles(Head, _rules, (Lcg)Head.Random, () => _now.Aim, () => _now.Look, () => stage.Visible) { Upwind = Upwind };
    }

    /// <summary>
    /// How far upwind of where it's to come down it starts, across the ground, so that a strong wind brings it into the picture rather than out of it: as far as it's blown in falling from where it starts to about the ground.
    /// </summary>
    private Vector3 Upwind()
    {
        if (_fall.Drops is not { } drops)
            return Vector3.Zero;
        var fall = Head[drops.Head].Vector;
        return fall.Y >= 0 ? Vector3.Zero : new Vector3(fall.X, 0, fall.Z) / fall.Y * _rules.Area.Above;
    }

    /// <summary>Has it as it is on a tick of a shot, which may be another than the last, with other weather or another camera: it's played again from where it's otherwise.</summary>
    /// <param name="density">How many times the original's drops there are, which is the player's to say.</param>
    public void Show(ShotPlay play, int tick, float density)
    {
        if (_density != density)
        {
            if (_played.Count > 0)
                Forget(0);
            _played.Clear();
            _density = density;
        }
        if (_of != play)
        {
            _of = play;
            // Only as far as it's wanted now: what's after that is looked at when it's come to.
            _checked = 0;
        }
        for (var last = Math.Min(_played.Count, (tick - First) / Cadence.FrameTicks + 1); _checked < last; _checked++)
        {
            if (_played[_checked] == At(play, First + _checked * Cadence.FrameTicks))
                continue;
            Forget(_checked);
            _played.RemoveRange(_checked, _played.Count - _checked);
            break;
        }
        // What's beyond may be otherwise.
        if (_checked < _played.Count)
        {
            Forget(_checked);
            _played.RemoveRange(_checked, _played.Count - _checked);
        }
        Show(tick);
        _checked = _played.Count;
    }

    private int _checked;

    private static Fall At(ShotPlay play, int tick, ShotView? through = null)
    {
        var air = play.Air.At(tick);
        if (air.Falls == Precipitation.None)
            return new Fall(air.Falls, 0, default, default, default);
        var view = through ?? play.ViewAt(tick);
        var way = view.Aim - view.Eye;
        var far = way.Length();
        var level = new Vector2(way.X, way.Z);
        level = level.LengthSquared() < 1e-8f ? Vector2.UnitY : Vector2.Normalize(level);
        return new Fall(air.Falls, air.Hard, air.Wind, view.Eye + way * (MathF.Min(far, Ahead) / far), level);
    }

    private protected override void Play(int tick)
    {
        var frame = (tick - First) / Cadence.FrameTicks;
        if (!_isFlown)
        {
            if (frame == _played.Count)
                _played.Add(At(_of!, tick));
            _now = _played[frame];
        }
        Fallen(tick == First);
        Head.Frame(Cadence.FrameTicks);
    }

    /// <summary>Has it fall as it does on a frame, before that's played.</summary>
    /// <param name="isAnew">Whether it's been falling as it does now for a while, with nothing of it played.</param>
    private void Fallen(bool isAnew)
    {
        if (_falling != _now.Falls)
        {
            // No more of it comes, and what's in the air comes down.
            _fall.Drops?.Life = 0;
            _fall.Splashes?.Life = 0;
            _fall.Forget();
            _falling = _now.Falls;
            if (_falling != Precipitation.None)
                _fall.Make(_falling);
        }
        if (_falling == Precipitation.None)
            return;
        _fall.Density = _density * (_now.Hard > 1 ? _now.Hard : MathF.Min(1, _now.Hard / Gentlest));
        _fall.Steer(_falling, MathF.Min(1, _now.Hard), _now.Wind);
        _fall.Keep();
        if (isAnew)
            _fall.FillAir();
    }

    /// <summary>Has it as it falls about a view that's flown, on a tick: gone on with where the view has gone little further since the tick before, and otherwise as if it had been there all along.</summary>
    public void ShowThrough(ShotPlay play, int tick, ShotView view, float density)
    {
        _density = density;
        var on = Math.Max(0, tick) / Cadence.FrameTicks;
        _now = At(play, Math.Max(0, tick), view);
        if (_shown == on && Vector3.DistanceSquared(_about, _now.Aim) < 4)
        {
            Show(_flown);
            return;
        }
        var goesOn = _shown == on - 1 && Vector3.DistanceSquared(_about, _now.Aim) < 100;
        (_shown, _about) = (on, _now.Aim);
        if (!goesOn)
        {
            if (Frame >= 0)
                Forget(0);
            _flown = 0;
        }
        else
        {
            _flown += Cadence.FrameTicks;
        }
        Show(_flown);
    }

    // The tick of its own that it's at.
    private int _flown;

    private protected override object Remember() => (_falling, _fall.Remember());

    private protected override void Recall(object? own)
    {
        (_falling, var fall) = ((Precipitation, object))own!;
        _fall.Recall(fall);
    }
}
