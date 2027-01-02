# The runtime

`src/HBHT.Game` is the game, a Godot class library that the one Godot project, `src/HBHT`, starts ([releases](releases.md#one-program)). It references `HBHT.Plugins`, `HBHT.Core` and `HBHT.Views`, and not `HBHT.Rom`, so the build enforces ADR 0001. It draws with what it shares with the editor in `HBHT.Views` (ADR 0022); the rest of its views, and `Game`, which the program's `Boot` node makes, are its own. Import first ([importer](importer.md)), or let the program's first run do it, build with `dotnet build src/HBHT`, then run it with `tools/godot.ps1 --path src/HBHT`. It reads the plugins from the data folder, so set `HBHT_DATA` for both if the import went elsewhere.

The runtime keeps its loops thin (ADR 0012): the core's `GameSession` plays the game, and the runtime draws what each tick leaves and carries out what it asks. Each system's doc says how its part is drawn; this one says how they fit together, and holds the debug keys and the command line.

## The data folder

The plugins, the saves and `settings.json` live in the data folder (`DataPaths.Root`, in `HBHT.Plugins`), which the game, the editor and the CLI resolve alike:

1. `HBHT_DATA` if it's set, which the tests, the tools and development use.
2. Else a portable install's `data` folder beside the executables, when the app's folder holds `portable.txt` (the Windows portable zip ships it, [releases](releases.md)) or already holds an import there (`data/plugins/aidyn.base`).
3. Else `HBHT` in the local application data folder: `%LOCALAPPDATA%\HBHT` on Windows, `~/.local/share/HBHT` on Linux, `~/Library/Application Support/HBHT` on macOS. The MSI install and the Linux tarball use it.

`HBHT.Plugins` doesn't know Godot, so the app folder is handed in: the program's `Boot` node calls `AppFolder.Use` (in `HBHT.Views`) from its static constructor, before anything reads a path, and it calls `DataPaths.UseAppFolder` with the executable's folder only when exported (`OS.HasFeature("template")`) and not on macOS, whose app bundles have no portable mode. The CLI never calls it, nor does the program run in development, so those go by steps 1 and 3. `DataPaths.Resolve` is the rule over its inputs.

### A play test

The game the editor starts to try a mod ([editor](editor.md#trying-it-in-the-game)) has a data folder of its own: `HBHT_DATA` names it, in the temporary files, so everything the game writes by `DataPaths` goes there. `playtest.json` in it (`PlaytestFolder`) is what makes it one, and holds which plugins to load, each by its own folder, and the process that started it. Beside that are the mod's text files as they're being edited, the save to start from, the player's settings copied, and Godot's log (`--log-file`), which is how the editor hears what the game warns of (`PlaytestLog`).

- **The plugins** are those listed, loaded and checked as the installed ones are. Nothing big is copied, as assets are read where they are (one that isn't saved in the [temporary files](mod-writer.md#assets)), and there's no link to follow when the folder is deleted.
- **The settings** are the player's but for fullscreen, and the check for updates is off.
- **The renderer** is kept outside the data folder (`user://renderer.cfg`), so a play test never writes it, and the options' Renderer is refused, as the restart would be a process the editor doesn't have. Godot's shader cache, which is shared, is the one thing it writes elsewhere.
- **It ends with whoever started it.** `Boot` waits for that process and quits with it, so an editor that crashes leaves no game. Whoever started it deletes the folder once the game has ended; one that's left by a crash goes as the editor next opens (`PlaytestFolder.Sweep`).

Anything new that the game writes has to go by `DataPaths`, or a play test writes to the player's.

## With no import

At startup, before the game is made, the program's `Boot` node asks `BasePlugin.Diagnose` whether the base plugin is there and current. If it isn't, it shows the editor's import page alone in the game's window instead, and the page's **Play** reloads the scene once it has imported, which brings `Boot` back to start the game in the same window ([editor](editor.md#the-import-page), [releases](releases.md#one-program)). A screenshot run with no import saves the import page. The game never meets an import it can't load this way; if loading fails anyway, it shows the error in its window, or with mods on, [the mods page](mods.md#the-mods-page).

## How a tick runs

`GameSession.Start` builds the game where a `GameStart` says (a save's place, or a new game's arrival with the command line's overrides, `Game.StartingPlace`), and the runtime builds its player and camera views from `TrekLoop.Player` and `Camera`; the tests start their sessions the same way. Then `Game._PhysicsProcess` calls `GameSession.Tick` once per 60 Hz tick, whose own docs give the order of what it steps: the settings handed on first ([ADR 0023](../adr/0023-the-core-is-handed-its-settings-each-tick.md)), the tick counted in every mode but the title, the pause menu, then the mode that runs. That's `GameSession.Mode`, by precedence the title, the short pause, a cinematic, the credits, the pause menu, a backdrop's page, a map object's popup, a conversation, a cut-scene, a battle, else trek.

The tick returns a `SessionStep`, and the runtime draws the mode it names, holding the world's views still by `GameSession.Mode` rather than working it out. Everything else the core asks comes through its hosts, which `Game` is:

- `ITransitionHost.Transition`: every ending of a mode, the menu or a script, in order, decided in the core ([below](#transitions)).
- `ITrekHost`: a teleporter's arrival, a conversation's page, a wanderer's root motion, a scene object's animation, change or path light put out, and the scene objects a mod's `world.regate` brought, took or changed (`GatedAgain`, which places those alone and gates the ring).
- `ICombatHost`: a battle's one-offs as cues, each as its tick is drawn ([combat](combat.md#what-a-battle-tells-its-host)).
- `IPauseMenuHost`: the menu's sounds (`Cue`), a save with the menu's snapshot (`Save`) and the screen the window is on (`Screen`) ([pause menu](pause-menu.md)).

A press is the session's too: the runtime turns Godot's event into a `MenuAction` (`MenuStick`), and `GameSession.Press` sends it to the mode that runs ([ui](ui.md#input)). `Game._Process` draws between ticks, and Godot's physics interpolation smooths bodies.

## Transitions

`Transition` is where the game goes as a mode, the menu or a script ends (ADR 0019); the core has carried out its rules, and `Game` shows each (`ITransitionHost.Transition`). A `StartBattle` reaches the runtime only where trek didn't cue it, so it's only said.

**Loading a save** (`LoadGame`) reloads the Godot scene from the save, keeping the plugins loaded ([pause menu](pause-menu.md#saving-and-loading)). **The game over** and the ending's credits (`GameOver`) reload it on the title over a new game, its intro cards first, as the original restarts at it; **Return to Title** (`ToTitle`) does the same at the logo. What crosses a reload is held in `Game`'s statics, so anything the next scene needs from this one (the plugins, the save to start from, the command line's settings) has to be kept there. **Quit** ends the program, saving the window's size first if that was waiting.

## What it draws

- **The world** a mode plays in is a `ZoneEngine`: trek's, a cut-scene's stage made from it ([scripts](scripts.md#the-world-it-plays-in)), or a battle's arena, a stage on the Battle arenas. `ChunkStreamerView` draws its chunks ([rendering](rendering.md)).
- **A battle is drawn from its recording** ([combat](combat.md#drawn-from-a-recording)): every battle view reads `GameSession.Drawing.Frame`, the `BattleFrame` drawn this tick, and never the battle's live objects, so the camera, the arena's weather, sounds and lights, and each combatant's pose follow the drawing. Only the debug overlay prints the live battle.
- **Audio.** `AudioOutput` plays the core's `GameAudio` on its own thread ([audio](audio.md)). The session steps `GameAudio` as it ticks, not the runtime, so a headless session's audio keeps time as the runtime's does.
- **Settings** are kept in `settings.json`, with the command line's lying over them (`LaunchSettings`). `Game.ApplySettings` makes the session's `SessionSettings` again as they change, and carries out what's only drawn: the window, v-sync and the frame limit, anti-aliasing, the 3D resolution, the draw and object distances, model detail, the UI's lines and filter ([pause menu](pause-menu.md#options)).

## Traps

- **Trek's chunks stream only while its world is built** (`GameSession.StreamsTrek`, whose docs say why). `Game._Process` moves the 3×3 with the player or the free camera, and then brings the scenery round it (`SceneryRing`, [rendering](rendering.md#further-than-the-original)).
- **A call into Godot costs far more than the arithmetic round it**: the core's tick is a small part of the runtime's. What the views set each tick, they set only when it changes (`N64Material.SetLights`, `Level.Show`, `SkyBackdropView.Upload`); what goes to Godot in many calls goes in one where it can (`SkyBackdropView.PatchBatch`); a name handed to Godot is a `StringName` made once (`N64Material.Names`, `Game.Action`); an animator finds its animation and the nodes it poses once (`TransformTracks.Pose`); and a wanderer faded out isn't posed till it shows (`ActorAnimator.Unseen`). [Measuring it](#measuring-it) says how to find the next.
- **A window being resized must keep drawing frames.** Godot remakes a view's render buffers at each step of the window's size and frees the old ones only as frames go by, and on Windows a quick drag starves the timer it draws frames from, until the card runs out of memory. So while the size changes in a burst, `Game.WindowChanged` draws the 3D views without MSAA and at Godot's smallest 3D scale till the size has been still 0.3 s, and forces an unshown frame every four steps (`Game._resizing` has the detail). A view sized by code is sized once a frame, as `PauseScrollView` is.

## Measuring it

`--bench <seconds>` lets the run settle for two seconds, measures it for that many, prints `bench:` lines (frames and ticks a second, frame and tick times, the render's CPU and GPU time, draw calls, garbage collections) and quits (`Game.Bench.cs`). Turn fast-forward on with it, `--hold fast_forward,1 --bench 8`, to load four times the ticks. The rate is what the player's settings give, the frame limit and V-Sync among them; set both off to see the cost. To bench other settings without touching the player's, point `HBHT_DATA` at a folder with its own `settings.json` and a junction to the real `plugins`. Nothing else should be running: a test run in the background skews every number.

Where the time goes is a sampling profile: `dotnet-trace collect -p <pid> --duration 00:00:00:08 --format Speedscope`, and what allocates is the same with `--profile gc-verbose`, read with TraceEvent's `TraceLog` (its `GCAllocationTick` events and their stacks). The pid is the Godot process without `_console` in its name, not the wrapper `tools/godot.ps1` starts, which has no .NET in it and on which the trace waits forever.

### How the core is built

`HBHT.Core` is built with the JIT's optimizer on in every configuration, Debug included, because the runs under Godot's editor binary load the Debug assemblies and the battle camera's planner is several times slower unoptimized; the code runs the same to the bit either way. Stepping through the core in a debugger loses its locals; for that, build with `-p:CoreOptimize=false`. The runtime also holds back optimizing a method until 100 ms pass with nothing new compiled, which a game loop never gives: the program sets `TieredCompilation.CallCountingDelayMs` to 0 in its runtimeconfig, and since the Godot editor's binary reads its own runtimeconfig rather than the app's, `tools/godot.ps1` sets `DOTNET_TC_CallCountingDelayMs=0` too. The game and the editor print at startup whether the core is optimized and which of these took (`JitReport`). The packages are ReadyToRun ([releases](releases.md#the-net-runtime)).

### Comparing runs

A deterministic movie (`--write-movie`, under [the command line](#the-command-line)) of a change and of the code before it, compared pixel by pixel, shows a speed-up changed nothing drawn. A cut-scene (`--cutscene aidyn:script/0x0365`), a battle (`--battle aidyn:mapobject/0/F09/3`) and the new game's start in Gwernia are the same every run. Wanderers' bodies, built off the main thread, show on whichever frame they're done, and the rain's splashes vary; the title's fly-through builds its scenery off the main thread too, so a chunk's trees can show a few frames sooner or later after a change that adds work to the first frames.

A run's renderer is Godot's `--rendering-method forward_plus|mobile|gl_compatibility`, over the player's ([ADR 0038](../adr/0038-the-renderer-is-the-players-choice.md), [rendering](rendering.md#the-renderers)), and the GPU, for Forward+ and Mobile, `--gpu-index <n>`. OpenGL can't be pointed at a GPU from the command line: Windows chooses it, by the app's Graphics setting. A change to how the runtime draws is compared under each against Forward+ in five movies: rain at the Dire Wolves save (`--weather rain --hold walk,3`), a battle (`--chunk F09 --at 50,50 --battle aidyn:mapobject/0/F09/3`), the first cinematic (`--cinematic 0,5,300,hold`), the title (`--title logo`) and night (`--time 22`).

**Under ANGLE** (`--rendering-driver opengl3_angle`, Compatibility over Direct3D 11, which Godot uses for some old GPUs) the per-instance shader parameters overflow: the buffer holds 4,096 there, where the other drivers hold 65,536, and an instance takes a slot for each of the N64 material's 14 instance parameters whether it uses them or not. Fitting ANGLE means shaders that declare only what their instances use; open, as only Godot's list of old GPUs runs it (`rendering/gl_compatibility/force_angle_on_devices`).

## Loading chunks

[ADR 0025](../adr/0025-chunks-load-off-the-main-thread.md). Crossing into another chunk loads the chunks that come into the 3×3; the original stalls as it does, and the port spreads the work. `ChunkStreamerView`'s docs say what runs where: the chunk's collision, map objects, sounds, lights and wanderers on the main thread as it loads, with the scenery of the chunks near the player; the rest of the scenery, the wanderers' bodies and a read ahead of what the next crossing could load on the builder's thread (`ChunkBuilder`); and one built chunk a frame added back on the main thread.

Traps:

- **The main thread must never wait on the builder.** Godot's renderer serves another thread's calls on the main thread between frames, so the builder can be waiting on the main thread. `Models` parses its own copy of an asset the builder is parsing rather than wait, `N64Material` compiles a shader outside its cache's lock, and `ChunkBuilder.Dispose` serves the renderer while it waits for the job under way. A lock the main thread can take, held across a call into the renderer, deadlocks the game.
- **Quitting waits for the builder's job, however long it takes.** Godot frees the nodes, the renderer's resources and its singletons once the tree has gone (`Game._ExitTree` disposes the builder), and a job still running then uses what was freed, which crashes the quit. `Dispose` serves the renderer's calls without sleeping while it waits, the builder's thread is raised for it, and a read ahead stops at its next asset (`ChunkBuilder.Stopping`).
- **The builder's calls into the renderer that return something wait for the main thread**, which at a 60 fps limit can be most of a frame away; one that sets something is queued. So a build that asks the renderer something per copy takes a frame per copy. `Models` keeps each parsed scene packed and instantiates its copies, and `N64Material.Duplicate` copies a material's uniforms by their names, asked once a shader. Whatever the builder does next should set rather than ask: a property list, `Duplicate` of anything drawn, a shader's uniform list or a `GeometryInstance3D`'s instance parameter each wait. An asset's first parse still waits, which the read ahead does before a crossing needs it, but not for its textures: `N64Material.Apply` reads the images from the file, as taking one back from a texture has the renderer stop until the graphics card is done.
- **Calls into the renderer from the main thread wait while the builder makes resources**, a few milliseconds each. Something the main thread calls every frame, such as the follow camera's far plane, should be set only as it changes.

## Controls

Every control can be rebound on the options' Controls page ([pause menu](pause-menu.md#controls), [ADR 0026](../adr/0026-controls-are-bound-by-situation.md)); how they steer the camera is in [cameras](cameras.md#the-follow-camera-cameramode0), and the mouse's rules in [ui](ui.md#input). The bindings become Godot's input actions as the game starts and whenever they change (`InputBindings.Apply`), and `MenuStick` translates an event by the controls of the situation the game is in; nothing reads a key directly. In trek and a battle the click that brings the window to the front is passed over, and with mouse look any click while the mouse isn't captured only captures it (`Game.UncapturedClick`).

**The debug keys** aren't the player's to bind, and a control can't take F3 or F5–F11:

| Key | Action | Does |
| --- | --- | --- |
| F | `toggle_fly` | A free camera (Space and C for up and down, Shift for faster). |
| F3 | `toggle_overlay` | The debug overlay: in trek the chunk, position, surface, speed, request, pace, camera and what a cut-scene waits for; in a battle its state, turns and combatants, and what the battle camera is trying to do ([the battle camera](battle-camera.md#13-plugging-it-in)). |
| F5, F6, F7 | `toggle_pace`, `toggle_sky_placement`, `cycle_ui_lines` | The pace, the sky's placement, the UI screen's height. |
| F8 | `quick_save` | Saves to `quick.json` in the saves folder, where the game can be saved ([ui](ui.md#what-a-menu-may-ask)). |
| F10, F11 | `battle_rout`, `battle_collapse` | In a battle, routs the enemies or fells the party, so the next turn's change (Z) wins or loses it (`Battle.Rout`, `Collapse`). |
| L3 or R3 | `fast_forward` | Turns fast-forward on or off, which the overlay shows: the tick rate goes from 60 to 240 a second, as far as the machine keeps up. The pause menu stays at 60, and doesn't take the press. A load or a game over starts with it off. |
| B, Backspace, held 2 s | | In a battle, wins it on the next turn the player plays (`Battle.ForceWin`), by the clock's seconds, so fast-forward doesn't shorten them. Not in the Shadow's battles. |

**Release builds have none of these** (`Game.Debugging`, `OS.IsDebugBuild()`): the debug actions exist with nothing bound to them, so `--press battle_rout` still works, the overlay starts hidden, fast-forward has no buttons and holding B doesn't win. A run under the Godot editor's binary is a debug build, with all of them and the overlay showing.

## The command line

`tools/godot.ps1 --path src/HBHT --chunk I08 --at 16,62 --yaw 0 --pitch -15 --distance 5 --hold move_forward,4 --screenshot <absolute path>.png` starts somewhere, holds an input, saves the window and quits. The run gives up after a minute; launch it with a process you can kill, not blocking on it. `LaunchOptions` reads the options, and each of its properties says what it takes; this section holds the recipes and the rules that aren't obvious from it.

- **The options go after Godot's own**, with or without a `--` before them: `CommandLine.Args` reads both what Godot didn't take as its own and what follows a `--`, since Windows PowerShell drops a `--` on its way to `tools/godot.ps1`. None of the options shares a name with one of Godot's. Options are pairs: each takes a value.
- **The launch options run once a run**: a load or a game over that starts the scene again doesn't play them again.
- **Any option that says where to start or drives the run** (`LaunchOptions.PlaysOpening` lists them) skips the title and the opening and starts in trek, where the opening's cut-scene still starts from its object unless `--flags 5,11` is added. `--opening on|off` says which outright, and `--title cards|logo|off` shows the title or not. A plain launch shows the title over a new game ([ui](ui.md#the-title-screen)).
- **Where:** `--chunk`, `--at x,z`, `--yaw`, `--pitch`, `--distance`, `--set n` for another map set, `--fly x,y,z` for the free camera. Gwernia's open ground is around `--chunk M07 --at 40,55`.
- **A save or flags:** `--save <path>` starts from a save, where it stands unless `--chunk` or `--at` say otherwise. `--flags 5,50` sets plain flags before anything loads, a mod's by its ID (`--flags 5,sample:flag/asked`).
- **A held input:** `--hold move_forward+walk,4` holds actions for so many seconds. `--press pause,menu_down,menu_accept` presses actions in turn as input events, which `--hold` doesn't make; the names are the controls' actions, read by the situation the game is in. Among them, `wait:2` waits, `battle_target:1.3` holds one that long (with a `+` after it, the next come while it's held), `Key:P` presses a binding's own input, and `click@160_120`, `hover@`, `wheel@`, `wheelup@` and `drag@80_0` work the mouse on the 320 × 240 UI screen in front; the launch actions' `Press` has the detail.
- **A battle, a scene or a menu:** `--battle aidyn:mapobject/0/F09/3[,<arena>][,ambush]` starts a battle with that npc or encounter where the player stands; `--battle-plan` plays the party's turns by script, for movies that compare settings with the same inputs ([cameras](cameras.md#the-enhanced-battle-camera-camera-enhanced)). `--cutscene aidyn:script/0x0365` plays a cut-scene, `--cinematic 0,5,300,hold` stands still in a cinematic at shot 5's time 300 (a mod's by its ID, `--cinematic gate:cinematic/farewell,0,300,hold`), and `--menu party` opens the pause menu on a tab (or `loot`, or `train:<entity>`). `--open sample:menu/ledger` brings up [a menu of a mod's own](menus.md#a-menu-of-a-mods-own) as soon as trek has nothing else up.
- **The weather:** `--weather rain|snow|fog|clear[,intensity[,fog]]` sets it at once. Rain and snow take a few seconds to fall into view from a standing start, so hold something harmless, such as `--hold walk,8`, before the screenshot.
- **Settings for the run** (`LaunchSettings`: `--movement`, `--pace`, `--camera`, `--combat-turns`, `--battle-ai`, `--draw-distance` and the like) lie over the player's settings for the run and are never written to `settings.json`. Each holds until the player changes that setting, in the options menu or with F5, F6 or F7. The cameras take nothing else from the command line: their numbers are the code's. `--lights off` and `--spell-fx off` are baselines for measuring a render ([rendering](rendering.md#point-lights), [combat](combat-actions.md#what-spells-look-like)); `--peaceful on` keeps battles out of trek, and `--record on` records the run for the camera recordings ([recordings](recordings.md#recording-one)).
- **Screenshots.** The path must be absolute, or Godot saves it relative to the project. `--ui-screenshot <png>` saves trek's UI screen in its own pixels with its alpha, for measuring the HUD against captures. `--screenshot <png> --frames <n>` saves the next n frames in real time, for what only shows between ticks. To see something tick by tick, Godot's movie writer saves every frame at a fixed 60 a second: `tools/godot.ps1 --path src/HBHT --write-movie <absolute dir>/f.png --quit-after <frames> -- --menu party`. It records at the project's window size, 1280 × 960; Godot's `--resolution` doesn't change it, so the UI screen's pixels are four, or at `--ui-lines 480` two, of the window's. `--ui-lines` picks the [menu style](menus.md#styles) nearest that size, and `--menu-style <id>` any.

