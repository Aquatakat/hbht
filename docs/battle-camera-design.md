# The battle camera: design and plan

Written Nov 28, 2026, at commit `bda63c16`, for whoever builds the battle camera next. It holds the user's rules for the camera, their design for a new one, how that design can be built on what exists, and a plan in slices to take one at a time.

Read in this order:

1. This document.
2. [The battle camera, explained](battle-camera-explained.md), sections 1 to 10: what the present camera does and why it's hard to steer. The names used below (B, the director, the composer, the mover, a beat, a stop) are defined there.
3. [The handoff](battle-camera-handoff.md): where the work stands, what waits on the user, what's known wrong, and how to work on it with agents and tapes.

Sections 2 and 3 are the user's. The rest is a proposal: change it where building shows it wrong, and say so here. Keep the slice table in section 14 current. When the last slice is done, fold what's true into [cameras.md](systems/cameras.md) and delete this file, the explainer and the handoff.

## 1. Why a new camera and not more fixes

The present camera is two brains. `EnhancedCamera` ("B") was built for one action at a time and makes a whole shot for whatever state the battle is in. `BattleDirector` was added for Start Early and can only keep, widen or replace B's shot through one callback. Between them about 36 rules can write the camera's goal, and when the rule in charge changes, the shot changes though nothing on the field moved.

The restructure of Nov 28 put better questions in front of those rules without removing them, so the code grew. The user has since said what unlocks a different approach:

> B's shots are likely not going to be kept by the end of the project at all, and as such, we should not trust them to be the backbone of any camera decisionmaking. [...] We shouldn't overindex on it, and shouldn't be reticent to throw something it's doing out.

So the new camera is built beside the present one, switched on by one tuning value, and takes over one mode at a time. The present camera is left alone until the new one replaces it. Nothing is added to `BattleDirector` or to `EnhancedCamera`'s shot makers.

## 2. The rules (the user's, Nov 28, changed Nov 29)

In the user's words. Every camera change is judged against this list before any tape is. It changes only on the user's word. A rule's number is its name, which the code and the docs cite, so a rule keeps its number when it moves between the three ranks.

**Never broken.**

1. The stick is always relative to the camera.
2. No fast turns while I'm walking my character. A cut isn't as disastrous as you might think, but it's not ideal, and we'd have to create mitigations for it. Unintuitively, a cut is better than a turn that's too fast.
3. Every result is on-screen and plain to see when it strikes: most of the struck body showing, not a head over a rock or a shoulder past someone in front.
4. While I'm watching, the camera may never start at rest.
5. Entering targeting is entering a three-dimensional menu with no other physical indicators, and should behave like one. The camera should move moderately faster than usual to get into position, and target shots should stay consistent until the menu has been closed. A move inside the menu takes about the same short time however far it turns, two-thirds of a second at most.
17. My turn opens on a hard cut to one shot, always the same: a set distance and height behind my character, looking toward the nearest enemy. It doesn't have to see them, a hill in the way is fine, but it has to point me at them, however far off. The watching camera's picture is never carried into my turn, and the battle's first turn opens the same way.

**Strong rules.**

6. The view has hard limits on yaw, broken only rarely by targeting.
7. A hard cut means a party member is now ready to be controlled; avoid cutting while watching.
8. A low shot is better than an aerial one. Wide aerial shots not pointing downwards are also nice.
9. A move is made once, until it ends, and it arrives once: neither the turn nor the slide goes past where it's headed and comes back.
10. My own committed action is neither control nor watching: the camera may hold or move, whichever serves the next shot.
12. The attacker is seen making the attack, from the wind-up to the blow, not hidden behind its target or anyone else. It ranks under rule 7: the camera turns a long way to show the attacker, and doesn't cut for it.

**Preferences.**

11. Motion directs the eye to what happens next, not just "it's somewhere in frame". The camera goes to a strike and shows it near. A wide shot is for a strike whose two ends are far apart, like an arrow, or for several strikes at one place. Two strikes at two places get the camera going to each in turn, when there's time.
13. I see an approach coming.
14. Slow camera movements vary.
15. Avoid flipping sides (the 180° rule).
16. A control shot is legible about what it's looking at.
18. A shot isn't cluttered by actors it isn't about. One close to the lens counts for far more than one in the background.

**What changed on Nov 29.** The user recorded six tapes under `Planner=1` (`out/recordings/2026-11-29_173347` to `_181521`, 40 notes, read against their logs in the gitignored `out/camera-restructure/d24/notes-1129b.md`). Rather than answer each note with a fix, the notes were turned into changes to this list, drafted from them and approved by the user as written: rules 3, 5, 9 and 11 reworded, 12 raised from a preference to a strong rule, 17 and 18 new (18 is the user's own cost for bodies a strike isn't about, from the tape before). What each answers:

| Rule | The notes behind it | What the logs showed |
| --- | --- | --- |
| 17 | Thirteen on the opening shot: too far or too wide, facing away from the enemies, and "a hard cut with a specific distance to the character means I can control them" | Of 142 openings, 33 looked more than 90° from the nearest enemy's bearing and 27 stood 12 units or more back; the two farthest (21.7 and 24.6 units) were the watching camera's picture kept; a battle's first turn kept the intro's shot |
| 3 | Brenna behind a rock as a spell lands; Abrecan behind Alaron in an aim | The sight test passes a body whose middle or top is clear, so the struck counted as seen at all 189 strikes |
| 12 | "The wolf was occluded, making it impossible to see that it was attacking Rheda until the attack had completed", and two like it | A hidden attacker cost 30 or nothing, and was hidden at 22 of 177 strikes |
| 11 | "Pull the camera towards him, and replicate the alternating pan"; "we could have closed in"; against a wide shot round three strikes at one place that "works well" | Distance was priced from where the pose aims, so a shot aimed 12 units from the struck paid nothing for standing 18 from him |
| 9 | Three pans that "overshot by a tad" | The aim point passing its goal by 0.8 to 1.6 units and coming back, on 13 of 31 slides of 2 units or more; the yaw barely reverses |
| 5 | "The flip into melee aiming does not have to be so gentle" | Both notes were their tape's largest turn, about 100° in 1.4 to 1.6 s; the aims called right turned 18° to 33° in under half a second |
| 18 | "Other actors aren't in the way or creating confusion", of a shot that worked | A flat 2° a body in frame, whatever its size on the screen |

Three calls inside them, put to the user and approved with the list: rule 17 **reverses the answer to note 2350** of tape `190122` ("the camera is just over here now"), which had stopped a far enemy from turning the opening, so some openings cut far round again, the bet being that a shot of always the same shape reads where that one didn't; rule 17's numbers start at 8 units back and 12° up, within 30° of the nearest enemy's bearing; and rule 12 ranks under rule 7. The user asked that the follow camera's getting ahead of the character, and its boom cut short against a wall, be left for now and approaches considered.

**What the user added when asked** (Nov 28):

| Question | Answer |
| --- | --- |
| On rule 2's cut | "I'm mostly thinking out loud. There's no actual situation during combat where it would make sense for a hard camera cut" while walking. So in practice: never cut while the player walks, and never turn fast either. |
| On rule 4, whether a watched shot may settle | Undecided: "I'm kind of afraid of what it might feel like if the camera ever stops moving." A version with every shot completely still "was so strange". Chosen for now: **every watched shot is a slow move** from a start framing to an end framing, both checked in advance. |
| When two results are too close in time to travel between smoothly | A wider shot that holds both first. Then delaying the later result. A cut last. |
| What the cut that opens a party member's turn shows | The character and their nearest threats. "Reserves can be ignored up until they become the nearest threat." Superseded by rule 17 (Nov 29): it points at the nearest enemy from a set distance, and doesn't stand back to fit the others. |
| Enemies still walking during the player's turn | "Let's try a nudge with the same rules as the pack from before, but a tad stronger. It's a weird amount of importance - we don't necessarily need to see everyone moving everywhere, but it would be weird to not see them at all and not know where they've stopped." |
| Random candidates and the battle's dice | Fine either way. "I kind of like the idea of a more limited set of random choices because it might make for some interesting choices. Or it might end up looking weird." |
| How far ahead the camera may know | "The obvious solution is just always having the entire schedule always available to the director." |
| Targeting | Not a worry for now: small, simple, and of little consequence to the rest. |

Earlier words of the user's that still stand and aren't in the list: high shots looking down are unwelcome (35° from 19 units away was "very weird"; a 6° shot they "like a lot"). The same slow rotation every enemy turn gets "uncanny". Reserves walking on are "probably fine to be seen at a distance". Players steer correctly by instinct whatever the camera does "unless it's whipping around at an unreasonable speed".

## 3. The design (the user's, Nov 28)

**Scored candidates, chained.** Finding a goal shot by fixed rules works fairly well but "backs itself up into a corner and we end up with a situation where it's forced to do a 160 degree pan immediately". Instead, each shot wanted gets a handful of candidates, some random, scored on:

- which actors are visible;
- actors hiding other actors;
- actors hidden by terrain;
- how much a given angle suits a given kind of attack;
- how easy it is to move from this shot into the next one, and the ones after that. Done right, the camera gets a "rail" chained through every shot from one player-controlled section to the next.

**Following a party member.**

- *A nudge, not a magnet.* Shots shouldn't force a targeted enemy into the frame. The pull is "an adjustment that slides that way while the camera is already moving". With only a nudge at stake, the cone that picks a target can be wider.
- *The opening cut is where enemies get framed.* A hard cut into a party member's turn is free to be aggressive about it.
- *The camera follows a point ahead of the character.* The point is on a smoothed, delayed leash: fully extended after about two seconds of running, returning gently to the character's feet as they stop. It has a speed limit. On a quick reversal at full speed it can't swing round the character, so it stays where they were facing for a moment and then slides under their feet until it agrees with the new heading.
- *A long settle.* The camera needn't be at rest when the stick stops. Five seconds or more is fine.
- *A pack is one target.* "If we're not looking at the far edge of a group of wolves, that's probably fine." As the character approaches, the target bends toward them, elastically, staying inside the pack's radius.

**Aiming a blow.** The ideal shot is 45° to 90° behind and to the side of the character, best in the middle of that band. The entry should move 30° to 50°, where today's least is 10°. The camera's move stands in for a menu. Once a shot is chosen for a target, it's that target's shot until the player backs out or attacks.

## 4. The shape of it

Four states, by who has the stick. Each has one thing that decides the picture.

| State | When | Decided by | Section |
| --- | --- | --- | --- |
| **Watching** | No turn of the player's is open. This begins a few ticks after the player commits an action. | The **plan**: a chain of takes through everything scheduled until the player's next turn. | 6 to 10 |
| **Mine, free** | The player's turn, before an action is chosen. | The **follow camera**: trek's camera with a nudge. | 11 |
| **Mine, aiming** | Any targeting state. | The **menu**: one shot per target, fixed while the menu is open. | 12 |
| **Hand** | The player is orbiting with R or the camera stick. | The original's camera, as today. | |

Under them, shared by all:

- **One scorer.** Given a pose, some subjects and a moment in time, it says whether the pose is allowed and what it costs. The rules list is its structure (section 8).
- **One sight test.** Whether a pose sees a body, asked one way everywhere.
- **One mover.** `CappedMotion`, as it is.

The words used from here on:

| Word | Means |
| --- | --- |
| **Pose** | The four numbers of a `Shot`: aim, yaw, pitch, distance. |
| **Timeline** | Everything the composer has scheduled from now to the player's next turn, with drawn ticks (section 5). |
| **Arc** | One action as the camera sees it: where it starts, what travels (the actor walks, or something flies), where and when it lands. |
| **Moment** | Something the camera must show, with a span of ticks and the bodies involved. One arc, or several at one place. |
| **Take** | One held camera setup covering one or more moments: a start pose, an end pose, and the slow move between them. |
| **Chain** | The sequence of takes chosen for a whole stretch of watching. |
| **Sequence** | One stretch of watching, from the player committing an action to their next turn opening. |

## 5. The timeline

The plan needs the whole of what will be drawn, with times. The user's position is that the director should simply always have the entire schedule. Measured on the five tapes of Nov 28, that is already nearly true inside the composer. What's missing is a way to ask.

**What was measured** (188 actions, 90 sequences, 153 results; drawn ticks):

| | |
| --- | --- |
| From the player committing to the rules having run ahead to their next turn | median 7 ticks, nine in ten within 31, at most 63 |
| From then to every action in between having a drawn start | 0 ticks in 85 of 90 sequences, at most 9 |
| An enemy's action, once placed: how far off its first result is | at least 100 ticks, median 351 |
| The player's own committed action: how far off its result is when first known | 40 to 154 ticks, median 57 |
| Watching ticks on which some finished action has no drawn start yet | 0.6% |
| A result's drawn tick changing while the player only watches | never seen (0 of 153), except as below |

So a tenth of a second after the player commits, the whole sequence is scheduled. The short notice the explainer reported for some results is the player's own action, which lands within a second or two of being chosen. It isn't the schedule being late.

**Most sequences are short.** In 53 of the 90, no enemy acts between one party member's turn and the next: the sequence is the player's own action, about two seconds, and the next turn. 25 have one enemy action, and 12 have two to six. The chain matters for those 37, and they are where the complaints are.

**What can move a time already given.** Only these:

- *The player pressing A* to skip a wait or a walk, or Start. It re-places several actions at once, hundreds of ticks earlier (`Forward`, through `Release`, `SkipWalks`, `SkipHold`, `FastForward`). Seen on 4 ticks across the five tapes.
- *Rare automatic catch-ups*, once or twice a battle: a body drawn from two different ticks touching another (`Resolve`), an opened turn closing behind (`BringBehind`), the battle's last action starting (`Snap`).
- *The player's own open turn*, which is drawn on the present and whose clock is held while an aim is held (`Hold`).

Each is a write to a `DrawnAction.Start`, and a release (`Release`) can also carry a body on without one. The version below catches both.

**The query.** `BattleComposer.Timeline()` (`BattleComposer.Timeline.cs`) returns a `BattleTimeline`. Nothing about how the composer schedules changes. It lists a `ScheduledAction` for each action that has a drawn start and that the drawing hasn't retired, in drawn order. The player's turn that ends the sequence isn't listed while it's open: it's drawn on the present, and a result in it while the battle still waits on the player there (5 on the scripted fights) is not the timeline's. Once the player commits and the recording runs past the turn, it's listed. Each field, and what it's built from:

