using System.Globalization;
using HBHT.Core;
using HBHT.Core.Cameras;
using HBHT.Plugins;
using Godot;

namespace HBHT.Game;

/// <summary>
/// The runtime's command line: the options after <c>--</c> (docs/systems/runtime.md), read where they're asked for, so
/// one that's badly written fails where it would apply. <see cref="Game"/> reads the ones that say where and how a game
/// starts; <c>Game.RunLaunchActions</c> carries out the ones that drive it.
/// </summary>
public sealed class LaunchOptions(Dictionary<string, string> values)
{
    /// <summary>The options in the arguments after <c>--</c>.</summary>
    public static LaunchOptions Parse(string[] args) => new(CommandLine.Parse(args));

    /// <summary>These options without any but the screenshot: a save loaded from the menu starts where it stands, and the presses aren't made again.</summary>
    public LaunchOptions OnlyScreenshot() => new(values.Where(a => a.Key is "screenshot" or "ui-screenshot").ToDictionary());

    private string? Text(string name) => values.GetValueOrDefault(name);

    private float? Number(string name) => values.TryGetValue(name, out var v) ? float.Parse(v, CultureInfo.InvariantCulture) : null;

    private int? Integer(string name) => values.TryGetValue(name, out var v) ? int.Parse(v, CultureInfo.InvariantCulture) : null;

    // Where and how the game starts.

    /// <summary>
    /// A save to start from. Godot runs from the project's folder, so a relative path that isn't there is tried from the checkout's root too,
    /// as a command typed there means it (<c>--save out/scenarios/saves/x.sav</c>).
    /// </summary>
    public string? Save => Text("save") is { } path ? FromCheckout(path) : null;

