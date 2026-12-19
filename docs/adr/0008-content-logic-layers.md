# 0008. Content logic: records, triggers, features, scripts

Status: Accepted · Sep 27, 2026 · Revised Dec 18, 2026

## Context

[0001](0001-importer-owns-the-rom.md) says content that the original hardcodes has to become records. Some of it is behaviour, though, not just values. The mod system needs an answer for logic that no table can express.

The original's code has about 310 references to named event flags (the file names here are the decomp's). They fall into three groups:

1. **Tables written as code: the large majority.** Examples:
   - `WorldMap.cpp` (180 references): map piece flag, image and position.
   - `PartyInventory.cpp` (49): which key items and maps set which "has" flags.
   - `bossflag.cpp`: boss entity to "killed" flag.
   - `party.cpp`: party join, leave and death flags.
   - The cinematic flag lists and the Theatre menu.
   - `dialogmode.cpp`: dialogue script to encounter.
   - `ZoneEngine.cpp`: the lit-lighthouse scene swap.
2. **Engine reactions keyed to a flag.** The first-spell and first-potion prompts, the new-journal-entry popup, and camp dialogue checks. Each follows the pattern *when an engine event happens, if a condition holds, do something*.
3. **Bespoke logic: about half a dozen behaviours.**
   - The Goblin Ambush is the largest. Across four combat files, Alaron keels over after two hits, damage prints as 1, and the victory text is suppressed. Afterwards the party is healed, a flag is set, and Alaron is moved to the bed in Oriana's hut.
   - The others are Brenna's Ranger check in Gwernia, the Lugash fight, shadow merge, Sholeh's death, and Alaron's True Name.

Mods will need logic of the third kind too. That's what games usually embed Lua for.

## Decision

Content logic uses four layers. Each piece of logic goes in the **first layer that can express it**.

1. **Records.** Everything table-shaped. The importer writes these from what it reads in the ROM, its code segment's tables among them, and from facts settled in 1.0's code. [0051](0051-how-content-comes-out-of-the-code.md) says how a record is shaped.
2. **Triggers.** Declarative rules of the form *on event, if condition, do effects*:
   - The core publishes named events, such as `battle.ended`, `item.gained`, `spell.trained`, `journal.added` and `camp.started`.
   - Conditions and effects are the scripts' typed ops, one vocabulary for both ([scripts](../systems/scripts.md), [events](../systems/events.md)). Conditions check a flag, item, party member, skill or gold. Effects set a flag, add an item, show a prompt, start a script, or teleport.
   - Triggers are records, so plugins add and patch them like anything else.
3. **Parameterised engine features.** When bespoke code hides a reusable idea, it becomes a C# feature configured by data. For example, `battleRules.flee` on what starts a battle has the last word on whether the party can flee it, as 1.0 does for three fights by their flags, and as any boss of a mod's can.
4. **Lua**, for what is truly one-off: a handler, a function in a plugin's `lua/` folder that a trigger or a script node calls ([lua](../systems/lua.md)).

### No private back door

The base game gets no hooks that mods don't. Every event, trigger effect, feature field and script function that the base game uses is part of the public mod surface. If base content needs a new hook, the hook is added to that public surface. This is the same principle as the base game being a plugin.

### What Lua is held to

Lua runs **inside the headless core** ([0003](0003-headless-rules-core.md)), so it has to keep it deterministic and saveable:

- **Sandboxed.** A handler can't touch files, the network, the clock, the OS or .NET reflection. Randomness comes only from the core's streams ([0006](0006-tick-model-and-rng.md)).
- **Handlers run to completion.** A handler is a function that a trigger or a script node calls, on an event by a trigger on it. It can't wait. Anything that has to wait, such as a cut-scene, an actor walk or a conversation, starts a script (a Borg13), whose state saves cleanly. Lua coroutines can't be serialised, and the host offers none.
- **State lives in declared records.** A handler keeps nothing past its call: persistent state lives only in flags and the game's other records, declared with IDs ([0004](0004-record-ids.md)), which save with the game. The op that calls a handler declares the IDs it reads and writes, so the quest atlas sees what it touches without guessing from its source, and touching one it didn't declare stops it.
- **Through the ops, all or nothing.** A handler changes the game only through the ops a trigger runs, under the same rules for where each may run, and what it asks for is carried out as it returns. One that fails changes nothing.
- **Budgeted.** Each handler gets an instruction budget. Going over the budget aborts the handler and reports the plugin, rather than freezing the game.

### Language and runtime

- **Lua**, because it's the established language for game modding (OpenMW made the same choice) and it's small and easy to sandbox.
- It runs on a **pure-.NET interpreter**, so there are no native libraries to ship for each platform: [Lua-CSharp](https://github.com/nuskey8/Lua-CSharp) (MIT, Lua 5.2), chosen Dec 17, 2026. Its instruction hook keeps counting wherever control goes back into Lua (a `pcall` handler, a sort comparator, a `gsub` callback, a metamethod, a call back from C#), and an abort can't be caught by the script and leaves the state usable. Its `pairs` order and number formatting don't depend on the process or the system language, and its instances share nothing, so the bot's threads can each run one. MoonSharp, the long-standing alternative, fails all of these. The gaps the host has to close itself, such as pattern matching that the budget can't interrupt, are in the host's doc ([lua](../systems/lua.md)).
- **Mods can't load .NET assemblies.** Modern .NET can't sandbox them, so a mod could do anything on the player's machine.

## Consequences

- Most of the hardcoded content becomes records and triggers. [hardcoded content](../hardcoded-content.md) is the log of what's still in code, with the layer each piece belongs in.
- The core's events and the triggers on them came with the flag engine and the script VM, because the base game needs them. Lua hooks into the same events through them: a trigger's `lua` op is how a handler hangs on an event, so Lua has no registry of handlers of its own, and the base game's hooks and a mod's are the same.
- Layer 3's features, and the ops the base game's one-offs are carried by, give mods what the original had only as one-offs, such as a spared loss and a tutorial fight.
- A handler can't express long-running behaviour, so some mod ideas need a script (a Borg13) plus a handler. That's the price of saves working anywhere a handler could have run.
- A one-off goes in the first layer that can say it, and what it asks of the engine is ops that any trigger or mod's handler can use. The Goblin Ambush's heal, quiet win and spared loss were the first to move out of `battleRules` (Dec 17, 2026): they're the base plugin's triggers on its battle's events, over the battle's ops ([events](../systems/events.md#the-base-plugins)). Its keel-over followed: two triggers on the event before a blow lands, counting by the battle's own count of a combatant's hits rather than state a handler would have to keep. 1.0 keys each by that one battle's flag, so as fields of `battleRules` they were a feature every modder read for one fight, where `flee` stays a field: it's the rule the bosses carry on their entities too, and a mod's boss would. The Shadow's rule, the last, split along the same line: what the battle reads in its per-turn, per-path and per-tick queries (its aura's slowing, its body touching Alaron's) became features of its entity (layer 3), which fire nothing or one event as they act; what happens at a moment and hangs on the Horn of Kynon became triggers over general ops on new battle events, with the Horn a `check.item` condition. What merging with it gives Alaron is the base game's one Lua handler: it raises each skill and spell by the difference between two sheets, which a trigger can't say. As a record it was one boss's mechanic under a general name, so what's general instead is what it's made of, a battle's ending and a character's reads and raises. Lua is for what triggers can't say. Text from the ROM handed to a port-written handler through its op's `args` is a sign the logic is in the wrong layer.
