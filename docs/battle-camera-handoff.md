# The battle camera: handoff

Written the night of Nov 29, 2026, by the session that turned the user's first full run-through of the new camera into rule changes and built them, for whoever takes the battle camera next. The user's next tapes come with you. [The design and plan](battle-camera-design.md) is the living doc: its section 2 has the rules, sections 5 to 12 say what's built, and section 14 has the slices. This is the account around it: where it stands, what waits on the user, what's known wrong, and how to work on it. [The battle camera, explained](battle-camera-explained.md) and [cameras.md](systems/cameras.md) describe the old camera, which is still the default.

Delete this file with the plan's last slice, and take its mention out of the roadmap.

## Where it stands

A new battle camera is built beside the old one, on behind `--battle-camera enhanced,Planner=1` and off by default. With `Planner=0` every tick is as it was.

| State (plan's section 4) | Who has the picture under `Planner=1` | Built to |
| --- | --- | --- |
| Watching: nobody has the stick | `CameraDriver`, drawing the pose of a chain of takes planned from the composer's timeline | Rules 3, 9, 11, 12, 18 |
| A party member's turn opening | `CameraOpening`'s one shot, cut to, through the old camera's opening hold while the character stands | Rule 17 |
| Their turn, from the first move | `BattleFollow`: trek's camera with the battle's numbers and two leans | Section 11 |
| Aiming at a body | `BattleAim`: one pose a target, fixed while the menu is open, panned between | Rule 5 |
| The hand, the menus, a throw's free cursor, the area reticle | the old camera (`EnhancedCamera`) | |

All of it is merged on local main, more than 160 commits ahead of origin and **not pushed**: the user hasn't asked for a push. The whole suite passes with the slow reachability check, and the game, the editor and the CLI build.

**Nothing of this round has been seen drawn.** The user recorded six tapes (`out/recordings/2026-11-29_173347`, `_174659`, `_175307`, `_180323`, `_180651`, `_181521`, 40 notes) on the camera as the last handoff left it, approved seven changes to their rules, and went to bed while the changes were built. Their next tapes are the first look at any of it.

## The round of Nov 29

The user asked that their notes not be patched one by one: "sit down and think about what each of these rules means coherently", change the rules of the plan's section 2, and brief agents from the rules. So a Sonnet read every note against its tape's log (`out/camera-restructure/d24/notes-1129b.md`, with a table of every opening, aim, strike and arrival), the notes were sorted by what they said of a rule, seven changes were drafted and the user approved them as written (section 2, "What changed on Nov 29"), and each was built as a slice by its rule. The measures are over the six tapes, from the pose shown.

| Rule | What was built | Before | After |
| --- | --- | --- | --- |
| 17, the opening | One constructed shot: 8 back, 12° up, looking 12° off the nearest living enemy's bearing over the character's shoulder, inside a band of 30°; seeing the character outranks the band; every turn cuts to it, a battle's first included (`CameraOpening`) | Of 148 openings, 34 looked more than 90° from the nearest enemy and 94 more than 30°; the eye 6 to 24.6 from the character; 18 kept the watching camera's picture | None past 30°; the eye 8.0 at all but one; 1 kept |
| 5, the aim's speed | A pan in the menu takes a time that grows gently with its turn and never passes 40 ticks, peaking a quarter of the way in (`BattleAim.PanTicks`) | The longest 94 ticks; 19 of 119 over 40 | The longest 32 |
| 3, plain to see | The one sight test grades how much of a body shows, from seven points over its outline, other bodies hiding as upright shapes; seen is 4 of 7, and the hidden share is charged (`CameraArena.Showing`, `TakeStruckHidden` 60) | 9 strikes with the struck under 4 of 7, which the old test passed; the one aiming under it at 3 aims | None; none |
| 18, clutter | A bystander costs by its share of the picture (`Clutter`): about 2° at 9 units, 19° for a third of the frame | A flat 2° | |
| 12, the attacker | A strike's attacker unseen costs 200°, judged at the blow and through its wind-up, from where the chain really is at those ticks (`TakeAttackerUnseen`, `TakeWindUp`, `LateWindUp`) | Hidden at the blow at 11 of 189 by the collation's rougher test | 3 of 175 (the dry chain 1) |
| 11, near | Distance priced from the eye to the strike's pair, whatever the pose aims at (`TakeDistance` 30) | 28 strikes seen from past 12 units, 12 from 16 or more | 17, and 6 |
| 9, arrives once | The pose drawn is the plan's, placed, not chased by a capped mover; the path between takes is made per axis inside the watch's limits and monotone (`CameraPath`); one bridge for a change of plan; arriving against a move costs 200° (`ChainAgainstInto`), and a plan's start carries the way the camera last moved | The aim past its take's and back on 20 arrivals, the yaw on 3 | None |

Under those, the driver's planning was mended: a plan begun before the timeline was complete never learned of moments past it (15 strikes over the six tapes had no take planned for them; now none), a plan that finds no path is never put in place, and the planner hands back inside a step (the most work in an ordinary tick went from 121,664 to about 5,100).

Over the five scripted fights (wolves, bandits, rats, wolves split, bandits split), `StartEarlyTests.Planner.cs` pins cuts while watching 1, 1, 0, 0, 0 (1, 2, 0, 0, 0 before the round), reversals 1, 0, 0, 2, 2 (8 in all before), and ticks over the ordinary budget 0, 7, 0, 0, 5 (4 before), every one a hurried plan's.

Two notes weren't the camera's, and both are fixed: Modern movement lost whole ticks of a run on some ground, a move tilted into the face stood on being stopped by that face ([movement](systems/movement.md), `ModernMotion.CastAlong`), and a leave's fade was cut short when a party member walked into the body (`BattleComposer.Resolve` never brings on a body drawn freed).

## What comes next

1. **The user's next tapes.** Read them the way this round did (below). Expect notes on what's listed under "Known wrong".
2. **The planner's throughput**, which is what I'd build first. Every slice of the round made a plan dearer (a sight test counts 2, a strike is judged at three ticks, transitions are paths), and the budget a tick didn't move. A sequence's first plan now rides a median 23 to 32 ticks after the commit by the tape, 66 at the worst (15 before the round), the camera holding the aim's pose meanwhile. The driver plans one moment first (`PlannerFirstHorizon` 1), so where two strikes are too close to travel between it can't choose the wider take that holds both, and cuts: 6 cuts while watching over the six tapes, where the dry chain, planning the whole sequence at once, makes 2. Raising the horizon alone is worse (at 2 and 3 the longest hold goes from 49 ticks to 141 and 183, and the cuts are 5 and 11: `out/camera-restructure/d28`). Known levers: `CameraScorer.Judge` allocates a dictionary, a set and lists a call; a group has 900 to 5,000 candidates; the frame's test could rule out more before sight is asked.
3. **Slice 9, deleting the old camera**, only on the user's word that they prefer the new one. `SightGraded` 0 and `TakeDistanceFromStruck` 0 bring back the old sight test and distance, kept through the round as baselines: they go then, and `ATakeReachedLateIsNotLeftBeforeItsReached`, which runs under the old test, is rewritten.
4. **Slice 10**, later: the planner asking the composer to delay a result (the user's second answer for two results too close in time, after the wider shot and before the cut), and the original turns.

## Waiting on the user

- **The follow camera getting ahead of the character, and its boom cut short.** Theirs (tape 173347's notes 6884 and 8258): "I can too easily get ahead of the camera, and when the camera is forced into a new position because its boom is cut short by something occluding it, the effect isn't super great", and "leave it be for now and consider some approaches". Circling, the yaw sits at its 34° a second cap and the aim trails the character by a median 1.1 units (0.05 in the stretch they called smooth, tape 175307's 12630 to 12970); against a wall the boom pulls in at 7 to 12 units a second and comes back at 2.5, and twice sat 1 unit from the character for over 100 ticks with her out of frame. Nothing was changed. Bring them approaches before building. The opening now starts the follow camera 8 back, where it was 6 to 14, which changes how soon a run reaches the frame's edge.
- **Rule 17's reversal of an older answer.** The opening now cuts far round to face a far enemy, which undoes the fix for their note 2350 of tape `190122` ("the camera is just over here now"). They approved it knowingly; listen for it.
- **Openings that barely change the picture.** 5 of 148 cut by under 20° with the aim moving under 3 units and the distance under 3. They were left as cuts, since a glide with nobody moving reads as watching. If they read as a glitch, the cure is a cut that lands at least 30° round when the camera is already near.
- **How strict "most" is.** Seen is 4 of 7 points. Abrecan behind Alaron, their own example, was exactly 4 of 7; the charge for the hidden share is what moved that aim.
- **A throw's aim** (`TargetThrown`, built and off, `PlannerAimThrown` 0) and **the area reticle's shot** (`PlaceArea`, the old 55° one). Ask before either changes.
- **Whether they prefer the new camera**, which is slice 9's word.

## Known wrong, or never checked

- **The driver cuts while watching about once a fight.** On the six tapes at session ticks 8797 (173347), 7500 and 10162 (175307), 100 (180323), 3649 and 9516 (181521). The dry chain cuts at two of those sequences (175307's from 7570, 181521's from 3679, a shot at Brenna from 18 units with no time before it); the other four are the driver's one-moment first plan. 9516 is a cut 4 ticks before the strike, the plan made late.
- **The hold after a commit** is half a second at the median and up to a second, at rest. Rule 10 allows it; the user once called a still camera while watching "super weird".
- **Five reversals stand in the fights**, each named beside its pin: two priced against and still the cheapest, one a turn back against the aim's pan as it's ridden (priced only as leaving a take, 20°), one an arrival into a truck after a 50° turn, one a replan's arrival.
- **A hurried plan may spend up to `PlannerHurryMost` (25,000) work in a tick**, 40 to 50 ms in a Debug build, which the user plays: 12 such ticks over the five fights.
- **A wind-up on the path between takes is judged by the frame alone**, so an attacker hidden by a body mid-path costs nothing; with the sight test there a step passed its bound.
- **The wide shot the user liked** (tape 180323's three strikes) is still one take, now at 20° of pitch where it was 12°.
- **The opening**: 35 of 148 still look 30° off, most with the nearest enemy within 2.6 units, where the character's own body hides it nearer the line; at 21 nothing in the band clears it and it stays hidden at 12°. In one scripted fight a party member 1.35 units behind the character forces the look 40° off.
- **The aim**: a long turn now peaks near 350° a second, unseen by anyone. One target sat under 4 of 7 through a 483-tick menu (tape 173347's 4246), the wolf having moved since its pose was chosen: poses are fixed while a menu is open, by rule 5. Ranged attacks, throws and spells on one body still have no scripted fight.
- **The fade**: a creature walked into while still running away is brought on past its leave, and fades in full where it was last drawn, not along its run.
- **`ThinningKeepsTheAnswerOnHandMadeMoments`** allows the thinned chain 20° over the unthinned, where it allowed 2°: with small turns priced, a candidate the thinning drops is 5.8° cheaper there.
- **Composer faults found earlier, not fixed** (plan's sections 5 and 17): an A press can carry a target past its reaction before its attacker's action strikes; after a skip a body can be drawn one recorded tick off its forecast.

## The tapes

- **The six of Nov 29 evening replay along their recorded paths only up to commit `fc77e522`**, the last before the walk's and the leave's fixes. With the walk's fix the player's path parts from three of them within a hundred ticks and every battle parts from its schedule (from session 146 to 1892). To measure a camera change against them, work in a worktree with those two merges reverted and not committed (`77883ebb`, `61ebb4c7`); otherwise they're a record, and the user's next tapes are the measure.
- A tape's own `segment-01.log.jsonl` is what the user saw, a line every 6 session ticks. The six also have a log a tick beside them (`segment-01.d24.jsonl`), which agreed with the tape's own at every shared tick, on the camera as it was before the round.
- In the gitignored `out/camera-restructure/`: `d24` the collation and its scripts (`arrivals.py`, `overshoot.py`, `openings.py`), `d24b` the two bugs' probes, `d25` and `d27` `camera plan`'s output mid-round with `stats.py` (sums the strike lines), `d28/h1` the same at `fc77e522`, with `cuts.py` and the horizon's trial in `h2` and `h3`.
- Earlier tapes: `2026-11-28_190122` (the old camera's, ten notes) and `2026-11-29_110041` (slice 5 alone). Neither replays along its path now.

## The code

All in `src/HBHT.Core/Combat/` unless said. Every number is in `CameraTuning` (`Moment…`, `Take…`, `Chain…`, `Planner…`, `PlannerOpen…`, `PlannerAim…`, `Follow…`, `Sight…`).

| File | What |
| --- | --- |
| `BattleComposer.Timeline.cs` | What's scheduled till the player's next turn, with drawn ticks and a version (`Timeline()`, `BodyAt`) |
| `CameraMoment.cs` | Arcs and moments from the timeline |
| `CameraScorer.cs` | The one scorer (`Judge`: refusals, and costs by named term in degrees of turn) and the one sight test (`CameraArena.Showing`, `Sees`), with `Clutter` |
| `CameraTake.cs` | Takes, base poses and moves, the ticks a take is judged at (`Instants`), the seeded dice |
| `CameraPath.cs` | The path between two poses, an axis at a time inside `PathLimits`: `Glide`, `AimGlide`, `Between` |
| `CameraChain.cs`, `CameraChain.Planning.cs` | The transition's cost (`Transition`, `LateWindUp`, `ChainStart`), the plan's pose for a tick (`At`, `Path`), the path over groups of moments, the plan pumped a budget a tick and handing back inside a step |
| `CameraDriver.cs` | Draws the plan (`Draw`), bridges a change of it (`Bridge`, `BridgeKind`), plans, replans, extends, repairs, hurries; chooses the opening (`Opening`) |
| `CameraOpening.cs` | The opening shot (`Choose`), and whether the picture already is it (`Keeps`) |
| `BattleFollow.cs` | Trek's camera in a turn, the pack's and the walkers' leans |
| `BattleAim.cs` | The aim's poses and pans (`PanTicks`); a commit rides a pan in flight (`Lead`) |
| `BattleDirector.cs` (`Step`) | The seam: `PlayerHasStick`, then the aim, the follow camera and the driver in turn, else the old camera |
| `Recording/CameraLog.cs` | `battle.driver` and `battle.follow` blocks whenever `Planner` is on |

Tests: `tests/HBHT.Core.Tests/Camera{Moment,Scorer,Chain}Tests.cs` (hand-made cases) and `tests/HBHT.Rom.Tests/StartEarlyTests.{Timeline,Planner,Follow,Aim}.cs` over the scripted fights. `StartEarlyTests.Planner.cs` holds the guarantees: the pose drawn is the plan's on every tick without a bridge, every bridge fits the limits, turns no axis back and shows no strike worse than its plan, every arrival within 1° and a quarter unit, no strike without a take, no empty plan, a tick within its budget and a step; and the pinned counts, each with its reason beside it. Its survey reads `HBHT_PLANNER_FIGHTS` (narrow the fights), `HBHT_PLANNER_OUT` (write its notes), `HBHT_PLANNER_TUNING` (`Name=value`) and `HBHT_PLANNER_PROBE` (`name:tick`).

## Reading a tape

- **What it would do now:** `dotnet run --project src/HBHT.Cli -- camera plan <tape> --chain --battle-camera "Planner=1"` prints each sequence's moments and dry chain, and for each strike a `watch` line (the pose shown: the eye's distance from the struck, how much of it shows, the attacker, the share of its wind-up unseen) and a `chainwatch` line (the same from the dry chain); a line an opening (the cut, the angle off the nearest enemy, the side, the costs) and a line an aim (the turn, its ticks and peak rate, both bodies' showing); and totals (largest turn between strikes, whole yaw, cuts, strikes unseen, ticks at rest, first plans' lateness, the most work in a tick). Add `Name=value` after `Planner=1` to try a weight. `--chain-json <file>` writes poses for a picture from above.
- **A log a tick:** `camera replay <tape> --same-path --log --log-as <name> --battle-camera enhanced,Planner=1` writes `segment-01.<name>.jsonl` beside the tape.
- **The dry chain isn't the driver's plan.** The dry chain plans a whole sequence at once with no budget; the driver plans a moment, then the rest behind it, in work counted a tick. A fault that's in `watch` and not in `chainwatch` is the driver's planning or its bridge, not the scorer's.
- **Build `src/HBHT.Cli` before a tape run after changing a tuning default.** `dotnet run --no-build` after a test run uses a stale core.
- A tape keeps the camera's tuning as JSON, and names it no longer knows are ignored. Keep tuning values to numbers and arrays: a tuple didn't round-trip.

## Working on it with agents

The user asked for Opus agents to build and a Sonnet to collate (never Fable subagents, never a fork). What held this round:

- **Rules before fixes.** Sort the notes by the rule each speaks to, draft the rule's change in the user's voice with the notes and the measured fault behind it, and get their word before any code. Then one slice a rule, briefed with the rule's text, the notes' words, the fault as measured with its ticks, what to build as a term's definition or a mechanism's, what's not the slice's, the measures with their present numbers, and when to stop and bring the case. No slice named a note as a case to fix.
- **Read each merged slice on a tape yourself.** Two faults of the round were found that way and by no agent: the opening sitting at its band's edge at 22 of 24 openings, and the chain cutting a tick before a strike because a take was charged for a wind-up the camera wasn't there for. An agent reports its measures; the totals it wasn't asked about are where the next fault shows.
- **Check a collation's cause before building on it.** The Sonnet put strikes seen from afar down to the mover lagging its plan; one plan printout showed the pose aimed 12 units from the struck and paying nothing for it, which was the scorer's distance term.
- **An agent's context is the budget.** Opus agents ran out between 250 and 420 thousand tokens, twice mid-slice. What kept that cheap: "hand back at half your context with everything committed, saying exactly what's done"; a fresh agent briefed with "read only this" and the list left, starting from the branch's tip; and one job an agent.
- **The pinned counts move with everything.** Every slice changes the pose at some commit, and with it the fights' cuts, reversals and budget ticks. Run slices that share pins one after another, or have the second merge main and pin from its own run on the merged tree, a reason beside each count found by switching one change off. A count pinned from one parent's run on a merged tree is wrong.
- **Worktrees.** `isolation: "worktree"` gives one cut from origin/main, far behind: the brief's first step is `git merge --ff-only <the tip to start from>`. Set `HBHT_ROMS` to the checkout's `roms`; read tapes by absolute path and copy a tape's folder into the worktree's `out/` before `--log`; never make junctions. The agent commits on its branch and doesn't merge; fast-forward main to it when its suite is green on main's tip, build the three projects, and replay a tape.
- **"Stop and bring me the case"** where a fix would change what the player sees in a way the rules don't settle. This round's: seeing the character outranks the opening's band; a cut that barely changes the picture stays a cut; a bridge is judged by what it shows, not its length.
- **Don't run the suite in a checkout an agent is running in.**

About forty merged worktrees are left under `.claude/worktrees/` with their `worktree-agent-…` branches; none holds a junction. The app's worktree clean-up can take them.

## From the old camera's restructure, still of use

- **Its lesson**, which the new camera was built by: a bridge between two mechanisms, a carried value or a flag, is another patch. The clean wins were a mechanism removed, or information used that was already there.
- **Tools** in `out/camera-restructure/`: `d12/inventory.md` (the old camera's mechanisms, for slice 9's deleting), `d23/notes-190122.md` (tape 190122's notes read against its log).
- **The old camera's tests** (`StartEarlyTests.Watching.cs`, `.Churn.cs`, `.Walked.cs` and the rest) hold it under `Planner=0` and divide in two for slice 9: what the player sees, which any camera must pass, and its insides, which go (the plan's section 13).
