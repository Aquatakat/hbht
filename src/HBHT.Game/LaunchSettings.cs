using HBHT.Core;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using HBHT.Core.Menus;
using HBHT.Core.Movement;
using HBHT.Core.Sky;

namespace HBHT.Game;

/// <summary>
/// The settings the command line sets for one run (<c>--sky</c>, <c>--object-distance</c>, <c>--draw-distance</c>, <c>--detail</c>,
/// <c>--precipitation</c>, <c>--ui-lines</c>, <c>--menu-style</c>, <c>--spell-auras</c>, <c>--combat-turns</c>, <c>--battle-ai</c>, <c>--camera</c>, <c>--pace</c> and <c>--movement</c>): a layer over the player's settings,
/// which the runtime draws by (<see cref="Over"/>) and makes each tick's <see cref="SessionSettings"/> from
/// (<see cref="Session"/>), never written into them, so <c>settings.json</c> only ever holds the player's own. Each holds for
/// the run until the player changes that setting, in the options menu or with a debug key (<see cref="Changed"/>), and then the
/// player's holds: <c>--pace</c> gives way to the Pace setting.
/// </summary>
public sealed class LaunchSettings
{
    /// <summary>The settings the command line set, each over the player's own until the player changes it.</summary>
    private readonly List<IOverride> _overrides;

    /// <summary><c>--pace</c>, which isn't one of the player's settings but gives way to Pace's.</summary>
    private float? _pace;

    private readonly bool _peaceful;

    /// <summary>The player's settings as last seen, which a change is told from.</summary>
    private Settings _seen;

    /// <param name="player">The player's settings, as the run starts.</param>
    public LaunchSettings(LaunchOptions options, Settings player)
    {
        _overrides =
        [
            new Override<SkyPlacement>(options.SkyPlacement, s => s.SkyPlacement, (s, v) => s.SkyPlacement = v),
            new Override<float>(options.ObjectDistance, s => s.ObjectDistance, (s, v) => s.ObjectDistance = v),
            new Override<bool>(options.ExtendedDrawDistance, s => s.ExtendedDrawDistance, (s, v) => s.ExtendedDrawDistance = v),
            new Override<bool>(options.NearestDetail, s => s.NearestDetail, (s, v) => s.NearestDetail = v),
            new Override<float>(options.PrecipitationDensity, s => s.PrecipitationDensity, (s, v) => s.PrecipitationDensity = v),
            new Override<PickedMenuStyle>(options.MenuStyle, s => s.MenuStyle, (s, v) => s.MenuStyle = v),
            new Override<AuraTurns>(options.SpellAuras, s => s.SpellAuras, (s, v) => s.SpellAuras = v),
            new Override<CombatTurns>(options.CombatTurns, s => s.CombatTurns, (s, v) => s.CombatTurns = v),
            new Override<BattleAi>(options.BattleAi, s => s.BattleAi, (s, v) => s.BattleAi = v),
            new Override<CameraStyle>(options.Camera, s => s.TrekCamera, (s, v) => s.TrekCamera = v),
            new Override<CameraStyle>(options.Camera, s => s.CombatCamera, (s, v) => s.CombatCamera = v),
            new Override<MovementMode>(options.Movement, s => s.Movement, (s, v) => s.Movement = v),
        ];
        _pace = options.Pace;
        _peaceful = options.Peaceful;
        _seen = player.Copy();
    }

    /// <summary>The player's settings with this run's over them: what the runtime draws by.</summary>
    public Settings Over(Settings player)
    {
        var settings = player.Copy();
        foreach (var setting in _overrides)
            setting.Apply(settings);
        return settings;
    }

    /// <summary>What the core plays by: the player's settings with this run's over them, and <c>--pace</c>'s pace.</summary>
    /// <param name="styles">The menu styles there are.</param>
    public SessionSettings Session(Settings player, MenuStyles styles)
    {
        var settings = SessionSettings.From(Over(player), styles) with { Peaceful = _peaceful };
        return _pace is { } pace ? settings with { Pace = pace } : settings;
    }

    /// <summary>The player's settings changed: this run's setting for each one that did gives way to the player's.</summary>
    public void Changed(Settings player)
    {
        foreach (var setting in _overrides)
            setting.GiveWayIfChanged(_seen, player);
        if (player.BriskPace != _seen.BriskPace)
            _pace = null;
        _seen = player.Copy();
    }

    /// <summary>One setting the command line may set.</summary>
    private interface IOverride
    {
        /// <summary>Puts the command line's value, if it still has one, over the player's.</summary>
        void Apply(Settings settings);

        /// <summary>Drops the command line's value if the player's setting changed from what was seen.</summary>
        void GiveWayIfChanged(Settings seen, Settings now);
    }

    /// <summary>A setting the command line may set: its value, or null once it gives way, and how it's read and written.</summary>
    private sealed class Override<T>(T? value, Func<Settings, T> get, Action<Settings, T> set) : IOverride where T : struct
    {
        private T? _value = value;

        public void Apply(Settings settings)
        {
            if (_value is { } value)
                set(settings, value);
        }

        public void GiveWayIfChanged(Settings seen, Settings now)
        {
            if (!EqualityComparer<T>.Default.Equals(get(now), get(seen)))
                _value = null;
        }
    }
}
