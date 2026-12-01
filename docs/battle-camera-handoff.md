# The battle camera: handoff

Written the night of Nov 30, 2026, by the session that turned the user's four tapes on the round of Nov 29 into six rule changes and built them, for whoever takes the battle camera next. The user's next tapes come with you. [The design and plan](battle-camera-design.md) is the living doc: its section 2 has the rules, sections 5 to 12 say what's built, and section 14 has the slices. This is the account around it: where it stands, what waits on the user, what's known wrong, and how to work on it. [The battle camera, explained](battle-camera-explained.md) and [cameras.md](systems/cameras.md) describe the old camera, which is still the default.

Delete this file with the plan's last slice, and take its mention out of the roadmap.

## Where it stands

A new battle camera is built beside the old one, on behind `--battle-camera enhanced,Planner=1` and off by default. With `Planner=0` every tick is as it was.

| State (plan's section 4) | Who has the picture under `Planner=1` | Built to |
| --- | --- | --- |
| Watching: nobody has the stick, by what's drawn | `CameraDriver`, drawing the pose of a chain of takes planned from the composer's timeline, each move landing softly | Rules 3, 9, 10, 11, 12, 13, 18, 19 |
| A party member's turn opening | `CameraOpening`'s one shot, cut to, through the old camera's opening hold while the character stands | Rule 17 |
| Their turn, from the first move | `BattleFollow`: trek's camera with the battle's numbers, its yaw's goal a destination ahead of the character | Rules 2, 20, section 11 |
| Aiming at a body | `BattleAim`: one pose a target, fixed while the menu is open, panned between | Rule 5 |
| The hand, the menus, a throw's free cursor, the area reticle | the old camera (`EnhancedCamera`) | |

All of it is merged on local main, more than 180 commits ahead of origin and **not pushed**: the user hasn't asked for a push. The whole suite passes with the slow reachability check, and the game, the editor and the CLI build.

**The user's verdict on the round of Nov 29**, from four tapes (`out/recordings/2026-11-30_180223`, `_181225`, `_181708`, `_182209`, 13 notes; `_182142` was aborted after 540 ticks): "no actual serious problems with feel or functionality", with adjustments to poke at. **Nothing of this round's has been seen drawn.** Their next tapes are the first look.

## The round of Nov 30

The notes were read against their logs by two Sonnets (`out/camera-restructure/d29/notes-1130-watching.md` and `notes-1130-turn.md`), sorted by the rule each spoke to, and six changes drafted and approved as written (section 2, "What changed on Nov 30"): a sentence added to rules 2, 5, 10 and 13, and rules 19 and 20 new. Each was built as a slice by its rule. "As recorded" is the tapes' own logs; "now" is main replayed along the tapes' paths.

| Rule | What was built | As recorded | Now |
| --- | --- | --- | --- |
| 19, a watched move lands softly | Each axis of a transition lands as its lag behind the take it's going into: the closing speed rises for a third of the move, then the lag falls as a cube to nothing, running on past the arrival as a tail under the take's own move where there's time (`SoftLanding`, `CameraPath.cs`; `Float` 1, and 0 gives the old path). What a transition needs and costs is unchanged, so no plan changes | Every one of 143 moves peaked at its middle and stopped slowing on its last tick | The peak a quarter of the way in at the median, three quarters of the move spent slowing, 106 of 143 with a tail (median 17 ticks, most 121). The zoom-out of tape `181225` (from 260) peaks at half the speed and eases in over two seconds more |
| 13, a flight isn't an approach | The battle's own word for a flight is carried on the action (`DrawnAction.Flight`, `ScheduledAction.Flight`) and `CameraMoments.Arc` drops its walks | Two flights, each a moment | None. A sequence that's only a flight has the driver's slow orbit |
| 4, 7, 10, 17, who has the picture | `BattleDirector.PlayerHasStick` also asks that the drawing has caught up with the turn the rules wait on, and the timeline lists a player's turn opened again before it's drawn | A stand of 278 ticks through Rheda's own blow and her next turn opened with no cut (`180223`, 11442); one cut while watching (`182209`, 1594); the old camera with the picture for a few ticks while watching at six places | None of the three; the battle's intro is the one place left |
| 10, the view a turn left isn't a shot to keep | A plan's start remembers only moves the watching camera made (`PlannerMemoryWatched` 1): the follow camera's slide in the player's turn had priced every take aimed elsewhere at 200 | 6 strikes seen from over 3 units farther than the dry chain has them | None. The sequence the user praised (`180223` from 5391) goes to each strike, a little nearer than recorded |
| 20 and 2, the follow camera | The yaw's goal is behind the bearing to a destination a second ahead along the character's way, leaning into an arc, pulled by how straight the course has really been, in place of the eased way; the followed point held inside the range still walkable; the view coming round at up to 60° a second from a run at the lens (`EnhancedTrekCamera.Destination.cs`, the `FollowDestination…` and `FollowLens…` values; all off in trek) | Circling for 44 s, the yaw at its cap on 47% of walking ticks and 725° of travel; the aim running on 0.75 units past a stop at the range's edge | 21% and 435°; 0.06. 121 ticks over 40° a second, every one coming round from a run at the lens, none over 60. The backstab the user praised turns the view the same net 16°, at half the rate |

Under those, two things in the planner and the path: a plan's repeated sight tests are answered once and a candidate's struck targets are tested first (`PlannerSightMemo`, `PlannerRefuseFirst`, both exact: the same chain at every plan compared, first plans landing a median 20 to 26 ticks after the commit where they took 25 to 30); and a glide with too little way to reach the speed of the take it arrives into no longer stands and then takes that speed in a tick (`Glide.Fit`; found in a scripted fight at 201° a second squared, three times the limit).

Over the four tapes while watching, as recorded and now: cuts 1 and 0; reversals 4 and 2; strikes unseen 0 and 0; ticks at rest 2,137 and 1,733; strikes with the attacker under 4 of 7 at the blow or over half its wind-up unseen 7 and 7 of 121, a different seven (below).

Built and switched off: **the leftover view isn't a take to keep** (`PlannerLeftoverAim` 0; 0.5 to try, with `PlannerLeftoverYaw` 10°). Where a plan is made again, a first take still on the view the turn left would be planned again from the mover. On the tapes its plans for two to four moments landed 40 to 215 ticks late, bringing six to ten cuts while watching and taking reversals from 2 to 19. It waits on cheaper plans.

## What comes next

1. **The user's next tapes.** Read them the way this round did (below). Expect notes on what's listed under "Waiting on the user".
2. **The planner's throughput**, still, and now measured. A plan for one moment costs 50 to 125 thousand units of work and lands 20 to 30 ticks after a commit; for three moments 560 to 800 thousand, about 160 ticks, capped. A fifth is making candidates, three fifths sight, a fifth the path's search. What was learned, so it isn't learned again:
   - **Attackers are 73% of sight tests** (rule 12: one test a wind-up sample a candidate), struck targets 20%, other subjects 7%.
   - **The order of judging doesn't matter**: every candidate ever kept is judged whatever the order, so "judge what the search needs first" saves nothing exactly.
   - **A unit of path work costs about 2.6 µs against 0.8 to 0.9** for the rest (a transition priced counts one and tries up to 12 paths). Weighted honestly a plan's count goes up, not down.
   - **Exact savings are small.** The two built and on (`PlannerSightMemo`, `PlannerRefuseFirst`; `HBHT_SAVINGS_OFF` switches them off for the fights' test) take 16% to 31% off sight and 10% to 15% off a plan. One more is estimated at 25% to 35% of sight: judging an instant at a time against a lower bound.
   - **The target needs changed answers**: a three-moment plan inside 40 ticks is about 180 thousand units. That takes fewer wind-up samples, attackers judged more cheaply, or fewer candidates made (a group judges about four times what it keeps).
   - **Raising the horizon alone is still worse**: at `PlannerFirstHorizon` 2 first plans land a median 57 to 66 ticks after the commit and there are 2 cuts; at 3, 8 cuts and 11 capped plans.
   Then switch `PlannerLeftoverAim` on and measure; then the horizon.
3. **Slice 9, deleting the old camera**, only on the user's word that they prefer the new one. `SightGraded` 0, `TakeDistanceFromStruck` 0, `Float` 0, `PlannerMemoryWatched` 0 and the follow camera's three switches bring back what each replaced, kept as baselines: they go then.
4. **Slice 10**, later: the planner asking the composer to delay a result, and the original turns.

## Waiting on the user

- **How soon the follow camera forgets a circle** (`FollowDestinationForget`, 1 s). At 0 the circle is calmest (189° of travel on the circling against 435°), but a deliberate run at the lens after a pause waits about 1.2 s before the view answers. Kept at 1; it's theirs to turn.
- **A run at the lens that turns into a circle** turns the view back once (`180223`, 3134): the way round is let go past 200°, the view by then at rest, and it returns at the walk's cap. Never letting go would wheel past a half turn on a later straight run.
- **A fresh tight circle's first second** comes round at up to 60° a second, the short arc reading as a run at the lens; after it the view hardly moves.
- **The follow camera's boom cut short** against a wall or a body, which they asked be left and approaches considered. The worst on the tapes: `181708` at 6615, the boom at 1 unit and 145 ticks growing back, the character's middle past the lens's bottom edge for four of them. No note mentions it.
- **Float's amount.** `FloatTailMost` (2 s) and `FloatShare` (a tenth left at the tick due). On the zoom-out the distance carries most of it, 6.5 units still to come on arriving.
- **Openings that barely change the picture.** 8 of 117 cut by under 20° with the aim under 3 units and the distance under 3. Left as cuts.
- **How strict "most" is** (seen is 4 of 7 points), **a throw's aim** (`TargetThrown`, built and off), **the area reticle's shot** (`PlaceArea`), and **whether they prefer the new camera**, as before.
- Settled this round: rule 17's reversal of note 2350. Of an opening that cut 147° round to wolves 37 units off they wrote "a really good example of the shot we want to see".
- Not the camera's: "Did I just push Alaron?" Yes, by a quarter unit as Abrecan brushed past. It's the original's rule that bodies push apart ([wanderers](systems/wanderers.md)), party members among them, and it was left.

## Known wrong, or never checked

- **Note 6778's own case stands**: the wolf behind Abrecan at `180223`'s 6839 is still hidden through its wind-up. The first plan is for one moment, its take the leftover view pushed in, and the extension behind it is capped. The leftover fix and cheaper plans are its cure.
- **Seven strikes of 121 have the attacker hidden** where the dry chain shows it: `180223` 6839 and 10358, `181225` 1793 and 1882 (a capped, hurried replan that made 5,662 sight tests), `181708` 6434 and 6523 (seen at the blow, over half the wind-up missed, from a capped extension; new with the follow camera's change, which moved the pose at that commit), `182209` 5656.
- **Two reversals while watching** on the tapes: `181708` 6425 (a push-in one way into a push-in the other, the same capped extension) and `182209` 5647.
- **The hold after a commit** is shorter and still there: at rest while watching for 433, 310, 432 and 558 ticks by tape (559, 379, 476 and 723 as recorded).
- **The hold's stop steps.** As the player's turn ends the camera's drift is brought onto rest in a few ticks, past the watch's limits (`181708` from 3546, up to 760° a second squared; `181225` 1281; `182209` 5532, 12221, 13336), as recorded too. Rule 19's slice was to ease it and didn't.
- **Something other than the plan moves the pitch** at `182209`'s 7396 while watching: the eye's pitch changes with the plan's drawn pitch still at 8°. Not traced.
- **A change of plan's bridge** still joins at the limits; it doesn't land softly.
- **Not tested but on the tapes**: a party member acting twice running (`180223` 11442, `181708` 10068). No scripted fight stages it. The leftover fix has no test, being off.
- **The composer's `Live` spans two of the player's turns** where a character acts twice running (one `DrawnAction`). The planner's side is mended; anything under `Planner=0` that assumes a turn an action is open to the same confusion.
- **The aim**: moving the cursor between two wolves turned 175° in 53 ticks at 648° a second (`182209`, 2985 to 3050), past rule 5's two-thirds of a second by `camera plan`'s measure; whether that's two pans counted as one wasn't checked. The user called the aim's speed "about right" ten seconds later.
- **In a battle's intro** the old camera has the picture while the drawing says watching (61 ticks on `181225`).
- From before, still so: a hurried plan may spend up to `PlannerHurryMost` in a tick; a wind-up on the path between takes is judged by the frame alone; the opening's 30° cases; composer faults (an A press carrying a target past its reaction; a body a recorded tick off its forecast after a skip).

## The tapes

- **The four of Nov 30 replay to the bit only up to `0eeae09a`**, the commit that wrote the rules, as they were recorded on `3edaa12d`. Since the seam's fix the rules' own timing differs, so replay with `--same-path`: the player walks the recorded path under the camera as it is, and every battle keeps the tape's rules and schedule, on all four at main's tip.
- Each has `segment-01.d29.jsonl` beside it: the log a tick as the user saw it.
- In the gitignored `out/camera-restructure/`: `d29` the collations, their scripts (`w_*.py` watching, `t_*.py` the player's turn) and the plan reports as recorded; `d30/m12`, `m3`, `m4` and `m5` the logs and plan reports at each merge (`m5` is main as the round ended), with `cmp.py` (cuts, rests, reversals, tables and state changes over a span), `gap.py` (the driven camera against the dry chain at every strike), `drv.py` (the driver's plans and takes over a span) and `follow.py`; `d30/s1` to `s4b` each agent's scripts.
- The six of Nov 29 evening replay only up to `fc77e522`. Earlier tapes don't replay along their paths.

## The code

All in `src/HBHT.Core/Combat/` unless said. Every number is in `CameraTuning` (`Moment…`, `Take…`, `Chain…`, `Float…`, `Planner…`, `PlannerOpen…`, `PlannerAim…`, `Follow…`, `Sight…`).

| File | What |
| --- | --- |
| `BattleComposer.Timeline.cs` | What's scheduled till the player's next turn, with drawn ticks and a version; a flight marked on its action |
| `CameraMoment.cs` | Arcs and moments from the timeline; a flight makes none |
| `CameraScorer.cs` | The one scorer (`Judge`) and the one sight test (`CameraArena.Showing`, `Sees`, a plan's memo), with `Clutter` |
| `CameraTake.cs` | Takes, base poses and moves, the ticks a take is judged at, the seeded dice |
| `CameraPath.cs` | The path between two poses, an axis at a time inside `PathLimits`: `Glide`, `AimGlide`, `Between`, and the soft landing (`SoftLanding`, `PathLanding`) |
| `CameraChain.cs`, `CameraChain.Planning.cs` | The transition's cost and its early leaving, the plan's pose for a tick, the path over groups of moments, the plan pumped a budget a tick; env-gated traces (`HBHT_TRACE_CHOOSE`, `_SUM`, `_MEMORY`, `_PLANS`) |
| `CameraDriver.cs` | Draws the plan, bridges a change of it, plans, replans, extends, repairs, hurries; what a plan's start remembers (`Saw`); chooses the opening |
| `CameraOpening.cs` | The opening shot |
| `BattleFollow.cs`, `../Cameras/EnhancedTrekCamera.Destination.cs` | Trek's camera in a turn; the destination its yaw follows, the course's straightness, coming round from a run at the lens |
| `BattleAim.cs` | The aim's poses and pans |
| `BattleDirector.cs` (`Step`, `PlayerHasStick`) | The seam: who has the picture, by what's drawn |
| `Recording/CameraLog.cs` | `battle.driver` and `battle.follow` blocks whenever `Planner` is on |

Tests: `tests/HBHT.Core.Tests/Camera{Moment,Scorer,Chain}Tests.cs` (hand-made cases) and `tests/HBHT.Rom.Tests/StartEarlyTests.{Timeline,Planner,Follow,Held,Aim}.cs` over the scripted fights. `StartEarlyTests.Planner.cs` holds the driven camera's guarantees and the pinned counts, each with its reason beside it; `Held` holds the stick held still under the follow camera, a hand-made circle and a jink. The survey reads `HBHT_PLANNER_FIGHTS`, `HBHT_PLANNER_OUT`, `HBHT_PLANNER_TUNING` (`Name=value`) and `HBHT_PLANNER_PROBE`.

## Reading a tape

- **What it would do now:** `dotnet run --project src/HBHT.Cli -- camera plan <tape> --chain --battle-camera "Planner=1"` prints each sequence's moments, the driver's plans and the dry chain, a `watch` line a strike (the pose shown) beside a `chainwatch` line (the dry chain's), a line an opening and a line an aim, and totals. Add `Name=value` after `Planner=1` to try a number.
- **A log a tick:** `camera replay <tape> --same-path --log --log-as <name> --battle-camera enhanced,Planner=1` writes `segment-01.<name>.jsonl` beside the tape. Copy the tape's folder first and run on the copy.
- **The dry chain isn't the driver's plan.** It plans a whole sequence at once with no budget and no memory of the way the camera came. A fault in `watch` and not in `chainwatch` is the driver's: its start, its horizon, its cap or its bridge. `gap.py` lists them.
- **Build `src/HBHT.Cli` before a tape run after changing a tuning default.**
- Wall time by phase is skewed by running tapes side by side; measure one alone.

## Working on it with agents

The user asked for Opus agents to build and Sonnets to collate (never Fable subagents, never a fork). What held this round, beside the last handoff's account (rules before fixes; one job an agent; "stop and bring me the case"):

- **Replay and report the tapes yourself before briefing anyone.** The per-tick logs and plan reports took two commands, showed the totals were clean, and gave both Sonnets ready data.
- **Compare every merge with the dry chain.** Closing the seam's fault made the sequence the user had praised worse: the fault had been restarting its plan two ticks in, by accident, onto a better one. No agent's measures showed it; `gap.py` on the merged tree did.
- **A diagnosis-only run before a build.** The slice for the leftover shot was going to be briefed as the planner's horizon and speed. A six-minute run that printed both plans' candidates found the cause was last round's memory of the way the camera came. Ask for the trace, check a line of it, then send the same agent on.
- **An agent's guesses are leads.** The first follow-camera agent ran out with two guesses at its failing guarantee; the fresh agent given them as unverified found neither was right.
- **A fresh agent from the branch's tip** with the list left and "read only this" finished five items the first couldn't start. Agents ran out between 260 and 280 thousand tokens.
- **Pins on a merged tree.** Two slices each green alone moved a third count together; `Float=0` on the merged tree named the cause. Where two slices move the same pin for different reasons, the comment says both.
- **An isolated worktree can't write into the main checkout.** Agents keep their scripts in their worktree's `out/`; copy them out before the worktree goes.
- **Worktrees** as before: the brief's first step is `git merge --ff-only <the tip to start from>`; `HBHT_ROMS` set to the checkout's `roms`; tapes copied in before `--log`; never junctions. The agent commits on its branch and doesn't merge.

About fifty merged worktrees are left under `.claude/worktrees/` with their `worktree-agent-…` branches; none holds a junction. The app's worktree clean-up can take them.

## From the old camera's restructure, still of use

- **Its lesson**, which the new camera was built by: a bridge between two mechanisms, a carried value or a flag, is another patch. The clean wins were a mechanism removed, or information used that was already there.
- **Tools** in `out/camera-restructure/`: `d12/inventory.md` (the old camera's mechanisms, for slice 9's deleting), `d23/notes-190122.md`, `d24` (the round of Nov 29's collation).
- **The old camera's tests** (`StartEarlyTests.Watching.cs`, `.Churn.cs`, `.Walked.cs` and the rest) hold it under `Planner=0` and divide in two for slice 9: what the player sees, which any camera must pass, and its insides, which go (the plan's section 13).