    private static string FromCheckout(string path)
    {
        if (Path.IsPathRooted(path) || File.Exists(path))
            return path;
        for (var dir = new DirectoryInfo(ProjectSettings.GlobalizePath("res://")); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "HBHT.slnx")))
                return File.Exists(Path.Combine(dir.FullName, path)) ? Path.Combine(dir.FullName, path) : path;
        }
        return path;
    }

    /// <summary>
    /// The renderer a change of renderer restarted on (<c>--restarted Mobile</c>), which the run keeps if Godot started it and says
    /// so in the options (<c>Game.ComeBack</c>); null for any other run.
    /// </summary>
    public Renderer? Restarted => Enum.TryParse<Renderer>(Text("restarted"), out var renderer) ? renderer : null;

    /// <summary>The map set, by number.</summary>
    public int? Set => Integer("set");

    /// <summary>
    /// Whether a new game plays its opening (<c>--opening on|off</c>): by default only when nothing on the command line says
    /// where to start or drives the run, as a plain launch is the title's New Game.
    /// </summary>
    public bool PlaysOpening => Text("opening") switch
    {
        "on" => true,
        "off" => false,
        _ => !values.Keys.Any(k => k is "save" or "set" or "chunk" or "at" or "fly" or "flags" or "hold" or "press" or "menu" or "open"
            or "cutscene" or "cinematic" or "battle" or "screenshot" or "ui-screenshot" or "frames" or "bench"),
    };

    /// <summary>
    /// Whether the game starts at the title (<c>--title cards</c>, <c>--title logo</c> without the cards, <c>--title off</c>): by default when
    /// nothing on the command line says where to start, drives the run or plays the opening, as a plain launch is the console's start.
    /// </summary>
    public bool ShowsTitle => Text("title") switch
    {
        "off" => false,
        null => PlaysOpening && !values.ContainsKey("opening"),
        _ => true,
    };

    /// <summary>Whether the title starts with its intro cards: but for <c>--title logo</c>.</summary>
    public bool TitleCards => Text("title") != "logo";

    /// <summary>Whether the start says where the player stands, in place of a save's.</summary>
    public bool PlacesPlayer => values.ContainsKey("chunk") || values.ContainsKey("at");

    /// <summary>The chunk to start in, or null for the save's or the new game's.</summary>
    public string? Chunk => Text("chunk");

    /// <summary>Where to start in the chunk: x, then z, in its coordinates, or null for where a new game starts.</summary>
    public float[]? At => Text("at") is { } at ? CommandLine.Floats(at) : null;

    /// <summary>The way the player and camera face, in degrees, or null for the save's or along −Z.</summary>
    public float? Yaw => Number("yaw");

    /// <summary>The camera's pitch in degrees, negative looking down.</summary>
    public float Pitch => Number("pitch") ?? -15;

    /// <summary>The camera's distance from the player, or null for the original's.</summary>
    public float? Distance => Number("distance");

    /// <summary><c>--camera-mode outdoor|interior</c>: the original camera's mode, or null for what going through a door into the chunk gives.</summary>
    public CameraMode? CameraMode => Text("camera-mode") is { } mode ? Enum.Parse<CameraMode>(mode, ignoreCase: true) : null;

    /// <summary>The player's speed, 1 being the original's.</summary>
    public float? Pace => Number("pace");

    /// <summary>
    /// <c>--movement original|smoother</c>: the options' Movement. Smoother is what the player sees Modern movement called, and
    /// <c>modern</c> is taken too.
    /// </summary>
    public Core.Movement.MovementMode? Movement => Text("movement") is { } movement
        ? movement.Equals("smoother", StringComparison.OrdinalIgnoreCase)
            ? Core.Movement.MovementMode.Modern
            : Enum.Parse<Core.Movement.MovementMode>(movement, ignoreCase: true)
        : null;

    /// <summary>The time of day in hours.</summary>
    public float? Time => Number("time");

    /// <summary>
    /// Plain flags to set before anything loads, such as 5,11 for after the Kendall and ambush cut-scenes: the base game's by number, a
    /// mod's by its ID (<c>sample:flag/asked</c>).
    /// </summary>
    public IEnumerable<RecordId> Flags =>
        (Text("flags") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(f =>
            int.TryParse(f, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? RecordId.Decimal(RecordTypes.Flag, n) : RecordId.Parse(f));

    /// <summary>
    /// <c>--peaceful on</c>: no hunter notices the player, walking into an encounter starts no battle, and camping isn't ambushed
    /// (<see cref="SessionSettings.Peaceful"/>), for recording the trek camera undisturbed.
    /// </summary>
    public bool Peaceful => Text("peaceful") is "on" or "1" or "yes" or "true";

    /// <summary>
    /// Where to record play for the camera recordings (docs/systems/recordings.md): <c>--record on</c> for the
    /// recordings' folder (the checkout's out/recordings, or <c>HBHT_RECORDINGS</c>), <c>--record &lt;folder&gt;</c> for another; "" for the
    /// default, null for none. <c>HBHT_RECORD=on</c> in the environment records too.
    /// </summary>
    public string? Record => (Text("record") ?? System.Environment.GetEnvironmentVariable("HBHT_RECORD")) switch
    {
        null or "" or "off" or "0" or "no" => null,
        "on" or "1" or "yes" or "true" => "",
        var folder => folder,
    };

    /// <summary>Whether bodies and actors are lit by point lights; <c>--lights off</c> leaves them lit by the sky alone, as a baseline.</summary>
    public bool PointLights => Text("lights") != "off";

    /// <summary>
    /// Whether the spells' visuals are drawn: <c>--spell-fx off</c> leaves out their actors and scenes, the sky's dimming and the bodies'
    /// tints, as a baseline to measure them against. The rules run either way.
    /// </summary>
    public bool SpellFx => Text("spell-fx") != "off";

    /// <summary>Sets the time of day <c>--time</c> names, before it's written into the flags.</summary>
    public void SetTimeOfDay(GameState game)
    {
        if (Time is { } time)
            game.Clock.SetTimeOfDay(time);
    }

    /// <summary>Sets the plain flags <c>--flags</c> names.</summary>
    public void SetFlags(GameState game)
    {
        foreach (var flag in Flags)
            game.Flags.Set(flag, true);
    }

    // The settings for this run, a layer over the player's (LaunchSettings).

    /// <summary><c>--sky original|projected</c>: how the sky places its sprites.</summary>
    public Core.Sky.SkyPlacement? SkyPlacement => Text("sky") is { } sky
        ? sky == "original" ? Core.Sky.SkyPlacement.Original : Core.Sky.SkyPlacement.Projected
        : null;

    /// <summary><c>--object-distance &lt;scale&gt;</c>.</summary>
    public float? ObjectDistance => Number("object-distance");

    /// <summary><c>--draw-distance original|extended</c>: the options' Draw Distance.</summary>
    public bool? ExtendedDrawDistance => Text("draw-distance") is { } distance ? distance == "extended" : null;

    /// <summary><c>--detail nearest</c>: model detail's Highest.</summary>
    public bool? NearestDetail => Text("detail") is { } detail ? detail == "nearest" : null;

    /// <summary><c>--precipitation &lt;scale&gt;</c>.</summary>
    public float? PrecipitationDensity => Number("precipitation");

    /// <summary>
    /// <c>--menu-style &lt;id&gt;</c>, a menu style's record, or <c>--ui-lines &lt;n&gt;</c>, the one of that size: 240, 360 or 480 for the game's three. Where there's none such, it's the nearest in size.
    /// </summary>
    public Core.Menus.PickedMenuStyle? MenuStyle => (Text("menu-style"), Integer("ui-lines")) switch
    {
        ({ } id, var lines) => new(RecordId.Parse(id), lines ?? Core.Menus.PickedMenuStyle.Original.Lines),
        (null, { } lines) => new(null, lines),
        _ => null,
    };

    /// <summary><c>--spell-auras each</c>: the options' Spell auras.</summary>
    public Core.Combat.AuraTurns? SpellAuras => Text("spell-auras") is { } auras
        ? auras == "each" ? Core.Combat.AuraTurns.EachCharacter : Core.Combat.AuraTurns.Battle
        : null;

    /// <summary><c>--combat-turns early</c>: the options' Combat Turns, Start Early.</summary>
    public Core.Combat.CombatTurns? CombatTurns => Text("combat-turns") is { } turns
        ? turns == "early" ? Core.Combat.CombatTurns.StartEarly : Core.Combat.CombatTurns.Original
        : null;

    /// <summary><c>--battle-ai enhanced</c>: the options' Battle AI.</summary>
    public Core.Combat.BattleAi? BattleAi => Text("battle-ai") is { } ai
        ? ai == "enhanced" ? Core.Combat.BattleAi.Enhanced : Core.Combat.BattleAi.Original
        : null;

    /// <summary>
    /// <c>--camera original|enhanced</c>: the options' Trek Camera and Combat Camera alike. The cameras take nothing else
    /// from the command line: their numbers are the code's (<see cref="Core.Cameras.TrekCameraTuning"/>, <see cref="Core.Combat.CameraTuning"/>,
    /// <see cref="Core.Cameras.DialogueTuning"/>).
    /// </summary>
    public CameraStyle? Camera => Text("camera") is { } camera ? Enum.Parse<CameraStyle>(camera, ignoreCase: true) : null;

    // What drives the run.

    /// <summary>The weather at once (<see cref="ForceWeather"/>).</summary>
    public string? Weather => Text("weather");

    /// <summary>Where to put the free camera in world coordinates, which also turns it on.</summary>
    public float[]? Fly => Text("fly") is { } fly ? CommandLine.Floats(fly) : null;

    /// <summary>The pause menu's tab to open, <c>1</c> for the last, or <c>loot</c>.</summary>
    public string? Menu => Text("menu");

    /// <summary><c>--open &lt;menu&gt;</c>: a menu of a mod's own to bring up as soon as trek has nothing else up, as the op <c>menu.open</c> does.</summary>
    public RecordId? Open => Text("open") is { } id ? RecordId.Parse(id) : null;

    /// <summary>An input to hold and for how long, as <c>action+action,seconds</c>.</summary>
    public string? Hold => Text("hold");

    /// <summary>Actions to press in turn, joined with commas.</summary>
    public string? Press => Text("press");

    /// <summary>A cut-scene to play at once.</summary>
    public RecordId? CutScene => Text("cutscene") is { } id ? RecordId.Parse(id) : null;

    /// <summary>A battle to start, as an encounter's or an npc's ID, then optionally <c>,&lt;arena&gt;</c> and <c>,ambush</c>.</summary>
    public string? Battle => Text("battle");

    /// <summary>
    /// <c>--battle-plan "Name=step/step;*=step"</c>: the party's turns played by script, for movies comparing settings with the same
    /// inputs (<see cref="Core.Combat.BattlePlan"/>).
    /// </summary>
    public string? BattlePlan => Text("battle-plan");


    /// <summary>A cinematic to play, as <c>n[,shot[,time[,hold]]]</c>.</summary>
    public string? Cinematic => Text("cinematic");

    /// <summary>Where to save the window once the rest is done.</summary>
    public string? Screenshot => Text("screenshot");

    /// <summary>Where to save trek's UI screen too, in its own pixels, with the screenshot.</summary>
    public string? UiScreenshot => Text("ui-screenshot");

    /// <summary>How many frames to save, as rendered, from the screenshot on, or none for just the one.</summary>
    public int Frames => Integer("frames") ?? 0;

    /// <summary><c>--bench &lt;seconds&gt;</c>: measure the run that long, print what it cost and quit.</summary>
    public double? Bench => Number("bench");

    /// <summary>
    /// <c>--weather rain|snow|fog|clear[,intensity[,fog]]</c>: the weather at once, already set in, for screenshots. Rain
    /// and snow default to 0.5 with fog 0.2, and fog to 0.5.
    /// </summary>
    public static void ForceWeather(GameState game, string text)
    {
        var weather = game.Weather;
        // The part of the day as it is, so the next frame doesn't roll.
        weather.PartOfDay = game.Clock.Date.PartOfDay;
        var parts = text.Split(',');
        float Part(int i, float fallback) => parts.Length > i ? float.Parse(parts[i], CultureInfo.InvariantCulture) : fallback;
        switch (parts[0])
        {
            case "rain":
                weather.Force(Core.Calendar.WeatherKind.Precipitation, Core.Calendar.Precipitation.Rain, Part(1, 0.5f), Part(2, 0.2f));
                break;
            case "snow":
                weather.Force(Core.Calendar.WeatherKind.Precipitation, Core.Calendar.Precipitation.Snow, Part(1, 0.5f), Part(2, 0.2f));
                break;
            case "fog":
                weather.Force(Core.Calendar.WeatherKind.Fog, fog: Part(1, 0.5f));
                break;
            case "clear":
                weather.Force(Core.Calendar.WeatherKind.Clear);
                break;
            default:
                GD.PushWarning($"--weather {text}: give rain, snow, fog or clear.");
                break;
        }
    }
}
