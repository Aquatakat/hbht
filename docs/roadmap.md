# Aidyn Chronicles Reimplementation: Roadmap

Sep 26, 2026 · Updated Nov 15, 2026

## Summary

A PC reimplementation of Aidyn Chronicles: The First Mage that runs on content imported from a user-supplied ROM, with a plugin-based mod system on top. Phase 0 laid the foundations, Phase 1 decoded the formats in parallel tracks, and everything since lands as playable vertical slices on a headless rules core.

**Quest logic is almost entirely data, not code.** The game runs on three data systems: an event-flag logic network (`GameStateFunnel`, [flags](systems/flags.md)), a dialogue and cut-scene bytecode (Borg13, [scripts](systems/scripts.md)), and map objects gated by flags (Borg9, [map-objects](systems/map-objects.md)). So extracting quests is a file-format problem. The code-lifting work is in **combat formulas, AI, and the places where engine code hardcodes content** ([hardcoded-content](hardcoded-content.md)). The game's content is already keyed records in tables and one big asset archive ([rom](formats/rom.md)), which makes a Bethesda-style mod system a natural fit.

These systems are ported from the machine code rather than parsed from data: combat (the debug build's `combatengine/combat.cpp`, `combatEntity.cpp`, `turn.cpp` and `src/gamecombat.cpp`), its AI (`combatengine/aiInfo.cpp` and `aiscores.cpp`), character and party logic (2.2, 2.3), movement and physics (M1), wanderers (M2), and the hardcoded content (1H). The debug build "02.01d-PRERELEASE" names the original's source files and some functions, which the port uses (0.9).

## Where things stand

This is the one list of what's open. A task's status is in its phase's table below, and what was found and built is in the docs. When something finishes, take it off here, mark its task and suggest what's next. When a playtest or a finished task leaves work behind, add it here. What only the user can check is in [user-checks](user-checks.md).

### Next

**M4: the prologue** is done: the user played it side by side with the emulator, what differed is fixed, and the user has played the fixes. **Phase 4: content parity** is under way: [the playthrough bot](#the-playthrough-bot) plays the game headless to the ending and sets every flag reachable. Next is the rest of the phase: the journal entries, rules parity area by area, and which of the original's bugs to keep.

### Left over from finished work

- **Content still in code:** the [hardcoded content](hardcoded-content.md) log, planned in [Phase 5](#phase-5-mod-system-and-tools). Among it, a mod's own skills, stats and weapon skills load and validate, but the core holds the original's 24 skill slots and 7 stats, so a mod's isn't played (ADR 0032): a mod's skill can carry skill checks (ADR 0041) and actions (ADR 0042), but only the original's are checked and offered. A skill action's result lines are still healing's, restoring's and the crafting manners' ([hardcoded content](hardcoded-content.md#skill-checks-and-crafting)).
- **Camera: Enhanced, made whole:** trek's camera is done by the user's word. The battle's new camera, from the user's ranked rules and design, is Camera: Enhanced's whole camera since Dec 7, 2026, the old one deleted: scored candidate takes chained through everything scheduled till the player's next turn, a cut to one opening shot, trek's camera in a party member's turn, and targeting as a menu, under Start Early and, drawn from the recording one action after another, under the original turns. The user's six tapes of Dec 7 found Start Early's camera complete but for one nudge, and gave the original turns rules of their own (22 to 27); what's left of it is [the slices below](#the-battle-cameras-slices). [The battle camera](systems/battle-camera.md) has the rules, what's built and how to work on it. What's left of the other cameras is each section's Left in [cameras](systems/cameras.md).
- **2.10:** every event the hardcoded content named is fired, and what follows a battle's end, camping and a cheat code is the base plugin's triggers ([events](systems/events.md)). The editor has no view of the triggers of its own, and the quest atlas doesn't show what they read and set.
- **The packages' ReadyToRun** (Dec 6, 2026, [releases](systems/releases.md#the-net-runtime)): exported and run on Windows only. The Linux package's precompiling on the `ubuntu-latest` runner is untried until a release is built; the first battle's hitch in a package is inferred from the CLI's measure, since nothing in the game times a battle's frames; and the package's startup line says `HBHT.Plugins` isn't optimized, which measured no different in the dev build and wasn't looked at in the export.
- **The short pause** (Dec 6, 2026, [pause menu](systems/pause-menu.md)): seen in a battle, a cinematic and a cut-scene, and its fade measured; in a conversation it's held by a test and unseen, and all four are the user's to look at ([user checks](user-checks.md)). A sound held under it is cut off at once and may click.

### The battle camera's slices

Slices 1 to 25 and 27 to 30 are built, and the old camera is deleted (9): the new camera is Camera: Enhanced's, with no switch. Plans are searched on a worker in play and at once in tests and replays; the user records under `--battle-camera enhanced` (`Planner=1` is still read, and ignored); their twelve tapes of Dec 4 to 6 (and six of Dec 7, three under each turn setting) replay with the battle's rules and schedule kept (`195247` to tick 7350, where the fix to a dead body's fall changes its schedule), the camera a little apart from what they recorded since slice 9's stated departure. What's left is below the built rows, in the order to take it; [the battle camera's section 14](systems/battle-camera.md#14-whats-left-the-open-slices) says why each slice is there and what done looks like, and its [section 16](systems/battle-camera.md#16-open-known-wrong-and-waiting-on-the-user) lists what's known wrong or unchecked. Each is one job for one run, ending with the fast suite passing, the game, editor and CLI building, the doc corrected and a commit. **Exact** means no picture changes and the tapes prove it (the same chain at every plan, the camera's log the same tick for tick). **Pictures** means the camera's choices move: the slice lists each strike, cut and reversal that changes. The user plays the run of them together at its end (their word, Dec 5, slice 19's pictures having barely moved), sooner only where a slice might break something or a later one needs its tapes.

The order follows the tapes of Dec 4, on which the camera pleased and the faults found were plans landing late: first the code made smaller (16 and 17) and the search cheap (19), then a whole sequence planned at once (21), all built; then one net for a strike unseen (15) the driver in parts (18) no move the turn's opening would cut off (22) a face for a result with no line (23) and a cut priced by what it lands on (14), built: the last adds one cut, wider, that shows one of the three hidden attackers (`200758` 14348); `200758` 6391 and `194658` 5249 stay hidden, neither for want of a cheaper cut. Then a battle begun on the new camera's first shot (24, built), from the user's note that a battle's first turn opened on a cut to a near-identical picture, and the lens answering to what's drawn (25, built), from their note of a slow orbit into a rock. Then the original turns drawn from the recording under the new camera (10, built), the old camera deleted (9, built, on the user's word that it could go) and the five battles beyond the scripted fights held on the new camera (27, built). The user has played all of it but slice 9 and found the camera in a good place; what they asked for next was slice 26. The rest was tidying (28 and 29, built) and one small fault (30, built). Then their six tapes of Dec 7, three fights each played under both turn settings: Start Early's camera is complete but for one shot they'd have had nearer (31), and the original turns get rules of their own, 22 to 27 in [the battle camera's section 2](systems/battle-camera.md#2-the-rules), drafted from their notes: an action watched from its beginning, the camera at the next one before it starts, a walk followed, a couple of steps left alone, the wait before a turn kept on the shot it has, a potion seen from the front. Their slices follow in the order to take them: the nudge first, since it moves both settings' pictures, beside the measures the rest prove themselves by (32); then the wait (34), which brings in the one fact the others branch on, beside the reserves' opening (36), which is for both settings; then beginnings (33), the walk (26) and the face (35).

| # | Slice | What it does | Kind | Waits on | Status |
| --- | --- | --- | --- | --- | --- |
| 22 | No move the turn's opening would cut off | A move that can't arrive before the player's turn opens isn't begun. | Pictures | | Built |
| 23 | A face for a result with no line | A scorer term: a potion or a spell landing on one body with no attacker's line is better seen from the body's front. | Pictures | | Built |
| 14 | A cut to a wider shot | The chain prices a cut by what it lands on: wider than what it left is cheaper, and never what reads as rule 17's opening. | Pictures | | Built (one new cut, `200758` 14235; two attackers still hidden) |
| 24 | A battle begins on its first shot | The intro is the new camera's: a push in onto the first turn's opening where that turn is a party member's, so it opens uncut; else the first plan from a free start. | Pictures | | Built (eight first turns uncut; one net's cut gone and one new on the dice) |
| 25 | The lens answers to what's drawn | Rule 21: what hides a body and where the eye may stand are the arena's drawn world, not its collision; the eye keeps 1 unit from drawn surfaces across every take, run on, path and orbit, and may leave the collision's tub; the battlefield's rectangle is gone. | Pictures | | Built (watched ticks within 1 unit of what's drawn 2,450 to 15 on the twelve tapes, none within 0.3 or under; one more attacker hidden, `214311` 4034) |
| 20 | Code run for the first time | Measured (`camera replay --times`): warm, the camera's tick stays under 2 ms at p99 even on one E-core; cold, a session's first battle has about 5 ticks past 16.7 ms on a P-core and about 28 on one E-core, the worst its first tick and an enemy start's plan searched at once (to 285 ms). The packages are ReadyToRun, ours, GodotSharp and the trimmed framework (the CLI's cold P-core ticks 1 to 3 so; composite's 0 to 2 cost the largest package and isn't used). | Exact | | Built (the hitch in the package inferred from the CLI's measure) |
| 10 | The original turns | Under Camera: Enhanced the original turns are drawn from the recording, run ahead and drawn one action after another, a tick drawn for a tick recorded, so the new camera films them as it films Start Early; every frame but its camera is the one stepped live would draw. Start off the player's drawn turn is the short pause, which the rules never see (the user, Dec 6); A in a walk skips only the drawing in every setting, the original's skip fixed (the user, Dec 6). The planner asking the composer for time is dropped (the user, Dec 6). | Pictures under that setting; Camera: Original untouched | | Built (the five scripted fights: every strike seen, 2 cuts while watching as under Start Early, 13 reversals against 9) |
| 9 | Deleting the old camera | The new camera Camera: Enhanced's with no switch, the turn's hold (`BattleCamera.Hold`) carrying what the old camera still drew, the old shot making, its tuning and its tests deleted (11,400 lines). | Exact under the stated departure (the battle camera's section 16: on the twelve tapes the eye up to 2.1 units apart on one long walk, one strike moved, cuts and reversals the same) | | Built (the last step byte for byte) |
| 27 | The other Start Early battles on the new camera | The five battles beside the scripted fights (the rats', the bandits' with their boss, the chaos casters', the skeleton archers' and the trolls') are held by what the scripted fights hold for the player (`Watched`: every result seen by the one sight test, never at rest, the caps between cuts, the eye above ground, the arrivals) and the watch's holds (`Seen`). What failed was the old camera's measure: the mover's own speeds read across the aim's pans and hand-overs, and the old sight test; one measure now, from the poses drawn. Two misses stay open by name: a cut a tick inside an outcome hold, and a lead over a running orbit read as an arrival past it (the battle camera's sections 14 and 16). | None (tests only) | | Built |
| 28 | The switches slice 9 left | The baselines and the exact savings are no longer switches: `SightGraded`, `TakeDistanceFromStruck`, `Float`, `PlannerMemoryWatched`, `TakeWalkFramings`, `FollowInRange`, `PlannerSightMemo` and `PlannerRefuseFirst` are gone, each a branch removed, and 32 `CameraTuning` values nothing read. `FollowDestination` and `FollowLensTurn` stay: they're amounts, and their 0 is trek's own camera, which runs the same code. `out/camera-restructure/d07/s28/handoff.md` lists the names. | Exact | | Built (the twelve tapes' plan traces, reports and logs byte for byte, the scripted fights' measures the same under both turn settings) |
| 29 | The docs folded | The design doc became the battle camera's system doc, [battle camera](systems/battle-camera.md), its section numbers kept, the user's rules and design verbatim, the rest checked against the code, the built slices' accounts folded into what the camera does and the known-wrong list brought to its current state; the explainer of the deleted camera dropped; [cameras](systems/cameras.md) keeps of the old camera's sections only what's still code (the turn's hold, the mover, the stick read against the camera shown, the composer's question). CLAUDE.md's table and the links follow. | Docs only | | Built |
| 30 | The two misses the five battles' test named | A cut's first frame is the new shot's, so a cut the chain plans lands the tick after an outcome hold it leaves, unless the strike it's for falls inside the hold (`CameraChain.CutAt`, from the take's `Holds` and the next one's `Strike`): the bandits' cut at 1763 lands at 1764, as Alaron is struck, and Rheda's hold is whole. Rule 9's arrival is counted only as far as the picture comes back (the lesser of the lead over the take and the step back after), so a lead over a running orbit that never steps back (12503, 1.22°) isn't past. On the twelve tapes, the five scripted fights both ways and the five battles nothing else moved but that cut; the measure stopped counting leads of 0.26° to 1.22° that never came back (none in the scripted fights under Start Early). The test now names no misses. | Pictures for the first; tests for the second | | Built |
| 31 | Start Early's nearer shot | `TakeDistance` raised from 30 so a strike isn't watched from the view a turn left 20 units off where a take on it is cheap (`203107` 2679); kept only if no target goes unseen, no cut is added and hidden attackers and reversals don't rise, else dropped. At 45 and 60 the live plan still kept the turn's leftover view at 2679 (20.6 units) and hidden attackers rose 4 to 6 on the eighteen tapes; `TakeDistance` stays 30. | Pictures, both settings | | Dropped |
| 32 | The original turns measured | `camera plan --chain` whole for a tape recorded under the original turns (its sequences ended at the turn's drawn start, not its recorded one), with rules 22 to 26's measures (`CameraMeasures`: lags, walks, waits) in its totals and a line each; the five scripted fights under that setting as tests of their own (`StartEarlyTests.OriginalTurns`), misses pinned and the measures held. | Exact (tools and tests) | | Built |
| 34 | The wait keeps its shot | Rule 26: drawn one after another, the lull is made only as a sequence's only moment, so the last take runs on (`RunOn`) through the wait to the turn. Brings in the fact the original turns' slices branch on, `BattleTimeline.OneAfterAnother` (from `!BattleComposer.Overlaps`). | Pictures under the original turns; Start Early exact | 32 | Built (waits moved 4 to 0 and closing over 18% 4 to 0 on the three tapes, `203538` 1877 and `205341` 10361 among them; on the fights moved 8 to 2, over 18% 5 to 2, at most 20%; Start Early byte for byte) |
| 36 | The opening looks to where reserves will stand | Rule 17 with no enemy on the field and reserves to come: the opening's band is centred on the bearing to their spawn points. | Pictures at such openings, both settings | | Built (`Battle.ReserveSpawns`, no draw; the seven openings of `205045` and `205341` went from 4° to 65° off where the reserves then stood to 12°, but `205045` 8043 and 8093 at 20° and 17°, a reserve coming in elsewhere than its slot's point; also `201451`'s two, 138° and 121° to 12°, and the rats' three, so the opening after the reserves come turns 4° not 134°; everything else exact) |
| 33 | An action watched from its start | Rules 22 and 23: a take due as its first action's drawing begins, left as its last hold ends, the camera waiting at the next action; the aim's summed eases on an early arrival mended. | Pictures under the original turns; Start Early exact | 34 | |
| 26 | A walk followed | Rules 24 and 25: a walk of 3 units or more a subject from its first step, ending in a blow or not, with trucks and close-ins as candidates for it; under 3 units nothing changes. | Pictures under the original turns; Start Early exact | 33 | Designed (was: waiting on the tapes) |
| 35 | The face for a potion | Rule 27: for a result with no line, candidates round to the struck's front made even first in a plan, and the face priced to buy the turn where there's time. | Pictures under the original turns; Start Early exact | 26 | |

Not slices, and the user's to ask for: the follow camera's numbers, a throw's aim and the area reticle's shot, the poses the watch takes over from the follow camera and the aim (held to collision, not to what's drawn, so the watch can start a few ticks against a rock), and an enemy's start, whose first plan is searched on the main thread under the fade (to 290 ms cold on a slow core) and could go to the worker ([the battle camera's list](systems/battle-camera.md#16-open-known-wrong-and-waiting-on-the-user)).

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
| **M5: Full playthrough parity** | Every region, every quest and the ending, checked against the quest atlas | Phase 4 | |

### Phase 4: Content parity

Mostly testing rather than engineering (XL).

- Walk every region against the emulator and log differences.
- Use the quest atlas as a checklist: every flag reachable (the playthrough bot sets them all, [below](#the-playthrough-bot)), every journal entry obtainable. Every flag that's used and can change has a name ([flags](systems/flags.md#labels), Nov 10, 2026): the 1,330 the map objects write were named from them and the places of their chunks (`ChunkPlaces.tsv`, which the user went over), and the other 899 were drafted from their scripts and restyled by the user's edits, the user's pass over the story flags under way. The 110 flags play never sets go unnamed: 49 something reads but nothing sets, and 61 whose setters the static pass shows can't run. Eleven journal entries are never obtainable in the original.
- Rules parity: shops, trainers, loot tables and camp encounters for each area.
- Decide which of the original's bugs to keep or fix, one at a time and with no toggle ([ADR 0018](adr/0018-the-port-fixes-bugs-and-sets-enhancements.md)), such as the `CheckPartyGoldU16` truncation and the crash when `TakeItem` runs on an item the party doesn't have. (The spell auras' turn cycle is settled: the original's by default, each character's as the `SpellAuras` setting.)

#### The playthrough bot

Done Nov 14, 2026. `hbht playthrough` plays the game headless from a start to a goal, the ending among them, and `cover` sets every flag reachable over a tree of saves: from a new game, 2,317 of the 2,353 targets in about 25 minutes, and the other 36 aren't the bot's (21 the static pass's overestimates, 15 1.0's own). How it's built, what it found and what could still be better are in [playthrough](systems/playthrough.md).

### Phase 5: Mod system and tools

The base game is a plugin, so the mod format is exercised all the time; Phase 5 exposes it and builds tooling on top.

| Task | Size | Status |
| --- | --- | --- |
| Plugin loader: load order, dependencies, field-level merge, conflict report | M | Done: `PluginSet`, `hbht conflicts`, `hbht schema` |
| Flag and ID allocation for mod namespaces | S | |
| Content out of code: the [hardcoded content](hardcoded-content.md) log, from records and fields (the protagonist read from the new game record, two code tables read rather than written as literals) to features that need designing (aspects and elements) | L | Skill checks done Nov 15, 2026 (ADR 0041): each skill's checks on its record, the step table on the progression record. Skill actions done Nov 15, 2026 (ADR 0042): the Healer's, the Troubadour's and crafting on the skill records. Hitting done Nov 17, 2026 (ADR 0043): the chances, critical rolls, damage, shield defence and protection on the combat record as terms and factors, Strength's tiers on its record. The AI done Nov 17, 2026 (ADR 0044): an AI record (`aidyn:ai/0`) of the style table, scores' weights, morale rows, leader, flight and arms, named by the combat record or an entity. Wanderers done Nov 18, 2026 (ADR 0045): a wanderers record (`aidyn:wanderers/0`) of noticing, sneaking, the chase and facing, which an npc or encounter may replace with its own, and each one's `hunts` |
| Asset overrides (glTF, PNG, OGG) and new assets | M | |
| Scripting: a Borg13 superset for dialogue and cut-scenes, plus sandboxed Lua event handlers on the 2.10 events (ADR 0008). Mods can't load .NET assemblies. | L | |
| **Editor.** Grow the editor into a Construction Set: record editing, dialogue graph editing, map object placement, and a quest atlas that includes mod content. It shows the HUD and the World tab too, which the runtime draws and the editor doesn't yet; its map object pages use doors, triggers and teleporters; its map shows wanderers; and how it shows a cut-scene on its map, past the reference points it already draws, is to be worked out with the user | XL | |
| Cheat codes, typed as Alaron's name in the Options' Rename: those that set a flag, give experience or gold or say something are the base plugin's triggers on `cheat.entered`, with 1.0's accepted and rejected sounds ([events](systems/events.md#cheats)); the toggles, the model swaps and `!version` need engine options first ([hardcoded content](hardcoded-content.md#cheats)) | S | Done Nov 15, 2026, but those four kinds |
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
