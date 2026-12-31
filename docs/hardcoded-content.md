# Hardcoded content

What the port's code keeps on purpose as the engine's, and the little content left that a mod can't yet change without changing code, by [ADR 0008](adr/0008-content-logic-layers.md)'s layers (3: an engine feature configured by fields; 4: Lua). The rest of what 1.0 held in its code is on records: [code tables](formats/code-tables.md) has what the importer carries and where, and each system's doc the record's shape ([ADR 0051](adr/0051-how-content-comes-out-of-the-code.md)). Nothing found needs Lua.

## What the engine names

What stays in code is engine vocabulary:

- **Its room.** A party of four (`Party.MaxSize`; 1.0's `Party::AddMember` `0x80074AC4`): the menus, the battle's screen and the saves are four wide. A battle's 12 enemies in a list and 4 on the field (`Battle.MaxEnemies`, `OnField`), which the screen and the arenas' spawns have places for, and the arenas as map set 16 (`Arena.MapSet`). Equipment's shape: 12 gear slots, 2 rings, 3 scrolls, piles of 64, which kinds are gear and what replaces what (`Equipment.GearSlots`, `Rings`, `Scrolls`; `ItemPile.Capacity`; `Item.IsGear`; `Party.Equip`; 1.0's `GEARTOTAL` and `Party::GetEquipError`). The kinds are engine enums, and the menus and saves are laid out by them.
- **The animation requests it asks for**: idle 0, walk 2, run 3, talk 4, cast 5, hit 7, dodge 8, dying 9 (held), helped 10, open 11, the shot 14 and throw 15, use 19, sneak 25 (`Body` and `Battle` constants, [actors](formats/actors.md)). The request records name and describe them; a body's default strikes stay too (`EntityBody.StrikeFor`).
- **The stats and skills the engine's own rules are about**: hit points are Endurance, Stamina and the Level (`Character.MaxHp`); Stamina pays for skills and spells; experience raises the Level; Wizard gates learning a spell and caps a cast; the shield skill lets a member carry a shield; Strength and Intelligence say their own lines when an item needs more (1.0's `Entity::getHPMax`, `Entity::AddExp`, `Entity::NoSheildSkill`, `equip_error_labels`). Of the schools the core names only the unschooled (`CharacterRules.Unschooled`). Every other rule names its stats and skills by record, so a mod's play ([characters](systems/characters.md#a-mods-own-stats-and-skills)).
- **Code that data picks**: the AI's styles, a crafting skill's manner, a performance's effect besides its lines.
- **Presentation**: text-line indices into the string tables, the menus' layouts and colours (moving to records a screen at a time, the conversation box's and trek's HUD's first, [menus](systems/menus.md)), camera, fade and pacing timers (`SpellFx`, `CombatCamera`, `MissileFlight`, `CutScene`), the sky's colours and fog (`SkyColors`, `SkyDirector`, `SkyBackdropView`; 1.0's `Sky::SetColors` `0x8001cee0`), and the original's arithmetic quirks the port keeps. The images the menus, HUD and title name need no records: a mod replaces them as assets under their Borg IDs ([code tables](formats/code-tables.md#assets-the-code-names)).

## What's left

- **Kinds of weather** (layer 3): clear, fog, rain and snow are the engine's four, rain or snow by the terrain. Records for them would let a mod add one (a sandstorm for the desert) with its own look. For later, the user's call ([roadmap](roadmap.md#next)).
- **The cheats' options** (layer 3), below.
- **Unsettled**: whether 1.0 reads perception per dialogue entity (`EntityDB::GetPerception`). The importer writes 10 on the dialogue entities (`EntityRecord.DialoguePerception`), which also covers a wanderer whose entity no plugin has.

## Cheats

Typed as Alaron's name in the Options' Rename, the ones that set a flag, give experience or gold, or say something are the base plugin's triggers on `cheat.entered` ([events](systems/events.md#cheats)). The rest aren't ported, so the name entry takes them as names, where 1.0 puts the name back.

| Code | Effect | Needs |
| --- | --- | --- |
| `!balloon`, `!bigw` | Toggle drawing heads, or weapons, at double size (`Cheats.BigHeads` `0x800DA494`, `Cheats.BigWeapons` `0x800DA490`, read in `Bodies.Render`) | 3: render options |
| `!flea` | Toggles a quarter-size Alaron who jumps with A (`Cheats.Flea` `0x800DA498`, `Bodies.Render`, `Body.ApplyInput`) | 3: a player option |
| `!crawdaddy`, `!fatboy`, `!tweety` | The player's model becomes the chaos trooper, ogre or gryphon (actors `0x2E82`, `0x324D`, `0x3094`), or Alaron's again if it already is; rejected with no player body (`Cheats.SwapPlayerModel` `0x8003ED6C`) | Not planned, the owner's choice |
| `!version` | Shows "Version: 02.02a-LOT-CHECK", the compile time and the code size, and turns on the map row, column and X/Z display (`Debug.ShowCoords` `0x800DACA6`, drawn in `AppProc`) | 3: a debug option |
