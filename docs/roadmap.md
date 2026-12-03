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
- **Camera: Enhanced, made whole:** trek's, the battle's and Start Early's director's cameras grew a fix at a time. [The camera recordings](systems/cameras.md#the-camera-recordings) collect play in bulk: `--record` tapes play, writes the camera log and keeps the player's notes and marks, and `hbht camera replay` plays a tape again headless, to the bit or, with `--same-path`, under the camera as it is now. The user played 19 of the task list's runs (14 of trek, 5 fights under Start Early; the list is in the gitignored `out/scenarios`), and both cameras were reworked from the notes read against the logs (Nov 20, 2026): trek's, played again the next day (15 more recordings), now [answers the stick's angle by one curve](systems/cameras.md#the-follows-curve) (the leash and the pan of the first round taken out, the boom lowered going down), and after a third play that the user found much better, frames him and [a point along where he's going](systems/cameras.md#the-reach) (the user's design), [comes to rest in one motion](systems/cameras.md#coming-to-rest) and lets its arm out sooner; after a fourth play (twelve recordings, the best reviews yet) its pan has a dead zone, each channel eases in and out, the boom eases into its arrival, and round a hill that hides where he's going it comes round to [see past](systems/cameras.md#the-fourth-round); after a fifth ("pretty much there") [a turn lands](systems/cameras.md#the-landing) rather than stopping dead, and the user calls trek's done; and the battle's keeps [a shot that serves](systems/cameras.md#the-enhanced-battle-camera-camera-enhanced) before it takes a new one. Next: the battle's camera, which the user turns to now: after their wolves' fight (Nov 22) Start Early's director, while the player only watches, features what happens next stop by stop, flies between them with a gentle rise and drifts slowly, and the composer spaces results across the field for the flight ([the watch](systems/cameras.md#the-watch)), for the user to play; then what each section's Left lists, the user's to choose among (trek's curve's and reach's numbers, the bend's lean at a wall he's going to, the swing through a pinch and a room's own camera for small rooms, bunk beds and winding stairs; the battle's target changes inside the frame and the rest of standing still); fights under Camera: Enhanced with Original turns recorded; a fight under Start Early recorded by the runtime and replayed (what its wall-clock budgets came to is on the tape now, and the headless host's recordings replay to the bit); and one record per tick in which each camera explains itself. Next for the battle's camera is [the restructure](systems/cameras.md#the-battle-cameras-restructure-one-subject-one-shot-one-mover): one subject, one shot kept while it serves, one mover, in nine steps. Steps 0 to 5 are in (Nov 28, 2026, from the user's five fights of that day): the mover's one budget, the melee aim's one rule, one mode and one judge, the drift re-based, the incumbent asked first, a stop's subject gathered ahead. The old mechanisms behind them aren't deleted yet, so the code is larger for now. The restructure stops there. The user has since set out their ranked rules for the battle's camera and a design for a new one, built beside the present camera: goal shots chosen from scored candidates and chained through everything scheduled till the player's next turn, trek's camera with a nudge for a party member's turn, and targeting as a menu. [The design and plan](battle-camera-design.md) has it in slices: 1 to 8d are built behind `--battle-camera enhanced,Planner=1` (Dec 1), the old camera still the default, and the user calls it basically done, with a full run-through of the ten scenarios to come. An audit of its code on Dec 3 set out what's left as slices 11 to 20, [listed below](#the-battle-cameras-slices) with 9 and 10. [The handoff](battle-camera-handoff.md) has the tapes, the traps and how to work on it, and [the explainer](battle-camera-explained.md) what the old camera does.
- **2.10:** every event the hardcoded content named is fired, and what follows a battle's end, camping and a cheat code is the base plugin's triggers ([events](systems/events.md)). The editor has no view of the triggers of its own, and the quest atlas doesn't show what they read and set.

### The battle camera's slices

What's left of the new battle camera ([the design](battle-camera-design.md), whose section 14 has slices 1 to 8d as built), in the order to take them. Each is one job for one run: it ends with the fast suite passing, the game, the editor and the CLI building, the design doc corrected and a commit. The figures are the audit's of Dec 3, over the eight tapes of Nov 30 and Dec 1 ([the handoff](battle-camera-handoff.md#the-audit-of-dec-3) has them whole). **Exact** means no picture changes and the tapes prove it (the same chain at every plan, every replay to the bit). **Pictures** means the camera's choices move: the slice lists each strike, cut and reversal that changes, and the user plays it before the next is judged.

| # | Slice | Why | Done when | Kind | Status |
| --- | --- | --- | --- | --- | --- |
| 11 | **The plan searched on a worker thread.** `PlannerThread`: 0 as now, 1 the search on a worker with the main thread finishing the plan on the tick it lands, 2 the same path run at once on the main thread, for tests and replays. The worker reads bodies' places frozen as the plan begins and an arena of its own. Horizons and costs as they are. | A plan is metered out at 4,500 counted units a tick so every run plans alike, which only tests and replays need. It makes a one-moment plan take 13 to 27 ticks, caps plans over three moments (10 of 13), and on one E-core costs 16 to 29 ms a planning tick at the 99th percentile | Mode 0 to the bit on the eight tapes; modes 1 and 2 hold the scripted fights' guarantees with no strike unseen; the main thread's tick measured on a P-core and on two E-cores; the worker's sharing audited | Pictures, under 1 and 2 only | Built Dec 3, off by default ([design, section 10](battle-camera-design.md)). At 0 every plan and tick is as before on the eight tapes. Under 2, ticks at rest while watching fall from 3,354 to 1,002 and no plan is hurried; no strike unseen under either. Under 1 the driver's tick on two E-cores costs 0.5 to 0.6 ms at the 99th percentile where pumped it costs 3.1 to 3.7. Left: a 1.3° step on one tape under 1 (`182209`'s 5630) untraced, one core alone unmeasured, and a tape recorded under 1 doesn't replay to what was seen until 12 |
| 12 | **A threaded run replays.** The tape records each plan's landing tick and the work it had when it was hurried; a replay searches at once and lands each plan on its taped tick. | Under the worker a plan lands when the machine gets to it, so a tape of the user's play would replay to another camera than they saw | A tape recorded in the runtime under `PlannerThread=1` replays to the bit, headless; `--same-path` under a changed camera still walks the tape's path | Exact | Being built (Dec 3), with 11's two leftovers: the step at `182209`'s 5630 traced, and one core alone measured |
| 13 | **The rail: a plan over the whole sequence.** The horizons re-sized for the worker: a sequence's first plan covers what the timeline holds, up to `PlannerHorizon`, in place of one moment (`PlannerFirstHorizon`), a replan behind kept takes likewise, and the leftover view isn't kept (`PlannerLeftoverAim`, built and off, waiting on this). | 277 of 336 plans cover one moment and 298 of 351 takes were chosen alone, so the take before a strike is fixed before the strike is known. That's the attacker hidden at `200839`'s 11511, which the dry chain, planning a sequence whole, shows; of the 9 attackers hidden in 237 strikes the dry chain shows some and not others (the handoff lists them) | The hidden attackers and reversals of the handoff's list counted again beside the dry chain's, each change listed; a first plan's landing measured on two E-cores | Pictures | After 12; then the user's tapes |
| 14 | **A cut to a wider shot.** The chain prices a cut by what it lands on: a wider shot that holds what the camera was showing costs less than a like angle, and a cut never lands on what reads as rule 17's opening, a party member in the middle at the opening's distance. Rule 12's term follows. | The user's answer of Dec 3 on rule 7. Every cut costs the same 400 today (`ChainCut`), so the planner travels late and leaves an attacker hidden where a wider cut would have shown it | Cuts while watching listed, each wider than what it left; the hidden attackers counted again; rule 12's wording settled with the user | Pictures | After the user's tapes on 13 |
| 15 | **One net for a strike unseen.** The cut to a wider take that sees the strike, in place of the four layers: the plan's own path repairs, the driver's repair from the mover, its hurried finish and its cut to the cheapest candidate that sees. | The layers fired twice in 339 plans, with no repair's cut, no take turned back and no plan without a path; each is a patch for a plan that came late, which 11 and 13 answer | Every strike seen on the tapes and in the scripted fights with the one net; `CameraDriver.Check` a fraction of its 100 lines | Pictures, rarely | After 14 |
| 16 | **The metering taken out.** With the worker the default, mode 2 is what tests and old replays run and mode 0 goes: the budget, the four unit prices, `PlannerHurryMost`, `PlannerMomentWork`, the pump's `within`, the driver's work counters, and the measuring statics. Hurry is one flag: a plan not done when it's due finds its path among what it has judged. The honest-units branch (`worktree-agent-ae0f97d7f59c25b6a`) is dropped unmerged. | About twenty tuning values and the four ideas of hurry exist only to spread the search over ticks | The pinned counts re-derived once under mode 2 with the reason beside each; tapes recorded before 12 no longer replay to the bit, which the user's new tapes replace | Exact under mode 2 | After the user prefers the worker |
| 17 | **One search.** The forward lazy search (`CameraChain.Plan(thin: false)`, about 200 lines) and `CameraTakes.Choose` go; the CLI's dry chain is the planner with no cap. | Three searches, two of them reached only by the CLI and tests | `camera plan --chain` prints the same chains from the one search, or the differences are listed and explained | Exact for the driver | Any time after 11 |
| 18 | **The driver in parts.** A `PlanReason` enum where strings drive behaviour; the ten measuring and test lists in a log filled only when asked; `Draw` and `Check` no longer rewriting the plan in place; the file split into drawing and bridging, scheduling, and the opening; `CameraChain` split into cost, candidates and search. | `CameraDriver.cs` does seven jobs in 1,155 lines, and several of its lists grow without bound over a battle | The same chain at every plan and every replay to the bit, a commit a part | Exact | After 16, which removes much of it |
| 19 | **Fewer candidates, measured.** What a group makes, cut to what earns its place: the second distance of every pose, the random poses (8 of 351 takes), the twelve even yaws against eight. Each cut tried alone on the tapes. | A group makes 918 takes from 153 base poses and judges 473 with sight; the take chosen begins on the pose the camera already had 64% of the time. Not before 13: a plan over a sequence may use the grid more | Making and sight work halved with no strike's picture worse, each strike that moves listed | Pictures | After 13 is played |
| 20 | **Code run for the first time.** A short plan made while a battle loads, or ReadyToRun for the core. | In a session's first battle, 57 ticks pass 16.7 ms, each the first run of some path | Only if the user still feels a hitch early in a first battle | Exact | Waits on the user |
| 9 | **Deleting the old camera.** `Planner=1` the default under Start Early and the switch removed; `EnhancedCamera`'s shot making, `BattleDirector`'s and their tuning deleted (about 7,000 lines and half of `CameraTuning`'s 377 values); the baselines kept for comparison go (`SightGraded`, `TakeDistanceFromStruck`, `Float`, `PlannerMemoryWatched`, `TakeWalkFramings`, the follow camera's three), and the exact savings stop being switches (`PlannerSightMemo`, `PlannerRefuseFirst`). The tests divide as the design's section 13 says. The design, the explainer and the handoff fold into [cameras](systems/cameras.md). | Two cameras live side by side | On the user's word that they prefer the new one | Exact under `Planner=1` | Waits on the user |
| 10 | **Later: the planner and the schedule; the original turns.** The planner asking the composer to delay a result it can't reach; the new camera under Original turns. | | | Pictures | Later |

Not slices, and the user's to ask for: the side-on follow's strength, the follow camera's numbers, a throw's aim and the area reticle's shot, which [the handoff](battle-camera-handoff.md#waiting-on-the-user) lists. A one-moment plan judged best first (the audit's second option) is left out: with 11 a plan's search costs the main thread nothing, and with 13 few plans cover one moment. It comes back only if a slow machine's worker lands plans too late.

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
