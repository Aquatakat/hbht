# Making a mod by command

For an AI, or anyone who'd rather type. `hbht-cli mod` finds, shows, changes, checks and tries what's in a mod for HBHT, the PC version of Aidyn Chronicles: The First Mage. It makes the edits the editor's forms make, with the same checks. A person can have the same mod open in the editor (`hbht-editor`) meanwhile: what you save shows there within a second, as a step they can undo.

```
hbht-cli mod new my_mod "My Mod"
hbht-cli mod find "female commoner" --type entity
hbht-cli mod write quest.json -m my_mod
hbht-cli mod talk my_mod:script/hello -m my_mod --choose 1
hbht-cli mod help add
```

## How a mod is laid out

- **The game is records**: an item, a spell, a person (an entity), a conversation (a script), a piece of the map (a chunk) with what's in it (map objects), a flag. `mod find` without `--mod` looks through all that's installed.
- **A record's ID** is `namespace:type/key`. The game's own are `aidyn:` with numbers for keys. A mod's namespace is its ID, and its keys are names: `my_mod:entity/maren`.
- **A mod is a folder** in the plugins folder: `plugin.json`, `records/**/*.json`, `lua/*.lua`, and pictures and models in `assets/`. The JSON may have comments. A file holds one object or a list of them, each a new record, whole, with an `id` in the mod's namespace, or a change to any record there is, a patch, which says only what it changes:

  ```json
  [
    { "id": "my_mod:flag/met", "label": "Met Maren" },
    { "patch": "aidyn:spell/0x0303", "stamina": 7 }
  ]
  ```

