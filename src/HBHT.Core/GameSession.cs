using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.Cameras;
using HBHT.Core.Chunks;
using HBHT.Core.Cinematics;
using HBHT.Core.Combat;
using HBHT.Core.Controls;
using HBHT.Core.Events;
using HBHT.Core.Items;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Scripts;
using HBHT.Core.Sky;
using HBHT.Core.Trek;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Core;

/// <summary>
/// What runs, by precedence, lowest first: the one highest that's up takes the input, and decides whether trek steps
/// (<see cref="GameSession.Mode"/>).
/// </summary>
public enum GameMode
{
    /// <summary>Free exploration (<see cref="TrekLoop"/>).</summary>
    Trek,

    /// <summary>A battle on its arena, in place of trek's world (game mode 2).</summary>
    Combat,

    /// <summary>A cut-scene on its stage, in place of trek's world.</summary>
    CutScene,

    /// <summary>A conversation or sign in trek's box: trek runs under it.</summary>
    Conversation,

    /// <summary>A map object's popup: trek runs under it, but for the clock.</summary>
    Popup,

    /// <summary>A backdrop's or the help menu's page, from its opening until it has faded out: the world is held still.</summary>
    Backdrop,

    /// <summary>The pause menu, or its barter or training state: the world is held still.</summary>
    Menu,

    /// <summary>The credits: the world is held still, its sounds going on silently.</summary>
    Credits,

    /// <summary>A cinematic, over everything.</summary>
    Cinematic,

    /// <summary>The title screen, its cards and its menu, with trek's world gone (game mode 0xF): over everything, as nothing else runs.</summary>
    Title,

    /// <summary>
    /// The short pause (<see cref="GameSession.ShortPause"/>), over a battle off the player's turn, a cinematic or a cut-scene, which it
    /// holds as it's drawn: over what it holds.
    /// </summary>
    ShortPause,

    /// <summary>A menu of a mod's own (<see cref="GameSession.Menus"/>): the world is held still, unless the menu has it go on. It's over trek alone, under a popup or a conversation. Last here, as a tape has a mode by its number.</summary>
    Custom,
}

/// <summary>What a tick of the game came to, for whoever draws it.</summary>
public enum SessionStep
{
    /// <summary>The pause menu or a backdrop's page holds the world still.</summary>
    Held,

    /// <summary>A cinematic is playing: its view steps it, and says when it ends (<see cref="GameSession.CinematicEnded"/>).</summary>
    Cinematic,

    /// <summary>The credits are rolling: their view steps them, and says when they end (<see cref="GameSession.CreditsEnded"/>).</summary>
    Credits,

    /// <summary>The title screen ticked: its cards, or its fly-through and menu (<see cref="GameSession.Title"/>).</summary>
    Title,

    /// <summary>A cut-scene ticked.</summary>
    CutScene,

    /// <summary>A cut-scene ticked, its screen has faded out, and it ends once drawn (<see cref="GameSession.EndCutScene"/>).</summary>
    CutSceneOver,

    /// <summary>Trek ran.</summary>
    Trek,

    /// <summary>Time passed in trek, but the player and the world didn't move: the free camera flies.</summary>
    Frozen,

    /// <summary>Trek has faded out into a cut-scene, which begins once drawn (<see cref="GameSession.BeginCutScene"/>).</summary>
    CutSceneCued,

    /// <summary>Trek has faded out into a battle, which begins once drawn (<see cref="GameSession.BeginBattle"/>).</summary>
    BattleCued,

    /// <summary>A battle ticked.</summary>
    Combat,

    /// <summary>A battle ticked, its screen has faded out, and it ends once drawn (<see cref="GameSession.EndBattle"/>).</summary>
    CombatOver,

    /// <summary>
    /// The pause menu rolled up this tick and how it ended was carried out (<see cref="GameSession.MenuClosed"/>):
    /// whoever draws the menu hides it.
    /// </summary>
    MenuClosed,

    /// <summary>The short pause is up, and what's under it is held as it was drawn: nothing of it steps or is drawn onward.</summary>
    ShortPaused,
}

/// <summary>
/// A game being played: the game's state, trek with the zone engine its world is loaded in, and what runs over or in
/// place of it, a cut-scene, the pause menu, a backdrop's page, the credits or a cinematic, as the original's game modes
/// and trek's states are (<c>AppProc</c>'s modes, <c>TrekLoop.Frame</c>, <c>0x8001ffd8</c>). Each <see cref="Tick"/> counts the
/// tick and steps the mode that runs. Every way a mode, a menu or a script ends becomes a <see cref="Transition"/>, decided
/// and carried out here and handed to the host, so the runtime switches its views on <see cref="Mode"/> and the
/// transitions and keeps no rules of its own.
/// </summary>
/// <remarks>
/// The pause menu (<see cref="Menu"/>), a backdrop's page, a cinematic and the credits are stepped here
/// (<see cref="Backdrop"/>, <see cref="Cinematic"/>, <see cref="Credits"/>), and the runtime draws them; the menu's ending is
/// carried out as its step returns it (<see cref="MenuClosed"/>). The player's presses come in as <see cref="MenuAction"/>s
/// (<see cref="Press"/>), and the held directions repeat here (<see cref="Stick"/>). Combat is a mode here too, on a stage of
/// trek's zone engine as a cut-scene is (<see cref="BeginBattle"/>).
/// </remarks>
public sealed partial class GameSession
{
    /// <summary>The plans the battle camera searched on the worker, for a tape: what's recorded, or what a replay lands by.</summary>
    public SearchTape Searches { get; } = new();

    private readonly ITrekHost _host;
    /// <summary>The host as trek, a cut-scene and the triggers are given it: the session plays a script's sounds on the way (<see cref="Relay"/>).</summary>
    private readonly Relay _relay;
    private readonly ICombatHost? _combatHost;
    private readonly IPauseMenuHost _menuHost;
    private readonly Settings _playerSettings;
    private readonly string _savesFolder;
    /// <summary>How the battle playing ended, as its last step said (<see cref="BattleStep.Ended"/>).</summary>
    private BattleOutcome _battleEnd;
    private Triggers? _triggers;
    /// <summary>
    /// Whether the zone engine was last started for trek (<c>Zones.Mode</c> 0, <c>0x800d90a6</c>, which only <c>InitZoneEngine</c>
    /// writes), so a cut-scene's stage loading now finds its world map region (<see cref="ZoneEngine.EnterRegion"/>): not after a
    /// battle's arena (1) or the title's scenery (2), as the opening's stage follows.
    /// </summary>
    private bool _trekZones = true;
    /// <summary>The pause menu reopening once trek has faded in, on the Theatre's page or as it was (trek's state 8), if it's to.</summary>
    private Transition.ReopenMenu? _reopen;
    /// <summary>The settings the session plays by: the last tick's, or those it started with (<see cref="Apply"/>).</summary>
    private SessionSettings _settings;
    /// <summary>Whether the last tick froze trek, as while the runtime's free camera flies: then A and B in trek do nothing.</summary>
    private bool _frozen;

    private GameSession(GameState game, ITrekHost host, ZoneEngine zone, PlayerMotion player, FollowCamera camera, Settings? settings,
        IPauseMenuHost? menuHost, string? savesFolder, SessionSettings? playing, ICombatHost? combatHost)
    {
        Game = game;
        _host = host;
        _combatHost = combatHost;
        _menuHost = menuHost ?? NoMenuHost.Instance;
        _playerSettings = settings ?? new Settings();
        _savesFolder = savesFolder ?? DataPaths.Saves;
        _relay = new Relay(this, host);
        Trek = new TrekLoop(game, _relay, zone, player, camera);
        zone.Sky.Warn = host.Warn;
        Menu = new PauseMenu(game, _playerSettings, _savesFolder, Where, _menuHost, Stick, FireInPlace, EnterCheat) { ItemUsed = UseItem };
        ReadyMenus();
        _settings = playing ?? SessionSettings.Original;
        Apply();
    }

    /// <summary>
    /// Starts a game where <paramref name="start"/> says (<c>Title.Leave</c>, then <c>initGameTrek</c>): the player's body is
    /// made at its point, the chunk is entered, so that its terrain's flags are written before the chunks' objects are gated
    /// by them, the 3×3 loads about him, he's set down on the ground if he's to be, the follow camera takes the mode the
    /// chunk's terrain chooses, arriving as through a teleporter in an interior, and trek begins (<see cref="TrekLoop.Begin"/>).
    /// Whoever presents the game then builds its views from <see cref="TrekLoop.Player"/> and <see cref="TrekLoop.Camera"/>.
    /// </summary>
    /// <param name="host">What presents the game: trek's views and the transitions.</param>
    /// <param name="zone">The zone engine trek's world is loaded in (<see cref="TrekLoop.Zone"/>), on the start's map set.</param>
    /// <param name="settings">
    /// The player's settings, which the pause menu's Options page changes; a default set if none. The session doesn't play by
    /// them: each tick is handed what it plays by (<see cref="Tick"/>).
    /// </param>
    /// <param name="menuHost">What plays the pause menu's sounds, steps its scroll and writes saves; nothing does if none.</param>
    /// <param name="savesFolder">Where the save and load screens list saves: the data folder's by default.</param>
    /// <param name="playing">What the session plays by until its first tick: the original's if none.</param>
    /// <param name="combatHost">What presents a battle's one-offs (<see cref="Combat.Battle.Host"/>); nothing does if none.</param>
    public static GameSession Start(GameState game, ITrekHost host, ZoneEngine zone, GameStart start, Settings? settings = null,
        IPauseMenuHost? menuHost = null, string? savesFolder = null, SessionSettings? playing = null,
        ICombatHost? combatHost = null)
    {
        var chunks = zone.Chunks;
        if (chunks.MapSet.Id != start.Set.Id)
            throw new ArgumentException($"The zone engine is on {chunks.MapSet.Label}, not {start.Set.Label}.", nameof(zone));
        var chunk = chunks.Find(start.Chunk) ?? throw new KeyNotFoundException($"{start.Set.Label} has no chunk {start.Chunk}.");
        var spawn = chunks.Origin(chunk) + start.Local;
        var look = start.Heading == default ? GameStart.Facing(0) : Vector2.Normalize(start.Heading);
        var player = new PlayerMotion(spawn, look, PlayerMotion.RadiusFor(game.LeaderRecord?.Body, start.Set));
        var camera = new FollowCamera(spawn, look);
        var session = new GameSession(game, host, zone, player, camera, settings, menuHost, savesFolder, playing, combatHost);
        // A plugin's Lua that goes wrong is said with the session's other warnings, once each (docs/systems/lua.md).
        game.Lua.Warn = host.Warn;
        var trek = session.Trek;
        session.KeepPlayerBody();
        trek.Enter(chunk);
        chunks.Update(spawn);
        if (start.SetDown)
        {
            // The original makes the player's body at a new game's height, 10, and sets it down from on high. This puts him
            // on the highest ground below 1000, so a start anywhere works.
            var radius = player.Sphere.Radius;
            var above = spawn with { Y = 1000 };
            if (SpherePhysics.Sweep(zone.World, above, above - new Vector3(0, 2000, 0), radius, false, out var ground, out var normal))
            {
                player.Sphere.Position = ground + normal * radius;
                camera.Place(player.Sphere.Position, look);
            }
        }
        // A save loaded from the game's menu arrives as through a teleporter, which chooses the mode.
        var mode = start.Camera ?? FollowCamera.ModeFor(game.Plugins, chunk);
        if (mode == CameraMode.Interior)
            camera.Arrive(player.Sphere.Position, player.Sphere.Position, look, mode, null);
        trek.Begin();
        return session;
    }

