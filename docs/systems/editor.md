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

**Import ROM…**, in the browser's File menu, opens the same page in a window, into the plugins folder it shows, which it loads again once imported; the window won't close while the importer runs. A folder picked with **Plugins folder…** that has no current import shows `Diagnose`'s words instead of loading.

## The session

`ModSession` (in `HBHT.Plugins.Editing`, beside `ModProject`, so tests and the command line can use it too) is what's open: a mod over the plugins it needs and nothing else that's installed, as Bethesda's editors load one, or with no mod, everything installed, to browse. It holds the `ModProject`, the `PluginSet` with the mod as it is now, saved or not, the `PluginCatalog`, the `QuestIndex` and what's known of the problems. `New`, `Open` and `Browse` each make one, off the main thread; opening another mod is another session.

- **Change the mod only through the session:** `Edit("Add a chest", mod => …)` is one step to undo, whatever it writes, and `Undo`, `Redo`, `Save`, `Refresh` and `Settle` are there beside it. Each brings everything up to date before it returns, and raises `Changed` with the records that aren't what they were. An edit that's refused throws `ModEditException` and changes nothing.
- **An edit makes new plugins and a new catalog** and leaves the old ones as they were, so a view or a thread that's reading those can finish. A record the edit left alone is the same object in both, which is how a view tells what it needn't draw again.
- **The atlas and the rest of the checking come behind.** `CatchUpAsync`, called after opening and after each change, does them on other threads and raises `Changed` with `CaughtUp`. A change made meanwhile stops it, and keeps what it had checked.
- **Problems** (`Check`). An edit checks its own records and every other whose check looked at something it changed ([plugins](plugins.md#after-an-edit)), so once everything has been checked, each edit's report is a whole check's. Until then it says how many records are left, and never that there are none wrong. An edit that bears on very many records, as one to the battle's rules does, leaves the rest of them for `CatchUpAsync`.
- **Changing the mod's dependencies** puts it over other plugins, so everything is built again (`SessionChange.Everything`), about a second.

How long an edit takes to show, on the base game with a release build: about 15 ms for a spell and 100 ms for I08, the biggest chunk, most of it working out the patch, then about 60 ms behind for the atlas. Opening takes a second or two, and the first whole check a second behind it.

`EditorState` is the session with what the pages play over it: the editor's game, the characters' and items' rules and the parsed models. It follows each change first, then tells the pages. `RecordBrowser` is the one view of it yet (`RecordBrowser.Mod.cs` has the opening, saving and following), and more can share one `EditorState`.

## Working on a mod

- **File** has New mod, Open mod, Save (Ctrl+S) and Close mod. A new mod's ID is made from its name until the author types one, and it isn't on disk until it's saved. Beside the menus are the mod's name, whether it has unsaved changes, and what's known of its problems. Opening another mod, closing it or quitting asks about unsaved changes, and about JSON typed and not applied.
- **Edit** has Undo (Ctrl+Z) and Redo (Ctrl+Y or Ctrl+Shift+Z), which say what they'd undo, New record, empty or a copy of the open one, and taking out the open record, or the mod's changes to it. Undoing goes to the record it changed if that isn't the one open, or to the map object, where the step changed one of a chunk's.
- **After an edit, everything stays where it was:** the record, the history, the list, the tab, what's unfolded and scrolled, the graph's place and the map's camera. A page in the preview is made again, so a script that was playing stops.
- **JSON** (`JsonPanel`) is the open record whole, as the mod sees it, or a map object as its chunk has it. Apply (Ctrl+Enter) makes the record that, as one step. A refusal says why, and what's typed stays, record by record, until it's applied or put back. Comments are refused, as a patch has nowhere to keep them. It's the power user's way in, beside the forms.
- **Files changed outside** are read as the window comes back to the front (`ModSession.Refresh`). Where a file has unsaved changes here too, the author picks one or the other.

## The editor's game

The editor holds one game, the core's `GameState` ([saves](saves.md)), which flag pages show and set, scripts play against and change, and the party's pages show or try things on. An edit to the mod saves it and loads it over the plugins as they are now (`EditorGame.Over`), so its flags, party and place go on. What it can't keep, such as a flag that's gone, it says along the bottom of the window, and undoing doesn't bring that back. A new game nothing has happened in starts again instead, so an edit to what a new game is made of shows. Its sky, over the chunk it stands in at its time of day (`EditorGame.Sky`), lights the previews' lit meshes as trek's sky lights the runtime's ([rendering](rendering.md#the-n64-material)). A flag page's buttons change it:

- **Load checkpoint…** reads an ares state (see the [reference rig](../reference-rig.md)) as a save made from it loads (`CheckpointSave`), and says whether the core's network reproduces the console's derived flags, marking any the console has otherwise (such as the new journal entry flag, which loading clears). A state without a party gives a new game's party with the checkpoint's flags.
- **Load save…** loads a save from the data folder's `saves` and lists anything it couldn't use.
- **Save game…** saves the game as the editor has it, where the save or checkpoint it came from stood, so the runtime can start from it (`--save`).
- **New game** goes back to a new game's.

## Plugins

It loads the plugins in the runtime's [load order](plugins.md), past any mistakes in the mods ([when a mod is broken](plugins.md#when-a-mod-is-broken)), from the data folder ([runtime](runtime.md#the-data-folder)) or wherever `--data` or **Plugins folder…** points. `RecordBrowser` lists every record and asset by type (`PluginCatalog`), and shows a record's preview, its fields, its JSON, what names it and its atlas.

- **Problems** (`ProblemsView`), a tab that's there while a mod's open and otherwise only when something's wrong, and is in front as the plugins load if something is: every problem the game would refuse the mods for, with its plugin, file and line, record and message. Double-clicking one opens its record.
- **A mod's mistake costs no more than it must.** Where a new game can't start over the mods (a record that reads but names a flag no plugin has, say), the editor's game plays over those without problems, else the base game alone, and the header says so (`EditorGame.Over`); its characters' rules and items are that game's. A preview that throws says why in its place, with the fields beside it as ever, and an atlas that can't be built is left empty.
- **Links.** Any field whose value parses as a record ID is a link, so new record types need no editor code. A link to a record no plugin has, such as a flag, opens a page showing what names it.
- **Previews run the runtime's and the core's own code** (`RecordBrowser` picks the panel), against the editor's game where rules come in. A script's **Play** runs it with `GameState.RunScript`, so it draws from the game's random streams as the runtime's do, and what it does changes the editor's game. Items, shops, loot and recipes are tried on a copy of the party (`GameState.CopyParty`), so trying things leaves the game alone, but a shop opens its window on the editor's game, so the barterer pays its Stamina. The party windows' panels (`MenuWindowPanel`) take `--press`'s names for the window they preview and press them as the pause menu does. A map set or chunk (`MapSetView`) is drawn with the runtime's `ChunkScenery`, and its **Flags** switch leaves out what the editor's game's flags leave out, with containers' looks as the runtime loads them (`MapObjectPresence`, `LoadedMap.Looks`).
- **Fields:** the merged record as its JSON, with the plugins that set each field (`PluginSet.Setters`) and patch the record (`PluginSet.Patchers`); a map object's fields are its map's `objects[<index>]`, so a mod that patched one object shows on that object alone.
- **Atlas** (`AtlasView`, over `QuestIndex` in `HBHT.Plugins`, which `hbht flag` reads too): for a flag, what sets, clears and reads it; for a script, what it reads and sets and what starts it; and the graph around it. Key items and members count as their flags: giving a key item sets its held and region flags, and AddMember sets a member's joined flag. A trigger is in it with what it does, as a script node is, its event in the **Where** column and what the event's about in its summary (`PluginCatalog`'s line for a trigger); a disabled one isn't. The base game's records go by their keys in titles and a mod's by `sample:asked` (`RecordId.ShortName`), and `hbht flag` takes a number or a whole ID.

## Traps

- **A `Tree` makes and clears no items during a mouse click,** and its signals for one come during it. What a click on a tree leads to that fills a tree, its own or another page's, waits with `CallDeferred`.
- **A hidden control has no size.** Whatever lays itself out by its children's sizes, as `ScriptPanel.Arrange` does with its cards, waits until it's visible in the tree.
- **Windows are drawn inside the main one** (Godot's `embed_subwindows`), the questions and menus among them. Closing the program's window while one is up is possible, so a question goes over whatever is open (`ModDialogs.Ask`).
- **Many objects at once.** Every mesh the N64 material draws has instance uniforms, so the project raises Godot's global shader variable buffer (`rendering/limits/global_shader_variables/buffer_size`) for a whole map set's worth.
- **Freeing what's out of the tree.** Godot frees only what's in the tree when it quits, and reports everything else leaked, one by one, slow enough after a map set to look like a hang. The browser swaps the model view and the map view in and out of the preview rather than rebuilding them, and `Models` keeps each scene's parsed template out of the tree, so `RecordBrowser` frees the view not showing and disposes the models when it's deleted, as `Game` disposes its models. Anything else kept out of the tree needs the same.

## The command line

`tools/godot.ps1 --path src/HBHT --edit --record aidyn:mapset/0 --tab preview --screenshot out/shot.png` opens a record, saves the window and quits. It gives up after a minute, so a hang can't block a script. `Editor` parses the options and takes the screenshot with the views' `CommandLine`, as the runtime does.

- **The page:** `--mod <id>` opens that mod, `--record <id>`, `--tab preview|fields|json|used-by|atlas|problems`, `--data <plugins folder>`. A screenshot waits until everything has been checked and the atlas made.
- **The import page**, with no current import, under `--edit` or as the game's first run (without `--edit`, ending with Play): `--rom <path>`, `--keep-mushroom 1`, `--keep-seams 1` and `--import 1` fill it in and press Import (in development, after `--`: the Godot editor's binary takes `--import` as its own, imports the project and quits, and PowerShell drops the `--` on the way through `tools/godot.ps1`, so start the binary itself, `tools/godot.ps1 -ExePath`), and a screenshot waits for the import, giving up after 15 minutes rather than one. Without `--import`, `--screenshot` saves the page as it opens, after `--wait <seconds>` if given (the edits notice for `--rom` comes a moment after).
- **The game:** `--checkpoint <state>` or `--save <save>` loads that game; `--play <moves>` plays a script that many moves, taking first choices, with its conversation box.
- **The UI screen** (the conversation box and the windows, `UiScreenOptions`): `--zoom <1-3>`, `--ui-filter pixels|videoout|smooth`, `--aspect 4:3|16:9`, `--ui-lines <n>`.
- **Scenes and maps:** `--drive <request>` drives an actor; `--wireframe 1` and `--scene-camera 1` set those switches; `--collision surface|role` colours a map's collision; `--look 1` looks through a camera object's camera.
- **The Party tab and windows:** `--member <slot>`, `--list inventory|spells|skills|stats`, `--row <n>`, `--details 1`; `--roll 1` rolls a loot table or opens a container's loot window; `--press a,b,up,down` presses a window's buttons in turn, with `left` and `right` in the loot window, `cup` in a shop's and `cleft` and `cright` in a training window.
- **Screenshots:** `--wait <seconds>` waits first; `--ui-screenshot <png>` saves the UI screen too, in its own pixels.
