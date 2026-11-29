# The battle camera's restructure: handoff

Written Nov 28, 2026, at commit `06ab2e01`, for whoever takes the battle camera next. It says where the restructure stands, what worked, what was tried and set aside, and how to work on it without repeating the session's mistakes. The design itself is in [cameras.md](systems/cameras.md#the-battle-cameras-restructure-one-subject-one-shot-one-mover) ("The battle camera's restructure: one subject, one shot, one mover"), with the nine steps and their status. Read that section first; this document is the account around it.

[The battle camera, explained](battle-camera-explained.md) describes what the camera does today, mode by mode, for a reader who hasn't seen the code: read it for the picture before the detail here. Its section 11 is the user's ranked rules for the camera, which every change is judged against before any tape, and section 12 their design for what replaces the present shot making (scored candidates chained through a scene, a follow point on a leash, targeting as a menu). The camera's own shots (B) aren't the backbone and aren't to be protected.

Delete this file once the restructure is finished or abandoned, and take its line out of the roadmap.

## Why the restructure

The user played five fights under Combat Turns: Start Early on Nov 28 (`out/recordings/2026-11-28_092200`, `_092559`, `_093216`, `_093523`, `_093806`) and said:

> We're firmly in "very playable but kind of weird" territory... I'm hoping by doing five in a row here that you can start to pick up some patterns that we can apply to the camera system as a whole. What I'm a little worried about at this point is just piling patch upon patch and then having the patches conflict with each other in unpredictable ways.

Two pieces of research answered that.

**The code** (an inventory at the commit before the work, `89c0876f`): 36 mechanisms could write the camera's goal (14 in `EnhancedCamera`, 22 in `BattleDirector`), plus 6 that altered the motion. The goal was formed in four passes a tick: the camera, the director through the `Reframe` delegate, the camera again, then the director's cut. About 70 special cases cited one of the user's notes or a fight's tick, 31 of them a condition bolted onto another rule. 209 tuning values. Whether to cut was decided in five or more places, "is the player watching" had four or more tests, and "does this shot see these bodies" eleven or more.

**The tapes** (51,529 battle ticks): the view almost never reverses. A turn of 2° there and back within 90 ticks happened zero times. What the user notices is the *goal* being swapped under the view:

- a shot found again from scratch though nothing moved: 76 times for stops' shots, 70 of them with every body within a unit of where it stood;
- a goal adopted for a few ticks before the one already known to replace it;
- a swing, a cut, and the shot found again a tick later: in 11 of the 20 busiest two-second stretches.

Every mechanism proposes a whole shot of its own, so a change of who is asking becomes a change of shot, and the fixes of earlier rounds were rules for particular pairs of askers.

## The principles

They're stated in full in cameras.md. In short:

1. A shot belongs to the camera, not to the mechanism that asked. Mechanisms say what must be seen (a subject).
2. The shot the camera is on stays while it serves. One test of "serves".
3. The battle runs ahead, so the camera gathers what's coming and goes once to where it will end.
4. When a move is needed, the least one that serves.
5. One mover: a move's length from its size, a path that respects the ground, nothing adding speed beside it, the drift continuous.
6. Entering a mode shows a move of its own (added for the melee aim: the kept shot "serves", so without this nothing moves).
7. The drift is not part of the incumbent (a kept shot still moves).

The user's own rules stand over all of them: a still camera means "I have the stick"; cinematic motion means "I'm watching", so never still while watching; a hard cut means "a party member is now mine"; the stick is always camera-relative; every result is on the screen and seen as it strikes.

## What landed

Sixteen commits, `89c0876f..06ab2e01`, none pushed. The fast suite passes (3,298 passed, 16 skipped) and the game and editor build.