- **Lists.** Those whose elements have a key (a script's `nodes` and a chunk's `objects` by `index`, a shop's `stock` by `item`) merge by it: name the elements you add or change, and give the new ones in someone else's record a name of the mod's for an index, `my_mod:maren`. `{ "index": 7, "$remove": true }` takes one out. Any other list is replaced whole, or added to: `{ "effects": { "$append": [ … ] } }`.

## How to go about it

1. **Find** what to start from. Nearly everything has a like in the game: `find`, then `links` for what uses it, and `show` for how it's put together. Copying one (`make … --from`) or its shape beats working it out from `fields`.
2. **Change it**, the way that's shortest to say:
   - `write` takes JSON as the files have it, from a file or standard input, any number of records and patches at once. It's the quickest for a quest, a conversation or anything you can picture whole. You needn't work out the smallest patch, or look at what the mod says already. A new record can start as a copy: `{ "id": "my_mod:entity/odo", "$from": "aidyn:entity/0x0205", "name": "Odo" }` says only what's different.
   - `set`, `add`, `remove`, `move`, `rename`, `make` and `revert` change one thing, and `place` and `put` put something on the map whole and move it. `run` does many of them, a line each, as one change. Each run of the program takes a second or two to open the game's data, so do together what goes together.
   - Or write the mod's files yourself, with comments, and run `check`.
3. **Check.** Everything that changes the mod says what's wrong with it afterwards, with the file, the line and the field, and ends with 2 if something is. A command that was refused ends with 1 and changed nothing. The game won't start while anything is. While you're partway, what's wrong may only be what isn't made yet.
4. **See and try.** `talk` plays a conversation as text, and `fire` has a trigger go off by itself, with its Lua, and says what it did; both end with 2 where something in it failed. `ground`, `near` and `walk` answer for the map. `picture` draws a record as the editor shows it, or a place, and `pictures` many models or images side by side, to choose one by looking. `play I08 17,77 --picture there.png` draws the game itself with the mod in it, and says what it warned of; without `--picture` it opens the game for the author to play in, which ends when they close it. `changes` lists all the mod says. `hbht-cli playthrough run --goal flag:my_mod:flag/done --saves <folder>` plays the game by itself from the beginning until the flag is set, which proves a quest can be done. That takes minutes, so keep it for the end.

Keep output small: `show` takes a path (`nodes[12]`, `weapon`), `--find` picks from a long list, and `find` and `links` take `--type`.

## What goes into things

- **Someone to talk to** is four records: the `entity` (name, `portrait`, `body` with an `actor`; copy a commoner's, such as `aidyn:entity/0x022F`, and give it a `sheet` only if they fight, train or sell), a `script`, and in the chunk's `objects` an `npc` (its `entity`, `script`, `home` and `flags: "Walks"`) and the `wanderNode` that's its `home`, whose `next` is itself for one who stays near. `place my_mod:entity/odo I08 17,77 --says my_mod:script/odo` makes the last two. A `facing` on the `npc`, such as `[0, 0, 1]` for toward +z, is the way they face when left alone; `put <their map object> --turn 90` turns them. A `pose` has them found in the end of an animation, and hold it: `set <their map object> pose.request=aidyn:request/9` is a body on the ground, if their model can die, as the town's guards' and most of its people's can't until they're given a fall. `pose.repeats=true` has them go on playing it.
- **Someone who goes about** walks round wander nodes, from home by each one's `next`. `walk … --corners` says where a way turns, `place wanderNode I08 22,80 --after` someone or a node lays the next one in, and a node's `errand` is what whoever comes there does: an animation, something in their hand, a sound, a flag. They're back at home, as its errand leaves them, whenever the chunk loads.
- **A position** is `[across, height, along]` from the chunk's corner, 0 to 100 or so each way in the Overworld. `place` and `put` find the ground themselves; for what you write yourself, `ground I08 17,77` gives the position. A new game starts in the Overworld's I08, at 16,62.
- **A conversation** is a `script` of `mode` `Conversation` and `number` 0: numbered `nodes` from 0. A `Line` shows `text` by its `speaker`, runs one `effect` as it's left, and goes to its one link. A `Menu` shows its `text` too, and offers its links, each a `Line` with what the player says. A `Menu` or a `Case` with no text stops the conversation. An `If` goes to its first link where its `condition` holds, and otherwise its second. A `Line` with no text runs its effect and goes on: that's how to do two things in a row. End on a line whose effect is `{ "op": "script.end" }`: after a last line without one, it goes back to the menu before it. The player's own lines have `aidyn:entity/0x023F`, Alaron, for a speaker, and `{player}` in a text is his name.
- **A companion** is an `entity` with a `sheet` and a `member` (its `joined`, `left` and `died` flags). The party holds four. A scene that recruits someone checks `check.partySize`, runs a shared script with `script.call` that asks each who's there to leave, and checks again. The shared script is a node of kind `InTurn`, which goes to each of its links one after another: a line with no link comes back to it, and after the last it goes on to its `then`, or is done. Each companion's mod adds its own by a patch, `{ "index": 0, "links": { "$append": ["my_mod:here"] } }`, starting with an `If` on `check.member`. A scene names the party by place, `hbht:who/leader` and `hbht:who/companion/1` to `/3`, wherever an entity goes, and what a place with no one in it would say or do is passed over. In a script that's run `about` someone, they're `hbht:who/subject`, and `{subject}` in a text. `talk … --join aidyn:entity/0x0243,my_mod:entity/tam` plays a scene with them in the party, in that order. [Making a mod](https://github.com/Aquatakat/hbht/blob/main/docs/modding.md#a-companion) has a whole one to copy.
- **A cut-scene** is a `script` of `mode` `Cutscene`, staged by a `script` object in a chunk (`plays`, `stage`, `marks`), whose marks are `referencePoint`s there with a `mark` no other of the chunk's has: number them from 2001. `track.start` runs nodes, or another cut-scene, beside the talk: people running past, a door that opens in three seconds (`script.wait` 180), the camera going round (`camera.goRound`). A side track says nothing and changes nothing in the game. `track.wait` waits for one, or for a `track.signal`. [Making a mod](https://github.com/Aquatakat/hbht/blob/main/docs/modding.md#a-cut-scene-where-things-happen-at-once) has a whole one to copy.
- **Art of the mod's own** is a file: `bring hat.png` copies it in as `my_mod:image/hat`, for an `icon` or a `portrait`, and `bring hut.glb` as `my_mod:scene/hut`, for an item's `model` or to `place` on the map. A model is a glTF as Blender exports it, a person being 1.7 units tall. `bring grass.png aidyn:texture/0x0CDB` takes the place of one of the game's, wherever the game has it, and `revert` gives it back. `picture` shows how it came out.
- **An animation for one of the game's models** starts as `model aidyn:actor/0x2A58 guard.glb`, which writes the model out. In Blender its parts, `transform 3` and so on, are moved as objects, with their names and parents left alone, and exported as a .glb. `bring fall.glb` takes the animation alone, as `my_mod:animation/fall`, and a new state of the actor names it, with a branch to it from state 0: `{ "patch": "aidyn:actor/0x2A58", "states": [{ "index": "my_mod:fall", "animation": "my_mod:animation/fall", "branches": [{ "chance": 100, "state": 0 }] }, { "index": 0, "branches": { "$prepend": [{ "request": "aidyn:request/9", "chance": 100, "interrupts": true, "state": "my_mod:fall" }] } }] }`. A request of the mod's own for lying or sitting has `"onGround": true`. The model itself is the game's, and never goes in the mod.
- **State is flags.** Make a `flag` for each thing to remember, set it with `flag.set`, and ask with `check.flag`. One with a `journal` adds that entry as it's set. A map object's `visible` takes a flag, so that it's there only while it's set.
- **A shop** is a `shop` with a `shopkeeper` and a `stock`, opened by the op `shop.open`, whose `keeper` is the shopkeeper. A keeper has one shop. **Training** is `training.open`, and teaches what the trainer's sheet has.
- **Something in a chest** is a `container` (its `item` or `loot`, an `opened` flag, a `reach`) and a `scene` that's its look, each with the other as its `link`. `place my_mod:item/bow K08 76,48` makes all of it. What's there only by a flag needs the same `visible` on both.
- **Something that happens** is a `trigger`: `on` an event, `if` conditions, `do` ops. `fields trigger on` lists the events. What ops can't say, a `lua` op can: `{ "op": "lua", "file": "my_mod:hunt.lua", "handler": "onKill", "writes": ["my_mod:flag/hunted"] }` calls `function onKill(e)` in `lua/hunt.lua`, which reads and changes only the records that `reads` and `writes` list. `mod help lua` has everything a handler can call, `check` says what's wrong in it with its line, and `mod fire my_mod:trigger/kill --set my_mod:flag/met` tries it, inside a battle where the event is one of a battle's.

## Traps

- **Objects are gated as their chunk loads**, and a chunk stays loaded while the player is in it or beside it. For something to appear or go as a flag is set nearby, run `world.regate` too, in a node or trigger of its own.
- **What a flag is worked out from can't be set**, and neither can a flag no record has. `links aidyn:flag/978` says what sets and reads one.
- **`party.addExperience` goes to its `member`**, or to the node's speaker with none, and every award counts × 1.5.
- **A new choice in the game's own menu** is three things: nodes with names of the mod's, the menu's `links` with `$append`, and an end: `script.end`, or a link back.
- **Names are short**: about 17 letters for an item or a spell, or the menus cut them.
- **A mod's own models are still, and can be walked through.** Moving ones, sounds and music can't be brought in yet, so use the game's, which can be given new animations. Nearly all have only a number: `pictures chest chests.png --type scene` draws every one that's a chest, with its number, found as `find` finds them, by who or what has them and where they are. `links` on one shows all that has it.
- **Someone may be working on the mod too.** If a save is refused because a file has changed, nothing was written: look at it again, and run the command again. What they've changed in the editor and not saved isn't in the files, and they're asked which to keep.
- **In a shell**, `set` and `add` take a text as it's quoted: `text="I'll find it."`. In PowerShell, pass JSON, a script or Lua as a file saved in UTF-8, not as an argument, which may lose its quotes, or down the pipe, where Windows PowerShell (5.1) makes every é a ?.

More: [making a mod](https://github.com/Aquatakat/hbht/blob/main/docs/modding.md) walks through a whole sample, with Lua and scripted fights, and links to what each system does.
