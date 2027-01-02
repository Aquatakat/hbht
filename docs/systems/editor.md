# The editor (roadmap 0.6)

`src/HBHT.Editor` is the one tool app (ADR 0009). It shows the installed plugins, not the ROM, and draws them with the runtime's code (ADR 0010); its import page is the one place it reads a ROM, and it can read a checkpoint's RAM. New research into formats uses the CLI's dumps and exports. It's a Godot class library that the one Godot project, `src/HBHT`, starts given `--edit` ([releases](releases.md#one-program)), which `hbht-editor` passes: build with `dotnet build src/HBHT`, then run it with `tools/godot.ps1 --path src/HBHT --edit`. It draws with the views it shares with the runtime in `HBHT.Views` (ADR 0022), and the runtime uses nothing of the editor's. Made by code, it fills the window itself (`SetAnchorsAndOffsetsPreset`), and turns off the physics interpolation the game's views use.

## Principles

What the editor is being built to, agreed with the user Dec 19, 2026. The roadmap has [what's left to do](../roadmap.md#the-editor).

- **Everything in the game can be changed without writing JSON.** Every record has a form made from its type (`RecordSchema`), so a new field or record type needs no editor code. A page of its own replaces the form only where it's clearly better.
- **One way to make an edit.** The forms, the command line and files written by hand all come to the same `ModProject` ([mod writer](mod-writer.md)), and what a gesture does (placing on the ground, adding a line, laying out cards) is code without Godot, which tests and `hbht` can call. So an AI can do what a person can, by writing the JSON or by asking for the same things.
- **A gesture is one step to undo,** whatever it writes, in one history for the mod, named as a person would say it. Undoing shows what it changed.
- **What the mod changes is always in sight:** on the field, with a way back to what's beneath, and all together in a list. An edit nobody meant to make shouldn't ship.
- **A reference is a link.** The field that holds one picks, opens or makes its target, or takes it dropped in.
- **A preview is the game's own code** ([ADR 0010](../adr/0010-editor-reads-plugins.md)), with the edits not saved yet.
- **The editor keeps the books:** IDs, node numbers, where cards sit and which chunk an object is in. The author sees names.

## The import page

When the base plugin is missing or out of date (`BasePlugin.Diagnose`), the editor opens on the import page (`ImportPage`) instead of its main view, and the program started as the game, finding the same, shows the page alone in the game's window (`Editor.Play` set, [runtime](runtime.md#with-no-import)). It's the player's first run (ADR 0012), so it's plain and in the user's words: the ROMs it takes (`ImportableRom.Wanted`), the ROM's path, the importer's three choices with what each means ([importer](importer.md#the-players-choices)), and Import. An out-of-date import is offered as an update.

- **The ROM.** `ImportableRom.Open` (in `HBHT.Rom`) takes NA 1.0 and 1.1 and edits of either ([rom](../formats/rom.md#edited-roms)), and words what's wrong for the player. An edited ROM's changes show in a notice as soon as its path does (`ImportPage.CheckAsync`, off the main thread, read again at each change, as it's quick); what's wrong with a ROM waits for Import, so typing a path flashes no errors.
- **Importing** runs `BaseImporter.Import` off the main thread into the plugins folder's `aidyn.base`. Then it remembers the ROM's path in `rom.txt` beside the plugins folder (`DataPaths.LastRomFor`), and the page fills in that path, and the choices from the old import's manifest, next time.
- **After.** As the game's first run, it shows **Play**, which starts the game in the same window (`Editor.Play`, which reloads the scene). Otherwise the editor goes on into its main view with the new plugins.

**Import ROM…**, in the File menu, opens the same page in a window, into the plugins folder it shows, which it loads again once imported, with the mod that was open; the window won't close while the importer runs. A folder picked with **Plugins folder…** that has no current import shows `Diagnose`'s words instead of loading.

## The session

`ModSession` (in `HBHT.Plugins.Editing`, beside `ModProject`, so tests and the command line can use it too) is what's open: a mod over the plugins it needs and nothing else that's installed, as Bethesda's editors load one, or with no mod, everything installed, to browse. It holds the `ModProject`, the `PluginSet` with the mod as it is now, saved or not, the `PluginCatalog`, the `QuestIndex` and what's known of the problems. `New`, `Open` and `Browse` each make one, off the main thread; opening another mod is another session.

- **Change the mod only through the session:** `Edit("Add a chest", mod => …)` is one step to undo, whatever it writes, and `Undo`, `Redo`, `Save`, `Refresh` and `Settle` are there beside it. Each brings everything up to date before it returns, and raises `Changed` with the records that aren't what they were, a Lua file among them by [its entry's ID](lua.md#the-file-as-an-entry). An edit that's refused throws `ModEditException` and changes nothing. Neither does any of them where the plugins can't be brought up to the mod, whatever that throws: the mod's files, its steps and the session are as they were.
- **An edit makes new plugins and a new catalog** and leaves the old ones as they were, so a view or a thread that's reading those can finish. A record the edit left alone is the same object in both, which is how a view tells what it needn't draw again.
- **The atlas and the rest of the checking come behind.** `CatchUpAsync`, called after opening and after each change, does them on other threads and raises `Changed` with `CaughtUp`. A change made meanwhile stops it, and keeps what it had checked.
- **Problems** (`Check`). An edit checks its own records and every other whose check looked at something it changed ([plugins](plugins.md#after-an-edit)), so once everything has been checked, each edit's report is a whole check's. Until then it says how many records are left, and never that there are none wrong. An edit that bears on very many records, as one to the battle's rules does, leaves the rest of them for `CatchUpAsync`.
- **Changing the mod's dependencies** puts it over other plugins, so everything is built again (`SessionChange.Everything`), about a second.

How long an edit takes to show, on the base game with a release build: about 15 ms for a spell and 100 ms for I08, the biggest chunk, most of it working out the patch, then about 60 ms behind for the atlas. Opening takes a second or two, and the first whole check a second behind it.

`EditorState` is the session with what the pages play over it: the editor's game, the characters' and items' rules and the parsed models. It follows each change first, then tells the window (`EditorState.Changed`), which tells the tabs.

## The window

`MainView` is the main window: the menus (`ModBar`), the list of every record and asset (`RecordList`), the workspace the records open in, the panels about the whole mod (`Dock`) and a line for what was last done. `MainView.Mod.cs` has the opening, saving and undoing. There's one list and one set of panels, whatever tabs are open and in whatever windows.

- **The list** shows scenes, actors, images and textures, which have no names, as [a grid of pictures](#pictures), and the rest as rows, with an item's icon or an entity's portrait beside its own. It opens a record as it's chosen, with the arrow keys too. Enter or a double-click keeps it open, Ctrl+click opens it beside, and Ctrl+F goes to the search. **New…** makes a record of the type that's listed, a right-click copies or [renames](#renaming) one, and a record can be dragged from it onto a link.
- **Changes** (`ChangesView`, F7) is everything the mod says against what's beneath it ([mod writer](mod-writer.md#what-a-mod-changes)): each record, then each field, in words (`ValueWords`), with what it is without the mod and what it is now, and what's added, changed and taken out told apart by sign and colour. The mod's Lua files are among them, each whole. Each record and each field has a button that sets it back (or Delete), as one step. A field of the mod's own record has nothing to go back to, so only the record whole can be taken out.
- **Problems** (`ProblemsView`, F8): every problem the game would refuse the mods for, with its plugin, file and line, record and message, and after those what's wrong in the mod's [Lua](#lua) that the game would find only as it ran (`LuaCheck.OfMod`). Last and dimmed is what's worth a look though the game starts with it (`ModNotes`), which the tab doesn't count and the menu bar does, apart: what in the mod's conversations won't play as meant (`ScriptNotes`), and a journal entry with no words that a flag gives. `mod check` says the same. One in a Lua file opens it at the line. It opens by itself when what's opened has some.
- **The game** (`PlayView`, F10) is what the game says [as it's played](#trying-it-in-the-game).
- **The mod** (`ModView`, F9, or a click on the mod's name) is [what the mod says of itself](#the-mods-own-page).

A double-click on a change or a problem opens its record at the field, which lights up for a moment and has the keys (`Workspace.OpenAt`, `RecordPage.PointAt`): on the map's panel where the map is showing the object, for a script's line [on its card](#conversations), for a menu [beside its preview](#a-menus-page), and else on the Fields page. What the mod has taken out is gone to in its list, where it can be put back.

## Pictures

Nearly all of the 1,402 scenes, 203 actors, 560 images and 2,183 textures are known only by a number, so the list shows those types as a grid of pictures (`PictureGrid`), each with its number and what it is. A button beside the search goes between the grid and rows, for each type by itself, and the slider under the grid (`PictureSizer`), or Ctrl with the wheel, makes the pictures from 64 to 256 pixels across, 128 to start with (`PictureSizes`); both are remembered, in `editor/list-view.json` beside the plugins folder. Choosing, opening, dragging, the right-click and the arrow keys are the rows'. A link to any of these is picked from a grid too, with a slider of its own.

- **What it is** (`AssetUses`, in `HBHT.Plugins.Forms`) is told by what has it, followed up to something with a name: a scene is its actor's, which is an entity's, "Goblin Scout +1". A container's model is its kind, opened or destroyed ("Barrel, opened"), scenery is where it stands, a texture is whatever the scenes with it in their files are, and an image that the game's own code draws, as it does the menus', is what `MenuImages` says as it names it: "Party tab's parchment". One that nothing draws says so. Find goes by all that has it, so "goblin" finds the goblins first, then what's in their camp, and "container" or "item bow" by what sort of thing has it. The picker, `mod find` and `mod pictures` find by the same. Among all types, the list finds only what is it. It's worked out on another thread after each edit, in about half a second for all of them, and the list goes by what it knew until then.
- **How a model's drawn** (`PictureStudio`). From a little to the side and above, as near as has all that's seen of it in (`PictureAngle`), or from elsewhere where far more of it faces that way, as a wall with one side, or a floor. An entity's body is looked at in the face, as its first state stands. A scene stands as the first actor that has it. A cinematic's or the title's is seen through its own camera. What's a spell's, or anything else that moves and shows little as it starts, goes on until it has something to show, its particles with it, over a dark ground. The light is the pictures' own, so the hour of the editor's game doesn't show. What there's nothing to see of, or has no file, says so.
- **When** (`Pictures`, which belongs to the main window and serves every window). What's in sight comes first, then a screen either way, then the rest of the list, so that the next time it's all there. Reading, posing and packing are done on other threads, and the window's own draws one a frame at most: none while a key or a button of the mouse is held, as in a drag, and the ones that aren't in sight only once the window's been left alone for half a second. All the scenes take about 30 seconds the first time, and a screenful half a second, or with what's kept, a twentieth. A frame in some hundreds is held up meanwhile for 20 to 40 ms, and by a cinematic's whole set for 60 or more.
- **What's kept** (`PictureFolder`) is a PNG for each model, 128 pixels square, in `editor/pictures` beside the plugins folder: 13 MB for the base game. A grid of larger ones has them drawn at 256, only as they come in sight, with the small one standing in until then, and each is kept beside it; with every model looked at so, that would be some 43 MB more. One is kept by a hash of the files and the pose it was drawn from (`ModelPicture.Key`), so nothing there goes out of date: a model that's imported again has its picture, and one that's changed gets another. One that nobody's looked at for 30 days is cleared away, counted from when any last was. They're derived from the game: never in the repository, a mod or a package. `ModelPicture.Way` is to be counted up when pictures are to be drawn differently. Images and textures are read from their own files, and brought down to the size they're shown at. As many are held in memory as 400 small ones, 25 MB, of which a large one is four.

`ModelPicture`, `PictureAngle`, `PictureFolder`, `PictureSizes` and `GridShape` have no Godot in them, and their tests are in `tests/HBHT.Editor.Tests`.

## The workspace

Records open in tabs. The tabs are in groups, which split side by side or one above another to any depth, and a tab can have a window of its own, which holds groups as the main one does and can go on another monitor.

- **One tab is for browsing.** Choosing in the list, or following a link, shows the record in the window's reusable tab, marked with a dashed ring, so a hundred records looked at leave one tab behind. It's kept, and the next record gets a new one, once it's double-clicked, edited, typed in or moved. Each window has its own, so a link in a torn-off window opens there; the list is the main window's.
- **A record is open once.** Opening it again brings its tab to the front, in whichever window. A chunk and its map objects share a tab, as they share a map: an object picked on the map is the tab's record until another is, or until a click on nothing goes back to what the tab was opened for.
- **Ctrl** with a click on a link or in the list opens the record beside, in the next group or a new one.
- **Moving.** A tab is dragged along its row, into another group, to a side of a group to split it that way, or out of every window into one of its own. Escape leaves it where it was. The tab's right-click menu, the View menu and the keys do the same: `Ctrl+\` and `Ctrl+Shift+\` split, Ctrl+Shift+W tears off, F6 goes to the next group, Ctrl+Tab and Ctrl+Shift+Tab to the next tab, Ctrl+1 to Ctrl+5 to a tab's pages, and Ctrl+W or a middle click closes one. A group goes with its last tab, and so does a window that isn't the main one.
- **Closing a torn-off window closes its tabs.** Nothing is lost by it, as no work is in a tab: edits are the mod's, and what's typed as JSON is kept apart (`TypedJson`).
- **Back and forward** (Alt+Left and Alt+Right, the arrows, the mouse's side buttons) go over the records gone to in any window (`RecordHistory`), each in the tab that has it or where it would open, passing over those that are gone.
- **The tabs come back** with the mod they were left in, from `editor/<mod>.json` beside the plugins folder, never in the mod. A run given `--record` or `--screenshot` neither reads nor writes it.

`WorkspaceLayout` is what's open where, as a tree without Godot in it: windows, each of `LayoutSplit`s with `TabGroup`s of `LayoutTab`s at the ends. Which tab an action opens in, and what moving or closing one does to the tree, are its, and `WorkspaceLayoutTests` (in `tests/HBHT.Editor.Tests`) holds it together through random ones. `DropSpot` is where in a group a point lands. `Workspace` makes Godot match: each change is made to the layout, then `Arrange` brings the windows (`WorkspaceWindow`), splits, rows of tabs (`TabGroupView`) and tabs (`RecordTab`) up to it. So a new gesture changes the layout and calls `Arrange`, and never moves a control itself.

## A page

A record's tab has the pages in `PageSlot.All`: **Preview**, **Fields**, **JSON**, **Used by** and **Atlas**, the same for every record, though a script's first is called **Script** and a cinematic's **Timeline**. A Lua file has only its first, **Lua**, and **Used by** (`PageSlot.IsFor`). Which kind of page each is may go by the record: `PreviewKinds` picks a model, a map, a script's cards or a panel. To give some records a page of their own, write a `RecordPage` and pick it there (`PageSlot.KindFor`).

```csharp
public partial class UsedByPage : RecordPage
{
    public override Task ShowAsync(Showing showing)
    {
        // All its reading inside Look, so that only a change to what it read has it shown again.
        Look(() => Fill(showing.Catalog.ReferencesTo(showing.Record), showing.Again));
        return Task.CompletedTask;
    }
}
```

- **`ShowAsync`** is all a page must have. It's called only in sight: as a record is first looked at on the page, and after a change that didn't leave it as it was. `Showing` has the record and the catalog to read, and `Again`, which says it's the record it shows already, so that it keeps where it was looked at. After an `await`, return if `Showing.IsOver`: something else is to be shown by then, or the page is gone.
- **`Stays`** is asked after each change. Unless it's overridden, the page stays if all it did inside `Look` would come out the same: `CatalogReads` notes every record, catalog line, type and reference asked for, and compares them as objects, as a record an edit left alone is the same one. A page that never calls `Look` is shown again after every change, which is safe and slow. What's read another way (the items' and characters' rules, which an edit makes again) isn't noted, so a page over those says it doesn't stay (`PanelPage`).
- **`Tab`** has the rest: `State`, `Open` for a link, `Pick` for another record in this tab, and `Typed`.
- **`Follows`** is for what happens in the editor's game, such as a flag set on another tab's page.
- **Out of sight a page costs nothing.** `RecordTab` makes a page when it's first looked at. Behind another, in a tab behind another or in a minimised window, its nodes aren't processed, its viewports neither draw nor hold their multisampling buffers, and a change only marks it to be shown again. So a page needs no checks of its own for being visible.
- A page is freed as its tab goes to a record that has another kind, but for one that says `IsKeptBehind`, as a map does, to come back to with its chunks loaded.

Measured on the base game with a debug build: an edit to a spell takes 25 to 35 ms on the main thread with its JSON alone open, and the same with nine more tabs behind it, four chunks, a map set, an actor, two scripts and an entity among them, or with a chunk's map beside it. Those nine take about 630 MB of memory, a chunk's map about 100, and 120 MB of video memory.

## The form

The **Fields** page is a form for any record, made from its type (`RecordSchema`), so a new field or record type needs nothing here. The map's side panel is the same form over the object that's picked, under [where it is](#placing-on-the-map). With no mod open, or over a record of a plugin the mod doesn't need, it's a page to read that says how to change it.

**What isn't set.** A record leaves out what's none, zero or no, so the form has to offer what the JSON lacks. Each section shows what's set and what there must be, and ends with the rest by name: *Not set: Reagent, Aspect, Appeal…* A name clicked gets its row, in its place among the others, ready to type in or pick; a switch is turned on, and an object is made. A section of six fields or fewer (`FormRows.Few`) has a row for each, set or not. A field that's had a row keeps it while the form shows the record, so clearing one moves nothing. *Every field* shows them all, and the search finds a field, set or not, by its label, its JSON name or its value.

**How a record unfolds.** The outermost sections open first for as long as there's about a screenful, so a spell opens whole and a chunk as a list of what's in it. A folded row says in words what's in it (`ValueWords`), and for an op, an effect, a node or a map object what it does: *Set flag: Maren asked for her bow*.

### How it's laid out

A field has its name over it, and fields go across in columns, as many as there's room for: one in a side panel, two on a narrow page, and four at the most, about 1,330 pixels, as a longer line is hard to follow back. The rest of a wide window is left empty. `FormFlow` works out where each row goes, without Godot, from the rows and how wide their texts are.

- **A field is as wide as what it holds.** A column is 220 to 320 wide and has two halves (`FormColumns`). A number, a tick or a choice of short words takes a half, so two numbers that belong together share a column, a link or a short text takes a column, and a long text two, in a box as tall as it needs. What has a whole column starts where one does, so boxes line up down the page. A text keeps its box and width until it's left.
- **All there is to a field is by it.** Its buttons (set back, take out, more) follow its name; for an object, a list or an element they follow what its line says, and for a value in a list, its box. The bar that says it's changed is at its left, however far in it is. What's wrong is under it, and gives a number a column of room without a wider box.
- **What holds others has a line to itself:** an object or a list, with its fields across under it, and each element of a list, as a list is read down. The fields with a value come before those that hold others (`FormRows`), so that it's plain which are whose. An object or a list with nothing in it is a field among the rest, with *+ Add*.
- **Small numbers that go together** read as one: a small object's are across in one field, each named beside its box, a position's box says *x, y, z* by its name, and a character sheet's attributes and skills are columns of a name and a number, which names over them would only stretch.
- **What a text is shows in its size and its brightness** (`EditorTheme`): a section's title 16 and white over a line, an object's or a list's title and values 14, a field's name 12 and greyer, dimmer still where it isn't set, and what there is to say 13.

### What can be done

- **Fields go by their meaning**, "Stop reach" for `stopReach`, from the JSON name (`FieldWords`). Hovering gives the description, the JSON path, what it is beneath the mod and which plugins set it. Descriptions are the records' doc comments with the asides that are for this project's readers (addresses, docs, command numbers) left out.
- **An edit is a step** as a box is left, Enter is pressed or a list closes, named as a person would say it: *Set Stamina of Flames*. What can't be is refused under the field, with what was typed kept, in whichever tab, until it's put right or Escape puts back the record's. It goes with its element as the list changes or the element is renamed (`PathMoves`), as what's folded out does. Numbers whose commas may be decimal points are refused, *1,5* in a list or *1,5; 2,5* anywhere, and *1, 5*, *1,5,2* and *1,5* where there have to be two numbers aren't. Ctrl+Z with something typed takes that back, and otherwise the mod's last step. Anything the menus do first takes in what's being typed (`Workspace.CommitTyping`), and so does every gesture on the form (`FormView.Try`), which may move the element that's being typed in.
- **What the mod changes** has a bar and a colour: amber for changed, green for added, red for taken out, faint for a section with a change in it. The arrow by its name sets it back, or a whole section. An element the mod takes out of a keyed list stays as a red row to put back. A field another installed mod sets after this one says so (`ModProject.Contested`).
- **Problems** are said under the field, from what checking found (`SessionCheck`) and what the form sees itself: a field there has to be, one the game doesn't know, and a link to nothing.
- **The main font has a plain keyboard's characters,** the base game's at least; a mod can name another ([text](../formats/text.md#a-mods-own-font)). Curly quotes, dashes and the ellipsis become `'`, `"`, `-`, `--` and `...` as any text but a label is taken in (`GameText.Plain`). What's left that it has nothing for, an é say, the game leaves out, which is said under the field where the mod gave it, a label's aside. It's no problem to the loader, as the game refuses to start on those.
- **Links** (`LinkEditor`) show the target's name, and its picture where it has one, and a click opens it. Typing on one, Enter or its arrow opens the picker, Delete clears it, and a record dropped from the list, another link or a tab is taken where its type fits. A menu's look or picture can go by [what the menu knows](menus.md#values) instead: `{ }` beside it, or a brace typed on it, opens a line for that (`BoundLinkEditor`).
- **A place in an animation** has [a button that shows it](#a-place-in-an-animation).
- **The picker** (`PickList`, over `LinkSearch`) finds by name, label, text or ID, and an asset, which has no name, by [what it is](#pictures). Scenes, actors, images and textures are a grid of pictures, which the arrow keys go over all ways, with the scene or the actor that's chosen turning beside it; an item's icon or a portrait is shown beside the list. New (Ctrl+Enter, or down past the last of the list) makes a record called what's typed, or a copy of the one chosen, in the same step as the link. A journal entry has no name, so what's typed is its text, and its ID is that of the flag it's made for (`RecordNames.WordsOf` and `KeyFor`), with a number where that's taken; a type with nowhere for words, such as an actor or a sequence, goes by the ID of what it's made for too, and the picker says that what's typed isn't kept. Enter only picks: with nothing found it does nothing, and the list says so. What's in the list already is shown and can't be picked, in adding to it or in changing one of it for another.
- **Lists.** An element has its buttons as the mouse or the keys are on it: take out (Delete), and a menu to duplicate (Ctrl+D), move (Alt+Up and Alt+Down), rename and change its kind. One whose order means nothing (a keyed list's in someone else's record) doesn't offer to move. Moving another plugin's element in a plain list writes the list whole ([mod writer](mod-writer.md#a-plain-list)), which the menu says, and so does the line at the bottom once it's done. A list of numbers is one box.
- **A new element of someone else's keyed list** is named in the mod's namespace for what it names or is (`sample:maren`), a skill's action as much as a map object, so that two mods' are two. A map set's spawn is found by a number alone, so it has the next one, which another mod's may have too. The mod's own records number theirs, or name them without the namespace. Whatever the mod added can be renamed, and only that in someone else's record (`RecordForm.CanRename`). What names it in the same record follows, and what names a map object, anywhere in the mod ([renaming](#renaming)).
- **Ops** (`OpWords`) are picked by name and description from those that can run in that place (`OpPlaceAttribute`, `ScriptOp.Use`), and for a trigger, on its event. What an op can't be without, such as the flag, is asked for straight after, so it's made whole, and so is what's lacking in an object inside something new, as a tripwire's flag is (`RecordForm.LacksLink`). Changing the kind keeps the fields both have. A “Call Lua” (`LuaEditor`) asks which function it's to call, of any file there is, and one that's typed and isn't there is made with Ctrl+Enter, in a file named for the record ([Lua](#lua)); its file and its function open there. The file's picker makes a new file the same way, by the name typed or the record's, with the function the op names in it, or asks for one where it names none. A trigger's events are `TriggerEvents`, which a test holds to the core's `GameEvents`, and its subject is narrowed to what the event is about.
- **A new record** (Ctrl+Shift+N, the list's New…, or from a link) is named, and its ID made from the name until it's given another. A script is asked [what it's to be](#what-a-script-is). It starts with only what it can't be without, or as a copy (Ctrl+Shift+D for the open record).
- **Keys.** Tab goes from field to field as they're read, along a line and on to the next. Up and Down go to what's over or under (`FormFlow.Along`), sections among them, which Left and Right or Enter fold.
- **Putting in order.** An element whose order means something has a handle at its left as the mouse is on it, to drag it by (`FormView.Drag`); Escape leaves it where it was.
- **What's typed and refused** is the window's (`TypedFields`), as JSON not applied is, so closing a tab loses none of it. Leaving the mod with some asks first, names the field and goes back to it.
- **An object made only to hold a field** that was typed in it goes with the last of them as they're cleared (`RecordForm.Set`). One that was made by itself, by Enter on it or its name, stays, empty, until it's taken out.

### A place in an animation

Some numbers are a place in an animation, as a share of it from 0 to 1. Beside the box is a button that shows the model there, with a bar under it to drag the place along (`ShareEditor`, `SharePopup`; the user's idea, Dec 28, 2026).

- **Which fields** is `ShareField`: an entity's `strike`, each of its `strikes` and each sound key's `at`, in its own actor's animations; a spell's `strike`, in its effect's at the target, or with none there at the caster; and a pose's `start` and `stop`, in the animation it names of whoever the npc is. An entity's `strike` is for every attack it has but a shot and a throw, so there's a menu of those to see it in.
- **The bar** goes by the tick, and the number is the shortest that's that tick (`AnimationShare.Of`). A pose has a handle for each end, with **Loop** for whether it has a stop. The arrow keys go a tick at a time, ten with Shift, and Space plays it: a pose's stretch by the core's own `ActorMotion`, ease and all, and anything else the whole animation.
- **It's one step to undo**, made as the picture closes. With no mod open it can be looked through and changes nothing.
- **The view stands back** far enough for the whole animation (`ModelView.FrameAll`), as one who falls is longer than they're tall. The root is held as the game holds it.
- **A weapon is in the hand** for a blow: the entity's own that's used so, or the first there is for one who carries another kind (`ShareField.Weapon`).

### What's in the hand

An actor's preview has a menu of things to hold, one for each [grip](../formats/actors.md#grips), or an empty hand for a grip that nothing installed has (`ModelView.Holding.cs`). Picking one goes up to the hand, with the fingers on it as the game has them, over whatever's playing. `mod picture <actor> <png> --holding <item or grip>` draws the same.

### A face to try

Under an actor's model, for one with a head that turns, is a bar (`ActorPanel`, played by `ModelView.ShowTried`): **Face** has the [expressions](../formats/actors.md#expressions) its model has, with a slider for how much; **Looks** has it look at whoever's looking, with its head or its eyes alone, so going round it shows how far they go; and **Close up** brings the camera in front of its head. It says whether the model blinks. Choosing one turns **Drive** on, as they're laid over what the state machine plays, by the same `ActorAnimator` as the game's. A cut-scene's stage and a shot's timeline show them as they play.

### How it's put together

All that it knows and does is in `HBHT.Plugins.Forms`, without Godot, which tests use and a command line can:

| Class | Is |
| --- | --- |
| `FieldType` | What a field holds: its kind (number, link, list, op…) with its targets, members, elements and kinds |
| `FieldPath` | Where a field is, a keyed element by its key, spelt as setter paths are |
| `PathMoves` | Where paths go as an element is put in, taken out, moved or renamed |
| `FieldText` | Values typed and read, or refused |
| `FormEdits` | Each gesture on a record's JSON, and what something new starts with |
| `RecordForm` | A record, or a part of one, over a session: its fields, marks and problems, and each gesture as a step |
| `FormRows` | Which rows it has: what's unfolded, what isn't set, the search |
| `FormFlow` | Where each row goes at a width ([above](#how-its-laid-out)), given how wide texts are (`IFormRuler`) |
| `FormLayout` | Where a page of its own puts a record's fields ([below](#pages-of-their-own)) |
| `GameText` | Text in the characters the main font has, and what it hasn't |
| `ScriptGraph`, `ScriptLayout`, `ScriptEdits`, `ScriptForm`, `ScriptText`, `ScriptNotes` | A script as cards, where they go, each gesture on them and as a step, a text as it's typed, and what won't play as it may be meant to ([below](#conversations)) |
| `ScriptLimits`, `ScriptMenu` | What a script can't do where it plays, with why, what it would lose as another kind, and a line's right-click menu ([below](#what-cant-be-done-here)) |
| `TypeGroups` | The types of records in groups, for the list's filter |
| `LuaSource`, `LuaSyntax`, `LuaCaller`, `LuaFacts`, `LuaEdits`, `LuaTyping` | A Lua file taken apart, why it doesn't compile, what calls it and what that hands it, each gesture on it, and what its keys do by themselves ([below](#lua)) |
| `ModNotes` | What in the whole mod is worth a look and isn't a problem |
| `EntityTies` | What hangs on an entity in other records, and making them a shop |
| `FieldWords`, `ValueWords`, `OpWords`, `RecordNames`, `Vocabulary` | What fields, values, ops and records are called |

`FormView` draws the rows, `FormRowView` one of them, and `FieldEditors.cs` has what each kind of value is changed by. A form has thousands of rows at most and makes only those in sight, each kept by its path from one showing to the next, which is how the focus, the caret and what's typed outlast any edit. So where a row goes is worked out before it's made (`FormFlow`), and Tab is the form's own.

How long it takes, with a debug build: showing I08 again, with its 472 objects unfolded, 15 ms; opening it 30 ms, and the combat record or the longest script, 244 nodes, under 120 ms with the tab. An edit to I08 takes 190 to 270 ms, nearly all of it the writer's and the game's, and to the others 80 to 110.

## Pages of their own

The records people edit most have a Fields page laid out as whoever makes one thinks of it. It's the form still: a `FormLayout` says which fields go where, and `FormRows` makes the same rows of them, so marks, setting back, problems, refusals, the keys, the search and going to a field are the form's. `PageSlot` picks the page by the record's type, and `OwnPages.cs` has both.

- **A layout** has sections, which fold, each with columns that go side by side where there's room and one under another where there isn't, so a page works at 350 wide. A column has parts: a field by its path (`sheet.level`), a field only once it's set, what's in an object without a row for it, every record there is as a map's key, a list as a table, a control of the page's own (`FormPanel`), or something to say. **A field that no section has is in the last one**, so a new field needs nothing here and nothing's out of reach, which `PageTests` and `FormSampleTests` hold over every base entity and shop.
- **An entity** (`EntityPage`): who they are, with their model turning and their portrait; what they're good at, every attribute, skill and weapon skill side by side with the spells they know; what they carry and wear; how they fight; and folded up, how they stand and sound, and joining and training. A skill with nothing in it says *can't*, as one a sheet leaves out can't be learnt, unless its record says what it starts as. One with no sheet is offered one. Beside them is what hangs on them (`EntityTies`): what their sheet comes to by the core's rules, the shop they keep or a button that makes one, what they train where a conversation of theirs opens training, what they say, where they stand, with **Place them** to put them on the map, and a copy.
- **A shop** (`ShopPage`): the keeper and which conversations open it, and the stock as a table, each item with its price, the multiplier, and what the shop asks and pays the editor's game's party, worked out as the game does (`ShopPrices`, on a copy of the party, as whoever barters pays Stamina). Whoever the player is talking to keeps the shop that a conversation opens, so it's by the npcs with the conversation that what opens it is found. Adding an item leaves the picker up for the next. A base shop's stock has no handles, as a patch can't keep its order ([mod writer](mod-writer.md)).

## Conversations

A script's first page, **Script**, is where it's written (`ScriptView`): its nodes as cards, and beside them the game's own box with the line that's chosen, the rest of that line as a form, a player and the script's own facts. Nobody places a card, and nobody sees a node's number: the tooltip over the form has it.

- **Cards.** Lines that each lead only to the next are one card, read down, to where the talk parts (`ScriptGraph`). What a menu or a case offers is beside it, in order, and so is where a test goes when it holds ("so"). Where a test goes otherwise ("else"), and where ways that parted come together again, is below. What only tests go to, where they hold, is beside the first of them, with a line from each. So a talk reads down its left edge as code does, with each aside to the right of where it's taken. It's worked out by dominators: a card hangs from the last one that every way to it passes.
- **Where cards go** (`ScriptLayout`) comes from that and how tall they are, so it's the same each time. What's beside a card starts level with the way to it, and everything hung from a card keeps clear of what was hung before it, column by column. An edit so moves only what's under it or beyond. What's chosen stays where it is on the screen, and the rest glides.
- **Any line can be followed by eye** (`ScriptLayout.Ways`, `Path`), as a way leaves a card by its right side or its foot and comes in at its left side or its top, never where another leaves. At the top, what comes from the card above comes in at the left, and what comes back from the column beside at the right. A line back goes under its card and down a lane between the columns. Those to the same card join in one lane, and those to different cards that are side by side for a while have a lane each. Where a line back crosses another, the other has a break about it. `ScriptPageTests` holds every script of the base game to it.
- **Lines are drawn only where they say something:** to what hangs from a card, and from the foot of a card to where ways come together a little further on. Any other way is named on the card, *→ “Shall we begin a lesson?”*, and a click goes there; a card says how many ways lead to it that no line shows. A way that ends the script, goes back to the choices or goes nowhere says so, the last in red, and cards that nothing leads to are last, outlined in red.
- **What only stages a scene** (`camera.*`, `actor.*`, waits and sounds) is there with the rest, step by step, but dim and closer together, so that what's said and what changes the game stand out of a long cut-scene. What's done as a line is reached is over who speaks, and what's done as it's left is under what they say. Steps with nothing in them, and an end after a line, are part of the line before.
- **A line that runs others** ([calling a script](scripts.md#calling-a-script)) lists them on the card in their order, numbered where there are several, and a click on one opens it. Under them are whom they're about and what stops them early. An empty list says so. The line's right-click menu adds one, moves each up or down, removes it from the list and sets **Stop early if…**, which starts a count of the party at *there's room*. In another mod's script an added one is a patch's `$append`, so two mods' go together. On a called script's own page a way that ends or goes nowhere says it goes back to the script that runs it (`ScriptForm.CallersOf`). Play goes through it with the calling line marked, and offers who may be in the party where the script goes by their places. Those are first in every picker of an entity a script names.
- **Writing.** Enter or a double-click puts a text box over the line. Enter goes on to a new one by whoever's likeliest to answer (`ScriptEdits.NextSpeaker`), Shift+Enter breaks the line, Tab turns who speaks among those in the talk, and Escape is done. A new line is the script's, in one step with its text and speaker, once something's written; one that's left empty never was. The box beside shows it as the game breaks it, a choice among its menu's. `{player}` and the controller's buttons, `{A}` (`ScriptText`), are put in with Ctrl+M, or **Insert…** in the text box's right-click menu.

| Key | Does |
| --- | --- |
| Arrows, Home, Page Up and Down | Goes about: down and up through what's read, right to what's beside or where it goes, left to what led there |
| Enter, F2 | Writes in it |
| Shift+Enter, Ctrl+Shift+Enter | A line after, or before. While writing, Enter is the line after |
| Ctrl+Enter | A choice under the line, or the next choice where it's one |
| Ctrl+T | A test, from a list in two groups. Yes or no goes before the line: before the first, another talk that ends by itself; further on, an aside that comes back. By number turns the line itself into the branch (a case) |
| Ctrl+E | Adds an action, done as it's left |
| Ctrl+L | Where it goes on: a line by what it says, the end, back to the choices, or a new line |
| Ctrl+P, Tab | The speaker: picked, those in the talk first, or the next of those |
| Alt+Up, Alt+Down, Ctrl+D, Delete | Moves, copies and deletes. A key that makes something or takes it out does so once, however long it's held, and Backspace held down stops at an empty line |
| N, Shift+N | [Adds a note](#notes) to the line, or to the whole script |
| Ctrl+F, F3 | Finds a line by its text, who says it, what it does or what's noted on it |
| Ctrl+wheel, Ctrl+0 | Zooms, and shows all of it. The wheel alone scrolls |
| F5, Shift+F5 | Plays from the line, or from the start. Then Space goes on, 1 to 9 choose and Escape stops |
| F6 | In a cut-scene, has the view [from outside](#a-cut-scene-on-its-stage) large, or the one through its camera |
| F4 | In a cut-scene, [sets the line's camera](#changing-it-there) from the view from outside |

A right-click has them all but the camera's, with **Revert** for a line that the mod changed, those that can't be done there [greyed](#what-cant-be-done-here). The keys beside them are Godot's accelerators only to be drawn as in the window's menus: a `PopupMenu` that's no `MenuButton`'s hears none, and `ScriptView.OnKey` is what does them. A way out is dragged by its ring to a card.

**A side track** ([tracks](scripts.md#tracks)) is cards of its own to the right of the line that starts it, level with that line however long its card is, or under the track before where there's no room, with a dashed line to them and the track's name at their head. Lines that go down side by side have a lane each and never cross (`ScriptLayout.Tracks`), and the chosen line's or track's stand out. The arrow right from that line goes to it. **Start a side track** in a cut-scene's right-click menu makes one with its first line, numbered where the name is taken, **Stop side track** on a later line of the main script ends one by its name, a line taken out takes the tracks that only it starts, and what a track may not do is greyed there. Playing from a line further on, the tracks started before it aren't running. After an edit they go no further. The player steps a side track as it steps the talk, without the time each takes.

- **The ✕ at a track's foot** is dragged to the line where it's to stop (`ScriptTracks.StopAt`), and a line from it to there shows where that is. Dragged again, the stop moves; a track that stops in more than one place, as where the talk parts, gets one more. A track that shares its name with another gets a name of its own by it, as a stop is by name. Stops go with the last track of their name.
- **The dots left of a line's camera actions** are dragged to another line to give it that shot, still or moving, in place of its own, and with Ctrl it's a copy (`ScriptEdits.MoveShot`). The camera's default time stays where it was. A copy is by the same marks, so moving one of those asks whether it's for both, and picking another shot for either leaves the other as it is. A line that had nothing but the shot goes once that's moved.
- While something's dragged, the edges of the page scroll it, and Escape lets go of it.

**How long things take** is in seconds on the cards and in the forms (`FieldType.IsTime`, `FieldText.Shown`), and in ticks in the files and for `hbht-cli`'s values. A new camera move takes as long as the last one before it on the way there, and has that as its own `ticks` (`ScriptEdits.TimeCamera`), so nothing done to the one before changes it. One that `loops` is passed over, as it has a pace rather than a length. The base game's moves go by **Set default camera move time** (`camera.time`) as the original's do, and the importer leaves them so: their cards say what that comes to, *over 2.33 s (default)*, or each time it may be where ways with different ones meet, *over 1 or 3 s (default)* (`ScriptCameraTimes`). It isn't said where another script hands the time on. Removing one has the moves after it that have no time of their own go by the default before it. A right-click on any step that's done as a line is reached has **Remove action** take out that step alone.

### What a script is

A drop-down at the start of the toolbar says what the script is, a conversation, a cut-scene, a sign, a backdrop or the help menu, and changes it (`ScriptView.Mode.cs`). The first two come first, and each says in its tooltip what it's for (`ScriptLimits.About`). The new-record window asks the same of a script, and one that's made from a picker in a script is of that script's kind.

Changing it is one step (`ScriptForm.SetMode`). A backdrop and the help menu can't be without a `backdrop`, so they're given the first there is, and the others can't have one, so it's taken out. Nothing else is touched. Where something in the script would stop working, a question lists it first (`ScriptLimits.LossesOf`): what the loader would refuse, which keeps the game from starting (side tracks, going round something, fades, running or being run by a kind that can't), apart from what would only do nothing (cameras, actors, a script object with no stage).

### What can't be done here

What a line can't do as things stand, and could if something were changed, is in its right-click menu and in the lists of ops all the same, greyed, with why and what to do about it. What makes no sense there at all, such as writing in a test, is left out. `ScriptMenu.Of` decides which it is for the menu, without Godot, partly by trying the gesture on a copy, so that the reason is the one the gesture would give. `ScriptLimits.WhyNot` decides it for an op:

- **Only a cut-scene** has a stage, so elsewhere cameras, actors and the dip do nothing, except in a conversation that a cut-scene runs, which is on its stage. Side tracks, going round, aiming at two and fades are refused by the loader in anything else (`TrackRules`), whatever runs it. It goes by what an op's name starts with, so a new `camera.*` or `actor.*` op is a cut-scene's until something says otherwise, and one that the loader refuses is to be added to `IsRefused` as well.
- **`actor.animate`** works in a conversation too, for whoever speaks the line, and `actor.express` for the two who talk. A sign, a backdrop and the help menu have nobody to do it.
- **A side track** only stages (`ScriptOp.RunsBeside`): nobody speaks there, and what changes the game is the main line's.

An op that's there already and does nothing where the script plays is said in amber on its card (`ScriptNotes`). Greyed rows in a list come after what can be picked, and the keys pass over them. A command can still make any of it: these limits are the page's.

### Notes

A script and each of its lines can have a `note`, for whoever changes the script next: what another mod may add to it, and where. The game never shows one. It's a field like any other, so a mod can note another's script, two mods' notes on different lines don't conflict, and Fields, the JSON and `hbht-cli mod show` have it. Unlike what's said it takes any character.

A line's is written in place on its card, with N, the menu or a click on it, and the script's own is in a strip over the page, with Shift+N or the toolbar. Enter or Escape is done, Shift+Enter breaks a line, and one that's left empty is taken out. It's slanted, on yellow, with a slip of paper beside it, so that nobody takes it for speech. A note goes with its line as that's moved and stays behind as it's copied, and a step that has one is never folded into the line before.

### Icons

`Icons.cs` has them all: the buttons' in grey, and those that say what kind a thing is in colour. The latter are one family, 14 by 14, flat, with lines about 1.4 wide, each drawn as sharp as the size it's shown at (`Icon.At`). Where a kind is the same thing on the map it has the map's colour (`MapObjects.Kinds`), so a cut-scene's cameras are orange there and here.

- **An op's** (`Icons.OfOp`) is on its row of the card and in the lists of ops. One with none of its own has its group's, what's before the dot, and one of a new group a plain one, which `IconsTests` refuses: so a new op needs nothing here, and a new group an icon. From far off, where text is bars, an icon is a spot of its colour.
- **A type's** (`Icons.OfType`) is in the list's filter, which is in groups (`TypeGroups`), in the new-record window, before a record that has no picture of its own where the list has all types, and in a picker that offers several. A script's is by what it is (`Icons.OfMode`), in the list too. No two types share one.

### Gestures, playing and drawing

**What the gestures keep** (`ScriptEdits`, on the JSON; `ScriptForm`, as steps):

- The mod's own nodes are numbered, and those in another's script are named for what they say (`sample:any_work_for_me`), so a reply in a base conversation is a patch with its nodes and one added link.
- What ends a talk stays last: a line put after the end takes it over, whether by Enter or by where the line goes on. A node does one thing, so what's done second is done by a node after it that says nothing. A shop, a battle or training ends the talk too, so a line that opens one goes nowhere until that's taken out.
- What's done at a line with choices, or one that goes on by a number, is done by a node before it that says nothing, as the game does a menu's own effect each time the talk comes back to it. The base game's menus keep theirs. Nothing there can end the script, as the choices would never be offered.
- A line's first choice goes on to where the line did, and a menu's next ends as the one before it does: the talk, back at the menu, or at the same line.
- With no link a line goes back to the last choices shown, so once a line under a menu gets choices of its own, what went back to that menu from there links to it by name. Where it went back to one of several, by how the talk came, the gesture is refused. What's then put before the menu, a line, a test or something done, isn't gone through again by what comes back from under it.
- In a script that others run, a test may go nowhere where it isn't so, as the script is then done. **If false, go to…** has it as *The end*. Under a menu the same is *Back to the choices*.
- A choice is a line that's said. It can't be a test, say nothing or have choices of its own, all of which the gestures refuse, as the game can't go on from there ([scripts](scripts.md#how-it-walks)).
- A line that's taken out is passed over, and its end, or that of a menu's choices, goes to what led to it. A choice goes with its answer, a test with what it holds for, and a menu with its choices; how many went is said at the bottom.
- The script starts at node 0, so a line or a test put before the first moves what the first says to a new node. In another's script that rewrites its node 0 in the patch.

`ScriptPageTests` holds the rest to be as it was: it plays base scripts before a gesture and after it, with the same answers and choices, and compares all that's said and done.

**What a card says of itself** (`ScriptNotes`), in amber: a menu whose choices can all be taken with none that ends the talk or leads on, which breaks off then; a ninth choice, as eight fit; choices under a line with no text, or a choice with none; what the game's font hasn't; and a step that does nothing in a script of its kind. None is a problem to the loader, which would keep the game from starting.

**Playing** (`ScriptPlayer`) is the core's runner over the editor's game, from any node (`ScriptRunner.StartAt`), with the line it's at lit. After an edit it goes on from the same line, as that now reads, with the choices taken, the menu it would go back to, the checks made and the enemies gathered kept (`ScriptRunner.GoOnFrom`); what was done as the line was reached isn't done twice, and what was being waited for still is. It stops if the line is gone.

**What the script checks** is answered under the player, in the editor's game: who's in the party, the items it has, the flags that are set, what a skill check comes to and the party's gold. A flag's box is the one its own page has (`FlagPanel.Tick`), and either follows the other, as both follow what a play or anything else changes in the game. A derived flag can't be ticked: it says what it's worked out from and what that comes to, and a click opens its page, where its inputs are.

**The game's box** fills the pane it's in, in the shape chosen (4:3 or 16:9), whatever width the pane's dragged to, and at one that isn't a whole number of times the game's screen its pixels are still all as wide as one another (`UiScreen.IsEven`). It leaves the tabs under it their room, and the bar between them makes it smaller, or larger over the tabs. In a narrow window the pane is under the cards with the tabs beside the box, and in a narrower one the box is there only on **Play**.

**How it's drawn.** `ScriptCanvas` draws the cards, the lines and the map in the corner itself, with one text box, as hundreds of cards of controls are slow. `ScriptCards` says what each card has, as pieces of text with their places, and works out how tall it is. With a debug build, the longest script, 244 nodes, is laid out and drawn again in 25 ms and scrolls at 2 ms a frame; taking in a line is 120 ms there, nearly all of it the patch's, and 45 in a short talk. A letter lays nothing out again until the line grows.

## A cut-scene on its stage

Beside a cut-scene's script is the scene itself at the line that's chosen, where a conversation has the box alone: large, what the player sees, through the script's camera with the box over it, and small in its corner, the same moment from outside. F6, or a click on the small one, has them change places. The cards stay in reach, so the arrow keys leaf through the scene as through a storyboard. Under the picture are the time within the line, which can be dragged; ▶; what's to be said of the line, if anything; and which stage it's on.

**From outside** (`StageOutside`) are everyone with their names, the camera with what it sees and what it's aimed at, and the marks. Those that the line uses are large and say what for ("7 Alaron goes here"), the script's others are small with their numbers, and the mouse over one says every use the script has for it. Arrows show where people and the camera go in the line, on side tracks too, and a circle shows what a `camera.goRound` goes along. It's flown as [the map](#placing-on-the-map) is. The view is the author's: it moves by itself only when something the line is about is out of sight or far off, and then it turns no further than it has to for no tree or wall to stand before the people and the camera (`StageOutside.Frame`). **Frame** does the same when it's asked.

**What's behind something is drawn darker**: a mark under the ground or beyond a wall has a dark rim round a hollow middle and dimmer words, and can be taken hold of all the same, and the script's camera and its aim are darkened too. A mark that isn't on the ground has a line down, or up, to it, with a ring at its foot. It goes by what the chunks draw (`VisibleWorld.Hides`) and not by the collision, whose walls and lids aren't to be seen; leaves and water hide nothing, nor does ground seen from its back, which isn't drawn. A mark that someone comes in at with no ground under it is red and says so.

**What's wrong is said in red** on the card at fault and under the picture (`StageNote`): a mark the chunk hasn't got, someone who's told to do something and hasn't come in, a line said before the camera has been put anywhere, someone with no ground under them, and someone who's put on top of what's over their mark.

- **No ground** is told from the film (`StageFeet`), so it goes by what became of them: brought in where there's no floor at all, or walked off one with none below. They fall out of the world, and a line after that says that they have by now.
- **A mark's height alone is nothing wrong.** The game puts whoever comes in on the highest floor there is at the mark (`Body.SetDown`), so one that's high over the ground, as a camera's often is, or a little under it does no harm. Only being put 1.5 or more over a mark that has a floor of its own is noted, as on a roof.
- **In the base game**, of 1,745 lines of 202 scenes, 22 have such a note, and only two on the way a new game takes: Alaron falls beside the pier in `0x0430` and `0x0478`, out of the camera's sight. The rest are companions, in scenes that are run where their marks have no ground. `StagingTests` holds a sample to it.

**Where everyone is at a line can only be known by playing to it**, as walks take the time they take and side tracks run on beside what's read. So the scene is played with nothing drawn, on its real stage, and filmed (`HBHT.Core.Staging`):

- **A film** (`StageFilm`) has each tick's camera, page and bodies with their animations, and for each node when it was come to and left. `StageRun` makes one with the game's own `CutScene`, over a copy of the editor's game, reading each page for ¾ s and 3 ticks a letter. A line is shown as its page is about to be turned, when everyone has done what they do in it and the camera has moved. A line that says nothing and waits for nothing is over at once, and has no length to drag through. A choice is shown on the page that offers it.
- **Drawn as the game does.** `StageWorld` and `StageScreen`, in the views, draw a frame with the runtime's own chunks, actors, shadows, lights, sky and fades, which moved there from the game for it.
- **On a thread of its own** (`StageDirector`): it plays on to the scene's end once the line is there, so the lines after it are there already. The window never waits for it. What was shown stays till there's something newer, with a word that it's being worked out.
- **After an edit** only the way that's looked at is played again. Lines before the node that changed are shown from the old film meanwhile, as nothing in them can differ. An edit that nothing in the scene uses leaves the films as they are.
- **Out of sight** nothing is played or drawn, and it's caught up as the page is seen.

`StagingTests` holds a sample of the base game's cut-scenes to the headless game, tick by tick, and jumps and edits to what a fresh run gives.

### Which way led here

A line may be come to by several ways: choices, who's in the party, flags. The scene goes by the editor's game and by [what the script checks](#conversations), which the author sets, taking first choices. Where that doesn't come to the line, `StageRoutes` finds the way that supposes least: any number of choices before one test that would have to come out otherwise. What's supposed is said in amber under the picture, "To come here it's supposed that Brenna is in the party", and she is, for the lines after. A line that nothing leads to says so. A line in a script further down [a list](scripts.md#calling-a-script) has the ones before it behind it, and it's supposed that what would stop them early isn't so.

**The stage** is that of the script object or npc that starts the script, with its `marks`. Where several do, the picker under the picture has them. A script that only another one runs is on its caller's stage, at the moment it's run, and a side track's line at the moment the track comes to it.

### A scene with no place yet

A new cut-scene is started by nothing, so it's on no stage. Where the picture would be it says so, with **Pick a spot on the map…**, which the picker under the picture has too, as *Try it somewhere else on the map…* for a scene that has a stage. (A chunk that the mod has changed and that has the scene's marks is tried without asking.) The map opens in a window (`SpotPicker`, a `MapSetView` that only chooses), and a click on the ground says where the scene is. Any chunk will do: the first marks are [made there](#changing-it-there), and under the picture is what to do first, with the number for the first mark.

- **The view from outside starts above the spot**, on a side that nothing's in the way of (`StageOutside.LookAtSpot`), and Frame comes back to it while nobody's there. With no spot it's what starts the scene, or the middle of the chunk (`StageScene.Middle`).
- **The player's picture says that there's no camera yet** until a line puts one somewhere. What the game would show is the chunk's corner at height 0, most often from under the ground.
- **The spot is kept** from one day to the next in the editor's own data, `editor/<mod>-scenes.json` beside the mod's tabs (`StageSpots`), as a scene is seldom written in one go. It isn't in the mod, since the game would make nothing of it. Once something starts the scene, that comes first, but for a spot picked since the mod was opened.
- **Have it start here** makes it real, as one step (`MapEdits.CutScene`): a script object at the spot, staged in its chunk, that goes off as the player walks up to it. It plays once, by the script's `done` flag, which is made if it has none: without that it would play again at each step there. A cut-scene that's put on the map from [the map's own list](#placing-on-the-map) is the same.

**A conversation has no stage**, as people talk where they are. It says so under its box, and on F4 and F6, and that picking Cut-scene [on the toolbar](#what-a-script-is) makes it one.

### Playing it there

**F5** plays it from the line, and **Shift+F5** from the start, at the game's pace, with Space and 1 to 9 the player's presses, through its camera or from outside. The card it's at is lit. It's played over a copy of the game, so nothing it does stays. An edit meanwhile plays it again from the line it's at. A side track that was started before the line is as far on as the film had it.

### Changing it there

With the view [from outside](#a-cut-scene-on-its-stage) large, the line's camera is set from it, and people and marks are moved in it. What's done is the open mod's, one step each to undo, and a base scene's lines and marks become patches; with no mod open it says to open one.

| To | Do |
| --- | --- |
| Set the line's camera | **Use this view**, or F4: it's where you're looking from. Shift has it aimed at the spot, whoever is there |
| Pick a shot | **Shots…** has pictures of [those that fit the line](#the-shots-a-line-could-have) |
| Look at someone | Double-click them: the view turns to their eyes. C goes to the line's own shot |
| Pick | Click someone or a mark; Escape, or a click on nothing, lets go. M first for a mark that isn't the mod's, as [on the map](#placing-on-the-map) |
| Move | Drag what's picked over the ground. Escape while it's held puts it back |
| Raise and lower | Drag the dot over a mark, or hold Z; Page Up and Page Down, a whole unit with Shift; F sets it on the ground |
| Make a mark that's missing | **Make mark 77 here**, under the picture where one is: at what's in the middle of the view, or for a camera's, where the view is from |

- **What's seen is what's got.** The view has the script camera's field of view (`StageScreen.Fov`) and its pane's shape. What F4 would do is beside the button before it's pressed, and what's picked or held is on the line under that: over the picture they'd lie on whoever is being moved. Where being aimed at someone turns the shot a little from the view, the shot's edges are drawn. After it, the view goes to the shot exactly.
- **What it's aimed at** (`StageShot`): someone near the middle, or two who stand either side of it, and otherwise the spot. `camera.lookAt` with a person looks once, as the line begins, at where their eyes are then. So the shot goes with them if their mark is moved, but not as they walk, and someone who walks in the line isn't offered. A spot is a mark 3 to 12 units off, whatever is seen further away, as the game keeps still whoever is over 30 from what the camera is aimed at.
- **Which of the line's ops change** (`StageEdits.PlanOf`): its last cut or move, and its last aim; with neither, a cut and an aim are added. A move goes on gliding, in the time it had, and one that goes round something begins from the view. A choice's camera is its menu's line's, as what a choice does as it's reached is done as the menu is offered. A line come to while a move from a step before is still going (the base game's scenes put these on lines that say nothing) has that step's changed, as a cut of its own would break off the move. The label says so for both.
- **If something else has the camera** by the time the line is shown, such as a side track, that's said once it has been played.
- **Marks** (`MapEdits.SetMarks`) are the mod's reference points in the stage's chunk, wherever they're put, as a scene looks for its marks nowhere else. They're numbered on the stage from 2001, passing over any that the chunk has, and the script says that less its `marks`. One that only this line uses is moved, and one that nothing uses after the edit is taken out if the mod made it.
- **Moving someone moves the mark that put them there** (`StageMove`): their coming in, or their last walk by the frame that's shown. What in the same line faces or looks at that mark goes along without asking. People stay in the stage's chunk, as the game keeps them there: they stop at the edge, by as much as the game keeps them from it (`Body.EdgeMargin`), with a red ring and why. A camera may leave it.
- **A mark that others use** (`StageEdits.Others`), in this scene or any other staged there, asks first, saying who: one of its own for this line, which is the first button as it changes nothing else, or moved for all. Someone who comes in or walks there is said first, by name (`StageEdits.People`): "Alaron starts at mark 39, so moving it moves Alaron too", and whether there's ground for them at the new place. For a camera the first button is then **Give the camera its own mark**. What the line doesn't use can only be moved for all.
- **A scene that's staged in several chunks** has marks of its own in each, by the same numbers. A new one's number is free in all of them, or the scene would go by some other mark there with nothing said. The line along the bottom says which stage hasn't got it, and **Make mark … here** puts that right on that stage (`StageDone.Without`).
- **What's held** is only drawn elsewhere (`StageCast.Shifted`), and stays where it's let go until the scene has been played with it there. A moved mark leaves the scenery's view as it is (`StageScene.IsLike`), as making it again would have it flicker.

`StageHandles` (core) is what a view of a line can do, `StageOutside.Moving` the mouse and the keys, and `StagePane.Changing` the asking and the edits. `StageEditsTests` plays each edit afresh and compares what's shown. A chunk's marks that repeat one it has already are noted for a mod (`ModNotes`), and not for the base game, whose chunks have some.

**A conversation that a cut-scene runs** is on the cut-scene's stage too, at the moment it's run, and is changed there the same way.

### The shots a line could have

**Shots…**, under the picture and in a line's right-click menu, opens a window of shots that fit the line, each a picture of the scene itself at that moment (`ShotGallery`). Pointing at one shows it large, and a click gives the line that shot.

- **In frame** is who may be seen. The wider shots have all of them, and no shot has anyone who isn't ticked. It starts as everyone within 15 of the speaker, less whoever was unticked last time.
- **Focus on** is who it's about, the speaker to begin with. One person has close-ups, waist-up and head-to-foot shots, and shots over each of the others' shoulders. Two or more have shots of all of them, near and wider, aimed at the middle of those two or, for more, at a spot.

**What's offered** (`ShotFinder`, in the core, with no Godot in it) is tried against the stage first. A few distances, heights and ways round are tried for each size, and the best eight that are unlike each other are kept:

- Every face it's to show is within the lens at 4:3, and above the conversation box where that's up (`DialogueTuning.Floor`, which the enhanced conversation camera goes by too).
- Neither the collision nor what the chunks draw is in the way, and the camera isn't inside or right against anything.
- No one stands across a face, or looms at the side. The one whose shoulder it's over counts for half their size.
- Three quarters from the front comes first, level before high and low, and people at the very edge of the picture put a shot back.

It goes by where everyone is as the line is shown, so a shot isn't tried against someone who walks through it earlier in the line.

**What picking one does** (`StageEdits.SetShot`): the line gets a cut and an aim, in place of all else that it did with the camera but the default time of later moves. Someone who stays where they are in the line is aimed at by name, so the shot is still of them if their place is changed, and someone who walks is aimed at where they are. A mark that others use is never moved for it: the line gets one of its own, with nothing asked. As with a view, a choice's shot is its menu's line's, and a move from a step before that's still going is given up at that step.

**Movement** has the shots move while the line is read: a slow push in, pull out, sideways drift or orbit, over as many seconds as it says (8 to begin with). Pointing at a picture plays it. What's offered has a clear view at seven moments along the way. A push ends at the picture and a pull out starts there, from or to 1.35 times as far off. An orbit goes 30° and a drift a fifth of the distance, with the picture halfway (`ShotMotion`).

- **It goes on a side track** called `camera`, then `camera2` and so on, whose steps do nothing else (`ScriptEdits.AddCameraTrack`), since on the main line the player couldn't read on until the camera stopped. The last camera move to start has the camera, whichever track it's on (`ScriptCameras`), so the next shot takes it, moving or still, and no track needs stopping. Another shot for the same line keeps the track's name.
- A push, a pull and an orbit are a `camera.goRound`, so they keep to people who move. A drift goes between two marks, aimed at two more, with a tick's wait after its cut, as a move in a cut's own setup may start before the cut is done.
- Picking another shot for the line, still or moving, or **Use this view**, takes out the track that it had, with its marks (`ScriptEdits.CameraTracks`). On a line of a side track the move is written on that line, but for a drift, whose two steps are a track of their own.

**Point at** is **The person**, or **A new mark where they are**. A cut aims at where a person is as the line begins (`camera.lookAt`) and stays there, and only a push, a pull or an orbit goes with them. So a shot for someone to walk into is aimed at a mark: pick it on the line where they've arrived, and drag it to the one where they set off. With two or more to focus on, the mark is in the middle of them. A drift goes by marks either way.

**Angle** and **Distance** have all of the shots be as high and as far off as is set (`ShotWish`), from 40° below to 70° above and from half to twice as far as suggested. Until the angle is set there are level, high and low ones together. What's in the way is still left out, so the further from what's suggested, the fewer there are. They stay as they are for the next line, and **Reset** puts them back.

**The 180° line** keeps the camera on one side of two people, so that each stays on the same side of the picture from shot to shot. It's picked by who is **On the left** and who is **On the right**, and ⇄ takes the camera to their other side. Shots over it are left out, or with **Show shots that cross it**, come after the rest with a mark on them.

- It's written on the line (`lineOfAction`, [scripts](scripts.md#the-format)) as its own step to undo, whether or not a shot is picked after, and holds until another line sets another or ends it. `StageSides` finds what holds by the way the film comes to the line, so two ways to a line may bring two. A line that's given what holds already says nothing of it.
- It goes by where the two are at each line, so it turns with them. While either isn't there, nothing is left out.
- The line's card says it, and the view from outside draws it on the ground, with strokes to the camera's side.
- The game doesn't go by it, and neither does **Use this view**.

The window has a stage of its own (`StageScene`, `StageScreen`), made as it opens, so that taking some thirty pictures, one each frame, doesn't disturb the scene behind it.

### What it hasn't got

Rain and snow, sound, and particles that an actor's animation started before the line. Things half seen through, such as the box, come out a little lighter than in the game, as the editor blends in linear light. The player's camera settings don't bear on it: a cut-scene's camera is the script's own.

### How long it takes

With a debug build, on a busy machine: the first picture 0.3 to 1.2 s after the script is opened, more by how much stage there is than by how long the scene is; the next line, or back, or any other that's been played, 4 to 17 ms; a jump to a line that needs another way 65 to 450 ms. After an edit the picture is there 60 to 260 ms after the edit itself is taken in, or up to 1 s for the last line of the longest, and at once for lines before it. Telling which marks are hidden takes 0.1 to 0.25 ms each time the view changes, in the scenes with the most marks (27 to 32), and 1.8 ms at worst. What the chunks draw is read for it once a stage, 6 to 111 ms on another thread, and until then no mark is dark.

## A cinematic's timeline

A cinematic opens on a page like a video editor's: the game's picture at the playhead, and under it a ruler with a lane each for the shots, captions, fades and music. The fields of what's chosen are beside the picture, or under the lanes where the page is narrow. [Cinematics](cinematics.md) has what the game does with one. A baked shot's scene, camera and people are its animation's, and the page doesn't change them. [A composed one's](cinematics.md#composed-shots) are in its own record: [its camera](#a-composed-shots-camera) is set here, [its cast is made](#a-composed-shots-cast) here too, and its place, hour, weather and what it supposes are in the fields under **The shot** (P). A shot's length is a field, not an edge to drag.

What's worked out is in plain classes in `HBHT.Core.Cinematics`, which the tests reach, and the page (`TimelineView`, with `TimelineCanvas` for the lanes) is thin over them.

- **The clock is the game's.** `CinematicTimeline` steps a real `CinematicPlayer` through the whole record and notes each tick: shot, time, caption and fade. So what's shown at a tick is what playing to it shows, with what earlier shots leave over it and the undrawn tick at each cut, and there are no rules of the player's written twice. It takes 0.3 to 7 ms for the game's own, so there's a new one after each edit and at each step of a drag. It follows no more than an hour.
- **A caption or a fade is told apart by what becomes of it** (`CinematicFault`): shown as set; cut short, by which; late; or never shown, as it's set past its shot's end. Those that never show are in red on a row of their own, joined to their shot by a dashed line, and choosing one says why. The game's ending has two.
- **Where things are and what's under the mouse** is `CinematicLanes`: zoom, scroll, bars, edges and what they snap to. **A drag** is `CinematicDrag`, by the timeline as it was when taken hold of. It's seen in the lanes and the picture as it goes, by making the edit on a copy of the JSON (`CinematicEdits.Try`), and Escape lets go of it.
- **A caption or a fade belongs to the shot whose time it's put in**, so dragging one over a cut moves it to the other shot's list. The game reads each list in order and stops at the first that isn't due, so `CinematicEdits` keeps a list in the order of its starts.
- **Every edit is one step** (`CinematicEdits`, through `ModSession.Edit`). A small one to the game's own cinematic writes the changed shot whole, by `$remove` and `$after`, and leaves the other shots to other mods. Moving a shot writes the whole list, as a patch can't say an order, and that's said as it's done.
- **Shots to add** are a new composed one, whose place is picked from the chunks and the scenes, and every shot of every cinematic in the loaded plugins, each scene with an animation once and each composed shot once, and after them the composed shots that no cinematic has yet, which come 5 seconds long, or as long as their keys need. One comes with its length, its planes and what's heard over it, and without its captions and fades, which are about the cinematic it's from. Copy keeps them.
- **A dissolve** ([what it does](cinematics.md#dissolves)) is a bar over the two shots where they meet, with a line from the one's foot to the other's head, and its ends are where the next shot starts and where the last has gone. Pressing the circle where two shots meet makes one a second long, as D does for the shot that's chosen or that starts nearest the playhead. Either end is dragged, `,` and `.` have it be a tick longer or shorter, and Delete or D again has it be a cut. It's a field of the shot that comes in, `dissolve`, and goes with that: moved elsewhere, a shot dissolves in from whichever is before it there, and the shot after one that's taken out does from the one before that. The first shot's, from the game as it was, stays the cinematic's beginning whichever shot is first, and shows here as from black. A copy cuts in, and so does a shot from another cinematic. One that an edit leaves too long for its shots is made shorter in the same step (`CinematicEdits.Arrange`); a length that's typed is left as it is, and Problems says.
- **Of two shots in the picture, one is worked on**: the one that's chosen, or whose camera or cast is, and otherwise the one that's more to be seen. The camera's and the cast's lanes are that one's, and while its camera is flown it's seen by itself.
- **Music that goes on** through cuts is one bar, with a control at each cut to have it go on or start again. Moving, adding and taking out shots keeps what's heard: a run whose first shot goes has the next start the piece, a shot put inside a run joins it, and one that's put first starts what was heard over it. So `musicGoesOn` is never left on the first shot.
- **The picture** is `CinematicScreen`, the game's, without the smoothing of its camera, as any tick may follow any other. Scenes are read on another thread, the playhead's first; until one's there the last picture stays and it's said. After that a tick takes about 1 ms, and going to another shot up to 60. A composed shot is made on another thread the same way, from the editor's own game, the last four are kept, and an edit to one, or to its chunk, has it made again, unless it's only to the camera, the cast, the effects or the weather.
- **Playing** goes by the time that's passed, at most 6 ticks a frame. What sounds is `CinematicMusic.At`'s, started as far in as the playhead is, by the runtime's `AudioOutput`, which is there only while it plays.
- **A new cinematic** has a line across the top with what it lacks: a flag to set once it's seen, which a button makes, and its first shot.

The keys, on the lanes: Space plays, Left and Right step a tick (ten with Shift), Page Up and Page Down a shot, Home and End. C writes a caption at the playhead, Enter or F2 writes in the one that's chosen, and Tab there goes on to the next. F adds a fade, D a dissolve, Insert a shot, M picks the music and Shift+M has it go on from the shot before. `,` and `.` nudge what's chosen, Ctrl+D copies a shot, Delete takes out. S turns snapping on and off, and Alt does while something's held. +, - and Ctrl+0 zoom, as Ctrl with the wheel does.

**What it hasn't got:** a warning in Problems for what never shows, as the player that knows is the core's and `ModNotes` is the plugins'. An animation of the mod's own that's put on a shot in its fields may not show until the mod is opened again, as `Models` is made anew only when an actor or an asset changes. Like the rest of the editor it blends in linear light, so fades and what's half seen through differ a little from the game's.

### A cinematic's sounds

[What an author has heard](cinematics.md#sounds) has a lane between the fades and the music, which is there once any shot has a sound, with up to three rows for those that go on at once. It's of all the shots, baked and composed.

- **+ Sound** (X) lists every sound there is, and plays each as the list comes to it, unless the page's sound button is off. The game's have only numbers, so `CinematicSoundChoices` names each by the first thing that plays it: weather, explosions, steps by the ground, voices by whose and what for, weapons, spells, chests and gold, menus, places by where and when, then music. The 117 that nothing is known to play are last, by number. They're read on another thread as a session's first timeline opens (a second and a half).
- **It goes in at the playhead,** to play once, or to the shot's end where the game plays it over and over.
- **A bar** is as high as it's loud, and slopes where it comes in and dies away. A broken end is one that plays once. It's dragged like a caption, over a cut into the next shot's list, where it's no longer on anyone unless that's the same composed shot. Either end has it go on for longer or shorter. Red is never heard.
- **With one chosen:** Up and Down are its loudness, 1 plays it once, 2 to the shot's end, 3 has it come in and die away, Y or a double-click picks another, B has it come from the middle of the view and H from someone. `,` and `.` nudge it, `[` and `]` go to those beside it, Ctrl+D copies it to the playhead, Delete takes it out.
- **Shift+X** has what a composed shot is heard to do by itself, each to be silent or heard. One of the cast's own is in their menu.
- **Someone who's called something else** keeps their sounds, in every cinematic that plays the shot. Taken out, those are heard everywhere the same. A key changed in the fields isn't followed into the cinematic, and Problems says so.

`CinematicEdits` has the edits and `TimelineView.Sounds.cs` the page's part. Playing hears all of it with the music, by the game's own `CinematicSoundMixer`, and begins again from the playhead where the picture was held up.

### A composed shot's camera

The lanes have one more for the camera once any of the cinematic's shots is composed. It has the keys of the composed shot that's chosen, or else of the one at the playhead. A diamond is come to gently, along a curve; an arrow steadily, along a straight line; and a square is a cut, with a broken line before it, as the camera stays as it was till then. The four marks under each are what it says of place, aim, lens and lean. In red, and said why when it's chosen, is a key past the shot's end, and one that's passed over as it's aimed at someone who isn't there with the editor's own party. The way the camera goes is drawn without the second, as the game goes.

- **`ShotKeys`** is the keys as the lane has them, **`ShotEdits`** each edit, one step on the shot's record, and `CinematicDrag` a drag, as for the rest of the timeline. Two keys can't share a tick, so one that's dragged onto another goes to the nearest free tick beside it, and that's said.
- **A tick before the first picture, or after the last, shows nothing.** The pictures are ticks 1 to the length less 3, so a new shot's first key is at 1, a drag keeps to those, and setting the camera on the first picture brings a key at 0 to 1.
- **A new shot opens on something** (`ShotOpening`): from a man's eye level on one of the chunk's floors, whichever way has the most to see that's neither in its face nor nothing at all, and under the sky with some of it. A scene is seen whole. A chunk of open sea has only that.
- **A shot that others play** is said over the lanes, with a button that gives this one a copy of its own. The first change to such a shot asks: a copy, which is the same step as the change, or all of them, which isn't asked again for that shot until the page is made anew.
- **Undoing** an edit to a shot stays on a timeline in sight that plays it, rather than going to the shot's own page.

`[` and `]` go to the camera's key before and the next, 1, 2 and 3 have the chosen one come gently, steadily or by a cut, `,` and `.` nudge it, past any in its way, and Ctrl+D copies it to the playhead.

#### A camera's shakes

[Shakes](cinematics.md#a-camera-that-shakes) have a lane under the camera's, as they lie over its keys and may be as long as the shot. A bar is as thick in its middle as the shake is on each tick, and says its strength. **Shake**, K or a right-click on the lanes puts one in of three kinds (`ShotShaking.Kinds`): held by hand and on a ship, which are there all through the shot, and the ground shaking, a second and a half from the playhead. Dragged, it's at another time, and by an end longer or shorter; Up and Down have it be stronger or weaker by about a seventh, 1, 2 and 3 of another kind, and Ctrl+D copies it to the playhead. How quick it is is a field. Its edits are `ShotEdits.Shakes.cs`'s, and the page's part `TimelineView.Shakes.cs`.

The view from outside shows the camera without them.

#### A shot's effects and weather

[What burns and bursts](cinematics.md#effects) and [the weather](cinematics.md#weather-wind-and-lightning) have a lane each under the camera's. **A lane that would be empty isn't there**, and neither is the shakes': one comes once any of the cinematic's shots has something for it (`CinematicExtras`), so that nothing moves as the playhead goes from one shot to another. Effects that go on at once have rows of their own, up to three.

- **+ Effect** (J) lists all there is to put in, each played over and over in the picture as the list comes to it. It goes in at the playhead: on whoever's chosen, or else on the ground in the middle of the view. What goes on by itself, a fire or a mod's own emitters, comes three seconds long, and the rest plays once.
- **A bar** is dragged to another time, and by either end goes on for longer or shorter. A broken end is one that plays once. It's red where nothing of it is seen.
- **Weather** (L) has the weather or a wind come to something from the playhead, over three seconds, in one step: a key where it begins to, which says how it was, and one where it has. On the first picture it's so from the start. A wind blows the way the view looks. Lightning is a stroke at the playhead.
- **The weather's lane** is drawn as it will be: how hard it falls from its foot, the game's hardest half-way up, blue for rain and white for snow, the fog grey behind it and the wind as a line.
- **From outside** each effect is a star with its name where it is at the playhead, on someone too. A click chooses it, and then a drag moves it level and the dot over it raises it, with the arrows, Page Up and Page Down to nudge it.
- **Someone who's taken out** leaves what burned on them where they were as it began, and it's said. Called something else, they keep it.

| To | For an effect | For the weather |
| --- | --- | --- |
| More or less | Up and Down: larger or smaller | Up and Down: how hard it falls, or the wind |
| How it goes on | 1 plays it once, 2 to the shot's end | 1 evenly from the key before, 3 all at once |
| Where | B in the middle of the view, H on someone | |
| Another | Y | |
| Time | `,` and `.`, `[` and `]` for the one beside it, Ctrl+D copies it to the playhead, Delete | The same |

`ShotEdits.Air.cs` has the edits, and `TimelineView.Air.cs` and `ShotOutside.Effects.cs` the page's part. A move of the mouse takes the page 1 to 3 ms with a debug build, and letting go 35 to 55.

**What it hasn't got:** the way a wind blows as a handle, which is a field; and whom a spell goes to is in its menu only.

#### Setting it from the view

The picture can be let go of and flown (`ShotFlight`), with the shot's own camera left as it is. A drag goes round what's looked at, Ctrl with it turns where the camera stands, a right-drag pans, the wheel goes nearer to what's under it, and with Ctrl it's the lens and with Shift the lean. By the keys, once V has given them to the picture: W, A, S, D, Q and E fly, I, J, K and L turn, Z and X are the lens, R and T the lean, and Shift is faster. A double-click on someone looks them in the eyes. C or Escape goes back to the shot's camera, as does playing, or going to another shot; going to another tick of the same shot keeps the view.

**F4, or Set the camera, sets it to what's seen at the playhead**: a new key, or a change to the one on that tick. The line under the picture says which it will be, and what it will say, before it's done. `ShotSight` works it out:

- **It's aimed at** whoever is in the middle of the view, by the rule cut-scene staging has (`StageShot.InMiddle`), or else at the spot. The list beside the button, or G, has it always be the spot, or one of the cast; Shift+F4 is the spot this once. Aiming at someone turns the camera a little to have their eyes in the middle, so where that isn't the view as it is, the edges of what will be seen are drawn over it.
- **A key says only what changes,** so that lens or lean set by other keys goes on through it. What it leaves out is as the keys about it have it, and the plan is checked against the shot's own rule (`ShotPlay.ViewAt`): the tick then shows the view to within a thousandth.
- **A new key in a stretch with no easing has none,** as the stretch would change its pace otherwise.

#### The shot from outside

The small picture is the place from outside (`ShotOutside`), with the cast where they are at the playhead, what the camera sees, the way it goes through its keys, and the keys as handles. F6, or a click on it, changes the two about. It's flown as the map is. A click picks a key, as the lane does; then a drag moves it level, the dot over it raises it, and the arrows, Page Up and Page Down nudge it, all in one step once they rest. Escape lets go. F4 with it large sets the camera to be where you're looking from, at the usual lens and upright.

- **Both look on one place** (one `World3D`), so there's one sky, and the second costs only its drawing. Flat things, as many trees are, can face only one camera in a frame, so where a place has any the small picture is drawn every fourth frame, with them turned to it.
- **A drag costs little.** A change to the camera or the cast is a new `ShotPlay` over the same stage (`With`). With a debug build each move of the mouse takes the page 0.5 to 1 ms in the hut, with up to 12 for the first, before anything's drawn. Letting go writes the record and takes 30 to 130 ms, as other edits here do.

**What it hasn't got:** the keys' aims aren't handles.

#### A move from Blender

A camera that goes by [a move made in Blender](cinematics.md#a-move-from-blender) has one bar on its lane, with the move's name and length, and a dotted line where it waits before it or rests after it. What of it the shot is over before is faint. From outside, the way it goes is drawn as the keys' is, with no handles.

- **Blender…**, beside the camera's buttons, writes the shot out, brings a move in or a newer one, and goes back to keys. A `.glb` with a camera dropped on the window with a timeline in front is for the shot it was written out of, or else the one at the playhead (`TimelineView.Move.cs`). With a move there already it asks whether it goes in its place or is another.
- **The file and the record change in one step** (`ShotEdits.Bring`), so undoing has the older move and where it began. A move draws nothing, so the page's models are kept over it.
- **The bar is dragged** to begin at another tick, before the shot's first too, and `,` and `.` nudge it. Something of it is always left to be seen. Delete goes back to keys (`BackToKeys`): those that were there, or five along the move where they don't say where the camera is and what it looks at.
- **What's for keys says why it does nothing**: F4, 1, 2, 3 and Ctrl+D. `[` and `]` go to the bar. The picture can still be flown, to look about.

### A composed shot's cast

Under the camera's lane is a row for each of the cast, of the same shot. One row is open, of whoever's chosen or was last: their marks, what they do, and what they hold, one under another. The rest are folded to a line. No more than five rows are in sight, or fewer in a low window, down to the open one, so the lanes under them stay where they are. The wheel over the names goes through the rest, and choosing someone brings their row.

- **A mark** is a key of their path: a diamond, a square where they're there at once, and a ring for one that only turns them. A line between two is a walk, a double one a run, and amber where its time suits neither.
- **A cue's bar** is as long as the animation plays. What goes on past that, held or over and over, is fainter. It's cut off at the next cue, with an amber end if that cuts it short, has an amber foot where it goes on over a walk, and is red where they've no such animation. Choosing one says which.
- **A cue that [carries them](cinematics.md#carried-by-an-animation)** has a green line along its top for as long as it does, and before its name an arrow, to the left where it takes them back. A walk that it breaks off or holds up is drawn only where they walk, and a mark that it keeps them from is amber, as is the end of its bar.
- **Someone who isn't in the editor's own party** has a faint row that says so.

`ShotCast` is the rows, and needs no stage. `ShotEdits` has each edit, through the same step and the same asking as the camera's. What's on a row is picked, dragged, nudged and copied by the camera's gestures and keys, among its own list's ticks; `[` and `]` go along the row.

| To | Do |
| --- | --- |
| Put in | **+ Someone** (Shift+Insert): an entity, or a place in the party. **+ Thing** (Ctrl+Insert): an actor or a scene. They're set down on the ground in the middle of the view, facing it, beside whoever stands there |
| Choose | A click on them in either view, their row, or its name; N for the next. With Shift another goes with them, and Ctrl+A has everyone |
| Send | **Send there** (B): they set off at the playhead for the middle of the view, at their own walk. Ctrl+B has them there by the playhead instead |
| Put | **Put there** (Shift+B): there at once |
| Turn | U and O, by 15°, or 1° with Shift, at the mark that's chosen or else from the playhead on |
| Have do | **Do…** (Y), then 1, 2 or 3 for once, over and over, or staying as it ends |
| Have it carry them, or not | 4 on a cue. What its animation does by itself needs no saying |
| Have hold | **Hold…** (H): any item with a model, or None to put it away |
| Time a walk | **Walk it** (4) or **Run it** (5) |
| Call | F2: the name the shot has for them, over their fields |
| Take out | Delete |

- **A name** is made of what they're called, with a number where it's taken. The camera's aims at them follow it to another, given here or in the fields. In a record that isn't the mod's it's in the mod's namespace, and whoever another plugin put there keeps theirs, as other mods' changes go by it. Taking out someone the camera's aimed at has it look at where they were, and says so.

#### Sending them somewhere

The line under the picture says what B and Shift+B would do before they're pressed, and a ring shows where. `ShotGo` works it out:

- **The spot** is the ground where the view looks. At a wall it's the floor before it. A scene by itself has no ground, so there it's level with them.
- **What they were doing till then stays.** Someone standing gets a mark at the playhead, to set off from. Someone on the way turns off where they've got to, and where they were going goes, with any mark they'd have come to before they're there.
- **Someone who's being carried** sets off once that's over, and the line says when. They go from where it leaves them: the mark they set off from is put in the place they were carried from, which only has them stay, so that a step made longer or taken out later leaves the walk whole. They can't be had there by a tick that comes sooner, which it says.
- **On the first picture** putting them there is where they are from the start.
- **What flies or is a thing** stays as high over the ground as it was, and goes 2 a second.
- **Several** go as they stand to each other, each at their own walk, so they get there one after another.

**A walk's time** is its two marks', as they may be dragged anywhere. Where that has them go slower than their walk, faster than their run, or between (`ShotWalk`, by 0.72 to 1.4 of either), it's said with how long each would take. Walk it and Run it set that, and what they do after it comes as much sooner or later.

#### Moving them from outside

Whoever's chosen has their marks there as handles, with the way between them. The one that's picked, or that has them where they are at the playhead, is dragged over the ground as on the map (`MapDrag`), its dot turns it, by fifteens with Ctrl, and for what flies or is a thing the dot over it raises it. The arrows nudge it, and Page Up and Page Down raise it or take someone on foot to the next floor.

What goes with it (`ShotCast.MovedWith`): the marks beside it in the same place, as someone who waits there is there by two, and the same of anyone chosen with them, by where they are then. So a group keeps its shape.

The way something carries them is dashed, with an arrow at its end and a ring where it leaves them. A mark that only has them stay is where they stand by then, not where it says, and dragging it moves the place they were carried from by as much (`ShotCastHandle.Off`).

#### What they do

Do… lists what that one's actor has an animation for, by what it's for (`ShotCues`), and for a scene its animations. As the list comes to one it's played in the picture, from in front of them where the view doesn't show them well, and leaving the list leaves the shot as it was. What takes them somewhere says how far, "goes 0.54 back", and they're seen to go. A mod's own come first, by the names of their requests. Falling comes held. *Stand again* ends what goes on, which walking doesn't: whoever's sent off while a cue goes on glides.

#### What a drag costs

Whoever is changed is made again and nobody else, over the same stage, and drawn by the model they had. With a debug build a move of the mouse takes the page 2 ms early in a shot and 3.5 ms 500 ticks in, as they're played from the start to the playhead; it's the same for a cast of one and of eight. Someone who's carried is played to their last mark for their row as well. The first move of a drag takes 10 to 16. Eight moved together 500 ticks in take 18 ms. Letting go takes 35 to 125 ms.

**What it hasn't got:** marks, cues or items of several at once on the rows, only sending, putting, turning and moving; scale and flying, which are in the fields; and offering what a companion who isn't in the party can do.

## Placing on the map

A map set, a chunk or a map object opens on its **Preview** as the map (`MapPage`, `MapSetView`). Npcs and encounters stand on it where the game first has them, as their own models, idling or in their [pose](wanderers.md#a-pose) and facing as they appear, and where a new game starts is marked. Anything there is picked by a click on the thing itself or its marker, and what's picked is moved by hand, with more put in beside it.

**Looking round never changes anything.** A drag that starts anywhere but on what's picked already turns the view, as a right-drag pans it, the wheel zooms and W, A, S, D, Q and E fly. So moving something takes two acts, picking and then dragging it, and the mouse has to go 6 pixels before either a drag or a turn begins. What isn't the mod's takes a third: M, or **Move it**, after which it's the mod's to move until something else is picked, or for good once the mod has moved it. What's picked is ringed in green where it can be moved, amber where it can't yet, and red where it stands on nothing. Rings show [how far it reaches](#how-far-things-reach). Nothing is written until the mouse is let go, and Escape before that puts it back.

| To | Do |
| --- | --- |
| Pick | Click it; Shift or Ctrl with a click adds another, or lets go of one. Escape, or a click on nothing, lets go of all |
| Move | Drag it. It follows the ground under the mouse. The arrow keys move it 0.1 by the map's axes, 1 with Shift |
| Lift | Drag the dot over it, or hold Z as it's dragged; Page Up and Page Down. F sets it down. Shift with Page Up or Page Down goes to the floor above or below |
| Turn | Drag the dot on its ring, by fifteens with Ctrl; `,` and `.` turn it 15°, 1° with Shift. An npc or an encounter gets a [`facing`](wanderers.md#a-way-to-face) by it, turned from the way they appear with none; clearing the field, or **Put back** for the base game's, takes it away |
| Change how far it reaches | Drag the dot on its ring; by whole numbers with Ctrl, and otherwise by tenths ([how far things reach](#how-far-things-reach)) |
| Change how big an [opening](plugins.md#openings) is | Drag the dot on a side of its box, or on its top; by whole numbers with Ctrl, and otherwise by tenths. The side across from it stays where it is, and so does its foot |
| Say where a new game starts | Right-click the ground, **Have a new game start here**. **Put back where a new game starts** is there once the mod has moved it |
| Type | X, height, Z and turn, over its fields. Only a number that's been typed over is taken |
| Put in | Right-click the ground, or **Add…** and click where; or drop an entity, item, loot table, scene, actor, sound, flag or script on the map, from the list or by its tab; or **Place them** on an entity's page |
| Lay out a round | **Where they go next…** in the menu on someone, or on a wander node, and a click on the ground: a node goes in there after that one, leading on to where it led, and is picked for the one after ([errands](wanderers.md#errands)). A node with an errand has a white middle |
| Copy | Ctrl+D puts another beside it; Ctrl+C and Ctrl+V put one where the mouse is, in any map |
| Take elsewhere | Ctrl+X and Ctrl+V: whatever the mod has that names it goes on naming it |
| Take out | Delete |
| Go | **Go to…** (Ctrl+G): a chunk, someone, a door, where a new game starts, another map set. C looks at what's picked, and Backspace goes back to where it was looked at from |

- **Dragging** (`MapDrag`, over `MapGround`, in `HBHT.Core.Movement`) is a function of where the mouse points, with no Godot in it. The thing stays on the floor it's on wherever the line from the eye goes through that, whatever is in front, as under a bridge or in a room below another. Where the line doesn't, it goes to the floor that's seen, as from a bridge down to the river. It goes over holes, and is held where there's a wall, no ground or no chunk, which the line under the map says. The rest of what's picked goes as far, each on its own floor. What was over its floor stays as far over it, but for people, whom the game sets down whatever height they have.
- **Solid models are ground too** ([solid models](plugins.md#solid-models)). `MapGround` has the scene objects that block the way and are there with no flags set, as it has the chunk's gates shut, so something can be placed on a roof or a platform. One that comes with a flag isn't ground. What's dragged is left out of the ground for the drag, so a hut doesn't climb onto itself, and someone who's dragged with the platform they stand on stays on it. The ground inside a solid model with less than 2.5 of room, as under a crate, isn't where a drag goes: the top is. After an edit only the chunks whose solid models changed, or whose models' files did, have those taken again (`MapGround.Follow`), and whoever stands near is set down again.
- **The Collision switch** colours the chunks' collision by surface or role (`CollisionLayer`), with solid models in purple, their `shape` where they have one. A face blocks from its front only, so its back is nearly black there. It has every object with `blocks`, whatever its flags, unless **Flags** hides the object. `mod picture … --collision` draws the same. The chunks' own is drawn with the [openings](plugins.md#openings) cut out of it, but for those that **Flags** hides, and a picked opening has its box drawn. The walls they hide are cut out of the scenery too, by the same switch.
- **What goes together** (`MapEdits.With`). An npc's or an encounter's home node goes with them, and the nodes it leads to, where no one else uses them; a container's look goes with it. They're placed, moved, copied and taken out as one.
- **Each is made whole** (`MapEdits`, in `HBHT.Plugins.Forms`), as one step: an npc with a home node, an encounter with a flag for having been beaten, a container with its look and the flag that it's been opened, a door with the point it leads to. A container looks as the base game's most usual one of its kind does, and a scene is drawn as the base game draws the same. A mod's own scene is placed with `blocks` on if it has an opaque face; the base game's models and actors are placed without. What something can't do without is asked for: an npc's conversation, unless they have one, a tripwire's flag. Herbs, spices and gems are gathered rather than opened, so they have the base game's form: a `used` flag, which gathering sets, with the same flag inverted as `visible` on them and their look.
- **A copy is one of its own.** The flags a container, an encounter, an npc or a door sets as it's used up (`MapEdits.UsedUpBy`) are new ones for the copy, wherever what's pasted names them, or taking either would take both. A flag that only something else sets, as a quest that unlocks a door does, stays the same one, and so does an npc's having been talked to or beaten where their own conversation asks, unless they're gone by it, as the copy has that conversation too. A home node's copy leads only to nodes copied with it, or back to itself. Several pasted by an edge each go in the chunk they're over, with what they're tied to, and where one would be in no chunk nothing is pasted.
- **Taking out** takes the mod's flags that nothing else in its records or its Lua names, and the step says so.
- **Chunks are the editor's business.** One of the mod's that's dragged over the edge becomes the next chunk's, which changes its ID, and everything the mod has that names it follows in the same step, its Lua too. A save or another mod that names it by the old ID won't find it, which is said, as it is of a reference point with a `mark`: a cut-scene looks for that only in the chunk it's staged in. What the game looks for in the object's own chunk (a home node, a link, a camera's point) has to go along, so something whose home others use stops at the edge, and says to pick both. The base game's and other mods' stay in their chunk.
- **A base object that's moved across the map loses its `cells`** ([maps](../formats/maps.md#the-grid-in-the-base-plugin)), which are those about where it was: without them it's found by its own place. One that's only lifted or turned keeps them, and its X and Z as fine as they were. **Put back** gives it everything it had.
- **Is it any good there?** The panel says at once whether it's on the ground, over it or under it, whether the game sets someone down elsewhere, and whether they make for a home that's some way off, as one moved without a home that others use does. Behind that, on another thread (`MapCheck`), `Footing` says whether a body stays there and whether the player can walk to it from where a new game starts, or where a door comes out, or failing those, from beside someone the game has near. It takes a second or two, and longer to find there's no way.
- **A container that's there by a flag** needs its look to be too. Where they differ, the panel offers to have the look come and go with it.

`MapSetView` is in parts: the chunks, markers and switches in `MapSetView.cs`, then `.People`, `.Picking`, `.Moving`, `.Reaching` (the rings' dots), `.Sizing` (an opening's), `.Place` (the numbers), `.Adding`, `.Menu` (copies and taking out) and `.Going`. While something's held only what's drawn moves (`_live`); letting go makes one `MapEdits.Move`. An edit that comes from outside meanwhile goes under it, and the drag goes on. After an edit only the objects that differ are built again (`Rebuild`), so nothing flickers.

How long it takes, with a debug build: a move of the mouse 2 ms, with the whole Overworld loaded too; letting go in I08 100 to 200 ms, most of it the edit. People have models within 160 of the camera and move within 70 (`ModelsWithin`, `MovesWithin`), made a few a frame, so I08 and its neighbours run at over 600 frames a second and the whole Overworld, 647 people in it, at over 500.

### How big an opening is

An opening that's picked has a dot in the middle of each side of its box and one on its top (`MapEdits.SideOf`, `Sized`, `SetSize`). A side follows the mouse along the way it faces, however the box is turned: to the place on that line nearest to where the mouse points (`MapEdits.Along`), and not at all where the line's seen end on. No way across it can be made less than 0.5. The walls are cut again as the mouse is let go. A dot that would be on another handle, as the view has it, isn't there; turning the view brings it back. **Put back** gives another mod's opening its size back too.

Which handles there's room for goes by where the camera sees them, so they're drawn again when that changes and not only when the camera moves: for a few frames after a page is laid out, Godot's camera goes by the size its view had before (`MapSetView.Looks`).

### How far things reach

What's picked has a ring about it for how far it reaches, and a dot on the ring to drag (`MapEdits.ReachOf`, `SetReach`). The dot is to the right as it's seen, or another side where that's out of sight or on another handle, and there's none where the whole ring is out of sight or too small on the screen to take hold of. The line under the map says what the distance is of. The same rules hold as for moving: the base game's take M first, nothing is written until the mouse is let go, and **Put back** gives back how far it reached.

| What | Its ring | The field |
| --- | --- | --- |
| An encounter that hunts | Red, on the ground: how far from where it stands it goes after the player | `radius` |
| A wander node, or someone whose nodes they are | Broken, on the ground: how far they go from the node, `scatter` and `wanderRadius` together | `scatter`, so the least is the `wanderRadius`, which is how near they come to where they're bound |
| A container | A ball: how near the player's sphere has to come | `reach`, as its `radius` isn't what A goes by |
| A door, script object, tripwire, camera, light, sound or save point | A ball | `radius` |

- **Reaching further clears `cells`.** The game looks for one of the base game's containers, doors, lights and so on only from the grid cells that list it, which are those about how far it reached, so a greater `radius` alone does nothing past them. Reaching less far keeps them. A `radius`, a `reach` or a `position` typed in the fields or set by command clears them too, in the same step (`MapEdits.FollowCells`), and setting the field back brings them back. A file written by hand that leaves them gets a note among the problems (`ModNotes`). Cells of its own that a mod gives something are left alone, but for a drag that has it reach further.
- **No ring** for scenery, whose `radius` is how far off it's drawn, for a node that people only turn to, or for what's `unlisted`, which only a trigger triangle sets off, whatever its `radius` says.
- **A node that others go by too** has its dot only when the node itself is picked, as it's changed for all of them.

#### The ground they reach

What's picked colours the ground where standing has it reach the player, in its ring's colour: strongest at the edge, with a line there, and clear about the thing itself. It's for whatever A uses or walking sets off (containers, doors, tripwires, script objects and save points) and, in red, for how far an encounter hunts. Lights, sounds, cameras and wander nodes have only their ring. `ReachedGround` in the core works out which ground, and `ReachedGroundView` draws it, with each pixel's distance left to its shader. `mod picture` of a map object has it too.

- **It's measured as the game does**, to the middle of the player's sphere, 0.5 over the ground he stands on or as his map set has it, and further over a slope. So it isn't quite where the ball meets the ground: something high up reaches less ground than its ball does. A container's is wider than its ball by the player's radius, as A adds that (`MapObjectUse.UseRange`).
- **It's cut where the game stops looking**, with a line: at the edge of its chunk, as only the objects of the chunk the player's in are weighed, and at the edge of its `cells`. Of the base game's 1,922 such objects, 188 have some of their circle outside the cells that list them. While it's dragged elsewhere or to reach further the cells are left out, as letting go clears them.
- **Every floor within reach is coloured**, a cellar's and a bridge's alike. An encounter's goes by the distance across alone, so it's on floors at any height. Walls, and what's too steep to be a floor (`MapGround`), aren't.
- **Nothing coloured** under something picked, where nothing is in the way of seeing it, means that nowhere to stand is in reach.

**Where a new game starts** (`MapEdits.StartAt`) is the new game record's `chunk` and `position`, in any map set. The game puts the player on the highest floor there, so the marker is on that one, and a spot with a floor over it, as under a bridge, is refused. The base game's opening is a trigger's, so it still plays first, in I08, and leaves the player at the new place.

## Lua

A mod's Lua files are in the list with the records, as type `lua`, and open in tabs as they do. A file's page (`LuaPage`, `LuaView`) is its text, with what calls it over it, each a link to the op, and under it what's wrong, what's at the caret, and on F5 a way to try it. The base game's and other mods' open to read, with a button that makes a copy in the mod. **New Lua file…** is in File, the list's New makes one where Lua is listed, and [a “Call Lua”](#the-form) in a trigger's form or beside a conversation's line makes the function it's to call, with what it will be given in a comment over it.

**What's typed is the mod's by itself,** with nothing to apply, as any text is a file: after two seconds' pause, as the page is left, and before anything that goes by what the mod says. Each time is a step, *Change bounty.lua*. Ctrl+Z is the box's own for as long as it has typing to take back, a word or a line at a time, and where that goes back over what was made a step, the step is undone with it (`TypingSteps`), so that the box and the mod's history never say different things. Once the box has no more, or once anything else has been done since, it's the mod's last step, as everywhere. What isn't touched keeps its bytes, its ends of lines among them (`LuaEdits.Keeping`), as Godot's box has only one kind.

| Key | Does |
| --- | --- |
| Ctrl+Space | Asks what can be written here, which is also offered as letters are typed. Enter or Tab takes it |
| Enter | A new line as far in as it goes, with the `end` of what was opened under it. An `end`, `else` or `until` goes under what it closes |
| Ctrl+/ | Puts the lines in a comment, or takes them out |
| Ctrl+F, Ctrl+H, F3 | Finds, and puts something in its place. Ctrl+G, or a number after a colon, goes to a line |
| Ctrl+click, F12 | Opens the record an ID names, or goes to where a name is made |
| F2 | Renames the function at the caret |
| Alt+Up, Alt+Down, Ctrl+Shift+K | Moves lines, and takes them out |
| F5 | Tries it |

**What's offered** (`LuaWriter.At`) comes from what the host has (`LuaApi`, [Lua](lua.md#the-api)), so a new function is offered once it's described: the game's functions and the libraries', with a function's brackets, and its quotes where it takes a record; what the handler is given on the events it's hung on, and what each of those may be (`e.side == '…'`); the file's own names and the fields of its tables; and in quotes, records by name, of the types that the argument, the comparison or the rest of a table takes: "maren ask" writes `sample:flag/asked`. Nothing is offered in a comment, where something's being named, or in a text that's only a text, unless it's asked for. What's under the mouse or at the caret is said: a function with the argument that's being written, an ID's name, the comment over a name of the file's own.

**What's wrong** (`LuaCheck`) is marked and listed, with a button where it can be put right:

- **That it doesn't compile**, as the game's interpreter finds it, in a writer's words and where it's to be put right (`LuaSyntax`). Nothing more is said until it does.
- **What the host would refuse as it came to it:** a function there isn't in a table of the game's, the wrong number or kind of arguments, a number out of its range, an ID no plugin has or of another type, something asked for where the op can't run, and a record that the handler touches and the op doesn't list, which a button has it list. Where which record it is can't be seen, as with whoever the event's about (`character.hp(e.subject)`), it's said only if the op lists none of its type.
- **What can only come to nothing:** a name that nothing here makes, a field the handler is never given, and a comparison with something it never is.
- **A handler made with a colon**, `function M:onKill(e)`: the game hands it one thing, which is then `self`, and `e` is nil. A button makes it a dot, unless it uses `self`.
- **An op that calls a function the file lacks**, over the text, with a button to make it or to have the op call the one that was meant.

It says only what it's sure of, as a false alarm costs more than a mistake the trial finds. So a value that's worked out (`flag.set(e.args.flag)`), a table that's been handed on, a function that's made some other way than in sight (`M.onKill = pay(3)`, `M[name] = …`; `LuaSource.Has` says there is one, there isn't, or it can't be told, and none is made over what may be there), a text that isn't a whole ID and isn't handed over as one, a name that's only asked whether it's there, an ID in the namespace of a mod that isn't needed, and what's done by a handler that several ops call and that goes by which of them it is (`e.event`, `e.args`) all go unremarked. What a function is handed is followed through locals and tables that are never changed, and into the functions a handler calls. A text that's an ID nothing has is said wherever it is, if all that can be seen to be done with it is what's done with a whole ID (`LuaCheck.Ids.cs`): it's handed to what takes one, compared with one, or looked up by one. One that's joined to something, cut, searched for or shown isn't, nor one that goes where it can't be followed. Nothing is said of names in a file that names `_ENV`. What's new waits for a pause of 0.7 s, or 2.5 where it's at the caret or the file doesn't compile, so nothing's said of a word that's half typed; what's been put right goes at once.

**A menu's own Lua** ([menus](menus.md#a-menus-lua)) is told from a handler by a menu that names it (`MenuLuaUses`), and has its own few functions to call (`LuaKnown.Menus`; a handler's are `LuaKnown.Handlers`, over `LuaApi`). `menu.get('` and the rest offer the menu's names, and a name it hasn't got is a mistake (`LuaCheck.Menus.cs`), as are a function the menu doesn't say it has, and a file that's both a menu's and a handler's. There's no *Try it*: the menu's Preview runs it, and a link over the text goes there.

**Trying it** (`LuaTry`, over `Trial`, [Lua](lua.md#trying-a-handler)): which of the ops that call the file is to, what its event is about, filled in by what its trigger asks for, and what came of it. It runs on a copy of the [editor's game](#the-editors-game), whether or not the trigger would go off in that, which is said; *In the editor's game* has that go on from the copy. A double-click on what went wrong goes to its line.

**Names.** Renaming a file (**Rename…**, [as any record](#renaming)) or a function (F2 in the text) has every op that names it follow, in the same step. A new name that differs only by large and small letters is refused ([mod writer](mod-writer.md#the-authors-text)). Taking a file out says how many ops still call it.

**How it's put together.** `LuaSource` takes a file apart whatever state it's in, by a parser of its own (`LuaParser`) that goes past what isn't there yet: the interpreter's syntax tree has nothing to give for a file that doesn't compile, which is how one is while it's written, and gives places by line and column alone. Whether it compiles is still only the interpreter's to say. `LuaApi`, `LuaCheck` and `LuaWriter` are in `HBHT.Core.Lua` beside the host they describe, and none of it has Godot in it, so the command line and the tests use the same. In the editor, `LuaBox` is Godot's `CodeEdit` with those words, `LuaColours` its highlighting by the same tokens, and `LuaView` the page. A file of 40 lines is checked in under a millisecond, and a step of typing takes 25 ms with a debug build, as the game is made again over it.

## The mod's own page

`ModView`, over `ModDetails`: the mod's name, version, author and description to type, and the mods installed to tick as those it needs, the base game always among them. Each change is a step that undoes (`ModProject.SetManifest`). A mod that needs this one can't be ticked. What the mod says of one that's unticked stays, and is a problem each for as long as it does: the panel says how many of its records, and leads to the problems.

Where a link names a record of a mod that's installed and isn't needed, the problem at the field offers to have the mod need it, and so does the page of such a record (`ModDetails.Lacking`).

## Working on a mod

- **File** has New mod, Open mod, Save (Ctrl+S), Close mod and [Package the mod](mods.md#packages). A new mod's ID is made from its name until the author types one, and it isn't on disk until it's saved. Beside the menus are the mod's name, whether it has unsaved changes, how many records it changes and what's known of its problems. Opening another mod, closing it or quitting asks about unsaved changes, about JSON typed and not applied, and about what's typed in a field and was refused.
- **Edit** has Undo (Ctrl+Z) and Redo (Ctrl+Y or Ctrl+Shift+Z), which say what they'd undo, New record, copying the open one, [renaming](#renaming) it (F2), and taking out the open record, or the mod's changes to it. Undoing goes to the tab that has what it changed, in whichever window, or opens one, unless some of it is in sight; where the step changed one of a chunk's map objects, that's what opens.
- **Every window has the keys.** A key pressed in a torn-off window goes to the main one's menus (`ModBar.Press`), and a question comes up over the window in use (`Workspace.WindowInUse`).
- **After an edit, everything stays where it was:** the records, the history, the list, the pages, what's unfolded and scrolled, a graph's place and a map's camera. A panel over the editor's game is made again, as the game is. A script that's being played goes on.
- **Fields** is [the form](#the-form), the way to change anything.
- **JSON** (`JsonPanel`) is the open record whole, as the mod sees it, or a map object as its chunk has it. Apply (Ctrl+Enter) makes the record that, as one step. A refusal says why, and what's typed stays, record by record, until it's applied or put back, whether its tab is open or not. Comments are refused, as a patch has nowhere to keep them. It's the power user's way in, beside the form.
- **Files changed outside** are read as they change (`MainView.Disk.cs`), whatever window is in front: by a text editor, git, or [the command line](#the-command-line-for-mods) with someone else at it. What's read at once is one step, named for what it came to (*Files changed outside: Maren, 2 flags*), shown as any edit is, and undone as any is: the mod then has unsaved changes, as the files say otherwise. `ModWatch` looks at the folder a few times a second and says when files have changed and come to rest, waiting a moment for one that's half written. A folder that goes, as while it's renamed, takes nothing with it.
  - Where a file has unsaved changes here too, a button along the bottom says so, and the question comes as it's pressed, at a save, or, once for each file, as the window comes back to the front, so never over typing. Taking the other ones is a step, which undone brings the author's back.

### Renaming

**Rename…** (F2, in the Edit menu, on a tab's right-click menu and on the list's) gives one of the mod's own another ID: a record, an asset, a map object or a Lua file. The question (`ModDialogs.RenameRecord`) shows the part of the ID that stays and has the rest to type, as a name or a whole ID. Under it is why it can't be that, as it's typed, or what it comes to where that's spelt otherwise, then what's renamed with it, how much in the mod names it and will be changed, and what's left behind. The last two are looked for on another thread, once. [The mod writer](mod-writer.md#renaming) has the rules.

- **Whatever has it open goes on with it**, and through undo and redo: the tabs, back and forward, the list, what's typed and not applied, a form's folded parts, a map's view, and the spot a cut-scene is tried at (`Workspace.Follow`, by `SessionChange.Renamed`). A script's page starts at its beginning again.
- **The editor's own game** keeps what it had under the new ID, such as a flag that's set (`SaveFile.Renamed`). The player's saves aren't touched.
- F2 is a page's own first: in Lua it renames the function at the caret, on a conversation's card it writes the line, and on a cinematic's timeline it writes the caption or names someone in the cast.
- An object that goes into another chunk also has another ID, and is followed by the map it's moved on (`MapSetView.NowCalled`).

### Bringing in pictures, models and sounds

Dropping files on the window brings them in (`MainView.BringIn.cs`, over `BringIn` in the plugin library), as does Edit, *Bring in pictures, sounds, models, animations and fonts…* (Ctrl+Shift+I): each is copied into the mod and named for its file, all as one step, and the first is opened. With a picture, a model or a sound open that the file could be, dropping asks whether it goes in that one's place; *Put a file in this one's place…* does so without asking. A model that began as one of the game's, written out to be animated, is brought in as [an animation](../formats/animation.md#a-mods-animations), and asks which if there are several. A camera with nothing to draw, or a shot that was written out, is [a camera's move](#a-move-from-blender). A model that moves is brought in with its animations and [an actor](../formats/animation.md#a-mods-actors), whose page is what's opened: it plays each and drives them by request. With that page open, dropping the model's file again asks whether it goes in its place. With one of the game's actors open, or someone who has one, dropping a model that moves asks whether it's [to be in their place](../formats/actors.md#one-in-place-of-another), and *Put a file in this one's place…* does it (`BringIn.TakeInPlace`). *Write this model out to animate…*, in the same menu, writes it from an actor, a scene or someone with a body, with or without a mod open. An animation's own page plays it on the model it was made for. A new picture is an image, or a texture if it's dropped on a texture and brought in as a new one. The Changes panel lists assets with the records, and *Remove*, or *Take out the file*, takes one out.

### A menu's page

A menu's Preview (`MenuPage`) shows it as the game draws it, by the same `MenuRun` and `MenuView`, with its elements and their fields beside it, or below where the page is narrow.

- **What's in it is made up** by the menu's kind ([menus](menus.md#seen-in-the-editor)): the author picks a short line, a line with choices, the most choices and so on. A real conversation is on [its script's page](#conversations). *Fade out and in* plays the menu's fades. The pause menu opens, slides and closes over and over, by the game's own ticks, and a part by itself runs its tracks from end to end; *Hold still* with *Tick* stops either at one. In trek's HUD the time goes by and the camera goes round, unless *Hold still* is on, and another situation comes as it would in the game, with what glides on its way; a picture of one (`FillWindow`) is held still, with all of it there. *Controller*, on a menu with [buttons in its text](menus.md#buttons-in-a-text), shows a controller's in place of the keyboard's. The screen's filter, shape and [menu style](menus.md#styles) are `UiScreenOptions`, as on a script's page and a window's: there they're the styles that the options list, and here the menu's own and those that change a look of its (`MenuStyles.ToSee`).
- **The elements** are listed by what they're in, as they're drawn. One that isn't there in what's shown says *hidden*, one whose `parent` isn't in the menu says *in nothing*, and one with a problem is red. Picking one, there or by a click on the preview, outlines it, shows its fields alone, and says its place and size in the menus' pixels. A click takes what's in front, and another in the same place what's behind it (`MenuPicker`). The pointer moves the cursor over a list's rows and the wheel turns a list that scrolls, as they do in the game. A click only picks, and where the element asks for something, the line under the bar says what a click on it does in the game.
- **It changes as a field does,** as every edit makes the menu's plan again. `MenuRecord.WhatReads` reads it without the fields that can't be read, so a menu with a mistake still shows the rest. The mistake is under the field and in Problems, as any is.
- **Elements are added, taken out and moved** by the form, as a map's entries are: *+ Element* asks for a name and goes to its fields, and its *Parent* says what it's in, which to begin with is what the menu shows in its first style. Dragging does as much ([below](#editing-a-menu-by-sight)). A new menu begins with something plain of its kind (`MenuBeginnings`), or as a copy of another menu. The plain ones are in `screen`, an element as large as the screen, shown in the game's Original style. A part's are on no screen, and it's in no style, so it's the same in all of them. A style that's added to a menu starts as tall as its own lines with the root the others have (`MenuEdits`), so nothing that's made there is in no style.
- **Have the game use it** is there while the game record names another menu for this one's kind, and puts this one there. A part and a menu of a mod's own have none. **Make a copy to change**, on a menu that isn't the mod's, makes one that is and has the game use it, in one step (`MenuEdits.MakeOwn`).
- **Use it** has clicks press what's on the menu rather than pick it, as in the game. There's no game there, so what it'd be asked for is said over the preview instead: the command, the row, and what its ops would do (`MenuMadeUp.WordsOf`).
- **Values** opens a list of what the preview shows that can be otherwise (`MenuValues`): the menu's values, and the flags and the player's switches that it or its Lua names. It's only for a look, and stays with the page through edits until another menu is shown.
- **Its Lua runs** there as in the game ([menus](menus.md#a-menus-lua)), and what it prints, asks for or stops at is said over the preview. **Its Lua** opens the file, and **+ Lua** gives a menu one, with its functions begun and a first value for it to set (`MenuLuaUses.Begin`). Handling a menu by sight goes by what its Lua has set.
- **Open it in the game**, on [a menu of a mod's own](menus.md#a-menu-of-a-mods-own), starts the game as [Play](#trying-it-in-the-game) does, with the menu up.
- **Show it alongside** names a HUD in the game record's `alongside`, which keeps the game's own ([menus](menus.md#more-than-one-hud)).
- **A look's Preview** is a menu that uses it, by itself or by a style that has it in another's place, in the first style and situation that have it in sight, with a list of those menus where there are several, and the look's own fields beside it. One that no menu uses is shown on what it has something for of a plain box, a portrait, a line and a list (`MenuSituations.PlainOf`).
- **A menu style's Preview** is a menu it does something to, or where there's none, one the game uses, in that style, with a line that says how tall it is, which element is its root or which style answers instead, and which looks give way (`MenuStyles.WordsOn`).

An edit to a menu of eight elements takes 25 to 45 ms in a debug build with its preview up, 2 to 5 of them the preview's.

### Editing a menu by sight

What's picked on a menu's Preview has handles. What each gesture makes of the record is `MenuSight`'s, in the core, and tested there over random menus: it goes by the fields the element has, lays the menu out again and measures what came of it. `MenuDrag` is one gesture from where it's taken hold of, `MenuHandles` the handles and the mouse, and `MenuPage.Sight.cs` what's under the preview. Until it's let go of, the preview shows the menu as it would be (`MenuRun.Reshape`) and the record is as it was. Letting go is one edit, of the fields that differ and no others (`MenuTouch`), so a patch stays small, and is gone once everything's back where the base has it.

- **Moving** writes `x` and `y`, whatever point the element is placed by. One whose place goes by stops has all of them moved as far; *Only here* moves the one it's at. The arrows move it by a unit, or ten with Shift, and are one step from the first press to the last release.
- **Sizing** drags a side or a corner, with the one across from it staying. A share stays a share, in as few digits as give that size. A size that goes by stops has the stop it's at changed. In a stack, only the sides that move as it grows have handles.
- **What can't be dragged** has hollow handles: what's as large as what's in it, what fills its room, and what goes by a number of the game's. Trying says why, and a button under the preview makes the change that lets it, such as *Give it a width*, which moves nothing. A field with a `bind` is never made a number by a drag.
- **Snapping** brings what's dragged to the edges and middles of what it's in and what's beside it, with a line drawn there. *Snap* or S turns it off, and Alt does while it's held.
- **Space** changes the handles to those of the element's padding (green), margin (orange) and gap (purple), which are shaded on it either way.
- **Place from** and **by its** pick `at` and `pivot` from nine points, and `x` and `y` are worked out so that it stays where it is. On a stack, *Line up at* picks its `align`.
- **In a stack**, dragging an element or an arrow gives it another turn. *Off its place* moves it by its `x` and `y`, and *Take it out of …* puts it in what the stack is in, where it was.
- **What moves** is held still from the press to the letting go: a tab going to the next, a glide, a `change`. What was on its way is there at once, and it goes on from the same tick after. A `shift` or an `orbit` has it drawn as far from its place as before, and it's the place that's dragged.
- **In a list that scrolls**, the row that's held stays where it is on the screen, however tall it's made, and the list is still there once it's let go of (`MenuScrolled`, which one run of a menu hands to the next). Lines are drawn and a turn in a stack is found by where things are seen (`MenuPlace.Carried`).
- **What's in a part's slot** goes by the slot: a stack there has it take its turn, and a size that's a share needs the slot to have one (`MenuParts.RoomOf`).
- **What's in a part itself** is another menu's. A click picks the element that holds the part, and another click what's in that, as `card.title`. It can't be changed there: the line under the preview says whose it is, and *Open its menu* goes to it in the part's own page.
- **What's on a screen of the game's**, as in the pause menu's tabs, the title and the short pause, is another menu's too: the one the game uses there, over values made up for it (`MenuSituations.On`), such as a shop's where the pause menu is shown for one. It's picked and opened as what's in a part is, as `system.items`. The World tab and the journal are blank paper.
- **In the list**, an element is dragged into another or between two. What that does to its place is said under the preview before it's let go of (`MenuSight.Put`): it stays where it is on the screen, or in a stack takes its turn. Its `order` changes, and others' only where there's no room between.
- **Whole elements** (`MenuPieces`, under *More*) go with what's in them: duplicate (Ctrl+D), copy and paste, between menus too (Ctrl+C, Ctrl+V), take out (Delete) and rename (F2), which all that names it follows: a `parent` and a `root`, a side of a `clip` that goes by its scene, a transition that moves its part's track, and the same in the mod's other menus that hold this one (`MenuEdits.Rename`). The menu's Lua and its commands' ops keep the old name, which may be something else's there, and it says where that still is, by the line (`MenuLuaUses.StillSaying`). `hbht-cli mod rename <menu> elements.box frame` does the same. Pasted in a menu of another height, its lengths are as many times larger, among them those a part is told. A 3D scene's aren't, as they're as large in any menu. A part keeps its one slot, so a copy of it isn't another. An element that another plugin made can't be renamed, and what a style shows can't be taken out.
- **Looking closer** is the wheel, but over a list with more rows than are in sight, which it turns, and there it's the wheel with Ctrl. It's also + and −, or C for what's picked. The middle or right button drags the menu about, and Ctrl+0 is all of it. Once a unit is 12 pixels large each has a line, and the unit under the pointer is beside the buttons. A native menu is drawn for what's in sight, as sharp as ever (`UiScreen.Placed`).

In a menu of 256 elements, the most there can be, a step of a drag took 11 ms at most in a debug build, at 240, 360, 480 and 1,080 units. Lines to snap to go by where things are laid out in what they're in, without what an `orbit` or a `shift` of their own adds.

### A sound

A sequence's Preview is a page to hear it on (`SoundPage`), a mod's own or the game's: its length, its shape (`SoundCanvas`, worked out on another thread), and it played as the game plays it, at the options' first volumes, through a `GameAudio` of the page's own. Space or the button plays and holds it, a click along it goes there, and *Loop* has it go round. *Hear the join* plays the last two seconds before it goes round and on past it, with one press. A mod's own ([audio](audio.md#a-mods-own-sounds)) is made louder or softer there by a tenth, and *Loop from here*, *Loop to here* and *Loop all of it* set its loop from where the line is (`SoundEdits`), each a step. A song of notes, some of them so high that the original plays them low, has a tick there to play them as they're written ([audio](audio.md#music-from-a-tracker)). It stops as its page is left. A mod's sounds and music are by name at the head of the timeline's list, as they are in every field that takes a sound.

## The editor's game

The editor holds one game, the core's `GameState` ([saves](saves.md)), which flag pages show and set, scripts play against and change, and the party's pages show or try things on. An edit to the mod saves it and loads it over the plugins as they are now (`EditorGame.Over`), so its flags, party and place go on. `EditorGame` is the same object over each edit (`GoOnAs`), so a page may hold it, but not what it took from its `Game`. What it can't keep, such as a flag that's gone, it says along the bottom of the window, and undoing doesn't bring that back. A new game nothing has happened in starts again instead, so an edit to what a new game is made of shows. Its sky, over the chunk it stands in at its time of day (`EditorGame.Sky`), lights the previews' lit meshes as trek's sky lights the runtime's ([rendering](rendering.md#the-n64-material)). A flag page's buttons change it:

- **Load checkpoint…** reads an ares state (see the [reference rig](../reference-rig.md)) as a save made from it loads (`CheckpointSave`), and says whether the core's network reproduces the console's derived flags, marking any the console has otherwise (such as the new journal entry flag, which loading clears). A state without a party gives a new game's party with the checkpoint's flags.
- **Load save…** loads a save from the data folder's `saves` and lists anything it couldn't use.
- **Save game…** saves the game as the editor has it, where the save or checkpoint it came from stood, so the runtime can start from it (`--save`).
- **New game** goes back to a new game's.

## Trying it in the game

**Play** (Ctrl+F5) starts the game in a window of its own with the mod as it is now, saved or not, from where the editor's game stands. **Play here**, on a map's right-click menu or P with the map in use, starts it from the ground at the mouse, with the player facing the way the map is looked at, and **Play again from the last spot** (Ctrl+Shift+F5) goes back there from wherever the author is. F5 alone is a page's own, to try just what's on it, as [a conversation](#conversations) is. Playing again closes the last game. It takes about four seconds in development and three in a package, nearly all of it the game starting.

- **What's played** is the session's: the base game, what the mod needs and the mod. What else is installed isn't in it. With no mod open it's everything installed. What's being typed is taken first, and what was refused or typed as JSON and not applied is said to be left out.
- **The story is the editor's game's:** its flags, party, items and time of day, and the doors and floors they open. A flag set on its page, or a save loaded there, is how to try what comes after. The editor's game stays as it was, whatever happens in the one that's played.
- **The player is set down as trek does it** (`Footing`, over the game's own flags). Beside a wall or on a slope he may come to rest a little way off. Where he'd slide or be pushed further than 3, or there's no ground, that's said instead.
- **Cut-scenes don't start at every try.** A new game's opening is passed over as if it had been seen, and so is any cut-scene of the base game's that would start at once where he stands, as Edur's does beside the sample's Maren: their flags are set, and what their scripts do is done, with the first of their choices. Which were is said. One the mod has made or changed plays, as it's likely what's being tried, and so does whatever he walks into after. **Play a new game, with its opening** is for an author of that: it starts as the title's New Game does.
- **With a problem in the mods it doesn't start,** as the game would refuse them: Problems opens instead.
- **The game** (`PlayView`, F10) is what it has said: a Lua handler's mistake, a script that can't go on, a sound that's missing, once each. It opens by itself at the first, and a double-click on one that names a record goes to it.
- **Nothing is left behind,** and nothing of the player's is written to ([a play test](runtime.md#a-play-test)). Closing the editor, or opening another mod, closes the game. What's saved or set in it goes as it's closed.

`MainView.Play.cs` has the commands. `PlaytestStart`, `PlaytestFolder` and `PlaytestRun` (`HBHT.Core/Playtest`) do the rest without Godot, for `hbht-cli mod play` as well.

## Plugins

It loads the plugins in the runtime's [load order](plugins.md), past any mistakes in the mods ([when a mod is broken](plugins.md#when-a-mod-is-broken)), from the data folder ([runtime](runtime.md#the-data-folder)) or wherever `--data` or **Plugins folder…** points. The list is `PluginCatalog`'s.

- **A mod's mistake costs no more than it must.** Where a new game can't start over the mods (a record that reads but names a flag no plugin has, say), the editor's game plays over those without problems, else the base game alone, and the line along the bottom says so (`EditorGame.Over`); its characters' rules and items are that game's. A page that throws says why in its place, with the others beside it as ever, and an atlas that can't be built is left empty.
- **Links.** A link to a record no plugin has, such as a flag, opens a page showing what names it.
- **Previews run the runtime's and the core's own code** (`PanelPage` picks the panel), against the editor's game where rules come in. A script's **Play** runs it with `GameState.RunScript`, so it draws from the game's random streams as the runtime's do, and what it does changes the editor's game. Items, shops, loot and recipes are tried on a copy of the party (`GameState.CopyParty`), so trying things leaves the game alone, but a shop opens its window on the editor's game, so the barterer pays its Stamina. The party windows' panels (`MenuWindowPanel`) take `--press`'s names for the window they preview and press them as the pause menu does. A map set or chunk (`MapSetView`) is drawn with the runtime's `ChunkScenery`, and its **Flags** switch leaves out what the editor's game's flags leave out, with containers' looks as the runtime loads them (`MapObjectPresence`, `LoadedMap.Looks`).
- **A map object's fields** are its chunk's `objects[<key>]`, so a mod that patched one object shows on that object alone, and one that added it is the only one there.
- **Atlas** (`AtlasView`, over `QuestIndex` in `HBHT.Plugins`, which `hbht-cli flag` reads too): for a flag, what sets, clears and reads it; for a script, what it reads and sets and what starts it; and the graph around it. Key items and members count as their flags: giving a key item sets its held and region flags, and AddMember sets a member's joined flag. A trigger is in it with what it does, as a script node is, its event in the **Where** column and what the event's about in its summary (`PluginCatalog`'s line for a trigger); a disabled one isn't. The base game's records go by their keys in titles and a mod's by `sample:asked` (`RecordId.ShortName`), and `hbht-cli flag` takes a number or a whole ID.

## Traps

- **A `SubViewportContainer` is offered nothing that's dragged:** Godot hands the drag on to what's in its viewport. A control over it takes the drop (`DropPlace`), and is there only while something's dragged.
- **The list opens a record as the mouse is let go,** not as it's pressed, so that dragging one onto the map doesn't put the record in the map's place.
- **A `Tree` makes and clears no items during a mouse click,** and its signals for one come during it. What a click on a tree leads to that fills a tree, its own or another page's, waits with `CallDeferred`.
- **A hidden control has no size.** Whatever lays itself out by its children's sizes, as `AtlasView` does with its cards, waits until it's visible in the tree.
- **The editor's windows are real ones.** `Editor` turns off Godot's `gui_embed_subwindows` on the root window as it starts, not in the project, which is the game's too. So a menu, a question and a tooltip each have a window, input and focus of their own: a key goes to the one with the focus, each has its own focused control (a view that reads held keys asks whether its window has the focus too), and Godot centres a dialog on the screen rather than over its parent (`ModDialogs.PopUp`). A window with an exclusive one over it gets no input, its close button's included, but the other windows do, so `MainView.Choose` does nothing while something's being asked.
- **A tab can go to another window,** taken out of the tree and put back. Its nodes' `_ExitTree` and `_EnterTree` run, and for a moment `GetTree()` is null and nothing is visible. Godot's text box keeps what it told a screen reader of the old window, and prints an error at each change in the new one, unless it's told to let go first (`TabGroupView.Detach`).
- **What a click on a tab leads to waits** with `CallDeferred`: it may take away the row of tabs that's telling of it.
- **A page's place isn't a container,** so that a page with much in it is cut off rather than pushing its group, or the window, larger. A page that may be wider or taller than a narrow tab scrolls, wraps or turns its split.
- **A box that's left tells of it wherever that comes from:** the record being undone, the page going to another, the row being made again. So the form makes one edit at a time and none while it places its rows (`FormView.Try`), and a page must not count on a box's last words.
- **A `LineEdit` stops taking letters once Enter is pressed in it,** while it still has the focus, unless it's told to go on (`KeepEditingOnTextSubmit`).
- **A label that wraps is as tall as it was at its narrowest** until it's laid out again, so one that's given its size by hand clips its text (`ClipText`), and how tall it's to be is worked out from the font.
- **A `PopupPanel` takes the focus of its window, not of the one under it,** where the field it came from still has the keys once it's gone. What's picked is done after it has closed, and the next list opens a frame later.
- **A `CodeEdit` hears of typing a moment after it's done:** `TextChanged` is told once the frame's keys are in, so what's read of the box at a key is read from it and not from what was last heard. What's put in at the caret goes in place of what's picked, even where the caret's been moved since. And `GetVersion` is what it was again once something's taken back, which is how `TypingSteps` knows where the box is.
- **A step made while the page is being left** shows every tab again in the middle of arranging them, so a Lua page takes in its typing once that's over (`LuaView.TakeLater`), and what it undoes of its own takes nobody to it (`Workspace.IsTakingLua`).
- **Godot says nothing as a window is minimised.** `Workspace` and `WorkspaceWindow` look each frame.
- **A viewport that's drawn once has physics interpolation in it** unless it's turned off there: the project has it on for the game, and a camera that's moved and drawn the same frame is seen still on its way. `PictureStudio` turns it off for its own, and so do a stage's views, where what's drawn over the picture would be out of step with it.
- **Compatibility puts what's drawn on the screen as it is,** so there the N64 material writes on-screen values (`N64Material.OnScreenFramebuffer`, set as the editor starts), as the game's does on every renderer. On the others the editor keeps linear light.
- **Many objects at once.** Every mesh the N64 material draws has instance uniforms, so the project raises Godot's global shader variable buffer (`rendering/limits/global_shader_variables/buffer_size`) for a whole map set's worth.
- **Freeing what's out of the tree.** Godot frees only what's in the tree when it quits, and reports everything else leaked, one by one, slow enough after a map set to look like a hang. A tab's pages stay in the tree, hidden. `Models` keeps each scene's parsed template out of it, so `MainView` disposes the state, and the models with it, when it's deleted, as `Game` disposes its models. Anything else kept out of the tree needs the same.

## The command line for mods

`hbht-cli mod` (`src/HBHT.Cli/Mod`, [the guide to it](../modding-by-command.md), which `mod help` prints) is for an AI beside the author, or anyone who'd rather type. It goes by the same `ModSession` and `RecordForm` as the window, so what it refuses, and how it words it, is the forms' and the writer's. A release has it ([releases](releases.md#the-command-line)).

- **A run** is `ModTool`: it opens the mod, does one thing, saves, checks everything and says what's wrong. `ModTool.Verbs` lists the commands, with what help says of each; a new one goes there, and a test holds the guide to them. It ends with 0; 1 for refused, with nothing changed; 2 for done with problems in the mod, or where what was tried failed (a handler, a conversation, the game); and 3 where the command itself broke, which is HBHT's mistake and is said in a line.
- **Opening the game's data takes a second or two**, nearly all of a run, so what goes together goes in one: `run` takes a script of commands, saved all together or not at all, and `write` takes records and patches as a mod's files have them (`ModProject.Merge`), a whole quest at once. An edit among many takes 15 to 30 ms, and one to a big chunk a few times that. Nothing stays running between commands.
- **What's typed** is read by `TypedPath`: a path by the record's type, whether or not what it leads to is set, and a value as a form takes it or as JSON. What isn't there is refused with what is, as there's no list to pick from.
- **Lua** is checked by every command that changes the mod and by `check` (`LuaCheck.OfMod`), though the game would take it, and that ends with 2 as a problem does. `fire` tries a trigger with its Lua by itself ([Lua](lua.md#trying-a-handler)), and `help lua` lists all a handler can call.
- **It says little**, as whoever reads it pays by the word: a long record is told in words, a line for each part (`ValueWords`), links have their names beside them as comments, and one mistake that many places have is said once.
- **The map** is asked of `Footing` ([movement](movement.md#what-there-is-to-stand-on)), and **a conversation** is run by `GameState.RunScript`, over a new game or a save. `place` and `put` are [the map's gestures](#placing-on-the-map), by the same `MapEdits`.
- **The game** is started by `play`, as [the editor's Play](#trying-it-in-the-game) does, over a new game or a save, with what it says written out as it comes; with `--picture` it's a picture of the game itself, and `--open` has a menu of the mod's own come up at once. `check` with no mod named takes each in turn, and then says [which changes to menus aren't seen](menus.md#two-mods-and-one-menu) with all of them installed. Every other command says what it has to once it's done, as of what's refused only why is said.
- **A cut-scene's line** is drawn by `picture <script> <png> --line <key>`, through its camera or `--outside`, with what [the page](#a-cut-scene-on-its-stage) says of it in words: where it plays, where the camera and everyone are, the marks it uses, what it supposes and what's wrong. `shot` sets its camera and `mark` moves or makes a mark, [as the page does](#changing-it-there); where others use the mark they're refused till `--shared` says all or new. A place that names a chunk, as `K08 17,77`, picks the stage of a scene that has several.
- **A picture** is the editor's own, by the options below, and so is a sheet of them (`mod pictures`), which has those [that are found](#pictures) side by side with their numbers, 55 to a sheet. On Windows it's drawn on a desktop of its own (`UnseenProcess`): a window on the author's, even off its edge, takes the keys from whatever they're typing in. Capturing the mouse reaches the author's own pointer even from there, so the game never does in a run that takes a picture (`Game.CaptureMouse`). It's drawn beside the file it's for, which is replaced once there's something to replace it with.

## The command line

`tools/godot.ps1 --path src/HBHT --edit --record aidyn:mapset/0 --tab preview --screenshot out/shot.png` opens a record, saves the window and quits. It gives up after a minute, so a hang can't block a script. `Editor` parses the options and takes the screenshot with the views' `CommandLine`, as the runtime does.

- **The page:** `--mod <id>` opens that mod, `--record <id>` (a Lua file by its entry's, `sample:lua/bounty.lua`), `--tab preview|fields|json|used-by|atlas`, or `changes|problems|mod` for a panel, `--field effects[0]` goes to a field on that page, `--data <plugins folder>`. A screenshot waits until everything has been checked and the atlas made.
- **A new name:** `--rename <name>` opens the question of [renaming](#renaming) the `--record`, with that typed, and the screenshot is of that window. `--wait 2` gives it time to find what names it.
- **Dropped files:** `--drop <files>`, with commas between, does what dropping them on the window does.
- **A sheet:** `--sheet <ids>`, with commas between, and `--screenshot` saves the pictures of those scenes, actors, images and textures.
- **The import page**, with no current import, under `--edit` or as the game's first run (without `--edit`, ending with Play): `--rom <path>`, `--keep-mushroom 1`, `--keep-seams 1`, `--no-fixes 1`, `--no-restored 1` and `--import 1` fill it in and press Import (in development, after `--`: the Godot editor's binary takes `--import` as its own, imports the project and quits, and PowerShell drops the `--` on the way through `tools/godot.ps1`, so start the binary itself, `tools/godot.ps1 -ExePath`), and a screenshot waits for the import, giving up after 15 minutes rather than one. Without `--import`, `--screenshot` saves the page as it opens, after `--wait <seconds>` if given (the edits notice for `--rom` comes a moment after).
- **The game:** `--checkpoint <state>` or `--save <save>` loads that game; `--play <moves>` plays a script that many moves, taking first choices, with its conversation box.
- **The UI screen** (the conversation box and the windows, `UiScreenOptions`): `--zoom <1-3>` for the windows, `--ui-filter pixels|videoout|smooth`, `--aspect 4:3|16:9`, `--menu-style <id>`, or `--ui-lines <n>` for the style nearest that size.
- **Scenes and maps:** `--drive <request>` drives an actor, and `--holding <item or grip>` puts something [in its hand](#whats-in-the-hand); `--face <expression>` puts one on it, by its name or its ID, `--looks 1` has it look at the camera and `2` with its eyes alone, and `--close-up 1` goes in to its head; `--wireframe 1` and `--scene-camera 1` set those switches; `--collision surface|role` colours a map's collision; `--look 1` looks through a camera object's camera, and `--at 17,-20.7,77` puts the view over a place in the `--record`'s chunk.
- **The Party tab and windows:** `--member <slot>`, `--list inventory|spells|skills|stats`, `--row <n>`, `--details 1`; `--roll 1` rolls a loot table or opens a container's loot window; `--press a,b,up,down` presses a window's buttons in turn, with `left` and `right` in the loot window, `cup` in a shop's and `cleft` and `cright` in a training window.
- **A cut-scene's line:** `--record <script> --line <key>`, with `--view camera|outside` for the one that's large, or `--stage-only 1` for that one alone in the whole window; `--play-line <n>` plays from there with A pressed n times.
- **A hand on the stage:** `--hand "look 14,-18.6,73 17,-20,79; double Brenna; key F4; drag Brenna 17,-20.7,81; answer 1; key Ctrl+Z"` does as a person would with the mouse and the keys, and writes what was said after each (`StageHand` has all it takes). Places are in the stage's chunk.
- **A cinematic:** `--tick <n>` puts its playhead there, and `--hand "scrub 900; drag caption:6.2 60; key C; type Hello; key Enter; cut 3; play 2; picture out/a.png"` works its timeline as the stage's hand does its own (`TimelineHand` has all it takes). `look`, `turn`, `carry` and `lift` are for a composed shot's camera, or for `carry` and `lift` an effect that's chosen, and a drag's cost is written after it.
- **A place in an animation:** `--field body.strike --hand "open; drag 0.4 0.62; key Right; loop; play; wait 1; picture out/a.png; close"` works [its picture](#a-place-in-an-animation) as a person would (`ShareHand`), with `drag` from one share of the bar to another.
- **A menu, a menu style or a look:** `--situation <key>` is what's in it (`MenuSituations`), `--pad` has the buttons in its text be a controller's, `--set flag.my_mod:met=true` has something it shows be otherwise, and `--field elements.box` picks an element. `--row <n>` puts its list's cursor on a row, and `--ticks <n>` has it held so many ticks after it came up, or with `--then <key>` or `--then-row <n>`, after it went on to another situation or row (`MenuPage.GoTo`). With `--page-only` the menu alone fills the picture. `--hand "point 200,180; wheel 200,180,2; click 40,150; field elements.box.y; key Ctrl+A; type -30; key Enter; picture out/a.png"` works its page (`MenuHand` has all it takes), with places in the menus' pixels. `drag 160,200 180,190`, `grab Right 12,0`, by a handle, `over line box 0` with `drop`, in the list, change it by sight, and each drag says how long its slowest step took.
- **A sound:** `--hand "click 0.5; key Space; wait 1; button Loop from here; button Hear the join; drop C:/horn.ogg; answer 1"` works its page (`SoundHand` has all it takes), with `click` so far along its shape. Give Godot `--audio-driver Dummy` to keep it out of the speakers.
- **Screenshots:** `--wait <seconds>` waits first; `--window 1600x900` is the window's size, and `--page-only` cuts the picture to the page; `--ui-screenshot <png>` saves the UI screen too, in its own pixels.
