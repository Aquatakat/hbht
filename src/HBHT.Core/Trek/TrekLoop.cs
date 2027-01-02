using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.Audio;
using HBHT.Core.Calendar;
using HBHT.Core.Cameras;
using HBHT.Core.Chunks;
using HBHT.Core.Combat;
using HBHT.Core.Controls;
using HBHT.Core.Events;
using HBHT.Core.Items;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Scenes;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Trek;

/// <summary>
/// What trek asks of whatever presents it: the runtime, or a test. Where trek's conversations and map objects lead, a battle
/// or a script's shop or training, comes as a <see cref="Core.Transition"/>.
/// </summary>
public interface ITrekHost : IScriptHost, ITransitionHost
{
    /// <summary>The player has come through a teleporter and stands at its arrival point.</summary>
    void Arrived();

    /// <summary>A conversation or sign showing has a new page, or has ended.</summary>
    void ConversationChanged();

    /// <summary>A wanderer's animation, which moves its body by its root motion.</summary>
    IRootMotion Motion(Wanderer wanderer);

    /// <summary>
    /// A script or a trigger had the loaded chunks' map objects gated again (<see cref="ScriptOp.WorldRegate"/>): the scene objects in
    /// <paramref name="changed"/>, if any, came, went or are drawn otherwise, by their maps, and the rest of their chunks' scenery is as
    /// it was. What's drawn of chunks that aren't loaded is to be gated again too. By default nothing is done.
    /// </summary>
    void GatedAgain(IReadOnlyList<(LoadedMap Map, IReadOnlyList<SceneObject> Scenery)> changed)
    {
    }

    /// <inheritdoc cref="IMapObjectHost.Animate"/>
    void Animate(LoadedMap map, SceneObject actor, int request);

    /// <inheritdoc cref="IMapObjectHost.Changed"/>
    void Changed(LoadedMap map, SceneObject scene);

    /// <summary>
    /// A scene object that goes out once reached, one of Oriana's path lights, went out this tick
    /// (<see cref="ChunkStreamer.PutOut"/>): it's no longer active, and nothing else in its chunk changed. By default
    /// it's told as any other change (<see cref="Changed"/>).
    /// </summary>
    void PutOut(LoadedMap map, SceneObject scene) => Changed(map, scene);

    /// <summary>Notes something for whoever's watching the log.</summary>
    void Log(string text);

    /// <summary>Notes a problem for whoever's watching the log, such as where a script stopped that the original would crash.</summary>
    void Warn(string text);
}

/// <summary>What a tick of trek came to.</summary>
public enum TrekStep
{
    /// <summary>Trek ran.</summary>
    Ran,
    /// <summary>Time passed, but the player and the world didn't move: the free camera is flying.</summary>
    Frozen,
    /// <summary>A cut-scene is cued and the screen is black: it takes over (<see cref="TrekLoop.Cued"/>).</summary>
    CutScene,
    /// <summary>A battle is cued and the screen is black: combat takes over (<see cref="TrekLoop.CuedBattle"/>).</summary>
    Battle,
}

/// <summary>
/// Trek, the original's free exploration (<c>gametrek.cpp</c>, <c>Trek_GameState</c>), as a loop over the
/// subsystems it shares with the rest of the game: the zone engine's world about the player (<see cref="Zone"/>),
/// the clock, map objects, the follow camera, the player's movement, the wanderers, conversations, and the fades
/// into a teleport or a cut-scene. Each <see cref="Tick"/> steps them in the original's order. What draws trek
/// reads the state here and is told what changed through <see cref="ITrekHost"/>.
/// </summary>
public sealed partial class TrekLoop : IMapObjectHost
{
    /// <summary>
    /// How a teleport fades (<c>set_teleport_pointer</c>, <c>handleZoneEngineFrame</c>, <c>appState_1</c>):
    /// out at 2/3 of full brightness a tick, black for 3 frames, then in at 1/15 a tick.
    /// </summary>
    public const float TeleportFadeOutPerTick = 2f / 3, TeleportFadeInPerTick = 1f / 15;

    /// <summary>Trek fades out into a cut-scene, and in after it, at 1/30 a tick (<c>FUN_80024c54</c>, <c>initGameTrek</c>).</summary>
    public const float CutSceneFadePerTick = 1f / 30;

    private readonly ITrekHost _host;
    /// <summary>The teleporter the player is going through once the screen is black.</summary>
    private TeleporterObject? _pending;
    /// <summary>The chunk the player was last in, to age what map objects remember as he crosses into another.</summary>
    private (int Row, int Column)? _centre;
    private ChunkRecord? _chunk;
    /// <summary>Whether trek has just been built again and hasn't ticked, so its fade-in hasn't stepped (<see cref="Resume"/>).</summary>
    private bool _resumed;
    /// <summary>The frames scene objects are drawn in, which <see cref="PutOut"/> goes by.</summary>
    private readonly FrameGate _drawFrame = new(Cadence.FrameTicks);

    /// <param name="zone">
    /// The zone engine trek's world is loaded in, about the player. Its rain lands on the solid surfaces every loaded chunk
    /// draws, where the original's find only the player's chunk's collision (<c>Zones.PlayerMap</c>): the user's choices, so
    /// that near a chunk's edge they don't fall through the next one, and they splash on roofs and not on invisible walls.
    /// </param>
    /// <param name="player">The player's body, which <see cref="GameSession.Start"/> sets down on the ground once the chunks are loaded.</param>
    /// <param name="camera">The follow camera, behind him.</param>
    public TrekLoop(GameState game, ITrekHost host, ZoneEngine zone, PlayerMotion player, FollowCamera camera)
    {
        Game = game;
        _host = host;
        Zone = zone;
        Player = player;
        Camera = camera;
        Wanderers = new Wanderers(game.Plugins) { Does = DoErrand, Sized = game.Sizes.Of };
        Use = new MapObjectUse(game, MenuText.From(game.Plugins), this) { World = zone.World, Camera = camera, PlayerRadius = player.Sphere.Radius };
        Hud = new TrekHud(game);
        Box = DialogueBox.For(game);
        PlayerSounds = game.LeaderRecord?.Sounds;
        PlayerGaze = new PlayerGaze(game.Plugins);
        // Each chunk's wanderers load before its sounds and lights.
        zone.Loaded += (_, map) => Wanderers.Load(map, Chunks.MapSet.CellSize, Chunks.World, Game.Memory, Game.Random.Wander);
        zone.Unloading += (_, map) => Wanderers.Unload(map);
        WireEnhancedCamera();
    }