    public GameState Game { get; }

    public TrekLoop Trek { get; }

    /// <summary>The zone engine trek's world is loaded in, which a cut-scene's stage is made from.</summary>
    public ZoneEngine Zone => Trek.Zone;

    /// <summary>
    /// The sky, trek's and every stage's (<see cref="ZoneEngine.Sky"/>): stepped after trek, a cut-scene or a battle ticks,
    /// its stars twinkling every tick, and chosen again as each world is built.
    /// </summary>
    public SkyDirector Sky => Zone.Sky;

    /// <summary>The cut-scene playing, in place of trek's world.</summary>
    public CutScene? Scene { get; private set; }

    /// <summary>The cut-scene's stage: its own zone engine (<see cref="ZoneEngine.Stage"/>).</summary>
    public ZoneEngine? Stage { get; private set; }

    /// <summary>The battle playing, in place of trek's world (<see cref="BeginBattle"/>).</summary>
    public Battle? Battle { get; private set; }

    /// <summary>
    /// What draws the battle playing from its recording (Start Early): it steps the battle as Combat Turns says and holds the frame drawn now
    /// (<see cref="BattleDrawing.Frame"/>), which the views draw, and the drawn camera.
    /// </summary>
    public BattleDrawing? Drawing { get; private set; }

    /// <summary>The battle's arena: a zone engine of its own on the Battle arenas (<see cref="ZoneEngine.Stage"/>).</summary>
    public ZoneEngine? Arena { get; private set; }

    /// <summary>
    /// The pause menu: its tabs, windows and presses (<see cref="Ui.PauseMenu"/>). It opens with the transition that opens it,
    /// Start's (<see cref="OpenMenu"/>), a container's loot, a script's shop or training, a battle's pause, a win's post-battle
    /// windows or the menu reopening after the credits or the Theatre (<see cref="Send"/>), is stepped each tick, and closes
    /// itself as its scroll rolls up, its ending carried out here (<see cref="MenuClosed"/>). Whoever draws it reads its state.
    /// </summary>
    public PauseMenu Menu { get; }

    /// <summary>Whether the pause menu is open, from the transition that opens it until it has rolled up.</summary>
    public bool MenuOpen => Menu.IsOpen;

    /// <summary>
    /// The stick's directions held, which repeat in the menus, popups, conversations, cut-scenes and combat's held menus
    /// (<see cref="StickRepeat"/>): whoever reads the controls presses and releases them here, and each tick repeats what's due.
    /// </summary>
    public StickRepeat Stick { get; } = new();

    /// <summary>
    /// What the battle just won gave, while its post-battle windows are up or about to be (game mode 6,
    /// <see cref="Transition.PostBattle"/>): the world is held, and trek is built again as they close.
    /// </summary>
    public BattleSpoils? PostBattle { get; private set; }

    /// <summary>
    /// A backdrop's or the help menu's page, from its opening until it has faded out (<see cref="TrekLoop.Backdrop"/>): made as
    /// trek's conversation shows one, shown each node, taking the presses (<see cref="TrekLoop.Press"/>), closed as the
    /// conversation ends, and stepped each tick. Whoever presents the game draws it.
    /// </summary>
    public BackdropPage? Backdrop => Trek.Backdrop;

    /// <summary>Whether a backdrop's or the help menu's page shows, or is still fading out.</summary>
    public bool BackdropShowing => Backdrop is not null;

    /// <summary>The credits rolling (<see cref="Transition.PlayCredits"/>), stepped each tick until they end (<see cref="CreditsEnded"/>).</summary>
    public CreditsShowing? Credits { get; private set; }

    /// <summary>Whether the credits are rolling.</summary>
    public bool CreditsRolling => Credits is not null;

    /// <summary>Whether the cinematic stands still where it is, not stepped, for a screenshot.</summary>
    public bool CinematicHeld { get; set; }

    /// <summary>The installed plugins' triggers, which the session fires its events on (roadmap 2.10).</summary>
    public Triggers Triggers => _triggers ??= LoadTriggers();

    /// <summary>Loads the triggers, and notes what's wrong with them for whoever's watching the log, as the game's own problems are noted.</summary>
    private Triggers LoadTriggers()
    {
        var triggers = Game.Triggers;
        foreach (var problem in triggers.Problems)
            _host.Warn(problem);
        return triggers;
    }

    /// <summary>The cinematic playing (<see cref="Transition.PlayCinematic"/>), stepped each tick until it ends (<see cref="CinematicEnded"/>).</summary>
    public CinematicShowing? Cinematic { get; private set; }

    /// <summary>The title screen, from <see cref="ShowTitle"/> until New Game begins the game or a save is chosen to load.</summary>
    public TitleScreen? Title { get; private set; }

    /// <summary>The title's fly-through's scenery: the Overworld's chunks about its camera, in a zone engine of its own (<see cref="ZoneEngine.Stage"/>).</summary>
    public ZoneEngine? Scenery { get; private set; }

    /// <summary>
    /// What runs, the highest that's up: a cinematic, the credits, the pause menu, a backdrop's page, a popup, a
    /// conversation, a cut-scene, a battle, else trek.
    /// </summary>
    public GameMode Mode =>
        Title is not null ? GameMode.Title
        : ShortPause is not null ? GameMode.ShortPause
        : Cinematic is not null ? GameMode.Cinematic
        : CreditsRolling ? GameMode.Credits
        : MenuOpen || PostBattle is not null ? GameMode.Menu
        : BackdropShowing ? GameMode.Backdrop
        : Trek.Use is { Popup: not null } ? GameMode.Popup
        : Trek.Conversation is not null ? GameMode.Conversation
        : Scene is not null ? GameMode.CutScene
        : Battle is not null ? GameMode.Combat
        : Menus.Up.Count > 0 ? GameMode.Custom
        : GameMode.Trek;

    /// <summary>Whether the world is held still: under the pause menu, a backdrop's page, the credits or a cinematic.</summary>
    public bool Held => Mode is GameMode.Menu or GameMode.Backdrop or GameMode.Credits or GameMode.Cinematic or GameMode.Title
        or GameMode.ShortPause || Menus.IsHeld && Scene is null && Battle is null;

    /// <summary>Whether trek steps this tick: nothing holds the world and no cut-scene or battle plays in its place.</summary>
    public bool TrekRuns => !Held && Scene is null && Battle is null;

    /// <summary>
    /// Whether trek's chunks follow the player or the free camera, which the runtime streams them by: not under a cut-scene's
    /// stage or a battle's arena, whose chunks stay as they loaded, and not through the post-battle windows, as trek's world
    /// went with the battle (<c>TrekLoop.Free</c>, <c>Combat.Exit</c>) and is built again only as the loot window closes
    /// (<c>PauseMenu.CloseToTrek</c>). Streamed under the windows, its chunks' sounds played there, where the original's are silent.
    /// </summary>
    public bool StreamsTrek => Scene is null && Battle is null && PostBattle is null && Title is null;

    /// <summary>What the session plays by of the player's settings: the last tick's, or those it started with.</summary>
    public SessionSettings Settings => _settings;

    /// <summary>How dense rain and snow fall, trek's, a stage's and an arena's: the settings', up to <see cref="Particles.WeatherParticles.MaxDensity"/>.</summary>
    public float PrecipitationDensity => Math.Clamp(_settings.PrecipitationDensity, 0, Particles.WeatherParticles.MaxDensity);

    /// <summary>
    /// Hands the settings on to what plays by them, the one place the core takes them in: the audio's volumes, the rain and
    /// snow of trek, a stage and an arena, the sky's placement, the player's pace and movement, how far wanderers step and a battle's
    /// spell auras. A stage, an
    /// arena and a battle made later take them as they're made, and the credits as they start.
    /// </summary>
    private void Apply()
    {
        var settings = _settings;
        Zone.Audio.Settings = settings;
        var density = PrecipitationDensity;
        Zone.Precipitation?.Density = density;
        Stage?.Precipitation?.Density = density;
        Arena?.Precipitation?.Density = density;
        Sky.Placement = settings.SkyPlacement;
        Trek.Player.Pace = settings.Pace;
        Trek.Player.Movement = settings.Movement;
        Trek.Wanderers.Reach = settings.WanderReach;
        Trek.Peaceful = settings.Peaceful;
        Trek.CameraStyle = settings.TrekCamera;
        Trek.EnhancedCamera.Tuning = settings.TrekTuning ?? TrekCameraTuning.Default;
        Trek.Wanderers.Movement = settings.Movement;
        Trek.DialogueCamera = settings.DialogueCamera ?? settings.Camera;
        Trek.DialogueTuning = settings.DialogueTuning;
        Scene?.Movement = settings.Movement;
        Battle?.Movement = settings.Movement;
        Battle?.Fx.Turns = settings.SpellAuras;
        Battle?.Pace = settings.Pace;
        Battle?.Turns = settings.CombatTurns;
        Battle?.AiMode = settings.BattleAi;
        if (Battle is { } battle)
        {
            battle.CombatCamera.Style = settings.Camera;
            battle.CombatCamera.Tuning = settings.CameraTuning ?? CameraTuning.Default;
        }
    }

