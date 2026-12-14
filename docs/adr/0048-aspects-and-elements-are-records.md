# 0048. Aspects are records, and an element says which spells it meets

Status: Rescinded · Dec 12, 2026 (accepted Dec 12, 2026) · One slice's record shape, an application of 0008 and 0051. [magic](../systems/magic.md#the-records) has it as it is now; this record isn't kept up to date, and nothing should cite it.

## Context

ADR 0033 made schools and elements records and left the aspect an enum, Lunar or Solar, with what it does written into the rules that read it: a hit's × 1.25 or × 0.75 by night and day (`0x800D2990`, `0x800D2994`), the morale it costs against the time (`Combatant.AspectOpposesTime`, `0x800615B4`), the AI's count of whom Darkness or Light helps, a Lunar caster's chance by the moon, two spell requirements and two icons. An element's resistance met spells by a list of the base schools in `Casting.Meets` (`SpellResistanceApplies`, `0x80061C5C`), so nothing could resist a mod's school. And loading a save put a Chaos spellbook in an order that named the base schools, and Alaron.

## Decision

- **An `aspect` record** (`aidyn:aspect/1` Lunar, `/2` Solar, the original's numbers; no aspect is none, left out) has its `name`, its `icon`, `needed` (what a spell that needs it says of a target without it), and three sets of factors:
  - `fighting`, on an attack's chance, by the part of the day;
  - `casting`, on the chance to cast, by the part of the day, in place of the magic record's `byPartOfDay`, which is every other aspect's;
  - `castingByMoon`, the same by the moon's phase. Lunar's has it. With both, they multiply.
- **The parts of the day are named**: `morning`, `midday`, `afternoon`, `evening` and `night`, each 1 when it's left out (`DayFactors`). So an aspect can favour any of them, by as much as it likes, and be neutral in others.
- **An aspect is against the time where its `fighting` is under 1.** Morale and the AI's value of Darkness and Light read that, rather than a list of their own that could disagree.
- **A spell may have a `byPartOfDay` of its own**, on its chance to cast whoever casts it. 1.0 has nothing like it, as its time of day is the caster's aspect's alone, and no base spell has one. It's there so that a spell can be best at an hour.
- **A spell that needs its target's aspect names it** (`needsAspect`), in place of the `SolarAspect` and `LunarAspect` specials. That's the aspect whose icon its row shows, as 1.0's `GetSpellIcons`; `aspect` stays the spell's own.
- **An element says which spells its resistance meets**: one of its `school`, one of its `aspect`, any at all (`meetsEverySpell`, Magic's), or one whose damage is of it or of an element it `covers`, as a blow's is.
- **A school's `spellbook`** is the schools whose spells a member's spellbook keeps after the unschooled, in order: Chaos's is Star, Elemental, Naming and Necromancy. Without one it's the school itself. Alaron isn't named: he's the only Chaos member.
- **`PluginSet.Validate` refuses** a name that isn't an aspect's, a school's or an element's that a plugin has, where one is asked for, a factor below 0, and a moon's table that isn't four phases.

## Consequences

- The base plugin plays as before. Two of 1.0's rules that its data never reaches are gone: a reserve of no aspect counted as Lunar in its morale as it arrived, though every entity has one; and a resistance to Physical, Cutting, Smashing or Holy met no spell, though no base spell deals those. A mod's spell that does is now resisted.
- `aspect` on an entity, item or spell is an ID or left out, and the magic record's `chance.byPartOfDay` has named parts and no `byMoon`, so a mod that had the old shapes is refused by validation. The importer is 92, and the game needs importing again.
- The resist roll's factors for a shared and another aspect stay on the magic record. They compare two aspects and name none.
- Darkness and Light still turn the battle to night and midday alone, and the hours each part of the day begins are the clock's ([hardcoded content](../hardcoded-content.md)).