    public GameState Game { get; }

    /// <summary>
    /// The zone engine trek's world is loaded in: the chunks around the player, their sounds and lights, the music, the
    /// weather's rain and its sounds, and bodies' footsteps and voices.
    /// </summary>
    public ZoneEngine Zone { get; }

    /// <summary>
    /// The player's sounds: the party leader's (<see cref="EntityRecord.Sounds"/>), which the session keeps as the leader changes. The
    /// original's are what every body has until it's given its own, Alaron's (<c>Player.Reset</c>).
    /// </summary>
    public BodySounds? PlayerSounds { get; set; }

    private readonly BodyAudio _playerAudio = new();

    /// <summary>The chunks around the player, which a teleport to another map set changes.</summary>
    public ChunkStreamer Chunks => Zone.Chunks;

    /// <summary>The loaded chunks' npcs' and encounters' bodies.</summary>
    public Wanderers Wanderers { get; }

    /// <summary>Using map objects, and the popups that shows.</summary>
    public MapObjectUse Use { get; }

    public PlayerMotion Player { get; }

    public FollowCamera Camera { get; }

    /// <summary>
    /// Trek's camera: the original's (<see cref="FollowCamera"/>) or the enhanced one (<see cref="EnhancedCamera"/>), which writes
    /// the follow camera's place in its stead (docs/systems/trek-camera.md).
    /// </summary>
    public CameraStyle CameraStyle { get; set; }

    /// <summary>The enhanced trek camera, which steps in the follow camera's stead under <see cref="CameraStyle.Enhanced"/>.</summary>
    public EnhancedTrekCamera EnhancedCamera { get; } = new();

    /// <summary>No hunter notices the player, an encounter walked into starts no battle, and camping isn't ambushed (<see cref="SessionSettings.Peaceful"/>).</summary>
    public bool Peaceful { get; set; }

    /// <summary>How much of the player's model is drawn, 0 to 1: the enhanced camera's fade as it comes close, else whole.</summary>
    public float PlayerFade => CameraStyle == CameraStyle.Enhanced ? EnhancedCamera.Fade(Camera.Position, Player.Sphere.Position) : 1;

    /// <summary>Whether the chunk he's in is an interior's, its terrain's camera the interiors' (<see cref="TerrainRecord.Camera"/>), which the enhanced camera frames closer.</summary>
    private bool Indoors => _chunk is not null && Game.Terrain(_chunk.Terrain) is { Camera: TerrainCamera.Interior };

    /// <summary>The player's animation, which moves him by its root motion.</summary>
    public IRootMotion PlayerAnimation { get; set; } = IActorMotion.Still;

    /// <summary>
    /// The party leader's body (<see cref="EntityBody"/>), whose shares of the player's animations time his uses of containers and
    /// teleporters, or null for the original's timing.
    /// </summary>
    public EntityBody? PlayerLook { get; set; }

    /// <summary>Where the player's head is turned, where it's a scene of its own as Alaron's is.</summary>
    public PlayerGaze PlayerGaze { get; }

    /// <summary>What's on the player's face, while a conversation says.</summary>
    public FaceShown PlayerShows { get; } = new();

    /// <summary>
    /// Gives the player's sphere the size it has in the leader's body in this map set (<see cref="PlayerMotion.RadiusFor"/>), as either
    /// changes.
    /// </summary>
    public void FitPlayer()
    {
        Player.Resize(PlayerMotion.RadiusFor(PlayerLook, Chunks.MapSet));
        Use.PlayerRadius = Player.Sphere.Radius;
    }

    /// <summary>
    /// The container or teleporter A used that waits for its share of the player's animation for it (<see cref="UseNearest"/>),
    /// with the controls dead meanwhile, or null.
    /// </summary>
    public MapObject? Using => _using?.Object;

    private UseUnderway? _using;

    /// <summary>The rules of what the sundial, the party's portraits, and the compass or the minimap show.</summary>
    public TrekHud Hud { get; }

    /// <summary>The player's nearest body and how far, from the last tick's push loop, which A can reach.</summary>
    public (Wanderer? Nearest, float Distance) Nearest { get; private set; }

    /// <summary>A teleport's fade.</summary>
    public ScreenFade TeleportFade { get; } = new();

    /// <summary>Trek's fades into and out of a cut-scene.</summary>
    public ScreenFade CutSceneFade { get; } = new();

    /// <summary>The screen's brightness, from 0 for black to 1.</summary>
    public float Brightness => MathF.Min(TeleportFade.Brightness, CutSceneFade.Brightness);

    /// <summary>Whether a teleport is fading out, before the player goes through.</summary>
    public bool Teleporting => _pending is not null;

    /// <summary>A cut-scene waiting for trek to fade out, or for its host to start it.</summary>
    public CutSceneLaunch? Cued { get; private set; }

    /// <summary>The last places the player stood, which fleeing a battle goes back to.</summary>
    public Breadcrumbs Breadcrumbs { get; } = new();

    /// <summary>Where the player stands, as a breadcrumb keeps it, with the follow camera's eye, or null out of the chunks.</summary>
    public Breadcrumb? Standing => Chunks.ChunkAt(Player.Sphere.Position) is { } chunk
        ? new Breadcrumb(Chunks.MapSet.Id, chunk.Row, chunk.Column, Player.Sphere.Position - Chunks.Origin(chunk), Player.Heading,
            Camera.Position - Chunks.Origin(chunk), Player.Grounded || OnGround())
        : null;

    /// <summary>The battle trek is fading out into, which starts once the screen is black.</summary>
    public BattleSetup? CuedBattle { get; private set; }

    /// <summary>
    /// Whether trek starts again at a named place of its map set rather than simply where the player stood (the original's
    /// saved <c>Zones.Chunk</c>, <c>Zones.SavedPlace</c> at <c>0x800d9092</c>, not −1): only the Goblin Ambush's end puts the
    /// party there (<see cref="Keep"/>), and going through a teleporter leaves it (<c>TeleportPlayer</c>, <c>0x8000bb54</c>).
    /// While it holds, a cut-scene's end chains into the tangible script object at the player's place
    /// (<see cref="GameSession.EndCutScene"/>).
    /// </summary>
    public bool AtPlace { get; private set; }

