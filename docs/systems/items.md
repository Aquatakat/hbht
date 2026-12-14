# Items and inventory (roadmap 2.3)

`HBHT.Core.Items`, and the party's side in `Party.Items.cs` (equipping, taking items for scripts, reading a scroll). The DB tables' layouts are in [db](../formats/db.md); the tables in code are read by `ItemTables` (`HBHT.Rom.Engine`). The menus are in [the pause menu](pause-menu.md).

- `ItemCatalog`: every item the rules can name (`Item`, over its one record) and the inventory's rules. `ItemInstance`: one held item, with its battery and charges.
- `Equipment`: what a character wears and wields, and what that does to the sheet.
- `PartyInventory` and `ItemPile`: the party's stacks, and a container's, beaten party's or shop's.
- `Potions`: drinking. `Shop` and `LootWindow`: the barter and loot windows. `Containers` and `Container`: locks, traps and loot. `Crafting`: making recipes, by the manner of their skill's craft action ([skill actions](characters.md#skill-actions), [characters](characters.md#skill-actions)); the Healer's tasks are `SkillActions`. The checks of locks, traps, the harvest and crafting are the skill records' ([skill checks](characters.md#skill-checks), [characters](characters.md#skill-checks)).

The original's files these port: `item.cpp`, `generic.cpp`, `armor.cpp`, `weapon.cpp`, `entity.cpp` and `party.cpp`, the inventories, the barter widgets, `chestdb.cpp`, `lockpick.cpp`, `trapmenu.cpp`, `potionCraft.cpp`, `Armorcraft.cpp` and `HealMenu.cpp`.

## The records

