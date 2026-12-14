# 0046. The engine's numbers are read, not kept in runs of flags

Status: Accepted · Dec 11, 2026

## Context

1.0 has no way for content to read a number but a flag, so the engine writes its numbers into runs of plain flags as bits, lowest first, and derived flags read a run back as a number and compare it (`FlagNetwork.SetBits`, `0x8001fbd0`). Eight runs hold the calendar, the rain and the terrain (2299–2324), written every frame of trek, and nine the party's best in five stats and four skills (2325–2369). The importer carried the runs as they are, on `aidyn:stateflags/0`.

Content reads little of it. No script or map object reads a bit. 72 derived flags compare ten of the numbers, and only four of those have a reader that counts: night (5283), which some 130 map objects' gates and nine derived flags read, day (5284) among them, and three over the party's best Mechanic and Loremaster. Those three never turn on in 1.0: `Flags.SyncPartyStat` (`0x8001f9b0`) and `Flags.SyncPartySkill` (`0x8001fac8`) work the best out, but look its run up with a count of 0 (`0x8001fb0c`), so they never find it. Three letters to Shamsuk wait behind them, which no player of 1.0 has seen.

Runs of bits also lose what doesn't fit (28 terrains in four flags, a mod's terrain not at all), and a mod that wants to know the season has to know which flags hold it.

## Decision

- **A formula of the kind `Check`** compares what a condition op reads with its operand: `{ "kind": "Check", "operation": "Greater", "operand": 3, "check": { "op": "check.world", "value": "PartOfDay" } }`. It's the vocabulary scripts and triggers share ([scripts](../systems/scripts.md#the-ops)) rather than a list of names of its own.
- **Three new condition ops**, the port's, which scripts' nodes and triggers can use too: `check.world` with a `value` (`MoonPhase`, `PartOfDay`, `DayOfSeason`, `Season`, `DayOfWeek`, `Week`, `Precipitation`); `check.terrain`, 1 on that terrain, by record, so a mod's terrain counts; and `check.bestSkill`, the highest modified level among the living members, which is what 1.0's writer works out. `check.skill` isn't it: that's a check made, which rolls, costs Stamina and is remembered.
- **Only ops that read can be in a formula** (`OpUse.Formula`): those three and `check.bestStat`. Members, items and gold change in the middle of a script, where nothing marks the network out of date, so a formula over them could lag; a script asks for those itself.
- **The importer makes every formula over a whole run a check** of its number, the operation and operand as they were (`EngineFlags.Numbers`), and fails on one over part of a run, which 1.0 hasn't. The runs' 71 flags stay as plain flags with no label that nothing writes or reads, since a base flag's handle is its number. `aidyn:stateflags/0` keeps its two flags, the new journal entry's and the random skill checks'.
- **The network reads each number once as it comes up to date.** It's marked out of date where 1.0 wrote the numbers (time passing, a new terrain), and as trek takes up again after a menu, a battle or a cut-scene, where the party may have changed.
- **The flags over the party's best work**, the user's choice: the letters to Shamsuk are read by a party whose best Loremaster is above 4 (the Jester's) or 5 (the Emperor's and Fyrsil's).

## Consequences

- Night and day, and everything gated on them, are as before: every story checkpoint's calendar and rain numbers are what the port's clock and weather give, and its derived flags are reproduced.
- A check isn't cut to its run's bits. A best stat past 31 reads whole where five flags would have wrapped; nothing in the base game reads one.
- The letters are the first content the port shows that 1.0 can't. The secret way from EhudUnder M05 (a best Mechanic above 5) still never opens: it's also there only while 1083 is set, which nothing sets.
- A save made before keeps the runs' bits among its plain flags. Nothing reads them.
- The playthrough bot takes a check flag as either value, as it took the runs, and waits for the clock's and the weather's. It doesn't train for a skill's.