    /// <summary>
    /// Trek begins, the player set down and the chunks loaded about him, before the first tick: the zone engine hears from
    /// the follow camera, the HUD starts, the chunk's music is asked for and the breadcrumbs are all where he stands.
    /// </summary>
    public void Begin()
    {
        Zone.Camera = Camera;
        Hud.Start();
        Zone.RequestMusic(Chunks.ChunkAt(Player.Sphere.Position));
        ResetBreadcrumbs();
    }

    /// <summary>All the breadcrumbs where the player stands, as trek is built (<c>Zones.ResetBreadcrumbs</c>).</summary>
    private void ResetBreadcrumbs()
    {
        if (Standing is { } here)
            Breadcrumbs.Reset(here);
    }

    /// <summary>
    /// The player is in a chunk: the sky follows it (<see cref="Sky.SkyDirector.Enter"/>), its world map region is found
    /// (<see cref="ZoneEngine.EnterRegion"/>), its terrain is written into the flags, and another terrain may change the weather. Crossing into another chunk is a
    /// teleport in the original (<c>ConfirmPlayerWithinZone</c>), which ages what map objects remember.
    /// </summary>
    public void Enter(ChunkRecord? chunk)
    {
        Zone.Sky.Enter(chunk);
        if (chunk is not null && _centre != (chunk.Row, chunk.Column))
        {
            if (_centre is not null)
                Game.Memory.Age();
            _centre = (chunk.Row, chunk.Column);
        }
        if (chunk is null || chunk == _chunk)
            return;
        _chunk = chunk;
        Zone.RequestMusic(chunk);
        Zone.EnterRegion(chunk);
        Game.EnterTerrain(chunk.Terrain);
        Hud.Arrive(Game.Terrain(chunk.Terrain)?.SkyDrawn ?? true);
    }

    /// <summary>
    /// One 60 Hz tick of trek, as the original orders it: the fades, the clock, the map objects the player
    /// touches, the camera, the player, the wanderers' decisions and then their bodies, a conversation's
    /// tick, the trigger triangles he treads on and a trigger triangle's camera, and once a frame what goes out once
    /// reached (<see cref="PutOut"/>). A popup stops only the
    /// clock (<c>TickGameTime</c>, skipped while <c>isPaused</c>), as in the original: the
    /// sun stops, while bodies, animations and clouds go on, and the player's input goes to the popup. A
    /// conversation stops the clock and the wanderers' decisions too, and a fade takes the player's input.
    /// </summary>
    /// <param name="readInput">The player's controls, read only when trek takes them.</param>
    /// <param name="frozen">Whether only time passes, as while the free camera flies.</param>
    public TrekStep Tick(Func<PlayerInput> readInput, bool frozen = false)
    {
        StepFades();
        if (Cued is not null && !CutSceneFade.Fading)
            return TrekStep.CutScene;
        if (CuedBattle is not null && !CutSceneFade.Fading)
            return TrekStep.Battle;
        var fading = TeleportFade.Fading || CutSceneFade.Fading;
        // Walking into map objects and onto trigger triangles has no fade term (MapObjects.CanStart, 0x80010d08): only a
        // teleport's fade and trek's fading out into a cut-scene or a battle hold them, so trek's first tick after it's built
        // again can start a cut-scene while the screen is still black, as the Goblin Ambush's end into Oriana's hut does.
        var touching = !TeleportFade.Fading && CutSceneFade.Mode != FadeMode.Out;
        // Bgm.Update waits for a fade to end, so the music changes once the screen is up.
        Zone.Audio.HoldMusic = fading;
        Enter(Chunks.ChunkAt(Player.Sphere.Position));
        GateAgain();
        // The clock stops under a popup or a conversation.
        var talking = Conversation is not null;
        // NewJournalEntryPopup: with nothing else up, a new entry is told once, and its flag cleared. The port brings the network
        // up to date first, the user's choice: 1.0 tells an entry only once something happens to read a derived flag, so some
        // waited for a chest, a door or a border (docs/systems/flags.md). What's said is the base plugin's trigger on the event.
        var newEntry = Game.Flags.Handle(Game.StateFlagsRecord.NewJournalEntry);
        if (!fading && Use.Popup is null && !talking)
        {
            if (Game.Flags.Dirty)
                Game.Flags.Process();
            if (Game.Flags.Peek(newEntry))
            {
                Game.Flags.Set(newEntry, false);
                Game.Triggers.Fire(Game, GameEvents.JournalAdded, Game.Flags.NewestJournalEntry, _host.Warn, _host, Use.Tell);
            }
        }
        // HandleZoneEngineFrame's weather (RenderSky's lightning and ProcessWeather), whatever stops the clock; then TickGameTime.
        Zone.StepWeather(_chunk is null || (Game.Terrain(_chunk.Terrain)?.SkyDrawn ?? true), Zone.Precipitation);
        // HandleZoneEngineFrame keeps where he stands, in trek's zone engine alone.
        if (Standing is { } standing)
            Breadcrumbs.Tick(standing);
        if (Use.Popup is null && !talking)
            Game.PassTime(1);
        if (frozen)
            return TrekStep.Frozen;

        var world = Chunks.World;
        var motion = Player;
        // ProcessVoxelObjects comes before the player moves. Through a teleport's fade, only camera
        // objects work, so the camera is where the room's puts it as the screen comes up, and in a
        // conversation too, so one holding the camera keeps it rather than the conversation's.
        var playing = !fading;
        var seen = PlayerGaze.Choose(Chunks.All.Select(c => c.Map), world, motion.Sphere.Position, motion.Heading);
        // The enhanced conversation camera takes the camera from camera objects until the conversation ends.
        var directed = Conversation?.Director is not null;
        if (Chunks.MapAt(motion.Sphere.Position) is { } centre)
        {
            var at = motion.Sphere.Position - centre.Origin;
            if (touching && !talking)
                Use.Touch(centre, at);
            else if (!directed)
                Use.TouchCameras(centre, at);
        }
        // The animation a use asked for holds while trek doesn't read the controls, and goes as it reads them again (Actor::Move).
        // So does a mod's menu that the world goes on under.
        var gated = fading || Use.Popup is not null || talking || _using is not null || Game.Menus.Up.Count > 0;
        if (!gated)
            motion.Latched = null;
        var input = gated ? new PlayerInput(Vector2.Zero) : readInput();
        // Actor::Move: the stick pushed lowers the portraits, but not while it orbits the camera.
        if (!input.Locked && input.Pushed)
            Hud.Raise(false);
        var before = motion.Sphere.Position;
        _sneaking = input.Sneak;
        if (Conversation is { With: not null } framing)
            framing.Frame(Camera, world, Chunks.Visible, Wanderers.All);
        else if (CameraStyle == CameraStyle.Enhanced && !Camera.Held)
            EnhancedCamera.Step(Camera, world, Chunks.Visible, motion.Sphere.Position, motion.Heading, Indoors,
                input.Orbit ? input.OrbitStick : Vector2.Zero, input.Pushed && !input.Locked);
        else
            Camera.Step(world, motion.Sphere.Position, motion.Heading);
        Zone.Listen();
        var keys = Zone.Keys;
        StepPlayer(world, motion, input, Camera, keys.Sounding(PlayerAnimation, _playerAudio, PlayerSounds, motion.Sphere), SteerBy);
        if (motion.FellOut)
        {
            Rescue();
            before = motion.Sphere.Position;
        }
        if (_using is { } underway)
            StepUse(underway, fading);
        // WanderTick, which a popup, a conversation, the menu and a fade stop.
        if (playing && Use.Popup is null && !talking)
        {
            foreach (var w in Wanderers.Tick(world, motion.Sphere.Position, motion.Request, Game.Party, Game.Random.Wander,
                Game.Weather.FogTime, Peaceful, Camera.Aim))
            {
                // A hunting npc, a mod's (docs/systems/wanderers.md#wandering-noticing-and-chasing), talks to him as it catches him, as using it would.
                if (w.Talks)
                    ((IMapObjectHost)this).Talk(w.Map, w.Party);
                else
                    CueBattle(Battle(BattleSource.Wanderer, w.Map, w.Party, ambush: true) with { Pace = Wanderers.NoticedAs });
            }
        }
        // ProcessPlayers: the player is the first body, then the rest move and push.
        Nearest = Wanderers.Step(world, motion.Sphere, before, Chunks.MapAt(motion.Sphere.Position)?.Key, Camera.Aim,
            w => keys.Sounding(_host.Motion(w), w.Audio, w.Sounds, w.Body.Sphere));
        if (Conversation is { } conversation && conversation.Tick())
            Refresh();
        PlayerShows.Step();
        foreach (var w in Wanderers.All)
            w.Shows.Step();
        // The box's cursor pulses while a conversation shows (WidgetScrollMenu::Tick), and the box fades in and out, as
        // map objects' popups do.
        Box.Step();
        Use.Step();
        foreach (var (part, target) in motion.Sphere.Trod)
        {
            if (Chunks.Map(part) is not { } map)
                continue;
            if (touching && !talking)
                Use.Tread(map, target, motion.Sphere.Position - map.Origin);
            else if (!directed)
                Use.TreadCamera(map, target);
        }
        if (!directed)
            Use.StepCameras(motion.Sphere.Position);
        if (PlayerAnimation is IActorMotion animation)
            PlayerGaze.Step(PlayerLook, animation.State, animation.Frame, motion.Body, seen);
        StepSounds();
        if (HudShown)
        {
            var chunk = Chunks.ChunkAt(motion.Sphere.Position);
            Hud.Tick(Chunks.MapSet, chunk, chunk is null ? motion.Sphere.Position : motion.Sphere.Position - Chunks.Origin(chunk), Game.Flags);
        }
        else if (!HudSeen)
            Hud.Wait();
        // RenderVoxelScenes, as the frame is drawn.
        if (_drawFrame.Tick())
            PutOut();
        return TrekStep.Ran;
    }