    /// <summary>
    /// One 60 Hz tick: it counts in every mode (<see cref="GameState.CountTick"/>), then the mode that runs steps. A
    /// cinematic steps, holding everything, and ends itself; the credits step with the map's sounds going on under them and
    /// everything held still, and end themselves; under the pause menu and a backdrop's page the sounds go on the same. A
    /// cut-scene ticks on its stage; trek reopens the menu once it has faded in after the credits or the Theatre, then ticks.
    /// The sky steps after trek, a cut-scene or a battle, and its stars twinkle in every mode, last.
    /// </summary>
    /// <param name="settings">
    /// What this tick plays by of the player's settings, handed on before anything steps (<see cref="Apply"/>):
    /// <see cref="SessionSettings.Original"/> for the original's.
    /// </param>
    /// <param name="readInput">The player's controls, read only when trek or a battle's turn takes them.</param>
    /// <param name="frozen">Whether only time passes in trek, as while the free camera flies.</param>
    /// <param name="actors">A cut-scene's actors' animations, or null for one that has none yet.</param>
    public SessionStep Tick(SessionSettings settings, Func<PlayerInput> readInput, bool frozen, Func<CutSceneActor, IActorMotion?> actors)
    {
        // The game's audio first, its music and one-shots, and the clock what plays on is kept by (GameAudio.IsPlaying), so a session
        // with no runtime keeps it as the runtime's does.
        Zone.Audio.Step();
        BattleBudgets = null;
        if (settings != _settings)
        {
            _settings = settings;
            Apply();
        }
        KeepPlayerBody();
        // The title is before the game: no time is played on it (the original's Game.Init after the cards starts the game's afresh).
        if (Title is null)
            Game.CountTick();
        _frozen = frozen;
        StepStick();
        // The menu's tick, every tick, before the mode's: a frame of it while it's open, and once it has closed, how it ended,
        // carried out here.
        if (Menu.Step() is { } exit)
        {
            MenuClosed(exit);
            Trek.StepBackdrop();
            Sky.StepTwinkle();
            return SessionStep.MenuClosed;
        }
        MakeWay();
        var step = Step(readInput, frozen, actors);
        // A backdrop's page fades and pulses in every mode, after the mode's step: once it has faded out, it's gone from the next tick's mode.
        Trek.StepBackdrop();
        // The sky is drawn behind whatever holds the world, and its stars twinkle as it's drawn.
        Sky.StepTwinkle();
        return step;
    }

    /// <summary>
    /// A tick of the held directions: in the pause menu they repeat as its cursor's moves (<see cref="Ui.PauseMenu.Repeat"/>); in
    /// trek's popups, conversations and backdrops, in a cut-scene and in combat's held menus they repeat as presses; and where
    /// nothing has a cursor, what's held is forgotten, so the next doesn't start by repeating.
    /// </summary>
    private void StepStick()
    {
        switch (Mode)
        {
            case GameMode.Title when Title!.Repeats:
                Stick.Tick(Title.Repeat);
                break;
            case GameMode.ShortPause when ShortPause!.Repeats:
                Stick.Tick(ShortPause.Repeat);
                break;
            case GameMode.Menu:
                if (Menu.Repeats)
                    Stick.Tick(Menu.Repeat);
                break;
            case GameMode.Popup or GameMode.Conversation or GameMode.CutScene or GameMode.Backdrop or GameMode.Custom:
            case GameMode.Combat when Battle?.Menu is not null:
                Stick.Tick(direction => Press(direction));
                break;
            default:
                Stick.Clear();
                break;
        }
    }

    /// <summary>
    /// A press, to the mode that runs (<see cref="Mode"/>), as the original's modes each read the controller: a cinematic
    /// takes every press, B or Start skipping it, and the credits too, A, B or Start ending them; the pause menu takes its own
    /// (<see cref="Ui.PauseMenu.Press"/>); a battle's are <see cref="Combat.Battle.Press"/>; a cut-scene's its box's
    /// (<see cref="CutScene.Press(MenuAction)"/>); and trek's go to what's up in it, a backdrop's page, a popup or a
    /// conversation, else trek itself (<see cref="TrekLoop.Press"/>), where Start opens the pause menu (<see cref="OpenMenu"/>).
    /// Returns what the press came to, for whoever reads the controls to show.
    /// </summary>
    /// <param name="keyboard">Whether a keyboard key pressed it, which the pause menu's name entry hears differently (<see cref="Ui.PauseMenu.Press"/>).</param>
    public PressOutcome Press(MenuAction action, bool keyboard = false)
    {
        if (action == MenuAction.None)
            return PressOutcome.Ignored;
        switch (Mode)
        {
            case GameMode.Title:
                return Title!.Press(action, keyboard) ? PressOutcome.Taken : PressOutcome.Ignored;
            case GameMode.ShortPause:
                var taken = ShortPause!.Press(action);
                // Quit Game's answers leave at once; closing and Skip once the world has brightened back (ShortPause.Leaving).
                if (ShortPause.Ended is { Code: PauseExitCode.Quit or PauseExitCode.ToTitle } ended)
                    CloseShortPause(ended);
                return taken ? PressOutcome.Taken : PressOutcome.Ignored;
            case GameMode.Cinematic:
                // B skips at once; Start brings up the short pause, its cursor on Skip.
                if (action == MenuAction.Back)
                    Cinematic!.Player.Skip();
                else if (action == MenuAction.Start && Cinematic!.Player.Skippable)
                    OpenShortPause(ShortPauseOver.Cinematic);
                return PressOutcome.Taken;
            case GameMode.Credits:
                // The menu's go at A, B or Start, as 1.0's do. The ending's, which 1.0 has no way out of, take a cinematic's presses, so that an A too many doesn't end them.
                if (Credits!.Roll.Ending ? action == MenuAction.Back : action is MenuAction.Accept or MenuAction.Back or MenuAction.Start)
                    Credits.Roll.Skip();
                else if (Credits.Roll.Ending && action == MenuAction.Start)
                    OpenShortPause(ShortPauseOver.Credits);
                return PressOutcome.Taken;
            case GameMode.Menu:
                return Menu.Press(action, keyboard) ? PressOutcome.Taken : PressOutcome.Ignored;
            case GameMode.Combat:
                if (action == MenuAction.Start && Drawing!.PausesShort)
                {
                    OpenShortPause(ShortPauseOver.Battle);
                    return PressOutcome.Taken;
                }
                return Drawing!.Press(action) ? PressOutcome.Taken : PressOutcome.Ignored;
            case GameMode.CutScene:
                // The cut-scene's box takes no Start (1.0's cutScene_control_func has none): it brings up the short pause.
                if (action == MenuAction.Start)
                {
                    OpenShortPause(ShortPauseOver.CutScene);
                    return PressOutcome.Taken;
                }
                return Scene!.Press(action) ? PressOutcome.Taken : PressOutcome.Ignored;
            case GameMode.Custom:
                return PressMenus(action);
            case GameMode.Conversation when action == MenuAction.Start:
                // The box takes no Start (it was ignored): a conversation, as a cut-scene, brings up the short pause, trek held under it.
                OpenShortPause(ShortPauseOver.Conversation);
                return PressOutcome.Taken;
            default:
                var outcome = Trek.Press(action, _frozen);
                if (outcome == PressOutcome.MenuOpened)
                    OpenMenu();
                return outcome;
        }
    }

    /// <summary>
    /// The pointer on something drawn that has a cursor, as the mouse hovers or its wheel turns: <paramref name="on"/> says what, and
    /// <paramref name="at"/> which row, choice or key of it (<see cref="Pointed"/>). It's the one way the pointer moves the game's
    /// cursors, so a tape keeps all it did (docs/systems/recordings.md); a click is this, then <see cref="Press"/>. Whether what it was on is up.
    /// </summary>
    /// <param name="list">For a menu of a mod's own (<see cref="Pointed.Custom"/>), which of its lists the row is in.</param>
    public bool Point(Pointed on, int at, string? list = null)
    {
        switch (on)
        {
            case Pointed.Custom:
                return Mode == GameMode.Custom && list is not null && Menus.Top!.Point(list, at);
            case Pointed.Box:
                var box = Scene?.Box ?? Trek.Box;
                box.MoveCursor(at - box.Highlight);
                return true;
            case Pointed.Popup when Trek.Use.Popup is { Kind: MapObjects.TrekPopupKind.Choice } popup:
                popup.Choices.Point(at);
                return true;
            case Pointed.Backdrop when Backdrop is { } page:
                page.MoveCursor(at - page.Highlight);
                return true;
            case Pointed.BattleMenu when Battle?.Menu is { } held:
                held.Point(at);
                return true;
            case Pointed.Box or Pointed.Popup or Pointed.Backdrop or Pointed.BattleMenu or Pointed.BattleScroll:
                return false;
            default:
                return Mode == GameMode.Menu ? Menu.Point(on, at) : SystemUp?.Point(on, at) ?? false;
        }
    }

    /// <summary>The System tab's menu wherever one is up: the pause menu's, the title's or the short pause's.</summary>
    public SystemMenu? SystemUp => Mode switch
    {
        GameMode.Menu => Menu.System,
        GameMode.Title => Title!.Menu,
        GameMode.ShortPause => ShortPause!.Menu,
        _ => null,
    };

    /// <summary>
    /// An input bound at the options' Controls page's prompt (<see cref="OptionsMenu.Bind"/>), which takes the prompt down. Whether one was
    /// waiting.
    /// </summary>
    public bool Bind(string binding)
    {
        if (SystemUp is not { Page: SystemPage.Options, Options: { Prompt: not null } options })
            return false;
        options.Bind(binding);
        return true;
    }

