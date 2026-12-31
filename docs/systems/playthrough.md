# The playthrough bot

`hbht-cli playthrough` plays the game headless from a start (a new game, or a save) to a goal (a flag set, or the ending's credits), and reports every place where what it planned and what the game did part ways. It isn't part of `dotnet test`: it's run by hand, for one full-game pass before a release, or by a mod's author over their own plugins. It reads only the installed plugins, so a mod's content is played as the base game's is. Its saves along the way are checkpoints of a party levelled as a player's would be, for the user to play from by hand.

It finds softlocks, flags nothing can set, scripts that stop, routes that can't be walked, battles a sensibly levelled party can't win, and crashes. It doesn't judge anything drawn or heard, or whether the port plays as 1.0 does: a fault the port shares with 1.0 plays as 1.0's does.

The code is in `src/HBHT.Core/Playthrough` (namespace `HBHT.Core.Playthrough`), its host in `src/HBHT.Core/Headless`, beside the other tools over the real rules (`Reach`, `MovementCompare`), and the CLI's report in `src/HBHT.Cli`. Its real-data tests are in `tests/HBHT.Rom.Tests/Playthrough*.cs`, slow ones marked `Slow`. [Flag coverage](flag-coverage.md) is built on it.

## The layers

The hard part is deciding what to do next, not playing it: the core already plays every tick of the game headless. So the bot is a planner over an abstract model of the quest graph, and a pilot that plays each step of the plan in a real `GameSession`, checking after it that the game did what the plan said it would.

1. **The planner** (`QuestPlanner`). Its actions are what a player does: go to a map object and use it (talk to an npc, read a sign, open a container, take a teleporter, walk into a tripwire or a script object), pick a choice in a conversation, win a battle. Each has preconditions (the object's visibility and enabled gates, the flags its script's branches read, the key items a script takes, a teleporter's lock and trap flags, which map set and where the player is) and effects (the flags it sets and clears, the members it adds and removes, the items it gives). `QuestIndex` already holds who reads, sets and clears each flag, and which object starts which script. It answers two questions: from a state, which goals are reachable at all (the static pass, Phase 4's "every flag reachable"), and the next steps to a goal.
2. **The world graph** (`WorldGraph`). Where the player can walk in each map set, from the cells `Reach` explores with the real `PlayerMotion`, joined into a graph and linked across map sets by teleporters, with their lock and trap flags as gates. It answers "a route on foot from here to that map object".
3. **The headless host** (`HeadlessHost`). What the runtime is to a `GameSession`, without drawing, so the session plays from a new game to the credits with nobody at the controls but the pilot. It also replays the camera recordings' tapes ([below](#the-headless-host)).
4. **The pilot** (`Pilot`). Plays one step of the plan: walks a route by the stick (`PlayerInput`), recovering when it's stuck, faces the object and presses A, steps through a conversation's pages and picks the choice the plan asked for, and reports what changed against what the plan expected.
5. **Battles** (`BattlePilot`). The party is played by the original's combat AI, as the enemies are. A battle it loses is played again from its start and won outright, and the report says so. Experience goes on a build per character, and trainers and shops on the way are used.
6. **The run** (`Playthrough`). Holds the goals, replans after every step, saves at each milestone, and writes the report.

Each layer trusts the one below for one thing: the planner trusts the world graph's reach to say which places a gate keeps, the run trusts the pilot to say what a step did (it never reads the plan's effects as done), and the pilot trusts the host to carry out every transition as the runtime does.

## The planner

The planner is `QuestModel`, `ScriptWays`, `FlagModel`, `PlanState`, `Relaxation`, `StaticPass` and `QuestPlanner`. `hbht-cli playthrough reachable` and `hbht-cli playthrough plan --goal flag:<n>|member|ending` print it over the installed plugins (`PlaythroughReport`).

**Actions.** `QuestModel.Build` turns the plugins into actions. Each action is one way of doing one thing:

- talking to an npc, or using a script object, is an action per way through its script;
- a container, a tripwire, an encounter, a secret door, a door's lock and its trap, and entering each world map region are an action each;
- a trapped container's trap let go off is an action of its own (`Spring`), which sets its exploded flag; it and opening the container each rule the other out;
- a container that gives an item some way's conditions want not held has a twin of its opening that leaves the item in the loot window (`QuestModel.Leavable`, `PlayerAction.Leaves`): the same flags, the item not gained, a must-take item never left. It's the one way of giving an item up the model has (the base game has one, Gwernia castle's K05/12, Trahern's sword);
- camping in a camp scene's chunk is an action per way through the scene's script (`Camp`), which the scene's object stands for ([camping](camping.md)): the scene's flag holds only while the camp looks for a scene (the check flag 4240), so the object has no other action;
- reading the help menu from the System tab is an action per way through its script (`Help`, no place);
- buying a key item a shop sells;
- a new game's opening (`game.started`'s triggers) is the first step of any plan from one.

An action needs its object to be there (its gates, as `MapObjectPresence` reads them), its place reached (`Reaches`), and whatever its script's conditions need to go its way. Its effects, in order: flags set and cleared; members joining and leaving, with their flags; key items gained, with their held and region flags; and after a battle won, the encounter flag, the rules' end flag, the bosses' flags of the enemy list's first four, and the party's loot.

The Shadow's battle is never won: without the Horn of Kynon it ends in the Shadow vanishing with no flag set, and with it in the merge ([combat](combat.md)). So the model gives no win to a battle with an enemy no one can attack (`combat.untargetable`, `QuestModel.NeverWon`), and its encounter's beaten flag (950) is no target; the merge is a way of its own, found as any battle a trigger ends is (`QuestModel.Interruptions`): a trigger that writes `battle.interrupt` for one of the enemies, what its conditions ask of the party and the flags, and the flags written with it, by its own ops, by the triggers on `battle.ending` that this ending sets off, and by `battle.ended`'s. A `lua` op's are the flags it declares in `writes`, taken to be set. An ending that writes no flag, such as the Shadow's vanishing, is no way to anything, and one only a handler asks for isn't seen.

