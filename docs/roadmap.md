# Aidyn Chronicles Reimplementation: Roadmap

Sep 26, 2026 · Updated Dec 13, 2026

## Summary

A PC reimplementation of Aidyn Chronicles: The First Mage that runs on content imported from a user-supplied ROM, with a plugin-based mod system on top. Phase 0 laid the foundations, Phase 1 decoded the formats in parallel tracks, and everything since lands as playable vertical slices on a headless rules core.

**Quest logic is almost entirely data, not code.** The game runs on three data systems: an event-flag logic network (`GameStateFunnel`, [flags](systems/flags.md)), a dialogue and cut-scene bytecode (Borg13, [scripts](systems/scripts.md)), and map objects gated by flags (Borg9, [map-objects](systems/map-objects.md)). So extracting quests was a file-format problem, and the code-lifting work was in combat formulas, the AI, and the places where engine code hardcoded content ([hardcoded-content](hardcoded-content.md)). The game's content is keyed records in tables and one big asset archive ([rom](formats/rom.md)), which makes a Bethesda-style mod system a natural fit.

These systems are ported from the machine code rather than parsed from data: combat (the debug build's `combatengine/combat.cpp`, `combatEntity.cpp`, `turn.cpp` and `src/gamecombat.cpp`), its AI (`combatengine/aiInfo.cpp` and `aiscores.cpp`), character and party logic (2.2, 2.3), movement and physics (M1), wanderers (M2), and the hardcoded content (1H). The debug build "02.01d-PRERELEASE" names the original's source files and some functions, which the port uses (0.9).

## Where things stand

This is the one list of what's open. A task's status is in its phase's table below, and what was found and built is in the docs. When something finishes, take it off here, mark its task and suggest what's next. When a playtest or a finished task leaves work behind, add it here. What only the user can check is in [user-checks](user-checks.md).

### Next

The game plays end to end (M1–M5), Phase 4 is done, and the [hardcoded content](hardcoded-content.md) log is closed (Dec 13, 2026). What's left is the rest of [Phase 5](#phase-5-mod-system-and-tools), in this order:

1. **The data format audit**: every record type the base plugin writes, gone over as one format before mods and the editor build on it.
   The audit's reports (Dec 13, 2026) are in the gitignored `out/schema-audit/`, and its naming rules in [ADR 0051](adr/0051-how-content-comes-out-of-the-code.md#names-and-values). What they found is built in slices, in this order:
   1. ~~Actors and entities a file each, read as they're asked for; fields nothing reads taken out; a field left out only where that means zero, false or none.~~ Done Dec 13, 2026 ([plugins](systems/plugins.md#how-records-are-written)).
   2. ~~Typed references: each ID field says what it refers to, so validation refuses a dangling one, and the schema carries each field's description and target.~~ Done Dec 13, 2026 ([plugins](systems/plugins.md#references)).
   3. ~~The rename pass, to ADR 0051's names: names (importer 106), then units, shapes and defaults (importer 107).~~ Done Dec 14, 2026.
   4. ~~A chunk's grid without its scenery entries, each object carrying its cells and one that names none found by its position; base flags may skip numbers, so a flag nothing names has no record (importer 108).~~ Done Dec 14, 2026 ([maps](formats/maps.md#the-grid-in-the-base-plugin), [flags](systems/flags.md#the-records)).
   5. Keys in place of positions for a script's nodes, a chunk's map objects and an actor's states, a patch that adds to an ordered list, and an order for triggers on one event. This takes in task 2.
      1. ~~5a: a script's nodes as a positional list (a mod's nodes named in its namespace), list operations on every plain list, triggers' `priority` and `disabled`.~~ Done Dec 14, 2026 ([plugins](systems/plugins.md#list-operations)).
      2. ~~5b: a mod's map objects in a base chunk named in its namespace, in their IDs and in saves.~~ Done Dec 14, 2026 ([maps](formats/maps.md#a-mods-objects-in-a-base-chunk)).
      3. ~~5c: an actor's states as a positional list; a body's footsteps as records (`aidyn:footsteps/n`); `sound.play` names its sequence (importer 109).~~ Done Dec 14, 2026 ([actors](formats/actors.md), [audio](systems/audio.md)).
      4. Left: a map set's minimap sections are still found by position, which a save's seen pieces go by; a terrain surface has no record, so a footsteps record's `surfaces` is a list by surface number.
   6. Events inside a battle, which task 3's one-offs need.
2. **Flags and IDs for mods' namespaces**, which a sample mod needs.
3. **The Lua host**, then **one-offs out of the data**: what the audit finds configured for a single battle or character, moved into Lua.
4. **The editor** in earnest, over the format the first three settle.