    /// <summary>A direction pressed and held from now, by the stick, the D-pad or a key (<see cref="StickRepeat.Press"/>).</summary>
    public void Hold(MenuAction direction, bool repeats) => Stick.Press(direction, repeats);

    /// <summary>A direction held is let go.</summary>
    public void LetGo(MenuAction direction) => Stick.Release(direction);

    /// <summary>A click on a small portrait in the pause menu's Party windows: shows that member in one change (<see cref="Ui.PauseMenu.ShowMember"/>).</summary>
    public bool ShowMember(int steps) => Mode == GameMode.Menu && Menu.ShowMember(steps);

    /// <summary>The keys 1 to 4 in the pause menu's Party windows: shows the party's member in that place (<see cref="Ui.PauseMenu.ShowNthMember"/>).</summary>
    public bool ShowNthMember(int n) => Mode == GameMode.Menu && Menu.ShowNthMember(n);

    /// <summary>
    /// What the budgets of the battle's drawing came to in the tick just stepped (<see cref="BattleDrawing.Spent"/>), which a recording
    /// keeps on its tape; null if no battle's drawing ticked in it. Kept here past the battle's end, which takes the drawing with it.
    /// </summary>
    public DrawnBudgets? BattleBudgets { get; private set; }

    /// <summary>
    /// A replay's: what the budgets of the battle's drawing came to as played, for the tick about to be stepped, in place of the clock
    /// (<see cref="BattleDrawing.Tick"/>). Null in play.
    /// </summary>
    public DrawnBudgets? TapedBudgets { get; set; }

    /// <summary>
    /// Whether a battle's spells' visuals are drawn, and with them the sky's dimming as a spell is cast: all but under the runtime's
    /// <c>--spell-fx off</c>, a baseline. Only the drawing hangs on it: the visuals play in the core either way.
    /// </summary>
    public bool SpellFxDrawn { get; set; } = true;

    /// <summary>A menu host that plays nothing and can't save: a headless session's, unless a test gives it a recording one.</summary>
    private sealed class NoMenuHost : IPauseMenuHost
    {
        public static readonly NoMenuHost Instance = new();

        public void Cue(PauseMenuCue cue)
        {
        }

        public string? Save(string path) => "Saving isn't possible here.";
    }

    /// <summary>
    /// The mode that runs steps (<see cref="Tick"/>), and after trek, a cut-scene or a battle, the sky (<see cref="SkyDirector.Step"/>):
    /// not while the world is held, nor on the tick trek fades out into a cut-scene or a battle.
    /// </summary>
    private SessionStep Step(Func<PlayerInput> readInput, bool frozen, Func<CutSceneActor, IActorMotion?> actors)
    {
        switch (Mode)
        {
            case GameMode.Title:
                StepTitle();
                return SessionStep.Title;
            case GameMode.ShortPause:
                ShortPause!.Step(Stick.Held);
                if (ShortPause is { Left: true, Ended: { } left })
                    CloseShortPause(left);
                return SessionStep.ShortPaused;
            case GameMode.Cinematic:
                StepCinematic();
                return SessionStep.Cinematic;
            case GameMode.Credits:
                StepSounds();
                StepCredits();
                return SessionStep.Credits;
            case GameMode.Menu or GameMode.Backdrop:
                // The menu's frame keeps the map's sounds going, with everything held still (PauseMenu.Frame).
                StepSounds();
                return SessionStep.Held;
        }
        // Under a mod's menu the world stands still, and what a command of it said fades in and out over it.
        if (StepMenus())
        {
            StepSounds();
            Trek.Use.Step();
            // The box of the conversation that opened it fades out.
            Trek.Box.Step();
            return SessionStep.Held;
        }
        if (Scene is { } scene)
        {
            // The zone engine draws the stage, its sounds, weather and rain, as it draws trek (CutScene.Tick), under the stage's sky.
            scene.Tick(Stage!, Sky.Drawn, actors);
            Sky.Step();
            return scene.Over ? SessionStep.CutSceneOver : SessionStep.CutScene;
        }
        if (Battle is not null)
        {
            // The battle steps as Combat Turns says, and a tick of it is drawn (Start Early).
            var ran = Drawing!.Tick(Arena!, Sky.Drawn, readInput, TapedBudgets);
            BattleBudgets = Drawing.Spent;
            // Combat's states 14 and 27: the pause menu, mode 3.
            if (ran is BattleStep.Paused pause && !MenuOpen)
                Send(new Transition.PauseBattle(pause.PartyTab, pause.CanFlee));
            // A cast dims the sky for a while (CombatSpellFx.DimSky), where spells' visuals are drawn, as it's drawn.
            Sky.Dim = SpellFxDrawn ? Drawing.Frame.SkyDim : 1;
            Sky.Step();
            if (ran is not BattleStep.Ended ended)
                return SessionStep.Combat;
            _battleEnd = ended.Outcome;
            return SessionStep.CombatOver;
        }
        if (_reopen is { } reopen && !Trek.CutSceneFade.Fading)
        {
            _reopen = null;
            Send(reopen);
        }
        _trekZones = true;
        var trek = Trek.Tick(readInput, frozen);
        if (trek is TrekStep.Ran or TrekStep.Frozen)
            Sky.Step();
        return trek switch
        {
            TrekStep.CutScene => SessionStep.CutSceneCued,
            TrekStep.Battle => SessionStep.BattleCued,
            TrekStep.Frozen => SessionStep.Frozen,
            _ => SessionStep.Trek,
        };
    }

    /// <summary>
    /// Shows the title screen (<c>Title.Frame</c>, then game mode 0xF), over a new game's session: trek's world goes and its music with
    /// it, the title's music starts, and the intro cards play if <paramref name="cards"/>, then the fly-throughs from
    /// <paramref name="place"/> behind the logo. The title then runs until New Game begins this game or a save is chosen to load.
    /// </summary>
    /// <param name="skippable">Whether A, B or Start skip the cards: the port's, with a saved game to load.</param>
    /// <param name="listSaves">Lists the saves for the load screen; <see cref="SaveSlot.List"/> by default.</param>
    public void ShowTitle(bool cards, bool skippable, int place = 0, Func<string, IReadOnlyList<SaveSlot>>? listSaves = null)
    {
        Trek.Free();
        // The title's music plays from the cards on, looped at the music volume (Title.StartMusic, 0x8001b0b0), and the scenery's
        // chunks don't play their music objects (Audio.StartChunk on Zones.Mode 2).
        Zone.Audio.StopMusic();
        Zone.Audio.Music = Game.Sounds.TitleMusic;
        Zone.Sounds.SkipsMusic = true;
        _trekZones = false;
        Title = new TitleScreen(Game,
            () =>
            {
                var menu = SystemMenu.ForTitle(Game.Plugins, _playerSettings, Game.Party, _savesFolder, listSaves, Game.Flags.Get,
                    screen: () => _menuHost.Screen);
                menu.Cheat = (name, _) => Triggers.IsCode(name);
                if (_menuHost is ITitleHost title)
                {
                    menu.Version = title.Release is { } release ? $"HBHT {release}" : null;
                    menu.NewerRelease = () => title.NewerRelease;
                    if (title.HasModsPage)
                        menu.OfferMods();
                }
                return menu;
            },
            sound => _menuHost.Cue(new MenuSoundCue(sound)), cards, skippable, place);
        Send(new Transition.ShowTitle(Title));
    }

    /// <summary>
    /// A tick of the title: its cards, or its fly-through and menu. A fly-through starting builds its scenery; the scenery's chunks
    /// follow the camera and play their sounds, under the sky at a new game's noon. Once the title has faded out, it ends
    /// (<see cref="EndTitle"/>).
    /// </summary>
    private void StepTitle()
    {
        var title = Title!;
        title.Step(Stick.Held);
        if (title.CardsSkipped > 0)
            Zone.Audio.AdvanceMusic(title.CardsSkipped);
        if (title.FlycamStarted && title.Flycam is { } flycam)
            StartScenery(flycam);
        if (Scenery is { } scenery)
        {
            scenery.Chunks.Update(title.Camera.Position);
            scenery.Listen();
            scenery.StepSounds(title.Camera.Aim);
            Sky.Step();
        }
        if (title.TakeExit() is { } exit)
            EndTitle(exit);
    }

    /// <summary>
    /// A fly-through's scenery (<c>Title.StartScenery</c>): the last's goes, and its map set's chunks load about its chunk in a zone
    /// engine of its own, under that chunk's sky.
    /// </summary>
    private void StartScenery(TitleFlycam flycam)
    {
        EndScenery();
        if (Game.Plugins.TryGet<ChunkRecord>(flycam.Chunk) is not { } chunk || Game.Plugins.TryGet<MapSetRecord>(chunk.MapSet) is not { } set)
        {
            _host.Warn($"The title's fly-through is over {flycam.Chunk}, which no plugin has.");
            return;
        }
        var zone = Scenery = Zone.Stage(set);
        var centre = set.Origin(chunk.Row, chunk.Column) + new Vector3(set.CellSize / 2, 0, set.CellSize / 2);
        Title!.Look(centre, centre + Vector3.UnitX);
        zone.Camera = Title.Camera;
        zone.Chunks.Update(centre);
        Sky.ClearSky();
        Sky.Enter(chunk);
        Sky.Apply();
        // The animation's coordinates are from its origin cell's corner, which needn't have a chunk.
        Send(new Transition.StartTitleScenery(flycam, zone, set.Origin(flycam.Origin.Row, flycam.Origin.Column)));
    }

    /// <summary>The fly-through's scenery goes (<c>Title.FreeScenery</c>, <c>0x80055698</c>).</summary>
    private void EndScenery()
    {
        if (Scenery is not { } scenery)
            return;
        Scenery = null;
        scenery.End();
        Send(new Transition.EndTitleScenery());
    }