**Flashes.** A plain flag an action's effects write and then write the other way is true only for a moment (`QuestModel.Flashes`): tripwires that set their flag and clear it as their Used flag (`MapObjectUse.Trip`, `trigger_vobject_func`) do, and the ledger sees it set. The relaxation reaches such a fact as a target, but nothing that needs it is done by it (`Relaxation.Result.Holds`, against `Reached`), and the places' rounds open no gate on it; a derived flag over a flash is reached for a moment too. The trap: the Wizard's School library's tripwire flashes 238, which enables Port Saiid's gate; taken as set, it hides that Ardra's ritual is 238's only lasting setter.

**Lingering** (`QuestModel.Lingers`, `PlanState.Lingering`). 1.0 gates an npc only as their chunk loads or trek is rebuilt ([wanderers](wanderers.md#joining)), so after a conversation that shuts the npc's own gate, their body is still there to talk to again. An action lingers when it's a conversation that ends back in trek (no shop, training, battle or camp, no one joining or leaving, no script started, no `world.regate` run, which takes the body at once); after it the state remembers the npc, and a talk to them needs none of their own gates, only the way to them, until anything else is done. The relaxation waives the gates only for a talk to them that needs nothing else first: waived for any talk, the search takes a talk too early and has nowhere to go. Batrin's pay at the bridge (3462) is the base game's case: agreeing to his task shuts his gate, and the second talk pays.

**What code decides** is a `CodeGate`: skill checks, gold, stats, locks' and traps' levels, a trap going off, a camp not ambushed, a shop's price, drop chances, and winning. The planner takes each to hold, and lists it with the step for the pilot to meet. Flags the engine writes (the calendar, rain, terrain) can be either value, since the pilot can wait or walk for them. Derived flags follow from their formulas over what each input can be (`FlagModel`), with no correlation kept between inputs.

**A script's ways come from the real runner**, not a model of it. `ScriptWays` runs the script again and again with a probe (`IScriptProbe`, an optional parameter of `ScriptRunner`) answering each condition and taking each effect that changes the state:

- each condition the way so far doesn't settle is a branch, and so is each page of choices;
- the runner's own walk decides the rest (menus going back, cases, choices hidden once taken), so the ways can't drift from what plays;
- ways with the same effects are merged, keeping each branch's choices (`OtherChoices`), and the pilot takes whichever the page offers;
- a cut-scene's ways go on through its `script.ended` triggers and the cinematics they play;
- a flag a way writes again with the value it last wrote isn't an effect again (`ScriptWays.Run.Write`), or a backdrop's chapters multiply its ways without end;
- an if node whose holding leads only through single-linked lines with no op changing the state, back to where its not holding leads, is a detour (`ScriptWays.Detours`): it goes the short way unasked, rather than being walked as a branch, so actor-spawning member checks don't multiply the ways;
- branches are walked shallowest first, and a script is cut at 50,000 runs. Two still are, in their deep full-party branches: `0x039F` (Becan's scene) and `0x0404` (Arturo's at the bridge), with 23 member checks each.

**The static pass** relaxes every action from a state, with nothing ever undone (FF's relaxation, `Relaxation`). What never comes true in the relaxation can't come true in any order of steps. `hbht-cli playthrough reachable` prints how many plain and derived flags, members and scripts can come true, and gives each plain flag that can't its reason:

- nothing sets it (the "Has Map" flags and the Skull Key's among them);
- only scripts nothing starts set it;
- its setters need something that never comes true;
- only the engine sets it (the members' died flags);
- a container's trap going off, at a container the relaxation never gets to;
- no way through its script reaches the setter;
- its setters are map objects gated off on flag 0;
- only a battle that's never won sets it (the Shadow's, 950);
- only what the model doesn't play sets it: a trigger on an event it doesn't fire (the first spell's and potion's help, 3611 and 3612, and the cheats').

The pass reads the atlas (`QuestIndex`) only for those reasons. What the bot plans with is `QuestModel`'s own reading of the scripts and triggers, so a use the atlas gains changes no plan.

**Planning.** `QuestPlanner.Plan(state, goal)` works in three stages:

1. It chains back from the goal through what makes it true, and through those actions' preconditions' setters, to the actions that matter.
2. It searches forward over only those: enforced hill-climbing on the relaxed plan's length, trying the helpful actions first, falling back to best-first where that stalls.
3. It drops every step the plan works without, so a plan doesn't wander.

A goal the relaxation can't reach comes back with why: what sets it, and the first thing each setter needs that never comes true.

**Places.** On its own, the planner counts every place as reachable (`Everywhere`), so its plans follow the story's flag gates alone, though most of the game's progression is geography. The run puts the world graph behind `IPlaceReach`, which turns the gates on a place's way into preconditions ([the run](#the-run)).

**What it doesn't model** ([flag coverage](flag-coverage.md#what-the-planner-doesnt-model) has why):

- deaths, the cheats, and the party's best stats;
- buying anything but key items;
- giving an item up but by leaving it in a container's loot window;
- camp ambushes (a camp's step is played again from the save before one) and training;
- wanderers catching the party;
- encounters' random extras;
- the `item.gained` and `spell.trained` triggers;
- the cut-scene chain at a named place.

A tangible script object or tripwire goes off as the player walks past it. The planner treats it as optional, so the pilot routes around the ones it doesn't want, and one that turns the player back is got past first ([story triggers](#story-triggers)). A condition on a derived flag, read after the same script wrote one of its inputs, is read against the state the script started with.

## The world graph

`WorldGraph` (with `WalkGraph` and `RouteTypes`) is where the player can walk, and how he gets to the place to stand to use a map object.

**Walk graphs.** Each map set has one, made from `Reach`'s exploration at the original's movement and pace (`Reach.Options.Edges`). A node is a 1×1×1 cell his feet passed over on the ground. An edge is a step he made from one cell to the next in a run, so it goes one way and is something the real `PlayerMotion` did: a ledge dropped off has a way down and none up unless some run climbed it. Each cell keeps the mean place of his feet in it (`Reach.Feet`), which is what a pilot steers for, since steering at cells' middles runs into walls' corners. Interiors (every map set but the Overworld) are explored twice, with runs of 2 and of 10 seconds, and the two joined, since the original's sphere climbs some ramps and stairs only by pushing up them longer.

**The cache.** A graph is made when its map set is first asked for (minutes for all of them from cold) and cached under the data folder's `cache/playthrough`, keyed by a fingerprint of the graph's format, the explorer's options and the plugins. The base plugin's file times are left out of it, so importing the same ROM again keeps the cache: a change to the explorer or the graph that doesn't change its options or format needs the format bumped. A graph is written to a file of its own name and renamed over the cache's, and read sharing delete, so two processes making the same map set's at once don't collide. In one process the first of several that want a graph (runs side by side, the tests' classes) explores it and the rest wait and read it (`WorldGraph.Exploring`): each exploring the Overworld for itself, on every core, took longer than a cover job has. Any new import is a cold cache, as the importer's version is in the fingerprint.

**Teleporters** join the map sets, with their gates (a visibility or enabled flag, or a lock its flag opens) as data (`RouteGate`), read against the `GameState` when a route is asked for, so one graph serves every moment of the game. A tangible teleporter's lock, trap and secret are skipped, as `MapObjectUse.Touch` skips them; traps, and secret doors needing no skill, never block, but they're reported. A teleporter with no reached ground within its radius, or no arrival ground, isn't an edge. A teleporter puts the player in the cell his feet are in once he's set down at its arrival, as trek's teleport sets him down (`Reach.SetDownAt`, `WorldGraph.SetDowns`): the arrival point snapped alone can pick the twin of a cell a unit below a floor at a whole height, a pocket no run set off from.

**Routes.** `Route(state, from, mapObject)` runs A* across the graphs and the teleporters, to the nearest ground within the object's use range by trek's rule:

- a container's reach plus 0.5;
- the radius of a teleporter, tripwire, script object or save point;
- about 1.5 for an npc or encounter, which wanders.

An npc or encounter is used where its body is set down as it spawns (`WorldGraph.TargetOf`), at its own radius, not where it's placed: near its own height and then from on high, as trek's wanderers are ([wanderers](wanderers.md#bodies-as-their-chunk-loads)), with each map set's collision streamed in once under a lock of its own. Several bodies stand well above or below their placement (on a bridge, under a bog, in a pit).

A script object its chunk's grid lists in no cell starts only by its trigger triangles ([map objects](map-objects.md#walking-into-objects-and-onto-triangles)): it's used by treading on the triangle naming it nearest its position, the target that triangle's middle and the range 1 (`WorldGraph.TreadOf`, `RangeOf`), in the floods, the routes and the pilot alike. Its radius (200 for most) would otherwise count the player as there from far off.

A route returns waypoints per map set, the teleporters between them, and where to stand. With none, it says why:

- **`ObjectGated`**: the object's own gates are shut.
- **`Gated`**: a route exists only through closed gates. A second search lets gates through at a heavy cost, and names the fewest that block.
- **`NotOnFoot`**: the object isn't connected even with every gate open.

`CanReach(mapObject, state)` answers the planner from a flood cached per start and per state of the gates.

**Where a route starts** (`WalkGraph.SnapStart`): the cell the player's feet are in, if a way from it goes on (64 cells ahead, `Ahead`); else, of the cells within 1.5, the one most cells lie ahead of; else the nearest within 6 that some step leads on from. The order matters: a run sets off again from only one rest in each 2-unit start cell, so a player left beside it, as after a battle, can stand on a cell steps lead into and few or none out of; and ground at a whole height splits into twin cells a unit apart, whose lower twins by walls are sinks. Snapped to the nearest cell first, thousands of ordinary standing places start in ground that can't get back anywhere.

**Collision toggles.** The tripwires that change their chunk's collision (`ChangeCollisionAction`) open walls the graphs would otherwise keep shut (the Jundar gate, the only way onto the south-east island, is one). Each is explored with its tripwire taken as gone off (`Reach.Explore`'s `tripped`, which changes the toggles and their neighbours' copies as each chunk loads), from the ground within 6 of the toggle's triangles, setting off again only near them or from ground no exploration has reached; a toggle beyond another, as in the Barrows, is explored from the ground the first opened. A step it made from known ground into ground only it found, or between two known cells otherwise more than 8 steps apart, is a gated step of that tripwire (`WalkGraph.GatedSteps`). `WorldGraph.Toggles` holds each tripwire's own gates, read against the game as a teleporter's are (`IGatedWay`). Routes, `CanReach` and the flood take a gated step only while they hold, and a route names the toggles it crosses (`RouteLeg.Toggles`). The pilot walks across as a player does: the tripwire goes off as he comes within its radius.

**Left out:**

- Story triggers on a way (a tangible script object that plays a cut-scene) aren't gates: a route walks through them, and the run finds the ones that turn the player back by walking into them ([story triggers](#story-triggers)).
- Teleporters reached by trigger triangles aren't edges.
- Only running is tried.
- Ground reached only some way other than `Reach.Starts` isn't in a graph.

## The pilot

`Pilot` (with `PilotStep`, `WantedChoices` and `GameSnapshot`) plays one step in a host's session, as its `IInputPolicy`. A step (`PilotStep`) is a map object to use, how to use it, the choices wanted in what it starts, and what it should leave so. It knows nothing of the planner's actions; the run translates between them.

**Steering.** The stick is read along the trek camera's look: `PlayerMotion.Control` turns it by `LookXZ`, a rotation that is its own inverse, so the way the pilot wants to go becomes a stick through the camera's current look (`StickFor`). The graph promises that someone walked each step, not that steering from any approach works: the original's sphere carries speed over lips and into pockets. So:

- a waypoint is passed within 0.8 across the ground, looking up to 3 ahead;
- a stall is 1.5 s without getting 0.2 nearer: the pilot steps aside for half a second (to one side, the other, back, and between, in turn) and replans from there, avoiding 1.5 about where it stuck (`RouteOptions.Avoid`); where that cuts every way, as in a doorway, 0.5, then nothing;
- a stall short of a step up a stair (a waypoint more than 0.2 above the one before) goes back to the step below, stands, and pushes the stick along the step turned by each of `Pilot.PushAngles` in turn, each push a stall of its own that isn't counted. A spiral stair under the original's movement can want one exact heading, as players find too;
- it replans whenever trek gets the controls back (after a cut-scene, a conversation, a battle, a menu or a teleport), when the map set changes, and when the player jumps more than 3 in a tick;
- where a route is refused only by gates the hour opens, it waits where it stands a game hour at a time, up to a game day, and asks again; the waiting isn't counted against the step's budget. An npc's gates are read, and its body made, as its chunk loads, so a wait that ends with its chunk loaded and no body rebuilds trek's world where he stands (`TrekLoop.Rebuild`);
- it gives up after 10 stalls or 40 replans (`PilotOptions.MaxReplans`).

**Keeping clear.** By default a route keeps out of the radius of every other enabled, tangible script object in its chunks (`RouteOptions.KeepClear`), so a step plays what it was asked to and not the story's cut-scenes on the way. Where it can't, it lets the triggers the plain route crosses be.

**Bodies that stand** (`Pilot.Standing`, `Pilot.Stands`). The walk graph is made without bodies, and the player's push never moves another body (`Crowd.Push` moves only the one that moved), so an npc standing in a narrow way stalls every try the same. A body counts as standing if it's an npc loaded about the player, isn't the step's own, and every node it would walk to lies within that node's wander radius, less its scatter, of where it stands; the walk graph's cells within the two radii of its feet are kept clear (`RouteOptions.KeepClear`). Where the standing bodies cut every way, the way without them is walked all the same, and if the player sticks the outcome names them (`StepOutcome.WalledBy`); the run then bans every way at the object in that state, so the planner turns to another object that does the same. Bodies that walk aren't routed round, and only bodies already loaded are known: the route isn't asked again on walking into a chunk. `HeadlessHost.Watch`, called each tick trek has the controls before the input is asked, is the place to trace such a stall.

**Teleporters and use.** At the end of a leg, a tangible teleporter is walked into, and any other gets an A once trek's own weighing (`MapObjectUse.Reach`) would pick it. The step's object is used the same way:

- a container, sign, door or save point by A once A would reach it (`NotUsed` after 5 s in range);
- a tangible object by walking to its middle; a tripwire counts as used once trek's touch takes it (`MapObjectUse.Touches`: the grid cell under the player lists it, he's within its radius, it's active and enabled), since the edge of its radius may not be listed. Its flag says nothing: many tripwires clear their own flag as they set it, as 1.0's do (`MapObjects.WriteUsedQuietly`, `0x80017acc`, then `MapObjects.WriteUsed`);
- an npc or encounter by steering at its body once it's within 10, since it wanders, and pressing A once A reaches it.

The step is done once trek has had the controls for a second after the use, so whatever it started (a conversation, cut-scenes, a battle, loot) has played out by the host's policies.

**Traps timed** (`Pilot.TrapTiming`). Who disarms is the game's: the member with the most Mechanic who has the Stamina ([items](items.md#containers)), and the trap's menu offers only Disarm and Exit, so a player's only say is when Disarm is chosen. The roll is on the world's random stream (`MapObjectUse.Disarm`), which nothing draws on while a popup is up. A step says how its object's trap should come out (`PilotStep.Disarms`: false for a `Spring`, true for an `Open` or a door's `Disarm`). At the trap's menu the pilot looks at the roll it holds (`Containers.WouldDisarm`, on a copy of the stream) and chooses Disarm only when it comes out so; otherwise Exit, a save and load where the player stands (`HeadlessHost.SaveAndLoad`: the chunks load again and draw on the stream), and the object again, up to `Pilot.MostTrapTries` (200) before taking the roll as it falls. A try spends none of the pilot's replans. Standing still doesn't reroll: the stream moves only where something nearby draws on it.

**Choices and the check.** `WantedChoices` takes the choices wanted, keyed by script and node, and leaves every other page to the host's default; a wanted choice the page doesn't offer is recorded with what it did offer, and one whose page never came up is listed as not reached. `GameSnapshot` takes the plain flags, the members, the inventory and the gold before and after. The outcome lists what was expected and doesn't hold (`Misses`), and what changed that wasn't expected (`Unexpected`), which is information, not failure.

**Outcome.** A `StepOutcome` says the step was done, or why not: `NoRoute` (with the graph's refusal), `Stuck`, `NotUsed`, `OutOfTicks`, `GameOver`, or `Blocked` by a story trigger that turned the player back (`StepOutcome.Blocker`). It also carries the ticks, replans, stalls, changes, the triggers crossed (`Crossed`), and the transitions, pages and battles it saw.

**The story from a new game** can't be kept clear of: the Goblin Ambush's starters are all enabled by derived 5466 (flag 45 set, 11 clear), only Edur's cut-scene (I08/4) sets 45, and the only way off the opening's raised ground passes within its radius, so the story plays as it does for a player.

**Left out:**

- Script objects that only trigger triangles name aren't kept clear of, nor are tripwires.
- A stair's pushes are a search of ways, not the explorer's own: its runs' ways aren't kept in the walk graphs.
- Only running is used, never sneaking.
- A consequence starting more than a second after trek gets the controls back counts in the next step.
- A door's lock and trap popups are left to the menu policy, but for the trap timing.

## Battles

`BattlePilot` plays the party as the original's combat AI plays the enemies. As a battle begins, it hands every party-side combatant to the AI (`Battle.PlayByAi`). Each member gets an AI record from their sheet, as Sholeh is given one, and chooses targets, spells and walks by the same styles and scores. As with Sholeh, the AI's casts take no reagent, and a thrown flask isn't taken from the inventory. The bot never flees: the AI's flight is the enemies' alone.

**No blasts.** The members' blast spells are taken from their AI's action slots (`CastsBlasts` gives them back). The AI aims a Fireball at the opponents' midst, whoever of its own side stands there, and a count that catches more of its own side wraps the score byte to the best of all ([combat-ai](combat-ai.md)), so a member's Fireball takes the party with it.

**Losing.** A battle is lost as the original loses one: every member down, or Alaron dead (`TurnOrder.Advance`, `Combat.Defeat`), with the game over's script following. A battle a trigger spares (the Goblin Ambush, [events](events.md#inside-a-battle)) ends `Spared` and isn't a loss. To rewind:

1. As trek cues a battle, on its last tick before `BeginBattle` (`IBattlePolicy.Cued`), the pilot notes the player's place and keeps a save.
2. On a loss, the host starts again on that save once the tick is over (`HeadlessHost.Restart`), and cues the same setup.
3. The replay is won on the first turn anyone takes, through the game's own victory: on the party's by `Battle.ForceWin`; on an AI-played one, as it begins, by routing the enemies (`Battle.Rout`) and ending the turn, whose change wins it as the party's would (`BattlePilot.WinOnTheirTurn`).

So the flag, the gold, the experience, the post-battle windows and trek where the battle began each come once, and anyone who died in the lost battle is alive again. The replay's `BattleFought` is marked `LostFirst`, the report's sign that the party is under-levelled there. Only the Shadow's battle, which is never won, can still be lost again, and is noted.

**The dryads' fight.** The enemies' turns count because some never let the party have one: the four Female Dryads the male dryad's `0x03FA` sets on the party (Overworld H12/1, or G12/8 once he's moved) take the first three turns, and their Lightning strikes every member, killing a party at level 14 before its first. The user's reading is that these fights are technically winnable but meant as the story's deaths, and that winning them artificially is fine. Nothing after the dryads needs the win (the queen's way past them stays open); only the fights' own flags, 3654 and 3655, come of it, and [flag coverage](flag-coverage.md#what-the-data-says) counts them apart.

**A death is played again too** (`BattlePilot.RewindDeaths`, on by default), the bot's choice: a battle won with a member dead in it goes back to its start the same way and is won outright, as a player who loses a companion reloads. The replay is marked `DiedFirst`, and the battle undone (`BattleFought.Undone`) counts no deaths. The save keeps the game's random streams, so playing it again by the AI would go the same way. Deaths cost a run more than anything else: a party whittled down to Alaron loses every battle first, until one is lost before the party's first turn and the game ends.

**Hit points checked on going back** (`BattlePilot.CheckHitPoints`). A member the cue's save loads with fewer hit points than they had as the battle was cued is a problem in the report: what the sheet held that a save doesn't.

**Stalemates.** The AI walks by the original's greedy path (`ArenaGrid.FindPath`), which any pocket stops, and two AIs who both find no way rest turn after turn. A battle is routed and won outright, marked `Stalemate`, when nobody's hit points change for three minutes (`QuietTicks`) or it goes on half an hour (`MostTicks`).

**Deaths.** With `RewindDeaths` off, or where a replay can't undo one, a member who dies holds their slot until the battle ends. Then they leave the party as in the original (`GameState.BringOutYourDead`, `Party.AfterBattle`): their died flag is set, their joined flag stays, and their gear goes to the inventory ([characters](characters.md)). `Party.HasEmptySlot()` counts only the living, so the run sees the slot at once. `BattleFought.Deaths` lists who died in each battle.

**Levelling.** Experience is spent only where the game lets it be ([characters](characters.md#training)): in the post-battle window on attributes, skills above 0 and spells already known, and at a trainer on what they teach. `Levelling`, a menu policy over the host's default, does both through the windows' own presses, so the game's rules decide every purchase. What it buys is each member's build (`Builds`, a table a mod can replace), chosen as an experienced D&D player would by role, from the rules' own costs and formulas:

| Build | Fits | Its role |
| --- | --- | --- |
| Mage | Wizard 2 or more, and above Warrior | Wizard and spells, Intelligence (the casting), Stamina (the casts and the hit points), Willpower (the defence against magic); the weapon only late |
| Spellsword | Wizard 1 or more | A fighter first with magic alongside: Alaron, whose death ends the game, is built to last |
| Rogue | Thief 3 or more, and above Warrior | The weapon, Thief (striking from behind), Dexterity; the party's locks and traps, Thief to 8 and Mechanic to 5 in the second tier, since the base game's locks go to 8 |
| Fighter | anyone | The weapon and shield skills (the cheapest chance to hit and defence), Stamina (the cheapest hit points), Strength to its damage tiers, Warrior |

The first build that fits is chosen afresh each time from the member's own skills, so any recruit gets one. Each build is in tiers of lines such as "Wizard to 4": in the lowest tier with anything buyable, the cheapest affordable thing is bought, and a tier whose wants can't yet be afforded is saved for. No one learns more than five spells, since the AI fights with only the first five. Stealth is left: the AI doesn't sneak. Mechanic waits while a cover job still means to let a trap go off that the party now can (`Playthrough.HoldsMechanic`, through `Levelling.Hold`). `Levelling.Train(host, trainer)` buys at a trainer within the gold less `RunOptions.TrainerGoldReserve`. Spending a large hoard takes thousands of ticks of the post-battle window, so the run raises the host's `MenuPatience`.

**Gear.** `Outfitting`, a menu policy under `Levelling`, puts on what's better through the Party tab's presses: every 300 ticks with the controls in trek the pilot asks it (`PilotOptions.Dress`), and once the inventory holds something that gains a member more than half a point, it dresses them until nothing better is left. The game's rules equip it and refuse what the member can't use, which isn't asked again. It weighs by the rules' terms (`Outfitting.Worth`): a melee weapon by its chance to hit a middling foe times its damage, body armor and gear by their protection and the attributes they add, a shield by its defence times the member's shield skill and its protection. Weapons that fly, rings, scrolls and wands are left as they are.

An item is weighed on the member as they'd be wearing it: their stats less what the item it replaces adds, and with what it adds itself. Weighed as they stood, two weapons that each raise the other's chance (a Warrior bonus) look better while the other is on, and the member swaps them for ever; as a guard, a member who puts the same item on a third time doesn't put back what it replaced (`MostPutOn`).

**Shops.** After a step that's done, a shopkeeper is visited if they're within 150 of the player (225 of walking), their gates are open, a way through their conversation that opens the shop can be taken now, and their stock has something that gains the party more than half a point over the best of its kind it has (`Outfitting.Gain`) for one and a half times its price, within the gold less a reserve of 1,000. `Outfitting`, with `Shopping` set, buys by the shop's presses, the best gain first, until nothing more is worth it. A shop isn't visited again until the party has more gold than when it last was. What was bought and worn is in the report's purchases.

## The headless host

`HeadlessHost` owns a `GameSession` and steps it as `Game.Tick` and `_Process` do, without drawing: the presses for the mode that runs go in before the tick; after it, a cut-scene or battle that faded in is begun (`BeginCutScene`, `BeginBattle`), and one whose screen has faded out is ended; while the session streams trek (`StreamsTrek`), trek's chunks follow the player. It implements `ITrekHost`, `IPauseMenuHost` and `ICombatHost`.

It has two callers: the bot, which drives it by four policies, and the camera recordings' replay (`HeadlessHost.ReplayTape`, [cameras](cameras.md)), which in place of the policies carries out what the runtime asked between ticks, in its order, and streams chunks only where and when the runtime did. A change to how the host steps a session or carries out a transition changes `hbht-cli camera replay` as well.

**Transitions.** Every `Transition` is carried out as `Game.cs`'s switch does, less what only draws, and is recorded with its tick (`Transitions`). So are the `Warn` and `Log` lines and what the game said (`Notes`). Game over, Quit and Return to Title end the run (`End`). A save loaded from the System tab starts a new session on it. The title and a change of renderer have nothing for a host to do, and an unknown transition warns.

**Motion.** Bodies move by their actors' own animations, made as the runtime's views make them (`ActorMotion.AsDrawn` on the game's animation stream): the player's, each wanderer's the first time trek asks, and each cut-scene actor's after the tick that spawned it. The runtime makes a wanderer's only while its view exists, so the stream is drawn on in a different order than in play.

**What a player would press**, the host asks of four policies (`HeadlessPolicies`):

- **`IInputPolicy`**: trek's stick and presses, the pilot's seam. By default nothing is held.
- **`IConversationPolicy`**: how long a page shows, and which choice to take. The host presses as a player does, one button a tick. By default, a page is pressed on at once, and a choice is the first not yet taken at that node in this run (a conversation hides the choices taken, so this is the first shown; a book or the help menu shows them again, so these are read through to their last choice). Every page is recorded with its script, its node and the choice taken (`Pages`).
- **`IBattlePolicy`**: called as a battle begins, before each of its ticks, and as it ends. The default, `WinOutright`, wins on the party's first turn the player plays (`Battle.ForceWin`), through the game's own victory. It can't win the Shadow's battle, or one lost before the party has a turn (the Goblin Ambush ends `Spared`, as the story does).
- **`IMenuPolicy`**: the pause menu's windows and trek's popups. By default loot is taken stack by stack through the real `BarterMenu`, so `ItemGained` triggers fire (a pile that won't shrink is left, and `TakeLootLeaveTheRest.Leave` leaves one item with "Yes, leave them."); shops, training and the menu are left at once; a popup's question takes its first option; a menu left open a minute is closed with a warning.

**Speed.** The host plays by `SessionSettings.Original`, but nobody's watching: cinematics are skipped with B, skippable credits are ended with A, and the ending's are rolled 8 ticks a tick (`HeadlessOptions`). A run's time goes on the places' rounds of floods, the pilot's routes and the host's ticks, roughly alike. What the world graph and the reach keep between asks (`WorldGraph.Standing`, `ChunkCells`, a reach's last flood, the route search's per-thread arrays) is kept only so that a run plays the same steps it would without it: a cache that changes which steps a run plays is a bug.

**What every host repeats**, which could move into `GameSession`: beginning and ending what a step cued or finished; streaming trek's chunks while `StreamsTrek`, which lives in `Game._Process`; making actors' motions as the views do; reading a loaded save and playing its opening if it stands nowhere; the menu's save.

## The run

`Playthrough` (with `StepTranslation`, `WorldReach`, `WorldGraph.Flood` and `RunReport`) plays from a host's game to a goal: `hbht-cli playthrough run --goal …` (the CLI's usage has the options). It prints a line a step and a line a milestone, then the report, and exits 0 if the goal was reached, else 2.

**Runs side by side.** Several runs can play on threads of one process (`--copies <n>`, which the usage leaves out, plays n copies, each with its saves in `copy-<i>` and its report at `<path>-<i>`). They share what nothing changes once it's built:

- the plugins, whose lazily read records are read once under a lock ([plugins](plugins.md#lazy-loading));
- the quest model's actions, ways and facts. Each run plays on a model of its own (`QuestModel.ForRun`, which the `Playthrough` makes), since the one thing a run changes is the model's place reach and its cache of what places need: a run that writes to the shared model corrupts every other;
- the world graph: its walk graphs, and the standing, portal and chunk cells and `CanReach`'s closures, each made once under a lock or a concurrent dictionary. The route search's arrays and the floods' spare arrays are each thread's own.

Everything else is the run's own: its host and game, planner, story triggers, battle pilot, levelling, outfitting, resting, reach and report. Runs on threads need the server collector, which the CLI's project sets (`ServerGarbageCollection`; the property ending in `Collector` does nothing): with the workstation collector's one heap, every collection pauses every run.

**Each step:**

1. It plans from the real state (`PlanState.From`), with the world graph behind the planner's places. The rest of the last plan is kept while it still holds from there.
2. It turns the plan's first action into the pilot's step and plays it.
3. It compares what the game did with what the step expected.

After a lingering step, its npc stands while trek holds the body the conversation left (`Playthrough.Now`); a chunk loading or trek rebuilt (a cut-scene, a camp) ends it, and the pilot routes to a talk's npc whose body trek holds whatever their own gates (`Walk.BodyThere`, `RouteOptions.IgnoreOwnGates`).

**Failure.** A step that fails (no route, stuck, not used, out of ticks, or an expectation missed) is reported. A step stuck the first time isn't banned: the game is saved and loaded where the player stands, as a player whose party is wedged does from the System tab, and the step may be tried again from the fresh start. Its action is banned in the state it was tried from, and for good after three failures. A step whose object the pilot never used still counts as done if what it was for came about, as when an encounter catches the party first. The run gives up on a goal after 8 failed steps in a row (`MostFailures`), or when the game's ticks or the wall time run out. It also stops when the planner has no step, saying what the relaxed plan's next steps are and what keeps each from being done.

**Places in plans.** One flood of the walk graphs from where the player stands (`WorldGraph.Flood`) finds, for every cell, the fewest closed gates on a way to it. A teleporter costs its closed gates, read against the game's flags, derived ones included: a lock the party's thief picks is open, and a gate with no flag, or whose literal nothing can make true, is a wall.

The places are found in rounds (`WorldReach.Layered`), so that no gate is opened from beyond it. The first round floods with only the gates open now. Each round's relaxation takes the places that round reached as reached, and says which literals come true; the next round's flood opens those gates too. It stops when a round adds nothing. A place's way is the one the first round to get there found: without the rounds, the shortest way can go through a door whose only key lies beyond it.

A place's gates (`WorldReach.Gates`) are the literals of the closed gates on its way, such as `flag 50 set` for the lock on Oriana's hut's door. The relaxation and the backward chain take them as preconditions of the actions there (`QuestModel.Needs`), and the search checks them in each plan state, so a plan to a place behind a closed door first makes its flag true.

A place ways reach only through walls is walled, and nothing gets there. A place no way reaches at all is off foot: the relaxation takes it as reached, since the story moves the player itself (the ambush's battle ends in the hut), but the search never steps there. A gate open now is taken to stay open.

**With no plan**, the run plays the relaxed plan's first helpful step it can do where it stands, with an `Unreachable` entry saying so. Such a probe step that leaves the plan's state as it was is banned where it was played. With no probe either, the steps banned in the state the run stands in are tried once more before it gives up, since what failed may have failed for where the player stood.

**Choices across merged ways.** The planner merges ways that do the same under conditions it can't tell apart, keeping one way's choices. So a step carries its script's ways (`PilotStep.Ways`), and on each page `WantedChoices` follows the first way whose choices so far are the ones taken.

**Ticks.** A step's budget counts only the ticks the player has the controls, and the step may take four times it in all, since a long walk can cross several wanderers' battles.

**Camping.** Hit points come back only by camping, inns, spells, potions and a few conversations. While a living member is below 60% of their most, the pilot opens the World tab where the player stands in trek on ground that lets the party camp, and `Resting`, a menu policy over the others, chooses Camp: the game's own camp follows, its half heal and eight hours, or its ambush. Where the ground won't let it camp, the run takes a hurt party out (`Playthrough.GoRest`): through the nearest door of the map set whose far side lets it and has a way back, camping there until it isn't hurt, up to four times, at most once a step. A party left hurt loses battles before its first turn, and a thief worn to 0 Stamina picks no lock (`Containers.PickLock`).

**Translation.** An action's place becomes the map object to use. A chunk (a world map region) becomes the nearest object that walking up to sets off nothing, used with `UseKind.Arrive`.

| Action kind | Use |
| --- | --- |
| Talk, Fight | Talk |
| Open, FindSecret, Disarm, PickLock, Spring | Press |
| Enter | Arrive |
| Camp | Camp: walk into the object's chunk, whatever its own gates, and camp from the World tab once there (`Resting.CampNow`) |
| Play, Trip | as the object is (Auto) |
| Help | no object: the System tab's Help by the menu's presses where the player stands (`Resting.ReadHelp`), and the help read through by the host's conversation policy |

- **Choices.** Each choice becomes the page that offers it: the first menu or case of the script linking its node.
- **Effects.** They become what the step should leave so: the last word on each plain flag, member (while there's room) and item, less items a drop chance or a shop decides. A `Leaves` opening expects the item not held, and the loot policy leaves it.
- **Code gates** are weighed against the party (`CodeCheck`). Gold, stats and locks are read, and one not met keeps the step from being played. A lock on the way to the place sets the route's `PickLocks`. Skill checks, traps, drop chances and the merge are left to the game, and reported if the step misses. A trap the party always disarms never goes off, so a step to let it is a gate not met. A key item a shop sells is bought by the way to the shop, the shop policy buying it first (`Outfitting.Buy`); its gate is the most the shop can ask (`CodeGates.MostPrice`).
- **Events** (the opening) are played by running the host until the player has the controls.

**Trainers.** After a step that's done, a trainer is visited if they're within 40 of the player (60 of walking), their gates are open, and they teach something a member's build wants that the party's experience and gold, less a reserve of 300, can buy. The pilot walks up (`Arrive`), and `Levelling.Train` buys. A trainer isn't visited again until the party has more experience than when it last was. What a trainer teaches is the game's own (`Trainer.Of`): one with no sheet and none it trains as is no trainer.

**Left out:**

- Transports the story makes aren't modelled, beyond the off-foot rule.
- A wanted choice not offered isn't retried with the way's other choices.
- Choices in scripts that a way runs on into (`script.ended` triggers) aren't mapped to pages.
- Map sets entered are checked at a step's end.
- The trainer rule looks only where a step leaves the player, not along its route.
- While off-foot places are free in the relaxation, progress on foot doesn't lower the heuristic, so a search that fails takes about a minute.
- The rounds' flood keeps each place's first-reached way; ways with other literals aren't kept as alternatives.

## Story triggers

`StoryTriggers` are the tangible script objects whose script the model has ways for: each plays its cut-scene as the player walks within its radius, wherever he was going. Most play once and close their own gates, and the pilot keeps clear of the rest where it can. Some can't be kept clear of and play again every time: the dryads' scene at Overworld G12/5 (`0x0531`) stands in the way out of their wood, and with the Amaranth taken and no task from them it sends the player back to their queen, where a tripwire clears its done flag.

**Seen to turn back.** The pilot (`PilotOptions.Triggers`) notes, as each story trigger other than the step's own is cued, the ways its script would take as the game stands, before the script runs. A trigger cued a second time on one step with the same ways has turned the player back. The triggers learn those ways (`StoryTrigger.Blocking`), and the step fails `Blocked`, naming the trigger. A trigger that plays once and lets him by, or sends him somewhere that suits the step, isn't caught: only the same way twice is.

**Getting past.** The run then puts a `PassGoal` for the trigger ahead of its goals, until the trigger no longer turns the player back as the game stands: its gates are closed, or the ways it would take are none of those learned. `QuestPlanner` plans for it as each of its options in turn (`StoryTriggers.PassOptions`), and takes the shortest plan found:

- one of the trigger's gates closed, as a single fact (derived ones by their formulas);
- for each way not learned to turn back, the conditions it needs that don't hold yet, all of them (`FactsGoal`).

The trigger's own plays of a learned way are banned from these plans, since walking into it that way is what the goal is to get past. A partial plan isn't one: with no option found, the pass goal is given up on until the next milestone, and the run's goals go on. At the dryads, the shortest plan past is offending the male dryad, whose battle is won on its replay ([battles](#battles)); the queen's way is the other option.

**Which ways send the player elsewhere** is also found from the data (`StoryTrigger.Sends`): a way whose effects open a tangible teleporter whose radius takes in the trigger. It isn't taken as turning back, since being sent on can be the way out, and the planner doesn't know where the player stands.

**Opened by a step.** A step's way can open a story trigger about where it ends, which then plays at once as its consequence, by the host's default choices unless the step wants others (the queen's conversation opens her scene, whose default way closes without Pandara's amulet). In a cover run, the triggers a step opens (`StoryTriggers.Opened`: none of whose plays can be done before the step, and some after it) are each played by their way that sets the most of the targets live before the step, if any does, and the pilot takes those choices where the step's own want nothing (`PilotStep.Consequences`). The story run keeps the default.

**Rolls tried again.** A skill check isn't kept by its map object (`ScriptOps.SkillCheck`), so a step that missed because one rolled against it is played again (`RunStep.Again`) before it's banned, and these tries don't count against the goal's failures in a row, nor as a step that changed nothing. A Troubadour check is played again as often as gives a 95% chance in all by the party's chance of passing it (`Playthrough.TroubadourTries`, from `CodeGates.RollChance`), at least 8 times and at most 60: Pandara's check of 2 or more passes 8% of the time with Alaron's Troubadour 1. A skill check that can't come out in the range a way wants at all keeps the step from being played (`CodeGates.CanRoll`, 400 rolls of the party's real check).

**Rolls the game keeps** are played again from the save before the step, as a player reloads: a trap that went off, which destroys its container so that its Opened and Used flags never come, and a skill check its map object remembers. The game starts again on that save, is saved and loaded where the player stands once a try (`HeadlessHost.SaveAndLoad`) so that the world's random stream rolls anew, and the step is played again, up to 8 times (`Playthrough.LoadBefore`). A trap the party has no chance at keeps the step from being played (`CodeGates.DisarmChance`: the mechanic rolls d100 under Intelligence × 4 + Mechanic × 10, and what's left must reach the trap's level), so its container waits for a party that can. The other way about is played again the same way: a step to let a trap go off that the party disarmed instead, and a camp meant to play its scene that was ambushed (the ambush's roll is on the world's stream too).

## Goals and the party

A goal is a flag to set (`flag:<n>`), someone joining (`member`), some members in the party at once and others out of it (`party:<entities>`, each a hex number such as `0x0248` or a record ID, one to have out after a `-`: `party:0x0242,-0x024C`), or `ending`: the ending's credits rolling. The run's goal is at the bottom of its stack; getting past a story trigger that turned the player back is at the top.

- **A party member.** While a slot is empty of a living member (`Party.HasEmptySlot()`), the member goal comes first, as long as the planner has a step towards it (a partial plan included). A new game has Alaron alone, so its first goal is a member, which leads into the story anyway. When the planner has no step towards a member, or 8 steps towards one fail in a row, the member goal rests until the next milestone wakes it, and the report says so.
- **Deaths.** A member who dies in battle leaves the party as it ends, as in the original. Their died flag keeps them out of the member goal, and their slot brings the goal back. A lost battle is played again from its start, which undoes its deaths.
- **The cap.** The planner's search keeps to four: `PlanState.Apply` adds no one to a full party, and a joining way whose script checks for a slot (`CheckPartySize`, the `PartySizeIn` literal) can't be planned with none. So with the party full, a party goal (`PartyGoal`) is planned through a conversation that asks who leaves. The relaxation keeps no cap ([party jobs](flag-coverage.md#party-jobs)).

## The report

`RunReport` holds the entries (by `EntryKind`), the milestones, every step and what was bought. Each entry has what was expected, what happened, the tick, where the player stood, and the save from just before its step. The game is kept before every step and written out once an entry needs it.

**Milestones** are the start, a member joining or dying, a journal entry added (a flag naming one turning on), a cinematic played, a map set first entered, and the goal reached. Each writes a save in format 2, as the menu's save does, to `<saves>/playthrough/<nn>-<kind>-<what>.sav` (the data folder's saves, or `--saves`). The saves load in the runtime and the editor.

**The summary** gives the steps, the game's ticks and the wall time, the party's levels at each milestone, battles fought with the `LostFirst` and `Stalemate` counts, deaths, trainer visits, entries by kind, and the goal reached or why not. `--report <path>` writes `<path>.txt` and `<path>.json`.

## Flag coverage

`hbht-cli playthrough cover` uses the run to set every flag the static pass can set, over a tree of saves started along the story run to the ending, so that a flag no play sets is a finding rather than a guess. [Flag coverage](flag-coverage.md) has how it works and what it found.

## Where it stands

From a new game the run reaches the ending: the Coronation of Alaron plays and the ending's credits roll. The run is deterministic: the same plugins play the same run, and a change to where routes start sends it another way. Every blocker it has met has been the bot's, not the game's; what the game's data holds that no play reaches is [flag coverage's](flag-coverage.md#what-the-data-says).

**Next for the bot:**

- Levelling on the way: the walk from the goblin camp to the Jundar gate, at about level 7, is where the party is weakest and most battles are lost first; a grinding goal before it, or a planner that weighs the regions' danger, would cut them.
- The shops weigh gain alone, not its price.
- `0x0404` and `0x039F` are still cut at 50,000 runs in their full-party branches; the rounds' flood keeps one way per place; camp ambushes' stalemates.
