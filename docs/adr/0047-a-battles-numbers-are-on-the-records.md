# 0047. A battle's numbers are on the records: rounds, fields, enemy counts, rewards and learning by use

Status: Rescinded · Dec 12, 2026 (accepted Dec 11, 2026) · One slice's record shape, an application of 0008 and 0051. [combat](../systems/combat.md#a-turn) has it as it is now; this record isn't kept up to date, and nothing should cite it.

## Context

Hitting (ADR 0043) and the AI (ADR 0044) left the battle's plainer numbers in code: the turns a round and the field by Dexterity, the reach, how many enemies come, who a win pays, and the chance a skill or spell rises as it's used. 1.0 has them as immediates, but for three tables: the field's 14 bytes (`0x800E0C20`), the 4 floats a low party's enemies are trimmed by (`0x800CD470`) and the float a spell's improvement is multiplied by (`0x800D29F0`).

Learning by use is three functions in 1.0 (`Combatant.GainSkillExperience`, `GainSmallExperience`, `ResolveCastRoll`) with one shape: (so many − the level)² points under a level, else a fixed few, half of them for a failure, and a d100 at or under a tenth of them.

## Decision

- **What a stat gives is on the stat's record; the combat record names the stat.** Dexterity's record has `turns`, bands of `from`, `turns` and an `alternate` for every other round, and `field`, the thresholds its radius counts. The combat record's `round.turnsBy` and `field.by` name the stat a battle goes by, as a hitting term names the stat whose `tiers` it reads. Turns read the stat's base and the field its modified value, as 1.0's do.
- **The combat record has the rest**: `round` (the stats `acting` needs some of, and the `clockTicks` a turn takes), `field` (its `most`, what it's `held` to while engaged, performing or near the Shadow, the `reach`, and `shootBeyond`, the cells a bow needs), `enemies` (`most`, `onField`, and `trim`, a share for each equal part of the enemies' level), `rewards` and `improvement`.
- **One record, `UseImprovement`, is all three chances to learn** (`pivot`, `below`, `above`, `failed`, `share`), each where its owner is: a weapon skill's on the combat record, a spell's on the magic record, in place of the share alone `improvement` was, and a performance's on its `performance` effect, so that a mod's own performance may teach at its own rate or, with none, not at all.
- **`rewards` says what 1.0's code assumes**: `shared` (false: every living member gains the whole pool) and `paysWhenFled` (true: the fled pay as the killed). A loot table may name its own `reagents`, picked from evenly; with none, as 1.0's all are, they're the inventory record's three.
- **12 enemies in a list and 4 on the field stay the engine's room**, as the battle's screen and the arenas' spawns have places for no more. The record's counts are within them.
- **`PluginSet.Validate` refuses** a stat no character holds or one without the table it's named for, a field held past its most, counts there's no room for, a trim outside 0 to 1, bands or thresholds out of order, numbers below 0, and a loot table whose reagents are none.

## Consequences

- The base plugin plays as before, its draws with it. A round's groups are drawn for as many turns as the bands give, so a mod's may go past 1.0's three.
- The magic record's `improvement` changes shape, so a mod that patched it is refused by validation until it names the field it means (`improvement.share`).
- The two new tables are read from the ROM per version (`CodeTable.DexterityFields`, `LevelTrim`), so the importer is 91 and the game needs importing again.
- Still in code: the aspects and elements, where a battle comes from deciding whether it can be fled, the spawns, and the rest of [the log](../hardcoded-content.md#combat).