    /// <summary>
    /// The title has faded out (<c>Title.Leave</c>): its scenery and music go. New Game names the leader and begins this game, trek built where
    /// it arrives and the opening playing over it (<see cref="StartNewGame"/>); a save chosen goes to the host to load, the title standing
    /// as it was until it does.
    /// </summary>
    private void EndTitle(PauseExit exit)
    {
        if (exit is { Code: PauseExitCode.Load, SavePath: { } path })
        {
            Send(new Transition.LoadGame(path));
            return;
        }
        if (exit.Code == PauseExitCode.Quit)
        {
            Send(new Transition.Quit());
            return;
        }
        if (exit is { Code: PauseExitCode.Restart, Renderer: { } renderer })
        {
            Send(new Transition.Restart(renderer, FromTitle: true));
            return;
        }
        if (exit.Code == PauseExitCode.Update)
        {
            Send(new Transition.InstallUpdate());
            return;
        }
        if (exit.Code == PauseExitCode.Mods)
        {
            Send(new Transition.ShowMods());
            return;
        }
        if (exit.Name is { } name)
            Game.Party.NameLeader(name);
        EndScenery();
        Title = null;
        Zone.Audio.StopMusic();
        Zone.Sounds.SkipsMusic = false;
        Sky.ClearSky();
        Send(new Transition.EndTitle());
        Trek.Resume();
        Send(new Transition.ResumeTrek());
        StartNewGame();
    }

    /// <summary>The map's sounds, while the world is held still: trek's, not a stage's or an arena's.</summary>
    private void StepSounds()
    {
        if (Scene is null && Battle is null && Title is null)
            Trek.StepSounds();
    }

    /// <summary>A tick of the cinematic, unless it's held for a screenshot, and its end once it has ended.</summary>
    private void StepCinematic()
    {
        if (CinematicHeld)
            return;
        var player = Cinematic!.Player;
        player.Step();
        if (player.Ended)
            CinematicEnded();
    }

    /// <summary>A tick of the credits, and their end once they've ended.</summary>
    private void StepCredits()
    {
        var roll = Credits!.Roll;
        roll.Step();
        if (roll.Ended)
            CreditsEnded();
    }

    /// <summary>
    /// The cued cut-scene begins (<c>clear_HUD_elements</c>, then <c>DialogueModeInitPrescripted</c>): trek's world goes,
    /// the zone engine starts again with its particles emptied, and the stage's 3×3 loads in a zone engine of its own,
    /// without wanderers, asking for its own music, its rain about the cut-scene's camera; then the script starts.
    /// </summary>
    public void BeginCutScene()
    {
        StartCutScene(Trek.BeginCutScene());
    }

    /// <summary>A cut-scene starts on its stage, trek's world having gone (<see cref="BeginCutScene"/>).</summary>
    private void StartCutScene(CutSceneLaunch launch)
    {
        var (script, start, stageRef) = launch;
        Zone.Particles?.Clear();
        if (CutSceneStage.For(Game.Plugins, stageRef, Trek.Chunks.World) is not { } stage)
        {
            Send(new Transition.Say($"{script.Id} plays in a chunk no plugin has."));
            Send(new Transition.EndCutScene(null));
            ResumeTrek();
            return;
        }
        // The stage's chunks play their sounds and light its actors, and its map set and chunk ask for their music
        // (InitZoneEngine); its rain falls about the cut-scene's camera.
        var zone = Stage = Zone.Stage(stage.Set);
        zone.Precipitation?.Density = PrecipitationDensity;
        zone.RequestMusic(stage.Chunk);
        zone.Chunks.Update(stage.Origin + new Vector3(stage.Set.CellSize / 2, 0, stage.Set.CellSize / 2));
        if (_trekZones)
            zone.EnterRegion(stage.Chunk);
        var scene = Scene = new CutScene(Game, script, start, stage, _relay) { Movement = _settings.Movement, IsDissolvedFrom = () => Triggers.GoesOnToDissolve(Game, GameEvents.ScriptEnded, script.Id) };
        zone.Camera = scene.Camera;
        scene.Start();
        Send(new Transition.StartCutScene(scene, zone));
    }

    /// <summary>
    /// The cut-scene is over (<c>load_one_of_two_cinematics</c>): its stage goes, trek starts again where the player stood
    /// (<c>initGameTrek</c>), and its script's end is carried out, as a conversation's is.
    /// </summary>
    public void EndCutScene()
    {
        var scene = Scene ?? throw new InvalidOperationException("No cut-scene is playing.");
        Scene = null;
        // The stage's zone engine ends, and its pool with the rain; the weather drawn carries on into trek.
        Stage!.End();
        Stage = null;
        foreach (var problem in scene.Problems)
            _host.Warn(problem);
        Send(new Transition.EndCutScene(scene));
        // CutScene.Free's ending kinds, as the base plugin's triggers: the game over, Roog's cinematic and the ending's,
        // in place of trek.
        if (Fire(GameEvents.ScriptEnded, scene.Runner.Script.Id))
            return;
        if (scene.Runner.Ending is null or { Kind: ScriptEndKind.Ended } && Chained() is { } next)
        {
            StartCutScene(next);
            return;
        }
        ResumeTrek();
        if (scene.Runner.Ending is { } ending)
        {
            var chunk = scene.Stage.Chunk;
            Trek.CarryOut(
                Transition.AfterScript(Game, ending, ending.Speaker, (chunk.Id, chunk.Terrain)));
        }
    }

    /// <summary>
    /// The cut-scene a cut-scene's end chains into, in place of trek (<c>CutScene.Free</c>'s last check, <c>0x80051810</c>):
    /// while trek starts again at a named place (<see cref="TrekLoop.AtPlace"/>), the first script object, in the map's
    /// order, of the chunk the player stands in, that's tangible, holds his place within its radius and whose
    /// <see cref="MapObject.Enabled"/> holds (<c>0x800113bc</c>), whether it was active or not. So Oriana's first cut-scene after
    /// the Goblin Ambush leads straight into the next, and the screen goes from one to the other without trek between.
    /// </summary>
    private CutSceneLaunch? Chained()
    {
        var at = Trek.Player.Sphere.Position;
        if (!Trek.AtPlace || Trek.Chunks.ChunkAt(at) is not { } chunk)
            return null;
        var map = chunk;
        var local = at - Trek.Chunks.Origin(chunk);
        foreach (var dialogue in map.Objects.OfType<ScriptObject>())
        {
            if (!dialogue.Tangible || Vector3.Distance(dialogue.Position, local) > dialogue.Radius
                || dialogue.Enabled is { } gate && !Game.Flags.Holds(gate))
                continue;
            // The original starts any script there; every one the data reaches is a cut-scene with a stage.
            return CutSceneLaunch.Of(Game.Plugins, dialogue, map.ObjectId(dialogue));
        }
        return null;
    }

    /// <summary>Trek comes back where the player stood, its world built again and the screen fading in (<see cref="TrekLoop.Resume"/>).</summary>
    private void ResumeTrek()
    {
        Trek.Resume();
        Send(new Transition.ResumeTrek());
    }

    /// <summary>Asks trek for a cut-scene, unless one or a battle is playing (<see cref="TrekLoop.Cue"/>).</summary>
    public void Cue(CutSceneLaunch launch)
    {
        if (Scene is null && Battle is null)
            Trek.Cue(launch);
    }

    /// <inheritdoc cref="Cue(CutSceneLaunch)"/>
    public void Cue(ScriptRecord script, ScriptStart start, RecordId stage) => Cue(new CutSceneLaunch(script, start, stage));

    /// <summary>Asks trek for a battle, unless one or a cut-scene is playing (<see cref="TrekLoop.CueBattle"/>).</summary>
    public void CueBattle(BattleSetup setup)
    {
        if (Scene is null && Battle is null)
            Trek.CueBattle(setup);
    }

    /// <summary>
    /// The last battle's arena, which a terrain choosing none keeps (<see cref="BattleSetup.ChooseArena"/>): before any, the combat record's
    /// default (the original's arena 0).
    /// </summary>
    private RecordId? _lastArena;

    /// <summary>
    /// The cued battle begins (<c>Combat.Init</c>, <c>0x80022D1C</c>): trek's world goes, the zone engine starts again with
    /// its particles emptied, on the Battle arenas about the battle's arena, without wanderers, asking for the map set's
    /// music; and the battle is set up on it (<see cref="Combat.Battle.Begin"/>), fading in.
    /// </summary>
    public void BeginBattle()
    {
        var setup = Trek.BeginBattle();
        Zone.Particles?.Clear();
        var number = setup.Arena ?? setup.ChooseArena(Game.Plugins, Game.Random.Combat) ?? _lastArena
            ?? Game.Plugins.Singleton<CombatRecord>().DefaultArena;
        if (Combat.Arena.For(Game.Plugins, number) is not { } arena)
        {
            Send(new Transition.Say($"The arena {number} is in no plugin."));
            Trek.Resume();
            Send(new Transition.ResumeTrek());
            return;
        }
        _lastArena = number;
        var zone = Arena = Zone.Stage(arena.Set);
        _trekZones = false;
        zone.Precipitation?.Density = PrecipitationDensity;
        zone.RequestMusic(arena.Chunk);
        zone.Chunks.Update(arena.Origin + Combat.Battle.ZonePoint);
        _battleEnd = BattleOutcome.None;
        // It's drawn from its recording (Start Early): the battle's one-offs reach the host, and the bodies' sounds the audio, as each tick
        // is drawn.
        var drawing = Drawing = BattleDrawing.Begin(zone, _combatHost, host => Combat.Battle.Begin(Game, setup, arena, zone.World, host, zone.Visible));
        var battle = Battle = drawing.Battle;
        battle.Fx.Turns = _settings.SpellAuras;
        battle.Searches = Searches;
        battle.Play(_settings);
        battle.CombatCamera.Style = _settings.Camera;
        battle.CombatCamera.Tuning = _settings.CameraTuning ?? CameraTuning.Default;
        zone.Camera = drawing.Camera;
        foreach (var line in battle.Problems)
            _host.Warn(line);
        Send(new Transition.StartedBattle(battle, zone));
    }