- **Items** (`aidyn:item/…`) are one type for weapons (`0x07…`), body armor (`0x05…`), shields (`0x06…`) and everything else, potions among them: the key is the original's `ItemID`, whose high byte is the `kind` (`Weapon`, `Body`, `Shield`, `Helmet` … `Amulet`). Every item has a name, an icon, a price, its kind and, where they apply, a `model`, `traits`, a `description`, `requirements`, `bonuses`, `lootExperience`, `fixed`, the `damage` and `protection` it adds while worn, a shield's `defense`, a potion's `effects`, `duration`, `presentation` and `use`, and a key item's `keyItem`. What only a weapon has is grouped under `weapon` (`WeaponStats`): its `weaponSkill` (the weapon skill, the original's weapon class), `damage` (its dice's base), `range`, `hit`, `request` (the request its attack asks of the wielder, [actors](../formats/actors.md)), `damageType` (an element), `missile`, `strikesInMelee` and `sounds`. A `Weapon` must have it and no other kind may (`PluginSet.Validate`). It's grouped rather than flat so a ring's record shows no weapon fields, and because a weapon's `damage` (its dice) isn't the worn `damage` every item has. The equip slot stays the `ItemKind` enum, since the menus are laid out per slot ([pause menu](pause-menu.md)). One type means the inventory, shops, loot and `Battle.ExperienceValue` look up one record whatever the item, and a mod can give a sword a spell or a ring a requirement on any stat from the same fields.
  - **`requirements`** maps a stat to the least base value that wears or wields the item (`Entity::canEquipWeapon`, `0x8006EF84`, and `Entity::GearMinStatCheck`, `0x8006F050`): Strength for weapons and gear, Intelligence for gear. A weapon also needs its weapon skill above 0.
  - **`bonuses`** (`ItemBonuses`): an `aspect` (`aidyn:aspect/n`) only whose characters can wear it, `stats` and `skills` (maps from the stat's or skill's ID to an amount), a `battery` of Stamina for spells ([equipment](#equipment)), a `spell` the wearer can cast from it, an `enchantment` on while worn, and `resistances` (a map from an element to a damage multiplier). The `spell` has its level, its `charges`, whether casting it spends one (`spendsCharges`) and whether the item goes with the last (`goneWhenSpent`): both on 1.0's wands and scrolls, and neither on anything else, whose spells never run out ([magic](magic.md#gear)). Any item's may, a weapon's or armor's too. Armor's Dexterity is a negative `stats` entry on Dexterity (`aidyn:stat/2`; 1.0 adds it as a modified-only add, `Stats.AddModdedOnly`, `0x8007B498`, as it does a stat bonus) and its Stealth a `skills` entry on Stealth (`aidyn:skill/7`).
  - A weapon's spell level is its own field (the ROM's byte at `0x1D`); armor's and gear's is in the bonuses. The bonuses' first spell byte is the charges for all three (`malloc_equip_spell`).
  - Range is the ROM's byte × 5 / 3, up to 255 (`WeaponDB::Load`).
  - A weapon's `hit` is added to its wielder's hit chances, and a shield's `defense`, times the shield skill, taken off those against its wearer ([combat-actions](combat-actions.md)). A `resistance` in the bonuses counts with the wearer's own (`Battle.ApplyResistance`).
  - **What an item is worth as loot**: its `lootExperience` (1.0's weapon `expModifier`, armor `expBonus` and item `expMultiplier`; a potion's counts for nothing) goes on a battle's experience pool when the rewards give the item, once for each one given (`Combat.RollEquipmentDrops`, `0x8005DC78`, `Combat.RollChestItem`, `0x8005DF38`; `Battle.ExperienceValue`). A container's loot adds no experience.
  - Armor's Dexterity and Stealth are signed: penalties, or Stealth bonuses on leathers. Gear's stat byte is tested against `0xFF`, not for nonzero (`ItemInstance::InitGear`). The spell bytes are in [db](../formats/db.md).
  - Potions aren't in the item DB. Potion *n* (`aidyn:item/0x10nn`) is named by line *n* of its own string table and priced by a table in code (`potion_prices`); all share one icon. Drinking one is [below](#potions); what each does is its effects ([magic](magic.md#potions-and-flasks)).
  - The Archmage Staff is `fixed`: once equipped it can't be taken off. Niesen's entity has it as its sole weapon (`EntitySheet.SoleWeapon`), the only weapon he can equip.
  - **What the code keeps about one item is on it**: a weapon that flies, with its muzzle numbers (`weapon.missile`, from `Combat.BowKindWeapons` and `ThrownKindWeapons`, [combat-actions](combat-actions.md)); Spikes, the one ranged weapon that strikes in melee (`weapon.strikesInMelee`, `Weapon.AllowsMelee` `0x8007B730`); the four flasks' `aiSpread` (`Combat.PartyPotionTier`, `0x8005C750`); the Cyclops Club, which no inventory takes (`refused`); the Aspect potion, which `becomes` a Healing potion; and the Stealth potion, `keptAfterBattle`. They're fields rather than lists on the combat, inventory and magic records because a list is replaced whole when patched, so two mods each adding to one would conflict.
- **Traits.** `keptApart`: the item has an inventory slot of its own rather than one of the 128 general ones (reagents, hides, scrolls, potions, the key items and 13 unique pieces of gear). `mustTake`: loot can't be left behind while it holds the item (21 quest items and keys). Key items carry the flags they set (`keyItem`): `held` while the party has one, and a world map `region` they reveal.
- **Loot tables** (`aidyn:loot/0x08…`): gold, the chances an enemy drops its armor, shield and weapons, a reagent roll, and `drops`, a list of `{ item, chance, min?, max? }` rolled in order: a percent chance, then a count from `min` (1 if not given) to `max` (`min` if not given), which draws nothing from the random numbers when they're one number. 1.0 has six drops a table, of which only the first two have a count of their own and the rest give one (`Combat.RollChestItem`, `get_chest_loot`); the importer writes those counts where they aren't 1 and leaves out the empty drops, whose chance is 0 in every table, so they never roll. The gold rolled is multiplied by the combat record's `lootGoldMultiplier`, 2 ([combat](combat.md#a-turn)).
- **Shops** (`aidyn:shop/n`, by position in the shop DB): the shopkeeper, and the stock, each with a price multiplier. A priced slot is stocked only when its third byte is nonzero; the three extra slots sell at the base price.
- **Recipes** (`aidyn:recipe/0`–`19`): the Alchemist's 15 potions, then the Mechanic's 5 pieces of armor, with the skill, product, ingredients, the level needed and the least step of the check. The Mechanic's table names hides and armor by DB position, not ID.
- **The inventory's rules** (`aidyn:inventory/0`): the stack limit (99), the general slots (128), the three reagents, the default icon, the Merchant step and sell share, the least gold an item is sold or dropped for (`leastSale`, 2), how prices are judged (`appraisal`, [shops](#shops)), and `skillBonusesApplyUnlearnt` (below).
- **Container kinds** (`aidyn:containerkind/0`–`7`): what a container is ([below](#container-kinds)).
- **How a trap hurts** is the explosion record's `trap` (`aidyn:explosion/0`): its `die` (4), and the levels its menu calls it moderately (`moderateFrom`, 3) and very dangerous (`veryFrom`, 6) from. It's a container's and a door's alike.

`PluginSet.Validate` refuses what can't play (`TradeRules`): a container of a kind no plugin has, a kind that's harvested and stays, a bonus to Stamina (it's a `battery`), a spell with no charges, an item that goes with charges it doesn't spend, and a barterer or appraiser who's the party together. What stays the engine's: the equip slots, two rings and three scrolls, which the menus are laid out by; a pile's 64 stacks; the seven lines of an appraisal; and that a trap leaves everyone a point of Endurance, since trek has no game over.
- **Skills** have their icons.

The reserved slot table in code lists 80 IDs: scroll `0x110E` twice, and scrolls `0x1106` and `0x110B`, which the item DB doesn't have.

## Equipment

A character (`Character.Equipment`) wields a weapon and wears body armor, a shield and up to 12 pieces of gear. Equipping applies what an item does to the sheet, and taking it off undoes it (`Entity::ApplyEquipment`, which applies the item's own stat bonus when it isn't given one).

- **Stats.** A bonus changes the modified value; Endurance's changes the base value too, so it raises maximum hit points. A bonus that would take Endurance to 0 or below leaves it at 1, as one to the Level does while Endurance is at 0. Taking a bonus off is bounded the same way, so the base can drift: taking off +5 Endurance with 3 left subtracts 2. What 1.0 has as a bonus to Stamina isn't applied: it's the item's `battery`, which a spell's cost draws on before the caster's Stamina (weapon, armor, shield, then gear) and camping refills by the fraction it heals (`Entity::EquipStamina`, `ItemCampStamina`).
- **Skills.** A bonus applies only while the base level isn't 0 (`Entity.ApplyItem`, `0x8006F2A8`), but for the kinds the inventory's `skillBonusesApplyUnlearnt` lists, body armor and shields: 1.0 adds armor's Stealth whatever the level (`Skills.AddModifiedNotify`, `0x8007A6EC`), and the list keeps that as data now that armor's Stealth is a skill bonus like any other. When training takes a skill from 0 to 1, what's worn adds its bonus then, each worn item's amount (`WidgetSkillTrain::Purchase`), but for those kinds, which count already; weapon skills and the shield don't get this.
- **Armor's** Dexterity and Stealth are its bonuses (above). Its protection and the shield's are counted apart (`Entity::GetArmorProtect`); gear adds its protection and damage to the sheet's.
- **Enchantments** are on while armor and gear are worn, as effects that never run down; a weapon's is cast as it strikes. Charges go only from wands and scrolls worn as gear ([magic](magic.md#gear)).

What can be equipped (`Party::GetEquipError` and the item kinds' functions):

| Kind | Rule |
| --- | --- |
| Any | An aspect other than none must be the character's. |
| Weapon | Base Strength at least its need, its weapon skill above 0, and for Niesen only the Archmage Staff. Replaces the one wielded. |
| Body armor | Anyone. Replaces the one worn. |
| Shield | The shield skill above 0. Replaces the one carried. |
| Helmet, cloak, gloves, wand, belt, boots, amulet | A free gear slot, then base Strength and Intelligence at least its needs. Replaces one of its kind. |
| Ring | As gear, two at most, never swapped. |
| Scroll | In trek, reading one learns its spell (below); in combat, one with a spell is worn as a ring is, three at most. |
| Potion, key, other | Can't be equipped. |

A replaced item goes back to the inventory; if it can't, the new one does instead. An equipped item takes its stack's battery and charges, and taking it off gives the stack its own, even if the stack was there already (`UpdateItemStatCharges`). Taking a worn item off, by the item itself or by its ID for a script, is `Equipment.Remove`, which undoes its bonuses as putting it on applied them. Gear's free slot is checked before the old piece comes off, so with all 12 worn nothing can be swapped.

**Where the port differs.** The Archmage Staff can't be taken off (`Party::RemoveWeaponsFrom`), but the original lets whoever wields it equip another weapon over it, and the staff vanishes with its bonuses still applied. The base game never reaches that: only Niesen wields it, he can wield nothing else, and the staff leaves with him. The port refuses the replacement, a defensive path for a mod that hands the staff to someone else.

**Starting gear** (`Entity::Init`, `EquipFunc0`): an entity wears its armor, carries its shield if it has the skill, and wields the first of its three weapons it can. The others go to the party's inventory as it joins, if it wields one; one it can't wield while it wields none is lost. Enemies choose their weapons another way ([combat](combat.md)).

**Reading a scroll** (`Party.ReadScroll`, the original's `Party::UseScroll`): a character who can't learn Wizard can't; nor can one who knows the spell, has less base Wizard than the spell, or is of another school when neither is Chaos nor the spell unschooled. Otherwise they learn it at level 1 and the scroll is used up.

## Potions

Potion *n* is `aidyn:item/0x10nn`, the original's `PotionEnum` *n*: the Fire, Inferno, Sleep Gas and Acid flasks, then Healing, Stamina, Curing, Antidote, Restore, Strength, Dexterity, the left-out Aspect and Jumping, Clarity, Charisma, Defence and Stealth. The core knows them only by their records ([magic](magic.md#how-effects-land)): each has its effects and its `use`, so a plugin's potion is drunk or thrown as the base game's are. What each does, and when it can be drunk (`Potions.CanDrink`, `Entity::CanUsePotion`), are [magic](magic.md#potions-and-flasks)'s. Drinking one from the pause menu (`Potions.Drink`, `Entity::UsePotion`) uses one up if it does something now, and otherwise says why and uses nothing.

The two refusals, "cannot be used right now" and "cannot be used in Trek mode", are C strings in code, not string table lines; the importer reads them onto the inventory record.

## The inventory

The party's (`PartyInventory`, the original's name too) holds each item as one stack, up to 99, in the general slots or its own (`keptApart`, above). A new stack takes the quantity it's given, uncapped; only adding to a stack caps it. A key item sets its region flag and its held flag when first gained, and clears the held flag when the last is taken. The Aspect potion becomes a Healing potion as it's gained.

Loot and shop stock are a **pile** (`ItemPile`, the original's `GenericInventory`) of up to 64 stacks, which refuses the Cyclops Club.

**Scripts** (`IScriptWorld`): an item is the party's if it's carried or equipped (`Party.HasItem`, the original's `Party::hasItem`), and taking one takes it from the inventory, or else destroys the first that's equipped (`Party.TakeItem`). Both look at gear only in the first slots as many as are worn, so a piece past a gap left by one taken off is missed.

## Shops

A script's shop command opens the first shop of whoever is speaking (`Shop.Open`, the original's `InitShop`). Its stock is a pile with one stack of each item at the item's price × the slot's multiplier, in whole gold; an item listed twice is one stack whose price is multiplied again. Shops never run out.

**The barter factor** is set as the window opens (`Party::Barter`): the shopkeeper's Merchant level, as their record has it, less the party's best, × 0.05. The shopkeeper's Intelligence is unused. Who barters, and for what, is the Merchant's `barter` check ([skill checks](characters.md#skill-checks)), and the shopkeeper's level is in whichever skill has it: in 1.0 the living member with the highest modified Merchant above 0, the later on a tie, for 15 less that in Stamina; if they can't pay it, the party's counts as 0. Shopkeepers have 0 to 10. One without the skill counts as 0, which only a mod can have; 1.0 would take the 255 that says so for their level.

| | Price |
| --- | --- |
| Buying | the stock's price × (1 + factor) |
| Selling | the item's price × (1 − factor) × ½ |

Both are worked in single precision and cut to whole gold (`WidgetInvShop::GetGoldPrice`). An item that would sell for less than `leastSale`, 2 gold, is refused; that's the only sell filter, and it's what keeps key items (price 0) out of shops. Equipped items must be taken off to sell. Selling offers 1, 5, 10 and 20 below what's held, and all; the shop doesn't take what it buys.

**Prices past 65,535 are whole**, the user's choice (Dec 11, 2026; [ADR 0018](../adr/0018-the-port-fixes-bugs-and-sets-enhancements.md)). 1.0 keeps the stock's price to 16 bits (`Shop.Open`, `0x80050C0C`: the `sh` at `0x80050DBC` and `0x80050DD0`) and what it asks or pays too (`Shop.Price`, `0x800357A0`: the `andi` at `0x800358C0` and `0x800358D4`), and shows, checks and takes that, so a price past 65,535 loses 65,536. Four stocks are dear enough, and only to buy: the most any item sells for is 28,000.

| Shop | Item | Price × multiplier | Keeper's Merchant | 1.0 charges, with Merchant 0, 4, 5, 6, 10 | The port charges, with Merchant 0 to 10 |
| --- | --- | --- | --- | --- | --- |
| 56, Ugarit | Bow of Accuracy | 20,000 × 3 | 6 | 12,464, 464, 63,000, 60,000, 48,000 | 78,000 to 48,000 |
| 60, Ugarit | Sapphire Gem | 10,000 × 5 | 10 | 9,464, 65,000, 62,500, 60,000, 50,000 | 75,000 to 50,000 |
| 63, Tamberlain in Terminor | Boots of Speed | 25,000 × 5 | 8 | 17,713, 5,820, 2,847, 65,410, 53,517 | 175,000 to 112,500 |
| 67, Terminor | Bow of Accuracy | 20,000 × 5 | 8 | 48,249, 41,356, 39,633, 37,910, 31,017 | 140,000 to 90,000 |

So in 1.0 a better haggler can pay far more, and the first three can sell for less than their keeper buys them back at, gold without end. Whole, they're about what a party is meant to find very expensive by then, and gold keeps its worth past Port Saiid.

**Appraisal** (C-up on the shop's stock, `Party::ApraisePrice`): the member best at it, dead or not, judges by Intelligence + Merchant × 6 (x, the Merchant's `appraise` check), as (−0.0186603x² + 2.366025x + 50) / 100, at least 0, the inventory's `appraisal` (`squared`, `perPoint`, `plus`). 1.0 also clamps it to 125 after dividing by 100, a bound nothing reaches, which the port leaves out. The item's base price × that × 3 (`times`) / the asking price, rounded, picks one of Common's lines 384–390 (counting from 0), from "This is highway robbery!" up, past 6 the last.

Buying or taking the first potion sets flag 3612 and shows the potion help (`Trade.NoteFirstPotion`): the barter window fires `item.gained` about each stack it gives the party, and the base plugin's trigger on that, for a potion while 3612 is clear, does both ([events](events.md#the-base-plugins)).

The shop's window is in [ui](pause-menu.md#the-shop).

## Containers

### Container kinds

A container names its kind, a record a mod can add to. 1.0's eight are numbers its code tests (`MapObjectUse.Loot`, `0x800105EC`; `0x80010F00`, whether it's there):

| `aidyn:containerkind/` | `stays` | `harvest` | `sound` |
| --- | --- | --- | --- |
| 0 to 3: Chest, Sack, Crate, Barrel | Yes: once opened or destroyed, its model stays and shows that. With nothing in it, it can't be used | | One each |
| 4 to 6: Herb, Spice, Gem | No: its model is there only while it is | What it gives, which makes it a **source**: its lock, trap and loot aren't read | |
| 7: Loose item, loot with its own model | No | | |

`sound` plays as it's opened or harvested. 1.0's table has one for kinds 4 to 7 too (`0x0729`), which it never plays.

### Using one

`Container` is a container as it is in the world (`loot_func`), with its kind. Using it:

1. Once its opened or exploded flag is set, it's gone. (Without an opened flag, it's remembered for 10 map loads: [saves](saves.md#map-objects-memory).)
2. A **source** gives its kind's `harvest` (a herb source herbs, a spice source spice): its count, which the map holds as gold, times the Ranger's share, truncated to a byte and at least 1. The share is rolled as the chunk's objects are set up: the best Ranger's Intelligence + Ranger × 7, times d100 / 100, from 0 to 1 (`Party::HarvestSkill`; Ranger's `harvest` check). So the Ranger skill brings the count up to the source's own.
3. A **trap** comes first. Disarming it (`Party::DisarmSkill`, Mechanic's `trap` check): the member with the highest modified Mechanic above 0, the first on a tie, among those with the Stamina it costs (10 less their level, at least 1), rolls d100 against Intelligence × 4 + Mechanic × 10; passing, they pay, and the step must reach the trap's level. With no such member it fails. Who tries is the game's choice, not the player's: the trap's menu offers only Disarm and Exit ([map objects](map-objects.md#containers)), so a player lets a trap go off only when the party's mechanic fails the roll, or when no member with Mechanic has the Stamina. In Shamsuk's Tower, in the playthrough bot's game, the mechanic is Niesen (Mechanic 6, Intelligence 30: d100 under 180 always leaves a step of 4 or more), so its trap of 4 at EhudUnder O05/115 goes off only once his Stamina is spent below 4, and then Brenna (Mechanic 5, Intelligence 14) fails it 56 times in 100. Failing sets it off ([the explosion](map-objects.md#containers)): the container is destroyed with what it held, its exploded flag set, and each living member takes the trap's level × d4 (the explosion record's `trap`) from Endurance, down to 1 (a first d4 giving less than 2 gives 1; otherwise a second d4 counts). A trapped door works the same.
4. A **lock** next. Picking it (`Party::Lockpicking`, Thief's `lock` check, whose maker and Stamina it takes) needs no roll: the best thief, dead or not, can pick a lock below their Thief level counted up to 10, for 10 less that in Stamina, at least 1. Locks of 10 or more can't be picked. The messages tell how far beyond the thief it is: 0–2 levels past their level, 3–5 or more. The 10, 3 and 6 are the skill's `checks.lockLevels` ([skill checks](characters.md#skill-checks)).
5. **Opened**, it sets its flags and rolls its loot table, if it has one, which replaces its own gold: gold rolled between the bounds, times `lootGoldMultiplier` (1.0's doubling); a reagent, spice, herb or gemstone picked before its chance is rolled; then the drops. Then it adds the item it always holds. With no items it gives the gold alone; otherwise the loot window opens with the gold already given.

Picking and disarming last until the chunk is loaded again, but each leads straight to opening.

The **loot window** (`LootWindow`, and the menu over it, [ui](pause-menu.md#the-loot-window)) takes a stack at a time, as many as the party's stack has room for, each new stack with the pile's battery and charges. The party can drop what it carries, which is lost, unless it's worth less than `leastSale` at half price, or it's worn. It can't close while it holds a must-take item. `Container.Contents` and `Container.Reagent` give what opening and harvesting give without setting the flags, for the editor.

## Crafting

The skills used from the pause menu, each a skill's action ([skill actions](characters.md#skill-actions), [characters](characters.md#skill-actions); in a battle the Healer's two are combat's, through the same `SkillActions.Use`). A check here rolls d100 against a bonus, and a roll below it gives the step for what's left (`gSkillCheck`); some cost Stamina only when they pass. A recipe is made by the skill it names, whose action's `craft` says the manner, `Potion` or `Armor` (`Crafting.Offered`, `Make`, `Brew`, `MakeArmor`), by the skill's `craft` check ([skill checks](characters.md#skill-checks)), made by the member the menu picked. A mod's crafting skill gives itself a craft action and names itself on its recipes. The rows below are the base plugin's.

| Task | Offered | Check | Cost | Result |
| --- | --- | --- | --- | --- |
| **Alchemist**: a potion (`Potion`) | Recipes up to the modified Alchemist | Intelligence × 3 + Alchemist × 6 | The reagents, whatever happens | One potion if the step reaches the recipe's (0 for all) |
| **Mechanic**: armor (`Armor`) | Recipes up to the base Mechanic, whose hide the party has | (Mechanic × 5 + Intelligence + Dexterity) × 2 | 5 less Mechanic Stamina, at least 1, on passing; the hide, whatever happens | The armor if the step reaches the recipe's |
| **Healer**: lay on hands | Another living member | None | 3 Stamina | Heals Healer × 2 + 5 |
| **Healer**: herbs | A living member | Intelligence × 4 + Healer × 11 | A herb, then 5 less Healer Stamina, at least 1 | Heals 4 × the step |
| **Healer**: restore | A living member's attribute damage has lowered | Intelligence × 2 + Healer × 5 | A herb, then 15 less Healer Stamina, at least 0 | Restores 2 × the step, up to its base value |

In the potions' manner nothing's brewed while the party holds 99, the ingredients go before the check, and a member whose modified level falls short of the recipe's fails after they're gone. In armor's the check rolls, and its Stamina is paid, before the hide is looked for, and the level isn't read again. A herb is used up even when the Healer hasn't the Stamina.

The pause menu's popups for these, and what they say, are in [ui](pause-menu.md#the-party-tabs-actions). The Mechanic's popup makes each recipe's own armor. What each says is its craft action's `text` ([skill actions](characters.md#skill-actions)): the Alchemist's messages say Flask for the flasks (its `flask` lines) and Potion for the rest.
