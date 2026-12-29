# Items and inventory (roadmap 2.3)

`HBHT.Core.Items`, and the party's side in `Party.Items.cs` (equipping, taking items for scripts, reading a scroll). The DB tables' layouts are in [db](../formats/db.md); the tables in code are read by `ItemTables` (`HBHT.Rom.Engine`). The menus are in [the pause menu](pause-menu.md).

- `ItemCatalog`: every item the rules can name (`Item`, over its one record) and the inventory's rules. `ItemInstance`: one held item, with its battery and charges.
- `Equipment`: what a character wears and wields, and what that does to the sheet.
- `PartyInventory` and `ItemPile`: the party's stacks, and a container's, beaten party's or shop's.
- `Potions`: drinking. `Shop` and `LootWindow`: the barter and loot windows. `Containers` and `Container`: locks, traps and loot. `Crafting`: making recipes, by the manner of their skill's craft action ([skill actions](characters.md#skill-actions), [characters](characters.md#skill-actions)); the Healer's tasks are `SkillActions`. The checks of locks, traps, the harvest and crafting are the skill records' ([skill checks](characters.md#skill-checks), [characters](characters.md#skill-checks)).

The original's files these port: `item.cpp`, `generic.cpp`, `armor.cpp`, `weapon.cpp`, `entity.cpp` and `party.cpp`, the inventories, the barter widgets, `chestdb.cpp`, `lockpick.cpp`, `trapmenu.cpp`, `potionCraft.cpp`, `Armorcraft.cpp` and `HealMenu.cpp`.

## The records

Each type's fields are its declaration in `HBHT.Plugins.Records`; what follows is what the declarations don't say.