    /// <summary>
    /// The battle is over (<c>Combat.Exit</c>, <c>0x80023060</c>): its music is cut and its arena goes, the triggers on
    /// <see cref="GameEvents.BattleEnded"/> go off (the Goblin Ambush's end, the Shadow's cinematic after a merge), what it put on the
    /// party comes off and the dead leave it (<see cref="Combat.Battle.Leave"/>). Then as it ended: won, the post-battle windows
    /// (<see cref="Transition.PostBattle"/>), after which what a trigger took over with plays, or trek comes back; otherwise what a
    /// trigger took over with plays at once; lost, the game over (<see cref="PlayGameOver"/>); else trek starts again
    /// (<see cref="TrekLoop.Resume"/>), fading in where the battle began, where a trigger said (<see cref="ScriptOp.TrekReturnTo"/>), or
    /// having fled, at the farthest breadcrumb.
    /// </summary>
    public void EndBattle()
    {
        var battle = Battle ?? throw new InvalidOperationException("No battle is playing.");
        Battle = null;
        Drawing?.End();
        Drawing = null;
        // Combat.Exit (0x80023060) frees the arena with FreeZoneEngine(0), which cuts the battle's music (Bgm.Stop(1)) whatever the
        // outcome: the post-battle windows are silent but for their own sounds, and trek's music starts over as it fades in.
        Arena!.Audio.StopMusic();
        Arena.End();
        Arena = null;
        Send(new Transition.EndBattle(battle));
        // Combat.Exit's branch for the Goblin Ambush comes before the effects come off, and the triggers carry it.
        var takeover = Triggers.Fire(Game, GameEvents.BattleEnded, battle.Setup.EncounterFlag, _host.Warn, _relay,
            outcome: _battleEnd, returnTo: r => Trek.Keep(r.Place, r.Position, r.Heading));
        battle.Leave();
        if (_battleEnd == BattleOutcome.Won && battle.Spoils is { } spoils)
        {
            // The windows are silent but for their own sounds: the map's went with the arena, nothing streams trek's again
            // under them (StreamsTrek), and the rain loop, which the port carries on, is hushed till trek steps it again.
            Zone.WeatherSounds.Hush();
            PostBattle = spoils;
            _afterWindows = takeover;
            Send(new Transition.PostBattle(spoils));
            return;
        }
        // Combat.StateShadowMerge returns game mode 0xE: the Shadow's cinematic, which a trigger carries, then trek where it began.
        if (takeover is not null && TakeOver(takeover, GameEvents.BattleEnded))
            return;
        if (_battleEnd == BattleOutcome.Lost)
        {
            PlayGameOver();
            return;
        }
        Trek.Resume(fled: _battleEnd == BattleOutcome.Fled);
        Send(new Transition.ResumeTrek());
    }

    /// <summary>What a trigger on <see cref="GameEvents.BattleEnded"/> took over with after a win, which plays once its windows close.</summary>
    private ScriptOp? _afterWindows;

    /// <summary>
    /// The game over (<c>Combat.StartGameOverScript</c>, <c>0x8001F860</c>, then mode <c>0xC</c>): its script plays as a cut-scene,
    /// started from its script object in the Dreamscape's map (<see cref="CombatRecord.GameOver"/>), and its end is the game's
    /// (<see cref="EndCutScene"/>). The battle has already healed the party's leader.
    /// </summary>
    private void PlayGameOver()
    {
        if (Game.Plugins.Singleton<CombatRecord>().GameOver is { } gameOver
            && ChunkRecord.Find(Game.Plugins, gameOver.ScriptObject) is ScriptObject dialogue
            && Game.Plugins.TryGet<ScriptRecord>(dialogue.Plays) is { } script
            && CutSceneLaunch.Of(script, dialogue, gameOver.ScriptObject) is { } launch)
        {
            StartCutScene(launch);
            return;
        }
        Send(new Transition.GameOver());
    }

    /// <summary>
    /// The short pause, while it's up (<see cref="Ui.ShortPause"/>): the port's, the user's (Dec 6, 2026), Start where the pause menu has
    /// nothing to offer, in a battle drawn off the player's turn, a cinematic or a cut-scene. What it's over isn't stepped while it's up,
    /// and isn't drawn onward, and the sounds timed to it hold with it (<see cref="Audio.GameAudio.Hold"/>); the music plays on, as under
    /// the pause menu, but a cinematic's, which is its own sound. The rules never see it.
    /// </summary>
    public ShortPause? ShortPause { get; private set; }

    /// <summary>Brings the short pause up over what runs, holding it and its sounds where they are.</summary>
    private void OpenShortPause(ShortPauseOver over)
    {
        ShortPause = new ShortPause(over,
            rows =>
            {
                var menu = SystemMenu.ForShortPause(Game.Plugins, _playerSettings, Game.Party, _savesFolder, rows, isSet: Game.Flags.Get,
                    screen: () => _menuHost.Screen);
                menu.Cheat = (name, show) => EnterCheat(name, show);
                return menu;
            },
            Game.Sounds.Menu, sound => _menuHost.Cue(new MenuSoundCue(sound)));
        Zone.Audio.Hold();
    }

    /// <summary>
    /// The short pause has closed: what it held goes on from the tick it was up on, its sounds with it; Skip skips the cinematic or the credits, and
    /// Quit Game's answer leaves the game or goes to the title, as the pause menu's does.
    /// </summary>
    private void CloseShortPause(PauseExit exit)
    {
        ShortPause = null;
        Zone.Audio.Release();
        switch (exit.Code)
        {
            case PauseExitCode.Skip:
                Cinematic?.Player.Skip();
                Credits?.Roll.Skip();
                break;
            case PauseExitCode.Quit:
                Send(new Transition.Quit());
                break;
            case PauseExitCode.ToTitle:
                Send(new Transition.ToTitle());
                break;
        }
    }

    /// <summary>
    /// Start in trek: the pause menu opens (<see cref="Transition.OpenMenu"/>), on a tab or the one it last showed, unless
    /// trek is going through a teleporter or fading into a cut-scene or a battle, when the press is dead
    /// (<c>Actor::Move</c>), or something else runs.
    /// </summary>
    public void OpenMenu(PauseTab? tab = null)
    {
        if (CanOpenMenu)
            Send(new Transition.OpenMenu(tab));
    }

    /// <summary>
    /// The game has come back in trek from a change of renderer: the pause menu opens at the options' Renderer, saying whether Godot
    /// started the renderer asked for (<see cref="Ui.SystemMenu.ShowRestarted"/>). False if trek can't open the menu now.
    /// </summary>
    public bool OpenRestarted(Renderer asked, Renderer running)
    {
        if (!CanOpenMenu)
            return false;
        Send(new Transition.OpenMenu(PauseTab.System, (asked, running)));
        return true;
    }

    private bool CanOpenMenu => Mode == GameMode.Trek && TrekSettled;

    /// <summary>Whether trek is under way with nothing it's about to turn into: no teleporter, and no cut-scene or battle it fades to or from.</summary>
    private bool TrekSettled => !Trek.Teleporting && Trek.Cued is null && !Trek.CutSceneFade.Fading;

    /// <summary>
    /// Whether the game can be saved now, whoever asks: in trek, as every save of the original is made, where its menu could open, or
    /// under that menu. A save keeps none of what else may be up, so not in a battle, its windows after it, a cut-scene, a conversation, a
    /// shop, training or loot, whose pile, with what must be taken from it, would be lost.
    /// </summary>
    public bool CanSave => Battle is null && Scene is null && PostBattle is null && TrekSettled && !Menus.IsWaiting
        && (Mode == GameMode.Trek || (Mode == GameMode.Menu && !Menu.TabsLocked));

    /// <summary>
    /// Writes the game to a save file, with where the player stands: the System tab's Save, the quick save and a change of renderer's.
    /// Returns why it couldn't (<see cref="CanSave"/>), or null.
    /// </summary>
    public string? Save(string path)
    {
        if (!CanSave)
            return "The game can't be saved now.";
        try
        {
            if (!NotePlace())
                return "The player isn't in a chunk.";
            Game.Label = null;
            SaveFile.Write(path, Game.Save());
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _relay.Warn(e.ToString());
            return e.Message;
        }
    }

    /// <summary>The loot window opens on a pile, as a container's does (<see cref="Transition.OpenLoot"/>).</summary>
    public void OpenLoot(ItemPile loot, int gold) => Send(new Transition.OpenLoot(loot, gold));

    /// <summary>Opens training with <paramref name="trainer"/>, as a script's Train command does.</summary>
    public void OpenTraining(Characters.Trainer trainer) => Send(new Transition.OpenTraining(trainer));

    /// <summary>
    /// The pause menu has rolled up (<see cref="Ui.PauseMenu.Step"/>): the game carries on as the menu's exit
    /// says (<see cref="PauseExit"/>): the party camps, the help menu's script starts, the credits roll, the Theatre's cinematic
    /// plays or a save is loaded; the post-battle windows close to trek, and combat's pause goes back to its turn or flees.
    /// An exit the game doesn't allow as it stands only closes the menu: one of trek's from a battle's pause or its windows after it, a
    /// restart where the game can't be saved (<see cref="CanSave"/>), a cinematic that isn't in the Theatre yet, or fleeing where the
    /// party can't (<see cref="Battle.Unpause"/>).
    /// </summary>
    public void MenuClosed(PauseExit exit)
    {
        Menu.Discard();
        // Quit Game leaves the game as it stands, in trek or a battle, and the host ends it.
        if (exit.Code is PauseExitCode.Quit or PauseExitCode.ToTitle)
        {
            Send(exit.Code == PauseExitCode.Quit ? new Transition.Quit() : new Transition.ToTitle());
            return;
        }
        // A change of renderer: the host saves the game as it stands and restarts on it.
        if (exit is { Code: PauseExitCode.Restart, Renderer: { } renderer } && CanSave)
        {
            Send(new Transition.Restart(renderer, FromTitle: false));
            return;
        }
        // Trek's world is freed while a battle plays.
        if (Battle is null)
            Trek.MenuClosed();
        if (PostBattle is not null)
        {
            // The loot window closes to trek (PauseMenu.CloseToTrek): built again where the battle began, fading in, unless a trigger on
            // the battle's end took over.
            PostBattle = null;
            if (_afterWindows is { } after)
            {
                _afterWindows = null;
                if (TakeOver(after, GameEvents.BattleEnded))
                    return;
            }
            Trek.Resume();
            Send(new Transition.ResumeTrek());
            return;
        }
        if (Battle is { } battle)
        {
            // Combat's pause menu returns to the state it paused, or flees (state 16).
            battle.Unpause(exit.Code == PauseExitCode.Flee);
            return;
        }
        switch (exit.Code)
        {
            case PauseExitCode.Camp:
                Send(new Transition.Camp(Trek.Camp()));
                break;
            case PauseExitCode.Help:
                Trek.ShowBackdrop(Game.Plugins.Get<ScriptRecord>(Game.Plugins.Singleton<GameRecord>().Help));
                break;
            case PauseExitCode.Credits:
                PlayCredits(Game.Plugins.Singleton<CreditsRecord>(), ending: false, fromMenu: true);
                break;
            case PauseExitCode.Theatre when exit.Cinematic is { } cinematic && CinematicPlayer.InTheatre(cinematic, Game.Flags.IsSet):
                PlayCinematic(cinematic, fromTheatre: true);
                break;
            case PauseExitCode.Load when exit.SavePath is { } path:
                Send(new Transition.LoadGame(path));
                break;
        }
    }

