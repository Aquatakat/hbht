# The enhanced battle camera

The reference for the enhanced battle camera, a finished system: the owner's rules (section 2) and design (section 3), then how the timeline, moments, takes, scorer, chain, driver, follow camera and aim make them true. Fixing a bug here means keeping the pictures as they are; section 15 says how to prove a change doesn't move them.

## 1. What it is

The camera of every battle drawn from its recording: under Combat Turns: Start Early, whatever the Camera setting says, and under Camera: Enhanced with the original turns, drawn one action after another (section 13). Camera: Enhanced is the options' setting on the Enhancements page ([pause menu](pause-menu.md#options)); Camera: Original with the original turns is the original's own combat camera, stepped live ([cameras](cameras.md#the-combat-camera-processcombatcamera)), and what's shared with it, the stick read against the camera shown among it, is in [cameras](cameras.md#the-enhanced-battle-camera-camera-enhanced).

Plans are searched on a worker (`PlannerThread` 1, the default and what's played).

## 2. The rules

In the owner's words. A rule's number is its name, which the code and docs cite, so a rule keeps its number when it moves between ranks. There is no rule for the wait before a turn (a reading below).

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
9. A move does not slide past where it's headed and reverse direction in order to reach its resting point.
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
25. Consuming a potion should be framed at the consumer's face whenever reasonable.

**Under the original turns.** For Camera: Enhanced with the turns drawn one action after another, and for that setting alone: one thing happens at a time there, and there's time to watch it. Everything above holds there too. These rank with and override the preferences section.

22. I watch an action from its beginning, not only its outcome. The camera follows whoever acts as they first move.
23. All walks are watched whether or not they end in a blow.
24. A couple of steps is not a walk. A small total movement that can be framed by the shot's picture uses the shot's picture.

### What the user has said a rule means

The readings the code implements, each one the owner's, kept where a rule could be read another way.

- **The list holds what every shot answers to, never a shot.** A sentence drafted for rule 13 (a walk-then-strike shot framed on both ends and closing in) was declined: "the overarching rules can't micromanage." So the close-in takes (section 7) are only candidates the scorer weighs with every other; nothing makes the scorer prefer one.
- **Rule 7: what a cut must never look like is rule 17's opening**, a party member framed in the middle at the opening's distance, idle. The planner may cut to a wider shot for a strike it can't travel to in time; a cut to a similar angle is still avoided, and rule 12's "cuts only if" is read the same way. The chain prices a cut by what it lands on (section 9).
- **Rule 9 is the overshoot, not a change of direction**: a camera carrying more speed than it can brake from, so that it would "swing past its target position slow to a stop, and then need to move back". A take's slow move left or arrived into the other way isn't its business. The chain prices the overshoot alone (section 9).
- **Rule 21 is about what's drawn, not what collides.** Every battle arena's ground stands in a tub of plain collision walls far taller than anything drawn, which can't be told apart by kind or slope from small objects in later arenas. So what the camera keeps clear of, and what hides a body from it, is the drawn world, and collision with nothing drawn at it is nothing to the lens: "let the camera escape its tub" (section 8).
- **Rule 17 turns the opening toward a far enemy on purpose**, the bet being that a shot always the same shape reads where a nearer one didn't.
- **Rule 17 with no enemy on the field** looks to where the reserves still to come will spawn, as it would to enemies on the field (section 11). Under both turn settings.
- **Rule 2's 60° a second** is for coming round from a run at the lens alone; ordinary following stays at `FollowTurnMost`. The camera never cuts while the player walks.
- **Rule 19's float is for watching only**: "I'd keep the floatiness away from any type of targeting." The follow camera keeps trek's settle.
- **Rule 25 applies under both turn settings.**
- **Rule 22's beginnings are for the original turns.** Under Start Early aiming for outcomes is the pace expected; drawn one after another, catching an action late is "a clumsy omission". The camera doesn't go on to the next action early and wait there: a draft rule for that was taken out, and when the camera leaves a take is the one mechanism both settings share (section 9).
- **Rule 23's "frame the start, frame the end, tween the camera"** is a candidate the scorer weighs (the close-in, section 7), not the rule.
- **Rule 24**: the jitter feared from following a goblin's couple of steps is held by `MomentWalk`; what the camera does with a step under a shot is what to keep.
- **The wait before a turn** has no rule. Drawn one after another the lull gets no take of its own (section 6): a push in on whoever was last struck, just before the turn's cut, read as peculiar.
- **The follow camera's pull toward enemies is left as it is.** It wasn't what turned the camera; rule 20 changed what the camera chases (section 11).

**Answers of Nov 28 that still stand:**

| Question | Answer |
| --- | --- |
| Whether a watched shot may settle (rule 4) | "I'm kind of afraid of what it might feel like if the camera ever stops moving"; a version with every shot still "was so strange". So every watched shot is a slow move between two framings. |
| Two results too close to travel between | A wider shot that holds both first, then delaying the later result, a cut last. |
| Enemies still walking in the player's turn | A nudge, a tad stronger than the pack's: "we don't necessarily need to see everyone moving everywhere, but it would be weird to not see them at all and not know where they've stopped." |
| Random candidates | Either way: "a more limited set of random choices [...] might make for some interesting choices. Or it might end up looking weird." |
| How far ahead the camera may know | "Always having the entire schedule always available to the director." |
| Targeting | Small, simple, and of little consequence to the rest. |

Earlier words that still stand: high shots looking down are unwelcome; the same slow rotation every enemy turn gets "uncanny"; reserves walking on are fine seen at a distance; players steer correctly by instinct whatever the camera does "unless it's whipping around at an unreasonable speed".

## 3. The design

The owner's.

**Scored candidates, chained.** Finding a goal shot by fixed rules "backs itself up into a corner and we end up with a situation where it's forced to do a 160 degree pan immediately". Instead each shot wanted gets a handful of candidates, some random, scored on:

- which actors are visible;
- actors hiding other actors;
- actors hidden by terrain;
- how much a given angle suits a given kind of attack;
- how easy it is to move from this shot into the next one, and the ones after that. Done right, the camera gets a "rail" chained through every shot from one player-controlled section to the next.

**Following a party member.**

- *A nudge, not a magnet.* Shots shouldn't force a targeted enemy into the frame. The pull is "an adjustment that slides that way while the camera is already moving". With only a nudge at stake, the cone that picks a target can be wider.
- *The opening cut is where enemies get framed.* A hard cut into a party member's turn is free to be aggressive about it.
- *The camera follows a point ahead of the character*, on a smoothed, delayed leash: fully out after about two seconds of running, returning gently to the feet as they stop, with a speed limit. On a quick reversal it stays where they were facing for a moment, then slides under their feet to the new heading. It never leaves the range the character can still walk this turn: "most hard runs are going to be to the edge of that radius, after all."
- *A long settle.* The camera needn't be at rest when the stick stops. Five seconds or more is fine.
- *A pack is one target.* "If we're not looking at the far edge of a group of wolves, that's probably fine." As the character approaches, the target bends toward them, elastically, inside the pack's radius.

**Aiming a blow.** The ideal shot is 45° to 90° behind and to the side of the character, best in the middle. The entry should move 30° to 50°. The camera's move stands in for a menu: once a shot is chosen for a target, it's that target's until the player backs out or attacks.

## 4. The shape of it

Four states, by who has the stick, each with one thing that decides the picture. `BattleDirector.Step` hands the picture to the aim, the follow camera, the intro and the driver in that order; whoever doesn't take it leaves it to the turn's hold (`BattleCamera.Hold`). It films every battle drawn from its recording (section 1).

| State | When | Decided by | Section |
| --- | --- | --- | --- |
| **Watching** | No turn of the player's is open on the screen, from a commit to the next turn's opening. | The **driver** (`CameraDriver`): a chain of takes through what's scheduled. | 5 to 10 |
| **Opening** | A party member's turn opens, through the tick they first move or turn. | `CameraOpening`'s one shot, held by the turn's hold. | 11 |
| **Mine, free** | The player's turn, from the first move. | The **follow camera** (`BattleFollow`): trek's camera with the battle's numbers. | 11 |
| **Mine, aiming** | Targeting a body. | The **menu** (`BattleAim`): one pose a target, fixed while it's open. | 12 |
| **Hand, and the rest** | Orbiting with R or the camera stick; the menus; a throw's free cursor; the area reticle. | The **turn's hold** (`BattleCamera.Hold`): the original's shot under the hand, the pose shown held in a menu, the reticle's shot panned into. | 13 |

Who has the stick is by what's drawn, not by the battle's run-ahead: `BattleDirector.PlayerHasStick` is true when the battle waits on the player (not for its end), no turn of theirs waits to open, `composer.Pending` is null, and the drawing has reached it (`CaughtUp` or `AtPresent`). The composer's `Live` isn't used: it is wrong at a battle's first turn (scheduled without opening) and its last blow (never closed). The hold runs only while the player has the stick, so a battle's first turn is held as any other.

Shared by all: **one scorer** (section 8), **one sight test** (`CameraArena.Showing`), and **one mover**, `BattleCamera`'s `CappedMotion`, which each of the four puts on the pose it shows with its speeds (`CappedMotion.Take`, or `TakeStep` from the step it made) so the next owner goes on from there with no jump.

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

`BattleComposer.Timeline()` returns a `BattleTimeline`, everything to be drawn from now to the player's next turn with drawn ticks, and changes nothing the composer schedules or draws. It lists a `ScheduledAction` for each action with a drawn start the drawing hasn't retired, in drawn order: its walks (a body's centre moving, so a push, a flight or a reserve walking on counts), results, flights and standing cues. The player's open turn isn't listed; once they commit it is.

What the camera relies on beside the list:

- `BodyAt(body, drawnTick)`: where any body is drawn on any tick to come, stepped by `Move`'s own rule, so it matches the drawing; null for a tick passed or a body gone.
- `TurnOpensBy` is **a lower bound only**, from results alone: the exact tick the turn opens isn't known till it comes, so the last take simply runs long (section 10's `TooLate`).
- `OneAfterAnother`: whether the actions are drawn one after another (the original turns, `BattleComposer.Overlaps` false), **the one fact the camera branches on** for the original turns (section 13).
- `TimelineVersion` rises only when an entry, the ending, completeness or a body's place differs from what was said. An A press or Start (`Forward`, `Release`, `SkipWalks`, `SkipHold`, `FastForward`), a rare catch-up (`Resolve`, `BringBehind`, `Snap`) and the player's open turn can move a time already given; the version catches all of them.

**The composer's question isn't the planner's.** The composer spaces results by `BeatShots` (`IBeatFraming`, [combat](combat.md#pacing-beats-and-the-players-wait)), a fixed search of its own over the arena's collision, so the schedule doesn't depend on the planner's numbers, a tape replays under any of them, and there's no loop in which the schedule depends on shots that depend on the schedule. The planner never asks the composer to delay a result.

A caster who is a target of its own spell is drawn onto the part's clock as that part strikes it (`BattleComposer.SelfStruck`), so `Strike` is what's seen for such results too.

**Traps.** Frames the drawing has passed are forgotten (`Retire`, `Forget`), so a place asked for a tick gone comes back null. The composer caches travel times per pair of results and never clears them (`_travels`): a tuning change mid-battle leaves stale ones. How far the rules run ahead is the machine's; a replay takes it from the tape, and a test sets it (`TicksAhead = 97`, `Budget = null`).

## 6. Moments

`CameraMoments.Of(timeline, place, tuning)` is a pure function from the timeline to moments; no camera state goes in. `place` is `BodyAt`, or a frozen table of it (section 10).

**Arcs first.** Each action becomes a `CameraArc` from what's left of it to show from now: a strike whose hold ended and a walk that ended before now are dropped first, so the player's own action doesn't read as an approach. A walk counts from `MomentWalk`. An arc's **reach** is the greatest distance across the ground from a source to its target at their strike (0 for a self-cast or a potion). The scorer uses the reach continuously; the shapes are for reading:

| Shape | Test | What must be shown |
| --- | --- | --- |
| **Close** | Reach up to `MomentClose` | Source and target together at the strike |
| **Mid** | Up to `MomentFar` | The target at the strike and the source in the same take |
| **Far** | Over `MomentFar` | The target at the strike; the source small behind, or in a take before |
| **Approach** | A walk of `MomentWalk` or more, not a flight | The destination and whoever is there, the walker entering the frame for the end of the walk |
| **Many** | Results on two or more targets | Every target at its strike; the source if it fits |

**A flight makes nothing** (rule 13): a fleeing action's walks are dropped whole. The body still hides others and counts as clutter. A reserve walking on with nobody at its end makes a moment only where no other overlaps it.

**Moments from arcs.** Arcs go in order of their landing. An arc joins the moment before only where they overlap in time (its first strike lands before that moment's last hold ends) and in place: together they spread no more than `MomentWiden` times the wider alone, with `MomentClose` as the least. That is `BeatShots.SharesStop`, the test the composer spaces results by, so the camera and the schedule agree what one place is: **keep `MomentWiden` and `MomentClose` with `StopWiden` and `StopNear`.** Arcs that follow one another are separate moments, and the chain decides whether one take covers them.

A `CameraMoment` holds its span, its **strikes** (`CameraStrike`, the hard deadlines), its walks, and its **subjects** at each strike (`CameraSubjects`) with weights: targets 1, sources 0.5, walkers 0.5, and whom a walk is walked at 1. That is whom the walker strikes, where the walk ends in a strike of his own (`CameraMoments.OwnStrike`); only a walk with none falls back to the nearest hostile within `MomentWalkedAt`. Every result to strike from now is in exactly one moment.

**A walk followed** (rule 23, drawn one after another alone; `CameraMoments.Follow`). Each walk of `MomentWalk` or more is a subject from its first step: a subject tick as it sets off, the walker alone at `FollowedWeight`, marked `SetsOff`; and a walk with no strike in its moment has its end's walker at 1 too. A walk into a strike keeps its strike ticks as they were. Through the walk it's the walk term's (section 8), not more subject ticks: a subject tick prices the heaviest body off the middle, which would make the scorer prefer a truck holding the walker in the middle to a take framing both ends, and the list may not prefer a kind of take. The setting-off tick pays `TakeSubjectUnseen` × the weight where the walker isn't framed then, never for where in the frame it is. Under Start Early none of this is made: a walk is a subject at its end or its strikes, the walker at 0.5. **Rule 24**: under `MomentWalk` a walk makes no arc, so no moment, subject, term or candidate.

**The lull.** If the last moment ends before `TurnOpensBy`, a moment with no strikes covers the gap, its subjects the last moment's bodies of weight 1, so there's always a take and rule 4 holds. With `TurnOpensBy` a lower bound, the lull is usually a tick.

**The wait keeps its shot** (the reading of the wait, section 2). Drawn one after another the wait before the turn is long, so the lull is made only where it would be the sequence's only moment (rule 4's slow move); otherwise the last moment's take covers the wait and runs on (`RunOn`, section 10) till the turn opens. Dropping the moment means no take is planned that the camera mustn't travel to, and `TooLate` stays the one rule for moves at the turn's edge. Under Start Early the lull stays.

A sequence's first plan can be empty: the commit opens watching a few ticks before the rules have recorded the action.

## 7. Takes and their candidates

`CameraTakes` (`BasePoses`, `Moves`, `Instants`, `Judge`, `Join`), with `CameraTake` (a `TakeMove`, its start and end pose, span and turn), `CameraField` (the arena, where bodies are and face, and who's on the field) and `CameraDice`.

**A take's span** runs from the later of its first moment's start and now to its last moment's end, and at least `TakeLeast` ticks. In a chain it's held from when the camera arrives to when it leaves, and its move runs on at the same rates outside its span (`CameraTake.Running`), so the camera is always in a move.

**A candidate is a move, not a pose**: a base pose (its start), a kind of slow move and a direction.

| Move | What changes |
| --- | --- |
| Orbit, either way | Yaw, at `WatchTurn` scaled by distance |
| Push in or pull out, turning either way | Distance, with a slight turn |
| Truck, turning either way (a walk in the span) | The aim moves the way the longest walk goes: it starts back along the walk by a share of the walk still to go in the span and arrives on the base aim as the walk ends (`CameraTake.By`), holding after |
| Close in, turning either way | Aim and distance from a framing of the walker and whom he walks at where the take begins to the base pose at the strike (or where the walk stops), arriving as the walk ends |

Every part of a move runs evenly over the whole take, so no take ends at rest, and a take's whole turn is bounded by `TakeSweepMost` and `TakeRateLeast`. The close-in's aim and distance arrive and hold, so it never passes its end framing (rule 9), while its turn runs on (rule 4). Close-ins are made (`CameraTakes.CloseIn`) for one walker's approach into his own strikes from over `MomentClose`; drawn one after another, also for one into a close strike whose walks come to over `MomentClose` in all, and for a take whose span holds a walk of `MomentWalk` or more and no strike (rule 23). They are only candidates (section 2): a wide take holding the whole walk, a truck, or the present take run on answer rule 23 as well, and the scorer chooses by cost.

**Base poses**, for a group of moments (section 9): the pose the camera has; `TakeYaws` even yaws, the two side-on to the first strike's line and the two along it, and the present yaw, each at the `TakePitches`; and `TakeRandom` random yaws within the near window below, at random pitches. The aim is the weighted middle of the subjects at the first subject tick. Each is made at the nearest distance that holds every subject at every subject tick (`ShotFraming.DistanceToHold`, never under `StopLeast`) and at `TakeWider` times that. Keeping the present pose is one of them and needs no rule.

**Near first.** Only the base poses within `TakeNear` of the plan's start yaw are made into candidates for the group beginning at the plan's first moment, within `TakeNearLater` for the rest. The rest of the grid is made only for a group whose near candidates, judged with sight, leave a strike's target or its attacker unseen (section 9): the long swing of rules 3 and 12. Nearly every first take begins close to the present yaw.

**The face's widening** (rule 25). A plan's first group holding a result the face term is asked of (section 8) whose struck faces away from the plan's start eye by more than `TakeFaceBand` is made within `TakeNearLater`, as a later group is. Nothing else widens.

**The dice** (`CameraDice`, SplitMix64) are the planner's own, seeded from the battle's number and the sequence's first action, never the battle's: the rules must play the same whether a camera watches, and a replay makes the same choices.

**What a take is judged at** (`Instants`): its span's start and end, each strike, each subject tick of a moment with no strike, and each strike's wind-up ticks (section 8). At start and end only the eye and pitch are judged. A take's cost is the sum of its instants' terms, the pitch counted once at its most (`CameraScorer.OfPose`); every other term is summed over the instants that pay it. A take with no move isn't a candidate.

**Sight is the cost.** The cheap tests (eye, pitch, targets in frame) run on every candidate; sight is judged only on those the chain keeps (section 9).

## 8. The scorer

`CameraScorer.Judge(pose, instant, arena)`: is this pose allowed for these subjects at this tick, and what does it cost. Costs are in **degrees of turn**, each preference priced by how far the camera should turn to satisfy it. A `CameraInstant` holds the strikes with their arc's reach, the subjects with weights and every body where it's drawn then; bodies that aren't subjects still hide. It returns a `CameraJudgement`: a `CameraRefusal` or none, and the cost as named terms. It writes into the arena's own lists and allocates nothing.

**Refused** (the never-broken rules and physical sense):

- at a strike, the target out of frame or under 4 of 7 points showing (rule 3); and out of frame through its outcome hold as the take's move runs, looked at every `HoldTicks` and at the hold's end (`CameraTakes.HoldRefusal`), since a take's own push could otherwise carry the struck off the screen mid-hold;
- start and end pose the same (rule 4);
- the eye under what's drawn or within `TakeClearance` of a drawn solid surface (rule 21, below), or nearer than `TakeNearest` to its aim;
- the pitch over `TakePitchMost` (rule 8).

**What's solid to the lens** (rule 21). One definition, the arena's drawn world, answers both what hides a body and where the eye may stand: `LensWorld`, copied from the `VisibleWorld` the chunk streamer fills as the battle begins (`Battle.Begin`, `Battle.Lens`) and never changed after, so the planner's worker reads what the main thread does. Solid is what trek's camera calls solid with scrolling counted (`RaycastSolid(scrollingSolid: true)`): opaque draws, lava among them, and the sea round the boat, which the importer draws opaque and scrolling; cut-outs and translucent draws aren't. Translucent scrolling surfaces, level ones only, are kept apart as water, so the eye never goes under one (no arena draws any). Only triangles within `CameraArena.Reach` of the battlefield are kept, in one grid. Collision is nothing to it: the tub of bare walls round every arena's ground neither hides a body nor holds the eye in.

- *The eye's faults* (`CameraArena.EyeFault`): under what's drawn (`LensWorld.Under`: the nearest drawn surface on the vertical line through the eye, up or down, seen from its back, or water above), or within `TakeClearance` of a solid surface (`LensWorld.Nearest`). The nearest-either-way test is what tells a ground above from a sail high over the boat's deck, and the lava island's ground from the lava under it.
- *Along a move* (`CameraArena.FaultBetween`, `CameraTakes.Sweep`): the far end judged in full and the way there for the clearance alone, halved until a stretch's middle stands clear by more than the stretch's reach (`LensWorld.LeastClearance`, a lattice filled as asked) or the stretch is under `SweepStep`, so nothing as thick as the clearance slips between. A take is judged so every 30 ticks of its move, over its span and `PlannerRunOnLook` ticks past it (as far as the driver runs it on before it looks again, section 10). The path between two takes and the aim's pan in are judged the same way and priced at `ChainScenery` (a cut's worth) rather than refused, so a sequence never has no path. A cut has no way between.
- *No rectangle.* Nothing holds the eye to the battlefield's grid: the drawn sight sees the cliffs round an arena, which collision sight lines can't. The grid with its margin (`FieldMargin`, `ShotFinder.Outside`) is only the composer's question's and the turn's hold's. On the boat it would be wrong: the boat stands beside its grid.
- *The ground is the drawn ground.* Collision's ground (`ShotFinder.UnderGround`, `FloorClearance`) is the composer's question's alone.

The turn's opening (section 11) and the aim (section 12) judge their poses by the same eye and sight; the follow camera's boom is its own and keeps to collision.

**Costs** (the `Take…` values):

| Term | What it pays for | Rule |
| --- | --- | --- |
| Pitch | Off `TakePitchLiked`, steeper past `TakePitchFrom` | 8 |
| Attacker unseen | `TakeAttackerUnseen` (half a cut), shared among the strike tick and its `TakeWindUp` wind-up ticks spread back over `ChainLead`; ticks before the take's span are left out. Seen, its hidden share at `TakeStruckHidden` | 12 |
| Struck hidden | The share of the struck's points hidden, above the refusal | 3 |
| Subject unseen | A subject other than a target or attacker, by its weight | 13 |
| Off the middle | Past the middle `TakeMiddle` of the frame: the target at a strike, else the heaviest subject | 11 |
| Walk unseen | The share of the walk's last `TakeWalkWindow` the walker is out of frame. Drawn one after another, the whole walk within the take's span, by the second out of frame up to `TakeWalkFollowedMost`; and a subject unseen where it's out of frame as it sets off | 13, 24 |
| Angle | Off the angle the reach asks: side-on at `MomentClose` or less, along the line with the source behind the target at `MomentFar` or more, in proportion between | design |
| Face | The bearing from the struck to the eye past `TakeFaceBand` off the way the struck faces as it lands (below) | 25 |
| Distance | `TakeDistance` a doubling past the nearest that holds the shot: at a strike with a source, the eye's distance from the middle of target and source, paid at each strike; else the pose's own distance | 8, 11, 16 |
| Bystanders | Each body at a strike that's neither target nor source, by its share of the picture (`CameraScorer.Clutter`, `CameraArena.ShareOfPicture`), so one close to the lens counts far more than one behind | 18 |

The cut, the same move again, the sides (rule 15) and time short belong to the transition (section 9).

**Distance is paid from the struck**, not from where the pose aims: priced from the aim, a shot aimed away from the struck paid nothing for standing far from him, and a wide take holding two characters beat going to each in turn, which rule 11 forbids.

**The face term** (rule 25). The angle term prices a strike by the line from source to target and skips one with no line, so without this nothing preferred a side for a potion or a self-cast. It's asked of a result with no line whose action lands on no other body (`CameraStrike.Faced`): a potion drunk, a spell on oneself alone, a result with no source. Spells on several, the caster among them, it leaves alone: their caster has lines to the others. *Trap:* such a caster is drawn turned to the others' middle through the cast (`BattleComposer.FaceCasts`), not the way the recording has it face, so the heading the term uses is `BattleComposer.FacingAt` (frozen for the worker as places are, `FrozenFacing`, handed in as `CameraField.Facing`); judged by the recording's heading a caster could be brought "round to the face" and be seen from behind as it turned. Each degree turned costs `ChainTurn`, so a turn toward the band pays for itself; "whenever reasonable" is the chain's own arithmetic against the turn, travel, short-of-time and cut prices. Nothing need come to dead ahead: the band's edge is far enough round.

**The walk followed** (rule 23, drawn one after another). A second of the walker off the screen is priced as the turn that would follow it; the ceiling keeps a walk under rule 12's price for an attacker unseen and a cut's, so the long swing for a walk never outbids a strike. Sampled every 6 ticks, by the camera's frame test at 4:3.

**The one sight test** (`CameraArena.Showing`, and `Sees` over it) grades how much of a body shows. A body is its look's height from its feet, its radius either side, with seven points over that outline as the lens sees it: the middle column at a fifth, a half and 82% of its height, and either side at 45% and 72%. A point is hidden when another body (an upright capsule, `SightBodyWidth`) or a drawn solid surface (`LensWorld.Blocked`) crosses the line to it; bare collision hides nothing, and scenery drawn without collision hides what's behind it. **Seen** is the centre inside the lens's margins and at least `SightShowsLeast` (4 of 7) clear: a share, because rule 3 asks for "most of the struck body showing". The test stops once too few points remain. Each is counted (`CameraArena.SightTests`) toward the planner's work. The aim asks it of the one aiming as well as the target. `ShotJudge` and `SightLines`, the composer's question's and the turn's hold's, are apart from it.

## 9. The chain

`CameraChain` and `CameraChain.Planning`, one search: the driver's, which `CameraChain.Plan` runs at once for the dry chain and the tests. The cost of going from one take to the next depends only on those two takes, so the best chain is a shortest path.

**The graph.** A path cuts the sequence's moments into consecutive groups of one to `ChainGroupMost` and picks a candidate for each; a group of several is one joined moment (`CameraTakes.Join`) aimed at the middle of all it holds. `best[j][k]` is the cheapest way to have shown moments 1 to j ending in candidate k of a group ending at j:

```
best[j][k] = min over i (j-2 ≤ i ≤ j), and over every candidate k' of groups ending at i-1:
                 best[i-1][k']  +  transition(k' → k)  +  cost(k for moments i..j)
```

Because a wider take over two moments is another path through the same graph, the owner's order, "a wider shot first, then delay, then a cut", is simply the order the costs put things in.

**The start.** The dry chain starts from the pose the camera has. The driver passes a `ChainStart`: a moving camera starts from where its mover comes to rest (`CappedMotion.Rest`) as the plan is finished (`ChainStart.Pose`, section 10), and a replan behind kept takes from the last of them. A start from the camera in flight carries how far it still goes on to that rest (`ChainStart.Carry`): it coasts there, so a first transition back from it has gone past where it's headed and come back (rule 9, the overshoot term below). The carry is the mover's, whoever moved it, the follow camera's in the player's turn too. A start at a take's exit or a ridden pan's end carries nothing.

**Where a take is left and reached.** It may be left once its last strike's hold ends (`Ready`) and must be reached `ChainLead` before its first strike (`Due`); a take with a walk is due sooner where the walk's last two seconds begin sooner and the camera can make it. A lull has no deadline. A take is never left before it's reached. A cut's first frame is the new shot's, so a cut lands on the later of `Ready` and `Due`, and where that's a tick an outcome hold still needs, the tick after (`CameraChain.CutAt`): the hold is kept whole wherever the strike the cut is for still falls after it.

**Drawn one after another** (`CameraArena.OneAfterAnother` carries it to the chain), rule 22 moves when a take is due, and nothing else about its ends differs. A take is **due as its first action begins drawing** (a walk's first step, or the action's first tick for a wind-up), where that's still to come and sooner than `ChainLead` before its strike; where the transition can't get there by then, the strike's due stands (`Otherwise`), so only the deadline is sooner. Rule 12's wind-up samples gain one at that start. A take is **left as under Start Early**: once its hold has ended, timed to arrive as the next take's span begins (less `FloatEarly`), so the camera holds the finished action's take while the rest of it draws and arrives as the next begins. A sequence's first action began before any plan, so its take keeps the strike's due. Where an action begins on the tick the hold before it ends, the camera can't be there first, and arrives `Need` later.

**The transition's cost** (`CameraChain.Transition`, `LinkCost`, `StartCost`; the `Chain…` values):

| Term | What it pays for | Rule |
| --- | --- | --- |
| Turn | A degree of yaw between leaving and reaching | |
| Travel | A unit the aim moves | 11 |
| Sides | A pair of bodies both takes hold in frame swapping order across the screen, if `ChainSidesApart` apart in both | 15 |
| Same move | The same kind of move the same way | 14 |
| Overshoot | A plan's start from the camera in flight only: the lesser of the carry and the turn or slide back against it (`CameraChain.OvershootCost`) | 9 |
| Wind-up missed | Where the camera arrives after a wind-up tick, the attacker judged from where the chain really is then (`LateWindUp`), less what the take was charged from its own pose | 12 |
| Set-off missed | Drawn one after another, a walker setting off before the camera arrives, unframed by the chain then and framed by the take's pose (`LateSetOff`) | 23 |
| Short | A second short, up to a second; past that a cut | 6 |
| Cut | `ChainCut`; less for one that widens, more for one that reads as the opening (below) | 7, 12 |

**A cut is priced by what it lands on** (rule 7's reading, `CameraChain.CutCost`). From the pose drawn on the cut's tick to the take's pose then: one that **widens** it (`CameraChain.Widens`: at least `PlannerCutWider` times the distance, the aim it left still in frame, the same test the driver's net lands by) costs `ChainCutWider` of a cut; any other, a like angle, a whole cut. One that **reads as the opening** (`CameraChain.ReadsAsOpening`: a party member near the middle, the eye about `PlannerOpenDistance` from it and the pitch within `ChainOpeningPitch` of `PlannerOpenPitch`, the owner's "low-medium angle") costs `ChainCutOpening` more, priced out rather than refused: a refused cut can leave a sequence with no path at all, and rule 3 outranks rule 7. Nothing makes "attacker hidden, so cut": a wider cut simply competes with a transition a second short plus the wind-up it misses.

**Rule 9 is the overshoot** (section 2's reading). A camera carries on for v²/2a before it can reverse: a take's slow move carries a fraction of a degree under the watch's braking, so leaving or arriving into a take's move the other way never passes anything, and the transition between two takes pays nothing for direction. Only a camera in flight has the speed, and the only place the chain is handed one is a plan's start from the mover, which the overshoot term prices at about a wider cut's worth for a full-speed overshoot. An arrival can't overshoot by construction (the path, below). What holds the jitter rule 24 guards against: a take lasts at least `TakeLeast`, a walk under `MomentWalk` makes nothing, keeping the present pose is always a candidate, and one take may cover a walk and its neighbour by cost.

**The path between takes** (`CameraChainPlan.At`, `Path`, `CameraPath.Between`): each axis (aim, yaw, pitch, the distance's log) glides from the pose left, at the speed it had, to the next take's pose at its arrival, within the watch's limits (`PathLimits`), its speed changing evenly to a peak never the wrong way, so **no axis passes where it's headed** (rule 9). It arrives at the take's own move's speed where the move goes the way the camera came; else at rest a hair short, then eases onto the move at the limit (`Glide.Fit` checks it can). The time needed is the longest of each axis's rest-to-rest time (`BeatShots.TurnTime`, `CameraTuning.Flight`), lengthened until the path fits with the moves either end.

*Trap: two easings add.* A take's aim and pitch hold before its span and ease in at the limit from `CameraTake.Stirs` to `Stirred`. A transition easing onto a take that is itself easing in would add to twice the limit, so where the take's aim or pitch goes back against the transit and the arrival falls inside its easing in, the transition arrives by the time the take stirs, else once it has eased in where there's time; where neither, the arrival by its stirring stands, priced as short or a cut (`CameraChain.Move`, `Reverses`).

**Landing softly** (rule 19, `CameraPath.SoftLanding`). Where there's time, an axis lands as a lag behind the take it's going into that rises briefly and then falls as a cube to nothing, so most of the move is spent slowing and speed and slowing end together. The landing may run past the priced arrival as a tail under the take's own move, at most `FloatTailMost` and never past the take's `Ready`; it never passes the take, and the even glide stands where no landing fits. Where the camera would wait in the take it's leaving, it leaves up to `FloatEarly` of its need sooner (`CameraTransition.Early`). Landing softly changes no plan and costs no sight test.

*Trap: a tail over a take's easing in.* The landing takes the take as running on evenly from the arrival, true of its yaw and distance but not of its aim and pitch, which hold and then ease in. A tail running on over that ease adds two slowings, each within the cap, past it together. So drawn one after another, where a take's span begins as its action does, the tail ends before `CameraTake.Stirs`, landing on a pose not yet moving. Under Start Early the landing is as it is: the case is rare there, and the exact mend (a landing made against the take's running pose) would move its pictures.

**Sight up front, and thinning.** A group keeps its cheapest `ChainKeepBest`, every one from the present pose, and the cheapest `ChainBinKeep` in each `ChainBin` of yaw and each pitch, by the yaw reached and left. Kept candidates are judged with sight and the group thinned again until nothing changes. A group none of whose live candidates sees every strike's attacker at its strike (or with none alive) is then **widened**: the rest of its grid is made, judged cheaply and thinned in, and judged with sight again (`Planning.Widened` counts them; it's rare). Then the path is found once, backward. The set kept is the one full costs would keep, whatever the order. A memo of sight tests and struck targets tested first save work and change nothing chosen.

**Finishing** prices the start's transitions, chooses the first take and assembles the path, once. A strike the path leaves unseen is the driver's net's (section 10), not the search's. A plan with no takes is never put in place.

**The far attack** could be one take in depth or a take on the source then one on the target; only the first is built.

## 10. Driving the camera from the chain

`CameraDriver` (with its drawing, its scheduling and the net, and the opening's choice in partial files), owned by `BattleDirector` as `Driver`, has the picture on every drawn tick nobody has the stick (section 4), the battle's intro among them.

**Each tick** it replans if the timeline's version rose, draws the chain's pose for the tick (`CameraChainPlan.At`) onto the mover with its velocity (`BattleCamera.Driven`, which also keeps current what the next turn's opening reads), sets off for the next take when it may, checks each strike within `ChainLead` (the net, below), and bridges. Two of these aren't obvious:

- **The bridge.** Any change of path that isn't a cut (a first plan, a replan, a plan again from the mover, a take turned back, the aim's pan: `BridgeKind`) is drawn onto the new path in the fewest ticks within the limits, each axis one way where it can be; before a cut it slows to rest. A transition whose path doesn't fit its time is taken over by a bridge (`BridgeKind.Short`). Rule 10's hold, from the commit to where the camera comes to rest while the first plan is made, is drawn the same way (`BridgeKind.Hold`).
- **Setting off** is as soon as the take may be left, arriving as the next take's span begins, never later than `Due` less the time needed (section 9), but not where the turn's opening would cut the move off (`TooLate`, below).

**The battle's start.** A battle's first picture is this camera's, and the battle's start is the cut (rule 17: "the battle's first turn opens the same way"). `BattleDirector.Step` sorts the intro (`CombatState.Intro`, the fade in from black, each drawn tick knowing how many are left, `SceneFacts.IntroLeft`) by whose turn comes first:

- *A party member's* (not the AI's): the turn's opening (section 11) is chosen on the intro's first drawn tick, for the bodies as they'll stand when it opens and with no view had (`CameraOpening.Choose` with no `last`). The intro is one move onto it (`CameraDriver.Intro`): from `PlannerIntroPush` of its distance farther back along its own line, pushing in and landing softly at rest on the opening's exact pose as the fade ends, drawn by what's left of the fade so it arrives once and on time (rule 9). Where the eye back there, or on its way in, is refused, it starts less far back, then as far nearer, a pull out. The turn's opening then finds the picture already its pose (`CameraOpening.Keeps`) and opens on it with no cut: a push onto another shot and then the opening's cut near it read as a glitch.
- *Anyone else's* (an enemy's, or a party member's the AI plays): the driver's first plan, from a free start (`CameraDriver.Open`, no transition priced into the first take), searched at once on the main thread and drawn from the tick it's made, the intro's ticks part of its first take (rule 4). The timeline can't hold the first action on the intro's first tick (the run ahead lists its parts only as it plays them), so till a moment exists the original's camera is shown (`SceneFacts.Original`), a few ticks under the fade's black, and the plan cuts in then.

Any battle the code begins starts in `CombatState.Intro` with a combatant whose turn comes first, so it falls under one of the two.

**Beginning a sequence.** The camera keeps the aim's pose (or rides the aim's pan to its end, section 12) until the timeline is complete or `PlannerWait` ticks pass, then begins the first plan from that pose. A plan being made is begun again only when the moments it's for change, so the camera moves once rather than swapping its goal twice (rule 9).

**What's planned.** Every plan covers all the timeline holds, so every take is chosen in one search knowing what comes after it; a plan is begun again only as the timeline's version or completion changes what's ahead, or for a repair. The view the turn left isn't kept as a take (`PlannerLeftoverWithin`, `PlannerLeftoverYaw`): a first take that near the sequence's first aim is planned again from the mover.

**Where it's searched** (`PlannerThread`). A `CameraChain.Planning` is searched (`Search`: making, sight, the path) and then finished on the main thread (`Finish`), on the tick the driver finds the search done (`Landed`). Under 1, the default and what's played, the search runs on the thread pool; under 2 (any other value, the 0 of older tapes' headers among them) to its end on the main thread on the tick it's begun, the limit of an infinitely fast worker, for tests and replays. The main thread never waits. A plan begun again cancels the one in flight (`Planning.Cancel`); a cancelled search is never finished.

**What the search is given, apart**: bodies' places frozen as the plan begins (`BattleComposer.Frozen`, answering as `BodyAt` would have then) and an arena of its own (`CameraArena`'s scratch and memo are otherwise shared with the driver, the opening and the aim). All else it reads is immutable or a thread's own: the drawn world (`Battle.Lens`) is a copy made as the battle begins, which neither the chunk streamer nor the weather touches, its query list `[ThreadStatic]`.

**Hurried.** Every plan has a due tick (`Pending.Due`): a replan's, as its last kept take may be left; a plan from the mover's, `PlannerFirstLead` ticks before the camera must be in its first strike's take, within `PlannerFirstLeast` and `PlannerFirstMost` of being begun, so the camera isn't held at rest waiting (rule 4). Not done by then, it's hurried (`Planning.Hurry`, a volatile flag): at its next check it judges no more candidates, widens nothing, judges each group with sight cheapest first until `PlannerCappedTake` are alive, and finds its path among those. Hurried while making, it makes every moment's own group, near candidates only, so it has a take for every moment. Under 2 nothing is ever hurried.

**A plan that lands late.** A plan from the mover searched apart is made from the pose the camera would rest at when it began, but finished from where it rests as it lands (`ChainStart.Pose`, from `Leave`): finishing chooses the first take and prices the path into it from there (`Planning.Present`), which the backward path makes cheap. So a late plan joins the camera as it is without being planned again.

**The net**, one, for a strike that would go unseen: once the strike is within `ChainLead` and the pose drawn at it doesn't see the target, the driver cuts, once a strike. It lands on a take that sees the strike, at least `PlannerCutWider` times the distance with the aim drawn still in frame (`CameraChain.Widens`), so the cut reads as a pull-back and not the similar angle rule 7 avoids; with none wider, on the first that sees it (rule 3 outranks rule 7); with none, it doesn't cut and says so. It tries the take holding the strike first, then every candidate the sequence's last searched plan made, cheapest first, with no cap on tries. The take cut to becomes the plan's for that moment, and what follows is planned behind it ("after the net's cut"). Unlike the chain's cuts (`CutAt`) it doesn't wait out an outcome hold in progress (section 16). A cut while watching is a failure to look into.

**Replanning** keeps the take shown and the one travelled to (rule 9) unless a strike in them would go unseen or a moment of theirs has joined a later one, and plans the rest from where they end. A plan that finds no path is never put in place: from the mover the old plan stays (with none, the slow orbit); behind kept takes the rest is planned again from the mover.

**The chain's own opening cut.** A sequence may open on the chain's cut into its first take, where the struck is hidden from the pose at commit and the take that sees it is too far round to reach: rule 3 outranks rule 7. The aim's menu shot (section 12), framing attacker and target, makes these rare.

**A take that runs long** (`RunOn`), a lull longer than expected, or under the original turns the whole wait before a turn: as the move ends and every `PlannerRunOnLook` ticks after, the pose that far on is judged cheaply and the eye's way there swept (`CameraTakes.Sweep`, rule 21); if either refuses, the take becomes the opposite move from the pose now, which goes back the way it came, clear. It never stops. The chain judged the take that far past its span already (section 8), so this bites only from the second look on.

**The slow orbit** (`Idle`, with nothing planned, or where the move into the first take isn't begun) turns at `PlannerIdleTurn` the way the camera was turning unless the other way keeps the eye clear longer, and is made only as long as it stays clear (at least a second), so its run on turns it back before it meets anything.

**No move the turn's opening would cut off** (`TooLate`). Rule 17's cut ends whatever the camera is doing, and a move begun with too little time left reads as a twitch. With the timeline complete, the turn opens no sooner than `TurnOpensBy`. A transition setting off whose arrival is past `TurnOpensBy`, into a take with no strike still to come (a take with one is always travelled to, rule 3), isn't begun: it and every take after it are dropped, and the take the camera is in runs on (`RunOn`); from the start pose, the slow orbit (rule 4). It's the driver's, at setting off, not the chain's: the chain must cover every moment, so refusing the transition there leaves no path. Nothing changes what's planned, so the dice don't shuffle. The exact tick the turn opens is decided on the tick (`BattleComposer.Opens`, from walkers still within reach, bodies still drawing and fading, and holds the framing can't keep, none of which the timeline lists), so the rule only bites once nothing but the wait is left. `CameraDriverLog.NotBegun` lists the moves it stops.

**Ending a sequence.** The next turn opens on the opener's shot (section 11), or the battle is over and the last take runs on through its results.

**Why a plan was begun** is a `PlanReason` (`PlanCause`), whose text is what the notes and the log say; the bridge's kind comes from what last put a plan in place, never from that text. **The plan in place** and what rides with it take by take are one `Placed`, replaced whole by `Place` (a plan landed, the net's splice) or `Reshape` (a transition's leave moved later, a take turned back).

**The log.** What the driver gathers only for measuring is a `CameraDriverLog` (`CameraDriver.Log`), null unless asked for, so a battle in play keeps no list that grows. The tests' harness, `camera plan` and the camera log ask for it, the last two on the battle's first tick. `CameraLog.WriteDriver` writes `battle.driver`: the take and its cost by term, the pose shown, the plan being made, and the log's events since the last line.

**Replaying a tape** under `PlannerThread` 1: the tape carries each plan that landed (its number, the tick begun, the looks before it landed, the check its search was hurried at, `Planning.HurriedAt`); a replay searches each at once, hurried at that check (`CapAt`), and lands it on that look, to the bit. Without a tape's landings, a replay under 1 means something only paced (section 15).

**Traps.**

- The dice fork by the plan's number in the battle (`Fork(Plans)`), so one plan more or fewer anywhere reshuffles every later plan's random candidates: a change that adds or removes plans moves strikes on the rest of the tape that it never touched. Compare such a change by its own cases, not by the count of strikes moved.
- A tape's header names its tuning by JSON property, and a name it carries is read whatever it now means: a value renamed onto an old name inherits old tapes' value of it (hence `PlannerLeftoverWithin`, not `PlannerLeftoverAim`). Names gone are ignored.

## 11. The follow camera

For a party member's turn: the opening shot, then trek's camera.

**The opening shot** (rule 17; `CameraOpening`, chosen once a turn by `CameraDriver.Opening`, which the director hands the turn's hold as its `opener`). Aimed at the character's centre, `PlannerOpenDistance` back and `PlannerOpenPitch` up. Its yaw is chosen from `PlannerOpenBandYaws` across `PlannerOpenBand` either side of the bearing to the nearest living enemy at any distance, a reserve already on the field included. A pose must have its eye on the field and see the character. Costs then choose (the `PlannerOpen…` values):

- off `PlannerOpenShoulder` either side of the bearing, since straight down the line the character hides a near enemy, and the turn cost alone would drag every look to the band's edge;
- the nearest enemy out of frame or behind a body;
- each other enemy out, nearer ones dearer;
- a little a degree from the view last had, which only picks the side.

Terrain between eye and enemy costs nothing.

*Seeing the character outranks the band* ("It was unclear who I was even controlling" is the worst outcome): poses all the way round and at the `PlannerOpenNearer` distances are candidates, paying for leaving the band and for coming nearer. Only if nothing down to the nearest sees them is the band's middle taken unseen, logged `NO POSE SEES THEM`. Equal costs break toward the shoulder, then the set distance, so the same field gives the same shot.

*No enemy on the field* (section 2). With reserves still to come (`Battle.ReserveWaits`), the spawns they'll take stand for the enemies: the band is centred on the bearing to the nearest, and the same costs are paid as for enemies. A spawn is a body of the character's size standing on the point, with no body of its own. Where they'll stand is what the battle knows without a draw (`Battle.ReserveSpawns`): each enemy slot `SpawnReserves` would fill at the round's end, in slot order, as many as are to come, at its letter's point of set 0 on the enemies' side (`bad0a`…, the party's in an ambush). `ChooseSpawn`'s fall back to another set where the point is taken, and a reserve fleeing as it arrives, aren't foreseen: `Battle.Spawn` draws from the battle's dice, and the battle must play the same whatever the camera. The driver reads it only while the battle's current turn is the one opening (`CameraDriver.Reserves`), so a battle run ahead of the drawing is never read for a later state. With no reserves to come the band is round the view last had. Only the opening looks to them: the follow camera's leans and the watching camera's moments are left as they are.

*It cuts*, unless the picture already is that shot within the `PlannerOpenSame…` tolerances, as drawn and at the mover's rest. It's the only cut the turn's hold makes, and the signal that the turn is the player's, so openings that barely change the picture are still cuts.

*Held, standing.* Till the character first moves (`OpeningStirDistance`) or turns (`OpeningStirTurn`), the turn's hold shows the opening's pose as it is, unreframed and still (`BattleCamera.OpeningHeld`); the tick they first move or turn is still the hold's, and the follow camera takes the next. Shown again after a throw's or an area's aim or a menu moved the view, the pose is panned back to (`ShotPan`). The battle's first turn, where it's a party member's, opens on the intro's push with no cut (section 10).

**Trek's camera, whole** (`BattleFollow`, owned by `BattleDirector` as `Follow`). It has the picture when the player has the stick, the state is `Turn`, the turn's hold has opened this character's turn (`BattleCamera.TurnOf`), the opening is over and there's no hand. `EnhancedTrekCamera` is stepped as in trek on the drawn camera's `FollowCamera` (which `Battle.StickLook` reads, so the stick is unchanged) and the arena's `CollisionWorld`, with the character's drawn centre and heading and `walking` from `Battle.StickCentred`. `CameraTuning.FollowTrek()` sets its `TrekCameraTuning` from the `Follow…` values, turning on what's nothing in trek: `TakeUp` (adopt the camera as found with no cut, so taking up the opening or backing out of an aim moves nothing), the reach pivot and its pan only while walking, no settle round behind the facing while standing, an eased way of travel, and the destination with its quicker coming round from a run at the lens (rule 20 and rule 2: [trek-camera](trek-camera.md) has the destination). What's the battle's own:

- *The range*: `Body.Field` is handed in as `Range` (`ReachInRange`, off in trek), and the reach's point and the destination stay inside it, so a run to the edge stops the aim at the edge instead of running past and sliding back.
- *The run at the lens* (rule 2) comes round at up to `FollowLensTurn` in place of `FollowTurnMost`, its way round chosen once and kept through the half turn; without the lens test a stick held side-on fed back through the camera-relative stick and turned the character.
- *The leans* (`BattleLean`s on trek's `NudgeLean.Toward`, acting only while the character travels): the pack, the enemy nearest the travel within `FollowPackCone`, its pack within `FollowPackRadius`, its middle pulled toward the character inside the pack; and each enemy that moved within `FollowWalkerHold`, a tad stronger; bounded together by `FollowNudgeBound`.

The pivot height is 0, as the opening aims at the centre. A walk held side-on to the view is followed as the owner wants it; telling a deliberate side-on walk from weaving would take a new term.

**The log**: `battle.follow` (`active`, `walking`, `yaw`, `yawGoal` in trek's frame, `leanPack`, `leanWalkers`, `packAt`, `reach`, `pan`); F3's intent line says whom it follows and what leans it.

## 12. Targeting as a menu

`BattleAim`, owned by `BattleDirector` as `Aim`, first of the planner's three in `Step`. It has the picture when the player has the stick, the drawn state is one it takes (`AimCursor`) and the party member isn't the AI's, and after backing out while it pans back. It keeps the mover on its pose with its speeds and places it with `BattleCamera.Aimed`.

**The states taken** (`AimCursor`): `TargetAttack` (a blow, a ranged attack, a potion or healing skill on an ally) and `TargetSpell` (one body or several). `TargetThrown` isn't taken: its cursor is free on the ground under a camera-relative stick, so a camera panning as it crosses bodies would turn the stick under the player's hand. The turn's hold keeps a throw and the area reticle (section 13).

**The menu.** As the state opens, for each target in set A's order (`TargetsA`), `CameraAim.Choose` judges poses aimed at the middle of attacker and target, round from behind the attacker in `PlannerAimStep` steps at the `PlannerAimPitches` and `PlannerAimDistances` that hold both, never past `PlannerAimFarthest`, cheaply and then with sight, cheapest first. Attacker and target must both be seen by the one sight test. The costs: `round`, off `PlannerAimRoundBest` inside the 45° to 90° band and steeper outside it; and for the body the cursor starts on, `entry`, a move from the view had outside 30° to 50°. Each target gets its best pose on each side; the menu's side is the cheaper over all targets, a target with none there paying `PlannerOpenSide` on the other. **The poses are fixed till the menu closes** (rule 5). Distances are absolute, not multiples of the nearest that holds the pair, which framed a close pair too near.

**A far pair** (`CameraAim.Band`): the band goes by distance apart as the scorer's angle does by reach, from the blow's 45° to 90° at `MomentClose` to the `PlannerAimFar…` band at `MomentFar`, the one aiming nearer the lens. Not 0°: straight down the line the one aiming hides the target. The aim leans toward the one aiming by `PlannerAimFarLean` of the same share.

**A spell's affected.** The pose sees the caster, the cursor's body and those chosen in set B as the menu opens (`alsoAffected`), round from behind the caster toward the others' middle. Changing the selection doesn't choose again.

**Moving** (`ShotPan`). The cursor moving pans to its body's pose in about the same short time however far (rule 5): the time grows with the aim's move and the turn, eased under `PlannerAimPanMost` as n/(1 + (n/40)³)^⅓. The speed goes as s(1−s)³, peaking a quarter of the way: smootherstep's slow start read as lag. It sets off at the speed the camera had in aim, yaw, pitch and distance, and ends at rest, with no float and no rate cap. The turn's hold pans into a throw's or an area's reticle with the same pan (section 13). Backing out pans back to the pose the menu opened on and gives up the picture; the stick walking first gives it up at once.

**A commit rides the pan.** Breaking the move off would make it twice (rule 9), so the director offers the driver the pan's rest (`BattleAim.Lead`, `CameraDriver.Offer`): the sequence rides it to its end (`Riding`) and its first plan starts there, with the pan's way remembered as an orbit's.

## 13. Plugging it in

- **Where it's stepped.** `BattleDrawing.Direct` is the only call that moves the director (`frame.Camera = Director.Step(_composer, frame)`), signalling a cut if `Director.Camera.Cuts` rose. `Battle.FromRecording` is Start Early or Camera: Enhanced; Camera: Original with the original turns never steps the director.
- **The original turns.** Under Camera: Enhanced with the original turns the battle is run ahead till it waits on the player, as under Start Early, but each action is drawn beginning as the one before ends, every part on the ticks it was recorded (`BattleComposer.Overlaps` false: `Schedule` starts each action at the one before's start plus the ticks between their firsts, `Decide` shifts no part, `FaceCasts` is off). The opening, the follow camera, the aim, the planner and the driver film it as they are. Every drawn frame is the one stepped live would draw but for what goes by the camera. A in a walk skips only the drawing, the rules having run the walk in full ([combat](combat.md#drawn-from-a-recording)); Start off the player's drawn turn is the short pause ([combat](combat.md#start-outside-a-turn)).
- **One fact branches.** What's for the original turns alone reads `BattleTimeline.OneAfterAnother` (`!Overlaps`, section 5), never a `CameraTuning` switch, its amounts `CameraTuning` values, so moments stay a pure function of the timeline and a hand-made timeline in a unit test says which it is: the lull (section 6), a walk followed (sections 6 to 9), and through `CameraArena.OneAfterAnother` the chain's due and leaving (section 9). A change for the original turns leaves Start Early's pictures as they are and proves it (section 15).
- **The carrier.** `BattleCamera` holds the one mover, the camera shown (`Camera`), the intent F3 draws and `Place`, which keeps the eye above ground. The driver, the follow camera and the aim put the mover on their pose (`Driven`, `Aimed`); the intro and the driver's first plan make it (`Start`).
- **The turn's hold** (`BattleCamera.Hold`) has the picture otherwise: a few situations, each with one pose and one way onto it (`Onto`: a step under the caps, a cut, a pan, or as it is), rather than cut and pan rules over a goal. `Hold` picks the situation and `Move` does it:
  - *The hand* (R or the camera stick, `Released`): the original's shot as it is, the mover put on it each tick, till the player aims or the turn ends.
  - *A reticle aim* (`Reticle`): a throw's free cursor (`ShotFinder.Aimed`) or an area placed (`Placed`), at the yaw the view had as the aim opened, fixed while it's open so the stick's way doesn't turn under the hand (rule 1). Panned into and out of (`ShotPan`, rule 5), never cut, the pan going toward the reticle as it moves; then followed under the caps with `AimingAcceleration` times the acceleration. Leaving it, the opening's pose is panned back to.
  - *The opening* (`OpeningHeld`, section 11): the opener asked once a turn, on its first tick in the turn's state; its pose cut to unless kept, then held still through the tick the character first moves or turns (`Opening`, which the director reads to hand over to the follow camera). Its record is `TurnOpened`: the pose, where the character stood and faced, and whether they've moved.
  - *Anything else* (`Still`: a menu, nobody's turn): the pose the mover comes to rest on as it begins, fixed then, not the pose shown each tick, which would brake, go past and come back. Opened straight from the follow camera's walk, the view settles a little farther along.
  - *Its state* is whose turn (`TurnOf`), the opening, the reticle aim, a pan under way and the hand, all forgotten when the turn changes or the driver has had the picture; and what it showed last, forgotten when another owner moved the mover since. Its caps are the plain ones with the turn at `WalkTurnMost` and the pitch at `ControlPitchRate`, or the reticle's. The mover, where nothing has made it, starts on the original's shot (the opening cuts from it); an aim at a blow or a spell with no body under the cursor holds the pose shown.
- **The stick.** In a live turn the battle reads every stick through `Battle.StickLook` on the camera handed to it (`CombatCamera.Hand`), which the new camera writes.
- **A cut on screen.** `BattleDrawing` calls `FollowCamera.Cut()` and `Game.Combat.cs`'s `SyncBattle` resets Godot's physics interpolation on it (`TakeCut`).
- **F3 and the log.** `CameraIntentView` draws `drawing.Enhanced.Intent`: the subjects held, the goal and the pose shown, the field, and what last took the picture. `CameraLog` writes `battle.drawn` (tick, who has the stick, the action led with, the bodies), `battle.driver` and `battle.follow`.
- **What the tests hold** comes in two parts: what the player sees (`Watched`), which any camera must pass, and the chain's own contract (every strike planned for, no plan empty, what's drawn the plan's pose, cuts only the chain's opening or the net's), which is the scripted fights' alone (section 15).

## 14. The slices

The camera was built in slices and is finished; no slice list remains. What a later change must keep from how they were built is in section 13 (one fact branches) and section 15 (proving a change).

## 15. How to work on it

The camera is finished, so a change here is a bug fix that should leave the pictures as they are. The rules for proving that are below.

**The code.** In `HBHT.Core`'s `Combat/Camera` folder (namespace `HBHT.Core.Combat`, as the rest of `Combat` is): the `Camera*` classes (moments, takes, scorer and arena, path, chain and its planning, driver and its log, opening, measures) and the `Battle*` ones the camera owns (`BattleDirector`, `BattleCamera` and its hold, `BattleFollow`, `BattleAim`), with `ShotPan`, and the timeline in `BattleComposer` (`Combat/Drawing`). `LensWorld` is in `Physics`, `EnhancedTrekCamera`'s destination in `Cameras`, `CameraLog` in `Recording`, and `camera plan` is the CLI's `PlanReport`. Every number is in `CameraTuning` (`Moment…`, `Take…`, `Chain…`, `Float…`, `Planner…`, `PlannerOpen…`, `PlannerAim…`, `Follow…`, `Sight…`). The runtime plays its defaults; the headless tools take them by name (`--battle-camera "Name=value,…"`).

**The tests.** The unit tests are `CameraMomentTests`, `CameraScorerTests` and `CameraChainTests` (hand-made timelines on small collision worlds), with `BattleCameraTests` (the mover, the pan, the hold's aims) and `BattleComposerTests`. The guarantees are in `StartEarlyTests`' partial classes over the five scripted fights: the timeline against what's drawn, the driver's guarantees (`Watched` and the chain's contract), the battle's start, the follow camera, the aim, the lens and the tub, and the original turns. `TheStartEarlyBattlesAreSeenAsTheyStrike` holds `Watched` over five other Start Early battles. `OriginalTurns` plays the five fights under the original turns side by side, each measured once (`OriginalTurnsFight`), and `TheOriginalTurnsAreWatchedInTheScriptedFights` and `TheOriginalTurnsMeasuresStandWhereTheyStood` pin their misses and measures (section 16). Traps for a test author:

- The scripted fights are deterministic, so a number that moves is the camera's doing. Their asserts stop at the first failing fight, so soften them when surveying.
- The scripted fights steer by the world, not the camera: a script holding the stick "up" would let the camera choose the heading ([cameras](cameras.md#the-enhanced-battle-camera-camera-enhanced)).
- Rule 9's arrival is counted only as far as the picture comes back: a lead over a running take that never steps back (a float handing over to an orbit turning on the same way) isn't past. How the camera moves is measured from the poses drawn while the driver has the picture, riding the aim's pan aside (its moves have no rate cap); the aim's acceleration is allowed two float steps of its coordinates a tick beside the caps' slack, for arenas far from the origin. The camera is measured by the poses drawn, not the mover's own speeds, which jump where owners hand the mover over.
- The survey reads `HBHT_PLANNER_FIGHTS`, `HBHT_PLANNER_OUT`, `HBHT_PLANNER_TUNING`, `HBHT_PLANNER_POSES` (every drawn tick's pose, for proving a change exact) and `HBHT_PLANNER_PROBE=name:tick,…`. `HBHT_ORIGINAL_TURNS=1` plays every test's fights under the original turns.

**Proving a change leaves the camera as it was.** An exact change proves itself by the same pose every drawn tick (`HBHT_PLANNER_POSES`: write them before and after, and diff). A change that moves pictures lists each strike before and after. A change for the original turns leaves Start Early's pictures as they are, and the reverse. The camera log a tick is the same byte for byte whatever is measured.

**Reading a tape.** The camera log and `camera replay` are in [recordings](recordings.md). What's the battle camera's own:

- *What it would do now*: `dotnet run --project src/HBHT.Cli -- camera plan <tape> --chain` prints each sequence's moments, the driver's plans and the dry chain, a `watch` line a strike beside a `chainwatch` line, a line an opening and an aim, and totals; `--score` prints the take chosen for each moment alone, by term; `--chain-json` both cameras' eyes and aims, for a view from above; `--verify` checks the timeline (`TimelineCheck`). Add `--battle-camera "Name=value,…"` to try a number.
- *A log a tick*: `camera replay <tape> --same-path --log --log-as <name> --battle-camera enhanced,…` writes `segment-01.<name>.jsonl` beside the tape. Copy the tape's folder first. `--same-path` matters: the stick is camera-relative, so a plain replay under a changed camera walks the player elsewhere and the battle diverges.
- *The dry chain is the driver's planner asked for a whole sequence at once*, with no memory of the way the camera came. A fault in `watch` and not `chainwatch` is the driver's: its start, hurry or bridge.
- *A tape recorded under the original turns* reads as a Start Early one. Under either setting `cuts` counts each turn's opening cut that ends a sequence; the driver's own cuts are the `its cuts:` list. The totals skip ticks the log marks `has=control` while the driver draws a committed action, and the dry chain prints no sequence there.
- *The tuning a tape was recorded with* is in its header; a default changed since must be given. A header's members the record no longer has are skipped.
- *A tape recorded under `PlannerThread=1`* replays to the bit by its plans' landings (section 10), so a replay's log a tick is what the player saw. `camera replay --same-path --record <folder>` with `HBHT_REPLAY_PACE` makes such a tape headless.
- *Build `src/HBHT.Cli`* before a tape run after changing a default; `--no-build` after a test run runs the CLI's old core.
- *A match in yaw isn't a match in picture.* Compare the aim and distance to the target too, or draw it (`--chain-json`).
- *Wall time*: `camera replay <tape> --same-path --times <file> [--repeat 2] --battle-camera enhanced,PlannerThread=1` with `HBHT_REPLAY_WORKER=1` (the worker runs live even where the tape carries landings) and `HBHT_REPLAY_PACE=1` (at 60 ticks a second), `DOTNET_TC_CallCountingDelayMs=0` and `DOTNET_gcServer=0` (the CLI is built for the server collector, the game has the workstation one), one replay at a time on a quiet machine. `--times` writes the main thread's wall time for every drawn tick, by part (`WallTimes`, null unless asked for). The run ahead is replayed by the tape's budgets, not the clock, so on a slower core a replay's ticks read long where play would fall behind instead. A session's first battle hitches on code run cold; the fix is the packages being ReadyToRun ([releases](releases.md#the-net-runtime)).

**The original turns' measures** (`CameraMeasures`): an observer with an arena of its own, stepped a drawn tick at a time by `camera plan --chain` and the tests, which moves no picture. It measures rule 22's lag (from an action's first drawn tick to the camera's stay in the take for its strike), the walks of rules 23 and 24 (the share each is in frame, and at its ends), the waits before turns (whether the take ran on, moved or cut, and how far the eye closed on the body), and lingers in a finished action's take, which nothing asserts. The totals are the `measures:` line, and a `MEASURE lag|walk|wait <session tick> …` line each item follows it for a script. "In frame" is `CameraArena.Framed` at the planner's lens and 4:3, on the body where the composer draws it: stricter than a centre projected inside the frame, so a body at the frame's edge is out. The records say what each measure holds.

## 16. Known limits

The finished camera's known gaps, accepted as they are. `TheOriginalTurnsAreWatchedInTheScriptedFights` pins the cuts and reversals the original turns' fights still show, by fight.

- The opening with no enemy on the field looks to the spawn of set 0 a reserve's slot names; a reserve that comes in elsewhere (`ChooseSpawn`'s fall back where the point is taken) isn't foreseen.
- A few attackers stay hidden at every price tried: no take the chain keeps sees them or their wind-up.
- The follow camera's boom and the aim's pose keep to collision only, so the watch can take the picture against or under what's drawn and leave it over a few ticks. Between targets the aim's pan isn't judged for scenery, only its pan in from the view.
- `LensWorld.Under` reads the drawn ground by its face: a two-sided draw over open ground would read as a ground's back.
- The net cuts inside an outcome hold without waiting, as the chain's cuts do (`CutAt`), so it can cut onto a take that doesn't show the held body.
- A late plan from the mover chooses its first take from where the camera rests as it lands, but its later takes are the ones searched from the old pose.
- The driver's bridges join at the limits, not softly.
- Under the original turns, an action that begins as the hold before it ends, and the first of a sequence, are caught late (there's no time to go before them). A take run on through a long wait isn't judged past its span.
- The composer: an A press can carry a target past its reaction; after a skip a body can be drawn a tick off `BodyAt`'s forecast.
- `MomentWalk` is the line rule 24 draws between a walk and a small movement.
