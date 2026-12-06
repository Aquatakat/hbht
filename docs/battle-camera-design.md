# The battle camera: design and plan

The one doc of the new battle camera: the user's rules and design, what is built and why, what's left, and how to work on it. It's for whoever changes the camera next. The long account, with every tape's ticks and measures and how each part got where it is, is in the docs as of commit `8565bfdb` (this file, `battle-camera-handoff.md` and the roadmap's slices then).

The new camera is built beside the old one and is on behind `--battle-camera enhanced,Planner=1`; plans are searched on a worker (`PlannerThread` 1, the default), what the user records under. With `Planner=0` every tick is the old camera's, which [the explainer](battle-camera-explained.md) and [cameras.md](systems/cameras.md) describe. Sections 2 and 3 are the user's. The rest describes the code: where building shows it wrong, change it here. When slice 9 deletes the old camera, fold what's true here into cameras.md and delete this file and the explainer.

## 1. Why a new camera and not more fixes

The old camera is two brains. `EnhancedCamera` ("B") makes a whole shot for whatever state the battle is in; `BattleDirector`, added for Start Early, can only keep, widen or replace B's shot. About 36 rules can write the goal between them, and when the rule in charge changes the shot changes though nothing on the field moved. The restructure of Nov 28 put better questions in front of those rules without removing any. The user then said B's shots wouldn't be kept and shouldn't be the backbone of any decision:

> We shouldn't overindex on it, and shouldn't be reticent to throw something it's doing out.

So the new camera is built beside the old, behind one tuning value, and nothing is added to `BattleDirector` or to B's shot makers.

## 2. The rules

In the user's words. Every camera change is judged against this list before any tape is, and it changes only on the user's word. A rule's number is its name, which the code and docs cite, so a rule keeps its number when it moves between ranks. The list stands as worded on Dec 1, with the user's answers of Dec 3 and rule 21, which they added on Dec 6.

**Never broken.**

1. The stick is always relative to the camera.
2. No fast turns while I'm walking my character. Coming round behind me when I've run at the camera isn't a fast turn, up to about 60° a second.
3. Every result is on-screen and plain to see when it strikes: most of the struck body showing, not a head over a rock or a shoulder past someone in front.
4. While I'm watching non-player-controlled actions play out, the camera may never start at rest.
5. Entering targeting is entering a three-dimensional menu with no other physical indicators, and should behave like one. The camera should move moderately faster than usual to get into position, and target shots should stay consistent until the menu has been closed. A move inside the menu takes about the same short time however far it turns, two-thirds of a second at most. No float here: a menu's moves stop crisply.
17. My turn opens on a hard cut to one shot, always the same: a set distance and height behind my character, looking toward the nearest enemy. The enemy may be occluded, a hill in front is fine. The watching camera's shot never carries into my turn, and the battle's first turn opens the same way.

**Strong rules.**

6. The view has hard limits on yaw, broken only rarely by targeting.
7. A hard cut means a party member is now ready to be controlled; avoid cutting to similar angles for watching, cutting to wider angles is okay.
8. A low shot is better than an aerial one. Wide aerial shots not pointing downwards are also nice.
9. A move is made once, until it ends, and it arrives once: neither the turn nor the slide goes past where it's headed and comes back.
10. My own committed action is neither control nor watching: the camera may hold or move, whichever serves the next shot. The view my turn left behind is only where the camera starts from, not a shot to keep: once my character is done, the picture is about what happens next.
12. The attacker is seen making the attack, from the wind-up to the blow, not hidden behind its target or anyone else. It ranks under rule 7: the camera turns a long way to show the attacker, and cuts only if the cut does not visually match rule 7 - a centred player-controllable character at a low-medium angle.
21. The watch camera chooses shots that would avoid it colliding with the arena's visible geometry.

**Preferences.**

11. Motion directs the eye to what happens next, not just "it's somewhere in frame". The camera goes to a strike and shows it near. A wide shot is for a strike whose two ends are far apart, like an arrow, or for several strikes at one place. Two strikes at two places get the camera going to each in turn, when there's time.
13. I see an approach coming. A creature running away isn't an approach: the camera doesn't go to it or hold a shot for it, for now.
14. Slow camera movements vary.
15. Avoid flipping sides (the 180° rule).
16. A control shot is legible about what it's looking at.
18. A shot isn't cluttered by actors it isn't about. One close to the lens counts for far more than one in the background.
19. A move I'm watching lands softly: quick off the mark, then most of its time spent slowing, with a little of the original camera's float. Where the camera is going to dwell, it can take seconds to finish arriving. Subtle, and never in targeting.
20. While I walk my character, the camera answers where I'm going, not every step. It leans toward the way I'm facing and where an arc is taking me, ahead of any pull toward an enemy. A tight circle or a jink hardly moves it; a run or a steady arc brings it round. When I run at the camera it comes round promptly. The test: a move I make without thinking about the camera.

### What the user has said a rule means

**The list holds what every shot answers to, never a shot** (Dec 3). The user declined a sentence drafted for rule 13 (a walk-then-strike shot framed on both ends and closing in): "It's too specific and will conflict with other completely valid camera angles [...] Because the level of detail we're working with is so complicated, the overarching rules can't micromanage." So the close-in takes built for it (section 7) are only candidates the scorer weighs with every other; nothing may make the scorer prefer one.

**Rule 7: what a cut must never look like is rule 17's opening** (Dec 3): "when we cut, and a player-controllable character is framed in the centre at a specific distance idle means 'I can control you now', and cuts that show something else at different angles mean something else." So the planner may cut to a wider shot for a strike it can't travel to in time, a cut to a similar angle is still avoided, and rule 12's "cuts only if" is read the same way. Slice 14 builds it: the chain prices a cut by what it lands on (section 9).

**Rule 21 is about what's drawn, not what collides** (Dec 6). It came from a take's slow orbit carrying the eye against a rock for five seconds (`085246`, 4554 to 4870). Every battle arena's playable ground stands in a tub of plain collision walls far taller than anything drawn, none of it the see-through kind, and of the lava island's (C11) the user said: "there should be nothing stopping the camera from floating above the lava." Nor can the walls be told by their kind or their slope: "there's some late-game arenas that use this collision type for small objects in the scene." So what the camera keeps clear of, and what hides a body from it, is the drawn world (`VisibleWorld`, as trek's camera tells a bare wall from a drawn one), and collision with nothing drawn at it is nothing to the lens: "Let's go ahead and let the camera escape its tub." Where they expect to see it: the arenas are mostly large, so it comes up in the smallest, the octagons with a plain floor that interiors use, which "should start feeling a little more open", and on the boat (I11), with the sea all round it. Of the cost: N64-sized levels, and the drawn triangles can be filtered beforehand.

**Rule 17 reverses an earlier answer.** The user's note 2350 on tape `190122` ("the camera is just over here now") had stopped a far enemy from turning the opening. Rule 17 turns it back on purpose, the bet being that a shot always the same shape reads where that one didn't; the user confirmed it with an opening that cut 147° round to wolves 37 units off: "a really good example of the shot we want to see after we've dealt with a cadre of nearby enemies."

**Rule 2's 60° a second** is for coming round from a run at the lens alone; ordinary following stays at 34°/s. In practice the camera never cuts while the player walks.

**Rule 19's float is for watching only.** "I'd keep the floatiness away from any type of targeting." The follow camera keeps trek's settle. Of the float as built: "a little slow and plodding, the correct Aidyn vibe, but [...] smooth and polished."

**The follow camera's pull toward enemies is left as it is.** It wasn't what turned the camera, so rule 20 changed what the camera chases (section 11). If the user did mean that pull, switch it off outright.

**Answers of Nov 28 that still stand:**

| Question | Answer |
| --- | --- |
| Whether a watched shot may settle (rule 4) | "I'm kind of afraid of what it might feel like if the camera ever stops moving"; a version with every shot still "was so strange". So every watched shot is a slow move between two framings. |
| Two results too close to travel between | A wider shot that holds both first, then delaying the later result, a cut last. |
| Enemies still walking in the player's turn | A nudge, a tad stronger than the pack's: "we don't necessarily need to see everyone moving everywhere, but it would be weird to not see them at all and not know where they've stopped." |
| Random candidates | Either way: "a more limited set of random choices [...] might make for some interesting choices. Or it might end up looking weird." |
| How far ahead the camera may know | "Always having the entire schedule always available to the director." |
| Targeting | Small, simple, and of little consequence to the rest. |

Earlier words that still stand: high shots looking down are unwelcome (35° from 19 units "very weird"; a 6° shot they "like a lot"); the same slow rotation every enemy turn gets "uncanny"; reserves walking on are fine seen at a distance; players steer correctly by instinct whatever the camera does "unless it's whipping around at an unreasonable speed".

## 3. The design (the user's, Nov 28)

**Scored candidates, chained.** Finding a goal shot by fixed rules "backs itself up into a corner and we end up with a situation where it's forced to do a 160 degree pan immediately". Instead each shot wanted gets a handful of candidates, some random, scored on:

- which actors are visible;
- actors hiding other actors;
- actors hidden by terrain;
- how much a given angle suits a given kind of attack;
- how easy it is to move from this shot into the next one, and the ones after that. Done right, the camera gets a "rail" chained through every shot from one player-controlled section to the next.

**Following a party member.**

- *A nudge, not a magnet.* Shots shouldn't force a targeted enemy into the frame. The pull is "an adjustment that slides that way while the camera is already moving". With only a nudge at stake, the cone that picks a target can be wider.
- *The opening cut is where enemies get framed.* A hard cut into a party member's turn is free to be aggressive about it.
- *The camera follows a point ahead of the character*, on a smoothed, delayed leash: fully out after about two seconds of running, returning gently to the feet as they stop, with a speed limit. On a quick reversal it stays where they were facing for a moment, then slides under their feet to the new heading. It never leaves the range the character can still walk this turn (Nov 30): "most hard runs are going to be to the edge of that radius, after all."
- *A long settle.* The camera needn't be at rest when the stick stops. Five seconds or more is fine.
- *A pack is one target.* "If we're not looking at the far edge of a group of wolves, that's probably fine." As the character approaches, the target bends toward them, elastically, inside the pack's radius.

**Aiming a blow.** The ideal shot is 45° to 90° behind and to the side of the character, best in the middle. The entry should move 30° to 50°. The camera's move stands in for a menu: once a shot is chosen for a target, it's that target's until the player backs out or attacks.

## 4. The shape of it

Four states, by who has the stick, each with one thing that decides the picture. `BattleDirector.Step` hands the picture to the planner's three in this order (aim, follow, driver) when `Tuning.Planner` is 1; whoever doesn't take it leaves it to B.

| State | When | Decided by | Section |
| --- | --- | --- | --- |
| **Watching** | No turn of the player's is open on the screen, from a commit to the next turn's opening. | The **driver** (`CameraDriver`): a chain of takes through what's scheduled. | 5 to 10 |
| **Opening** | A party member's turn opens, until they first move or turn. | `CameraOpening`'s one shot, held through B's opening hold. | 11 |
| **Mine, free** | The player's turn, from the first move. | The **follow camera** (`BattleFollow`): trek's camera with the battle's numbers. | 11 |
| **Mine, aiming** | Targeting a body. | The **menu** (`BattleAim`): one pose a target, fixed while it's open. | 12 |
| **Hand, and the rest** | Orbiting with R or the camera stick; the menus; a throw's free cursor; the area reticle. | B, as before. | |

Who has the stick is by what's drawn, not by the battle's run-ahead: `BattleDirector.PlayerHasStick` is true when the battle waits on the player (not for its end), no turn of theirs waits to open, `composer.Pending` is null, and the drawing has reached it (`CaughtUp` or `AtPresent`). The composer's `Live` isn't used: it is wrong at a battle's first turn (scheduled without opening) and its last blow (never closed), and it also drives B, which `Planner=0` must leave as it was.

Shared by all: **one scorer** (section 8), **one sight test** (`CameraArena.Showing`), and **one mover**, B's `CappedMotion`, which each of the four puts on the pose it shows with its speeds (`CappedMotion.Take`) so the next owner goes on from there with no jump.

| Word | Means |
| --- | --- |
| **Pose** | The four numbers of a `Shot`: aim, yaw, pitch, distance. |
| **Timeline** | Everything the composer has scheduled from now to the player's next turn, with drawn ticks (section 5). |
| **Arc** | One action as the camera sees it: where it starts, what walks or flies, where and when it lands. |
| **Moment** | Something the camera must show: a span of ticks and the bodies involved. One arc, or several at one place. |
| **Take** | One camera setup over one to three moments: a start pose, an end pose and the slow move between. |
| **Chain** | The takes chosen for a stretch of watching, and the paths between them. |
| **Sequence** | One stretch of watching, from a commit to the next turn opening. |
| **Dry chain** | The chain `camera plan --chain` finds for a whole sequence: the driver's planner searched at once, with no memory of the way the camera came. |

## 5. The timeline

The plan needs the whole of what will be drawn, with times. The composer already has nearly all of it a tenth of a second after the player commits (a median 7 ticks, at most 63, on the first tapes measured); what was missing was a way to ask.

`BattleComposer.Timeline()` (`BattleComposer.Timeline.cs`) returns a `BattleTimeline` and changes nothing the composer schedules or draws. It lists a `ScheduledAction` for each action with a drawn start that the drawing hasn't retired, in drawn order:

| Field | Built from |
| --- | --- |
| The acting body, drawn start and end | `DrawnAction.Current`, `Start`, `DrawnAt`; the end null while a spell or missile is still alive |
| `Walks` (`ScheduledWalk`) | Each episode's run of ticks on which the body's centre moves more than `MoveEpsilon`, stills up to `Gap` bridged, so a push, a flight or a reserve walking on counts |
| `Results` (`ScheduledResult`) | `DrawnAction.Beats` in decided parts: strike tick `DrawnAt(beat.From, beat.Part)`, places `Framed`, the hold's end `Shown` |
| `Flights` (`ScheduledFlight`) | `DrawnAction.Things`: a missile's or spell's start and landing, and its path |
| `Standing` (`ScheduledStanding`) | `CombatantJoined`, `CombatantDied`, `CombatantGone` cues |
| `Flight` | Whether the action's combatant is fleeing (`Combatant.Fleeing`), read into `DrawnAction.Flight` |

The player's open turn isn't listed (it's drawn on the present); once they commit it is, and a turn not yet drawn up to the present is listed too (`BattleComposer.Refresh`, `reopened`).

Beside the list: `BodyAt(body, drawnTick)`, where any body is drawn on any tick to come, a lookup into cursors the composer steps forward by `Move`'s own rule each time the version rises (it matched the drawing exactly at every strike on the scripted fights; null for a tick passed or a body gone); `Complete`, true once the recording has reached the next turn or the battle's end with every part's shifts decided; `Ending` (a `TimelineEnd`); `TurnOpensBy`, a lower bound on when the next turn opens, from results alone (the last result's hold, never before the present), so the last take simply runs long, and the exact tick isn't known till it comes (section 10's "no move the turn's opening would cut off"); and `TimelineVersion` with `TimelineChanged`, raised only when an entry, the ending, completeness or a body's place differs from what was said (`Departed`). Once complete, the version doesn't rise without an A press, but for one sequence ending as the next is scheduled.

What can move a time already given: the player pressing A or Start (`Forward`, `Release`, `SkipWalks`, `SkipHold`, `FastForward`), a rare catch-up (`Resolve`, `BringBehind`, `Snap`), and the player's own open turn (`Hold`). The version catches all of them.

**The composer's two questions are left alone.** It still asks `BeatShots` `CanHold` and `Travel` whichever camera is on, so the schedule is the same under both cameras, one tape replays under either, and there's no loop in which the schedule depends on shots that depend on the schedule. Slice 10 is where that would change.

A caster who is a target of its own spell is drawn onto the part's clock as that part strikes it (`BattleComposer.SelfStruck`), so `Strike` is what's seen for such results too.

**Tests.** `StartEarlyTests.Timeline.cs` holds the timeline against what's drawn each tick over the scripted fights, with every recorded result in a bin (struck as forecast, in the open turn, carried past by a press, never drawn) that adds up; `TimelineCheck` is shared with `camera plan --verify`.

**Traps.** Frames the drawing has passed are forgotten (`Retire`, `Forget`), so a place asked for a tick gone comes back null. The composer caches travel times per pair of results and never clears them (`_travels`): a tuning change mid-battle leaves stale ones. How far the rules run ahead is the machine's; a replay takes it from the tape, and a test sets it (`TicksAhead = 97`, `Budget = null`).

## 6. Moments

`CameraMoments.Of(timeline, place, tuning)` (`CameraMoment.cs`) is a pure function from the timeline to moments; no camera state goes in. `place` is `BodyAt`, or a frozen table of it (section 10).

**Arcs first.** Each action becomes a `CameraArc` from what's left of it to show from now: a strike whose hold ended and a walk that ended before now are dropped first, so the player's own action doesn't read as an approach for a walk made in their turn. A walk counts from 3 units (`MomentWalk`). An arc's **reach** is the greatest distance across the ground from a source to its target at their strike (0 for a self-cast or a potion). Every arc with a strike has one distance class, and Approach and Many beside it:

| Shape | Test | What must be shown |
| --- | --- | --- |
| **Close** | Reach up to 4.5 (`MomentClose`) | Source and target together at the strike |
| **Mid** | Up to 11.5 (`MomentFar`) | The target at the strike and the source in the same take |
| **Far** | Over 11.5 | The target at the strike; the source small behind, or in a take before |
| **Approach** | A walk of 3 or more, not a flight | The destination and whoever is there, the walker entering the frame for the end of the walk |
| **Many** | Results on two or more targets | Every target at its strike; the source if it fits |

The scorer uses the reach continuously; the classes are for reading.

**A flight makes nothing** (rule 13): `CameraMoments.Arc` drops a fleeing action's walks whole. The body still hides others and counts as clutter. A reserve walking on with nobody at its end makes a moment only where no other overlaps it.

**Moments from arcs.** Arcs go in order of their landing. An arc joins the moment before only where they overlap in time (its first strike lands before that moment's last hold ends) and in place: together they spread no more than `MomentWiden` (1.35) times the wider alone, with `MomentClose` as the least. That is `BeatShots.SharesStop`, the test the composer spaces results by, so the camera and the schedule agree what one place is; keep `MomentWiden` and `MomentClose` with `StopWiden` and `StopNear`. Arcs that follow one another are separate moments, and the chain decides whether one take covers them: joining by place and a gap once made a whole melee round one moment with one aim.

A `CameraMoment` holds its span (from its earliest start to its last hold's end; the camera's time for it begins at the later of that and now), its **strikes** (`CameraStrike`, the hard deadlines), its walks, and its **subjects** at each strike (`CameraSubjects`) with weights: targets 1, sources 0.5, walkers 0.5, and whom a walk is walked at 1. That is whom the walker strikes, where the walk ends in a strike of his own (`CameraMoments.OwnStrike`); only a walk with none falls back to the nearest hostile within `MomentWalkedAt` (8). The fallback for every walk once dragged an archer's take 7.8 units off his target toward a bystander. Every result to strike from now is in exactly one moment.

**The lull.** If the last moment ends before `TurnOpensBy`, a moment with no strikes covers the gap, its subjects the last moment's bodies of weight 1, so there's always a take and rule 4 holds. With `TurnOpensBy` a lower bound, the lull is usually a tick and the last take runs on past it.

A sequence's first plan can be empty: the commit opens watching a few ticks before the rules have recorded the action.

**Tests.** `CameraMomentTests.cs` (hand-made timelines); `camera plan <tape>` prints each sequence's moments.

## 7. Takes and their candidates

`CameraTake.cs`: `CameraTakes.BasePoses`, `Moves`, `Instants`, `Judge`, `Join`, with `CameraTake` (a `TakeMove`, its start and end pose, span and turn), `CameraChoice` and `CameraDice`.

**A take's span** runs from the later of its first moment's start and now to its last moment's end, and at least `TakeLeast` (60) ticks. In a chain it's held from when the camera arrives to when it leaves, and its move runs on at the same rates outside its span (`CameraTake.Running`), so the camera is always in a move.

**A candidate is a move, not a pose**: a base pose (its start), a kind of slow move and a direction.

| Move | What changes | Rate |
| --- | --- | --- |
| Orbit, either way | Yaw | `WatchTurn` scaled by distance over `WatchOrbitAt`, within `WatchOrbitScaleLeast`/`Most`: 3.75° to 6.5°/s |
| Push in or pull out, turning either way | Distance, with a slight turn | `WatchPushRate` 6% a second, at most `WatchPushDeep` 18% in all; `WatchPushTurn` 3°/s |
| Truck, turning either way (a walk in the span) | The aim moves with the longest walk | The walker's speed; `WatchPanTurn` 2°/s |
| Close in, turning either way (a walker into his own strike from over `MomentClose`) | Aim and distance from a framing of the two where they stand as the take begins to the base pose at the strike, arriving as the walk ends (`CameraTake.By`) | As the walk goes; the turn runs the whole take |

Every part of a move runs evenly over the whole take, so no take ends at rest, and a take's whole turn is at most `TakeSweepMost` (45°), not under `TakeRateLeast` (1°/s). The close-in's aim and distance arrive and hold, so it never passes its end framing (rule 9), while its turn runs on (rule 4). Close-ins are made only for a take of one walker's approach into his own strikes, and are only candidates (section 2). `TakeWalkFramings` 0 turns them off.

**Base poses**, for a group of moments (section 9): the pose the camera has; `TakeYaws` (12) even yaws, the two side-on to the first strike's line and the two along it, and the present yaw, each at `TakePitches` (8°, 14°, 20°); and `TakeRandom` (8) random yaws within the near window below, each at a random pitch from `TakeRandomLow` to `TakeRandomHigh` (6° to 30°). The aim is the weighted middle of the subjects at the first subject tick. Each is made at the nearest distance that holds every subject at every subject tick (`ShotFraming.DistanceToHold`, never under `StopLeast` 7.5) and at `TakeWider` (1.25) times that. Each makes 6 moves (8 with a walk, 10 with a close-in). Keeping the present pose is one of them and needs no rule.

**Near first.** Only the base poses within `TakeNear` (15°) of the plan's start yaw are made into candidates for the group beginning at the plan's first moment, within `TakeNearLater` (90°) for the rest: about 210 and 350 of a group's 700 takes. The rest of the grid waits, and is made only for a group whose near candidates, judged with sight, leave a strike's target or its attacker unseen (section 9): the long swing of rules 3 and 12. On the six tapes of Dec 4, 96% of first takes began within 5° of the present yaw and later ones within 45° of the take before.

**The dice** (`CameraDice`, SplitMix64) are the planner's own, seeded from the battle's number and the sequence's first action, never the battle's: the rules must play the same whether a camera watches, and a replay makes the same choices. Zero random draws works.

**What a take is judged at** (`Instants`): its span's start and end, each strike, each subject tick of a moment with no strike, and each strike's wind-up ticks (section 8). At start and end only the eye and pitch are judged. A take's cost is the sum of its instants' terms, with the pose's own terms (pitch, distance) counted once at their most. A take with no move isn't a candidate.

**Sight is the cost.** The cheap tests (eye, pitch, targets in frame) run on every candidate; sight is judged only on those the chain keeps (section 9).

**Tests.** `CameraScorerTests.cs` (candidates and the scorer on small collision worlds); `camera plan --score <tape>` prints the take the planner chooses for each moment alone, by term.

## 8. The scorer

`CameraScorer.Judge(pose, instant, arena)` (`CameraScorer.cs`): is this pose allowed for these subjects at this tick, and what does it cost. Costs are in **degrees of turn**, each preference priced by how far the camera should turn to satisfy it, so the weights are something the user can reason about. A `CameraInstant` holds the strikes with their arc's reach, the subjects with weights and every body where it's drawn then; bodies that aren't subjects still hide. It returns a `CameraJudgement`: a `CameraRefusal` or none, and the cost as named terms. It writes into the arena's own lists and allocates nothing. Every number is a `Take…` value unless said.

**Refused** (the never-broken rules and physical sense): at a strike the target out of frame or under 4 of 7 points showing (rule 3); start and end pose the same (4); the eye off the field, under the ground or nearer than `TakeNearest` (3) to its aim; the pitch over `TakePitchMost` (45°, rule 8).

**Costs:**

| Term | Cost | Rule |
| --- | --- | --- |
| Pitch | 1 a degree from `TakePitchLiked` (12°), 4 a degree (`TakePitchCost`) past `TakePitchFrom` (20°): 14° costs 2, 28° 40 | 8 |
| Attacker unseen | `TakeAttackerUnseen` 200 (half a cut), shared among the strike tick and its `TakeWindUp` (2) wind-up ticks spread back over `ChainLead` (30) before it; ticks before the take's span are left out. Seen, its hidden share at `TakeStruckHidden` | 12 |
| Struck hidden | `TakeStruckHidden` 60 times the share of the struck's points hidden, above the refusal | 3 |
| Subject unseen | `TakeSubjectUnseen` 60 × its weight, for a subject other than a target or attacker | 13 |
| Off the middle | Up to `TakeOffMiddle` 60, past the middle `TakeMiddle` (45%) of the frame: the target at a strike, else the heaviest subject | 11 |
| Walk unseen | Up to `TakeWalkUnseen` 40, the share of the walk's last `TakeWalkWindow` (120 ticks) the walker is out of frame | 13 |
| Angle | `TakeAngle` 0.3 a degree off the angle the reach asks: side-on at `MomentClose` or less, along the line with the source behind the target at `MomentFar` or more, in proportion between | design |
| Face | `TakeFace` 1 a degree the bearing from the struck to the eye is past `TakeFaceBand` (60°) off the way the struck faces as it lands, for a result with no line only (no source, or the struck its own: a potion drunk, a spell on oneself), which the angle term skips | 11 (the user's note of `195247` 9551) |
| Distance | `TakeDistance` 30 a doubling past the nearest that holds the shot: at a strike with a source, the eye's distance from the middle of target and source against the nearest that holds the two from the pose's yaw and pitch, paid at each strike; else the pose's distance against the nearest from its own aim | 8, 11, 16 |
| Bystanders | `TakeBystander` 2 at `TakeBystanderShare` (3.5%) of the picture, in proportion, for each body at a strike that's neither its target nor source (`CameraScorer.Clutter`, `CameraArena.ShareOfPicture`) | 18 |

The cut (`ChainCut` 400), the same move again (`ChainSameMove` 20), the sides (rule 15) and time short belong to the transition (section 9).

**Why distance is paid from the struck.** Priced from where the pose aims, a shot aimed 12 units from the struck paid nothing for standing 18 from him. `TakeDistanceFromStruck` 0 brings back the old measure, kept as a baseline. At 10 a doubling, a wide take holding two characters beat going to each in turn, which rule 11 forbids.

**The face term** (slice 23). The angle term prices a strike by the line from its source to its target, and skips one with no source or whose source is its target, so nothing preferred a side for a potion or a self-cast. The heading is the recording's on the tick the struck is drawn from (`BattleComposer.FacingAt`, frozen for the worker as places are, `FrozenFacing`, handed in as `CameraField.Facing`); `FaceCasts` turns only a caster with targets other than itself, so for these results it's what's drawn. A heal cast on another body has a line and is priced by the angle term as before. On the nine tapes 21 results have no line, 19 of them on party members. Tried searched at once (sides as each lands: front under 60°, behind over 120°):

| Setting | Front | Side | Behind | Other strikes moved |
| --- | --- | --- | --- | --- |
| Off | 1 | 9 | 11 | |
| 0.3, 60° | 1 | 9 | 11 | 2, both in the same take as a lineless one |
| **1, 60°** | 1 | 12 | 8 | 12, eleven in the same take as a lineless one (a party healed together) and `195921` 4659, the next strike of that sequence, 15° round, still seen side-on; cuts, reversals and hidden attackers unchanged |
| 2, 45° | 1 | 14 | 6 | 25, among them `201451`'s 7330 to 7508 turned 44° to 72° a sequence later |

None comes round to the front. The candidates are there for later groups (`TakeNearLater` 90°), but each degree turned costs `ChainTurn` 1 and travel and sides weigh too, so the term at 1 buys a degree of face for about a degree of turn: it brings results from behind to the side where the turn is cheap, and the first group of a plan has candidates only within `TakeNear` (15°) of where the camera is, so a lineless result first in its plan seen from behind stays so (`195247` 9551 comes from 132° to 116°). 1 was chosen because it moves nothing beyond the takes that hold a lineless result and their sequences; 2 turns later strikes for no gain of theirs. A front view would need the term over the turn's price, which would make it "a potion gets a front shot" (section 2), or a widening for it, which would be a new reason to swing.

**Why the bystander cost is by size.** One close to the lens counts far more than one behind (rule 18). The user keeps it at 2 for now, though it brought a few more of the chain's opening cuts: "even with the downsides the overall ineffable feel might just be better."

**The one sight test** (`CameraArena.Showing`, and `Sees` over it) grades how much of a body shows. A body is its look's height from its feet, its radius either side, with seven points over that outline as the lens sees it: the middle column at a fifth, a half and 82% of its height, and either side at 45% and 72%. A point is hidden when another body (an upright capsule at its radius, `SightBodyWidth` 1) or the arena (a sphere of `SightRadius` 0.1, past see-through triangles) crosses the line to it. **Seen** is the centre inside the lens's margins and at least `SightShowsLeast` (0.55, 4 of 7) clear. The test stops once too few points remain to reach 4. It counts `SightTestCount` (2) toward the planner's work. The aim asks it of the one aiming as well as the target. `SightGraded` 0 brings back the old two-line test and the flat bystander cost, as a baseline; the old camera's `ShotJudge` and `SightLines` are untouched.

**Why graded.** The old test called a body seen if its middle or its top line was clear: a line could thread a seam in a rock's collision, and a body's sphere covered only a standing person's lower half. Rule 3's "most of the struck body showing" needed a share.

**Traps.** More wind-up ticks are costlier than they look: at 3 the first plans grew slower and a strike went unseen; at 1 a single step of the path's search grew huge. `TakeStruckHidden` above 60 brought a cut and a large turn on the tapes for little gain.

## 9. The chain

`CameraChain.cs` and `CameraChain.Planning.cs`, one search: the driver's, which `CameraChain.Plan` runs at once for the dry chain and the tests. The cost of going from one take to the next depends only on those two takes, so the best chain is a shortest path.

**The graph.** A path cuts the sequence's moments into consecutive groups of one to `ChainGroupMost` (3) and picks a candidate for each; a group of several is one joined moment (`CameraTakes.Join`) aimed at the middle of all it holds. `best[j][k]` is the cheapest way to have shown moments 1 to j ending in candidate k of a group ending at j:

```
best[j][k] = min over i (j-2 ≤ i ≤ j), and over every candidate k' of groups ending at i-1:
                 best[i-1][k']  +  transition(k' → k)  +  cost(k for moments i..j)
```

Because a wider take over two moments is another path through the same graph, the user's order, "a wider shot first, then delay, then a cut", is simply the order the costs put things in.

**The start.** The dry chain starts from the pose the camera has. The driver passes a `ChainStart`: a moving camera starts from where its mover comes to rest (`CappedMotion.Rest`) as the plan is finished (`ChainStart.Pose`, section 10), and a replan behind kept takes from the last of them. A start with no move remembers the way the watching camera last moved (`ChainStart.Last`, `ChainWay`, from `CameraDriver.Saw`) for `ChainStartMemory` (30) ticks, never the follow camera's or the hold's (`PlannerMemoryWatched` 1; rule 10 makes the player's turn only where the camera starts from).

**Where a take is left and reached.** It may be left once its last strike's hold ends (`Ready`) and must be reached `ChainLead` (30 ticks) before its first strike (`Due`); a take with a walk is due sooner where the walk's last two seconds begin sooner and the camera can make it. A lull has no deadline. A take is never left before it's reached.

**The transition's cost** (`CameraChain.Transition`, `LinkCost`, `StartCost`; the `Chain…` values):

| Term | Cost | Rule |
| --- | --- | --- |
| Turn | `ChainTurn` 1 a degree of yaw between leaving and reaching | |
| Travel | `ChainTravel` 1 a unit the aim moves | 11 |
| Sides | `ChainSides` 45 where a pair of bodies both takes hold in frame swap order across the screen, only if `ChainSidesApart` (a tenth of the half-width) apart in both | 15 |
| Same move | `ChainSameMove` 20 for the same kind of move the same way | 14 |
| Against the move arrived into | `ChainAgainstInto` 200 for turning over `ChainAgainstLeast` (2°) against the take arrived into, or sliding the aim `ChainAgainstAimLeast` (0.25) against its slide; against the start's remembered way from `ChainStartAgainstLeast` (0.5°) | 9 |
| Against the move left | `ChainAgainstFrom` 20 | 9 |
| Wind-up missed | Where the camera arrives after a wind-up tick, the attacker is judged from where the chain really is then (the pose left, then the path, `LateWindUp`), less what the take was charged from its own pose, never below nothing | 12 |
| Short | `ChainShort` 120 a second short, up to a second; past that a cut, in place of turn, travel and time | 6 |
| Cut | `ChainCut` 400; a cut that widens the shot it leaves, `ChainCutWider` (0.375) of that, 150; one landing on what reads as the opening, `ChainCutOpening` 400 more, wider or not (`CameraChain.CutCost`, below) | 7, 12 |

**A cut is priced by what it lands on** (slice 14, rule 7 as the user read it on Dec 3). From the pose drawn on the cut's tick to the take's pose then: one that **widens** it (`CameraChain.Widens`: at least `PlannerCutWider` 1.25 times the distance, the aim it left still in frame, the same test the driver's net lands by, section 10) costs 150; any other, a like angle, 400 as before. One that **reads as the opening** (`CameraChain.ReadsAsOpening`: a party member among the bodies the take holds within `ChainOpeningMiddle` (a quarter) of the margins of the middle, the eye within `ChainOpeningNear` (1.4) times either way of `PlannerOpenDistance` from it, the pitch within `ChainOpeningPitch` (18°) of `PlannerOpenPitch`, 2° to 30°, the user's "low-medium angle") costs 800, priced out rather than refused: a refused cut can leave a sequence with no path at all, and rule 3 outranks rule 7. So where every take near the struck reads as the opening (a lone blow on open ground, the scene of `ACutForAPartyMembersStrikeDoesNotLandOnWhatReadsAsTheOpening` at 18°), the chain pays the 800 and lands on one. Nothing makes "attacker hidden, so cut": a wider cut at 150 simply now competes with a transition a second short (120) plus the wind-up it misses (the attacker's share of `TakeAttackerUnseen` 200, `LateWindUp`). `ChainCutWider` 1 and `ChainCutOpening` 0 are the baseline, every cut 400, proved the same plan for plan, report for report and tick for tick on the nine tapes against `e19a97db`.

Searched at once on the nine tapes (cuts while watching; hidden attackers of 256 strikes):

| `ChainCutWider` | Cuts | Hidden | What moved |
| --- | --- | --- | --- |
| 1 (baseline), 0.75, 0.5 | 1 | 3 | nothing |
| **0.375** | 2 | 2 | `200758` 14235's cut (below), its sequence's two strikes; 689 ticks at rest become 695 |
| 0.25 | 4 | 2 | three new cuts for the same one attacker, the net's cut a tick sooner, 10 strikes moved, 725 at rest |

At 0.375 the one new cut is `200758` 14235, from 6.0 to 12.2 units, 15° round, the aim kept in frame: from behind the party, Brenna 3° off the middle at 12 units with Wolf 6 just past her, three party members and four wolves in frame, for Wolf 6 on Brenna at 14348, whose wind-up the old plan missed travelling a second short (now seen). `200758` 6391 stays hidden at every setting, 0.25 too: no take the chain keeps sees Wolf 4 behind Abrecan, so the price isn't what holds it. `194658` 5249 is the same at every setting (the attacker seen as it strikes, its wind-up 73% unseen where the dry chain's is 10%). At 0.25 two of the new cuts land with a party member 12° to 14° off the middle at 7 units and 8° up, near the opening without reading as it; that and their number is why 0.375. With the pitch band at 10° the same cut landed at 9.9 units and 23° down, from behind Brenna looking past her at Wolf 6: the opening's own framing, passed on 1° of pitch; at 18° it's priced out and the chain cuts 2.3 units further back instead.

Every base pose has a left and a right variant, so the "against" terms choose the one going on the way the camera goes (`CameraChain.Way`). Travel is 1 and off-middle 60 because at 3 and 30 the chain held a struck character at the back of a wide shot sooner than go to him, against rule 11.

**The path between takes** (`CameraChainPlan.At`, `Path`, `CameraPath.Between` in `CameraPath.cs`): each axis (aim, yaw, pitch, the distance's log) glides from the pose left, at the speed it had, to the next take's pose at its arrival, within the watch's limits (`PathLimits`: yaw 60°/s² and 42°/s, aim 20 units/s², pitch 60°/s² and `ChainPitchSpeed` 15°/s, zoom 1.5), its speed changing evenly to a peak never the wrong way, so no axis passes where it's headed (rule 9). It arrives at the take's own move's speed where the move goes the way the camera came; else at rest a hair short, then eases onto the move (`Glide.Fit` checks it can). The time needed is the longest of each axis's rest-to-rest time (`BeatShots.TurnTime`, `CameraTuning.Flight`), lengthened until the path fits with the moves either end.

**Landing softly** (rule 19, `Float` 1, `SoftLanding`). Where there's time, an axis lands as its lag behind the take it's going into: the lag's closing speed rises for `FloatRise` (0.3) of the move, at most `FloatRiseMost` (0.75 s), then the lag falls as a cube to nothing, so most of the move is spent slowing and speed and slowing end together. The landing may run past the priced arrival as a tail under the take's own move, at most `FloatTailMost` (2 s) and never past the take's `Ready`. Of twelve lengths from that down, the longest is taken that keeps the lag one sign (it never passes the take), the axis within the limits, no more than `FloatShare` (a tenth) of the change left at the due tick, and within `FloatStrikeTurn` (1.5°) and `FloatStrikeAim` (0.3 units) at the first strike. None fits: the even glide. Where the camera would wait in the take it's leaving, it leaves up to `FloatEarly` (half) of its need sooner (`CameraTransition.Early`). Float changes no plan and costs no sight test; `Float` 0 is the even glide to the bit. A cube is the least that ends speed and slowing together; 2 s lets a dwelt-on move take seconds without outliving its take.

**Sight up front, and thinning.** A group keeps its cheapest `ChainKeepBest` (8), every one from the present pose, and the cheapest `ChainBinKeep` (1) in each `ChainBin` (45°) of yaw and each pitch, by the yaw reached and left. Kept candidates are judged with sight and the group thinned again until nothing changes. A group none of whose live candidates sees every strike's attacker at its strike (or with none alive) is then **widened**: the rest of its grid is made, judged cheaply and thinned in with the rest, and judged with sight again (`Planning.Widened` counts them; 3 groups in 152 plans on the tapes). Then the path is found once, backward. The set kept is the one full costs would keep, whatever the order. Two exact savings: a memo of sight tests (`PlannerSightMemo`) and struck targets tested first (`PlannerRefuseFirst`); `HBHT_CHECK_EXACT` checks both.

**Finishing** prices the start's transitions, chooses the first take and assembles the path, once. A strike the path leaves unseen (a take reached late, a glide past a body) is the driver's net's (section 10). The path repairs that once priced such a path out and found it again fired in 1 plan of 206 on the nine tapes searched at once, a late first plan each time, and bought a cut the net now makes (slice 15). A plan with no takes is never put in place.

**The far attack** could be one take in depth or a take on the source then one on the target; only the first is built.

**Tests.** `CameraChainTests.cs` (trucks, joined takes, transitions, the path, `AGlideHandsOntoATakesMoveWithinTheLimitsAndNeverStandsFirst`); `camera plan --chain` and `--chain-json` (both cameras' eyes and aims, for a view from above).

## 10. Driving the camera from the chain

`CameraDriver` (`CameraDriver.cs`, with its drawing in `.Drawing.cs`, its scheduling and the net in `.Scheduling.cs` and the opening's choice in `.Opening.cs`), owned by `BattleDirector` as `Driver`, has the picture on every drawn tick nobody has the stick (section 4), the battle's intro among them (below). `Tuning.Planner` 1 turns it on; 0 leaves every tick as it was.

**Each tick:**

1. **The timeline.** If its version rose, replan where the moments ahead changed (below).
2. **Draw the plan.** The pose is the chain's for the tick (`CameraChainPlan.At`): a take's move running, the path between two, or a landing's tail. It's put on B's mover with its velocity (`CappedMotion.Take`), and `EnhancedCamera.Driven` places it, counts a cut and fills the intent. `Driven` also keeps current what the next turn's opening reads (the view's recent turn, no turn open), so the next turn is a fresh one.
3. **Set off** as soon as the take may be left, arriving as the next take's span begins, never later than `Due` less the time needed; but not where the turn's opening would cut the move off (below).
4. **Check** (`Check`) the pose drawn at each strike within `ChainLead` (30) ticks; if it doesn't see the target, the net cuts.
5. **Bridge** (`Bridge`) any change of path that isn't a cut (a first plan, a replan, a plan again from the mover, a take turned back, the aim's pan: `BridgeKind`): the pose and speeds drawn onto the new path in the fewest ticks within the limits, each axis one way where it can be; before a cut it slows to rest. A transition whose path doesn't fit its time is taken over by a bridge (`BridgeKind.Short`). Rule 10's hold, from the commit to where the camera comes to rest while the first plan is made, is drawn the same way (`BridgeKind.Hold`).

**The battle's start** (slice 24). Under `Planner=1` no tick of a battle is the old shot making's: its first picture is the new camera's, and the battle's start is the cut (rule 17: "the battle's first turn opens the same way"). `BattleDirector.Step` sorts the intro (`CombatState.Intro`, the fade in from black, 60 drawn ticks, each knowing how many are left, `SceneFacts.IntroLeft`) by whose turn comes first:

- *A party member's* (not the AI's): the turn's opening (section 11) is chosen on the intro's first drawn tick, for the bodies as they'll stand when it opens and with no view had, so nothing is paid for turning and the band's own costs pick the side (`CameraOpening.Choose` with no `last`). The intro is one move onto it (`CameraDriver.Intro`): from `PlannerIntroPush` (0.1) of its distance farther back along its own line, pushing in, landing softly (rule 19, `CameraPath` with `PathLanding`'s tail ending on the arrival) at rest on the opening's exact pose as the fade ends. It's drawn by what's left of the fade, not by ticks counted, so an intro of another length still arrives once and on time (rule 9). Where the eye back there is refused (`EyeFault`), it starts less far back, then as far nearer, a pull out (`201451`: every eye farther back refused, so 7.2 out to 8.0). The turn's opening then finds the picture already its pose (`CameraOpening.Keeps`) and opens on it with no cut, and the follow camera takes over from it as after any opening. The player hasn't the stick in the intro, and the move is the "I'm watching" between the battle's cut and the turn's stillness.
- *Anyone else's* (an enemy's, or a party member's the AI plays): the driver's first plan, from a free start (`CameraDriver.Open`, `CameraChain` with no present pose: no transition priced into the first take), searched at once on the main thread and drawn from the tick it's made, the battle's start its cut. From a free start the first take's span begins on that tick (`Making`), so the intro's ticks are part of it, moving (rule 4), and judged, not run back unjudged. What follows is the driver as ever: replans as the timeline fills, the net, the turn's opening. The timeline can't hold the first action on the intro's first tick: the run ahead (`BattleDrawing.RunAhead`, 3 ms a drawn tick) lists the action from drawn tick 1 but its parts only as it plays them, its first moment on drawn tick 6 to 8 on the tapes (a walk), its strike by 7 to 13, the timeline complete by 9 to 15 on the three measured. So till a moment exists the original's camera is shown as it is (`SceneFacts.Original`, what Camera: Original shows), five to seven ticks at 2% to 13% of the fade, and the plan cuts in then. Searched at once it costs 41 to 73 ms in a fresh process (the planner's code run for the first time) and 9 to 35 ms warm, on the four tapes that begin so, under the fade's black.

Any battle the code begins (a story fight, an ambush, a script's) starts in `CombatState.Intro` with a combatant whose turn comes first, so it falls under one of the two; reserves walking on come later, in a sequence like any. The turn's opening and its standing hold (section 11) are the only ticks under `Planner=1` that still pass through the present camera's step (`BattleDirector.OldShotMaking`), and they show the opener's pose unmoved, so slice 9 has that hold to move, nothing else.

**Beginning a sequence.** The camera keeps the aim's pose (or rides the aim's pan to its end, section 12) until the timeline is complete or `PlannerWait` (12) ticks pass, then begins the first plan from that pose. A plan being made is begun again only when the moments it's for change, so the camera holds and moves once rather than swapping its goal twice (rule 9).

**What's planned.** Every plan covers all the timeline holds, so every take is chosen in one search knowing what comes after it, from where the takes before it leave the camera; a plan is begun again only as the timeline's version or completion changes what's ahead, or for a repair. On the nine tapes of Dec 4 and 5 a plan covers at most six moments (a sequence's moments are few: one arc an action, joined by place), and a six-moment plan lands in 20 to 28 ticks under the worker (section 16). `Planning.Work` still counts a plan's work (25 a candidate judged cheaply, 28 a sight test, 1 a transition priced or pair looked at), for `HBHT_TRACE_PLANS` only. The view the turn left isn't kept as a take (`PlannerLeftoverWithin` 0.5 units, `PlannerLeftoverYaw` 10°): a first take within that of the sequence's first aim is planned again from the mover with all the timeline holds.

**Where it's searched** (`PlannerThread`). A `CameraChain.Planning` is searched (`Search`: making, sight, the path) and then finished on the main thread (`Finish`). Under 1, the default and what's played, the search runs on the thread pool; under 2 (any other value, the 0 of older tapes' headers among them) to its end on the main thread on the tick it's begun, the limit of an infinitely fast worker, for tests and replays. The main thread never waits. A plan begun again cancels the one in flight (`Planning.Cancel`); a cancelled search is never finished.

**Hurried.** Every plan has a due tick (`Pending.Due`): a replan's, as its last kept take may be left; a plan from the mover's, `PlannerFirstLead` (15) ticks before the camera must be in its first strike still to come's take, but no sooner than `PlannerFirstLeast` (8) ticks after it's begun unless that take is due sooner, and no later than `PlannerFirstMost` (30), so the camera isn't held at rest waiting (rule 4). A machine that searches a plan in full in a few ticks is never hurried; a strike already struck and held has no deadline. Not done by then, it's hurried (`Planning.Hurry`, a volatile flag): at its next check it judges no more candidates, widens nothing, judges each group with sight cheapest first until `PlannerCappedTake` (24) are alive, and finds its path among those; it lands when the search returns. Hurried while making, it makes no joined group, but every moment's own group, near candidates only, so it has a take for every moment. What a plan hurried at its first check does is bounded by its moments alone: at most about 13,000 units a moment on the scripted fights (53,000 for four), two ticks of a slow core. Under 2 nothing is ever hurried. The most work a plan counts on the tapes is about 0.8 million.

**What the search is given, apart**: bodies' places frozen as the plan begins (`BattleComposer.Frozen`, answering every tick as `BodyAt` would have then) and an arena of its own (`CameraArena`'s scratch and memo are otherwise shared with the driver, the opening and the aim). All else it reads is immutable or a thread's own, the `CollisionWorld`'s scratch being `[ThreadStatic]` and nothing writing it in a battle. **Finishing stays on the main thread**, on the tick the driver finds the search done (`Landed`).

**A plan that lands late.** A plan from the mover searched apart is made and judged from the pose the camera would rest at when it began, but finished from where it rests as it lands (`ChainStart.Pose`, from `Leave`): finishing chooses the first take and prices the path into it from there (`Planning.Present`), which the backward path makes cheap, one start cost a first-group candidate. So a late plan joins the camera as it is without being planned again. The old mend (planning again for one moment where a late plan didn't join, `Unjoined`) is gone: paced on the nine tapes it never fired, and the scripted fights with every plan 150 looks late keep every move under a cut's worth (`APlanThatLandsLateStartsFromWhereTheCameraIs`).

**Replaying a tape.** A tape recorded under 1 carries each plan that landed (its number, the tick begun, the looks before it landed, the check its search was hurried at, `Planning.HurriedAt`, counted over every check the search makes of the flag); a replay searches each at once, hurried at that check (`CapAt`), and lands it on that look, to the bit. `camera replay --same-path --record <folder>` with `HBHT_REPLAY_PACE` makes such a tape headless. Without a tape's landings, a replay under 1 means something only paced.

**The net**, one, for a strike that would go unseen: once the strike is within `ChainLead` and the pose drawn at it doesn't see the target, the driver cuts, once a strike. It lands on a take that sees the strike, at least `PlannerCutWider` (1.25) times the distance of the pose drawn with the aim drawn still in frame (`CameraChain.Widens`, the chain's own test for a cheaper cut, section 9), so the cut reads as a pull-back and not the similar angle rule 7 avoids (as the user read it on Dec 3); with none wider, on the first that sees it (rule 3 outranks rule 7); with none, it doesn't cut and says so. It tries the take holding the strike first, then every candidate the last plan made, cheapest first; only those wide enough and framing the aim are judged with sight. A cap of 200 tries missed bandits' 71 wide ones that saw Alaron at 4847 (of 969 made), all past the 200 cheapest, so there's none. The cut's note gives the distances, the turn, the aim kept or not and the strike seen. The take cut to becomes the plan's for that moment, and what follows is planned behind it ("after the net's cut"). It isn't a shot the rules ask for, only where the net lands. A cut while watching is counted and is a failure to look into.

Before slice 15 four layers stood here: the search's path repairs, a replan from the mover, that replan hurried once its strike was within the lead, and the cut. Counted on the nine tapes at once and paced, the scripted fights at once and on the slowest worker, the replan fired once (bandits 4840, and its plan cut into its first take at 4847 anyway) and the path repairs in one plan of 206 (`200421`'s first plan, which they turned into the chain's own cut at 305); paced, none fired, and `182209`'s 5630 (a repair cut for before its search could land) no longer happens since slice 21. So the net is the one cut, and both of those cases are its cuts now: `200421` 306, from 8.2 to 14.0 units, and bandits 4847, from 8.0 to 10.0 units turning 55°.

**Replanning** keeps the take shown and the one travelled to (rule 9) unless a strike in them would go unseen or a moment of theirs has joined a later one, and plans the rest from where they end. A plan that finds no path is never put in place: from the mover the old plan stays (with none, a slow orbit at `PlannerIdleTurn` 3°/s); behind kept takes the rest is planned again from the mover.

**The chain's own opening cut.** A sequence may open on the chain's cut into its first take, where the struck is hidden from the pose at commit and the take that sees it is too far round to reach: rule 3 outranks rule 7. The aim's menu shot (section 12), framing attacker and target, removed most of these.

**A take that runs long** (`RunOn`), a lull longer than expected: as the move ends and every `PlannerRunOnLook` (60) ticks after, the pose that far on is judged cheaply; if refused, the take becomes the opposite move from the pose now. It never stops.

**No move the turn's opening would cut off** (`TooLate`, slice 22). Rule 17's cut ends whatever the camera is doing, and a move begun with too little time left reads as a twitch. With the timeline complete, the turn opens no sooner than `TurnOpensBy`, and once every result's hold is past that's the present tick: the turn may open on any tick. A transition setting off whose arrival (`Arrive`, leave plus its path's ticks) is past `TurnOpensBy`, into a take with no strike still to come (rule 3: a take with one is always travelled to), isn't begun: it and every take after it are dropped, and the take the camera is in runs on (`RunOn`); from the start pose, there being no take to run on, the slow orbit (`Idle`, rule 4). It's the driver's, at setting off, not the chain's: the chain must cover every moment, so refusing the transition there leaves no path, and the plan kept would still hold it. Nothing changes what's planned, so the dice don't shuffle. The exact tick the turn opens isn't known ahead: `BattleComposer.Opens` decides it on the tick, from walkers still within the combatant's reach, bodies still drawing and fading, and holds the framing can't keep, none of which the timeline lists. Measured on the nine tapes searched at once, at the timeline's completion `TurnOpensBy` was the tick the turn opened in 72 of 176 sequences and 4 to 388 ticks early in the rest (no action's end nor walk's end bounds it either: both run past it). So the rule only bites once nothing but the wait is left; every transition it stopped there set off on the tick `TurnOpensBy` reached (none sooner), and no transition begun with the timeline complete arrived after the turn opened. Of the 25 stopped, 17 would have been cut off (1 to 82 ticks after setting off) and 8 would have arrived (a 31 to 386 tick wait); those 8 run their take on instead. `CameraDriverLog.NotBegun` lists them (tick, need, ticks left), and the event says which take runs on.

**Ending a sequence.** The next turn opens on the opener's shot (section 11), or the battle is over and the last take runs on through its results.

**Why a plan was begun** is a `PlanReason` (`PlanCause`: a sequence's first, replanned with the version risen or the timeline completed, after the net's cut, again from the mover), whose text is what the notes and the log say; the bridge's kind comes from what last put a plan in place, never from that text. **The plan in place** and what rides with it take by take (the strikes each take is for and whom each is about) are one `Placed`, replaced whole by `Place` (a plan landed, the net's splice) or `Reshape` (a transition's leave moved later, a take turned back, the takes the same).

**The log.** What the driver gathers only for measuring is a `CameraDriverLog` (`CameraDriver.Log`), null unless asked for, so a battle in play keeps no list that grows: its cuts (`DriverCut`, with the take cut into and the strike the net cut for), strikes no take was for, plans put in place empty, bridges, lead-ins, landings with their reasons, first plans' lateness, openings, and the events. The tests' harness (`StartEarlyTests.cs`), `camera plan` and the camera log ask for it, the last two on the battle's first tick, which its intro puts before any sequence. `CameraLog.WriteDriver` writes `battle.driver`: the take and its cost by term, the pose shown, the plan being made, and the log's events since the last line (every plan, cut and opening).

**What it costs.** Under the worker the driver's tick is about half a millisecond at p99, on one E-core too; what passes 16.7 ms is code run for the first time (slice 20). The core is built optimised in every configuration and the game sets the JIT's call counting delay to 0 ([runtime.md](systems/runtime.md#how-the-core-is-built)). Nothing measures wall time; `HBHT_TRACE_PLANS` counts what each plan judged.

**Tests** (`StartEarlyTests.Planner.cs`, the five scripted fights, searched at once unless a test says otherwise). `TheDrivenCameraKeepsItsGuaranteesInTheScriptedFights`: every result seen as it strikes, in bins that add up; every strike with a take; never at rest a second; rates within the caps between cuts; the eye above ground; cuts and reversals at their pinned counts, each with its reason; nothing hurried or cancelled; the pose predicted for a strike the pose shown; and the wolves the same battle under either camera. `ABattleBeginsOnItsFirstShot` (`StartEarlyTests.Begins.cs`) that no tick of the intro is the old shot making's, that the ticks still passing through it show the opener's pose unmoved, and that each fight's first turn, a party member's in all five, opens uncut with the eye never stepping 0.1 between ticks from the intro to five ticks past the opening (the enemy's start is the tapes'); `APlanSearchedOnAWorkerKeepsTheGuarantees` holds mode 1 on the bandits (a tick waiting up to 1/60 s while a search is in flight, `Searching`); `APlanOnTheSlowestWorkerLandsATakeForEveryStrike` the guarantees over the five fights with no plan searched at all until it's due, then hurried from its first check (`SearchTape.Stalled`), with no wall time in it; `AFightOnTheWorkerReplaysToTheBitFromItsLandings` and `APlanThatLandsLateStartsFromWhereTheCameraIs` the tape's landings; `ALongSequenceIsPlannedWhole` that no plan lands begun but for a sequence's start, the timeline or the net's cut (by its `PlanReason`); `TheNetCutsWiderForAStrikeThePlanLeavesUnseen` that bandits' Alaron at 4877 is cut for once, within the lead, onto a wider pose keeping the aim it left in frame, and seen as he's struck (the scripted fights' sequences hold four moments at most, so the longer ones are the tapes'). The survey reads `HBHT_PLANNER_FIGHTS`, `HBHT_PLANNER_OUT`, `HBHT_PLANNER_TUNING`, `HBHT_PLANNER_POSES` (every drawn tick's pose, for proving a change exact) and `HBHT_PLANNER_PROBE=name:tick,…`.

**Traps.**

- Keeping the turn's view as a take (`PlannerLeftoverWithin` 0) left more attackers hidden.
- A hurried plan with fewer than 24 alive a group (6 and 12 were tried) left attackers hidden that 24 shows.
- The dice fork by the plan's number in the battle (`Fork(Plans)`), so one plan more or fewer anywhere reshuffles every later plan's random candidates: a change that adds or removes plans moves strikes on the rest of the tape that it never touched (slice 21 moved 14, all after its first removed extension). Compare such a change by its own cases, not by the count of strikes moved.
- A tape's header names its tuning by JSON property, and a name it carries is read whatever it now means: a value renamed onto an old name inherits old tapes' value of it (`PlannerLeftoverAim` was 0 in every header, hence `PlannerLeftoverWithin`). Names gone are ignored.
- The order of judging candidates saves nothing exactly: every candidate ever kept is judged whatever the order.
- The search on a thread of its own at below-normal priority was worse on every count than the thread pool.
- `TakeNearLater` 60 and `TakeRandom` 4 each cut a tenth more work, but the first turned `194658`'s praised 5249 85° and the second hid `195247` 10555 again.

## 11. The follow camera

For a party member's turn: the opening shot, then trek's camera.

**The opening shot** (rule 17; `CameraOpening.cs`, chosen once a turn by `CameraDriver.Opening`, handed to B as `EnhancedCamera.Opener`). Aimed at the character's centre, `PlannerOpenDistance` (8) back and `PlannerOpenPitch` (12°) up. Its yaw is chosen from `PlannerOpenBandYaws` (7) across `PlannerOpenBand` (30°) either side of the bearing to the nearest living enemy at any distance, reserves included (with none, round the view last had). A pose must have its eye on the field and see the character. Costs then choose: `PlannerOpenShoulderCost` 0.1 a degree off `PlannerOpenShoulder` (12°) either side of the bearing, since straight down the line the character hides a near enemy and the turn cost alone dragged every look to the band's edge; `PlannerOpenNearestHidden` 4 where the nearest is out of frame or behind a body; `PlannerOpenOthers` 1 × `PlannerOpenNear`/(`PlannerOpenNear` + distance) for each other enemy out; `PlannerOpenTurnCost` 0.02 a degree from the view last had, which only picks the side. Terrain between eye and enemy costs nothing.

*Seeing the character outranks the band* ("It was unclear who I was even controlling" is the worst outcome): poses all the way round and at `PlannerOpenNearer` (6.5, 5, 4, 3) are candidates, paying `PlannerOpenOutside` 1 a degree past the band and `PlannerOpenNearerCost` 20 a unit nearer. Only if nothing down to 3 units sees them is the band's middle taken unseen, logged `NO POSE SEES THEM`. Equal costs break toward the shoulder, then the set distance, so the same field gives the same shot.

*It cuts*, unless the picture already is that shot within `PlannerOpenSameYaw` (10°), `PlannerOpenSameAim` and `PlannerOpenSameDistance` (1 unit) and `PlannerOpenSamePitch` (4°), as drawn and at the mover's rest. The opener alone decides; B's `EnterCut…` and drift-reversal rules don't run. A cut is the signal that the turn is the player's, so openings that barely change the picture are left as cuts.

*Held, standing.* Till the character first moves or turns, B's opening hold shows the opener's pose, unreframed; the opening re-arms B's `_opening` and `_stood`. *The battle's first turn*, where it's a party member's, is chosen in the intro, which pushes in onto it, so it opens on the pose shown with no cut (section 10, the battle's start); before slice 24 B's own intro pushed in onto its turn shot and the opener then cut 3° to 20° from it, the eye jumping 2.5 to 4.3 units, a jump cut between two near pictures that the user saw as a glitch (`085246`, 390).

**Trek's camera, whole** (`BattleFollow.cs`, owned by `BattleDirector` as `Follow`). It has the picture when the player has the stick, the state is `Turn`, B has opened this character's turn (`TurnOf`), the opening is over and there's no hand. `EnhancedTrekCamera` is stepped as in trek on the drawn camera's `FollowCamera` (which `Battle.StickLook` reads, so the stick is unchanged) and the arena's `CollisionWorld`, with the character's drawn centre and heading and `walking` from `Battle.StickCentred`. Trek's camera fits because the user's leash is the reach they designed for trek, and trek's is the camera they call done. Additions to trek's camera, each nothing in trek (`TrekCameraTuning`, set from `CameraTuning.Follow…` by `FollowTrek()`):

- `TakeUp`: adopt the camera as found with no cut, its length and pitch kept (`PlaceFixed`), so taking up the opening moves nothing; backing out of an aim adopts the same way.
- `ReachPivot` (`FollowReachPivot` 0.4): the pivot set that share of the way to the reach's point. Trek's reach only pans the look, which along a straight course is no lead at all.
- `ReachPanWalking`: the look pans to the reach only while the stick walks (it turned the view past a stop and back).
- `LeanHolds`: the leans' sum stays in the goal as the character stands, so it doesn't step after a stop.
- `StandFrom` 360: trek's settle round behind the facing is off; standing is still.
- `FollowWayEase` 0.5 s (trek's 0.22) and `FollowWayFull` 4 units/s: the way of travel is eased, and below that speed leans toward the facing, so a body sliding along another doesn't swing the goal.

**Where they're going, not every step** (rule 20; `EnhancedTrekCamera.Destination.cs`). What turned the view in a circle was the goal behind the eased way spinning with the circle while the yaw chased it at its cap, not the leans. So the goal is a destination, one mechanism with a shaped response:

- *The course*: the character's steps summed and their lengths, each fading over `FollowDestinationSpan` (1.5 s), and standing over `FollowDestinationForget` (1 s) too. Its length against its path's is how straight he has gone: 1 on a run, 0.39 on a 90°/s circle; a jink hardly lowers it. A turn rate read from the eased way doesn't work: a set-off and the facing blend fill it with turns never made.
- *The goal*: behind the bearing to a point `FollowDestination` (1 s) of his speed ahead, leaning into his arc by `FollowDestinationBend` (0.5) of how far his way has come round, at most `FollowDestinationLean` (15°), inside the range he can still walk. It pulls by a smoothstep of straightness from `FollowDestinationCircle` (0.35) to `FollowDestinationStraight` (0.85) and of the point's distance up to `FollowDestinationNear` (1.5), eased over 0.12 s (`PullEase`: the 30 fps cadence otherwise swings the goal). The pull is a share of the way from the yaw, so a circle drifts the view rather than chasing.
- *A run at the lens* (rule 2): with the goal `FollowLensFrom` (60°) to trek's `TurnFrom` (100°) off the view, his way within 45° of the lens (`LensAt`) and the pull whole, the view comes round at up to `FollowLensTurn` (60°/s) in place of `FollowTurnMost` (34), till the goal is within 60°. Its way round is chosen once and kept through the half turn. Without the lens test a stick held side-on fed back through the camera-relative stick and turned him at 50°/s.
- *The range* (`FollowInRange` 1): `Body.Field` is handed in as `Range`, and the reach's point and the destination stay inside it, so a run to the edge stops the aim at the edge instead of running past and sliding back.

Each `FollowDestination…`, `FollowLensTurn` and `FollowInRange` at 0 gives back the camera before rule 20 (the follow camera's three baselines).

**The leans** (`BattleLean`s on trek's `NudgeLean.Toward`, acting only while the character travels): the pack, the enemy nearest the travel within `FollowPackCone` (45°), its pack within `FollowPackRadius` (8), its middle pulled `FollowPackPull` (0.5) toward the character inside the pack, at `FollowPackShare` (0.3); and each enemy that moved within `FollowWalkerHold` (2.5 s) at `FollowWalkerShare` (1.25) times that; bounded together by `FollowNudgeBound` (8°).

**Numbers**: `FollowTurnMost` 34°/s, `FollowReachPan` 12°, `FollowPivotTime` 0.2 s, `FollowLength` 9, `FollowPitch` 14°, pivot height 0 (the opening aims at the centre).

**The log**: `battle.follow` (`active`, `walking`, `yaw`, `yawGoal` in trek's frame, `leanPack`, `leanWalkers`, `packAt`, `reach`, `pan`); F3's intent line says whom it follows and what leans it.

**Tests.** `StartEarlyTests.Follow.cs` (`TheFollowCameraKeepsTheWalkedTurnsGuarantees`: no cut, the yaw within its cap but coming round from the lens, the goal still when nobody moves, the character in frame, the stick's direction kept; one reversal named, trek's own U-turn); `StartEarlyTests.Held.cs` (a stick held still, a circle and a jink by hand); `StartEarlyTests.SideOn.cs`. `camera plan` prints a line an opening.

**Traps.** `FollowDestinationCircle` under about 0.33 takes the hand-made circle past its 30° bound. `FollowWayEase` at trek's 0.22 brought reversals back. `FollowReachPivot` at 0.5 or 0.8 put the character out of frame. `FollowDestinationForget` 0 made each pause of a circle a fresh run the view chased; never forgetting made a run back read as a circle for over a second.

## 12. Targeting as a menu

`BattleAim.cs`, owned by `BattleDirector` as `Aim`, first of the planner's three in `Step`. It has the picture when the player has the stick, the drawn state is one it takes (`AimCursor`) and the party member isn't the AI's, and after backing out while it pans back. It keeps B's mover on its pose with its speeds and places it with `EnhancedCamera.Aimed`, which takes the camera from the hand and steps none of B's state.

**The states taken** (`AimCursor`): `TargetAttack` (a blow, a ranged attack, a potion or healing skill on an ally) and `TargetSpell` (one body or several), the cursor the camera's owner. `TargetThrown` is built and off (`PlannerAimThrown` 0): its cursor is free on the ground under a camera-relative stick, so a camera panning as it crosses bodies would turn the stick under the player's hand. B keeps a throw and the area reticle (`PlaceArea`) till the user is asked.

**The menu.** As the state opens, for each target in set A's order (`TargetsA`), `CameraAim.Choose` judges poses aimed at the middle of attacker and target, at rounds from behind the attacker of 25° to 115° either side in `PlannerAimStep` (5°) steps, pitches `PlannerAimPitches` (8, 12, 16, 20), distances `PlannerAimDistances` (6, 8, 10, 12) that hold both, never past `PlannerAimFarthest` (14), cheaply and then with sight, cheapest first. Attacker and target must both be seen by the one sight test. The costs: `round`, `PlannerAimRound` 0.5 a degree from `PlannerAimRoundBest` (67°) inside `PlannerAimRoundLeast`–`Most` (45° to 90°), `PlannerAimOutside` 4 a degree outside; and for the body the cursor starts on, `entry`, `PlannerAimEntry` 1.5 a degree of move from the view had outside `PlannerAimEntryLeast`–`Most` (30° to 50°). Each target gets its best pose on each side; the menu's side is the cheaper over all targets, a target with none there paying `PlannerOpenSide` (45) on the other. The poses are fixed till the menu closes (rule 5). Distances are absolute, not multiples of the nearest that holds the pair, which framed a close pair from 3 units.

**A far pair** (`CameraAim.Band`): the band goes by distance apart as the scorer's angle does by reach, from the blow's 45° to 90° at `MomentClose` to `PlannerAimFarLeast`–`Most` (10° to 35°, best `PlannerAimFarBest` 20°) at `MomentFar`, the one aiming nearer the lens. Not 0°: straight down the line the one aiming hides the target. The aim leans toward the one aiming by `PlannerAimFarLean` (0.5) of the same share.

**A spell's affected.** The pose sees the caster, the cursor's body and those chosen in set B as the menu opens (`alsoAffected`), round from behind the caster toward the others' middle. Changing the selection doesn't choose again.

**Moving** (`BattleAim.PanTicks`). The cursor moving pans to its body's pose in about the same short time however far: the more of `PlannerAimPanTicks` (12) plus `PlannerAimPanPerUnit` (2) a unit of aim, or `PlannerAimPanPerDegree` (0.9) a degree, eased under `PlannerAimPanMost` (40) as n/(1 + (n/40)³)^⅓. The speed goes as s(1−s)³, peaking a quarter of the way: smootherstep's slow start read as lag ("the flip into melee aiming does not have to be so gentle"). A pan ends at rest, with no float and no rate cap. Backing out pans back to the pose the menu opened on and gives up the picture; the stick walking first gives it up at once.

**A commit rides the pan.** Breaking the move off would make it twice (rule 9), so the director offers the driver the pan's rest (`BattleAim.Lead`, `CameraDriver.Offer`): the sequence rides it to its end (`Riding`) and its first plan starts there, with the pan's way remembered as an orbit's.

**Tests.** `StartEarlyTests.Aim.cs` (`TheAimShowsEveryBlowFromTheSide`): over the scripted fights attacker and target seen from every pose, every pose 45° to 90° round on the menu's side, none past 14 units; the bot never moves the cursor, so each menu is played again by hand, cursor to each target and back and backed out: no cut, every pan within 40 ticks, each target's pose the same when the cursor returns, backing out ending where it began. Each blow's attacker is also aimed at every other body alone, friend and foe, and every pair has a pose seeing both. `camera plan` prints a line an aim.

## 13. Plugging it in

What the new camera connects to, which slice 9 will rework.

- **Where it's stepped.** `BattleDrawing.Direct` is the only call that moves the director (`frame.Camera = Director.Step(_composer, frame)`), signalling a cut if `Director.Camera.Cuts` rose. `BattleDirector.Step` hands over to the planner's three when `Tuning.Planner` isn't 0; the camera can't be chosen at construction, since the director is built before `GameSession` sets the tuning and `BattleDrawing.Tick` re-applies it every tick.
- **The switch.** `CameraTuning.Planner`, an int that `CameraTuning.Parse` sets by name, so `--battle-camera enhanced,Planner=1` works in the game, `camera replay` and tests. A `CameraStyle` would be the wrong lever: the director never reads it.
- **The stick.** In a live turn the battle reads every stick through `Battle.StickLook` on B's `FollowCamera` (`CombatCamera.Hand`), which the new camera writes.
- **A cut on screen.** `BattleDrawing` calls `FollowCamera.Cut()` and `Game.Combat.cs`'s `SyncBattle` resets Godot's physics interpolation on it (`TakeCut`).
- **F3 and the log.** `CameraIntentView` draws `drawing.Enhanced.Intent`, which the new camera fills; `CameraLog` writes `battle.driver` and `battle.follow` beside the old blocks.
- **The tests divide in two for slice 9.** `StartEarlyTests*.cs` read the director through `Run.Watch.Trace`. What the player sees, which any camera must pass: every result seen as it strikes, none after a later turn opens, never at rest for a second while watching, rates and accelerations within the caps between cuts, no overshoot, the eye above ground, a turn opening on its own shot, and the battle the same whatever the camera (`TheScriptedFightIsTheSameBattleWhateverTheCamera`). The old camera's insides, which go: `StartEarlyTests.Watching.cs`, `.Churn.cs`, `.Walked.cs` and their kind (`ChurnMeasure`, `GoalSteps`, stops, the quiet, `Lower`). `EnhancedCameraTests`' mover tests and `BattleComposerTests` stay.

## 14. What's left: the open slices

[The roadmap's table](roadmap.md#the-battle-cameras-slices) has the order, what each waits on and its status; this is why each is there and what done looks like. Each is one job for one run, ending with the fast suite passing, the game, editor and CLI building, this doc corrected and a commit. The figures are an audit's over the eight tapes of Nov 30 and Dec 1, from before the rail (slice 13), unless said to be the six tapes' of Dec 4, which were recorded on the rail under the worker.

**The order, and why.** On the six tapes of Dec 4 the camera pleased, no strike's target went unseen in 187, and the faults found had one cause: a plan landing late. An extension that landed 22 ticks on with a cut as its first transition was refused and planned again for one moment (`201451`'s 7210 to 7467, the camera out, in and out again with two attackers outside the frame; `200421`'s cut at 305 likewise), on a fast machine. A slower one lands every plan later. So the search was first made small (16 and 17) and cheap (19, near first and due before its first strike), then asked for the whole sequence at once (21, built: no horizon, no extensions, a late plan finished from where the camera is), and the nets for a strike unseen made one (15, built: section 10's net), and the driver was put in parts (18, built), and no move is begun that the turn's opening would cut off (22, built), and a result with no line priced by the side it's seen from (23, built), and a cut priced by what it lands on (14, built). Nothing is next until the user has played the Pictures slices since 19; two attackers are still hidden, neither for want of a cheaper cut.

**18, the driver in parts** (built). Strings no longer drive behaviour (`PlanReason`, `DriverCut`), the measuring lists are a log absent unless asked for (`CameraDriverLog`), the plan in place and what rides with it are replaced whole (`Place`, `Reshape`), and the files are split by job (section 15's table). Proved exact on the nine tapes searched at once (207 plans traced by the replays and 390 by the plan reports, 5,428 lines of plan report, 103,813 ticks of log, and the replays' plans with no log asked for) and the scripted fights' 114,586 poses at once and stalled, part by part.

**22, no move the turn's opening would cut off** (built). Twice the user had remarked on a small zoom between turns: `200758`'s 10958 to 11047, where a sequence's one moment was a wolf's approach, the aim set off across 31 units at up to 25 units a second on a move needing 152 ticks with 82 to go, and the opening's cut ended it; and `202340`'s 14120, a move of 88 ticks into a lull's take cut off 37 ticks on. Now neither is begun (section 10): at 10966 the camera orbits slowly from the aim's pose (3°/s) till the turn opens, and at 14118 take 1's pull-out runs on. Searched at once on the nine tapes, 25 moves are no longer begun, every one setting off on the tick the turn could first open; no strike's picture moved, `214758` 5074's reversal went (it was one of them), 681 ticks at rest became 689 (the slow orbit setting off from rest where a sequence's only move was stopped, `200421` and `200758`). `AMoveTheTurnsOpeningWouldCutOffIsNotBegun` holds it over the scripted fights.

**23, a face for a result with no line** (built). The user, of a healing potion watched from behind (`195247`, 9551): "it might be worth considering choosing a camera angle for receiving positive effects that looks at the front of characters." Section 8's face term: of 21 lineless results on the nine tapes, behind 11 to 8, side 9 to 12, front 1 either way; none comes to the front, since a degree of face costs a degree of turn. If the user wants fronts, it is the term's weight over `ChainTurn` or a widening for it, both nearer to asking for a shot.

**14, a cut priced by what it lands on** (built). Rule 7 as the user read it on Dec 3 (section 2): section 9's cut term, a wider cut holding what was shown 150, a like angle 400, one reading as the opening 800, with the net's own test of wider. Searched at once on the nine tapes it adds one cut, `200758` 14235 (6.0 to 12.2 units, 15° round), showing Wolf 6's wind-up on Brenna at 14348; nothing else moves. `200758` 6391 (no kept take sees Wolf 4 behind Abrecan) and `194658` 5249 (seen striking, its wind-up mostly not) stay hidden at every price tried. The scripted fights' cuts and reversals are unchanged.

**20, code run for the first time.** In a session's first battle about 57 ticks pass 16.7 ms, each the first run of some path (the first plan, the first opening, the battle's second tick); replayed warm, 3 or 4 do. A short plan made while a battle loads, or ReadyToRun for the core ([releases](systems/releases.md)). Only if the user still feels a hitch early in a first battle.

**9, deleting the old camera**, on the user's word that they prefer the new. `Planner=1` the default under Start Early, then the switch gone; `BattleDirector`'s shot making, `BeatShots.Find` and `FindStop` but what the composer's two questions need, B's `Decide` and all under it, and their tuning (about 7,000 lines and half of `CameraTuning`'s values). Keep `CappedMotion`, `Shot`, `Lens`, `ShotJudge`, `SightLines`, `ShotFraming`, `CameraScene`. The baselines go (`SightGraded`, `TakeDistanceFromStruck`, `Float`, `PlannerMemoryWatched`, `TakeWalkFramings`, the follow camera's three), and the exact savings stop being switches (`PlannerSightMemo`, `PlannerRefuseFirst`). The tests divide as section 13 says. `out/camera-restructure/d12/inventory.md` lists the old camera's mechanisms. This doc and the explainer fold into cameras.md. It isn't yet a clean cut even under `Planner=1`, where B's `Decide` still has the picture whenever none of the driver, the follow camera and the aim takes it: the player's hand on the camera (R or its stick), the shot held while a menu is open, a throw's aim and the area reticle's (`AimCursor` is null for both), the opening's hold while the character stands (`TurnShot`), and the tick `Motion` is made from `Decide`'s goal, which every branch of the new camera waits on (the intro and that first pose are slice 24's). Each is moved as it is or replaced before `Decide` goes. The mover's caps for those shots come from `Mode`, which only the director sets, so they differ under Original turns today.

**24, a battle begins on its first shot** (built). The user, on `085246` at 390: the camera starts in one place as combat starts, then cuts to a more standard one as control is given. Under `Planner=1` the intro was B's (the driver kept out of `CombatState.Intro`): for a party member's first turn its push in onto its own turn shot for 60 ticks, then the opener's cut at drawn tick 62, 3° to 20° and 2.5 to 4.3 units of eye, 8.6–9.6 to 8.0 units back, on all eight such starts of the twelve tapes of Dec 4 to 6; for an enemy's, B's "an AI's turn, planned", then the driver held still up to 12 ticks before its first plan. Now section 10's start: the eight open uncut on the same pose the opener cut to before (with no turn paid the band's costs pick the same side), the eye's largest step from drawn tick 2 to 90 at most 0.03 (0.07 on `085246`, the follow camera after), and the four enemy starts are each their first plan from drawn tick 6 to 8. Searched at once on the twelve tapes, against the tip before (`7ab29fff`): the party starts move no strike; the four enemy starts shift the plans' dice (`Fork(Plans)`, section 10's trap), moving 15 strikes on those tapes, `200421`'s net's cut at 306 gone, a new net's cut on `215057` at 3861 (7.1 to 9.7 units, 91° round, the aim kept in frame, Brenna seen struck at 3891), 14 to 23 fewer ticks at rest on each of those tapes, the driver no longer held still while its first plan is made (957 to 879 in all), two more moves not begun (32 to 34); hidden attackers (the same three), reversals (one) and targets unseen (none) unchanged.

**10, the original turns.** Camera: Enhanced without Start Early is still the old camera's: `CombatCamera.Step` runs `EnhancedCamera` as the whole camera there, and the director is never stepped (`BattleDrawing.Direct`). Only a Custom preset reaches it, since Start Early forces the enhanced camera and the Original preset has the original's. So slice 9 can't delete the old camera till this is built: the new camera's work brought to the original turns, on the user's word (Dec 6). Stepped live, as they are now, the original turns know little ahead: an AI's target and its walk's corners as its turn begins (`StepAI`), the result only once it has turned to face (`ExecuteAction`, which rolls it; a party member's commit the same), and never how long a walk takes. But the rules run tick for tick in the same order under either setting, and the recorder and composer are made for every battle. So the design: under Camera: Enhanced the original turns are drawn from the recording too, the battle run ahead till it waits on the player as under Start Early, with each action beginning as the one before ends, as the original draws them. The timeline is then whole, and the opening, the follow camera, the aim, the planner and the driver film it as they are, with no forecast written. Done looks like: every frame drawn under Camera: Enhanced with Original turns is that tick's recorded frame but for its camera, and Camera: Original with Original turns is stepped live as it always was. Unproven till built: that the composer draws one action at a time exactly as recorded (its sounds, one-offs and A's fast-forward among them). The slice's other half, the planner asking the composer to delay a result it can't reach, is dropped on the user's word the same day: no tape's fault was for want of time. `out/camera-restructure/d06/s10/diagnosis.md` has what runs there today, member by member.

**Not slices, the user's to ask for**: the side-on follow's strength, the follow camera's numbers, a throw's aim and the area reticle's shot (section 16). A one-moment plan judged best first is left out: under the worker a search costs the main thread nothing, and few plans cover one moment.

## 15. How to work on it

**The code.** In `src/HBHT.Core/Combat/` unless said. Every number is in `CameraTuning` (`Moment…`, `Take…`, `Chain…`, `Float…`, `Planner…`, `PlannerOpen…`, `PlannerAim…`, `Follow…`, `Sight…`).

| File | What |
| --- | --- |
| `BattleComposer.Timeline.cs` | The timeline, its version, `BodyAt` and the frozen table |
| `CameraMoment.cs` | Arcs and moments |
| `CameraTake.cs` | Takes, base poses, moves, instants, the dice |
| `CameraScorer.cs` | The scorer and the sight test (`CameraArena`) |
| `CameraPath.cs` | The path between poses and the soft landing |
| `CameraChain.cs` | The chain's records (`ChainStart`, `CameraTransition`, `ChainTake`, `CameraChainPlan`), `Plan` and `Assemble` |
| `CameraChain.Cost.cs` | A transition and its terms, from the start and between candidates, and the paths they're priced along |
| `CameraChain.Candidates.cs` | Candidates and groups: made, judged cheaply, widened, thinned |
| `CameraChain.Planning.cs` | The search (sight, the path backward), finishing, hurried plans, `HBHT_TRACE_PLANS` |
| `CameraDriver.cs` | The driver's state and its tick (`Step`), `PlanReason`, `DriverCut`, `BridgeKind`, the plan placed (`Placed`) |
| `CameraDriver.Drawing.cs` | Drawing a tick, bridging, a take run on |
| `CameraDriver.Scheduling.cs` | The net, the battle's first plan from a free start (`Open`), plans begun, searched apart, due, hurried and landed, where a plan from the mover starts |
| `CameraDriver.Opening.cs` | The opening's choice, kept for the turn; the intro's push in onto the battle's first (`Intro`) |
| `CameraDriverLog.cs` | What the driver gathers for measuring, when asked |
| `CameraOpening.cs` | The opening shot |
| `BattleFollow.cs`, `../Cameras/EnhancedTrekCamera.Destination.cs` | The follow camera and the destination |
| `BattleAim.cs` | The aim's poses and pans |
| `BattleDirector.cs` (`Step`, `PlayerHasStick`) | Who has the picture, the battle's intro among it |
| `../Recording/CameraLog.cs` | `battle.driver`, `battle.follow` |
| `src/HBHT.Cli/PlanReport*.cs` | `camera plan` |

Tests: `tests/HBHT.Core.Tests/Camera{Moment,Scorer,Chain}Tests.cs`, and `tests/HBHT.Rom.Tests/StartEarlyTests.{Timeline,Planner,Begins,Follow,Held,SideOn,Aim}.cs` over the scripted fights. The scripted fights are deterministic, so a number that moves is the camera's doing; their asserts stop at the first failing fight, so soften them when surveying.

**Reading a tape.**

- *What it would do now*: `dotnet run --project src/HBHT.Cli -- camera plan <tape> --chain --battle-camera "Planner=1,…"` prints each sequence's moments, the driver's plans and the dry chain, a `watch` line a strike beside a `chainwatch` line, a line an opening and an aim, and totals. Add `Name=value` to try a number.
- *A log a tick*: `camera replay <tape> --same-path --log --log-as <name> --battle-camera enhanced,Planner=1,…` writes `segment-01.<name>.jsonl` beside the tape. Copy the tape's folder first. `--same-path` matters: the stick is camera-relative, so a plain replay under a changed camera walks the player elsewhere and the battle diverges.
- *The dry chain is the driver's planner asked for a whole sequence at once*, with no memory of the way the camera came. A fault in `watch` and not `chainwatch` is the driver's: its start, hurry or bridge.
- *The tuning a tape was recorded with* is in its header; a default changed since must be given. Every tape up to Dec 1 replays with `--battle-camera enhanced,Planner=1,FollowDestinationCircle=0.35`; later tapes carry it. Tapes recorded pumped (every tape before the six of Dec 4) replay to the bit only up to `1c3cfcda`, the planner they were played under gone since; searched at once (`--same-path`, `PlannerThread=2`) they read the same as there. Tapes of Nov 30 replay to the bit only up to `0eeae09a`, those of Nov 29 evening up to `fc77e522`.
- *A tape recorded under `PlannerThread=1`* replays plainly to the bit by its plans' landings: the six of Dec 4 did as recorded, eye and yaw the same as the live log on every line, so a replay's log a tick is what the user saw. Since the fix to a dead body's fall (`95c47f6d`), `195247`'s schedule parts from its tape's at 7350, its camera still matching; the other five match throughout. Read them under mode 1 as recorded; `--same-path` under a changed camera as before.
- *Counting hidden attackers*: use `out/camera-restructure/d04/w/w_plan.py`. The earlier rounds' copy dropped every `watch` line with `source out` (the attacker outside the frame), so their counts are low. The totals also skip ticks the log marks `has=control` while the driver draws a committed action (about 3,100 on the six tapes), and the dry chain prints no sequence there (a potion's result among them).
- *Build `src/HBHT.Cli`* before a tape run after changing a default; `--no-build` after a test run runs the CLI's old core.
- *A match in yaw isn't a match in picture.* Compare the aim and distance to the target too, or draw it (`--chain-json`).
- *Wall time*: one replay at a time on a quiet machine, fresh and warm, with `DOTNET_TC_CallCountingDelayMs=0` as the game runs. Agents benching side by side triple every figure.

**The scripts** of each round are in the gitignored `out/camera-restructure/`: `d01/` (the notes of Dec 1 against the logs; `final/runall.sh` for the eight tapes' logs and plan reports; `hitch/s/w_totals.py` for cuts, rests, reversals and hidden attackers beside the dry chain's; `perf/` the planner diagnosis and `bench.cs`); `d03/` (slice 11: `runall.sh`, `same.py`, `bench.sh`); `d03b/` (slice 12: `rerecord.sh`, `samerec.py`, `bench1.sh`); `d03c/rail/` (slice 13: `runall.sh` over the ten tapes, `stats.py`, `rest.py`, `uncounted.py`, `mended.sh`, `landed.py`); `d04/s16/` (slice 16's proof: `runall.sh` over the sixteen tapes searched at once, `fights.sh` over the scripted fights, `same.py` plan for plan and tick for tick); `d04/` (the six tapes of Dec 4 read against their notes: `notes-1204-watching.md`, `notes-1204-turn.md`, `w/` and `t/` their scripts). `d23/notes-190122.md` and `d24` hold the first rounds' readings. `HBHT_TRACE_PLANS` writes every plan's work; `HBHT_TRACE_CHOOSE`, `_SUM` and `_MEMORY` trace the rest.

**Working with agents.** Tapes become rule changes the user approves, then briefs from the rules, never note by note. One slice an agent, starting with `git merge --ff-only <tip>`, `HBHT_ROMS` set to the checkout's `roms`, no junctions; copy its scripts out before its worktree goes. A diagnosis-only run before a build has paid twice. An exact slice proves itself by the same chain at every plan (`HBHT_TRACE_PLANS` diffed); a slice that changes pictures lists each strike before and after, measured on the merged tree. Don't patch the old camera to make a comparison fairer. A bridge between two mechanisms, a carried value or a flag, is another patch; the clean wins have been a mechanism removed or information already there used. No camera items in `docs/user-checks.md`: the user judges feel from their own recordings.

**The test host's crash.** `dotnet test` sometimes dies with exit code -1073741819 and 0 failed. It's the user's machine, which they're replacing: run it again. The same fault can show as a `StartEarlyTests` test failing on an exception its code can't throw (a `NullReferenceException` in `BattleComposer.Index` or `Slowest`, a dictionary's "concurrent update" in `Bring`), a different test each run and none when the class runs alone; `TheTimelineForetellsWhatIsDrawn` was one, which runs no planner and so no second thread. The only thread but the game's is a plan's search, which reads frozen tables (`FrozenField`).

## 16. Open, known wrong and waiting on the user

**Known wrong or unchecked.**

- `202340`'s 3339 under the worker (a late plan from the mover, its takes chosen from the old pose, the attacker's wind-up 93% unseen): since slice 21 its first take is chosen from where the camera rests as it lands; its later takes are still the ones searched from the old pose. Unchecked on that tape since (a Dec 4 tape not among the nine measured).
- Since slice 24, on the twelve tapes of Dec 4 to 6 searched at once: 3 attackers hidden of 353 strikes, every target seen, 2 cuts while watching (`200758` 14235, the chain's; `215057` 3861, the net's, new on the dice), 1 reversal, 879 ticks at rest, 34 moves not begun; every battle's first turn of a party member's (8) opens uncut. Before it, on the same twelve: the same hidden and reversal, 2 cuts (`200421` 306 for `215057` 3861), 957 at rest, 32 not begun.
- Since slice 14, on the nine tapes searched at once: 2 attackers hidden of 256 strikes (`194658` 5249, `200758` 6391), every target seen, 2 cuts (`200421` 306, the net's, 8.2 to 14.0 units; `200758` 14235, the chain's, 6.0 to 12.2 units and 15° round, the aim kept in frame), 1 reversal (`214311` 6168), 695 ticks at rest, 25 moves not begun. Paced under the worker (measured with the pitch band at 10°, where 14235 landed at 9.9 units; the band changes nothing else at once): the same two cuts and reversal, 1,043 ticks at rest and 6 of 200 plans hurried, against 1,026 and 6 for the baseline (`ChainCutWider=1,ChainCutOpening=0`) that run; 25 moves not begun either way. `182209` paced is the same under both: the net's cut at 5626 and the reversal at 5667, since the chain plans no cut there for the pricing to change; that reversal is the plan behind the net's cut setting off, the driver's, not the chain's price.
- Since slice 23, on the nine tapes searched at once: 3 attackers hidden of 256 strikes (the same three), every target seen, 1 cut, 1 reversal, 689 ticks at rest; the face term costs about nothing (the plans' work 28.51 million against 28.76). Paced under the worker, the same cut and reversal, 1,023 ticks at rest and 5 plans hurried, against 1,024 and 5 with the term off that run. Since slice 22, on the nine tapes (the six of Dec 4 and three of Dec 5): searched at once, 3 attackers hidden of 256 strikes (`194658` 5249, `200758` 6391 and 14348), every target seen, 1 cut (`200421` 306, the net's, wider), 1 reversal (`214311` 6168), 689 ticks at rest, 25 moves not begun; paced under the worker, the same cut and reversal, 1,012 ticks at rest (1,080 for the baseline that run), 4 of 202 plans hurried, 23 moves not begun, every strike the driver checked seen. `182209` (Nov 30) paced under the worker: the net cuts at 5626 for Brenna struck at 5656 (drawn 5482 for 5512), 7.3 to 9.1 units and 86° round, the aim kept in frame, and a reversal follows at 5667 as the plan behind the cut sets off. The path repairs avoided the cut before slice 15; slice 14's pricing doesn't reach it (above). `201451`'s 7210 to 7467 is one five-moment plan landing in 16 ticks, one pull-out orbiting one way, Goblin Scouts 7 and 4 fully seen at 7330 and 7419.
- Attackers hidden, on the six tapes of Dec 4 as played: 6 of 187 strikes. The dry chain hides `195921` 7116 and `200758` 6391 and 14348 too. Earlier rounds' counts were low (section 15); named then and not recounted: `201640` 2636, 5456, `202340` 3259, `180223` 6839 and 10358, `181708` 6434 and 6523, `182209` 5656.
- Reversals while watching, Dec 4: `195921` 10155 (one plan's slow drift, then a 60° orbit left) and `201451` 7409 (slice 21's case); one cut, `200421` 305, 115°, a first plan that landed late with a cut first and was planned again for one moment. Named before the rail: `200839` 9535, `201640` 1895, `202100` 396, `202340` 1421, `181708` 6425, `182209` 5647.
- Ticks at rest while watching, Dec 4: 1,185 over the six tapes, 748 keeping the pose while a first plan is made (a median 6 ticks into a sequence, 57 at most) and 423 in a take with nothing being made.
- A slow machine: a plan from the mover is due before its first strike and hurried then (section 10). Whole-sequence plans cost more: paced on the nine tapes since slice 21, a four-moment plan landed in a median 10 ticks, five in 14.5 (at most 16), six in 20 (at most 28), and searched at once the most work a plan counts is 1.3 million, against 1.1 before; 5 of 201 plans hurried. A slow core lands the long ones hurried. Before slice 21, paced under the worker over the six tapes of Dec 4 on a busy machine, 5 of 148 plans were hurried (7 pinned to one E-core): first strikes 40 to 45 ticks off, a lull, and two plans planned again after a late one; a four-moment plan landed in a median 8 ticks, at most 16 (E-core 12 and 20). Cuts 1, reversals 0 (E-core 1) and 793 ticks at rest (E-core 921), against 1, 3 and 1,185 as recorded. Hidden attackers under the worker are unmeasured: `camera plan`'s `watch` lines come from its own replay.
- The driver's bridges join at the limits, not softly; the hold onto rest as a turn ends passes the watch's acceleration (`181708` from 3546); something other than the plan moves the pitch at `182209`'s 7396.
- The follow camera: a run at the lens turning into a circle turns the view back once (`180223`, 3134); a tight circle's first second comes round at up to 60°/s; the boom cut short against a wall (`181708`, 6615); an unexplained reversal in the scripted circling (2350); and against the ground going downhill: `195247` 2544 to 2640, the arm from 8.0 to 1.8 in half a second as the slope lowers the pitch, then out again at only `ArmOut` 2.5 units a second, so the eye is at her feet for about four seconds (the user: note it, nothing to do for now).
- The aim: 175° in 53 ticks between two wolves (`182209`, 2985).
- Never exercised: a party member acting twice running in a scripted fight; an enemy's start in a scripted fight (all five open on a party member's turn, so `CameraDriver.Open` is proved on the tapes only); a wind-up on the path between takes (judged by the frame alone).
- A battle begun by an enemy shows the original's camera for its first five to seven drawn ticks, under the fade's black, then cuts into the first plan (section 10, the battle's start). Unjudged by eye.
- The composer: an A press can carry a target past its reaction; after a skip a body can be drawn a tick off `BodyAt`'s forecast, cause unfound.
- A cut's physics-interpolation reset is unjudged by eye.

**Waiting on the user.**

- To play the Pictures slices since 19 together, the run of them built (21, 15, 22, 23 and 14); a slice is played on its own only where it might break something or a later one needs its tapes (their word, Dec 5). What's theirs to judge in it: whether a potion or a self-cast seen from the side is enough or they want its front (section 8's face term, which buys none); whether the chain's wider cut reads as a turn opening (section 9; `ChainOpeningNear` prices more of them out); and whether the wait before a turn looks idle now that no move is begun once every hold has passed (slice 22, up to 386 ticks of slow orbit on the tapes). The tight shot on a missile's result that the old camera had is missed a little and left out on their word (Dec 4: a run of goblins' shots would be too many cuts).
- Whether the side-on follow should be stronger. The one number can't go further (section 11); telling a deliberate side-on walk from weaving would be a new term, the stick held still against swinging. They said it feels good as it is.
- The startup line: if theirs says "NOT optimized", or the call counting delay is unset (a run not through `tools/godot.ps1`, or an export), the hitch's first fix isn't reaching them.
- `FollowDestinationForget` (0 is the calmest circle, but a run at the lens after a pause waits 1.2 s); float's amount (`FloatTailMost`, `FloatShare`); openings that barely change the picture; how strict "most" is (4 of 7); a throw's aim (`PlannerAimThrown`); the area reticle's 55° shot against rule 8; how wild the random candidates are; whether a watched shot may ever rest (one number, the take's move amount); a high travelling move between two far subjects, which would be a kind of take, not a patch on the mover.
- Whether they prefer the new camera (slice 9).