- **Items** (`aidyn:item/…`) are one type for weapons (`0x07…`), body armor (`0x05…`), shields (`0x06…`) and everything else, potions among them: the key is the original's `ItemID`, whose high byte is the `kind`. One type means the inventory, shops, loot and `Battle.ExperienceValue` look up one record whatever the item, and a mod can give a sword a spell or a ring a requirement on any stat from the same fields. What only a weapon has is grouped under `weapon` (`WeaponStats`), which a `Weapon` must have and no other kind may: grouped so a ring shows no weapon fields, and because a weapon's `damage` (its dice) isn't the worn `damage` every item has. The equip slot stays the `ItemKind` enum, since the menus are laid out per slot.
  - **`requirements`** are base values: `Entity::canEquipWeapon` (`0x8006EF84`) and `Entity::GearMinStatCheck` (`0x8006F050`). A weapon also needs its weapon skill above 0.
  - **Armor's Dexterity** is a negative `bonuses.stats` entry on Dexterity, as 1.0 adds it, a modified-only add like any stat bonus (`Stats.AddModdedOnly`, `0x8007B498`); its Stealth is a `bonuses.skills` entry on Stealth. Both are signed: penalties, or Stealth bonuses on leathers. Gear's stat byte is tested against `0xFF`, not for nonzero (`ItemInstance::InitGear`).
  - **Potions aren't in the item DB.** Potion *n* (`aidyn:item/0x10nn`, the original's `PotionEnum` *n*) is named by line *n* of its own string table and priced by a table in code (`potion_prices`); all share one icon. The core knows them only by their records, so a plugin's potion is drunk or thrown as the base game's are; what each does, and when it can be drunk, are [magic](magic.md#potions-and-flasks)'s. The two refusals, "cannot be used right now" and "cannot be used in Trek mode", are C strings in code, which the importer reads onto the inventory record.
  - **What the code keeps about one item is on it** (`weapon.missile`, `weapon.strikesInMelee`, a flask's `aiSpread`, `refused`, `becomes`, `keptAfterBattle`), rather than in lists on the combat, inventory and magic records, because a list is replaced whole when patched, so two mods each adding to one would conflict.
- **Traits.** `keptApart`: a slot of its own rather than one of the 128 general ones (reagents, hides, scrolls, potions, the key items and 13 unique pieces of gear). `mustTake`: loot can't be left behind while it holds the item (21 quest items and keys).
- **Loot tables** (`aidyn:loot/0x08…`): 1.0 has six drops a table, of which only the first two have a count of their own and the rest give one (`Combat.RollChestItem`, `get_chest_loot`); the importer writes those counts where they aren't 1 and leaves out the empty drops, whose chance is 0 in every table. A drop whose count is one number draws nothing from the random numbers.
- **Shops** (`aidyn:shop/n`, by position in the shop DB), one to a keeper ([below](#shops)): a priced slot is stocked only when its third byte is nonzero; the three extra slots sell at the base price.
- **Recipes** (`aidyn:recipe/0`–`19`): the Alchemist's 15 potions, then the Mechanic's 5 pieces of armor. The Mechanic's table names hides and armor by DB position, not ID.

`PluginSet.Validate` refuses what can't play (`TradeRules`). What stays the engine's: the equip slots, two rings and three scrolls, which the menus are laid out by; a pile's 64 stacks; the seven lines of an appraisal; and that a trap leaves everyone a point of Endurance, since trek has no game over.

### What hangs

An item with `hangs`, the port's own, hangs upright from the hand by its model's origin: it goes where the hand does, faces as the body does, and sways. No base item has it, and all of those turn with the hand, as in 1.0. Held at a `scale`, it's sized about that same origin, and hangs and sways as it does at its own. It's for wherever a body holds something, a cut-scene, an errand and a battle (`BodyView.Hold`), but not for what flies.

The sway (`Sway`) is a weight on a cord of half a unit, stepped a tick at a time from where the hand is, and it's drawn alone: nothing in the game reads it. The walks swing an arm by up to half a unit, which would throw a real bucket about, so a fifth of the swing is shown, and 12° at the most.

A body holds a model and not an item, as 1.0's attachments do, so it's the model that's asked (`HangingItems`): of two items with one model, both hang if either does.

### How it's gripped

An item's `grip`, the port's own, is how a model with fingers closes its hand on it. No base item has one: it's worked out from what the item is and how its model lies ([grips](../formats/actors.md#grips)).

## Equipment

A character (`Character.Equipment`) wields a weapon and wears body armor, a shield and up to 12 pieces of gear. Equipping applies what an item does to the sheet, and taking it off undoes it (`Entity::ApplyEquipment`, which applies the item's own stat bonus when it isn't given one).

- **Stats.** A bonus changes the modified value; Endurance's changes the base value too, so it raises maximum hit points. A bonus that would take Endurance to 0 or below leaves it at 1, as one to the Level does while Endurance is at 0. Taking a bonus off is bounded the same way, so the base can drift: taking off +5 Endurance with 3 left subtracts 2. What 1.0 has as a bonus to Stamina isn't applied: it's the item's `battery`, which a spell's cost draws on before the caster's Stamina (weapon, armor, shield, then gear) and camping refills by the fraction it heals (`Entity::EquipStamina`, `ItemCampStamina`).
- **Skills.** A bonus applies only while the base level isn't 0 (`Entity.ApplyItem`, `0x8006F2A8`), but for the kinds the inventory's `skillBonusesApplyUnlearnt` lists, body armor and shields: 1.0 adds armor's Stealth whatever the level (`Skills.AddModifiedNotify`, `0x8007A6EC`), and the list keeps that as data now that armor's Stealth is a skill bonus like any other. When a skill goes up from 0, what's worn adds its bonus then, each worn item's amount, but for those kinds, which count already (`Character.TrainSkill`). 1.0 does so only at a trainer (`WidgetSkillTrain::Purchase`), and not for a weapon skill or the shield, which nothing of its gear adds to; the port does it however the skill rises, or taking the thing off would leave it short.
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

## The inventory

The party's (`PartyInventory`, the original's name too) holds each item as one stack, up to 99, in the general slots or its own (`keptApart`, above). A new stack takes the quantity it's given, uncapped; only adding to a stack caps it. A key item sets its region flag and its held flag when first gained, and clears the held flag when the last is taken. The Aspect potion becomes a Healing potion as it's gained.

Loot and shop stock are a **pile** (`ItemPile`, the original's `GenericInventory`) of up to 64 stacks, which refuses the Cyclops Club.

**Scripts** (`IScriptWorld`): an item is the party's if it's carried or equipped (`Party.HasItem`, the original's `Party::hasItem`), and taking one takes it from the inventory, or else destroys the first that's equipped (`Party.TakeItem`). Both look at gear only in the first slots as many as are worn, so a piece past a gap left by one taken off is missed.

## Shops

A script's shop command opens the shop of whoever is speaking (`Shop.Open`, the original's `InitShop`, which takes the first of theirs; no keeper has two, in either version or the two ROM hacks). **A keeper runs one shop** (`ShopIndex`, `plugins.ShopOf`): of two that name one keeper, the one the earlier plugin gave them is theirs, and `Validate` refuses the later, blaming the plugin that last set its `shopkeeper`. A mod changes what a keeper sells by patching their shop's `stock`. Its stock is a pile with one stack of each item at the item's price × the slot's multiplier, in whole gold; an item listed twice is one stack whose price is multiplied again. Shops never run out.

**The barter factor** is set as the window opens (`Party::Barter`): the shopkeeper's Merchant level, as their record has it, less the party's best, × 0.05. The shopkeeper's Intelligence is unused. Who barters, and for what, is the Merchant's `barter` check ([skill checks](characters.md#skill-checks)), and the shopkeeper's level is in whichever skill has it: in 1.0 the living member with the highest modified Merchant above 0, the later on a tie, for 15 less that in Stamina; if they can't pay it, the party's counts as 0. Shopkeepers have 0 to 10. One without the skill counts as 0, which only a mod can have; 1.0 would take the 255 that says so for their level.

| | Price |
| --- | --- |
| Buying | the stock's price × (1 + factor) |
| Selling | the item's price × (1 − factor) × ½ |

Both are worked in single precision and cut to whole gold (`WidgetInvShop::GetGoldPrice`). An item that would sell for less than `leastSale`, 2 gold, is refused; that's the only sell filter, and it's what keeps key items (price 0) out of shops. Equipped items must be taken off to sell. Selling offers 1, 5, 10 and 20 below what's held, and all; the shop doesn't take what it buys.

**Prices past 65,535 are whole**, the user's choice ([ADR 0018](../adr/0018-the-port-fixes-bugs-and-sets-enhancements.md)). 1.0 keeps the stock's price to 16 bits (`Shop.Open`, `0x80050C0C`: the `sh` at `0x80050DBC` and `0x80050DD0`) and what it asks or pays too (`Shop.Price`, `0x800357A0`: the `andi` at `0x800358C0` and `0x800358D4`), and shows, checks and takes that, so a price past 65,535 loses 65,536. Four stocks are dear enough, and only to buy: the most any item sells for is 28,000.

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
3. A **trap** comes first. Disarming it (`Party::DisarmSkill`, Mechanic's `trap` check): the member with the highest modified Mechanic above 0, the first on a tie, among those with the Stamina it costs (10 less their level, at least 1), rolls d100 against Intelligence × 4 + Mechanic × 10; passing, they pay, and the step must reach the trap's level. With no such member it fails. Who tries is the game's choice, not the player's: the trap's menu offers only Disarm and Exit ([map objects](map-objects.md#containers)), so a player lets a trap go off only when the party's mechanic fails the roll, or when no member with Mechanic has the Stamina. Failing sets it off ([the explosion](map-objects.md#containers)): the container is destroyed with what it held, its exploded flag set, and each living member takes the trap's level × d4 (the explosion record's `trap`) from Endurance, down to 1 (a first level × d4 under 2 gives 1; otherwise a second roll counts). A trapped door works the same.
4. A **lock** next. Picking it (`Party::Lockpicking`, Thief's `lock` check, whose maker and Stamina it takes) needs no roll: the best thief, dead or not, can pick a lock below their Thief level counted up to 10, for 10 less that in Stamina, at least 1. Locks of 10 or more can't be picked. The messages tell how far beyond the thief it is: 0–2 levels past their level, 3–5 or more. The 10, 3 and 6 are the skill's `checks.lockLevels` ([skill checks](characters.md#skill-checks)).
5. **Opened**, it sets its flags and rolls its loot table, if it has one, which replaces its own gold: gold rolled between the bounds, times `lootGoldMultiplier` (1.0's doubling); a reagent, spice, herb or gemstone picked before its chance is rolled; then the drops. Then it adds the item it always holds. With no items it gives the gold alone; otherwise the loot window opens with the gold already given.

Picking and disarming last until the chunk is loaded again, but each leads straight to opening.

The **loot window** (`LootWindow`, and the menu over it, [ui](pause-menu.md#the-loot-window)) takes a stack at a time, as many as the party's stack has room for, each new stack with the pile's battery and charges. The party can drop what it carries, which is lost, unless it's worth less than `leastSale` at half price, or it's worn. It can't close while it holds a must-take item. `Container.Contents` and `Container.Reagent` give what opening and harvesting give without setting the flags, for the editor.

## Crafting

The skills used from the pause menu, each a skill's action ([skill actions](characters.md#skill-actions), [characters](characters.md#skill-actions); in a battle the Healer's two are combat's, through the same `SkillActions.Use`). A check here rolls d100 against a bonus, and a roll below it gives the step for what's left (`gSkillCheck`); some cost Stamina only when they pass. A recipe is made by the skill it names, whose action's `craft` says the manner, `Potion` or `Armor` (`Crafting.Offered`, `Make`, `Brew`, `MakeArmor`), by the skill's `craft` check ([skill checks](characters.md#skill-checks)), made by the member the menu picked. A mod's crafting skill gives itself a craft action and names itself on its recipes. The base plugin's tasks, checks and costs are in [characters](characters.md#skill-actions).

In the potions' manner nothing's brewed while the party holds 99, the ingredients go before the check, and a member whose modified level falls short of the recipe's fails after they're gone. In armor's the check rolls, and its Stamina is paid, before the hide is looked for, and the level isn't read again. A herb is used up even when the Healer hasn't the Stamina.

The pause menu's popups for these, and what they say, are in [ui](pause-menu.md#the-party-tabs-actions). The Mechanic's popup makes each recipe's own armor. What each says is its craft action's `text` ([skill actions](characters.md#skill-actions)): the Alchemist's messages say Flask for the flasks (its `flask` lines) and Potion for the rest.
