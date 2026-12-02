# The battle camera: handoff

Written the night of Dec 1, 2026, by the session that took the user's four tapes on the round of Nov 30, built two small changes from their notes and went after the hitching they'd felt, for whoever takes the battle camera next. The user's next tapes come with you. [The design and plan](battle-camera-design.md) is the living doc: its section 2 has the rules, sections 5 to 12 say what's built, and section 14 has the slices. This is the account around it: where it stands, what waits on the user, what's known wrong, and how to work on it. [The battle camera, explained](battle-camera-explained.md) and [cameras.md](systems/cameras.md) describe the old camera, which is still the default.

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

All of it is merged on local main, more than 200 commits ahead of origin and **not pushed**: the user hasn't asked for a push. The whole suite passes with the slow reachability check, and the game, the editor and the CLI build.

**The user's verdict on the round of Nov 30**, from four tapes (`out/recordings/2026-12-01_200839`, `_201640`, `_202100`, `_202340`, eight notes): of the follow camera, "It feels good right now", and "in actual play, i.e., not running in circles to see how the follow feels - there are basically no situations where I stop and think this feels super weird or wrong"; of a whole wolf fight (`202340`), "no real complaints". They asked for two things, a very light touch on the follow camera and a shot for an enemy who walks and then shoots, said they'd felt "a bit of hitching during play a couple times", and asked for a long look at the code. They also reworded rules 2, 4, 7 and 17 themselves (section 2, "What changed on Dec 1"). **Nothing of this round's has been seen drawn.** Their next tapes are the first look.

## The round of Dec 1

Two Sonnets read the notes against the logs (`out/camera-restructure/d01/notes-1201-watching.md` and `notes-1201-turn.md`). The user was asleep, so nothing was put to them: each change was built to the rules as they stand, with one sentence drafted for rule 13 that awaits their word. "As recorded" is the tapes' own logs; "now" is main replayed along the tapes' paths.

| What | What was built | As recorded | Now |
| --- | --- | --- | --- |
| Rule 20 as it stands: a side-on walk | The destination's pull begins from a straightness of 0.35 where it began from 0.4 (`FollowDestinationCircle`). Nothing else: asked for as "a very subtle change [...] a very light touch" | `200839`'s 1285 to 1335: walking side-on to the view at 104°, it turned under 1° a second for a second, the pull at 0.08 because the course still remembered two jinks a second before. A clean side-on walk (1826) was already followed at the cap | A side-on walk begun after a wander (hand-made, `StartEarlyTests.SideOn.cs`): 2° turned by tick 47 where it took 52, 8.2° in the first second where it was 5.4°, 59.7° in three where it was 57°. The circling of `180223` is at the cap on 24% of walking ticks where it was 21%, 487° of travel where it was 435°. Every tick over 34.5° a second is coming round from a run at the lens, none over 60 |
| Rule 13's drafted sentence: a walk into a strike from a distance | A walk into the walker's own strike is walked at whom he strikes, not whoever stands nearest its end (`CameraMoments.OwnStrike`). Where he strikes from more than 4.5 apart, the moment gets close-in takes: framed on where the two stand as the take begins and on them at the strike, the distance arriving with the aim and not running on past it (`TakeMove.CloseInLeft` and `CloseInRight`, `CameraTake.By`; `TakeWalkFramings` 1, and 0 gives the old takes) | `201640`'s 696: the bandit walked 9.1 units in to 10.9 from Alaron while the take pulled out, the eye 28.9 from the bandit and 18.6 from Alaron at the blow, the aim dragged 7.8 units off him toward Brenna. All four walk-then-arrow strikes on the tapes pulled out, the struck a median 15.1 from the eye | 696: the eye 21.2 and 10.7 from them at the blow, the aim's distance closing from 16.7 to 14.1 over the walk. The four's struck are 10.7, 7.8, 7.4 and 6.4 from the eye |
| The hitch | Three things, below | A hurried plan priced 80 to 119 thousand transitions at 25,000 units a tick: 7 to 10 ticks in a row, 0.45 to 0.87 s together as the user ran it, about once a tape | A hurried tick costs 5 ms at the median and 25 at worst in a fresh process, 3.4 and 7.7 in a warm one |

