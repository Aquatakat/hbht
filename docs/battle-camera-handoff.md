# The battle camera: handoff

Written Nov 29, 2026, at commit `cd46efe3`, by the session that built slices 1 to 8 of [the design and plan](battle-camera-design.md), for whoever takes the battle camera next. The plan is the living doc: its sections say what's built, and its section 14 has the slices' status. This is the account around it: where it stands, what waits on the user, what's known wrong, and how to work on it. [The battle camera, explained](battle-camera-explained.md) and [cameras.md](systems/cameras.md) describe the old camera, which is still the default.

Delete this file with the plan's last slice, and take its mention out of the roadmap.

## Where it stands

A new battle camera is built beside the old one, on behind `--battle-camera enhanced,Planner=1` and off by default. With `Planner=0` every tick is as it was.

| State (plan's section 4) | Who has the picture under `Planner=1` | Slice |
| --- | --- | --- |
| Watching: nobody has the stick | `CameraDriver`, riding a chain of takes planned from the composer's timeline | 1 to 5 |
| A party member's turn opening | `CameraOpening`'s pose, through the old camera's own opening (a cut or a keep, then held while the character stands) | 6 |
| Their turn, from the first move | `BattleFollow`: trek's camera (`EnhancedTrekCamera`) with the battle's numbers and two leans | 7 |
| Aiming at a body | `BattleAim`: one pose a target, fixed while the menu is open, panned between | 8 |
| The hand, the menus, a throw's free cursor, the area reticle | the old camera (`EnhancedCamera`) | |

All of it is merged on local `main`, more than 130 commits ahead of origin and **not pushed**: the user hasn't asked for a push. The fast suite passes (3,358 passed, 16 skipped) and the game, the editor and the CLI build.

**What the user has seen.** The dry chain's comparison (slice 4: "the movement decisions it's making look good") and one tape under slice 5 alone (`out/recordings/2026-11-29_110041`, ten notes, read in the plan's section 15). Every one of its notes is answered in code since. Slices 6 to 8 and those fixes are **unplayed**.

## What comes next

1. **Building the rule changes of Nov 29.** The user's full run-through under `Planner=1` is done: six tapes (`out/recordings/2026-11-29_173347`, `_174659`, `_175307`, `_180323`, `_180651`, `_181521`, 40 notes), read against their logs in `out/camera-restructure/d24/notes-1129b.md`, with a log a tick beside each tape (`segment-01.d24.jsonl`) and `camera plan --chain`'s output in `d24/plan/`. Their notes became changes to the rules (the plan's section 2, "What changed on Nov 29"), which the user approved, and each change is built as a slice by its rule, not note by note: the opening shot (rule 17), the aim's speed (5), the sight test and the clutter cost (3, 18), the attacker seen and distance priced from the struck (12, 11), and the arrival (9). Two notes weren't the camera's and are fixed apart: Modern movement losing whole ticks of a run on some ground (`ModernMotion.Walk`), and a leave's fade cut short when the player walks into the body (`BattleComposer.Resolve`).
2. **Slice 9, deleting the old camera**, only on the user's word that they prefer the new one. It makes `Planner=1` the default under Start Early, deletes the director's and B's shot making, and folds the plan into cameras.md.
3. **Slice 10**, later: the planner asking the composer to delay a result, and the original turns.

## Waiting on the user

- **A throw's aim** (a bow drawn, a thrown weapon, a flask: `TargetThrown`). Its cursor is free on the ground under the stick, which is camera-relative, so a camera that pans as the cursor crosses bodies turns the stick's meaning under the player's hand. The new aim for it is built and off (`PlannerAimThrown` 0). Ask before turning it on.
- **The area reticle's shot** (`PlaceArea`, the old 55° one). The plan says to ask before changing it. Untouched.
- **The cost for bodies a strike isn't about** (`TakeBystander` 2, the user's own idea). Kept "for now"; they'll judge it again in the run-through. At 4 and 6 it added cuts in the bandits' fights.
- **The follow camera getting ahead of the character, and its boom cut short.** The user (Nov 29, tape 173347's notes 6884 and 8258): "I can too easily get ahead of the camera, and when the camera is forced into a new position because its boom is cut short by something occluding it, the effect isn't super great", and "leave it be for now and consider some approaches". Circling, the yaw sits at its 34° a second cap and the aim trails the character by a median 1.1 units (0.05 in the stretch they called smooth, tape 175307's 12630 to 12970); against a wall the boom pulls in at 7 to 12 units a second and comes back at 2.5, and twice sat 1 unit from the character for over 100 ticks with her out of frame. Bring them approaches before changing it. The levers known: `FollowPivot`'s lead (0.4; at 0.5 the character leaves the frame in turns), the reach's growth in the battle's `TrekCameraTuning` (`CameraTuning.FollowTrek()`), and trek's spring arm, which the battle steps as it is.

## Known wrong, or never checked

- **Nothing of slices 6 to 8 has been seen drawn.** The fade and the results screen after a win now run under the driver (it has the blow that ends the battle); nothing checked them in the game. A battle's hard cut resets Godot's physics interpolation now (`Game.Combat.cs`), also unseen.
- **Ranged attacks and throws have no test and no tape.** The scripted fights' bots only strike, and neither tape has one. A spell's aim is checked on one menu (tape 190122's note 4032).
- **A replay departs from the game where the player opens a menu in a battle.** On tape 110041 the menu closes 5 drawn ticks sooner replayed (session tick 5844), and the rest is "the same fight on other ticks". Not looked into; it's the recording's, not the camera's. Until it's fixed, a new tape's own `segment-01.log.jsonl` is the record of what the user saw, and a replay is what the code would do now.
- **Three cuts while watching remain over the five scripted fights** (wolves 2571, bandits 6202: a body hides the struck one even from the aim's pose; bandits 4852: an enemy's blow on Alaron). Each is the chain's own cut into a sequence's first take, which the plan lets stand (section 10, "The opening cut"); delaying the result is slice 10's.
- **Reversals while watching: 8 over the five fights**, two of them the aim's pan followed by about 5° back once it has come to rest. Whether that reads as the overshoot of the user's note 6982 is theirs to say.
- **One reversal in the follow camera's test** is allowed by name (bandits circling 2689, a blocked body whose stick turns through a U-turn; trek's own rule takes the short way back).
- **A hurried plan may spend up to `PlannerHurryMost` (25,000) work in one tick**, 25 to 50 ms in a Debug build, about once a tape. The ordinary budget is 4,500 a tick, 7 to 14 ms in Debug. The user plays Debug builds. `CameraScorer.Judge` allocates a dictionary, a set and lists a call: the next exact saving.
- **A first plan rides a median 15 ticks after the commit** (the camera holds the aim's pose meanwhile), 42 at the worst seen.
- **Composer faults found on the way, not fixed** (plan's section 5 and 17): an A press can carry a target past its reaction before its attacker's action strikes; after a skip a body can be drawn one recorded tick off its forecast.

## The code

All in `src/HBHT.Core/Combat/` unless said. Every number is in `CameraTuning` (`Moment…`, `Take…`, `Chain…`, `Planner…`, `PlannerOpen…`, `PlannerAim…`, `Follow…`).

| File | What |
| --- | --- |
| `BattleComposer.Timeline.cs` | What's scheduled till the player's next turn, with drawn ticks and a version (`Timeline()`, `BodyAt`) |
| `CameraMoment.cs` | Arcs and moments from the timeline; arcs join only where they overlap in time |
| `CameraScorer.cs` | The one scorer and the one sight test (`CameraArena.Sees`): refusals, and costs by named term in degrees of turn |
| `CameraTake.cs` | Takes, base poses and moves, the seeded dice |
| `CameraChain.cs`, `CameraChain.Planning.cs` | The transition's cost, the path over groups of one to three moments, the plan pumped a budget a tick |
| `CameraDriver.cs` | Rides the chain: plans, replans keeping the takes shown, repairs, the hurry, the run-on; chooses the opening (`Opening`) |
| `CameraOpening.cs` | The opening pose: a follow pose round the character |
| `BattleFollow.cs` | Trek's camera in a turn, the pack's and the walkers' leans |
| `BattleAim.cs` | The aim's poses and pans; a commit rides a pan in flight (`Lead`) |
| `BattleDirector.cs` (`Step`) | The seam: `PlayerHasStick`, then the aim, the follow camera and the driver in turn, else the old camera |
| `Recording/CameraLog.cs` | `battle.driver` and `battle.follow` blocks whenever `Planner` is on |

Tests: `tests/HBHT.Core.Tests/Camera{Moment,Scorer,Chain}Tests.cs` (hand-made cases) and `tests/HBHT.Rom.Tests/StartEarlyTests.{Timeline,Planner,Follow,Aim}.cs` over the scripted fights. `StartEarlyTests.Planner.cs` holds the guarantees with pinned counts, each with its reason beside it: cuts while watching 1, 2, 0, 0, 0 (wolves, bandits, rats, wolves split, bandits split). Its survey reads `HBHT_PLANNER_FIGHTS` (narrow the fights), `HBHT_PLANNER_OUT` (write its notes), `HBHT_PLANNER_TUNING` (`Name=value`) and `HBHT_PLANNER_PROBE` (`name:tick`).

## Reading a tape

- **What it would do now:** `dotnet run --project src/HBHT.Cli -- camera plan <tape> --chain --battle-camera "Planner=1"` prints each sequence's moments and dry chain, the driven camera beside it, a line an opening and a line an aim, and totals (largest turn between strikes, whole yaw, cuts, strikes unseen, the most work in a tick). Add `Name=value` after `Planner=1` to try a weight. `--verify` holds the timeline against what's drawn; `--chain-json <file>` writes poses for a picture from above.
- **A log a tick:** `camera replay <tape> --same-path --log --log-as <name> --battle-camera enhanced,Planner=1` writes `segment-01.<name>.jsonl` beside the tape. Read it with a script that prints only what's asked.
- **What the user saw:** the tape's own `segment-01.log.jsonl`, a line every 6 session ticks. `battle.driver` has the take, its move, cost by term, goal and shown poses, and every plan, repair and cut with its reason; `battle.follow` the yaw's goal, each lean and the reach; `battle.enhanced.kind` what the old camera was doing; `battle.drawn.has` is the composer's account of who has the turn, not the seam's.
- **Build `src/HBHT.Cli` before a tape run after changing a tuning default.** `dotnet run --no-build` after a test run uses a stale core.
- **The tapes:** `2026-11-28_190122` (the old camera's, ten notes, holds its path with `--same-path`: the measure for the three watching notes, the openings at 883 and 2350, the aim at 4032) and `2026-11-29_110041` (slice 5's, ten notes, holds to session tick 5838). The five `2026-11-28_09…` hold their paths only for their first few thousand ticks. Session tick is drawn tick plus an offset that grows through a tape (252 early on 190122).
- A tape keeps the camera's tuning as JSON. A setting that doesn't round-trip (a tuple did) makes every replay differ from the game: keep tuning values to numbers and arrays.

## Working on it with agents

The user asked for Opus agents (never Fable subagents, never a fork). What worked:

- **One piece an agent, briefed narrowly**: the plan's sections by number, the files by name with what to grep in the two big old ones (`EnhancedCamera.cs`, `BattleDirector.cs`: never read through), the measures with their present numbers, what's not this piece's, and "hand back at half your context with the branch building and committed". They do hand back, with notes that brief the next one.
- **"Stop and bring me the case"** where a fix would change what the player sees in a way the user's sections don't settle. Every design decision of this session came from an agent stopping there. Decide it, say why in the doc, send it back.
- **Resume an agent** (SendMessage) while it has room and knows the code; start a fresh one when it says its context is nearly gone.
- **Worktrees, once the user is playing from the checkout.** `isolation: "worktree"` gives one cut from origin/main, far behind: the brief's first step is `git merge --ff-only <local main's tip>`. Set `HBHT_ROMS` to the checkout's `roms` for tests; read tapes by their absolute path and copy a tape's folder into the worktree's `out/` before `--log`; never make junctions. The agent commits on its branch and doesn't merge; review it, merge with `--no-ff --no-commit` (or `--ff-only` when main hasn't moved), run the fast suite and the three builds on the merged tree, replay both tapes, then commit.
- **Don't run the suite in a checkout an agent is running in.**
- **A pinned count that moves needs its reason beside it.** Most moves this session were one cause: the pose at the commit changed (a new opening shot, the follow camera, the aim), and with it whether a sequence's first strike is hidden from there. The scripted bot commits one tick into every aim, the extreme case of a hurried player.

About twenty merged worktrees are left under `.claude/worktrees/` with their `worktree-agent-…` branches; none holds a junction. The app's worktree clean-up can take them.

## From the old camera's restructure, still of use

The restructure of the old camera (Nov 28, steps 0 to 5 of nine, in [cameras.md](systems/cameras.md#the-battle-cameras-restructure-one-subject-one-shot-one-mover)) stopped when the user set out the new design. What it left that still serves:

- **Tools** in the gitignored `out/camera-restructure/`: `d10/digest.md` (what the old camera did on the five tapes of Nov 28, note by note), `d12/inventory.md` (the old camera's mechanisms, for slice 9's deleting), `d14/notes.py` and `d20/tapes` (a tape's window, tick by tick), `d23/notes-190122.md` (tape 190122's notes read against its log).
- **Its lesson**, which the new camera was built by: a bridge between two mechanisms, a carried value or a flag, is another patch. The clean wins were a mechanism removed, or information used that was already there.
- **The old camera's tests** (`StartEarlyTests.Watching.cs`, `.Churn.cs`, `.Walked.cs` and the rest) hold it under `Planner=0` and divide in two for slice 9: what the player sees, which any camera must pass, and its insides, which go (the plan's section 13).