    /// <summary>
    /// Hands a transition to the host, opening the pause menu first on the ones that open it (<see cref="Menu"/>): Start's, a
    /// container's loot, a script's shop or training, a battle's pause, a win's post-battle windows and the menu reopening, so
    /// the menu is open, and the mode is its, as the host hears of them.
    /// </summary>
    private void Send(Transition next)
    {
        switch (next)
        {
            case Transition.OpenMenu { Restarted: var (asked, running) }:
                Menu.OpenRestarted(asked, running);
                break;
            case Transition.OpenMenu open:
                Menu.Open(open.Tab);
                break;
            case Transition.OpenLoot loot:
                Menu.OpenLoot(loot.Loot, loot.Gold);
                break;
            case Transition.OpenShop shop:
                Menu.OpenShop(shop.Shop);
                break;
            case Transition.OpenTraining training:
                Menu.OpenTraining(training.Trainer);
                break;
            case Transition.PauseBattle pause:
                Menu.OpenCombat(pause.PartyTab, pause.CanFlee, Battle?.Current is { Controlled: false } turn ? turn.Sheet : null);
                break;
            case Transition.PostBattle won:
                Menu.OpenPostBattle(won.Spoils);
                break;
            case Transition.ReopenMenu { Theatre: true }:
                Menu.OpenTheatre();
                break;
            case Transition.ReopenMenu:
                Menu.Open();
                break;
            // The sky as each world is built and goes (FreeZoneEngine leaves none up): a stage's or an arena's chunk chooses
            // its own at once, a cut-scene's scenery fog ignoring the weather, and trek's chooses again as it's built.
            case Transition.StartCutScene start:
                Sky.ClearSky();
                Sky.Enter(start.Scene.Stage.Chunk);
                Sky.CutScene = true;
                Sky.Apply();
                break;
            case Transition.EndCutScene:
                Sky.ClearSky();
                Sky.CutScene = false;
                break;
            case Transition.StartedBattle started:
                Sky.ClearSky();
                Sky.Enter(started.Battle.Arena.Chunk);
                Sky.Apply();
                break;
            case Transition.EndBattle:
                Sky.Dim = 1;
                Sky.ClearSky();
                break;
            case Transition.ResumeTrek:
                Sky.Apply();
                break;
        }
        _host.Transition(next);
    }

    /// <summary>
    /// Trek's host as the session gives it: everything passes to the host that presents the game, and on the way the session
    /// opens the menu on the transitions that open it (<see cref="Send"/>).
    /// </summary>
    private sealed class Relay(GameSession session, ITrekHost host) : ITrekHost
    {
        public void Transition(Transition next) => session.Send(next);

        public void ConversationChanged() => host.ConversationChanged();

        public void Arrived() => host.Arrived();

        public IRootMotion Motion(Wanderer wanderer) => host.Motion(wanderer);

        public void Animate(LoadedMap map, SceneObject actor, int request) => host.Animate(map, actor, request);

        public void Changed(LoadedMap map, SceneObject scene) => host.Changed(map, scene);

        public void PutOut(LoadedMap map, SceneObject scene) => host.PutOut(map, scene);

        public void GatedAgain(IReadOnlyList<(LoadedMap Map, IReadOnlyList<SceneObject> Scenery)> changed) => host.GatedAgain(changed);

        public void Log(string text) => host.Log(text);

        public void Warn(string text) => host.Warn(text);

        /// <summary>
        /// A script's cue: its sounds play as one-shots (<see cref="Audio.ScriptSounds"/>), as the menus' do, and the host hears every cue,
        /// the rest being the cut-scene's to carry out.
        /// </summary>
        public void Cue(ScriptCue cue)
        {
            if (cue is SoundCue sound && Audio.ScriptSounds.For(session.Game.Sounds, sound) is { } play)
                session.Zone.Audio.Play(play);
            host.Cue(cue);
        }
    }

    /// <summary>
    /// Plays a cinematic (<c>Cinematic.Load</c>), unless one is playing, the party leader's name in its captions where
    /// they say so: from the Theatre, the menu reopens on its page after it. Trek's world may have gone for it, under a
    /// battle (the Shadow's merge) or a cut-scene; it's built again after.
    /// </summary>
    public void PlayCinematic(CinematicRecord cinematic, bool fromTheatre)
    {
        if (Cinematic is not null)
            return;
        Cinematic = new CinematicShowing(new CinematicPlayer(cinematic, Game.PlayerName ?? ""), fromTheatre);
        // Every sound stops, and trek's music with them, so it starts again from its beginning after.
        Zone.Audio.Music = null;
        Zone.Audio.StopAll();
        Send(new Transition.PlayCinematic(cinematic));
    }

    /// <summary>
    /// The cinematic has ended (<c>Cinematic.EndCase</c>, <c>0x80053c20</c>): its picture and music go
    /// (<see cref="Transition.EndCinematic"/>), and its done flag is set however it ended, from the Theatre too. In the
    /// story, what follows it is the triggers' on <see cref="GameEvents.CinematicEnded"/>: the opening's script, Roog's True
    /// Name, the ending's credits. Unless one takes over, trek comes back where the player stood, its music asked for again
    /// and the screen fading in from black, its world built again if it had gone; from the Theatre, the menu reopens on its
    /// page once it has (trek's state 8).
    /// </summary>
    private void CinematicEnded()
    {
        var (player, fromTheatre) = Cinematic ?? throw new InvalidOperationException("No cinematic is playing.");
        Cinematic = null;
        var cinematic = player.Cinematic;
        Send(new Transition.EndCinematic(cinematic));
        Game.Flags.TrySet(cinematic.Done, true);
        if (!fromTheatre)
        {
            var placed = false;
            if (Fire(GameEvents.CinematicEnded, cinematic.Id, () => placed = true))
                return;
            // A trigger that had trek come back somewhere goes on to a scene there as a cut-scene's end does, with no trek between: the port's, for the restored farewells.
            if (placed && !Zone.WorldLoaded && Chained() is { } next)
            {
                StartCutScene(next);
                return;
            }
        }
        var freed = !Zone.WorldLoaded;
        Trek.Resume();
        if (freed)
            Send(new Transition.ResumeTrek());
        if (fromTheatre)
            _reopen = new Transition.ReopenMenu(Theatre: true);
    }

    /// <summary>
    /// Rolls the credits (<c>Credits.Start</c>) over the world held still, on a screen as tall as the UI's: the ending's,
    /// which end the game, or the menu's, after which the menu reopens.
    /// </summary>
    private void PlayCredits(CreditsRecord credits, bool ending, bool fromMenu)
    {
        Credits = new CreditsShowing(new CreditsRoll(credits, _settings.UiLines, ending), fromMenu);
        // Their music from its start at the music volume, in the middle, and the game's own muted, not stopped, until they end.
        var audio = Zone.Audio;
        _creditsMusic = audio.Start(Game.Sounds.CreditsMusic, Audio.GameAudio.Volume(audio.MusicVolume), MiddlePan, loop: true);
        audio.Muted = true;
        Send(new Transition.PlayCredits(ending));
    }

    /// <summary>The credits' music, which plays over the game's muted (<see cref="PlayCredits"/>).</summary>
    private Audio.SoundHandle _creditsMusic;

    /// <summary>The pan in the middle (<see cref="Audio.AudioEngine.Play"/>).</summary>
    private const byte MiddlePan = 0x80;

    /// <summary>The credits' music stops at once, and the game's comes back where it was.</summary>
    private void StopCreditsMusic()
    {
        Zone.Audio.Stop(_creditsMusic);
        _creditsMusic = default;
        Zone.Audio.Muted = false;
    }

    /// <summary>
    /// The credits have ended (<c>Credits.Destroy</c>): the ending's end the game (<see cref="Transition.GameOver"/>).
    /// Otherwise trek fades in from black over half a second, built again if its world had gone, their music stopping and
    /// the game's coming back as the screen is black (<see cref="Transition.EndCredits"/>), and after the menu's Credits the
    /// menu reopens once it has faded in, on the System tab's list.
    /// </summary>
    private void CreditsEnded()
    {
        var (roll, fromMenu) = Credits ?? throw new InvalidOperationException("No credits are rolling.");
        Credits = null;
        if (roll.Ending)
        {
            StopCreditsMusic();
            Send(new Transition.EndCredits(Ending: true));
            Send(new Transition.GameOver());
            return;
        }
        var freed = !Zone.WorldLoaded;
        if (freed)
            Trek.Resume();
        else
            Trek.CutSceneFade.In(TrekLoop.CutSceneFadePerTick);
        StopCreditsMusic();
        Send(new Transition.EndCredits(Ending: false));
        if (freed)
            Send(new Transition.ResumeTrek());
        if (fromMenu)
            _reopen = new Transition.ReopenMenu(Theatre: false);
    }

    /// <summary>
    /// A new game begins (<c>Title.Leave</c>'s New Game), its world built where the player arrives: the triggers on
    /// <see cref="GameEvents.GameStarted"/> go off, the base plugin's playing the opening cinematic. False if none takes
    /// over, and trek simply starts.
    /// </summary>
    public bool StartNewGame()
    {
        // The opening plays from the title, whose scenery left the zone engine's mode at 2.
        _trekZones = false;
        return Fire(GameEvents.GameStarted, null);
    }