| Commit | What |
| --- | --- |
| `f87512f8` | A spell's lasting scene is hidden till a drawn frame has it (the user's note 3206, a shell standing in the floor). Runtime only; not seen drawn. |
| `55cbbf3c` | Two of the original's bugs fixed, the user's choice: a battle body keeps a one-shot request that loses the tie with its state's end (`ActorStateMachine.KeepsLostRequests`; notes 7411, 7664), and a cast that wasn't cast gives a same-side target no helped reaction (note 5563). |
| `1fc5d197` | Step 0, the yardstick: the watch's tests count churn. |
| `39669974` | Step 1, the mover: one budget for what carries the goal (note 12802's overshoot); a pan's length from its turn, peak 250°/s; the ground under the eye found by a thin ray with a ring round it (note 8893's one-tick snap). The plan written into cameras.md. |
| `9a5c8901`, `43492b4a` | Step 2, the melee aim: one rule, the least move that serves over both ways round and a rise, at least 10° or a lean that reads (notes 992, 4769). |
| `a31cfcbf` | Step 3: `ViewMode` and `ShotJudge`. No behaviour change, checked tick for tick. |
| `9d5659b5` | The Start Early tests' fights are deterministic (`BattleComposer.SearchChecks`). |
| `0390bec9` | A tape keeps the look each tick's stick was read against, so a battle recorded from here on replays on its path under any camera (`Battle.SteerBy`). |
| `af14c4bc`, `e94a3172` | The yardstick redefined: a goal step is unneeded when the goal before it keeps the subject after it (`GoalSteps`). |
| `f8d73289` | Step 4, cut down: the drift re-based, never restarted; a result's stop asks first whether the shot the camera is on already serves (`KeptFirst`). The churn's gate becomes sums over the five fights. |
| `c7eacdbf` | Step 5: a stop's subject gathered over its lifetime from what's already scheduled (`Whole`, `StopLifeMost`). Fixes note 3467 on the tape itself. |
| `e806d2e6` | A watched walk's framing chosen once and kept (`Lower`, `_lowered`; note 2139). |
| `97082b23`, `06ab2e01` | The director doesn't set off toward a changed shot of the camera's own when a stop is already known to come (`HoldOff`; note 8893), and a goal held off still drifts. |

### The user's notes of Nov 28

| Tape, tick | The note | Now |
| --- | --- | --- |
| 092200 3467 | "why did we reset the position and start rotating again" | Fixed, on the tape itself: no cut, nothing found again; one turn to a shot that doesn't change. |
| 092559 992 | melee selection: "hard to tell if something actually happened" | Fixed: every entry moves. |
| 092559 4769 | the whip entering melee "too severe" | Fixed: peak 250°/s at most, from 1,004. |
| 092559 2139 | "zooming in and out a bit" | Fixed on a closely similar fight: the distance comes down once. |
| 093806 12802 | "huge overshoot on the fleeing wolf" | Fixed; proved by a unit test, not the tape. |
| 093806 8893 | the reserve wolf, the pan to Alaron, the bump over the ground | Mostly: no cut to the far wolf and no flight back, the snap gone. The high shot between far subjects the user described isn't built. |
| 093216 9581 | "little shift of the camera left/right" | The drift no longer restarts or reverses. Not read again on the tape. |
| 092200 1417 | "a little wiggle at the end of the cast" | Little changed. |
| 092200 3176 | "a little jilt to the left as the wolf attacks Alaron" | Unchanged. Ambiguous which of two moves the user meant. |
| 092559 2848 | "peculiar camera movement while Abrecan received his Strength buff" | Unverified: the replay no longer reaches the situation. |
| 093806 812 | "trying to decide who to frame as Brenna approached" | Not started. Control's shot: the walked turn's side steps (`SideClears` rising every tick). Step 8. |
| 092200 7411, 092559 7664 | Brenna's attack animation skipped | Fixed. |
| 092559 5563 | Rheda reacts to a failed Air Shield | Fixed. |
| 093523 3206 | a spell effect in the floor | Fixed in code; needs the user's eye. |
| 092200 7866, 8010; 092559 3672 | marked good | A real change of subject taking a decisive swing and arriving at rest; a hard cut to a party member's turn on a still shoulder shot. Keep both. On the replay 7866's surroundings now show a cut and a 29° turn where there was a 7° drift; that part of the tape has parted from its recording and nobody traced it. |

Also found and not fixed: twice a player's turn opening early carried an enemy's whole action (attack, hit, the target's dodge) over in one drawn frame (092200 session tick 5708; 093523 tick 3441). It's the composer's, not the camera's.

## The honest state of the structure

**The code is larger, not smaller.** `BattleDirector.cs` went from 1,687 lines to 1,944 and the tuning values from 209 to 218. The new questions (the keep-first, the lifetime subject, the hold-off) sit *in front of* the old mechanisms; `KeptInPlace`, the joining path, the hold, brace, pin, own and headed keeps, `Lower`, the walkers' draw-back and the 25 or so places a shot is made are all still there behind them. That is a strangler: it only answers the user's worry once what's behind is deleted. Until then it's more rules.

**The numbers moved modestly.** Unneeded goal steps while watching: 63 to 57 through the five scripted fights and 146 to 128 on the tapes as of step 4 (not counted again after step 5). Drift restarts 56 to 0. The collapse the plan hoped for hasn't happened.

**The newest rule is guarded.** `HoldOff` has five exceptions and three tuning values, two of the exceptions added after measuring, and it fires in none of the scripted fights. Its proof is one tape.

**Stillness on the tapes is newly measured and unexplained.** Each of the five tapes has one stretch of 1 to 2 seconds where the camera is still while the player watches (092200 at 280, 092559 at 253, 093216 at 1755, 093523 at 3727, 093806 at 206). The quiet's shot is one known cause: its drift waits on an AI's walk rail it isn't showing. Fixing that at the drift pushed walkers out of the frame, so it waits for the step that removes the quiet's own shot.

## What was tried and set aside

Each is saved as a patch in `out/camera-restructure/` (gitignored; copied from the session's scratch folder, same folder names).

| Attempt | What it showed | Patch |
| --- | --- | --- |
| A five-rung ladder replacing `KeptInPlace`: keep exactly; pan the aim; a least unblocking move; a braking candidate; find afresh. | The whole gain was rung 1, keeping the incumbent exactly. Rungs 3 to 5 produced the regressions: more goals abandoned, more excess over the least move, more cuts while watching. Removing `KeptInPlace` alone broke 11 bounds, because other mechanisms lean on its side effects. What separates keeping from finding is **sight** (a body in the way) and **reach**, never how centred the subject is: keep middles from 0.5 to 0.8 gave identical results. | `d15/ladder-wip.patch`, `d16/s7.patch` |
| The keep-first with no distance guard, or with a pull-back to `StopLeast` at the same yaw and aim. | Unguarded it reaches 97 unneeded steps on the tapes (128 guarded), since the commonest case is the player's action ending on the shoulder's shot at 6. But a result kept close leaves the walkers' stop after it starting short, a blocked drift stands still on the kept shot, and a pulled shot closes in at a hand-over. Right in principle; it wants the walk as one subject first. | `d18/pullback.patch` |
| Carrying a walkers' stop's distance into the walk's shot that follows, by a flag. Five variants. | It trades distance reversals for unneeded steps. Three of the seven reversals blamed on the hand-over are the walkers' stop shrinking while it runs. | `d21/part2-carry.diff` |
| Beginning a walkers' stop before the walk begins. | Not possible today: nothing tells the director a walk is scheduled. `FindWalkers` counts a body only once it's drawn moving; `BattleComposer.Coming` lists beats, not episodes. It needs a composer query over scheduled walk episodes (body, drawn start tick, where it sets off and ends). | none |
| Holding the tapes of Nov 28 to their recorded places by steering toward the logged places. | The battle's rules part at the bit from the first walk: an AI walking toward a party member a thousandth off arrives a frame later, and the schedule follows. The older tapes can't be held. | reverted |

The lesson under all four: **bridging two mechanisms with a carried value or a flag is another patch.** The clean wins came where a principle was applied at a seam where the information was simply not being used (the lifetime subject: every bound and sum untouched), or where a mechanism was removed (the mover's second budget). The walkers' lag, the hand-over reversals and the pull-back all want the same thing: **a watched walk as one subject with one shot from the moment it's scheduled until it ends**, which removes `Lower`, the pan with the walker, the walkers' draw-back and the camera's own walk shot while watching, instead of smoothing the joins between them.

## What's left

In the order I'd take it. The steps' "replaces" lists are in cameras.md.

1. **A new tape from the user, first.** A fight recorded on this build keeps its path under every later camera, so each remaining step can be read on the user's own moments. The scripted fights don't reach several of the cases the tapes did (far reserves, hilly ground, a quiet ending into a cut, the hold-off).
2. **Step 6, cuts decided in one place.** It can be done as step 3 was: no behaviour change, checked tick for tick, then the merges. Cuts while watching are the user's "small lie"; the remaining ones are a hit about to land on a target hidden behind its attacker.
3. **Step 7, the solver, beginning with the watched walk as one subject.** This is where things get deleted. It needs the composer query for scheduled walks. Then the stops' finders (`FindStop`, `KeptInPlace`, the joining path) behind the keep-first, then the pull-back, then the bridge shot for two far subjects (the user's own proposal: high, between and to the side, clearing the terrain, then turning and pulling down).
4. **Step 8, control's shots.** As much churn as watching (54 unneeded steps against 57 in the fights) and the largest excess over the least move (the over-the-shoulder shots: 1,460° summed in the bandits' split fight). Includes note 812's side steps, which want hysteresis on what clears the target.
5. **Step 9, the path over the ground.** The arena's collision has real gaps and steep slivers at fixed places, so treat the ground as sampled and smoothed. Needs a scripted fight on hilly ground with a far reserve; none exists.
6. Small and loose: the stillness stretches on the tapes; 7866's surroundings; the mover lands about a third of a unit past a goal 25 away (0.82 from 56) at these caps; the early-turn carry-over in the composer.

Carried from earlier rounds and still the user's to decide: whether to revert the reserves pan ("probably fine for those to be seen at a distance"), and party members occluding each other.

## How to work on it

**The yardstick.** `tests/HBHT.Rom.Tests/StartEarlyTests.Churn.cs` (`ChurnMeasure`, `ChurnBaseline`, `AssertChurnSums`) and `GoalSteps.cs`. A goal step is unneeded when the goal before it keeps the subject after it; a needed step is sized against the least move that would have served. Also counted: goals abandoned, drift restarts and reversals, source changes, joins found afresh, a cut followed by the stop's shot stepping, a quiet's end followed by a cut, the goal's distance reversing in a watched walk, the eye lifted by the ground, the aim past the mover's speed, a run past a still goal. The churn counts are gated on their **sum over the five fights**, with a guard on each fight against a gross rise: they're small counts that any change moves by one or two either way, and holding each fight at its exact value reported ten failures for a plain improvement. What the user sees directly stays hard per fight: cuts while watching, stillness, walkers inside, featured and seen as struck, held, jolts.

**The scripted fights are deterministic.** The player steers by the world (`Steering`) and the composer's search is counted in work (`SearchChecks` 40). A number that moves is the camera's doing, and a refactor can be checked tick for tick against a trace taken before it.

**The asserts stop at the first failing fight.** To see every fight, soften them temporarily. One attempt reported 5 failures where there were 19.

**The tapes.** `hbht camera replay <recording> --same-path --log`. Tapes recorded since `0390bec9` keep their path under any camera. The five of Nov 28 don't: they stay on their recorded places only till session ticks 4818, 1086, 2280, 2976 and 4410, and are "the same fight on other ticks" after. Tape 092200 is the useful one: notes 1417, 3176 and 3467 fall before its parting. Drawn tick is about the session tick less 228.

**The tools**, in `out/camera-restructure/` (they compile against the repo's test and core projects; a copy of the tree needs `HBHT_ROMS` set to the checkout's `roms` to run the real-data tests):

| Where | What |
| --- | --- |
| `d10/digest.md` | What the camera did on the five tapes, per note and counted over every tick. |
| `d12/inventory.md` | The map of the camera's mechanisms, state, special cases, thresholds and seams at `89c0876f`. Partly superseded by steps 1 to 5. |
| `d17/` | Three variants measured side by side: every bound per fight (`table1.md`), goal steps classified by transition (`c3_fights.md`, `c3_tapes.md`), turn openings. `sweep.sh`, `parse.py`, `table1.py`, `c3*.py`. |
| `d18/` | The foresight measurements (`fore.py`): when each beat became known against when its stop began. |
| `d20/tapes`, `d22/tapes` | A light harness that prints a per-tick window of a tape (`<tape.gz> <from> <to>`), and a stillness line per tape (`d22/tapes.ps1`). |
| `d14/notes.py`, `d14/tapes.py` | Per-note windows, recorded against replayed; the yardstick over the tapes. |

**Briefing agents.** Six Opus agents worked on this and four ran out of context or handed back early. What worked by the end:

- One slice per agent, with a fixed order inside it and the later pieces named as not this slice's.
- A narrow reading list: the restructure section of cameras.md and the named methods, found with Grep and read with offsets. Not the inventory, not the whole doc, not whole files. The camera is about 5,600 lines.
- "If you pass half your context, stop at a passing state and hand back what's left." They do, with notes on where the next piece goes.
- Long commands in the background with output to files.
- "If a bound can't hold, stop and bring me the case." Every useful finding in the table above came from an agent stopping, not from one pushing through.
- Research (collating tapes, measuring variants) to Sonnet in scratch worktrees cut from local main, with the main checkout untouched. Agent worktrees made by the harness start from origin/main, which lacks the unpushed commits.
- Don't run the suite in the main checkout while an agent's own run is still going there: the result is hundreds of spurious failures in half a minute.
