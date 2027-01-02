# Saves and the game state (roadmap 2.8)

`HBHT.Core.GameState` is the game as it stands, `HBHT.Plugins.Saves` the port's save format, and `HBHT.Rom.Rig.CheckpointSave` turns the user's checkpoints into saves. Ported from `QuestData.cpp`, `saveParty.cpp` and `voxelChart.cpp`.

## The game state

`GameState` holds the flags, the clock, the time played, the party with its inventory, what map objects remember, the random streams (ADR 0006) and where the player is. It's the `IScriptWorld` scripts run against, so the editor's script player and the runtime share it. `CharacterSaves` (`HBHT.Core.Characters`) is the mapping between the party and its sheets and `SaveParty` and `SaveCharacter`, saving and loading side by side (`SaveParty::SaveCharSheet`, `LoadCharSheet`, the spellbook's order); `GameState` calls it.

- **A new game** (`init_DBs`): the flags' initial values, noon on day 2 of week 6, and Alaron alone, wearing what his record gives him, with 1 gold. The new game record says so (`aidyn:newgame/0`, its date and weather in [weather](weather.md#the-calendar)), and where he arrives (`GameSession.Arrival`): the Overworld's I08 at (16, 62), 10 up.
- **Time passing** (`PassTime`) runs the clock and the weather, and marks the flags over them out of date, as trek does every frame. The time played is counted every tick, in every mode (`GameState.CountTick`, from `GameSession.Tick`).
- **Saving** (`Save`) takes a snapshot in the format below. **Loading** (`Load`) rebuilds the game from one with the rules, and lists in `Problems` what it couldn't use, such as a record no plugin has any more.

## Making and checking saves

The CLI makes saves without the game, with the installed plugins:

- `hbht-cli save new [<save>]` writes a new game.
- `hbht-cli save from <checkpoint> [<save>]` turns a checkpoint into a save (below).
- `hbht-cli save show <save>` loads a save with the core and prints what it makes of it (the format it was written in, time, place, flags, each member's sheet, gold, inventory, memories), then anything it couldn't use, with exit code 1. An older save's line says which format it was, that it was read as the current one, and how many things were left out ([below](#older-formats)).

They write to the data folder's `saves` unless given a path, where the System tab's save and load screens find them too, newest first. A save can be edited by hand, and `save show` says whether the game can use it.

Three more read and write the original's saves in a Controller Pak ([below](#the-originals-save)). They take the ROM, for the inventory's slots, and use the pak ares keeps beside it (`<rom basename>.pak`) unless given `--pak`. How to build a save for one of the user's checks is in the [reference rig](../reference-rig.md).

- `hbht-cli save pak <rom>` lists the pak's saves: slot, name, time played, place and party.
- `hbht-cli save to-pak <rom> <save> [<slot>]` writes a save into a slot, replacing the one there, after backing the pak up beside it. A save without a place, a new game's, is written where a new game arrives, on the ground; loading it in 1.0 skips the opening cinematic, but trek there starts the opening's script ([events](events.md#where-the-port-differs)). ares writes its pak back as it closes, over anything written while it ran.
- `hbht-cli save from-pak <rom> [<slot>] [--out <save>]` turns a slot's save into one of the port's. The game has no button for it, the user's choice.

Every command that writes a save writes the current format, and every one that reads one brings an older one up, through the same `SaveFile.Read`.

## The format

A save is JSON, like plugin source (ADR 0005), with records named by ID, so it can be read, diffed and edited by hand. Its `format` is 3 (`SaveGame.CurrentFormat`, [ADR 0037](../adr/0037-save-format-2.md)); a newer one is refused, and an older one is brought up as it's read ([below](#older-formats)). Saves go in the data folder's `saves` (`DataPaths.Saves`). It holds what the original's save holds (`SaveDatStruct`), and no more: what the rules can work out again isn't kept, as the original's isn't.

A save made from the "Before final encounter" checkpoint, cut short:

```jsonc
{
 "format": 3,
 "label": "Before final encounter",
 "plugins": [{ "id": "aidyn", "version": "1.0.0" }],
 "playTime": 3905657,                  // 60 Hz ticks: 18:04:54
 "time": 354261576,                    // the in-game clock, in 60ths of an in-game second
 "place": { "mapSet": "aidyn:mapset/0", "chunk": "M06", "position": [69.065155, -19.997297, 72.22858], "heading": [-0.020800203, -0.99978364] },
 "flags": ["aidyn:flag/2", "aidyn:flag/3", "aidyn:flag/5", …],
 "party": {
  "gold": 321306,
  "members": [{
   "entity": "aidyn:entity/0x023F",   // Alaron
   "totalExp": 1602076, "spendableExp": 659576,
   "trained": { "aidyn:stat/0": 21, "aidyn:stat/1": 15, "aidyn:stat/2": 30, "aidyn:stat/3": 18, "aidyn:stat/4": 21, "aidyn:stat/5": 79, "aidyn:stat/6": 20 },
   "current": { "aidyn:stat/0": 21, "aidyn:stat/1": 15, "aidyn:stat/2": 30, "aidyn:stat/3": 18, "aidyn:stat/4": 4, "aidyn:stat/5": 78, "aidyn:stat/6": 20 },
   "skills": { "aidyn:skill/0": 0, "aidyn:skill/3": 2, "aidyn:skill/7": 10, …, "aidyn:weaponskill/3": 1, "aidyn:weaponskill/4": 3, …, "aidyn:weaponskill/11": 3 },
   "weapon": { "item": "aidyn:item/0x0734", "charges": 3 },
   "armor": { "item": "aidyn:item/0x0507" },
   "shield": { "item": "aidyn:item/0x0612" },
   "gear": [],
   "spells": [{ "spell": "aidyn:spell/0x031D", "level": 10 }, …]
  }, …],
  "kept": [{ "entity": "aidyn:entity/0x0240", "totalExp": 628818, … }, …],   // Arturo, Becan and Godric, who left
  "inventory": [{ "item": "aidyn:item/0x0711", "quantity": 1 }, { "item": "aidyn:item/0x072B", "quantity": 11 }, …]
 },
 "memories": [
  { "mapObject": "aidyn:mapobject/0/L08/2", "kind": "RandomLine", "value": 99, "lifetime": 7 },
  { "mapObject": "aidyn:mapobject/0/L08/2", "kind": "SkillCheck", "skill": "aidyn:skill/1", "value": 2, "lifetime": 7 }
 ]
}
```

- **The place** is the map set, the chunk by name, the centre of the player's sphere in the chunk's coordinates, and the way he faces in X and Z. The original keeps the opposite of that, `facing`. Without a place, the game starts as a new game does (`GameState.StartsAsNewGame`): where a new game arrives, with the opening cinematic and its script, as the title's New Game, whether it's loaded from the menu or the game began with it. Only a new game's save has none (`hbht-cli save new`'s or the editor's), since every save made in play notes where the player stands (`GameSession.NotePlace`). The original's saves, all made in trek, always have a place, and its Continue goes straight to trek (`Title.ModeFrame`'s state 2 returns mode 1, `0x800551c0`).
- **Flags** are the plain flags that are set, but for flag 1, which always is. Derived flags are evaluated on loading. A flag no plugin has, such as a number the base game skips ([flags](flags.md#the-records)) named by a save written before it did, is left out and listed in `Problems`; the rest load as saved. The bits of 1.0's numbers (2299–2369), which the original's saves and the port's older ones have, are left out without a problem, as the port reads the numbers themselves ([flags](flags.md#the-engines-numbers)).
- **The journal's order:** its entries in the order they were added (`journal`). The original doesn't keep it, as it lists them in its table's order; the user chose to list them as they came. On loading, an entry that's on and not listed, as in a save made from a checkpoint, comes before those listed, in the table's order.
- **A member** is what the original saves of a character sheet (`SaveParty::SaveCharSheet`): experience, the trained and current stats, base skill levels, what's worn with each item's battery and charges, the spellbook, and the potions working on them, each with its power and what's left of its timer (`SavePotionEffect`). The stats and skills are maps keyed by record ID, a mod's with the original's ([characters](characters.md#a-mods-own-stats-and-skills)), the skills, weapon skills and the shield in one. A skill that can't be learnt is left out. Loading takes the record's start for a stat or skill the save doesn't name, as for one a mod installed since adds, and leaves out, as a load problem, one no plugin has any more. Loading applies the potions again after what's worn (`LoadCharSheetEffects`). **Where the port differs:** the original saves no potions, since it saves its copies of the party's sheets (`SaveEntity::BenchParty`) and the copy (`SaveEntity::Copy`) leaves them out, so a potion's effect is gone after loading; the user chose to keep them. The port also saves whether the member knows their True Name (`trueName`), as a plugin's trigger can give anyone theirs ([events](events.md)); the original's comes back from the record and Alaron's flag, 590, as it does for a save without it.
- **Kept sheets** are those of members who left whose sheets the original keeps, saved as members are, which they rejoin with ([characters](characters.md#joining-and-leaving)). The original saves all nine of its slots (`QuestData::Save`): the party's four, then Abrecan's, Arturo's, Becan's, Godric's and Keelin's, each copied from the party for one in it. The port saves only those who left, and loading refuses a kept sheet for someone in the party.
- **Stacks and worn items** keep their battery and charges, where the item has them. Their price is the item's; only a shop's stock has its own.
- **Memories** are below.
- **The random streams** are the five streams' seeds, the stars' twinkle's (`twinkle`, the port's own stream, [rendering](rendering.md#the-skys-objects)) and Lua's `math.random`'s (`lua`, the port's own, [lua](lua.md#the-sandbox)). Without them, the streams start as a new game's.
- **The leader's name**, Alaron's, when the player renamed him in the options menu ([ui](pause-menu.md#renaming-alaron)): `name` on his sheet, left out while it's the record's. The original saves his name with his spells (`SaveParty::SaveAlaron`, 20 bytes).
- **The screenshot** isn't in the save: the System tab writes it beside the save, a PNG of the same name, 208 × 156 ([ui](pause-menu.md#saving-and-loading)). The original keeps a 64 × 32 one in the save. A save without one shows none.
- **The minimaps' seen pieces** (`minimaps`), each by its map set (`mapSet`, the set whose `minimap` it is), its pieces by their place in it, where they're not as it starts ([ui](ui.md#the-minimap)). The original saves one bit a piece for all eight. Without them, the pieces start as a new game's.
- **Sizes** (`sizes`), what `body.size` made of everyone (with no `entity`) and of anyone, where it isn't 1 ([characters](characters.md#sizes)), and **whether he jumps** (`jumps`, [movement](movement.md#jumping)). The original saves none of its cheats' toggles.
- **The weather** (`weather`): what the roll left (its kind, what falls, its intensity, fog and storm, and the wind) and what's drawn as it sets in (what's falling, how hard, and the fog's thickness), as [weather](weather.md) has them. Without it, the weather starts as a new game's.
- **Spells' effects** aren't saved, as the original's aren't: a battle's end takes every one off, and the only ones in trek are worn enchantments, which come back on as loading puts the gear on. **Where the port differs:** 1.0's load puts them on and then writes the save's empty effect slots over them, so they're gone until the item is put on again or a battle ends ([magic](magic.md#gear)); the user chose the fix. What a spell leaves on the sheet for good (Spirit Shield's protection, Wind's Stamina) is gone after a load, as in the original, which saves the trained and current stats only.
- **Not kept:** The original's volumes and resolution, which it saves too, are the player's settings in the port ([ADR 0013](../adr/0013-settings-in-the-options-menu.md)). The original also keeps three timers of how long the party has run, walked and sneaked (`Party::TickMoveCounters`), which nothing reads.

## Older formats

A save is brought up one format at a time, each step rewriting its JSON before the typed read (`SaveFile.Parse`, `SaveUpconverter`), so a format-1 save goes through both. Nothing is asked of the player, and the next save is the current format. [ADR 0037](../adr/0037-save-format-2.md) has the rules every step follows: what can't be brought up is left out, never a failure, and said in `SaveGame.Upconverted`, which `GameState.Load` adds to its problems.

**Format 2** named the stats and skills by the original's names (`intelligence`, `alchemist` to `wizard`, `bite` to `tusk`, `shieldSkill`) rather than by record; format 3 keys them by record ID, the weapon skills and the shield among the `skills` (`SaveUpconverter.FromFormat2` holds the mapping). Nothing in a format-2 save can't be brought up: it named the original's stats and skills only, as nothing else was played.

**Format 1** is the save before the data format overhaul, or a save with no `format`, which only format 1's writers could have left out (`SaveUpconverter.FromFormat1`). The rules, by ID wherever the save names one:

| Format 1 | Format 2 |
| --- | --- |
| `<ns>:weapon/K`, `<ns>:armor/K` (a member's weapon, armor and shield, gear, the inventory) | `<ns>:item/K` |
| `aidyn:dialogentity/K` | `aidyn:entity/K`, but `0x1404` → `0x02DD`, `0x1406` → `0x0224`, `0x1418` → `0x0214`, `0x1419` → `0x02DB` (the twins, [characters](characters.md#the-records)) |
| `<ns>:dialogue/K` | `<ns>:script/K` (format 1 names none) |
| a memory's `aidyn:voxel/<borg>/<n>` | `aidyn:mapobject/<set>/<name>/<n>`, in the chunk whose `borg` is that Borg9; of a Borg9 shared between cells (the sea's `0x3559` and eight Battlefields arenas'), the one the save's place is in |
| a minimap's `minimap`, `aidyn:minimap/n` | `mapSet`, `aidyn:mapset/n` |
| the place's chunk `"<row>,<column>"`, outside rows A–Z | `"<row>_<column>"` (the importer's northern sea) |

What a format-1 save can lose is a memory of a shared Borg9 the save doesn't stand in, of a Borg9 no chunk came from, or of a mod's map. None can be met in a save of the base game, as the shared Borg9s hold no object a memory names. Format 1 saved only plain flags, so it never named the derived journal flags 5556–5626 the overhaul stopped importing.

The Borg9 → chunks table is built from the installed plugins only when a format-1 save names a map object, by scanning each base chunk's file for its `borg` without keeping it (`PluginSet.PeekString`), which is why `SaveFile.Read` takes the plugins. `tests/HBHT.Rom.Tests/Saves/format-1.json` is a format-1 save that old code wrote, with memories in five chunks, a northern-sea place and a twin's kept sheet (`SaveFormat1Tests`).

## Loading, as the original does

`GameState.Load` follows `QuestData::LoadFile`:

- **Flags.** Every plain flag is set as saved, but the new journal entry flag (3617), which `LoadFile` clears, and then the derived flags are evaluated. The original clears 3617 before it next evaluates them, lazily, from what its network held (a new game's values, when loading from the title screen), so every journal entry the save has turns on again, which sets 3617, and the last in the network's order becomes the newest (`newestJournal`, not saved). Yet 1.0 never says "A new journal entry has been added." after loading and highlights no entry, so something forgets both; what isn't known. The port clears 3617 once the save has loaded, and `FlagNetwork.Restore` leaves no entry the newest.
- **The clock** is set, and the flags over it evaluated.
- **Each member** starts from their record (`Entity::Init`) with the save's experience, and trained and current stats, from which their base and modified values start (`CharStats::Load`). Base skills are the save's, with the modified levels at them; a skill the record can't learn stays so whatever the save says, with its modified level at 0, as the checkpoints hold it (`CharSkills::LoadOne`). Then the armor, shield, weapon and gear go on by the rules (`Entity::EquipArmor` and the rest, which check as `Party`'s equipping does), which applies what they do. One the rules refuse is lost, and listed. Gear goes in the first free slot, so loading closes gaps. The aspect, school, protection and damage come from the record, and the True Name is the save's, or without it the record's and the flags'.
  - **A raise a spell left isn't kept**, so the port leaves none. A save keeps each stat's trained and current values, and loading puts what's worn back on them, so a base above that is lost. 1.0's rule for a spell's Endurance coming off left a hurt member's rest of the raise in the base, and a save of it loaded them dead. The port takes the raise off whole and leaves the member at 1 ([magic](magic.md#where-the-port-differs)). Wind's Stamina, Spirit's and Starlight Shield's protection, and a dead member's buffs still leave a raise a load drops, as 1.0's do (the user kept them).
- **The spellbook** is reordered, as the original saves spells school by school in the spell table's order (`SaveParty::SaveSpell`, `LoadSpellsFromSchool`): unschooled spells, then the character's school's (Star for Chaos), then for the party's first member, Alaron, the Elemental, Naming and Necromancy spells (`SaveAlaron`). Within a school, spells go in the table's order, which isn't their IDs' (Elemental runs 0x033D, 0x033C, 0x0338, then 0x0300 up), so the importer gives each spell its `order`. The original drops a spell of any other school, which no character in the base game can learn; the port keeps it, last. The user chose to keep it.
- **The inventory**'s stacks are added in order. A key item's flags are set again, which they already are.
- **Memories** are remembered in order, and the random streams seeded.

## Map objects' memory

`MapObjectMemory` (`HBHT.Core.MapObjects`) is the original's `VoxelChart`: what map objects remember for a while. How much it holds and how long each kind lasts are the game record's `memory` (`aidyn:game/0`, `MemoryRules`: `slots`, and `lines`, `checks`, `opened`, `beaten` and `putOut` in map loads), since the memory is no one system's: conversations, containers, battles and the path lights all write it. The importer writes 1.0's, below (`WorldImporter.Memory`). Validation refuses no memory, more than the 19 slots a save as the original's has room for (`PakSave.ChartEntries`) or fewer than 1, and a lifetime under 1 or past a signed byte's 127. Which kinds it forgets first to make room stays the engine's. The save holds each memory's lifetime as it stands, so changing the record changes what's remembered from then on and a save made before loads the same.

| Kind | Original's type | What | Lasts |
| --- | --- | --- | --- |
| `RandomLine` | 9 | A conversation's random line: the roll, 0–100 | 10 map loads |
| `SkillCheck` | 0x49 + the skill | A conversation's skill check: the party's step | 10 |
| `Opened` | 1 | A container emptied that has no opened flag | 10 |
| `Beaten` | 5 | A monster party beaten | 3 |
| `PutOut` | 0 | One of Oriana's path lights put out ([map-objects](map-objects.md#orianas-path-lights)) | 16 |

- It holds 19 (`VCHARTCOUNT`). When all are taken, it forgets the beaten parties, then the random lines, then everything, until there's room (`WriteTo_VoxelChart`).
- **A map load** (`MapObjectMemory.Age`, `0x80056990`, the decomp's `memset_voxelChart_entries`) takes one from each memory's lifetime, and forgets those at 0. Its one caller is `TeleportPlayer` (`0x8000BB54`), first thing: every teleport, a door's or a script's, and every chunk crossed, which `ConfirmPlayerWithinZone` queues as one. Trek built again where it was, after a battle, a cut-scene or the menu, doesn't age them. The port ages them in `TrekLoop.Enter` (a chunk crossed) and `TrekLoop.GoThrough` (a teleporter).
- **A monster party beaten** is remembered only when its encounter flag can't mark it: none, which fights under flag 0 that `FlagNetwork.Set` (`0x8001FDA8`) ignores and `FlagNetwork.Get` (`0x8001FD5C`) reads as 0, or a derived one ([combat](combat.md#in-and-out), `Combat.StateVictory`). In the base game that's about a quarter of the monster parties: talkers, whose script's battle would fight their party, fights with no flag, such as the Cave Bears and wolves north of Erromon, and nine with a derived one. Each stays away (`Wanderers.Load`) until three chunks have been crossed or teleports made and its chunk loads again; at three chunks away it's no longer loaded, so walking back brings it. Recalling a conversation's memory sets it back to 10 (`dialougSkillCheck`, the random line), its kind's lifetime in the port. A new game and loading a save clear it.
- **The type is the object's**, but for a conversation's. Loading a chunk looks every scene object up as type 0 (`LoadedMap.Activate`, `0x80017af8`), and keeps one it finds out, which only a path light put out writes. The chunk a memory names is the zone engine's current one moved by the chunk's place in the 3×3 (the original's `0x80056710`, which the symbol map calls `MapObjectMemory.OffsetChunk`: rows by the code's high nibble − 1, columns by its low bits − 1, `0x11` for none), so a lookup names the object's own chunk; every writer passes `0x11`. The port has no such offset, as it keys memories by record ID (below).
- **Conversations' memories are type 9 whoever talks**, as the checkpoints' show: theirs belong to monster parties with a script (`aidyn:mapobject/0/L08/2`, and object 32 of Terminor G01).
- **The key.** The original keys a memory by the object's index in its map, the map set and the chunk. The port keys it by the object's record ID, which names its chunk and its index (`aidyn:mapobject/0/L08/2`, [maps](../formats/maps.md#chunks-in-the-base-plugin)), the same three; a checkpoint's or the Pak's chart converts to it and back exactly (`CheckpointSave.Memory`, `PakSaves.Memory`). An object a mod added to a chunk is keyed by its name (`aidyn:mapobject/0/I08/mymod:chest`), never by the position it has while the game runs, so a save made with a mod still names the right chest after another mod is added before it ([maps](../formats/maps.md#a-mods-objects-in-a-base-chunk)); the original's chart can't hold one, and `to-pak` leaves it out and says so. **Loading** leaves out, as a problem, a memory whose chunk no plugin has, or whose name its chunk lacks, as when the mod that added the object is gone (`GameState.Forgotten`); one naming a number its chunk lacks is kept, as a path light's can. A path light put out is remembered under the chunk the 3×3 is loaded round, with the light's index, as the original does.
- **The slots.** The original keeps a free list, so a new memory can land in any free slot. Only a lookup's order could tell, and no two memories share a key, so the port keeps them in the order they were made.

## Checkpoints as saves

`CheckpointSave.Convert` reads a checkpoint (`AresCheckpoint`) into a save: its time played, clock, place, plain flags (2 to 5000; the first 5,001 flags are plain, each set bit by its number, so a bit the base game has no record for is a load problem, left out, as above: none of the user's checkpoints or saves sets one but the numbers', which go quietly), the party's sheets (with Alaron's name), gold and inventory, the chart, the minimaps' pieces and the weather. The random streams start as a new game's, since the original's saves don't keep its seed. Where the RAM holds them, in both builds:

| What | Where |
| --- | --- |
| The map set (`gameVars.mapDatA`) | `gGlobals` + 0x38C |
| The chunk's row and column (`mapShort1`, `mapShort2`) | `gGlobals` + 0x372, 0x374 |
| The position and facing (`gameVars.MapFloatDatEntry`, noted every two seconds for a save) | `gGlobals` + 0xFE4, + 0xFF0 |
| The clock and time played (`TerrainStruct.InGameTime`, `PlayTime`) | `*TerrainPointer` + 0x20, + 0x34 |
| The chart (`voxelChart`, 19 × 12 bytes) | 0x800E0A74 in 1.0, 0x800EF5E4 in the debug build |
| The weather as rolled: kind, what falls, intensity, fog, storm and wind | `*TerrainPointer` + 0x4, + 0x6, + 0x8, + 0xC, + 0x10, + 0x14 |
| The weather as drawn: what's falling, how hard, the fog (`fogTime`) | `gGlobals` + 0x394 + 0x2, + 0x4, + 0xC |
| A sheet's name: a pointer to a heap C string, 20 bytes at most (`PakSave.WriteAlaron`, `0x80019028`; `Party.CopyToKept`, `0x8001844C`, ends with a `strcpy` of it) | the sheet + 0x4 |
| The minimaps' pieces (`CodeTable.MinimapSections`): the table of eight list pointers, each list 14-byte pieces ending at a group (+4) of 0, a piece's seen halfword at +6, live. `MinimapSeen.Save` (`0x80049760`) numbers them across the lists, 188 in all | 0x800DFBA4 in 1.0, 0x800EE704 in the debug build |

`gGlobals` is at 0x800D8088 in 1.0 and 0x800E68A8 in the debug build, and `TerrainPointer` at 0x800E303C and 0x800F1BBC.

The kept sheets of members not in the party come over too (`AresCheckpoint.Kept`, from `gSaveEntity` at `0x800DA4E0` in 1.0 and `0x800E8F10` in the debug build), and each member's True Name from the sheet's bit. The converter sets a member's name only where the sheet's differs from the record's, which no checkpoint's does (Alaron is "Alaron" in all). It reads the minimaps' pieces as `PakSaves` does, listing a minimap when its pieces aren't as it starts: the start's checkpoint has 8 seen, "Before Shamsuk's Tower" 26, "Before Rooughah" 96 and the later two 97, in both builds, and the story saves on the 1.0 pak hold the same counts. The converter doesn't read the potions working on a member, the user's choice: no checkpoint needs them (a member's list is at sheet `+0x38`, 7 pointers to 12-byte records of kind, power and a u32 timer at `+4`).

## The original's save

`PakSave` (`HBHT.Rom.Rig`) is the original's save field by field, and round-trips one byte for byte; `PakSaves` turns one into the port's save and back, and reads and writes them in a pak (`ControllerPak`, libultra's file system). 1.1's save code is 1.0's, instruction for instruction but for data addresses, so its saves are the same.

**The note.** A save is a note of 0x1C00 bytes, 28 pages: game code `NAYE`, company `78`, name `CHRONICLES` and extension the slot's letter, A to P, in the pak's character codes (`Pak.CharCodes`, `0x800E4220`). The save menu writes it in one `osPfsReadWriteFile` (`SaveMenu.WriteNote`, `0x8007EE34`), and a new one takes the first letter free (`SaveMenu.CreateNote`, `0x8007EB2C`). The load menu (`SaveMenu.ScanSlot`, `0x8007D9A4`) lists every note of that game code and company, whatever its name, and calls one whose CRC fails corrupt, offering to delete it. Nothing else is checked, so a save naming an entity or item that doesn't exist would break loading.

**The file**, built by `PakSave.Make` (`0x8001A08C`) and loaded by `PakSave.Load` (`0x8001A20C`). Outside the bit stream, values are big-endian; bytes not listed are zero.

| Offset | What |
| --- | --- |
| 0x0000 | Time played, in ticks. |
| 0x0004 | The four party slots' entity IDs, 0 for an empty one: the load menu's portraits. |
| 0x000C | Alaron's name, ending in a NUL. |
| 0x0040 | The place (`Zones.SavedPosition`, `0x800D906C`, which loading starts the zone engine from): the player's sphere's centre, the original's `facing` (X and Z), the camera's eye (5 out along `facing` and 2.3 up in every save), then halfwords: the row (A is 1), the column, the map set, and 0xFFFF twice. |
| 0x0080 | The plain flags, 0 to 5000, a bit each, lowest first in a byte (`GameStateFunnel.Pack`, `0x800CB58C`). Loading evaluates the derived ones and clears 3617; a set bit the base plugin has no flag for is a load problem, left out, but for the numbers' ([flags](flags.md#the-engines-numbers)). `to-pak` writes the numbers' bits (2299–2324) from the save's clock, weather and chunk by 1.0's own calendar (`OriginalNumbers`), whatever the save has of them: 1.0 builds the player's cell, and gates its objects by the flags as the note has them (`LoadGameBorgScenes`, `0x8000B05C`), before `World.SetTerrain` (`0x8007B828`) first writes the calendar's again, so without them a night's note would load with the day's objects. |
| 0x0300 | The load menu's picture, 64 × 32 RGBA 5551, from the pause menu's snapshot. |
| 0x1300 | The minimaps' pieces, a bit each, numbered across the eight in `CodeTable.MinimapSections`' order (map sets 4, 14, 7, 12, 11, 6, 9 and 10), 188 in all. Loading sets every piece from its bit, so one that starts seen needs its bit. |
| 0x1340 | The bit stream, below. |
| 0x1B00 | The chart as RAM holds it: the count of entries used, the 19 slot numbers (those in use first), and the 19 entries. |
| 0x1BFC | The CRC: CRC-32, polynomial 0x04C11DB7, MSB first, from 0 with no final XOR, over the file with this word zero, plus 8 (`Crc.Seal`, `0x800CBC0C`). |

**The bit stream** (`SaveBlock.Write`, `0x80019810`; `SaveBits`, `0x800026F0`–`0x800027F4`) packs each field's bits lowest first, from bit 0 of byte 0x1340. In order:

- The clock and the gold, 32 bits each, and the party's three movement timers, 12 bits each in units of 7,200 ticks: run, walk and sneak, from party `+0x20`, `+0x1C` and `+0x18`. `Party.TickMoveTimers` (`0x80078D64`, from `TrekLoop.TickClock`) adds each tick's time to one by the player's request (2 walk, modulo 108,000; 3 run, modulo 18,000; 25 sneak, modulo 36,000), so they cycle rather than total. Nothing but the save reads them, so the port doesn't keep them.
- The party's four sheets, Alaron's first, each 0x500 bits (a null one zero), with Alaron's block after his: his name in 20 bytes, then 4-bit levels of the Elemental, Naming and Necromancy spells.
- The five kept sheets, of 720 bits: Abrecan's, Arturo's, Becan's, Godric's and Keelin's, by entity. A member in the party has their own there too, copied just before saving.
- The inventory (`Inventory.Save`, `0x800734C4`): 128 general stacks, each a quantity in 8 bits and an item; 80 quantities of 8 bits for the reserved items, by their first place in `CodeTable.ReservedItems` (which lists 0x110E twice); and the 13 key gear, an item each, by `CodeTable.KeyEquipment`. Key items aren't saved: loading gives each whose flag is set.
- The weather: the roll's intensity, fog and storm, each × 1000 in 32 bits, and what falls in 8.
- The sound and music volumes × 1000, 32 bits each, and the resolution in a bit.

**A sheet** (`PakSave.WriteSheet`, `0x8001918C`; a party member's, `PakSave.WritePartySheet`, `0x800193AC`): the entity less 0x200 in 8 bits (0 for none); total and spendable experience, 24 bits each; the trained, then the current stats, each in the order Stamina (8 bits), Endurance (6), Level (6), Willpower, Intelligence, Strength and Dexterity (5 each); 18 skills of 4 bits (the 12, Hafted, Missile, Pole, Sword, Thrown and the shield; 0xF can't be learnt); armor, shield, weapon and 12 gear, an item each; the spells' levels, 4 bits each, by their place in the spell table: the 10 unschooled, then 13 slots for the school's spells and zeroes after them. Chaos, whose 13 are the Star spells, pads 13 more, since the padding is 13 less the school's count and Chaos's is 0 (`PakSave.WriteSpells`, `0x80018DC4`). A party member's then has 15 spell effects of 28 bits and 7 potions of 20, which the original never fills, since it saves the kept copies.

**A value too wide for its field loses its high bits.** The writer copies a value's low bits one at a time and drops the rest (`SaveBits.Write`, `0x80002700`). Of the members' records only Sholeh's starts past a field, with an Intelligence of 35, which 1.0 saves in 5 bits as 3, so after a save and a load her Intelligence is 3. `to-pak` writes it as 1.0 does and says so. **The port keeps it whole, the user's choice**, as a fix of the original's bug ([ADR 0018](../adr/0018-the-port-fixes-bugs-and-sets-enhancements.md)): its own save holds any stat at full width. Training stops at 30 for most stats, but the game gives some creatures more on purpose, so a recruit's 35 reads as meant and the cut as the save's alone.

**A mod's stats and skills aren't in 1.0's sheet**, nor a memory of a mod's skill's check, so `to-pak` leaves them out and says so; reading a pak, a mod's start where its record says ([characters](characters.md#a-mods-own-stats-and-skills)). **Nor is anything else of a mod's**, as the original holds records by their numbers and a mod's keys are names ([plugins](plugins.md)): `to-pak` leaves out a mod's flags, items (carried or worn), key items and memories in a mod's map set, and says so for each, and refuses a save with a mod's party member in it or the party in a mod's map set, which it can't leave out (`PakSaves.IsBase`).

**An item** is 28 bits (`PakSave.WriteItem`, `0x80018970`): the DB ID in 13, the spell's charges in 5 and the stat mod in 10, `stat << 7 | (amount + 50) & 0x7F`, written for every item that has one, a battery's with the Stamina left in it.

**The port's save as the original's** (`PakSaves.FromSave`): what the port's save doesn't hold is written as a fresh save would have it: a black picture, the volumes' defaults, the timers at 0, the camera behind the player, and the memories in slots 0 on. The weather is the roll's, or clear without one. A reserved item's charges and battery are lost, as the original loses them. A spell of a school the character's sheet has no room for, and the potions working, are listed as not written. Back the other way (`ToSave`), the weather isn't read, as the save holds only part of it, and starts as a new game's.

Saves `to-pak` writes load in 1.0. **Not settled:** which timer is running, walking or sneaking (nothing reads them), and the camera's rule, read from the user's four saves.