    /// <summary>What someone's errand does beyond their own body (<see cref="Trek.Wanderers.Does"/>): a flag, the map gated again, a sound heard from where they stand.</summary>
    private void DoErrand(Wanderer who, ScriptOp op)
    {
        switch (op)
        {
            case ScriptOp.FlagSet set:
                Game.Flags.TrySet(set.Flag, true);
                break;
            case ScriptOp.FlagClear clear:
                Game.Flags.TrySet(clear.Flag, false);
                break;
            case ScriptOp.WorldRegate:
                ((IScriptWorld)Game).Regate();
                break;
            case ScriptOp.SoundPlay play:
                Zone.Keys.Sound(who.ErrandAudio, play.Sound, who.Body.Sphere.Position);
                break;
        }
    }

    /// <summary>
    /// Puts out what goes out once reached, Oriana's path lights, once a frame (<see cref="Cadence.FrameTicks"/>), as
    /// the original does as it draws the scene objects (<c>RenderVoxelScenes</c>), from the player and the follow camera
    /// (<see cref="ChunkStreamer.PutOut"/>), and tells the host of each. It's game state, which a save keeps, so it goes by
    /// the original's cone of view (<see cref="ViewCone.Original"/>), of a 4:3 screen, whatever the window's shape, and not
    /// by the view the runtime draws from: a wider window doesn't put a light out sooner. It goes by the original's distances
    /// too, whatever the draw distance (<see cref="LoadedMap.PutOutDistances"/>).
    /// </summary>
    private void PutOut()
    {
        var view = SceneView.Aimed(Player.Sphere.Position, Camera.Position, Camera.Aim, ViewCone.Original);
        foreach (var (map, scene) in Chunks.PutOut(view))
            _host.PutOut(map, scene);
    }

    /// <summary>
    /// The player's step in trek (<c>Actor::Move</c>): first what the controls ask of the trek camera, R held
    /// orbiting it about him and otherwise following, and his standing still anchoring it; then he moves, up on the
    /// stick being the way the camera looks.
    /// </summary>
    /// <param name="steerBy">A look to turn the stick by in place of the camera's (<see cref="SteerBy"/>).</param>
    public static void StepPlayer(CollisionWorld world, PlayerMotion player, PlayerInput input, FollowCamera camera, IRootMotion animation,
        Vector2? steerBy = null)
    {
        if (input.Orbit)
            camera.Orbit(player.Sphere.Position, input.OrbitStick, moving: input.Free && input.Pushed);
        else
            camera.Follow();
        if (!input.Locked && !input.Pushed)
            camera.Anchor(player.Sphere.Position);
        player.Step(world, input.Move, steerBy ?? camera.LookXZ, animation);
    }

