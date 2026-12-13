# Camping (roadmap 2.7)

How the party camps from the World tab's Camp ([ui](pause-menu.md#the-world-tab)): the check, the ambush, the half heal, the camp scene and the eight hours. From 1.0's machine code (`campMenuController` at `0x80041020`, `Party::CampAmbushCheck` `0x80078d14`, `get_ranger_camping_bool` `0x800788cc`, `Party::CampHeal` `0x80078ba4`, `dialoug_ref_obj_func` `0x80004b0c`, `campfire_func` `0x80004cd4`, `World::Lapse8Hours` `0x8007c098`) and the base plugin's records.

## Where

- **The only check is the terrain** of the chunk the player is in: its camp factor must be above 0 (`camp_float_array`, `0x800e2f38`, 30 floats). Nothing else is checked: not towns, enemies, the map set or the time. Refused, the menu stays open and says "The party cannot camp here.", a literal in the code, in the Party tab's message box.
- **The factors:** 20 for terrains 0, 3, 4 and 27; 15 for 1 and 24; 10 for 2, 5, 7 and 17; 50 for 10; 30 for 20, 21 and 22; 0 for the rest. So the Overworld allows camping but on terrains 19 and 23, and no other map set does but EhudUnder's C09 (terrain 4) and MiscInteriors' I05 (terrain 2).
- **Combat's pause menu** has no World tab, so there's no camping in combat.

## What happens

`Party::CampAmbushCheck`, as the menu closes:

1. **The ambush roll**, once per camp. Only while derived flag 5004 holds (two of Abrecan, Godric and Rheda have joined; flags 89–91). The member best at Ranger (`GetMostSkilledMember`: the four slots in order, dead or not, the later on a tie) gives r, their modified Ranger, 0 if it's 0 or less and at most 10. The port reads the skill from the camping record (`skill`, with `skillCap`), so a mod can lower the ambush by another; a mod's own skill, which no one holds, counts 0. The party is ambushed if d100 ≤ trunc((15 − r) × 1/15 × the factor), in single precision: the factor in percent with no Ranger, a third of it at 10. The 1/15 is 0.0666667 (`0x800d3814`). Ambushed, nothing else happens: no heal and no time.
2. **Otherwise the half heal** (`CampHeal` with half set, the table `{1.0, 0.5}` at `0x800d386c`): each living member regains half their maximum hit points, truncated, up to what's missing, and 24,000 ticks of play pass for their effects (8 hours at the clock's 72: `Entity::IncEffects`), so a potion with 8 hours or less left runs out. Then every battery, worn or in the party's inventory, refills by half its capacity (`multi_equip_StamMod`). The loop covers every stack. Nothing is eaten, and no skill or attribute changes the amount. The camping scripts have no `CampHeal` op, so camping heals half, not fully; only nine conversations heal fully.
3. **The camp scene**: flag 4240 is set while the game looks through the map objects of the chunk the player is in (`gameVars.borg9DatPointer`), and the first script object whose flag A is one of eight (`Camp_CheckDialougFlags`, the list at `0x800d79f0`) and holds starts its script, as using it would. Distance doesn't count: `dialouge_trigger_check` is called without it (`0x800113cc`). With none, the Campsite's map (Borg9 0x185C, MiscInteriors C05) gives its first script object's script, which the camping record names as `campsite`, `aidyn:mapobject/6/C05/0`: `aidyn:script/0x185B`: Alaron alone at the fire, saying "Ahhhhhh. Pass the marshmallows.". 4240 is cleared again.
4. **Eight hours pass when the scene ends**, as after any script marked `rest` ([scripts](scripts.md)): the clock moves on and the calendar's flags are written (`Lapse8Hours`). Time played doesn't.

The eight camp scenes, each derived from 4240 and its own conditions, and each once, as its done flag clears it:

| Flag | Script | Chunks | When |
| --- | --- | --- | --- |
| 5056 | `0x03CC` | B07 | Told to fight the goblins (145), Kitarak alive (154) |
| 5011 | `0x03D2` | B06 | 156 set, 158 clear |
| 5150 | `0x049C` | N21, Q21 | After Shamsuk (458), Godric and Becan (90, 375) |
| 5151 | `0x049D` | M22, P21 | After Shamsuk, Abrecan in the party (89) |
| 5154 | `0x04A0` | N23, P22 | After Shamsuk, Arturo in the party (247) |
| 5155 | `0x04A1` | O23, P23 | After Shamsuk, Baird in the party (380) |
| 5163 | `0x04AA` | R26 | Baird in the party |
| 5191 | `0x04EB` | I15, J15, J16 | Dougal in the party (574) |