**The hitch was three things.** A diagnosis-only run found them (`out/camera-restructure/d01/perf/planner-diagnosis.md`, worth reading whole: its sections C and D rank what's left).

1. **The core ran unoptimised.** Runs under Godot's editor binary load the Debug assemblies, and the planner cost 3.7 times as much there. `HBHT.Core` is now built with the optimiser on in every configuration (`-p:CoreOptimize=false` turns it off for a debugger), and the game and editor set the JIT's call counting delay to 0 so hot code tiers up in a game loop; `tools/godot.ps1` sets it in the environment, since the editor binary doesn't read the app's runtimeconfig. A line at startup says what's in force (`JitReport`, "Code: HBHT.Core optimized …"). [runtime.md](systems/runtime.md#how-the-core-is-built) has it.
2. **A capped or hurried plan took whole groups it had never judged with sight**, about 150 candidates each, and priced every pair. It now judges each group with sight, cheapest first, until 24 are alive (`PlannerCappedTake`), and finds its path among those; its groups are made each moment's own first, so a plan capped while making has a group for every moment. `PlannerHurryMost` fell from 25,000 to 9,000, twice the budget. This changes answers, on capped plans only: section 10 has the measure.
3. **Pricing a transition and judging a candidate allocated** lists, dictionaries, closures and enumerators a call. Neither allocates now (`CameraChain.LinkCost` and `StartCost` into the plan's own scratch, `CameraScorer.Judge` into the arena's), every sum kept in its order: all 336 plans over the eight tapes find the same chain at the same tick. A planning tick allocates 86 KB at the median where it was 529, a hurried one 0.2 MB where it was 4.4, and the eight tapes' collections fell from 608, 289 and 35 by generation to 321, 200 and 19.

Over the four tapes of Dec 1 while watching, as recorded and now: cuts 1 and 1 (`202100`'s 356, the chain's own cut into a sequence's first take); reversals 4 and 4 (`202340`'s 3432 gone, `201640`'s 1895 new); strikes unseen 0 and 0; ticks at rest 1,623 and 1,620; strikes with the attacker under 4 of 7 at the blow or over half its wind-up unseen 5 and 4 of 116. Over the four of Nov 30, at the last handoff and now: cuts 0 and 0, reversals 2 and 2, at rest 1,733 and 1,734, attackers hidden 7 and 5 of 121 (`181225`'s 1793 and 1882 seen, the hurried replan's fix). A sequence's first plan lands a median 20 to 27 ticks after its commit by tape.

**What a tick costs now**, measured on a quiet machine, one replay at a time, with the game's tiering setting (`out/camera-restructure/d01/final/`, `benchboth.sh`, `benchsum.py`, `slowticks.py`). Over the eight tapes' 94,005 battle ticks, a tick the planner works in costs 0.65 ms at the median and 2.5 at the ninetieth percentile. In a fresh process a tape, 57 ticks pass 16.7 ms beside each battle's first (170 ms), and they are the same ticks every round, each the first time something runs: the battle's second tick (51 to 57 ms, none of it the camera's), the first plan ever made, 63 ticks in (50 to 64 ms), the first opening (17 to 19 ms), and the first run of a dozen paths through the planner and the battle in the next few hundred ticks (20 to 35 ms). With the tape replayed once in the process first, as a session's second battle is, 3 or 4 ticks of the 94,005 pass 16.7 ms, the worst 29. So what's left is code run for the first time, not the planner's work: section C of the diagnosis has ReadyToRun for the core (it would cut the first ticks at the cost of package size, [releases](systems/releases.md)); running a short plan while a battle loads would do the same for the camera. Neither is built.

### Built and not merged: honest work units

Commit `740e1819` on branch `worktree-agent-ae0f97d7f59c25b6a` (its worktree is kept under `.claude/worktrees/`), cut from main's `967b3ae2`. The budget counts everything a plan does by what it costs: a group's setup (it counted as nothing, and was the largest thing a tick did), base poses and moves, a transition priced at 9 where it counted 1, a take assembled; the group's setup hands back in steps. `PlannerBudget` 5,500, `PlannerHurryMost` 36,000, `PlannerMostWork` 1,200,000 and `PlannerMomentWork` 50,000 are the old values rescaled. The largest step falls from 5,598 of its units to 1,518, a new test asserts no tick passes its budget by more than a step, and the dry chain is the same on all eight tapes.

It's held back because it buys nothing yet and moves pictures. On the quiet machine it has 54 slow ticks fresh where main has 57, the same milliseconds over the line in sum, and 2 warm where main has 3 or 4. Plans land on other ticks: first plans a median 21 and 20 ticks after the commit over the two sets of tapes where main has 23 and 23, and ticks at rest 1,452 and 1,534 where main has 1,620 and 1,734; but capped plans 6 and 9 where main has 5 and 6, hurried 6 and 9 for 5 and 4, a hurried replan up to 16 ticks late where 7 was the most, `180223`'s 5768 newly hidden and `181708`'s 6523 newly seen, and a fourth reversal in the scripted wolves (4646).

Its worth is that a tick's units follow its time, which is the footing for raising the budget (next section). Merge it with that, the pins re-derived once, not before. To replay a tape on it, add `PlannerCheapWork=5,PlannerPriceWork=9,PlannerBudget=5500,PlannerHurryMost=36000,PlannerMostWork=1200000,PlannerMomentWork=50000` to the tuning below, since a tape's header carries the old values.

## What comes next

1. **The user's next tapes**, and their word on the three questions heading "Waiting on the user". Read the tapes the way this round did (below).
2. **A plan for three moments in time**, which is still what the pictures wait on. The motivating case is theirs: the strike on Brenna at `200839`'s 11511, a wolf hidden behind her through its whole wind-up, where the plan knew and the move to a take that shows it could only begin a tick before the blow, the take before it having been fixed when its own moment was planned alone. The dry chain shows it with one take over three moments. A unit of work now costs about a quarter of what it did in the user's runtime, so the budget has room: the diagnosis reckons 16,000 units a tick for the wall time 4,500 cost before, which lands a three-moment plan of 560 to 800 thousand in 35 to 50 ticks. Do it in this order: merge honest units, raise `PlannerBudget` and measure first plans, caps and the pins; then `PlannerLeftoverAim` (built, off, waiting on exactly this); then `PlannerFirstHorizon`. What the last handoff learned still holds: attackers' wind-up tests are 73% of sight tests; the order of judging saves nothing exactly; raising the horizon alone, at the old budget, brought cuts.
3. **Code run for the first time** (above), if the user still feels a hitch early in a session's first battle.
4. **The code's shape.** The user asked for a long look and easy wins. The diagnosis's section D is that look; the easy wins that were speed are built, and these, each exact and each its own commit, are not:
   - a `PlanReason` enum where strings now drive behaviour (`_change.StartsWith("repair")`, `_pending is { Why: "repair" }`);
   - the driver's ten measuring and test lists moved out to a log it fills only when asked (several grow without bound over a battle);
   - one idea of hurry in place of four flags (`Pending.Rushed`, `Planning.Hurry()`, `_tickRushed`, capped meaning both out of work and in a hurry);
   - the forward lazy search (`CameraChain.Plan(..., thin: false)`, about 200 lines) removed or moved to the CLI, which with one test is all that reaches it;
   - `Draw` and `Check` no longer rewriting the plan in place;
   - static measuring state out of the core (`Planning.Calibration`, `LargestStep`), and `PlannerSightMemo` and `PlannerRefuseFirst`, both exact, made unconditional.
   Also exact and unbuilt: keeping a group's candidates and judgements across a plan begun again where its moments are unchanged (plans land sooner; restarts are common on `201640`).
5. **Slice 9, deleting the old camera**, only on the user's word that they prefer the new one. `SightGraded` 0, `TakeDistanceFromStruck` 0, `Float` 0, `PlannerMemoryWatched` 0, `TakeWalkFramings` 0 and the follow camera's three switches bring back what each replaced, kept as baselines: they go then.
6. **Slice 10**, later: the planner asking the composer to delay a result, and the original turns.

## Waiting on the user

- **Rule 13's sentence**, drafted and built, not yet theirs (section 2, "What changed on Dec 1"): "Someone who walks and then strikes from a distance gets a shot that begins on where the two stand as the walk begins and ends on where they stand at the strike, closing in as the attacker comes nearer; it's no wider at the blow than the two need." On their word it goes into the rule list; if they'd have it otherwise, `TakeWalkFramings` 0 is the camera without it.
- **Whether rule 7's new words let the planner cut wider for a strike it can't travel to.** They rewrote rule 7 to "avoid cutting to similar angles for watching, cutting to wider angles is okay". Rule 12 still says the camera "doesn't cut for" an attacker. At `200839`'s 11511 a cut to a wider shot would have shown the wolf. Nothing was built on it.
- **Whether the side-on follow should be stronger.** The touch built is lighter than a player may notice, and the one number can't go further: under 0.35 the hand-made circle passes its 30° bound (28° at 0.35, 30° at 0.32). What tells a deliberate side-on walk from weaving is the stick itself, held still against swinging, which would be a new term in the pull. Theirs to ask for; they said it feels good as it is.
- **The startup line.** Running the game or editor prints "Code: HBHT.Core optimized, …" with the call counting delay. Run headless through `tools/godot.ps1` on main it says optimized, with the delay 0 in the environment. If theirs says "NOT optimized" or the delay is unset in both places (a run started some other way than `tools/godot.ps1` or an exported build), the hitch's first fix isn't reaching it.
- **The test host's crash** (below): whether they've seen other programs crash, and whether they want it chased.
- From before, still theirs: how soon the follow camera forgets a circle (`FollowDestinationForget`, 1 s; at 0 the circle is calmest and a run at the lens after a pause waits 1.2 s); a run at the lens that turns into a circle turning the view back once (`180223`, 3134); a fresh tight circle's first second coming round at up to 60° a second; the follow camera's boom cut short against a wall or body (`181708`, 6615); float's amount (`FloatTailMost`, `FloatShare`); openings that barely change the picture (8 of 117 under 20°); how strict "most" is (4 of 7 points); a throw's aim (`TargetThrown`, built, off); the area reticle's shot (`PlaceArea`); and whether they prefer the new camera.

## Known wrong, or never checked

- **Four strikes of 116 on the tapes of Dec 1 have the attacker hidden**: `200839` 11511 (above), `201640` 2636 (1 point of 7; the dry chain shows it), `201640` 5456 and `202340` 3259 (hidden in the dry chain too; 3259 shows 1 point where it showed 3 before capped plans judged fewer). **Five of 121 on those of Nov 30**: `180223` 6839 (note 6778's own case, the wolf behind Abrecan, the first take the leftover view pushed in) and 10358, `181708` 6434 and 6523 (seen at the blow, over half the wind-up missed), `182209` 5656.
- **"A weird little zoom on the dire wolf after it resisted Rheda's spell"** (`202340`, 14120; "I don't even think I'm mad at it"): most likely a lull's push-in begun a second after the spell and cut off 35 ticks on by Brenna's turn opening. Not traced further.
- **Reversals while watching**: `200839` 9535, `201640` 1895 (new with capped plans' change), `202100` 396 (after the cut at 356), `202340` 1421; `181708` 6425 and `182209` 5647 from before.
- **The hold after a commit**: at rest while watching for 454, 309, 250 and 607 ticks on the tapes of Dec 1, every one the hold while a first plan is made, the longest 42.
- **A capped plan with fewer than 24 alive in a group** was tried at 6 and 12 and left attackers hidden that 24 shows; nothing between was tried.
- **The scripted fights' pins moved** with capped plans: bandits' cuts, ticks over and reversals (1, 8, 0) to (1, 5, 1), a reversal new at 11485, the same kind of turn back that left bandits split, (0, 6, 1) to (0, 3, 0). The reasons are beside the pins.
- From before, not looked at this round: the hold's stop stepping past the watch's limits as a turn ends (`181708` from 3546); something other than the plan moving the pitch at `182209`'s 7396; a change of plan's bridge joining at the limits, not softly; a party member acting twice running having no scripted fight; the composer's `Live` spanning two of the player's turns under `Planner=0`; the aim's 175° in 53 ticks between two wolves (`182209`, 2985); the old camera with the picture in a battle's intro; a wind-up on the path between takes judged by the frame alone; the opening's 30° cases; composer faults (an A press carrying a target past its reaction; a body a recorded tick off its forecast after a skip).

## The test host's crash

`dotnet test` sometimes dies with exit code -1073741819 (an access violation) and no test failed. It isn't settled and nothing was changed for it. What's known:

- It first showed this night, in a fast-suite run and then in agents' runs, with the core optimised and with `-p:CoreOptimize=false` alike. Twice it surfaced instead as an exception no code of ours could raise: a NullReferenceException in `BattleComposer.Index`, and an ArgumentOutOfRangeException inside the runtime's UTF-8 encoder.
- Two dumps: a misaligned reference inside the runtime's own `ArraySortHelper.IntroSort` (called from `CameraChain.Thin`'s sort), and a call through a null code pointer in `BattleDrawing.RunAhead`. There's no unsafe code in the core or the tests.
- Rates: 4 of 25 runs of the `StartEarlyTests` class in one stretch with the machine busy (several agents benching), then 1 of 168 over two hours with it quieter: last night's code (`7fdd9250`) 0 of 24, main 0 of 12, main unoptimised 0 of 12, P-cores only 0 of 12, E-cores only 0 of 12, workstation GC 1 of 12. So nothing ties it to this round's code, to the optimiser, or to a kind of core, and it's rarer on a quiet machine. Single-threaded CLI replays have never crashed, in dozens.
- The machine is an i9-14900K (microcode 0x12F, an MSI PRO B660M-A, BIOS of May 2025), a processor with a known instability history; the only WHEA events are informational. .NET 10.0.15 is the latest. Corrupt memory that moves between runs fits either a hardware fault under load or a runtime bug. No BIOS or system setting was touched.
- If a run dies this way with 0 failed, run it again. To chase it: a loop of the one class with dumps on (`DOTNET_DbgEnableMiniDump=1`, `DOTNET_DbgMiniDumpType=4`) under load, then `dotnet-dump analyze` with `verifyheap`; the rate runs' logs and loop are in `out/camera-restructure/d01/crash/rates/`, the first agent's runs and loops in `crash/diagnosis/`.

## The tapes

- **A tape's header carries the tuning it was recorded with.** A default changed since must be given when replaying; a value new since takes its new default. For every tape up to Dec 1, on main now: `--battle-camera enhanced,Planner=1,FollowDestinationCircle=0.35,PlannerHurryMost=9000`. Tapes the user records from here carry these already.
- **Replay with `--same-path`.** The stick is relative to the camera, so a plain replay under a changed camera walks the player somewhere else and the battle itself diverges ("the session read the controls 1 times, where the tape has 0"). With `--same-path` the player walks the recorded path and every battle keeps the tape's rules and schedule, on all eight at main's tip.
- The four of Dec 1 were recorded on `f50ac778` and each has `segment-01.d01.jsonl` in `out/camera-restructure/d01/tapes/<tape>/`, the log a tick as the user saw it. The four of Nov 30 replay to the bit only up to `0eeae09a`, the six of Nov 29 evening only up to `fc77e522`. Earlier tapes don't replay along their paths.
- In the gitignored `out/camera-restructure/d01/`: the two collations with their scripts (`w_*.py` watching, `t_*.py` the player's turn) and the plan reports as recorded; `perf/` the diagnosis with its bench (`bench.cs`, a tick's wall time, the driver's share, the planner's phases, GC and allocation, as a CSV); `follow/`, `closein/s`, `hitch/s`, `alloc/s` and `honest/s` each agent's scripts; and `final/`: `runall.sh` (the eight tapes' logs, plan reports and plan traces from a checkout, into `final/<kind>/`), `main/` its output on main as the round ended, the bench scripts and their CSVs. `hitch/s/w_totals.py` prints a set of tapes' cuts, rests, reversals and hidden attackers beside the dry chain's (`WBASE=<a runall output folder>/ WTAPES="…"`), and `w_walks.py` the walks into strikes. Older rounds are in `d29` and `d30` (the last handoff's `cmp.py`, `gap.py`, `drv.py`, `follow.py`).

## The code

All in `src/HBHT.Core/Combat/` unless said. Every number is in `CameraTuning` (`Moment…`, `Take…`, `Chain…`, `Float…`, `Planner…`, `PlannerOpen…`, `PlannerAim…`, `Follow…`, `Sight…`).

| File | What |
| --- | --- |
| `BattleComposer.Timeline.cs` | What's scheduled till the player's next turn, with drawn ticks and a version; a flight marked on its action |
| `CameraMoment.cs` | Arcs and moments from the timeline; a flight makes none; whom a walk is walked at (`OwnStrike`, else `WalkedAt`) |
| `CameraScorer.cs` | The one scorer (`Judge`, into the arena's own lists) and the one sight test (`CameraArena.Showing`, `Sees`, a plan's memo), with `Clutter` |
| `CameraTake.cs` | Takes, base poses and moves (a walk into a distant strike's close-in among them), the ticks a take is judged at, the seeded dice |
| `CameraPath.cs` | The path between two poses, an axis at a time inside `PathLimits`: `Glide`, `AimGlide`, `Between`, and the soft landing (`SoftLanding`, `PathLanding`) |
| `CameraChain.cs`, `CameraChain.Planning.cs` | The transition's cost (`LinkCost`, `StartCost`) and its early leaving, the plan's pose for a tick, the path over groups of moments, the plan pumped a budget a tick, what a capped plan judges; env-gated traces (`HBHT_TRACE_CHOOSE`, `_SUM`, `_MEMORY`, `_PLANS`) |
| `CameraDriver.cs` | Draws the plan, bridges a change of it, plans, replans, extends, repairs, hurries; what a plan's start remembers (`Saw`); chooses the opening; `TickMs` and `TickRushed` for the bench |
| `CameraOpening.cs` | The opening shot |
| `BattleFollow.cs`, `../Cameras/EnhancedTrekCamera.Destination.cs` | Trek's camera in a turn; the destination its yaw follows, the course's straightness, coming round from a run at the lens |
| `BattleAim.cs` | The aim's poses and pans |
| `BattleDirector.cs` (`Step`, `PlayerHasStick`) | The seam: who has the picture, by what's drawn |
| `Recording/CameraLog.cs` | `battle.driver` and `battle.follow` blocks whenever `Planner` is on |
| `HBHT.Core.csproj` (`CoreOptimize`), `src/HBHT.Views/JitReport.cs`, `tools/godot.ps1` | The core optimised in every configuration, the startup line, the call counting delay |

Tests: `tests/HBHT.Core.Tests/Camera{Moment,Scorer,Chain}Tests.cs` (hand-made cases) and `tests/HBHT.Rom.Tests/StartEarlyTests.{Timeline,Planner,Follow,Held,SideOn,Aim}.cs` over the scripted fights. `StartEarlyTests.Planner.cs` holds the driven camera's guarantees and the pinned counts, each with its reason beside it; `Held` the stick held still under the follow camera, a hand-made circle and a jink; `SideOn` the side-on walk after a wander. The survey reads `HBHT_PLANNER_FIGHTS`, `HBHT_PLANNER_OUT`, `HBHT_PLANNER_TUNING` (`Name=value`) and `HBHT_PLANNER_PROBE`.

## Reading a tape

- **What it would do now:** `dotnet run --project src/HBHT.Cli -- camera plan <tape> --chain --battle-camera "Planner=1,…"` prints each sequence's moments, the driver's plans and the dry chain, a `watch` line a strike (the pose shown) beside a `chainwatch` line (the dry chain's), a line an opening and a line an aim, and totals (first plans' lateness, the most work a tick, hurried and capped plans). Add `Name=value` to try a number.
- **A log a tick:** `camera replay <tape> --same-path --log --log-as <name> --battle-camera enhanced,Planner=1,…` writes `segment-01.<name>.jsonl` beside the tape. Copy the tape's folder first and run on the copy. `final/runall.sh` does both for all eight.
- **The dry chain isn't the driver's plan.** It plans a whole sequence at once with no budget and no memory of the way the camera came. A fault in `watch` and not in `chainwatch` is the driver's: its start, its horizon, its cap or its bridge.
- **Build `src/HBHT.Cli` before a tape run after changing a tuning default.**
- **Wall time: one replay at a time on a quiet machine, fresh and warm.** Four agents benching side by side tripled every figure this round, and a fresh process a tape measures code run for the first time as much as the planner. `bench.cs` takes `--warm`; set `DOTNET_TC_CallCountingDelayMs=0`, as the game runs.

## Working on it with agents

The user asked for Opus agents to build and Sonnets to collate (never Fable subagents, never a fork), and suggested sitting an Opus in front of the problem with constraints and some encouragement. What held this round, beside the last handoffs' account (rules before fixes; one job an agent; replay and report the tapes yourself first; compare every merge with the dry chain; "stop and bring me the case"):

- **A diagnosis-only run before a build, again.** The hitch was going to be briefed as the planner's throughput. A run that only measured found the core unoptimised, the quadratic path of a capped plan, and the allocation, ranked with what each would change, and each became a slice of its own.
- **Exact slices prove themselves.** "The same chain at every plan" (`HBHT_TRACE_PLANS` diffed) and the tapes along their paths let the allocation slice touch the scorer's and the chain's hottest code with nothing to judge by eye.
- **A slice that changes answers lists them.** Capped plans' change was briefed with the plans it would touch, and came back with each strike's picture before and after.
- **One slice can mend another's.** The close-in takes made two arrow strikes wider (22.5 units where 13.2), because a capped replan judged eight candidates; capped plans' slice, merged after, put them at 7.4 and 6.4. Measure on the merged tree before judging a slice.
- **A fresh agent from an unfinished branch.** The first hitch agent ran out of room with an unproven commit and a divergence it couldn't explain; a fresh one given the branch, the list left and the guess (the changed camera walks the player elsewhere: use `--same-path`) finished it. Agents ran out between 250 and 320 thousand tokens.
- **A restart of the machine kills agents mid-run.** Each was resumed by its id with a note to check its last files for truncation; one script had been cut to NUL bytes.
- **Hold a slice back when its measure is noise.** Honest units came back benched on a busy machine with no clear gain; the quiet bench settled it in ten minutes.
- **Worktrees** as before: the brief's first step is `git merge --ff-only <the tip to start from>`; `HBHT_ROMS` set to the checkout's `roms`; tapes copied in before `--log`; never junctions; an isolated worktree can't write into the main checkout, so copy an agent's scripts out before the worktree goes. The agent commits on its branch and doesn't merge.

About sixty worktrees are left under `.claude/worktrees/` with their `worktree-agent-…` branches; none holds a junction. All but `agent-ae0f97d7f59c25b6a` (honest units) are merged or spent, and the app's worktree clean-up can take them. `agent-acacc5fb18c691e8f` has a worktree of its own inside it (`out/base`): `git worktree remove` that first. `agent-a6626023684881a23` holds a 1.4 GB crash dump (`out/crash/base/d37108.dmp`).

## From the old camera's restructure, still of use

- **Its lesson**, which the new camera was built by: a bridge between two mechanisms, a carried value or a flag, is another patch. The clean wins were a mechanism removed, or information used that was already there.
- **Tools** in `out/camera-restructure/`: `d12/inventory.md` (the old camera's mechanisms, for slice 9's deleting), `d23/notes-190122.md`, `d24` (the round of Nov 29's collation).
- **The old camera's tests** (`StartEarlyTests.Watching.cs`, `.Churn.cs`, `.Walked.cs` and the rest) hold it under `Planner=0` and divide in two for slice 9: what the player sees, which any camera must pass, and its insides, which go (the plan's section 13).