    /// <summary>
    /// Fires an event on the triggers (<see cref="Triggers.Fire"/>), their sounds played, and carries out an op that takes over from trek.
    /// <paramref name="placed"/> hears of a place named for trek to come back at. True if one did, so what would come next at the event's place, trek coming back, doesn't. Trek's world may have gone,
    /// as under a cut-scene; what takes over builds it again after.
    /// </summary>
    private bool Fire(string name, RecordId? subject, Action? placed = null) =>
        Triggers.Fire(Game, name, subject, _host.Warn, _relay,
            returnTo: GameEvents.ReturnToTrek.Contains(name) ? r =>
            {
                Trek.Keep(r.Place, r.Position, r.Heading);
                placed?.Invoke();
            } : null) is { } effect
        && TakeOver(effect, name);

    /// <summary>
    /// Carries out an op a trigger on <paramref name="name"/> took over with (<see cref="Triggers.TakesOver"/>). False if it can't be,
    /// having said so, so what comes next at the event's place does.
    /// </summary>
    private bool TakeOver(ScriptOp effect, string name)
    {
        switch (effect)
        {
            case ScriptOp.CinematicPlay { Cinematic: var id } when Game.Plugins.TryGet<CinematicRecord>(id) is { } cinematic:
                PlayCinematic(cinematic, fromTheatre: false);
                return true;
            case ScriptOp.StartScript { ScriptObject: var from } when StartFrom(from):
                return true;
            case ScriptOp.CreditsRoll credits:
                PlayCredits(Game.Plugins.Singleton<CreditsRecord>(), credits.Final, fromMenu: false);
                return true;
            case ScriptOp.GameOver:
                Send(new Transition.GameOver());
                return true;
        }
        _host.Warn($"A trigger on {name} asks for {effect}, which no plugin has.");
        return false;
    }

    /// <summary>
    /// A name confirmed in the Options' Rename (<c>Cheats.Check</c>, <c>0x8003E940</c>): a cheat code, which a trigger on
    /// <see cref="GameEvents.CheatEntered"/> checks for, fires it, and plays the accepted sound if a trigger went off, the rejected if none
    /// did (<c>Audio.PlaySound</c> with a lifetime of 0xB4), as the pause menu is up. Whether it was a code, so the name isn't taken.
    /// At the title's name entry a code isn't taken either, but nothing runs and no sound plays, as 1.0 runs the codes only while the
    /// pause menu exists (<c>PauseMenu.Widget</c>, <c>0x800D9558</c>).
    /// </summary>
    private bool EnterCheat(string name, Action<string> show)
    {
        if (!Triggers.IsCode(name))
            return false;
        var sounds = Game.Sounds.Menu;
        var accepted = Triggers.Cheat(Game, name, _host.Warn, show);
        _menuHost.Cue(new MenuSoundCue(new Audio.OneShot(accepted ? sounds.CheatAccepted : sounds.CheatRejected, CheatSoundTicks)));
        return true;
    }

    /// <summary>The cheats' sounds' lifetime (<c>Cheats.Check</c>'s <c>Audio.PlaySound</c>, 0xB4).</summary>
    private const int CheatSoundTicks = 0xB4;

    /// <summary>
    /// Fires an event where nothing can take over (<see cref="GameEvents.InPlace"/>), as the pause menu's windows and trek's
    /// journal notice do: the ops' sounds played, a message to <paramref name="show"/>.
    /// </summary>
    internal void FireInPlace(string name, RecordId? subject, Action<string> show) =>
        Triggers.Fire(Game, name, subject, _host.Warn, _relay, show);

    /// <summary>Fires <see cref="GameEvents.ItemUsed"/> about an item used in the inventory. Whether a trigger is on it for that item.</summary>
    private bool UseItem(RecordId item, Action<string> show)
    {
        if (!Triggers.On(GameEvents.ItemUsed).Any(t => t.Subject is null || t.Subject == item))
            return false;
        FireInPlace(GameEvents.ItemUsed, item, show);
        return true;
    }

    /// <summary>
    /// Starts the script a script object starts, at once and in place of trek: a cut-scene on the object's stage from its
    /// marks, trek's world going first if it hasn't. False if the object or its script isn't a cut-scene a
    /// plugin has.
    /// </summary>
    private bool StartFrom(RecordId mapObject)
    {
        if (ChunkRecord.Find(Game.Plugins, mapObject) is not ScriptObject scriptObject
            || CutSceneLaunch.Of(Game.Plugins, scriptObject, mapObject) is not { } launch)
            return false;
        Trek.Free();
        StartCutScene(launch);
        return true;
    }

    /// <summary>
    /// How a new game starts (<see cref="NewGameRecord"/>): where the player arrives, and the party <see cref="GameState.NewGame"/>
    /// builds. Plugins imported before the record was added have none, and the game can't start from them: this says to
    /// import again, as an out-of-date import does.
    /// </summary>
    public static NewGameRecord NewGame(PluginSet plugins) => plugins.TrySingleton<NewGameRecord>()
        ?? throw new InvalidDataException("The plugins have no new game record (aidyn:newgame/0): they were imported by an older importer. Run: hbht-cli import <rom>");

    /// <summary>
    /// Where a new game puts the player's body before it's set down: the record's chunk, by name, in its map set, and the
    /// point in it at the record's height.
    /// </summary>
    public static (MapSetRecord Set, string Chunk, Vector3 At) Arrival(PluginSet plugins, NewGameRecord start)
    {
        var chunk = plugins.TryGet<ChunkRecord>(start.Chunk)
            ?? throw new InvalidDataException($"No plugin has {start.Chunk}, where a new game arrives.");
        return (plugins.Get<MapSetRecord>(chunk.MapSet), chunk.Name, new Vector3(start.Position.X, start.Height, start.Position.Y));
    }

    /// <summary>The party leader's entity whose body's steps the player moves by under Modern movement, or null before the first tick.</summary>
    private RecordId? _playerBodyOf;

    /// <summary>The sizes it was given them at (<see cref="Characters.Sizes.Version"/>).</summary>
    private int _playerSizes;

    /// <summary>
    /// Gives the player the party leader's body's steps under Modern movement (<see cref="ModernRules.For"/>): how far the rest of a
    /// step carries him once the stick is let go, and how he sets off; and its timing of his uses of containers and teleporters
    /// (<see cref="TrekLoop.PlayerLook"/>). With them come its scale, whether it falls straight, and the leader's sounds
    /// (<see cref="TrekLoop.PlayerSounds"/>), and the size of his sphere (<see cref="TrekLoop.FitPlayer"/>). They're Alaron's in the base
    /// game, and change with the leader.
    /// </summary>
    private void KeepPlayerBody()
    {
        var leader = Game.Leader;
        if (leader == _playerBodyOf && _playerSizes == Game.Sizes.Version)
            return;
        if (_playerSizes != Game.Sizes.Version)
            Trek.Wanderers.Fit();
        (_playerBodyOf, _playerSizes) = (leader, Game.Sizes.Version);
        var record = Game.LeaderRecord;
        var body = record?.Body is { } own ? Game.Sizes.Of(leader!.Value, own) : null;
        Trek.PlayerSounds = record?.Sounds;
        Trek.Player.Rules = ModernRules.Default.For(body);
        Trek.PlayerLook = body;
        // A leader without a body leaves it as it was.
        if (body is not null)
        {
            Trek.Player.Body.FallsStraight = body.FallsStraight;
            Trek.Player.Body.Fit(body);
        }
        Trek.FitPlayer();
    }

    /// <summary>
    /// The chunk the player's in and where in it they stand, X and Z, while that's shown in trek (<see cref="ScriptOp.WorldShowPlace"/>), or null: 1.0's <c>%c%02d-(%2.1f,%2.1f)</c>
    /// (<c>Debug.ShowCoords</c>, <c>0x800DACA6</c>, drawn in <c>AppProc</c>).
    /// </summary>
    public string? PlaceShown => Game.ShowsPlace && TrekRuns && Trek.Chunks.ChunkAt(Trek.Player.Sphere.Position) is { } chunk
        && Trek.Player.Sphere.Position - Trek.Chunks.Origin(chunk) is var at
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{chunk.Name}-({at.X:F1},{at.Z:F1})") : null;

    /// <summary>The player's body's actor: the party leader's (<see cref="EntityBody.Actor"/>), Alaron's in the base game.</summary>
    public RecordId? PlayerActor => Game.LeaderRecord?.Body?.Actor;

    /// <summary>The chunk the player is in, and whether its terrain has the outdoor sky, for the World tab's map and Camp.</summary>
    public (RecordId? Place, bool Outdoors) Where()
    {
        if (Trek.Chunks.ChunkAt(Trek.Player.Sphere.Position) is not { } chunk)
            return (null, false);
        var terrain = Game.Plugins.TryGet<TerrainRecord>(chunk.Terrain);
        return (chunk.Id, terrain?.SkyDrawn ?? false);
    }

    /// <summary>Notes where the player stands and which way he faces, for a save (<see cref="GameState.Place"/>). False if he isn't in a chunk.</summary>
    public bool NotePlace()
    {
        var position = Trek.Player.Sphere.Position;
        if (Trek.Chunks.ChunkAt(position) is not { } chunk)
            return false;
        Game.Place = new SavePlace(Trek.Chunks.MapSet.Id, chunk.Name, position - Trek.Chunks.Origin(chunk), Trek.Player.Heading);
        return true;
    }
}

/// <summary>
/// A cinematic playing over everything (game mode 0xE), which the session steps (<see cref="GameSession.Cinematic"/>):
/// from the Theatre, after which the menu reopens on its page, or the story's, whose end the triggers carry on.
/// </summary>
public sealed record CinematicShowing(CinematicPlayer Player, bool FromTheatre)
{
    public CinematicRecord Record => Player.Cinematic;
}

/// <summary>
/// The credits rolling (game mode 0x13), which the session steps (<see cref="GameSession.Credits"/>): the ending's, which
/// end the game, or from the menu's Credits, after which the menu reopens.
/// </summary>
public sealed record CreditsShowing(CreditsRoll Roll, bool FromMenu)
{
    public bool Ending => Roll.Ending;
}
