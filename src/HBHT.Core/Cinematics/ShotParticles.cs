using System.Numerics;
using HBHT.Core.Lights;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>
/// All that's made of particles in a composed shot (docs/systems/cinematics.md#particles-by-the-tick): what burns on the cast and on what the map places, the effects that are put in it, and what falls. None of it is of the game's own
/// pool, dice or weather.
/// </summary>
public sealed class ShotParticles
{
    private readonly ShotPlay _play;
    private readonly List<ShotBurning> _cast = [];
    private readonly List<ShotBurst> _effects = [];
    private readonly SortedSet<int> _breaks;
    private readonly bool _everFalls;
    private Dictionary<int, ShotRain> _rains = [];
    private ShotRain? _flown;
    private ShotRain? _rain;

    internal ShotParticles(ShotPlay play, PluginSet plugins, ShotParticles? before)
    {
        _play = play;
        var world = play.Stage.Zone?.World;
        foreach (var actor in play.Cast.Where(a => a is { IsThere: true, Emitters: not null }))
            _cast.Add(before?._cast.Find(b => b.Actor == actor) ?? ShotBurning.Of(actor, world));
        foreach (var effect in play.Shot.Effects ?? [])
        {
            var (on, toward) = (Of(effect.On), Of(effect.Toward));
            _effects.Add(before?._effects.Find(e => e.IsOf(effect, on, toward)) ?? new ShotBurst(plugins, play.Stage.Plugins, effect, on, toward, play.Stage.Origin, world));
        }
        // Where the sky isn't drawn nothing falls in the game either.
        _everFalls = play.Air.EverFalls && play.Stage.Zone?.Sky.Drawn == true;
        _breaks = [0];
        if (!_everFalls)
            return;
        _breaks.UnionWith(play.CameraCuts.Concat(play.Air.Cuts).Where(c => c > 0));
        if (before is not null)
            (_rains, _flown) = (before._rains, before._flown);

        ShotActor? Of(string? who) => who is null ? null : play.Cast.FirstOrDefault(a => a.Key == who);
    }

    /// <summary>The effects that are put in the shot, in the record's order.</summary>
    public IReadOnlyList<ShotBurst> Effects => _effects;

    /// <summary>What there is to draw, each with a pool of its own, on the tick that was shown last. What falls is the last.</summary>
    public IEnumerable<ShotRun> Runs
    {
        get
        {
            foreach (var placed in _play.Stage.Burning)
                yield return placed;
            foreach (var one in _cast)
                yield return one;
            foreach (var effect in _effects)
                yield return effect;
            if (_rain is { } rain)
                yield return rain;
        }
    }

    /// <summary>Has all of it as it is on a tick.</summary>
    /// <param name="through">What it's seen through in place of the shot's camera, about which it rains then, or null for that.</param>
    internal void Show(int tick, ShotView? through)
    {
        foreach (var placed in _play.Stage.Burning)
            placed.Show(tick);
        foreach (var one in _cast)
            one.Show(tick);
        foreach (var effect in _effects)
            effect.Show(tick);
        _rain = null;
        if (!_everFalls)
            return;
        var density = _play.Stage.RainDensity;
        if (through is { } view)
        {
            _rain = _flown ??= new ShotRain(_play.Stage, 0, isFlown: true);
            _rain.ShowThrough(_play, tick, view, density);
            return;
        }
        var at = Math.Max(0, tick);
        var from = _breaks.GetViewBetween(0, at).Max;
        if (_rains.Keys.Any(r => !_breaks.Contains(r)))
            _rains = _rains.Where(r => _breaks.Contains(r.Key)).ToDictionary();
        if (!_rains.TryGetValue(from, out _rain))
            _rains[from] = _rain = new ShotRain(_play.Stage, from);
        _rain.Show(_play, at, density);
    }

    /// <summary>The lights that the effects give on the tick that was shown last.</summary>
    internal IEnumerable<PointLight> LightsAt(int tick) => _effects.SelectMany(e => e.LightsAt(tick));
}
