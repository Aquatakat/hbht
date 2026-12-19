# 0046. The engine's numbers are read, not kept in runs of flags

Status: Accepted · Dec 11, 2026

## Context

1.0 has no way for content to read a number but a flag, so the engine writes its numbers (the calendar, the rain, the terrain, the party's best in some stats and skills) into runs of plain flags as bits, and derived flags read a run back as a number and compare it (`FlagNetwork.SetBits`, `0x8001fbd0`). Runs of bits lose what doesn't fit (a mod's terrain not at all), a mod that wants to know the season has to know which flags hold it, and 1.0's writers of the party's best never find their run, so what waits behind them never shows. [flags](../systems/flags.md#the-engines-numbers) has the runs and their readers.

## Decision

- **A formula of the kind `Check`** compares what a condition op reads with its operand: `{ "kind": "Check", "operation": "Greater", "operand": 3, "check": { "op": "check.world", "value": "PartOfDay" } }`. It's the vocabulary scripts and triggers share ([scripts](../systems/scripts.md#the-ops)) rather than a list of names of its own.
- **Three new condition ops**, the port's, which scripts' nodes and triggers can use too: `check.world` with a `value` (`MoonPhase`, `PartOfDay`, `DayOfSeason`, `Season`, `DayOfWeek`, `Week`, `Precipitation`); `check.terrain`, 1 on that terrain, by record, so a mod's terrain counts; and `check.bestSkill`, the highest modified level among the living members, which is what 1.0's writer works out. `check.skill` isn't it: that's a check made, which rolls, costs Stamina and is remembered.
- **Only ops that read can be in a formula** (`OpUse.Formula`): those three and `check.bestStat`. Members, items and gold change in the middle of a script, where nothing marks the network out of date, so a formula over them could lag; a script asks for those itself.
- **The importer makes every formula over a whole run a check** of its number, the operation and operand as they were (`EngineNumbers`), and fails on one over part of a run, which 1.0 hasn't. The runs' 71 flags have no records, as nothing writes or reads them: a mod that names one is refused and told the op to use, an old save's bits of them are dropped as it loads, and a save written for the original gets them worked out afresh ([flags](../systems/flags.md#the-engines-numbers)). `aidyn:stateflags/0` keeps its two flags, the new journal entry's and the random skill checks'.
- **The network reads each number once as it comes up to date.** It's marked out of date where 1.0 wrote the numbers (time passing, a new terrain), and as trek takes up again after a menu, a battle or a cut-scene, where the party may have changed.
- **The flags over the party's best work**, the user's choice: the letters to Shamsuk are read by a party whose best Loremaster is above 4 (the Jester's) or 5 (the Emperor's and Fyrsil's).

## Consequences

- Night and day, and everything gated on them, are as before: every story checkpoint's derived flags are reproduced.
- A check isn't cut to its run's bits.
- The letters to Shamsuk are the first content the port shows that 1.0 can't ([flags](../systems/flags.md#the-engines-numbers)).
