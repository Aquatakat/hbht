# Combat parity (2.9)

Roadmap 2.9 checked the port's [combat](combat.md) against 1.0's own execution, in two halves. Neither runs now: the combat checkpoints, the parity logs and the saves written for them were lost, and their tests retired. What the checks settled about 1.0 is in the topic docs ([combat](combat.md), [combat-actions](combat-actions.md), [combat-ai](combat-ai.md), [magic](magic.md)); this doc keeps how it was done, the differences the port keeps, and the traps a rerun would meet. The port's own battle features are tested against `TestBattles` (story save A's party against ten rats in arena 3, built with no 1.0 RAM).

- **The flow**: battles the user played in 1.0 from saves written for them, logged by `tools/parity.ps1` ([reference rig](../reference-rig.md#combat-parity-logs-toolsparityps1)) and replayed into the port turn by turn: the setup's draws, the first turn and ring, each action run with the original's attacker, target and choice, each enemy's turn played by the port's AI from the RAM at its start, and the state at each next turn's start.
- **The formulas**: 1.0's own functions run in the MIPS interpreter (`tools/aivectors`) on a battle's RAM, one input changed at a time with the draws fixed, against the port's same functions on the same state ([below](#the-formula-vectors)).

**The `*ParityTests` that still run** (`tests/HBHT.Rom.Tests`) aren't these: each holds the base plugin's records against a frozen copy of the port's own code from before that content moved into the records (`Original`, `OldExplosion`), so the import is shown to carry what the code did. They are `AiParityTests`, `HitParityTests`, `EffectRuleParityTests`, `MagicAndSkillParityTests`, `SkillActionParityTests`, `SkillCheckParityTests`, `StatAndSkillParityTests`, `BattleSetupParityTests`, `CombatLookParityTests`, `TimeRuleParityTests`, `TradeRuleParityTests`, `TrekLookParityTests`, `WandererParityTests` and `BackdropAndInteriorParityTests`. None reads 1.0's RAM.

## The replay

The replay's draws were lined up rank for rank with the original's, skipping draws whose callers are cosmetic (the weather, particles, audio keys, the sky, the spells' visuals), which the port draws on its cosmetic stream or not at all; the ring's retries were fed from the original's ring draws. The logger unwinds a draw only three callers deep, so a deep ring retry's callers are all `CombatMarkers.RingPoint`, with nothing of the turn it's for.

**What an overlay must lay.** Laying a dump's RAM over the port's battle has to bring everything the next turn reads. Each of these was missed once, so each is something 1.0 keeps that a reimplementation can miss:

- each combatant's effects, slot for slot with their timers, laid without starting them, and what starting does laid apart: Mirror's counter (`+0x28`), the sheet's protection, the battle's held part of the day (Light's or Darkness's), Acid's corrosion as the protection it takes, and Wraith Touch's drained amount, which 1.0 keeps in the record's power byte (`+0x01`);
- the weapon in hand, and the skills' bytes as they are (not through training, which caps a base at a trainer's 10: Lugash's Wizard is 15);
- each worn item's battery (its `StatMod` at `+0xC`), which a cast draws before Stamina;
- the round's turn order, and reserves that have joined, at the RAM's cells;
- the cells as 1.0's records last read them, put back after the target sets are rebuilt, since an attack's height term reads them (`ArenaGrid.HeightDifference`);
- the members' experience and the setup block's bonus loot, for the rewards.

The replay started every body idle, so an actor mid-fidget in 1.0's RAM (which refuses a run request) walks where 1.0's gave up; the port's actors fidget and refuse as 1.0's do.

## The known differences

What the checks found the port does otherwise, all the user's choices, each written where its system is ([magic](magic.md#where-the-port-differs), [combat](combat.md#in-and-out), [combat-actions](combat-actions.md#where-the-port-differs), [combat-ai](combat-ai.md#where-the-port-differs)):

- **The cadence.** The logger slows 1.0 to frames of 3–6 ticks where the port steps 2, as 1.0 does at 30 fps. 1.0 decides two frames after a walk arrives, so its long frames carry a body on into or out of reach first; and a body whose first corner lies astern, turning 20° a frame, curves wide and may give up. Which way a body whose corner is dead astern first curves is left unsettled: 1.0's `Facing.Turn` turns as the port's does, so the difference lies elsewhere in the walk's first frames, and in play it looks the same.
- **The slide.** A body 1.0 left stuck on another by the push's rounding slides on (`Crowd.Rounding`).
- **A 2-cell caster's own footprint** doesn't block its cast.
- **A spell cast with a flask in hand** does its damage.
- **The Stamina spell** raises Stamina; 1.0's lowers it by 2L as it lands and 2L more as it ends.
- **The enemies may hold the whole party**; 1.0 limits an enemy's hold by the enemies held (`CheckImmobilisingLimit`, whatever the caster's side).
- **A charm at a target its kind doesn't allow** (Control Elem at a non-elemental, Control Marquis and Control Zombies at another entity) charms; 1.0 adds a harmless record. Targeting rules such a target out first, so play never reaches it.
- **Twelve sure ones under a most past 12**: 1.0 rolls each kind's extras and writes a thirteenth entry over the bonus loot; the port stops at 12 without drawing. No npc or encounter has so many.
- **A flask's target** shows and says both the blast's and the blow's shares; the last flask of a stack bursts; an attack's line of sight runs head to head; Wind holds the weather clear.
- **Left unchecked**: the attacker's body after a blow stands within 0.5 of 1.0's, as an attack's animation carries it by its root.

## The formula vectors

A vector was a state (a combat checkpoint, or a parity log's dump), its pokes (a stat, a skill, a place, a facing, a cell's height, the part of the day, an effect, a weapon in hand…), the stream's seed and any draws scripted to a value, and what came of it as `name=value …`, the draws' count among them. Each family was one Python module (`tools/aivectors/families/<name>.py`: `cases()` lists the vectors, `run(vector)` runs one); the [reference rig](../reference-rig.md#replaying-the-originals-ai-toolsaivectors) has the commands. A rerun needs new tests that build the port's battle from the same state, poke it as the vector does and compare names and values.

The families covered, every one agreeing with 1.0 but for the differences above:

| Family | 1.0's functions |
| --- | --- |
| Melee | `IsBehind`, `MeleeChance`, `ResolveMelee`, `MeleeDamage`, `ApplyResistance`, `WeaponSpellProc` |
| Ranged and flasks | `RangedChance`, `ResolveRanged`, `ThrowChance`, `ThrowFlask`, `FlaskDamage`, `FlaskExplosion` |
| Casting | `CastSpell` (`CheckSpellAvailable`, `PrepareCast`, `CastChance`, `ResistRoll`, `ApplySpellEffect`, `SpellDamage`), `CheckImmobilisingLimit` |
| Effects and potions | `AddEffect`, `AgeEffects`, `Dispel`, `CurePoison`, `TakeDamage`, `DrinkPotion`, `CanDrink`, `ResolveHealer`, `StartTroubadour` |
| Turns | `UpdateRadius`, `TurnsPerRound`, `TurnOrder.Build` |
| Setup | `FillEnemies`, `ChooseArena`, `BattleAmbushRoll`, `SpawnPosition` |
| Rewards | `TallyRewards`, `RollChestItem` |
| Morale and the AI | `Morale`, `MayCheckMorale`, `CheckFlee`, `ReserveFleesOnArrival`, `EnemyAI.Step`, `FleeAdvance`, and `extras.py`'s `ScoreSpellCells`, `SpellValue`, `AICanCast`, `PartyPotionTier` |

Besides the differences above, the vectors found three things the port then fixed, all now as 1.0: Aura of Death and Solar Wrath (and any morale spell) leave no record on a target with no morale (`EffectRules.Refuses`); any damage on a performer ends its performance; and Photosynthesis reads the battle's part of the day, which Darkness and Light hold, not the clock's. A party whose most is 0 fights the fallback Skeleton, as 1.0's `ChooseKinds` takes the most as the count.

Not run: Escape and the two Detects, which don't run in 1.0's code outside a live battle (a body's fading; a null HUD) and which play doesn't reach there; a spell's level rising from 0, which the pak can't hold; and an enemy wearing a weapon as armor or a shield to give an action slot a spell, which no enemy in the data has.

### Traps of the interpreter

- **Draws**: every draw on the main stream goes through `Rng.Next` or `Rng.Float0To1`, which `draws.py` hooks (`Float0To1` steps the stream itself). A draw's function is named by unwinding the generator's frames by their prologues, as the parity logger does.
- **Pointers as arguments must be sign-extended.** `FlaskExplosion` compares each record with the target's by the whole register (`0x8006546C`, `0x80065494`, `0x80065590`), and `lw` sign-extends the pointers it loads, so a zero-extended target pointer is taken for someone else and clamped as one.
- **Stubs**: `Entity.SenseAura` opens a popup that halts the interpreter in `__osEnqueueAndYield`, and `CombatStatIndicator.StartPotion` (`0x8008AA28`, from `AttachSpellVisual`) reaches the hardware; stub both (`st.cpu.hooks[address] = lambda cpu: 0`). `FillEnemies`'s debug lines need `sprintf`, which runs as it is; `FindSpawnPoint` names the point with it. The log lines, `ShowDamage` and `CheckDeath` run as they are.
- **Casting's state**: put gear on with `Entity.EquipGear` before the spell is selected, as an equip clears the selection; the reagents' count is read from the inventory's stacks (`Inventory.IndexOf`, `0x8007370C`). A record's margin and Wraith Touch's drained amount compare as 1.0's bytes hold them (the port keeps the margin signed and the amount in `ActiveEffect.Amounts`).
- **States**: a log's first dump is its `Combat.StartFirstTurn`, where every slot is the setup's; a later dump works with the reserves that joined brought in. Only checkpoint 11 of the combat checkpoints held the rewards' state (12's grid had the dead rats' cells, 13's and 14's the struct freed). Each vector is a fresh copy of the RAM, so `PrepareCast`'s acted flag carries nothing over.

## What's left

Nothing is open. A rerun would need new captures (`tools/parity.ps1`), new checkpoints and new tests in place of the retired ones. Never logged, by the user's choice: the Shadow's and the Goblin Ambush's battles, whose outcomes are the code's rules rather than the draws' ([combat](combat.md#the-special-battles)), and the Antidote drunk in battle (its cure is Remove Poison's, which agreed).
