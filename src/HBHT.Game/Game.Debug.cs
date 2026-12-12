using System.Globalization;
using HBHT.Core.Items;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Scripts;
using HBHT.Core.Trek;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Game;

/// <summary>
/// What the command line and the debug keys drive (<see cref="LaunchOptions"/>): the actions the options start
/// once the game is built, the screenshot run, and the F3 overlay. None of it is the game's, and a run without options
/// doesn't use it.
/// </summary>
public partial class Game
{
    /// <summary>
    /// Whether the debug keys, the overlay, fast-forward and holding B to win a battle are there: in a debug build (a run under
    /// the Godot editor's binary, or a debug export), not in the release packages.
    /// </summary>
    private static readonly bool Debugging = OS.IsDebugBuild();

    private readonly Label _overlay = new() { Position = new Vector2(8, 8), Visible = Debugging };

    /// <summary>The overlay's drawing of what Camera: Enhanced is trying to do in a battle.</summary>
    private readonly CameraIntentView _cameraIntent = new() { Visible = Debugging };

    /// <summary>The player's last second of positions, for the overlay's speed.</summary>
    private readonly Queue<System.Numerics.Vector3> _track = new();

    /// <summary>Gives the overlay its outline, so it reads over any scene.</summary>
    private void StyleOverlay()
    {
        _overlay.AddThemeColorOverride("font_outline_color", Colors.Black);
        _overlay.AddThemeConstantOverride("outline_size", 4);
    }

    private static bool _launched;

    /// <summary>The party's turns played by script (<c>--battle-plan</c>), kept for the run as the launch options are.</summary>
    private static Core.Combat.BattlePlan? _battlePlan;

    /// <summary>
    /// Carries out the options that drive the run, in the order they apply: the menu, the free camera, the input held
    /// and pressed, the cut-scene and cinematic to play, and the screenshot, which waits for what's before it.
    /// </summary>
    private void RunLaunchActions(LaunchOptions options)
    {
        // Once a run: the scene started again by a load or a game over doesn't play them again.
        if (_launched)
            return;
        _launched = true;
        // A camera switch that's gone would otherwise play on by the player's Camera setting as though it had been heard.
        if (options.RetiredCameraSwitches.Select(name => "--" + name).ToList() is { Count: > 0 } retired)
        {
            var gone = $"{string.Join(", ", retired)}: not taken any more. --camera original|enhanced sets the options' Camera, and the cameras' numbers are the code's.";
            GD.PushWarning(gone);
            Say(gone);
        }
        _battlePlan = options.BattlePlan is { } plan ? Core.Combat.BattlePlan.Parse(plan) : null;
        // Its presses go to the drawing, not through the session's doors.
        if (_battlePlan is not null)
            Unreplayable("--battle-plan");
        if (options.Menu is { } menu)
            Unreplayable("--menu " + menu);
        switch (options.Menu)
        {
            case "1":
                _session!.OpenMenu();
                break;
            case "loot":
                _session!.OpenLoot(new ItemPile(_session.Game.Party.Inventory.Catalog), 0);
                break;
            case { } train when train.StartsWith("train:", StringComparison.Ordinal):
                var game = _session!.Game;
                if (RecordId.TryParse(train["train:".Length..], out var id) && game.Plugins.TryGet<EntityRecord>(id) is { } entity
                    && HBHT.Core.Characters.Trainer.Of(entity, game.Rules, game.Plugins) is { } trainer)
                    _session.OpenTraining(trainer);
                else
                    GD.PushWarning($"{train}: no entity with anything to teach.");
                break;
            case { } tab when Enum.TryParse<PauseTab>(tab, ignoreCase: true, out var opening):
                _session!.OpenMenu(opening);
                break;
        }

        if (options.Restarted is { } asked)
            ComeBack(asked, options);

        if (options.Fly is { } p)
        {
            _camera!.ToggleFly();
            _camera.Current.GlobalPosition = new Vector3(p[0], p[1], p[2]);
            _camera.Current.Rotation = new Vector3(_camera.Pitch, _camera.Yaw, 0);
        }
        var hold = Math.Max(Hold(options.Hold), Press(options.Press));
        if (options.CutScene is { } cutscene)
        {
            Unreplayable("--cutscene");
            CueFromCommandLine(cutscene);
        }
        if (options.Cinematic is { } cinematic)
        {
            Unreplayable("--cinematic");
            CinematicFromCommandLine(cinematic);
        }
        if (options.Battle is { } battle)
        {
            Unreplayable("--battle");
            BattleFromCommandLine(battle);
        }
        if (options.Radar == "box")
            _battleScreen!.Radar = Core.Ui.RadarAnchor.LogBox;
        StartBench(options);
        if (options.Screenshot is { } png)
            _ = Screenshot(png, hold, options.Frames, options.UiScreenshot);
    }

