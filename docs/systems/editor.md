# The editor (roadmap 0.6)

`src/HBHT.Editor` is the one tool app (ADR 0009). It shows the installed plugins, not the ROM, and draws them with the runtime's code (ADR 0010); its import page is the one place it reads a ROM, and it can read a checkpoint's RAM. New research into formats uses the CLI's dumps and exports. It's a Godot class library that the one Godot project, `src/HBHT`, starts given `--edit` ([releases](releases.md#one-program)), which `hbht-editor` passes: build with `dotnet build src/HBHT`, then run it with `tools/godot.ps1 --path src/HBHT --edit`. It draws with the views it shares with the runtime in `HBHT.Views` (ADR 0022), and the runtime uses nothing of the editor's. Made by code, it fills the window itself (`SetAnchorsAndOffsetsPreset`), and turns off the physics interpolation the game's views use.

## Principles

What the editor is being built to, agreed with the user Dec 19, 2026. [The plan](../roadmap.md#the-editors-plan) has what's built when.

- **Everything in the game can be changed without writing JSON.** Every record has a form made from its type (`RecordSchema`), so a new field or record type needs no editor code. A page of its own replaces the form only where it's clearly better.
- **One way to make an edit.** The forms, the command line and files written by hand all come to the same `ModProject` ([mod writer](mod-writer.md)), and what a gesture does (placing on the ground, adding a line, laying out cards) is code without Godot, which tests and `hbht` can call. So an AI can do what a person can, by writing the JSON or by asking for the same things.
- **A gesture is one step to undo,** whatever it writes, in one history for the mod, named as a person would say it. Undoing shows what it changed.
- **What the mod changes is always in sight:** on the field, with a way back to what's beneath, and all together in a list. An edit nobody meant to make shouldn't ship.
- **A reference is a link.** The field that holds one picks, opens or makes its target, or takes it dropped in.
- **A preview is the game's own code** ([ADR 0010](../adr/0010-editor-reads-plugins.md)), with the edits not saved yet.
- **The editor keeps the books:** IDs, node numbers, where cards sit and which chunk an object is in. The author sees names.

## The import page

When the base plugin is missing or out of date (`BasePlugin.Diagnose`), the editor opens on the import page (`ImportPage`) instead of its main view, and the program started as the game, finding the same, shows the page alone in the game's window (`Editor.Play` set, [runtime](runtime.md#with-no-import)). It's the player's first run (ADR 0012), so it's plain and in the user's words: the ROMs it takes (`ImportableRom.Wanted`), the ROM's path, the importer's two choices with what each means ([importer](importer.md#the-players-choices)), and Import. An out-of-date import is offered as an update.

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

- **The list** shows scenes, actors, images and textures, which have no names, as [a grid of pictures](#pictures), and the rest as rows, with an item's icon or an entity's portrait beside its own. It opens a record as it's chosen, with the arrow keys too. Enter or a double-click keeps it open, Ctrl+click opens it beside, and Ctrl+F goes to the search. **New…** makes a record of the type that's listed, a right-click makes a copy of one, and a record can be dragged from it onto a link.
- **Changes** (`ChangesView`, F7) is everything the mod says against what's beneath it ([mod writer](mod-writer.md#what-a-mod-changes)): each record, then each field, in words (`ValueWords`), with what it is without the mod and what it is now, and what's added, changed and taken out told apart by sign and colour. The mod's Lua files are among them, each whole. Each record and each field has a button that sets it back (or Delete), as one step. A field of the mod's own record has nothing to go back to, so only the record whole can be taken out.
- **Problems** (`ProblemsView`, F8): every problem the game would refuse the mods for, with its plugin, file and line, record and message, and after those what's wrong in the mod's [Lua](#lua) that the game would find only as it ran (`LuaCheck.OfMod`). One in a Lua file opens it at the line. It opens by itself when what's opened has some.
- **The game** (`PlayView`, F10) is what the game says [as it's played](#trying-it-in-the-game).
- **The mod** (`ModView`, F9, or a click on the mod's name) is [what the mod says of itself](#the-mods-own-page).

A double-click on a change or a problem opens its record at the field, which lights up for a moment and has the keys (`Workspace.OpenAt`, `RecordPage.PointAt`): on the map's panel where the map is showing the object, for a script's line [on its card](#conversations), and else on the Fields page. What the mod has taken out is gone to in its list, where it can be put back.

## Pictures

Nearly all of the 1,402 scenes, 203 actors, 560 images and 2,183 textures are known only by a number, so the list shows those types as a grid of pictures (`PictureGrid`), each with its number and what it is. A button beside the search goes between the grid and rows, for each type by itself, and Ctrl with the wheel makes the pictures larger and smaller; both are remembered, in `editor/list-view.json` beside the plugins folder. Choosing, opening, dragging, the right-click and the arrow keys are the rows'. A link to any of these is picked from a grid too.

- **What it is** (`AssetUses`, in `HBHT.Plugins.Forms`) is told by what has it, followed up to something with a name: a scene is its actor's, which is an entity's, "Goblin Scout +1". A container's model is its kind, opened or destroyed ("Barrel, opened"), scenery is where it stands, and a texture is whatever the scenes with it in their files are. Find goes by all that has it, so "goblin" finds the goblins first, then what's in their camp, and "container" or "item bow" by what sort of thing has it. The picker, `mod find` and `mod pictures` find by the same. Among all types, the list finds only what is it. It's worked out on another thread after each edit, in about half a second for all of them, and the list goes by what it knew until then.
- **How a model's drawn** (`PictureStudio`). From a little to the side and above, as near as has all that's seen of it in (`PictureAngle`), or from elsewhere where far more of it faces that way, as a wall with one side, or a floor. An entity's body is looked at in the face, as its first state stands. A scene stands as the first actor that has it. A cinematic's or the title's is seen through its own camera. What's a spell's, or anything else that moves and shows little as it starts, goes on until it has something to show, its particles with it, over a dark ground. The light is the pictures' own, so the hour of the editor's game doesn't show. What there's nothing to see of, or has no file, says so.
- **When** (`Pictures`, which belongs to the main window and serves every window). What's in sight comes first, then a screen either way, then the rest of the list, so that the next time it's all there. Reading, posing and packing are done on other threads, and the window's own draws one a frame at most: none while a key or a button of the mouse is held, as in a drag, and the ones that aren't in sight only once the window's been left alone for half a second. All the scenes take about 30 seconds the first time, and a screenful half a second, or with what's kept, a twentieth. A frame in some hundreds is held up meanwhile for 20 to 40 ms, and by a cinematic's whole set for 60 or more.
- **What's kept** (`PictureFolder`) is a PNG for each model, 128 pixels square, in `editor/pictures` beside the plugins folder: 13 MB for the base game. One is kept by a hash of the files and the pose it was drawn from (`ModelPicture.Key`), so nothing there goes out of date: a model that's imported again has its picture, and one that's changed gets another. One that nobody's looked at for 30 days is cleared away, counted from when any last was. They're derived from the game: never in the repository, a mod or a package. `ModelPicture.Way` is to be counted up when pictures are to be drawn differently. Images and textures are read from their own files. About 400 are held in memory, at 64 KB each.

`ModelPicture`, `PictureAngle`, `PictureFolder` and `GridShape` have no Godot in them, and their tests are in `tests/HBHT.Editor.Tests`.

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

A record's tab has the pages in `PageSlot.All`: **Preview**, **Fields**, **JSON**, **Used by** and **Atlas**, the same for every record, though a script's first is called **Script**. A Lua file has only its first, **Lua**, and **Used by** (`PageSlot.IsFor`). Which kind of page each is may go by the record: `PreviewKinds` picks a model, a map, a script's cards or a panel. To give some records a page of their own, write a `RecordPage` and pick it there (`PageSlot.KindFor`).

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
- **The game's font has a plain keyboard's characters.** Curly quotes, dashes and the ellipsis become `'`, `"`, `-`, `--` and `...` as any text but a label is taken in (`GameText.Plain`). What's left that it has nothing for, an é say, the game leaves out, which is said under the field where the mod gave it, a label's aside. It's no problem to the loader, as the game refuses to start on those.
- **Links** (`LinkEditor`) show the target's name, and its picture where it has one, and a click opens it. Typing on one, Enter or its arrow opens the picker, Delete clears it, and a record dropped from the list, another link or a tab is taken where its type fits.
- **The picker** (`PickList`, over `LinkSearch`) finds by name, label, text or ID, and an asset, which has no name, by [what it is](#pictures). Scenes, actors, images and textures are a grid of pictures, which the arrow keys go over all ways, with the scene or the actor that's chosen turning beside it; an item's icon or a portrait is shown beside the list. New (Ctrl+Enter, or down past the last of the list) makes a record called what's typed, or a copy of the one chosen, in the same step as the link. Enter only picks: with nothing found it does nothing, and the list says so. What's in the list already is shown and can't be picked, in adding to it or in changing one of it for another.
- **Lists.** An element has its buttons as the mouse or the keys are on it: take out (Delete), and a menu to duplicate (Ctrl+D), move (Alt+Up and Alt+Down), rename and change its kind. One whose order means nothing (a keyed list's in someone else's record) doesn't offer to move. Moving another plugin's element in a plain list writes the list whole ([mod writer](mod-writer.md#a-plain-list)), which the menu says, and so does the line at the bottom once it's done. A list of numbers is one box.
- **A new element of someone else's keyed list** is named in the mod's namespace for what it names or is (`sample:maren`), a skill's action as much as a map object, so that two mods' are two. A map set's spawn is found by a number alone, so it has the next one, which another mod's may have too. The mod's own records number theirs, or name them without the namespace. Whatever the mod added can be renamed, and only that in someone else's record (`RecordForm.CanRename`), while no other record names it: what names it in the same record follows.
- **Ops** (`OpWords`) are picked by name and description from those that can run in that place (`OpPlaceAttribute`, `ScriptOp.Use`), and for a trigger, on its event. What an op can't be without, such as the flag, is asked for straight after, so it's made whole, and so is what's lacking in an object inside something new, as a tripwire's flag is (`RecordForm.LacksLink`). Changing the kind keeps the fields both have. A “Call Lua” (`LuaEditor`) asks which function it's to call, of any file there is, and one that's typed and isn't there is made with Ctrl+Enter, in a file named for the record ([Lua](#lua)); its file and its function open there. A trigger's events are `TriggerEvents`, which a test holds to the core's `GameEvents`, and its subject is narrowed to what the event is about.
- **A new record** (Ctrl+Shift+N, the list's New…, or from a link) is named, and its ID made from the name until it's given another. It starts with only what it can't be without, or as a copy (Ctrl+Shift+D for the open record).
- **Keys.** Tab goes from field to field as they're read, along a line and on to the next. Up and Down go to what's over or under (`FormFlow.Along`), sections among them, which Left and Right or Enter fold.
- **Putting in order.** An element whose order means something has a handle at its left as the mouse is on it, to drag it by (`FormView.Drag`); Escape leaves it where it was.
- **What's typed and refused** is the window's (`TypedFields`), as JSON not applied is, so closing a tab loses none of it. Leaving the mod with some asks first, names the field and goes back to it.
- **An object made only to hold a field** that was typed in it goes with the last of them as they're cleared (`RecordForm.Set`). One that was made by itself, by Enter on it or its name, stays, empty, until it's taken out.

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
| `GameText` | Text in the characters the game's font has, and what it hasn't |
| `ScriptGraph`, `ScriptLayout`, `ScriptEdits`, `ScriptForm`, `ScriptText`, `ScriptNotes` | A script as cards, where they go, each gesture on them and as a step, a text as it's typed, and what won't play as it may be meant to ([below](#conversations)) |
| `LuaSource`, `LuaSyntax`, `LuaCaller`, `LuaFacts`, `LuaEdits`, `LuaTyping` | A Lua file taken apart, why it doesn't compile, what calls it and what that hands it, each gesture on it, and what its keys do by themselves ([below](#lua)) |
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
- **Writing.** Enter or a double-click puts a text box over the line. Enter goes on to a new one by whoever's likeliest to answer (`ScriptEdits.NextSpeaker`), Shift+Enter breaks the line, Tab turns who speaks among those in the talk, and Escape is done. A new line is the script's, in one step with its text and speaker, once something's written; one that's left empty never was. The box beside shows it as the game breaks it, a choice among its menu's. `{player}` and the controller's buttons, `{A}` (`ScriptText`), are put in with Ctrl+M.

| Key | Does |
| --- | --- |
| Arrows, Home, Page Up and Down | Goes about: down and up through what's read, right to what's beside or where it goes, left to what led there |
| Enter, F2 | Writes in it |
| Shift+Enter, Ctrl+Shift+Enter | A line after, or before. While writing, Enter is the line after |
| Ctrl+Enter | A choice under the line, or the next choice where it's one |
| Ctrl+T | A test before it: before the first line, another talk that ends by itself; further on, an aside that comes back |
| Ctrl+E | Has something done as it's left |
| Ctrl+L | Where it goes on: a line by what it says, the end, back to the choices, or a new line |
| Ctrl+P, Tab | Who speaks: picked, those in the talk first, or the next of those |
| Alt+Up, Alt+Down, Ctrl+D, Delete | Moves, copies and takes out. A key that makes something or takes it out does so once, however long it's held, and Backspace held down stops at an empty line |
| Ctrl+F, F3 | Finds a line by its text, who says it or what it does |
| Ctrl+wheel, Ctrl+0 | Zooms, and shows all of it. The wheel alone scrolls |
| F5, Shift+F5 | Plays from the line, or from the start. Then Space goes on, 1 to 9 choose and Escape stops |

A right-click has them all, with going on by a number (a case) and setting a line back to what it was. The keys beside them are Godot's accelerators only to be drawn as in the window's menus: a `PopupMenu` that's no `MenuButton`'s hears none, and `ScriptView.OnKey` is what does them. A way out is dragged by its ring to a card.

**What the gestures keep** (`ScriptEdits`, on the JSON; `ScriptForm`, as steps):

- The mod's own nodes are numbered, and those in another's script are named for what they say (`sample:any_work_for_me`), so a reply in a base conversation is a patch with its nodes and one added link.
- What ends a talk stays last: a line put after the end takes it over, whether by Enter or by where the line goes on. A node does one thing, so what's done second is done by a node after it that says nothing. A shop, a battle or training ends the talk too, so a line that opens one goes nowhere until that's taken out.
- What's done at a line with choices, or one that goes on by a number, is done by a node before it that says nothing, as the game does a menu's own effect each time the talk comes back to it. The base game's menus keep theirs. Nothing there can end the script, as the choices would never be offered.
- A line's first choice goes on to where the line did, and a menu's next ends as the one before it does: the talk, back at the menu, or at the same line.
- With no link a line goes back to the last choices shown, so once a line under a menu gets choices of its own, what went back to that menu from there links to it by name. Where it went back to one of several, by how the talk came, the gesture is refused. What's then put before the menu, a line, a test or something done, isn't gone through again by what comes back from under it.
- A choice is a line that's said. It can't be a test, say nothing or have choices of its own, all of which the gestures refuse, as the game can't go on from there ([scripts](scripts.md#how-it-walks)).
- A line that's taken out is passed over, and its end, or that of a menu's choices, goes to what led to it. A choice goes with its answer, a test with what it holds for, and a menu with its choices; how many went is said at the bottom.
- The script starts at node 0, so a line or a test put before the first moves what the first says to a new node. In another's script that rewrites its node 0 in the patch.

`ScriptPageTests` holds the rest to be as it was: it plays base scripts before a gesture and after it, with the same answers and choices, and compares all that's said and done.

**What a card says of itself** (`ScriptNotes`), in amber: a menu whose choices can all be taken with none that ends the talk or leads on, which breaks off then; a ninth choice, as eight fit; choices under a line with no text, or a choice with none; and what the game's font hasn't. None is a problem to the loader, which would keep the game from starting.

**Playing** (`ScriptPlayer`) is the core's runner over the editor's game, from any node (`ScriptRunner.StartAt`), with the line it's at lit. After an edit it goes on from the same line, as that now reads, with the choices taken, the menu it would go back to, the checks made and the enemies gathered kept (`ScriptRunner.GoOnFrom`); what was done as the line was reached isn't done twice, and what was being waited for still is. It stops if the line is gone.

**What the script checks** is answered under the player, in the editor's game: who's in the party, the items it has, the flags that are set, what a skill check comes to and the party's gold. A flag's box is the one its own page has (`FlagPanel.Tick`), and either follows the other, as both follow what a play or anything else changes in the game. A derived flag can't be ticked: it says what it's worked out from and what that comes to, and a click opens its page, where its inputs are.

**The game's box** fills the pane it's in, in the shape chosen (4:3 or 16:9), whatever width the pane's dragged to, and at one that isn't a whole number of times the game's screen its pixels are still all as wide as one another (`UiScreen.IsEven`). It leaves the tabs under it their room, and the bar between them makes it smaller, or larger over the tabs. In a narrow window the pane is under the cards with the tabs beside the box, and in a narrower one the box is there only on **Play**.

**How it's drawn.** `ScriptCanvas` draws the cards, the lines and the map in the corner itself, with one text box, as hundreds of cards of controls are slow. `ScriptCards` says what each card has, as pieces of text with their places, and works out how tall it is. With a debug build, the longest script, 244 nodes, is laid out and drawn again in 25 ms and scrolls at 2 ms a frame; taking in a line is 120 ms there, nearly all of it the patch's, and 45 in a short talk. A letter lays nothing out again until the line grows.

## Placing on the map

A map set, a chunk or a map object opens on its **Preview** as the map (`MapPage`, `MapSetView`). Npcs and encounters stand on it where the game first has them, as their own models, idling, and where a new game starts is marked. Anything there is picked by a click on the thing itself or its marker, and what's picked is moved by hand, with more put in beside it.

**Looking round never changes anything.** A drag that starts anywhere but on what's picked already turns the view, as a right-drag pans it, the wheel zooms and W, A, S, D, Q and E fly. So moving something takes two acts, picking and then dragging it, and the mouse has to go 6 pixels before either a drag or a turn begins. What isn't the mod's takes a third: M, or **Move it**, after which it's the mod's to move until something else is picked, or for good once the mod has moved it. What's picked is ringed in green where it can be moved, amber where it can't yet, and red where it stands on nothing. Broken circles show how far someone who's picked wanders about each of their nodes, and in red, how far an encounter chases. Nothing is written until the mouse is let go, and Escape before that puts it back.

| To | Do |
| --- | --- |
| Pick | Click it; Shift or Ctrl with a click adds another, or lets go of one. Escape, or a click on nothing, lets go of all |
| Move | Drag it. It follows the ground under the mouse. The arrow keys move it 0.1 by the map's axes, 1 with Shift |
| Lift | Drag the dot over it, or hold Z as it's dragged; Page Up and Page Down. F sets it down. Shift with Page Up or Page Down goes to the floor above or below |
| Turn | Drag the dot on its ring, by fifteens with Ctrl; `,` and `.` turn it 15°, 1° with Shift. An npc has no way to face: they face how the game starts them, and then where they walk |
| Type | X, height, Z and turn, over its fields. Only a number that's been typed over is taken |
| Put in | Right-click the ground, or **Add…** and click where; or drop an entity, item, loot table, scene, actor, sound, flag or script on the map, from the list or by its tab; or **Place them** on an entity's page |
| Copy | Ctrl+D puts another beside it; Ctrl+C and Ctrl+V put one where the mouse is, in any map |
| Take elsewhere | Ctrl+X and Ctrl+V: whatever the mod has that names it goes on naming it |
| Take out | Delete |
| Go | **Go to…** (Ctrl+G): a chunk, someone, a door, where a new game starts, another map set. C looks at what's picked, and Backspace goes back to where it was looked at from |

- **Dragging** (`MapDrag`, over `MapGround`, in `HBHT.Core.Movement`) is a function of where the mouse points, with no Godot in it. The thing stays on the floor it's on wherever the line from the eye goes through that, whatever is in front, as under a bridge or in a room below another. Where the line doesn't, it goes to the floor that's seen, as from a bridge down to the river. It goes over holes, and is held where there's a wall, no ground or no chunk, which the line under the map says. The rest of what's picked goes as far, each on its own floor. What was over its floor stays as far over it, but for people, whom the game sets down whatever height they have.
- **What goes together** (`MapEdits.With`). An npc's or an encounter's home node goes with them, and the nodes it leads to, where no one else uses them; a container's look goes with it. They're placed, moved, copied and taken out as one.
- **Each is made whole** (`MapEdits`, in `HBHT.Plugins.Forms`), as one step: an npc with a home node, an encounter with a flag for having been beaten, a container with its look and the flag that it's been opened, a door with the point it leads to. A container looks as the base game's most usual one of its kind does, and a scene is drawn as the base game draws the same. What something can't do without is asked for: an npc's conversation, unless they have one, a tripwire's flag. Herbs, spices and gems are gathered rather than opened, so they have the base game's form: a `used` flag, which gathering sets, with the same flag inverted as `visible` on them and their look.
- **A copy is one of its own.** The flags a container, an encounter or an npc sets as it's used up (`MapEdits.UsedUpBy`) are new ones for the copy, wherever what's pasted names them, or taking either would take both. A home node's copy leads only to nodes copied with it, or back to itself. Several pasted by an edge each go in the chunk they're over, with what they're tied to, and where one would be in no chunk nothing is pasted.
- **Taking out** takes the mod's flags that nothing else in its records or its Lua names, and the step says so.
- **Chunks are the editor's business.** One of the mod's that's dragged over the edge becomes the next chunk's, which changes its ID, and everything the mod has that names it follows in the same step, its Lua too. A save or another mod that names it by the old ID won't find it, which is said, as it is of a reference point with a `mark`: a cut-scene looks for that only in the chunk it's staged in. What the game looks for in the object's own chunk (a home node, a link, a camera's point) has to go along, so something whose home others use stops at the edge, and says to pick both. The base game's and other mods' stay in their chunk.
- **A base object that's moved across the map loses its `cells`** ([maps](../formats/maps.md#the-grid-in-the-base-plugin)), which are those about where it was: without them it's found by its own place. One that's only lifted or turned keeps them, and its X and Z as fine as they were. **Put back** gives it everything it had.
- **Is it any good there?** The panel says at once whether it's on the ground, over it or under it, whether the game sets someone down elsewhere, and whether they make for a home that's some way off, as one moved without a home that others use does. Behind that, on another thread (`MapCheck`), `Footing` says whether a body stays there and whether the player can walk to it from where a new game starts, or where a door comes out, or failing those, from beside someone the game has near. It takes a second or two, and longer to find there's no way.
- **A container that's there by a flag** needs its look to be too. Where they differ, the panel offers to have the look come and go with it.

`MapSetView` is in parts: the chunks, markers and switches in `MapSetView.cs`, then `.People`, `.Picking`, `.Moving`, `.Place` (the numbers), `.Adding`, `.Menu` (copies and taking out) and `.Going`. While something's held only what's drawn moves (`_live`); letting go makes one `MapEdits.Move`. An edit that comes from outside meanwhile goes under it, and the drag goes on. After an edit only the objects that differ are built again (`Rebuild`), so nothing flickers.

How long it takes, with a debug build: a move of the mouse 2 ms, with the whole Overworld loaded too; letting go in I08 100 to 200 ms, most of it the edit. People have models within 160 of the camera and move within 70 (`ModelsWithin`, `MovesWithin`), made a few a frame, so I08 and its neighbours run at over 600 frames a second and the whole Overworld, 647 people in it, at over 500.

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

**Trying it** (`LuaTry`, over `Trial`, [Lua](lua.md#trying-a-handler)): which of the ops that call the file is to, what its event is about, filled in by what its trigger asks for, and what came of it. It runs on a copy of the [editor's game](#the-editors-game), whether or not the trigger would go off in that, which is said; *In the editor's game* has that go on from the copy. A double-click on what went wrong goes to its line.

**Names.** Renaming a file (**Rename…**) or a function (F2) has every op that names it follow, in the same step, and the file's tabs go on with it, undone too. A new name that differs only by large and small letters is refused ([mod writer](mod-writer.md#the-authors-text)). Taking a file out says how many ops still call it.

**How it's put together.** `LuaSource` takes a file apart whatever state it's in, by a parser of its own (`LuaParser`) that goes past what isn't there yet: the interpreter's syntax tree has nothing to give for a file that doesn't compile, which is how one is while it's written, and gives places by line and column alone. Whether it compiles is still only the interpreter's to say. `LuaApi`, `LuaCheck` and `LuaWriter` are in `HBHT.Core.Lua` beside the host they describe, and none of it has Godot in it, so the command line and the tests use the same. In the editor, `LuaBox` is Godot's `CodeEdit` with those words, `LuaColours` its highlighting by the same tokens, and `LuaView` the page. A file of 40 lines is checked in under a millisecond, and a step of typing takes 25 ms with a debug build, as the game is made again over it.

## The mod's own page

`ModView`, over `ModDetails`: the mod's name and version to type, and the mods installed to tick as those it needs, the base game always among them. Each change is a step that undoes (`ModProject.SetManifest`). A mod that needs this one can't be ticked. What the mod says of one that's unticked stays, and is a problem each for as long as it does: the panel says how many of its records, and leads to the problems.

Where a link names a record of a mod that's installed and isn't needed, the problem at the field offers to have the mod need it, and so does the page of such a record (`ModDetails.Lacking`).

## Working on a mod

- **File** has New mod, Open mod, Save (Ctrl+S) and Close mod. A new mod's ID is made from its name until the author types one, and it isn't on disk until it's saved. Beside the menus are the mod's name, whether it has unsaved changes, how many records it changes and what's known of its problems. Opening another mod, closing it or quitting asks about unsaved changes, about JSON typed and not applied, and about what's typed in a field and was refused.
- **Edit** has Undo (Ctrl+Z) and Redo (Ctrl+Y or Ctrl+Shift+Z), which say what they'd undo, New record, copying the open one, and taking out the open record, or the mod's changes to it. Undoing goes to the tab that has what it changed, in whichever window, or opens one, unless some of it is in sight; where the step changed one of a chunk's map objects, that's what opens.
- **Every window has the keys.** A key pressed in a torn-off window goes to the main one's menus (`ModBar.Press`), and a question comes up over the window in use (`Workspace.WindowInUse`).
- **After an edit, everything stays where it was:** the records, the history, the list, the pages, what's unfolded and scrolled, a graph's place and a map's camera. A panel over the editor's game is made again, as the game is. A script that's being played goes on.
- **Fields** is [the form](#the-form), the way to change anything.
- **JSON** (`JsonPanel`) is the open record whole, as the mod sees it, or a map object as its chunk has it. Apply (Ctrl+Enter) makes the record that, as one step. A refusal says why, and what's typed stays, record by record, until it's applied or put back, whether its tab is open or not. Comments are refused, as a patch has nowhere to keep them. It's the power user's way in, beside the form.
- **Files changed outside** are read as they change (`MainView.Disk.cs`), whatever window is in front: by a text editor, git, or [the command line](#the-command-line-for-mods) with someone else at it. What's read at once is one step, named for what it came to (*Files changed outside: Maren, 2 flags*), shown as any edit is, and undone as any is: the mod then has unsaved changes, as the files say otherwise. `ModWatch` looks at the folder a few times a second and says when files have changed and come to rest, waiting a moment for one that's half written. A folder that goes, as while it's renamed, takes nothing with it.
  - Where a file has unsaved changes here too, a button along the bottom says so, and the question comes as it's pressed, at a save, or, once for each file, as the window comes back to the front, so never over typing. Taking the other ones is a step, which undone brings the author's back.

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
- **A viewport that's drawn once has physics interpolation in it** unless it's turned off there: the project has it on for the game, and a camera that's moved and drawn the same frame is seen still on its way. `PictureStudio` turns it off for its own.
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
- **The game** is started by `play`, as [the editor's Play](#trying-it-in-the-game) does, over a new game or a save, with what it says written out as it comes; with `--picture` it's a picture of the game itself. Every other command says what it has to once it's done, as of what's refused only why is said.
- **A picture** is the editor's own, by the options below, and so is a sheet of them (`mod pictures`), which has those [that are found](#pictures) side by side with their numbers, 55 to a sheet. On Windows it's drawn on a desktop of its own (`UnseenProcess`): a window on the author's, even off its edge, takes the keys from whatever they're typing in. It's drawn beside the file it's for, which is replaced once there's something to replace it with.

## The command line

`tools/godot.ps1 --path src/HBHT --edit --record aidyn:mapset/0 --tab preview --screenshot out/shot.png` opens a record, saves the window and quits. It gives up after a minute, so a hang can't block a script. `Editor` parses the options and takes the screenshot with the views' `CommandLine`, as the runtime does.

- **The page:** `--mod <id>` opens that mod, `--record <id>` (a Lua file by its entry's, `sample:lua/bounty.lua`), `--tab preview|fields|json|used-by|atlas`, or `changes|problems|mod` for a panel, `--field effects[0]` goes to a field on that page, `--data <plugins folder>`. A screenshot waits until everything has been checked and the atlas made.
- **A sheet:** `--sheet <ids>`, with commas between, and `--screenshot` saves the pictures of those scenes, actors, images and textures.
- **The import page**, with no current import, under `--edit` or as the game's first run (without `--edit`, ending with Play): `--rom <path>`, `--keep-mushroom 1`, `--keep-seams 1` and `--import 1` fill it in and press Import (in development, after `--`: the Godot editor's binary takes `--import` as its own, imports the project and quits, and PowerShell drops the `--` on the way through `tools/godot.ps1`, so start the binary itself, `tools/godot.ps1 -ExePath`), and a screenshot waits for the import, giving up after 15 minutes rather than one. Without `--import`, `--screenshot` saves the page as it opens, after `--wait <seconds>` if given (the edits notice for `--rom` comes a moment after).
- **The game:** `--checkpoint <state>` or `--save <save>` loads that game; `--play <moves>` plays a script that many moves, taking first choices, with its conversation box.
- **The UI screen** (the conversation box and the windows, `UiScreenOptions`): `--zoom <1-3>` for the windows, `--ui-filter pixels|videoout|smooth`, `--aspect 4:3|16:9`, `--ui-lines <n>`.
- **Scenes and maps:** `--drive <request>` drives an actor; `--wireframe 1` and `--scene-camera 1` set those switches; `--collision surface|role` colours a map's collision; `--look 1` looks through a camera object's camera, and `--at 17,-20.7,77` puts the view over a place in the `--record`'s chunk.
- **The Party tab and windows:** `--member <slot>`, `--list inventory|spells|skills|stats`, `--row <n>`, `--details 1`; `--roll 1` rolls a loot table or opens a container's loot window; `--press a,b,up,down` presses a window's buttons in turn, with `left` and `right` in the loot window, `cup` in a shop's and `cleft` and `cright` in a training window.
- **Screenshots:** `--wait <seconds>` waits first; `--window 1600x900` is the window's size, and `--page-only` cuts the picture to the page; `--ui-screenshot <png>` saves the UI screen too, in its own pixels.
