# Hardcoded content (roadmap 1H)

The content the port's code still holds that should come out into the plugins, so a mod can change it without changing code: where the port has it, where 1.0 does, and what it needs to come out, by [ADR 0008](adr/0008-content-logic-layers.md)'s layers. What the importer already carries from 1.0's code, its tables and the switches and literals it holds as facts, is [code tables](formats/code-tables.md).

- **1:** a record, or a field on an existing one.
- **2:** a trigger on an event the core fires (`game.started`, `script.ended`, `cinematic.ended`, `battle.ended`, `camp.started`, `cheat.entered`, `spell.trained`, `item.gained`, `journal.added`).
- **2+:** an event or flag that has to be designed first. Every event the log named is fired now ([events](systems/events.md)); what stays off triggers, and why, is [there](systems/events.md#what-stays-off-triggers).
- **3:** an engine feature configured by fields, which needs designing.
- **4:** Lua, waiting for the script host.

**The log is closed** (Dec 13, 2026): everything in it is on a record, or settled as the engine's and said so below. What's left are features that need designing first (layer 3): the cheats' options and kinds of weather a mod can add ([roadmap](roadmap.md#phase-5-mod-system-and-tools)). A mod's own skills and stats play as the original's since Dec 13, 2026 ([characters](systems/characters.md#a-mods-own-stats-and-skills)).

Nothing found needs Lua. What stays in code is engine vocabulary: the animation request numbers every actor's state machine shares, text-line indices into the string tables (the combat log's offsets into `String/Combat` among them), the menus' layouts and colours, camera, fade and pacing timers (`SpellFx`, `CombatCamera`, `MissileFlight`, `CutScene`), and the original's arithmetic quirks the port keeps.

## The protagonist and the party

