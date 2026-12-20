# Flag coverage

`hbht-cli playthrough cover` sets every flag the static pass can set, over a tree of saves, so that a flag no play sets is a finding rather than a guess. It's the [playthrough bot](playthrough.md)'s run with a goal of many flags (`CoverGoal`), and a queue of jobs on disk that several processes, or threads of one, work at once. The code is `Playthrough.Cover.cs`, `Coverage`, `CoverQueue`, `CoverWorker`, `Trunk`, `PartyNeeds`, `PartyJobs`, `Closings` and `NotTheBots`, the CLI's `CoverReport`, and the ledger in the core ([flags](flags.md#the-ledger)).

From a new game, a fresh tree covers every target but those `NotTheBots` names ([what the data says](#what-the-data-says)).

## Running it

`hbht-cli playthrough cover init|work|retry|party|status --root <dir>` (the CLI's usage has the options):

- `init` writes the root and its first jobs: one from a new game or a save, or with `--trunk` the trunk's jobs ([the trunk](#the-trunk)). `--trunk <dir>` copies a trunk folder already played, rather than playing it again.
- `work --threads <n>` plays up to n jobs at once on threads of one process, sharing one quest model and world graph ([runs side by side](playthrough.md#the-run)); about 20 suits a 32-thread machine. A worker that finds nothing pending waits while another is still playing, since that job may make branches. A job that throws is left claimed and the others go on. `work` exits 0 once no job is pending, and 3 when its minutes or jobs ran out first.
- `retry` and `party` make the [retry rounds](#retry-rounds) and [party jobs](#party-jobs) once no job is pending; each exits 4 when it has nothing to make.
- `status` counts the targets covered, live in jobs, given up as the bot's, and uncovered but `NotTheBots`', and ends with "Covered n / not the bot's n / the bot's n".

`tools/cover.ps1` (its header has the parameters) builds the CLI and runs a whole tree overnight: `work` again whenever its process dies, then the retry rounds and the party rounds, appending every process's output to `<root>/work.log`. A round whose command fails (any exit but 0 or 4) is tried once more after `work` has run again, which hands back any dead process's claims; failing twice it's skipped, and the script says so in capitals and in its last line. The restart loop is the answer to a process dying: with many workers a process has died of an access violation inside `FlagModel.Possible`, which reads only shared arrays and its caller's own, and the same jobs played again cleanly. Nothing in the core is unsafe, so it's taken for the runtime or the machine.

## The targets

By default, every flag, plain or derived, that the relaxation over every action from the start sets and isn't set at the start (`FactLayer` above 0), and every flag over what the engine writes, its own or derived from them, that the start hasn't set and the relaxation can make so (`CoverGoal.StaticTargets`, [below](#what-the-planner-doesnt-model)). A file names others, by number or record ID.

**What the story's order closes** isn't a target (`Closings`). The relaxation keeps no order, so an action that needs a flag set that nothing clears can be done, by its say, at a place the flag's setting shuts for good. The player stands at the flag's setter as it's set, so `Closings.Find` floods the world graph from each setter's place with every gate that wants the flag clear shut (and every gate wanting a plain flag's value that no action writes and the game doesn't hold), the rest open; an action needing the flag at a place those floods don't reach, where floods with every gate open do, is never done, and the targets leave it out. It counts only flags plain, clear in the game, cleared by no action and set only at map objects that don't wander, since only teleporters move the player in trek. `init` prints what it closed. In the base game it closes four actions in Shamsuk's Tower after he's defeated, and one target, 1425: the tower has one way in, enabled only while 458 (Shamsuk defeated) is clear, and the portal from Cradawgh's Isle's cave into it is enabled by 4300, which nothing sets.

**Ways closed for good**: a teleporter or toggle whose gate wants such a flag set, at a place its setters' floods don't reach, is never taken while its gate is shut (`Closings.Ways`). `init` keeps them in `cover.json` (`CoverRoot.ClosedWays`), and every job's world graph takes them as walls while the flag is clear (`WorldGraph.ClosedForGood`), where the places' rounds would otherwise open them once a relaxation set the flag beyond them. The base game's three are Shamsuk's Tower's, wanting 458.

Forcing the flags of a script object whose radius takes in a teleporter's arrival was tried and taken out: it isn't sound for the reach, which must take in everything a plan can get to, since a plan may shut the object's gates before it gets there.

## The tree

A **job** is played as a run whose goal is its targets less those any job has seen. `init` writes the root (`cover.json`) and one pending job, `0`, from a new game or a copy of the save; with `--trunk`, a job for each trunk save given targets.

A **branch** is made where a step loses targets not yet covered: a job from the save before that step, over the targets it lost, named after its parent (`0.3`, `0.3.1`). A branch avoids the exact way that lost them, and every way its parents avoided (`CoverGoal.Avoid`, the job's `avoid`: `#<action> <description>`, the description checked against the action, since a script's ways that differ only in its conditions describe alike): taken again from the same save, that way would lose them again. No branch is made deeper than 6 (`CoverWorker.MostDepth`), since a target lost again a few steps into each branch makes a chain that plays on long after the rest of the tree; its targets are given up there, for a retry round to start elsewhere.

A job the worker's own time cuts short with targets still live is **carried on** from a save of where it stopped (`0+1`). A job's own cap (`--job-minutes`) gives its live targets up instead.

**The ledger** is every flag any job has seen set, with the job, the step, the tick and the save from before the step: the union of the jobs' results, read on demand (`CoverQueue.Ledger`), so no two processes write one file. A run attaches a `FlagLedger` to its host as it starts, and after each step puts the flags first seen down to that step, trainers and shops after it included. A target already set as the run begins (a new game's start sets a few before anything can watch) is covered at step 0.

**The root folder:**

| Path | What |
| --- | --- |
| `cover.json` | The targets, the root's save, the caps, the ways closed for good, and the trunk's folder if there is one |
| `trunk/` | The trunk: `trunk.json` (the manifest), `saves/steps/t<step>.sav`, its milestones' saves, its report, `assignment.json` (each target's job and its window, each save's step and distance), `retries.json` and `party.json` (what each target was tried from) |
| `jobs/pending`, `jobs/claimed`, `jobs/done` | A file a job; a claimed one is named `<id>@<machine>@<pid>@<process start>.json` |
| `jobs/locks` | A job's lock while it's claimed |
| `results/<id>.json` | The flags the job saw first, each target's end and why, the jobs it made, where its seconds went; `trunk.json` is the trunk's |
| `saves/<id>/` | The job's saves: the run's milestones, the save before each step that saw a flag first or lost one, `carried-on.sav` |
| `reports/<id>.txt`, `.json` | The job's run report |

**Claims.** The shallowest pending job is claimed first, and of those the one with the most targets, so the trunk's longest jobs start first. A claim makes the job's lock new (`FileMode.CreateNew`, which one maker wins), then moves the job into `claimed` under the claimer's name. Every claim first returns to pending the claims whose process is gone: on this machine, a process of that ID with that start time isn't running (another machine's are taken to be alive). Files are read sharing delete, since `File.Move` copies where a rename meets a reader's handle, which can leave a job in two places. A finished job writes its result, adds the jobs it made, and moves to `done`; a process that dies before that leaves the job claimed, to be played again, its result and branches written over.

## Each step of a cover run

1. **The look.** A relaxation over every action from the real state, with the places' reach the run makes before every step ([places in plans](playthrough.md#the-run)), says which targets are still live. A covered target is one the ledger or another job saw. A target over the flags the engine writes, whose fact holds in the plan's state without the game setting it, waits ([below](#what-the-planner-doesnt-model)). A target live before the last step and not now is lost. Banned actions are in the relaxation: a ban is the bot's.
2. Getting past a story trigger comes first, as in any run.
3. **The nearest step that sets a target and loses none.** Every action that can be done now, sets a live target for certain and whose code gates the party meets, is sorted by its distance from the player as the crow flies in his map set (another map set's is 10,000 on). In that order the loss check weighs up to 60, until four lose nothing; of those, the shortest world graph route is played.
4. **A near step on a target's way** (`NearHelpful`): of the live targets first in the look's relaxation, up to 8, a first step of a relaxed plan to one (`Relaxation.Extract`'s helpful actions) that can be done now, lies within 30 of the player (`Playthrough.NearHelpfulFar`) and loses nothing. Its reason is the story's order: Sheridan's goodbye in Gwernia castle's barracks wants a walk out to Oriana's hut's door and back, which the castle's farewell on the road shuts once the party has gone on, so the door must come while it's at hand. A near step that changed nothing is banned where it was taken, unless it was played again for a roll.
5. **Someone joins**, when no step nearby is safe and the party has a slot, if the member plan's first step loses nothing. The member goal doesn't come first, as it does in a story run: from a new game it plays the whole Goblin Ambush and fills the party before the chest beside the start. Once the run must go further anyway, a fuller party fares better on the way. A party job's party comes before this and the near step.
6. **A plan to a target**, the live ones by their layer in the look's relaxation and then the distance of their first setter: up to three plans found, or twelve tried. The first plan whose first step loses nothing is played. A plan whose first step's code gate isn't met (a lock the party can't pick) is left until the run has moved on; a target with no plan twice, at different steps, is given up with the planner's why.
7. With nothing safe, the step that loses fewest, of the direct steps and the plans' first steps.
8. With nothing at all, the targets planned to are struck for that step. Once every live target is struck where the run stands, though the relaxation still sets them, the step just played has **stranded** the run: where it left the player, the world graph has no way on. The run ends, and the live targets go to a branch from the save before that step, which avoids it. A stranded branch stranded again on its first step gives its targets up.

**The loss check** (`LossCheck.Lost`): the step's action applied to the plan's state, and the relaxation run again; the live targets it no longer sets, less those the step sets itself, are lost. It's the relaxation's say, which can't see an order of steps fail, only a fact never come true: that is the limit of the whole approach. From the dryads' wood, telling the male dryad "Ardra sent me" loses their fight's flag, which it can see; offending them loses nothing it can see, since their scene makes peace once the Gorgon's task is done. Opening a trapped container would lose its exploded flag by the relaxation's say, and letting its trap go off its opened and Used flags; the check leaves out the first (`Playthrough.Springs`), so the run opens the container, and the look after sends the exploded flag to a branch from the save before, where letting the trap go off loses nothing.

**The check after.** Each look compares the live targets with those before the step just played, so a step that lost more than predicted, as a story trigger on the way does, is caught as well: the lost targets go to a branch from the save before the step. A loss the place-free relaxation doesn't confirm is noted as **by the places alone**: where the step left the player walls them off, which may be the world graph's fault rather than the game's, so look at the cells before taking it as the game's. A lost target that comes back is live again. A step with no save before it (the player hadn't the controls) branches nowhere, and its targets say so. A branch that loses the same targets on its own first step isn't branched again: whatever its first step is after, it loses them, as walking anywhere from a new game's start plays Edur's scene.

**Shunned triggers.** A loss the check didn't foresee is often a story trigger the step walked into on its way: the pilot notes each one cued other than the step's own (`StepOutcome.Crossed`), and the branch shuns them (`CoverGoal.Shun`, the job's `shun`), so that no route of it may cross them (`PilotOptions.Shun`: a step with no way round fails `NoRoute`). Walking out of Gwernia castle plays the story on, which closes the conversations there: a branch that shuns the way out has them first. A branch that loses its targets again on its first step is branched once more if that step crossed a trigger it didn't yet shun, up to the depth's cap. A step meant to set one of the targets it lost, that crossed a trigger on its way, lost it to the trigger: its branch shuns the trigger and doesn't avoid the step (`CoverBranch.AvoidStep`), or a target with one way to it has none. Tripwires aren't noted as crossed: their radii are wide enough (up to 50) that shunning them shuns too much.

**Failures.** A target is given up after `--most-failures` steps towards it fail (3). A step that should have set its target by its own effects and played out without the ledger seeing it counts as failed, and is banned where it was played, so a step that sets nothing isn't played again and again. A step towards someone joining that plays out with no one joining is banned where it was played too, and after two the member goal rests until the next milestone: two joining scenes that each play out so can otherwise alternate for ever. As a guard against any such loop, a run that covers, loses or gives up no target in 60 steps gives up the rest.

**The game ending** in a step (a battle lost again on its replay) sends the job's live targets to a branch from the save before the step, which avoids it, as a stranding does.

## The trunk

The story run to the ending is the trunk: each target is given to the trunk save it's best started from, and each save with targets is a job, so that the jobs play at the story's own pace and level, all at once, rather than one sweep from a new game whose party does the whole world's optional content at level 2.

**The run.** `Trunk.Run` plays `EndingGoal` with `RunOptions.SaveEveryStep`: before every step the player has the controls for, the save the run keeps anyway is written to `saves/steps/t<step>.sav` (`Playthrough.StepSaves`). A `FlagLedger` on the host puts every flag first seen down to the step it was seen in (`StepSeen`; the opening's are step 0, with no save). `trunk.json` lists each save's step, action, tick, map set, place and party levels, then every flag seen; in the tree its flags are the trunk's own result, `results/trunk.json`, counted as covered. Neither the saves nor the ledger change the run: it plays the same steps as the plain story run.

**The looks.** From each save, and from the trunk's start, `Trunk.Look` makes the look a cover run makes before a step, side by side on threads, each on a model of its own (`ForRun`) over the shared world graph. A target is live from a save when the relaxation sets it and it isn't set there. With each live target goes its distance: from the player to the nearest action that sets it and that the relaxation gets to, by the cover run's measure (`Playthrough.Distance`). Every setter is weighed, not the relaxation's achiever, which is only the first action the relaxation came to and can be anywhere; for a derived target, the actions of its relaxed plan that write one of its inputs. A trap's exploded flag isn't live from a save whose party always disarms the trap (its `Spring` gates not met there), so it goes to a save before the party had its mechanic. Each look also keeps how near the target's relaxed plan starts (`TrunkLook.Starts`) and its layer (`TrunkLook.Layers`), for the retries.

**The assignment** (`Trunk.Assign`, `Trunk.Choose`). A target's window is the saves it's live from. Of those, the nearest by distance, and of the saves within 50 of that or half as far again, whichever is more (`Slack`, `Ratio`), the latest: started from near where it is, with the party as far on in the story as that allows. The relaxation keeps nearly everything live from nearly everywhere, so the distance decides more than the window does, and the slack keeps a save the trunk passes again later from losing to an earlier one a few units nearer. A target the trunk saw set goes to none; one live from the start but from no save goes to `t000`, a job from the start; one live from nowhere goes nowhere and is counted.

**The jobs** are named by their save's step (`t007`), at depth 0; their branches and carried-on jobs hang off them (`t007.1`, `t007+1`). `status` shows each trunk job compactly: where it is, its targets covered of its own, and how many jobs hang off it, starred while any is open.

### Retry rounds

Once no job is pending, `cover retry` gives each target no job saw set a job from another trunk save in its window, named `r<round>-t<step>`. Another start brings another party, place and story, which gets past most of what gave a target up where it was first tried. What each target was tried from is kept in `trunk/retries.json`. In order (`Trunk.Retry`):

1. A **near start**: the latest save whose relaxed plan starts within the near step's 30, and is no more layers on than any save the target was tried from. The distance to a target's setters can't see the story closing the way back to something at hand from an earlier save, which the near start catches. The layers matter: a relaxed plan's first steps are mostly the story's next step, at hand from nearly every save, so the start alone would send nearly every retry elsewhere.
2. Then the latest save it hasn't been tried from in odd rounds, where the party is furthest on, the nearest in even ones.

## Party jobs

The relaxation keeps no cap on the party: anyone joins whenever their joining action can be done. The planner's search keeps to four ([goals and the party](playthrough.md#goals-and-the-party)). So a target that only someone outside a full party leads to looks live in every look, and the job given it has to find the party on the way, or doesn't. Party jobs start such targets with that party. `cover party` makes them once no job is pending; `status` lists them, each with the step its party was whole after, or why it wasn't.

**Who leaves.** 1.0 has no menu to dismiss a member ([characters](characters.md)): members leave only by scripts. A joining conversation after Gwernia castle asks who leaves when the party is full, with a way per member who could go; some joins add no one to a full party, and a few need a free slot, which only a script that takes someone out with no one joining makes.

**What needs whom** (`PartyNeeds`). For each member, the relaxation is run again twice: with the member gone for good (out of the party, their joining actions left out), and kept for good (the actions whose last word on them is a leave left out). A target lost the first way and not the second needs them in the party. One lost both ways needs them to leave, and isn't theirs.

**Who's kept out** (`PartyNeeds.Out`). A target can need someone out of the party, and kept out, which the relaxation can't see for itself: it lets anyone leave whenever a leaving way can be done, in no order. Three tests, each against the relaxation from the save:

- A member in the party: with every action that takes them out left out, even for a moment (the relaxation takes all of an action's adds, and some scenes take a member out and back in), the target is lost; with them out, their flags as a leave writes them and their joins left out, it isn't. Rheda's talk in Port Saiid wants her never taken.
- A member out of it: put in, with the whole party kept, the target is lost, where the party kept as it is without them still sets it.
- Two out of it together, where neither alone loses the target: any two of Abrecan, Godric and Rheda joined set derived 5004, which closes Gwernia castle's conversations. Of each target's pairs, the member in most is kept out, those whose joins the relaxation comes to last first, until none is left.

A member a target needs both in and out (out until the conversation that sets it brings them in) is kept out, and the target's own setters may still take them (`PartyJobs.Joining`).

**Making the jobs:**

1. Every trunk save is looked at with, for each target no job saw set, the members it needs in the party from there (`TrunkLook.Needs`) and out of it (`TrunkLook.Out`), how far each member's nearest joining action is (`Joins`), and how far each member in the party is from a way that takes them out (`Leaves`).
2. A target that needs only members in that the trunk itself brings in after that save (`PartyJobs.Brought`) has no start there: that's the story's own order, which a job's planner follows as the trunk did. Needing anyone else in, or anyone out, it's a party; members it needs in that the trunk brings in later are then left to the story.
3. **Crowded joins.** Some of the story's joins, with the party full, ask only some members to leave (Niesen's in Terminor never sends away those the castle brought in). The trunk's joins whose place has ways that send someone away are found from its manifest (`PartyJobs.Crowds`); a start whose kept members fill the party there must leave a slot, so the latest of them to join are kept out too (`PartyJobs.Crowding`).
4. A target's starts (`PartyJobs.Starts`) are those saves, weighed by its distance, its members' to join and those to keep out's to leave, best first by the trunk's rule.
5. Each target takes the first of its best four whose party the planner reaches from the save, never leaving a member out nor bringing in one kept out, by a way after which the relaxation without those steps still sets the target (`PartyJobs.PlanParty`). A target none of whose best four would do rides along with a start chosen for another further down its own list, if that start's plan keeps it, or with the first of its next four whose party already stands at its save. A target whose members at a save take in all of those a start chosen there keeps, and more, rides along with that start too: the others join as the job gets to them.
6. **A second start**: a target kept out of a start's party also gets a job from its next best start at another save, if that one's party is reached. The relaxation can't see what the story's order closes: from after Phelan's talk, the castle's conversations want a walk back out that only a party of two of Abrecan, Godric and Rheda can make, which closes them; from Oriana's hut, before it, the job goes out by her door first.
7. Each start with targets is a job at depth 0, `p<round>-t<step>-<members>-out-<members>` (`p1-t003-0242`, `p1-t003-out-023E_0248`), with its party (`CoverJob.Party`, `CoverJob.Out`). `trunk/party.json` keeps each target's starts tried, so a later round tries others.

**In the job** (`CoverGoal.Party`, `CoverGoal.Out`). Once no step nearby sets a target, the party comes next, before anyone else joins or a target is planned to (`PartyGoal`). A plan whose first step loses targets is planned again without it, up to three plans, and the one that loses fewest is taken. With no plan, three steps towards it failing in a row, or two meant to bring a member in or take one out that did neither, the job sweeps with the party it has. It never takes a step that leaves one of the party out (`PartyNeeds.Leaves`), nor one that brings in a member kept out, but for its targets' own setters. A job that keeps someone out doesn't fill the party either: the loss check can't see what a join closes behind the places. Once nothing is live, it lets its kept-out members in and plays on the targets it gave up for no plan. Branches and carried-on jobs keep the party, and one from after its parent made the party starts with it made (`CoverJob.PartyMade`).

**Riding the story.** A job with members to have in keeps only those the trunk doesn't bring in itself; the rest come with the story, since a member kept from the start (one who leaves and rejoins, or dies, in the story) stops the job taking the story past them. Once its party is whole and no target has a plan, such a job rides the story on as the trunk does: the first step of a plan to the ending (`EndingGoal`), never one that takes a kept member out, its losses branched as any step's are. Its targets with no plan aren't given up while it rides, and each is planned to again only every 4 steps (`RideReplan`), since a search that finds nothing runs to its budget. It stops riding when there's no step towards the ending or 8 fail in a row (`StopRiding`).

**Let go at a join, brought back** (`Playthrough.Release`). A job riding the story with no step towards the ending while its party is kept plans again with the kept members' leaving allowed at a join that brings someone else in. A member let go is out of a party that was whole (`AnyLetGo`): the job rides on, and every 4 steps plans to bring them back by a free slot only, no one else sent away, never giving it up. Keelin's targets in the desert are the case: Niesen's join can send only her away, she waits at Terminor, and the party takes her back after Shamsuk.

## What the planner doesn't model

The targets are the flags the model's actions set, and the engine's own. The flags no target covers are classed in [flags](flags.md#which-flags-are-used); what the bot does or doesn't do about each kind:

**Modelled** (`PlaythroughEngineActionsTests`):

- **Traps going off** (`Spring`), timed by the pilot ([traps timed](playthrough.md#the-pilot)). A trap the party disarms every time is a gate not met. The trap's damage leaves each member at least 1 Endurance (`Containers.TrapDamage`), so it kills no one.
- **Camping** (`Camp`): the camp scenes are each a script object in a chunk, enabled by a derived flag that's "bits =" over the check flag 4240 and the scene's own conditions; the action needs the conditions, sets 4240, plays the script's way and clears 4240, so the relaxation sees the scene's flag. The Campsite's scene, which plays when no scene holds, comes of the bot's own camps.
- **The help menu** (`Help`), which plays script `0x054B` and sets its done flag ([pause menu](pause-menu.md#the-system-tab)).
- **Buying a key item** at a shop: Map 7 at Talewok's (3411) is the one target only a purchase sets.
- **Waiting for the clock.** The planner takes the engine's flags as either value, so targets over them hold in its state from the start. Once nothing else is live, a cover run waits for them where the player stands, an hour at a time (`WaitForTheClock`), as long as the longest of those still waiting can take (`FlagModel.Horizon`): a day for the time of day, four weeks for the moon and the rain, a year for the date and the season. Months pass by camping where the ground lets the party camp, eight hours a camp (`Resting.CampNow`); a camp that passes no hours is the end of camping. It doesn't wait for the terrain or the journal's notice. Trek brings the network up to date every tick nothing fades, so the ledger sees a derived flag as soon as it holds.

**Left out:**

- **Deaths.** A member's died flag and the death scenes' done flags come of a member or the party dying, which the bot undoes as a player reloads; covering them means losing someone on purpose, after which every later target is played with a party short. The story's own deaths (Niesen's) set theirs.
- **The cheats** (3673, 3675, 3693, 3694, and the two containers only they show, 3674 and 3676): the port carries them as triggers on `cheat.entered` ([events](events.md#cheats)), but the planner types no names; an action per cheat would be one more like the help menu's.
- **The party's best stats and skills**: the port reads the party for them ([flags](flags.md#the-engines-numbers)), but the planner doesn't model them, so the flags over them, and the letters at EhudUnder G03 they gate (`0x048C` to `0x048E`, with a Loremaster of 5 or 6), aren't targets.
- **3611 and 3612**, the first spell trained and the first potion gained: the `spell.trained` and `item.gained` triggers aren't modelled, but the trainer visits and the loot set them anyway.
- **3717**, the random skill checks: nothing in 1.0's or the debug build's code writes it (every literal flag passed to `FlagNetwork.Set`, `0x8001fda8`, is another; its one read is `Dialogue.Condition`'s case 0x19, `0x8004f680`), so only a mod or a save edit sets it.
- Flags nothing sets, or whose setters never hold, are the data's.

## What the data says

The targets no play reaches are `NotTheBots.All`, each with its kind and the deciding facts in a line: the relaxation's overestimates, 1.0's own (cut content, or placed where play never reaches), and a few set aside by the user's judgement. That table is the record; `cover status` prints it for an uncovered one, and a real-data test keeps each a target from a new game, so a mod or a fix that reaches one counts it covered. Of its 42, the 6 set aside are reachable and a tree may cover them by how its jobs go, so a fresh tree from a new game leaves 36 uncovered.

The patterns behind the overestimates, which a mod's author meets as well:

- **A scene plays first.** Most are one shape: an npc's body stands or wanders inside the radius of a tangible script object on the same gate, which plays as the player comes near and shuts the gate, while talking wants the player within about 1.5 of the body (`Wanderers.Reaches`). The relaxation has no geometry, so it talks to them.
- **A radius inside another.** The Barrows' dragon flags (5509–5513) are each a cut-scene done with its tripwire not walked into, where the script object's whole radius lies inside the tripwire's, which goes off first.
- **No correlation.** 5409 and 5410 are a member left and in the party at once, true only between a rejoin's two writes (`GameState.WriteMemberFlags`).

1.0's include Gwernia castle's farewells (gated on 599, which only the coronation sets as the credits roll), StageH's cut-scenes at P17 ([map objects](map-objects.md#walking-into-objects-and-onto-triangles)), Amann's ship, which no teleporter leads into, and the second storm without Yeraza's branch, whose chain is in the table and its test (`TheSecondStormNeverFindsTheShipWithoutYerazasBranch`).

Farris's staff (565) is cut by the user's judgement, from playing 1.0: the intended way out of Shamsuk's Tower teleports the party to the forest, plays its cut-scenes, then spawns a teleporter to Shamsuk's final scene and battle, after which the party stands in the range of the tripwire that takes Farris out. With Becan in the party and not Abrecan, the flags under the tower aren't set as meant and the teleporter never spawns; the player walks to Shamsuk instead and doesn't land in Farris's tripwire, so Farris stays. Only a party that slips past every tripwire round the forest leaves with Farris and can confront him holding the Staff, which the bot hasn't found.

Shamsuk's Tower's four trap chests (2292, 3218, 3221, 3224) are set aside as the bot's limit, not the game's: Niesen (Mechanic 6) always disarms a trap of 4 while he has the Stamina, only damage spends his, and the battle pilot doesn't put him in harm's way. After his death the chests are out of reach.

The dryads' fights' own flags (3654, 3655) are covered, but only by the [artificial win](playthrough.md#battles), and are counted apart: in play they follow a death the story means to happen.

## What's left

- The distance is straight within a map set, which an interiors map set's rooms make poor: they're unconnected rooms laid out in one grid, so one interior's save can take rooms across the world. The walk from the save, through the teleporters, would weigh them truly.
- What needs whom is the relaxation's say, which can't see an order: a joining conversation that also sets flags counts its flags as needing the member, and the members-in jobs ask for more than the target needs. Who's kept out is a sufficient party, not the only one.
- Who's kept out is kept out until nothing is live, not until the targets that need it are done.
- The ledger puts what a trainer or a shop visit sets down to the step before it.
- Arturo's bridge scene (`0x0404`) and Becan's (`0x039F`) are still cut at 50,000 runs ([the planner](playthrough.md#the-planner)).
