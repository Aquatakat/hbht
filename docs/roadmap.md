# Aidyn Chronicles Reimplementation: Roadmap

Sep 26, 2026 · Updated Dec 13, 2026

## Summary

A PC reimplementation of Aidyn Chronicles: The First Mage that runs on content imported from a user-supplied ROM, with a plugin-based mod system on top. Phase 0 laid the foundations, Phase 1 decoded the formats in parallel tracks, and everything since lands as playable vertical slices on a headless rules core.

**Quest logic is almost entirely data, not code.** The game runs on three data systems: an event-flag logic network (`GameStateFunnel`, [flags](systems/flags.md)), a dialogue and cut-scene bytecode (Borg13, [scripts](systems/scripts.md)), and map objects gated by flags (Borg9, [map-objects](systems/map-objects.md)). So extracting quests is a file-format problem. The code-lifting work is in **combat formulas, AI, and the places where engine code hardcodes content** ([hardcoded-content](hardcoded-content.md)). The game's content is already keyed records in tables and one big asset archive ([rom](formats/rom.md)), which makes a Bethesda-style mod system a natural fit.

These systems are ported from the machine code rather than parsed from data: combat (the debug build's `combatengine/combat.cpp`, `combatEntity.cpp`, `turn.cpp` and `src/gamecombat.cpp`), its AI (`combatengine/aiInfo.cpp` and `aiscores.cpp`), character and party logic (2.2, 2.3), movement and physics (M1), wanderers (M2), and the hardcoded content (1H). The debug build "02.01d-PRERELEASE" names the original's source files and some functions, which the port uses (0.9).

## Where things stand

This is the one list of what's open. A task's status is in its phase's table below, and what was found and built is in the docs. When something finishes, take it off here, mark its task and suggest what's next. When a playtest or a finished task leaves work behind, add it here. What only the user can check is in [user-checks](user-checks.md).

### Next

**M4: the prologue** and **M5: full playthrough parity** are done: the user has played the game end to end, and [the playthrough bot](#the-playthrough-bot) finishes it headless with every side quest and every party member. [Phase 4](#phase-4-content-parity) is done. Next is the rest of [Phase 5](#phase-5-mod-system-and-tools): the [hardcoded content](hardcoded-content.md) log is closed (Dec 13, 2026), and a mod's own skills and stats play as the original's (Dec 13, 2026), so what's next is flags and IDs for mods' namespaces, which a sample mod needs.

### Left over from finished work

- **A mod's own skills and stats** (Dec 13, 2026, [characters](systems/characters.md#a-mods-own-stats-and-skills)): played as the original's, but the engine's own rules (hit points, Stamina's cost, the Level, Wizard's spells, the shield) stay about the original's stats and skills, and a mod's in a 1.0 Controller Pak save is left out as it's written. Nothing in the menus has been looked at with a mod's skill in play: a user check.
- **2.10:** every event the hardcoded content named is fired, and what follows a battle's end, camping and a cheat code is the base plugin's triggers ([events](systems/events.md)). The editor has no view of the triggers of its own, and the quest atlas doesn't show what they read and set.
- **The packages' ReadyToRun** (Dec 6, 2026, [releases](systems/releases.md#the-net-runtime)): exported and run on Windows only. The Linux package's precompiling on the `ubuntu-latest` runner is untried until a release is built; the first battle's hitch in a package is inferred from the CLI's measure, since nothing in the game times a battle's frames; and the package's startup line says `HBHT.Plugins` isn't optimized, which measured no different in the dev build and wasn't looked at in the export.

## Phases

Sizes are relative: S, M, L, XL. **Bold** tasks block other work. Phase 0 settled how the reimplementation is built, in the binding [ADRs](adr/README.md).

### Phase 0: Foundations

| Task | Size | Output | Status |
| --- | --- | --- | --- |
| **0.1 Reference rig.** An emulator with a debugger, the NA 1.0 and debug ROMs, and save states at story checkpoints. | S | [reference-rig](reference-rig.md) | Done |
| **0.2 ROM identification.** Hashing, byte-order normalisation, header parsing, and a per-version offset table. | S | `RomImage` | Done |
| **0.3 Borg archive reader.** `Borg_List` and the LZB and LZ01x decompressors. | M | Unblocked Phase 1 | Done |
| **0.4 DB table readers,** cross-checked against AidynEditor. | M | Typed records | Done |
| **0.5 Architecture decisions** as ADRs. | S | `docs/adr/` | Done |
| **0.6 Asset inspector,** which becomes the editor over imported data ([ADR 0010](adr/0010-editor-reads-plugins.md)). | M, ongoing | [editor](systems/editor.md) | Done Sep 30, 2026; grows into the mod editor (Phase 5) |

#### Reading the code without the decomp

[ADR 0015](adr/0015-the-port-no-longer-reads-the-decomp.md) stops the project reading the decomp. These tasks give the rig what the decomp gave: a way to find a system's code, names for it, and the layout of what it touches. The [reference rig](reference-rig.md) says how to use each. Anything derived from the ROMs goes to the gitignored `out/`, except the symbol map, which holds only addresses and our names.

| Task | Size | Output | Status |
| --- | --- | --- | --- |
| **0.7 Code index.** Every function, its callers and callees, the data and strings it references, and the jump tables. | M | Finding code by what it touches | Done Oct 4, 2026, as an export from Ghidra (0.14) |
| **0.8 Symbol map.** `tools/symbols/`, our names for addresses, which every research run adds to. | S, then ongoing | Calls named in every disassembly | Seeded Oct 4, 2026; ongoing |
| **0.9 Source files and the two builds.** Tie the debug build's functions to its source files, and match 1.0's functions to the debug build's so names carry across. | M | `tools/builds.py` | Done Oct 4, 2026 |
| **0.10 RAM maps.** `bst.py --diff` between two checkpoints. Structures' fields go in their system's doc. | S | Where a value lives | Done Oct 4, 2026 |
| **0.11 gdb on a checkpoint.** | S–M | Watchpoints from a checkpoint | Done Oct 4, 2026: `tools/gdb.ps1`, 1.0's checkpoints only ([rig](reference-rig.md#gdb-on-a-checkpoint-toolsgdbps1-roadmap-011)) |
| **0.12 Traces.** Which functions run during an action, against standing still. | M | The code an action runs | Done Oct 4, 2026: `tools/trace.ps1` |
| **0.13 Combat captures** (the user). Checkpoints in and around battles, from an unmodified 1.0 game: on the field just before one, its first turn, before and after a melee attack, before and after a spell, an enemy's turn, fleeing, and victory with its loot and experience screens. | S | Combat's RAM, before and after each thing it does | Done Oct 18, 2026: 14 checkpoints of one battle, from the field before it to the loot |
| **0.14 A decompiler of our own.** Ghidra headless over 1.0, with the symbol map applied. | S | Readable pseudocode | Done Oct 4, 2026 |

### Phase 1: Format decoding

Each track ends with an exporter to an open format and a viewer in the editor: if it round-trips visually, it's understood.

| Track | Tasks | Size | Validation | Status |
| --- | --- | --- | --- | --- |
| **1A Static graphics** | Borg1 textures, Borg8 UI images, Borg2 via a minimal F3DEX interpreter, Borg3 cameras, Borg4 lights, Borg5 scenes | L | glTF export of a building and a character matches the emulator | Done |
| **1B Animation** | Borg6 tracks, Borg7 actors, Borg5 particles | L | The opening cinematic plays in the editor | Done Sep 27, 2026 |
| **1C Maps** | Chunk tables per map set, Borg9 collision and map objects, Expansion Pak variants | L | A map viewer shows a whole map set with its objects | Done Sep 27, 2026 |
| **1D Audio** | Borg11 PCM, Borg12 sequences and their playback, the audiokey table | M | BGM plays correctly | Done Oct 10, 2026; what isn't played yet is in [audio](systems/audio.md) |
| **1E Quest atlas** | Borg13 decoding with its branching, the flag network, flag cross-references, journal linkage | L | What sets and reads every flag, and which journal entry it maps to (`hbht flag <n>`, and the editor's Atlas tab) | Done |
| **1F Text & UI assets** | String tables, the fonts, portraits, menu images | S | The dialogue box renders in the right font | Done |
| **1G Saves** (optional) | Importing the original's Controller Pak saves | M | An original save imports | Done Oct 2026: `hbht save from-pak` ([saves](systems/saves.md#the-originals-save)). No button in the runtime or the editor, the user's choice: emulators keep their paks in their own ways. |
| **1H Hardcoded content** | Every piece of content in code rather than data, each assigned an [ADR 0008](adr/0008-content-logic-layers.md) layer | M | [code-tables](formats/code-tables.md) | Done Oct 19, 2026: every content table is read or carried; what the port's code still holds is the [hardcoded content](hardcoded-content.md) log |

### Phase 2: Rules core (headless, test-driven)

Where a task names the original's code, the file names are the debug build's.

| Task | Size | Source | Status |
| --- | --- | --- | --- |
| **2.1 Flag engine.** `ProcessGameStates`, plus the time, calendar, weather, terrain and stat flag setters. | M | `gamestatefunnel.cpp` | Done |
| **2.2 Characters.** Attributes, skills, levels, hit points, experience, training costs, modifiers, resistances. | M | `gameclasses/` | Done Sep 30, 2026 |
| **2.3 Items & inventory.** Equip rules, shops, chests, crafting. | M | `data/itemdb.cpp`, `chestdb.cpp`, `shopdb.cpp` | Done Oct 1, 2026 |
| **2.4 Borg13 VM.** Camera and actor cues go out through a host interface, so the core stays headless. | M | `dialogue.cpp` | Done |
| **2.5 Combat rules.** Turn order, field-of-influence radius, hit, damage and crit, spells (targeting, radius, reagents, battery), status effects, reserve spawns, leader and flee logic, rewards. | **XL** | `combatengine/combat.cpp`, `combatEntity.cpp`, `turn.cpp`, `src/gamecombat.cpp` | Done Oct 19, 2026, with M3 ([combat](systems/combat.md)) |
| **2.6 Enemy AI.** | L | `combatengine/aiInfo.cpp`, `aiscores.cpp` | Done Oct 19, 2026, with M3 ([combat](systems/combat-ai.md)) |
| **2.7 Time & camping.** See [camping](systems/camping.md). | S | `sundial.cpp`, `menus/campmenucontroller.cpp` | Done Oct 18, 2026 |
| **2.8 Save/load** in the engine's own format. See [saves](systems/saves.md). | S | `questdata.cpp`, `saveParty.cpp` | Done Oct 1, 2026 |
| **2.9 Differential tests.** Capture the random values the emulator consumed (ADR 0006), replay them into the core, and compare damage and turn logs. | L | | Done Nov 7, 2026: the Combat checkpoints and 13 played setups replayed into the port, every formula family's vectors agreed with 1.0's functions, and every difference left is the logger's cadence, a fix or a place left unchecked, by the user's choice ([combat parity](systems/combat-parity.md)). The tests were retired Nov 13 when their captures were lost; the findings stand |
| **2.10 Events and triggers.** The core's named event list, and trigger records (*on event, if condition, do effects*) in Borg13's condition and effect vocabulary. Engine features that replace bespoke code (ADR 0008 layer 3) land with their system. | M | The 1H audit | Done Oct 19, 2026, with the cinematics' ([events](systems/events.md)); what else could move onto them is [above](#left-over-from-finished-work) |

### Phase 3: Godot runtime

A series of vertical slices, each one playable ([runtime](systems/runtime.md)).

| Slice | Contents | Needs | Status |
| --- | --- | --- | --- |
| **M1: Walk Gwernia** | The chunk streamer, terrain, the N64 material, collision, the player, the follow camera, the sky, draw distance | 1A, 1C | Done Sep 29, 2026 |
| **M2: Talk and trade** | Map objects, wanderers, conversations, shops, the pause menu, the journal, cut-scenes, training, camping, the HUD | 1E, 1F, 2.1–2.4 | Done Oct 4, 2026; leftovers [above](#left-over-from-finished-work) |
| **M3: Fight** | Arena loading, spawns, the turn UI, radius targeting, spell visuals and particles, the combat log, status icons, post-battle XP and loot screens | 1B, 2.5, 2.6 | Done Oct 19, 2026 ([combat](systems/combat.md#the-port)); leftovers [above](#left-over-from-finished-work) |
| **M4: The prologue** | From the opening through leaving Gwernia, end to end | Everything above | Done Oct 22, 2026, after the user's side-by-side playthrough; what it left is [above](#next) |
| **M5: Full playthrough parity** | Every region, every quest and the ending, checked against the quest atlas | Phase 4 | Done Dec 11, 2026, on the user's word: their own playthrough end to end, and the bot's flag coverage |

### Phase 4: Content parity

Mostly testing rather than engineering (XL). Done Dec 11, 2026, on the user's word.

- Walk every region against the emulator and log differences. Done: the user's walking, for the cameras among other things, and their playthrough.
- Use the quest atlas as a checklist: every flag reachable (the playthrough bot sets them all, [below](#the-playthrough-bot)), every journal entry obtainable. Done: what's left unset can't be set in 1.0 either. Every flag that's used and can change has a name ([flags](systems/flags.md#labels), Nov 10, 2026): the 1,330 the map objects write were named from them and the places of their chunks (`ChunkPlaces.tsv`, which the user went over), and the other 899 were drafted from their scripts and restyled by the user's edits, the user's pass over the story flags under way. The 94 flags play never sets go unnamed: 36 something reads but nothing sets, and 58 whose setters the static pass shows can't run. Twelve journal entries are never obtainable in the original ([flags](systems/flags.md#the-records)).
- Rules parity: shops, trainers, loot tables and camp encounters for each area. Done: the user spot-checked shops and trainers and is confident in the rest, which the importer reads from the ROM's tables.
- Decide which of the original's bugs to keep or fix, one at a time and with no toggle ([ADR 0018](adr/0018-the-port-fixes-bugs-and-sets-enhancements.md)). Settled: scripts read the party's gold whole, where 1.0 reads 16 bits ([scripts](systems/scripts.md#its-boundary)); shop prices are whole too, where 1.0's lose 65,536 past 65,535 ([items](systems/items.md#shops)); taking an item the party doesn't have does nothing, as in retail; the spell auras' turn cycle is the original's by default, each character's as the `SpellAuras` setting.

#### The playthrough bot

Done Nov 14, 2026. `hbht playthrough` plays the game headless from a start to a goal, the ending among them, and `cover` sets every flag reachable over a tree of saves: from a new game, 2,317 of the 2,353 targets in about 25 minutes, and the other 36 aren't the bot's (21 the static pass's overestimates, 15 1.0's own). How it's built, what it found and what could still be better are in [playthrough](systems/playthrough.md).

### Phase 5: Mod system and tools

The base game is a plugin, so the mod format is exercised all the time; Phase 5 exposes it and builds tooling on top.

| Task | Size | Status |
| --- | --- | --- |
| Plugin loader: load order, dependencies, field-level merge, conflict report | M | Done: `PluginSet`, `hbht conflicts`, `hbht schema` |
| Flag and ID allocation for mod namespaces | S | |
| Importing NA 1.1 and edited ROMs, ROM hacks, in the editor as in the CLI: an edit read as its version's, its archive followed where its boot code moves it, what it changes hashed by part, shown to the player and recorded in the manifest ([rom](formats/rom.md#edited-roms), [importer](systems/importer.md#edited-roms), ADR 0007) | M | Done Dec 13, 2026: Aidyn Plus and Action Edition import. A hack that moves or resizes a DB table is refused, since following one means reading each table's start and end from the code, which no hack needs yet |
| Content out of code: the [hardcoded content](hardcoded-content.md) log, from records and fields to features that need designing | L | Done Dec 13, 2026: the log is closed, and what's left are the features below it. Skill checks done Nov 15, 2026 ([characters](systems/characters.md#skill-checks)): each skill's checks on its record, the step table on the progression record. Skill actions done Nov 15, 2026 ([characters](systems/characters.md#skill-actions)): the Healer's, the Troubadour's and crafting on the skill records. Hitting done Nov 17, 2026 ([combat actions](systems/combat-actions.md#an-attack)): the chances, critical rolls, damage, shield defence and protection on the combat record as terms and factors, Strength's tiers on its record. The AI done Nov 17, 2026 ([combat ai](systems/combat-ai.md#the-ai-record)): an AI record (`aidyn:ai/0`) of the style table, scores' weights, morale rows, leader, flight and arms, named by the combat record or an entity. Wanderers done Nov 18, 2026 ([wanderers](systems/wanderers.md#wandering-noticing-and-chasing)): a wanderers record (`aidyn:wanderers/0`) of noticing, sneaking, the chase and facing, which an npc or encounter may replace with its own, and each one's `hunts`. A battle's numbers done Dec 11, 2026 ([combat](systems/combat.md#a-turn)): turns and fields on Dexterity's record; reach, enemy counts, rewards and a weapon skill's learning by use on the combat record, a spell's on the magic record and Perform's on its effect. Aspects and elements done Dec 12, 2026 ([magic](systems/magic.md#the-records)): aspect records of the hours and moon each favours, an element's school, aspect or damage that its resistance meets, and a spell's own best hours. The protagonist done Dec 12, 2026 (ADR 0049): the player is the party's leader, whom the new game record names, and no code names Alaron; his size in trek is his body's and the map set's ([movement](systems/movement.md)). What effects do done Dec 12, 2026 ([magic](systems/magic.md#the-effect-vocabulary)): what Cheat Death and a heal each round heal, Sense Aura's levels, how a burst falls off and a corrosion's amount and time on the effects; a placed spell's radius on the spell; a cast's cost and targets on the magic record; and effects that don't work while an entity is in the battle, on the entity. Items and shops done Dec 12, 2026 ([items](systems/items.md#the-records)): container kinds as records; bartering and appraising as the Merchant's checks, with the appraisal's curve and the least sale on the inventory record; an item's battery, and whether its spell spends charges and it goes with the last; and how a trap hurts on the explosion record. Time and the title done Dec 12, 2026 ([weather](systems/weather.md#the-calendar)): a calendar record of the clock's speed, seasons, parts of the day and moon; a new game's date, wind and first weather; how long camps and camp heals take; the intro cards on the title record ([ui](systems/ui.md#the-intro-cards)); how long each thunder plays; and the help menu's script, on a game record. A battle's setup and end done Dec 12, 2026 ([combat](systems/combat.md#the-arenas)): the arenas' spawns as a convention on the combat record (the points' names, the set by pace, the reserves' sets, the facings by how the battle was come to, and the Ranger's shifts), with an ally's letter on its entity; fleeing by where a battle comes from and whose death loses it on the combat record; an enemy's chest as its loot record; a spared loss's line, hold and waking hour on the battle's own rules; and how much map objects remember and for how long on the game record ([saves](systems/saves.md#map-objects-memory)). Combat's last pieces done Dec 12, 2026 ([combat ai](systems/combat-ai.md#the-ai-record), [combat actions](systems/combat-actions.md#what-the-bodies-hold)): when a morale check is called for, the party's danger and the flee points' name on the AI record; what a battle draws (the flask, the notes, the ring, the aim, the digits, the locators and a body for none) and the skill a flask's throw trains on the combat record; and the weapon skills whose weapons strike in melee, on them. What's left of combat is the engine's own: its room, the arenas' map set and the requests. The small pieces done Dec 13, 2026, which close the log: who may learn a spell (an entity's `learns`) and the part of the day Darkness and Light bring (their effect's `part`) ([magic](systems/magic.md#the-effect-vocabulary)); the lock-picking levels and every skill action's and craft's lines ([characters](systems/characters.md#skill-actions)); the ambush's line of sight ([wanderers](systems/wanderers.md#wandering-noticing-and-chasing)); a trapped container's fires, burst and lights ([map objects](systems/map-objects.md#containers)); where rain and snow fall, their sizes and fades, and the sky's change time ([weather](systems/weather.md#on-the-records)); the backdrops' pictures ([ui](systems/ui.md#books-and-the-help-menu)); and which camera a terrain gets ([cameras](systems/cameras.md#which-mode)). The party's, equipment's and combat's room, the requests and the sky's rendering stay the engine's |
| A mod's own skills and stats played: checked, offered, trained, shown and saved as the original's ([characters](systems/characters.md#a-mods-own-stats-and-skills)) | M | Done Dec 13, 2026: characters hold every stat and skill record, the original's first in 1.0's numbers and a mod's after them; a record's `starts` is where a sheet that leaves it out starts; an item's requirements are every stat it names; the cast's and resist roll's weights are maps by stat (importer 103); saves are format 3, keyed by record, with format 2's step ([saves](systems/saves.md#older-formats)) |
| Kinds of weather as records, so a mod can add one with its own look (a sandstorm for the desert); clear, fog, rain and snow are the engine's four today ([hardcoded content](hardcoded-content.md#trek-and-the-world)). Later, the user's call | M | |
| Asset overrides (glTF, PNG, OGG) and new assets | M | |
| Scripting: a Borg13 superset for dialogue and cut-scenes, plus sandboxed Lua event handlers on the 2.10 events (ADR 0008). Mods can't load .NET assemblies. | L | |
| **Editor.** Grow the editor into a Construction Set: record editing, dialogue graph editing, map object placement, and a quest atlas that includes mod content. It shows the HUD and the World tab too, which the runtime draws and the editor doesn't yet; its map object pages use doors, triggers and teleporters; its map shows wanderers; and how it shows a cut-scene on its map, past the reference points it already draws, is to be worked out with the user | XL | |
| Cheat codes, typed as Alaron's name in the Options' Rename: those that set a flag, give experience or gold or say something are the base plugin's triggers on `cheat.entered`, with 1.0's accepted and rejected sounds ([events](systems/events.md#cheats)); the toggles and `!version` need engine options first ([hardcoded content](hardcoded-content.md#cheats)), and the model swaps aren't planned | S | Done Nov 15, 2026, but the toggles and `!version` |
| Documentation and a sample mod (a new trainer, a new quest and a rebalanced spell) | M | |
| A bugfix mod: the content fixes the user chooses, as patches to the base plugin ([ADR 0029](adr/0029-content-fixes-wait-for-a-bugfix-mod.md)), for what crashed or softlocked the original, and wording the game is inconsistent in; cut-scenes' oddities, which are in most of them, are out of its scope. So far: script 1040's node 24, Dougal's, linked to node 25, so the harbour reunion plays with him in the party ([scripts](systems/scripts.md#faults)); Sense Aura's "%d Total Hitpoints" as "%d Total Hit Points", the combat record's `text.aura.hitpoints`, as the rest of the game writes it ([combat-actions](systems/combat-actions.md#spells-potions-and-skills-in-a-turn)) | S | |

### Phase 6: Enhancements (optional, post-parity)

Widescreen, higher resolution, higher frame rate, longer draw distance, rebindable controls, and quality-of-life options such as visible stealth feedback, each a setting on the options menu ([ADR 0018](adr/0018-the-port-fixes-bugs-and-sets-enhancements.md)). Some came early and are the default: the floating conversation box and a UI screen of any shape. Rebindable controls came early too, with mouse look ([ui](systems/pause-menu.md#controls)). Their faithful mode, with its overscan bars, is left for here ([ui](systems/ui.md#a-faithful-mode-later)). An overhaul of the combat AI fits here too, as an option over the original's: combat parity keeps the AI's quirks, such as its walks giving up where 1.0's do, as 1.0 plays them.

## Risk register

| Risk | Impact | Mitigation |
| --- | --- | --- |
| Combat and AI formulas are hard to verify by eye | Balance feels "off" | Exact RNG port plus differential tests (2.9). Read constants from the machine code rather than inferring them from play. |
| Finding code without the decomp's map ([ADR 0015](adr/0015-the-port-no-longer-reads-the-decomp.md)) | Research runs cost more, and a system's code can be missed | The code index, the symbol map and the debug build's source files (0.7–0.9), with watchpoints and traces on checkpoints (0.11, 0.12). |
| Content hardcoded in code that the audit misses | Mods can't reach it, or content is missing | The 1H audit and the quest atlas's reachability check in Phase 4 |
| Scope fatigue over several years | Project dies | Vertical slices so something is always playable. The editor is useful to the community on its own. |
| Legal | Takedown | Never distribute ROM-derived assets or data; plugins ship only as deltas and original assets. The project no longer reads the decomp, which has **no licence** ([ADR 0015](adr/0015-the-port-no-longer-reads-the-decomp.md)), and never copied its code. The README credits it for the early research. |