    /// <summary>Holds actions (<c>--hold move_forward+walk,4</c>) for so many seconds. Returns how long, or 0 if it's badly written.</summary>
    private double Hold(string? held)
    {
        if (held?.Split(',') is not [var action, var seconds])
            return 0;
        var hold = double.Parse(seconds, CultureInfo.InvariantCulture);
        var actions = action.Split('+');
        foreach (var a in actions)
            Input.ActionPress(a);
        GetTree().CreateTimer(hold).Timeout += () =>
        {
            foreach (var a in actions)
                Input.ActionRelease(a);
        };
        return hold;
    }

    /// <summary>
    /// Each action pressed and let go in turn, a fifth of a second apart, as input events (<c>--press pause,menu_accept</c>).
    /// <c>wait:2</c> waits so many seconds more before the next, and <c>move_right:1.5</c> holds the action that long before
    /// it's let go and the next comes, or with a + after it (<c>menu_details:2+</c>) while it's still held. A binding's name
    /// (<c>Key:P</c>, <c>Joy:Y</c>, <c>Axis:LeftX-</c>) presses that input itself, as the Controls page's prompt hears one.
    /// Returns how long that takes after the half second before the first, or 0 with none.
    /// </summary>
    private double Press(string? presses)
    {
        if (presses is null)
            return 0;
        var at = 0.5;
        foreach (var token in presses.Split(','))
        {
            // The mouse at a point of the 320 × 240 frame, centred on the UI screen in front: click@160_120, hover@, wheel@, wheelup@.
            if (token.Split('@') is [var gesture, var point] && point.Split('_') is [var px, var py])
            {
                var frame = new Vector2(float.Parse(px, CultureInfo.InvariantCulture), float.Parse(py, CultureInfo.InvariantCulture));
                GetTree().CreateTimer(at).Timeout += () => Mouse(gesture, frame);
                at += 0.2;
                continue;
            }
            // A binding (Key:P, Joy:Y, Axis:LeftX-) is pressed and let go as the device's own events, as the Controls page's prompt reads them.
            if (InputBindings.Event(token) is { } raw)
            {
                GetTree().CreateTimer(at).Timeout += () => PressRaw(raw);
                at += 0.2;
                continue;
            }
            // A held action ending in + lets the next come while it's held, as a held menu's cursor is moved.
            var overlap = token.EndsWith('+');
            var (name, seconds) = token.TrimEnd('+').Split(':') is [var n, var s]
                ? (n, double.Parse(s, CultureInfo.InvariantCulture))
                : (token.TrimEnd('+'), (double?)null);
            if (name == "wait")
            {
                at += seconds ?? 0;
                continue;
            }
            var held = seconds;
            GetTree().CreateTimer(at).Timeout += () =>
            {
                if (held is { } hold)
                {
                    // As events, so what reads a press or a letting go (combat's held menus) hears both.
                    Input.ParseInputEvent(new InputEventAction { Action = name, Pressed = true, Strength = 1 });
                    GetTree().CreateTimer(hold).Timeout += () => Input.ParseInputEvent(new InputEventAction { Action = name, Pressed = false });
                    return;
                }
                Input.ParseInputEvent(new InputEventAction { Action = name, Pressed = true });
                Input.ParseInputEvent(new InputEventAction { Action = name, Pressed = false });
            };
            at += (overlap ? 0 : held ?? 0) + 0.2;
        }
        return at;
    }