Who the player is came out with [ADR 0049](adr/0049-the-player-is-the-partys-leader.md): the party's leader, whom the new game record names, at the size his body and the map set give him ([movement](systems/movement.md)), and whether a battle is lost with the leader or only with everyone is the combat record's `loses` ([combat](systems/combat.md#a-turn)).

A party of four (`Party.MaxSize`; 1.0's `Party::AddMember` `0x80074AC4`) is the engine's room, as ADR 0051 has it: the menus, the battle's screen and the saves are four wide.

## Combat

Combat's content is on the records. The combat record (`aidyn:combat/0`, `CombatRecord`), `aidyn:magic/0` and the entity, item and spell records carry what [code tables](formats/code-tables.md#combat) lists, hitting ([combat actions](systems/combat-actions.md#an-attack)) and the battle's numbers ([combat](systems/combat.md#a-turn): turns, fields, reach, enemy counts, rewards and learning by use), the arenas' spawns and fleeing by where a battle comes from ([combat](systems/combat.md#the-arenas)), an enemy's chest, what a battle draws and the skill a flask's throw trains ([combat actions](systems/combat-actions.md#what-the-bodies-hold)), the aspects and elements ([magic](systems/magic.md#the-records)) and what effects do ([magic](systems/magic.md#the-effect-vocabulary)) among them. The AI record (`aidyn:ai/0`, [combat ai](systems/combat-ai.md#the-ai-record)) has the style table, the scores' weights, morale and when it's checked, the leader, the flight with its flee points' names, the approach, the party's danger and which weapon an enemy wields; an entity may name its own AI, style or restyle. [combat](systems/combat.md) has how each rule plays.

What stays the engine's: its room, 12 enemies in a list and 4 on the field (`Battle.MaxEnemies`, `OnField`), which the battle's screen and the arenas' spawns have places for; the arenas' map set ([below](#setup-and-spawns)); the animation requests it asks for ([below](#values-the-originals-rules-name-which-are-records-now)); and the AI's styles, which are code that data picks (layer 3).

### Setup and spawns

The arenas are map set 16's chunks, a body made at (20, 0, 20) (`Arena.MapSet`, `Battle.ZonePoint`; 1.0's `Zones.ArenaChunks` `0x800DCA74` and `dialoug_func`). Records name an arena by its chunk ([maps](formats/maps.md#chunks-in-the-base-plugin)), so the numbers, their count and a script's arena above `0x1B` are the importer's. The map set the arena tools list stays named, the engine's.

### Lists that moved onto the records they're about

The item and entity records ([items](systems/items.md#the-records), [characters](systems/characters.md#the-records)) took the lists on the singletons that named one entity or item each and made each a field
of the record, so two mods adding to one no longer conflict. Each is layer 1, done:

| Was | Is | 1.0 |
| --- | --- | --- |
| combat `ally` | entity `combat.fightsForParty` (Sholeh) | `Combat.FindSholeh` `0x8005C6C0` |
| combat `bystanders` | entity `combat.bystander` | `Combat.IsExcludedEnemy` `0x8005C0C0` |
| combat `noFlee`, `flee` | entity `combat.flee`: `Forbids` or `Allows` | `Combat.NoFleeEntities` `0x800D2688`, `ForbidFleeForBosses` `0x8005CCCC` |
| combat `rooted` | entity `combat.rooted` (Pochanargat) | `Combatant.UpdateRadius`, `0x800E28EB` |
| combat `untargetable` | entity `combat.untargetable` (the Shadow) | `Combatant.CanAttack`, `CanCast` |
| combat `bosses` | entity `combat.bossFlag` | `Combat.SetKillFlags` `0x80067860` |
| combat `bossStyles` | entity `combat.bossStyle` | `EnemyAI.HasBossStyle` `0x8005BA40` |
| combat `undrawnWeapons` | entity `body.weaponsInModel` | `Combatant.HasNoWeaponAttachment` `0x80066C5C` |
| combat `otherHand` | entity `body.bowHand: "Other"` | `EntityBody.Hand` `0x8006C8BC` |
| progression `training.freeTrainers` | entity `trainsFree` (Oriana) | `shopkeepNotOriana` |
| combat `missiles` | item `weapon.missile` | `Combat.BowKindWeapons`, `ThrownKindWeapons`, `Combatant.WeaponMuzzle` |
| combat `closeRange` | item `weapon.strikesInMelee` (Spikes) | `Weapon.AllowsMelee` `0x8007B730` |
| combat `flaskDanger` | item `aiSpread`; the AI takes the greatest of the flasks held, as the first held in 1.0's order is | `Combat.PartyPotionTier` `0x8005C750` |
| inventory `refused` | item `refused` (the Cyclops Club) | `GenericInventory::AddItem` |
| inventory `replaced` | item `becomes` (the Aspect potion) | `PartyInventory::AddItem` |
| magic `keptAfterBattle` | item `keptAfterBattle` (the Stealth potion) | `Entity.ClearEffects` `0x80071830` |
| combat `droppedClasses` | weapon skill `drops` | `Combat.DropWeaponClasses` `0x800D26C8` |
| combat `text.aura.elements` | element `name` | `0x800E0C00` |

`combat.fleeByEncounter` and `encounters` are `battleRules` on the script, npc or encounter that starts each battle ([combat](systems/combat.md#a-battles-own-rules)).

### Values the original's rules name, which are records now

[actors](formats/actors.md) made schools, elements, weapon skills and animation requests records, and [magic](systems/magic.md#the-records) the aspects, keyed by the original's
numbers, but some of 1.0's rules name one value, and the core names its base ID for them. Of the schools it names the unschooled
alone (`CharacterRules.Unschooled`), and no element, aspect or weapon skill: Breath's and Spit's weapons striking in melee are those weapon
skills' `strikesInMelee`, and Thrown, which a flask's throw trains, the combat record's `flaskSkill`:

| What | Port | 1.0 | Needs |
| --- | --- | --- | --- |
| The requests the engine asks for: idle 0, walk 2, run 3, talk 4, cast 5, hit 7, dodge 8, dying 9 (held), helped 10, open 11, the shot 14 and throw 15, use 19, sneak 25 | `Body` constants, `Battle` constants | [actors](formats/actors.md) | Engine (3): a request is what the engine asks for; the records name and describe them |
| A body's default strikes: 0.4 for the shot and the throw, 0 for the cast, a container and a teleporter | `EntityBody.StrikeFor` | `EntityBody.ShotStrike` `0x8006C884` | Done as data on the body (`strikes`); the defaults stay |
| The four sheetless dialogue entities merged into their twins | `DbRecordIds.Twins` | none: the twins are two records in 1.0 | Done, [characters](systems/characters.md#the-records) |
| The stats the engine's own rules are about: hit points are Endurance, Stamina and the Level (`Character.MaxHp`, `Hp`, `Heal`, `TakeDamage`); Stamina pays for skills and spells (`DrainStamina`); experience raises the Level (`AddExp`); Wizard gates learning a spell and caps a cast (`Character.CanLearn`, `Casting.Level`); the shield skill lets a member carry a shield (`Equipment.CanCarryShield`); Strength and Intelligence say their own lines when an item needs more (`Equipment.Requirements`) | `Stat.Endurance` and the others, `Skill.Wizard`, `SkillId.Shield` | `Entity::getHPMax`, `Entity::DecreaseHP`, `Entity::AddExp`, `Entity::NoSheildSkill`, `equip_error_labels` | Engine (3): these are what hit points, a cost, a level, spellcasting and a shield are; every other rule names its stats and skills by record, so a mod's play ([characters](systems/characters.md#a-mods-own-stats-and-skills)) |

## Bespoke behaviours

ADR 0008 names six behaviours as bespoke. Brenna's Ranger check is the camp ambush's roll, Lugash and Pochanargat are records, Sholeh is her entity's `combat.fightsForParty` and her member flags, and Alaron's True Name is an entity field and a trigger ([code tables](formats/code-tables.md)). The two that need layer 3 are the Goblin Ambush and the Shadow, features on the combat record. [combat](systems/combat.md#the-special-battles) has how they run.

**The Goblin Ambush** (encounter flag 978) is `battleRules` on script `0x0365` and its three npcs ([combat](systems/combat.md#a-battles-own-rules)):

| Behaviour | Carried as | 1.0 |
| --- | --- | --- |
| No fleeing | `flee: false` | `encounter_id_check` |
| The first member healed in full as it starts | `healsLeader` | `Combat.Init` `0x80022D1C` |
| Each blow on Alaron deals 1; the second drops his Strength to 0 and plays his fall, so the battle is lost with him alive | `keelOver` (Alaron, 2 hits) | `Combatant.ShadowFightTrick` `0x80065DCC`, `Combat.ApplyHit` `0x80021930` |
| No game over: the "PlotPoison" line, locked to Alaron, the fade, the flag, the clock at 6:00 the next day | `nonLethal`, `speaker` | `TurnOrder.Defeat`, `Combat.StateDefeatWait`, `Combat.StateDefeat` |
| No victory line; boss flags and loot still come | `quietVictory` | `TurnOrder.Victory` |
| However it ends: the leader's Strength back, Alaron healed, flag 47, the party in Oriana's hut (MiscInteriors E03) at (5.9, 0.5, 3.0) | a trigger on `battle.ended` about 978 ([events](systems/events.md#the-base-plugins)) | `Combat.Exit` |
| The loss's line, the field held 120 frames, the clock at 6:00 the next day | `sparedLine`, `sparedFrames`, `wakes` | `TurnOrder.Defeat`, `Combat.StateDefeatWait` `0x80022998`, `World.SetDate` `0x8007B914` |

**The Shadow** (entity `0x0226`) is the combat record's `shadow` (`ShadowRule`), with the Horn of Kynon as its item:

| Behaviour | Carried as | 1.0 |
| --- | --- | --- |
| The party may flee while it's in the battle | its entity's `combat.flee` (`Allows`) | `Combat.ForbidFleeForBosses` `0x8005CCCC` |
| No one attacks it or casts at it, and it casts nothing | its entity's `combat.untargetable` | `Combatant.CanAttack` `0x80060590`, `Combatant.CanCast` `0x80060C38` |
| Healing and Teleportation don't work while it's in the battle | its entity's `combat.bars` ([magic](systems/magic.md#the-effect-vocabulary)) | `Entity.HealPercent` `0x800715DC`, `Combatant.ResistRoll` `0x80064298` |
| Its aura: at each round's end, 10 − distance to each within 10 not of chaos, squared without the item | `radius` (10), `harms` | `Combat.ShadowAura` `0x80023AD0` |
| Slowing within 10, the vortex line; the AI's paths cut at 10 | `radius` | `Combat.NearShadow` `0x80023F34`, `EnemyAI.ShadowSmoothPath` |
| Without the item, the aura works at four round ends and it goes at the fifth, nothing won | `vanishRounds` (4) | `Combat.ShadowAura`, `Combat.ShadowDissipates`, states 29 and 30 |
| Merging when it touches Alaron: with the item Alaron merges and its cinematic plays; without, it vanishes; with the item it has base Dexterity 30 and walks at him | `item`, `merges`, `mergeReach` (0.5), `dexterity` (30); the cinematic a trigger on `battle.ended` with `check.outcome` `Merged` | `Combat.CheckShadowMerge`, `Combatant.Init`, `EnemyAI.RunStyle` |
| The merge's boost, then flag 566 | `boost` (`ShadowBoost`) | `Combat.MergeShadow` `0x800675C0` |

## Magic

Magic's content is on the records: who may learn a spell is the entity's `learns` or else its school's ([characters](systems/characters.md#training)), and the part of the day Darkness and Light hold, with the hour the sky shows, is their `partOfDay` effect's ([magic](systems/magic.md#the-effect-vocabulary)).

## Skill checks and crafting

The skill checks are on the skill records ([characters](systems/characters.md#skill-checks)): each skill's `checks` has one for each use the engine asks for (a script's `check.skill`, locks, traps, the harvest, secret doors, crafting, the battle's ambush roll, bartering and appraising), each who makes it, the weighted total, the Stamina and when it's paid; the step table is the progression record's `steps`, read from the ROM (`gSkillCheck`); the camp ambush's skill is the camping record's; how far a lock's picker reaches, and how far beyond them a lock is said to be, is the skill's `checks.lockLevels`; and a script object forgets a check its record marks `forgotten` (1.0's Troubadour). So are the skill actions ([characters](systems/characters.md#skill-actions)): each skill's `actions`, where each is offered, whom it's for, its uses, Stamina, check and effects (the Healer's three tasks, the Troubadour's Perform with its `performance`), a crafting skill's manner, `Potion` or `Armor`, by which it lists and makes the recipes naming it, and what each says (`text`: healing's, restoring's, a performance's and a craft's lines). What the two manners do besides their words, and what a performance does besides its lines, is engine behaviour a manner or a `performance` picks ([characters](systems/characters.md#skill-actions)).

A mod's own skill is checked and offered as the original's are ([characters](systems/characters.md#a-mods-own-stats-and-skills)): the engine asks the original's first for a use, so a mod can reweigh any check, move a use or an action to another skill, its own among them, or change the step table.

## Items and shops

Container kinds, bartering, appraisal, selling, batteries, charges and what a trap does came out onto the records ([items](systems/items.md#the-records)).

Equipment's shape is the engine's room: 12 gear slots, 2 rings, 3 scrolls, piles of 64, which kinds are gear and what replaces what (`Equipment.GearSlots`, `Rings`, `Scrolls`; `ItemPile.Capacity`; `Item.IsGear`; `Party.Equip`; 1.0's `GEARTOTAL` and `Party::GetEquipError`). The kinds are engine enums, and the menus and saves are laid out by them.

## Trek and the world

The wanderers record (`aidyn:wanderers/0`, [wanderers](systems/wanderers.md#wandering-noticing-and-chasing)) took how wanderers notice the player, what his Stealth hides, how a chase goes and ends and how near a talker faces him; an npc or encounter may name its own, and says whether it hunts (`hunts`). The calendar, a new game's date, wind and first weather, how long rests take, the title's cards, the help menu, how long thunder plays and how much map objects remember and for how long ([saves](systems/saves.md#map-objects-memory)) are records' too ([weather](systems/weather.md#the-calendar), [camping](systems/camping.md#in-the-port), [ui](systems/ui.md#the-intro-cards)), and so are the backdrops' pictures and colours ([ui](systems/ui.md#books-and-the-help-menu)), which camera a terrain's chunks get ([cameras](systems/cameras.md#which-mode)), the ambush's line of sight (the wanderers record's `chase.sight`), a trapped container's fires, burst and lights (the explosion record's, [map objects](systems/map-objects.md#containers)), and where rain and snow fall, their sizes and fades, and how long the sky takes to change (the weather record's, [weather](systems/weather.md#on-the-records)). What's left:

| What | Port | 1.0 | Needs |
| --- | --- | --- | --- |
| One from the dialogue entity table notices at 10, and a wanderer whose entity no plugin has | The entities' `perception`, which the importer writes 10 on those (`CharacterImporter.DialoguePerception`); `Wanderers.DialoguePerception` for none | `EntityDB::GetPerception` | Done, [characters](systems/characters.md#the-records). Unsettled whether 1.0 reads it per dialogue entity |
| The rest of the look: the sky's colour constants, and what the weather doc keeps as rendering ([weather](systems/weather.md#on-the-records)): the scenery's fog curve, how the backdrop, sun, moon, stars and clouds fade in fog, and lightning's white flash | `SkyColors`, `SkyDirector`, `SkyBackdropView` | `Sky::SetColors` `0x8001cee0`, `Zones.SetSceneColors` `0x8000c298`, `RenderSky` `0x8001d840` | Rendering, the engine's. Later, 3: kinds of weather as records, so a mod can add one (a sandstorm for the desert) with its own look; clear, fog, rain and snow are the engine's four today, rain or snow by the terrain |

## Cheats

Typed as Alaron's name in the Options' Rename, the ones that set a flag, give experience or gold, or say something are the base plugin's triggers on `cheat.entered` ([events](systems/events.md#cheats)); the rest aren't ported, so the name entry takes them as names, where 1.0 puts the name back.

| Code | Effect | Needs |
| --- | --- | --- |
| `!balloon`, `!bigw` | Toggle drawing heads, or weapons, at double size (`Cheats.BigHeads` `0x800DA494`, `Cheats.BigWeapons` `0x800DA490`, read in `Bodies.Render`) | 3: render options |
| `!flea` | Toggles a quarter-size Alaron who jumps with A (`Cheats.Flea` `0x800DA498`, `Bodies.Render`, `Body.ApplyInput`) | 3: a player option |
| `!crawdaddy`, `!fatboy`, `!tweety` | The player's model becomes the chaos trooper, ogre or gryphon (actors `0x2E82`, `0x324D`, `0x3094`), or Alaron's again if it already is; rejected with no player body (`Cheats.SwapPlayerModel` `0x8003ED6C`) | Not planned, the user's choice (Dec 13, 2026) |
| `!version` | Shows "Version: 02.02a-LOT-CHECK", the compile time and the code size, and turns on the map row, column and X/Z display (`Debug.ShowCoords` `0x800DACA6`, drawn in `AppProc`) | 3: a debug option |

## UI chrome

The images the menus, HUD, title and intro name (`MenuImages`, `HudSprite`, `UiImages`, `TitleScreen`, `CombatGui`, `PauseScrollView`'s actor `0x0E6B`, the fallback portrait `0x0125`) need no records: mods replace them as assets under their Borg IDs ([code tables](formats/code-tables.md#assets-the-code-names)).
