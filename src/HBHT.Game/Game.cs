using System.Globalization;
using HBHT.Core;
using HBHT.Core.Recording;
using HBHT.Core.Audio;
using HBHT.Core.Chunks;
using HBHT.Core.Combat;
using HBHT.Core.Controls;
using HBHT.Core.MapObjects;
using HBHT.Core.Menus;
using HBHT.Core.Movement;
using HBHT.Core.Playtest;
using HBHT.Core.Particles;
using HBHT.Core.Physics;
using HBHT.Core.Scenes;
using HBHT.Core.Trek;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;
using Godot;

namespace HBHT.Game;

/// <summary>
/// The runtime (docs/systems/runtime.md): the host of the game the core plays (<see cref="GameSession"/>). It loads the installed
/// plugins and a game, a new one or a save, steps the session once per 60 Hz tick in the physics process, and draws what each tick
/// left, trek, a cut-scene, a battle, the menus, the title, a cinematic or the credits, carrying out the transitions it hands over.
/// It never reads the ROM; <c>hbht-cli import &lt;rom&gt;</c> writes the base plugin it loads (ADR 0001).
/// </summary>
/// <remarks>
/// The command line's options are <see cref="LaunchOptions"/>, and what they drive is in Game.Launch.cs. A debug build's keys: F
/// toggles the free camera, F3 the overlay (Game.Overlay.cs), F5 the pace, F6 the sky's placement and F7 the UI screen's height,
/// and F8 saves to <c>quick</c> in the saves folder.
/// </remarks>
public partial class Game : Node3D, ITrekHost, IPauseMenuHost, ITitleHost, ICombatHost
{
    private readonly Label _message = new() { Position = new Vector2(8, 64) };
    private readonly CollisionWorld _world = new();

    // The solid surfaces the loaded chunks draw, which rain and snow land on, trek's and a cut-scene's stage's.
    private readonly VisibleWorld _visible = new();
    private PauseMenuView? _menu;
    /// <summary>Godot's events as the game's buttons, and the held directions told to the session's stick.</summary>
    private readonly MenuStick _stick = new();
    private readonly FogHorizon _horizon = new();
    private Models? _models;
    private ParticlesView? _particles;
    /// <summary>The game being played: what runs, trek or a cut-scene and what's over them, and where each leads (<see cref="GameSession"/>).</summary>
    private GameSession? _session;

    /// <summary>Trek: the core's loop, which steps the player, the camera, the chunks and what's in them.</summary>
    private TrekLoop? Trek => _session?.Trek;
    /// <summary>Trek's chunks as they're drawn.</summary>
    private ChunkStreamerView? _chunks;
    /// <summary>Trek's scenery beyond the 3×3 under Draw Distance's Extended, which only the runtime holds.</summary>
    private SceneryRing? _ring;
    /// <summary>What builds trek's chunks' scenery off the main thread (docs/adr/0025-chunks-load-off-the-main-thread.md).</summary>
    private ChunkBuilder? _builder;
    private bool _extendedDrawDistance;
    private Player? _player;
    private CameraRig? _camera;
    private ShadowView? _shadow;
    /// <summary>The texture of bodies' shadows (<c>BORG1_PlayerShadow</c>).</summary>
    private Texture2D? _shadowTexture;
    private SkyView? _sky;
    private CanvasLayer? _skyBackdrop;
    private readonly FrameGate _textureFrame = new(Core.Cadence.TextureFrameTicks);
    private ObjectDistance _objectDistance = ObjectDistance.Original;
    private PluginSet? _plugins;
    private readonly UiScreen _trekScreen = new();
    private PopupMenus? _popups;

    /// <summary>The HUDs that mods have alongside the game's, over it in order.</summary>
    private MenuView[] _huds = [], _battleHuds = [];

    /// <summary>The menus of mods' own, under those.</summary>
    private CustomMenuViews? _modMenus;
    /// <summary>What's on it, each over the one before.</summary>
    private UiLayers? _trekLayers;
    /// <summary>Trek's HUD: the sundial, the portraits, and the compass or the minimap.</summary>
    private MenuView? _hud;
    private readonly ColorRect _fade = new() { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore };
    /// <summary>Chunks whose scenery changed this tick, built again before the frame is drawn.</summary>
    private readonly HashSet<LoadedMap> _changed = [];
    // The conversation box, trek's or the cut-scene's, and the screen it's on: trek's, or its own over that where its menu is native.
    private MenuView? _box;

    /// <summary>The menu styles there are to pick, and the one that's picked (docs/systems/menus.md#styles).</summary>
    private MenuStyles _styles = MenuStyles.TheGames;
    /// <summary>A backdrop's or the help menu's page, over the world darkened, with the game paused.</summary>
    private BackdropLayer? _backdrop;
    /// <summary>The play test this run is (docs/systems/runtime.md#a-play-test), whose folder is the data folder, or null.</summary>
    private static readonly PlaytestFolder? _test = PlaytestFolder.At(DataPaths.Root);

    /// <summary>The player's settings, which the options menu changes and <see cref="ApplySettings"/> carries out.</summary>
    private readonly Settings _settings = Settings.Load(DataPaths.Settings);

    /// <summary>Holds the frames to the Frame Rate Limit.</summary>
    private readonly FrameLimiter _limiter = new();

    /// <summary>The command line's settings for this run, over the player's.</summary>
    private LaunchSettings? _launch;

    /// <summary>What the core plays by, made from the settings and the command line's as they change, and handed to every tick.</summary>
    private SessionSettings _playing = SessionSettings.Original;

    /// <summary>The plugins, kept loaded when the System tab loads a save and the scene starts again.</summary>
    private static PluginSet? _loadedPlugins;

    /// <summary>The sequences played so far, kept with the plugins.</summary>
    private static SoundBank? _bank;

    /// <summary>What plays: the music, map objects' sounds and one-shots, mixed by the core.</summary>
    private GameAudio? _audio;

    /// <summary>
    /// What a run hands the scene it starts again, as a save loaded from the menu or the title, a game over and Return to Title do
    /// (<see cref="StartAgain"/>): the run's settings, which hold for the run, and where the scene starts. <see cref="_Ready"/> takes it once.
    /// The command line's actions aren't in it: they're made once a run.
    /// </summary>
    /// <param name="Launch">The command line's settings, as the player has left them (<see cref="LaunchSettings"/>).</param>
    /// <param name="PointLights"><c>--lights</c>.</param>
    /// <param name="SpellFx"><c>--spell-fx</c>.</param>
    /// <param name="BattlePlan"><c>--battle-plan</c>'s plan.</param>
    /// <param name="TitlePlace">The fly-through the title shows next, kept from one title to the next as the original keeps its place (<c>Title.FlycamPlace</c>).</param>
    private sealed record Relaunch(LaunchSettings? Launch, bool PointLights, bool SpellFx, Core.Combat.BattlePlan? BattlePlan, int TitlePlace)
    {
        /// <summary>The save the System tab or the title loaded, which the scene starts from.</summary>
        public SaveGame? Save { get; init; }

        /// <summary>Whether the scene starts on the title, on a new game, as after the game over or the ending's credits (<c>Game.Restart</c>).</summary>
        public bool ToTitle { get; init; }

        /// <summary>Whether that title starts at its logo, without the intro cards, as Quit Game's Return to Title does.</summary>
        public bool TitleLogo { get; init; }
    }

    /// <summary>What the last run of the scene handed this one, or null for the program's first.</summary>
    private static Relaunch? _relaunch;

    /// <summary>Starts the scene again, handing it the run's settings and where it starts (<see cref="Relaunch"/>).</summary>
    private void StartAgain(SaveGame? save = null, bool toTitle = false, bool titleLogo = false)
    {
        _relaunch = new Relaunch(_launch, _pointLights, _spellFx, _battlePlan, _titlePlace) { Save = save, ToTitle = toTitle, TitleLogo = titleLogo };
        GetTree().ReloadCurrentScene();
    }

    public override void _Ready()
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        GD.Print(JitReport.Line());
        AddInputs();
        Views.UiPointer.Host = PointerPress;
        Views.UiPointer.PointHost = (on, at) => _session is { } session && Pointed(session, on, at);
        Views.UiPointer.AskHost = PointerAsk;
        Views.UiPointer.HostTracks = true;
        AddChild(_limiter);
        var hud = new CanvasLayer();
        StyleOverlay();
        hud.AddChild(_cameraIntent);
        hud.AddChild(_overlay);
        hud.AddChild(_place);
        hud.AddChild(_message);
        AddChild(hud);
        // GitHub's latest release, asked for once a run as the cards play, which the title menu offers (docs/systems/updates.md).
        Views.ProgramUpdates.Check(_settings.CheckForUpdates);

