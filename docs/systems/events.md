# Events and triggers (roadmap 2.10)

ADR 0008's layer 2: *on an event, if its conditions hold, do its ops*. The core fires named events where the original's engine code does something the data doesn't say, and the plugins' trigger records say what follows. The base plugin's triggers carry what the original hardcodes at those places, so a mod changes or adds to them like any record, with no hook the base game has and mods don't.

`GameEvents` and `Triggers` in `HBHT.Core.Events`, `TriggerRecord` in `HBHT.Plugins.Records`, `TriggerImporter` in `HBHT.Rom.Import`. `GameSession` fires the events and carries out what takes over.

## The records

`aidyn:trigger/<n>`:

- **`on`**: the event's name.
- **`subject`**: what the event must be about, such as the script that ended. None matches any.
- **`if`**: conditions, all of which must hold: a script's condition ops ([scripts](scripts.md#the-ops)), each holding when its value is in its `between`, or exactly 1 without one, as an If node's first link takes; and a trigger's own, which a script node's condition refuses, having no event: `check.subjectKind`, 1 when the event is about an item of its `kind` (`Potion` and the rest, as an item record writes its kind), `check.outcome`, 1 when `battle.ended`'s battle ended as its `outcome` says (`Won`, `Lost`, `Spared`, `Fled`, `Vanished`, `Merged`), and `check.name`, 1 when the name typed for `cheat.entered` is exactly its `text`. A `lua` op is a condition too: its handler's return is the value ([lua](lua.md#the-op)).
- **`do`**: ops, in order, a script's vocabulary ([scripts](scripts.md#the-format), every op in [scripts](scripts.md#the-ops)): the effects a trigger can run, which need no stage, actor or running script, and nine of a trigger's own.

| Op | What | Takes over |
| --- | --- | --- |
| `flag.set`, `flag.clear`, `party.addGold`, `party.takeGold`, `party.addItem`, `party.takeItem`, `party.addMember`, `party.removeMember`, `party.addExperience` | As a node's effect runs them; `party.addExperience` with no `member` gives each member it | |
| `party.learnTrueName` | The party member `member` knows his True Name, which a save keeps ([saves](saves.md)) | |
| `party.heal` | The party member `member` is healed in full, if he's in the party | |
| `party.restoreStat` | The `stat`'s current value goes back to its base: `member`'s, or with none the party's leader's (slot 0) | |
| `trek.returnTo` | Trek comes back at `place`, a chunk, at `position` in it, facing `heading` across the ground, rather than where it would. Only on the events after which trek comes back: `battle.ended`, `script.ended` and `cinematic.ended`; elsewhere it's passed over with a warning, and `Triggers.Problems` reports it | |
| `cinematic.play` | The `cinematic` plays over everything; trek comes back after it unless its own end leads elsewhere | Yes |
| `script.start` | The cut-scene a script object (`scriptObject`, an `aidyn:mapobject/…`) starts plays at once, on its stage from its marks, with no trek before it | Yes |
| `credits.roll` | The credits roll; with `final`, they can't be skipped, end with "The End", and end the game | Yes |
| `game.over` | The game is over: it goes back to the title, its intro cards first ([ui](ui.md#coming-back-to-it)) | Yes |
| `message.show` | Its `text`, where the event was fired: over the training or barter window, as the window's help on the parchment, which A, B or Start closes; in trek, in the message box. On an event fired where nothing can be shown (`game.started`, `script.ended`, `cinematic.ended`) it's passed over with a warning | |
| `lua` | Calls a plugin's Lua handler, given the event, its subject and the rest ([lua](lua.md)), and carries out the ops it asks for in its place among the trigger's, by the rules for this event; a handler that fails asks for none, and is reported. This is how a handler hangs on an event | No: none of the ops a handler can ask for takes over |

Conditions and ops go through the script VM's own, `ScriptOps` in `HBHT.Core.Scripts`, so they mask and roll as a node does, and the gold's and experience's sounds go to the session's host. The one difference is that a trigger has no map object and keeps nothing: each `check.skill` rolls the party's check afresh, honouring the random-checks flag. An op that needs a stage, an actor or a running script (`actor.*`, `camera.*`, `battle.*`, `script.end`, `shop.open` and the rest) is refused in a trigger by its type: it's reported as a problem of the plugin, and firing passes over it with a warning. A trigger's own ops are refused in a script the same way.

A trigger on an event inside a battle ([below](#inside-a-battle)) runs only the ops marked `OpUse.InBattle`, whose reasons are in the table there; the rest are refused, blamed on the plugin that wrote them.

- **`priority`**: when it goes among the triggers on its event: higher first. Left out for 0, as every base trigger's is.
- **`disabled`**: it never goes off. Left out when false.

**The order on an event** (`Triggers`): higher `priority` first; at one priority, the load order of the plugins that define the triggers (a trigger's namespace is its definer's), then the IDs' spelling. A trigger that takes over ends the firing, so a mod that wants its trigger to run on an event a base trigger takes over on (the last scene's `script.ended`, whose `aidyn:trigger/3` plays the ending cinematic) gives it a priority above 0. A number rather than `before`/`after` lets mods that don't know each other each say "early" with no graph to resolve. To stop a base trigger, a mod patches `"disabled": true` into it, which leaves the rest of it as any other plugin patched it. A trigger's `if` and `do` take list operations ([plugins](plugins.md#list-operations)), so two mods can each add an action to one base trigger: `{ "patch": "aidyn:trigger/3", "do": { "$prepend": [{ "op": "flag.set", "flag": "mymod:flag/1" }] } }`.

An op that takes over from trek ends the firing: the triggers after it on that event don't go off. The events fired in a window or in trek's notice (`spell.trained`, `item.gained`, `journal.added`, `GameEvents.InPlace`) have nothing to take over from: there such an op is passed over with a warning, the firing going on, and `Triggers.Problems` reports a trigger that has one. One that can't be carried out (a cinematic no plugin has) is reported and the event's place goes on as it would without it. An op no build knows loads as a plain op that does nothing, and `Triggers.Problems` reports it, as it does a trigger on an event the core never fires.

## The events

The set is `GameEvents.All` (and `BattleEvents.All` for [those inside a battle](#inside-a-battle)); a new event goes there and in this table, which adds where the original does the same.

| Event | Subject | Fired | What the original does there |
| --- | --- | --- | --- |
| `game.started` | none | A new game, its world built, before trek's first tick (`GameSession.StartNewGame`, which the title's New Game calls, and the runtime for `--opening on`) | The title's New Game (`Title.ModeFrame`, `0x800551c0`) loads the opening: `Cinematic.Load(0, 1, 1)` at `0x80055434` |
| `cinematic.ended` | the cinematic | A cinematic's end in the story, its done flag set (`GameSession.CinematicEnded`); not one played from the Theatre | `Cinematic.EndCase` (`0x80053c20`) switches on the kind `Cinematic.Load` was given (table `0x800D20B0`) |
| `script.ended` | the script | A cut-scene's end, its done flag set and its stage gone (`GameSession.EndCutScene`) | `CutScene.Free` (`0x8005169c`) switches on the script's ending kind, which `Script.Start` (`0x8004ff80`) looked up in the endings table (`0x800DFE1C`, `CutScene.EndingKind` `0x800dfe4c`) |
| `spell.trained` | the spell | A member learns a spell new to them at a trainer (`TrainingMenu`): not raising one they know, nor reading a scroll | `WidgetSpellTrain::Purchase` sets 3611 and shows the help while 3611 is clear |
| `item.gained` | the item | The party gains a stack in a shop or loot window, bought or taken (`BarterMenu`): not a script's `party.addItem` or the Party tab's | `WidgetBarter::AFunc` (`Trade.NoteFirstPotion`): a potion, with 3612 clear, sets it and shows the help (`WidgetMenuPrompt`) |
| `battle.ended` | the battle's encounter flag, or none | A battle's end, its arena gone and its music cut, before its effects come off and the dead leave the party (`GameSession.EndBattle`), however it ended; `check.outcome` asks how. What takes over replaces what follows: the game over after a loss, trek otherwise; after a win the post-battle windows come first, and it plays as they close | `Combat.Exit` (`0x80023060`), whose branch for the Goblin Ambush's flag (978) runs first; a merge returns game mode `0xE` from `Combat.StateShadowMerge`, the Shadow's cinematic |
| `camp.started` | the chunk the player stands in | The party camps, unambushed and healed, with the camping record's check flag set, which the camp scenes' flags read (`TrekLoop.Camp`). The one op that can take over is `script.start`, which trek fades into, as walking into its object would; another is passed over with a warning, and `Triggers.Problems` reports it. With none, the Campsite's script plays ([camping](camping.md)) | `dialoug_ref_obj_func` (`0x80004b0c`) sets 4240, walks the chunk's map objects for the first script object whose flag A is one of `Camp_CheckDialougFlags` (`0x800d79f0`) and holds, and clears 4240; with none, `campfire_func` (`0x80004cd4`) |
| `cheat.entered` | none; `check.name` reads the name typed | A name confirmed in the Options' Rename that some trigger on it checks for with `check.name`, a cheat code (`GameSession.EnterCheat`, through `SystemMenu.Cheat`). Nothing can take over; a `message.show` comes up as a message over the name entry | `Cheats.Check` (`0x8003E940`), [below](#cheats) |
| `journal.added` | the newest entry | Trek tells of a new entry (`TrekLoop`): the first tick with no fade, popup or conversation after the network adds one, 3617 cleared first, once however many were added ([flags](flags.md#when-the-network-comes-up-to-date)) | `NewJournalEntryPopup` (`0x80020eb0`) clears 3617 and says the literal at `0x800ce28c` |

`battle.ended` is about the battle's encounter flag (`BattleSetup.EncounterFlag`: an encounter's used flag, an npc's battle flag, a script's), as 1.0 keys a battle's own rules by it, so one trigger covers a battle however it starts: the Goblin Ambush's script and its three npcs all fight under 978. A camp ambush, and a battle with no flag, are about nothing.

The three in-place events are fired through a `FireEvent` that the session hands the pause menu, which hands it to the training and barter windows (`GameSession.FireInPlace`), and that the editor's windows get from their game (`EditorGame.Events`); trek's notice fires on `GameState.Triggers` itself. A window given none, as in the Core tests, fires nothing.

`script.ended` fires for cut-scenes alone: the table is read only by `CutScene.Free`, reached only from `CutScene.ModeFrame` (`0x8005039c`); a conversation's end (`Conversation.End`, `0x80051ccc`) never reads it, and all six of its scripts are cut-scenes.

## Inside a battle

Six events are fired inside a battle as it's played (named by `BattleEvents` in `HBHT.Plugins.Records`, fired by `Battle.Notify`). 1.0 has no such hook: they're the port's, the places a mod hangs a trigger or a Lua handler on what happens ([lua](lua.md)). None takes over (an op that would is passed over with a warning, as in a window). Most of the ops that may run change nothing the battle plays with; the battle's own (below) act on it, each on the events where it can still do as it says, and the events they need are fired before what they change: `battle.won` before the victory line, `battle.lost` before the hold and the fade. The base plugin's triggers on three of them carry the Goblin Ambush ([below](#the-base-plugins)).

| Event | Subject | Fired | Then |
| --- | --- | --- | --- |
| `battle.started` | the encounter flag, or none | `Battle.Begin`'s end: the enemy list rolled, every combatant made and set down, the first round's order built, the first turn's line written, the fade in begun; before the first turn | The intro's fade, the first turn |
| `round.ended` | the encounter flag, or none | `Battle.EndRound`'s end (`TurnOrder.EndRound`): the performers paid, the moves forgotten, every effect aged and those it killed dead, the reserves come in, the next round's order built. Not when the Shadow's aura ends the battle first. `check.round` is the round just ended | The battle's end checked, the next turn |
| `combatant.died` | the combatant's entity | `Battle.Death`'s end (`Combatant.Death`): the counts lowered and the died flags written, on either side, whether from a blow (as it's resolved, before its line shows), an effect's ageing at a round's end, or the debug keys. A Cheat Death that holds isn't a death. `check.subjectSide` says the side | The body falls and is freed |
| `battle.won` | the encounter flag, or none | `Battle.Win` (`TurnOrder.Victory`): the kill flags set and the rewards tallied, the fade out begun, before the victory line is written, which `battle.victoryLine` changes; before the encounter flag is set and the gold given (state 12, once faded) | The victory line, the fade, the spoils, `battle.ended` |
| `battle.lost` | the encounter flag, or none | As the loss is decided, before its hold and fade, which `battle.spare` and `battle.hold` change: in `Battle.Defeat` (`TurnOrder.Defeat`) after the party's line, or at the leader's death where the combat record has the battle hang on him (`Battle.Advance`), writing no line. On the second it's about the leader's combatant: `check.subjectSide` is `Party`, and a handler's `side` says so. `check.outcome` is `Lost`, or `Spared` once a trigger before has spared it | The hold and the fade, `battle.ended` |
| `battle.fled` | the encounter flag, or none | The party has fled: the pause menu's Flee (`Battle.Unpause`) or Escape taking the last member able to fight off the field (`Battle.Advance`), the battle already left. `check.outcome` is `Fled` | `battle.ended` |

The Shadow vanishing or merging fires none of the last three: `battle.ended` with `check.outcome` covers them, after the arena has gone.

**What a trigger can test** there: every condition a trigger has, and `check.round` (the round being played, from 1; on `round.ended` the round that has just ended), `check.subjectSide` (on `combatant.died`, and on `battle.lost` where the leader's death lost it; in 0–0 it asks that the event be about no one on that side) and `check.enemy` (how many of an entity's combatants stand on the enemies' side, on the field, not dead, fled or gone; reserves still to come aren't counted), which read the battle the event is fired in, and are 0 outside one; `check.outcome` on the last three. Whether the party's leader stands is `check.stat` of his Hit Points, as in a script.

**What it can do**: the ops that change nothing the battle plays with, and the battle's own, which act on it where it can still do as they say (`OpUse.InBattle`; the battle's by `ScriptOp.OnlyOn`, `BattleEvents.Refuses`):

| Op | Inside a battle | Why |
| --- | --- | --- |
| `flag.set`, `flag.clear` | Runs | A flag is the game's, not the battle's; a mod that sets one the battle reads (its rules', the bosses' kill flags) chooses to |
| `party.addGold`, `party.takeGold` | Runs | The battle's gold is its pool, added at its end |
| `party.addItem` | Runs | Into the party's bags, which the item menu reads afresh |
| `party.takeItem` | Refused | It could take a flask or weapon a combatant holds |
| `party.addMember`, `party.removeMember` | Refused | The combatants were made from the party |
| `party.addExperience` | Refused | It may raise a fighting member's level and hit points mid-battle, and the battle's rewards count levels |
| `party.learnTrueName` | Runs | A bit of the sheet the battle doesn't read |
| `party.heal`, `party.restoreStat` | Refused | A combatant's hit points and stats are the battle's: healing one at 0 would stand a corpse up. `battle.heal` heals a member |
| `battle.heal` | Runs, on any | A member fighting in the battle, the leader with none, in full or by its `amount`: never one who has fallen, fled or isn't on the field. The screen follows at once |
| `battle.lockLine` | Runs, on any | The log box shows its text for the rest of the battle, under its `speaker`'s portrait, and no later line replaces it; a second does nothing |
| `battle.victoryLine` | Runs, on `battle.won` | Its text is written in the victory line's place, or with none nothing |
| `battle.spare` | Runs, on `battle.lost` | The loss isn't the game's end: once faded, the encounter flag is set and the npc or encounter fought remembered whatever its gate, the clock goes on to its `wakes` hour the next day if it says, and the outcome is `Spared`. Trek comes back where the battle began unless a trigger on `battle.ended` says where |
| `battle.hold` | Runs, on `battle.lost` | The field holds its `frames` (at 30 a second) before the fade; the last asked for holds |
| `message.show` | Runs | Its text takes the battle screen's log box at once, as the battle's own lines do (`Battle.Write`), so the battle's next line replaces it. On `battle.won` and `battle.lost` the screen is fading |
| `trek.returnTo` | Refused | Not one of the events after which trek comes back |
| `cinematic.play`, `script.start`, `credits.roll`, `game.over` | Refused | Nothing takes over a battle; what follows one hangs on `battle.ended` |
| `lua` | Runs | Its handler may ask only for the ops above that run; asking for another is a Lua error, and the handler changes nothing ([lua](lua.md#the-api)) |

A refused op is reported as a problem of the plugin that wrote it, and firing passes over it with a warning, which goes to the battle's `Problems`; so is one of the battle's ops on an event outside a battle, or on one of its events where the battle has gone past what it would change. The ops' sounds (the gold's) aren't played: a battle has no script host. The battle's ops are carried out into the battle as the firing goes (`Triggers.Apply`, given the battle), and it reads what it was asked once the firing returns.

**An event no trigger is on costs nothing.** `Battle.Notify` asks `Triggers.Heard` first, and firing returns at once without one, so a battle with none draws and branches as if there were no events, and one whose triggers only set flags plays the same tick for tick. A `message.show` on `battle.won` shows only until the victory line, written after the event, replaces it; `battle.victoryLine` is the way to change that line. A trigger that goes off and rolls a `check.skill` draws from the world stream, as a trigger always does; the battle's own draws are the combat stream's.

**Left out**: a turn starting (a dozen a round; what a mod would do there is change the turn, which is Lua's), a blow landing and a spell being cast (the handlers that matter there change the damage or the effect, so each needs an event fired before it lands and ops that change it: the next of the battle's ops, with the Goblin Ambush's `keelOver`), a reserve coming in (`round.ended` follows it, and `check.enemy` counts what came), and a combatant fleeing (an enemy's morale or a member's Escape: rare, and the party's flight is `battle.fled`).

## The base plugin's

`TriggerImporter` writes them, the endings table's from the ROM (`CodeTable.ScriptEndings`) and the rest as facts checked in 1.0's code:

| Trigger | On | If | Do | The original |
| --- | --- | --- | --- | --- |
| 0 | `game.started` | | `cinematic.play` the opening (`cinematic/0`) | `Title.ModeFrame`, above |
| 1 | `cinematic.ended` 0 | | `script.start` from `aidyn:mapobject/0/I08/7`: script 866 (`0x0362`, number 1004) on its stage | `Cinematic.EndOpening` (`0x8005403c`) loads Borg9 0x0FDB, takes the last script object whose script is 0x0362 (`+0x28`), and calls `Script.Start` with its stage, returning mode 0xC: no trek is built first |
| 2 | `script.ended` 0x04F4 (the Rooughah scene, 1268) | `check.flag` 3442 | `cinematic.play` Roog's (`cinematic/2`) | `CutScene.Free`'s kind 3: `FlagNetwork.Get(0xD72)` at `0x8005179c`, then `Cinematic.Load(2, 3, 1)`; with 3442 clear, the ordinary end |
| 3 | `script.ended` 0x04FE (the last scene, 1278) | | `cinematic.play` the ending (`cinematic/3`) | Kind 1: `Cinematic.Load(3, 2, 0)` |
| 4–6 | `script.ended` 0x0512–0x0514 (the death scenes) | | `game.over` | Kind 2: the return mode 0, the restart at the title (`Game.Restart`, `0x8001f284`) |
| 7 | `cinematic.ended` 2 | | `party.learnTrueName` Alaron | `Cinematic.EndRoog` (`0x80054104`) finds the member whose id is entity DB record 153's, Alaron's, and sets his sheet's True Name bit, then returns trek (the literal 1) |
| 8 | `cinematic.ended` 3 | | `credits.roll` with `final` | `Cinematic.EndEnding` (`0x800540f0`) sets `Credits.Source` to 2 and returns the credits' mode 0x13; their end (`Credits.Frame`, `0x8001f648`) takes source 2 to mode 0, the title |
| 9 | `spell.trained` | `check.flag` 3611 in 0–0 | `flag.set` 3611, `message.show` the Common string table's line 497, "You've learned a new spell! …" | `WidgetSpellTrain::Purchase` |
| 10 | `item.gained` | `check.subjectKind` `Potion`, `check.flag` 3612 in 0–0 | `flag.set` 3612, `message.show` line 521, "You've acquired a potion! …" | `WidgetBarter::AFunc` |
| 11 | `journal.added` | | `message.show` "A new journal entry has been added.", read from the code segment (`CodeTable.JournalNotice`, `0x800ce28c` in 1.0) | `NewJournalEntryPopup` |
| 12 | `battle.ended` 978 (the Goblin Ambush) | | `party.restoreStat` Strength (the leader's), `flag.set` 47, `trek.returnTo` Oriana's hut (MiscInteriors E03, (5.9, 0.5, 3.0), facing (−1, 0)), `party.heal` Alaron | `Combat.Exit`'s branch for 978, however the battle ended: the leader's Strength, the flag, the kept place and facing (`Zones.SavedPosition`, `0x800D9078`, written (1, 0), the original's reversed facing), Alaron's heal |
| 13 | `battle.ended` | `check.outcome` `Merged` | `cinematic.play` the Shadow's (`cinematic/1`) | `Combat.StateShadowMerge` returns game mode `0xE`, the cinematic, once the battle has gone |
| 14 on | `camp.started` the scene's chunk | `check.flag` its flag A | `script.start` the scene's script object | `dialoug_ref_obj_func`: one for each script object, in each chunk, whose flag A is a camp scene's ([camping](camping.md)) |
| six after the camp scenes | `cheat.entered` | `check.name` the code, from the Cheats string table; `!cheater` and `!bingo` also `check.flag` 3693 and 3694 in 0–0 | `!slashing`: `flag.set` 3673. `!darkside`: 3675. `!cheater`: `flag.set` 3693, `party.addExperience` 500,000 to each member. `!bingo`: `flag.set` 3694, `party.addGold` 100,000. `Keepbusy` and `Imadoofus`: `message.show` the table's next line, which names the other | `Cheats.Slashing` `0x8003ED24`, `Darkside` `0x8003ED48`, `Cheater` `0x8003EE28`, `Bingo` `0x8003EFA4` (a 32-bit add, no cap), `Keepbusy` `0x8003F030`, `Imadoofus` `0x8003F094` |
| the four after the cheats | `battle.started` 978 (the Goblin Ambush) | | `battle.heal` (the leader, in full) | `Combat.Init` (`0x80022D1C`) heals the first member |
| | `battle.won` 978 | | `battle.victoryLine` with none | `TurnOrder.Victory` (`0x8006A804`) writes no victory line for 978 |
| | `battle.lost` 978 | | `battle.spare` waking at 6, `battle.hold` 120 frames | `Combat.NonLethal` (`0x800DA0DC`); `Combat.StateDefeat` (`0x80022590`, `World.SetDate`, `0x8007B914`, to 6:00 the next day); `Combat.StateDefeatWait` (`0x80022998`, 120 frames) |
| the last | `battle.lost` 978 | `check.subjectSide` `Party` in 0–0: the party fell, rather than the leader's death losing it | `battle.lockLine` the combat strings' `0x74` under Alaron's portrait | `TurnOrder.Defeat` (`0x8006A780`) holds the line under the portrait; where the leader's death lost it (`TurnOrder.Advance`) no line is written |

Every kind of the endings table takes over from trek, so a cinematic after a cut-scene starts straight from its end, with no trek built and none drawn. After Roog's, trek is built again where the player stood and fades in, as after any cut-scene; Alaron's True Name also comes back whenever his sheet is built while 590, that cinematic's done flag, is set ([characters](characters.md)).

The importer numbers them in the order they were added, the later after the earlier, so the numbers a plugin patches stay.

### Where the port differs

- **Script 866 is also trek's.** The script object `EndOpening` takes it from, `aidyn:mapobject/0/I08/7` (Borg9 0x0FDB's object 7) at (12.6, −17.1, 60.3) with a radius of 10, is enabled while flag 5 is clear (derived 5424), and 866 sets 5 as it ends. A new game arrives about 4 from it, so trek there before 866 has played starts it, in 1.0 as in the port: a save of a new game's flags at the arrival plays 866 in trek.
- **A new game builds trek's world before the opening.** The original builds it only after script 866 has ended (`InitGameTrek` runs on `TrekLoop.Frame`'s first frame, with `TrekLoop.Restoring` clear, so the player arrives at the new game's place). The port builds it where the player arrives, plays the opening over it, frees it for 866's stage and builds it again there after: the same place and the same pictures.
- **The ending's credits end the game** by `Transition.GameOver`, which goes back to the title, as after the game over.
- **The Goblin Ambush's Strength is set back to its base.** `Combat.Exit` adds the leader's base Strength to its current, which puts it back after the second blow took it to 0 but doubles it when the battle ended before; `party.restoreStat` sets it to the base, the user's choice.

## Cheats

1.0 checks the name confirmed in the name entry, at the title's New Game and the Options' Rename alike (`InputMenu.OnA` `0x8002DDE4` on OK, `InputMenu.OnStart` `0x8002E15C`), against the Cheats string table's codes (`Cheats.Check`, `0x8003E940`): an exact `strcmp`, after the entry has made every letter small but the first and any after a space, so `Keepbusy` and `!bingo` are typed as the entry writes them anyway. A code is never the name: the name the entry opened on is copied back, and the entry stays open on OK. Its handler runs only while the pause menu exists (`PauseMenu.Widget`, `0x800D9558`), playing `0x0718` if it returned 1 and `0x0721` if it returned 0 (`!cheater` or `!bingo` used before, a model swap with no player body); at the title the name is put back silently. A name no code matches is taken.

The port does the same with the triggers: a name is a code when a trigger on `cheat.entered` checks for it (`Triggers.IsCode`). In the Rename the event is fired about it (`Triggers.Cheat`), and the accepted sound plays if a trigger went off and the rejected if none did, as the once-only codes' triggers don't once their flags are set; at the title the name is put back and nothing runs (`SystemMenu.Cheat`). The ops play no sounds of their own, as 1.0's handlers play none. The codes no trigger carries, the toggles, the model swaps and `!version`, aren't ported ([hardcoded content](../hardcoded-content.md#cheats)), so the entry takes them as names; `!gene` and `!gotmilk` are in the table but no code in 1.0 either.

## What stays off triggers

A conversation's end stays off triggers too. What follows one, its shop, training or battle, is the script's own ending op (`shop.open`, `training.open`, `battle.start`), already data a plugin patches, and `Transition.AfterScript` only finds whom it's with: the speaker at the end, or the wanderer talking, whose party a battle fights instead (`Conversation.End`, `0x80051ccc`, which never reads the endings table). A trigger on its end would restate the script, and a mod that wants more at a conversation's end puts it in the script's last node.

The world map's regions stay off triggers: which flag a chunk sets is the chunk's `region` (layer 1), and when it's set hangs on the sky, the minimap and the zone engine's mode, which no trigger condition reads, so a `chunk.entered` trigger would only restate the field ([ui](pause-menu.md#the-world-tab)).
