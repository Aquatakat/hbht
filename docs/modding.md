# Making a mod

A mod is a plugin, a folder of JSON the game loads after the base game. The base game is a plugin too, `aidyn.base`, which the importer writes from your ROM, so everything a mod can change is something you can read there first. This guide walks through the sample mod in [`mods/sample`](../mods/sample), which adds a trainer, a quest and a rebalanced spell. The format itself is [plugins](systems/plugins.md), and each kind of record's fields are in its system's doc.

## A plugin

```
sample/
  plugin.json        its ID, name, version and what it depends on
  records/           records and patches, in any files and folders you like
  assets/            models, textures and sounds (overriding the base game's isn't ready yet)
  lua/               kept for Lua, which isn't ready yet
```

```jsonc
// plugin.json
{ "id": "sample", "name": "Maren the Ranger (sample mod)", "version": "1.0.0", "dependencies": ["aidyn"] }
```

The files are JSON with comments and trailing commas allowed. **Install** a mod by putting its folder, named for its ID (`sample`), in the `plugins` folder of the game's data folder, beside `aidyn.base`: `%LOCALAPPDATA%\HBHT\plugins` on Windows, or wherever `HBHT_DATA` points. Plugins load in dependency order, then by ID; `loadAfter` in the manifest puts yours after another plugin when that one is installed.

## IDs

Every record has an ID, `<namespace>:<type>/<key>`. The base game's keys are its numbers (`aidyn:entity/0x023F` is Alaron, `aidyn:flag/50` a flag, `aidyn:chunk/0/I08` the Overworld's I08 cell). **Your plugin's ID is your namespace, and your keys are names**: `sample:entity/maren`, `sample:flag/asked`, `sample:item/marens_bow`. Two mods can't collide, and none can take a number the base game might use.

Where you add something to a list in someone else's record, such as a map object in a base chunk or a line in a base conversation, you name it the same way, `sample:maren`, and its ID carries the name: `aidyn:mapobject/0/I08/sample:maren`.

## New records and patches

A record file holds new records, whole, with your IDs, and patches to anyone's records. A file holds one object or an array of them, of any types.

```jsonc
// A new record: every field the type needs.
{ "id": "sample:flag/asked", "label": "Maren asked for her bow", "journal": "sample:journal/asked" }

// A patch: only the fields it names change.
{ "patch": "aidyn:spell/0x0303", "stamina": 7 }
```

A patch merges field by field: a value replaces, an object merges, `null` removes. Two mods that change different fields of one record both apply. A list whose elements have keys (a chunk's `objects`, a script's `nodes`) merges element by element; any other list is replaced by an array, or edited by list operations that keep what other mods added (`$append`, `$prepend`, `$before`, `$after`, `$remove`). [Plugins](systems/plugins.md#list-operations) has the rules, and [adding to a conversation](systems/plugins.md#adding-to-a-conversation) the edit you'll make most.

To find what to patch, browse the records in the editor (`hbht-editor`), or read the base plugin's files: `records/items.json`, `records/spells.json`, `records/scripts/0x0372.json` and so on. `hbht schema <dir>` writes a JSON Schema for every record type, which editors such as VS Code use to check your files and complete field names as you type, with each field's description.

## The sample mod

### A trainer: `maren.json`, `i08.json`

Maren is a new entity: a name, a portrait, a body (an actor and its size) and a sheet. Her body and portrait are a base Female Commoner's, since a mod can't add models yet. **A trainer teaches what her sheet has above 0, up to her level in it**: Healer 4, Ranger 7, Stealth 5, Missile 8 and Thrown 3. A trainer charges gold unless the entity has `trainsFree`.

She stands in the Overworld's I08, where a new game starts, as an `npc` object added to that chunk by a patch. Every npc wanders from a home node, a `wanderNode` with a small radius, also added there. Her `script` is her conversation.

Place things on the ground. A chunk's positions are its own, from its corner; the base game's objects nearby, and the reference points the cut-scenes use, show where the ground is. The playthrough bot (below) will tell you if something can't be reached.

### A quest: `quest.json`, `maren-talk.json`, `k08.json`

The quest's state is flags. A flag needs a record for anything to name it; one with a `journal` adds that journal entry when it's set. Her bow is a new item, a weapon of the Missile skill.

Her conversation is a script: nodes from 0, each a `Line` (shows its text, runs its `effect` as it's left, goes to its one link), an `If` (tests its `condition`: 1 goes to the first link, anything else the second) or a `Menu` (offers its links as choices). Its opening `If`s go by the quest's flags: met, asked, returned. Ops such as `flag.set`, `check.item`, `party.addGold`, `party.addExperience` and `training.open` are listed in [scripts](systems/scripts.md#the-ops). An empty `Line` with only an effect runs one more op, as the base game does.

The bow is in a chest in K08, two chunks on, which is there once she's asked (`"visible": { "flag": "sample:flag/asked" }`) and holds the bow (`item`). Its look is a separate `scene` object with a base chest's models, linked to the container both ways, as the base game's chests are.

### A rebalance: `dragon-flames.json`

In 1.0, Dragon Flames does what Lightning does for 10 Stamina against 3. The patch sets its Stamina and description, and replaces its one effect with one whose dice grow with its rank. It uses list operations rather than an array, so an effect another mod adds to the spell stays.

## Checking a mod

- **Loading checks everything.** The game reads every record of every mod strictly as it starts, and refuses to start with a mod that has a problem: an unknown field, a misspelt value, a reference to a record no plugin has, or a rule two fields break together. Each problem names your plugin, the record and the path to the field. The editor shows the same list and loads the records anyway, so you can fix them.
- **Conflicts.** `hbht conflicts` lists every field more than one plugin patched, and who wins.
- **Playing a quest headless.** The playthrough bot plays the game from a new game to a goal with the installed plugins, yours included, walking, talking and fighting as a player would, and reports anywhere it couldn't: `hbht playthrough plan --goal flag:sample:flag/returned` shows its plan, and `hbht playthrough run --goal flag:sample:flag/returned --saves <folder>` plays it, saving along the way ([playthrough](systems/playthrough.md)).

## Traps

- **A map object's gates are tested as its chunk loads**, as in 1.0, and a chunk stays loaded while the player is in it or next to it. An object that should appear when a flag is set appears only once its chunk loads after that. The sample's chest is two chunks from where its flag is set, so that chunk always loads fresh; one beside Maren would appear only after the player had wandered off and come back. (A scene object alone is gated again as the pause menu closes, and after a shop, training, a battle or a cut-scene; an op to gate everything again from a conversation is [planned](roadmap.md#phase-5-mod-system-and-tools).)
- **`party.addExperience` goes to its `member`**, or with none to its node's speaker. A node with no speaker gives it to no one. Every award is multiplied by the progression record's `experienceAward` (1.5 in the base game).
- **The original's Controller Pak can't hold a mod's records.** A save converted to it with `hbht save to-pak` leaves out your flags and items and says so ([saves](systems/saves.md#the-originals-save)). The port's own saves keep them.

## Not ready yet

- **Models, animations, textures and sounds of your own**, and overriding the base game's. A mod's entity uses a base actor; a mod's actor plays the base game's clips, and naming an animation of your own is refused as the mod loads.
- **Lua**, for what records can't say ([ADR 0008](adr/0008-content-logic-layers.md)): the `lua` effect and op load, but do nothing.
- **The editor** browses and validates mods; editing them in it comes later ([roadmap](roadmap.md#phase-5-mod-system-and-tools)).
