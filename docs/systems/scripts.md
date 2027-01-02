# Scripts: the Borg13 VM (roadmap 2.4)

`HBHT.Core.Scripts`. The ROM's format is in [dialogue](../formats/dialogue.md); the plugin's, with every op, is [below](#the-format).

`ScriptRunner` runs one script (`aidyn:script/0x…`) against the flag network and the game state. It ports the walk over the nodes (`DialogNode.cpp`) and the callbacks that carry out the ops (`dialogue.cpp`, `dialogmode.cpp`), from the debug build's machine code. `GameState.RunScript` makes a runner against the game: its flags, its world stream of random numbers and the flag that rolls skill checks 0–21. Conversations, cut-scenes and the editor's script page all start theirs there; the editor passes a world of its own that fixes skill checks by hand, starts from any node (`ScriptRunner.StartAt`) and goes on in a script that's changed as it played (`GoOnFrom`), neither of which the game uses.

## The format

A `script` record (`ScriptRecord`, `aidyn:script/0xHHHH`) holds its nodes (`ScriptNode`); the types' parameter docs say what each field is. The runner finds node *i* at position *i* (`ScriptRecord.NodeAt`). A base node's `index` is its number, which is its position; a node a mod adds to another's script is keyed by a name in its own namespace (`"mymod:askWork"`), which `links` may name too, and the loader gives it a position after the base's, a removed node leaving its position empty ([plugins](plugins.md#positional-lists), with a worked example of [adding a reply](plugins.md#adding-to-a-conversation)). `links` and `setup` take list operations, so two mods can each add a reply or an op ([plugins](plugins.md#list-operations)). The original's command numbers are only in the importer (`ScriptImporter`) and in the table below; [dialogue](../formats/dialogue.md) has the ROM's layout.

- **What a script is** is its `mode`: `Conversation`, `Cutscene`, `Backdrop`, `Sign` or `Help`. Only a cut-scene has a stage. In any other, unless a cut-scene runs it, `camera.*`, `screen.dip` and `actor.*` do nothing, but for `actor.animate`, which whoever speaks does in a conversation, and [`actor.express`](#an-expression). The loader refuses the ops a cut-scene alone can have (`TrackRules`).
- **A `note`** on a script or a node is for whoever changes the script next. Nothing in the game reads it.
- **A node's `lineOfAction`** is the 180° line for a cut-scene's shots from there on: `{ "left": …, "right": … }`, who is on which side of the picture, or `{ "off": true }` for none from there. It holds until another node says otherwise. Nothing in the game reads it either: it's for [the editor's gallery of shots](editor.md#the-shots-a-line-could-have).
- **A script names marks, not map objects.** A mark is a reference point's `mark`, counted from the number the script was started with (`ScriptStart.Marks`): a script object's `marks`, or 0 for a talker. So the same script staged by two objects can name different points.
- **The speaker is the node's.** Who says a line, whose portrait shows and who talks for the press that shows it. A node with none shows the fallback portrait, as books, signs, rumours and the help menu do. `ScriptRunner.Speaker` is the speaker of the last line shown (a menu's last choice), and `ScriptEnding.Speaker` is a shop's keeper or a training's trainer by the op, or else that.
- **Ops name what they act on.** An actor op names its actor, and the shop, training, experience and member-stat ops their entity. Nothing reads a speaker but the box. 1.0's ops act on "the speaker", whom the latest SetSpeaker named, so an op's actor could only be read by walking the graph back to it; naming the actor makes a node readable alone and lets one node move two actors. The runner still runs a node's effect and then waits for one wait.
- **Setup ops run in their order** as the node is reached. 1.0 runs the ones that set something up for later (`camera.time`, `battle.*`, `script.resetChoices`) in a pass before the cameras and actors (`Dialoug_commands`), and the importer writes them first.
- **A node's kind** is `Line`, `If`, `Menu` or `Case`, as in 1.0.
- **The condition** is what an If or a Case evaluates; on a Line or a Menu it's never read (one base node has one, kept as the data has it). **The effect** runs as a line is left, or at once for a menu or case.
- **Where an op can run** is its type's (`ScriptOp.Use`: setup, condition, effect, trigger, and a few in a wander node's [errand](wanderers.md#errands)), and `PluginSet.Validate` refuses it anywhere else, as it does a camera move with both or neither of `mark` and `entity`, and a `between` on a Case's condition, whose links select by theirs. An op no build knows loads as a plain `ScriptOp`, which does nothing; validation reports it. `lua` runs in every place, a plugin's Lua handler that asks for the ops its place allows ([lua](lua.md)): in a setup or a condition it only reads, and as a condition its return is the value.

### The ops

The set of ops is the `JsonDerivedType` list on `ScriptOp` (`ScriptOps.cs`), with each type's places from `ScriptOp.Use`; a new op goes there and in this table, which adds what each is in 1.0. The actor in force is the node's speaker in 1.0; the importer writes it (see [speakers](#speakers)). Marks, ticks, gold and arenas are numbers; `sound.play` names the sequence it plays, which 1.0 gives as an entry of its script sound table (`dialoug_SFX`, 39 entries, five of them played).

| Op | Parameters | Where | 1.0's command |
| --- | --- | --- | --- |
| `camera.cutTo` | `mark` or `entity` | setup | 4 CameraCutTo, 5 CameraCutToActor (a point of view: hides the actor) |
| `camera.lookAt` | `mark` or `entity` (`and`?, `face`?) | setup | 6 CameraOn, 7 CameraOnActor |
| `camera.turnTo` | `mark` or `entity` (`and`?, `face`?), `ticks`?, `steady`? | setup | 10 CameraPanTo and 9 CameraAngleToActor (eased); 8 CameraAngleTo and 11 CameraPanToActor (`steady`) |
| `camera.moveTo` | `mark` or `entity`, `ticks`? | setup | 12 CameraSineTo, 13 CameraSineToActor |
| `camera.follow` | `entity` | setup | 14 CameraTrackOn (the speaker; no base script uses it) |
| `camera.goRound` | `mark` or `entity` (`and`?), `degrees`, `ticks`?, `distance`?, `height`?, `steady`?, `loops`? | setup | none: [the port's](#going-round) |
| `camera.time` | `ticks` | setup | 15 CameraTime |
| `track.start` | `track`, `node` or `script` (`about`?, `marks`?), `loops`? | setup | none: [the port's](#tracks) |
| `track.stop` | `track` | setup | none: the port's |
| `track.signal` | `signal` | setup | none: the port's |
| `actor.spawn` | `entity`, `mark` | setup | 18 CreateActor |
| `actor.face` | `entity`, `mark` | setup | 17 FaceRefPoint |
| `actor.fade` | `entity`, `alpha`?, `ticks`? | setup | none: [the port's](#fading-someone) |
| `actor.look` | `entity`, `at`? or `mark`?, `turn`?, `nod`?, `tilt`?, `ticks`?, `eyesOnly`? | setup | none: [the port's](#looking-at-something) |
| `actor.express` | `entity`, `expression`?, `strength`?, `ticks`? | setup | none: [the port's](#an-expression) |
| `battle.addEnemy` | `entity` | setup | 16 AddEnemy |
| `battle.approach` | `approach` | setup | 20 SetCollideByte |
| `battle.arena` | `arena` | setup | 21 SetBattlefield |
| `battle.pace` | `pace` | setup | 22 SetAniByte |
| `script.resetChoices` | | setup | 60 ResetVisited |
| `check.member` | `entity` | condition | 23 CheckMember |
| `check.flag` | `flag` | condition | 24 CheckFlag |
| `check.skill` | `skill` (`aidyn:skill/n`) | condition | 25 CheckSkill (value n) |
| `check.item` | `item` | condition | 26 CheckItem |
| `check.bestStat` | `stat` (`aidyn:stat/n`) | condition, a flag's formula | 27 CheckBestStat |
| `check.worstStat` | `stat` | condition | 28 CheckWorstStat |
| `check.stat` | `member`, `stat` | condition | 29 CheckSpeakerStat (the speaker) |
| `check.partySize` | | condition | 30 CheckPartySize |
| `check.gold` | | condition | 31 CheckGold |
| `check.bestSkill` | `skill` | condition, a flag's formula | (the port's: the living members' best, with no roll) |
| `check.world` | `value`: `MoonPhase`, `PartOfDay`, `DayOfSeason`, `Season`, `DayOfWeek`, `Week` or `Precipitation` | condition, a flag's formula | (the port's: [flags](flags.md#the-engines-numbers)) |
| `check.terrain` | `terrain` | condition, a flag's formula | (the port's: 1 on it) |
| `check.subjectKind` | `kind` | a trigger's `if` | (engine code: the item the event is about, [events](events.md)) |
| `check.outcome` | `outcome` | a trigger's `if` | (engine code: how `battle.ended`'s battle ended, or `battle.ending`'s is ending) |
| `check.name` | `text` | a trigger's `if` | (engine code: the cheat code typed, `Cheats.Check`) |
| `check.round` | | a trigger's `if` | (the port's: the battle's round, from 1, on an event inside a battle, [events](events.md#inside-a-battle)) |
| `check.subjectSide` | `side`: `Party` or `Enemies` | a trigger's `if` | (the port's: 1 when the combatant the event is about fought on that side: `blow.landing`'s struck, `combatant.died`'s, `combatant.touching`'s toucher, `aura.overwhelming`'s aura, or `battle.lost`'s where the leader's death lost it; 0 on an event about none, so in 0–0 it asks for no one on that side) |
| `check.enemy` | `entity` | a trigger's `if` | (the port's: how many of the entity's combatants stand on the enemies' side of the battle) |
| `check.encounter` | `flag` | a trigger's `if` | (the port's: 1 when the battle an event is fired in is fought under that encounter flag, which 1.0 keys a battle's rules by) |
| `check.damage` | | a trigger's `if` | (the port's: the hit points the blow about to land takes, on `blow.landing`) |
| `check.striker` | `entity` | a trigger's `if` | (the port's: 1 when the blow about to land is that entity's combatant's, on `blow.landing`) |
| `check.hitsTaken` | | a trigger's `if` | (the port's: how many blows have hurt the combatant the event is about in this battle, before this one on `blow.landing`; the Goblin Ambush's count, `Combat.ShadowTurnsLeft`) |
| `flag.set`, `flag.clear` | `flag` | effect, trigger | 32 SetFlag, 33 ClearFlag |
| `script.end` | | effect | 34 EndDialogue |
| `script.call` | `scripts`, `about`?, `marks`?, `stopWhen`? | effect of a line | none: [the port's](#calling-a-script) |
| `screen.dip` | | effect | 35 FadeOut |
| `party.addGold`, `party.takeGold` | `amount` | effect, trigger | 36 AddGold, 37 TakeGold |
| `party.addItem`, `party.takeItem` | `item` | effect, trigger | 38 AddItem, 39 TakeItem |
| `actor.walkTo`, `actor.runTo` | `entity`, `mark`, `continues`? | effect | 40 WalkTo, 41 RunTo |
| `actor.animate` | `entity`, `request` (`aidyn:request/n`), `continues`? | effect | 42 PlayAnimation (value n) |
| `sound.play` | `sound` | effect | 43 PlaySound |
| `shop.open` | `keeper`: the keeper when no wanderer talks; a talking wanderer is the keeper | effect | 44 Shop (the speaker, a talking body's entity over it, `Conversation.Keeper`, `0x80050A34`) |
| `battle.start` | | effect | 45 Battle |
| `training.open` | `trainer` | effect | 46 Train (the speaker); the keeper teaches from its sheet or its `trainsAs`, and with neither the conversation just ends ([pause menu](pause-menu.md#training)) |
| `party.addMember`, `party.removeMember` | `entity` | effect, trigger | 47 AddMember, 48 RemoveMember |
| `script.randomLine` | `script`, `firstLineWeight`? | effect | 50 RandomLine |
| `actor.hold` | `entity`, `item`, `scale`? | effect | 51 ShowItem; `scale` is the port's |
| `actor.putAway` | `entity` | effect | 52 HideItem |
| `party.campHeal` | `heal`, `hours` | effect | 54 CampHeal |
| `party.addExperience` | `member`, `amount` | effect, trigger | 56 AddExp (the speaker) |
| `character.raiseStat` | `stat`, `entity`? (else the leader), `by` or `to` | effect, trigger; inside a battle on `combatant.joining` and `battle.ending` alone | (engine code: the Shadow quick with the Horn, `Combatant.Init`, and Alaron's stats as they merge, `Combat.MergeShadow`; [characters](characters.md#what-raises-a-sheet)) |
| `character.raiseSkill` | `skill` (a weapon skill too), `entity`?, `by` or `to` | the same | (engine code: `Combat.MergeShadow`) |
| `character.raiseSpell` | `spell`, `entity`?, `by` or `to` | the same | (the same) |
| `character.raiseProtection` | `entity`?, `by` or `to` | the same | (the same) |
| `script.wait` | `ticks` | effect | 57 Wait |
| `camera.wait` | | effect | 58 WaitForCamera |
| `track.wait` | `track` or `signal` | effect | none: [the port's](#tracks) |
| `cinematic.play` | `cinematic` | trigger | (engine code: [events](events.md)) |
| `script.start` | `scriptObject` | trigger | (engine code) |
| `credits.roll` | `final`? | trigger | (engine code) |
| `game.over` | | trigger | (engine code) |
| `party.learnTrueName` | `member` | trigger | (engine code) |
| `message.show` | `text` | trigger | (engine code: the windows' help and trek's journal notice) |
| `party.heal` | `member` | trigger | (engine code: the Goblin Ambush's end) |
| `party.restoreStat` | `stat`, `member` (else the leader) | trigger | (engine code: the Goblin Ambush's end) |
| `body.size` | `entity`? (else everyone), `scale`?, `head`?, `held`?, `toggle`? | effect, trigger | (engine code: `!balloon`, `!bigw`, `!flea`; [sizes](characters.md#sizes)) |
| `player.jump` | `on`?, `toggle`? | effect, trigger | (engine code: `!flea`; [jumping](movement.md#jumping)) |
| `world.showPlace` | `on`?, `toggle`? | effect, trigger | (engine code: `!version`; [events](events.md#cheats)) |
| `trek.returnTo` | `place`, `position`, `heading` | trigger | (engine code: the Goblin Ambush's end, `Zones.SavedPosition`) |
| `battle.heal` | `member`? (else the leader), `amount`? (else in full) | trigger, on an event inside a battle | (engine code: the Goblin Ambush's start, `Combat.Init`; [events](events.md#inside-a-battle)) |
| `battle.lockLine` | `text`, `speaker`? | trigger, on an event inside a battle | (engine code: the Goblin Ambush's fall, `TurnOrder.Defeat`) |
| `battle.victoryLine` | `text`? (else none) | trigger, on `battle.won` | (engine code: the Goblin Ambush's quiet win, `TurnOrder.Victory`) |
| `battle.spare` | `wakes`? (an hour) | trigger, on `battle.lost` | (engine code: the Goblin Ambush's spared loss, `Combat.NonLethal`, `Combat.StateDefeat`) |
| `battle.hold` | `frames` | trigger, on `battle.lost` | (engine code: `Combat.StateDefeatWait`) |
| `battle.damage` | `amount` (1–255) | trigger, on `blow.landing` | (engine code: the Goblin Ambush's hold on Alaron, `Combatant.ShadowFightTrick`; [events](events.md#inside-a-battle)) |
| `battle.keelOver` | | trigger, on `blow.landing` | (engine code: the Goblin Ambush's keel-over, `Combatant.ShadowFightTrick`, `Combat.ApplyHit`) |
| `battle.aura` | `entity`, `squared`? | trigger, on `round.ending` | (engine code: the Shadow's aura, `Combat.ShadowAura`; [events](events.md#inside-a-battle)) |
| `battle.interrupt` | `text`?, `frames`?, `entity`? | trigger, on `round.ending`, `combatant.touching`, `aura.overwhelming` | (engine code: the Shadow's two endings, dissipating, `Combat.ShadowDissipates`, state 29, and merging, state 17) |
| `battle.seek` | `target` | trigger, on `combatant.joining` | (engine code: the Shadow walking at Alaron with the Horn, `EnemyAI.RunStyle`) |
| `menu.open` | `menu`, `values`? | effect, trigger | (the port's: [a menu of a mod's own](menus.md#a-menu-of-a-mods-own), up as the conversation ends) |
| `menu.close` | | effect, trigger | (the port's) |
| `menu.set` | `value`, `to` or `rows` | effect, trigger | (the port's) |
| `world.regate` | | effect, trigger | (the port's: the loaded chunks' map objects are gated again as the conversation ends, or once trek next has nothing up, [map objects](map-objects.md#gating-again)) |
| `lua` | `file`, `handler`, `reads`?, `writes`?, `args`? | any, and a trigger's `if` and `do` | (the port's: a plugin's Lua handler, [lua](lua.md)) |

Not written: 3 SetSpeaker (the node's `speaker`), 1, 2, 19, 55 and 59 (never read), 53 (does nothing, and is always its node's only effect), and 49 (crashes the original; no script has it). A CheckItem of an ID with no record always gives 0, as no condition does, so it's left out. A ShowItem of anything but an item holds nothing, as the original finds a model only for an item's DB types (`ItemTables.ItemModels`, `0x8006d018`, its table at `0x800d2fac`), so it isn't written and `actor.hold` names an item. A second effect, which 1.0 never runs ([dialogue](../formats/dialogue.md)), is left out.

- **`continues`**, left out, is 1.0's way: a walk, a run and a cut-scene's animation wait; a conversation's animated line doesn't (below). `true` cues the op and moves on. Camera moves never wait; `camera.wait` does.
- **Numbers say what they do.** The camera ops are named for the move: `camera.cutTo` and `camera.moveTo` place it, `camera.lookAt` and `camera.turnTo` aim it, at once or over time, where 1.0's `CameraAngleTo` on a point pans at a steady speed and on an actor eases, and `CameraPanTo` the other way round (jump table `0x800d1d80`). `turnTo` is eased unless it's `steady`. A move takes its `ticks` itself, where 1.0 needed a `camera.time` op before it (which stays, setting the time of the moves after it).
- **`ticks`** on a camera move overrides `camera.time`'s, which 1.0 keeps across nodes from 60 at the start: the importer leaves the `camera.time` ops as they are.
- **`firstLineWeight`** is how many chances the other script's first node has against one each for the rest. 1.0's roll counts a blank node some scripts end with, and shows node 0 for it; the random lines whose target ends with one have 2.

### Speakers

The importer gives each node the speaker 1.0's walk leaves in force when it's reached (`ScriptImporter.Speakers`): its own SetSpeaker, else the speakers of the nodes that link to it, found to a fixed point. A menu sets each choice up in turn as it shows them (`ShowMenu`), so a choice without its own takes the choice before it, and the first choice the menu; that's what makes Alaron ask "What's Sheridan got to do with it?" (1091 node 65) and "Why do you guard the inside of this gate" (10922 node 10) where the menu's speaker is someone else. A SetSpeaker naming no record (0xCCCC, script 7103 node 0) sets no one. Only a node that shows a line, one with text or a random line, has its speaker written.

A line has no speaker where its script names none on any way to it (narration, rumours, books, signs, the help menu), and in two odd nodes: 2413 node 7 ("Boy... BOY!", reached through flag checks before any speaker) and 1426 node 5, which nothing links to. Two lines are reached with different speakers in force:

- **Script 1446 node 6, "Farewell."** (Cadme's talk, `aidyn:script/0x03B9`) follows Alaron's "I have no time to tell it now." at node 5, and five of Cadme's closing lines, after which 1.0 shows Cadme's portrait. It's split, the user's choice (`ScriptImporter.SplitNodes`): node 5 goes to a copy added after the script's last node, Alaron's, and node 6 is Cadme's, so each way shows the speaker 1.0 shows.
- **Script 1470 node 37, "Let's see what the old man has."** has a hand choice (`ScriptImporter.HandSpeakers`): the node aims the camera at Alaron (`CameraOnActor`), so it's his.

Elsewhere where the ways disagree, the importer takes the speaker of the lowest-numbered node that leads in with one. In the base scripts those are only textless cut-scene nodes holding camera moves onto marks, which name no actor, so the choice changes nothing.

What a speaker on the node can't follow: 1.0 shows a choice that has no SetSpeaker under whoever the choice before it set, which with that one taken and hidden is the menu's; the port shows the first showing's. And an effect run as a choice is left reads the speaker the last choice set up; the port's names the chosen choice's. No base script's choices differ that way.

### Places in the party

Wherever a script names an entity it can name someone by their place instead (`Who`): a node's speaker, an actor op, a camera, `check.member` and `check.stat`, joining and leaving, experience and raises, a shop's keeper, an enemy, and what a `lua` op reads and writes. The base game's scripts name none.

| ID | Is | In a text |
| --- | --- | --- |
| `hbht:who/leader` | whoever leads the party | `{player}` |
| `hbht:who/companion/1`, `/2` and `/3` | those with the leader, in the party's order | `{companion1}` to `{companion3}` |
| `hbht:who/subject` | whom a [called](#calling-a-script) script is about | `{subject}` |

The places are the engine's and not the game's, so they're in `hbht`, a namespace no plugin can have ([ADR 0004](../adr/0004-record-ids.md)). They're IDs of a type, `who`, that has no records, so everything that reads an entity's ID, the schema, `RefersTo`, the forms and the atlas among it, takes one with no case of its own, and `{ "op": "actor.spawn", "entity": "hbht:who/companion/1", "mark": 902 }` says what it means. `RecordId` knows the five keys, so a misspelt one is refused as the file is read. The runner puts the entity in an op's place at one point (`ScriptOp.With`), before it's carried out, so a cue, the box and a battle only ever have entities. An op that gains an entity field needs its line there, which `ScriptCallRecordTests` checks. Because a `who` has no class, `PluginSet.TryGet<EntityRecord>` of one throws: code that reads an op as it's written asks `Who.Is` first.

- **Who has them is settled as the script starts** (`ScriptCast`) and is the same to its end, in whatever it calls. Someone who leaves keeps their place: they're still on the stage, and may have something to say. No one moves up. So `check.member` of a place asks whether whoever has it is in the party *now*, which is how a scene sees that they left. Someone who joins on the way gets no place, as the scene that has them join knows them by name.
- **A place that no one has is quiet**, so that a scene can be written for a full party and played with any. An op about it does nothing and waits for nothing, a check of it is 0, and a `lua` op that names it isn't called. A line it says, or that names it in its text, isn't said, but what the node does is done, and its link is gone on by. A choice it would say isn't offered, a case doesn't count one among its matches unless there's no other, and a random line isn't shown. A menu or a case it says is shown with no speaker, as the talk can't go on without one.
- **An actor by place is on the stage** whether or not the script's `entities` lists them (which 1.0's scenes do for who may be spawned), as the script can't know who they'll be.
- **A trigger has no places**, as nothing has fixed them. `PluginSet.Validate` refuses one there.

### Calling a script

A line can run other scripts on the same stage as it's left:

```jsonc
{ "op": "script.call", "scripts": ["mymod:script/oath", "mymod:script/feast"], "about": "hbht:who/companion/1",
  "stopWhen": { "op": "check.flag", "flag": "mymod:flag/refused" } }
```

Each plays from its start to its end, in order, and then the walk goes on from that line. Flags say how they went; nothing is handed back. Each script being run is a `ScriptFrame` over its caller's (`ScriptRunner.Frames`, the last of them `Playing`), and the caller's `Ran` counts how many of its call's have been started.

- **One is done** at `script.end`, or at a line or a test with no link where it has no menu or case of its own to go back to. Going back never crosses into the caller's, or into the script before it in the list. So a called script with a menu ends as any conversation does, by `script.end`.
- **`stopWhen`** is a condition, checked before each script, the first too. Once it holds, those left aren't run. It isn't checked after the last, or for an empty list.
- **An empty list** goes straight on, so a script can be made for other mods to add to.
- **Its own:** the nodes that have been taken and what a line goes back to, both fresh each time one is run, so its choices are all there the second time; `script.resetChoices` clears only its own. **Shared,** as they're about the scene: skill checks made and what the map object remembers (a check isn't rolled again by being asked in another script), the actors spawned, `camera.time`, the enemies gathered with their arena, approach and pace, and the party's places.
- **`about`** is whom they're all about, their `hbht:who/subject`. Without it, that's whom the caller is about. About a place no one has, none is run.
- **Marks** count from where the caller's do, and the call's `marks` on top, the same for each.
- **Its `done` flag** is set as each ends, before the next is run or the caller goes on.
- **What ends a script in the runtime** ends them all, with those not yet run: a shop, training, a battle or a camp heal inside a call has nowhere to come back to. Every `done` flag is set, the inmost first, and a battle is by the `won` and `battleRules` of the script that starts it, else the first's. `Skip` and a fault end them all too, and a fault says which script it was in.
- **Which can call which** (`ScriptRecord.CanCall`): one of its own mode, or a conversation from a cut-scene, which shows lines as one does. A cut-scene can't be called from a conversation, having no stage there. It's all played as the first one's mode, so `script.ended` is fired for the first alone.
- **Only a line can call.** A menu's and a case's effects run before they show, and again each time the talk comes back, and an If's never does as the first node.
- **One that calls itself** faults at sixteen deep (`MaxFrames`). One that goes round without showing anything still faults at 10,000 nodes, counted across all of them.

By itself, as `mod talk` and the editor's Play have it, a script that others run is about the first whom a caller names, and ends where it would go back (`ScriptStart.About`, `IsCalled`). The game starts none so.

The playthrough bot plans through calls (`ScriptWays`), how far through the list being part of where the walk is. It plans with no one but the leader in the party, so what's done by a companion's place isn't planned for, and what's done by name is. No save or tape holds a place in a script: a game is saved in trek, and a tape has the player's input.

**Why only a list,** with no `script` beside it for one: no release has had `script.call` and the base game has none, so nothing old needs the other shape. With one shape, the form, the schema and everything that reads a call have one case, and a mod can `$append` to any call there is, not only those whose author thought of it.

**Why `stopWhen` has a `between`:** without one a test needs exactly 1, and `check.partySize` is a number. A trigger's `if` and an If node have the same need and say it with `between` (`Check.Holds` is all three's), so "there's room" is `{ "op": "check.partySize", "between": { "min": 0, "max": 3 } }`, and there's no op for it alone. `ScriptNotes` says so in the editor where a number has none.

**Making room in a full party** ([a companion](../modding.md#a-companion)) is what the list is for. A recruiting scene checks `check.partySize`, runs a shared script about whoever would join, and checks again. The shared script is one line with a call, whose list each companion's mod appends its own script to. 1.0's recruiting scenes ask by a chain of Ifs: is he here, else is she here, else. Two mods that each add someone to a chain both rewrite the last If's second link, and one is lost. The scene needn't know who was asked or who left, and the order is the mods' load order. `RecruitingSceneTests` plays it with three plugins over the import, and makes it through the editor's session. The base plugin's twelve scenes keep their own chains, as the ROM has them, and the [bugfix mod](bugfix-mod.md#making-room-in-a-full-party) has them share a script.

### Tracks

A cut-scene can start a part of itself, or another cut-scene, to run beside the rest: a **side track**. The rest is the **main line**, which alone talks to the player. The base game has none.

```jsonc
{ "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "Something's wrong.", "links": [1],
  "setup": [ { "op": "track.start", "track": "folk", "node": 20, "loops": true } ] },
// … the talk goes on, and a line of it has { "op": "track.stop", "track": "folk" }
{ "index": 20, "kind": "Line", "effect": { "op": "actor.runTo", "entity": "aidyn:entity/0x022F", "mark": 2006 }, "links": [21] },
{ "index": 21, "kind": "Line", "effect": { "op": "actor.runTo", "entity": "aidyn:entity/0x022F", "mark": 2005 } }
```

- **`track.start`** names the track, and where it's written: a `node` of this script or a `script` of its own, from its node 0, with `about` and `marks` as a [call](#calling-a-script) has them. It begins once the move that started it is done, in the same tick.
- **It ends** at a line or a test with no link, at `script.end`, or as it's stopped. It has no choices to go back to. One that `loops` starts over with the next tick instead. What it had going as it ended goes on.
- **Its waits are its own**, for what it set going: `script.wait`, a walk, an animation, `camera.wait`.
- **`track.wait`** holds the line that runs it until a `track` is done, or a `signal` is given by `track.signal`. A signal stays given to the end of the cut-scene, so it doesn't matter which comes first. For a track that loops it waits to the end of the round it's in, and for one that isn't running it doesn't wait. So two strike together by each giving a signal as they arrive and waiting for the other's.
- **`track.stop`** ends it where it is: whoever it's walking stands, its camera moves end, and an animation plays out. It also stops what a finished track left going, such as the camera going round.
- **Started again** under the same name from the same place while it runs, it runs on, as a menu's setup is run each time the talk comes back to it. From another place, the new one takes the old one's place.

**Only the main line says, asks or changes anything.** How far a side track has got depends on how fast the player reads, and what the game remembers can't. So a side track takes the ops that stage a scene (`ScriptOp.IsStaging`), Ifs and their checks, `script.call` of a script that only stages, `script.end` and the `track.*` ops. `TrackRules` refuses a line with text, a menu, a case or any other op wherever a track can come to one, in what it calls too, and names the node. The runner ends a track that comes to one anyhow. The `done` flags of what a track runs aren't set.

**The player reads on.** Only the main line's own waits and camera moves drop a press. `camera.goRound` that `loops` never does, even on the main line, as it has no end to wait for.

**The main line's end is the scene's**: a battle, a shop, `Skip` or a fault ends every track, and what's moving goes on moving under the fade, as the main line's does. A track can't end the scene.

#### Whose an actor and the camera are

The last line to do something with an actor has them (`CutSceneActor.SentBy`), and so with the camera's place, and with its aim. A line whose actor or camera has been taken stops waiting for it and goes on. Nothing is queued, refused or blended: a rule of rank between tracks would be one more thing to know, and the last word is how 1.0's ops treat one another. So the cut that ends a talk takes the camera from the track that has been moving it, and needs no `track.stop`.

- A press asks its speaker to talk ([the box](#the-world-it-plays-in)), but not one whom a side track is walking or animating.
- In a tick the main line comes first, then the tracks in the order they were started, so a scene plays the same each time.

#### When something's wrong

A mistake ends in a message, never a hang. A track's fault ends that track alone: the scene goes on without it, and what's wrong is in `ScriptRunner.Problems`, which the session warns of.

- **Eight tracks at once** (`MaxTracks`). A ninth isn't started.
- **10,000 nodes** in one move without showing anything, counted across all the lines, is a fault as before. A track that loops and waits for nothing goes round once a tick, so it's no hang, and the script's page notes it.
- **A wait that nothing can end**, each line waiting for another, is let go at once. One that something may yet end is let go after two minutes (`MaxTrackWait`).

**A conversation in trek has none of this.** It has no stage: the world goes on round it, whoever's about belongs to their wandering, and its cameras are the player's setting's, the original's or the enhanced. Tracks and `camera.goRound` in one are refused, as `and` is, with a message to make it a cut-scene. A conversation that a cut-scene *calls* is read over the cut-scene's tracks.

`ScriptRunner` has a runner for each track (`ScriptTrack.Runner`) and gives each cue its track; `CutScene` keeps the waits by line and `ScriptCameras` the moves. With no track each of them does as it did.

### Going round

`{ "op": "camera.goRound", "entity": "hbht:who/leader", "and": "mymod:entity/tam", "degrees": 90, "ticks": 900, "loops": true }` takes the camera round someone, a `mark`, or the middle between two.

- **From where it is**, at the distance and height it has, unless `distance` (across the ground) or `height` (over their eyes, or over the mark) says what they come to be by its end. A cut in the same setup comes first. The aim eases to the middle over a second, so `camera.lookAt` the same two beforehand has it still.
- **`degrees`** is clockwise seen from above, and less than 0 the other way. 0 stays with them at one side, for people who walk.
- **`ticks`** is how long it takes, or `camera.time`'s. It eases in and out over a second at each end, unless it's `steady`. One that `loops` goes on at that speed until another move takes the camera or its track is stopped.
- **It follows them** as they move, an eighth of the way a tick, so that no one's step shows in it.
- **It goes through what's in its way**, as every scripted move does.

`and` is a second person for `camera.lookAt` and `camera.turnTo` too. Where one of the two is a [place](#places-in-the-party) no one has, it's the other alone.

### At a face

1.0 aims at an actor by the height their record gives their body, a little under its top, which is right for most who stand up straight. Cradawgh stoops, and it's well over his head. With `face`, `camera.lookAt` and `camera.turnTo` aim at where their eyes are as their animation has them (`CutSceneActor.Face`, which `actor.look` goes by too), and with `and` at the middle of the two faces. It's taken as the line is come to, so the camera doesn't bob with them. Someone with no head that can be told is aimed at by their height. It's for cut-scenes, as `and` is, and nothing of the base has it.

## Its boundary

- **Rules** go to the flag network, and to `IScriptWorld` for the party, inventory, gold, skills, stats and experience ([characters](characters.md)). Where the debug build crashes on a failed call (taking an item the party doesn't have, adding to a full party, giving experience to a non-member), retail carries on, and so does the runner.
- **Presentation** goes out as cues on `IScriptHost` (ADR 0003): cameras, spawning, facing, walking and running, animations, held items, sounds and the fade. The runtime carries them out, and tests record them.
- **The player** answers the page: `Continue` moves on from a line, `Choose` takes a choice, and `Skip` ends the script, as the debug build's B does; 1.0 has no skip. While the scripted camera moves, the original drops input (see [cut-scenes](#cut-scenes)).
- **The player's name.** The runner replaces `{player}` (`ScriptRunner.PlayerToken`) in every line, choice and random line with the party leader's name as the page is made, so a rename ([ui](pause-menu.md#renaming-alaron)) shows on the next page. With no one in the party it's the name of whom a new game starts with (`GameState.PlayerName`).
- **Waits** end with `Resume` from the runtime, on the runner of the line that waits: an actor arriving, an animation ending or the camera stopping. `Step(ticks)` counts down `Wait`, whose operand is in ticks.
- **Map objects remember** a skill check's result and a random line's roll (the original's `VoxelChart`, the port's `MapObjectMemory`: [saves](saves.md#map-objects-memory)), through `IScriptWorld.TryRecall` and `Remember`. So talking to someone again can't reroll a check or a rumour. Troubadour checks aren't remembered.
- **Randomness** comes from an `IRandom` stream (ADR 0006). `Lcg` is the original's generator, and `Range` is `Random::Range`.
- **Gating again.** The flags gate a map's objects as its chunk loads, in 1.0 as in the port, so what a plain conversation or sign changes shows when the chunk next loads ([wanderers](wanderers.md#talking)), or at once with `world.regate`. After a cut-scene, backdrop or help script trek's world is built again (`Conversation.RebuildsTrek`), as 1.0 builds it. [Map objects](map-objects.md#gating-again) has what 1.0's reloads keep and what the op does.
- **Flags and the journal.** `flag.set` and `flag.clear` only write (`Dialogue.Effect`, `0x8004f7b8`, ops 0x20 and 0x21), and `check.flag` reads (`Dialogue.Condition`, `0x8004f680`, op 0x18), bringing the network up to date when its flag is derived. So in 1.0 a journal entry a script sets waits for something to read a derived flag; the port tells it as trek next has nothing up, the user's choice ([flags](flags.md#when-the-network-comes-up-to-date)).

- **Gold is read whole**, the user's choice. The party's gold is 32 bits in 1.0 too, but `check.gold` reads its low half (`Dialogue.Condition`, `lhu` at `0x8004f77c`), and a playthrough that sells what it finds passes 65,536: with 70,000 gold 1.0's party reads as having 4,464, and the troll whose toll is 20,000 (script `0x046B`) turns it away. At exactly 65,535 a case finds no match and faults. The port compares the whole amount, and a mod's `party.addGold` and `party.takeGold` can be of any size.

## How it walks

A node is **reached** when the walk arrives at it, and its setup ops run in order. It's **left** when the player moves on from it, and leaving runs its effect. 1.0's condition and effect checks (`dialoug_func_b_check`, `dialoug_func_c_check`) stop at the first one, which is why a node has one of each; ops 55, 59 and 60 aren't effects in the jump table. Where the walk can go on without the player, through an If or a line with no text, it does so at once. The condition ops, and the effect ops that change the game's state (the flags, gold, items, members and experience, with their sounds), are `ScriptOps`, which the plugins' triggers run too ([events](events.md)); the runner gives it its kept skill checks and the map object that started it.

- **Lines** show their text. Leaving one goes to its link. With no link, it goes back to the last menu or case, which is reached again: its setup and effect run again, and it's shown with the choices not yet taken.
- **Ifs** take their first link when the condition is **exactly 1** (`bne v0, 1`, not nonzero), and their second otherwise. Every base-game condition in an If is 0 or 1, so this only matters for mods. With no link to take, one does as a line with none: it goes back to the last menu or case, or a called script or a side track is done. In a script by itself with nothing to go back to, that's a [fault](#faults). Every base If has both its links.
- **A menu or a case is reached as one whatever leads to it**, a line, a test or a case's one match, and is then what a line with no link goes back to. No base script has a test or a case that leads to one: 1.0 would show its text with no choices and crash on the next A. The port goes on, for mods, as "if they've met say this, otherwise the menu" is the commonest talk there is. As a choice of another menu it still can't be left, and faults.
- **Cases** show their text and evaluate their condition. They count the links whose own range holds the value (each link's, not the case node's), taken or not. With two or more, the untaken matches are offered as choices. With fewer, the value is kept, and when the player moves on, the first untaken match is taken. The value is kept whole; 1.0 keeps 16 bits, with 65535 its mark for none.
- **Menus** show their text and their untaken choices. Each choice is reached as it's added, so its setup ops run then, and a page's choices can have different speakers. Backdrops and the help menu offer taken choices again, and a backdrop's choice loop tests the next choice's slot after moving on, so it shows every choice.
- **Visited** is set when a node is left, not when it's reached. So a choice that ends the script is never marked, and it stays on offer.
- **Effects that end the script** (end, shop, battle, train, camp heal) end it at once. A cut-scene, backdrop or the help menu sets its done flag however it ends, including by `Skip` or a fault.

A page is the line and the choices under it, as the original's `diags` list holds them, with room for 9. The line loses its leading spaces, as `look_for_dialouge_v_Num` trims them, but choices keep theirs. When the first choice has the same speaker as the line, a conversation shows the line alone first and then the choices under Alaron's portrait (`DialougeClass::Setup`). What A does on a page is the core's `DialogueBox.Accept`, which every mode shares: it brings up the choices behind a line shown alone, else takes the cursor's choice or moves the script on.

## Ops that need more than a flag

- **`script.randomLine`** rolls 0–100, which the map object remembers, and picks a node of the other script by `roll / 100 / (1 / count)` in single precision, where the count is its nodes and its first line's extra weight: 1.0 counts a blank node some scripts end with and shows node 0 for it, which `firstLineWeight` 2 says. Twelve rumour scripts end in one, so they show their first rumour about a third of the time, twice as often as each of the others. The line shows under the speaker of the node that asked for it, and moving on leaves that node. The other script's text doesn't go through the player-name and escape processing the main script gets at load, but no rumour uses either.
- **`check.skill`** asks for the party's skill check once per script (`Party::SkillCheck`, a roll against the party's best: see [characters](characters.md#the-party)), keeps it, and remembers it on the map object. The base game only checks Diplomat, Loremaster and Troubadour. While the state flags record's `randomSkillChecks` flag (3717, a debug option) is set, it rolls 0–21 instead, after the lookup.
- **`actor.animate`** waits for the animation to end in a cut-scene, which only animates actors it has spawned ([actors](#actors)). Nine conversation nodes use it too, all lines, on handovers and dismissals (in 890, `0x037B`, `0x0387`, `0x041B` and `0x046C`), mostly request 19, a give-or-take gesture. **In 1.0 they never play.** The line shows as any line does, its speaker talking for the press that brought it up; the effect, run as the line is left, looks the actor up from the page it has just cleared (`FUN_800591e4`), finds no one, and waits for A with the same line showing again, so the line takes A twice: the lighthouse keeper's "Here... take the key" (Borg13 890, `aidyn:script/0x037A`, Overworld E15), then Alaron's "Thank you.". Some of the nine couldn't play anyway: the Male Commoner's actor (`aidyn:actor/0x27C4`, the keeper's and Batrin's) has no state for 19, and `0x037B`'s node 26 sets no speaker of its own.
  - **The port fixes it** in conversations, the user's choice ([ADR 0018](../adr/0018-the-port-fixes-bugs-and-sets-enhancements.md)): `ScriptRunner.Show` cues `AnimateCue(actor, request)` as an animated line shows, for the op's actor, the speaker the box shows (so `0x037B`'s 26, "Get out of my sight, worm!", is the Marquis's, from node 25), the line shows once, and the effect does nothing. On a line that says nothing, which only a mod's conversation has, it's cued as the line's walked through, for what shows next. `Conversation` asks the speaker's body for the request in place of the talk for that press ([wanderers](wanderers.md#talking)) if its actor has a branch for it in any state, and otherwise the speaker talks, as the keeper does; Alaron reaches out as he takes the key (his actor's state 33). Cut-scenes are as 1.0 has them.
- **`battle.start`** hands over the enemies from `battle.addEnemy` (a thirteenth faults), the arena (above 27 becomes 0), the approach and the pace, whether the party can flee (not in cut-scenes), and the record's `won`, as the ending's `BattleSetup` (`HBHT.Core.Combat`). In a conversation with someone who wanders, the original fights their party instead, under its flag C, in the arena their chunk's terrain chooses, with the bytes 0 and fleeing allowed (`BattleSetup.Against`, [combat](combat.md#in-and-out)), and a shop or training has them keep it rather than the op's keeper (`set_shopkeep`).
- **Where an ending leads** is decided in the core (`Transition.AfterScript`): the hours a camp heal or a camp scene passes, then the keeper's shop, their training, or the battle where the script ran. A keeper with no shop, or no keeper for training, is said instead, where the original would crash or open empty lists. Trek carries out a conversation's ending, the session a cut-scene's.
- **`party.campHeal`** heals the party by `heal`, a share of the most (1 in every base script), and ends the script, and `hours` pass (8). A camp scene (`rests`) adds the camping record's, eight more, so a camp heal in one would pass sixteen.
- **`party.addMember` and `party.removeMember`** add and take away members, with their flags and kept sheets ([characters](characters.md#joining-and-leaving)). Retail ignores whether it worked: the scripts check the party's size first. `party.addMember` working in a conversation tells the runtime that the one talking leaves the map rather than going back to wandering ([wanderers](wanderers.md#joining)).

## Faults

Where the original crashes, or reads past its nodes, the runner ends the script as `script.end` would and puts the reason in `Ending.Fault` (the debug build sets `borg13End` after its crash message). The faults are: a menu or case with no text, leaving a menu or case (one whose choices are all taken, a case with no match left, or one offered as a choice), a line, or an If, with no link to take and nothing to go back to, a thirteenth enemy, a random line from a script that isn't there, a move on that leaves nothing to show and nothing to wait for, a call that can't be made ([calling a script](#calling-a-script)), and a walk through 10,000 nodes without showing anything.

One script's data softlocks 1.0:

- **Node 24 of script 1040** (the harbour reunion, id 2192) is Dougal's line, and it lost its link to node 25 (its siblings have one, and an op 2 naming the next node). Talking to Keelin in Port Saiid's inn with Dougal in the party, 1.0 reads a node past the end of the script and softlocks on an empty dialogue box with no portrait. The runner ends the scene there, setting its done flag, so the reunion and Keelin's joining don't play. The user chose not to link the node in the import: the [bugfix mod](bugfix-mod.md#making-room-in-a-full-party) mends it.
Left as 1.0 has it, as the bugfix mod is for what crashed or softlocked: after the merge (script `0x04E7`) a point-of-view cut from Alaron's eyes hides him, and node 38's `camera.lookAt` doesn't show him again, so the camera follows his shadow until the next cut.

**The Erromon library's unfinished book** is 1.0's own too: the one script object in the base game whose script is a conversation (`aidyn:mapobject/7/A09/2`, beside five books that are backdrops). `Script.Start` (`0x8004ff80`) starts it by its mode as any other, so Alaron says the placeholder "Hey, dude, this dialog isn't BORGED yet" (`0x03E2`) in the conversation box.

## Cut-scenes

`CutScene`, `CutSceneActor` and `CutSceneStage` in `HBHT.Core.Scripts`, with `ScriptCameras` in `HBHT.Core.Cameras` and `ScreenFade` at the core's root. From 1.0's machine code.

### The world it plays in

- **Starting.** A script object (walked into or used) or a talker whose script is a cut-scene calls `dialoug_func`, and `funcs0[1]` (`0x80051e04`) starts trek fading out, at 1/30 a tick (`FUN_80024c54`). Trek runs on under the fade, clock and wanderers too, but the player's input is dead. Once the screen has been black three frames, trek frees its world (`clear_HUD_elements`): the chunks, the wanderers and the player's body, keeping where the player stood, his facing and the camera's place.
- **The stage** is the script object's staging chunk (its `stage`, a chunk ID): every one of the 271 cut-scene objects has one. A talker's cut-scene stages in **the chunk the player is in** (`monsterpary_func` passes `gameVars.mapShort1/2`), with marks from 0, and sets the party's flag B. `DialogueModeInitPrescripted` (`0x800515a8`) loads the 3×3 around it, gated by the flags as trek does, **without npcs' and encounters' bodies** (`look_for_monsterparties` returns in the dialogue state, `0x8000ef20`), and puts the camera at the stage's corner looking along X. Then the script's first nodes run, which spawn its actors and cut the camera (every cut-scene's first camera op is a cut), and the screen fades in over a second, 1/60 a tick.
- **Marks** are looked up in the staging chunk's map alone, by the reference point's `mark` (`FindReferncePoint`, `0x8000b6f0`), and nothing checks for a miss: the original reads address 0 and crashes. A chunk holds each staged scene's points in a block of its own, named for the scene (I08's `StageA_1156` block is 257–291, Edur's), and a script object's `marks` is its block's start less 1. Every point the 271 objects' scripts name is there.
- **Talkers' cut-scenes from marks 0.** Each of the 9 parties whose cut-scene names a mark their chunk lacks also has a script object for the same script, whose `marks` finds them all: Edur in I08 (`0x0391`), Keelin in Terminor (`0x0382`) and seven more; three of them (Dougal in Terminor C05, and the parties in Overworld F08 and L16) are silent, so only 6 talk. Talking to the body runs the script from 0, so it reads the chunk's first block, another scene's points, and crashes where that block has no such id. Edur's object is walked into, 14 across, so the player meets it first. Keelin's is used with A, 1.2 from her body, so which one A reaches depends on his facing ([what A reaches](map-objects.md#what-a-reaches)); from her body, her scene crashes after "Kisses." at her walk to point 34 whenever she isn't recruited (`TLB-FETCH` at `0x8004fbd4`, WalkTo's read of a missing point).
  - *In the port* each of the 6 that talk is an npc with a `marksFrom`, that script object, which the importer finds: for an npc that isn't silent, a script object in the npc's chunk that plays the same script and whose `marks` find every mark the cut-scene names in its stage, where marks 0 in the npc's chunk don't (`MapImporter`, [maps](../formats/maps.md#chunks-in-the-base-plugin)). Talking to the npc starts the cut-scene as the object would, from its marks on its stage (`TrekLoop.TalkerLaunch`), so Keelin's scene plays to its end from her body as from the object. That's the port's fix, chosen by the user (ADR 0018). In Keelin's, Sholeh's mark (31, `8/C05/68`) is inside a bookcase's collision, which has no top, so the spawn finds no ground and she falls from 1.95 as the push carries her out; 1.0's spawn and push are the same, so it's left. The six: `0/C15/39` (0x0420), Edur `0/I08/19` (0x0391), `0/I08/27` (0x039A), `0/I19/4` (0x044E), `4/I01/5` (0x0377) and Keelin `8/C05/17` (0x0382), each `aidyn:mapobject/…`. Elsewhere a miss is noted in `CutScene.Problems` and the op skipped, so an actor stays put while the scene ends.
- **Each tick** (`Dialog_GameState` state 1): the actors within 30 of the camera's aim move and animate (`ProcessPlayers`, `Body.Near`), then the script's cameras; the sky, clouds and weather go on, but **the clock stops**, and map objects, trigger triangles and chunk streaming don't run (`handleZoneEngineFrame` with no player). The near and far planes are 0.1 and 125 rather than 1 and 180 (`RenderZones`, `0x8000d66c`), which brings the fog in to about 21 units ([rendering](rendering.md#the-n64-material)).
- **The box** is the conversation's (`DialougeClass`), and the player's A moves it on, but presses are dropped, not kept, while the screen fades, while the script waits (a walk, a timer, an animation or the camera: each of those also frees the box, so it disappears) and while a camera move runs (the box stays up). Each press the script takes asks the speaker's actor for request 4, talking (`Body.Talk`), unless the script played an animation (`funcs2[1]`, `0x80051ed4`). A conversation in trek does the same (`run_dialougemode_funcs2`), and both press through `SpeakerTalk`.
- **No skip.** 1.0 has no R + A + Z + B: `cutScene_control_func` (`0x80051378`) only tests B, which toggles a flag nothing reads. Start does nothing there in 1.0; in the port it brings up [the short pause](pause-menu.md#the-short-pause), Options and Quit Game, holding the cut-scene where it is, and so it does over a conversation or a sign's box in trek, trek held under it (`GameSession.Press`; the box never sees Start).
- **The end** (the original's `CutScene.CheckEnd`, `0x80051f4c`; names here beside 1.0 addresses are the symbol map's): the done flag is set, and the screen fades out over a second while actors and cameras carry on, then three frames at black. In the port one that goes on to a cinematic that [dissolves in from it](cinematics.md#dissolves) isn't faded out. Every actor is freed (`DialougFreeActors`), the stage goes (`CutScene.Free`, `0x8005169c`), and then, in order:
  1. **The script's ending kind**, which `Script.Start` (`0x8004ff80`) looked up in the endings table (`0x800DFE1C`) into `0x800dfe4c`: three scripts end the game and two lead to the cinematics. Each takes over, so no trek is built. The port imports the table as the base plugin's triggers on `script.ended` ([events](events.md#the-base-plugins)).
  2. **The chain** (`0x80051810`): while trek starts again at a named place (`Zones.SavedPlace`, `0x800d9092`, not −1) and the script returns to trek, the first script object of the kept chunk's Borg9, in its order, that's tangible, holds the kept position within its radius and whose flag A holds (`MapObjects.Touches`, `0x800113bc`, whether it's active or not) starts at once, with `0x800dfe0c` set so trek queues no fade-out, and its cut-scene follows this one with one black frame between: no trek is built. Only the Goblin Ambush's end leaves a named place ([combat](combat.md#in-and-out)); going through a teleporter (`TeleportPlayer`, `0x8000bb54`), loading and a new game (`Title.Leave`) leave none. So Oriana's first cut-scene in the hut (#1181) leads straight into the next, in the blue area (#1183). The port keeps the place as `TrekLoop.AtPlace` and chains in `GameSession.EndCutScene`.
  3. **Trek** starts again where the player stood (`initGameTrek`): every map object gated again and every wanderer at its home node, the camera at its old place aimed at the player and swinging round quickly, and the screen fading in at 1/30 from black. Its first frame is drawn black, the fade-in raising it from the next (`ScreenFade.Step`, `0x8001f330`, runs before the mode), and that frame already walks into map objects: walking in has no fade term (`MapObjects.CanStart`, `0x80010d08`), so a tangible cut-scene where trek starts again cues on that first frame and fades out from black, and trek never shows. That's how the Goblin Ambush's battle, returning the party to Oriana's hut, goes into her first cut-scene. The port walks into objects through trek's fade-in but not through a teleport's or its fade-out (`TrekLoop.Tick`).
- **In the port** the session plays it (`GameSession.BeginCutScene`, `EndCutScene`) and the runtime draws it (`Game.CutScene.cs`); `--cutscene <id>` plays one at once. Trek frees its world, and the stage loads in a zone engine made from trek's (`ZoneEngine.Stage`): its own chunks, lights and rain about the cut-scene's camera, over trek's sounds and weather, with its own music. Trek's zone engine keeps its lights, dynamic ones included, for when trek resumes (`TrekLoop.Resume`).

### Actors

- **Spawning** (`actor.spawn`): a body of the actor's entity (its actor, radius, scale and height), set down at the reference point from on high (mode 0 of the original's `0x80011a64`, from `DialoguePreCallback` at `0x8004f4e4`; [movement](movement.md#setting-a-body-down)); the point's own height doesn't count. It faces the original's default, (−0.71, −0.71), and is kept 0.05 inside the staging chunk. The original's flags on it: `ACTOR_1000`, whose only reader is `SetFacing` (`0x80015910`), so **its first turn snaps**, however late it comes, and keeps any goal (`Body.SnapNextFace`); and `ACTOR_400`, which keeps it out of the push loop, so actors don't push each other. Spawning one again leaves the first body standing, as the original's pointer is overwritten. Alaron is in a cut-scene only if the script spawns him. The actor is the entity's own (`EntityDB::GetBorg7`): Phelan in the final scene (`aidyn:script/0x04FE`) is entity `0x0230`, whose only actor, `0x2918`, stands in its idle and lies only in the states the script asks for (20 and 21, then 9 to die).
- **A spawn over no ground** stays where the point is, height and all (`AllocPlayer` at the point's X, Y and Z, `0x8004f4c8`, then the set-down's tries to the side), and falls, as any body near the camera's aim does, until it's 30 from the aim and stops stepping. The port does the same. Back in Port Saiid from the Namer's Isle (`aidyn:script/0x0430`), Alaron is spawned at point 43, about 10 up over a hole in D15's collision, 33° off the camera's axis: outside a 4:3 picture, so the console never shows his fall, but inside a 16:9 one.
- **Turning** (`actor.face`) to a mark, 10° a frame where it stands after the first; nothing waits for it, but a turning actor counts as steered (below).
- **Walking and running** (`actor.walkTo`, `actor.runTo`): `SetAiDest` to the point's X and Z, within **1**. The script waits, and **a walk's wait ends when no actor has been steered for 30 ticks** and no camera move runs (`ProcessPlayers`, `0x800136c4`): there's no "arrived". An actor beyond 30 of the camera's aim isn't stepped, so it never walks and the wait ends 30 ticks on. An actor that comes no nearer for **300 ticks** is put at its goal and set down (`MoveTo`, `0x80015a7c`, `FUN_80019b08`; 30 in combat, never in trek): the 30 is the wait's rule, not this one. While the screen fades, a steered actor stands (unless it's dying, below), though its steering, and so its count, goes on (`Actor::Move`, `Body.Faded`). The steering is once a frame ([wanderers](wanderers.md)), so where an actor comes to rest depends on it. **Only the actor's root motion moves it** (`Bodies.Process`, `0x80012784`, at `0x80013318`–`0x80013400`: the root's step this tick times the body's scale along its heading); the steering only sets the stick, which sets the request and the heading (`Body.StepTowardGoal`, `0x800159c8`; `Body.ApplyInput`, `0x80014fec`), and nothing gives a body a speed of its own. So an actor with no walk stands where it is, turning to its goal, until the 300 ticks put it there: Pochanargat (`aidyn:actor/0x32B0`, whose requests 2 and 3 lead back to her idle, and none of whose animations drives the root) walking to point 3 after "It is time this miserable world was rid of you!" in her scene (`aidyn:script/0x04FD`) jumps there five seconds on. The port does the same, the user's choice: a mod could give her actor a walk, or change the cut-scene.
- **A walk waits behind a talk.** The count of no progress isn't reset as the actor gets nearer (`+0x25c` is zeroed only by `Body.WalkTo`, `0x80015724`), and it runs while an animation that takes no interrupt holds the actor. The press that brings up an actor's line asks it to talk, and some talks are long and uninterruptible: Shamsuk's (actor `0x294A`, request 4 to state 10, 360 ticks, whose only branch is at its end). In his tower (`aidyn:script/0x0494`) the press that shows "Finally! I was beginning to think…" (node 44) starts his talk, and moving on from it sends him walking to point 9 while it plays. Move on within about a second and a half and he stands through most of it, the 300 run out once he's under way, and `Body.GiveUp` puts him on point 9, from where his walk's step carries him a quarter past it, so the close-ups after (nodes 64, 72 and 116) have him at the picture's left edge. The console does the same.
- **Into another actor.** 1.0 refuses a walk to a point inside another actor (the Fire Lord's scene, `0x048F`): the walker stops at the other and turns, or goes off another way. What stops it isn't settled, as its push loop skips bodies flagged `ACTOR_400` (`ProcessPlayers`, `0x80013514` and `0x80013584`), which every cut-scene actor is. The port's actors walk where the script says, the user's choice.
- **Animations** (`actor.animate`): the actor is asked for the request (`ApplyStimulus`), which it keeps for the original's frame and the next, then stands (`CutScene.StandActors`, `0x80051e2c`, the debug build's `0x80059b50`, asks every actor to stand each frame unless the script animated it). A request that doesn't interrupt its state so never plays. **The wait is a timer**: after the tick it's seen, it lasts the length of the state the actor is then in (`FUN_80058ad4`, `aniLength`), counted from that tick. With no actor on the stage (its spawn missed), nothing waits. The box is gone through the wait, so A can't cut it short.
- **A death holds** (request 9). `ProcessPlayers` (`0x80013200`–`0x800132D4`) does it for every body, not only combat's: once the actor has entered a state for 9 (the body's `+0x18`) and 9 is no longer asked for, it sets `+0x77C`, and from then the actor plays to the end of the state it's in and stops there, its state machine no longer stepped, whatever it's asked for after. Nothing clears the flag but a body's making (`Player.Reset`, `0x80011C90`). No other request holds: the rest go back to idle by their states' branches. And the stick of a steered body asks it to stand only if it isn't dying (`Body.ApplyInput`, `0x80014FEC`, also while the screen fades), so an actor still turning on the spot keeps a death it's asked for. The port does both: `Body.Mortal` wraps each cut-scene actor's animation, and `Body.StandUnlessDying` is the stick's first word. Trek never asks a body for 9, and combat keeps its own ([combat](combat-actions.md#an-attack)). So the Fire Lord (`aidyn:script/0x048F`) lies where he fell, though his actor's death (state 6 of `aidyn:actor/0x2FBA`) goes back to idle for any request, and Niesen dies even when A on "I remembered..." asks it while he's still turning.
- **A death the actor's state takes no part in is lost.** Each press asks the new line's speaker to talk (above), and Niesen's talking (state 15 of `aidyn:actor/0x2BB3`, 241 ticks) has no branch for 9. So with Rheda in the party, A pressed on "Rheda, I see a place..." (node 230) within four seconds of it showing asks for his death while he still talks: it's never taken, neither the fall nor its cry plays, and the wait lasts the talk's 241 ticks before the fade. Waited out, he falls. 1.0 and the port alike. His cry, and the Fire Lord's, is the request 9 key of Alaron's profile (`aidyn:sequence/0x06EA` at the first frame), which every cut-scene actor keeps ([audio](audio.md#bodies-sounds)).
- **Held items** (`actor.hold`, `actor.putAway`): the item's model (`get_item_borg5`, imported as `Model` on weapons, shields and six items: see [db](../formats/db.md)) on the actor's scene's locator 0 (`AttachItemToPlayer`, `0x80014BA0`, slot 0), turned by the locator model's rotation and scaled with the body, drawn even while the body is hidden. An item without one, such as the two spells script `0x0434` shows, leaves what's held as it is. It's the slot combat puts a weapon in, drawn the same way ([combat](combat-actions.md#what-the-bodies-hold)). The original draws nothing for an actor without a locator 0, but every hold in its scripts is of one who has it, so the port finds a mod's a hand ([hands](../formats/actors.md#hands)). `scale`, the port's own, has it that many times its size, about its model's origin, which is where it's held, until something's held again (`CutSceneActor.HeldScale`); left out it's 1. An errand's holds and a composed shot's have it too.
- **The fade op** (`screen.dip`) dips: down over a second and back up over another by itself (fade mode 3), while the script carries on. No cut-scene uses it.
- **Command 53**, once near the start of every cut-scene, does nothing in 1.0: it only takes its node's effect slot. The import leaves it out.

#### Looking at something

`actor.look`, the port's own, for mods, has an actor turn their head over whatever they're doing: `at` another actor, in the eyes, or at a `mark`, or by a `turn`, a `nod` and a `tilt` in degrees, over some `ticks` (20 when left out). [Heads](../formats/actors.md#heads) has which part of them turns, and how far.

- **It's a setup op and holds nothing up**, as `actor.fade` doesn't. It lasts until another, through walks and animations and lines, and with nothing to look at and no turn they stop, over its `ticks`.
- **With something to look at, the turn is from there**: a head cocked at someone is `at` and a `tilt`. By itself it's from where the animation has the head, so a nod is on top of what they do in talking.
- **Whoever's looked at is followed**, all along, as is one who's brought in again. How far they come goes by where they both are after everyone's tick, so it's never a tick behind.
- **The same look asked for again goes on**, as a menu's setup runs again each time the talk comes back to it. Any other starts from where they've got to.
- **Someone whose model has no head to be told** does nothing, and that's said as a problem of the scene's as it plays, and on the line's card in the editor.
- **Eyes that turn go first**, on a mod's own model that has them, and `eyesOnly` has them look by themselves, the head staying as it was told. It has no `tilt`, and does nothing for someone whose eyes are painted, which is said in the editor.
- **A side track can do it.** Only a cut-scene can: a conversation's talkers and those on errands are the world's (`TrackRules`).

#### An expression

`actor.express`, the port's own, for mods, puts an [expression](../formats/actors.md#expressions) on someone's face, over whatever they're doing, until another or until the op with only the `entity` takes it off: some of it by its `strength` (from 0 to 1, all of it when left out), over some `ticks` (15 when left out).

- **It holds nothing up**, and the same one asked for again goes on, as a look does.
- **A conversation in trek can do it too**, unlike the rest of `actor.*`, as it moves nobody and asks nothing of the world. It's for the two who talk: `hbht:who/leader`, or the leader's own entity, and the npc's entity. Anyone else named does nothing. Both faces ease back to their own as the talk ends (`Conversation`).
- **A conversation called in a cut-scene** has the cut-scene's actors.

`CutSceneActor.LookTo` and `StepGaze` do it, and the film has each tick's (`StageBody.Gaze`). None of the base game's scenes has one.

#### Fading someone

`actor.fade`, the port's own, for mods, takes an actor to an `alpha` (0, gone, when left out, to 255, all there) over some `ticks` (at once when left out), evenly, from what's seen of them as it starts. 1.0's scripts can't: whoever leaves a scene walks out of the picture, and a wide one has them stand past its 4:3 edge.

- **It's a setup op and holds nothing up**, as the camera's moves and `actor.face` do, so it needs no `continues`. To wait for one, wait as many ticks (`script.wait`). In the setup that spawns someone, at once, it has them come in unseen: no frame is drawn between.
- **Whatever they're doing goes on**, walks and animations alike, and a fade goes on while they're too far off to be stepped. The same fade asked for again while it's under way goes on, as a menu's setup runs again each time the talk comes back to it; any other starts from where they've got to.
- **Someone who's gone is still there.** They speak, walk, hold things and can be looked at and gone round. They aren't heard: at 0 their animations' sounds and voices are left out. They stay gone to the end of the cut-scene unless they're faded back.
- **Their shadow goes with them, and what they hold.** The shadow by the alpha outright, as `BodyShadow`'s cap would keep it whole till the body was half gone.
- **With the other fades** it's the lesser that shows: the script's or the distance's ([draw distance](rendering.md#draw-distance)). An entity's own `alpha`, which 1.0 reads in combat alone, does nothing in a cut-scene, as before.
- **A side track can do it**, as it only stages. A conversation can't, as its talkers are the world's (`TrackRules`), nor an errand.

`CutSceneActor.FadeTo` and `StepFade` do it, and the film has each tick's alpha (`StageBody.Alpha`), so the editor's stage shows it at any line. [Rendering](rendering.md#draw-distance) says how someone half gone is drawn.

### In the port

`CutScene` carries out each cue on its `CutSceneStage` as it comes. **A wait waits on the stage,** not on the cue that started it: on the actors being steered or the cameras moving, of those that its own line set going ([tracks](#whose-an-actor-and-the-camera-are)). With no side track that's all of them, as in 1.0.

