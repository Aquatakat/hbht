using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using HBHT.Core.Menus;
using HBHT.Core.Movement;
using HBHT.Core.Sky;

namespace HBHT.Core;

/// <summary>
/// What the core plays by of the player's settings, for one tick (ADR 0022): the runtime makes it from <see cref="Settings"/>
/// with the command line's for the run over them, and hands it to every <see cref="GameSession.Tick"/>, which hands it on to
/// what reads a setting: the audio's volumes, the rain and snow, the sky's placement, the player's pace and movement, a battle's spell
/// auras and the credits' screen. Nothing in the core reads <see cref="Settings"/> for itself, so a setting changed between
/// two ticks takes effect on the next, and a headless run plays by the one it's given, <see cref="Original"/> by default.
/// What only the runtime draws, the window, the 3D view, the draw distance and the UI screens' filter, isn't here.
/// </summary>
public sealed record SessionSettings
{
    /// <summary>The original's: its volumes and its look and feel, the settings an enhancement leaves at their default.</summary>
    public static readonly SessionSettings Original = new();

    /// <summary>The player's pace under the Pace setting's Brisk, a multiple of the original's.</summary>
    public const float BriskPace = 1.3f;

    /// <summary>The sound effects' volume, in hundredths (<see cref="Settings.SoundVolume"/>).</summary>
    public int SoundVolume { get; init; } = Settings.MaxVolume;

    /// <summary>The music's volume, in hundredths (<see cref="Settings.MusicVolume"/>).</summary>
    public int MusicVolume { get; init; } = 65;

    /// <summary>How many raindrops and snowflakes fall, as a multiple of the original's (<see cref="Particles.WeatherParticles.Density"/>).</summary>
    public float PrecipitationDensity { get; init; } = 1;

    /// <summary>How the sky places the clouds, sun, moon and stars (<see cref="SkyDirector.Placement"/>).</summary>
    public SkyPlacement SkyPlacement { get; init; } = SkyPlacement.Original;

    /// <summary>
    /// How many animation ticks the player plays per tick, 1 being the original's: trek's (<see cref="PlayerMotion.Pace"/>), and
    /// the body he steers in a battle's turn (<see cref="Battle.Pace"/>).
    /// </summary>
    public float Pace { get; init; } = 1;

    /// <summary>How the player moves in trek (<see cref="PlayerMotion.Movement"/>): the original's, or Modern movement.</summary>
    public MovementMode Movement { get; init; }

    /// <summary>How a battle's lasting spells' and potions' scenes over heads take their turns (<see cref="SpellFx.Turns"/>).</summary>
    public AuraTurns SpellAuras { get; init; } = AuraTurns.Battle;

    /// <summary>How a battle's turns are drawn (<see cref="Battle.Turns"/>): the original's, or Start Early.</summary>
    public CombatTurns CombatTurns { get; init; }

    /// <summary>How a battle's AI plays (<see cref="Battle.AiMode"/>): by the original's rules, or the enhanced ones.</summary>
    public BattleAi BattleAi { get; init; }

    /// <summary>A battle's camera (<see cref="CombatCamera.Style"/>): the original's, or the enhanced one.</summary>
    public CameraStyle Camera { get; init; }

    /// <summary>A conversation's camera (<see cref="Trek.TrekLoop.DialogueCamera"/>), the Trek Camera setting's in the runtime; null, <see cref="Camera"/>'s, as tapes from before the cameras had a setting each have it.</summary>
    public CameraStyle? DialogueCamera { get; init; }

    /// <summary>The conversation camera's numbers, or null for its defaults, which the runtime always plays by.</summary>
    public DialogueTuning? DialogueTuning { get; init; }

    /// <summary>Trek's camera (<see cref="Trek.TrekLoop.CameraStyle"/>): the Trek Camera setting's in the runtime; a headless replay, a test or an old tape may set it apart.</summary>
    public CameraStyle TrekCamera { get; init; }

    /// <summary>The trek camera's numbers (<see cref="TrekCameraTuning"/>), or null for its defaults, which the runtime always plays by: a headless replay's, a test's or an old tape's.</summary>
    public TrekCameraTuning? TrekTuning { get; init; }

    /// <summary>The enhanced battle camera's numbers (<see cref="CameraTuning"/>), or null for its defaults, which the runtime always plays by: a headless replay's, a test's or an old tape's.</summary>
    public CameraTuning? CameraTuning { get; init; }

    /// <summary>How many lines tall the UI screen is, which the credits lay their cards out on: the console's 240.</summary>
    public int UiLines { get; init; } = 240;

    /// <summary>
    /// How far from what the camera looks at trek's wanderers move and animate (<see cref="Trek.Wanderers.Reach"/>): the
    /// original's 30, or further under Object Distance's 2× and 3×, which draw them further (<see cref="Trek.Wanderers.ReachFor"/>).
    /// </summary>
    public float WanderReach { get; init; } = Body.StepDistance;

    /// <summary>
    /// Peaceful, a debug setting for the camera recordings (<c>--peaceful on</c>, docs/systems/recordings.md): no hunter
    /// notices the player, walking into an encounter starts no battle, and camping is never ambushed. A script's battle still starts.
    /// </summary>
    public bool Peaceful { get; init; }

    /// <summary>What the core plays by of these settings: the pace is Brisk's or the original's.</summary>
    /// <param name="styles">The menu styles there are, which say how large the one that's picked is, or null to go by what the settings say it was.</param>
    public static SessionSettings From(Settings settings, MenuStyles? styles = null) => new()
    {
        SoundVolume = settings.SoundVolume,
        MusicVolume = settings.MusicVolume,
        PrecipitationDensity = settings.PrecipitationDensity,
        SkyPlacement = settings.SkyPlacement,
        Pace = settings.BriskPace ? BriskPace : 1,
        Movement = settings.Movement,
        SpellAuras = settings.SpellAuras,
        CombatTurns = settings.CombatTurns,
        BattleAi = settings.BattleAi,
        Camera = settings.CombatCamera,
        DialogueCamera = settings.TrekCamera,
        TrekCamera = settings.TrekCamera,
        UiLines = styles?.Of(settings.MenuStyle).Lines ?? Math.Max(settings.MenuStyle.Lines, 1),
        WanderReach = Trek.Wanderers.ReachFor(settings.ObjectDistance),
    };
}