    /// <summary>
    /// The mouse at a point of the frame on the UI screen in front (the title's, the pause menu's, a backdrop's or trek's): moved
    /// there, and clicked, or the wheel turned, as <c>--press click@160_120</c> asks; or with <c>drag@80_0</c>, moved so many pixels
    /// where it is, as a captured mouse is.
    /// </summary>
    private void Mouse(string gesture, Vector2 frame)
    {
        // drag@80_0 moves a captured mouse so many pixels, as mouse look and aiming read it.
        if (gesture == "drag")
        {
            Input.ParseInputEvent(new InputEventMouseMotion { Relative = frame, ScreenRelative = frame });
            return;
        }
        var screen = _titleLayer is { Visible: true } title ? title.Screen
            : _menu is { IsOpen: true } menu ? menu.Screen
            : _backdrop is { Page: not null } backdrop ? backdrop.Screen
            : _trekScreen;
        var canvas = frame + (Vector2)((screen.CanvasSize - new Vector2I(320, 240)) / 2);
        var window = screen.ToWindow(canvas);
        // The window may not have the system's pointer over it, which a hover needs; a player's mouse would be.
        GetViewport().Notification((int)Viewport.NotificationVpMouseEnter);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = window, GlobalPosition = window });
        var button = gesture switch
        {
            "click" => MouseButton.Left,
            "wheel" => MouseButton.WheelDown,
            "wheelup" => MouseButton.WheelUp,
            _ => MouseButton.None,
        };
        if (button == MouseButton.None)
            return;
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = button, Pressed = true, Position = window, GlobalPosition = window });
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = button, Pressed = false, Position = window, GlobalPosition = window });
    }

    /// <summary>A key, button or axis pressed and let go, as the device's own events.</summary>
    private static void PressRaw(InputEvent raw)
    {
        var up = (InputEvent)raw.Duplicate();
        switch (raw)
        {
            case InputEventKey key:
                key.Pressed = true;
                break;
            case InputEventMouseButton mouse:
                mouse.Pressed = true;
                break;
            case InputEventJoypadButton joy:
                joy.Pressed = true;
                break;
        }
        if (up is InputEventJoypadMotion motion)
            motion.AxisValue = 0;
        Input.ParseInputEvent(raw);
        Input.ParseInputEvent(up);
    }

    /// <summary>
    /// Starts a battle from the command line (<c>--battle aidyn:mapobject/0/I08/26[,arena][,ambush]</c>): with the encounter or
    /// npc given, where the player stands, as using it would, in the arena given or else the one the terrain chooses,
    /// and as an ambush if asked. A script (<c>--battle aidyn:script/0x046E</c>) starts the battle its end would, with its
    /// enemies, arena, bytes and encounter flag, as though its talk had come to it.
    /// </summary>
    private void BattleFromCommandLine(string battle)
    {
        var parts = battle.Split(',');
        var id = RecordId.Parse(parts[0]);
        if (id.Type == RecordTypes.Script && _plugins!.TryGet<ScriptRecord>(id) is { } script)
        {
            var ops = script.Nodes.SelectMany(n => n.Ops).ToList();
            var enemies = ops.OfType<ScriptOp.BattleAddEnemy>().Select(o => o.Entity).Take(12);
            var field = ops.OfType<ScriptOp.BattleArena>().LastOrDefault()?.Arena;
            var (at, kind) = Trek!.Here();
            var scripted = Core.Combat.BattleSetup.Scripted(enemies, field,
                ops.OfType<ScriptOp.BattleCollisionByte>().LastOrDefault()?.Value ?? 0, ops.OfType<ScriptOp.BattleAnimationByte>().LastOrDefault()?.Value ?? 0,
                script.Mode != ScriptMode.Cutscene, script.BattleFlag, script.BattleRules)
                with { Place = at, Terrain = kind };
            _session!.CueBattle(scripted);
            return;
        }
        if (id.Type != RecordTypes.MapObject || ChunkRecord.Find(_plugins!, id) is not PartyObject party)
        {
            Say($"{parts[0]} isn't an npc or an encounter.");
            return;
        }
        var ambush = parts.Contains("ambush");
        // An arena by its chunk's ID, or its name in the Battle arenas, such as E11.
        RecordId? arena = parts.Length > 1 && RecordId.TryParse(parts[1], out var chosen) ? chosen
            : parts.Length > 1 && ChunkRecord.CellOf(parts[1]) is { } cell ? ChunkIndex.For(_plugins!).At(Core.Combat.Arena.MapSet, cell.Row, cell.Column)
            : null;
        var (place, terrain) = Trek!.Here();
        var setup = Core.Combat.BattleSetup.WithParty(Core.Combat.BattleSource.Encounter, id, party, place, terrain, ambush) with { Arena = arena };
        _session!.CueBattle(setup);
    }

    /// <summary>
    /// Plays a cut-scene from the command line (<c>--cutscene aidyn:script/0x0365</c>), as the first script object
    /// that starts it would, or else the first talker, in its own chunk.
    /// </summary>
    private void CueFromCommandLine(RecordId script)
    {
        if (_plugins!.TryGet<ScriptRecord>(script) is not { Mode: ScriptMode.Cutscene } record)
        {
            Say($"{script} isn't a cut-scene.");
            return;
        }
        var maps = _plugins.All<ChunkRecord>(RecordTypes.Chunk).ToList();
        foreach (var map in maps)
        {
            if (map.Objects.OfType<ScriptObject>().FirstOrDefault(d => d.Plays == script && d.Stage is not null) is { } dialogue
                && CutSceneLaunch.Of(record, dialogue, ChunkRecord.ObjectId(map.Id, dialogue.Index)) is { } launch)
            {
                _session!.Cue(launch);
                return;
            }
        }
        foreach (var map in maps)
        {
            if (map.Objects.OfType<NpcObject>().FirstOrDefault(p => p.Script == script) is { } party)
            {
                _session!.Cue(Core.Trek.TrekLoop.TalkerLaunch(_plugins, record, party, map.ObjectId(party.Index), map.Id));
                return;
            }
        }
        Say($"Nothing starts {script}.");
    }

    /// <summary>
    /// Plays a cinematic from the command line (<c>--cinematic 0</c>, or <c>--cinematic 0,5,300</c> to start at shot 5's
    /// time 300, and <c>--cinematic 0,5,300,hold</c> to stand still there), as from the Theatre but without the menu after.
    /// </summary>
    private void CinematicFromCommandLine(string arg)
    {
        var parts = arg.Split(',');
        if (_plugins!.TryGet<CinematicRecord>(RecordId.Decimal(RecordTypes.Cinematic, int.Parse(parts[0], CultureInfo.InvariantCulture))) is not { } cinematic)
        {
            Say($"There's no cinematic {parts[0]}.");
            return;
        }
        _session!.PlayCinematic(cinematic, fromTheatre: false);
        if (parts.Length > 1 && _session.Cinematic is { } showing)
            _cinematic!.SkipTo(showing.Player, int.Parse(parts[1], CultureInfo.InvariantCulture),
                parts.Length > 2 ? int.Parse(parts[2], CultureInfo.InvariantCulture) : 0);
        _session.CinematicHeld = parts.Length > 3 && parts[3] == "hold";
    }

    /// <summary>
    /// Saves the window <paramref name="after"/> seconds on, once the frame has settled, and quits; or with
    /// <paramref name="frames"/>, the next frames as rendered; with <paramref name="ui"/>, trek's UI screen too, in its own
    /// pixels. Quits with an error if it takes more than a minute.
    /// </summary>
    private async Task Screenshot(string path, double after, int frames = 0, string? ui = null)
    {
        CommandLine.Watchdog(GetTree(), 60 + after);
        // Time for the frame to settle.
        await ToSignal(GetTree().CreateTimer(1.5 + after), SceneTreeTimer.SignalName.Timeout);
        await CommandLine.Frames(this, 3);
        if (frames > 0)
        {
            // Every frame as rendered, at the rate it renders, kept until the last, for flicker between ticks.
            var images = new List<Image>(frames);
            for (var i = 0; i < frames; i++)
            {
                images.Add(GetViewport().GetTexture().GetImage());
                await CommandLine.Frames(this, 1);
            }
            var stem = Path.ChangeExtension(path, null);
            for (var i = 0; i < images.Count; i++)
                images[i].SavePng($"{stem}-{i:000}.png");
            GD.Print($"Saved {images.Count} frames to {stem}-000.png on");
            GetTree().Quit(0);
            return;
        }
        var error = CommandLine.Save(GetViewport().GetTexture().GetImage(), path);
        if (ui is not null)
            CommandLine.Save(_trekScreen.Capture(), ui);
        GetTree().Quit(error == Error.Ok ? 0 : 1);
    }

    // The F3 overlay.

    /// <summary>
    /// How far the stick was tilted as it was last read, for the overlay: a body walks under <see cref="HBHT.Core.Movement.Body.RunTilt"/>
    /// and runs from it, so a stick held about there goes between the two.
    /// </summary>
    private float _stickTilt;

    /// <summary>Notes where the player is this tick, for the overlay's speed.</summary>
    private void TrackPlayer(System.Numerics.Vector3 position)
    {
        _track.Enqueue(position);
        if (_track.Count > HBHT.Core.Calendar.GameClock.TicksPerSecond)
            _track.Dequeue();
    }

    /// <summary>The overlay's text for the frame: where the view is, what the player stands on, and what's playing and drawn.</summary>
    private void UpdateOverlay(ChunkStreamerView chunks, Vector3 focus)
    {
        _cameraIntent.Update(_camera!.Flying ? null : Drawing, _camera.Current.GetGlobalTransformInterpolated(), _camera.Current.Fov);
        var chunk = chunks.Chunks.ChunkAt(focus.ToNumerics());
        var local = chunk is null ? focus : focus - chunks.Origin(chunk);
        var motion = _player!.Motion;
        var sphere = motion.Sphere;
        _overlay.Text = (Battle is { } battle ? $"battle in arena {battle.Arena.Chunk.Name}, {battle.State}, {battle.Current?.Sheet.Name ?? "no one"}'s turn {battle.Order.Now + 1} of {battle.Order.Turns.Count}" +
                $"{(battle.Current is { } now ? $", field {now.Radius} (ring {battle.Ring.RingRadius:F2}, {battle.Ring.Count} teardrops), moves {now.Moves}, {System.Numerics.Vector2.Distance(now.Cell, now.TurnStart):F2} from its start, request {now.Body.Request}, stick {_stickTilt:F2}" : "")}\n" +
                $"{string.Join(", ", battle.Combatants.Select(c => $"{c.Slot} {c.Sheet.Name} ({c.Cell.X:F2}, {c.Cell.Y:F2}) r {c.Radius}{(c.Engaged ? " engaged" : "")}"))}, eye {Local(battle.Camera.Position)} aim {Local(battle.Camera.Aim)}{(battle.CanFlee ? "; can flee" : "")}\n" +
                (Drawing is { FromRecording: true } drawing ? drawing.Director.Status + "\n" : "") : "") +
            (Scene is { } scene ?$"cut-scene {scene.Runner.Script.Id}, waiting for {scene.Runner.Wait?.ToString() ?? "nothing"}, {scene.Actors.Count} actors, {scene.Cameras.Count} camera moves\n" : "") +
            $"{chunks.Chunks.MapSet.Label} {chunk?.Name ?? "(no chunk)"}  " +
            $"({local.X:F1}, {local.Y:F1}, {local.Z:F1})  {Engine.GetFramesPerSecond()} fps" +
            (_camera!.Flying ? "  [free camera]" : "") + "\n" +
            (sphere.Touching ? $"on {SurfaceNames.Of(sphere.Surface)}" : "in the air") +
            $"  speed {Speed():F2}/s  request {motion.Request}  pace {motion.Pace:0.##} (F5)  {(motion.Movement == Core.Movement.MovementMode.Modern ? "smoother" : "original")} movement" +
            $"  camera {(Trek!.CameraStyle == Core.Cameras.CameraStyle.Enhanced ? $"enhanced arm {Trek.EnhancedCamera.Arm:F1} room {Trek.EnhancedCamera.Room:F2} off {Trek.EnhancedCamera.YawOff:F0} turn {Trek.EnhancedCamera.TurnCap:F0} pan {Trek.EnhancedCamera.Pan:F0} reach {Trek.EnhancedCamera.Reach:F1}{(Trek.EnhancedCamera.ReachHidden ? " hidden" : "")} sight {Trek.EnhancedCamera.SightLean:F0} tilt {Trek.EnhancedCamera.Tilt:F0} slope {Trek.EnhancedCamera.SlopePitch:F0} going {Trek.EnhancedCamera.Conviction:F1}{(Trek.EnhancedCamera.Waiting ? " waiting" : "")}" : Trek.Camera.Mode.ToString().ToLowerInvariant())}{(Trek.Use.CurrentCamera is { } held ? $" (object {held.Index})" : "")}" +
            $"  {Clock(_sky!.Sky.Clock.TimeOfDay)}  sky {_sky.Sky.Placement.ToString().ToLowerInvariant()} (F6)" +
            $"  UI {_menu!.Screen.Lines} lines (F7)  wanderers {Trek.Wanderers.All.Count}\n" +
            $"music {_audio!.MusicPlaying?.Key ?? "none"}  sounds {Trek.Zone.Sounds.Playing} of the map's, {_audio.SoundsPlaying} one-shots" +
            $"  particles {_particles!.Head.ParticlesInUse} of {_particles.Head.ParticleLimit}, emitters {_particles.Head.EmittersInUse} of {_particles.Head.EmitterLimit}{Precipitation()}";
    }

    /// <summary>For the overlay: a point in the battle's arena chunk's coordinates.</summary>
    private string Local(System.Numerics.Vector3 at)
    {
        var local = at - Battle!.Arena.Origin;
        return $"({local.X:F1}, {local.Y:F1}, {local.Z:F1})";
    }

    /// <summary>For the overlay: how many raindrops or snowflakes and splashes the last frame drew, and how many of them are on screen.</summary>
    private string Precipitation()
    {
        if ((Scene is not null ? Stage?.Precipitation : Battle is not null ? _session?.Arena?.Precipitation : Trek?.Zone.Precipitation) is not { Drops: { } drops, Splashes: { } splashes } ||
            GetViewport().GetCamera3D() is not { } camera)
            return "";
        int fall = 0, fallSeen = 0, splash = 0, splashSeen = 0;
        foreach (var s in _particles!.Head.Sprites)
        {
            var seen = camera.IsPositionInFrustum(s.Position.ToGodot()) ? 1 : 0;
            if (s.Emitter == drops.Slot)
                (fall, fallSeen) = (fall + 1, fallSeen + seen);
            else if (s.Emitter == splashes.Slot)
                (splash, splashSeen) = (splash + 1, splashSeen + seen);
        }
        return $"  drops {fall} ({fallSeen} on screen), splashes {splash} ({splashSeen})";
    }

    private static string Clock(float timeOfDay)
    {
        var minutes = (int)(timeOfDay * 24 * 60);
        return $"{minutes / 60:D2}:{minutes % 60:D2}";
    }

    /// <summary>How far the player went in X and Z over the last second, per second.</summary>
    private float Speed()
    {
        if (_track.Count < 2)
            return 0;
        var span = _track.Last() - _track.Peek();
        return new System.Numerics.Vector2(span.X, span.Z).Length() * HBHT.Core.Calendar.GameClock.TicksPerSecond / (_track.Count - 1);
    }
}
