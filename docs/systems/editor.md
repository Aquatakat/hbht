# The editor (roadmap 0.6)

`src/HBHT.Editor` is the one tool app (ADR 0009). It shows the installed plugins, not the ROM, and draws them with the runtime's code (ADR 0010); its import page is the one place it reads a ROM, and it can read a checkpoint's RAM. New research into formats uses the CLI's dumps and exports. It's a Godot class library that the one Godot project, `src/HBHT`, starts given `--edit` ([releases](releases.md#one-program)), which `hbht-editor` passes: build with `dotnet build src/HBHT`, then run it with `tools/godot.ps1 --path src/HBHT --edit`. It draws with the views it shares with the runtime in `HBHT.Views` (ADR 0022), and the runtime uses nothing of the editor's. Made by code, it fills the window itself (`SetAnchorsAndOffsetsPreset`), and turns off the physics interpolation the game's views use.

## Principles

What the editor is being built to, agreed with the user Dec 19, 2026. Today it browses and previews; [the plan](../roadmap.md#the-editors-plan) has what's built when.

- **Everything in the game can be changed without writing JSON.** Every record has a form made from its type (`RecordSchema`), so a new field or record type needs no editor code. A page of its own replaces the form only where it's clearly better.
- **One way to make an edit.** The forms, the command line and files written by hand all come to the same `ModProject` ([mod writer](mod-writer.md)), and what a gesture does (placing on the ground, adding a line, laying out cards) is code without Godot, which tests and `hbht` can call. So an AI can do what a person can, by writing the JSON or by asking for the same things.
- **A gesture is one step to undo,** whatever it writes, in one history for the mod, named as a person would say it. Undoing shows what it changed.
- **What the mod changes is always in sight:** on the field, with a way back to what's beneath, and all together in a list. An edit nobody meant to make shouldn't ship.
- **A reference is a link.** The field that holds one picks, opens or makes its target, or takes it dropped in.
- **A preview is the game's own code** ([ADR 0010](../adr/0010-editor-reads-plugins.md)), with the edits not saved yet.
- **The editor keeps the books:** IDs, node numbers, where cards sit and which chunk an object is in. The author sees names.

## The import page

When the base plugin is missing or out of date (`BasePlugin.Diagnose`), the editor opens on the import page (`ImportPage`) instead of the record browser, and the program started as the game, finding the same, shows the page alone in the game's window (`Editor.Play` set, [runtime](runtime.md#with-no-import)). It's the player's first run (ADR 0012), so it's plain and in the user's words: the ROMs it takes (`ImportableRom.Wanted`), the ROM's path, the importer's two choices with what each means ([importer](importer.md#the-players-choices)), and Import. An out-of-date import is offered as an update.

- **The ROM.** `ImportableRom.Open` (in `HBHT.Rom`) takes NA 1.0 and 1.1 and edits of either ([rom](../formats/rom.md#edited-roms)), and words what's wrong for the player. An edited ROM's changes show in a notice as soon as its path does (`ImportPage.CheckAsync`, off the main thread, read again at each change, as it's quick); what's wrong with a ROM waits for Import, so typing a path flashes no errors.
- **Importing** runs `BaseImporter.Import` off the main thread into the plugins folder's `aidyn.base`. Then it remembers the ROM's path in `rom.txt` beside the plugins folder (`DataPaths.LastRomFor`), and the page fills in that path, and the choices from the old import's manifest, next time.
- **After.** As the game's first run, it shows **Play**, which starts the game in the same window (`Editor.Play`, which reloads the scene). Otherwise the editor goes on into the record browser with the new plugins.

The browser's **Import ROM…** opens the same page in a window, into the plugins folder it shows, which it loads again once imported; the window won't close while the importer runs. A folder picked with **Plugins folder…** that has no current import shows `Diagnose`'s words instead of loading.

## The editor's game

The editor holds one game, the core's `GameState` ([saves](saves.md)), which flag pages show and set, scripts play against and change, and the party's pages show or try things on. Its sky, over the chunk it stands in at its time of day (`EditorGame.Sky`), lights the previews' lit meshes as trek's sky lights the runtime's ([rendering](rendering.md#the-n64-material)). A flag page's buttons change it:

- **Load checkpoint…** reads an ares state (see the [reference rig](../reference-rig.md)) as a save made from it loads (`CheckpointSave`), and says whether the core's network reproduces the console's derived flags, marking any the console has otherwise (such as the new journal entry flag, which loading clears). A state without a party gives a new game's party with the checkpoint's flags.
- **Load save…** loads a save from the data folder's `saves` and lists anything it couldn't use.
- **Save game…** saves the game as the editor has it, where the save or checkpoint it came from stood, so the runtime can start from it (`--save`).
- **New game** goes back to a new game's.

## Plugins

It loads the plugins folder in the runtime's [load order](plugins.md), past any mistakes in the mods (`PluginSet.LoadInstalledWithProblems`, [when a mod is broken](plugins.md#when-a-mod-is-broken)), from the data folder ([runtime](runtime.md#the-data-folder)) or wherever `--data` or **Plugins folder…** points. `RecordBrowser` lists every record and asset by type (`PluginCatalog`), and shows a record's preview, its fields, what names it and its atlas.

- **Problems** (`ProblemsView`), a tab that's there only when something's wrong, and is in front as the plugins load: every problem the game would refuse the mods for, with its plugin, file and line, record and message. Double-clicking one opens its record.
- **A mod's mistake costs no more than it must.** Where a new game can't start over the mods (a record that reads but names a flag no plugin has, say), the editor's game plays over those without problems, else the base game alone, and the header says so (`EditorGame.Over`); its characters' rules and items are that game's. A preview that throws says why in its place, with the fields beside it as ever, and an atlas that can't be built is left empty.
- **Links.** Any field whose value parses as a record ID is a link, so new record types need no editor code. A link to a record no plugin has, such as a flag, opens a page showing what names it.
- **Previews run the runtime's and the core's own code** (`RecordBrowser` picks the panel), against the editor's game where rules come in. A script's **Play** runs it with `GameState.RunScript`, so it draws from the game's random streams as the runtime's do, and what it does changes the editor's game. Items, shops, loot and recipes are tried on a copy of the party (`GameState.CopyParty`), so trying things leaves the game alone, but a shop opens its window on the editor's game, so the barterer pays its Stamina. The party windows' panels (`MenuWindowPanel`) take `--press`'s names for the window they preview and press them as the pause menu does. A map set or chunk (`MapSetView`) is drawn with the runtime's `ChunkScenery`, and its **Flags** switch leaves out what the editor's game's flags leave out, with containers' looks as the runtime loads them (`MapObjectPresence`, `LoadedMap.Looks`).
- **Fields:** the merged record as its JSON, with the plugins that set each field (`PluginSet.Setters`) and patch the record (`PluginSet.Patchers`); a map object's fields are its map's `objects[<index>]`, so a mod that patched one object shows on that object alone.
- **Atlas** (`AtlasView`, over `QuestIndex` in `HBHT.Plugins`, which `hbht flag` reads too): for a flag, what sets, clears and reads it; for a script, what it reads and sets and what starts it; and the graph around it. Key items and members count as their flags: giving a key item sets its held and region flags, and AddMember sets a member's joined flag. A trigger is in it with what it does, as a script node is, its event in the **Where** column and what the event's about in its summary (`PluginCatalog`'s line for a trigger); a disabled one isn't. The base game's records go by their keys in titles and a mod's by `sample:asked` (`RecordId.ShortName`), and `hbht flag` takes a number or a whole ID.

## Traps

- **Many objects at once.** Every mesh the N64 material draws has instance uniforms, so the project raises Godot's global shader variable buffer (`rendering/limits/global_shader_variables/buffer_size`) for a whole map set's worth.
- **Freeing what's out of the tree.** Godot frees only what's in the tree when it quits, and reports everything else leaked, one by one, slow enough after a map set to look like a hang. The browser swaps the model view and the map view in and out of the preview rather than rebuilding them, and `Models` keeps each scene's parsed template out of the tree, so `RecordBrowser` frees the view not showing and disposes the models when it's deleted, as `Game` disposes its models. Anything else kept out of the tree needs the same.

## The command line

`tools/godot.ps1 --path src/HBHT --edit --record aidyn:mapset/0 --tab preview --screenshot out/shot.png` opens a record, saves the window and quits. It gives up after a minute, so a hang can't block a script. `Editor` parses the options and takes the screenshot with the views' `CommandLine`, as the runtime does.

- **The page:** `--record <id>`, `--tab preview|fields|used-by|atlas|problems`, `--data <plugins folder>`.
- **The import page**, with no current import, under `--edit` or as the game's first run (without `--edit`, ending with Play): `--rom <path>`, `--keep-mushroom 1`, `--keep-seams 1` and `--import 1` fill it in and press Import (in development, after `--`: the Godot editor's binary takes `--import` as its own, imports the project and quits, and PowerShell drops the `--` on the way through `tools/godot.ps1`, so start the binary itself, `tools/godot.ps1 -ExePath`), and a screenshot waits for the import, giving up after 15 minutes rather than one. Without `--import`, `--screenshot` saves the page as it opens, after `--wait <seconds>` if given (the edits notice for `--rom` comes a moment after).
- **The game:** `--checkpoint <state>` or `--save <save>` loads that game; `--play <moves>` plays a script that many moves, taking first choices, with its conversation box.
- **The UI screen** (the conversation box and the windows, `UiScreenOptions`): `--zoom <1-3>`, `--ui-filter pixels|videoout|smooth`, `--aspect 4:3|16:9`, `--ui-lines <n>`.
- **Scenes and maps:** `--drive <request>` drives an actor; `--wireframe 1` and `--scene-camera 1` set those switches; `--collision surface|role` colours a map's collision; `--look 1` looks through a camera object's camera.
- **The Party tab and windows:** `--member <slot>`, `--list inventory|spells|skills|stats`, `--row <n>`, `--details 1`; `--roll 1` rolls a loot table or opens a container's loot window; `--press a,b,up,down` presses a window's buttons in turn, with `left` and `right` in the loot window, `cup` in a shop's and `cleft` and `cright` in a training window.
- **Screenshots:** `--wait <seconds>` waits first; `--ui-screenshot <png>` saves the UI screen too, in its own pixels.