    /// <summary>
    /// A look across the ground to turn the stick by in place of the camera's, for a tick: a recording replayed under another camera
    /// sets it to the look the player steered by as they played, so he walks the path he walked (docs/systems/cameras.md, the camera
    /// recordings). Null in play, where the stick is always the camera's.
    /// </summary>
    public Vector2? SteerBy { get; set; }

    /// <summary>
    /// The map's sounds follow the player and the camera, as in trek, and in the pause menu, which steps them too with
    /// everything held still.
    /// </summary>
    public void StepSounds() => Zone.StepSounds(Player.Sphere.Position);

    /// <summary>
    /// Steps a teleport's fade: out, black for a few frames, then the player goes through and it fades
    /// in. The original fades out only if nothing else is fading, and teleports once it's done.
    /// </summary>
    private void StepFades()
    {
        TeleportFade.Step();
        if (_pending is { } teleporter && !TeleportFade.Fading)
        {
            _pending = null;
            TeleportFade.In(TeleportFadeInPerTick, fromBlack: false);
            // He comes through standing, his animation for the door cut short, the port's, the user's choice.
            if (Player.Latched == Body.UseTeleporter)
                Player.Stand(PlayerAnimation);
            GoThrough(teleporter);
        }
        // Trek's first frame after it's built again is drawn black: InitGameTrek starts the fade-in after the frame's
        // ScreenFade.Step (0x8001f330), which raises it from the next.
        if (_resumed)
            _resumed = false;
        else
            CutSceneFade.Step();
    }

    /// <summary>
    /// Takes the player through a teleporter (<c>TeleportPlayer</c>): what map objects remember ages, the
    /// destination's chunks load, in another map set if need be, and he's set down at the arrival point
    /// facing its way. The camera goes with him, outdoors or in an interior by the chunk's terrain, to the
    /// teleporter's camera point if it has one (<see cref="FollowCamera.Arrive"/>).
    /// </summary>
    private void GoThrough(TeleporterObject teleporter)
    {
        if (TeleportArrival.For(Game.Plugins, teleporter) is not { } arrival)
        {
            _host.Transition(new Transition.Say($"{teleporter.Label} leads to a chunk no plugin has."));
            return;
        }
        Game.Memory.Age();
        AtPlace = false;
        if (arrival.Set.Id != Chunks.MapSet.Id)
        {
            Zone.ChangeMapSet(arrival.Set);
            Wanderers.Clear();
            FitPlayer();
        }
        var origin = Chunks.Origin(arrival.Chunk);
        var point = origin + arrival.Position;
        Chunks.Update(point);
        Use.ClearCameras();
        // The weather's emitters are forgotten, then every emitter still spawning is killed, theirs among them, so the
        // rain starts again about the player from the next frame, asking for the rain sky again; its loop plays on.
        Game.Weather.Forget(Zone.Precipitation);
        Zone.Particles?.KillActive();
        var motion = Player;
        var from = motion.Sphere.Position;
        // Set down near the arrival's height, its sphere's bottom there, or failing that from on high, twice.
        var radius = motion.Sphere.Radius;
        var (ground, grounded) = Body.SetDown(Chunks.World, point, radius, Game.Random.World, near: point.Y - radius);
        if (!grounded)
            ground = Body.SetDown(Chunks.World, ground, radius, Game.Random.World).Position;
        motion.Sphere.Position = ground;
        motion.Sphere.Velocity = Vector3.Zero;
        if (arrival.Heading is { } heading)
            motion.Heading = heading;
        _centre = (arrival.Chunk.Row, arrival.Chunk.Column);
        Enter(arrival.Chunk);
        var camera = arrival.Camera is { } local ? origin + local : (Vector3?)null;
        Camera.Arrive(from, motion.Sphere.Position, motion.Heading, FollowCamera.ModeFor(Game.Plugins, arrival.Chunk), camera);
        ArriveEnhanced(kept: camera is not null);
        // The sky's colours are worked out again where he is, before he's shown there.
        Zone.Sky.Apply();
        _host.Arrived();
    }

    /// <summary>
    /// The enhanced trek camera arrives with the player, under <see cref="CameraStyle.Enhanced"/>: at the arrival frame
    /// (<see cref="EnhancedTrekCamera.Arrive"/>), or from a teleporter's own camera point, <paramref name="kept"/>, where the
    /// follow camera has just been put.
    /// </summary>
    private void ArriveEnhanced(bool kept, bool door = true)
    {
        if (CameraStyle != CameraStyle.Enhanced)
            return;
        var at = Player.Sphere.Position;
        EnhancedCamera.Arrive(Camera, Chunks.World, Chunks.Visible, at, Player.Heading, Indoors, kept, door);
    }

    /// <summary>
    /// A in trek: uses the map object the player reaches in the chunk he's in (<c>obj_ref_func</c>). A container or a teleporter
    /// asks for his animation for it, which holds while the use keeps trek from reading the controls (<see cref="PlayerMotion.Latched"/>),
    /// and is used at its share of that animation (<see cref="EntityBody.StrikeFor"/>):
    /// at once in the base game, as in 1.0, which uses it and then asks (<c>MapObjectUse.Reach</c>, <c>0x80004A58</c>). 1.0 asks
    /// only when A weighed more than one object, and the port always does, the user's choice.
    /// </summary>
    public bool UseNearest()
    {
        var sphere = Player.Sphere;
        if (Use.Popup is not null || Chunks.MapAt(sphere.Position) is not { } map)
            return false;
        (PartyObject, Vector3, float)? body = null;
        if (Nearest is ({ } nearest, var distance) && nearest.Map == map && Wanderers.Reaches(nearest, distance, sphere))
            body = (nearest.Party, nearest.Body.Sphere.Position - map.Origin, distance);
        if (Use.Reach(map, sphere.Position - map.Origin, Player.Heading, sphere.Radius, body) is not { } o)
            return false;
        var (request, strike) = o switch
        {
            ContainerObject => ((int?)Body.OpenContainer, PlayerLook?.StrikeFor(Body.OpenContainer) ?? EntityBody.DefaultOpenStrike),
            TeleporterObject => (Body.UseTeleporter, PlayerLook?.StrikeFor(Body.UseTeleporter) ?? EntityBody.DefaultOpenStrike),
            _ => ((int?)null, 0f),
        };
        Player.Latched = request;
        if (request is { } asked && strike > 0)
            _using = new UseUnderway(map, o, asked, strike);
        else
            Use.Use(map, o);
        return true;
    }

