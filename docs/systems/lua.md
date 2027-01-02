# Lua (Phase 5)

ADR 0008's fourth layer: a plugin's Lua, for what records, triggers and the engine's features can't say. A handler is a function in a plugin's `lua/` folder that a `lua` op calls. It runs to completion inside the headless core, in a sandbox and within a budget, and changes the game only through the ops a trigger runs. Lua is for what triggers can't say: the base plugin has one handler, what Alaron gains as the Shadow merges with him, and its other one-offs are triggers ([below](#the-base-plugin)).

`LuaHost`, `LuaSandbox` and `LuaPattern` in `HBHT.Core.Lua`; `LuaFiles` in `HBHT.Plugins`, which compiles the files; `ScriptOp.Lua` in `HBHT.Plugins.Records`. What helps someone write one, for the editor and the command line, is `LuaApi`, `LuaCheck` and `LuaWriter` beside the host and `LuaSource` and what's round it in `HBHT.Plugins.Forms` ([editor](editor.md#lua)), and `Trial` in `HBHT.Core.Events` [tries one](#trying-a-handler). The interpreter is [Lua-CSharp](https://github.com/nuskey8/Lua-CSharp) 0.5.8 (NuGet `LuaCSharp`, MIT, Lua 5.2, pure IL), pinned exactly in `HBHT.Plugins.csproj`. The research behind that choice is the gitignored `out/reports/lua-s0-interpreter.md`, with its spike beside it.

## The op

`{ "op": "lua", "file": "sample:bounty.lua", "handler": "onKill", "reads": [...], "writes": [...], "args": {...} }`:

- **`file`**: the plugin's ID, a colon and the file's path in that plugin's `lua/` folder, such as `sample:bounty.lua` or `sample:quests/maren.lua`. Letters, digits, `_` and `-`, folders split by `/`, ending `.lua` (`LuaFiles.TryParse`). The plugin is named, rather than taken from the record that holds the op, because a mod's op can sit in another plugin's record: a patch that appends to a base trigger's `do`. It's also how an op calls another plugin's handler.
- **`handler`**: the function to call. The file runs first. If it returns a table, the handler is that table's field of the name. Otherwise it's a global the file defined.
- **`reads`, `writes`**: the records the handler touches ([below](#declaring-what-a-handler-touches)).
- **`args`**: strings by name, which the handler is given as its argument's `args`. They let one handler serve several triggers, each telling it what it's about.
- **`between`**: as a trigger's condition, the values it holds at, as any check's.

It runs **anywhere an op can**: a trigger's `do` and `if`, and a script node's setup, condition and effect (`OpUse.Setup | Condition | Effect | Trigger | InBattle`). The record is a `ScriptOp.Check`, so it sits where a condition does. It is the only check that can also run as an effect.

- **On an event, a handler hangs on a trigger.** A trigger on the event, with conditions and a `lua` op in its `do`, is the one way. Its `on`, `subject`, `if`, `priority` and `disabled` work as for any trigger ([events](events.md)), so there's no second registry with its own ordering. Nothing was found that the trigger route can't carry.
- **As a condition**, the handler's return is the value. True is 1, false and nil are 0, a whole number is itself, and anything else is a problem that reads as 0. An If takes its first link at exactly 1, a Case its links' ranges, and a trigger's `if` holds at 1 or in `between`.
- **In a script**, `ScriptRunner.RunLua` runs it for setup, condition and effect alike. The runner is given the game's host by `GameState.RunScript`. With none, as for the playthrough's `ScriptWays` walking a script's ways, the op does nothing, and as a condition the probe reads it as 0, as it does any check it can't read.

### The file as an entry

A file is an entry of the catalog (`PluginCatalog`) beside the records and assets, with the ID `sample:lua/bounty.lua` (`RecordTypes.Lua`, keyed by its path, `LuaFiles.IdOf` and `NameOf`). So a list, a search, a tab, what calls it (`ReferencesTo`, from the ops' `file`) and a session's change have it as they have a record, with no second kind of thing to carry. Nothing in a record is spelt so: an op's `file` is `sample:bounty.lua`.

A file that doesn't compile is a problem of each op that calls it, in a writer's words and at the place it's put right rather than the interpreter's (`LuaSyntax`): an `if` with no `end` comes out of the interpreter as a function with none, at the file's end.

## How a call runs

`LuaHost.Run(op, LuaCall, world?)`:

1. The plugin set's compiled code for the file (`PluginSet.Lua.Get`). Each file is compiled once for the set, the first time it's asked for, behind a `Lazy` so the bot's threads share one compile. Its chunk name is `@<plugin>/lua/<path>`, so messages read `sample/lua/bounty.lua:24: …`.
2. The game's sandbox, made on the first call (`LuaHost.Started`). A game whose plugins run no Lua never makes one.
3. **The file runs afresh in a new environment**, then the handler is called with one argument, a fresh table of [what the op runs on](#what-a-handler-is-given). Both run under one budget. Nothing a call makes outlives it: not a global, not a top-level `local count`, not a table a module keeps. So a game played straight through and one loaded from a save run alike, and nothing Lua holds needs saving. It costs about 1 µs and 3 KB a call for a small file (the spike's measure), more for a larger one, since every function in it is closed again. That's nothing beside an event.
4. The handler's ops come back in a `LuaResult` (`Completed`, `Value`, `Ops`, `Problem`). A problem is kept in `LuaHost.Problems` and said once through `LuaHost.Warn`, which `GameSession.Start` points at the session's warnings: the runtime's Godot warnings, the headless host's notes. The caller carries them out as its own ops in that place: `Triggers.Run` in the trigger's `do` loop, so a `message.show` goes where the event shows things, and `ScriptRunner.RunLua` through the node's `ScriptOps.Effect`, with its sounds.

## What a handler is given

One table, made for the call:

| Field | What |
| --- | --- |
| `place` | `"trigger"` (a trigger's `do`), `"condition"` (a trigger's `if` or a node's condition), `"setup"` or `"effect"` |
| `event` | The event's name, on a trigger |
| `subject` | What the event is about, as an ID string (`aidyn:entity/0x026E`) |
| `round` | The battle's round, on an event inside one |
| `outcome` | How the battle ended (`Won`, `Lost`, `Spared`, `Fled`, `Interrupted`), where the event says |
| `side` | `Party` or `Enemies`, the side of the combatant the event is about: on `blow.landing` the struck, on `combatant.died` the dead; on `battle.lost`, `Party` where the leader's death lost it (the event is then about him), and none where the party fell |
| `hitsTaken` | How many blows have hurt that combatant in this battle; on `blow.landing` those before this one |
| `striker`, `strikerSide` | On `blow.landing`, the entity whose combatant struck, and its side |
| `damage` | On `blow.landing`, the hit points the blow takes, as the triggers before this one left it |
| `spell` | On `blow.landing`, the spell whose damage the blow is; none for an attack |
| `text` | The name typed, on `cheat.entered` |
| `script`, `node` | The script and node, for a node's op |
| `args` | The op's `args`, a table of strings, where it has any |

Reading these isn't touching a record, and needs no declaration. `outcome` on `battle.lost` is `Lost` until a trigger before this one has spared it, then `Spared`, as `check.outcome` reads it.

## The API

The handler's environment has seven tables besides the libraries. Each write is the op of the same name, so a trigger's author can read it. `LuaApi` describes every one, and the libraries' functions, for whoever writes a handler: its arguments, which of them are records and of what types, whether the op has to declare them, and what numbers it takes. A test holds it to what the host and the sandbox have, so one that's added there is asked for there too, and the editor needs nothing more. `character`'s functions are [below](#characters), and the battle's ops after them.

| Function | Op | |
| --- | --- | --- |
| `flag.isSet(id)` | `check.flag` | true or false |
| `flag.set(id)`, `flag.clear(id)` | `flag.set`, `flag.clear` | |
| `party.gold()` | `check.gold` | the whole amount |
| `party.addGold(n)`, `party.takeGold(n)` | `party.addGold`, `party.takeGold` | `n` a whole number from 0 to 2,147,483,647 |
| `party.hasItem(id)` | `check.item` | carried or worn |
| `party.itemCount(id)` | | how many, carried and worn (`IScriptWorld.ItemCount`) |
| `party.addItem(id)`, `party.takeItem(id)` | `party.addItem`, `party.takeItem` | |
| `message.show(text)` | `message.show` | |
| `world.regate()` | `world.regate` | |
| `menu.open(id [, values])`, `menu.close()`, `menu.set(name, value)`, `menu.get(name)` | `menu.open`, `menu.close`, `menu.set` | [below](#menus) |
| `battle.heal([member [, amount]])` | `battle.heal` | the leader with no member, in full with no amount; `amount` from 1 |
| `battle.lockLine(text [, speaker])` | `battle.lockLine` | `speaker` an entity, declared in `reads` |
| `battle.victoryLine([text])` | `battle.victoryLine` | on `battle.won`: none keeps the win quiet |
| `battle.spare([wakes])` | `battle.spare` | on `battle.lost`: `wakes` an hour, 0 to 23 |
| `battle.hold(frames)` | `battle.hold` | on `battle.lost`: frames from 0 |
| `battle.damage(n)` | `battle.damage` | on `blow.landing`: `n` from 1 to 255 |
| `battle.keelOver()` | `battle.keelOver` | on `blow.landing` |
| `battle.aura(entity [, squared])` | `battle.aura` | on `round.ending` |
| `battle.interrupt([how])` | `battle.interrupt` | on `round.ending`, `combatant.touching` and `aura.overwhelming`: `how` a table of `text`, `frames` and `entity`, each optional |
| `battle.seek(target)` | `battle.seek` | on `combatant.joining` |

- **An ID is a string**, a full record ID of the type the function takes. A number, a malformed ID or one of another type is a Lua error at the caller's line.
- **Lua 5.2's numbers are doubles.** A function that wants a whole number refuses one that isn't, and an amount out of the op's range (`LuaSandbox.IntegerArgument`, `LuaHost.Amount`).
- **Where a handler can ask for an op is where the op can run** (`LuaHost.Ask`). The same `ScriptOp.Use` that validation holds a written op to holds an asked one, and the same events for the battle's ops (`ScriptOp.OnlyOn`, `BattleEvents.Refuses`). In a condition or a setup a handler only reads. In a node's effect it can't show a message, which is a trigger's op. On an event inside a battle it can ask only for what `OpUse.InBattle` marks, so not `party.takeItem`. `battle.*` runs only on an event inside a battle, `battle.victoryLine` only on `battle.won`, `battle.spare` and `battle.hold` only on `battle.lost`, and `battle.damage` and `battle.keelOver` only on `blow.landing`. An op that also runs outside a battle may run on only some of the events inside one (`ScriptOp.InBattleOnlyOn`), as the `character` raises do. A refused op is a Lua error at the line that asked, and the handler fails.
- **Writes return nothing.** What one does is settled as the op is carried out, so a handler that needs to know reads first: `if party.gold() >= 50 then party.takeGold(50) end`.
- **What there is to read of the battle** is the event's fields and its combatants' sheets. The fields don't follow the handler's own ops: `damage` stays as it was after its `battle.damage` (the next trigger's has it). A read added later follows what the ops asked so far will do, as `party.gold()` and the `character` table do.
- **A handler keeps nothing, so it counts nothing.** What a rule counts within a battle the battle counts for it: `hitsTaken`, which `check.hitsTaken` reads in a trigger. Across battles, a flag.

### Characters

The `character` table reads a sheet as it stands and raises what's on it, for a party member anywhere and for a combatant in the battle the event is in. `who` is an entity's ID, declared in the op's `reads`, or for a raise in its `writes`. A stat, skill or spell needs no declaring: it's a rule rather than a record the handler touches, and a handler that walks them can't know which it'll meet.

| Function | Gives |
| --- | --- |
| `character.isPresent(who)` | true if they're in the party or the battle. Every other read of someone who isn't is an error |
| `character.hp(who)`, `character.maxHp(who)` | hit points, as they stand and at most |
| `character.stat(who, stat)`, `character.baseStat(who, stat)` | the modified value, which the rules read and `check.stat` gives, and the base, which the sheet shows |
| `character.protection(who)` | their protection, with what they wear and what's on them |
| `character.skills(who)` | a list of the skills they can learn, weapon skills and the shield among them, as IDs: the original's in its order, then mods' |
| `character.skill(who, skill)`, `character.baseSkill(who, skill)` | the modified level and the base. The base is nil for a skill they can never learn |
| `character.spells(who)` | a list of the spells they know, as IDs, in the order learnt |
| `character.spell(who, spell)` | the level they know it at, 0 if they don't |

| Function | Op | Does |
| --- | --- | --- |
| `character.raiseStat(who, stat, by)` | `character.raiseStat` | raises the base and, with it, the current and modified values |
| `character.raiseSkill(who, skill, by)` | `character.raiseSkill` | raises the base level, and the modified with it. Nothing for a skill they can never learn |
| `character.raiseSpell(who, spell, by)` | `character.raiseSpell` | raises a spell they know, or teaches one they don't, as though from level 0 |
| `character.raiseProtection(who, by)` | `character.raiseProtection` | raises protection |

- **A raise** stops at the thing's cap and never lowers it. `by` is a whole number from 0 to 255, and 0 does nothing, so a sum that comes to nothing needs no test. The op in JSON can take `to` in place of `by`; a handler reads and works out the difference. What each does to the sheet is in [characters](characters.md#what-raises-a-sheet).
- **Whom it can raise, and where**: a party member, outside a battle or on `battle.ending`; on `combatant.joining`, the enemy joining and no one else. [Events](events.md#inside-a-battle) has why. Anyone else, or a member's Level, is an error at the line that asked.
- **Its own raises are read back.** The first raise of someone copies their sheet's numbers (`Character.NumbersCopy`), and each is done to the copy by the code that will do it to the sheet (`Character.Raise`), so hit points, caps and a new spell's place in the list all follow.
- **Where a battle has several of one entity**, the sheet read is the one the event is about, or on `blow.landing` the striker's; else the party member's; else the first still on the field in slot order (`Battle.SheetOf`).
- **An ID no plugin has is an error**, not a 0, so a misspelt skill is found the first time.

### Menus

The `menu` table is for [menus of a mod's own](menus.md#a-menu-of-a-mods-own). `menu.open(id, values)` opens one, `values` a table by name. In a handler that a menu's command or `opens` runs, `menu.set(name, value)` gives it a value, a list's as an array of tables, one for each row, and `menu.get(name)` gives what it has, with what the handler has set. Anywhere else there's no menu to set, and both are errors. A menu's ID needs no declaring, as it's no part of what the game remembers.

A handler run by a command is given these besides:

| Field | What |
| --- | --- |
| `menu`, `command` | The menu's ID, and the command's name, or none as it opens |
| `row`, `values` | For a command that takes a row, which it is, counted from 1, and what it has by name |
| `share` | For one that takes a share, how far across, from 0 to 1 |

A menu has Lua of [a second kind](menus.md#a-menus-lua), which draws and can't reach the game.

### The battle's ops

What a trigger on an event inside a battle can ask of the battle itself ([events](events.md#inside-a-battle)). They're ops first, written in a trigger's `do` as JSON or asked for from Lua, so the base game's Goblin Ambush, which its triggers write as JSON, and a mod's scripted fight use the same ones. Each is carried out by `Triggers.Apply` as the firing goes, into the battle it was fired in (`Battle.Heal`, `LockLine`, `SetVictoryLine`, `Spare`, `HoldFor`, and the blow about to land, `Battle.Blow`), and the battle reads what it was asked once the firing returns. That's what lets an event change what follows it: `blow.landing` is fired before the blow's death is found and its damage stored, `battle.won` before the victory line is written, and `battle.lost` before the loss's hold and fade are begun.

- **`battle.heal`** heals a member fighting in the battle, the leader with none, in full or by `amount`. One who has fallen, fled or isn't on the field isn't healed: a heal never stands a body up, which is why `party.heal` is refused inside a battle. The battle's view of hit points is the member's sheet, so the screen follows at once.
- **`battle.lockLine`** holds a line in the log box for the rest of the battle under a speaker's portrait (`CombatLog.Lock`), the box's own if none. A second does nothing. On `battle.lost` it comes after the party's line, as 1.0's does.
- **`battle.victoryLine`** writes its text in the victory line's place, or with none nothing.
- **`battle.spare`** makes the loss not the game's end: once faded, the encounter flag is set, the npc or encounter fought remembered whatever its gate, the clock moved on to `wakes` the next day if it says (`GameState.WakeNextDay`), and the outcome `Spared`. The clock moves there, in the battle's last tick, not on `battle.ended`: the sky's stars twinkle on the same tick after the battle's step, and a clock moved later leaves the twinkle stream a draw apart from 1.0's order.
- **`battle.hold`** holds the field so many frames, at 30 a second, before the fade (state 28). With none the fade begins at once.
- **`battle.damage`** makes the blow about to land take, and show, so many hit points, with the line that says so in place of its own. The last asked for holds, and a trigger after reads it (`check.damage`, `event.damage`).
- **`battle.keelOver`** keels the struck over, alive: Strength 0, unable to act, its fall played as the blow lands. Nothing gives its Strength back but a trigger, as the base plugin's `party.restoreStat` on the Goblin Ambush's `battle.ended` does.
- **`battle.aura(entity, squared)`**, on `round.ending`, has the entity's aura (its record's `combat.aura`) hurt once the round's triggers have gone off, by the radius less the distance, squared if `squared` is true. A hurt that would fell someone fires `aura.overwhelming` after this firing returns, never inside it.
- **`battle.interrupt({ text =, frames =, entity = })`**, on `round.ending`, `combatant.touching` and `aura.overwhelming`, ends the battle with no winner, its outcome `Interrupted`. With `frames` the field is held so long, `text` shown, and fades out; with none it leaves at the next tick. `entity` is whose ending it is, if it's someone's. The first asked for holds; the battle carries it out once the firing returns (`Battle.EndIfAsked`). It isn't called `battle.end` because `end` is a word of Lua's, so a handler couldn't write it.
- **`battle.seek(target)`**, on `combatant.joining`, sets the joining enemy's AI to walk at `target`'s combatant.

The last three's entities are declared in `reads`, as they're named and not changed.

## All or nothing

A handler's ops are collected as it asks and **handed back when it returns**. One that fails (an error, its budget spent, an undeclared record, a refused op) hands back nothing, and the Lua stream is put back where it was. So a broken handler changes nothing, whatever line it broke on, and its problem names its plugin.

The other way, carrying out each op as it's asked and undoing them on a failure, was turned down. The ops don't undo cleanly: taking an item can destroy a worn one, with its bonuses and enchantment taken off (`Equipment.Remove`), and a flag write can bring the network up to date, adding journal entries and their notice. Collecting the ops is also what lets the caller carry them out through its own machinery, with its sounds and its message box, so an op from Lua is carried out exactly as a written one. The battle's ops work the same way: a heal or a spare is asked for, and carried out into the battle as the handler returns.

**While it runs, a handler reads its own writes** (`LuaHost.Running`). A flag it set reads as set, gold it gave or took counts in `party.gold()`, items it gave or took count in `party.hasItem` and `party.itemCount`, and what it raised reads as raised ([characters](#characters)). Each follows the op: taking more gold than there is takes none, a derived flag takes no write, and taking an item the party lacks takes nothing. What it can't see until it returns:

- A **derived flag** reads as the network had it when the handler began. The network comes up to date after the writes are carried out, as after a trigger's.
- The flags an op sets **as a side effect**, such as a key item's held flag, and an add the bags have no room for, which counts while the handler runs and does nothing once it's carried out.

## Declaring what a handler touches

ADR 0008 has a handler declare the IDs it touches, so the quest atlas sees what it reads and sets without reading its code. The declaration is **on the `lua` op**:

- `reads`: flags and items it reads and doesn't change, and the entities whose sheets it reads or that it names without changing them, such as a held line's speaker.
- `writes`: flags it sets or clears, items it gives or takes, and characters it heals or raises. A write may also be read.
- Gold, the event's own fields, the leader that `battle.heal()` heals with no member, and stats, skills and spells need no declaring.

It's on the op rather than the trigger or a file per plugin. That way each place that calls a handler says what it does there, the atlas puts the use on the trigger or script node that runs it, and a patch that adds a `lua` op to a base record brings its declaration with it.

- **As it runs**, touching a record not declared is a Lua error that blames the plugin, and the handler changes nothing (`LuaHost.Id`). The check is by the op's lists, and each function names the kind it wants.
- **Before play**, `PluginSet.Validate` holds the lists to `[RefersTo(Flag, Item, Entity)]`, so a declared ID must be a flag, item or entity some plugin has. It finds the file and compiles it, and refuses a handler that isn't a name and a `between` outside a condition (`RecordRules.LuaRules`). Each problem blames the plugin that wrote the op. It doesn't read the code to find IDs the lists leave out; the run does, and before it the editor and `hbht-cli mod check`, where it can be seen which they are ([editor](editor.md#lua)).
- **The atlas** (`QuestIndex`) adds a use for each declared flag, `FlagRole.Lua`, and for the held and region flags of a key item in `writes`, which the handler may give or take; other items and entities it passes over. A read is `Read`, a write `Set`, and `At` is the script node.

## Trying a handler

`Trial` (`HBHT.Core.Events`) tries one trigger by itself, or one node's Lua, on a game that's handed to it, and says what came of it: what didn't hold of its conditions, each handler that ran with the ops it asked for in words, what it printed, its problem and the line of it, and how much of its budget it took, the messages shown, and what's changed in the game (`GameMoment`). The editor's Lua page and `hbht-cli mod fire` are both over it.

- **The event is fired as the game fires it,** through `Triggers`, with only that trigger there, so what comes of it is its own. The conditions are asked first, so that one that wouldn't go off can be told why, and run all the same.
- **An event inside a battle is fired inside one,** begun for it with the game's party, in the first arena there is, against whoever it's about (`Battle.Stage` makes it what it is as the event comes about: the round, who has fallen, the blow about to land, the enemy joining). So a handler finds the sheets it reads, and what it asks of the battle is done to it.
- **What the event is about** (`TrialFacts`) is filled in by `Trial.Sensible`: what the trigger's conditions ask for, then whom its handlers' files name, the first in the file, then the mod's own records, then any.
- **It changes the game,** so it's handed a copy: the editor's game saved and loaded again, or a new one. That copy has the one trigger and no others, so a game to go on with is loaded again from it.
- `LuaHost.Watch` tells of each handler as it has run. `LuaResult.Used` is counted a thousand instructions at a time, as the hook is, so a small handler's is "under 1,000".

## The sandbox

`LuaSandbox` builds one `LuaState` with a locked platform: no files, streams or environment, and a clock stopped at 0. It opens the basic, string, table, math and bit32 libraries, puts the host's functions in, and runs a prelude that builds the **base**: the allowlist below, with each library and API table behind a read-only proxy. Then it clears the real globals. Each call's environment is an empty table whose metatable, hidden, reads through to the base.

| Library | Allowed |
| --- | --- |
| basic | `assert error getmetatable ipairs next pairs pcall print rawequal rawget rawlen rawset select setmetatable tonumber tostring type xpcall _VERSION` |
| `string` | `byte char find format gmatch gsub len lower match rep reverse sub upper` |
| `table` | `concat insert pack remove sort unpack` |
| `math` | `abs acos asin atan atan2 ceil cos cosh deg exp floor fmod frexp huge ldexp log max min modf pi pow rad random sin sinh sqrt tan tanh` |
| `bit32` | all twelve |
| API | `flag`, `party`, `character`, `message`, `world`, `battle` |

- **Left out**: `io`, `os`, `debug`, `package`, `require`, `load`, `loadstring`, `loadfile`, `dofile`, `collectgarbage`, `string.dump`, `math.randomseed`, the global `unpack`, `_G`, and the coroutine library. A coroutine starts a fresh instruction count, and a handler can't wait anyway.
- **Read-only**: a proxy's `__newindex` refuses, its metatable is hidden (so `setmetatable` refuses), `rawset` refuses a proxy, and `__pairs` walks the library without handing out the table. The string metatable is hidden too, and its `__index` is the string library as allowed, so `('x'):find(...)` reaches the budgeted `find` and nothing else.
- **`math.random`** draws on the game's **Lua stream** (`RandomStreams.Lua`), the port's own, which a save keeps (`SaveRandom.Lua`) and a new game starts from the boot seed. A mod's handler can't shift the combat, loot, weather or wandering, and a mod with no handler leaves the stream where it was. With no argument it gives `next / 2³²`, from 0 up to 1. With bounds it gives the original's `Random::Range` over them (`RandomExtensions.Range`), and two draws for a span past 32 bits.
- **`tostring`** names a table or function by the order the call first asked for it, `table: 1`, where the interpreter's prints a hash code that changes from run to run. A `__tostring` is honoured. `string.format('%s', t)` and the interpreter's own messages still give the hash code, and an error raised with a table is reported as `it raised a table as its error` for that reason.
- **`print`** joins its arguments by `tostring` with tabs and hands the line to `LuaHost.Output`, which a [trial](#trying-a-handler) shows and nothing sets in the game yet ([what's left](#whats-left)). Nothing it writes is game state.

## The budget

Each call, the file's top level and the handler together, may run **1,000,000 instructions** (`LuaLimits.Budget`). A count hook fires every 1,000 (`Slice`) and adds them up. Past the budget it throws `LuaStopped`, an `OperationCanceledException` that `pcall` can't catch, so the handler stops wherever it is, on the same instruction every run. The state is usable after. The hook keeps counting wherever Lua is re-entered from C#: a `pcall` or `xpcall` handler, a `table.sort` comparator, a `gsub` callback, a metamethod.

What runs in C# in one call is charged by hand:

- **The patterns.** `string.find`, `match`, `gmatch` and `gsub` are `LuaPattern`, a port of Lua 5.2's `lstrlib.c` matcher that charges one instruction a step. The interpreter's own ran in one C# call the hook never saw, so a backtracking pattern (`('a*'):rep(40)..'b'`) or a quadratic search over a long string ran on forever. The semantics are 5.2's, over the string's UTF-16 code units, with the C locale's classes: `%a` is A–Z and a–z, whatever the system's language. A plain `find` (no specials, or `plain`) is charged by the length searched.
- **What builds a string** is charged a step per 8 characters (`CharactersPerInstruction`): `rep`, `table.concat`, `gsub`, `format`, `lower`, `upper`, `reverse`, `sub` and `char`.
- **An error `pcall` or `xpcall` catches** is charged 1,000 (`CaughtError`). An error is the costliest thing an instruction can make, and a loop of caught errors otherwise reached the memory guard first.

**The caps.** `string.rep` and `table.concat` refuse a result over 1,048,576 characters (`MaxString`) before they make it, and `gsub` as its result passes it, with an error. The spike's bombs (`rep('x', 2^30)`, `rep` with a separator, a `concat` of 10 MB, a quadrupling `gsub`) stop at the cap, far below the memory guard (`AMemoryBombIsRefusedBeforeItsMade`).

**The memory guard.** The hook also compares the thread's allocations since the call began with 256 MB (`MemoryGuard`). Past that, the handler stops and **the plugin's Lua is off for the rest of the game** (until another is loaded), and it's reported. How much a handler allocates moves with the runtime and the JIT, so the guard is set far above any real handler and is never a game outcome. It's the deterministic budget and caps that decide. What's left for it to catch is the VM's own `..` ([what's left](#whats-left)).

## Determinism

The bot's threads, the tapes and saves need the same handler to do the same everywhere. Settled:

- `pairs` walks a table in insertion order, a removed key's slot reused, whatever the process's string hash seed (`PairsWalksATableInTheSameOrderInEveryState`).
- Numbers read and print the same under any language (`1.5 .. ''` is `1.5` under de-DE). They're spelt the .NET way, `1E+300`, `Infinity`, `NaN`, where PUC Lua writes `1e+300`, `inf` and `nan`. That's settled now, before there are mods, because a string built from a number can end up a key. Lua-CSharp's main branch adds a `LuaPlatform.NumberFormat` for Lua's spellings; taking it would be a change of meaning, made on purpose.
- `math.sin`, `exp`, `pow` and the like are the C runtime's, whose last bit may differ between Windows and Linux. The core's own movement, cameras and combat call the same functions, so Lua adds no new way for a tape made on one to part on the other.
- Strings are UTF-16, as the game's text is: `#'é'` is 1.
- There's no `__gc` and no `__mode`, so weak tables are strong. Nothing runs at collection.
- A stopped handler stops on the same instruction (`AStoppedHandlerStopsOnTheSameInstructionEveryRun`). A headless session with handlers plays the same tick for tick twice, and the same straight through as after a save (`LuaGameTests`).

## Where it lives

**One `LuaHost` per `GameState`** (`GameState.Lua`), beside `Triggers`, made on first use. Its Lua state is made on the first call.

- `GameState` is what each of the bot's threads owns, what the editor's game holds and what `GameState.Load` builds from a save. So a state per game is confined to one thread, and a loaded game starts with a new one.
- Nothing is copied between games. The bot moves a game's `FlagLedger` to the next game, and the Lua host goes with neither.
- A save keeps only the Lua stream. Nothing else of Lua's is game state, by the [fresh run per call](#how-a-call-runs).
- **The compiled code is shared**: `PluginSet.Lua` compiles each file once, and every game's state closes the same `Prototype` over its own environment. The spike ran one prototype in eight states on eight threads with no mismatches. Lua-CSharp doesn't document prototypes as immutable, so a test of it should stay as the interpreter moves.
- `GameState` isn't disposable, so a game's `LuaState` is never disposed. It holds pooled buffers the collector takes with it.

## The base plugin

The base plugin has one handler, `lua/shadow-merge.lua`: what Alaron gains as the Shadow merges with him (`Combat.MergeShadow`, `0x800675C0`, [combat](combat.md#the-special-battles)). It walks the Shadow's skills and spells and raises each of his by the difference, which no trigger can say. It's the port's own code, committed as `src/HBHT.Rom/Import/Lua/shadow-merge.lua`, embedded in `HBHT.Rom`, and copied by the importer with Unix line ends (`ImportContext.WriteLua`). It takes no ROM text through `args`: text handed to a port-written handler is a sign the logic belongs in a trigger.

**Where it runs is what makes it right.** 1.0 gives the boost on state 17's first frame, from the Shadow's sheet as it stands, and the battle leaves on the same frame. It could hang in three places:

- The events whose triggers end the battle (`combatant.touching`, `aura.overwhelming`) are a tick too early, and an ending asked for there may not be the one that holds.
- `battle.ended` is too late: the combatants have gone, and trigger 13, the Shadow's cinematic, takes over and ends the firing before any later trigger.
- **`battle.ending`** is fired as the battle leaves, on that frame, with every combatant there and nothing more to be played, so a member may be raised. That's where it is, with the conditions `check.outcome` `Interrupted`, `check.enemy` the Shadow and `check.item` the Horn of Kynon.

The handler sets flag 566, and the cinematic's trigger on `battle.ended` asks for it: an interrupted battle with 566 set and 569, the cinematic's done flag, still clear is the one they merged in.

The rest of the base's one-offs are triggers ([events](events.md#the-base-plugins)). The Goblin Ambush's six, about encounter flag 978, write the battle's ops in their `do`. Its one branch, the line held only where the party fell, is a condition, `check.subjectSide` `Party` between 0 and 0, and 1.0's count down from 2 in a byte became the battle's count of hits, which any mod's rule reads. The Shadow's other eight are over features of its entity and `check.item` the Horn ([combat](combat.md#how-the-port-carries-the-shadow)).

What stays a record: `battleRules.flee`, which isn't a one-off. It's all `battleRules` holds now; a record of one field could be flattened to a `flee` on the script and the party object, but that's a format change of its own for every source, not this one's.

## Where the port's choices are

The port's, not the original's (it has no Lua), and the user's to revisit:

- The interpreter, the budget's size (1,000,000), the caps (a million characters) and the memory guard (256 MB).
- A fresh run of the file per call, rather than a file run once whose state lasts.
- All or nothing, with the ops collected and handed back.
- Declarations on the op, enforced as the handler runs.
- `math.random` on a stream of its own.
- The .NET number spellings.
- The base game's one-offs as triggers over the battle's ops rather than as features of the records, with Lua kept for what triggers can't say (ADR 0008).
- A character's raises refused in the middle of a battle.

## What's left

- **The VM's `..` has no cap.** `s = s .. s` forty times builds a 2 GB string in about 160 instructions, far fewer than the hook's 1,000, so neither the budget nor the guard sees it before .NET's `OutOfMemoryException`. The interpreter turns that into a Lua error and the state survives, but the process has reached 2 GB on the way, which inside Godot could take the game down. A loop of `..` over long strings is caught by the memory guard. The fix is upstream, in Lua-CSharp's `LuaVirtualMachine`: the `CONCAT` opcode's string path (`ConcatStrings` in `Runtime/LuaVirtualMachine.cs`) sums its operands' lengths and allocates with no check. A limit there, the total checked before the allocation against a maximum string length the `LuaPlatform` carries and raised as a Lua error, would let the host cap `..` as it caps `rep`. The same maximum in `string.rep`, `table.concat`, `gsub` and `format` would remove the host's own caps. A second upstream change would remove `LuaPattern`: the matcher charging the hook's count, or a step callback. Neither has been raised upstream; that's the user's call.
- **Reads of the battle** past its combatants' sheets (whether a loss is spared, who stands, who an aura would fell) come when a handler needs one. The flee rules stay `battleRules.flee`: a general rule, which the bosses carry on their entities too and any mod's boss would.
- **The raises and `battle.heal` are the only writes to a sheet.** Nothing lowers a stat, takes a spell away or touches experience and gear from Lua; `party.addExperience` and `party.restoreStat` are a trigger's. They come when a handler needs one.
- **A spell's `lua` effect** (`LuaEffect`, [magic](magic.md)) still loads and does nothing. It needs the battle API's targets first.
- **Ops that take over** (`cinematic.play`, `script.start`, `credits.roll`, `game.over`, `trek.returnTo`) aren't in the API. Carried out in a trigger's `do` loop, they'd take over as a written one does; they wait for a handler that needs one.
- **`body.size`, `player.jump` and `world.showPlace`** ([events](events.md#cheats)) aren't in the API either. A trigger or a script node does them; they wait for a handler that needs one.
- **A plugin's Lua in more than one file**: there's no `require`. A loader over the plugin's own `lua/` folder, with each module run fresh per call as the file is, is the natural shape.
- **`print` goes nowhere in the game**: `LuaHost.Output` is for a console the runtime doesn't have yet. Trying a handler shows what it prints; a script that's played in the editor doesn't.
- **Lua-CSharp's next version** (0.5.9) should bring `LuaTable.Freeze`, which can replace the proxies (and `rawset`'s wrapper), and `NumberFormat`. Read its release notes for changes of meaning before taking it, and run `LuaSandboxTests`, which are the spike's probes.