| Field | Built from |
| --- | --- |
| The acting body, the drawn ticks it starts and ends | `DrawnAction.Current`, `Start`, `DrawnAt`. The end is unknown for the few actions whose spell or missile is still alive in the recording (`EndOffset` null: 4 of 66 on the tapes). |
| `Walks` (`ScheduledWalk`): the body, drawn start and end ticks, where it sets off and ends, its length, a point every 4 drawn ticks | Each episode in a decided part (`DrawnAction.Episodes`). A walk is any run of the episode's ticks on which the body's recorded centre moves more than `MoveEpsilon`, stills of up to `Gap` ticks bridged, so a push, a flee or a reserve walking on counts, not only `State` `Moving`. |
| `Results` (`ScheduledResult`): the beat, kind, target, source, drawn strike tick, where target and source are drawn then, the drawn tick its hold ends, its end | `DrawnAction.Beats` in decided parts. The strike is `DrawnAt(beat.From, beat.Part)`, places `Framed(beat, beat.From)`, the hold's end `Shown(beat)`. A beat's kind can still gain `Defeat`, and its end is null while it plays on. |
| `Flights` (`ScheduledFlight`): a missile's or spell's actor's drawn start and landing ticks, path | `DrawnAction.Things`; the start from the part's `MissileLaunched` or `SpellVisualStarted` cue, the path from the frames' `Missile` and `Visuals`. Numbers aren't listed. |
| `Standing` (`ScheduledStanding`): a body joining, dying, fleeing or gone, on its drawn tick | The `CombatantJoined`, `CombatantDied` and `CombatantGone` cues on the body's own timeline, inside an episode of the action. |

And beside the list:

- **Where any body is drawn on any drawn tick to come**: `BodyAt(body, drawnTick)`, and `DrawnTickAt` for the recorded tick it's drawn from. Each time the version rises, the composer steps every body's timeline from now to where it rests by `Move`'s rule (`Idle`, the same code with the drawn tick as an argument) and the snap once the newest action reaches the present, and keeps the cursors. A call is a lookup. On the five scripted fights it matched the drawing exactly (worst error 0) for every body at every strike, 862 comparisons, each against the earliest forecast made under the version standing at the strike: 33 to 629 drawn ticks ahead, about 50 at the median. It is null for a tick passed, a body gone, or a frame forgotten.
- **Whether the list is complete** (`Complete`): true once the recording has reached the player's next turn or the battle's end, every action before it has a start, and every listed action's parts have their shifts decided. A part undecided has its results and walks left out. On the scripted fights no tick was ending-reached with a part undecided.
- **Every result, accounted for.** A result is struck, in the drawing, on the first drawn tick its target is drawn from the result's recorded tick or past it. On the five scripted fights, 96 results: 91 struck on the drawn tick the timeline forecast, with their target where it said, and 5 struck in the player's turn still open. Those five are the player's own blow landing in a turn the drawing has open on the present (Turn, TargetAttack, Facing, Action, Result, with the battle still waiting on the player when the hit is recorded): drawn as it's recorded, never ahead. Pressing A changes this. A skip can carry the forecast strike onto a tick already passed, and in 13 results of the 27 in the three skip fights it carried the target past its result while the result's own action was still to reach it: the target is drawn past its reaction, and the action's timeline strikes later on a body already gone on. Two results' targets were gone before they were struck.
- **How the sequence ends** (`Ending`, a `TimelineEnd`): the player's next turn (which body), or the battle over. Null while the recording hasn't reached either.
- **When the player's next turn is expected to open** (`TurnOpensBy`, a drawn tick, asked afresh on each call and outside the version). `TurnOpensIn` is a lower bound from results alone: on the tapes the turn opened a median of 6 ticks after it, and 76 or more after it one time in ten, because it ignores walkers still in reach. An exact forecast is possible, since four of the five conditions in `Opens` only ever become true as time passes once the schedule is fixed. It means giving those conditions a tick to be asked about, where they read the present one now. Do that only if the lull turns out to matter. Until then the lower bound is enough, and the last take simply runs long (section 10).
- **A version number** (`TimelineVersion`, with `TimelineChanged` saying why). It isn't raised at each write to a `Start`: more than that moves a drawn tick (a part's shift decided, an episode's `To` growing, a beat's end, a thing ending) and several writes are the drawing's own catch-ups. Instead each call after the composer changed (a frame recorded, a drawn tick, a press) compares a cheap signature of each listed action, rebuilds the entries whose signature moved, and raises the version only if an entry, the recording's last tick, the ending or completeness differs, or a body is drawn other than `BodyAt` said (`Departed`, a press or a catch-up). An entry dropping out as the drawing retires it doesn't raise it. On the five scripted fights it rose on 1.5 to 2.6% of watching ticks, all as the run-ahead recorded or scheduled, and never with nothing reported changed. **Once the timeline is complete it doesn't rise without a press**: on those five fights, none. In the fights where A skips holds or walks, 11 a fight rose with no press while complete before and after: 8 to 11 are one sequence ending as the next is scheduled (`Scheduled`, `Recorded`, `Ending` together), and 2 or 3 are `Departed`, a body drawn a tick behind what `BodyAt` foretold, more than a hundred ticks after the last press (an open question, below).

**The composer keeps asking `BeatShots` its two questions** (`IBeatFraming.CanHold` and `Travel`, in `BeatsBefore` and `BeatsClear`) exactly as now, whichever camera is on. On tape 092200 those answers delayed seven actions by 796 ticks in all, so they matter to the schedule. Leaving them alone keeps the schedule identical under both cameras, so one tape replays under either, and it avoids a loop in which the schedule depends on shots that depend on the schedule. Both answers are pure functions of where the results' bodies stand, the arena and the tuning.

**Where a strike isn't what's seen: a caster who is one of its own spell's targets.** `Strike` is the drawn tick the result's part reaches it. A spell cast at several targets has a part a target, each drawn ahead by its shift so the strikes land together. The caster's body is drawn on the action's own clock until its own episode ends, so when the caster is itself a later part's target, that part runs ahead without it: the effect shows nothing at `Strike`, and about 110 drawn ticks later the body jumps onto the part's clock near the end of its reaction. On tape 092559, Alaron's Strength at Abrecan and himself (action 7): Abrecan's lands at drawn 2543; Alaron's `Strike` is 2553, his body is drawn idle from his own clock till 2663, and at 2664 it jumps from recorded tick 2870 to 3136, past the reaction's start at 3025, with the buff's visual first showing then. Five results on four of the six tapes of Nov 28 are this (Strength, Air Shield, Endurance), and they are the only failures `camera plan --verify` reports on them. It's the composer's drawing that is wrong, not the timeline, and the present camera features the result at the same early tick (the user's note on that tape at 2848, "peculiar camera movement while Abrecan received his Strength buff", falls between the two ticks). Slice 2b fixed the drawing: the caster now leaves its own clock for the part's as the part's strike on it lands (`BattleComposer.SelfStruck`, [combat](systems/combat.md)), so it's drawn from the result's recorded tick at `Strike` and plays the reaction through, and the timeline's `Strike` is what's seen for these results too. `--verify` reports none off the forecast on the six tapes.

**Traps.**

- Frames the drawing has passed are forgotten (`Retire`, `Forget`): a place asked for before the slowest body's present tick comes back null. Future ticks are always kept.
- The composer caches travel times per pair of results and never clears the cache (`_travels`). A tuning change mid-battle leaves stale ones.
- How fast the rules run ahead is the machine's (about 39 recorded ticks per drawn tick on the user's). A replay takes it from the tape. A test sets it (`TicksAhead = 97`, `Budget = null`).

## 6. Moments

A pure function from the timeline to a list of moments. No camera state goes in. It's `CameraMoments.Of(timeline, place, tuning)` (`CameraMoment.cs`): `place` says where a body is drawn on a drawn tick, which the composer's `BodyAt` answers, and the thresholds are `CameraTuning`'s `MomentClose`, `MomentWalk`, `MomentFar`, `MomentJoin` and `MomentWiden`. `hbht camera plan <recording>` prints the moments of each sequence of a tape, and `--verify` runs slice 1's checks over it (`TimelineCheck`, which the scripted fights' test shares).

**Arcs first.** Each scheduled action becomes one arc (`CameraArc`), from what is left of it to show from the timeline's `Now`: a strike whose hold ended before `Now`, and a walk that ended before it, are dropped before its shape is decided, so the player's own action doesn't read as an approach for a walk in their turn (20 of the player's actions across the six tapes of Nov 28 would have). An arc with nothing left makes nothing. An action whose results land on several drawn ticks (a spell's part a target, a later defeat) is one arc with several strikes. A walk counts when it's 3 units or more, by any body in the action. An arc's **reach** (`Reach`) is the greatest distance across the ground from a source to its target at their strike, over its strikes; a result with no source, or on its own source (a self-cast, a potion), has reach 0. Every arc with a strike has exactly one distance class from its reach, and Approach and Many beside it:

| Shape | Test (starting values) | What must be shown |
| --- | --- | --- |
| **Close** | Reach up to 4.5 units (`MomentClose`). | Source and target together at the strike. |
| **Mid** | Reach over 4.5, up to 11.5 (`MomentFar`). A spell on an ally a few units off, a short throw. | The target at the strike, and the source in the same take: the two fit one frame from a normal distance. |
| **Far** | Reach over 11.5. Something flying isn't needed; `Flies` stays a fact on the arc. | The target at the strike. The source too, either small in the background of the same take, or in a take of its own before it. The chain chooses. |
| **Approach** | Beside the class: a body walks 3 units or more (`MomentWalk`), whether or not it ends in a strike (closing in, fleeing, a reserve arriving). A walk and a blow is Approach and Close; the bandit who walks and hits from 10.9 is Approach and Mid. | The destination and whoever is there. The walker entering the frame for at least the last part of the walk. The strike, if there is one, in the same take. |
| **Many** | Beside the class: results on two or more different targets, whatever ticks they land on. | Every target at its strike. The source if it fits. |

The reach is a number because the scorer will use it continuously (the preferred angle going from side-on when close to along the line when far); the classes are for reading.

The player's own committed action is an arc like any other (rule 10). The player's turn still open isn't in the timeline, so a result in it isn't in any moment.

A reserve walking on with nobody at the end of its walk, and a flee, are arcs with no result. They make a moment only where no other moment overlaps them in time. Otherwise they're bodies a take may happen to see. An arc with neither a result nor a walk makes nothing.

**Moments from arcs.** Arcs are walked in the order of their landing ticks (the first strike; with none, the end of the longest walk). An arc joins the moment before it only where they overlap: its first strike lands before that moment's last hold ends. Arcs that follow one another are moments of their own, and the chain decides whether one take covers them (section 9's groups), its aim then the middle of all it holds. In a melee everything shares a place, so a join by place and a gap made a whole round one moment with one aim (tape `2026-11-29_110041`, note 8449). It must also share the moment's place: the moment's places and the arc's together spread no more than 1.35 times what the wider of the two spreads alone (taking 4.5 units as the least). An arc's places are its targets and sources at their strikes and its walks' ends. That is `BeatShots.SharesStop` over any number of bodies, the test the composer already spaces results by, so the camera and the schedule agree about what "one place" is; `MomentWiden` and `MomentClose` start at `StopWiden` and `StopNear`'s values, and should move with them.

A moment (`CameraMoment`) records:

- its span: from its earliest arc's start (the action's start, or a walk's if sooner) to the last result's hold ending (an arc with no result: its last walk's end). It can begin in the past (for the player's own action, when their turn opened): the camera's time for it begins at the later of that and now;
- its **strikes** (`CameraStrike`): drawn tick, kind, target, source, where both are drawn then, and the hold's end, for each result. These are the hard deadlines;
- its **approach**: each walk of its arcs (`ScheduledWalk`: body, start tick, end tick, path);
- its **subjects** at each strike tick (`CameraSubjects`), with weights: targets 1, sources 0.5, walkers 0.5, and whoever a walk is walked at 1. A walker counts from its walk's start, where `BodyAt` places it. Who a walk is walked at is the body hostile to the walker nearest the walk's end within 8 units across the ground (`MomentWalkedAt`, the present director's test), placed where it's drawn at the subjects' tick; a flee or a reserve walking on with nobody there adds nobody. `CameraMoments.Of` takes the bodies on the field for this. A body that is two of these weighs the most of them. A moment with no strikes has its subjects at its last walk's end.

Every result listed to strike from now on is in exactly one moment. Over the eight scripted fights and the six tapes of Nov 28, every result was in exactly one moment of the plan standing on the drawn tick the timeline had it strike, and no plan split one.

**The lull.** If the last moment ends before the player's turn is expected to open (`TurnOpensBy`), a final moment with no strikes covers the gap, from the tick after it to that one. Its subjects are whom the last moment was about: its bodies of weight 1 (its targets and whoever was walked at), placed at the lull's start. Not its sources and walkers: once everything has struck, a body standing behind someone isn't something to turn the camera for. It exists so there's always a take, and rule 4 holds. With `TurnOpensBy` the lower bound of section 5, the lull is usually a single tick and the turn opens tens of ticks later (60 at 4147 on tape 190122), so the last take runs on past the plan's end.

**How a plan changes inside a sequence.** On the tapes the moments change a few times a sequence, mostly as the run-ahead records a walk or a hold lengthening (`Recorded`, a tick at a time while a walk is recorded) and as the next action is scheduled. A sequence's first plan can be empty: the commit opens watching a few ticks before the rules have recorded anything of the action.

## 7. Takes and their candidates

A take covers one moment, or two or three consecutive moments when one setup can show them all (the user's "a wider shot first"). Slice 3 builds the take for one moment, in `CameraTake.cs`: `CameraTakes.BasePoses`, `Moves`, `Instants`, `Judge` and `Choose`, with `CameraTake` (a `TakeMove`, its start and end pose, its span and its turn), `CameraChoice` and `CameraDice`.

**Its span.** A take for one moment runs from the later of the moment's start and the timeline's now to the moment's end, and at least `TakeLeast` (60) drawn ticks. The turn's opening is only a lower bound, and the take runs on past it, so a lull a tick long still has a take that moves.

**A candidate take is a move, not a pose.** It's a base pose, which is its start pose, a kind of slow move, and a direction:

| Move | What changes over the take | Rate (today's values, which the user liked) |
| --- | --- | --- |
| Orbit, either way | yaw | 3.75° to 6.5° a second, faster from farther back: `WatchTurn` times the distance over `WatchOrbitAt`, within `WatchOrbitScaleLeast` and `WatchOrbitScaleMost` |
| Push in, turning either way | distance down, with a slight turn | 6% of the distance a second, at most 18% in all (`WatchPushRate`, `WatchPushDeep`); 3° a second (`WatchPushTurn`) |
| Pull out, turning either way | distance up, with a slight turn | the same, reversed |
| Truck, turning either way, with a walk in the span | the aim moves by the longest walk's own move over the span | the walker's own speed; 2° a second (`WatchPanTurn`) |

Every part of a move runs at an even rate the whole take, so no take ends in a rest: a push in or pull out spreads its distance change over the whole take, and its slight turn runs the whole take. A take's whole turn is at most `TakeSweepMost` (45°): a longer take turns slower, but not below `TakeRateLeast` (1° a second). At the table's rates a 17-second take would otherwise orbit about 90°; the take the user liked turned 16° in 500 ticks.

From those and the take's length come its start pose and end pose. A candidate is judged at its start, at every strike tick in its span, at a moment with no strike its subjects' tick, and at its end, with every body where the timeline says it will be drawn at that tick. Its cost is those judgements' terms together with the take's own (the walker's), the pose's own terms (pitch, distance) counted once at their most and the rest summed. Rule 4 falls out: a take with no move isn't a candidate.

**Base poses.** For each take, about 150, made from:

- *Yaw*: `TakeYaws` (twelve) evenly spaced; the two side-on to the first strike's line from source to target; the two along it, with the source behind the target and the other way; the yaw the camera has now and the yaw it's coming to rest on, where there is one; and `TakeRandom` (eight) drawn at random.
- *Pitch*: `TakePitches` (8°, 14°, 20°, 28°), and for each random yaw a random pitch from `TakeRandomLow` to `TakeRandomHigh` (6° to 30°).
- *Aim*: the weighted middle of the subjects at the take's first subject tick. For an approach alone, that's between the destination and whoever is walked at, weighted to the latter.
- *Distance*: the nearest that fits every subject at every subject tick (`ShotFraming.DistanceToHold`), and that times `TakeWider` (1.25). Never under `StopLeast` (7.5) while watching.

The pose the camera is on now is always among them, so keeping a shot is one of the choices and needs no rule of its own. On the six tapes of Nov 28 that makes 830 to 900 candidates a moment.

**The random draws** come from the planner's own generator (`CameraDice`, SplitMix64), seeded from a number for the battle and the index of the sequence's first action. Not from the battle's dice: the rules must play the same whether or not a camera is watching, which several tests hold. Seeded this way, a replayed tape makes the same choices. A battle has no seed of its own; `camera plan` uses the battle's number in its segment. Zero random draws works.

**Work is counted, never timed.** Sight tests against the arena are the cost. The planner runs the cheap tests (the eye, the pitch, targets in frame) on every candidate, then judges with sight those passing, in order of their cheap cost, stopping once a cheap cost can't beat the best found, since sight only adds. On the tapes that's 20 to 172 sight tests a moment, against 1,600 to 2,100 to judge every candidate. If a replan needs spreading over several ticks, its budget is a count of sight tests per tick, as the composer's `SearchChecks` is, so a replay is exact.

## 8. The scorer

One function: is this pose allowed for these subjects at this tick, and what does it cost. Costs are in **degrees of turn**: each preference is priced by how many degrees the camera should be willing to turn to satisfy it. That makes the weights something the user can reason about.

It's `CameraScorer.Judge(pose, instant, arena)` (`CameraScorer.cs`). A `CameraInstant` holds the strikes at the tick with their arc's reach, the subjects with their weights, and every body where it's drawn then. Bodies that aren't subjects still hide subjects. It returns a `CameraJudgement`: a `CameraRefusal` or none, and the cost as named terms, so each can be tuned. `CameraArena` holds the arena: the sight test (`Sees`, which counts its sight tests), the framing alone (`Framed`), and the eye off the field or under the ground, which `ShotFinder.Outside` and `UnderGround` answer. Every number is a `Take…` value in `CameraTuning`, or one of the watch's or the stop's it shares.

**Not allowed** (the never-broken rules, and physical sense):

| Test | Rule |
| --- | --- |
| At a strike tick, the target isn't in the frame or is hidden by terrain or a body | 3 |
| The take's start and end pose are the same | 4 |
| The eye is off the field, under the ground, or nearer than 3 units to its aim (`TakeNearest`) | |
| The pitch is above 45° (`TakePitchMost`) | 8 |

**Large costs** (the strong rules):

| Term | Starting cost | Rule |
| --- | --- | --- |
| Pitch above 12° | 1° per degree above, up to 20° (`TakePitchLiked`, `TakePitchLow`) | 8 |
| Pitch above 20° | 4° per degree above, in place of the 1° (`TakePitchFrom`, `TakePitchCost`): 14° costs 2, 20° 8, 28° 40 | 8 |
| The attacker not seen making its attack: a strike's source (not a result on its own source) out of frame or under 4 of 7 points, judged on the strike's tick and through its wind-up | 200° (`TakeAttackerUnseen`), half a cut, shared among the ticks judged; above 4 of 7, its hidden share at `TakeStruckHidden` the same way ("attacker hidden") | 12 |
| A cut to reach this take while watching | 400° | 7 |
| A transition that can't be made in time under the yaw limits | see section 9 | 6 |

**Small costs** (the preferences):

| Term | Starting cost | Rule |
| --- | --- | --- |
| At a tick judged, any subject but a strike's target or an attacker judged by rule 12 out of frame or hidden: a walker, another arc's body in a joined moment | 60° × its weight (`TakeSubjectUnseen`) | 13 |
| At a strike, the target away from the middle; with no strike, the heaviest subject | up to 60°, growing past the middle 45% of the frame (`TakeOffMiddle`, `TakeMiddle`). It began at 30° (section 9, the travel) | 11 |
| A walk that matters: the share of its last two seconds the walker is out of frame | up to 40° (`TakeWalkUnseen`, `TakeWalkWindow`) | 13 |
| The view's angle round from the source-target line, against the angle the arc's reach asks for: side-on (90°) at a reach of 4.5 or less, along the line with the source behind the target (0°) at 11.5 or more, in proportion between. Nothing for a result on its own source. | 0.3° per degree (`TakeAngle`) | "how much we like an angle for an attack" |
| Distance: at a strike with a source, the eye's distance from the middle of its target and source against the nearest that holds the two aimed at that middle from the pose's yaw and pitch, whatever the pose aims at, paid at each strike (not once at its most); otherwise the pose's distance against the nearest that fits from its own aim | 30° per doubling (`TakeDistance`; at 10 a take aimed between Alaron and Abrecan 11.8 back beat going to each in turn, tape 190122's note 5140; at 20, measured from the pose's aim, a take aimed 12 units from Alaron paid little for standing 18 from him, tape 173347's 3742) | 8, 11, 16 |
| The same kind of move, the same way, as the take before | 20° | 14 |
| At each strike, each body that's neither its target nor its source, by the share of the picture it takes (rule 18) | 2° (`TakeBystander`) at 3.5% of the picture (`TakeBystanderShare`), in proportion: the box round the body (its radius either side, its height) as the lens sees it at its depth, clipped to the whole picture, over the picture (`CameraArena.ShareOfPicture`, `CameraScorer.Clutter`). A person 1.4 wide and 1.9 tall 9 units off costs about 2°, a third of the picture about 19°. Over the six tapes a body at a strike costs a median 1.5°, 90% under 4.1°; Alaron in front of Abrecan at tape `174659`'s 8807 cost 15.6°. Before Nov 29's rule 18 it was a flat 2° for each body whose centre was in frame: The user's (Nov 29, their note 8449 of tape 110041, "shots that frame irrelevant actors", and "it gives us more levers to pull in order to dial in a series of good shots"): a lever beside distance for dialling in a run of shots. At 2 over the five fights reversals 15 to 6, but cuts while watching 6 to 9 (each the chain's own cut into a sequence's first take, from where the last left the camera); 4 and 6 cost 12 and 13 cuts | note 8449 The user keeps it at 2 for now (Nov 29: "even with the downsides the overall ineffable feel might just be better") and will judge it again in a full run through once the follow camera and the aim are in. |

The side of the screen (rule 15) is a transition cost now, in section 9. A fixed vantage for the battle, a side of the line from the party's middle to the enemies', ran through the pairs in a melee. Two near poses on neighbouring pairs fell on opposite sides of it.

How each is measured:

- Pitch and distance are the pose's own terms. A take counts them once, at their most.
- "Away from the middle" is the greater of across and up, as a share of the lens's margins.
- The nearest that fits is `ShotFraming.DistanceToHold`, never under `StopLeast` (7.5): at a strike with a source, of its target and source aimed at their middle, measured against the eye's distance from that middle, so two ends far apart (an arrow) or large bodies need, and pay nothing for, a far eye; otherwise of the tick's subjects from the pose's own aim, against the pose's distance. `TakeDistanceFromStruck` 0 brings back the measure from the pose's aim at a strike, for measuring against.
- Rule 12's attacker is judged at the strike's tick and at `TakeWindUp` (2) ticks spread back across `ChainLead` (30) before it, from when the camera is due in the take (the timeline doesn't say where a swing begins); ticks before the take's span are past and left out, and the rest share the 200° equally, so an attacker hidden through all of them pays it once and a cut (400°) is never cheaper than hiding it. Each tick is one more graded sight test of the attacker for every candidate judged with sight. At 3 ticks over the five fights the wolves' first plan took 25 ticks rather than 10, a repair cut and a strike went unseen; at 1 a single step of the path's search spent 632,089 work in one tick of the bandits (section 9's search yields once a candidate, not inside one). At 2 neither happens.
- The angle is measured across the ground, between the way the camera looks and the way from the target to the source. Its bounds are `MomentClose` and `MomentFar`.
- At a take's start and end, only the eye and the pitch are judged.

Every number above is a place to start, in `CameraTuning` so that `--battle-camera` can set it.

**The one sight test** (`CameraArena.Showing`, and `Sees` over it). It grades how much of a body shows. A body is drawn as its look's height from its feet (the bottom of its sphere), its radius either side; seven sight points lie over that outline as the lens sees it: the middle column at a fifth, half and 82% of its height, and either side (0.7 and 0.6 of its radius along the lens's right) at 45% and 72%, each pulled just inside its near side. A point is hidden when another body, an upright capsule from its sphere to its height at its radius (`SightBodyWidth` 1), or the arena, a sphere of 0.1 swept past see-through triangles, crosses the line to it. **Seen** is the body's centre inside the lens's margins (85% of the half-width and upper half-height, 55% of the lower) and at least 4 of the 7 points clear (`SightShowsLeast` 0.55): rule 3's "most of the struck body showing". At a strike the scorer refuses a struck body under that, and above it charges `TakeStruckHidden` (60°) times the share hidden ("struck hidden"), so a pose showing all of it beats one showing 4 of 7 by about 26°. Over the six tapes of Nov 29 with the attacker and distance terms in, strikes the dry chain shows at 4 or 5 of 7 (at `TakeDistance` 30) are 24 of 187 at 30, 15 at 45, 12 at 60 and 13 at 90; 21 before this round. At 60 the dry chain cuts once more, on tape `175307` at 7501, two overlapping moments with no time between them (29 ticks short), where the driven camera already cut before; at 90 the largest turn between strikes on `180651` goes from 46° to 76° as well. As built (`TakeWindUp` 2) it's 14. Every other subject is seen or unseen by the same test. The aim asks it of the one aiming as well as the target, refusing the one aiming under 4 of 7 and charging their hidden share the same way. A body hidden is put down to whichever hid more of its points, a body or the arena. The test stops once too few points are left to reach 4. Its seven sweeps cost about twice the old test's two, so each counts 2 sight tests toward the planner's work (`SightTestCount`).

The test it replaced called a body seen when neither the arena nor another body (a sphere at 1.2 times its radius, which covers only the lower part of a standing person) crossed the line to its middle **or** its top. Over the six tapes of Nov 29 it passed 9 strikes where 3 or fewer of the 7 points show, and the user's two notes: at tape `173347`'s 10274 the line to Brenna's middle threads a seam in the rock's collision while every point either side of it is blocked (2 of 7 show; the rock isn't see-through, so skipping see-through triangles doesn't matter), and at tape `174659`'s 8807 Alaron's sphere covers Abrecan's lower half but not his middle or top line. `CameraTuning.SightGraded` 0 brings back the old test and the flat bystander cost, for measuring against. The old camera's `ShotJudge` and `SightLines` are unchanged.
## 9. The chain

**It isn't expensive.** The cost of going from one take to the next depends only on those two takes. So the best chain is a shortest path. With N moments and K candidates each, that's about N × K² small sums. Looking further ahead costs nothing extra.

**The graph.** Because a take may cover one, two or three consecutive moments, a path is a way of cutting the moments into consecutive groups and picking a candidate for each. `best[j][k]` is the cheapest way to have shown moments 1 to j, ending in candidate k of a take that ends at moment j:

```
best[j][k] = min over i (j-2 ≤ i ≤ j), and over every candidate k' of takes ending at i-1:
                 best[i-1][k']  +  transition(k' → k)  +  cost(k for moments i..j)
```

The start is the pose the camera has when the plan is made, left as it's made (the dry run). The driver passes a `ChainStart` instead: a camera still moving starts from where its mover comes to rest (`CappedMotion.Rest`), left on the tick it gets there, and a replan behind takes held fixed starts from the last of them, left at its `Ready` and running its move till then.

Every transition priced is kept by its two candidates for the plan's life, so a group thinned again on a later pass of the lazy path doesn't price its pairs again: a plan of 128 passes priced 5.9 million transitions before, 153 thousand with it, the same chain. It's `CameraChain.Plan` (`CameraChain.cs`), returning a `CameraChainPlan`: the takes (`ChainTake`), the transition into each (`CameraTransition`, the first from the start), the cost by term, and the work spent. Every number is a `Chain…` value in `CameraTuning`.

**A take over several moments.** The moments are joined into one (`CameraTakes.Join`): one span from the first's start to the last's end, every strike, walk and subject. Its base poses aim at the weighted middle of every subject at every subject tick, at the nearest distance that fits them all. It's judged against all the strikes (`CameraTakes.Instants`): at its span's start and end, each strike's tick, each subject tick of a moment with none, and each strike's wind-up ticks (section 8, rule 12) within its span. A strike in a later moment of a joined take is judged like the first: tape `173347`'s 12760, the wolf hidden behind Alaron for the 40 ticks before its bite on Rheda, was in the take's moments and its tick judged, but the graded test passed the wolf on that tick, and nothing judged the wind-up.

**Where a take is left and reached.** A take may be left once its last strike's hold ends (`Ready`), and must be reached half a second before its first strike (`Due`, `ChainLead`). With no strike, a walk is due by its subject tick, less the half second. A take with an approach is due sooner where its walk's last two seconds begin sooner (`TakeWalkWindow`): the scorer judges the walker in frame then against the take's pose, which is only true once the camera is in it. That due is only a deadline the transition can meet: where the window has begun when the plan is made, or begins before the camera could arrive, the strike's due stands, and the scorer's charge for the walker out of frame is the cost. The camera leaves the plan's starting pose at once, since that pose has no move to run on. It then rides the first take's move; before the take's span begins, `Running` gives the start pose with the yaw running backward at the take's rate, the distance by at most half its change, the pitch and aim held, so it's moving and reaches the start pose as the span begins. A take is never left before it's reached: where the camera arrived after a take's `Ready`, the transition out leaves from the arrival, priced again from there once the path is found. Two approximations stand: the sides term reads bodies where they are at `Ready` and `Due`, not at the ticks the camera leaves and arrives; and `camera plan`'s replan starts from the present camera's pose, not the chain's, so the chain's pose jumps there. A lull has no deadline: the transition into a take that begins with one has all the time it needs, and is never short of time or a cut for it. A take keeps the span its candidate was made for, but in a chain it's held from when the camera arrives to when it leaves, and its move runs on at the same rates outside that span (`CameraTake.Running`; the aim stops at its end). The pose at `Ready` and at `Due` must pass the eye and pitch tests.

**The transition's cost** (`CameraChain.Transition`, a pure function of the two ends, `ChainEnd`):

- *The turn*: 1° per degree of yaw between the pose the take is left at and the pose the next is reached at.
- *The travel*: 1° per unit the aim moves (`ChainTravel`). It began at 3°. With that and 30° for a target off the middle, the chain held a struck character at the back of a wider shot sooner than go to them: at the user's note 5140 it kept Alaron 19 units from the eye and off-centre at his strike, where the present camera, in the stretch the user liked, went to him and then slid its aim 9 units to Abrecan without turning. Rule 11 asks for the eye to be led to what happens next, not for it to be somewhere in frame. At 1° and 60° the chain does there what the camera did (yaws 151°, 156° and 165° at the three strikes to the camera's 149°, 154° and 163°, the aim on each in turn).
- *Sides*: 45° where a pair of bodies both takes hold swaps order across the screen (rule 15). A body is held when it's a subject of the take and in frame in that pose. Only a pair at least a tenth of the half-width apart in both poses counts (`ChainSidesApart`), so two near poses can't fire it, and a body alone has no side. It's counted once a transition.
- *The same move*: 20° where the next take makes the same kind of move the same way (rule 14).
- *Against the moves*: 40° where the transition turns more than 2° against the way the take it arrives into turns (`ChainAgainstInto`, twice the other, since a pan that arrives and comes back is the overshoot and a slow move left the other way is only a new move beginning: over the five fights reversals on arrival 3 at 20, 2 at 40, 1 at 60, which gains a cut while watching), and 20° where it turns against the take it leaves (`ChainAgainstFrom`); with 2° or less between, 20° where the move arrived into turns against the one left. Otherwise the pan arrives and the picture comes back (note 6982), and since every base pose has a left and a right variant at about the same cost, a small cost is enough to choose the one going on the way the camera goes. A move's way is `CameraChain.Way`: a left raises the yaw.
- *The blend.* Between two takes the chain's pose (`CameraChainPlan.At`) blends them by a share that speeds up evenly, runs even and slows evenly (`CameraChain.Blend`), over the share of the time `CameraChain.Ease` gives: a half, unless that would turn the yaw past `StopTurnSpeed`, then as much as keeps it at that speed. Over the time a turn needs at the caps that is the caps' own rest-to-rest, which the mover can ride; a smoothstep asked half as much again of the acceleration, and the mover lagged it and went past where it arrived.
- *The time it needs against the time there is.* The time needed is the longest of: the yaw's rest-to-rest time at 60°/s² and 42°/s (`BeatShots.TurnTime`), the aim's flight at 20 units/s² (`CameraTuning.Flight`), and the pitch at 15°/s. The camera leaves as soon as it may (section 10's "setting off"), and the time there is runs from then to `Due` in the next. The time needed is measured once more from the pose the take left has run to as it leaves, to the next take's pose for the tick it arrives.
  - Enough time: nothing more.
  - Short by up to a second: 120° per second short. (This stands in for "delay the result" until a later slice lets the planner ask the composer for it.)
  - Short by more: it's a cut, 400°, in place of the turn, the travel and the time.

Because a wider take over both moments is another path through the same graph, "a wider shot first, then delay, then a cut" is simply the order these costs put things in.

**Sight up front, and the path judged on the chain.** Each group's kept candidates are judged with sight before the path is sought, and the group is thinned again on those costs until nothing changes, so the path is found once, backward from the last moment (`CameraChain.Planning`). The path found is then assembled and every strike judged from the pose the chain will really have then, which may be a blend between two takes (`Finish`); a path that leaves one unseen there is priced out and found again. A plan with no takes (one hurried before its groups were made) is never put in place: the driver keeps the plan it has, or the slow orbit.

**As built, on tape 190122.** Driven: the largest turn between strikes 21°, the whole yaw while watching 480°, no cut of the driver's own, the eye a median 6.6 units from the target at strikes (most 12.0). At note 5140 the aim is on each target in turn (yaws 152°, 163°, 172°, within half a unit); at 2900 and 3446 it pans left, 147° to 165° between Abrecan's two strikes. The dry chain holds 14° at most between strikes. On tape 110041 at 8364 the dry chain is 7.5 units from Alaron at his strike, aim on him; the driven camera, riding an earlier plan, is 8.9 off, aim within 0.6.

**Thinning.** A group of moments has 900 to 5,000 candidates, too many to price every pair. Each keeps for the path its cheapest 24, every one from the present pose, and the cheapest in each 15° of yaw and each pitch, both by the yaw it's reached at and by the yaw it's left at (`ChainKeepBest`, `ChainBin`, `ChainBinKeep`). Where a kept candidate rose or was refused once judged with sight, its group is thinned again, so the next in its bins takes its place. On tape 190122, 23 of 26 plans came out the same unthinned, and the other three at most 1.9° dearer.

**The far attack.** For a far arc the graph could hold two grammars: one take in depth, or a take on the source and then a take on the target. Only the first is built.

**Why this cures the corner.** The 160° pan happens today because each shot is chosen for its own moment, as near the present view as possible, with no idea what comes next. In a chain, a pose that's a little worse for this moment and well placed for the next two wins.

## 10. Driving the camera from the chain

Each tick while watching:

1. **Look at the timeline's version.** If it changed, replan (below).
2. **Find where the chain is.** Either inside a take or travelling to the next.
3. **Inside a take**: the goal is the take's pose for this tick, with its velocity, handed to the mover with that velocity (`CappedMotion.Step(goal, speeds, lands)`), so the camera rides the slow move without lagging.
4. **Setting off**: the camera leaves as soon as it may. That's `Ready`: the take's last strike's hold ending, or for the plan's starting pose the tick the plan is made. If the next take's span hasn't begun, it leaves so as to arrive as it begins, and the take it's in runs on meanwhile. It never leaves later than `Due` less the time it needs. Where even `Ready` is too late, it leaves at `Ready` and is short. From arriving it rides the next take's move, the take's pose for the tick, so it arrives into a move and not onto a stop (rules 4 and 11).
5. **Check the next strike.** Predict the mover to the next strike's tick (`CappedMotion.Predict`). If the predicted pose doesn't see the target, repair (below).
6. **Step the mover and place the eye**, as now.

**As built.** `CameraDriver` (`CameraDriver.cs`), owned by `BattleDirector` as `Driver`, under `Tuning.Planner` 1 (default 0, which leaves every tick as it was).

- *The seam.* `BattleDirector.Step` hands it the picture on every drawn tick nobody has the stick (`BattleDirector.PlayerHasStick`: the battle waits on the player, not for its end, and no turn of theirs waits to open, `composer.Pending` null), the mover started and the battle past its intro. It was `composer.Live` null, the composer's account, which is wrong at both ends of a battle: a battle's first turn is scheduled without being opened, so the driver orbited through it while the player walked (tape `2026-11-29_110041`, sessions 468 to 2166, "Oh we just rotatin'"), and the blow that ends a battle never closes, so the old camera held the aim's shot through the last strike with Brenna in front of it (session 15282, note 15391). The battle's own account was chosen over making `Live` right because `Live` also drives the old camera and the composer's turn handling, which `Planner` 0 must leave as they were. Committed, the player only watches, so the driver now takes every committed blow of theirs from the commit, and the battle's last runs on its last take through the results (the old camera's "held, the battle over" held the shot still while they landed; nothing else rests on it). Over the five fights the driver had 151, 151, 151, 222 and 322 ticks of the player's turn before, 0 now, and the last strike is driven and seen in each; the director's hold, brace and pin are dropped and none of its shot making runs. The driver steps the present camera's own `CappedMotion` under the watch's caps (`StopTurnAcceleration`, `StopTurnSpeed`, `TravelAcceleration`, `ControlPitchRate`), and `EnhancedCamera.Driven` places the shot, counts a cut and fills `Intent`, so the `FollowCamera`, `Cuts` and the hand are the present camera's. The goal is the chain's pose for the tick (`CameraChainPlan.At`) with its velocity from the pose a tick on.
- *The handover.* `EnhancedCamera` steps none of its own state while the driver has the picture, so `Driven` keeps current what the next turn's opening reads: the view's turn evened over half a second (`_recentTurn`, which the drift-reversal cut reads), and no turn open (`_turnOf`, `_stateWas` cleared), so the next turn is a fresh one, its opening judged and `TurnEnded` run. Without it a turn opened on the turn and drift from before the sequence, and a character's second turn in a row wasn't fresh.
- *Planning, a budget a tick.* A plan is a `CameraChain.Planning`, pumped `PlannerBudget` (4,500) counted units of work a tick, never wall time, so a replay reproduces the camera to the bit. A unit is a transition priced or a candidate judged; 4,500 cost about 7 to 14 ms in a Debug build. The pump stops at the first unit that reaches the budget, so a tick may pass it by part of one (at most a tenth). `CameraScorer.Judge` allocates a dictionary, a set and lists a call: that's the next exact saving. `CameraProfile` (wall time) and `Planning.Calibration` (ms per unit by phase) are for a tuning pass only; nothing the camera does reads them.
- *What's planned.* A sequence begins on the aim's pose, kept while its first plan is pumped (rule 10), made once the timeline is complete or after `PlannerWait`. Any plan from the mover, keeping no takes (a sequence's first, a repair's, a replan that dropped its takes), plans `PlannerFirstHorizon` (1) moments, a repair's at least through the strike it's for, and the rest are planned behind it. A replan behind takes held fixed plans what must be ready when the last may be left: `PlannerReplanHorizon` (1) moments, more, up to `PlannerHorizon` (4), only as their expected work fits the budget over the ticks till then (what the battle's plans have spent a moment, `PlannerMomentWork` 40,000 until one has). An extension past the horizon keeps every take there is and is begun once the ticks till the last may be left hold no more than a full horizon's expected work, or as the camera enters it. The plan there was is ridden meanwhile. A first plan rides a median 8 ticks into its sequence. A plan being made is begun again where the moments it's for change, and only then, so a timeline slow to fill delays it: tape 190122's latest rode 42 ticks in, its first moment having changed 20 and 28 ticks into the sequence as more was recorded at the same place. The camera holds the aim's pose through that and moves once, where riding the first plan made would have swapped its goal twice (rule 9). A version rise with the same moments isn't a replan. A plan still being made on the tick it's needed (a replan behind kept takes on the tick the last may be left, its `Ready` or its arrival if later; a repair with its strike within `ChainLead`) is hurried: it judges no more candidates and finds its path among those it has, given up to `PlannerHurryMost` (25,000) in that tick, Finish's work counted to it, and no tick ever spends more (the test asserts it over the five fights; `camera plan` prints the most a tick). One not done at that goes on at it a tick, the camera riding its kept take on. Over the five fights one plan is hurried, a tick late, and the most work a tick is 4,798; on each tape one, 11 and 5 ticks late, the most a tick 24,878 and 24,709. Before the plan was sized to the time, a replan for four moments took 122 ticks on tape 190122 and, finished unbudgeted, spent 276 thousand in a tick (465 thousand on tape 110041). A strike past a plan's horizon isn't repaired; the plan's extension plans it. A replan keeps the takes shown and travelled to unless a moment of theirs has joined one after, or a strike in them would go unseen (rule 9's exception).
- *The log.* `CameraLog.WriteDriver` writes a `driver` object under the battle's whenever Planner is on: whether it has the picture, the take and its move, moments and cost by term (each name once, summed), the goal and the pose shown, a plan being made and its work, and every plan, replan, repair and cut since the last line written (`Events`, the last `EventsKept`, 512).

**Replanning** happens when a sequence begins, when the timeline's version changes (in practice: the player pressed A to skip, or one of the rare catch-ups of section 5), and when a repair asks. The take being shown, and the take being travelled to, stay as they are unless a strike in them would go unseen. That's rule 9. Everything after them is planned afresh from where they end.

**Repair**, in order, when a strike would go unseen:

1. Re-fit the take's distance and aim at the same yaw and pitch.
2. Choose again for that take alone, from the present pose, with the transition priced as in section 9.
3. Cut to the best candidate. Count it. A cut while watching is a failure to be looked into, not a mechanism.

As built (`Check`), a copy of the mover (`CappedMotion.Copy`) is stepped along the chain through each strike within `PlannerLook` ticks; the pose predicted is the pose shown on the strike's tick, exactly (the test holds it wherever no plan or cut came between), and is kept while the plan and the cut count are the same. Step 1 isn't built, and nothing yet needs it: over the five scripted fights the check fires 2, 0, 0, 1 and 2 times and on tape 190122 three times, and every one is settled by planning again, with no cut. Step 2 plans again from the mover, once a strike. If a repair is still being made with its strike within `ChainLead`, it's hurried (`Planning.Hurry`) within `PlannerHurryMost`, as above; a hurried plan that finds no path leaves the plan as it was. Step 3, if the strike is still unseen, cuts to the take holding it as it runs then if that sees it, else to the cheapest candidate of the last plan judged with sight in cost order (`PlannerCutTries`), else, where no take of the plan holds the strike, to that candidate as the plan's only take; what follows is planned from the cut.

**The opening cut.** A sequence may open on the chain's own cut into its first take, and that stands: rule 3 outranks rule 7, and a strike caught in a hurried pan is what the user called a regression. Over the five fights there are 11 such cuts and no other cut while watching (the present camera, Planner 0, cuts 1, 8, 0, 2 and 6 times while watching there). Each is a strike some 30 ticks after the plan whose target is hidden from the pose at commit, 59° to 104° from a pose that sees it, which the mover can't turn in time. The case on record, the bandits at drawn 2089: the sequence began at 2071 on the aim's shot, settled (yaw -75°, pitch 18°, distance 8.8), behind Alaron on his line to the Human Bandit 1.3 units beyond him; Alaron strikes at 2119, and from that pose Alaron himself hides the bandit. The take that sees it is 80° round, and about 25° is all the caps allow by then. The aim's shot behind the attacker is the cause, so slice 8's menu shot, chosen by the scorer, is what removes it; delaying the result (slice 10) is the other answer.

**Beginning a sequence.** The player commits an action. The timeline is complete a median of 7 ticks later, and the player's own result is at least 40 ticks off when it's first known (section 5). The camera keeps the aim's pose until the timeline says it's complete, or for 12 ticks, whichever comes first, and then makes the first plan from that pose. A plan made before the timeline was complete is made again when it is. Rule 10 says this moment may hold or move as the next shot needs, which is exactly what a transition out of the aim's pose is.

**Ending a sequence.** The player's next turn opens. The picture cuts to the turn's opening shot (section 11) unless the camera is already within 8 units and 30° of it, as now. Or the battle is over, and the last take runs on. As built, the present camera's own opening rule decides (its `EnterCut…` values and the drift reversal, not the 8 units and 30°): over the five fights 85 of 109 turns open on a cut from the driven camera, against 55 from the present camera, and 25 of those turn 60° or more, against 9. The driven camera ends its watching farther from the opening shot; that's slice 6's to answer, with the opening shot.

**The common sequence is one moment.** In more than half of sequences no enemy acts (section 5): the player's own action, its hold, the next turn. The plan for those is one take chosen for the action from the aim's pose. It must be good on its own, with no chain to help it.

**A take that runs long.** If a take is still held when its move reaches its end (a lull longer than expected), the move continues the same way if the next few degrees still pass the scorer. Otherwise it eases into the opposite move. It never stops. As built (`CameraDriver.RunOn`): as the move ends and every `PlannerRunOnLook` (60) ticks after, the pose that far on is judged cheaply; refused (the eye off the field, under the ground or nearer than `TakeNearest`, the pitch past its most; a subject out of frame only costs, with no strike to refuse it), the take is replaced by the opposite move from the pose now, over the take's length, which the mover's caps ease into. Over the five fights 22 takes run long and none is turned back. The turn back has only run forced: with `TakeNearest` 8 two push-ins in the bandits split fight turn into pull-outs, and the test's measures hold through them.

**What this replaces while watching**: stops, the walkers' stop, the hold, the brace, the pin, the director's own shots, the draw-backs, the quiet, the hold-off, `Lower`, the drift and its blocked pushes, the rise, the beat cut, and B's plans, rail and volley.

## 11. The follow camera

For a party member's turn before an action is chosen.

**It is trek's camera.** The user's follow point on a leash is the reach they designed for trek on Nov 21 (`EnhancedTrekCamera.Reach`): a point along where the character is going, further out the longer they hold their course, coming home as they stop. Trek's camera is the one the user calls done. Its other parts are also what's wanted here: a turn rate that's a curve of the stick's angle with a dead zone, a spring arm that keeps the eye this side of walls, and a slow coming to rest.

`EnhancedTrekCamera.Step` needs a `FollowCamera` to write, the arena's `CollisionWorld`, the character's place and heading, the camera stick, and whether the stick is moving them. Nothing ties it to the zone engine. Its trek-only parts are the leans wired in by `TrekLoop.WireEnhancedCamera`, which are simply absent in a battle, and `Arrive`, which a battle uses to start from a given shot.

**The nudge is a lean.** Trek's camera already nudges toward a hunter chasing the player (`NudgeLean`, an `ITrekCameraLean`): a small lean of the yaw's goal, weighted by how near the thing is and how far ahead of the character's travel, bounded, eased, and nothing at all when the thing is already inside the middle of the frame. That is the user's "nudge, not a magnet" and "while the camera is already moving", already built. The battle adds two leans of its own:

- **The pack.** One target for the whole pack (below), in the hunter's place.
- **Walkers.** Each enemy drawn walking, and for 2.5 seconds after it stops, at 1.25 times the pack's share. This is the user's answer on walkers: seen enough to know where they stopped, never chased.

**A pack as one target.** Take the enemy nearest the character's heading inside a wide cone (start at 45° either side; today's is 20°). Its pack is every enemy within 8 units of it. The target is the pack's middle, pulled toward the character by a spring, never outside the pack's radius. It needs no stickiness rules: it's a continuous function of where bodies stand, and the lean's own easing smooths a change of nearest enemy.

**Battle's numbers.** Trek's tuning is sized for trek. The battle wants a lower, nearer camera (today's follow shot is 6 to 14 units back and at most 18° up). Give the battle its own `TrekCameraTuning` values and adjust from play.

**The opening shot.** When a turn opens, the picture cuts. The shot it cuts to is chosen by the scorer from candidates round the character, because a cut costs nothing here and this is the one moment to be aggressive:

- must hold the character;
- then each enemy by nearness: weight 1 for the nearest, falling to nothing at 30 units;
- a reserve counts like any enemy, by its nearness alone (the user's answer: ignored until it's the nearest threat);
- low, from behind the character more than in front, so pushing the stick forward walks into the picture;
- near the view the player last had, as a small cost per degree of yaw (start at 0.3° per degree, with the vantage's 45° for changing sides). The cut is free of the mover, but not of the player: on tape `190122` a 64° cut from one party member's turn straight into the next drew "the camera is just over here now" (note 2350), and a 34° one into a turn read as a swing (883). Seeing the nearest threats still outweighs it.

Trek's camera then starts from that pose (`Arrive`) and takes over.

**As built** (slice 6, under `Planner` 1; `CameraOpening.cs`, chosen once a turn by `CameraDriver.Opening`, handed to the present camera as `EnhancedCamera.Opener`):

- *It is the present camera's own opening shot, replaced at its source.* From the turn opening until the character first moves or turns (B's `_opening`), `TurnShot`'s found shot is the opener's pose, so the cut and the shot held while standing are both it. Cutting to the pose and leaving B its own found shot made B glide to that shot with nobody moving, a median 13° in the second after an opening and 30° or more at 55 of 223 openings: note 883's swing. Substituting at the source isn't a flag that lets two mechanisms cooperate; it's the output of the mechanism being replaced.
- *A follow pose.* It's aimed at the character, at the follow shot's own pitches (`PlannerOpenPitches` 10, 14, 18) and distances (`PlannerOpenDistances` 6, 9, 14), at `PlannerOpenYaws` (24) yaws and the yaw of the view last had. The character sits in the middle by construction, and enemies are held by where it looks and how far back it stands. Any other aim would be re-aimed the moment the follow camera took over, and a control shot that strains to frame an enemy is note 7065.
- *Judged by the one scorer.* The character is the only target (a beat with no source), so a pose must see them. Each enemy within `PlannerOpenFall` (30) is a subject weighed by its distance alone: 1 within `PlannerOpenNear` (8), falling in a line to nothing at 30. It had been (30 − d)/(30 − d_nearest), so the nearest always weighed 1 however far off, and a wolf 26.6 units away turned the view 71° at tape `190122`'s 2087 (note 2350); weighed by distance, 2087 opens with no cut. A far enemy, even the nearest, isn't a threat to turn the player's view for. Pitch and distance are costed as everywhere else. The opening adds three terms: `front` (`PlannerOpenFront` 30 × (1 − cos)/2 of the look against the character's heading), `turned` (`PlannerOpenTurn` 0.6° per degree of yaw from the view last had), and `side` (`PlannerOpenSide` 45 for looking from the other side of the line from the character to the nearest enemy).
- *Keep, don't jump-cut.* Where the pose shown, both as drawn on the opening's tick and where its mover comes to rest, is within `PlannerOpenKeepAim` (8 units) and `PlannerOpenKeepTurn` (30°) of the chosen pose, sees the character with their centre inside `TakeMiddle` (0.45) of the middle, about where a follow shot holds them (merely inside the frame kept 2391 with Abrecan 0.99 off the middle), and frames the nearest enemy, the turn opens on the pose shown with no cut, and B holds that pose. Otherwise it cuts to the chosen pose. The opener alone decides that cut; B's `EnterCut…` and drift-reversal rules don't run for that opening, and nor does the director's reframe (`EnhancedCamera.Reframe`): reframing the chosen pose moved rats' Alaron at 7885 from 90° and 14° to 96° and 10°, behind a rat, and framed a farther rat in the nearest's place at 7583. A cut of a few degrees reads as a glitch.
- *Every turn.* A battle's first turn after the intro, and one party member's turn straight into another's, open the same way.
- *Cost.* About 225 poses judged cheaply, then with sight until the cheap cost passes the best. Over the five fights the work has a median of 5,800 and a most of 9,700 in the driver's units (up to 294 sight tests). Wall time in Debug has a median of 2 to 4 ms and a most of 6 ms, apart from a first call of 22 ms.
  Judging the rest alone, with the sight test's frame (which passes a body whose sphere touches the frame), kept bandits' 2964, drawn short of its rest with Sholeh 1.70 off the middle.
- *The plan knows the cut out of it.* A sequence begins from the opening pose, and a glide out of it lags the chain's blend under the mover's caps. So a plan begun from the mover judges its strikes, as it's finished, from where the mover following it will be (`CameraDriver.Predict`, the same prediction `Check` uses), not from `plan.At`: a strike the blend saw and the mover wouldn't is priced out then, and the sequence opens on the chain's own cut. Before, bandits split had three repairs (a Human Bandit hidden by a body at 2974 and 7485, and at 15047 before the keep's fix), each hurried within the lead and over the work budget, ending in a cut 30 ticks before the strike.
- *Over the five fights, at the distance weight, the middle keep and no reframe* (235 openings): cut openings turning 60° to 90° are 1, 1, 0, 4 and 0 and 90° or more 0, 0, 0, 1 and 6 (wolves, bandits, rats, wolves split, bandits split); the character unseen at none; the nearest within 15 unframed at 1 (bandits split's Brenna at 6535: the pose chosen pays 45 and 39 for the bandits unseen and 30 for her face, cheaper than any pose framing them, so it's the weights as they stand), within 30 at 4; a farther enemy framed in the nearest's place at none; the view turned 10° or more a second on with the character standing at 2. Not split by after-watching and straight here. The numbers below are from before.
- *Before* (235 openings, 126 of them straight from another's turn and 109 after watching), against Planner 0: cut openings turning 60° or more are 16 (25), 8 after watching (9) and 8 from another's turn (16); the character is unseen at none (38); the nearest enemy within 30 is unframed at 2 (9); a farther enemy is framed in its place at none (6). With the character standing, the view turns 10° or more in the second after at 3 openings (41). `PlannerOpenTurn` 0.3 gave 19 at 60° or more (10 after watching) with the nearest unframed at 3; 1.2, measured before the fixes, gave 9, but the nearest unframed at 9 and the character unseen at 5. In the first second after the character first moves the view turns 30° or more at 11, with the most 180° in bandits split: that's slice 7's.
- *The check is on the nearest within 30 units that a follow pose sees.* Rats' Rheda at 12004 and 13516 have none: the nearest rat, 27 units off, is behind a rise in the ground from every follow pose (hidden by terrain from 6 and 14 units back at 14°, out of frame elsewhere), and is seen only from 24 units back at 30° up. An enemy that far behind a rise isn't a near threat, and the opening doesn't leave the follow shot's range or go high for it (rule 8), so these stand.
- *Note 2350, by term.* Tape `190122`'s 2087 (Rheda straight from Alaron's turn): the chosen pose, 68° from the view last had, costs 102 (the farther wolves out of sight 43, `front` 19, `turned` 41) and frames the nearest wolf, 26.6 units off. The cheapest within 30° of the last view's yaw is that yaw itself, costing 133: every wolf out of frame (the nearest 60, the next 43), and `front` 30, as the last view looked at Rheda's face. So it's the nearest enemy out of frame that buys the turn, with `front` adding 11; `side` and sight of the character play no part. Note 883 (703, Alaron) is the same: within 30° only the wolf 7.5 units off is framed and the three at 12 to 19 units out cost 111, against the chosen 45° pose's `turned` 27 with all four framed.
- *A weight for the straight kind was tried* (`PlannerOpenTurnStraight`, `PlannerOpenFrontStraight`, the after-watching weight left at 0.6). At 1.2 the five fights' 126 straight openings cut 60° or more at 7 (8 at 0.6) with the nearest unframed at 1 as before, but 2087 opens at 0° on no enemy at all and 2391 is kept with Abrecan 0.99 off the middle; at 2.0, 1 cut that large but the nearest unframed at 7. Not charging `front` on the straight kind changed little (1.2: 6 and 2). Nothing brings 2087 under 30° without losing the nearest enemy, so both are left at the after-watching values: the design's "seeing the nearest threats still outweighs it", put to the user as it stands.
- *Cuts while watching*, all the chain's own cut into a sequence's first take, are 1, 3, 0, 1 and 2 (wolves, bandits, rats, wolves split, bandits split), with no tick over the work budget. The wolves' went from 2 to 1 with the opening shot: the one left (2549) is a wolf hidden by a body from the opening pose the sequence begins from.
- *On tape `190122`* (`camera plan --chain`, which gives a line an opening): 26 openings, 3 straight from another's turn. Under Planner 1, 18 are cut, 2 at 60° or more (Planner 0: 11 cut, 6 at 60° or more), the character seen at all (9 unseen) and the nearest enemy framed at all (5 not). Note 883's opening (session 703, Alaron) cuts 45° (34° under Planner 0) to a shot framing all four enemies with Alaron in the middle; note 2350's (2087, Rheda from Alaron's turn) cuts 71° (64°), framing three, as the nearest threats outweigh the turn; and Abrecan's at 2391 is 0° (42°). In the replay the character moves within a second at all three, so the standing swing isn't measured there; with the character standing (8 openings), the view turns 10° or more at 1 (4), median 0° (15°).

**The follow camera as built** (slice 7, in progress; `BattleFollow.cs`, owned by `BattleDirector` as `Follow`, under `Planner` 1):

- *Trek's camera, whole.* `EnhancedTrekCamera` is stepped as it is, on the drawn camera's `FollowCamera` (which `Battle.StickLook` reads, so the stick is unchanged) and the arena's `CollisionWorld`, with the character's drawn centre and heading, no orbit (the hand is still B's) and `walking` from the battle's stick (`Battle.StickCentred`). Three additions to it, each nothing in trek: `TakeUp` (adopt the camera as found with no cut, and keep its length and pitch as the place, `PlaceFixed`, so taking up the opening shot moves nothing), `ReachPivot` (the pivot set that share of the way to the reach's point: trek's reach only pans the look, and along a straight course behind the character that's no lead at all; the aim trailed them, 0.35 units behind on average, which is "where he's just left"), and `YawGoal` (a readout).
- *The seam.* It has the picture when the player has the stick, the drawn state is `Turn`, the present camera has opened this character's turn (`EnhancedCamera.TurnOf`) and the opening is over (`!Opening`: the character has moved or turned), and there's no hand (`!Released`). So the opening shot and the standing hold before the first move stay B's; aiming and the hand are B's; committing is the driver's. Every tick it has the picture it puts B's `CappedMotion` on the pose shown with its speeds (`CappedMotion.Take`), so B's aim, the hand and the driver go on from there with no jump. Backing out of an aim, it adopts the camera as found (trek's own adopt).
- *Standing is still.* Trek's settle round behind the character's facing is off (`StandFrom` 360); the yaw comes to rest on where the travel last put the goal.
- *The leans* are `BattleLean`s: trek's `NudgeLean.Toward`, for the pack's target (section 11's: the nearest enemy to the travel within `FollowPackCone` 45°, its pack within `FollowPackRadius` 8, the middle pulled `FollowPackPull` 0.5 toward the character within the pack's radius) at `FollowPackShare` 0.3, and for each enemy that has moved within `FollowWalkerHold` 2.5 s at 1.25 times that, bounded together by `FollowNudgeBound` 8°. Leans only act while the character travels (trek's rule).
- *Numbers* (`CameraTuning.Follow…`, turned into trek's by `FollowTrek()`): turn at most 34°/s (under `WalkTurnMost` 38), reach pan 12°, pivot time 0.2 s, pivot lead 0.4, pivot height 0 (the opening aims at the centre). 0.5 and 0.8 put the character out of frame on 62 and 706 ticks.
- *The way eased* (`FollowWayEase` 0.5 s, trek's `WayEase` 0.22): the direction of travel the yaw's goal follows is eased over half a second, as a body sliding along another while the stick turned swung the goal 50° and back with the facing steady, and the view 19° and 11°.
- *The pan only while walking* (`ReachPanWalking`, false in trek): the look pans toward the reach only while the stick walks the character. With the pivot already leading to the reach, the pan caught up once the boom slowed and turned the view on 11° past Rheda's stop and 7° back (tape `110041`, 4501, note 4641's "herky-jerky"): the turn after that stop went from 23.6° of travel with a reversal to 5.0° with none.
- *The stick.* The follow test checks the way gone against the stick's screen direction: 95% of held ticks within 2.4° (the old camera 1.7°), at headings in all eight octants; the most, 83°, is the same under both (a body sliding along another).
- *The log.* Under Planner 1 the camera log's `battle.follow` block has `active`, `walking`, `yaw`, `yawGoal` (trek's frame, not `cam.yaw`'s), `leanPack`, `leanWalkers`, `packAt`, `reach` and `pan`; F3's intent line says whom it follows and what leans it.
- *On the tapes* (session ticks, `--same-path`; old camera in brackets; turn after the stop is the net, rest when the yaw is still for half a second; off the middle is degrees from the view's centre). The follow camera has the picture from the first move; before it, B's opening holds (for 31 to 37 ticks in three of the five).
- *Over the five scripted fights as well* (242 stretches, 32,057 ticks; old in brackets): cuts 0 (0); yaw rate at most 34°/s (48); reversals 1 (0), bandits split scripted at 181, −171° to −189° and back to −178°, the same with or without the walking-only pan, unexplained; the yaw moving with the stick at rest and nobody moving on 2,743 ticks of 5,649 (2,102), its goal on 34 (1,192); out of frame 0 (2); aim ahead +0.02 (+0.79).
  - `190122` 1728–1990, Alaron (note 2036): yaw turns 4.0° after the stop, at rest in 30 ticks (0.6°, 23); most 34°/s (26), 1 reversal (5); off the middle median 2.3°, most 3.5° (7.3°, 11.9°). The yaw no longer goes on toward the far wolves; the pack lean is at most 2.4°.
  - 6708–7100, Rheda (note 7065): 0.1° after, 3 ticks (0.0°, 1); 9°/s (3), 2 reversals (1); 0.4°, 3.1° (3.9°, 13.7°). No turn toward the wolf on the left.
  - 12516–12830, Abrecan (note 12909): 1.9° after, 24 ticks (18.1°, 45); 22°/s (38), 1 reversal (2); 0.8°, 7.3° (3.7°, 9.4°). No draw-out before he moves.
  - `110041` 3240–4128, Alaron (note 4128): 0.6° after, 6 ticks (0.0°, 1); 34°/s (29), 4 reversals (4), each with the stick's own reversal and the leans under 2.3°; 0.0°, 4.3° (13.7°, 18.9°).
  - 4339–4641, Rheda (note 4641): 5.0° after, 32 ticks (−1.1°, 52); 34°/s (5), 0 reversals (1); 2.8°, 13.4° (9.7°, 10.9°).
  - The aim's lead on a steady course (the way within 5° for half a second): 0.14 and 0.07 units for the two Rhedas, 0.24 for Abrecan (old camera 1.70, 1.66, 1.38, aiming over the shoulder); the Alarons hold no steady course. The earlier spot ticks 0.4 to 0.6 ahead were in turns, the aim off to the side of the way. On a steady course the reach is short, so 0.4 of it leads little.

| Stretch | After the stop (old / new) | Yaw rate most | Reversals | Off the middle, median and most | Lead, steady |
| --- | --- | --- | --- | --- | --- |
| `190122` 1728–1990 Alaron | 0.6° in 23 / 4.0° in 30 | 26 / 34°/s | 5 / 1 | 7.3°, 11.9° / 2.3°, 3.5° | none steady |
| 6708–7100 Rheda | 0.0° in 1 / 0.1° in 3 | 3 / 9 | 1 / 2 | 3.9°, 13.7° / 0.4°, 3.1° | 1.70 / 0.14 |
| 12516–12830 Abrecan | 18.1° in 45 / 1.9° in 24 | 38 / 22 | 2 / 1 | 3.7°, 9.4° / 0.8°, 7.3° | 1.38 / 0.24 |
| `110041` 3240–4128 Alaron | 0.0° in 1 / 0.6° in 6 | 29 / 34 | 4 / 4 | 13.7°, 18.9° / 0.0°, 4.3° | none steady |
| 4339–4641 Rheda | −1.1° in 52 / 5.0° in 32 | 5 / 34 | 1 / 0 | 9.7°, 10.9° / 2.8°, 13.4° | 1.66 / 0.07 |

  Where the new camera is worse: a faster yaw on four of the five (it turns with the stick, up to its 34°/s), Alaron's 4.0° after his stop (the yaw coming onto its goal), one more reversal for Rheda at 6708, and Rheda's most off the middle at 4339; and it leads the aim far less than the old shot over the shoulder.
- *The lean holds as they stand* (`LeanHolds`, false in trek): the leans' sum the travel last had stays in the yaw's goal. Dropped at once as the eased way died away, it stepped the goal by up to 2° 2 to 19 ticks after the stop (bandits scripted 1916). The follow test counts still ticks from half a second after the character last moved (the way's ease) and asserts the goal moves on none; the other still-tick moves were that ease, the stick held against a body.
- *The opening cuts rose with the follow camera.* Cuts while watching in the five scripted fights (wolves, bandits, rats, wolves split, bandits split) went from 1, 5, 0, 1, 2 to 2, 7, 2, 1, 5, every one the chain's own cut into a sequence's first take, the struck body hidden by a body from the pose at commit: the follow camera stands behind the character on the way to a melee blow, on the line to the target. Slice 8's menu shot, framing attacker and target both, is their cure; its measure is back to 1, 5, 0, 1, 2 or under. Reversals while watching went 2, 2, 1, 0, 1 to 1, 3, 1, 1, 3 the same way.
- *The way the yaw's goal follows leans to the facing as the character gets nowhere* (`FollowWayFull`, 4 units a second, trek's `WayFacingFull` 0): below that speed the eased way's direction blends, by a smoothstep of the speed against it, toward where the body faces, which is where the stick points, so a body blocked or sliding along another no longer swings the goal (bandits split scripted 181, the stick held and the facing steady, slowed from 4.6 to 0.7 against a body, had its eased way swing the goal 80°). An unobstructed walk at full speed is as before. `FollowWayEase` stays 0.5 s: at trek's 0.22 two reversals came back (wolves split scripted 181 among them). *One follow reversal stands*, named in the test: bandits circling 2979, slowed against a body as the stick turns through a U-turn toward the lens, where the facing takes the goal past the half turn and trek's 200° rule hands the boom the short way back (12°): trek's own U-turn, which rats circling 4205 showed before.
- *Backing out of an aim*: on the tapes the follow camera took the picture back after an aim twice, turning 0.1° and 0.0° in the second after.
- *Measured* (`TheFollowCameraKeepsTheWalkedTurnsGuarantees`, three circling and three pausing fights, 48 free stretches, 15,683 ticks; the old camera on the same stretches in brackets): cuts 0 (0); yaw rate at most 34°/s (38); the yaw's goal changing with the stick at rest and nobody moving on 1 tick of 2,544 (899); moving a second after a stop 0 (0); character out of frame 0 (2), at most 0.78 off the middle (1.02); eye below ground 0 (0); aim ahead of the character along a steady course +0.16 units (+0.68, the old shot aiming over the shoulder at the pack). One reversal (19° and 11° back at 2350 in the circling wolves and bandits, the same stretch), which the old camera doesn't make: not yet explained.

**Section 17's question, answered**: yes, trek's camera can be stepped in a battle as it is, but for the follow point: its reach is a pan of the look, not a point the camera follows, so `ReachPivot` was added.

**What this replaces**: `TurnShot`, `TurnShotFound`, the target cone and its stickiness, framings and swings, `Height` and its side steps, the standing freeze, `Shoulder`, the director's draw-backs in control. About 45 tuning values.

## 12. Targeting as a menu

The user isn't worried about this one, so it's late in the plan. The design is theirs (section 3).

When a targeting state opens:

1. List every body the cursor could go to.
2. For each, choose one pose with the scorer. Must: attacker and target both seen. Wanted: the view 45° to 90° round from straight behind the attacker, best at 67°; the same side for every target in the list, so moving the cursor doesn't flip sides; low; no farther than 14 units; and for the body the cursor starts on, a move of 30° to 50° from the present view.
3. Those poses are fixed until the menu closes.

Moving the cursor moves the camera to that body's pose, at a rate above the usual limits (today's pan peaks at 250°/s; start near half that). Backing out returns to the follow camera's pose. Attacking begins a sequence from the pose shown.

Ranged attacks, throws and spells get the same treatment, with the spell's affected bodies as the targets. The present 55° reticle shot sits badly with rule 8, but the user hasn't asked for it to change. Ask before changing it.

**As built, for a blow** (slice 8, under `Planner` 1; `BattleAim.cs`, owned by `BattleDirector` as `Aim`):

- *The seam.* It has the picture when the player has the stick (`PlayerHasStick`), the drawn state is one it takes (`AimCursor`: an attack's, a throw's or a spell's, below), and the current party member isn't the AI's; and after backing out, in `Turn`, while it pans back. It's the first of the planner's three in `BattleDirector.Step`, before the follow camera and the driver, and needs nothing set on B: it keeps B's `CappedMotion` on the pose shown with its speeds (`CappedMotion.Take`, as the follow camera does) and places it with `EnhancedCamera.Aimed`, which fills the intent, takes the camera from the hand (`Released` false) and steps none of B's state, so the turn B opened goes on as it was. Committing (state `Facing`, no turn waiting) is the driver's, which begins from the mover. B under `Planner` 1 now has the opening shot and the standing hold before the first move, the hand, the menus, and the area reticle.
- *The menu.* As the state opens, the targets are set A's order and its cursor (`TargetsA`), with the cursor's body. For each, `CameraAim.Choose` judges poses aimed at the middle of attacker and target, at rounds from behind the attacker of 25° to 115° either side in steps of `PlannerAimStep` (5), pitches `PlannerAimPitches` (8, 12, 16, 20) and distances `PlannerAimDistances` (6, 8, 10, 12) that hold both, never past `PlannerAimFarthest` (14), cheaply and then with sight cheapest first as the opening does. The target is the strike's (a beat with the attacker as its source), so a pose must see it; the attacker must be seen too, by the same sight test. The scorer's own angle term is left out; the aim's are `round` (`PlannerAimRound` 0.5° a degree from `PlannerAimRoundBest` 67° inside 45° to 90°, `PlannerAimOutside` 4 a degree outside) and, for the body the cursor starts on, `entry` (`PlannerAimEntry` 1.5 a degree of the move from the view had outside 30° to 50°). Each target gets its best pose on each side; the menu's side is the one cheaper over every target, a target with none there paying the other side's and `PlannerOpenSide`. The poses are kept till the menu closes.
- *Moving.* The cursor moving pans from the pose shown to its body's pose: smootherstep, setting off at the speed it has, over `PlannerAimPanTicks` (12) and `PlannerAimPanPerUnit` (2) a unit of aim, or enough ticks that the yaw and pitch peak at `PlannerAimPanTurn` (125°/s). A pan ends at rest, the mover handed no speed. Backed out, it pans back the same way to the pose the menu opened on, then gives the picture up (to the follow camera, or to B where the opening still holds); the stick walking first gives it up at once, so no fast turn comes while the player walks.
- *Distances.* As multiples of the nearest that holds the pair, a pair a unit or two apart was framed from 3 to 4 units, the attacker filling the screen; 6 and on is the follow shot's range.
- *Over the five scripted fights* (`TheAimShowsEveryBlowFromTheSide`; 65 menus, 73 poses, 8 menus of two or more targets): attacker and target seen from every pose; every pose 45° to 90° round and on the menu's side; none past 14 units, at 6.0 median, pitch median 12° and most 20°; the entry's move inside 30° to 50° at 44 of 65 (median 42°; the rest a view already far round, up to 118°, or the band's pose the other side of the attacker). The bot never moves the cursor, so each menu is played again on an aim of its own from the view it opened on, the cursor to each target and back and then backed out: no cut, the fastest turn 125°/s, each target's pose the same when the cursor comes back, and backing out ending on the view it opened from.
- *A commit doesn't break off the pan.* The camera was already going to the pose that sees attacker and target, and the player asked for nothing else by committing: breaking the move off to start another from wherever it had got to is against rule 9 (a move is made once), and rule 10 lets the commit hold or move. So the director offers the driver the pan's rest (`BattleAim.Lead`, `CameraDriver.Offer`); the sequence begun that tick rides it (`Riding`, the mover put on the pan's pose at the pan's own speed, at its own rate rather than the watch's caps) to its end, and its first plan starts from the pose chosen, on the tick the pan ends (`ChainStart` at that tick, with the pan's way as an orbit's move, so turning back against it is priced as against a take's). Repairs and predictions ride it too. A commit with the pan done starts from the pose shown, as before. Where the pan ends after the first strike is due, the chain's usual costs decide, cutting if they must: over the five fights the sequences begun on a pan are 8, 21, 8 and 19 in wolves, bandits, wolves split and bandits split (rats' weren't printed), the pan ending after the first strike at 1, 4, 1 and 2, and none of the cuts below is one of them.
- *The chain's opening cuts while watching*, five fights, the scripted bot committing a tick into every aim: 2, 7, 2, 1, 5 before the aim, 2, 5, 0, 1, 3 with the pan broken off at the commit, **1, 2, 0, 0, 0** riding it (wolves 2571 and bandits 6202, a body hiding the struck from the chosen pose; bandits 4852, an enemy's blow on Alaron). Reversals 0, 3, 0, 2, 3: in the bandits, the pan's turn and the chain's small turn back after it comes to rest (2769, 4266). Bandits split's two extensions hurried late (5489 to 5492) pass a tenth over the budget, within `PlannerHurryMost`.
- *Tape `190122`'s three commits before the pose was reached*: 5219 (Abrecan, 24 ticks in) was already at 45° round as committed; 8450 (20 ticks in) rides from 84° to its 90° pose in 6 ticks; 9953 (22 ticks in) rides from 87° to its 65° pose over about 24 ticks. None opens on a cut.
- *On tape `190122`* (`--same-path`; the old camera in brackets), the 20 blows' aims: the turn into the aim 18° to 59°, 30° median (0° to 45°, 10° median, 14 of them 10° or less); the round from behind the attacker as committed 39° to 99°, 17 of 20 inside 45° to 90° (6° to 99°, 9 inside); the sequence after opening on a cut at none (2, 12222 and 12986). The player committed 20 to 81 ticks into the aim, 30 median, while an entry's pan of 40° takes about 36: a few commits came before the pose was reached (5219, 8450, 9953, committed at 24, 20 and 22 ticks). Tape `110041`'s replay holds through 5838 only, and no blow is aimed before then; note 11656 (11472 to 11658) is past it.

**As built, for the other aims at bodies** (slice 8, under `Planner` 1):

- *The states taken* (`BattleDirector.AimCursor`): `TargetAttack` whatever the weapon (a blow, a ranged attack, a potion or a healing skill on an ally), the cursor the camera's owner; `TargetThrown` (a bow drawn, a thrown weapon, a flask), the body its free cursor sits on (set A's selection, within a unit), else the one it last sat on, so the pose holds while the cursor is between bodies; `TargetSpell`, one body or several, the cursor the camera's owner. *Left to the present camera*: `PlaceArea` (an area placed, the stick steering its centre, the reticle shot from above), as the plan asks. **`TargetThrown` is built and off** (`PlannerAimThrown` 0): its cursor is free on the ground under the stick, which is camera-relative, so a camera that pans as the cursor crosses bodies turns the stick's meaning under the player's hand, and no fight or tape has a throw to try it on. The old camera aims it meanwhile, as it does the area reticle, till the user is asked.
- *A spell's affected.* A spell's pose sees the caster, the cursor's body and the bodies chosen in set B as the menu opens (`CameraAim.Choose`'s `alsoAffected`); the round is from behind the caster toward the middle of the others, the aim the middle of them all. The cursor on the caster has a pose for the others chosen, and none where they're none (the caster alone: the pose shown holds). The poses aren't chosen again as the player adds to or takes from the selection: the menu's poses stay fixed (rule 5).
- *The far pair* (`CameraAim.Band`): one rule by distance apart across the ground, as the scorer's angle by reach goes (section 8), between `MomentClose` (4.5) and `MomentFar` (11.5): at 4.5 or less the blow's band (45° to 90°, best 67°); at 11.5 or more `PlannerAimFarLeast` 10° to `PlannerAimFarMost` 35°, best `PlannerAimFarBest` 20°, the one aiming nearer the lens and the target beyond; each end in proportion between. Not 0°: straight down the line the one aiming hides the target, as note 4032 found. The rounds made start 20° short of the band's least (from 25° still for a close pair). The aim leans from the pair's middle toward the one aiming by `PlannerAimFarLean` (0.5) times the same share, as the one aiming is nearer the lens: over the scripted fights' pairs below it brought the poses past 14 units from 70 to 31 of 77 at 11.5 or more apart.
- *Over the five scripted fights* the bots only strike, so no ranged, throw or spell menu opens. At each blow's menu, the one aiming was aimed at every other body on the field alone (`TheAimShowsEveryBlowFromTheSide`'s pairs), friend and foe: every pair has a pose seeing both. By distance apart: under 4.5, 173, round median 65°, 6.0 back; 4.5 to 8, 93, 57°, 10.0 back; 8 to 11.5, 49, 26°, 10.0 back; 11.5 and on, 77, 25°, 12.6 back, 31 past 14 units (the nearest that holds both, none in the list fitting; pairs up to 46 apart). Outside the band for their distance where sight allows none inside: 7, 5 and 15.
- *Tape `190122`* holds one aim of the kinds: note 4032's, Rheda's spell on herself and Brenna (3810, 110 ticks, the cursor on Rheda throughout, both chosen from the start), 5.8 apart. The present camera's eye stood straight behind Rheda (0° round), 10.4 back at 12°, 7.5 from Rheda and 13.2 from Brenna, both hidden by the arena, the turn into it 141° and the sequence after opening on a cut. The aim's: -78° round, 8° pitch, 12.0 back, 11.8 from Rheda and 12.9 from Brenna, both seen, the turn into it 57°, no cut after.
- *Measured* with `camera plan`'s aims (a line for each menu a party member opens: its kind, the turn into it, at its last tick the round, both seen by the one sight test, pitch and distance, and the aim's chosen pose and whether it was reached; whether the sequence after opens on a cut). Its openings line now measures "a second on, standing" only to the tick an aim takes the picture (4 of 8 swings on tape 190122 were the aim's entry pan; now 0 of 8).

## 13. Plugging it in

What the new camera has to connect to. File and line references are as of `bda63c16`.

**Where it's stepped.** `BattleDrawing.Direct` (`BattleDrawing.cs`, about line 364) is the only call that moves the director: `frame.Camera = Director.Step(_composer, frame)`, then a cut is signalled if `Director.Camera.Cuts` rose. The new camera needs the same: a step that returns a `DrawnCamera`, and a count of cuts.

**The switch.** A new `int` on `CameraTuning`, say `Planner`, 0 or 1. `CameraTuning.Parse` sets `int`, `float` and `float[]` properties by name, so `--battle-camera enhanced,Planner=1` works at once in the game, in `hbht camera replay` and in tests. A new `CameraStyle` is the wrong lever: the director never reads it and trek does.

**A trap in the order of construction.** The director is built in `BattleDrawing`'s constructor, before `GameSession` sets the tuning. `BattleDrawing.Tick` re-applies the tuning every tick. So the new camera can't be chosen at construction. Choose it on the first tick, or have `BattleDirector.Step` hand over to it when `Tuning.Planner` isn't 0. The second is the smaller change and keeps everything that reads `Director` working.

**The stick.** In a live turn `BattleDrawing.Step` hands the drawn camera to the battle (`CombatCamera.Hand(Director.Camera)`), and every stick read goes through `Battle.StickLook`. `Hand` takes an `EnhancedCamera`, and uses its `FollowCamera` and its `TakeHand`. The simplest path is for the new camera to write the same `FollowCamera` that `Director.Camera.Camera` is.

**The composer's two questions.** `_composer.Framing = Director.Framing`, a `BeatShots`. Leave it exactly so (section 5).

**F3 and the log.** `CameraIntentView` (HBHT.Game) draws `drawing.Enhanced.Intent`. `CameraLog.WriteBattle` and `WriteDirector` write `battle.enhanced`, `battle.director` and `battle.drawn` from the director's and B's readouts. The new camera should fill `CameraIntent` (subjects, goal, shown, kind, and a line saying which take and why) and add its own block to the log: the chain, the current take, its candidate's cost by term. That block is what makes a tape readable afterwards.

**A cut is a cut on screen.** `BattleDrawing` calls `FollowCamera.Cut()` when the director cuts, and `Game.Combat.cs`'s `SyncBattle` reads that flag (`TakeCut`) and resets Godot's physics interpolation, as trek and cut-scenes do. Before slice 5 it didn't, and a battle's hard cut was blended across one physics step. Unjudged by eye.

**The tests.** `tests/HBHT.Rom.Tests/StartEarlyTests*.cs` hold the director, through a per-tick hook (`Run.Watch.Trace`) that reads `r.Drawing.Director`. They divide in two.

- *What the player sees, which any camera must pass*: every result seen as it strikes; no result striking after a later turn of the player's has opened; never at rest for a second while watching; yaw rate within its limit watching and walking; pitch rate within its limit; acceleration within the mover's caps between cuts; no going past a goal and coming back; the eye above the ground; a turn opening on its own shot; the rules unchanged by the camera (`TheScriptedFightIsTheSameBattleWhateverTheCamera`). Cuts while watching, counted.
- *The present camera's insides, which are replaced*: the churn counts (`ChurnMeasure`, `GoalSteps`), stops kept and found, the keep-refused reasons, the quiet, `Lower`.

The driven camera's own are in `StartEarlyTests.Planner.cs`, over the five scripted fights with Planner 1 (`HBHT_PLANNER_FIGHTS` narrows them, `HBHT_PLANNER_OUT` writes the notes, `HBHT_PLANNER_TUNING` sets tuning, `HBHT_PLANNER_PROBE=name:tick,…` notes the pose, the plan's start and the coming results with who hides them). `TheDrivenCameraKeepsItsGuaranteesInTheScriptedFights` holds: every result seen as it strikes, the bins of unseen adding up; never at rest for a second while watching; the yaw, pitch and aim within the mover's caps between cuts; the eye above the ground; cuts while watching at their count (2, 3, 0, 3, 3), each the chain's opening cut or a repair's; no tick more than a tenth past the work budget; the pose predicted for each strike the pose shown as it strikes, wherever no plan or cut came between; and the wolves the same battle, tick for tick, as under Planner 0. The survey and it share one measured run of each fight, about 32 s.

`EnhancedCameraTests`' mover tests and `BattleComposerTests` don't depend on the director and stay.

**Replaying a tape under both cameras.** `hbht camera replay <recording> --same-path --log --log-as planner --battle-camera enhanced,Planner=1` writes `segment-01.planner.jsonl` beside the tape, and the plain replay writes `segment-01.replay.jsonl`. With `--same-path` the player's stick goes where it went on the tape whatever the camera does. That works to the bit only for tapes recorded since commit `0390bec9` (Nov 28, 13:53).

## 14. The plan, in slices

One slice at a time. Each ends with the fast suite passing (`dotnet test --filter-not-trait "Category=Slow"`), the game and editor building, its part of this document corrected, and a commit.

| # | Slice | Status |
| --- | --- | --- |
| 1 | The timeline | Done: `BattleComposer.Timeline.cs`, checked by `StartEarlyTests.Timeline.cs` |
| 2 | Moments, and `hbht camera plan` | Done: `CameraMoment.cs`, `TimelineCheck.cs`, `PlanReport.cs` |
| 2b | The composer draws a caster's own part of a spell cast at several (section 5) | Done: `BattleComposer.SelfStruck` |
| 3 | The scorer and candidates | Done: `CameraScorer.cs`, `CameraTake.cs`, `camera plan --score` |
| 4 | The chain, dry | Done: `CameraChain.cs`, `camera plan --chain` and `--chain-json`. The user read the comparison (Nov 29): "the movement decisions it's making look good" |
| 5 | The chain drives watching | Done, behind `Planner=1`: `CameraDriver.cs`, `CameraChain.Planning.cs`, `StartEarlyTests.Planner.cs`, `camera plan --chain --battle-camera Planner=1`. The user's first tape under it is read (section 15): all four of the new camera's notes are answered: the driver has the picture by who has the stick, a pan is priced for running against the move it arrives into, an arc that follows another is a moment of its own, distance is paid at each strike, and the user's cost for bodies a strike isn't about is on (`TakeBystander` 2). Not yet played |
| 6 | The opening shot | Done, behind `Planner=1`: `CameraOpening.cs`, `CameraDriver.Opening`, `camera plan`'s line an opening. Merged Nov 29 with the seam's two faults from the user's tape; not yet played |
| 7 | The follow camera | Done, behind `Planner=1`: `BattleFollow.cs`, trek's camera stepped in a party member's free turn, `StartEarlyTests.Follow.cs`. Merged Nov 29; not yet played. It raised the chain's opening cuts over the five fights from 9 to 17, the follow pose standing behind an attacker on the line to their target: slice 8's measure is to bring them back |
| 8 | Targeting as a menu | Done, behind `Planner=1`, for every aim that steps from body to body: a blow, a ranged attack, a potion or skill on an ally, a spell on one body or several (`BattleAim.cs`, `StartEarlyTests.Aim.cs`, `camera plan`'s line an aim). A commit rides a pan in flight to the pose chosen; the chain's opening cuts over the five fights fell from 17 to 3. Left to the old camera till the user is asked: the area reticle (`PlaceArea`) and a throw's free cursor (`TargetThrown`, built, off). Merged Nov 29; not yet played |
| 9 | Deleting the old camera | |
| 10 | Later: the planner and the schedule; the original turns | |

Slices 1 to 8 are built; what each built is in its section above (5 to 12, "As built"), and its measures are in the tests (`StartEarlyTests.{Timeline,Planner,Follow,Aim}.cs`) with their reasons beside the pinned counts. What's left:

### Slice 9: deleting the old camera

Only once the user has played slices 5 to 8 and prefers them.

- Make `Planner=1` the default under Start Early, then remove the switch.
- Delete `BattleDirector`'s shot making, `BeatShots.Find` and `FindStop` except what the composer's two questions need, B's `Decide` and everything under it, and their tuning values. Keep `CappedMotion`, `Shot`, `Lens`, `ShotJudge`, `SightLines`, `ShotFraming`, `CameraScene`.
- Replace the director-internal tests. Keep the player-visible ones.
- Rewrite cameras.md's battle sections from this document. Delete this file, the explainer and the handoff, and their lines in the roadmap.

### Slice 10, later

- **The planner asks for time.** Where a chain still needs a cut, let the composer's `Travel` question be answered from the chain. This creates the loop section 5 avoids, so it needs care: answer from places and the yaw limit only, never from the chosen poses.
- **The original turns.** Camera: Enhanced without Start Early has no foresight. The same camera runs there with a timeline one action long. B goes when it does.

## 15. How to tell whether it's working

**The rules list first.** Most of the top ten can be tested on any fight without anyone's taste: no result unseen, no take at rest, no yaw past its limit, no cut while watching, pitch under its ceiling. A change that passes those and that the user dislikes has taught a new line for section 2 or a new weight for section 8. It isn't a reason for a special case.

**The user's tape of the present camera.** `out/recordings/2026-11-28_190122` was recorded on the build this document was written at, so it keeps its path under any camera. Its notes are the first things to read the new camera against:

| Tick | The user's note | What the log shows (session ticks) | What should answer it |
| --- | --- | --- | --- |
| 883 | "The swing to and from the wolves on the right back to the wolf near Alaron was a bit odd." | Control. Alaron's turn opens at 708 with a 34° cut from the pack of four on the right to the wolf beside him, then the view swings 104° to 123° to 118° with nobody moving. Walking about afterwards, the yaw went 133° to 79° between 1146 and 1308 with the stick at rest. | the opening shot; the follow camera coming to rest |
| 2036 | "a lack of a smooth brake, but it also makes overzealous decisions to point at the distant wolves" | Control, 1728 to 1990. Alaron stops and the yaw goes on: 22° to 25° a second, then back at 10°, through 83°, 95°, 93°, 101°, 96°. The kind flips between "no enemy ahead" and "a pack of 2" on a far wolf. | the follow camera's nudge and its long settle |
| 2350 | "Whoa alright the camera is just over here now ok" | Control. At 2088 the view cuts 64° from Alaron's turn straight into Rheda's, every body at rest, and 42° again into Abrecan's at 2394. | the opening shot: a cost for turning far from the view the player last had (section 11) |
| 2900 | "What I would have expected to see here: a gradual pan around to the left." | Watching, 2778 to 2870. A 5° a second orbit, then at 2778 the goal is swapped 57° while bodies moved 0.19 units, and the yaw goes 121° to 64° in about 100 ticks at the 42° a second ceiling. | the chain |
| 3446 | "The rotations on the subsequent wolf turns attacking Abrecan are a big regression." | Watching, 2964 to 3450. One turn of 122° across two wolves' attacks on Abrecan (strikes at 3091 and 3380), at 23° to 42° a second, a 44° cut at 3372, and a 176° cut into Brenna's turn at 3444. | moments at one place sharing a take |
| 4032 | "The angle chosen during targeting between Rheda and Brenna was a bit peculiar. It occluded most of Rheda behind the rock and Rheda occluded Brenna." | Rheda's spell aim, 3810 to 3924. The yaw goes 152° to −78° in about 60 ticks. At 3870 the eye is straight behind Rheda on the line to Brenna, 7.2 units from one and 13.0 from the other, so the two overlap. | the menu's scorer |
| 5140 | "Those shots between Alaron and Abrecan getting attacked back and forth between the two cadres of wolves is still nice." | Watching, 4540 to 5040, no cut. The yaw goes 145° to 161° in 500 ticks, never faster than 6.6° a second; the pitch is 14° throughout and the distance 7 to 9.7. Between consecutive strikes (4620, 4788, 4968) it turns 5.0° and 8.7°. The aim slides 9 units from Alaron to Abrecan in about a second while the yaw changes half a degree. | keep: the chain should do as well. This is the mark for slice 4. |
| 7065 | "It really wants to frame that wolf on the left even though it's irrelevant to anything Rheda might be doing right now." | Control, 6708 to 7100, Rheda walking into a pack of 3. The yaw is steady. The wolf isn't a subject: it stands 26° left of centre at 15.6 units in a frame 7 units back, with Brenna 29° right. | the follow camera: how wide it stands |
| 11061 | "I usually really appreciate a low shot like this but there's something about this one that's kind of unpleasant." | Control, Brenna's turn. The pitch is 12°, the eye about 1.5 units up and 6.0 back. The frame is a side-on line of five or six bodies overlapping, a dark crouched wolf in front, three shield bubbles across it, and the arena's edge and sky at the top. The pose itself matches shots the user didn't mind. | unknown. A guess: bodies in a line across the lens, which the scorer's "actors hiding actors" would charge. |
| 12909 | "Just some more weird movement." | Control, 12516 to 12830, Abrecan walking to a wolf. Before he moves the camera draws out 6.4 to 9.3 and tips 14° to 18°; after he stops the yaw goes on 18° at 35° to 38° a second. The kind flips five times. | the follow camera |

So six of the ten are in the player's own turn, one is an aim, and three are watching (one of them the good one). In five the goal was swapped while nothing on the field moved, and in four the camera went on turning after the player stopped. The log is sampled every 6 ticks, so a peak between samples is unseen. The full reading, with its scripts, is `out/camera-restructure/d23/notes-190122.md`.

**The five earlier tapes** (`2026-11-28_09…`) hold their recorded path only for their first thousand to five thousand ticks (the handoff has the ticks). They're still useful for the timeline, moments and the dry chain, which need the schedule and not the player's path.

**The first tape under `Planner=1`.** `out/recordings/2026-11-29_110041`, four party members against four wolves, recorded at `ff427162` (slice 5, the old opening shot, follow shot and aim). Its ten notes, by session tick:

| Tick | The user's note | What the log shows | Whose |
| --- | --- | --- | --- |
| 1412 | "Oh we just rotatin'." | The driver had the picture from 468 to 2166, the whole of the battle's first turn and the wolf's after it, on its slow orbit (`Idle`), while the player walked Abrecan 7 units. `composer.Live` is null through a battle's first turn, and the seam asked only that. | The seam: a fault |
| 4128 | "The camera is fighting doing a soft glide behind him and trying to frame a wolf I think? I would also expect the camera to more closely follow where Alaron is moving to, rather than where he's just left." | Control, the old follow shot ("over the shoulder at a pack of 2"). | Slice 7: the follow point on its leash is exactly "where he's moving to" |
| 4641 | "Little bit of a herky-jerky motion when Rheda stopped here." | Control, the old follow shot. | Slice 7 |
| 6519 | "You can feel the camera trying to settle on different things as Brenna approaches, even though her movement was pretty simple." | Control. The kind goes "toward a pack of 3", "over the shoulder", "at a pack of 3" in 130 ticks. | Slice 7 |
| 6982 | "Little bit of an overshoot at the end of the pans between Alaron and Abrecan." | Watching. Travelling into take 2 (a push in turning left) the yaw goes 142° to 134°, a pan right, and then the take's own move turns it left, 134° to 137°: the pan arrives and reverses. | The chain: a transition isn't priced for running against the move it arrives into |
| 8449 | "The distant shot of Alaron getting attacked felt a bit surprising after having been looking at Abrecan getting attacked. I was thinking about this one: We might want to apply some amount of negative scoring for shots that frame irrelevant actors." | Watching, 7668 to 8454. One take held 700 ticks, aimed at the wolf Brenna had struck, pulling out and orbiting 36°, through three wolves' attacks on Abrecan and one on Alaron: each wolf's action joined the one moment, and the plan was made again three times in 50 ticks as it did. | Moments: arcs that follow one another shouldn't be one moment. The scorer: the user's new term, bodies in frame that a strike isn't about |
| 9423 | "Lots of peculiar movement here while moving Rheda." | Control. The yaw goes -144° to -174° to -157° as she walks. | Slice 7 |
| 11656 | "I would expect a more aggressive turn into the melee targeting. I think I'd mentioned between 45 and 90 degrees from the direction that the attacker is facing, on either side." | Brenna aiming a blow, the old aim's shot: the yaw goes 56° to 46°. | Slice 8, which section 12 already has at 45° to 90° |
| 14756 | "Every player-controlled movement is just a little peculiar and wobbly as they approach their stop." | Control, the old follow shot. | Slice 7 |
| 15391 | "A shot here where Brenna wasn't occluding the attack would have been better." | Abrecan's blow ends the battle. The action never closes, so `composer.Live` stays set, the driver never has the picture, and the old camera holds the aim's shot through the strike with Brenna in front. | The seam: a fault |

Five of the ten are the old follow shot in the player's turn, which slice 7 replaces; one is the old aim. Of the four that are the new camera's, two are the seam taking or not taking the picture and two are what the chain chose. None is about a cut while watching or a strike unseen: the driver cut once (a repair, the mover behind the plan's blend, since cured by judging a plan's strikes from the mover's predicted pose) and repaired three times. A replay of this tape holds to the game through session tick 5838 and departs at a menu the player opened in the battle, which closes 5 drawn ticks sooner replayed; the game's own log is the record of the rest.

## 16. How to work on it

From the handoff's lessons and this session's:

- **One slice per agent, briefed narrowly.** This document's section for the slice, the named files, and "stop at half your context and hand back". Four of six agents on the restructure ran out of context reading too much.
- **Check a claim about behaviour on a tape before building on it.** While writing the explainer I read the code as saying the player's committed action stays in control mode. A five-line script over a tape's log showed it's watching within five ticks. The logs are cheap to ask.
- **Don't patch the old camera to make a comparison fairer.** It's the baseline. Leave it.
- **A check counts everything it's about, in bins that add up.** Slice 1's first test counted a result only on the tick the composer showed it striking, and so checked none of the nine in the fight that skips holds. Binning every recorded result (struck as forecast, in the open turn, carried past by a press, never drawn) left nothing to be missed.
- **A match in yaw isn't a match in picture.** Slice 4's chain was "within 10° of the present camera at all three strikes" of the stretch the user liked, and had its aim 11 units from the struck character. Compare the aim and the distance to the target as well, or draw it: `camera plan --chain-json` writes both cameras' eyes and aims for a view from above.
- **A tape run needs the build it's meant to test.** `dotnet run --no-build` after a `dotnet test` of one project runs the CLI's old copy of the core. Build `src/HBHT.Cli` after changing a tuning default.
- **A bridge between two mechanisms is another patch.** The restructure's clean wins were a mechanism removed or information used that was already there. If the new camera needs a flag set on the old one to work, the seam is in the wrong place.
- **The scripted fights are deterministic** (`SearchChecks` 40, the player steering by the world). A number that moves is the camera's doing. The asserts stop at the first failing fight, so soften them when surveying.
- **Don't run the suite in the main checkout while an agent's run is going there.**
- **The user judges feel from their own recordings.** Don't add camera items to `docs/user-checks.md`.

## 17. Open questions

- **Whether a watched shot may ever rest** (rule 4). Built as never. The take's move amount is one number, so the user can try less.
- **How wild the random candidates should be.** Eight per take, anywhere round, 6° to 30° up, is a guess. The user is curious whether they make "interesting choices" or look weird. Make the count a tuning value, and make zero work.
- **Whether trek's camera can be stepped in a battle as it is** (slice 7's spike).
- **Whether `BodyAt` can match the drawing exactly.** Without presses it did, every comparison. In the fights where A skips holds, a body was drawn one recorded tick behind the forecast with no press since the forecast was made (rats skipping holds at drawn tick 341, a Giant Rat drawn from 2411, foretold 2412, forecast made at 218; Alaron at 1626, 1645 and 2164). The version rises then, so a planner sees it, but the cause isn't found. A skip leaves some state the forecast doesn't read.
- **Travel between takes.** The mover goes straight from pose to pose and the eye is lifted over ground it meets. The user once proposed a high bridge between two far subjects: up, between and to the side, then turning and coming down. The chain may make it unnecessary by never asking for such a transition. If it's still wanted, it's a kind of take, not a patch on the mover.
- **The ranged aim's 55° shot** against rule 8 (section 12).
- **Whether a strike's own source standing in front of its target hides it.** Rule 3 as built says yes: the opening cut on record (section 10) is Alaron hiding the bandit he strikes from the aim's shot behind him. Answered by the user's tape of Nov 29 (section 15): a melee aim should stand 45° to 90° round from the attacker's facing (note 11656), and a blow seen past another body "would have been better" unhidden (note 15391). So it hides it, rule 3 stands as built, and slice 8's menu shot is what keeps the attacker out of the way.
