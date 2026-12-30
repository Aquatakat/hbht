# Writing a mod's files

`HBHT.Plugins.Editing.ModProject` makes and changes a mod: its manifest, its records, its patches and its Lua, as text an author also edits by hand. The editor changes a mod through it, by [its session](editor.md#the-session), which keeps the plugins as edited up with it. It's headless, and its only knowledge of records is what `RecordSchema` says. [Plugins](plugins.md) has the format it writes.

```csharp
var mod = ModProject.Create(pluginsFolder, new PluginManifest("mymod", "My Mod", "1.0.0", ["aidyn"]));   // or Open(pluginsFolder, "mymod")
mod.Change(flames, r => r["stamina"] = 7);                                    // a field of the record's JSON
mod.Set(flames, mod.TryGet<SpellRecord>(flames)! with { Stamina = 7 });       // or the record as its class
mod.Set(RecordId.Parse("mymod:flag/met"), json, "records/quest.json");        // a new record, and where it goes
mod.Merge(flames, JsonNode.Parse("""{ "stamina": 7 }""")!.AsObject());              // or a patch, as a file has one
mod.Remove(RecordId.Parse("mymod:flag/old"));
mod.Save();
```

**The caller hands over the record as it should now be**, and the writer works out what the mod must say for the loader's merge to give that. A refusal is a `ModEditException` worded for the author, and changes nothing. Each edit is checked twice before it's taken: each changed field by the loader's own merge, then the file's new text, read again, for saying what was asked and for every other object's text being what it was. An edit that fails that is the writer's own mistake, and is refused like any other, saying so (`ModEditException.IsWriters`, which a test doesn't take for a refusal).

## What an edit is measured against

**What the mod needs, and nothing else installed**: the base game, the mod's `dependencies` and theirs (`ModProject.Beneath`), as Bethesda's editor loads a plugin over its masters. `GetJson` and `TryGet` give the record over those with the mod's own changes.

- What a mod says must hold for a player who has only what it needs. Measured over everything installed, a spell that some other mod already makes cost 7 would need no patch to cost 7, and the mod would ship without it. Worse, a list operation anchored to another mod's list makes a patch that's refused, and a game that doesn't start, wherever that mod isn't.
- `loadAfter` doesn't count as needing, since the other plugin may not be there.
- So **start every edit from the project's record, never the installed set's**. The installed set's has other mods' changes in it, which the writer would take for the author's.

**What other mods make of it** is `Contested(id)`: each path that the mod sets and an installed plugin it doesn't need sets too, with the plugins in load order, so an edit whose `Winner` isn't the mod is one a player with both won't see. A plugin that loads before the mod is in it as well, as one the mod overrides. Two plugins' operations on one list aren't, as both apply. It goes by the edits as they are, saved or not.

A record of a plugin the mod doesn't need is refused, saying to add it to the dependencies, which `SetManifest` does.

## The smallest patch

`PatchWriter` mirrors `MergePatch`. For the mod's own record, the fields of its definition change. For another's:

- A field that's as it is without the mod leaves the patch, and an empty patch goes. What a record leaves out by its rule (false, 0, an empty list, [plugins](plugins.md#how-records-are-written)) is the same as none, so a box ticked and cleared leaves nothing. A number's spelling doesn't count, 1.50 or 1.5, but `7.0` in a whole number's field isn't 7: the loader refuses it, so writing 7 over it is a change that puts it right.
- An object is patched field by field, but whole where its kind changes.
- A **keyed list** says each element by its key: a new one whole, a changed one's key and changes, a removed one's key and `$remove`. A new node, map object or state needs a name in the mod's namespace, which the caller gives it (`"mymod:shrine"`), as other fields may name it. A patch can't order a keyed list: the mod's elements come after what's there. Where the caller's order differs and could be seen, such as a shop's stock, `RecordEdit.OrderNotKept` names the list.

### A plain list

Another's plain list is edited by [list operations](plugins.md#list-operations), so what other mods do to it survives (`ListEdits`). An element changed is taken out and the new one put in its place by its anchor (`"$remove": [0], "$after": { "0": […] }`); one added goes after the one before it, or to `$prepend` or `$append` at the ends. The list is replaced with an array where operations can't say it:

- **An element moved.** Taken out and put back elsewhere, it would be a copy, and another mod's edits about the original would miss it. With the array, later mods' anchors count along the new list, and the conflict report says the list was replaced.
- **An element that a plugin the mod needs added by an operation**, changed or taken out: it has no anchor.

A list the mod already replaces with an array goes on being one. The mod's own operations are edited where they are, so an author's `$before` isn't turned into a `$after`.

### A record the mod writes in two places

Each thing is changed where the mod already says it, down to a nested object's field and a keyed list's element: the person in `maren.json` moves there, and the chest in `chest.json` there. Where both set one value, the last has the say, as in the merge, and is the one changed; a value set back to the base's leaves both. What neither says goes in the last, or for the mod's own record in its definition. A plain list that both edit is said in the last alone if it must be.

## What a mod changes

`ModChanges.Of` is everything a mod says, record by record and field by field, against what's beneath it: the editor's Changes panel, a form's marks and the command line ask the same. It compares the records as they are with the mod and without rather than reading the files, so a change said in two places is one, and a patch that says only what's so anyway has none.

- **A field** (`FieldChange`) has its path as `PluginSet.Setters` spells it, whether it's added, changed or taken out, and both values. A nested object is told field by field, and whole where its kind changed or there was none.
- **A keyed list** is told by its elements: one added or taken out whole (`objects[mymod:shrine]`), one changed by its fields (`objects[12].radius`).
- **A plain list** is one field, as it's set back whole, with which of its elements differ beside it (`Elements`).
- **The mod's own record** is added, with its fields as they are.

`SetBack` makes a field, or whatever is in a path, what it is beneath, by handing over the record with that put back, so the patch is as if it had never been changed, and goes if nothing's left in it. An element taken out goes back where it was. The fuzz test sets back every change it makes, one at a time in any order. `ModSession.Changes` and `ChangeTo` keep them, working a record out again only once it has changed, and `ModSession.SetBack` is a step of the mod's.

## Where it goes

A record or patch the mod already has stays where it is. A new one goes in the file the caller names. Without one:

- A chunk, script, entity, actor, sequence or emitter has a file of its own, as in the base plugin: `records/scripts/maren.json`, `records/chunks/0/I08.json`.
- Any other goes in the last file holding a list of objects that has one of its type, so a flag joins the quest's other flags; with none, in its type's, as the base plugin names them (`records/flags.json`).

These are guesses at what the author would do, and a form can offer `FilesOf` the records beside it instead. A named file that holds one object alone is made a list, with that object's text as it was.

## The author's text

`JsonRewriter` makes a file say something else by replacing the bytes of what differs and no others. Comments, spacing, the order of fields, line endings, a byte order mark, trailing commas, the spelling of numbers and every other object, broken ones too, stay. New text is laid out as `mods/sample` is (`JsonLayout`), with the file's own indent and line ending: on one line up to 120 characters, not counting its longest string, which would be as long anywhere. What was that short and outgrows its line, as a conversation that starts as one line of talk, is laid out afresh, unless there's a comment in it.

**Whose a comment is**, in a list, goes by where it is:

- **An element's own** are the ones inside it, the ones beside it to the end of its line, before its comma or after, and the ones right above it or before it on its line, with no blank line between.
- **The list's** are the ones on the line that opens it, any above a blank line, and any on lines after the last element. So what heads a whole list, or a part of one, goes on the line of its `[` or has a blank line under it: right above the first element, it's that element's.

By that:

- **An element that only gets another key** keeps its place, its text and its comments.
- **An element that moves within the mod's own list takes its comments along**, changed as it moves or not, as long as it can still be told: by being what it was, or by its key. The list's stay. One that has no key and is both moved and changed is a new element, and the old one is taken out.
- **What's taken out takes the comments beside it and in it.** One above it stays, since it may head what follows, as the sample's `// While she waits.` does. The last element takes the field, and all that's in the list, with it.
- A file whose last object goes is deleted, unless it has comments left, which stay with an empty list.

**What can't be read is left alone.** A file that doesn't parse, or [isn't UTF-8](plugins.md#when-a-mod-is-broken), is never written, and neither is a record or patch that it seems to hold (`"id"` or `"patch"` with that ID): there would be two once it's put right. An object with a field written twice stays as it is, and its record can't be made elsewhere. A patch the loader refuses stays too, and the writer measures without it, as the loader does; an edit that would make it merge after all is refused, naming its file. `SetManifest` refuses a `plugin.json` with a field written twice, which reads but doesn't say which is meant.

**A Lua file that isn't UTF-8** can be renamed, which keeps its bytes, and taken out, but not changed: `Lua` gives its text with each such character lost, to be shown, and writing that back would lose them all. **A Lua file's name** can't differ from another's only by large and small letters, nor be changed only by those until a save has it under some other name, as Windows has one file for both.

## Saving and undoing

Edits are made in memory, each call a step, and `Save` writes whatever files differ from the disk. `Together` makes several calls one step (a person and their post) and undoes them all if one fails. `Undo` and `Redo` work across saves: what's undone after a save is saved again as it was. A form should make an edit when a field is left rather than for each key, as each is a step.

`Save` first checks that the files it's to write are as they were read, and refuses them all if not (`ModEditException.ChangedOnDisk`). It writes every new text beside the old, then swaps each in, trying again for a moment where Windows has a file held. If one fails, those swapped are put back. So a failure changes nothing, and a crash leaves each file whole, but perhaps only some of them new.

`Refresh` reads again what changed on disk, as a step like any other, so that what came before it can still be undone, and leaves out files with unsaved edits, which it returns. `Settle` then keeps the edits, to be saved over the disk's, or takes the disk's, as a step that brings the edits back if it's undone. `Reload` drops every edit and reads everything. A file that can't be read is left as it was here and said once the rest are read, and with the mod's folder or its `plugin.json` gone nothing is read or saved, so a folder being renamed isn't a mod emptied. `ModWatch` says when there's something to read: it compares the files' sizes and times, which comes through renames and hundreds of files at once, where a watch on a folder loses track.

`Snapshot` is the mod as a plugin to load with its files in memory ([plugins](plugins.md#after-an-edit)), so it can be checked and previewed before it's saved. A project isn't for two threads at once, but a snapshot is any thread's.

A new mod isn't on disk until it's saved. `Create` refuses an ID that isn't `[a-z0-9_]+`, the base game's, or a name Windows keeps (`con`), and a folder that has something in it. Neither `Create` nor `Open` takes `aidyn.base`, anything inside it, or any import.

## Assets

The mod's asset files are kept as its records and Lua are, as bytes by their names, so they're saved, undone and read again with the rest (`ModProject.Assets.cs`). `SetAsset` gives the mod a file for an ID or takes it out, and refuses one that the check would.

- **What reads an asset reads a file**, so one that isn't saved yet has a copy in the temporary files, in `hbht-assets`, named for its hash. The same bytes are always the same file and none is ever changed, so two editors, a game being tried and a save in the middle of it can all read them. What's a week old is swept as the program starts.
- **`BringIn`** brings files from anywhere in, for the editor and the command line: it names them for their files, puts a `.gltf`'s files in it, takes the animation alone from a model of the game's ([animation](../formats/animation.md#a-mods-animations)), and does several as one step, or none if one is refused.
- **A model that moves** comes as several assets and a record in one step ([a mod's actors](../formats/animation.md#a-mods-actors)), the actor having the model's name. Brought in again in its own place, its scene and clips are replaced, a clip whose animation is gone is taken out with its state, and one that's new gets a state and the ways into it (`ActorMaking.Merge`). Whatever else its author did to the actor stays. It says what it made of the file (`Brought.Says`), which is told once and not kept.
- **A sound** comes as its file and its record in one step ([audio](audio.md#a-mods-own-sounds)): its name from the file's, how loud it is, its loop if the file says one, and whether it's music, which 30 seconds or a loop is taken for. Brought in again, the file is replaced, in the other format too, and measured again. What its author said of it stays: its name, its volume, whether it's music, and its loop, moved by the rate where that changed and dropped, with a word, where the file is over before it.

## Renaming

`ModProject.Rename` gives records and assets of the mod's own other IDs, as one step (`ModProject.Renaming.cs`), by a `NewIds`: the old IDs with their new ones, all changed at once, so two can trade names. `RecordRename` (`Forms/`) is what the editor and the command line use: it reads what's typed, says why it can't be, finds what goes together, and says what follows and what's left behind.

**What changes**, by the text of the IDs alone (`JsonRewriter.Words`):

- **The record's `id`**, and the `patch` of any second patch the mod has to it.
- **Every link to it** in the mod's records and patches, a map's keys among them. `NewIds` goes by the schema: a field that's text (a label, a line of talk) isn't a link, even one that has an ID in it. The values of a map of texts are, as a Lua op's `args` may name a record. A list that would name one record twice refuses the rename.
- **Lua**, strings and comments, where the whole ID stands: `mymod:flag/met` isn't found in `mymod:flag/met_again` or `notmymod:flag/met`. A string that something is put after, `"mymod:flag/met" .. n`, stays, as it's part of another ID.
- **A chunk's map objects**, whose IDs begin with its name.
- **An asset's file**, byte for byte, whatever its extension, and **a record's own file** where it's the one [the writer would give it](#where-it-goes) and holds nothing else. A file that the author named keeps its name, and so does one whose new name is taken, or whose new place in the load order would change what the record says.

**What goes together.** Some things find each other by their names, so they're renamed as one, whichever is picked:

- A scene, the actor of the same key that's made of it (`BringIn.ActorOf`), its emitters (`EmittersRecord.IdOf`), and the animations named after it, `<scene>_<clip>`. Every animation made for the scene has the scene's ID in its file (`ModClip`), which is changed too, so that bringing the model in again finds them.
- A sequence, its file, and the samples that came with a tracker's module, `<sequence>_<sample>`.

One of those animations or samples can't be renamed alone, and the refusal names what to rename instead.

**A map object** is renamed by `RecordForm.Rename`, which changes its key in its chunk and has `ModProject.Rename` do the rest, and one that [goes into another chunk](editor.md#placing-on-the-map) goes the same way (`MapEdits`). **A Lua file** is `LuaEdits.Rename`'s.

**What's left behind** is found by `RecordRename.Facts`, and each is said only where it's so: other installed plugins that name the ID, by a search of their records' and Lua's text; saved games in the `saves` folder beside the plugins' that have it; Lua that seems to put the ID together, by a string that ends partway through it; files that can't be read; and comments in the JSON and texts that have it. None of those is changed. It's found once for a record, on any thread. A shot's or a model's file that was written out for Blender names what it's of too, and isn't looked for.

A step says what it renamed (`SessionChange.Renamed`), the other way about when it's undone, so that whatever has a record open can go on with it.

## What's left out

- Moving a record to another file.
- Renaming the mod: its ID is in every record it has, in other mods and in saves.
- A name kept for old saves: a save made before a rename doesn't find the record by its new ID.
- Bringing in a TTF or OTF font, and collision.

## Tests

`ModProjectTests` has a case for each rule here, `RecordRenameTests` for those of renaming, `ModWatchTests` for when files have come to rest, and `ModChangesTests` for what a mod changes. In Rom.Tests, `ModProjectSampleTests` makes `mods/sample` from an empty folder by handing over its records, and changes one value in each of its files. It renames everything the sample has, and back. `ModProjectFuzzTests` makes random edits to real records of every type, saves them over each other, puts an author's comments and second patches in between, loads each save and compares it with what was asked for; run it longer with `HBHT_FUZZ=1500` after changing anything here. `CommentFuzzTests` moves, changes, adds and takes out the elements of lists laid out every way with comments all over them, and reads off the text whose each is, before and after; `HBHT_FUZZ=12000` takes it to the rarer layouts.