The **enhanced battle AI** ([Phase 6](#phase-6-enhancements-optional-post-parity)) is independent of all four and can go at any time.

### Left over from finished work

- **A mod's own skills and stats** (Dec 13, 2026, [characters](systems/characters.md#a-mods-own-stats-and-skills)): the engine's own rules (hit points, Stamina's cost, the Level, Wizard's spells, the shield) stay about the original's stats and skills, and a mod's are left out of a 1.0 Controller Pak save. The menus haven't been looked at with a mod's skill in play: a user check.
- **The packages' ReadyToRun** (Dec 6, 2026, [releases](systems/releases.md#the-net-runtime)): exported and run on Windows only. Linux's precompiling is untried until a release is built, and the package's startup line says `HBHT.Plugins` isn't optimized, which wasn't looked at in the export.

## Phases

Sizes are relative: S, M, L, XL. **Bold** tasks block other work. Phase 0 settled how the reimplementation is built, in the binding [ADRs](adr/README.md). Phases 0 to 4 are done; their tables keep what each task number means.

### Phase 0: Foundations

| Task | Status |
| --- | --- |
| **0.1 Reference rig:** an emulator with a debugger, the NA 1.0 and debug ROMs, checkpoints ([reference-rig](reference-rig.md)) | Done |
| **0.2 ROM identification:** hashing, byte order, the header, per-version offsets (`RomImage`) | Done |
| **0.3 Borg archive reader:** `Borg_List`, the LZB and LZ01x decompressors | Done |
| **0.4 DB table readers,** cross-checked against AidynEditor | Done |
| **0.5 Architecture decisions** as ADRs | Done |
| **0.6 Asset inspector,** which becomes the editor ([ADR 0010](adr/0010-editor-reads-plugins.md), [editor](systems/editor.md)) | Done Sep 30, 2026; grows into the mod editor (Phase 5) |

#### Reading the code without the decomp

[ADR 0015](adr/0015-the-port-no-longer-reads-the-decomp.md) stopped the project reading the decomp. These tasks give the rig what it gave: a way to find a system's code, names for it, and the layout of what it touches. The [reference rig](reference-rig.md) says how to use each.

| Task | Status |
| --- | --- |
| **0.7 Code index:** every function, its callers, callees, data, strings and jump tables | Done Oct 4, 2026, exported from Ghidra (0.14) |
| **0.8 Symbol map:** `tools/symbols/`, which every research run adds to | Seeded Oct 4, 2026; ongoing |
| **0.9 Source files and the two builds** (`tools/builds.py`) | Done Oct 4, 2026 |
| **0.10 RAM maps:** `bst.py --diff` between checkpoints | Done Oct 4, 2026 |
| **0.11 gdb on a checkpoint** (`tools/gdb.ps1`, 1.0's only) | Done Oct 4, 2026 |
| **0.12 Traces:** the code an action runs (`tools/trace.ps1`) | Done Oct 4, 2026 |
| **0.13 Combat captures** (the user): 14 checkpoints of one battle, from the field before it to the loot | Done Oct 18, 2026 |
| **0.14 A decompiler of our own:** Ghidra headless over 1.0, with the symbol map | Done Oct 4, 2026 |

### Phase 1: Format decoding

Each track ended with an exporter to an open format and a viewer in the editor.

| Track | Contents | Status |
| --- | --- | --- |
| **1A Static graphics** | Borg1 textures, Borg8 UI images, Borg2 models, Borg3 cameras, Borg4 lights, Borg5 scenes | Done |
| **1B Animation** | Borg6 tracks, Borg7 actors, Borg5 particles | Done Sep 27, 2026 |
| **1C Maps** | Map sets' chunks, Borg9 collision and map objects | Done Sep 27, 2026 |
| **1D Audio** | Borg11 samples, Borg12 sequences, the audiokey table ([audio](systems/audio.md)) | Done Oct 10, 2026 |
| **1E Quest atlas** | Borg13 scripts, the flag network, flag cross-references, journal links (`hbht flag <n>`, the editor's Atlas tab) | Done |
| **1F Text & UI assets** | String tables, fonts, portraits, menu images | Done |
| **1G Saves** | The original's Controller Pak saves (`hbht save from-pak`, [saves](systems/saves.md#the-originals-save)); no button for it, the user's choice | Done Oct 2026 |
| **1H Hardcoded content** | Every piece of content in code, each given an [ADR 0008](adr/0008-content-logic-layers.md) layer ([code-tables](formats/code-tables.md)) | Done Oct 19, 2026; its log closed Dec 13, 2026 |

### Phase 2: Rules core (headless, test-driven)

The source files are the debug build's.

| Task | Source | Status |
| --- | --- | --- |
| **2.1 Flag engine** | `gamestatefunnel.cpp` | Done |
| **2.2 Characters** | `gameclasses/` | Done Sep 30, 2026 |
| **2.3 Items & inventory** | `data/itemdb.cpp`, `chestdb.cpp`, `shopdb.cpp` | Done Oct 1, 2026 |
| **2.4 Borg13 VM** | `dialogue.cpp` | Done |
| **2.5 Combat rules** ([combat](systems/combat.md)) | `combatengine/combat.cpp`, `combatEntity.cpp`, `turn.cpp`, `src/gamecombat.cpp` | Done Oct 19, 2026 |
| **2.6 Enemy AI** ([combat ai](systems/combat-ai.md)) | `combatengine/aiInfo.cpp`, `aiscores.cpp` | Done Oct 19, 2026 |
| **2.7 Time & camping** ([camping](systems/camping.md)) | `sundial.cpp`, `menus/campmenucontroller.cpp` | Done Oct 18, 2026 |
| **2.8 Save/load** ([saves](systems/saves.md)) | `questdata.cpp`, `saveParty.cpp` | Done Oct 1, 2026 |
| **2.9 Differential tests** ([combat parity](systems/combat-parity.md)) | | Done Nov 7, 2026; the tests were retired Nov 13 when their captures were lost, and the findings stand |
| **2.10 Events and triggers** ([events](systems/events.md)) | The 1H audit | Done Oct 19, 2026 |

### Phase 3: Godot runtime

Vertical slices, each one playable ([runtime](systems/runtime.md)).

| Slice | Contents | Status |
| --- | --- | --- |
| **M1: Walk Gwernia** | Chunks, terrain, the N64 material, collision, the player, the camera, the sky | Done Sep 29, 2026 |
| **M2: Talk and trade** | Map objects, wanderers, conversations, shops, the pause menu, the journal, cut-scenes, training, camping, the HUD | Done Oct 4, 2026 |
| **M3: Fight** | Arenas, the turn UI, targeting, spell visuals, the combat log, XP and loot ([combat](systems/combat.md#the-port)) | Done Oct 19, 2026 |
| **M4: The prologue** | The opening through leaving Gwernia | Done Oct 22, 2026 |
| **M5: Full playthrough parity** | Every region, every quest and the ending | Done Dec 11, 2026, on the user's word |

### Phase 4: Content parity

Done Dec 11, 2026, on the user's word: their own playthrough end to end, and the playthrough bot's flag coverage. Every flag that's used and can change has a name ([flags](systems/flags.md#labels)); what's left unset can't be set in 1.0 either. Which of the original's bugs the port fixes is settled one at a time in each system's doc ([ADR 0018](adr/0018-the-port-fixes-bugs-and-sets-enhancements.md)).

#### The playthrough bot

Done Nov 14, 2026. `hbht playthrough` plays the game headless from a start to a goal, the ending among them, and `cover` sets every flag reachable over a tree of saves. How it's built and what it found are in [playthrough](systems/playthrough.md).

### Phase 5: Mod system and tools

The base game is a plugin, so the mod format is exercised all the time; Phase 5 exposes it and builds tooling on top. The open tasks are in the order [above](#next).

| Task | Size | Status |
| --- | --- | --- |
| **The data format audit.** Every record type the base plugin writes, gone over as one format, since a field renamed after mods exist costs every mod. What to look for: shapes and names held to [ADR 0051](adr/0051-how-content-comes-out-of-the-code.md)'s conventions across types made months apart; anything that reads as 1.0's layout rather than the content (an offset, a bit mask, a number where a record ID belongs); fields no code reads, and what the core reads that no record carries; every field in its system's doc and in `hbht schema`'s output. It also lists the fields configured for one use only, which the one-offs task below takes. Fixes land as importer bumps, and the base plugin is stable for mods once it's done | L | |
| Flag and ID allocation for mods' namespaces | S | |
| Scripting: a Borg13 superset for dialogue and cut-scenes, plus sandboxed Lua event handlers on the 2.10 events ([ADR 0008](adr/0008-content-logic-layers.md)). Mods can't load .NET assemblies | L | |
| **One-offs out of the data.** Fields that configure an engine feature for a single use, such as the Goblin Ambush's `battleRules` (`keelOver`, `healsLeader`, `winsQuietly`, `nonLethal`) and the combat record's `shadow` rule (`merges`, `boost`, `vanishRounds`), with whatever else the audit finds. As layer 3 they're features no mod will reuse, in record types every modder reads; as Lua handlers they're content, and the record types stay general. Some need events inside a battle (a blow landing, a round's end) that 2.10 doesn't fire yet. ADR 0008 says the base game should rarely need Lua, and it's edited in place when the first moves. Needs the Lua host | M | |
| Asset overrides (glTF, PNG, OGG) and new assets | M | |
| Kinds of weather as records, so a mod can add one with its own look (a sandstorm for the desert); clear, fog, rain and snow are the engine's four today ([hardcoded content](hardcoded-content.md#trek-and-the-world)). Later, the user's call | M | |
| **Editor.** Grow the editor into a Construction Set over the audited format: record editing, dialogue graph editing, map object placement, the triggers (which it has no view of yet), and a quest atlas that includes mod content and what triggers read and set. It shows the HUD and the World tab, which the runtime draws and the editor doesn't yet; its map object pages use doors, tripwires and teleporters; its map shows wanderers; and how it shows a cut-scene on its map, past the reference points it draws, is to be worked out with the user | XL | |
| Documentation and a sample mod (a new trainer, a new quest and a rebalanced spell) | M | |
| A bugfix mod: the content fixes the user chooses, as patches to the base plugin ([ADR 0029](adr/0029-content-fixes-wait-for-a-bugfix-mod.md)), for what crashed or softlocked the original and wording the game is inconsistent in. So far: script 1040's node 24 linked to node 25, so the harbour reunion plays with Dougal in the party ([scripts](systems/scripts.md#faults)), and Sense Aura's "Hitpoints" as "Hit Points" ([combat-actions](systems/combat-actions.md#spells-potions-and-skills-in-a-turn)) | S | |
| The cheats' toggles and `!version`, which need engine options first ([hardcoded content](hardcoded-content.md#cheats)) | S | |

Done:

- **The plugin loader:** load order, dependencies, field-level merges, the conflict report (`PluginSet`, `hbht conflicts`, `hbht schema`).
- **Edited ROMs and NA 1.1**, in the editor as in the CLI (Dec 13, 2026, [rom](formats/rom.md#edited-roms), [importer](systems/importer.md#edited-roms)): Aidyn Plus and Action Edition import. A hack that moves or resizes a DB table is refused, which no hack needs yet.
- **Content out of code** (Dec 13, 2026): the [hardcoded content](hardcoded-content.md) log is closed, and how a record is shaped is [ADR 0051](adr/0051-how-content-comes-out-of-the-code.md).
- **A mod's own skills and stats** (Dec 13, 2026, [characters](systems/characters.md#a-mods-own-stats-and-skills)): checked, offered, trained, shown and saved as the original's.
- **Cheat codes** (Nov 15, 2026, [events](systems/events.md#cheats)): those that set a flag, give experience or gold or say something are the base plugin's triggers. The model swaps aren't planned.

### Phase 6: Enhancements (optional, post-parity)

Each a setting on the options menu ([ADR 0018](adr/0018-the-port-fixes-bugs-and-sets-enhancements.md)), its design in its system's doc. Widescreen, higher resolution, higher frame rate, longer draw distance and quality-of-life options such as visible stealth feedback fit here. Some came early and are the default: the floating conversation box, a UI screen of any shape, and rebindable controls with mouse look ([pause menu](systems/pause-menu.md#controls)). The faithful mode, with its overscan bars, is left for here ([ui](systems/ui.md#a-faithful-mode-later)).

| Task | Size | Status |
| --- | --- | --- |
| **The enhanced battle AI,** the last planned in-engine enhancement: Battle AI, Original or Enhanced. The original's walks fail where its planner and the bodies disagree ([combat ai](systems/combat-ai.md#stuck-and-resting-for-no-visible-reason)): it plans over the arena's grid alone, so a cell free there can be blocked by a wall's edge or another body's push; its greedy path gives up on a ring of bodies or anything concave, and the enemy rests 120 ticks with no line; and combatants walk into each other and stall. The enhanced one plans with a real search around the bodies as they stand, keeps allies off one another's goals, and acts rather than rests when a walk fails. What the AI decides (the AI record's styles and scores) stays the original's, so the option changes how enemies move, not what they want. Original stays the default and keeps combat parity, and the reachability check runs under both | M | |

## Risk register

| Risk | Impact | Mitigation |
| --- | --- | --- |
| Combat and AI formulas are hard to verify by eye | Balance feels "off" | Exact RNG port plus differential tests (2.9). Read constants from the machine code rather than inferring them from play. |
| Finding code without the decomp's map ([ADR 0015](adr/0015-the-port-no-longer-reads-the-decomp.md)) | Research runs cost more, and a system's code can be missed | The code index, the symbol map and the debug build's source files (0.7–0.9), with watchpoints and traces on checkpoints (0.11, 0.12). |
| Content hardcoded in code that the audit missed | Mods can't reach it | The 1H log, closed Dec 13, 2026, and the playthrough bot's flag coverage |
| The record format changes after mods exist | Mods break on an update | The data format audit lands before the editor and the sample mod |
| Scope fatigue over several years | Project dies | Vertical slices so something is always playable. The editor is useful to the community on its own. |
| Legal | Takedown | Never distribute ROM-derived assets or data; plugins ship only as deltas and original assets. The project no longer reads the decomp, which has **no licence** ([ADR 0015](adr/0015-the-port-no-longer-reads-the-decomp.md)), and never copied its code. The README credits it for the early research. |
