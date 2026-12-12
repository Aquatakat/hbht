# 0020. One effect vocabulary for spells, potions and enchantments

Status: Accepted · Oct 18, 2026 · Revised Dec 12, 2026

## Context

[0008](0008-content-logic-layers.md) puts content logic in the first layer that can express it: records, triggers, parameterised engine features, then Lua. Spells are the largest body of logic left that the original keys by number. Its code switches on a spell's **kind**, the spell's position in the spell table (`SpellList`, `0x800E2B40`), in a dozen places: adding an effect (`Entity.AddEffect`, `0x800702F0`), undoing it (`0x800707EC`), a round's ageing (`0x80070A3C`), `ApplySpellEffect` (`0x800646E0`), the lists of dispels, charms and immobilisers, the targets each charm may take, the resistances that meet each damage spell, and the AI's value of each (`EnemyAI.SpellValue`, `0x80057498`). Potions have a switch of their own (`DrinkPotion`, `0x80064C84`), and gear reuses the spell kinds: armor's and gear's enchantments put a spell's effect on while worn, and a weapon's casts its spell on every hit. [magic](../systems/magic.md) has the whole sort.

Sorted by what the code does, the 59 spells fall into about twenty behaviours. Most are shared: ten stat spells differ only in the stat and the sign, three shields, four wards, four dispels, three immobilisers, four charms and seven damage spells. The rest have one user each: Banishing, Cheat Death, Mirror, Wraith Touch, Tap Stamina, Wind's ally face, Teleportation, Escape, Sense Aura, the moon and sun phases, and the Darkness and Light pair.

A mod should be able to make a spell, a potion or a magic sword out of the same parts the base game uses, and the AI has to judge a modded spell as it does one of the original's.

## Decision

### Records list effects, and the core implements each effect type

The way the Elder Scrolls games do it:

- A **spell** record lists its **effects**. Each effect has a **type** that the core implements in C#, configured by parameters.
- A **potion** (an item record of kind Potion) lists effects the same way, with a fixed level.
- **Gear** names a spell and a level, in the three ways Morrowind has:
  - **cast when used**: the item's spell, with charges;
  - **constant effect**: armor's and gear's enchantment, on while worn, and permanent;
  - **cast when strikes**: a weapon's enchantment, cast on the target of each hit.

There is one vocabulary of effect types for all three. It's public mod surface, with no private back door (0008). An effect is an object with a `type` in the record's `effects`, a polymorphic list like a chunk's map objects. Skill actions use the same list.

### Every carrier lands its effects through one function

A spell's cast, a potion drunk in trek or a battle, a flask's landing and a skill's action all hand their effects to `EffectLanding.Land`. So any carrier can hold any type, and it does there what it does for the base game's carriers. A type handled only by whoever carried it in the base game is a bug: a plugin's spell that heals, or a potion that dispels, would load and do nothing. What stays with each carrier is what isn't an effect: a spell's chance, cost and resist roll, drinking's refusals and its turn, a flask's throw.

### What isn't an effect is the carrier's record's, or the magic record's

- A spell's targets, range, filter, duration, school and aspect are the spell's. A potion says how it's used (`use`: drunk in trek, drunk in a battle, thrown), since no closed list of potions is in the core.
- The chance, the resist roll, the cost and the reagents are combat's rules. Their numbers are one record, `aidyn:magic/0`.
- The AI judges a spell by its record's `appeal` and by conditions its effect types supply, so it judges a mod's spell as it does one of the original's.

[magic](../systems/magic.md#the-effect-vocabulary) lists the types, their parameters and all of the above as the code has it.

### Lua

`lua` is a reserved effect type: a plugin that names it loads with a problem reported, and the effect does nothing until Phase 5 builds the script layer. Then it calls a handler with the cast's caster, target, level and margin, on the same rules as other scripts.

## Consequences

- The importer writes every spell's effects, duration, filter and appeal as facts, checked in 1.0's code, beside the spell DB's fields.
- The original's own oddities stay, as the user chose, and are parameters a mod can change: Spirit and Starlight Shield leave a level of Protection when they end (`leaves`), and Wind on an ally raises Stamina and its maximum for good (`raisesMaximum`).
- The effect types are a closed list in C#. A mod that needs a new behaviour uses `lua` once it exists, or asks for a type. This is the same trade-off 0008 makes for engine features.
