# 0051. How content comes out of the code, and how a record is shaped

Status: Accepted · Dec 12, 2026

## Context

[0001](0001-importer-owns-the-rom.md) says the content the original hardcodes becomes records, and [0008](0008-content-logic-layers.md) says which layer each piece goes in. Neither says how a record should be shaped, or what a slice of that work owes.

The data format overhaul of November 2026 (one item type, one entity type, enums as records, typed script ops, chunks as records) and Phase 5's first slices (skill checks and actions, hitting, the AI, the wanderers, a battle's numbers, aspects) each made the same few choices again, and each wrote them down as an ADR of its own beside its record's whole shape. This record states the choices once. The shapes are in the system docs.

## Decision

### Record types

- **One type for what a modder would call one kind of thing.** Weapons, armor and potions are items with a `kind`; everyone who stands, talks or fights is an entity. What only some of a type have is an optional group on it (an item's `weapon`, an entity's `sheet`), refused where it doesn't belong.
- **A fact about one record is a field on that record**, not an entry in a list on a singleton. A list is replaced whole when patched ([0005](0005-plugin-format.md)), so two mods that each add to one conflict; two mods that each set a field on their own records don't.
- **A closed list the original numbers becomes records**, keyed by the original's numbers, where a mod could want another: schools, elements, weapon skills, animation requests, aspects. What a record holds per stat, skill or element is a map keyed by record ID.
- **The code names no base record where a record can name it.** A rule that goes by a stat or a skill is told which by its record (the combat record's `turnsBy`, the AI's `leader`), and nothing in the code names an entity ([0049](0049-the-player-is-the-partys-leader.md)). Where the engine itself must ask for one (the idle request, the hit points' stats, the Wizard that gates spells), [hardcoded content](../hardcoded-content.md) lists it. What a character holds per stat or skill is keyed by record too, so a mod's own play as the original's do ([characters](../systems/characters.md#a-mods-own-stats-and-skills)).
- **Rules for the whole game are a singleton record** (`aidyn:combat/0`, `aidyn:magic/0`). Where one creature or place could want rules of its own, they're a type of their own instead, whose `/0` is 1.0's, and the entity or map object may name another (`aidyn:ai/0`, `aidyn:wanderers/0`). A mod changes everyone's by patching `/0`, field by field.

### Formulas

- **A formula is fields in a closed vocabulary, not an expression language.** A hit chance is terms summed, then factors applied in the record's order; a skill check is who makes it, its weights and its Stamina; a spell is a list of effects. The original's results depend on its integer widths, its truncations and the order of its float operations, and a vocabulary can fix each of those where an expression couldn't. Validation can also refuse what the core can't evaluate, and the AI and the editor can read what a record does.
- **The vocabulary carries the original's oddities as data**: a check taken the wrong way round is `inverted`, a shield that leaves a level behind has `leaves`. The core has no special case for a base record.
- **One vocabulary wherever the same thing is said.** Effects are shared by spells, potions, enchantments and skill actions ([0020](0020-one-effect-vocabulary.md)); ops by scripts, triggers and derived flags' checks. A slice extends a vocabulary that exists before it coins one.
- **What the vocabulary can't say is Lua's** (0008's layer 4), not a wider vocabulary.

### What stays the engine's

- **Behaviour stays code, named, and picked by data** (0008's layer 3): the AI's styles, the two crafting manners, an ambush's line of sight, the order an action is carried out in. So does the engine's room: 12 enemies in a list, four in the party. A record's numbers stay within it.
- The system's doc says what stays, so a modder knows where JSON ends.

### What a slice owes

- **The base plugin plays as before**, its draws, truncations and rounding with it. A real-data test holds the records to the code they replace, which the test keeps a copy of. A change to behaviour, such as a bug the user chose to fix ([0018](0018-the-port-fixes-bugs-and-sets-enhancements.md)), is made on purpose and said in the doc.
- **A table in the ROM is read from the ROM**, per version, not written as literals ([code tables](../formats/code-tables.md)). What 1.0 has only as immediates in its code is a fact in the importer, with its address.
- **`PluginSet.Validate` refuses what the core can't play**, so a mod's mistake is a load problem with the plugin's name on it, not a crash or a record that silently does nothing.
- **A changed shape bumps the importer's version**, so the game imports again. A changed record type or key needs a step in the save format too ([0037](0037-save-format-2.md)).
- **It's written in the system's doc**: the record's shape, what validation refuses and what stays code. Its entry leaves [hardcoded content](../hardcoded-content.md), which lists only what's still in code. A slice writes an ADR only if it decides something that binds other systems.

## Consequences

- A modder who has read one record can guess at the next: where a fact about a thing is, how a formula is written, what `/0` means.
- A mod can't write arbitrary arithmetic in JSON. That's Lua's, once it exists.
- The ADRs that held one slice's shape each are rescinded, and the [index](README.md) says which doc has each.