        var options = LaunchOptions.Parse(CommandLine.Args());
        _takesPicture = options.Screenshot is not null;
        var relaunch = _relaunch;
        _relaunch = null;
        if (relaunch is null)
            DecideRecording(options);
        // A save loaded from the menu starts where it stands, and the command line's presses aren't made again; so does the title
        // the game over goes back to. The run's settings carry on (Relaunch).
        else
            options = options.OnlyScreenshot();
        try
        {
            Start(options, relaunch);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or KeyNotFoundException or System.Text.Json.JsonException
            or ArgumentException)
        {
            GD.PrintErr(e.ToString());
            // For whoever is trying a mod, whose editor shows what's pushed.
            if (_test is not null)
                GD.PushError(e.Message);
            _message.Text = e.Message;
            // With mods on, they're the likeliest reason, and the page is where they're turned off. A run by a script is told and ends.
            if (Mods is not null && _test is null && options.Screenshot is null && Plugins.Installed.ModChoices.AnyOn(DataPaths.Plugins))
            {
                _loadedPlugins = null;
                _relaunch = null;
                Mods(e.Message);
                return;
            }
            if (options.Screenshot is not null)
                GetTree().Quit(1);
        }
    }

    /// <summary>
    /// Builds the game from the command line's options, in the order its parts need each other: the plugins and audio,
    /// the game, the sky, the session started where the game starts (<see cref="GameSession.Start"/>), the player's and
    /// the camera's views, the UI over them, and the menus. A scene started again takes what the run before it handed on.
    /// </summary>
    private void Start(LaunchOptions options, Relaunch? relaunch)
    {
        var plugins = _plugins = _loadedPlugins ??= LoadPlugins();
        _styles = MenuStyles.For(plugins);
        _modSettings = ModSettings.For(plugins);
        _settings.Controls.Offer(_modSettings.Controls);
        ApplyControls();
        StartAudio(plugins);
        // A plain launch shows the title, as the game over and the ending's credits go back to it, over a new game that its New Game
        // begins.
        var title = relaunch?.Save is null && (relaunch is { ToTitle: true } || options.ShowsTitle);
        _titlePlace = relaunch?.TitlePlace ?? 0;
        _battlePlan = relaunch?.BattlePlan;
        var game = StartingGame(plugins, options, relaunch?.Save, newGame: title);
        // A new game plays what the title's New Game does (GameSession.StartNewGame): the opening, then its script. So does
        // a save of one loaded from the menu, which stands nowhere yet; a save made in play doesn't.
        var fresh = game.StartsAsNewGame && options.PlaysOpening && !title;
        // Where it starts, which plugins from an older import can't say: then this says to import again.
        var start = StartingPlace(plugins, game, options);

        BuildEnvironment();
        _pointLights = relaunch?.PointLights ?? options.PointLights;
        _spellFx = relaunch?.SpellFx ?? options.SpellFx;
        options.SetTimeOfDay(game);
        // The flags over the time read the new one, and any plain flags --flags sets are set, such as --flags 5,11
        // for after the Kendall and ambush cut-scenes.
        game.Flags.MarkOutOfDate();
        options.SetFlags(game);
        // The command line's settings are for this run, the scene started again included, over the player's, and never kept.
        _launch = relaunch?.Launch ?? new LaunchSettings(options, _settings);
        _playing = _launch.Session(_settings, _styles);

        // The game as the session is about to be made on it, for the recording's new segment (Game.Recording.cs).
        var before = _recording is null ? null : game.Save();
        var session = BuildWorld(plugins, game, start);
        if (before is not null)
            _recording!.BeginSegment(before, start, _playing, plugins, CommandLine.Args(), DataPaths.Saves);
        // After the first terrain and the time, which can change the weather.
        if (options.Weather is { } weather)
        {
            Unreplayable("--weather");
            LaunchOptions.ForceWeather(game, weather);
            // Its sky too, at once.
            session.Sky.ChooseAgain();
        }
        session.Sky.Apply();
        BuildSky(plugins, session.Sky);

        BuildPlayer(plugins, session.Trek.Player);
        BuildFollowCamera(session.Trek, options);
        BuildTrekUi(plugins, session.Trek);
        BuildMenus(plugins);
        ApplySettings();
        _settings.Changed += SettingsChanged;
        GetViewport().SizeChanged += ApplyWorldLines;
        GetWindow().SizeChanged += WindowChanged;
        _windowSave = new Godot.Timer { OneShot = true, WaitTime = 0.5 };
        _windowSave.Timeout += () => _settings.Save(DataPaths.Settings);
        AddChild(_windowSave);
        _resizeSettle = new Godot.Timer { OneShot = true, WaitTime = 0.3 };
        _resizeSettle.Timeout += () =>
        {
            _resizing = false;
            ApplyMsaa();
            ApplyWorldLines();
        };
        AddChild(_resizeSettle);
        if (title)
            StartTitle(options.TitleCards && relaunch is not { TitleLogo: true });
        // Once a run: the scene started again doesn't make them again.
        if (relaunch is null)
        {
            foreach (var unseen in MenusUnseen.In(plugins))
                GD.PushWarning(unseen.ToString());
            RunLaunchActions(options);
        }
        if (fresh)
        {
            _recording?.Event(new TapeEvent(TapeEventKind.StartNewGame));
            session.StartNewGame();
        }
    }

    /// <summary>The sound bank, kept with the plugins, and the audio mixed from it and played.</summary>
    private void StartAudio(PluginSet plugins)
    {
        if (_bank is null)
        {
            _bank = new SoundBank(plugins);
            _bank.Missing += (id, why) => GD.PushWarning($"{id} can't play: {why}");
            _ = BackgroundTask.Report(_bank.WarmAsync(AudioOutput.MixRate));
        }
        _audio = new GameAudio(_bank, AudioOutput.MixRate) { Settings = _playing };
        AddChild(new AudioOutput(_audio));
    }

    /// <summary>
    /// The save the System tab's or the title's Load asked for, else the save or the new game the options ask for: a new game whatever
    /// the command line's save for the title, as the title's is.
    /// </summary>
    private static GameState StartingGame(PluginSet plugins, LaunchOptions options, SaveGame? loaded, bool newGame)
    {
        var game = loaded is not null ? GameState.Load(plugins, loaded)
            : options.Save is { } savePath && !newGame ? GameState.Load(plugins, SaveFile.Read(savePath, plugins))
            : GameState.NewGame(plugins);
        foreach (var problem in game.Problems)
            GD.PushWarning(problem);
        return game;
    }

    /// <summary>
    /// Where the game starts (<see cref="GameStart"/>): where the save stands, or a new game's arrival, unless the options
    /// say otherwise. <c>--chunk</c> or <c>--at</c> leave a save's place for a new game's arrival, set down from on high, so
    /// they work anywhere; <c>--set</c> moves to another map set, where a save's place stands only if it's there; and
    /// <c>--yaw</c> and <c>--camera-mode</c> face him and choose the original camera's mode.
    /// </summary>
    private static GameStart StartingPlace(PluginSet plugins, GameState game, LaunchOptions options)
    {
        var start = options.PlacesPlayer ? GameStart.OfNewGame(plugins) : GameStart.For(game);
        if (options.Set is { } number)
            start = start.In(plugins, plugins.Get<MapSetRecord>(RecordId.Decimal(RecordTypes.MapSet, number)));
        if (options.Chunk is { } chunk)
            start = start with { Chunk = chunk };
        if (options.At is { } at)
            start = start with { Local = new System.Numerics.Vector3(at[0], start.Local.Y, at[1]) };
        if (options.Yaw is { } yaw)
            start = start with { Heading = GameStart.Facing(Mathf.DegToRad(yaw)) };
        if (options.CameraMode is { } mode)
            start = start with { Camera = mode };
        return start;
    }

    /// <summary>The environment the scene is drawn in, with the sky's backdrop behind it.</summary>
    private void BuildEnvironment()
    {
        var environment = new Godot.Environment
        {
            // The sky's backdrop, a canvas layer behind the scene.
            BackgroundMode = Godot.Environment.BGMode.Canvas,
            BackgroundCanvasMaxLayer = SkyBackdropView.Layer,
        };
        // The scene is drawn in on-screen values, and blended there as the N64 blends.
        OnScreenOutput.Apply(environment);
        AddChild(new WorldEnvironment { Environment = environment });
        N64Material.OnScreenFramebuffer = true;
    }

    /// <summary>
    /// The views of the core's sky (<see cref="Core.Sky.SkyDirector"/>): its colours on the scenery and bodies, the backdrop behind
    /// the scene and the lens flare over it. The lens flare asks the scene whether the sky shows where the sun was drawn.
    /// </summary>
    private void BuildSky(PluginSet plugins, Core.Sky.SkyDirector sky)
    {
        _sky = new SkyView(plugins, sky);
        AddChild(_sky);
        AddChild(_skyBackdrop = SkyBackdropView.Create(_sky));
        AddChild(LensFlareView.Create(_sky));
        sky.SkyShows = SkyShows;
        _sky.Push();
    }

    /// <summary>
    /// The models, the particles, the session started where the game starts, and trek's chunks as they're drawn. Returns
    /// the session.
    /// </summary>
    private GameSession BuildWorld(PluginSet plugins, GameState game, GameStart start)
    {
        var models = _models = new Models(plugins) { BodyRolls = game.Random.Animation };
        // The particles actors' emitters and the weather's rain and snow start in, drawn after everything else. The pool
        // hands out the original's 384 unless the rain is denser, and has room for the densest, and for a battle drawn
        // under Start Early on top of it.
        var room = Core.Combat.BattleDrawing.ParticleRoom;
        _particles = new ParticlesView(plugins, new ParticleHead(capacity: WeatherParticles.PoolCapacity + room.Particles,
            emitterCapacity: ParticleHead.MaxEmitters + room.Emitters));
        models.Particles = _particles;
        AddChild(_particles);
        // The texture engine code gives bodies' shadows (BORG1_PlayerShadow).
        if (plugins.FindAsset(RecordId.Hex(RecordTypes.Texture, 0x0003), "png") is { } shadowPng)
            _shadowTexture = Png.Texture(shadowPng);
        var streamer = new ChunkStreamer(plugins, game, _world, start.Set, _visible);
        var session = _session = GameSession.Start(game, this, new ZoneEngine(game, streamer, _audio!, _particles.Head), start, _settings, this, playing: _playing, combatHost: this);
        session.SpellFxDrawn = _spellFx;
        _ring = new SceneryRing(game, streamer);
        _builder = new ChunkBuilder();
        _chunks = new ChunkStreamerView(plugins, models, streamer, session.Trek.Wanderers, _shadowTexture, _ring, _builder);
        AddChild(_chunks);
        return session;
    }

    /// <summary>The player's body and its shadow.</summary>
    private void BuildPlayer(PluginSet plugins, PlayerMotion motion)
    {
        _player = new Player(motion);
        AddChild(_player);
        DressPlayer(plugins);

        if (_shadowTexture is not null)
        {
            _shadow = new ShadowView(_shadowTexture);
            AddChild(_shadow);
        }
    }

    /// <summary>The actor the player's model was made from: <see cref="DressPlayer"/> makes another once the party's leader has another.</summary>
    private RecordId? _playerActor;

    /// <summary>Gives the player the party leader's model, and trek its animations.</summary>
    private void DressPlayer(PluginSet plugins)
    {
        _playerActor = _session!.PlayerActor;
        // The party leader's actor, Alaron's (BORG7_Alaron), as the title screen sets the player's form.
        var actor = _playerActor is { } id ? plugins.TryGet<ActorRecord>(id) : null;
        if (actor is null)
            GD.PushWarning("The party's leader has no actor, so the player has no body.");
        else if (_models!.InstantiateActor(actor, rolls: _models.BodyRolls) is var (model, animator))
        {
            _player!.SetModel(model);
            ShadowView.MarkBody(model);
            if (animator is not null)
            {
                animator.Driven = true;
                Trek!.PlayerAnimation = animator;
            }
        }
    }

    /// <summary>The rig that shows trek's follow camera, with the pitch and distance <c>--pitch</c> and <c>--distance</c> ask for.</summary>
    private void BuildFollowCamera(TrekLoop trek, LaunchOptions options)
    {
        var follow = trek.Camera;
        var pitch = -options.Pitch;
        follow.Pitch = follow.DefaultPitch = pitch;
        if (options.Distance is { } distance)
            follow.Distance = follow.DefaultDistance = distance;
        var heading = trek.Player.Heading;
        _camera = new CameraRig { Follow = follow, Yaw = MathF.Atan2(-heading.X, -heading.Y), Pitch = Mathf.DegToRad(-pitch) };
        AddChild(_camera);
        _camera.Sync();
    }

    /// <summary>What trek draws over the world and under the pause menu, in order: the HUD, the battle screen, the popups and the conversation box, and the scene's fade over them all.</summary>
    private void BuildTrekUi(PluginSet plugins, TrekLoop trek)
    {
        _prompts = new ButtonPrompts(() => _settings.Controls) { Device = Input.GetConnectedJoypads().Count > 0 ? ControlDevice.Controller : ControlDevice.Keyboard };
        (_prompts.Ties.Switches, _prompts.Ties.Ask, _prompts.Ties.Warn, _prompts.Ties.Print) = (new PlayerSwitches(plugins, () => _settings), PointerAsk, text => GD.PushWarning(text), text => GD.Print(text));
        var trekUi = new CanvasLayer { Name = "Trek UI", Layer = PauseMenuView.MenuLayer - 1 };
        _trekScreen.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _trekScreen.MouseFilter = Control.MouseFilterEnum.Ignore;
        trekUi.AddChild(_trekScreen);
        _hud = new MenuView(plugins, TrekHudModel.For(trek), prompts: _prompts);
        // As it is before trek's first tick, which its portraits come up from.
        _hud.Menu.Update();
        _huds = Alongside(MenuKind.TrekHud, _hud.Model);
        _battleView = new MenuView(plugins, BattleModel.None, prompts: _prompts) { Visible = false };
        _battleHuds = Alongside(MenuKind.Battle, BattleModel.None);
        foreach (var view in _battleHuds)
            view.Visible = false;
        _heldView = new MenuView(plugins, BattleMenuModel.None, prompts: _prompts) { Visible = false };
        _battlePopups = new PopupMenus(plugins, _prompts) { Visible = false };
        _popups = new PopupMenus(plugins, _prompts);
        _box = new MenuView(plugins, ConversationModel.For(trek.Box, trek.Game), prompts: _prompts) { Visible = false };
        _trekLayers = new UiLayers(_trekScreen);
        foreach (var view in (Control[])[_hud, .. _huds, _battleView, .. _battleHuds, _heldView, _battlePopups.Leaving, _battlePopups.Up, _popups.Leaving, _popups.Up, _box])
            _trekLayers.Add(view);
        _modMenus = new CustomMenuViews(plugins, _trekLayers, _popups.Leaving, _hud.Model, _prompts);
        trekUi.AddChild(_trekLayers);
        _fade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _fade.Visible = false;
        trekUi.AddChild(_fade);
        AddChild(trekUi);

        MenuView[] Alongside(MenuKind kind, IMenuModel model) =>
            [.. Core.Menus.HudsAlongside.Of(plugins, kind).Select(m => new MenuView(plugins, model, m, prompts: _prompts) { Name = $"{m.Id.Key} HUD" })];
    }

    /// <summary>The pause menu's view on the session's menu, the backdrop's page, the cinematic and the credits layers.</summary>
    private void BuildMenus(PluginSet plugins)
    {
        var session = _session!;
        var menu = _menu = new PauseMenuView(plugins, session.Menu, _prompts!, _models!);
        AddChild(menu);
        // The held directions are the session's.
        _stick.Hold = (direction, repeats) =>
        {
            session.Hold(direction, repeats);
            _recording?.Event(new TapeEvent(TapeEventKind.Hold, direction.ToString(), Flag: repeats));
        };
        _stick.LetGo = direction =>
        {
            session.LetGo(direction);
            _recording?.Event(new TapeEvent(TapeEventKind.LetGo, direction.ToString()));
        };
        _backdrop = new BackdropLayer(plugins, _prompts);
        AddChild(_backdrop);
        _cinematic = new CinematicLayer(plugins, _models!, _audio!);
        AddChild(_cinematic);
        _credits = new CreditsLayer(plugins);
        AddChild(_credits);
        _titleLayer = new TitleLayer(plugins, _models!, _prompts!);
        AddChild(_titleLayer);
        _shortPause = new ShortPauseLayer(plugins, _prompts!);
        AddChild(_shortPause);
    }

    /// <summary>
    /// A setting changed, in the options menu or with a debug key: the command line's for it gives way, what the core plays by
    /// is made again for the next tick, what's drawn follows, and the player's settings are kept.
    /// </summary>
    private void SettingsChanged()
    {
        _launch?.Changed(_settings);
        ApplySettings();
        _settings.Save(DataPaths.Settings);
    }

    /// <summary>
    /// Carries out the settings, with the command line's over the player's: what the core plays by from the next tick
    /// (<see cref="SessionSettings"/>), and what's only drawn, the window, the 3D view, the draw distance and the UI screens.
    /// </summary>
    private void ApplySettings()
    {
        var s = _launch?.Over(_settings) ?? _settings;
        _playing = _launch?.Session(_settings, _styles) ?? SessionSettings.From(_settings, _styles);
        // The player's, for Godot to start with next time; a run's --rendering-method goes over it. A play test leaves the player's alone.
        if (_test is null)
            Renderers.Choose(_settings.Renderer);
        ApplyWindow(s);
        DisplayServer.WindowSetVsyncMode(s.VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        // V-Sync holds the frames to the screen's rate already, and a limit at it as well only beats against it, losing frames.
        var refresh = RefreshRate(DisplayServer.WindowGetCurrentScreen());
        var limit = s.FrameRateLimit == Core.Settings.DisplayRate ? refresh : Math.Max(0, s.FrameRateLimit);
        _limiter.Limit = s.VSync && limit >= refresh ? 0 : limit;
        _msaa = s.Antialiasing switch
        {
            >= 8 => Viewport.Msaa.Msaa8X,
            >= 4 => Viewport.Msaa.Msaa4X,
            >= 2 => Viewport.Msaa.Msaa2X,
            _ => Viewport.Msaa.Disabled,
        };
        ApplyWorldLines();
        _objectDistance = new ObjectDistance(s.ObjectDistance, s.NearestDetail);
        _extendedDrawDistance = s.ExtendedDrawDistance;
        ApplyMsaa();
        // The credits and a cinematic's captions are drawn at the size of the style that's picked, and the menus as their records have them in that.
        var style = _styles.Of(s.MenuStyle);
        foreach (var screen in new[] { _cinematic?.Screen, _credits?.Screen, _trekScreen })
        {
            if (screen is null)
                continue;
            screen.Lines = style.Lines;
            screen.Filter = s.UiFilter;
        }
        _modMenus?.Restyle(style);
        _trekLayers?.Restyle(style);
        _menu?.Restyle(style, s.UiFilter);
        _backdrop?.Restyle(style, s.UiFilter);
        _titleLayer?.Restyle(style, s.UiFilter);
        _shortPause?.Restyle(style, s.UiFilter);
    }

    /// <summary>The window's mode and size as last carried out or taken from the window, so a change of any other setting leaves it be.</summary>
    private (bool Fullscreen, bool Maximized, int Width, int Height)? _window;

    /// <summary>While <see cref="ApplyWindow"/> changes the window, whose steps aren't the player's to keep.</summary>
    private bool _applyingWindow;

    /// <summary>Keeps the settings half a second after the window's last change by hand, not at every step of a drag.</summary>
    private Godot.Timer? _windowSave;

    /// <summary>
    /// Borderless fullscreen at the screen's resolution, or a window: maximized, or at the settings' size centred on its screen,
    /// which a maximized window is restored to first. Godot 4 can't change the screen's own mode, so there's no exclusive fullscreen
    /// at another resolution or refresh rate.
    /// </summary>
    private void ApplyWindow(Core.Settings s)
    {
        var wanted = (s.Fullscreen, s.Maximized, s.WindowWidth, s.WindowHeight);
        if (_window == wanted)
            return;
        _window = wanted;
        _applyingWindow = true;
        try
        {
            if (s.Fullscreen)
            {
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
                return;
            }
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            // The size it's restored to, even when it's maximized, so restoring it by hand goes back there.
            if (s.WindowWidth > 0 && s.WindowHeight > 0)
            {
                var size = new Vector2I(s.WindowWidth, s.WindowHeight);
                var screen = DisplayServer.ScreenGetUsableRect(DisplayServer.WindowGetCurrentScreen());
                DisplayServer.WindowSetSize(size);
                DisplayServer.WindowSetPosition(screen.Position + (screen.Size - size) / 2);
            }
            if (s.Maximized)
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Maximized);
        }
        finally
        {
            _applyingWindow = false;
            ScreenChanged();
        }
    }

    /// <summary>
    /// The window resized, maximized or restored by hand: the settings take it, so the Video page's Window Size says what the window
    /// is, and keep it once the change settles. Fullscreen and minimized aren't the window's size, and leave them be.
    /// </summary>
    private void WindowChanged()
    {
        var now = Time.GetTicksMsec();
        if (now - _lastResize < ResizeBurstMs)
        {
            if (!_resizing)
            {
                _resizing = true;
                ApplyMsaa();
                ApplyWorldLines();
            }
            _resizeSettle?.Start();
        }
        _lastResize = now;
        var mode = DisplayServer.WindowGetMode();
        if (++_resizesUndrawn >= ResizesPerDraw && mode != DisplayServer.WindowMode.Minimized)
        {
            _resizesUndrawn = 0;
            RenderingServer.ForceDraw(swapBuffers: false);
        }
        if (!_applyingWindow && !_settings.Fullscreen && mode is DisplayServer.WindowMode.Windowed or DisplayServer.WindowMode.Maximized)
        {
            var maximized = mode == DisplayServer.WindowMode.Maximized;
            var size = DisplayServer.WindowGetSize();
            var s = _settings;
            if (maximized != s.Maximized || !maximized && (size.X, size.Y) != (s.WindowWidth, s.WindowHeight))
            {
                s.Maximized = maximized;
                if (!maximized)
                    (s.WindowWidth, s.WindowHeight) = (size.X, size.Y);
                _window = (s.Fullscreen, s.Maximized, s.WindowWidth, s.WindowHeight);
                _windowSave?.Start();
            }
        }
        ScreenChanged();
    }

    /// <summary>The 3D views' antialiasing as the settings ask for it.</summary>
    private Viewport.Msaa _msaa;

    /// <summary>
    /// Whether the window is being resized in a burst, as a drag of its edge does, with the 3D views drawn at their least till it
    /// settles: no antialiasing, and Godot's smallest 3D scale. Godot 4.7 remakes a view's render buffers at each step of the
    /// window's size and frees the old ones only as frames go by, but a drag on Windows draws frames from a timer that a quick drag
    /// starves, so the steps' buffers pile up. At full size they're tens of MB a step, hundreds at 8× MSAA, and a quick drag ran
    /// the card out of memory (<c>VkResult -2</c>), spamming the console with the failures that followed until the next resize.
    /// A bare Godot project does the same. Drawn small, a step is a few MB, the window's own 2D target most of it, and a frame
    /// drawn every few steps (<see cref="ResizesPerDraw"/>) frees them however long the drag.
    /// </summary>
    private bool _resizing;

    /// <summary>When the window's size last changed, in Godot's milliseconds.</summary>
    private ulong _lastResize;

    /// <summary>Changes of the window's size since a frame was last drawn.</summary>
    private int _resizesUndrawn;

    /// <summary>A frame is drawn, unshown, after this many changes of the window's size without one, so Godot frees the buffers they left.</summary>
    private const int ResizesPerDraw = 4;

    /// <summary>Draws the 3D views as the settings ask again once the window's size has been still a moment.</summary>
    private Godot.Timer? _resizeSettle;

    /// <summary>Two changes of the window's size this close together are a burst.</summary>
    private const ulong ResizeBurstMs = 250;

    /// <summary>The settings' antialiasing on the 3D views, the world's and the cinematic's, unless the window is being resized.</summary>
    private void ApplyMsaa()
    {
        var msaa = _resizing ? Viewport.Msaa.Disabled : _msaa;
        GetViewport().Msaa3D = msaa;
        _cinematic?.Viewport.Msaa3D = msaa;
    }

    /// <summary>Tells the open options, the pause menu's or the title's, of the window as it is now.</summary>
    private void ScreenChanged()
    {
        if (_session is not { } session)
            return;
        session.Menu.System?.ScreenChanged();
        session.Title?.Menu?.ScreenChanged();
        session.ShortPause?.Menu.ScreenChanged();
        _menu?.Redraw();
        _titleLayer?.Redraw();
    }

    /// <summary>
    /// Draws the 3D world at the lines the settings ask for, scaled up to the window but never past its own, or at a part of the
    /// window's size (Godot's bilinear scaling supersamples above 1), or at Godot's least while the window is being resized.
    /// </summary>
    private void ApplyWorldLines()
    {
        var viewport = GetViewport();
        var height = viewport.GetVisibleRect().Size.Y;
        viewport.Scaling3DMode = Viewport.Scaling3DModeEnum.Bilinear;
        viewport.Scaling3DScale = _resizing ? 0.1f
            : _settings.WorldLines > 0 ? height > 0 ? Math.Min(1, _settings.WorldLines / height) : 1
            : Math.Clamp(_settings.RenderScale, 0.25f, 2);
        _cinematic?.Viewport.Scaling3DScale = _resizing ? 0.1f : 1;
    }

    /// <summary>The installed plugins, after checking the base plugin is there and up to date, or a play test's alone.</summary>
    private static PluginSet LoadPlugins() => _test is { } test ? test.LoadPlugins() : PluginSet.LoadInstalledChecked(DataPaths.Plugins);

    public override void _ExitTree()
    {
        _builder?.Dispose();
        _chunks?.Discard();
        _models?.Dispose();
    }

    /// <summary>One 60 Hz tick: the game's, which steps the pause menu too, then the menu's view on what it left.</summary>
    public override void _PhysicsProcess(double delta)
    {
        // Timed only while the bench runs, which makes a delegate of the tick.
        if (_bench is null)
            Tick();
        else
            BenchTick(Tick);
        TapeTicked();
        _menu?.Sync();
    }

    /// <summary>
    /// One 60 Hz tick of the game (<see cref="GameSession.Tick"/>), and what draws the mode that ran: the cinematic or the
    /// credits; a cut-scene; or trek.
    /// </summary>
    private void Tick()
    {
        if (_player is null || _camera is null || _session is not { } session)
            return;
        // The HUD and the popups are trek's: not in a cut-scene. Under the pause menu and a backdrop's page they're drawn as they stand,
        // as the world is, so that each lays itself out again as the window or the menu style changes.
        _hud!.Visible = _popups!.Visible = _modMenus!.Visible = Scene is null && Battle is null && Title is null;
        foreach (var hud in _huds)
            hud.Visible = _hud.Visible;
        var before = _player.Motion.Sphere.Position;
        // --battle-plan plays the party's turns by script, its stick over the player's.
        var planned = _battlePlan is { } plan && Drawing is { } drawing ? plan.Tick(drawing) : null;
        Func<Core.Controls.PlayerInput> read = planned is { } input ? () => input : ReadInput;
        if (_recording is { } recording)
        {
            read = recording.Read(read);
            _taped = (_playing, _camera.Flying);
        }
        var step = session.Tick(_playing, read, _camera.Flying,
            actor => _actorViews.TryGetValue(actor, out var view) ? view.Motion : null);
        _backdrop!.Show(session.Backdrop);
        // The short pause over what it holds: nothing under it is drawn onward while it's up.
        _shortPause!.Draw(session.ShortPause);
        _modMenus.Show(session.Menus);
        if (session.Menus.IsHeld)
            _popups.Show(session.Trek.Use.Popup);
        switch (step)
        {
            case SessionStep.ShortPaused:
                return;
            case SessionStep.Title:
                DrawTitle();
                _particles!.Step();
                return;
            case SessionStep.Cinematic:
                DrawCinematic();
                return;
            case SessionStep.Credits:
                DrawCredits();
                return;
            case SessionStep.Held or SessionStep.MenuClosed:
                // Object Distance changed under the menu: the wanderers are drawn to the new distance at once, as the scenery is.
                if (step == SessionStep.Held && session.StreamsTrek && _wanderersDrawnTo != _objectDistance.Bodies)
                    DrawWanderers();
                return;
            case SessionStep.CutScene or SessionStep.CutSceneOver:
                StepCutScene(over: step == SessionStep.CutSceneOver);
                _particles!.Step();
                return;
            case SessionStep.Combat or SessionStep.CombatOver:
                StepBattle(over: step == SessionStep.CombatOver);
                _particles!.Step();
                return;
        }
        _particles!.Step();
        ShowFade(session.Trek.Brightness);
        if (step == SessionStep.CutSceneCued)
        {
            BeginCutScene();
            return;
        }
        if (step == SessionStep.BattleCued)
        {
            BeginBattle();
            return;
        }
        ScrollTextures();
        if (step == SessionStep.Frozen)
            return;
        _popups!.Show(session.Trek.Use.Popup);
        _player.Sync();
        if (session.PlayerActor != _playerActor)
            DressPlayer(_plugins!);
        if (session.Trek.PlayerAnimation is ActorAnimator animator)
        {
            var size = _player.Motion.Body.HeadScale;
            var head = session.Trek.PlayerGaze.Rig ?? (size != 1 && session.Trek.PlayerLook is { } look ? Core.Actors.HeadRig.For(_plugins!, look) : null);
            animator.Look(head, session.Trek.PlayerGaze.Gaze);
            animator.SizeHead(head, size);
            animator.Express(session.Trek.PlayerShows.Now, 0, _blinks++);
        }
        _player.Fade(session.Trek.PlayerFade);
        // A camera object cutting jumps the view; it isn't blended from where it was. Godot resets interpolation
        // from where the camera is when it's called, so after it has moved.
        var cut = session.Trek.Camera.TakeCut();
        _camera.Sync();
        if (cut)
            _camera.ResetPhysicsInterpolation();
        PlaceShadow();
        DrawWanderers();
        if (_pointLights)
            LightBodies();
        var motion = _player.Motion;
        if (_overlay.Visible)
            TrackPlayer(motion.Sphere.Position);
        // A fall that sends him back to safe ground is a jump, not a move.
        if (System.Numerics.Vector3.Distance(before, motion.Sphere.Position) > 2)
            ResetInterpolation();
    }

    private void ResetInterpolation()
    {
        _player!.Snap();
        _camera!.ResetPhysicsInterpolation();
        _shadow?.ResetPhysicsInterpolation();
    }

    /// <summary>The tick that the player's eyes blink by.</summary>
    private int _blinks;

    /// <summary>Darkens the screen to a brightness, from 0 for black to 1.</summary>
    private void ShowFade(float brightness)
    {
        // The particles darken with the fade (the particle head's +0x334, which ScreenFade.Step writes).
        if (_particles is not null)
            _particles.Head.Brightness = brightness;
        _fade.Visible = brightness < 1;
        _fade.Color = new Color(0, 0, 0, 1 - brightness);
    }

    // What trek asks of the runtime.

    /// <summary>The player has come through a teleporter: the camera and his body are where he is now.</summary>
    void ITrekHost.Arrived()
    {
        var motion = _player!.Motion;
        // Trek has killed the emitters still spawning (ParticleHead.KillActive).
        _camera!.Yaw = MathF.Atan2(-motion.Heading.X, -motion.Heading.Y);
        _player.Sync();
        _camera.Sync();
        PlaceShadow();
        ResetInterpolation();
    }

    IRootMotion ITrekHost.Motion(Wanderer wanderer) => _chunks!.View(wanderer)?.Motion ?? Core.Actors.IActorMotion.Still;

    void ITrekHost.Log(string text) => GD.Print(text);

    void ITrekHost.Warn(string text) => GD.PushWarning(text);

    /// <summary>
    /// Once a frame at the console's average 20 fps, the scenes the original would draw load their
    /// own copies of their scrolling textures, which moves them on.
    /// </summary>
    private void ScrollTextures()
    {
        if (!_textureFrame.Tick())
            return;
        var camera = _camera!.Current.GlobalTransform;
        foreach (var scene in Streamer!.DrawnScenes(camera.Origin, -camera.Basis.Z))
            scene.Draw();
        foreach (var view in _combatantViews.Values)
            view.ScrollHeld();
        foreach (var view in _actorViews.Values)
            view.ScrollHeld();
        foreach (var view in _chunks?.Wanderers ?? [])
            view.ScrollHeld();
        _ringView?.Draw();
        _spellFxView?.Draw();
        _aimView?.Draw();
    }

    /// <summary>
    /// Where scene objects are drawn from: the player, and the follow camera's place and aim, or
    /// the free camera alone. The cone of view widens with the window (<see cref="ViewCone.For"/>): this view only
    /// shows and fades them, and what goes out once reached trek puts out by the original's cone (<see cref="ITrekHost.PutOut"/>).
    /// </summary>
    private SceneView View()
    {
        var size = GetViewport().GetVisibleRect().Size;
        var cone = ViewCone.For(size.X / size.Y);
        if (_camera!.Flying)
        {
            var transform = _camera.Current.GlobalTransform;
            var look = -transform.Basis.Z;
            var flat = new System.Numerics.Vector2(look.X, look.Z);
            flat = flat.LengthSquared() < 1e-6f ? default : System.Numerics.Vector2.Normalize(flat);
            return new SceneView(transform.Origin.ToNumerics(), new(transform.Origin.X, transform.Origin.Z), flat, 0, cone);
        }
        // In a cut-scene, a battle or the title's fly-through there's no player: levels of detail go by the camera's aim.
        var follow = Scene?.Camera ?? Drawing?.Camera ?? Title?.Camera ?? Trek!.Camera;
        // From where the view was put, which the follow camera can have left under the pause menu (CameraRig.Shown).
        var (position, aim) = ReferenceEquals(_camera.Follow, follow) && _camera.Shown is { } shown ? shown : (follow.Position, follow.Aim);
        var from = Scene is not null || Battle is not null || Title is not null ? aim : _player!.Motion.Sphere.Position;
        return SceneView.Aimed(from, position, aim, cone);
    }

    /// <summary>
    /// Whether the sky shows at a point on the original's 320 × 240 screen, for the lens flare. The
    /// original reads the depth buffer there; this sends a ray through it from the camera to the far
    /// plane, against the collision, which has the ground and buildings but not every leaf.
    /// </summary>
    private bool SkyShows(System.Numerics.Vector2 at)
    {
        if (_camera is null)
            return false;
        var camera = _camera.Current;
        var size = GetViewport().GetVisibleRect().Size;
        var scale = size.Y / Core.Sky.SkyScreen.Height;
        var pixel = new Vector2((size.X - Core.Sky.SkyScreen.Width * scale) / 2, 0) + at.ToGodot() * scale;
        var from = camera.ProjectRayOrigin(pixel);
        var to = from + camera.ProjectRayNormal(pixel) * SkyView.Far;
        return !SpherePhysics.Blocked(_world, from.ToNumerics(), to.ToNumerics(), 0.05f);
    }

    /// <summary>The player's shadow, placed after he and the camera move, as the original draws it.</summary>
    private void PlaceShadow()
    {
        if (_shadow is null)
            return;
        var sphere = _player!.Motion.Sphere;
        _shadow.Place(_world, sphere, BodyShadow.DrawAlpha(_objectDistance.Bodies, System.Numerics.Vector3.Distance(Trek!.Camera.Aim, sphere.Position), player: true));
    }

    /// <summary>
    /// Lights the maps' actors, the player and the wanderers by the point lights that reach them this tick, in the order
    /// the original draws them (<see cref="Core.Lights.WorldLights"/>): the actors with their chunks, then the bodies.
    /// </summary>
    private bool _pointLights = true;
    private bool _spellFx = true;

    private void LightBodies()
    {
        var trek = Trek!;
        var lights = trek.Zone.Lights;
        trek.Zone.BeginLightFrame(trek.Brightness);
        _chunks!.LightActors(lights);
        var centre = _player!.Motion.Sphere.Position;
        N64Material.SetLights(_player.Meshes, lights.ForBody(centre, _chunks.Chunks.MapAt(centre)));
        _chunks.LightWanderers(lights, _chunks.Chunks);
    }

    /// <summary>How far the wanderers were last drawn, so the options menu's Object Distance redraws them under it.</summary>
    private float _wanderersDrawnTo;

    /// <summary>Moves the wanderers' bodies to where they are, and fades them and their shadows by the camera's aim.</summary>
    private void DrawWanderers()
    {
        _wanderersDrawnTo = _objectDistance.Bodies;
        // Under the menu, by the view it stands over (CameraRig.Shown).
        var aim = ReferenceEquals(_camera!.Follow, Trek!.Camera) && _camera.Shown is { } shown ? shown.Aim : Trek.Camera.Aim;
        var centre = _chunks!.Chunks.MapAt(_player!.Motion.Sphere.Position);
        var ownAim = BodyShadow.ChunkAim(aim, centre?.Origin);
        _chunks.SyncWanderers();
        foreach (var view in _chunks.Wanderers)
        {
            view.Sync();
            view.Draw(_world, aim, ownAim, _objectDistance.Bodies, Trek.Camera.Position, Trek.Zone.Sky.Colors.Tint);
        }
    }

    private static readonly StringName FastForward = "fast_forward";

    /// <summary>Debug: the tick rate while fast-forward is on, to cross the map quickly (4×).</summary>
    private const int FastTicksPerSecond = 240;

    /// <summary>Debug: whether fast-forward is on, and whether its button was down last frame, so that a press turns it over once.</summary>
    private bool _fast, _fastDown;

    /// <summary>
    /// Clicking in either thumbstick turns fast-forward on or off, but not in the pause menu: it unlocks the tick rate to
    /// <see cref="FastTicksPerSecond"/>, as far as the machine keeps up. The core steps per tick whatever its
    /// length, so more ticks a second is the game running faster. The pause menu stays at the original's pace. A battle the player hastens under Start Early runs half as fast again
    /// (<see cref="Core.Combat.BattleDrawing.Hastened"/>), but not what holds it still.
    /// </summary>
    private void SetTickRate()
    {
        var menu = _session is { MenuOpen: true };
        var down = Input.IsActionPressed(FastForward);
        if (down && !_fastDown && !menu)
            _fast = !_fast;
        _fastDown = down;
        var rate = _fast && !menu ? FastTicksPerSecond
            : _session is { Held: false, Drawing.Hastened: true } ? Core.Combat.BattleDrawing.HastenedTicksPerSecond
            : HBHT.Core.Calendar.GameClock.TicksPerSecond;
        if (Engine.PhysicsTicksPerSecond != rate)
            Engine.PhysicsTicksPerSecond = rate;
    }

    public override void _Process(double delta)
    {
        BenchFrame();
        if (_bench is null)
            Process(delta);
        else
            BenchProcess(() => Process(delta));
    }

    /// <summary>A frame of the game's own: the chunks streamed round where it's watched from, faded and faced to the eye.</summary>
    private void Process(double delta)
    {
        _resizesUndrawn = 0;
        SetTickRate();
        CaptureMouse();
        if (Streamer is not { } chunks || _player is null || _camera is null)
            return;
        // The world goes on being drawn behind the pause menu and a backdrop's page, still: its scenery's actors,
        // which animate with the frame, stop, and so does the free camera. The parent processes first, so this
        // holds from the frame the menu opens.
        var still = _session is { Held: true } ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
        _chunks!.ProcessMode = still;
        _camera.ProcessMode = still;
        foreach (var map in _changed)
            chunks.Rebuild(map);
        _changed.Clear();
        var focus = _camera.Flying ? _camera.Current.GlobalPosition
            : Scene is not null ? Scene.Camera.Aim.ToGodot()
            : Drawing is not null ? Drawing.Camera.Aim.ToGodot()
            : Title is not null ? Title.Camera.Aim.ToGodot()
            : _player.GlobalPosition;
        // A cut-scene's and an arena's 3×3 stay as they loaded, and trek's world, which went with a battle, isn't built again
        // under the post-battle windows.
        if ((_session?.StreamsTrek ?? true) && chunks.Chunks.Update(focus.ToNumerics()))
            _recording?.Event(new TapeEvent(TapeEventKind.Stream, Core.Recording.SessionTape.WritePoint(focus.ToNumerics())));
        StreamFurther();
        chunks.Fade(View(), _objectDistance);
        // From where the scenery is drawn this frame: between ticks, the camera interpolated.
        var eye = _camera.Current.GetGlobalTransformInterpolated().Origin;
        Billboards.Face(chunks.BillboardFacings, eye);
        PullInFog(chunks, focus, (float)delta);
        _ringView?.Face(eye);

        if (_overlay.Visible)
            UpdateOverlay(chunks, focus);
        _place.Text = _session?.PlaceShown ?? "";
    }

    /// <summary>
    /// In trek alone, the scenery round the 3×3: what its chunks show, and under Draw Distance's Extended, the 5×5 round a chunk that
    /// has it, with the frame cut at a sphere about the eye, further over the 5×5. Then what's been built of trek's chunks off the
    /// main thread comes in, and what the next crossing could load is read ahead.
    /// </summary>
    private void StreamFurther()
    {
        // Not under a cinematic or the credits either, which draw their own scenes through the same material, whether they play or the short pause holds them.
        var trek = Scene is null && Battle is null && _session is { StreamsTrek: true, Cinematic: null, CreditsRolling: false };
        _ring!.Enabled = trek;
        _ring.Extended = _extendedDrawDistance;
        _ring.Update();
        _chunks!.Settle();
        _chunks.Flush();
        _chunks.ReadAhead();
        _sky!.Radial = trek && _extendedDrawDistance;
        _sky.Further = _ring.Reach == SceneryRing.ExtendedReach;
        // Only as it changes: setting it calls into the renderer, which can be busy with what the builder makes.
        if (Scene is null && Battle is null && _camera!.Far != _sky.CameraFar)
            _camera.Far = _sky.CameraFar;
    }

    /// <summary>
    /// Under Draw Distance's Extended, brings the fog in to the edge of the cells drawn round the player, where that's nearer than the
    /// sphere the frame is cut at, and lets it out as a new cell comes in (<see cref="FogHorizon"/>), but never nearer than the
    /// original's own. Under Original, and outside trek, the fog is the planes' alone.
    /// </summary>
    private void PullInFog(ChunkStreamerView chunks, Vector3 focus, float seconds)
    {
        var radius = _sky!.Frame.Radial;
        if (radius <= 0)
        {
            _horizon.Reset();
            return;
        }
        _horizon.Step(seconds, chunks.Chunks.MapSet.Id, chunks.DrawnCells, chunks.Chunks.MapSet.CellSize,
            new System.Numerics.Vector2(focus.X, focus.Z), _sky.Sky.Planes.Far, radius);
        N64Material.SetHorizon(_horizon.Edges, focus);
    }

    /// <summary>
    /// Every event, before the views take theirs: Alt+Enter, wherever the game is; whether the pointer moved
    /// (<see cref="Views.UiPointer.Watch"/>), which the player is using in the menus, the mouse or a controller (<see cref="TrackPointer"/>), and
    /// whose buttons a menu's text shows (<see cref="TrackDevice"/>).
    /// </summary>
    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, AltPressed: true, Keycode: Key.Enter or Key.KpEnter } key)
        {
            // Its repeats are taken too, or Enter would press A.
            GetViewport().SetInputAsHandled();
            if (!key.Echo)
                ToggleFullscreen();
            return;
        }
        Views.UiPointer.Watch(e);
        TrackPointer(e);
        TrackDevice(e);
    }

    /// <summary>Alt+Enter: full screen, or back to the window as it was, which is the Video page's Display and is kept as it is.</summary>
    private void ToggleFullscreen()
    {
        _settings.Fullscreen = !_settings.Fullscreen;
        _settings.Notify();
    }

    /// <summary>
    /// A press: Godot's event becomes a <see cref="MenuAction"/> (<see cref="MenuStick.Translate"/>), the session sends it to
    /// the mode that runs and says what it came to (<see cref="GameSession.Press"/>), and the views draw what changed. The
    /// keyboard types into the pause menu's name entry first. Then the debug keys, where the mode leaves them: a cinematic,
    /// the credits, a backdrop's page, a popup and a conversation take every press; the pause menu every one it has a use
    /// for; a cut-scene and a battle let the free camera's and the overlay's keys through; and in trek anything the press
    /// didn't do.
    /// </summary>
    public override void _UnhandledInput(InputEvent e)
    {
        if (RecordingKey(e))
            return;
        _stick.Situation = _session is { } playing ? Core.Controls.Situations.Of(playing.Mode) : Core.Controls.Situation.Trek;
        _stick.Track(e);
        if (_session is not { } session || BindPrompted(session, e) || UncapturedClick(session, e) || TalkPointer(session, e)
            || CombatPointer(session, e))
            return;
        var names = session.Title is { NameEntryOpen: true } title ? title.Menu : session.Menu.NameEntryOpen ? session.Menu.System : null;
        if (names is not null && e is InputEventKey { Pressed: true } typed && TypeName(names, typed, _recording))
        {
            _menu!.Redraw();
            _titleLayer?.Redraw();
            return;
        }
        if (session.Mode == GameMode.Menu && Array.FindIndex(Core.Controls.GameControls.MenuMembers, id => e.IsActionPressed(id)) is var place and >= 0)
        {
            _recording?.Event(new TapeEvent(TapeEventKind.ShowNthMember, Number: place));
            if (session.ShowNthMember(place))
                ShowPressed(session);
            return;
        }
        // A key held repeats in the menu only where the stick does.
        if (session.Mode == GameMode.Menu && e is InputEventKey { Echo: true } && _stick.Translate(e) is var held && held.IsDirection()
            && !session.Menu.HoldRepeats(held))
            return;
        var action = _stick.Translate(e);
        if (session.Mode == GameMode.Trek && SetByControl(e))
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        var isMenus = TakenByMenu(session, action);
        var outcome = isMenus ? PressOutcome.Taken : Pressed(session, action, keyboard: e is InputEventKey);
        if (outcome != PressOutcome.Ignored)
            ShowPressed(session);
        switch (session.Mode)
        {
            case GameMode.Cinematic or GameMode.Credits or GameMode.Backdrop or GameMode.Popup or GameMode.Conversation or GameMode.Title
                or GameMode.ShortPause or GameMode.Custom:
                return;
            case GameMode.Menu:
                if (outcome == PressOutcome.Taken)
                    return;
                break;
            case GameMode.CutScene:
                if (!e.IsActionPressed("toggle_fly") && !e.IsActionPressed("toggle_overlay"))
                    return;
                break;
            case GameMode.Combat:
                if (CombatDebugKey(e))
                    return;
                if (!e.IsActionPressed("toggle_fly") && !e.IsActionPressed("toggle_overlay"))
                    return;
                break;
            default:
                if (outcome != PressOutcome.Ignored)
                    return;
                break;
        }

        if (e.IsActionPressed("cycle_ui_lines") && _menu is not null)
        {
            _settings.MenuStyle = MenuStyles.Pick(_styles.After(_settings.MenuStyle));
            _settings.Notify();
        }
        else if (e.IsActionPressed("quick_save") && _session is not null && Scene is null && Battle is null)
        {
            QuickSave();
        }
        else if (_session?.MenuOpen == true && !e.IsActionPressed("toggle_overlay"))
        {
            return;
        }
        else if (e.IsActionPressed("toggle_fly") && _camera is not null)
        {
            _camera.ToggleFly();
        }
        else if (e.IsActionPressed("toggle_overlay"))
        {
            _overlay.Visible = !_overlay.Visible;
            _cameraIntent.Visible = _overlay.Visible;
            // Its speed is measured afresh from when it shows.
            _track.Clear();
        }
        else if (e.IsActionPressed("toggle_pace") && _player is not null)
        {
            _settings.BriskPace = !_settings.BriskPace;
            _settings.Notify();
        }
        else if (e.IsActionPressed("toggle_sky_placement") && _sky is not null)
        {
            _settings.SkyPlacement = _settings.SkyPlacement == Core.Sky.SkyPlacement.Original ? Core.Sky.SkyPlacement.Projected : Core.Sky.SkyPlacement.Original;
            _settings.Notify();
        }
    }

    /// <summary>
    /// What a press changed, drawn at once rather than on the next tick: trek's popup, the box's cursor, a backdrop's page
    /// and the menu's tabs.
    /// </summary>
    private void ShowPressed(GameSession session)
    {
        _popups!.Show(session.Trek.Use.Popup);
        _modMenus!.Show(session.Menus);
        _backdrop!.Show(session.Backdrop);
        _menu!.Redraw();
        _battlePopups!.Show(_battleScreen?.Popup);
        _titleLayer?.Redraw();
        _shortPause?.Draw(session.ShortPause);
    }

    /// <summary>
    /// The keyboard in the pause menu's or the title's name entry: a printable key types its character, Backspace rubs out, Enter
    /// confirms and Escape cancels, before any of them reach the game's buttons. Whether the key was one of those.
    /// </summary>
    private static bool TypeName(SystemMenu menu, InputEventKey key, SessionRecording? recording)
    {
        var typed = key.Keycode switch
        {
            Key.Backspace => "rubout",
            Key.Enter or Key.KpEnter => "confirm",
            Key.Escape => "cancel",
            _ => key.Unicode is > 31 and < 127 ? ((char)key.Unicode).ToString() : null,
        };
        if (typed is null)
            return false;
        recording?.Event(new TapeEvent(TapeEventKind.Name, typed));
        return typed switch
        {
            "rubout" => menu.RubOutName(),
            "confirm" => menu.ConfirmName(),
            "cancel" => menu.CancelName(),
            _ => menu.TypeName(typed[0]),
        };
    }

    /// <summary>
    /// Shows the conversation's page in the box trek lays it out in, or a backdrop's on its picture, or hides the box once
    /// there's none and lets a backdrop's page fade out.
    /// </summary>
    void ITrekHost.ConversationChanged()
    {
        _backdrop!.Show(_session!.Backdrop);
        var trek = Trek!;
        ShowBox(trek.Box);
    }

    /// <summary>Has the conversation box be trek's or a cut-scene's, whose page its menu shows, and fades on once it's gone.</summary>
    private void ShowBox(DialogueBox box)
    {
        if (_box!.Model is not ConversationModel { Box: var shown } || shown != box)
            _box.Model = ConversationModel.For(box, _session!.Game);
        _box.Visible = true;
    }

    /// <summary>
    /// Shows where the game goes as a mode, the menu or a script ends (<see cref="Transition"/>): the shop or training in the
    /// pause menu, the cut-scene's stage, a battle's arena and its pause menu, trek again, the credits, a cinematic or the menu
    /// reopened.
    /// </summary>
    void ITransitionHost.Transition(Transition next)
    {
        switch (next)
        {
            case Transition.OpenShop or Transition.OpenTraining or Transition.OpenLoot or Transition.OpenMenu or Transition.PauseBattle
                or Transition.PostBattle or Transition.ReopenMenu:
                // The session has opened the menu on a tab or in its barter, training or post-battle state: its view shows it.
                _menu!.Open();
                break;
            case Transition.LoadGame load:
                LoadFrom(load.Path);
                break;
            case Transition.StartBattle battle:
                SayBattle(battle.Setup);
                break;
            case Transition.StartedBattle started:
                ShowArena(started.Battle, started.Arena);
                break;
            case Transition.EndBattle:
                FreeArena();
                break;
            case Transition.GameOver:
                GameOver();
                break;
            case Transition.Quit:
                Quit();
                break;
            case Transition.InstallUpdate:
                InstallUpdate();
                break;
            case Transition.ShowMods:
                ShowMods();
                break;
            case Transition.ToTitle:
                ToTitle();
                break;
            case Transition.Restart restart:
                Restart(restart);
                break;
            case Transition.ShowTitle title:
                ShowTitle(title.Title);
                break;
            case Transition.StartTitleScenery scenery:
                ShowScenery(scenery.Flycam, scenery.Scenery, scenery.Corner);
                break;
            case Transition.EndTitleScenery:
                FreeScenery();
                break;
            case Transition.EndTitle:
                EndTitle();
                break;
            case Transition.Camp camp:
                GD.Print($"Camping: {camp.Outcome}.");
                break;
            case Transition.Rest rest:
                GD.Print($"{rest.Hours} hours pass.");
                break;
            case Transition.Say say:
                Say(say.Text);
                break;
            case Transition.StartCutScene cutScene:
                ShowStage(cutScene.Scene, cutScene.Stage);
                break;
            case Transition.EndCutScene ended:
                FreeStage(ended.Scene);
                break;
            case Transition.ResumeTrek:
                ShowTrek();
                break;
            case Transition.PlayCredits:
                PlayCredits();
                break;
            case Transition.EndCredits:
                EndCredits();
                break;
            case Transition.PlayCinematic cinematic:
                PlayCinematic(cinematic.Cinematic);
                break;
            case Transition.EndCinematic:
                EndCinematic();
                break;
        }
    }

    /// <summary>The pause menu's sounds (<see cref="IPauseMenuHost"/>).</summary>
    void IPauseMenuHost.Cue(PauseMenuCue cue)
    {
        switch (cue)
        {
            case MenuSoundCue sound:
                _audio?.Play(sound.Sound);
                break;
        }
    }

    /// <summary>The System tab's Save, with the world as the menu opened over it (<see cref="SaveTo"/>).</summary>
    string? IPauseMenuHost.Save(string path) => SaveTo(path, _menu?.Snapshot);

    /// <summary>The screen the window is on, for the options' Video page.</summary>
    ScreenInfo IPauseMenuHost.Screen
    {
        get
        {
            var screen = DisplayServer.WindowGetCurrentScreen();
            var (size, usable, window) = (DisplayServer.ScreenGetSize(screen), DisplayServer.ScreenGetUsableRect(screen).Size, DisplayServer.WindowGetSize());
            return new ScreenInfo(size.X, size.Y, usable.X, usable.Y, window.X, window.Y, RefreshRate(screen), Renderers.Running);
        }
    }

    /// <summary>The release this is, which the title menu shows under its list.</summary>
    string? ITitleHost.Release => Views.ProgramUpdates.Name;

    /// <summary>A newer release the check found, which the title menu offers.</summary>
    string? ITitleHost.NewerRelease => Views.ProgramUpdates.Newer?.Name;

    /// <summary>A play test has the plugins it's handed, and no others to choose from.</summary>
    bool ITitleHost.HasModsPage => Mods is not null && _test is null;

    /// <summary>A screen's refresh rate to the nearest hertz, or 60 if the system doesn't say.</summary>
    private static int RefreshRate(int screen) => DisplayServer.ScreenGetRefreshRate(screen) is var rate and > 0 ? (int)Math.Round(rate) : 60;

    /// <summary>A battle no trek cued (<see cref="Transition.StartBattle"/>), which nothing in the runtime sends: it's said.</summary>
    private void SayBattle(BattleSetup setup) => Say($"A battle with {setup.Party?.ToString() ?? "a script's enemies"} would start.");

    /// <summary>A script's cue: the session has played its sounds, and the cut-scene carries out the rest.</summary>
    void Core.Scripts.IScriptHost.Cue(Core.Scripts.ScriptCue cue)
    {
    }

    void ITrekHost.Animate(LoadedMap map, SceneObject actor, int request)
    {
        if (_chunks!.Animator(map, actor) is { } animator)
            animator.Request = request;
    }

    void ITrekHost.Changed(LoadedMap map, SceneObject scene) => _changed.Add(map);

    /// <summary>The menu rolled up and the chunk's objects came or went: its scenery is built again before the frame.</summary>
    /// <summary>A script had the map gated again: what came, went or changed is drawn so before the frame, the ring's scenery too.</summary>
    void ITrekHost.GatedAgain(IReadOnlyList<(LoadedMap Map, IReadOnlyList<SceneObject> Scenery)> changed)
    {
        foreach (var (map, scenery) in changed)
            _chunks!.Place(map, scenery);
        _ring?.Regate();
    }

    void ITrekHost.PutOut(LoadedMap map, SceneObject scene) => _chunks!.PutOut(map, scene);

    /// <summary>
    /// The System tab's Save: writes the game to a save file (<see cref="GameSession.Save"/>), and beside it the world as
    /// the menu opened over it, the centre half of the view as the original's is (<c>QuestData::TakeSnapshot</c>), at
    /// twice the size the screen shows it rather than the original's 64 × 32. Returns why it couldn't, or null.
    /// </summary>
    private string? SaveTo(string path, Image? snapshot)
    {
        if (_session is not { } session || _player is null || _chunks is null)
            return "There's no game to save.";
        if (session.Save(path) is { } error)
            return error;
        if (snapshot is not null)
            SaveSnapshot(snapshot).SavePng(SaveSlot.ScreenshotPath(path));
        return null;
    }

    /// <summary>The centre half of a view, cut to 4:3 and scaled to 208 × 156.</summary>
    private static Image SaveSnapshot(Image view)
    {
        var height = view.GetHeight() / 2;
        var width = Math.Min(view.GetWidth() / 2, height * 4 / 3);
        var shot = view.GetRegion(new Rect2I((view.GetWidth() - width) / 2, (view.GetHeight() - height) / 2, width, height));
        shot.Resize(208, 156, Image.Interpolation.Lanczos);
        return shot;
    }

    /// <summary>
    /// The System tab's Load: starts the game again from a save, as the original's teleports there. The plugins stay
    /// loaded.
    /// </summary>
    private void LoadFrom(string path)
    {
        SaveGame save;
        try
        {
            save = SaveFile.Read(path, _plugins);
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or InvalidDataException)
        {
            Say(e.Message);
            return;
        }
        StartAgain(save);
    }

    /// <summary>
    /// The game is over (<see cref="Transition.GameOver"/>): Alaron's death scene or the ending's credits have ended, and the game starts
    /// again at the title, its intro cards first (<c>Game.Restart</c>, <c>0x8001f284</c>, by way of <c>Title.Frame</c>), on a new game.
    /// </summary>
    private void GameOver()
    {
        GD.Print("The game is over: back to the title.");
        StartAgain(toTitle: true);
    }

    /// <summary>Quit Game (<see cref="Transition.Quit"/>): the program ends, the window's size kept if it was waiting to be.</summary>
    private void Quit()
    {
        if (_windowSave is { } pending && !pending.IsStopped())
            _settings.Save(DataPaths.Settings);
        GetTree().Quit();
    }

    /// <summary>
    /// What the title menu's Update does once the game has gone, which the boot node sets: it shows the update page in the game's place
    /// (docs/systems/updates.md#the-update-page). Without it, Update quits.
    /// </summary>
    public Action? Update { get; init; }

    /// <summary>The title menu's Update (<see cref="Transition.InstallUpdate"/>): the settings are kept, and the boot node takes over.</summary>
    private void InstallUpdate()
    {
        _settings.Save(DataPaths.Settings);
        if (Update is null)
        {
            GetTree().Quit();
            return;
        }
        Update();
    }

    /// <summary>
    /// Shows the mods page in the game's place (docs/systems/mods.md#the-mods-page), which the boot node sets: for the title menu's Mods, with null, or as the mods stopped the game from
    /// starting, with what was said.
    /// </summary>
    public Action<string?>? Mods { get; init; }

    /// <summary>The title menu's Mods (<see cref="Transition.ShowMods"/>): the scene after the page is the title at its logo.</summary>
    private void ShowMods()
    {
        _settings.Save(DataPaths.Settings);
        _relaunch = new Relaunch(_launch, _pointLights, _spellFx, _battlePlan, _titlePlace) { ToTitle = true, TitleLogo = true };
        Mods?.Invoke(null);
    }

    /// <summary>Has the next scene load the plugins again, as the player has other mods now, and the sounds with them.</summary>
    public static void ForgetPlugins() => (_loadedPlugins, _bank) = (null, null);

    /// <summary>Quit Game's Return to Title (<see cref="Transition.ToTitle"/>): the scene starts again on a new game, at the title's logo.</summary>
    private void ToTitle() => StartAgain(toTitle: true, titleLogo: true);

    /// <summary>Saves the game to <c>quick</c> in the saves folder, as the System tab's Save does but without a picture (<see cref="SaveTo"/>).</summary>
    private void QuickSave()
    {
        if (_session is { CanSave: true })
            _recording?.Event(new TapeEvent(TapeEventKind.NotePlace));
        var path = Path.Combine(DataPaths.Saves, "quick" + SaveFile.Extension);
        Say(SaveTo(path, null) is { } error ? $"Can't save. {error}" : $"Saved to {path}");
    }

    /// <summary>Shows a message for a few seconds.</summary>
    private void Say(string text)
    {
        _message.Text = text;
        GetTree().CreateTimer(4).Timeout += () =>
        {
            if (_message.Text == text)
                _message.Text = "";
        };
    }
}