## The ambush's enemies

From the camp encounters table ([db](../formats/db.md), ROM `0x1FEDE50`, 80 bytes a terrain: `CampEncounters.Load`, `0x800096DC`): the terrain's row, at the tier of the party's average **modified** Level, dead members counted (`Party.AverageLevel`, `0x80075134`: 5 or less, 6–10, 11–15, 16–20, over 20), two groups of an enemy with a minimum and maximum; the five slots after them are never read. They're made into an npc's or encounter's with its least the two minimums summed and its most the two maximums, and rolled as one is (`BattleSetup.FillEnemies`, with the level trim and the Skeleton for none). The arena is the terrain's; the collision byte 2 (an ambush), the animation byte 0, no fleeing, no bonus loot and no encounter flag, so a win sets nothing and remembers nothing. Terrains with no camping have rows of Chaos Spellweavers alone.

**Terrain 27** (six Overworld chunks, N25, O24–O26, P24 and P25, camp factor 20) allows camping but has no row: the original reads the String/Cheats table's ciphertext after it (`0x1FEE6C0`), in which none of the ten IDs is an entity, so `Combat.IsExcludedEnemy` drops them all and the battle has no enemy. **It crashes**: `Combat.CreateEnemyCombatants` (`0x8005cd98`, from `Combat.Setup` and `Combat.Init`) ends by reading the leader's combatant from its slot (`lw $a0, 0x44($v1)` at `0x8005d03c`), which no enemy filled, and the crash screen gives that address.

**The port doesn't roll an ambush where no one ambushes** (the user's choice, [ADR 0018](../adr/0018-the-port-fixes-bugs-and-sets-enhancements.md)): a terrain with no `Ambushes`, or none at the party's tier, camps as one that can't be ambushed, healing and resting. That's how the data says a terrain has no ambushes, and a mod that gives terrain 27 some gets them there.

## In the port

- **The records:** each terrain's factor is its `camp` and its ambushes its `Ambushes`, five tiers of the two kinds (`aidyn:terrain/n`); the rest is the camping record (`aidyn:camping/0`): the refusal's text, the ambush's flag, skill and numbers, the tiers' levels (`AmbushLevels`), the heal's share, how long a camp is (`hours`, 8, for the members' effects as they heal and for the clock as a `rest` script ends), the check flag and the Campsite's script object (`campsite`). The camp scenes are triggers on `camp.started` ([events](events.md)): one for each script object whose flag A is one of the eight, about its chunk, which starts it (`script.start`) while that flag holds (`check.flag`), in the chunk's map order. The importer reads the factors, the ambushes and the scenes' flags from the ROM and carries the rest as facts. A mod adds a camp scene with a trigger of its own; the Campsite stays the record's, so it never stands in front of one.
- **The rules:** the World tab checks the terrain (`WorldMenu.Accept`), and `TrekLoop.Camp` rolls the ambush where someone would come (`BattleSetup.CampAmbushers`; `Camping`, on the world's random stream), heals (`Party.CampHeal`, which a script's camp heal also uses, with its own share and hours, 1.0's all and 8: [scripts](scripts.md)) and fires `camp.started` about the chunk with the check flag set, cueing as a script object's cut-scene the script a trigger starts, else the Campsite's; a trigger on it that takes over with anything but `script.start` is passed over and reported. The hours pass as the scene ends (`GameState.Lapse`), for any script that ends with rest hours (`ScriptEnding.RestHours`): a camp scene, or a conversation's camp heal. Validation refuses hours below 0.
- **The ambush** starts a battle (`BattleSetup.CampAmbush`: where the party camped, its terrain's ambush at the party's tier, no fleeing), which trek fades out into: no heal and no time, as in the original.
- **The way in** is the pause menu's exit (`PauseExit.Camp`), which `GameSession` carries out once the menu has rolled up, as the original's trek state 0x11 runs its camp (`TrekLoop.CampStart`, `0x80004ac0`).
