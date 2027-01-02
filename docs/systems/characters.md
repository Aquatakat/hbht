# Characters (roadmap 2.2)

`HBHT.Core.Characters`: `Character` (the sheet, with its effects in `Character.Effects.cs`), `CharacterStats` and `CharacterSkills`, `CharacterRules` (the records' numbers: caps, prices, experience), `Training`, `Party` (the slots, the gold, the checks; its items in `Party.Items.cs`, [items](items.md)) and `CharacterSaves` (a sheet to and from a save, [saves](saves.md)). The entity DB's layout is in [db](../formats/db.md).

They port the original's `CharStats` (`stats.cpp`), `CharSkills` (`skills.cpp`), the sheet's hit points and experience (`entity.cpp`, `entityInfo.cpp`), the party's checks (`party.cpp`) and the training screens (`StatTrain.cpp`, `SkillTrain.cpp`, `WidgetSpellTrain.cpp`). The price functions and tables are the same in 1.0 and the debug build.

## The records

Each type's fields are its declaration in `HBHT.Plugins.Records`; what follows is what the declarations don't say.

- **Entities** (`aidyn:entity/0x…`): the entity DB's 221 (`0x02xx`) have a sheet. The original's dialogue entity table's 37 (`0x14xx`: signs, animals, passers-by) are entities with no sheet, which talk and walk but can't fight or join, each noticing the party at 10 (`EntityRecord.DialoguePerception`), and none of them a trainer. Four of them are an entity too, Cadme (`0x1404`, entity `0x02DD`), Pochanargat (`0x1406`, `0x0224`), Tamberlain (`0x1418`, `0x0214`) and Xibid (`0x1419`, `0x02DB`): the import merges each into its entity, whose body and portrait win, and points every reference at it (`DbRecordIds.Twins`). One person is one record, so a cut-scene can't start with a body that isn't the speaker it names.
  - A sheet's attributes and skills are keyed by record ID, so a mod gives its characters levels in its own stats and skills ([below](#a-mods-own-stats-and-skills)); one a sheet leaves out takes its record's `starts`, and a skill left out with no `starts` can never be learnt. Resistances are in the ROM's order, which Sense Aura shows the first two of.
  - `learns` is the whole list of schools whose spells it may learn in place of its school's ([training](#training)); no base entity has one.
  - `weapons` names the original's three slots (`Entity::EquipFunc0`–`2`). Abrecan, Baird, Becan, Keelin and Sholeh join with one weapon and fight with another. `combat` holds what combat's code keeps about one entity; [combat](combat.md) has where each is in the original.
- **Spells**: their training cost is the ROM's byte × 50 (`TempSpell::Init`).
- **Stats** (`aidyn:stat/0`–`6`): the caps and costs are `base_stat_cap`, `modded_stat_cap` and `stat_multiplier`. The Level has no description or cost: only experience raises it. Strength's `tiers` (4, 9, 17, 24, 28, 32, 36, 39) are read from the ROM at `0x800E0C30`, the values a melee blow's extra dice step at ([combat actions](combat-actions.md#an-attack)); Dexterity's `turns` and `field` from `0x800E0C20` ([combat](combat.md#a-turn)). A mod can give any stat tiers.
- **Skills** (`aidyn:skill/0`–`11`) and **weapon skills** (`aidyn:weaponskill/0`–`10` by weapon class, `11` the shield): there's no `WeaponClass` enum, so a weapon names its weapon skill. The caps are `SKILLMAXBASE` and `SKILLMAXMOD`. The six monster weapon classes cost nothing and have no description; the shield's name and cost (500) are literals the importer carries. `strikesInMelee` is `Weapon.AllowsMelee` (`0x8007B730`: Breath and Spit).
- **Progression** (`aidyn:progression/0`): the thresholds are `EXP_TNL`, levels 0–40.
- **Schools** (`aidyn:school/0`–`5`): the icons are `Spell.SchoolIcons` (`0x800DEFC0`); the names are the port's, as the game never shows one. `undispellable` (the unschooled) is the port's rule for what a mod could write: 1.0's dispel (`Battle.Dispel`, `0x80071CD8`) picks its school from the spell's own number and never names 4. `spellbook` is the order a member's spellbook keeps after the unschooled as a save loads (`CharacterSaves.SpellOrder`).

The tables are read from the code segment for each ROM version, and the literals are carried as facts from the code.

## Sizes

How large somebody is, their head and what they hold, has one place it's asked for, `Sizes.Of` (`GameState.Sizes`), which gives their body's record with the sizes worked in. All that follows from a size (the collision radius, the step, the height, the camera's measures) is worked out of that record, so none of it can disagree.

- **A record's own** are `body.scale`, `body.headScale` and `body.heldScale`, a multiple each and 1 when left out. A mod gives a character a large head by `headScale` and nothing else.
- **`body.size`** changes them as the game goes: `scale`, `head` and `held`, for an `entity` or, with none, for everyone. Someone's own and everyone's multiply, over the record's. With `toggle`, a size that's already as asked goes back to 1. It sets what it names and leaves the others, and it's in the save ([saves](saves.md#the-format)).
- **Who takes them:** the player, wanderers and a cut-scene's actors, those who are there already too, who are fitted again when `Sizes.Version` moves (`Body.Fit`), and a battle's combatants as they're made, which is why the op isn't for an event inside one.
- **A head** grows about the neck's pivot, which is found as [turning it](../formats/actors.md#heads) finds it, so whoever's head can't be found keeps theirs. The size goes on after the turn (`ActorAnimator.SizeHead`).
- **What's held** is drawn by the body's `HeldScale` times the size `actor.hold` gave it (`BodyView.Hold`).

A small body also walks a small step, as the animation's root motion goes by its scale, in 1.0 too: `!flea`'s Alaron covers a quarter of the ground.

## A character sheet

`Character` is the original's `CharSheet`: stats, skills, experience, aspect, school, True Name, heavy, protection, damage and a spellbook. `Character.Create` builds one from an entity record (`Entity::Init`), with its experience at its level's threshold, as a joining party member's is. The sheet keeps that record and reads its aspect, school, heavy and sole weapon from it, so a loaded sheet takes the record now installed, not the one it was saved under; its True Name is the save's, or for a save without it the record's or its flag's. Stats and skills are held by record ([below](#a-mods-own-stats-and-skills)): every stat, skill and weapon skill the installed plugins have, the original's and a mod's alike. Whether a character can learn a spell, for a scroll and a trainer alike, is `Character.CanLearn`. Equipment is in [items](items.md); the effects of spells, potions and worn enchantments, up to 15 spells' and seven potions', and how they age, are in [magic](magic.md#effects-on-a-character).

**Stats** (`CharacterStats`) are held four ways, as bytes that wrap as the original's do:

| Ours | Original | What it is |
| --- | --- | --- |
| Trained | `Base` | What the entity started with, raised by training and levels. Saved. |
| Current | `health` | Trained, less damage and plus healing. Saved. |
| Base | `magicMod` | Trained, plus what spells and potions raise the base by. The sheet shows it, and maximum hit points count it. |
| Modified | `Modded` | Everything: damage, spells, potions and gear. What rules read. |

Base values read capped at the base cap, and modified ones at the cap and at least 0. Some enemies start above the base caps, such as 120 Stamina; they read as 90, but the excess counts in the modified value. Raising a stat tests the cap unsigned, so an amount that would take it below 0 raises it to the cap instead (`CharStats::AddBase`). The original also tries to write the party's best stats and skills into flags whenever one changes, and never manages ([flags](flags.md#the-engines-numbers)).

**Hit points** are Endurance, Stamina and Level together. The maximum is their base values summed, and the current their modified ones, up to the maximum; both are bytes. Damage (`TakeDamage`) takes the Level's points first, then Stamina's, then Endurance's. What skills and spells cost (`DrainStamina`) takes Stamina, then Endurance, but never the Level. Healing restores Endurance, then Stamina, then the Level. So a character can be at full Endurance with no Level points left. Camping heals a fraction of the maximum, truncated, up to what's missing.

**Skills** (`CharacterSkills`) are held as a base and a modified level, as signed bytes. A base of −1 can never be learnt, and gear doesn't change it. Base levels read capped at 10, and modified ones at 15 and at least 0; armor can take Stealth below 0. Training a skill adds to the modified level what its capped base gained, so a base already over 10 gains nothing.

**Experience.** An award is multiplied by 1.5 and truncated, and goes both to what the character can spend and to its total (`Entity::AddExp`). The level is the last whose threshold the total has reached, up to 40, and a level raises the Level stat, with its hit points. An entity's reward byte is worth 50 before the award, so 75 in all.

## A mod's own stats and skills

A character holds every stat, skill and weapon skill record the installed plugins have, keyed by record ID, and a mod's play as the original's do: they're checked, offered, trained, shown and saved. `Stat` and `SkillId` name one by its record (`Stat.Of`, `SkillId.Of`); `CharacterRules` lists them, the original's first in 1.0's numbers (stats 0–6; skills 0–11, weapon skills 0–10, the shield), then a mod's ordered by ID, its namespace and then its key, numerically where the key is a number. The original's are always where 1.0 numbers them, so the engine's reads of them index straight in, and a mod's are found through the rules. A stat or skill no plugin has reads as 0 and can't be learnt, and nothing changes it.

- **Where a sheet starts.** An entity's sheet lists its levels by record. One it leaves out starts at the record's `starts`: a stat's 0 unless it says, a skill's never learnt unless it says, as 1.0's −1 is. So a mod's skill with `starts: 0` can be learnt by everyone, the party's members among them, with no patch to every entity, and a mod's stat with `starts: 10` gives every creature 10. Validation refuses a `starts` below 0 or past the record's base cap. Loading a save made before the mod was installed takes the record's start for what the save doesn't name.
- **What the engine names.** Some rules are about one stat or skill, and the core names the original's for them, as [hardcoded content](../hardcoded-content.md#what-the-engine-names) lists: hit points are Endurance, Stamina and the Level; Stamina is what skills and spells cost; experience raises the Level; Wizard gates learning spells and caps a cast; the shield skill lets a member carry a shield. Everything else names a stat or skill by record, so a mod's counts wherever a record names it: a skill's checks and actions, hitting's terms, the turn order and field, the AI's clever style, an item's requirements and bonuses, a spell's or potion's effects, a script's or trigger's checks, the camp ambush and the sneak, and a cast's and a resist roll's weights ([magic](magic.md#casting)), which name their stats by record as maps.
- **The menus** list the original's stats and skills first, in 1.0's numbering, and a mod's after them (the stats six at a time, [pause menu](pause-menu.md#the-party-tab)), rather than sorting by name: 1.0's order is its numbering, alphabetical in English but not in every language the ROMs come in, so the base game's lists stay 1.0's in every version. A skill's icon is its record's; a weapon skill has none.
- **Training and levelling.** A mod's stat with a `trainingCost` is trained after a battle with the six; one without is the Level's kind, raised by nothing in the engine but a record's effects. Levelling raises the Level alone, as in 1.0, so a mod's stat grows only by training and effects.
- **An item's requirements** are every stat its `requires` names: the base value must reach each. The two the original checks say their own line (Strength's and Intelligence's, Common 100 and 101); another, a mod's, the general one (96), so the item's C-down details list each as "Min. " and its name. A weapon skill the member hasn't says the general one too, and the details name the skill.
- **Saves** keep each stat's trained and current values and each skill's base level by record ([saves](saves.md#the-format), format 3). The original's Controller Pak saves hold the original's alone, and a mod's are left at their record's start when one is read, or left out, and said, when one is written.

What a mod's stat *does* is what the records that name it say. Nothing in the engine reads a stat no record names: a mod's Charisma is shown, trained and saved, and plays in the formulas, checks, requirements and effects that name it.

## Training

`Training` is the three training screens' `Confirm` and `Purchase`. A quote is the price in experience and gold, or why it's refused, with the original's order of checks.

- **After a battle**, with no trainer, a character spends experience alone on its attributes, on the skills it's above level 0 in, and on the spells it knows. A skill at 0 isn't offered, so it has to be started at a trainer.
- **Nowhere else.** The Party tab lists the same stats, skills and spells, but A on them trains nothing: on a skill it opens the skill's crafting, and on a stat or a spell it does nothing (`PartyMenu.Accept`). So experience won waits for the next battle won or a trainer, and a weapon skill also rises on its own in battle, from a hit's roll ([combat-actions](combat-actions.md#an-attack)).
- **At a trainer**, the character raises what the trainer teaches: the trainer's skills above 0, and spells, up to the trainer's own level of each. A mod's trainer with no sheet teaches from the sheet of the entity it trains as (`trainsAs`). `Trainer.Of` builds the trainer from the keeper's sheet or that one, or none when there's neither, and then the conversation just ends: Fyrsil, whom 1.0 has teach as STUG02 by reading the wrong table, which the port doesn't keep ([pause menu](pause-menu.md#training)). Experience costs 80% (in single precision, truncated), and gold (n + 1) × 40 for raising level *n*, or 200 from level 0 or for a new spell. Oriana charges no gold (`trainsFree`). Attributes aren't offered.
- **Prices in experience** are (n + 1)² × the cost for raising level *n*, for stats, skills and spells alike.
- **The window** at a trainer is in [ui](pause-menu.md#training), with what its lines show.
- **Spells.** A character whose Wizard can never be learnt can't learn spells. A new spell needs the character's base Wizard at least the spell's, then a school it learns (`Character.CanLearn`; 1.0 inlines both tests in the same order, `Party.ReadScroll` `0x80075F30`–`0x80075FAC` and `Training.TrainSpell` `0x80039700`–`0x80039780`): those its sheet's `learns` lists, or with none its own and the unschooled's (school 4), or any school's for one whose `learnsEverySchool` (Chaos, school 0). `learns` is the whole list, so someone who learns Elemental and Naming but not the unschooled's spells lists the two, and one who should keep the unschooled's lists `aidyn:school/4` too. Validation refuses a school no plugin has. Spells stop at level 10. The first spell learnt sets flag 3611 and shows help: `TrainSpell` says whether the spell is new, the training window fires `spell.trained` about it if it is, and the base plugin's trigger on that does both while 3611 is clear ([events](events.md#the-base-plugins)).

## What raises a sheet

Besides training, levelling and a weapon's own improvement, a script, a trigger or a mod's Lua raises a sheet for good with four ops: `character.raiseStat`, `character.raiseSkill`, `character.raiseSpell` and `character.raiseProtection` (`ScriptOp.CharacterRaise`, carried out by `Character.Raise`; [where each may run](events.md#inside-a-battle), [in Lua](lua.md#characters)). Each takes exactly one of `by`, how much, and `to`, what it's to reach. Nothing is lowered, and no experience or gold is spent. With no `entity` it's the party's leader's, or on `combatant.joining` the joining enemy's.

- **A stat** goes up as 1.0's `Stats.AddTrained` does: trained, base, current and modified together, up to the base cap. Endurance, Stamina and the Level bring hit points. A member's Level is refused, since the next experience gained would set it back: `party.addExperience` raises it. `to` is against the base the sheet shows.
- **A skill** goes up as `Skills.AddSkillBase` does, base and modified together, up to the base cap. One that can't be learnt stays so. One raised from 0 gains the bonus of what's worn, which passed it over as it went on (`Character.TrainSkill`, the trainer's way too).
- **A spell** goes up to the most a spell can be trained to (`spellMaxLevel`, 10). One they don't know is taught, as though they knew it at 0, whatever their school and Wizard.
- **Protection** is the one number the sheet keeps, their own and what's worn together, up to 255.

## The party

`Party` holds four slots, Alaron first, and the gold. Members are packed to the front when one leaves. It answers scripts' questions (`IScriptWorld`):

- **Best, worst and a member's stat** read modified values. The average level reads modified Levels, so damage lowers it.
- **The member best at a skill** is the one with the highest modified level, the later on a tie, dead or not; a member at 0, or who can't learn it, still counts. Only an empty party has none.
- **Skill checks** for scripts (`Party::SkillCheck`, a script's `check.skill`) give 0 to 21: each skill's `script` check ([skill checks](#skill-checks)).

## Skill checks

1.0 checks skills in a dozen functions; the port carries them all as one feature on the skill records (`SkillCheckRules`, held by `CharacterRules.Checks`). A skill's `checks` has a check for each use the engine asks for: `script`, `lock`, `trap`, `harvest`, `secretDoor`, `craft`, `ambush`, `barter` and `appraise`. The engine asks the first skill in the rules' order with the use (the original's in 1.0's numbers, then a mod's, [below](#a-mods-own-stats-and-skills)); a recipe's craft check is its own skill's.

A check (`SkillCheck`) says who makes it, the total they make it with and the Stamina it costs:

- **Who** (`SkillCheck.Who`, `SkillCheckRules.Maker`): `MostSkilled`, the member with the highest modified level, the later on a tie, dead or not (`Party::GetMostSkilledMember`), so a member at 0 or who can't learn it still counts and only an empty party has none; `Able`, the highest above 0, the first on a tie, who has the Stamina it costs at their level (`Party::DisarmSkill`, `Party.BattleAmbushRoll`); `Best`, whoever's total is highest (`Party::SecretLock`); `Party`, the party together, each stat its best value and the skill its best level, or with `summed` everyone's added, each a byte; `Chosen`, whom the menu picked. `living` counts the living only, and `needsSkill` makes no one of a maker at level 0.
- **The total**: the skill's modified level × `perLevel`, each of `stats` (by stat ID) × its weight on the modified value, and `plus`, as 16 bits. 1.0's products are written expanded: Mechanic's (Mechanic × 5 + Intelligence + Dexterity) × 2 is `perLevel` 10 with Intelligence 2 and Dexterity 2; armor's masks the sum to 15 bits before doubling, which leaves the doubled 16 bits as they are.
- **The roll**: a d100. Below the total, the margin goes through the step table to a step; at or over it, 0. An `inverted` check's step is the roll's less the total instead, which never fails, and a high total gives a low step: 1.0's way for most skills' script checks. A `secondRoll` takes a first step under its `from` as its `below`, and from there rolls again, and the second counts.
- **The Stamina** (`stamina`): `flat` less the level × `perLevel`, at least `least`, paid `OnPass` (a maker who then can't pay fails, `Party::DisarmDamage`) or `First` (none, and nothing is rolled). The party together pays none, and `PluginSet.Validate` refuses Stamina or `summed` on such a check.
- **The step table** (`steps` on the progression record; `gSkillCheck` at `0x800DA348`, `CodeTable.SkillSteps`, read by `Party.SkillCheckStep`, `0x80008654`): the least margin of each step, 1 below 26, then 2 from 26, 3 from 46, 4 from 62, 5 from 81, 6 from 96, 7 from 111, and one more every 11 up to 21 from 266. A strike's, a cast's and a resist roll's margins go through it too (`SkillCheckRules.Step`).

What each use does with the check is the engine's, and the base plugin's checks are 1.0's:

| Use | 1.0's skill | Who, total and Stamina | What it does |
| --- | --- | --- | --- |
| `lock` | Thief | The most skilled; max(10 − Thief, 1), paid as it's picked | No roll: it opens when the picker's level, counted up to `lockLevels.most`, less 1 reaches its level (`Party::Lockpicking`, [items](items.md#containers)) |
| `trap` | Mechanic | The able; Intelligence × 4 + Mechanic × 10; max(10 − Mechanic, 1) on a pass | The step must reach the trap's level (`Party::DisarmSkill`) |
| `harvest` | Ranger | The most skilled; Intelligence + Ranger × 7 | The total × d100 ÷ 100, held to 0–1, scales a source's count (`Party::HarvestSkill`) |
| `secretDoor` | Ranger | The best; Intelligence × 3 + Ranger × 10 | The step must reach the door's level (`Party::SecretLock`, [map objects](map-objects.md)) |
| `craft` | Alchemist, Mechanic | The brewer: Intelligence × 3 + Alchemist × 6, free. The armorer: (Mechanic × 5 + Intelligence + Dexterity) × 2, max(5 − Mechanic, 1) on a pass | The step must reach the recipe's ([items](items.md#crafting)) |
| `ambush` | Ranger | The able; Intelligence × 3 + Ranger × 10; max(1, 5 − Ranger) on a pass | The step moves the party's spawns ([combat](combat.md)); with no one, 2 and no draw |
| `barter` | Merchant | The most skilled of the living, above 0; 15 − Merchant, paid as the shop opens | No roll: their level less the shopkeeper's in the same skill moves the prices (`Party::Barter`, [items](items.md#shops)); with no one, or without the Stamina, it counts as 0 |
| `appraise` | Merchant | The best, dead or not; Intelligence + Merchant × 6 | No roll: the total goes through the inventory's `appraisal` (`Party::ApraisePrice`, [items](items.md#shops)) |

The camp ambush reads only a level, the camping record's `skill` ([camping](camping.md)). The `script` checks are mostly `inverted`, the maker's Intelligence and skill weighted as in the uses above; the ones that aren't plain:

- **Diplomat**: the living together, their best Intelligence × 3 + their Diplomat summed × 10 + 50. A first step under 3 gives 2; from 3 it's rolled again, and the second counts.
- **Loremaster**: the living together, their best Intelligence × 3 + their Loremaster summed × 6, not inverted.
- **Ranger**: the party together, the best Ranger × 10 + 80, inverted, so every check is step 1 (the roll less at least 80 leaves 20 at most).
- **Stealth**: none: 1.0's check is a stub, always 0.
- **Troubadour**: the most skilled's Troubadour + Dexterity × 3, not inverted; none at 0. `forgotten`: the script object doesn't remember it (`SKILL_Troubador` in `dialougSkillCheck`).

**A lock's levels.** Beside the `lock` check, the skill's `checks.lockLevels` says how far its picker reaches (`Party::Lockpicking`, `0x80078100`): `most`, the level a picker's skill is counted up to and the lock's level that's far beyond anyone, 10 (`0x80078158`, `0x80078194`); and how far beyond the picker the line says a lock is, by its level less theirs as a signed byte, 0 at their level: under `aLittle` (3, `0x800781C8`) "a little", under `definitely` (6, `0x800781D0`) "definitely", else "far" (Common 449, 450 and 448 in line 451). The lines themselves are the Common strings'. Validation refuses a lock check without `lockLevels`, `lockLevels` without a lock check, and a level below 0.

The importer writes them as facts (`SkillCheckFacts`) and reads the step table (`CharacterTables.SkillSteps`).

**A mod's own skill is checked as the original's are.** A mod can change any check, give a use to another skill, its own among them (a patch on both skills, as the original's comes first in the rules' order), give its own skill a `script` check for `check.skill`, or shorten the step table, which `PluginSet.Validate` holds to rising from 0. A check is fields rather than a formula because the shape differs between uses of one skill (Mechanic's script check, trap and armor checks weigh the same stats differently, and take different Stamina).

## Skill actions

What a skill lets a member do is on its record too (`SkillActions`): its `actions`, each offered in the battle's skill list (`Battle`, [combat actions](combat-actions.md#spells-potions-and-skills-in-a-turn)), the Party tab's popup of the skill (`Menu`, [pause menu](pause-menu.md#the-party-tabs-actions)) or both, with `actionsTitle` over the popup when it offers more than one. An action is used at someone (`target`: `Self`, `Ally`, `OtherAlly`), or crafts its skill's recipes (`craft`, [items](items.md#crafting)).

Used at someone (`SkillActions.Use`), in 1.0's order, the one the Party tab and the battle share:

1. Nothing's done, and nothing used, if its effects would do nothing for the target (`Needed`: a heal at full health, a restore of a stat that isn't hurt).
2. What it `uses` is taken from the inventory; without it, nothing's done (`Missing`). From here it's lost whatever happens.
3. Its check's Stamina, if paid `First`, is found; without it, it fails.
4. If an effect of it is barred in the battle (a heal in the Shadow's, [magic](magic.md#the-effect-vocabulary)), it's refused (`Barred`).
5. Its own `stamina` is found and paid; without it, it fails.
6. Its `check` (`Chosen`, the user) is made; a failure ends it. A pass's step is the effects' level; with no check, the skill's modified level is.
7. Its `effects` land through `EffectLanding`, as a spell's or a potion's do, at that level: `heal` with an `amount` heals that many hit points, `restoreStat` raises the chosen stat toward its base by its amount, never past it. It's done if a heal changed the hit points, counted from before step 2 (so a Healer at themselves counts the Stamina it cost, as 1.0's `Party::HerbHeal` does, and can report a loss), or a restore raised its stat.

The battle lists an action (`SkillActions.InBattle`) for a member whose modified level isn't 0, with its uses in hand and the Stamina its `offered` asks at their level; the Party tab lists the skill only at a base level above 0. A `performance` is the battle's alone ([combat actions](combat-actions.md#spells-potions-and-skills-in-a-turn)).

The base plugin's actions are 1.0's, written by the importer as facts (`SkillActionFacts`), their words the Common strings' and the combat menu's C strings:

| Skill | Action | Where, whom | Uses, Stamina, check | Effects |
| --- | --- | --- | --- | --- |
| Alchemist | Perform Alchemy | Party tab | the `craft` check | its recipes in the potions' manner |
| Healer | Lay On Hands | both, another living member | listed from max(1, 11 − Healer) Stamina; 3 Stamina, found after the bar | heals 5 + Healer × 2 |
| Healer | Heal With Herbs | both, any living member | a herb; listed from max(1, 5 − Healer); Intelligence × 4 + Healer × 11, max(1, 5 − Healer) paid first | heals 4 × the step |
| Healer | Restore | Party tab, any living member | a herb; Intelligence × 2 + Healer × 5, max(0, 15 − Healer) paid first | restores 2 × the step of Intelligence, Willpower, Dexterity, Endurance, Strength or Stamina, in that order |
| Mechanic | Create Armor | Party tab | the `craft` check; "You do not have the components to create any armor." with none to make | its recipes in armor's manner |
| Troubadour | Perform | battle, its user | (Troubadour × 5 + Intelligence) × 2, `passesAtTotal` | a `performance`: 3 Stamina, 1 a round, its side × (1.05 + 0.01 a step), the other × (0.95 − 0.01 a step) |

**What an action says** is its `text` (`ActionText`), each placeholder filled by the engine. The importer copies 1.0's lines, each `%s` and `%d` named for what 1.0's sprintf fills it with (`SkillActionFacts`):

- Common's strings: Lay On Hands' `done` 440 (`Party.LayOnHands` `0x800778A8`), Restore's 446 (`Party.Restore` `0x80077E50`, the target first), `notNeeded` 439 and 470 (`0x80077CA0`), `failed` 438; the crafts' `done` 456 and 464, `failed` 455 and 463, `missing` 457, `flask` 459, 458 and 460 by the recipe's kind (`0x800033C4`, `0x80003404`, `0x80003444`), and the Mechanic's `none` 461 (`0x800028F0`).
- The combat strings: the heal's `battleDone` `0x10` (`Combatant.ResolveHealer` `0x80065A10`) and `battleFailed` `0x1C` (`0x80065A78`); the performance's `battleDone` `0xCC` (`0x800665B0`), `battleFailed` `0xC8` (`0x80066340`, `0x800664EC`), `tooWeak` `0xC4` (`0x80066400`), `alreadyPerforming` `0xC0` (`0x80066398`) and `continues` `0xD0` (`TurnOrder.BeginTurn` `0x8006AAB0`).

A barred action says its bar's words ([magic](magic.md#the-effect-vocabulary)), and a heal's gain in the battle is the potions' line, both not the action's.

The engine keeps how each place carries an action out: the battle's aim at an ally in reach and sight, the Troubadour's prompt, the one-at-a-time rule, the notes over the head, a performance's stopping on damage or acting, the skill gained by use ([hardcoded content](../hardcoded-content.md)), and the Party tab's popups. A performance's rules stay code because they're how one battle bonus works, not numbers a mod would tune apart: one at a time because the battle holds one bonus, and the notes and the stopping are what the bonus looks and ends like. The two crafting manners stay engine features because their ways hang together (the potions': the level read modified, the ingredients used first, a full stack refused, the popup a row taller; armor's: the level read base, only recipes whose ingredients are in hand offered, the check made first); a mod's crafting skill picks one, and says its own lines. `PluginSet.Validate` refuses the shapes the core can't carry (`SkillUseRules`).

## Joining and leaving

Scripts add and take away members (Borg13 ops 47 and 48), and `GameState.AddMember` and `RemoveMember` do it as the original does. Nothing else does but a battle's end: the original has no menu to dismiss a member, and a battle's dead are taken out after it (below). From 1.0's code:

- **Each recruitable member's record has their flags** (`MemberFlags`, from `Party::CheckFlags`'s tables at `0x800D36C4` and `0x800D3718`): joined, left and died. Alaron and Trahern have none.

| Member | Joined | Left | Died | Kept |
| --- | --- | --- | --- | --- |
| Farris | 455 | 456 | 450 | |
| Abrecan | 89 | 685 | 615 | yes |
| Arturo | 247 | 689 | 614 | yes |
| Baird | 380 | 690 | 623 | |
| Becan | 375 | 697 | 618 | yes |
| Brenna | 92 | none | 613 | |
| Donovan | 382 | 691 | 620 | |
| Dougal | 574 | 695 | 582 | |
| Godric | 90 | 686 | 616 | yes |
| Keelin | 265 | 688 | 619 | yes |
| Niesen | 412 | 692 | 448 | |
| Rheda | 91 | 687 | 617 | |
| Sholeh | 523 | 694 | 622 | |

- **Joining** (`Party::AddMember`, `0x80074AC4`) fails only when the party has four. Otherwise:
  1. The member goes in the first free slot (slot 0 if it's empty), as their record starts them (`Entity::Init` mode 0). The weapons they bring but don't wield go into the inventory.
  2. Their joined flag is set and their left flag cleared.
  3. If a sheet was kept when they left, it replaces the new one (`SaveEntity::CopyMember`, `Copy`): experience, all four stat arrays, skills, the spellbook and what it wears. The record's gear is discarded, but the spare weapons are already in the inventory, so they come again each time.
- **Someone already in the party.** The original doesn't check, and adds a second sheet. The port doesn't add them again, the user's choice, but still says they joined, so the one talking leaves the map as in the original. Only Sholeh's first meeting, at Overworld S26 on the road to Ugarit (`aidyn:script/0x04AD`), can re-add someone, since her joining doesn't hide her there; reaching Ugarit does ([wanderers](wanderers.md#joining)).
- **Leaving** (`Party::RemoveAliveMember`, `0x80074DCC`):
  1. Everything they wear goes into the inventory (`StripMember`): the gear, the weapon, the armor and the shield. The Archmage Staff stays, and so does what the inventory has no room for.
  2. Their sheet is kept, if they're one of the five.
  3. Their joined flag is cleared and their left flag set.
  4. The rest move up. Removing someone not in the party does nothing.

  No script removes Alaron, and the code wouldn't stop it.
- **Kept sheets.** The original keeps sheets in nine slots (`gSaveEntity`).
  - Slots 0 to 3 mirror the party.
  - Slots 4 to 8 are fixed: Abrecan, Arturo, Becan, Godric and Keelin (`SaveEntity::GetSlot`, a jump table at `0x800CDD88`). Everyone else comes back new each time.
  - It copies the party into them (`BenchParty`) on saving and on someone leaving. So a kept sheet is the member as they left, stripped, with no potions working.
  - A member who dies in battle has theirs erased (`Party.EraseKeptSheetsOf`, `0x80017F84`).

  The port keeps only those who left (`Party.Kept`), and takes a sheet out when its member rejoins; the mirror changes nothing anyone sees. The importer marks the five (`MemberFlags.Kept`).
- **A full party is the scripts' business.** Retail ignores whether AddMember worked; the debug build crashes with "Couldn't add %d to the party". Most joining scripts check the party's size, which counts Alaron. Gwernia's nine don't, and are gated so they can't come up with the party full: their map objects need fewer than two of Abrecan, Godric and Rheda (5004). Brenna's need two.
- **The full party's prompt is a script template**, which eleven joining cut-scenes share, and Niesen's (`0x0472`) is alike.
  - After "no room", it asks each member in turn (`CheckMember`). One who would leave says why, and a menu offers to leave (a goodbye, RemoveMember, and back to the join) or stay.
  - Brenna and Niesen never leave.
  - Rheda won't until flag 458 (Beat Shamsuk): "I haven't found a cure for Niesen yet". Dougal's script doesn't gate her.
  - Farris and Dougal aren't asked.

  The VM runs all of it; nothing in the engine is needed. The [bugfix mod](bugfix-mod.md#making-room-in-a-full-party) has one script of it for all twelve.

## Deaths

- **The died flags** (`Party.SyncMemberFlags`, `0x80074A4C`, the decomp's `Party::CheckDeaths`; the table `CodeTable.PartyDeathFlags`, `0x800D3718`) are set for each dead member and cleared for each living one, at each party member's death in battle (`Combatant.Death`) and as a battle ends (`GameState.WriteDeathFlags`). Sholeh's, 622, is also set at the start of `Combatant.Death` (`0x80062080`) for any combatant whose entity is hers, ally, enemy or member, the combat record's `ally` ([combat](combat.md#deaths)).
- **The dead leave the party** as every battle ends, won, lost or fled (`Party.AfterBattle`, `0x80074EE8`, from `Combat.Exit`; `GameState.BringOutYourDead`): the flags are written, then each dead member, in order, has any kept sheet of theirs erased (`Party.EraseKeptSheetsOf`, `0x80017F84`) and what they wear put in the inventory (`Party.RemoveMember`, `0x80075080`, through `Party.StripMember`, `0x80074FE4`), as a member leaving does, and the rest move up (`Party.Compact`, `0x80074F78`). Their joined flag stays set and their left flag clear, so the story still counts them as having joined. The port keeps only the sheets of those who left, so a member in the party has none to erase.
- **The award** after a battle won is the whole experience pool to each living member (`Character.AddExp`, × 1.5): a dead member gains nothing ([combat](combat.md#a-turn)).
