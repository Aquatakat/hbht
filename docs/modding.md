# Making a mod

**The editor makes one without a line of JSON** (`hbht-editor`): File, New mod, then change any record on its Fields page, or make one with New… ([in the editor](#in-the-editor)). This guide goes through what's made, the files, which you can write by hand as well as or instead: the two are the same mod. **By command**, `hbht-cli mod` makes the same edits for an AI, or for anyone who'd rather type: have yours run `hbht-cli mod help` ([making a mod by command](modding-by-command.md)), with the mod open in the editor if you like, where what it changes shows as it saves and Ctrl+Z takes it back.

A mod is a plugin, a folder of JSON the game loads after the base game. The base game is a plugin too, `aidyn.base`, which the importer writes from your ROM, so everything a mod can change is something you can read there first. This guide walks through the sample mod in [`mods/sample`](../mods/sample), which adds a trainer, a quest, a bounty in Lua and a rebalanced spell. The format itself is [plugins](systems/plugins.md), and each kind of record's fields are in its system's doc.

## In the editor

- **Find a record** in the list, or follow a link to it, and open its **Fields** page. Hover a field for what it does and what the JSON calls it. What's typed is the record's once you leave the box or press Enter, Escape puts back what was there, and Ctrl+Z takes back whole steps. What can't be is refused under the box, and stays until you put it right.
- **What isn't set** is named at the end of each section: click a name to start on it. **Every field** shows them all.
- **A link** shows the name of what it names, and a click opens that. Type on it, or press its arrow, to search for another by name, text or ID, or drop a record on it from the list. The same search makes a new one: type its name and press New.
- **A conversation is written on its Script page**, like a script: [below](#writing-a-conversation).
- **What a trigger or a conversation does** is picked by name, from what can happen there.
- **What you change of someone else's record is marked**, and the arrow beside it sets it back. Changes (F7) lists everything the mod says.
- **The quickest new record is a copy** of one like it: right-click it in the list, or Ctrl+Shift+D with it open.
- **A character** has a page laid out as a character sheet, with their model beside it, and what hangs on them: the shop they keep, what they say and where they stand. *Make a copy…* there makes someone new from them, and *Give them a shop* a shop they keep. A skill left empty can never be learnt, which isn't the same as 0.
- **A shop's stock** is a table, with what each item costs there. *Add an item* stays up as you pick, so type, Enter, type, Enter, and Escape when you're done. The shop opens once its keeper's conversation has an *Open a shop* step, and the page says when nothing opens it yet.
- **The mod's name, version and the mods it needs** are in a panel of their own (F9, or a click on the mod's name at the top). A mod can change and name the records of those it needs, and no others.

**What's on a map is placed by hand**: open a map set or a chunk, and drag someone, an item or a scene onto the ground from the list, or right-click where it goes. Click a thing to pick it, then drag it. The dot on the ring about it changes how far it reaches: how far an enemy chases, someone wanders, or a sound is heard. For a container, a door, a tripwire and the like, and for an enemy that chases, the ground it covers is coloured too: that's where the player has to stand, or how far the enemy goes. A right-click on the ground can also have a new game start there. [Placing on the map](systems/editor.md#placing-on-the-map) has every key.

**Your own pictures, models and sounds** are dropped on the window, or picked with Edit, *Bring in pictures, sounds, models, animations and fonts…* ([your own art](#your-own-art), [sounds and music](#sounds-and-music)).

[Lua](#lua) is written in the editor too. Add a *Call Lua* to a trigger's *Do* or to a conversation's line, type a name for a function and press Ctrl+Enter, and it's made, with what it's given in a comment over it. Functions, records and what `e` has are offered as you type, records by their names; what's wrong is marked and said, with a button where it can be put right, such as a flag the op has to say it changes; and F5 tries it, with no need to play up to the battle it's for.

### Trying it in the game

Right-click the ground on a map and **Play here**. The game opens in a window of its own with the player standing there, with your mod as it is on the screen, saved or not, and without any other mod but those it needs. Change something and press Ctrl+Shift+F5 to be back at the same spot, in a few seconds.

- **To try what comes later**, set the flags on their pages in the editor first, or load a save there: the game starts with the story as the editor's game has it. It starts past the opening, and past any cut-scene of the game's own that begins where you stand.
- **Nothing in it counts.** Your saves and settings are left alone, and what you save in it is gone once it's closed.
- **It won't start with a problem in the mod**, and Problems (F8) has what's wrong. What goes wrong as you play, such as a mistake in a Lua handler, is listed under **The game** (F10).

The Play menu has the rest: from where the editor's game stands (Ctrl+F5), and a new game with its opening.

### Writing a conversation

Make a script with New… and pick **Conversation**, or open someone else's to add to it. It opens on its **Script** page, with the first line ready to type. The drop-down at the top left says what the script is, and changes it: a **cut-scene** has a stage, where you move people and the camera.

1. **Type what's said and press Enter** for the next line, which is by the other one talking. Tab changes who speaks, and a click on the name picks anyone. Shift+Enter breaks a line. Escape when you're done. The box on the right shows each line as the game breaks it.
2. **Ctrl+Enter gives the player a choice** under the line: type it, Ctrl+Enter for the next, then go to each and press Shift+Enter to write what it leads to. Each ends the talk unless you say otherwise: Ctrl+L picks where a line goes on, by what's said there, or back to the choices.
3. **Ctrl+E has something done** as a line is left: a flag set, an item or gold given, a shop or training opened. The rest of it, such as how much gold, is typed at the right.
4. **Ctrl+T puts a test before a line**: if a flag is set, or the party has an item or someone in it. What you write to its right is said where that's so, and the line below where it isn't. A talk that goes by where a quest stands has its tests before its first line, the furthest on at the top.
5. **N writes a note** on a line, and Shift+N on the whole script, for whoever changes it next: "Add your own choices here." The game never shows it.
6. **F5 plays it from the line you're on**, and Space goes on. Write on while it plays: it goes on from where it was. The Play panel has what the talk asks about, such as whether the party has an item or a flag is set, to tick and try each way.

The talk reads down, with what's chosen or what a test holds for beside it. The editor places the cards, and numbers or names the nodes. Delete takes out the line you're on, with what only it led to where it's a choice or a test, and Ctrl+Z brings it back. [Conversations](systems/editor.md#conversations) has every key. What can't be done with a line is grey in its right-click menu: hold the mouse over it to see why. Who says the talk is the npc whose **Script** it is, on the map.

## A plugin

```
sample/
  plugin.json        its ID, name, version and what it depends on
  records/           records and patches, in any files and folders you like
  assets/            pictures and models ([your own art](#your-own-art))
  lua/               Lua handlers, for what records can't say
```

```jsonc
// plugin.json
{ "id": "sample", "name": "Maren the Ranger (sample mod)", "version": "1.0.0", "dependencies": ["aidyn"] }
```

The files are JSON with comments and trailing commas allowed. **Install** a mod by putting its folder, named for its ID (`sample`), in the `plugins` folder of the game's data folder, beside `aidyn.base`: `%LOCALAPPDATA%\HBHT\plugins` on Windows, or wherever `HBHT_DATA` points. Plugins load in dependency order, then by ID; `loadAfter` in the manifest puts yours after another plugin when that one is installed.

## IDs

Every record has an ID, `<namespace>:<type>/<key>`. The base game's keys are its numbers (`aidyn:entity/0x023F` is Alaron, `aidyn:flag/50` a flag, `aidyn:chunk/0/I08` the Overworld's I08 cell). **Your plugin's ID is your namespace, and your keys are names**: `sample:entity/maren`, `sample:flag/asked`, `sample:item/marens_bow`. Two mods can't collide, and none can take a number the base game might use.

Where you add something to a list in someone else's record, such as a map object in a base chunk or a line in a base conversation, you name it the same way, `sample:maren`, and its ID carries the name: `aidyn:mapobject/0/I08/sample:maren`.

To change an ID later, rename the record in the editor (F2) or with `hbht-cli mod rename`. Everything in your mod that names it is changed too. Saved games and other mods aren't, and keep the old ID, so settle on names before you give the mod to anyone.

## New records and patches

A record file holds new records, whole, with your IDs, and patches to anyone's records. A file holds one object or an array of them, of any types.

```jsonc
// A new record: every field the type needs.
{ "id": "sample:flag/asked", "label": "Maren asked for her bow", "journal": "sample:journal/asked" }

// A patch: only the fields it names change.
{ "patch": "aidyn:spell/0x0303", "stamina": 7 }
```

A patch merges field by field: a value replaces, an object merges, `null` removes. Two mods that change different fields of one record both apply. A list whose elements have keys (a chunk's `objects`, a script's `nodes`) merges element by element; any other list is replaced by an array, or edited by list operations that keep what other mods added (`$append`, `$prepend`, `$before`, `$after`, `$remove`). [Plugins](systems/plugins.md#list-operations) has the rules, and [adding to a conversation](systems/plugins.md#adding-to-a-conversation) the edit you'll make most.

To find what to patch by hand, browse the records in the editor, or read the base plugin's files: `records/items.json`, `records/spells.json`, `records/scripts/0x0372.json` and so on. `hbht-cli schema <dir>` writes a JSON Schema for every record type, which editors such as VS Code use to check your files and complete field names as you type, with each field's description.

## The sample mod

### A trainer: `maren.json`, `i08.json`

Maren is a new entity: a name, a portrait, a body (an actor and its size) and a sheet. Her body and portrait are a base Female Commoner's, since a mod can't add models yet. **A trainer teaches what her sheet has above 0, up to her level in it**: Healer 4, Ranger 7, Stealth 5, Missile 8 and Thrown 3. A trainer charges gold unless the entity has `trainsFree`.

She stands in the Overworld's I08, where a new game starts, as an `npc` object added to that chunk by a patch. Every npc wanders from a home node, a `wanderNode` with a small radius, also added there. An npc or an encounter can have a `facing` too, such as `[0, 0, 1]` for toward +z, which they turn back to once they're left alone ([a way to face](systems/wanderers.md#a-way-to-face)). Her `script` is her conversation.

In the editor, **Go to…** and *Where a new game starts* shows the place, and dragging Maren from the list onto the ground makes both, with her conversation if she has one; after that she's picked by a click and dragged where she's wanted ([placing on the map](systems/editor.md#placing-on-the-map)). `hbht-cli mod place sample:entity/maren I08 17,77` does the same. By hand, place things on the ground: a chunk's positions are its own, from its corner, and `hbht-cli mod ground I08 17,77` says how high it is there. The playthrough bot (below) will tell you if something can't be reached.

### Someone lying where they fell

The sample mod has none of this. An npc can be found in a **pose**, which they hold: a body on the ground, or someone who goes on with one thing ([a pose](systems/wanderers.md#a-pose)). It's a field on the `npc`, and `facing` says which way they lie:

```json
{ "type": "npc", "index": "my_mod:fallen", "position": [43.7, -26, 45], "radius": 4, "entity": "my_mod:entity/fallen_guard",
  "home": "aidyn:mapobject/0/M07/my_mod:fallen_post", "flags": "Walks", "script": "my_mod:script/last_words",
  "facing": [0, 0, 1], "pose": { "request": "aidyn:request/9" }, "enabled": { "flag": "my_mod:flag/town_fell" } }
```

- `aidyn:request/9` is Dying: they lie as its fall ends, from the moment they're seen, and the player walks over them. Talking to them starts their `script`, for last words. With `"flags": "Silent"` there's nothing to use, which suits most bodies; the `script` still has to be named, and never plays.
- `"solid": true` has the player and everyone else go round them, where they're otherwise walked over. Mind that a solid body can block an alley.
- **`start` and `stop` are places in the animation**, from 0, its beginning, to 1, its end. With a `start` alone they hold still there: `{ "request": "aidyn:request/4", "start": 0.4 }` is someone caught with a hand out. With both they play from one to the other, over and over: `"start": 0.2, "stop": 0.7`. From 0 to 1 is all of it, someone who can't stop talking. They don't turn to the player or walk off.
- **In the editor**, the button beside either number shows their model there. Drag the handles along the bar under it, or use the arrow keys for a tick at a time; **Loop** gives it a stop. The same button is beside an entity's **Strike**, when their blow lands, and its sounds'.
- **Their model has to have the animation.** Nearly everyone you can fight can die: bandits, companions, monsters. Its town guards and nearly all its townsfolk can't: [make them a fall](#animations), or give a fallen guard the `body` of someone who has one, such as the Human Bandit's (`aidyn:entity/0x021B`). In the editor, **Pose** under the npc's fields offers just what theirs has, and the map shows them in it. `hbht-cli mod check` tells you of a pose that won't show.
- With `enabled`, they're there once the flag is set and their chunk loads, or at once if whatever sets it runs `world.regate` after. Gate the same person standing by the flag's opposite (`"inverted": true`) to have them alive until then.

### A woman at the well

The sample mod has none of this either. Everyone on a map walks round **wander nodes**: from their home to the node its `next` names, and on from there. A node can have an **errand** too, a list of things that whoever comes there does before they go on ([errands](systems/wanderers.md#errands)). Here a woman carries a bucket up to the well on Gwernia's hill, fills it, and comes back down with it. Call the mod `village_life`, or put your own ID for that all through.

**What she carries and does** is three files of your own: a [model](#models) of a bucket and one of the same bucket full, each with its origin at the top of the handle and the bucket hanging below it, and an [animation](#animations) of her filling it, about four seconds long. `hbht-cli mod model aidyn:actor/0x279C woman.glb` writes her out to animate. Bring them in as `bucket.glb`, `full_bucket.glb` and `fill.glb`. The buckets are items, as what's held in a hand is an item's `model`, though nobody will ever have them in their pack. `hangs` keeps them upright by the handle, swaying a little as she walks; without it a thing turns with the hand, as a sword should:

```json
[
  { "id": "village_life:item/bucket", "name": "Bucket", "icon": "aidyn:image/0x0108", "price": 0, "kind": "Misc", "model": "village_life:scene/bucket", "hangs": true },
  { "id": "village_life:item/full_bucket", "name": "Full Bucket", "icon": "aidyn:image/0x0108", "price": 0, "kind": "Misc", "model": "village_life:scene/full_bucket", "hangs": true },
  { "id": "village_life:request/fill", "label": "filling a bucket" },
  { "id": "village_life:entity/goodwife", "name": "Goodwife", "portrait": "aidyn:image/0x0124", "body": { "actor": "aidyn:actor/0x279C", "radius": 0.5, "scale": 1, "height": 1.7 }, "sounds": { "footsteps": "aidyn:footsteps/2" } },
  { "id": "village_life:script/goodwife", "label": "Goodwife", "number": 0, "mode": "Conversation", "nodes": [
    { "index": 0, "kind": "Line", "speaker": "village_life:entity/goodwife", "text": "Up the hill, down the hill. You'd think someone would dig a well at the bottom.", "effect": { "op": "script.end" } } ] },
  { "patch": "aidyn:actor/0x279C", "states": [
    { "index": "village_life:fill", "animation": "village_life:animation/fill", "branches": [{ "chance": 100, "state": 0 }] },
    { "index": 0, "branches": { "$prepend": [{ "request": "village_life:request/fill", "chance": 100, "interrupts": true, "state": "village_life:fill" }] } } ] }
]
```

**Her round** is an `npc` with a home, and a node at each corner of the way:

```json
{ "patch": "aidyn:chunk/0/M07", "objects": [
  { "type": "npc", "index": "village_life:goodwife", "position": [44, -26.02, 45], "radius": 4, "entity": "village_life:entity/goodwife",
    "home": "aidyn:mapobject/0/M07/village_life:door", "flags": "Walks", "script": "village_life:script/goodwife" },
  { "type": "wanderNode", "index": "village_life:door", "position": [44, -26.02, 45], "wanderRadius": 1, "wait": 60, "flags": "Move", "next": ["aidyn:mapobject/0/M07/village_life:up1"],
    "errand": [
      { "op": "actor.putAway", "entity": "hbht:who/subject" },
      { "op": "script.wait", "ticks": 240 },
      { "op": "actor.hold", "entity": "hbht:who/subject", "item": "village_life:item/bucket" } ] },
  { "type": "wanderNode", "index": "village_life:up1", "position": [54, -25.29, 42.2], "wanderRadius": 1, "flags": "Move", "next": ["aidyn:mapobject/0/M07/village_life:up2"] },
  { "type": "wanderNode", "index": "village_life:up2", "position": [58.5, -24.36, 42.2], "wanderRadius": 1, "flags": "Move", "next": ["aidyn:mapobject/0/M07/village_life:up3"] },
  { "type": "wanderNode", "index": "village_life:up3", "position": [65.5, -21.54, 36.8], "wanderRadius": 1, "flags": "Move", "next": ["aidyn:mapobject/0/M07/village_life:up4"] },
  { "type": "wanderNode", "index": "village_life:up4", "position": [72.6, -19.78, 36.6], "wanderRadius": 0.5, "flags": "Move", "next": ["aidyn:mapobject/0/M07/village_life:up5"] },
  { "type": "wanderNode", "index": "village_life:up5", "position": [72.7, -19.46, 41], "wanderRadius": 1, "flags": "Move", "next": ["aidyn:mapobject/0/M07/village_life:beside_well"] },
  { "type": "wanderNode", "index": "village_life:beside_well", "position": [72.3, -18.97, 46.6], "wanderRadius": 0.4, "flags": "Move", "next": ["aidyn:mapobject/0/M07/village_life:well"] },
  { "type": "wanderNode", "index": "village_life:well", "position": [74, -18.9, 48.5], "wanderRadius": 1, "flags": "Rotate", "next": ["aidyn:mapobject/0/M07/village_life:down1"],
    "errand": [
      { "op": "actor.animate", "entity": "hbht:who/subject", "request": "village_life:request/fill" },
      { "op": "actor.hold", "entity": "hbht:who/subject", "item": "village_life:item/full_bucket" } ] },
  { "type": "wanderNode", "index": "village_life:down1", "position": [72.1, -19.47, 41], "wanderRadius": 1, "flags": "Move", "next": ["aidyn:mapobject/0/M07/village_life:down2"] },
  { "type": "wanderNode", "index": "village_life:down2", "position": [72.6, -19.78, 36.6], "wanderRadius": 0.5, "flags": "Move", "next": ["aidyn:mapobject/0/M07/village_life:down3"] },
  { "type": "wanderNode", "index": "village_life:down3", "position": [65.3, -21.56, 36.2], "wanderRadius": 1, "flags": "Move", "next": ["aidyn:mapobject/0/M07/village_life:down4"] },
  { "type": "wanderNode", "index": "village_life:down4", "position": [58.3, -24.32, 41.4], "wanderRadius": 1, "flags": "Move", "next": ["aidyn:mapobject/0/M07/village_life:down5"] },
  { "type": "wanderNode", "index": "village_life:down5", "position": [53.8, -25.26, 41.5], "wanderRadius": 1, "flags": "Move", "next": ["aidyn:mapobject/0/M07/village_life:door"] }
] }
```

- **`next`** is where they go from a node, straight, so every turn of the way needs a node, with a small `wanderRadius` where it's round a wall: they turn as soon as they're that near. A `wait` is in ticks, 60 a second, and counts from the end of the errand. With no `wait` they walk on without stopping.
- **A `Rotate` node** is turned to and not walked to. Hers is in the middle of the well, so she turns to it from the node beside it, and has her errand once she faces it.
- **An errand's steps** come one after another: play an animation and see it through (`actor.animate`), take something up (at another size, with `"scale": 0.6`, if it would drag along the ground) or put it away, wait, turn to a mark (`actor.face`), make a sound, set or clear a flag. `hbht:who/subject` is whoever has come. With `"continues": true` an animation is kept up instead, over and over, while they do the rest and wait, which is how a smith goes on hammering.
- **Have the round come right from home.** Whoever's chunk loads is back at their home node, wherever they had got to. They're found there as its errand leaves them, so hers ends with the empty bucket in her hand. A flag that's set on the round is cleared at home the same way.
- **She isn't in the way of being talked to.** Talked to in the middle, she turns to the player, and afterward goes back to what she was at from its start.
- **Anyone with arms can do it.** Everyone in the game who has a pair can hold things, and nothing need be said about their hands. For a creature that hasn't, `hbht-cli mod check` says so, as it does of an animation their model hasn't got. [Hands](#hands) is how to say or change where something's held.
- **Nothing happens far from the player.** People stand still beyond 30 or so from where he is, and go on when he's near.

**In the editor**, put her on the map, and with her picked, right-click and choose *Where they go next…* and click on the ground. That puts a node there and picks it, so the next corner is the same again, and the last leads back home. A node's **Errand** is in its form, and one that has one is marked with a white middle. By command, `hbht-cli mod walk "M07 44,45" "M07 72.3,46.6" --corners` says where the way turns, and each node is `hbht-cli mod place wanderNode "M07 54,42" --after` the one before.

**Something at a time of day** needs no more than a flag that's worked out from it:

```json
{ "id": "village_life:flag/evening", "label": "Evening or night", "formula": { "kind": "Check", "operation": "Greater", "operand": 2, "check": { "op": "check.world", "value": "PartOfDay" } } }
```

The parts of the day count from 0: morning, midday, afternoon, evening and night. An npc with `"enabled": { "flag": "village_life:flag/evening" }` is there from six in the evening to six in the morning, and one with `"inverted": true` in that is there the rest of the day. So two npcs with rounds of their own are one person who's at the well by day and by the fire at night. Who's there is looked at as their chunk loads, and again whenever something runs `world.regate`, which an errand's step can: with that on the round of someone nearby, they change over while the player is about, though all at once.

### A quest: `quest.json`, `maren-talk.json`, `k08.json`

The quest's state is flags. A flag needs a record for anything to name it; one with a `journal` adds that journal entry when it's set. Her bow is a new item, a weapon of the Missile skill.

Her conversation is a script: nodes from 0, each a `Line` (shows its text, runs its `effect` as it's left, goes to its one link), an `If` (tests its `condition`: 1 goes to the first link, anything else the second) or a `Menu` (offers its links as choices). Its opening `If`s go by the quest's flags: met, asked, returned. Ops such as `flag.set`, `check.item`, `party.addGold`, `party.addExperience` and `training.open` are listed in [scripts](systems/scripts.md#the-ops). An empty `Line` with only an effect runs one more op, as the base game does.

The bow is in a chest in K08, two chunks on, which is there once she's asked (`"visible": { "flag": "sample:flag/asked" }`) and holds the bow (`item`). Its look is a separate `scene` object with a base chest's models, linked to the container both ways, as the base game's chests are. Dropping the bow on the editor's map and picking *In a chest* makes both, and the flag that it's been opened. Once the chest is given its `visible`, a button over its fields gives its look the same.

### A bounty in Lua: `bounty.json`, `lua/bounty.lua`

Once Maren has her bow back, she pays for every beast the party kills: more for a bigger one, double in a battle's first two rounds. A trigger can't say that without one trigger per beast and round, so a trigger calls Lua instead. `bounty.json` is a trigger on `combatant.died` whose `if` asks for an enemy and the `returned` flag, and whose `do` is one `lua` op. `lua/bounty.lua` looks the dead beast up in a table, pays, says so in the battle's log, sets the flag for that kind of beast, and the first time one whose journal entry tells of the bounty. [Lua](#lua) below says how it works.

### Two menus: `ledger.json`, `tally.json`, `lua/tally.lua`

Asked how the hunt goes, Maren shows her **ledger**: an open book, with every beast she pays for on the left and a page on the one that's picked on the right. It's a [menu of the mod's own](#menus), which `menu.open` brings up as the effect of a line in her conversation. A handler in `lua/bounty.lua` fills it from the table that pays the bounties, so a beast that's added there is in the book too.

While the player walks about, a small **tally** in the corner says how many kinds have been brought down. It's shown beside the game's HUD and not in its place, so other mods' are there as well. The player can hide it, by a key or in the options, and its count is a few lines of [Lua of the menu's own](#menus).

`hbht-cli mod play --open sample:menu/ledger --set sample:flag/returned,sample:flag/bagged_wolf` has a look at both at once.

### A rebalance: `dragon-flames.json`

In 1.0, Dragon Flames does what Lightning does for 10 Stamina against 3. The patch sets its Stamina and description, and replaces its one effect with one whose dice grow with its rank. It uses list operations rather than an array, so an effect another mod adds to the spell stays.

## A companion

Someone who can join is an entity with a `sheet` and a `member`: three flags of yours, set as they join, leave and die, and `kept` to have them come back as they left. The party has room for four, so if it's full, someone has to leave before anyone can join. Each companion's mod has a short script that asks its own companion, and **one shared script runs them all**. Any recruiting scene can run the shared script, and no scene has to know who might be in the party.

### The shared script, and a scene that runs it

These are a mod called `camp`'s:

```jsonc
[ // Runs each companion's script until there's room. The list is empty here: each companion's mod adds its own script to it.
  { "id": "camp:script/make_room", "number": 0, "mode": "Conversation", "nodes": [
    { "index": 0, "kind": "Line", "effect": { "op": "script.call", "scripts": [], "stopWhen": { "op": "check.partySize", "between": { "min": 0, "max": 3 } } } } ] },

  { "id": "camp:script/ivo_joins", "number": 0, "mode": "Cutscene", "entities": ["aidyn:entity/0x023F", "camp:entity/ivo"], "nodes": [
    { "index": 0, "kind": "Case", "speaker": "camp:entity/ivo", "text": "I'd come along, {player}, if you've room.", "condition": { "op": "check.partySize" }, "links": [1, 3], "setup": [
      { "op": "actor.spawn", "entity": "camp:entity/ivo", "mark": 2001 }, { "op": "actor.spawn", "entity": "hbht:who/leader", "mark": 2002 },
      { "op": "actor.spawn", "entity": "hbht:who/companion/1", "mark": 2003 }, { "op": "actor.spawn", "entity": "hbht:who/companion/2", "mark": 2004 },
      { "op": "actor.spawn", "entity": "hbht:who/companion/3", "mark": 2005 }, { "op": "camera.lookAt", "entity": "camp:entity/ivo" } ] },
    // Three or fewer, so there's room.
    { "index": 1, "kind": "Line", "selects": { "min": 0, "max": 3 }, "speaker": "camp:entity/ivo", "text": "Then I'm with you.", "effect": { "op": "party.addMember", "entity": "camp:entity/ivo" }, "links": [2] },
    { "index": 2, "kind": "Line", "effect": { "op": "script.end" } },
    // Four, so they're asked. Then it looks again.
    { "index": 3, "kind": "Line", "selects": { "min": 4 }, "effect": { "op": "script.call", "scripts": ["camp:script/make_room"], "about": "camp:entity/ivo" }, "links": [4] },
    { "index": 4, "kind": "Case", "speaker": "camp:entity/ivo", "text": "What's it to be?", "condition": { "op": "check.partySize" }, "links": [1, 5] },
    { "index": 5, "kind": "Line", "selects": { "min": 4 }, "speaker": "camp:entity/ivo", "text": "Another time, then.", "effect": { "op": "script.end" } } ] } ]
```

- **`script.call` runs the scripts in its `scripts`, in order.** Each plays from its start to its end. After the last one, the talk carries on from the line that called them.
- **`stopWhen` is checked before each script.** Once it's true, the scripts that are left don't play. Here that's once the party has three or fewer. A number needs `between`, the lowest and highest that count.
- **An empty list is fine.** Nothing plays, and the talk carries on.
- **`about` is whom the scripts are about**, here the person who'd like to join. The scripts call them `hbht:who/subject`, and `{subject}` in a text is their name. `make_room` doesn't say whom its own scripts are about, so they're about Ivo too.
- **A scene names the party by their places**, `hbht:who/leader` and `hbht:who/companion/1` to `/3`, in a text `{player}` and `{companion1}` to `{companion3}`. Three marks do for everyone, and a place with no one in it is passed over, with all it would have said or done. Whoever leaves keeps their place until the scene ends, so they can still be spoken to.
- **The marks** are `referencePoint`s in the chunk where it's staged, which an npc's or a script object's `script` starts it in. Give each a `mark` that no other in the chunk has, or the first of the two is taken: the base game's go up to 1057, in I08, so from 2001 is safe.

### A companion's own script

Tam's mod needs `camp` in its `dependencies`. It has a script that asks him, and adds that script to the shared list:

```jsonc
[ { "id": "tam:entity/tam", "name": "Tam",
    "member": { "joined": "tam:flag/joined", "left": "tam:flag/left", "died": "tam:flag/died", "kept": true },
    /* portrait, body and sheet, as Maren's */ },
  { "id": "tam:flag/joined" }, { "id": "tam:flag/left" }, { "id": "tam:flag/died" },

  { "id": "tam:script/ask_tam", "number": 0, "mode": "Conversation", "nodes": [
    // If he isn't in the party, there's nowhere else to go, so the script is done.
    { "index": 0, "kind": "If", "condition": { "op": "check.member", "entity": "tam:entity/tam" }, "links": [1] },
    { "index": 1, "kind": "Menu", "speaker": "tam:entity/tam", "text": "Shall I make room for {subject}?", "links": [2, 5] },
    { "index": 2, "kind": "Line", "speaker": "hbht:who/leader", "text": "If you would, Tam.", "links": [3] },
    { "index": 3, "kind": "Line", "speaker": "tam:entity/tam", "text": "Until next time, then.", "effect": { "op": "party.removeMember", "entity": "tam:entity/tam" }, "links": [4] },
    { "index": 4, "kind": "Line", "effect": { "op": "script.end" } },
    { "index": 5, "kind": "Line", "speaker": "hbht:who/leader", "text": "No, stay.", "effect": { "op": "script.end" } } ] },

  { "patch": "camp:script/make_room", "nodes": [ { "index": 0, "effect": { "scripts": { "$append": ["tam:script/ask_tam"] } } } ] } ]
```

- **Add to the list with `$append`**, so that another mod's companion is asked as well as yours. They're asked in the order the mods load.
- **Start with a test** for whether they're in the party.
- **End each answer with `script.end`.** After a menu, a line that leads nowhere goes back to the menu.
- **The script doesn't have to say how it went.** If Tam left, there's room, so `stopWhen` is true and no one else is asked.
- If a companion would never go, write a script that only says so. If a companion has no script in the list, they aren't asked and they stay. That's so of the base game's own companions until a mod writes theirs, and the base game's own recruiting scenes ask in their own way, about their own.

In the editor, right-click a line and choose **Run a script…** to pick a script or make a new one. Do it again to add another. The card lists them, and a click opens one. The right-click menu also moves them, takes them off the list, and has **Stop early if…**: pick *How many are in the party*, and it's set to stop once there's room. In another mod's script those are a patch, as above. The places are at the top wherever you pick who speaks. `hbht-cli mod talk camp:script/ivo_joins --join aidyn:entity/0x0243,tam:entity/tam,aidyn:entity/0x024C --choose 1` plays it as text with a full party. [Scripts](systems/scripts.md#calling-a-script) has the whole of how they work.

## A cut-scene where things happen at once

Lines come one after another. To have something go on whatever line is being read, start a **side track**: nodes of the same script, or another cut-scene, that run beside the talk. Here the camera goes slowly round two who talk, for as long as the player takes, and townsfolk run past behind them.

```jsonc
[ { "patch": "aidyn:chunk/0/I08", "objects": [
    { "type": "referencePoint", "index": "road:alaron", "position": [15.8, -20.7, 77], "radius": 1, "mark": 2001, "key": "" },
    { "type": "referencePoint", "index": "road:brenna", "position": [18.2, -20.7, 77], "radius": 1, "mark": 2002, "key": "" },
    { "type": "referencePoint", "index": "road:camera", "position": [17, -18.6, 72.4], "radius": 1, "mark": 2003, "key": "" },
    { "type": "referencePoint", "index": "road:close", "position": [17.6, -18.9, 75.4], "radius": 1, "mark": 2004, "key": "" },
    { "type": "referencePoint", "index": "road:here", "position": [29, -20.6, 80.5], "radius": 1, "mark": 2005, "key": "" },
    { "type": "referencePoint", "index": "road:there", "position": [15, -20.7, 82], "radius": 1, "mark": 2006, "key": "" },
    // It plays as the player walks up.
    { "type": "script", "index": "road:stage", "position": [17, -20.7, 77], "radius": 4, "tangible": true, "plays": "road:script/talk", "stage": "aidyn:chunk/0/I08", "marks": 0, "label": "The road" } ] },

  { "id": "road:script/talk", "number": 0, "mode": "Cutscene", "entities": ["aidyn:entity/0x023F", "aidyn:entity/0x0243", "aidyn:entity/0x022F"], "nodes": [
    { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "Something's wrong. They're all running for the gate.", "links": [1], "setup": [
      { "op": "actor.spawn", "entity": "aidyn:entity/0x023F", "mark": 2001 }, { "op": "actor.spawn", "entity": "aidyn:entity/0x0243", "mark": 2002 },
      { "op": "actor.face", "entity": "aidyn:entity/0x023F", "mark": 2002 }, { "op": "actor.face", "entity": "aidyn:entity/0x0243", "mark": 2001 },
      { "op": "actor.spawn", "entity": "aidyn:entity/0x022F", "mark": 2005 },
      { "op": "camera.cutTo", "mark": 2003 }, { "op": "camera.lookAt", "entity": "aidyn:entity/0x023F", "and": "aidyn:entity/0x0243" },
      { "op": "track.start", "track": "camera", "node": 10 }, { "op": "track.start", "track": "folk", "node": 20, "loops": true } ] },
    { "index": 1, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Then we'd best be there before they shut it.", "links": [2] },
    { "index": 2, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "And if they won't have us in?", "links": [3] },
    // The cut takes the camera from the track.
    { "index": 3, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "They will.", "effect": { "op": "script.end" }, "setup": [
      { "op": "track.stop", "track": "folk" }, { "op": "camera.cutTo", "mark": 2004 }, { "op": "camera.lookAt", "entity": "aidyn:entity/0x023F" } ] },

    // The camera: once round in 40 seconds, on and on.
    { "index": 10, "kind": "Line", "setup": [ { "op": "camera.goRound", "entity": "aidyn:entity/0x023F", "and": "aidyn:entity/0x0243", "degrees": 360, "ticks": 2400, "loops": true } ] },
    // The townsfolk: past and back, and over again.
    { "index": 20, "kind": "Line", "effect": { "op": "actor.runTo", "entity": "aidyn:entity/0x022F", "mark": 2006 }, "links": [21] },
    { "index": 21, "kind": "Line", "effect": { "op": "actor.runTo", "entity": "aidyn:entity/0x022F", "mark": 2005 } } ] } ]
```

- **A side track stages, and that's all.** It moves people and the camera, plays animations and sounds, and waits. Whatever is said, asked or changed in the game goes in the talk, as how far a track has got is up to how fast the player reads.
- **Something three seconds in** is a track that waits first: a node with the effect `{ "op": "script.wait", "ticks": 180 }`, then the one that does it. A second is 60 ticks. A door in a cut-scene is someone to spawn, an entity whose `body` has a door's `actor`, such as `aidyn:actor/0x0CD9`, and `{ "op": "actor.animate", "entity": "road:entity/door", "request": "aidyn:request/2" }` opens it.
- **Two at the same moment**: give each a track. Where they're to meet, one's node has the setup `{ "op": "track.signal", "signal": "he's there" }` and the effect `{ "op": "track.wait", "signal": "she's there" }`, and the other's the same the other way round.
- **To hold the talk** until a track is done, end a line on `{ "op": "track.wait", "track": "folk" }`.
- **To have someone vanish, or appear**, fade them: `{ "op": "actor.fade", "entity": "aidyn:entity/0x022F", "ticks": 60 }` in a line's setup takes a second, with their shadow and what they hold. `"alpha": 255` brings them back, and 128 leaves them half seen through. With no `ticks` it's at once, so in the setup that spawns someone it has them come in unseen. The talk goes on meanwhile; a `script.wait` of as many ticks waits for it.
- **To have someone look at something**, turn their head: `{ "op": "actor.look", "entity": "aidyn:entity/0x0243", "at": "aidyn:entity/0x023F" }` in a line's setup has Brenna look at Alaron, and go on looking as he walks about, whatever else she's doing. `"mark": 12` in place of `at` is a mark of the stage. `"turn"`, `"nod"` and `"tilt"` move it from there, or by themselves from how she's holding it, in degrees: to her right, down, and toward her right shoulder, or the other way for less than 0. A small tilt says a lot. `"ticks"` is how long she takes to come to it, 20 if you leave it out. The same op with only the `entity` has her stop. For someone of your own whose eyes turn, `"eyesOnly": true` is a glance: the eyes go and the head stays.
- **To have someone smile**, or look angry or sad, in a line's setup: `{ "op": "actor.express", "entity": "mymod:entity/mira", "expression": "hbht:expression/smile" }`. They keep it through what they do and say until you give them another, or the op with only the `entity`, which takes it off. `"strength": 0.5` is half of it, and `"ticks"` how long it takes to come, 15 if you leave it out. This one works in an ordinary conversation as well, for whoever's talked to and for `hbht:who/leader`. It's only for models of your own that [have a face](#a-face): the game's own have theirs painted on.
- **Whoever moved someone last has them**, and the camera too. Stop a track to have its people stand.
- **`camera.goRound`** goes from where the camera is. `distance` and `height` have it come nearer or rise on its way, and fewer `degrees` over the `ticks`, with no `loops`, is one sweep that ends.
- **Only cut-scenes have these.** In a conversation the world goes on by itself, and the camera is the game's.

In the editor, a new cut-scene has no place yet: **Pick a spot on the map…** beside its script gives it one, and **Have it start here** puts its start there. The scene is beside the script at the line you're on, through its camera and from outside, with its marks' numbers. Go through the lines with the arrow keys, F6 has the other view large, and F5 plays it. What's in red is wrong or missing: a mark, someone who hasn't come in or has no ground to stand on, a camera. If the line needs something, such as someone in the party, it says what it supposed ([more](systems/editor.md#a-cut-scene-on-its-stage)). Right-click a line for *Start a side track*. `mod talk` reads the scene as text and says what ran beside it. [Scripts](systems/scripts.md#tracks) has the whole of how they work.

**To set a shot**, press F6 for the view from outside and fly to where the camera should be, as on the map. Then press **Use this view**, or F4, and the line's camera is there. The marks are made and numbered for you. Beside the button is what it will be aimed at: someone in the middle of the view, whom the shot goes with if you move them later, or else that spot. A double-click on someone looks straight at them.

**To move someone**, click them in that view and then drag them; marks are moved the same way, and raised by the dot over them. If another line uses the same mark, you're asked whether to move it for all of them or give this line its own. A mark that's missing has a button that makes it where you're looking. A scene that's staged in two places needs its marks in both, and the editor says where one is still to be made. Ctrl+Z takes back any of it ([more](systems/editor.md#changing-it-there)).

## Putting a cinematic together

Make a cinematic with New…, or open one of the game's. It opens on its **Timeline**.

1. **Make its flag** with the button at the top. It's set once the cinematic has been seen, and a trigger or a talk can test it.
2. **+ Shot** offers every shot that any cinematic has. Each has its own scene, people and camera, which can't be changed here. The first it offers is a new one, [a shot of your own](#a-shot-of-your-own). Drag shots along to put them in order.
3. **Put the playhead where you want something** by dragging in the ruler, then press C to write a caption or F for a fade. Drag either to move it, and its ends to stretch it.
4. **The circles on the Music lane** have one piece go on through a cut, or start again after it. A double-click on a piece picks another.
5. **The circles where two shots meet** have the later one dissolve in from the one before, over a second. Drag either end of the dissolve for longer or shorter, and Delete has it be a cut again. Both shots go on moving through it, and the cinematic is that much shorter.
6. **Space plays it** from the playhead, with its music.

What's in red never shows, as it's set to start after its shot has ended: drag it back over the shot. Ctrl+Z takes back any of it. [The timeline](systems/editor.md#a-cinematics-timeline) has every key. Play one from a trigger with the `cinematic.play` op.

**In the file** a dissolve is `"dissolve": 60` on the shot that comes in, in ticks. On the first shot it's from the game as it was: from the last picture of the cut-scene whose end plays the cinematic, by a trigger on `script.ended`, so that someone in a doorway goes over into a memory. After the last shot the game always comes back from black.

## A shot of your own

A cinematic's shot can be one you compose, of the game's own places and people. It's a record of its own, a `shot`, and the cinematic says when it's on and for how long, with its music, captions and fades as for any other.

**In the editor,** **+ Shot** and then *A new shot…* asks where it is, a chunk of the map or a scene, and opens on something there. To set its camera, put the playhead where you want it, drag the picture until it's as it should be, and press **Set the camera**, or F4. The line under the picture says what that will do: a new key, or a change to the one that's there, aimed at someone in the middle of the view or else at that spot. Do the same further on and the camera goes from the one to the other. On the **Camera** lane, drag a key to another time, or press 1, 2 or 3 for it to be come to gently, steadily or by a cut. F6 shows the place from outside, where a key is clicked and then dragged, and raised by the dot over it. Its hour, weather and the flags it supposes are beside the picture, under **The shot** ([more](systems/editor.md#a-composed-shots-camera)). 

**Its people** come in by **+ Someone**, and things by **+ Thing**: look at the ground where they're to stand, and pick them. Click one to choose them. Then put the playhead where they're to set off, look at where they're to go, and press **Send there**, or B: the line under the picture says when they'll be there at their own walk. **Do…** has them do something at the playhead, which you see as you go down the list, and **Hold…** puts something in their hand. Each has a row under the camera's lane, where all of that can be dragged to another time. From outside, F6, a click and a drag on one of their marks moves it, and the dot beside it turns them. Shift with a click chooses several, to be sent and moved together ([more](systems/editor.md#a-composed-shots-cast)).

**Fires, bursts and the weather** come in by **+ Effect** and **Weather**, at the playhead ([below](#fire-weather-and-lightning)).

In the file it's this:

```jsonc
// records/farewell.json. The shot starts at tick 0, and 60 ticks are a second.
[
  { "id": "gate:flag/seen", "label": "Seen the farewell" },
  { "id": "gate:cinematic/farewell", "name": "The farewell", "done": "gate:flag/seen", "shots": [
    { "shot": "gate:shot/farewell", "length": 420, "captions": [ { "start": 240, "end": 400, "text": "You'll want a coat, {player}." } ] } ] },
  { "id": "gate:shot/farewell",
    "place": { "chunk": "aidyn:chunk/0/I08", "hour": 7, "weather": "Fog" },
    // What the shot needs to be so, whatever has happened in the game.
    "supposes": { "gate:flag/seen": false },
    "cast": [
      // She comes along the road in three seconds, and turns to him. The height is only to say which floor: she's put on it.
      { "key": "brenna", "entity": "aidyn:entity/0x0243",
        "path": [
          { "tick": 0, "position": [22.6, -20, 78.6] },
          { "tick": 180, "position": [17.4, -20, 77], "facing": [-1, 0, 0] } ],
        "cues": [ { "tick": 240, "request": "aidyn:request/4", "mode": "Repeated" } ] },
      { "key": "leader", "entity": "hbht:who/leader", "path": [ { "tick": 0, "position": [15.8, -20, 77], "facing": [1, 0, 0] } ] },
      // Only there with a second companion in the party.
      { "key": "friend", "entity": "hbht:who/companion/2", "path": [ { "tick": 0, "position": [15.2, -20, 78.4], "facing": [1, 0, 0] } ] } ],
    "camera": { "path": [
      { "tick": 0, "position": [14, -18.2, 74], "aimAt": "brenna" },
      { "tick": 180, "position": [16, -18.8, 74], "aimAt": "brenna" },
      // Straight to him, nearer and closer in.
      { "tick": 300, "position": [17.8, -19, 76.2], "aimAt": "leader", "fov": 30, "cut": true } ] } }
]
```

- **A key says what's so by its tick,** and what it leaves out goes on between the keys that say it. So the camera can move by some keys and zoom by others, and another mod can change one key of yours.
- **Places are in the chunk's own coordinates,** as its map objects' are: the map shows them as you point at it.
- **Walking.** From one position to the next they walk, or run if that's nearer the speed, and their feet keep to the ground. At their own pace nobody's steps are hurried: Alaron walks 1.4 a second and runs 4.2, and Brenna 1.9 and 5.5. `"flies": true` has someone go through the air.
- **`model`** in place of `entity` puts in a thing: an actor, or a scene, whose cues name one of its animations with `animation`.
- **`mode`** is what comes after an animation: `Once` has them stand again, `Repeated` goes on till the next cue and `Held` leaves them as it ended.
- **Stepping back,** staggering or being shoved is an animation of your own: walking, they always face the way they go. One that ends somewhere else than it began takes them there, and they go on from there ([how](#a-step-back)). `"carries": "Always"` on a cue takes them along with one that comes back again, such as a blow that sends them reeling, and `"Never"` plays any on the spot.
- **`holds`** puts an item in their hand: `[ { "tick": 60, "item": "aidyn:item/0x0710" } ]`, and with no `item` puts it away. `"scale": 1.5` has it half as big again, as `actor.hold`'s does in a cut-scene.
- **`looks`** turns their head: `[ { "tick": 40, "at": "brenna" }, { "tick": 200, "nod": 15, "ticks": 30 }, { "tick": 260 } ]` has them look at someone in the cast from tick 40, hang their head at 200, and stop at 260. It can be a `position` too, in place of `at`, and has `turn`, `tilt` and `eyesOnly` as `actor.look` does in a cut-scene.
- **`expressions`** are what's on their face, for a model of your own that [has any](#a-face): `[ { "tick": 40, "expression": "hbht:expression/smile" }, { "tick": 200 } ]` has them smile from tick 40 and stop at 200. `strength` and `ticks` are as in `actor.express`.
- **The camera shakes** by `shakes`, beside its `path`: `"shakes": [ { "tick": 60, "length": 90, "strength": 2.5, "speed": 4 } ]` is the ground shaking for a second and a half. `strength` is how far it turns the view, in degrees, and `speed` how many times it swings in a second. A ship in a storm is about 4 and 0.2, and a camera held by hand 0.6 and 0.4. It comes in and dies away by itself. In the editor K puts one in, Up and Down make it stronger or weaker, and its bar is dragged.
- **The camera** eases from key to key. `"easing": "None"` has it come to one in a straight line at one speed, `cut` has it there at once, and `roll` leans it. One aimed at someone who isn't in the party is passed over.
  A move with more in it than keys give can be [made in Blender](#a-camera-moved-in-blender).
- **A tick before 0** is before the shot starts, for someone who's walking already in its first picture.

The shot plays the same each time, and nothing in the game changes but the cinematic's `done` flag. `mod check` says what's wrong with one, such as a key past its end. [What's heard in it](#sounds-in-a-cinematic) is its place, its cast and its weather, and what you put in. [Cinematics](systems/cinematics.md#composed-shots) has the whole of it.

### Fire, weather and lightning

**In the editor,** look at the ground where something's to burn, or choose someone for it to be on, and press **+ Effect**, or J. The list has the game's fire and explosion, and what every spell, potion and flask shows, by its name; each is played in the picture as you come to it. What you pick is a bar on the **Effects** lane: drag it to another time, or its end to have it go on for longer. B puts it where you're looking, H on someone of the cast, and Up and Down have it be larger or smaller. From outside, F6, it's a star to drag, with a dot over it to raise it. **Weather**, or L, has rain, a storm, snow, fog, a clear sky or a wind come on from the playhead, over three seconds, or lightning strike there. Two keys on the **Weather** lane say when it begins to and when it has. The two lanes are only there once there's something on them ([more](systems/editor.md#a-shots-effects-and-weather)).

In the file they're beside the shot's `cast` and `camera`:

```jsonc
"effects": [
  // A camp fire that's burning already in the first picture. It gives light.
  { "key": "camp", "effect": "aidyn:explosion/0", "part": "Fire", "tick": -120, "length": 2000, "position": [18.6, -20.7, 75.4], "scale": 0.6 },
  // Flames on her, that go with her.
  { "key": "spell", "effect": "aidyn:actor/0x1C55", "tick": 200, "on": "brenna" },
  { "key": "chimney", "effect": "gate:emitters/smoke", "tick": -240, "length": 2000, "position": [20, -20.4, 79] } ],
"weather": {
  // It's as the place's weather has it till 120, and a storm by 300.
  "path": [
    { "tick": 120, "weather": "Fog" },
    { "tick": 300, "weather": "Rain", "hard": 3, "wind": 0.8, "windToward": [1, 0, 0], "gusts": 0.7 } ],
  "lightning": [ { "tick": 330 }, { "tick": 338 } ] }
```

- **`effect`** is the game's explosion, `aidyn:explosion/0`, whose `part` is its `Fire` or its `Burst` of sparks, or without one all of it; the actor that a spell, a potion or a flask plays, which its record names; or emitters of your own.
- **Where:** a `position` in the shot's coordinates, or `on` someone or something of the cast, by their key. With both, the position is how far from them, turned as they are: `[0, 1.6, 0]` is over their head. `toward` is whom a spell flies to.
- **How long:** with no `length` it plays once, as in the game. With one, it goes on for that many ticks: a fire burns, and what's over sooner begins again. Then what's in the air dies away.
- **The weather** goes evenly from one key to the next, and `cut` has it be so all at once. `hard` is how hard it falls: 1 is the hardest that the game has, which hardly shows from close by, and 4 the most there is. `wind` is from 0 to 1, the game's strongest, toward `windToward`; it slants the rain and takes the clouds with it, and `gusts`, from 0 to 1, have it come and go. Trees and sails don't move in it. Under a roof, where the game has no sky, there's no weather.
- **Lightning** lights everything up for a moment. Two or three strokes a few ticks apart look like one that flickers.

**Smoke, sparks or a fountain of your own** are an `emitters` record:

```json
[ { "id": "gate:emitters/smoke", "emitters": [ {
  "flags": "Fade, Scales", "texture": "aidyn:texture/0x0000",
  "lifetime": 600, "interval": 6, "particleLifetime": 240,
  "position": [0, 0, 0], "spawnJitter": 0.1, "direction": [0, 1, 0], "speed": 1.4, "velocityJitter": 0.3,
  "minScale": 0.6, "maxScale": 0.9, "endScale": 3,
  "minColor": [90, 90, 95, 220], "maxColor": [130, 130, 135, 255], "fadeColor": [130, 130, 135, 0],
  "locator": { "index": 0, "scene": 0 }, "target": { "index": 0, "scene": 0 }, "targetPosition": [0, 0, 0],
  "acceleration": [0, 0, 0], "accelerationChange": [0, 0, 0], "acceleration2": [0, 0, 0], "acceleration2Change": [0, 0, 0] } ] } ]
```

It gives off one particle every `interval` ticks for `lifetime`, or `burst` of them at once. Each leaves along `direction`, with a `speed` of 1 going about a third of a unit in a second, and lives for `particleLifetime`, over which `Fade` has it go to `fadeColor` and `Scales` to `endScale`. `acceleration`, times `accelerationScale`, is added to its speed each tick, which is how sparks fall. Its picture is a `texture`, the game's or [your own](#pictures). + Effect lists it under your mods' own. All of a record's emitters start at once, where the effect is; an emitter's `delay` has it wait.

### Sounds in a cinematic

**A shot you compose is heard by itself**: rain as hard as it falls, thunder after lightning, footsteps by the ground, voices and weapons as people are struck or swing, explosions and spells, and what the place sounds like. In the editor Shift+X turns any of them off, and in the record it's `"silent": { "place": true }`, with `rain`, `thunder`, `steps`, `voices`, `effects` and `place`. `"silent": true` on one of the cast is for theirs. Lightning's thunder comes three quarters of a second after it: `{ "tick": 330, "thunder": 180 }` has it three seconds off, and softer.

**Any other sound** goes in with **+ Sound**, or X, at the playhead. The list says what each is, by what plays it in the game, and plays it as you come to it. It works in the game's own shots too. In the record it's in the cinematic's shot, beside `captions`:

```jsonc
{ "shot": "gate:shot/farewell", "length": 420, "sounds": [
  // Once, for as long as it lasts.
  { "sound": "aidyn:sequence/0x0729", "start": 90, "on": "brenna" },
  // Over and over for five seconds, at half its loudness, coming in and dying away.
  { "sound": "aidyn:sequence/0x0575", "start": 0, "length": 300, "volume": 0.5, "fadeIn": 60, "fadeOut": 90 } ] }
```

- **`on`** someone of the cast, or at a `position`, it's heard from the camera: softer further off, and on the side it's seen on. With neither it's everywhere the same.
- **It goes on over a cut** till its length is up. Take that off, and it plays once.
- **The game has no sound** for wind, snow or a fire, so those are quiet unless you put something in. A [sound of your own](#sounds-and-music) goes in as any other does.

### A camera moved in Blender

A crane, a handheld drift or a long flight is easier made where there's a rig and a curve to work on. Write the shot out, move its camera there, and bring that camera back. **The file you write out has the base game's place and people in it, so it's for your own computer and never for a mod.** What comes back into your mod is the camera's move alone.

1. **Write the shot out.** With the playhead in it, **Blender…** and then *Write the shot out for Blender…*; by command, `hbht-cli mod model gate:shot/farewell farewell.glb`. Keep it outside your mod, which it's refused in.
2. **Open it in Blender.** In a new file, set Output, **Frame Rate to 60 first**, so that a frame there is a tick here, then File, Import, glTF 2.0. Set the scene's end to the shot's last picture, its length less 3. The place is there with everyone in it, going about the shot as you scrub, and `shot camera` has the way it goes now. With 24 or 30 it works too, and what's between the frames is filled in evenly.
3. **Look through it**: select `shot camera`, and View, Cameras, *Set Active Object as Camera*. Set Output, Resolution to 4 by 3, such as 1440 by 1080, as a cinematic's picture is, or what you see at the sides isn't what will be seen.
4. **Move it.** To begin again, take its keys off with only it selected and Object, Animation, *Clear Keyframes…*; it stays where it is. Then key it, put it under an empty and turn that, or have it follow somebody by a constraint. Its lens is *Focal Length*, or *Field of View*, in its own properties, with a key there as for anything. Don't rename the empty called `gate:shot/farewell`, which says what shot it is and where its coordinates start. Anything else can be moved, hidden or taken out: none of it comes back.
5. **Export it** with File, Export, glTF 2.0, as **glTF Binary (.glb)**. Three things there are off or otherwise until you set them:
   - **Data, Cameras: on.** Without it there's no camera in the file.
   - **Animation, Animation mode: *Active actions merged*.**
   - **Animation, *Animation Pointer (Experimental)*: on,** if the lens changes. Without it the lens stays as it is on the first frame, and Blender doesn't say so.

   And one more for a camera that a constraint, a path or a driver moves: **Animation, *Bake All Objects Animations*: on**. Without it, it comes out as if it had none. Leave *+Y Up* on.
6. **Bring it in**: drop the file on the timeline, or **Blender…**, *Bring in a camera's move…*; by command, `hbht-cli mod bring crane.glb`. The camera's lane has it as one bar, with its name and how long it is, and what's said tells you its lens and how it goes with the shot's length. If the file has several cameras, you're asked which.
7. **Go back and forth.** Change it in Blender, export it over the old file and drop it again: *Put it in its place* has the shot go by the new one, begun where you'd put the old one. Writing the shot out again has the camera as it goes now.

In the file it's this, and the move is `assets/gate/cameramove/crane.glb`:

```json
"camera": { "move": "gate:cameramove/crane" }
```

- **It begins on the frame you had it begin on.** Drag the bar, or `"moveStart": 61`, for another tick. Before it begins the camera waits where it begins, and once it's over it stays where it ends. A `moveStart` under 1 has the shot come in on it part-way.
- **It's the whole of the camera,** so keys can't change its aim or lens. Those the camera had are kept and not followed. For some of each, make two shots of the one, with a cut between.
- **Back to keys**: Delete with the bar chosen, or **Blender…**, *Go back to keys*. The old keys are gone by again, or a few made along the move where there were none. The move stays in the mod until you take it out.
- **What isn't in the file**: what people hold, the sky, fires and smoke, and light, so it's all plainly lit. Someone with [an armature of your own](#people-and-creatures) stands as they were made. Trees that are flat cards don't turn to your camera. In Blender's Solid view leaves are filled in where the game has gaps; Material Preview has the gaps.

## Music across a cinematic's shots

A cinematic is a list of `shots`, and each starts its own `music`, which stops at the cut. To have one piece play on over several, name it on the first of them and give the rest `musicGoesOn` in place of `music`:

```jsonc
// The rest of each shot, its scene, animation, length, near and far, is as ever.
"shots": [
  { "music": "aidyn:sequence/0x0601", … },
  { "musicGoesOn": true, … },  // The same piece, without a break.
  { … }                        // Neither, so it's silent.
]
```

Naming the same `music` again starts it over. The first shot has nothing to go on from, and a shot can't have both: `mod check` says so. [Cinematics](systems/cinematics.md#music-across-cuts) has the rest.

## Menus

The conversation box is a **menu**: a record that says what's in it and where, which a mod can change a little or replace. So are [the HUD](#the-hud) you see while exploring, [the popups](#popups), the Theater page of the System tab, and [what's round the pause menu's tabs](#the-pause-menu), and those are the only five so far. A menu is only how something looks. The game itself still decides what's said, which choices there are and what a press does, so a menu of yours can't break a conversation, and saves don't mind which menu they were made with.

**Open a menu in the editor to work on it.** Its Preview shows it as the game draws it, and changes as you do. Above it you pick what's being said: a short line, a long one, choices, someone with no portrait. The last list is the [styles](#styles) it can be in. Click on anything in it to see that part's fields, and click again for what's behind it. The list beside it has every part, also those that draw nothing or are hidden just then. Open a menu look or a menu style and you see it on a menu that uses it.

To see it with real lines, open any conversation in the editor, or start one with [Play here](#trying-it-in-the-game).

### Its colours

How things look is in **menu looks**. The base game's conversation has four: `aidyn:menulook/conversation_box`, `conversation_line` for what's said, `conversation_choice` for the choices and `conversation_portrait` for the portrait's frame. To recolour it, patch those:

```jsonc
[
  { "patch": "aidyn:menulook/conversation_box", "box": { "fill": [20, 30, 70, 200] } },
  { "patch": "aidyn:menulook/conversation_line", "color": [225, 235, 255, 255] },
  { "patch": "aidyn:menulook/conversation_choice", "color": [120, 200, 255, 255], "chosen": { "color": [255, 255, 255, 255], "pulse": null } }
]
```

A colour is red, green, blue and how solid it is, each from 0 to 255. `chosen` is what's different about the choice the cursor is on. The game has it `pulse` toward another colour and back. Here it doesn't pulse, and is white instead. For a pulse of your own, write `"pulse": { "color": [255, 120, 60, 255], "ticks": 60 }`: the colour it goes to, and how long it takes there and back, in ticks of a 60th of a second.

### Moving things, and adding some

The menu itself is `aidyn:menu/conversation`. In it are **elements**, each with a name, such as `box`, `portrait` and `line`. Name the ones you want to change, and only what's different about each. This moves the box up and puts the speaker's name over it:

```jsonc
[
  { "id": "mymod:menulook/name", "color": [255, 220, 140, 255] },
  { "patch": "aidyn:menu/conversation", "elements": {
    "box": { "y": -24 },
    "name": { "parent": "box", "order": 2, "at": [0, 0], "pivot": [0, 1], "x": 62, "text": "{speaker.name}", "look": "mymod:menulook/name" }
  } }
]
```

- **`parent`** is the element it's in. One with none is on the screen itself. What's in an element is drawn over it, by `order`.
- **`at`** is a point of its parent, from 0 to 1 across and down: `[0, 0]` is the top left, and `[0.5, 1]` the middle of the bottom. **`pivot`** is the point of the element itself that goes there, and is the same as `at` unless you say. So the name's bottom left corner is at the box's top left. `x` and `y` then move it, in pixels.
- **`{speaker.name}`** in a text is something the game knows. [The table](systems/menus.md#models) has all of them.
- **In the editor**, *+ Element* adds one, in what the menu shows, and asks what to call it. *Take out* takes out the one you've picked, with what's in it. The rest is easier [by hand](#laying-one-out-by-hand).
- **To take an element out**, patch it to `null`. To hide one some of the time, give it a `visible`, as below.

Pixels are the menus' own: a screen is 240 of them tall, or 360 or 480 if the player picked a smaller [style](#styles), and as wide as the window's shape.

**Two mods can change the same menu.** They only conflict where they change the same field of the same element, and `hbht-cli conflicts` says so.

### Laying one out by hand

Open a menu in the editor, and its Preview is where you change it. Try this on the conversation box, `aidyn:menu/conversation`:

1. **Click the box.** If something in front of it was picked, click again. It has handles now.
2. **Drag it** up a little. A line shows where it's level with something, and holding Alt lets you past that. Let go, and your mod has the box's new `x` and `y`, and nothing else. The arrow keys move it a pixel at a time. Ctrl+Z puts it back.
3. **Drag its right side** to make it wider. The bottom has a hollow handle, as the box is as tall as what's in it. *Give it a height* under the preview changes that.
4. **Turn on Space**, and the handles are for the room inside an element, round it, and between things in a stack.
5. **Drag `portrait` onto `words`** in the list of elements, and read what it says before you let go: `words` stacks what's in it, so the portrait would take its turn there. Escape changes your mind.

Turn the wheel to look closer, and hold the right button to move about. Over a list that scrolls the wheel turns the list, so hold Ctrl to look closer there. Something that belongs to a [part](#parts-made-once-used-in-many-places) can't be changed where it's held: click it twice, and *Open its menu* takes you to where it can. F2 renames an element, Ctrl+D makes another like it, and Ctrl+C and Ctrl+V take it to another menu.

What you do to one of the game's menus is a patch, which works beside other mods' patches. To change most of it, press *Make a copy to change*: the copy is yours, and the game uses it.

### A box of your own

To replace the whole of it, make a menu and have the game use that one: `menus` in `aidyn:game/0` says which menu is used for what, and *Have the game use it*, on your menu's Preview, sets it. This one has a border, the portrait on the right, a plate with the name on it and a font of its own.

```jsonc
[
  { "id": "mymod:font/story", "label": "Story", "fallback": "aidyn:font/0", "outline": { "file": "mymod:typeface/story", "size": 9, "lineHeight": 12, "smooth": true } },

  { "id": "mymod:menulook/frame", "box": { "fill": [18, 20, 38, 235], "border": 1, "borderColor": [190, 160, 90, 255], "corners": { "topLeft": 5, "topRight": 5, "bottomRight": 5, "bottomLeft": 5 } } },
  { "id": "mymod:menulook/face", "box": { "fill": [18, 20, 38, 235], "border": 1, "borderColor": [190, 160, 90, 255], "corners": { "topLeft": 5, "topRight": 5, "bottomRight": 5, "bottomLeft": 5 } },
    "picture": { "corners": { "topLeft": 3, "topRight": 3, "bottomRight": 3, "bottomLeft": 3 } } },
  { "id": "mymod:menulook/words", "font": "mymod:font/story", "color": [235, 230, 215, 255] },
  { "id": "mymod:menulook/answers", "font": "mymod:font/story", "color": [160, 160, 170, 255], "chosen": { "color": [255, 215, 120, 255] } },
  { "id": "mymod:menulook/plate", "font": "mymod:font/story", "color": [255, 215, 120, 255],
    "box": { "fill": [18, 20, 38, 255], "border": 1, "borderColor": [190, 160, 90, 255], "corners": { "topLeft": 3, "topRight": 3, "bottomRight": 3, "bottomLeft": 3 } } },

  { "id": "mymod:menustyle/framed", "name": "Framed", "lines": 240 },

  { "id": "mymod:menu/talk", "label": "A framed conversation", "kind": "Conversation", "resolution": "Native", "fadeIn": 8, "fadeOut": 8,
    "styles": { "mymod:menustyle/framed": { "height": 240, "root": "talk" } },
    "elements": {
      "talk": { "at": [0.5, 1], "y": -14, "width": 304 },

      "frame": { "parent": "talk", "width": "fill", "stack": "Row", "gap": 8, "padding": { "left": 10, "top": 10, "right": 8, "bottom": 8 }, "look": "mymod:menulook/frame" },
      "words": { "parent": "frame", "width": "fill", "stack": "Column", "gap": 5 },
      "line": { "parent": "words", "width": "fill", "text": "{line}", "wrap": true, "visible": { "bind": "speaking" }, "look": "mymod:menulook/words" },
      "choices": { "parent": "words", "order": 1, "width": "fill", "stack": "Column", "gap": 3, "rows": { "bind": "choices", "as": "choice" } },
      "choice": { "parent": "choices", "width": "fill", "text": "{choice.number}. {choice.text}", "wrap": true, "look": "mymod:menulook/answers" },
      "portrait": { "parent": "frame", "order": 1, "width": 44, "height": 44, "padding": { "left": 2, "top": 2, "right": 2, "bottom": 2 }, "look": "mymod:menulook/face",
        "image": { "bind": "speaker.portrait", "otherwise": "aidyn:image/0x0125" } },

      "plate": { "parent": "talk", "order": 1, "at": [0, 0], "pivot": [0, 0.5], "x": 10, "padding": { "left": 6, "top": 1, "right": 6, "bottom": 1 }, "text": "{speaker.name}",
        "visible": { "bind": "speaker.name" }, "look": "mymod:menulook/plate" }
    } },

  { "patch": "aidyn:game/0", "menus": { "Conversation": "mymod:menu/talk" } }
]
```

- **`styles`** says what the menu is in each [style](#styles) the player can pick. This one has a style of its own, and that's all it needs: whatever the player picks, the menu is as it says there. `height` is how many pixels tall its screen is, and `root` the element that's shown, with all that's in it.
- **`resolution`**: `Lines` draws the menu at the menus' own size and scales it up, as the game's are. `Native` draws it at the window's own pixels, which is what a font file and a rounded corner want. Everything is in the same place and the same size either way.
- **How large** an element is, `width` and `height`, is a number of pixels, a share of its parent such as `"50%"`, `"fill"` for all the room there is, or `"content"` for as large as what's in it. It's `"content"` if you leave it out, so the frame here grows with what's said.
- **`stack`** puts what's in an element side by side (`Row`) or one under another (`Column`), with a `gap` between. In a stack, `"fill"` is what the others leave.
- **`padding`** is room inside an element's edges, and **`margin`** room outside them.
- **`rows`** has what's in an element drawn once for each of a list. This list is the choices, each of them called `choice` in there. The cursor and the mouse work by it.
- **`visible`** shows the element only while something is so. The line isn't up while the player chooses an answer to it, and most signs have no speaker to name.
- **`image`** is a picture, by its ID, or as here one the game knows, with the one to show when there's none.
- **A look's `picture`** is for the picture itself, where `box` is for what's behind it. The portrait's `corners` are rounded there to sit inside its frame's. A large number, such as 100, makes a square picture round. `feather` fades it out toward each side, over so many pixels in from its edge: `"picture": { "feather": { "left": 8, "top": 8, "right": 8, "bottom": 8 } }`. A box's `feather` is the other way, and goes out past the box.

If a menu leaves out the choices, the player can't see them, but the buttons still work as they do in the game's. [The format](systems/menus.md) has every field.

### Styles

When you make a menu in the editor, it asks what to begin with: something plain, such as a box with a portrait, or a copy of a menu there is. The plain ones have only the game's Original style, and one element, `screen`, for the rest to be in. That's all a menu needs, as a style it hasn't got gives way to one that it has. The rest of this is for more than that.

**Menu Style** in the options, on the Enhancements page, is a list that mods can add to. The game's own three are sizes: `aidyn:menustyle/original`, `smaller` and `smallest`, 240, 360 and 480 lines tall. A style can be anything you like, and the player reads its `name` there. It's in the list as soon as a menu that's used has it in its `styles`, or it has `looks`.

A menu doesn't have to have every style. In one that it hasn't got, it's as it is in the one of its own that has the same `lines`, or the nearest.

**To follow the game's sizes too**, name those three. They can share a layout, or have one each. This has the box above at the first two, and at the smallest a plain strip along the foot of the screen, with no portrait:

```jsonc
"styles": {
  "aidyn:menustyle/original": { "height": 240, "root": "talk" },
  "aidyn:menustyle/smaller": { "height": 360, "root": "talk" },
  "aidyn:menustyle/smallest": { "height": 480, "root": "strip" }
},
"elements": {
  // What's there already, and:
  "strip": { "at": [0, 1], "width": "100%", "stack": "Column", "gap": 3, "padding": { "left": 40, "top": 8, "right": 40, "bottom": 10 }, "look": "mymod:menulook/frame" },
  "says": { "parent": "strip", "width": "fill", "text": "{line}", "wrap": true, "visible": { "bind": "speaking" }, "look": "mymod:menulook/words" },
  "answers": { "parent": "strip", "order": 1, "width": "fill", "stack": "Column", "rows": { "bind": "choices", "as": "choice" } },
  "answer": { "parent": "answers", "width": "fill", "text": "{choice.text}", "wrap": true, "look": "mymod:menulook/answers" }
}
```

**Finer than the game's pixels.** A `Native` menu can be as many units tall as you like. At 1,080, everything you write is in 1,080ths of the screen's height, so there's room for a thin line or a small step:

```jsonc
{ "id": "mymod:menu/fine", "label": "A fine-lined box", "kind": "Conversation", "resolution": "Native",
  "styles": { "mymod:menustyle/framed": { "height": 1080, "root": "talk" } },
  "elements": {
    "talk": { "at": [0.5, 1], "y": -60, "width": 1300, "stack": "Row", "gap": 32, "padding": { "left": 40, "top": 36, "right": 40, "bottom": 36 }, "look": "mymod:menulook/fine_box" },
    "portrait": { "parent": "talk", "image": { "bind": "speaker.portrait", "otherwise": "aidyn:image/0x0125" } },
    "words": { "parent": "talk", "order": 1, "width": "fill", "stack": "Column", "gap": 20 },
    "line": { "parent": "words", "width": "fill", "text": "{line}", "wrap": true, "visible": { "bind": "speaking" }, "look": "mymod:menulook/fine_words" },
    "choices": { "parent": "words", "order": 1, "width": "fill", "stack": "Column", "gap": 10, "rows": { "bind": "choices", "as": "choice" } },
    "choice": { "parent": "choices", "width": "fill", "text": "{choice.text}", "wrap": true, "look": "mymod:menulook/fine_answers" }
  } }
```

with looks in the same units, where `size` is how tall the text is:

```jsonc
[
  { "id": "mymod:menulook/fine_box", "box": { "fill": [12, 14, 28, 235], "border": 2, "borderColor": [190, 160, 90, 255], "corners": { "topLeft": 18, "topRight": 18, "bottomRight": 18, "bottomLeft": 18 } } },
  { "id": "mymod:menulook/fine_words", "font": "mymod:font/story", "size": 34, "color": [235, 230, 215, 255] },
  { "id": "mymod:menulook/fine_answers", "font": "mymod:font/story", "size": 34, "color": [160, 160, 170, 255], "chosen": { "color": [255, 215, 120, 255] } }
]
```

The portrait has no width or height here, and a picture without is as large as it is in the game's menus, whatever the menu's height: 40 pixels of a 240-line screen, so 180 of these. So is text with no `size`, which only a font from a font file can have.

**Other colours for the player to pick** need no menu of yours at all. A style's `looks` are looks to use in place of others while it's picked, in every menu there is:

```jsonc
[
  { "id": "mymod:menulook/night_box", "box": { "fill": [10, 14, 40, 220], "feather": { "left": 16, "top": 10, "right": 16, "bottom": 12 } } },
  { "id": "mymod:menulook/night_line", "color": [190, 205, 255, 255] },
  { "id": "mymod:menustyle/night", "name": "Night", "lines": 360,
    "looks": { "aidyn:menulook/conversation_box": "mymod:menulook/night_box", "aidyn:menulook/conversation_line": "mymod:menulook/night_line" } }
]
```

It works over another mod's box as well, if you name that mod's looks. There's one list of styles, so your colours at each of three sizes are three styles.

### The HUD

What's along the foot of the screen while you explore is `aidyn:menu/trek_hud`: the sundial, the party's portraits, and the compass or the minimap. Its Preview has the time go by and the camera go round, until you tick *Hold still*, and shows it by night, in a cave, with the minimap and so on.

Its colours are looks, as the conversation's are, each with a `tint` that its pictures are multiplied by: `aidyn:menulook/hud_ring`, `hud_moon`, `hud_sun`, `hud_letter`, `hud_portrait` and `hud_minimap`. This has the compass's letters green:

```jsonc
{ "patch": "aidyn:menulook/hud_letter", "picture": { "tint": [120, 255, 190, 255] } }
```

To do without the minimap, take its elements out: `"minimap": null, "plan": null, "plan_edges": null`.

**Something can go by a number that the game knows.** This puts a health bar under each portrait:

```jsonc
[
  { "id": "mymod:menulook/bar", "box": { "fill": [0, 0, 0, 150] } },
  { "id": "mymod:menulook/health", "box": { "fill": [200, 40, 30, 220] } },
  { "patch": "aidyn:menu/trek_hud", "elements": {
    "bar": { "parent": "frame", "at": [0.5, 1], "y": 2, "width": 32, "height": 4, "padding": { "left": 1, "top": 1, "right": 1, "bottom": 1 },
      "visible": { "bind": "member.there" }, "look": "mymod:menulook/bar" },
    "health": { "parent": "bar", "width": { "bind": "member.health", "stops": [[0, "0%"], [1, "100%"]] }, "height": "fill", "glide": 20, "look": "mymod:menulook/health" }
  } }
]
```

- **`frame`** is in the party's list, so what's in it is there for each of them, and each is called `member`.
- **`stops`** say what something is at some of the numbers it goes by, from the least to the most. `member.health` is from 0 to 1, so the bar is empty at 0 and full at 1, and in between it's in between. A size, a place, a colour, an `opacity` and more can have them. Something that's so or not, as `raised` is, counts as 1 or 0.
- **`glide`** has it take its time over a change, here 20 ticks, a third of a second. Without one it's there at once.
- **`visible`** can ask for a number too: `{ "bind": "party", "is": [2, 3, 4] }` is only there in a party of so many, but as the party's list has its four places always, `member.there` is what to ask in this one.

**Some of what the game knows is never still:** the way the camera looks (`heading`, in degrees from north) and the hour (`time.hour`). They can be in `turn`, `orbit`, `shift`, `tint` and `opacity`, which are only how something's drawn. They can't be in a size or a place, and `mod check` says so. This has a dial that turns under one needle, in place of the compass's letters:

```jsonc
{ "patch": "aidyn:menu/trek_hud", "elements": {
  "north": null, "south": null, "west": null, "east": null,
  "compass": { "image": null, "width": 60, "height": 60 },
  "dial": { "parent": "compass", "width": 60, "height": 60, "image": "mymod:image/dial", "turn": { "bind": "heading", "stops": [[0, 0], [360, -360]] } },
  "needle": { "parent": "compass", "order": 1, "at": [0.5, 0], "y": -6, "image": "mymod:image/needle" }
} }
```

- **`turn`** turns an element's own picture about its middle, in degrees clockwise. Looking east is 90, and north is then to the left, so the dial goes the other way: at 360 it has turned −360.
- **`orbit`** is how the game's own letters go round and stay upright: `"orbit": { "angle": { "bind": "heading", "stops": [[0, 0], [360, -360]] }, "radius": 25 }`.
- **`shift`** moves something from where it is, by `x` and `y`, and **`tint`** is a colour for the picture, times the look's.

### Popups

A message such as how much gold you picked up, what a trap did, and a question such as a trap's are all `aidyn:menu/popup`, wherever they come up: over the world, the pause menu, a shop or the title. Its `text` is what's said and its `choices` are the answers, as a conversation's are, and [the table](systems/menus.md#popup) has the rest. This makes the message's box blue, with a line round it, and its text gold:

```jsonc
[
  { "patch": "aidyn:menulook/popup_box", "box": { "fill": [20, 30, 70, 220], "feather": null, "border": 1, "borderColor": [190, 160, 90, 255] } },
  { "patch": "aidyn:menulook/popup_message", "color": [255, 225, 150, 255] }
]
```

If you make one of your own, give it somewhere to show `choices`. Without them the player can't see what they're answering, though the buttons still work. To have some look different from the rest, go by `about`, which names what the popup is about: `"visible": { "bind": "about", "is": "MustTake" }` is only for what must be taken. `fadeIn` and `fadeOut` are only how it looks: the game takes a press a fifteenth of a second after it comes up, and goes on as soon as it's closed.

### Long lists, and things to click

This keeps a conversation's choices to four lines or so, however many there are, and has each new line fade in over the last:

```jsonc
{ "patch": "aidyn:menu/conversation", "elements": {
  "choices": { "maxHeight": 56, "scroll": { "ticks": 8 }, "ease": "Out" },
  "more": { "parent": "box", "order": 3, "at": [0, 1], "x": 24, "y": -8, "text": "more", "look": "aidyn:menulook/conversation_choice", "visible": { "bind": "choices.below" } },
  "line": { "change": { "on": "line", "ticks": 10 } }
} }
```

- **`scroll`** has a list show as many rows as there's room for and follow the cursor, here in 8 ticks. The mouse's wheel turns it too, and the cursor goes to the row that comes under the pointer. The list needs a `width`, and a `height` or a `maxHeight`.
- **`choices.above`** and **`choices.below`** are there for every list, and say whether it has more that way.
- **`ease`** is how it gets there: `Even`, `Out`, which slows down as it arrives, or `InOut`.
- **`change`** has what was there go as something new comes, whenever what `on` names is different. It fades, or with `"how": "Slide"` and an `x` or a `y` moves out as the new one moves in beside it. Put whatever it slides in an element with `"clip": {}`, or it's seen going all the way.

`press` makes something of your menu a button for the mouse, that asks the game for one of [the things that kind of menu can](systems/menus.md#what-a-menu-asks-for). This is a cross in the corner of a message that closes it:

```jsonc
{ "patch": "aidyn:menu/popup", "elements": {
  "cross": { "parent": "message", "order": 1, "at": [1, 0], "x": 10, "y": -8, "text": "x", "look": "aidyn:menulook/popup_message", "press": "back" }
} }
```

A text can have a shadow, in its look: `"shadow": { "color": [0, 0, 0, 160] }`.

To see any of it on its way: `hbht-cli mod picture aidyn:menu/conversation half.png --situation short-line --then long-line --ticks 5`.

### The pause menu

`aidyn:menu/pause` is what's round the tabs: the world darkened, the scroll they're on, and how they slide. What's on them it puts somewhere with `screen`: [the System tab's](#saves-options-and-the-title), [the Party tab](#the-party-tab-and-shops), and [the World tab and the journal](#the-map-the-journal-and-books), each a menu of its own. The scroll is a part of its own, `aidyn:menu/scroll`, so a change to it is a small one. This lights its rollers blue:

```jsonc
[
  { "patch": "aidyn:menu/scroll",
    "elements": {
      "left_end": { "scene": { "light": { "own": false, "ambient": [60, 70, 130, 255], "lamps": [{ "color": [150, 180, 255, 255], "from": [-1, 1, 0] }] } } },
      "right_end": { "scene": { "light": { "own": false, "ambient": [60, 70, 130, 255], "lamps": [{ "color": [150, 180, 255, 255], "from": [1, 1, 0] }] } } }
    } }
]
```

The paper's edges go with the rollers. For one that stays where it is instead, take its roller away and give the edge a place: `"left_end": null, "paper": { "clip": { "left": 40, "follow": { "left": null } } }` starts the paper 40 from the screen's left, and it unrolls to the right.

And this has no scroll at all: a dark window at the screen's own pixels that comes up as the world darkens, whose tabs fade from one to the next:

```jsonc
[
  { "id": "mymod:menulook/night", "box": { "fill": [8, 10, 30, 255] } },
  { "id": "mymod:menulook/window", "box": { "fill": [60, 50, 40, 255], "corners": { "topLeft": 40, "topRight": 40, "bottomLeft": 40, "bottomRight": 40 }, "border": 3, "borderColor": [200, 170, 110, 255] } },
  { "id": "mymod:menu/pause", "kind": "Pause", "resolution": "Native",
    "styles": { "aidyn:menustyle/original": { "height": 1080, "root": "screen" } },
    "tracks": { "up": { "stops": { "away": 0, "there": 15 } } },
    "transitions": {
      "opening": { "moves": [{ "track": "up", "from": "away", "to": "there" }], "input": 10, "meanwhile": true },
      "closing": { "moves": [{ "track": "up", "to": "away" }], "meanwhile": true }
    },
    "elements": {
      "screen": { "width": "100%", "height": "100%" },
      "dark": { "parent": "screen", "width": "100%", "height": "100%", "look": "mymod:menulook/night", "opacity": { "bind": "dark", "stops": [[0, 0], [1, 0.7]] } },
      "window": { "parent": "screen", "order": 1, "at": [0.5, 0.5], "width": 1460, "height": 1040, "look": "mymod:menulook/window", "visible": { "bind": "shown" }, "group": true,
        "opacity": { "bind": "up", "stops": [[0, 0], [15, 1]] }, "shift": { "y": { "bind": "up", "stops": [[0, 60], [15, 0]] } }, "clip": {} },
      "system": { "parent": "window", "at": [0.5, 0.5], "width": 1440, "height": 1080, "visible": { "bind": "tabs.system" }, "opacity": { "bind": "tab.position", "stops": [[0, 1], [0.5, 0]] }, "screen": { "show": "system" } },
      "party": { "parent": "window", "at": [0.5, 0.5], "width": 1440, "height": 1080, "visible": { "bind": "tabs.party" }, "opacity": { "bind": "tab.position", "stops": [[0.5, 0], [1, 1], [1.5, 0]] }, "screen": { "show": "party" } },
      "world": { "parent": "window", "at": [0.5, 0.5], "width": 1440, "height": 1080, "visible": { "bind": "tabs.world" }, "opacity": { "bind": "tab.position", "stops": [[1.5, 0], [2, 1]] }, "screen": { "show": "world" } },
      "journal": { "parent": "screen", "order": 2, "width": "100%", "height": "100%", "visible": { "bind": "shown" }, "screen": { "show": "journal" } }
    } },
  { "patch": "aidyn:game/0", "menus": { "Pause": "mymod:menu/pause" } }
]
```

- **A tab is as large as the game's,** 320 by 240 of its pixels. The original style has 240 of those to a screen, so here, where the screen is 1,080 tall, it's 1,440 by 1,080.
- **`tab.position`** is 0 on the System tab, 1 on the Party tab and 2 on the World tab, and between them as they slide. `tabs.system` and the others say which there are, as a battle has no World tab and a shop has only the Party tab.
- **`input`** is how many ticks it is before the player can press anything. `meanwhile` has it come up while the world darkens, rather than after.
- **`opening` and `closing`** are for every tab. `opening_system`, `opening_party`, `opening_world` and `opening_alone`, a shop's, are for one, and there's a `closing_` for each.
- **It opens and closes whatever you write:** nothing takes longer than ten seconds, and with no transitions it's there at once.

`hbht-cli mod picture mymod:menu/pause up.png --situation opening --ticks 8` is a picture of it 8 ticks in, and the editor's page of it opens, slides and closes it, and can be held at any tick.

### Saves, options and the title

The System tab's pages are each a menu: `aidyn:menu/system` is its list, and `options`, `saves` and `naming` are what it opens. They're also what the title and the short pause show, so each is in its menu twice: what begins `paper_` is for the pause menu, and what begins `boxed_` for the other two. `aidyn:menu/title` and `aidyn:menu/short_pause` are what's round them. Their looks come in twos as well: `aidyn:menulook/options_row` is on the paper, and `title_options_row` in the box.

**A save screen that shows every save.** The game's has one at a time. This is a list of them all at the screen's own pixels, and a click on one picks it:

```jsonc
[
  { "id": "mymod:menulook/sheet", "box": { "fill": [222, 200, 168, 255], "border": 3, "borderColor": [90, 60, 50, 255] } },
  { "id": "mymod:menulook/save", "color": [90, 60, 50, 255], "chosen": { "color": [20, 10, 5, 255] } },
  { "id": "mymod:menulook/picked", "box": { "fill": [130, 80, 50, 60], "border": 3, "borderColor": [130, 80, 50, 255] } },
  { "id": "mymod:menu/saves", "kind": "Saves", "resolution": "Native",
    "styles": { "aidyn:menustyle/original": { "height": 1080, "root": "page" } },
    "elements": {
      "page": { "at": [0.5, 0.5], "width": 1440, "height": 1080 },
      "sheet": { "parent": "page", "at": [0.5, 0], "y": 125, "width": 960, "height": 790, "look": "mymod:menulook/sheet" },
      "list": { "parent": "page", "order": 1, "at": [0.5, 0], "y": 150, "width": 900, "height": 660, "stack": "Column", "gap": 12, "rows": { "bind": "saves", "as": "one" }, "scroll": { "ticks": 10 }, "ease": "Out" },
      "save": { "parent": "list", "width": "fill", "height": 102, "press": "show" },
      "picked": { "parent": "save", "width": "fill", "height": "fill", "look": "mymod:menulook/picked", "visible": { "bind": "one.chosen" } },
      "picture": { "parent": "save", "order": 1, "at": [0, 0.5], "x": 10, "width": 112, "height": 84, "image": { "bind": "one.picture" } },
      "name": { "parent": "save", "order": 1, "x": 145, "y": 8, "width": 480, "text": "{one.name}", "look": "mymod:menulook/save", "ellipsis": true },
      "hours": { "parent": "save", "order": 1, "x": 145, "y": 54, "text": "{one.hours}", "look": "mymod:menulook/save" },
      "leader": { "parent": "save", "order": 1, "at": [1, 0.5], "x": -10, "width": 84, "height": 84, "image": { "bind": "one.portrait.1" } },
      "does": { "parent": "page", "order": 1, "at": [0.5, 0], "y": 840, "stack": "Row", "gap": 90, "rows": { "bind": "actions", "as": "action" } },
      "action": { "parent": "does", "text": "{action.text}", "look": "mymod:menulook/save" }
    } },
  { "patch": "aidyn:game/0", "menus": { "Saves": "mymod:menu/saves" } }
]
```

- **`saves`** has every one, with the same to say of each. `save.name`, `save.picture` and so on are the one that's picked, which is what the actions are for.
- **`one.there`** is off for the new save at the head of the save screen, which has a name and no picture.
- **The stick's left and right** go from save to save, and up and down through the actions, however your menu lays them out.

**Options in two columns.** The options are rows as well, and each says which it is, so a list can show only some of them. This has the Video page's in twos, with what each is set to under its name:

```jsonc
{ "patch": "aidyn:menu/options", "elements": {
  "paper_video_rows": null, "paper_video_row": null, "paper_video_line": null, "paper_video_label": null, "paper_video_value": null, "paper_video_sizes": null, "paper_video_size": null,
  "columns": { "parent": "paper_video", "x": 6, "y": 40, "stack": "Row", "gap": 8 },
  "first": { "parent": "columns", "width": 106, "stack": "Column", "gap": 14, "rows": { "bind": "rows", "as": "row" } },
  "second": { "parent": "columns", "order": 1, "width": 106, "stack": "Column", "gap": 14, "rows": { "bind": "rows", "as": "row" } },
  "in_first": { "parent": "first", "width": "fill", "stack": "Column", "visible": { "bind": "row.number", "is": [1, 3, 5, 7, 9, 11, 13, 15] } },
  "in_second": { "parent": "second", "width": "fill", "stack": "Column", "visible": { "bind": "row.number", "is": [2, 4, 6, 8, 10, 12, 14, 16] } },
  "first_name": { "parent": "in_first", "maxWidth": 106, "text": "{row.text}", "look": "aidyn:menulook/options_row" },
  "first_value": { "parent": "in_first", "order": 1, "x": 8, "maxWidth": 98, "text": "{row.value}", "look": "aidyn:menulook/options_row", "press": "step" },
  "second_name": { "parent": "in_second", "maxWidth": 106, "text": "{row.text}", "look": "aidyn:menulook/options_row" },
  "second_value": { "parent": "in_second", "order": 1, "x": 8, "maxWidth": 98, "text": "{row.value}", "look": "aidyn:menulook/options_row", "press": "step" }
} }
```

- **The options' look is in the slim font** where a text is wider than its `maxWidth` (`"slim": "TooWide"`), so what's long fits its column.
- **Each column has a row for every option,** and shows half of them. A row with nothing in it to see takes no room, and has no `gap`.
- **`null` takes something of the game's out.** What was in it goes too, so each of those is taken out by name.
- **`row.setting`** names an option whatever it's called, to give one a place or a picture of its own: `"visible": { "bind": "row.setting", "is": "Audio" }`.
- **A row that you leave out is still there.** The stick goes to it, and while it's on one that your menu has nothing for, the game's own menu is up instead. So nobody is kept from their controls, or from Quit.
- **Up and down go through the rows in order,** whatever shape they're in, and here that's from one column to the other.

**The name entry's keys** are a list, `keys`, and up and down go by how many are in a row. That's 13, and to lay them out in tens, say so in the game's record beside your menu: `{ "patch": "aidyn:game/0", "nameColumns": 10 }`. Each key then has its `key.row` and `key.column`.

### The Party tab, and shops

The Party tab is `aidyn:menu/party`, and three more take its place: `aidyn:menu/barter` for shops and loot, `aidyn:menu/training`, and `aidyn:menu/spoils` for what a battle came to. Over them come `aidyn:menu/details`, `aidyn:menu/crafting` for a skill's choices, and `aidyn:menu/hint`. The page with the member shown on it, the lists' rows and the parchment are parts that they share, such as `aidyn:menu/party_page` and `aidyn:menu/party_item`, so a change to one is in all of them.

This gives a shop, and the loot, a larger picture of what the cursor is on, with its name:

```jsonc
{ "patch": "aidyn:menu/barter", "elements": {
  "chosen": { "parent": "window", "order": 9, "x": 30, "y": 182, "stack": "Row", "gap": 6, "visible": { "bind": "about.icon" } },
  "chosen_picture": { "parent": "chosen", "width": 32, "height": 32, "image": { "bind": "about.icon" } },
  "chosen_name": { "parent": "chosen", "order": 1, "width": 88, "y": 10, "text": "{about.name}", "wrap": true, "look": "aidyn:menulook/party_words" }
} }
```

And this is a Party tab at the screen's own pixels that has everyone side by side with what they wear, and one list under them:

```jsonc
[
  { "id": "mymod:menulook/one", "box": { "fill": [60, 40, 30, 40], "border": 2, "borderColor": [130, 80, 80, 255], "corners": { "topLeft": 16, "topRight": 16, "bottomLeft": 16, "bottomRight": 16 } } },
  { "id": "mymod:menulook/shown", "box": { "fill": [130, 80, 80, 50], "corners": { "topLeft": 16, "topRight": 16, "bottomLeft": 16, "bottomRight": 16 } } },
  { "id": "mymod:menulook/hollow", "box": { "fill": [60, 40, 30, 70], "corners": { "topLeft": 8, "topRight": 8, "bottomLeft": 8, "bottomRight": 8 } } },
  { "id": "mymod:menulook/blood", "box": { "fill": [160, 40, 40, 255] } },
  { "id": "mymod:menu/slot", "kind": "Part", "resolution": "Native", "parameters": { "icon": { "kind": "Image" } }, "elements": {
      "hollow": { "width": 70, "height": 70, "look": "mymod:menulook/hollow" },
      "icon": { "parent": "hollow", "at": [0.5, 0.5], "width": 64, "height": 64, "image": { "bind": "icon" } }
    } },
  { "id": "mymod:menu/company", "kind": "Party", "resolution": "Native",
    "styles": { "aidyn:menustyle/original": { "height": 1080, "root": "all" } },
    "elements": {
      "all": { "at": [0.5, 0.5], "width": 1440, "height": 1080, "opacity": { "bind": "veil", "stops": [[0, 1], [1, 0]] }, "group": true },
      "page": { "parent": "all", "width": "100%", "height": "100%", "image": "aidyn:image/0xF0D9" },
      "company": { "parent": "all", "order": 1, "x": 70, "y": 100, "stack": "Row", "gap": 8, "rows": { "bind": "party", "as": "one" } },
      "one": { "parent": "company", "width": 322, "height": 540, "look": "mymod:menulook/one", "press": "member" },
      "one_shown": { "parent": "one", "width": "100%", "height": "100%", "look": "mymod:menulook/shown", "visible": { "bind": "one.place", "is": 0 } },
      "one_portrait": { "parent": "one", "order": 1, "x": 10, "y": 10, "width": 130, "height": 130, "image": { "bind": "one.portrait" } },
      "one_name": { "parent": "one", "order": 1, "x": 150, "y": 14, "width": 164, "text": "{one.name}", "ellipsis": true, "look": "aidyn:menulook/party_words" },
      "one_health": { "parent": "one", "order": 1, "x": 150, "y": 64, "text": "{one.health.now}/{one.health.most}", "look": "aidyn:menulook/party_words" },
      "one_bar": { "parent": "one", "order": 1, "x": 150, "y": 118, "width": 160, "height": 16, "look": "mymod:menulook/hollow" },
      "one_left": { "parent": "one_bar", "width": { "bind": "one.health", "stops": [[0, "0%"], [1, "100%"]] }, "height": "fill", "glide": 15, "look": "mymod:menulook/blood" },
      "gear": { "parent": "one", "order": 1, "x": 9, "y": 160 },
      "weapon": { "parent": "gear", "x": 0, "y": 0, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.weapon" } } },
      "shield": { "parent": "gear", "x": 78, "y": 0, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.shield" } } },
      "helmet": { "parent": "gear", "x": 156, "y": 0, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.helmet" } } },
      "armor": { "parent": "gear", "x": 234, "y": 0, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.armor" } } },
      "gloves": { "parent": "gear", "x": 0, "y": 78, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.gloves" } } },
      "boots": { "parent": "gear", "x": 78, "y": 78, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.boots" } } },
      "cloak": { "parent": "gear", "x": 156, "y": 78, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.cloak" } } },
      "belt": { "parent": "gear", "x": 234, "y": 78, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.belt" } } },
      "amulet": { "parent": "gear", "x": 0, "y": 156, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.amulet" } } },
      "ring1": { "parent": "gear", "x": 78, "y": 156, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.ring1" } } },
      "ring2": { "parent": "gear", "x": 156, "y": 156, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.ring2" } } },
      "wand": { "parent": "gear", "x": 234, "y": 156, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.wand" } } },
      "scroll1": { "parent": "gear", "x": 0, "y": 234, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.scroll1" } } },
      "scroll2": { "parent": "gear", "x": 78, "y": 234, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.scroll2" } } },
      "scroll3": { "parent": "gear", "x": 156, "y": 234, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.scroll3" } } },
      "items": { "parent": "all", "order": 2, "x": 70, "y": 660, "width": 620, "height": 300, "stack": "Column", "rows": { "bind": "items", "as": "item" }, "scroll": { "ticks": 8 }, "ease": "Out", "visible": { "bind": "list", "is": "Inventory" } },
      "item": { "parent": "items", "width": "fill", "height": 50, "stack": "Row", "gap": 12 },
      "item_icon": { "parent": "item", "width": 46, "height": 46, "image": { "bind": "item.icon" } },
      "item_name": { "parent": "item", "order": 1, "width": "fill", "text": "{item.name}", "ellipsis": true, "look": "aidyn:menulook/party_row" },
      "skills": { "parent": "all", "order": 2, "x": 70, "y": 660, "width": 620, "height": 300, "stack": "Column", "rows": { "bind": "skills", "as": "skill" }, "scroll": { "ticks": 8 }, "ease": "Out", "visible": { "bind": "list", "is": "Skills" } },
      "skill": { "parent": "skills", "width": "fill", "height": 50, "text": "{skill.name} {skill.value}", "look": "aidyn:menulook/party_row" },
      "spells": { "parent": "all", "order": 2, "x": 70, "y": 660, "width": 620, "height": 300, "stack": "Column", "rows": { "bind": "spells", "as": "spell" }, "scroll": { "ticks": 8 }, "ease": "Out", "visible": { "bind": "list", "is": "Spells" } },
      "spell": { "parent": "spells", "width": "fill", "height": 50, "text": "{spell.name} {spell.rank}", "look": "aidyn:menulook/party_row" },
      "stats": { "parent": "all", "order": 2, "x": 70, "y": 660, "width": 620, "height": 300, "stack": "Column", "rows": { "bind": "stats", "as": "stat" }, "scroll": { "ticks": 8 }, "ease": "Out", "visible": { "bind": "list", "is": "Stats" } },
      "stat": { "parent": "stats", "width": "fill", "height": 50, "text": "{stat.name} {stat.value}", "look": "aidyn:menulook/party_row" },
      "about": { "parent": "all", "order": 2, "x": 740, "y": 660, "width": 630, "height": 300, "stack": "Row", "gap": 20 },
      "about_picture": { "parent": "about", "width": 128, "height": 128, "image": { "bind": "about.icon" }, "visible": { "bind": "about.icon" } },
      "about_name": { "parent": "about", "order": 1, "width": "fill", "text": "{about.name}", "wrap": true, "look": "aidyn:menulook/party_words" }
    } },
  { "patch": "aidyn:game/0", "menus": { "Party": "mymod:menu/company" } }
]
```

- **`party`** is a list of everyone, and what's under `one` is there for each of them: `one.name`, `one.worn.shield`. `one.place` is 0 for the member shown, and `"press": "member"` shows whoever's clicked.
- **`list`** is which of the four is open, as the buttons turn them. Show all four, as this does, or the player opens one they can't see.
- **`about`** is what the cursor is on. `about.lines` has what the details say of it, for a screen with room for them all the time.
- **What can be done stays the game's:** what can be worn, and by whom, what's refused in a battle, and prices. A menu only shows and asks.
- **`aidyn:image/0xF0D9`** is the tab's parchment with nothing painted on it.
- **`veil`** goes from 0 to 1 as the player turns to the next tab. The game's fades into its paper, and this one fades away.

To see the shop and the tab: `hbht-cli mod picture aidyn:menu/barter shop.png --situation buying`, and `hbht-cli mod picture mymod:menu/company party.png --situation inventory --size 1440x1080`.

### The map, the journal and books

The pause menu's World tab, the journal over it, and the page that books, signs and help share are menus of their own, `aidyn:menu/world`, `aidyn:menu/journal` and `aidyn:menu/backdrop`.

**The journal** can be anything from a list to a page for each entry. This is a window at the screen's own pixels, with the entries down its left, each on a line, and at its right the whole of the one the cursor is on:

```jsonc
[
  { "id": "mymod:menulook/journal", "box": { "fill": [30, 26, 40, 245], "corners": { "topLeft": 30, "topRight": 30, "bottomLeft": 30, "bottomRight": 30 }, "border": 3, "borderColor": [200, 170, 110, 255] } },
  { "id": "mymod:menulook/journal_line", "font": "aidyn:font/0", "color": [170, 160, 150, 255], "chosen": { "color": [255, 220, 150, 255] } },
  { "id": "mymod:menulook/journal_text", "font": "aidyn:font/0", "color": [235, 228, 210, 255] },
  { "id": "mymod:menu/journal", "kind": "Journal", "resolution": "Native", "fadeIn": 8, "fadeOut": 5,
    "styles": { "aidyn:menustyle/original": { "height": 540, "root": "screen" } },
    "elements": {
      "screen": { "width": "100%", "height": "100%" },
      "window": { "parent": "screen", "at": [0.5, 0.5], "width": 680, "height": 480, "look": "mymod:menulook/journal" },
      "entries": { "parent": "window", "x": 24, "y": 24, "width": 220, "height": 400, "stack": "Column", "gap": 6, "rows": { "bind": "entries", "as": "entry" }, "scroll": { "ticks": 8 }, "ease": "Out" },
      "entry": { "parent": "entries", "width": "fill", "text": "{entry.number}. {entry.text}", "ellipsis": true, "press": "read", "look": "mymod:menulook/journal_line" },
      "page": { "parent": "window", "order": 1, "x": 280, "y": 24, "width": 376, "height": 400, "clip": {}, "change": { "on": "reading.number", "ticks": 10 } },
      "text": { "parent": "page", "width": "100%", "text": "{reading.text}{none}", "wrap": true, "look": "mymod:menulook/journal_text" },
      "close": { "parent": "window", "order": 2, "at": [1, 1], "x": -24, "y": -20, "text": "Close", "press": "back", "look": "mymod:menulook/journal_line" }
    } },
  { "patch": "aidyn:game/0", "menus": { "Journal": "mymod:menu/journal" } }
]
```

- **`reading.text`** is the entry that the cursor is on, which up and down move. `"press": "read"` has a click put it on another.
- **For letters of your own,** give the two looks [your font](#fonts) and a `size`.
- **The game's list is read rather than chosen from:** `"keep": "Reading"` in its `scroll` has each press go on to the next entry that's not all in sight, and `pace` is how many units it goes in a tick. `ends` is room before the first and after the last.

**The map** is `pieces`, those the party has found, each with a picture and a place on the game's page, 320 by 240. To have it larger, stretch the places with `stops` and the pictures with `scale` by as much. This is a map as tall as the screen, a fifth larger than the game's, with the date, the moon and the choices beside it. The holder with no size keeps every piece at the same corner:

```jsonc
[
  { "id": "mymod:menulook/map", "color": [70, 40, 30, 255], "font": "aidyn:font/0", "chosen": { "color": [170, 60, 40, 255] } },
  { "id": "mymod:menulook/map_paper", "box": { "fill": [214, 186, 160, 255] } },
  { "id": "mymod:menu/world", "kind": "World", "resolution": "Lines",
    "styles": { "aidyn:menustyle/original": { "height": 1080, "root": "screen" } },
    "elements": {
      "screen": { "width": "100%", "height": "100%", "look": "mymod:menulook/map_paper" },
      "map": { "parent": "screen", "at": [0, 0.5], "x": 60, "width": 850, "height": 1080, "clip": {} },
      "sheet": { "parent": "map", "y": -81, "width": 1728, "height": 1296, "image": "aidyn:image/0x00DA" },
      "pieces": { "parent": "sheet", "width": "100%", "stack": "Column", "rows": { "bind": "pieces", "as": "piece" } },
      "piece_place": { "parent": "pieces", "width": 0, "height": 0 },
      "piece": { "parent": "piece_place", "x": { "bind": "piece.x", "stops": [[0, 0], [320, 1728]] }, "y": { "bind": "piece.y", "stops": [[0, 0], [240, 1296]] }, "scale": 1.2, "image": { "bind": "piece.picture" }, "look": "aidyn:menulook/world_piece" },
      "towns": { "parent": "sheet", "order": 1, "width": "100%", "stack": "Column", "rows": { "bind": "towns", "as": "town" } },
      "town_place": { "parent": "towns", "width": 0, "height": 0 },
      "town": { "parent": "town_place", "x": { "bind": "town.x", "stops": [[0, 0], [320, 1728]] }, "y": { "bind": "town.y", "stops": [[0, 0], [240, 1296]] }, "scale": 1.2, "image": { "bind": "town.picture" } },
      "ring": { "parent": "sheet", "order": 2, "x": { "bind": "here.x", "stops": [[0, 0], [320, 1728]] }, "y": { "bind": "here.y", "stops": [[0, 0], [240, 1296]] }, "scale": 1.2, "image": { "bind": "here.picture" }, "visible": { "bind": "here" }, "look": "aidyn:menulook/world_ring" },
      "side": { "parent": "screen", "order": 1, "at": [0, 0.5], "x": 960, "width": 460, "stack": "Column", "gap": 30 },
      "date": { "parent": "side", "width": "fill", "text": "{season}, day {day}", "wrap": true, "look": "mymod:menulook/map" },
      "moon": { "parent": "side", "order": 1, "scale": 2, "image": { "bind": "moon.picture" } },
      "places": { "parent": "side", "order": 2, "width": "fill", "stack": "Column", "gap": 16, "rows": { "bind": "places", "as": "place" } },
      "place": { "parent": "places", "text": "{place.text}", "press": "accept", "look": "mymod:menulook/map" }
    } },
  { "patch": "aidyn:game/0", "menus": { "World": "mymod:menu/world" } }
]
```

It's still on the scroll, as [the pause menu](#the-pause-menu) is what decides where a tab goes. A picture with no size of its own is as large on the screen as it is in the game's menus however many units those have, which is why `scale` is 1.2 and not 5.4.

**A book** you add needs no menu: its script names a `backdrop`, whose record has its picture and its colours. A menu for books gets those as `picture`, `color` and `shadow`, and an element's `ink` puts them on its text in place of the look's: `"ink": { "color": { "bind": "color" }, "shadow": { "bind": "shadow" } }`. For another font in every book there is, patch the looks: `{ "patch": "aidyn:menulook/backdrop_text", "font": "mymod:font/book" }`, and `backdrop_choice` likewise. The credits and the captions of a cinematic aren't menus, but have looks to patch as well: `credits_heading`, `credits_name`, `credits_end` and `caption`.

### Buttons in a text

A text can show the button for something, in any kind of menu: `"text": "{button.use} Talk"`. It's whatever that's bound to on what the player last used, so it's Space on a keyboard and A on a controller, and it changes as they do or as they pick another in the options. If nothing's bound to it, its name is there instead, such as *Camera Left*.

| While | Its names |
| --- | --- |
| Exploring | `move`, `camera`, `camera_hold`, `camera_left`, `camera_right`, `walk`, `sneak`, `use`, `portraits`, `pause` |
| In menus, conversations and popups | `menu_cursor`, `menu_accept`, `menu_back`, `menu_close`, `menu_details`, `menu_appraise`, `menu_member_left`, `menu_member_right`, `menu_tab_previous`, `menu_tab_next`, `menu_member_1`, `menu_member_2`, `menu_member_3`, `menu_member_4` |
| In battle | `battle_target`, `battle_attack`, `battle_cancel`, `battle_skip`, `battle_spells`, `battle_items`, `battle_ranged_left`, `battle_ranged_right`, `battle_pause` |

A button is drawn as its name with a line round it, until the text's look says otherwise in `buttons`:

- **`cap`** is another look, for the box and the name in it.
- **`colors`** gives some of them a colour, as the A and B of the HUD below have.
- **`pictures`** has your own art in place of both: `"pictures": { "pad.a": "mymod:image/a_button", "key.space": "mymod:image/space" }`. Those you leave out are still drawn as a name in a box.
- **`height`** is how tall they are, in the menu's units.

A controller's are `pad.a`, `pad.b`, `pad.x`, `pad.y`, `pad.lb`, `pad.rb`, `pad.lt`, `pad.rt`, `pad.start`, `pad.view`, `pad.left_stick`, `pad.right_stick` and `pad.dpad`, and `pad.ls` and `pad.rs` are the sticks pressed in. The mouse's are `mouse.left`, `mouse.right`, `mouse.middle` and `mouse.move`. A key is `key.` and its name: `key.e`, `key.space`, `key.wasd`.

In the editor, *Controller* over a menu's Preview shows them as a controller's, and `mod picture` does with `--pad`.

### A HUD of your own

This is a whole HUD in one file, `records/hud.json`, with none of your own art in it: hints at the top, a sundial, the party together in one frame, and a compass, or the minimap where there is one.

```jsonc
[
  { "id": "mymod:menulook/panel", "box": { "fill": [18, 14, 12, 225], "border": 2, "borderColor": [178, 128, 62, 255], "corners": { "topLeft": 6, "topRight": 6, "bottomRight": 6, "bottomLeft": 6 } } },
  { "id": "mymod:menulook/face", "box": { "fill": [52, 40, 96, 255], "border": 1, "borderColor": [214, 172, 96, 255] } },
  { "id": "mymod:menulook/name", "color": [240, 226, 196, 255] },
  { "id": "mymod:menulook/bar", "box": { "fill": [0, 0, 0, 200], "border": 1, "borderColor": [90, 64, 36, 255] } },
  { "id": "mymod:menulook/health", "box": { "fill": [196, 44, 32, 255] } },
  { "id": "mymod:menulook/ring", "picture": { "tint": [255, 206, 120, 190] } },
  { "id": "mymod:menulook/hint", "color": [246, 240, 226, 255], "box": { "fill": [0, 0, 0, 96], "feather": { "left": 14, "top": 14, "right": 14, "bottom": 14 } },
    "buttons": { "cap": "mymod:menulook/cap", "colors": { "pad.a": [130, 230, 120, 255], "pad.b": [250, 110, 96, 255] } } },
  { "id": "mymod:menulook/cap", "color": [255, 255, 255, 255], "box": { "fill": [40, 44, 56, 235], "border": 1, "borderColor": [170, 176, 190, 255], "corners": { "topLeft": 4, "topRight": 4, "bottomRight": 4, "bottomLeft": 4 } } },

  { "id": "mymod:menu/hud", "label": "A framed HUD", "kind": "TrekHud", "resolution": "Native",
    "styles": { "aidyn:menustyle/smaller": { "height": 360, "root": "hud" } },
    "elements": {
      "hud": { "width": "fill", "height": "fill" },

      "hints": { "parent": "hud", "x": 18, "y": 16, "look": "mymod:menulook/hint",
        "text": "{button.move} Walk\n{button.camera} Camera\n{button.use} Talk, open, search\n{button.portraits} Party\n{button.sneak} + {button.move} Sneak\n{button.pause} Pause menu" },

      "sundial": { "parent": "hud", "at": [0, 1], "x": 24, "y": -22, "look": "mymod:menulook/ring", "image": "aidyn:image/0x001B" },
      "rays": { "parent": "sundial", "at": [0.5, 0.5], "image": "aidyn:image/0x01BA", "tint": [255, 214, 150, 110] },
      "moon": { "parent": "sundial", "order": 1, "at": [0.5, 0.5], "visible": { "bind": "sky" }, "image": { "bind": "moon.picture" }, "tint": [190, 200, 255, 200] },
      "sun": { "parent": "sundial", "order": 2, "at": [0.5, 0.5], "visible": { "bind": "sky" }, "image": "aidyn:image/0x01BB",
        "orbit": { "angle": { "bind": "time.hour", "stops": [[0, 180], [24, 540]] }, "radius": 26 },
        "tint": { "bind": "time.hour", "stops": [[5, [120, 100, 190, 120]], [7, [255, 200, 130, 255]], [19, [255, 200, 130, 255]], [21, [120, 100, 190, 120]]] } },

      "party": { "parent": "hud", "order": 1, "at": [0.5, 1], "y": { "bind": "raised", "stops": [[0, 90], [1, -10]] }, "glide": 28, "look": "mymod:menulook/panel",
        "padding": { "left": 5, "top": 7, "right": 5, "bottom": 6 }, "stack": "Row", "rows": { "bind": "party", "as": "member" } },
      "place": { "parent": "party", "visible": { "bind": "member.there" }, "margin": { "left": 3, "right": 3 }, "stack": "Column", "align": [0.5, 0], "gap": 2 },
      "face": { "parent": "place", "width": 48, "height": 48, "padding": { "left": 2, "top": 2, "right": 2, "bottom": 2 }, "look": "mymod:menulook/face", "image": { "bind": "member.portrait" },
        "tint": { "bind": "member.dead", "stops": [[0, [255, 255, 255, 255]], [1, [90, 80, 90, 255]]] } },
      "name": { "parent": "place", "order": 1, "maxWidth": 48, "ellipsis": true, "text": "{member.name}", "look": "mymod:menulook/name" },
      "bar": { "parent": "place", "order": 2, "width": 48, "height": 5, "padding": { "left": 1, "top": 1, "right": 1, "bottom": 1 }, "look": "mymod:menulook/bar" },
      "health": { "parent": "bar", "width": { "bind": "member.health", "stops": [[0, "0%"], [1, "100%"]] }, "height": "fill", "glide": 20, "look": "mymod:menulook/health" },

      "compass": { "parent": "hud", "order": 2, "at": [1, 1], "x": -24, "y": -22, "visible": { "bind": "minimap", "inverted": true }, "look": "mymod:menulook/ring", "image": "aidyn:image/0x001B" },
      "north": { "parent": "compass", "at": [0.5, 0.5], "image": "aidyn:image/0x0018", "orbit": { "angle": { "bind": "heading", "stops": [[0, 0], [360, -360]] }, "radius": 27 },
        "tint": { "bind": "heading.north", "stops": [[-1, [255, 255, 255, 60]], [1, [255, 255, 255, 255]]] } },
      "east": { "parent": "compass", "at": [0.5, 0.5], "image": "aidyn:image/0x0017", "orbit": { "angle": { "bind": "heading", "stops": [[0, 90], [360, -270]] }, "radius": 27 },
        "tint": { "bind": "heading.east", "stops": [[-1, [255, 255, 255, 60]], [1, [255, 255, 255, 255]]] } },
      "south": { "parent": "compass", "at": [0.5, 0.5], "image": "aidyn:image/0x0019", "orbit": { "angle": { "bind": "heading", "stops": [[0, 180], [360, -180]] }, "radius": 27 },
        "tint": { "bind": "heading.south", "stops": [[-1, [255, 255, 255, 60]], [1, [255, 255, 255, 255]]] } },
      "west": { "parent": "compass", "at": [0.5, 0.5], "image": "aidyn:image/0x001A", "orbit": { "angle": { "bind": "heading", "stops": [[0, 270], [360, -90]] }, "radius": 27 },
        "tint": { "bind": "heading.west", "stops": [[-1, [255, 255, 255, 60]], [1, [255, 255, 255, 255]]] } },

      "minimap": { "parent": "hud", "order": 2, "at": [1, 1], "x": -16, "y": -14, "width": 84, "height": 84, "padding": { "left": 3, "top": 3, "right": 3, "bottom": 3 },
        "visible": { "bind": "minimap" }, "look": "mymod:menulook/panel" },
      "plan": { "parent": "minimap", "width": "fill", "height": "fill", "map": {} }
    } },
  { "patch": "aidyn:game/0", "menus": { "TrekHud": "mymod:menu/hud" } }
]
```

- **It has one style,** 360 units tall, so it's that whichever menu style the player picks. The game's font and pictures come in at the size they have in *Smaller*, which has 360 lines.
- **`hints`** is one text with a `\n` between its lines, with [buttons](#buttons-in-a-text) in it.
- **`sundial`**: the sun's `orbit` takes it once round in a day, from the foot at midnight to the top at noon, and its `tint` dims it by night. `rays` and `moon` are in the ring, so they go where it goes.
- **`party`** is the frame, and its rows are the four places in the party. `place` is only there with someone in it, and the frame is as wide as those there are. That's why the room between them is `place`'s `margin`: a `gap` would be there for an empty place too.
- **`face`** has both a box and the portrait, and its `padding` keeps the picture off the box's line. Someone who's dead is darker, by the `tint`.
- **`y`** goes by `raised`, so that B puts the party away and walking brings it down, as in the game's own HUD, and `glide` is how long that takes.
- **`compass`**: each letter goes round by the way the camera looks, and is brightest at the top, where it's looking. `heading.north` is 1 when that's north and −1 when it's south.
- The last record has the game use it.

To see it: `hbht-cli mod picture mymod:menu/hud hud.png --situation night --pad`.

### A battle's screen

In a battle there are two menus. `Battle` is all that's over the arena: the portraits with their bars, the log and the radar. `BattleMenu` is the list of spells or potions that comes up while its button is held. The game's own, `aidyn:menu/battle` and `aidyn:menu/battle_menu`, can be [patched](#moving-things-and-adding-some) like any other. This makes the log's box a little taller:

```jsonc
{ "patch": "aidyn:menu/battle", "elements": { "log": { "height": 60 } } }
```

Or make one of your own. This has the party along the foot with their health in numbers, the enemies along the top with those still to come under them, and a larger radar in the corner. It's one file, `records/battle.json`, with no art or font of its own:

```jsonc
[
  { "id": "mymod:menulook/card", "box": { "fill": [14, 16, 26, 215], "border": 2, "borderColor": [96, 104, 132, 255], "corners": { "topLeft": 10, "topRight": 10, "bottomRight": 10, "bottomLeft": 10 } } },
  { "id": "mymod:menulook/glow", "box": { "fill": [255, 206, 110, 30], "border": 4, "borderColor": [255, 206, 110, 255], "corners": { "topLeft": 12, "topRight": 12, "bottomRight": 12, "bottomLeft": 12 } } },
  { "id": "mymod:menulook/round", "picture": { "corners": { "topLeft": 8, "topRight": 8, "bottomRight": 8, "bottomLeft": 8 } } },
  { "id": "mymod:menulook/words", "color": [232, 234, 242, 255], "shadow": { "color": [0, 0, 0, 200], "x": 2, "y": 2 } },
  { "id": "mymod:menulook/dial", "box": { "fill": [14, 16, 26, 190], "border": 2, "borderColor": [96, 104, 132, 255], "corners": { "topLeft": 110, "topRight": 110, "bottomRight": 110, "bottomLeft": 110 } } },

  { "id": "mymod:menu/battle", "label": "A battle HUD", "kind": "Battle", "resolution": "Native",
    "styles": { "aidyn:menustyle/smallest": { "height": 1080, "root": "hud" } },
    "elements": {
      "hud": { "width": "fill", "height": "fill" },

      "party": { "parent": "hud", "at": [0.5, 1], "y": -28, "stack": "Row", "gap": 14, "rows": { "bind": "party", "as": "ally" } },
      "ally": { "parent": "party", "width": 220, "height": 92, "y": { "bind": "ally.turn", "stops": [[0, 0], [1, -14]] }, "glide": 14, "ease": "Out", "look": "mymod:menulook/card",
        "visible": { "bind": "ally.there" }, "opacity": { "bind": "ally.down", "stops": [[0, 1], [1, 0.45]] } },
      "ally_glow": { "parent": "ally", "order": 1, "width": "fill", "height": "fill", "look": "mymod:menulook/glow", "opacity": { "bind": "ally.turn", "stops": [[0, 0], [1, 1]] }, "glide": 14 },
      "ally_face": { "parent": "ally", "x": 10, "y": 10, "width": 72, "height": 72, "image": { "bind": "ally.portrait", "otherwise": "aidyn:image/0x0125" }, "look": "mymod:menulook/round" },
      "ally_name": { "parent": "ally", "x": 92, "y": 8, "width": 120, "text": "{ally.name}", "ellipsis": true, "look": "mymod:menulook/words" },
      "ally_bar": { "parent": "ally", "x": 92, "y": 40, "width": 116, "height": 12, "fill": [0, 0, 0, 220] },
      "ally_lost": { "parent": "ally_bar", "width": { "bind": "ally.health", "stops": [[0, "0%"], [1, "100%"]] }, "height": "fill", "glide": 90, "ease": "InOut", "fill": [240, 226, 190, 255] },
      "ally_health": { "parent": "ally_bar", "order": 1, "width": { "bind": "ally.health", "stops": [[0, "0%"], [1, "100%"]] }, "height": "fill", "glide": 20, "ease": "Out",
        "fill": { "bind": "ally.health", "stops": [[0, [214, 48, 40, 255]], [0.5, [226, 176, 52, 255]], [1, [84, 190, 96, 255]]] } },
      "ally_points": { "parent": "ally", "x": 92, "y": 58, "text": "{ally.health.now} / {ally.health.most}", "look": "mymod:menulook/words" },

      "enemies": { "parent": "hud", "at": [0.5, 0], "y": 24, "stack": "Row", "gap": 14, "rows": { "bind": "enemies", "as": "enemy" } },
      "enemy": { "parent": "enemies", "width": 250, "height": 74, "look": "mymod:menulook/card", "visible": { "bind": "enemy.fighting" }, "enter": { "y": -90, "opacity": 0 }, "glide": 24, "ease": "Out" },
      "enemy_face": { "parent": "enemy", "x": 9, "y": 9, "width": 56, "height": 56, "image": { "bind": "enemy.portrait", "otherwise": "aidyn:image/0x0125" }, "look": "mymod:menulook/round" },
      "enemy_name": { "parent": "enemy", "x": 76, "y": 8, "width": 166, "text": "{enemy.name}", "ellipsis": true, "look": "mymod:menulook/words",
        "ink": { "color": { "bind": "enemy.mark", "stops": [["Nothing", [232, 234, 242, 255]], ["Fleeing", [240, 176, 40, 255]], ["CanAttack", [150, 214, 150, 255]], ["CanCast", [224, 150, 150, 255]], ["Attacked", [70, 255, 90, 255]], ["Cast", [255, 74, 74, 255]]] } } },
      "enemy_bar": { "parent": "enemy", "x": 76, "y": 36, "width": 160, "height": 8, "fill": [0, 0, 0, 220] },
      "enemy_lost": { "parent": "enemy_bar", "width": { "bind": "enemy.health", "stops": [[0, "0%"], [1, "100%"]] }, "height": "fill", "glide": 90, "ease": "InOut", "fill": [240, 226, 190, 255] },
      "enemy_health": { "parent": "enemy_bar", "order": 1, "width": { "bind": "enemy.health", "stops": [[0, "0%"], [1, "100%"]] }, "height": "fill", "glide": 20, "ease": "Out", "fill": [206, 58, 50, 255] },
      "enemy_points": { "parent": "enemy", "order": 1, "x": 172, "y": 45, "text": "of {enemy.hidden.health.most}", "visible": { "bind": "enemy.health.known" }, "look": "mymod:menulook/words" },

      "waiting": { "parent": "hud", "at": [0.5, 0], "y": 110, "stack": "Row", "gap": 6, "rows": { "bind": "enemies", "as": "enemy" } },
      "waits": { "parent": "waiting", "width": 36, "height": 36, "visible": { "bind": "enemy.reserve" }, "image": { "bind": "enemy.portrait", "otherwise": "aidyn:image/0x0125" }, "look": "mymod:menulook/round",
        "opacity": { "bind": "enemy.down", "stops": [[0, 0.9], [1, 0.3]] } },

      "log": { "parent": "hud", "order": 1, "at": [0.5, 1], "y": -148, "width": 720, "padding": { "left": 20, "top": 10, "right": 20, "bottom": 10 }, "look": "mymod:menulook/card" },
      "line": { "parent": "log", "width": "fill", "text": "{line}", "wrap": true, "textAlign": "Center", "look": "mymod:menulook/words" },

      "radar": { "parent": "hud", "order": 2, "at": [1, 1], "x": -28, "y": -28, "width": 220, "height": 220, "look": "mymod:menulook/dial" },
      "ahead": { "parent": "radar", "at": [0.5, 0], "y": 8, "width": 4, "height": 16, "fill": [160, 168, 196, 255] },
      "bodies": { "parent": "radar", "width": "fill", "height": "fill", "rows": { "bind": "bodies", "as": "body" } },
      "body": { "parent": "bodies", "at": [0.5, 0.5], "width": 10, "height": 10, "orbit": { "angle": { "bind": "body.bearing" }, "radius": { "bind": "body.distance", "stops": [[0, 0], [40, 98]] } },
        "fill": { "bind": "body.side", "stops": [["Middle", [255, 214, 90, 255]], ["Party", [96, 214, 110, 255]], ["Others", [230, 66, 58, 255]]] },
        "opacity": { "bind": "body.aimed", "stops": [["Unaimed", 1], ["Passed", 0.4], ["Taken", 1]] } }
    } },

  { "patch": "aidyn:game/0", "menus": { "Battle": "mymod:menu/battle" } }
]
```

- **It's `Native` and 1,080 units tall,** so its lines are fine and its corners round. Its style is the game's *Smallest*, so the game's font and pictures come in at that size, which suits so much on the screen.
- **`party` and `enemies`** are lists with a row for everyone. In `enemies` the first four are on the field and the rest wait, so `enemies` shows those who are `fighting`, and `waiting` those in `reserve`. A row that isn't shown takes no room, and has no `gap`.
- **The bars** `glide` to where they belong. `ally_lost` is the same bar under it in a pale colour, and slower, so what a blow took stays for a moment.
- **A row goes by who's in it, not by its place.** When someone comes on, their card comes down from the top by its `enter`.
- **`fill` and `ink`'s `color`** can go by names, as `mark`'s do: what the player is aiming at someone.
- **`radar`**: each body is on an `orbit` by its `bearing` and its `distance`, 0 to 40 steps, held at the edge past that.
- **What starts with `hidden`** is what the game doesn't tell the player, such as an enemy's hit points in numbers or whose turn is next. It's yours to show, but it makes the game easier. This one shows an enemy's most hit points only where `health.known` is set, once Sense Aura has told the player.

For the held menu, whatever yours shows, letting the button go chooses the row that the cursor is on. Give its list `"scroll": { "carriesCursor": true }`, so that the mouse's wheel takes the cursor along.

To see it: `hbht-cli mod picture mymod:menu/battle battle.png --situation aim-attack --size 1920x1080`. [What a battle's menus know](systems/menus.md#battle) is all there.

### A menu of your own

A menu whose `kind` is `Custom` is a screen that the game never had. It says itself what it shows, its **`values`**, and what the player can do on it, its **`commands`**. Nothing opens it until you say so, by the op `menu.open`: in a trigger, in a conversation's effect, or when an item's used.

This is a notice board with three jobs on it. A job that's taken is a flag, so a save keeps it, and the board is filled from the flags whenever it's opened. It's two files, `records/board.json`:

```jsonc
[
  { "id": "mymod:flag/rats", "label": "Took the job in the cellar" },
  { "id": "mymod:flag/parcel", "label": "Took the parcel" },
  { "id": "mymod:flag/wolves", "label": "Took the wolves" },

  { "id": "mymod:menulook/board", "box": { "fill": [96, 62, 34, 245], "border": 2, "borderColor": [48, 28, 14, 255], "corners": { "topLeft": 4, "topRight": 4, "bottomRight": 4, "bottomLeft": 4 } } },
  { "id": "mymod:menulook/paper", "box": { "fill": [226, 208, 166, 255] } },
  { "id": "mymod:menulook/picked", "box": { "fill": [255, 244, 206, 255], "border": 1, "borderColor": [150, 60, 30, 255] } },
  { "id": "mymod:menulook/title", "color": [246, 226, 180, 255] },
  { "id": "mymod:menulook/ink", "color": [60, 36, 24, 255] },

  { "id": "mymod:menu/board", "label": "The notice board", "kind": "Custom", "resolution": "Lines", "fadeIn": 8, "fadeOut": 8,
    "values": {
      "left": { "kind": "Number" },
      "jobs": { "kind": "List", "cursor": true, "row": { "name": "Text", "pay": "Number", "taken": "Flag" } }
    },
    "commands": {
      "take": { "label": "Takes the job", "takes": "Row", "list": "jobs", "button": "Accept",
        "do": [{ "op": "lua", "file": "mymod:board.lua", "handler": "take", "writes": ["mymod:flag/rats", "mymod:flag/parcel", "mymod:flag/wolves"] }] }
    },
    "opens": [{ "op": "lua", "file": "mymod:board.lua", "handler": "fill", "reads": ["mymod:flag/rats", "mymod:flag/parcel", "mymod:flag/wolves"] }],
    "styles": { "aidyn:menustyle/original": { "height": 240, "root": "screen" } },
    "elements": {
      "screen": { "width": "100%", "height": "100%" },
      "board": { "parent": "screen", "at": [0.5, 0.5], "width": 220, "stack": "Column", "align": [0.5, 0], "gap": 6, "padding": { "left": 10, "top": 8, "right": 10, "bottom": 8 }, "look": "mymod:menulook/board" },
      "title": { "parent": "board", "text": "Work, {left} going", "look": "mymod:menulook/title" },
      "jobs": { "parent": "board", "order": 1, "width": "fill", "stack": "Column", "gap": 4, "rows": { "bind": "jobs", "as": "job" } },
      "job": { "parent": "jobs", "width": "fill", "height": 22, "look": "mymod:menulook/paper", "press": "take" },
      "picked": { "parent": "job", "width": "fill", "height": "fill", "look": "mymod:menulook/picked", "visible": { "bind": "job.chosen" } },
      "name": { "parent": "job", "order": 1, "at": [0, 0.5], "x": 8, "text": "{job.name}", "maxWidth": 134, "ellipsis": true, "look": "mymod:menulook/ink", "opacity": { "bind": "job.taken", "stops": [[0, 1], [1, 0.4]] } },
      "pay": { "parent": "job", "order": 1, "at": [1, 0.5], "x": -8, "text": "{job.pay} gold", "look": "mymod:menulook/ink", "visible": { "bind": "job.taken", "inverted": true } },
      "gone": { "parent": "job", "order": 1, "at": [1, 0.5], "x": -8, "text": "Taken", "look": "mymod:menulook/ink", "visible": { "bind": "job.taken" }, "opacity": 0.4 },
      "keys": { "parent": "board", "order": 2, "text": "{button.menu_accept} Take   {button.menu_back} Leave", "look": "mymod:menulook/title" }
    } },

  { "id": "mymod:trigger/board", "on": "item.used", "subject": "aidyn:item/0x0100", "do": [{ "op": "menu.open", "menu": "mymod:menu/board" }] }
]
```

and `lua/board.lua`:

```lua
local board = {}

local jobs = {
  { name = 'Rats in the cellar', pay = 10, flag = 'mymod:flag/rats' },
  { name = 'A parcel for Erromon', pay = 25, flag = 'mymod:flag/parcel' },
  { name = 'Wolves on the road', pay = 60, flag = 'mymod:flag/wolves' },
}

function board.fill()
  local rows, left = {}, 0
  for i, job in ipairs(jobs) do
    local taken = flag.isSet(job.flag)
    if not taken then left = left + 1 end
    rows[i] = { name = job.name, pay = job.pay, taken = taken }
  end
  menu.set('jobs', rows)
  menu.set('left', left)
end

function board.take(e)
  if e.values.taken then
    message.show("You've taken that one.")
    return
  end
  flag.set(jobs[e.row].flag)
  board.fill()
  message.show(e.values.name .. ': ' .. e.values.pay .. ' gold when it\'s done.')
end

return board
```

- **`values`** each have a `kind`: `Text`, `Number`, `Flag`, `Image`, `Measure` or `List`. One can have a `start`. An element binds one as it binds the game's in any menu, and a list's rows are bound by `rows`. `job.chosen` is there without your saying so, as `cursor` gives the list one.
- **`opens`** is ops that run before it's first drawn, and here that's what fills the list.
- **A command** has ops to `do`, as a trigger has, and can have an `if`. This one takes a row of `jobs`, so its handler is given `e.row`, counted from 1, and that row's `e.values`. The `press` on `job` asks for it with a click, and its `button` with a pad or a key.
- **`menu.set`** changes what the menu shows. Without Lua it's an op: `{ "op": "menu.set", "value": "left", "to": 2 }`.
- **The player can always leave.** Start closes it whatever you do, and so does B, unless a command called `back` has B do something else.
- **It sounds like the game's menus,** as it comes up and goes, as the cursor moves, and as a command is done or refused. `"sounds": { "opens": { "sound": "mymod:sequence/creak" }, "cursor": {} }` has it creak open, and the cursor silent.
- **Its values go when it closes.** What's to be remembered is a flag.
- **The world waits** while it's up, unless you give it `"heldBy": false`.
- **The trigger** has the game's Letter to Txomin open it, `aidyn:item/0x0100`, once it's used in the pause menu. For a board on a wall, put the same `menu.open` in the effect of a sign's script. It comes up once the conversation is over.

`hbht-cli mod picture mymod:menu/board board.png` is a picture of it, with rows made up for the ones that Lua fills. In the editor, *Use it* on its Preview has your clicks press things, and says what each would do.

### Something of yours alongside the HUD

A mod that puts its own HUD in the game's place takes the place from every other mod's. One that only adds something needn't. **`alongside`** in the game record has a HUD of yours shown with the game's, whichever that is, and with other mods' too. It's of the kind `TrekHud` or, for a battle, `Battle`. This one says what jobs have been taken from the board above. `records/tracker.json`:

```jsonc
[
  { "id": "mymod:setting/tracker", "name": "Job Tracker", "control": { "key": "key.j" },
    "values": [{ "key": "all", "name": "Every Job" }, { "key": "count", "name": "How Many" }, { "key": "off", "name": "Off" }] },

  { "id": "mymod:menulook/tracker", "color": [250, 236, 200, 255], "box": { "fill": [0, 0, 0, 110], "feather": { "left": 10, "top": 6, "right": 10, "bottom": 6 } } },
  { "id": "mymod:menulook/to_do", "color": [250, 236, 200, 255] },

  { "id": "mymod:menu/tracker", "label": "The jobs that have been taken", "kind": "TrekHud", "resolution": "Native",
    "lua": { "file": "mymod:tracker.lua", "has": ["Tick"] },
    "own": { "count": { "kind": "Number" }, "any": { "kind": "Flag" } },
    "styles": { "aidyn:menustyle/smaller": { "height": 360, "root": "hud" } },
    "elements": {
      "hud": { "width": "100%", "height": "100%", "visible": { "bind": "setting.mymod:tracker", "is": ["all", "count"] } },
      "tracker": { "parent": "hud", "at": [1, 0], "x": -14, "y": 14, "stack": "Column", "gap": 3, "padding": { "left": 8, "top": 5, "right": 8, "bottom": 5 }, "look": "mymod:menulook/tracker", "visible": { "bind": "any" } },
      "count": { "parent": "tracker", "text": "Jobs: {count}", "look": "mymod:menulook/to_do" },
      "list": { "parent": "tracker", "order": 1, "stack": "Column", "gap": 2, "visible": { "bind": "setting.mymod:tracker", "is": "all" } },
      "rats": { "parent": "list", "text": "Rats in the cellar", "look": "mymod:menulook/to_do", "visible": { "bind": "flag.mymod:rats" } },
      "parcel": { "parent": "list", "order": 1, "text": "A parcel for Erromon", "look": "mymod:menulook/to_do", "visible": { "bind": "flag.mymod:parcel" } },
      "wolves": { "parent": "list", "order": 2, "text": "Wolves on the road", "look": "mymod:menulook/to_do", "visible": { "bind": "flag.mymod:wolves" } }
    } },

  { "patch": "aidyn:game/0", "alongside": { "mymod:menu/tracker": {} } }
]
```

and `lua/tracker.lua`:

```lua
function tick()
  local count = 0
  for _, job in ipairs({ 'rats', 'parcel', 'wolves' }) do
    if menu.get('flag.mymod:' .. job) then count = count + 1 end
  end
  menu.set('count', count)
  menu.set('any', count > 0)
end
```

- **`flag.mymod:rats`** is the flag `mymod:flag/rats`: its ID with `flag.` before it and no `flag/` in it. A HUD and a menu of your own know every flag, the game's too.
- **`setting.mymod:tracker`** is a switch for the player, by a `setting` record. The options have a page for them, **Mods**, under your mod's name, and what the player picks is kept with their settings. Without `values` one is on or off, and a menu has it as a flag. With them it's one of a few, and `is` asks which. In a text it's what the player reads: `{setting.mymod:tracker}` is *Every Job*.
- **It's only for how things look.** No trigger, script or handler can ask what one is.
- **`control`** gives it a key, which steps it while the player walks about, and they can change it on the Controls page. If the game or another mod has the key already, yours begins with none.
- **`lua`** here is of another sort than a handler. It's the menu's own: it runs while the menu's up and [keeps what it has](systems/menus.md#a-menus-lua) from one call to the next, and it draws and can't touch the game. `menu.get` reads what the menu could show, and `menu.set` sets what the menu has as its `own`. `has` says which functions are in the file: `Opened`, `Tick`, `Pressed` and `Pointed`.
- **To see it with some jobs taken,** `hbht-cli mod picture mymod:menu/tracker tracker.png --set flag.mymod:rats=true,flag.mymod:wolves=true`, or tick them under *Values* on its Preview.
- **`order`** in `alongside`, `{ "order": 1 }`, puts one over another.

### Hints that a key hides

The [HUD of your own](#a-hud-of-your-own) has its hints up for good. With this beside it, in a file whose name comes after, the player can be rid of them:

```jsonc
[
  { "id": "mymod:setting/hints", "name": "Button Hints", "control": { "key": "key.h", "button": "pad.rs" } },
  { "patch": "mymod:menu/hud", "elements": {
    "hints": { "visible": { "bind": "setting.mymod:hints" },
      "text": "{button.move} Walk\n{button.camera} Camera\n{button.use} Talk, open, search\n{button.portraits} Party\n{button.sneak} + {button.move} Sneak\n{button.pause} Pause menu\n{button.setting.mymod:hints} Hide these" }
  } }
]
```

- **`{button.setting.mymod:hints}`** is the button for it, as `{button.use}` is for the game's. It's whatever the player has made it.

### Parts: made once, used in many places

A frame, a button or a member's card that several menus have can be a menu of its own, whose kind is `Part`. Others hold it, and tell it what's different each time. Here's a plate with a title over whatever's put in it. The conversation box has two of them over it, one round the speaker's portrait and a fainter one round what they say:

```jsonc
[
  { "id": "mymod:menulook/plate", "color": [255, 225, 150, 255], "box": { "fill": [20, 30, 70, 255], "border": 1, "borderColor": [190, 160, 90, 255] } },
  { "id": "mymod:menu/plate", "kind": "Part", "resolution": "Lines",
    "parameters": {
      "title": { "kind": "Text", "label": "What it says at the top" },
      "solid": { "kind": "Measure", "otherwise": 1 }
    },
    "elements": {
      "plate": { "stack": "Column", "gap": 2, "padding": { "left": 4, "top": 4, "right": 4, "bottom": 4 }, "look": "mymod:menulook/plate", "group": true, "opacity": { "bind": "solid" } },
      "title": { "parent": "plate", "text": "{title}", "look": "aidyn:menulook/conversation_line" },
      "inside": { "parent": "plate", "order": 1, "slot": true }
    } },
  { "patch": "aidyn:menu/conversation", "elements": {
      "who": { "parent": "box", "at": [0, 0], "pivot": [0, 1], "y": -8, "menu": "mymod:menu/plate", "with": { "title": { "bind": "speaker.name" } } },
      "who_face": { "parent": "who", "image": { "bind": "speaker.portrait", "otherwise": "aidyn:image/0x0125" } },
      "note": { "parent": "box", "at": [1, 0], "pivot": [1, 1], "y": -8, "menu": "mymod:menu/plate", "with": { "title": "Said", "solid": 0.6 } },
      "note_text": { "parent": "note", "width": 80, "wrap": true, "text": "{line}", "look": "aidyn:menulook/conversation_line" }
    } }
]
```

- **`parameters`** are what it's told, each with its kind: `Text`, `Flag`, `Image`, `Number`, `Measure` for a number that needn't be whole, or `Command` for [what a click asks for](#long-lists-and-things-to-click). In the part they're names like any other. `otherwise` is what one is if it isn't told, and one without has to be, but for a picture or a command.
- **`menu`** has an element hold the part, and **`with`** tells it: a value, or a `bind` to something the menu knows. For what changes all the time, as `heading` does, the parameter needs `"moves": true`.
- **`slot`** is where everything goes that's in the element holding the part, as the portrait is in `who`. What's there can go by anything the menu knows. The part itself knows only what it's told.
- **`group`** has the plate fade as one picture. Without it, at 0.6 the blue would show through the text, and anything under anything else would show through that.
- A part can hold others. The editor shows one by itself, with each parameter's label where it isn't told anything.

### Something in 3D

An element can show an actor or a scene, the game's or [your own](#models), with `scene`. This has Alaron walking beside the conversation box, in a plate that opens like a pair of doors as the box comes up:

```jsonc
[
  { "id": "mymod:menulook/stage", "box": { "fill": [40, 50, 80, 255] } },
  { "patch": "aidyn:menu/conversation",
    "tracks": { "doors": { "stops": { "shut": 0, "open": 20 } } },
    "transitions": { "opening": { "moves": [{ "track": "doors", "from": "shut", "to": "open" }] }, "closing": { "moves": [{ "track": "doors", "to": "shut" }] } },
    "elements": {
      "doors": { "parent": "box", "at": [1, 0], "pivot": [1, 1], "y": -8, "width": 70, "height": 100,
        "clip": { "left": { "bind": "doors", "stops": [[0, 35], [20, 0]] }, "right": { "bind": "doors", "stops": [[0, 35], [20, 0]] } } },
      "stage": { "parent": "doors", "width": "fill", "height": "fill", "look": "mymod:menulook/stage",
        "scene": { "of": "aidyn:actor/0x25F9", "request": "aidyn:request/2", "turn": 30 } }
    } }
]
```

- **`of`** is what's shown. An actor does what `request` asks, over and over, or stands idle; a scene plays an `animation`.
- With no **`camera`** all of it is in sight, from the front. `"camera": { "at": [0, 1.6, 2], "aim": [0, 1.5, 0] }` puts one somewhere, in the model's own units.
- With no **`light`** it's lit from the front. `ambient` and `lamps` are for your own: `"light": { "ambient": [90, 90, 120, 255], "lamps": [{ "color": [255, 220, 160, 255], "from": [1, 1, 1] }] }`.
- **`show`** has only some of its parts drawn, by the names in its model, or those that `parts` in the actor's record gives them.
- **`tracks`** are lines that things move along, a step a tick, and **`transitions`** send them from stop to stop as the menu opens and closes. Anything that can go by the way the camera looks can go by one: `opacity`, `shift`, `turn` and the rest.
- **`clip`** cuts off what's in the element at its edges, or further in. An edge can go by a part of a 3D scene too: [the format](systems/menus.md#edges) has how.

### If something's wrong

A menu with a mistake is refused by the game. In the editor its Preview still shows what it can, and the Problems panel and `hbht-cli mod check` say which element and what to do about it:

```
elements.line.parent: line is in "wrods", and the menu has no element called that.
elements.choice.text: choice goes by "choice.txt", and the conversation box knows nothing called that. There's line, speaker.name, choice.text, choice.number.
elements.portrait.at: frame is a stack, which places what's in it one after another, so portrait has no at of its own: frame's align places them all, and x and y move this one.
```

## Lua

For what records and triggers can't say: arithmetic, a table to look things up in, a choice among many. A handler is a function in a file in your plugin's `lua/` folder, called by a `lua` op. [Lua](systems/lua.md) has the whole of it.

### Calling a handler

```jsonc
// In records/bounty.json, the trigger's do.
{ "op": "lua", "file": "sample:bounty.lua", "handler": "onKill", "writes": ["sample:flag/hunted"] }
```

- `file` is your plugin's ID, a colon, and the file's path in `lua/`: `sample:bounty.lua`, or `sample:quests/maren.lua` in a folder.
- `handler` is the function. Define it as a global (`function onKill(e) … end`), or as a field of a table the file returns (`local M = {} function M.onKill(e) … end return M`).
- `reads` and `writes` list **every flag, item and character the handler touches**: `reads` what it only reads (a line's speaker among them), `writes` what it sets, clears, gives, takes, heals or raises (and may also read). Gold, the leader `battle.heal()` heals with no one named, and stats, skills and spells need no listing. Touching anything else stops the handler. The lists are how the editor's quest atlas sees what your Lua does.
- `args`, if you give it, is a set of strings by name that the handler gets as `e.args`: `"args": { "line": "Not yet..." }`. One handler can then serve several triggers.

Put the op where it should run:

- **On an event**, in a trigger's `do`. The trigger's `on`, `subject`, `if` and `priority` decide when, as for any trigger ([events](systems/events.md)), so a handler only runs when its `if` holds.
- **As a condition**, in a trigger's `if` or a script node's `condition`. What the handler returns is the value: `true` is 1, `false` or `nil` 0, or a whole number. An `If` takes its first link at 1, and a trigger's condition holds at 1 or in its `between`.
- **In a conversation or cut-scene**, as a node's `effect` (or `setup`).

### Writing one

```lua
-- lua/bounty.lua
local bounties = { ['aidyn:entity/0x026E'] = { name = 'giant rat', gold = 2 } }

function onKill(e)
  local beast = bounties[e.subject]
  if beast == nil then return end
  local gold = beast.gold
  if e.round <= 2 then gold = gold * 2 end
  party.addGold(gold)
  message.show(string.format("Maren's bounty: %d gold for the %s.", gold, beast.name))
  if not flag.isSet('sample:flag/hunted') then flag.set('sample:flag/hunted') end
end
```

The handler is given one table, what it runs on: `e.event` (the event's name), `e.subject` (what it's about, as an ID such as `aidyn:entity/0x026E`), `e.round`, `e.side` and `e.hitsTaken` in a battle, `e.striker`, `e.strikerSide`, `e.damage` and `e.spell` on `blow.landing`, `e.outcome` where a battle's end says, `e.text` on `cheat.entered`, `e.script` and `e.node` in a script, and `e.args`, the op's. `e.place` is `"trigger"`, `"condition"`, `"setup"` or `"effect"`.

It changes the game through functions named for the ops a trigger runs:

| Read | Change |
| --- | --- |
| `flag.isSet(id)` | `flag.set(id)`, `flag.clear(id)` |
| `party.gold()` | `party.addGold(n)`, `party.takeGold(n)` |
| `party.hasItem(id)`, `party.itemCount(id)` | `party.addItem(id)`, `party.takeItem(id)` |
| `character.stat(who, stat)`, `character.baseStat(who, stat)` | `character.raiseStat(who, stat, by)` |
| `character.skills(who)`, `character.skill(who, skill)`, `character.baseSkill(who, skill)` | `character.raiseSkill(who, skill, by)` |
| `character.spells(who)`, `character.spell(who, spell)` | `character.raiseSpell(who, spell, by)` |
| `character.protection(who)` | `character.raiseProtection(who, by)` |
| `character.hp(who)`, `character.maxHp(who)`, `character.isPresent(who)` | |
| | `message.show(text)` |
| | `world.regate()` |
| | `battle.heal([who [, amount]])`, `battle.lockLine(text [, speaker])` |
| | `battle.victoryLine([text])`, on `battle.won` |
| | `battle.spare([hour])`, `battle.hold(frames)`, on `battle.lost` |
| | `battle.damage(n)`, `battle.keelOver()`, on `blow.landing` |
| | `battle.seek(target)`, on `combatant.joining` |
| | `battle.aura(entity [, squared])`, on `round.ending` |
| | `battle.interrupt({ text =, frames =, entity = })`, on `round.ending`, `combatant.touching` and `aura.overwhelming` |

- An ID is a string, `'sample:flag/hunted'`; gold is a whole number.
- **A handler can do only what an op where it is can.** A condition or a node's setup only reads. A node's effect can't show a message, which is a trigger's op. A trigger on an event inside a battle can't take items, as a trigger's own op can't there ([events](systems/events.md#inside-a-battle)). The `battle` functions work only on an event inside a battle, and those that change how it ends only on the event before it does: `battle.victoryLine` on `battle.won`, `battle.spare` and `battle.hold` on `battle.lost`, and those that change a blow on `blow.landing`, before it's taken.
- **What it changes happens when it returns.** While it runs it sees its own changes: a flag it set reads as set, gold it gave counts. If it fails anywhere (an error, a record it didn't list, an op it can't ask for there, running too long), it changes nothing at all.
- **The `character` functions** read a party member's sheet, or in a battle any combatant's. The plain name gives what the rules use now, with gear, spells and wounds counted, and `base` what the sheet has underneath. `character.skills` and `character.spells` are lists to walk with `ipairs`, other mods' among them. A raise is for good. It works in trek, in a conversation and as a battle leaves (`battle.ending`), but not in the middle of one. Raising a spell someone doesn't know teaches them it.
- **Nothing lasts from one call to the next.** The file runs afresh every time, top to bottom, before the handler is called, so a `local` at the top or a global starts over each call. What should last goes in a flag, which a save keeps.

### Giving a character something

A sage who teaches your hero a spell needs no Lua: `{ "op": "character.raiseSpell", "spell": "mymod:spell/spark", "to": 3 }`, as a node's effect or in a trigger's `do`, teaches the party's leader Spark at level 3, or with an `entity` another member. `character.raiseStat`, `character.raiseSkill` and `character.raiseProtection` work the same way, with `by` for so much more or `to` for a value to reach ([characters](systems/characters.md#what-raises-a-sheet)).

Lua is for when how much depends on something. The base game's one handler is `aidyn.base/lua/shadow-merge.lua`, which you can open after an import: as the Shadow merges with Alaron, it walks every skill and spell the Shadow has and raises his to match. The last trigger of `aidyn.base/triggers.json` calls it.

### A scripted fight

A fight of your own needs no Lua for most of this: the battle's functions are ops first, which a trigger writes in its `do`, and that's how the base game's Goblin Ambush is carried (six triggers of `aidyn.base/triggers.json`, about flag 978 or checking it, which you can read after an import). Hang triggers on its encounter flag's battle events: `battle.started` with `battle.heal` to heal your hero, `battle.won` with `battle.victoryLine` to write your own line in the victory line's place or none, and `battle.lost` with `battle.spare` to spare the party (`{ "op": "battle.spare", "wakes": 6 }` wakes them at 6:00 the next day), `battle.hold` to hold the field a moment and `battle.lockLine` to hold your hero's words in the log under their portrait. A condition of `check.subjectSide` `Party` with `between` 0–0 tells a loss where the party fell from one the leader's death decided. Then a trigger on `battle.ended` with `check.outcome` `Spared` says where trek comes back (`trek.returnTo`).

`blow.landing` is fired as each blow with damage is about to land (an attack that hits, or a spell's damage at each of its targets), about the struck combatant's entity. A trigger on it can soften or harden the blow with `battle.damage` (1 to 255 hit points, shown and said in the log as what it takes) and put the struck down alive with `battle.keelOver` (Strength 0, so it can't act; a side with no one able loses at the next turn). `check.striker` asks who struck, `check.damage` how hard, `check.hitsTaken` how many blows have hurt the struck this battle before this one, and `check.encounter` which battle it is, so a hero who keels over at the third blow of your fight is `{ "on": "blow.landing", "subject": "<your hero>", "if": [{ "op": "check.encounter", "flag": "<your fight's flag>" }, { "op": "check.hitsTaken", "between": { "min": 2, "max": 2 } }], "do": [{ "op": "battle.keelOver" }] }`, which is how the Goblin Ambush's two triggers on it hold Alaron. A keel-over takes the Strength away for good: give it back on `battle.ended` with `party.restoreStat`. An effect's damage (a poison ageing, a flask's blast) isn't a blow and fires nothing. A handler asks for the same as functions, such as `battle.spare(6)`, for a fight that needs what a trigger can't say ([scripts](systems/scripts.md#the-ops)).

A boss with a presence is what the base game's Shadow is, and yours can be one with no code. On its entity's `combat`, an `aura` (`{ "radius": 6, "says": "%s is chilled by the Lich", "harms": { "notCategories": ["Natural"] } }`) holds anyone within its radius to a step of 1 a turn, saying its line as their turn begins, and turns the AI's walks aside at its edge; and `touches` (`{ "entity": "<your hero>", "reach": 0.5 }`) fires `combatant.touching` about it when its body reaches your hero's. Then triggers say what happens:

- `combatant.joining`, fired about each enemy as it's made, before its turns are counted: `character.raiseStat` (`{ "stat": "aidyn:stat/2", "to": 25 }` makes it quick) and `battle.seek` (`{ "target": "<your hero>" }` sends it after them, whatever its AI would choose). A condition such as `check.item` makes it so only while the party carries something.
- `round.ending`, fired first at each round's end: `battle.aura` (`{ "entity": "<your boss>" }`, or with `"squared": true` the hurt squared) hurts everyone within its aura by its radius less their distance; `check.round` and `battle.interrupt` (`{ "entity": ..., "text": "The Lich fades", "frames": 30 }`) make it leave after so many rounds, the battle over with nothing won. `check.enemy` with your boss's entity keeps the trigger to its battles.
- `combatant.touching` and `aura.overwhelming` (its aura about to fell someone, before the hurt is dealt): `battle.interrupt` ends the battle, held for its `frames` with its `text`, or at once with neither; without it, the touch does nothing and the hurt is dealt.
- `battle.ending`, fired as the battle leaves, however it ended, with everyone still there: where your hero can gain something from your boss, with the `character` ops or a handler that reads its sheet.

A battle `battle.interrupt` ends has `check.outcome` `Interrupted` on `battle.ending` and `battle.ended`, and nothing is won. Set a flag as it ends to tell which of your endings it was, and a trigger on `battle.ended` that checks the flag can play a cinematic. The base game's are the last nine triggers of `aidyn.base/triggers.json`, with the cinematic's, `aidyn:trigger/13`.

### A creature with a temper of its own

Under Battle AI: Enhanced an enemy's Intelligence, Strength, morale, weapon and spells make how it fights, so its sheet is the first thing to change. For more, give its entity's `combat` an `ai` of its own, a copy of `aidyn:ai/0` with a `mind`: `{ "exposure": 2, "lines": { "shaken": "{name} snarls and gives ground" } }` makes one that seldom holds back, and words its own line when it does. Fields left out are the port's; [combat-minds](systems/combat-minds.md#the-levers) says what each does. A patch of `aidyn:ai/0`'s `mind` changes everyone.

### What Lua here doesn't have

- No files, no clock, no `require` or `load`, no coroutines. One file can't use another's functions yet.
- `math.random` is there, drawing on the game's own saved random stream; `math.randomseed` isn't. The rest of `math` is Lua 5.2's, with angles in radians.
- A handler may run a million instructions; `string.rep`, `table.concat` and `gsub` make at most a million characters. Past either it's stopped.
- `tostring` of a table says `table: 1`, `table: 2` in the order you asked, not an address. Numbers are written `1E+300` and `Infinity` where standard Lua writes `1e+300` and `inf`. A string's length counts characters, so `#'é'` is 1.
- `print` writes to a console the game doesn't show yet.

When a handler goes wrong, the problem names your plugin, the file, the line and what happened, and the game goes on without the handler's changes: the game's warnings show it. A file that doesn't compile or isn't there stops the game from starting, as a record's mistake does.

## Your own art

A picture is a PNG, and a model a glTF, as Blender exports it. Drop the file on the editor's window, or run `hbht-cli mod bring hat.png -m mymod`: it's copied into your mod, and has an ID by its name, `mymod:image/hat`. Then name it where the game has one, by typing its name in the link's box:

```jsonc
{ "id": "mymod:item/hat", "name": "Straw Hat", "icon": "mymod:image/hat", "model": "mymod:scene/hat", … }
```

But for a sound, there's no record to write. An asset is a file in the mod's `assets` folder, and where it is says what it is: `assets/<namespace>/<type>/<name>`. So you can put one there by hand as well, or save over it from your paint program with the editor open, which shows it as you do.

| | Type | File |
| --- | --- | --- |
| A picture in the menus: an icon, a portrait, a menu's own | `image` | `assets/mymod/image/hat.png` |
| A picture on a model, or a particle's | `texture` | `assets/mymod/texture/spark.png` |
| A model | `scene` | `assets/mymod/scene/hut.glb` |
| A sound or a song | `sequence` | `assets/mymod/sequence/horn.ogg`, or `.wav`, with [a record](#sounds-and-music) for how it's played |

**To replace one of the base game's**, give the file the base game's ID: `assets/aidyn/image/0x0108.png`. In the editor, open the old one and drop yours on it, or use Edit, *Put a file in this one's place…*; by command, `mod bring grass.png aidyn:texture/0x0CDB`. A texture is replaced in every model that has it. Taking your file out (Edit, *Take out the file*, or `mod revert`) brings the old one back. Where two mods replace the same one, the one that loads later is used, and `hbht-cli conflicts` says so.

### Pictures

- **PNG, of any size** up to 4096 a side, with transparency if you like. A JPEG has to be saved as a PNG.
- **It's drawn at the size the game has for it**, however many pixels it has: one in place of the game's at the old one's size, an item's icon at 16 × 16 of the menus' pixels, a portrait at 40 × 40, and the icon of a spell, a school or a skill at 10 × 10. So a portrait of 320 × 320 is a sharper one, not a larger one. Keep the shape: a wide picture in a square's place is squashed, and the Problems panel says so.
- **A texture** in place of the game's lies on the model as the old one did, whatever its size, and is see-through where the old one was drawn that way.

### Fonts

The game writes in two fonts: the main one, and a slim one for the Party tab's lists and details. Yours can be a font file, or a picture you draw.

#### From a TTF or an OTF

1. **Bring it in.** Drop the file on the editor's window, or run `hbht-cli mod bring runes.ttf -m mymod`. That makes a font of it, `mymod:font/runes`, at a size that fits the menus.
2. **Have the game use it**: patch `aidyn:game/0`'s `mainFont`, its `slimFont`, or both.

```jsonc
{ "id": "mymod:font/runes", "label": "Runes", "fallback": "aidyn:font/0",
  "outline": { "file": "mymod:typeface/runes", "size": 8, "lineHeight": 11, "without": "<>|^_\\`~" } },
{ "patch": "aidyn:game/0", "mainFont": "mymod:font/runes" }
```

- **Fonts made of pixels look best.** The menus are only 240 pixels tall, or 360 or 480 if the player chooses, so an ordinary font has very few pixels for each letter, and its `o` and `a` can look alike. A pixel font is clean at the size it was drawn for: set `size` to that, often 8 or 16.
- **`smooth`** softens the edges. That can make an ordinary font easier to read, and a pixel font blurry.
- **`lineHeight`** is how far apart lines are. The menus' lists leave room for 11, so taller lines run into each other there.
- **`baseline`** moves the text up or down in its line: it's how many pixels under the line's top the letters stand. Leave it out unless they look too high or too low.
- **`fallback`** is the font for any character yours hasn't got. Keep it as `aidyn:font/0`, which has the controller's buttons.
- **`without`** lists characters to leave to the fallback even if your font has them. The game uses those above as signs: `<` is a skull, `>` a heart, and the last three are keys on the screen where the player types a name.
- **It's for languages written left to right, a letter at a time**: English, French, Polish, Greek, Russian and so on. Arabic, Hebrew and Hindi don't come out right. Letters aren't kerned, so a pair such as `AV` may look a little far apart.
- **Check the font's licence** before you share the mod, as the font goes with it. The Problems panel says so if the font itself forbids it.

#### From a picture

The font is a picture of its characters, and a record that says where each one is. To make one, start from the game's:

1. **Get the picture.** The main font's is `assets/aidyn/image/0x001C.png` in the `aidyn.base` folder, and the slim one's `0x001D.png`. Copy it, draw over it and bring it in as `mymod:image/runes`. The characters are white on nothing: the game gives them their colour. A character sits at the left of its cell.
2. **Make the record.** If your picture has its characters where the game's has them, copy the game's, in the editor or with `hbht-cli mod make mymod:font/runes -m mymod --from aidyn:font/0`. If not, write a new one, as below. A copy would keep the game's `glyphs` for any character you don't give, the controller's buttons among them.
3. **Set its `sheet`**: the picture, how many `rows` and `columns` of cells it has, and a cell's size in pixels. `widths` is how wide each character is. It goes down the first column of cells, then down the next. `glyphs` says which cell each character is in, counted from 0 in the same order.
4. **Have the game use it**: patch `aidyn:game/0`'s `mainFont`, its `slimFont`, or both.

```jsonc
{ "id": "mymod:font/runes", "label": "Runes", "sheet": {
  "image": "mymod:image/runes", "rows": 2, "columns": 2, "cellWidth": 8, "cellHeight": 9,
  "widths": [3, 6, 5, 7], "glyphs": { " ": 0, "A": 1, "B": 2, "é": 3 } } },   // and the rest of the letters
{ "patch": "aidyn:game/0", "mainFont": "mymod:font/runes" }
```

- **A character with no glyph is left out of the text.** Give it the space, the letters, the figures and the marks. The Problems panel names the letters and figures that are missing.
- **The controller's buttons are characters too**, `\u007F` to `\u0089`, with their colours in `buttonColors`. A copy of the main font has them, and so does any font whose `fallback` is `aidyn:font/0`.
- **Two characters can share a cell**, so capitals can stand in for small letters.
- **Keep it about the size of the old one.** The menus are laid out for characters 9 pixels tall and about 6 wide. Taller ones run into the next row, and wider ones past the end of the line.
- **To only redraw the game's font**, put your picture in place of `aidyn:image/0x001C`, and patch `aidyn:font/0`'s widths if they change. That picture can be larger, for sharper letters: it's drawn at the old one's size.

### Models

In Blender: File, Export, glTF 2.0, as **glTF Binary (.glb)**, with Data, Compression off. A `.gltf` with its files beside it can be brought in too, which makes one file of them.

- **One unit is a unit of the map**, and a person is about 1.7 tall, so Blender's metres are right. Its origin is what stands on the ground. For a weapon, the origin is the grip, and the blade goes up (Blender's Z).
- **What's drawn** is each material's colour, its texture (a PNG or JPEG), and vertex colours, times each other, with cut-out and blended transparency, and one- or two-sided faces. The sun, the time of day and the fog light it with the scenery around it. A material exported as unlit isn't shaded by its shape.
- **What's left out**, and said in the Problems panel as worth a look: normal, roughness, metal, occlusion and glow maps, cameras, lights, shape keys (which are for a [model that moves](#a-face)), loose edges, and a second set of vertex colours.
- **What's refused, with what to do about it**: a texture moved by a Mapping node, compressed models (Draco, meshopt), and WebP or KTX images.

**Put it on the map** by dragging it from the list onto the ground, or `mod place mymod:scene/hut K08 72,40`.

**It's solid** if it has opaque faces: the player, townsfolk and enemies can't walk through it, and they can stand on its floors and roof. That's **Blocks the way** on the object, or `"blocks": true`, which is turned on as you place a model of your own. Untick it to let people walk through. To see what's solid, set **Collision** over the map to *by surface*: solid models are purple, and nearly black where you see the back of a face, which doesn't block.

- **Each face is solid from its front only.** If people can walk through a wall from one side, its faces point the wrong way: in Blender, select the mesh in Edit Mode and use Mesh, Normals, *Recalculate Outside*. A building that people go into needs walls with an inner and an outer side.
- **Leaves, glass and other see-through faces don't block.** Only faces with an opaque material do.
- **For a detailed model, make a simpler one to walk into**, such as a few boxes. Bring it in as a model of its own and name it in the object's **Shape**, `"shape": "mymod:scene/hut_solid"`. It isn't drawn, and all its faces block, including see-through ones, so it can also close a gap in a fence. Give it the same origin as the model.
- **Leave doorways at least 1.2 wide and 2 high**, for someone 1 across and about 1.7 tall.
- **An animated model's shape doesn't move with it.** It stays as the model stands before it's animated.
- **If one appears where the player is standing**, through its flags, he can walk out of it, and it becomes solid once he has.

### A way through a wall

An **opening** lets people walk through the base game's walls, fences and unseen barriers. Choose **Opening in a wall** from the map's Add menu and click on the ground at the foot of the wall, or `mod place opening "J08 58,8.9"`:

```json
{ "patch": "aidyn:chunk/0/J08", "objects": [
  { "type": "opening", "index": "mymod:back_door", "position": [58, -19.17, 8.9], "size": [2, 3, 2], "hides": true } ] }
```

- **Size** is its width, height and depth. Everything solid inside that box stops blocking, except the floor, so make it deep enough to go through both faces of the wall. Someone needs about 1.2 across and 2 up. On the map, drag the dots on its sides and its top; the side across stays put. Turn it as you turn a model.
- **To see what it opened**, set **Collision** over the map to *by surface*.
- **Hides**, `"hides": true`, leaves out what's drawn in the box as well, so that there's a hole in the wall. It's on for one you place. For an unseen barrier turn it off, or it cuts the bushes there too.
- **A thick wall is hollow inside**, which shows at the sides of the hole. Put a door frame or an arch of your own there: what a mod adds to the map is never cut, and neither are chests and people.
- **There may be nothing behind it.** Past a cliff or the edge of a map there's often no ground. Put a [model to stand on](#models) there first.
- **To open it later**, give it a `visible` flag. It opens the next time the chunk loads, or at once with a `world.regate` op.
- It doesn't open models that block the way. Untick **Blocks the way** on those.

### People and creatures

A person or a creature of your own is one `.glb` with the model and its animations in it. You bring it in, and it's an actor that anyone on the map, in a cut-scene or in a battle can have.

1. **Model it standing on the ground at 0, facing Blender's −Y** (toward you in the front view), about 1.7 tall for a person. Then apply the scale (Ctrl+A, Scale).
2. **Make it move** in either way:
   - **On an armature**, for a person or anything soft. Parent the mesh to it (Ctrl+P, *With Automatic Weights*), and see that no more than four bones move any corner (Weights, *Limit Total*). Several meshes on one armature are fine.
   - **In parts**, for a beetle, a golem or a cart: objects parented one to another, each with its origin at the joint it turns about, animated in Object Mode.
3. **Name what holds things.** A bone called `hand.R` is where a weapon goes, `hand.L` a bow, `forearm.L` a shield, and `head` where the spells on it show. To choose the place and the turn yourself, put an empty there called `weapon`, `bow` or `shield`, parented to the bone (Ctrl+P, *Bone*), with its Z the way the blade goes.
4. **Animate**, one action for each thing, named for it:

   | Name | |
   | --- | --- |
   | `Idle` | Standing. End it as it begins. |
   | `Walk`, `Run` | One stride, ending as it begins. On the spot, or going forward: either way the body goes as fast as the feet do. |
   | `Talk` | A second or two of talking with the hands, as each line comes up. |
   | `Attack` | A blow. `Swing`, `Thrust`, `Shoot`, `Throw`, `Bite` and `Breath` are for those kinds of weapon, and `Attack` for every one that has none of its own. |
   | `Hit`, `Dodge`, `Die` | `Die` ends as the body is to be left lying. |
   | `Cast`, `Gesture`, `Sneak`, `Use`, `Open` | If you like. |

   **Idle and Walk are enough.** What's missing is made up for, and you're told how: with no Run it walks, with no Die it topples over. An animation called what a request of your mod is called (its `label`) plays for that. With an armature, keep each action by its *Fake User* (the shield beside its name), or push it down to a track of its own, so that they're all exported.
5. **Export** with File, Export, glTF 2.0: **glTF Binary (.glb)**, Transform *+Y Up* on, Compression off, Animation on, and Animation mode *Actions*, or *NLA Tracks* if that's how you keep them.
6. **Bring it in**: drop it on the editor's window, or `hbht-cli mod bring beetle.glb`. That makes `mymod:scene/beetle`, its animations, and `mymod:actor/beetle`, whose page plays each and says which is for what. Read what it says: what it took each animation for, how fast it walks, what it lacks, and anything to put right in Blender.
7. **Give it to someone**, by the `body` it told you:

```json
{ "id": "mymod:entity/beetle", "$from": "aidyn:entity/0x026E", "name": "Wood Beetle",
  "body": { "actor": "mymod:actor/beetle", "radius": 0.7, "scale": 1, "height": 0.7 } }
```

That's for `hbht-cli mod write`, which begins it as a copy of the game's giant rat, so it can fight. For someone to talk to, start from a commoner (`aidyn:entity/0x022F`). Then [put them on the map](#a-trainer-marenjson-i08json).

- **After a change in Blender**, export it again and drop it with the actor's page open, or `hbht-cli mod bring beetle.glb mymod:scene/beetle`. A new animation gets its state, one that's gone loses it, and what you've changed of the actor yourself stays.
- **`radius` is how much room it takes.** Nobody comes nearer than that, and in a battle it's how near one has to be to strike. For something long it's best less than half its length.
- **When a blow lands** is the body's `strike`, as a share of the attack's length: 0.5 is halfway through. In the editor, the button beside **Strike** shows the attack, to drag to where yours connects.
- **Talk is for those with a sheet.** Someone whose entity has no `sheet` stands still as they speak, as in the original.
- **For something the names don't cover**, change the actor's `states`, as [below](#animations).

### A face

Your own people can look about with their eyes, blink, and smile when a scene tells them to. All of it goes by what you call things in Blender, and none of it is needed.

1. **Eyes that turn.** Make each eye a ball of its own, and give it a bone called `eye.L` or `eye.R` that starts at the ball's middle, under the `head` bone, with the ball weighted wholly to it. In parts, call the two objects that, with their origins in the middle. From then on, whatever they're told to look at, the eyes go to first and the head comes after.
2. **Expressions, as shape keys.** Give the face's mesh a shape key for each (Object Data, *Shape Keys*, +), named for it: `smile`, `frown`, `angry`, `sad`, `surprised` or `afraid`. For half a face at a time, `smile.L` and `smile.R` go together. Leave their values at 0.
3. **Or as poses**, if your face has bones for brows, lids and a jaw: an action of one frame, called `Angry` say, with those bones as you want them. Only what's under the `head` bone counts, and not the eyes.
4. **A blink** is a shape key or a pose called `blink`, with the eyes shut. They blink by it from then on, by themselves.
5. **A mouth that moves in talk** is a shape key too, `mouth_open` say. Key its value in an action of the shape keys' own called `Talk`, as the armature's is. Blender calls the second one `Talk.001`, and the two are played together.
6. **Export** as before, with *Shape Keys* on under Data, and *Shape Key Animations* under Animation. Leave *Apply Modifiers* off if your shape keys don't come through.

Bringing it in says which expressions it found, and what each is made of. To try them, open the actor's page in the editor: under the model, **Face** puts each on it, **Looks** has it look at you as you go round it, and **Close up** goes in to the face. Then a [cut-scene](#a-cut-scene-where-things-happen-at-once), a talk or a [composed shot](#a-shot-of-your-own) can ask for one.

- **For an expression of your own**, add `{ "id": "mymod:expression/smirk", "label": "smirk" }`, and call the shape key or the pose `smirk`.
- **If your model's names are nothing like these**, say in the actor's `expressions` what each is: `{ "expression": "hbht:expression/smile", "shapes": { "mouth_up": 0.8, "cheek": 0.5 } }`, or `"pose"` and the name of one.
- **`look`**, in the actor, has `eyes` (which they are, if they aren't found), and `eyesTurn` and `eyesNod`, how far they go to the side and up or down, in degrees.
- **`"unblinking": true`** in the actor stops it blinking.
- Someone whose model hasn't the one a scene asks for keeps the face they have, and **Problems** says so.

### A new model for one of the game's people

Brenna with elbows that bend, say, and fingers. Make her as [above](#people-and-creatures), in one `.glb` with **animations of her own**: the old model's are for the old model's parts, and can't be used on yours. Everything in the file has to be your own work, too. A mod must never have the game's models or textures in it.

1. **See who she is.** Open Brenna in the editor. Her model is an actor, `aidyn:actor/0x29E3`. Some actors are the body of many people, and a new model changes all of them. *Used by* on the actor's page lists them.
2. **Put yours in her place**: with Brenna or her actor open, drop the file on the window and choose *Put it in their place*, or `hbht-cli mod bring brenna.glb aidyn:actor/0x29E3`. That's all it takes. She's your model everywhere: on the map, in conversations, cut-scenes and battles, and in anyone else's mod.
3. **Read what it says.** It tells you what the game has her do that you've made no animation for, whether she has somewhere to hold a weapon, a bow and a shield, and whether she's a different height than she was. The Problems panel goes on showing that until it's seen to.
4. **Watch a blow land.** When that is was guessed from how fast her hand goes. If it looks early or late, open your actor, `mymod:actor/brenna`, and set **Strike** under **In place**: the button beside it shows the swing, to drag along.
5. **Change her portrait** as well, if you like: it's a picture of the old face. [Bring one in](#your-own-art) for the image that her **Portrait** names.

- **What you change is your own actor**, `mymod:actor/brenna`: its `hands`, its `states`, its `inPlace`. The game's says only `"replacedBy": "mymod:actor/brenna"`.
- **After a change in Blender**, do step 2 again. What you've set yourself stays, whatever the file is called now.
- **To have the old one back**, revert the game's actor, `hbht-cli mod revert aidyn:actor/0x29E3`.
- **One model for several**: bring the same file in for each. The town guards are three actors.
- **To change only one of several people** who share an actor, bring the model in by itself, and give that person your actor: `{ "patch": "aidyn:entity/0x022F", "body": { "actor": "mymod:actor/anna", "height": 1.7 } }`.
- **Fingers are bones like any other**, and close by themselves on what she holds: see [below](#fingers). Some 60 or 70 bones to a person is fine.

### Hands

What someone holds goes in their right hand: a weapon in a battle, and what a scene or an errand puts there (`actor.hold`). A bow goes in the left. The game knows where the hands of its own people are, and a model of your own has them by [the names of its bones](#people-and-creatures). To say otherwise, change the `actor`, in the editor under **Hands** or in a file:

```json
{ "patch": "aidyn:actor/0x27B0", "hands": { "right": { "offset": [0, -0.05, 0], "turn": [0, 0, 30] } } }
```

- **`joint`** is the part of the model that's the hand: `transform 17` in one of the game's, or the bone's own name in yours. Leave it out to keep the hand there is, and only move what's in it. `hbht-cli mod check` lists a model's parts if you name one it hasn't got, and `hbht-cli mod model <actor> out.glb` writes a model of the game's out to look at in Blender, where each part has its name.
- **`offset`** moves what's held, and **`turn`** turns it, in degrees. Both go by the thing itself as its model was made: across it, up it, and out of its front. So `[0, -0.05, 0]` holds a sword a little further up its blade.
- **`left`** is the same for the other hand, where a bow goes. A shield has a place of its own on the arm, which only a model can have.

**Which part is the head**, and how far it turns, the game works out by itself too, for its own people and for a bone called `head` in yours. If someone's hair stays behind as they look round, or their hood hides their face, say so in the `actor`, under **Look**:

```json
{ "patch": "aidyn:actor/0x29E3", "look": { "turn": 40, "nod": 20, "tilt": 15, "head": ["transform 12", "transform 11"] } }
```

`turn`, `nod` and `tilt` are the furthest it goes each way, in degrees, and `head` the parts that turn together, the one with the neck first. Leave out what's right already. To see how far looks well, have them look with `"turn": 90` in a cut-scene, which goes as far as they can, and look at it on the stage.

A hand holds for everyone with that actor, everywhere. In a battle, one of the game's own people whose model has no mark for a hand shows nothing in it, as in the original: Brenna with a bow shows her arrow alone, until you say her `left`, `{ "left": { "joint": "transform 21" } }`. Your own people always show what they hold.

**An item hangs** with `"hangs": true`. It stays upright whatever the hand does, facing as whoever has it, and sways a little. Make its model hang from its origin, as a bucket or a lantern does from its handle.

### Fingers

A model of your own that has fingers closes them on whatever it's given to hold, and opens them again after. Animate with the hands empty, and leave the holding to the game. With nothing more from you it makes a plain fist, if the finger bones say which they are: `thumb1.R`, `index1.R`, `middle1.R`, `ring1.R`, `little1.R`, and 2 and 3 on from there, under `hand.R`, and the same with `.L`.

For better, pose them yourself. In Blender, in the same file as the rest:

1. **Make an action** called `Grip Hilt`. It needs one frame.
2. **Pose the fingers alone**, of both hands, round a sword's hilt. Select them, and key their rotation (I). *Copy Pose* and *Paste Pose Flipped* take one hand to the other.
3. **Put it with the others** as you did your animations (*Push Down* in the action editor), so that it's exported.
4. **Do the same for others you want**:

   | Called | Is for |
   | --- | --- |
   | `Grip Hilt` | A sword, an axe, a mace: one hand round a handle |
   | `Grip Haft` | A staff, a spear, a scythe: a shaft held along its length |
   | `Grip Dagger` | A short blade |
   | `Grip Bow` | A bow, in the left hand |
   | `Grip Shield` | A shield's handle, in the left hand |
   | `Grip Handle` | What hangs from the hand: a bucket, a lantern |
   | `Grip` | Anything else |

   You needn't make them all. `Grip Hilt` does for whatever has none of its own.

5. **Bring the file in** again, and look: on the actor's page, the menu that says *Holding nothing* puts one of each in the hand and goes up to it. So does `hbht-cli mod picture mymod:actor/brenna hand.png --holding hbht:grip/bow`.

- **If the weapon sits wrong in the hand**, move where it's held, not the fingers: the empty called `weapon`, or the actor's [hands](#hands). One place does for everything.
- **A hand that's closed in your Idle** is left as you have it when there's no `Grip` for what it holds.
- **An item says how it's held** with its **Grip**, if what the game makes of it isn't right: `"grip": "hbht:grip/haft"`. By itself it goes by a shield being a shield, and by how long a weapon is and how far it goes below the hand. If another item has the same model, it's held so too.
- **A way of holding of your own** is a record, `{ "id": "mymod:grip/pinch", "label": "pinch", "near": "hbht:grip/dagger" }`. Items name it as their grip, a model has an action called `Grip Pinch` for it, and one without takes the one that's `near`.

### Animations

You can make an animation for any person, creature or thing the game has: a fall for a town guard, who has none, someone asleep, a wave. **What you ship is the animation alone. A mod must never ship the base game's models or textures**, so the model you write out is for your own computer, and bringing it back takes only how it moves.

1. **Write the model out.** Open the town guard's actor (`aidyn:actor/0x2A58`), or the guard himself, and use Edit, *Write this model out to animate…*; by command, `hbht-cli mod model aidyn:actor/0x2A58 guard.glb`. Keep it outside your mod.
2. **Open it in Blender.** In a new file, set Output, Frame Rate to 60 (30 or 24 will do), then File, Import, glTF 2.0. He's in pieces, as the game has him: each part is an object called `transform` and a number, set at the joint it turns about, all under an empty called `aidyn:scene/0x2A46`. **Leave the names and what's under what as they are**: that's how the game knows them. There are no bones, so you work in Object Mode.
3. **See what he does already.** The animations he has are in the file, named for what they're for, `borg6 10838 standing`, each a track in the Nonlinear Animation editor. Beside those, every part comes in playing the first of them, for a guard `borg6 10823 sneak`, and **what you key goes into that one, with the rest of him sneaking under it**, until you put him in a pose of your own:
   - Before you import, turn on Edit, Preferences, Add-ons, glTF 2.0, *Animation UI*. Then the Dope Sheet's sidebar (N) has a **glTF** tab that lists his animations, and the star beside one has all of him play it. (The Nonlinear Animation editor's own stars are for a part at a time.)
   - Star `borg6 10838 standing`, and go to frame 1.
   - Select everything (A), and Object, Animation, *Bake Action…*, from frame 1 to 1, with *Overwrite Current Action* off. Now each part has an action of its own, which has it standing on frame 1 and nothing else. The tracks can stay: they don't play.
4. **Animate.** Turn and move the parts and key them (I, *Location & Rotation*). `transform 2` is the whole of him, and `transform 3`, under it, is mostly the hips: lower that for a fall. He starts from how he stands, as you've baked it, since the game goes from one animation to the next at once. End on just the pose he's to be left in, with a key there. For someone who's only ever found in it, one keyframe is enough. The ground is at 0.
5. **Export** with File, Export, glTF 2.0: **glTF Binary (.glb)**, Transform *+Y Up* on, Animation on, and Animation mode *Active Actions merged*, so all the parts make one animation.
6. **Bring it in**: drop it on the editor's window, or `hbht-cli mod bring fall.glb`. It's `mymod:animation/fall`, and its page plays it. What was changed or left out is said in the Problems panel. If the file has several of yours, you're asked which.
7. **Give it to him.** An actor's `states` say which animation plays for which request. This gives every guard with this actor a fall, for Dying:

```json
{ "patch": "aidyn:actor/0x2A58", "states": [
  { "index": "mymod:fall", "animation": "mymod:animation/fall", "branches": [{ "chance": 100, "state": 0 }] },
  { "index": 0, "branches": { "$prepend": [{ "request": "aidyn:request/9", "chance": 100, "interrupts": true, "state": "mymod:fall" }] } } ] }
```

The first is the new state, which goes back to standing (state 0) when it's over. The second is a way into it from standing. Dying is held at its end by itself. Now `"pose": { "request": "aidyn:request/9" }` on an npc has them [lying there](#someone-lying-where-they-fell), a cut-scene's `actor.animate` has them fall, and so does a battle.

- **To change one guard and not the rest**, copy the actor (`mod make mymod:actor/doomed_guard --from aidyn:actor/0x2A58`), change the copy, and give it to an entity of yours as its `body`'s `actor`.
- **One animation does for every model put together the same way**: this one is all three town guards' (`0x2A58`, `0x2A82` and `0x2AAE`), so patch each. Where it doesn't fit, `mod check` says which part is missing.
- **For something that isn't dying**, add a request of your own and use it in place of `aidyn:request/9`: `{ "id": "mymod:request/asleep", "label": "asleep", "onGround": true }`. `onGround` says that whoever's found in it is down on the ground, lying or sitting, so the player walks over them and the camera looks down there.
- **To have it go on**, as breathing does, end it as it began, give its state a branch back to itself for the request, ahead of the way out (`{ "request": "mymod:request/asleep", "chance": 100, "interrupts": false, "state": "mymod:sleep" }`), and `"start": 0, "stop": 1` in the `pose`.
- **Going forward is walking.** What `transform 2` does along the way he faces (Blender's −Y) carries him over the ground, ahead or back. Up, down and sideways only move how he's drawn, and so does turning it.

#### A step back

For someone in [a shot of your own](#a-shot-of-your-own) to back away from something, make them a step back and give it to their actor under a name. Every scene can use it then. For the town guard:

1. **Write him out, open him in Blender and have him stand**, as above.
2. **Move him back by `transform 2`**: key its place where it is on the first frame, and half a unit along Blender's +Y, which is behind him, on the last, frame 61, a second later. That's all of him, sliding.
3. **Give him feet.** His left leg is `transform 4`, with its shin, `transform 7`, and its foot, `transform 15`; his right is `5`, `8` and `16`. Turn each about its own X (R, X, X), so that one foot is lifted and set down half a unit behind where it was, and then the other. While a foot is down it has to stay where it is on the ground as he goes back over it: an empty put at the ankle shows whether it does. Keys three to five frames apart are enough. Lower `transform 3` by 0.05 in the middle, or his legs are too straight to reach.
4. **End as he stands**, half a unit further back, as he goes back to standing at once: before you turn anything, select it all and key it on the last frame too. For more than a step, have him do it over and over in the shot.
5. **Export it**, *Active Actions merged*, **and bring it in** as `mymod:animation/step_back`.
6. **Name it and give it to him.** The request's `label` is what the editor calls it:

```json
[
  { "id": "mymod:request/step_back", "label": "Step back" },
  { "patch": "aidyn:actor/0x2A58", "states": [
    { "index": "mymod:step_back", "animation": "mymod:animation/step_back", "branches": [{ "chance": 100, "state": 0 }] },
    { "index": 0, "branches": { "$prepend": [{ "request": "mymod:request/step_back", "chance": 100, "interrupts": true, "state": "mymod:step_back" }] } } ] }
]
```

7. **Use it.** In the timeline, choose him, put the playhead where he's to step back, and press **Do…**, or Y. *Step back* is first in the list, says how far it goes, and you see him do it. Its bar has an arrow to the left. **Send there** afterwards has him walk from where he's come to. In the file it's a cue: `{ "tick": 60, "request": "mymod:request/step_back" }`.

A shove or a stumble is made the same way, ahead or back. One to the side is seen, but he's back in his place when it's over: turn him first, so that it's behind him. For someone else's actor, make one for them, or patch each actor whose model is put together the same way.

**A file that can't be used** is a problem like a record's, named with the file and the reason, and the game doesn't start with it. Your files are found only in your mod's folder, and a model has everything it needs inside its one file.

### Sounds and music

A sound of your own, or a song, is a file: an OGG Vorbis, or a WAV. Say you've made a horn, `horn.wav`, that's to blow as Brenna comes to the gate.

1. **Bring it in.** Drop it on the editor's window, or run `hbht-cli mod bring horn.wav -m mymod`. It's copied into your mod as `mymod:sequence/horn`, its loudness is measured, and its page opens. *Loop* and *Hear the join* there are for one that goes on.
2. **Name it where a sound is named**, by typing its name in the link's box. In a conversation, a cut-scene or a trigger that's *Play a sound*; in a cinematic it's at the top of **+ Sound**'s list:

   ```jsonc
   { "op": "sound.play", "sound": "mymod:sequence/horn" }
   // Or in a cinematic's shot, two seconds in.
   "sounds": [{ "sound": "mymod:sequence/horn", "start": 120 }]
   ```

   A map set's, a chunk's or a cinematic's `music` takes a song the same way, and so does everything else that has a sound: a chest, a footstep, a weapon, a spell, the menus, the title ([all of them](systems/audio.md#where-a-mods-own-is-heard)).
3. **Hear it** where it's played, in the timeline or in the game.
4. **Change it.** Drop a newer take on its page, or `mod bring horn2.wav mymod:sequence/horn`. The name you gave it, its volume and its loop stay.

How it's played is on its record, which was made as you brought it in:

```jsonc
{ "id": "mymod:sequence/horn", "label": "Horn", "recording": { "volume": 1, "loudness": -9.6 } }
```

- **`volume`** is how loud it is beside the game's own. At 1 it's as loud as they are, however loud your file was made, so there's no need to turn a file down for the game, whose own sounds are quiet. *Softer* and *Louder* on its page change it, from 0.05 to 2. A half is a good deal quieter: it's a quarter of the strength.
- **`loudness`** is how loud the file itself is, as it was measured. Leave it as it is. If you save over the file in the mod's folder, bring it in again to have it measured, and `mod check` tells you if you forgot.
- **`loop`** is what it goes round where it's played over and over, as a place's music is, in samples of the file: `{ "start": 441000, "end": 4851000 }` plays the first ten seconds once. Without one it goes round all of it. Click along its shape and press *Loop from here* or *Loop to here*. A loop that your file has already is taken from it: a WAV's, as samplers write it, or an OGG's `LOOPSTART` and `LOOPLENGTH`.
- **`music`** says it's a song and not a sound. Thirty seconds or more is taken for one, and so is anything with a loop in it.

**Make long ones OGG.** It's a tenth of a WAV's size, and that's what everyone downloads. An MP3, a FLAC or an Opus can't be used: save it as OGG Vorbis in a sound editor such as Audacity. It may be mono or stereo, at any usual rate, and up to half an hour long. A sound that's heard from somewhere, as a horn on a wall is, is better in mono. Cut off any silence before it, or it's heard late.

**To replace one of the base game's**, open its page and drop yours on it, or `mod bring theme.ogg aidyn:sequence/0x0632`, which is the title's. Taking yours out brings the old one back.

#### Music as notes

The game's music isn't recorded. It's notes, played on samples as it goes, and you can change those notes or write new ones with a **tracker**, a kind of music program. [OpenMPT](https://openmpt.org) is free.

1. **Write a piece out**: `hbht-cli mod song aidyn:sequence/0x061C jundar.xm`. It has the notes, the instruments and the game's samples. For a new piece, begin with one that has the samples you want and clear its patterns.
2. **Change it in OpenMPT**, and save it as an XM. Leave the samples' names as they are, such as `aidyn:sample/0x05A7`: that's how the game's are known, so that your mod names them and has no copy of them. Samples of your own go in your mod. They must be mono.
3. **Bring it in**: drop it on the editor's window, or `hbht-cli mod bring jundar.xm aidyn:sequence/0x061C` to put it in place of the old one. Without the ID it's a new piece of yours, for a `music` to name.

- **To go back to somewhere other than the beginning**, put the effect `Bxx` in the last row, where `xx` is the place in the order to go to. A note that's held over the join is cut off there.
- **Very high notes** play as you wrote them. The game's own come out far too low, often too deep to hear, as they did on the N64: there's one missing from the Jundar music's tune. To hear those as they were written, open the song and tick *Play its very high notes as written*, or set `"highNotes": true` on its record.
- **The game has 16 steps of loudness** where a tracker has more, so a slow fade is a little rougher than you hear it in OpenMPT.
- **Don't put the `.xm` itself in your mod or give it to anyone**: it has the game's samples in it.

**Use only what you've the right to give away**: what you made yourself, or what its maker lets you share, by a licence that says so. Say whose it is in your mod's description. A song you bought isn't yours to put in a mod, and neither is a recording of the game's own music.

## Checking a mod

- **Loading checks everything.** The game reads every file and record of every mod strictly as it starts, and refuses to start with a mod that has a problem: a file that isn't JSON, an unknown field, a misspelt value, a reference to a record no plugin has, or a rule two fields break together. It lists every problem at once, each with your plugin, the file and line, the record and the path to the field. A mistake can hide another: one unreadable field is reported per record, and what only follows from something that couldn't be loaded, such as a reference to a record in a file with a missing comma, is counted rather than listed.
- **The editor opens whatever is wrong**, with the base game and all it could load of your mod, and lists the same problems in its **Problems** panel (F8), and on the form at the field each is about. A file with a JSON mistake is left out, as is an object with a bad ID, and a patch with anything wrong in it doesn't apply at all. Dimmed at the end of the panel is what's worth a look though the game starts with it, such as a journal entry with no words. A record that can't be read shows your fields as you wrote them, and is previewed as it was before your patch.
- **`hbht-cli mod check`** lists the same problems without opening the game, and what's wrong in your Lua that the game would find only as it ran. `hbht-cli mod fire sample:trigger/bounty --set sample:flag/returned` has a trigger go off by itself, Lua and all, and says what it did and where it failed. `hbht-cli mod talk sample:script/maren` plays a conversation as text, and `mod ground`, `near` and `walk` say how high the ground is at a place, what's around it and whether one can walk there ([the rest](modding-by-command.md)).
- **In the game.** [Play here](#trying-it-in-the-game) in the editor, or `hbht-cli mod play aidyn:mapobject/0/I08/sample:maren --set sample:flag/asked`, which starts beside her.
- **Conflicts.** `hbht-cli conflicts` lists every field more than one plugin patched, and who wins.
- **What touches a flag.** `hbht-cli flag sample:flag/asked` lists what sets, clears and reads a flag, yours or the base game's (`hbht-cli flag 978`): scripts with the nearest line, triggers with their event, map objects, the journal. The editor's Atlas tab shows the same with the graph around it.
- **Playing a quest headless.** The playthrough bot plays the game from a new game to a goal with the installed plugins, yours included, walking, talking and fighting as a player would, and reports anywhere it couldn't: `hbht-cli playthrough plan --goal flag:sample:flag/returned` shows its plan, and `hbht-cli playthrough run --goal flag:sample:flag/returned --saves <folder>` plays it, saving along the way ([playthrough](systems/playthrough.md)).

## Traps

- **A map object's gates are tested as its chunk loads**, as in 1.0, and a chunk stays loaded while the player is in it or next to it. So setting the flag a chest, a person or a light waits for doesn't bring them out beside the player: run `world.regate` too, and they're there as the conversation ends, and gone if their gates have shut, the speaker included.

  ```jsonc
  { "index": 10, "kind": "Line", "text": "I'll find it.", "effect": { "op": "flag.set", "flag": "mymod:flag/asked" }, "links": [11] },
  { "index": 11, "kind": "Line", "text": "", "effect": { "op": "world.regate" }, "links": [12] },
  ```

  It can come anywhere in the conversation, before or after the flag, and once is enough. A trigger's `do` and a Lua handler (`world.regate()`) can run it as well, and it's done once nothing is showing over the world. Objects whose gates haven't changed are left alone: an opened chest stays opened and no one moves. To fill a chest again, clear its `opened` flag and regate. You don't need it before a battle or after a cut-scene, as the world loads again then, nor for something far enough off, such as the sample's chest, two chunks from where its flag is set. [Map objects](systems/map-objects.md#gating-again) has the rest.
- **`party.addExperience` goes to its `member`**, or with none to its node's speaker. A node with no speaker gives it to no one. Every award is multiplied by the progression record's `experienceAward` (1.5 in the base game).
- **A shopkeeper runs one shop.** To sell something new from a keeper who has one, patch their shop's `stock` (it merges by `item`); a second shop for them is refused. A shop for an entity of your own is a new `shop` record.
- **The game's text is changed by patching it.** The engine reads its own string tables by ID (the menus' is `aidyn:strings/5`, the battle's `/8`), so a table of yours with the same `key` isn't read.
- **The time, the season, the weather and the terrain aren't kept in flags.** 1.0 wrote them into flags 2299–2324, which the port hasn't got: naming one is refused. A script or trigger tests them with `check.world` and `check.terrain`. For a gate, which takes a flag, use the base game's night (`aidyn:flag/5283`) or day (`aidyn:flag/5284`), or add a flag of your own whose formula is a check: `"formula": { "kind": "Check", "operation": "Equal", "operand": 2, "check": { "op": "check.world", "value": "Precipitation" } }` is set while it snows ([the numbers](systems/flags.md#the-engines-numbers)).
- **The original's Controller Pak can't hold a mod's records.** A save converted to it with `hbht-cli save to-pak` leaves out your flags and items and says so ([saves](systems/saves.md#the-originals-save)). The port's own saves keep them.
- **Keep names short.** The menus keep the original's layouts, so a name too long for its line is cut short with "...": a stat's or skill's past about 20 letters, an item's or spell's past about 17. C-down shows an item's or spell's whole name if it fits the parchment, but not a stat's or skill's, only its description.

## Not ready yet

- **More menus.** The [conversation box](#menus) is the one menu you can change so far. The rest, such as the pause menu and the battle's, come later. You can already change their [fonts](#fonts) and [pictures](#pictures).
- **More of the battle**: an effect before it lands, choosing whom an enemy can target, the party's flight, and reading a combatant's hit points. A spell's `lua` effect loads but does nothing.