    /// <summary>A container or a teleporter A used, waiting for its share of the player's animation for it.</summary>
    private sealed class UseUnderway(LoadedMap map, MapObject used, int request, float strike)
    {
        public LoadedMap Map { get; } = map;
        public MapObject Object { get; } = used;
        public int Request { get; } = request;
        public float Strike { get; } = strike;

        /// <summary>Whether his actor has entered a state under the request.</summary>
        public bool Seen { get; set; }

        /// <summary>Whether his actor has reached the share of that state, which a fade may keep it from being used at yet.</summary>
        public bool Due { get; set; }
    }

    /// <summary>
    /// A tick of a use waiting for its share of the player's animation: it's used at that frame of the first state his actor enters
    /// under the request, which may wait for the state he's in to end, or at once with no animation. An actor without the animation
    /// starts its state again under the request, and times it by that. It's used then if the object is still there to use. Each of
    /// his actor's ticks this tick is read (<see cref="Body.Played"/>), since at a faster pace a tick can play two, and through a
    /// fade, which only holds the use back. Once the animation has played out (<see cref="PlayerMotion.Latched"/> gone) it's due
    /// whatever its share, so a share past 1 can't keep the controls dead.
    /// </summary>
    private void StepUse(UseUnderway underway, bool fading)
    {
        if (PlayerAnimation is IActorMotion)
        {
            foreach (var played in Player.Body.Played)
            {
                if (played.Entered && played.EntryRequest == underway.Request)
                    underway.Seen = true;
                if (underway.Seen && played.Frame >= (int)(played.StateLength * underway.Strike))
                    underway.Due = true;
            }
            if (underway.Seen && Player.Latched is null)
                underway.Due = true;
        }
        else
            underway.Due = true;
        if (!underway.Due || fading)
            return;
        _using = null;
        if (Chunks.MapAt(Player.Sphere.Position) == underway.Map && underway.Map.IsActive(underway.Object.Index))
            Use.Use(underway.Map, underway.Object);
    }

    /// <summary>
    /// The cued cut-scene starts, once <see cref="Tick"/> says so: trek's world goes, and the cut-scene is
    /// its host's to play on its own stage (<see cref="ZoneEngine.Stage"/>).
    /// </summary>
    public CutSceneLaunch BeginCutScene()
    {
        var cued = Cued ?? throw new InvalidOperationException("No cut-scene is cued.");
        Cued = null;
        // The stage is built as trek's world is (InitZoneEngine), and the weather drawn carries on into it.
        Free();
        return cued;
    }

    /// <summary>
    /// Trek's world goes (<c>clear_HUD_elements</c>): the zone engine's (<see cref="ZoneEngine.Free"/>), its chunks with
    /// their collision, sounds and lights, and the rain's emitters, which the weather forgets; then the wanderers and the
    /// cameras holding the view.
    /// </summary>
    /// <remarks>
    /// The weather drawn carries on, the user's choice: what's falling, how hard, the fog, the rain sky and the rain loop
    /// go on through the stage or the world built again (<see cref="Weather"/>), where the original's
    /// <c>FreeZoneEngine</c> stops the loop (<c>Weather.Free</c>, <c>0x8001e030</c>) and its <c>InitZoneEngine</c>
    /// clears the rest (<c>Weather.Init</c>, <c>0x8001e010</c>). A battle's arena is a stage of trek's zone
    /// engine as a cut-scene's is, with trek's world freed here and built again through <see cref="Rebuild"/>, and so
    /// carries the weather the same way.
    /// </remarks>
    public void Free()
    {
        Zone.Free();
        Wanderers.Clear();
        _arriving.Clear();
        Nearest = default;
        _using = null;
        Player.Latched = null;
        Use.ClearCameras();
    }

    /// <summary>
    /// The pause menu has rolled up. The loaded chunks stay as they are, as in 1.0, which keeps every one it holds
    /// (docs/systems/map-objects.md#gating-again).
    /// </summary>
    public void MenuClosed()
    {
        // What was trained, worn or drunk in the menu may have changed what the flags over the party's skills read.
        Game.Flags.MarkOutOfDate();
    }

    /// <summary>The npcs and encounters gating again made there whose place the player stands in, which wait for him to step out of it.</summary>
    private readonly List<(LoadedMap Map, PartyObject Party)> _arriving = [];

    /// <summary>
    /// Gates every map object of the loaded chunks again, where a script or a trigger has asked (<see cref="GameState.RegateAsked"/>),
    /// once trek has nothing up: no conversation, popup or page, and no fade out into a cut-scene or a battle, whose end loads
    /// the world again anyway. So a conversation's is done on the tick after the press that ends it, before the journal's notice, and a
    /// shop's or training's as its window has closed. Those who go leave first, so whoever takes a talker's place can stand there at once.
    /// One whose place the player stands in comes once he's out of it (<see cref="Wanderers.HasRoom"/>), and scenery that blocks the way
    /// can be walked through until then (<see cref="ChunkStreamer.Settle"/>).
    /// </summary>
    private void GateAgain()
    {
        if (!Game.RegateAsked && _arriving.Count == 0 && !Chunks.Settling || Conversation is not null || Backdrop is not null || Use.Popup is not null
            || Cued is not null || CuedBattle is not null)
            return;
        if (Game.RegateAsked)
        {
            Game.RegateAsked = false;
            Game.Flags.MarkOutOfDate();
            var changes = Chunks.GateAgain(Player.Sphere);
            foreach (var (map, change) in changes)
            {
                foreach (var o in change.Went)
                {
                    if (o is SoundObject sound)
                        Zone.Sounds.Stop(map, sound);
                    else if (o is PartyObject party && Wanderers.Of(map, party) is { } gone)
                    {
                        Wanderers.Free(gone);
                        if (Nearest.Nearest == gone)
                            Nearest = default;
                    }
                }
                foreach (var party in change.Came.OfType<PartyObject>())
                {
                    if (!_arriving.Contains((map, party)))
                        _arriving.Add((map, party));
                }
            }
            _host.GatedAgain([.. changes.Where(c => c.Changes.Scenery.Count > 0).Select(c => (c.Map, c.Changes.Scenery))]);
        }
        Chunks.Settle(Player.Sphere);
        for (var i = 0; i < _arriving.Count;)
        {
            var (map, party) = _arriving[i];
            // Gone with its chunk, which gives it its body as it loads again, or by its gates since.
            var waits = Chunks.Map(map.Key) == map && map.IsActive(party.Index);
            if (waits && !Wanderers.HasRoom(map, party, Player.Sphere))
            {
                i++;
                continue;
            }
            _arriving.RemoveAt(i);
            if (waits)
                Wanderers.Load(map, party, Chunks.MapSet.CellSize, Chunks.World, Game.Memory, Game.Random.Wander);
        }
    }

