# 0041. Skill checks are on the skill records: who makes a check, its total and its Stamina, by what the engine asks it for

Status: Rescinded · Dec 12, 2026 (accepted Nov 15, 2026) · One slice's record shape, an application of 0008 and 0051. [characters](../systems/characters.md#skill-checks) has it as it is now; this record isn't kept up to date, and nothing should cite it.

## Context

1.0 checks a skill in a dozen places, each its own function: a script's party check of each of the twelve skills (`Party::SkillCheck`), picking a lock, disarming a trap, the share of a herb source, the search for a secret door, brewing and armor, the battle's ambush roll, and the Healer's and Troubadour's actions. The port had each in code. They share one shape: someone in the party (the most skilled, the strongest who can pay, the best total, or the party together) makes a total of the skill's level and some attributes, each weighted, rolls a d100 against it, and the margin goes through a table of 21 steps (`gSkillCheck`), which a lock's, trap's, recipe's or door's level is compared with. Some cost Stamina, paid before the roll or on a pass.

The shape differs from use to use even for one skill: Mechanic's party check is (Mechanic × 5 + Intelligence + Dexterity) × 2 taken the wrong way round, its trap check Intelligence × 4 + Mechanic × 10 for Stamina, its armor check the first again the right way round for other Stamina. So a single check per skill can't carry them. A mod that wants a new skill to pick locks, or Intelligence to weigh more in a trap, had to change code.

The step table is used by more than skills: a strike's damage, a cast's margin and a resist roll go through it too.

## Decision

- **A skill record has `checks`**: one `SkillCheck` per use the engine asks for, named for it: `script` (what `check.skill` reads), `lock`, `trap`, `harvest`, `secretDoor`, `craft` and `ambush`. Everything a skill is checked for is on its record, so a modder reading Thief sees its script check and its locks together.
- **A check is fields, not a formula**: `who` makes it (`MostSkilled`, `Able`, `Best`, `Party` or `Chosen`), whether only the `living` count, the weights (`perLevel` for the skill's level, `stats` by stat ID, `plus`), `summed` (the party's levels summed rather than its best), `inverted` (the roll's less the total, which never fails: 1.0's way for most skills' script checks), `needsSkill`, `forgotten` (a script object doesn't remember it), `stamina` (`flat` less the level × `perLevel`, at least `least`, `paid` `OnPass` or `First`) and a `secondRoll`. The total is 16 bits and the party's best and summed values bytes, as 1.0's are. Sums 1.0 writes as products (Mechanic's × 2) are written expanded, the same in whole numbers.
- **The engine asks the first skill, in slot order, with a use**, and a recipe's craft check is its own skill's. Moving a use to another skill is a patch on both. Validation refuses Stamina and summed levels on a check the party makes together.
- **What a use does with the step stays the engine's**: a lock compares the picker's level, counted to 10, with its own; a trap, door or recipe its level with the step; the harvest scales its source by the total; the ambush's step moves the spawns. The camp ambush reads only a level, so the camping record names its `skill` beside its other numbers.
- **The step table is the progression record's `steps`**, read from the ROM's code segment as a `CodeTable` rather than written as literals. Every margin in the core goes through it.
- **The Healer's and the Troubadour's actions are left for a skill-action feature**: their rows in the pause menu and the battle, icons, targets and effects. Its checks will be `SkillCheck`s, `Chosen` with Stamina paid `First` for the herb heal and the restore.

## Consequences

- The base plugin reproduces 1.0's numbers exactly, its oddities with them: Diplomat's second roll, Merchant's best Intelligence from anyone, Ranger's 80 that leaves every script check at step 1, Troubadour's level + Dexterity × 3 and its forgotten checks, Warrior's Stamina term and Stealth's lack of one. A real-data test holds the records to the port's code from before.
- A mod can reweigh any check, give a use to another skill, add Stamina, or shorten the step table. A mod's own skill can carry checks but isn't checked: characters hold the original's 24 skill slots (0032), so the engine finds only the original's skills and weapon skills.
- New uses (bartering, appraisal, sneaking) can join `checks` as their rows come out of the code.