    /// <summary>
    /// Loads the map set's chunks and their wanderers again where the player stands, as trek starts again
    /// after a cut-scene, a battle, a backdrop or the help menu (<c>initGameTrek</c>): every map object is gated by
    /// the flags as they are now, the wanderers start at their home nodes, and the HUD starts again, the portraits
    /// coming up and the minimap growing (<see cref="TrekHud.Start"/>). The weather drawn carries on (<see cref="Free"/>).
    /// </summary>
    public void Rebuild()
    {
        // The party may have changed in what's over, as by a death in a battle.
        Game.Flags.MarkOutOfDate();
        Free();
        Chunks.Update(Player.Sphere.Position);
        // Every object has just been gated.
        Game.RegateAsked = false;
        ResetBreadcrumbs();
        Hud.Start();
    }

    /// <summary>
    /// Where trek starts again becomes <paramref name="position"/> in <paramref name="place"/>'s chunk, facing
    /// <paramref name="heading"/>, in another map set if need be: the kept place rewritten, as the Goblin Ambush's end takes the
    /// party to Oriana's hut (<c>Combat.Exit</c>'s <c>Zones.SavedPosition</c>). Trek's world must be freed, as it is under a
    /// battle; <see cref="Resume"/> builds it there.
    /// </summary>
    public void Keep(RecordId place, Vector3 position, Vector2 heading)
    {
        if (Game.Plugins.TryGet<ChunkRecord>(place) is not { } chunk || Game.Plugins.TryGet<MapSetRecord>(chunk.MapSet) is not { } set)
        {
            _host.Transition(new Transition.Say($"No plugin has {place}, where trek starts again."));
            return;
        }
        if (set.Id != Chunks.MapSet.Id)
        {
            Zone.ChangeMapSet(set);
            FitPlayer();
        }
        // The place is where the centre of the original's sphere is, so another size stands on the same ground.
        Player.Sphere.Position = Chunks.Origin(chunk) + position + new Vector3(0, Player.Sphere.Radius - PlayerMotion.Radius, 0);
        Player.Sphere.Velocity = Vector3.Zero;
        Player.Heading = heading;
        _centre = (chunk.Row, chunk.Column);
        AtPlace = true;
    }

    /// <summary>
    /// Trek comes back after a cut-scene or a battle: its world where the player stood, the follow camera aimed at
    /// him and swinging round quickly, and the screen fading in. Having <paramref name="fled"/> a battle, he stands at the
    /// breadcrumb in the map set farthest from where it began, facing as he did there and with the camera's eye where it
    /// was then, so it starts behind him as it was rather than from where the battle began (<c>InitZoneEngine</c>,
    /// <c>0x8000DF84</c>, with <c>Zones.Fled</c> set, copies the breadcrumb over the kept place, and <c>InitGameTrek</c>,
    /// <c>0x80020F40</c>, puts the body, its heading and the camera's eye from it). He isn't set down, as the original puts
    /// him exactly where it kept him.
    /// </summary>
    public void Resume(bool fled = false)
    {
        if (fled && Standing is { } start && Breadcrumbs.Find(start, farthest: true) is { } crumb
            && Chunks.Chunk(new ChunkKey(Chunks.MapSet.Id, crumb.Row, crumb.Column)) is { } chunk)
        {
            var origin = Chunks.Origin(chunk);
            Player.Sphere.Position = origin + crumb.Local;
            Player.Heading = crumb.Heading;
            Camera.PlaceAt(origin + crumb.Eye);
        }
        Rebuild();
        var at = Player.Sphere.Position;
        Enter(Chunks.ChunkAt(at));
        // InitZoneEngine asks for the music again, which the cut-scene's stage may have changed.
        Zone.RequestMusic(Chunks.ChunkAt(at));
        Camera.AimAt(at);
        Camera.Snap = 1;
        CutSceneFade.In(CutSceneFadePerTick);
        _resumed = true;
    }

    /// <summary>
    /// Camps where the player stands (<c>Party::CampAmbushCheck</c>): refused where the chunk's terrain allows none, as the
    /// World tab's Camp asks too (<see cref="Camping.Allowed"/>); otherwise ambushed, which waits for combat, or healed by half, with the camp
    /// scene cued: the triggers on <see cref="GameEvents.CampStarted"/> about the chunk go off while the camping record's check
    /// flag is set, and the script one starts (<c>dialoug_ref_obj_func</c>: the base plugin's start the first script object in
    /// the chunk whose enabling flag is a camp scene's and holds, wherever it is), or else the Campsite's
    /// (<c>campfire_func</c>). Eight hours pass when the scene ends, as it's a <c>rest</c> script. Where no one ambushes
    /// the party (<see cref="BattleSetup.CampAmbushers"/>: terrain 27) there's no ambush roll, the user's choice: the original
    /// rolls and crashes setting up a battle with no enemies (<c>Combat.CreateEnemyCombatants</c>, <c>0x8005d03c</c>).
    /// </summary>
    public CampOutcome Camp()
    {
        var rules = Game.Camping;
        var at = Player.Sphere.Position;
        var chunk = Chunks.ChunkAt(at);
        var terrain = chunk is not null ? Game.Plugins.TryGet<TerrainRecord>(chunk.Terrain) : null;
        if (!Camping.Allowed(Game.Plugins, chunk?.Id))
            return CampOutcome.Refused;
        var factor = Camping.Factor(Game.Plugins, chunk?.Id);
        if (!Peaceful && BattleSetup.CampAmbushers(terrain, Game.Plugins, Game.Party).Count > 0
            && Camping.Ambushed(rules, factor, Game.Party, Game.Flags.IsSet, Game.Random.World))
        {
            var (place, terrainIndex) = Here();
            CueBattle(BattleSetup.CampAmbush(place, terrainIndex, Game.Plugins, Game.Party));
            return CampOutcome.Ambushed;
        }
        Game.Party.CampHeal(rules.Heal, rules.Hours, Game.Random.Combat);

        Game.Flags.TrySet(rules.Checking, true);
        var started = Game.Triggers.Fire(Game, GameEvents.CampStarted, Chunks.ChunkAt(at)?.Id, _host.Warn, _host);
        Game.Flags.TrySet(rules.Checking, false);
        if (started is not null and not ScriptOp.StartScript)
            _host.Warn($"A trigger on {GameEvents.CampStarted} takes over with {started.Name}; only script.start can, and it's passed over.");
        var source = started is ScriptOp.StartScript start ? start.ScriptObject : rules.Campsite;
        if (ChunkRecord.Find(Game.Plugins, source) is ScriptObject scene && CutSceneLaunch.Of(Game.Plugins, scene, source) is { } launch)
            Cue(launch);
        else
            _host.Transition(new Transition.Say("The party camps, but there's no camp scene to show; eight hours would pass."));
        return CampOutcome.Camped;
    }

    /// <summary>
    /// Asks for a cut-scene (<c>dialoug_func</c>, then <c>funcs0[1]</c>): trek fades out, and it starts once
    /// the screen is black. One at a time, and none once a battle is cued.
    /// </summary>
    public void Cue(CutSceneLaunch launch)
    {
        if (Cued is not null || CuedBattle is not null)
            return;
        Cued = launch;
        CutSceneFade.Out(CutSceneFadePerTick);
    }

    /// <inheritdoc cref="Cue(CutSceneLaunch)"/>
    public void Cue(ScriptRecord script, ScriptStart start, RecordId stage) => Cue(new CutSceneLaunch(script, start, stage));

    /// <summary>
    /// Asks for a battle (<c>TrekLoop.QueueState(2)</c>, <c>0x8001FF04</c>): trek fades out as into a cut-scene, and
    /// combat starts once the screen is black (<see cref="TrekStep.Battle"/>). One at a time, and none once a cut-scene is
    /// cued.
    /// </summary>
    public void CueBattle(BattleSetup setup)
    {
        if (Cued is not null || CuedBattle is not null)
            return;
        CuedBattle = setup;
        CutSceneFade.Out(CutSceneFadePerTick);
    }

    /// <summary>
    /// The cued battle starts, once <see cref="Tick"/> says so: trek's world goes, and the battle is its host's to play on
    /// its arena (<see cref="ZoneEngine.Stage"/>).
    /// </summary>
    public BattleSetup BeginBattle()
    {
        var setup = CuedBattle ?? throw new InvalidOperationException("No battle is cued.");
        CuedBattle = null;
        Free();
        // TrekLoop.Free (0x800211A4) frees the zone engine with FreeZoneEngine(0) for a battle, which cuts the music (Bgm.Stop(1)):
        // the arena's starts once its fade in has ended, with silence till then.
        Zone.Audio.StopMusic();
        return setup;
    }

    /// <summary>
    /// Carries out what a script's end leads to (<see cref="Transition.CarryOut"/>), but a battle, which trek cues
    /// (<see cref="CueBattle"/>) rather than hands on.
    /// </summary>
    public void CarryOut(IEnumerable<Transition> next) => Transition.CarryOut(Game, new Carrier(this), next);

    /// <summary>Hands the host every transition but a battle, which trek cues.</summary>
    private sealed class Carrier(TrekLoop trek) : ITransitionHost
    {
        public void Transition(Transition next)
        {
            if (next is Transition.StartBattle battle)
                trek.CueBattle(battle.Setup);
            else
                trek._host.Transition(next);
        }
    }

    /// <summary>The chunk the player is in, and its terrain, where a battle in trek starts.</summary>
    public (RecordId? Chunk, RecordId? Terrain) Here() =>
        Chunks.ChunkAt(Player.Sphere.Position) is { } chunk ? (chunk.Id, chunk.Terrain) : (null, null);

    /// <summary>A battle with a party in a loaded chunk, where the player stands.</summary>
    private BattleSetup Battle(BattleSource source, LoadedMap map, PartyObject party, bool ambush)
    {
        var (place, terrain) = Here();
        return BattleSetup.WithParty(source, map.Record.ObjectId(party), party, place, terrain, ambush);
    }

    // What using map objects asks of trek.

    void IMapObjectHost.Teleport(LoadedMap from, TeleporterObject teleporter)
    {
        // set_teleport_pointer: the fade starts unless one is under way, and the teleport waits for it.
        if (TeleportFade.Fading)
            return;
        _pending = teleporter;
        TeleportFade.Out(TeleportFadeOutPerTick);
    }

    /// <summary>The loot window: the pause menu in its barter state, which holds the world until it closes.</summary>
    void IMapObjectHost.OpenLoot(ItemPile loot, int gold) => _host.Transition(new Transition.OpenLoot(loot, gold));

    void IMapObjectHost.Animate(LoadedMap map, SceneObject actor, int request) => _host.Animate(map, actor, request);

    void IMapObjectHost.Changed(LoadedMap map, SceneObject scene)
    {
        Chunks.Refresh(map);
        _host.Changed(map, scene);
    }

    void IMapObjectHost.Sound(OneShot sound) => Zone.Audio.Play(sound);

    // Containers.Explode (0x8000ffe4): its fires and burst in the particle pool, with their lights, by the explosion record.
    void IMapObjectHost.Explode(Vector3 at)
    {
        if (Game.Plugins.TrySingleton<ExplosionRecord>() is { } look)
            Particles.Explosion.Start(at, Zone.Lights.Dynamic, Zone.Particles, look);
    }
}
