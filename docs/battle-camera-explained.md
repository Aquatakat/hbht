# The battle camera, explained

Written Nov 28, 2026, at commit `806d7427`, for someone who plays the game and has never read the camera's code. It describes what the battle camera does today, mode by mode, and why it is hard to steer. It's a map, not a plan: [the handoff](battle-camera-handoff.md) says where the restructure stands, and [cameras.md](systems/cameras.md) has the history behind each rule.

Four agents each read one part of the code (the camera's own shots, the per-tick pipeline and the mover, the director, the composer), and I checked their accounts against the code wherever a claim carries weight here. Methods are named rather than line numbers, so the text survives small edits. Sections 1 to 9 describe the code. Sections 11 and 12 are the user's: their ranked rules, and their design for what replaces the present shot making. Sections 10 and 13 are my opinion, and say so. When the restructure is finished, delete this or fold what's still true into cameras.md.

Units: a tick is 1/60 of a second. Distances are world units; a character's body is a sphere about 0.6 units in radius, and the camera treats 5 units as striking range. Angles are degrees.

## 1. The short version

**There are two brains and one body.**

- The **enhanced camera** (`EnhancedCamera`; the code's comments call it "B") was built first, for Camera: Enhanced under the original turns, where one thing happens at a time. It is a complete camera on its own: it looks at the battle's state and makes a shot for it.
- The **director** (`BattleDirector`) was added for Start Early, where several things happen at once and the future is known. It doesn't replace B. B makes its shot as before, then hands it to the director through one callback (`Reframe`), and the director keeps it, widens it, or throws it away for one of its own.
- The **mover** (`CappedMotion`) is the body. It takes whatever goal comes out and moves the picture toward it without jerks.

Almost everything that reads as weird comes from the first two disagreeing. B makes a shot for one purpose, the director corrects it for another, and each of them has several internal rules that make whole shots of their own. When the rule in charge changes, the shot changes, even though nothing on the field moved. The tapes showed exactly that: the view almost never reverses, but the goal is swapped under it.

**Your questions, briefly.** Each has a full section below.

| Question | Answer |
| --- | --- |
| Melee targeting: distance, height, rotation | Rotation: the smallest turn from the present view, at least 10°, that shows attacker and target with neither hiding the other. Height: the present pitch kept between 12° and 40°, raised up to 12° if that's what clears the view. Distance: the nearest that fits both, at most 14 units, then 12% closer as a "lean" toward the target. Section 5.2. |
| Ranged targeting | As you thought. The reticle in the middle of the screen from 55° up and at least 20 units away, keeping whatever rotation the view had when aiming began. It does nothing about bodies in the way. Section 5.3. |
| Follow camera: whom it focuses on | Your character, the one enemy you're heading for (a 20° cone ahead of the character, sticky), and that enemy's neighbours within 8 units, fading in as you come within 14 units. Section 5.1. |
| Follow camera: whom it leaves out | Every ally, every enemy more than 8 units from the one you're heading for, and anything a shot of at most 14 units can't fit. They fade out by weight; nothing is dropped in a step. Section 5.1. |
| Spell targeting | From behind the caster, looking at the middle of the bodies the spell would affect (those chosen so far and the one under the cursor). The caster is in the frame only if the spell affects her. Section 5.4. |
| What the director is trying to do | While you watch: be on the next result half a second before it strikes, hold it for a second, go to the next, and never stop moving in between. While you have the stick: leave your shot alone, except to widen it for something happening elsewhere. Section 7. |
| What the director knows ahead | Less than you'd think. The rules know everything up to your next turn. The schedule knows a part of that. The director asks only about results, up to 4 seconds ahead (10 for one purpose), and doesn't know a walk is coming until the walker has visibly moved. Section 6. |
| What modes there should be | Group by who has the stick, then by the shape of the action being shown, not by who is acting. Several of the situations you listed can't happen under the composer's rules. Section 10. |

**Three findings worth knowing before the detail.**

1. **A player's turn never opens while an enemy's result is pending.** The composer holds your turn until every earlier result has struck and stayed on screen for a second. So "I'm in control while an enemy attacks" doesn't occur. What can occur while you have the stick is narrower: enemies still walking who can't reach you, reserves walking on, and the tail of a reaction.
2. **The director uses a fraction of what is known.** The whole of each enemy's turn, walk and strike together, is recorded before it's drawn. The director is told about strikes only. That is why a walk and the strike that ends it are filmed by different rules, and why the camera starts widening for a walker only after the walk has begun.
3. **Most of the camera's numbers are answers to "what distance?" and "what height?" given by different rules for the same moment.** A walk you watch has at least seven separate things that can set its distance. Your note about zooming in and out during a walk is those rules taking turns.

## 2. Words

A few terms carry the whole subject. The code uses them consistently.

**Shot.** Four numbers: the point looked at (the *aim*), the rotation round it (*yaw*), the height above level (*pitch*) and the *distance* from the aim to the eye. The camera thinks in these four, so "orbit" means changing yaw alone and "push in" means changing distance alone.

**Goal and shown.** Each tick the camera decides the shot it wants (the goal). The mover carries the shot actually shown toward it. Nearly every decision is about the goal. *Headed* is where the shown shot will come to rest if nothing changes.

**Subject.** A body the shot must take account of, with a *weight*. Weight 1 is someone the shot is about. Weight 0.5 is someone who should be in it (the source of an attack, a walker). Lower weights ask for less room.

**The frame.** The lens is 45° tall and is judged on a 4:3 screen. A subject counts as in the frame when its centre is inside 85% of the half-width and upper half-height, and inside 55% of the lower half-height, which keeps it above the text box. That's about the top three quarters of the screen.

**Framed, seen, serves.** *Framed* means inside that area. *Seen* means framed and not hidden: no wall and no other body crosses the line from the eye to the subject's middle or its top. A shot *serves* its subjects when it passes whichever version of those tests the rule asking happens to use. There are about seven versions (section 9).

**Cut, pan, glide, ease.** A *cut* jumps to the goal in one frame. A *pan* (in this code) is a fixed-length blend to the goal, used for entering and leaving aims. The *glide* is a one-second spring used while you walk your character. Everything else *eases* under the mover's acceleration limits.

**Drift.** The slow motion laid over a goal while you watch: an orbit of about 5° a second, or a push in of 6% of the distance a second. It exists so a camera at rest never looks like a camera waiting for your stick.

**Vantage.** A point to one side of the line between the party's middle and the enemies' middle. Shots are preferred from its side so that successive shots don't flip who is on the left. Film calls this not crossing the line. It's a preference in the scoring, never a rule.

**Beat.** The director's and composer's word for a result: a hit, a miss, a defeat or a spell's effect landing on a body, from the tick it strikes to the end of the reaction. A walk is not a beat. Neither is a flee or a reserve coming on.

**Stop.** Under the director, one place the camera features while you watch: a group of results that fit in one shot.

**Kind.** The camera's own label for what it's showing ("over the shoulder at a pack of 3", "aiming a blow, turned", "an AI's walk"). F3 shows it. The table in section 5.7 lists them all.

## 3. Who runs when

The original game's battle camera (`CombatCamera`) runs every tick under every setting. It's a simple leashed camera: it looks at whoever the game says owns the camera and trails 4 to 10 units behind. Everything else is built over it.

| Camera setting | Combat Turns | What you see | Who drives |
| --- | --- | --- | --- |
| Original | Original | The original's camera | Nobody else |
| Enhanced | Original | B, reading the live battle | B alone. It has no mode, and no drift |
| Either | Start Early | B, reading the *drawn* battle, under the director | The director steps B once per drawn frame |

Under Start Early the Camera setting is ignored: it's always B under the director. That's by design.

B never reads the battle's rules directly. It reads a `CameraScene`: each body's place, size, heading and a few flags, plus the tick's facts (the state, whose turn, the cursor's target, the spell's chosen targets, the missile, the walk's path). Under Start Early the director fills that scene from what is *drawn*, which can lag the rules by seconds. So B believes it is filming a battle in which one action is happening: the one the director picked to "lead with". That's the open player's turn if there is one, else the oldest action still playing, else the newest one finishing.

**The mode** (`ViewMode`) exists only under the director:

- **Watch**: no turn of yours is open. You only watch.
- **Control**: a turn of yours is open and waiting on you. It ends a few ticks after you commit an action. The rules stop waiting, run ahead through your action and into the enemies' turns, and your turn is no longer the open one. From then your own action is played back from the recording like anyone's, in Watch. On tape 092200, Abrecan's blow is committed at tick 5151, and by 5156 the drift is on and a result's stop is featured on him and the wolf.
- **Hand**: you pressed R or the camera stick and are orbiting. The original's camera is shown as it is until you aim or the turn ends.

## 4. One tick

This is the order in which the picture is made each drawn frame under Start Early. It matters because each step can replace what the one before decided.

**Before the camera runs, the director:**

1. Picks the action to lead with and fills B's scene from it.
2. Collects the results playing now and those coming that are close enough in time to start moving for.
3. Finds bodies that are visibly walking.
4. Decides whether to freeze the shot for a result: the *hold* (one second after a strike it saw) or the *brace* (the last 10 ticks before a strike it already sees).
5. Sets the mode. If watching, lowers the turn limits to 60°/s² and 42°/s.
6. If watching, plans the *stop*: whether a group of results should be featured, and with what shot.

**Then B runs. Its goal is written in up to five passes:**

1. `Decide`: B's own shot for the state (sections 5.1 to 5.6).
2. A keep: on the tick a turn opens, or the tick a hold lets go, the shot already shown may be kept in place of pass 1's.
3. `Reframe`: the director's say. It returns pass 2's goal, or that goal widened, or a stop's shot, or a held shot, or one of its own (section 7).
4. A clamp: pitch between −60° and 89°, distance at least 3.
5. `Drift`: while watching, the slow orbit or push laid over the goal.

**Then B decides how to get there**, taking the first that applies: a pan (into, between or out of aims), a cut, a copy of the original's camera (Hand), the glide (you're walking your character), or the plain eased step.

**Then the eye is set down**: at least 1 unit above the ground under it. Walls aren't checked here. They're checked only when a shot is chosen, so the view can pass behind a wall on its way between two good shots.

**After B, the director may still cut.** If a result is about to strike within 10 ticks and the shot shown doesn't see it, or a result is playing off the screen, it jumps to a shot that sees it. This overwrites everything above.

So the goal has five writers inside B, the director's cut after, and the director's own `Reframe` contains about ten more rules in a fixed order. The handoff's count of "36 mechanisms that can write the goal" is this.

### The mover

The mover limits how fast speed may change, not speed itself. Each of four channels (aim, yaw, pitch, distance) speeds up at its limit until it has to brake to stop on the goal, then brakes at the same limit. So a move's length follows from its size.

| Channel | Limit | A typical move |
| --- | --- | --- |
| Aim | 12 units/s² | 10 units in about 1.8 s |
| Yaw and pitch | 200°/s² | 90° in about 1.3 s |
| Distance | by ratio | double or half in about 1.4 s |

Those are the base values. About fourteen places adjust them every tick: six times the aim limit while aiming, three times everything while you walk, three times the distance limit while a director's shot widens, 20 units/s² for the aim on a flight between stops, and 60°/s² for turns while watching. On top of the limits there are two real speed ceilings under the director: turns at 42°/s while watching or 38°/s in your turn, and pitch at 20°/s.

Two things follow. A goal that jumps backward while the camera is moving makes the camera run past and come back, since it can only brake so hard. And the limits changing from one tick to the next (walking's ×3 dropping away, say) changes where the camera thinks it will come to rest. Most of the overshoots in the notes are one of those two.

## 5. B's own shots, mode by mode

`Decide` asks a fixed list of questions each tick, and the first that applies picks the shot maker:

1. Nothing left to act, or the battle over: hold the shot shown.
2. Your hand on the camera: the original's shot.
3. The intro before your first turn: the turn's opening shot, pushed 10% out and easing in during the fade.
4. An action is playing (any AI's whole turn, or your chosen action): the action's shot (5.5).
5. Otherwise by state: placing an area, aiming a throw, aiming a spell, aiming a ranged attack, aiming a blow, your turn, or a menu (hold the shot shown).

Leaving a state forgets that state's memory. One deliberate exception: backing out of a melee aim to the turn keeps the aim's base shot as the turn's standing shot, so the view isn't turned back.

### 5.1 Your turn: the follow shot

This is `TurnShot` and `TurnShotFound`, and it's the most intricate thing in the camera: about 45 of the 218 tuning values are its.

**The idea.** A low third-person shot from behind your character's shoulder, looking past them at the enemy they're heading for, with that enemy's neighbours in the frame once you're close. With no enemy ahead it becomes a chase camera on a leash. When your character stands still, the shot freezes. That's your "a still camera means I have the stick."

**Whom it frames.**

- **Your character**, always, at full weight.
- **The target**: one enemy, chosen by a cone 20° either side of the character's heading. Enemies within striking range (5 units) get a bonus. It's sticky: an enemy just let go is still favoured for about two seconds, and the shot goes on looking at it for half a second more. As the turn opens, before you've moved, the target is whoever is ahead, else the nearest enemy within 30 units. The choice isn't looked at again until you move 0.05 units or turn 2°.
- **The pack**: other enemies near the target. One within 5 units of the target counts fully, one beyond 8 doesn't count, and it fades smoothly between. The pack joins the frame only as you close in: fully once you're within 11 units of the target, not at all beyond 14. Each pack member asks for half the room your character and target do, less if it's on the pack's fringe.

**Whom it leaves out.** Allies, always. Enemies more than 8 units from the target. The whole pack while you're more than 14 units off, though the pack still pulls the aim toward its middle. And the shot may not go farther back than 14 units, or 1.3 times the distance it opened at, whichever is less. Whatever doesn't fit inside that isn't held. Nothing leaves in a step: weights fade.

**Rotation.** The base is "straight behind the character, looking at the target". The shot sits at that yaw plus an offset, the *framing*, chosen from 0°, ±15°, ±30° and ±45° by score. The score rewards everyone being seen, and charges for turning away from the present view, for leaving the shoulder, and for putting people on the wrong sides of the screen.

As you walk, "straight behind" changes, and the camera follows that change only as fast as you are actually steering, at most 90°/s. Walking a straight line past a pack doesn't orbit the view. Within striking range it doesn't follow at all. Whatever it doesn't follow is absorbed into the offset, so the picture simply doesn't turn.

A new framing is looked for only when your character or the target leaves the frame, or has been hidden for three quarters of a second. It's taken only if clearly better. It's then swung to over at least 2 seconds on a smooth curve, never jumped to.

Two limits sit over this. The view is never brought round to the character's front: at most 90° from straight behind their heading while they walk. And under the director the turn is held to 38°/s.

**Height.** Low. The pitch is capped at 18° for the whole turn. If at that height the character or the target is hidden, the camera first slides its aim sideways (by 0.6, 1.2 or 1.8 units, either way) to see round whatever is in the way. Only if no slide works may it rise to 24°. Pitch changes at 10°/s at most.

The sideways slide is chosen afresh every tick with no memory. That's the cause of your note 812, the camera "trying to decide who to frame" as Brenna approached.

**Distance.** The nearest that fits the subjects, between 6 and the cap above. It widens quickly, in about a third of a second. It closes slowly, over a second, and not at all while your character is moving. A wish to widen by less than 20% is ignored if everyone still fits.

**The aim.** Not the character. It's a smoothed point following the character with the stride taken out, pushed 35% of the way toward the pack's middle, at most 3 units.

**No enemy ahead.** The shot trails. The eye tries to stay where it is while the aim moves with the character, so stepping sideways turns the camera after you and walking on brings it behind you. The aim leads by 0.6 seconds of your motion, at most 3 units. Pitch between 4° and 30°, then the same 18° cap. Distance 6 to 14. If the character is hidden, a correction is looked for every quarter second and swung onto.

**Standing.** After 8 ticks without moving, the shot freezes on where the mover was coming to rest (if that still holds your character and target) and stays frozen until one of them leaves the frame. Walking on carries on from the frozen shot with no step.

### 5.2 Aiming a blow (melee)

This is `BlowAim`. The rule since Nov 28: entering the aim always shows a move, because the move is the only sign that targeting began, and the move is the least one that works.

"Works" means: attacker and the body under the cursor are both in the frame, and no wall or body hides either.

On entering, or when the cursor goes to a body the present shot can't show:

1. **Find the ideal.** The best over-the-shoulder shot: from behind the attacker looking at the target, offset by 0°, ±15°, ±30° or ±45°, at a pitch from 4° to 30°, aimed a third of the way from attacker to target, at most 14 units back.
2. **If the view is already within 10° of that ideal and already works**, don't turn. *Lean*: slide the aim half a unit toward the target and come 12% closer (or 6%, or not at all, whichever still holds both). This is why entering the aim again and again doesn't walk the view round.
3. **Otherwise search for the least move.** From the present yaw, try turns of 10°, 15°, 20° and so on up to 180°, both ways, toward the ideal first. For each, try the present pitch (kept between 12° and 40°) and then 4°, 8° and 12° higher. For each of those, take the nearest distance that fits both, at most 14. The cheapest candidate that works wins, where cost is the turn plus the pitch change. The side toward the ideal gets a 5° head start.
4. **If nothing cheaper than the ideal works**, take the ideal.
5. Lean from whichever was chosen.

So, in your terms: **rotation** is the least turn of at least 10° that gives a clear view of both. **Angle from the ground** is what the camera already had, kept within 12° to 40°, raised only as far as needed to see over the attacker. **Distance** is the nearest that fits both, at most 14, then the lean.

Moving the cursor: the same body holds the shot. A body aimed at earlier in this aim gets its earlier shot back. A body the base shot can show gets a lean from the base (always from the base, never from the last lean, which had crept in 8% per change). A body it can't show goes through the search again from the base.

The move itself is a pan. Its length is 20 to 40 ticks by distance, or longer by angle, so that the turn never passes 250°/s. A 60° entry takes about half a second.

### 5.3 Aiming a ranged attack or a throw

This is `Aimed`. For a ranged attack the reticle is the centre of the body under the cursor. For a throw it's the ground at the cursor's cell.

The shot looks at the reticle from 55° up, from at least 20 units away. Its rotation is whatever the view's was on the tick aiming began, and it stays that for the whole aim. Moving the cursor slides the aim across the field under the mover, at six times the usual limit.

It makes no test of whether anything is hidden. At 55° little can be.

Placing an area (a spell with a ring you move) is the same idea from 80°, near enough straight down, with the distance set to fit the ring above the text box.

### 5.4 Aiming a spell

This is `SpellAim`.

**Who is affected.** The bodies chosen so far, plus the body under the cursor. That's all the camera is told. The caster is one of them only if the spell is on her. Before Nov 23 she was always framed, and a spell on herself and Brenna framed Brenna alone.

**The shot.** From behind the caster, looking at the middle of the affected bodies. Offset, pitch and distance come from the same scored search as the follow shot (0° to ±45°, 4° to 30°, liking 12°), with no cap on the distance beyond the general 35. The caster doesn't have to be in the frame. She usually is, because the shot is taken from behind her.

**The range ring.** The nearest point of the spell's range ring to the targets is added as a light subject, so you see a bit of the reach. It's added only if that doesn't push the camera more than 1.4 times farther back. If the ring costs a target its place in the frame, the ring is dropped.

**When it changes.** A new body under the cursor, a new selection, or the ring appearing or going forces a fresh search. Otherwise the shot is looked at again every quarter second and replaced only if clearly better.

**A floor.** The eye is kept at least 7.5 units from the body under the cursor.

### 5.5 An action playing

This is `ActionShot`: any AI's turn from its first tick, and your own action once chosen.

**One planned shot per action.** The subjects are the actor, where it's walking to, whom it acts on, and whoever the original's camera is following. B first asks whether the shot shown already serves them and keeps it if so. Otherwise it searches all the way round in 15° steps, at pitches of 12°, 20°, 30° and 40° (or 10° to 40°, liking 14°, while watching). It charges for turning from the present view, and for turning from where your next character's follow shot will want to be. The shot is kept until it stops holding what it held.

**An AI's walk.** If the shot shown already serves the walk, nothing is planned. Otherwise B plans the *end* of the walk first: a shot of the destination and the target, taken from 40° to 100° off the walk's direction, so the walker comes toward the camera and into the frame. The eye starts a little back from there (30% of the walk, at most 8 units) and creeps to its end place as the walker goes. The aim rides ahead of the walker along its path and settles on the end. The code calls this the *rail*.

**An attack at range, or a spell.** Two cut shots, the *volley*: over the attacker's shoulder for the release, held at least three quarters of a second, then a cut to the target once the missile is half way or the spell has been loosed for 10 ticks. A multi-target spell under Start Early gets one hit shot of all its targets. A melee swing has no shot of its own; it plays in the planned shot.

**An AI thinking**: the shot shown, unchanged.

### 5.6 Fallbacks

When none of the above applies, B keeps the shot shown if it serves whoever the original's camera follows. Otherwise it shows the original's shot, nudged by the least change of yaw, pitch and distance that stops something being hidden.

### 5.7 The labels

| Kind | When |
| --- | --- |
| over the shoulder (at / toward a pack of n) | your turn, with a target |
| no enemy ahead, trailing them | your turn, no target |
| …, standing | either, frozen |
| aiming a blow; …, the shot held / the shot again / the shot kept / leaned in / turned / over the shoulder | melee aim, by which rule answered |
| aiming a ranged attack; aiming a throw; placing an area, from above | those aims |
| aiming a spell, its targets (and some of its reach) | spell aim |
| an AI's turn, thinking / planned; the player's action, planned / following the walk | an action |
| an AI's walk / flight (, turned after / , ended) | an AI walking |
| loosing, over the shoulder; the hit, at the target(s) | the volley |
| held while the player chooses; held, nothing left to act; held, the battle over | holds |
| the shot shown, serving; the original's (, kept clear / , the player's hand on it) | fallbacks |
| the turn to come, pushing in | the intro |

## 6. Start Early: what is known ahead

**What Start Early is.** The rules are untouched. They play every turn in order, one tick at a time, with the same dice as the original. What changes is the drawing. The rules run ahead silently, recording every tick, and the composer plays the recorded turns back with overlaps where two turns share no body and don't cross paths.

**How far the rules run ahead.** To the start of your next turn, and no further, because your turn needs your input. In practice that's every enemy turn between two of yours, recorded within a few frames. It starts the moment you commit an action: how your own blow or spell turns out is recorded before you see it, and so is what the enemies do after.

**Three tiers of knowledge**, each smaller than the last:

1. **The recording** holds everything up to your next turn: every body's place on every tick, every hit, miss and death, every walk from first step to last.
2. **The schedule** holds the part of the recording that has been given a drawn start time. The composer places one action at a time, each on the earliest drawn tick where it doesn't collide with anything already placed, and has 2 milliseconds a frame to search. An action can't be placed until the one before it is. So the schedule's edge is sometimes seconds ahead of the picture and sometimes only a few ticks.
3. **The director's questions** reach only part of the schedule: results playing now, results coming within 240 ticks (600 ticks for one purpose, gathering a stop's later results), where a body that is *already drawn walking* will end up, and an estimate of when your turn will open if it's within a second.

**What the director doesn't ask.**

- **That a walk is scheduled.** It notices a walker once the body has moved half a unit on screen. The walk's start time, path and end are all in the schedule before that, and nothing asks for them. This is why the camera widens for an approach late and why "walk, then strike" is filmed as two unrelated things.
- **What will happen that isn't yet timed.** An action recorded but not yet placed is complete: who, whom, where, what result. Only its drawn time is missing. The director can't see it at all.
- **When your turn opens**, beyond that one-second estimate. The inputs are all known; nothing computes it.

**Measured**, on your five tapes of Nov 28: of the 199 results a stop began for, half were in the schedule more than 1.5 seconds before the stop began, a tenth more than 6.8 seconds, and a tenth only as it began. In the scripted fights the middle case is 11 ticks. So the foresight is real but uneven, and a camera rule that assumes it will be surprised sometimes.

**How results are spaced.** The composer keeps results of *different* actions at least a second apart. It adds flight time for the camera when one shot can't show both: it asks the director's own shot finder "can you hold these together?" and "how long to travel between them?". Results of *one* action aren't spaced, so a Fireball's hits all land on one frame. Walks aren't spaced at all: any number can go at once if they don't collide. A walk can start while an earlier result is still being held. Only the strike at its end is pushed back.

**When your turn opens.** All of these must hold:

- every earlier action has started drawing;
- your character has finished everything earlier actions did to it;
- every earlier result has struck and been held for a second;
- nobody still walking could be reached by your character once you take the stick;
- a reserve coming on with your turn wouldn't appear on top of a body still fading.

Once it's open, the turn is drawn on the present and is a full normal turn.

**So these can happen at one moment:**

| Situation | Can it happen? |
| --- | --- |
| You have the stick while an enemy walks | Yes, but only an enemy who can't reach where you could go and whose turn has no strike left. An enemy closing in to end its turn near you, one fleeing, a reserve arriving. |
| You have the stick while an enemy's blow lands | No. At most the tail of a reaction: a fall, a fade. |
| Two enemies' results within a second, in different places | No, for different actions. Yes within one spell. |
| Several enemies walking at once while you watch | Yes, commonly. It's the main time Start Early saves. |
| An enemy's walk beginning while the last result is still held | Yes, commonly. |
| Your own action playing while the next enemy's begins | Yes. The enemy's walk can begin beside your strike. |
| A reserve walking on during any of these | Yes. |

## 7. The director

### What it is trying to do

**While you watch**, in order of priority:

1. Have every result on the screen and unhidden on the tick it strikes.
2. Arrive at each result's place half a second before it strikes, by an eased move and not a cut.
3. Keep it on screen for a second after.
4. Between results, show whoever is walking toward someone.
5. Never be at rest.

**While you have the stick**: leave B's shot alone, widen it if a result or a walker elsewhere would be off screen, and cut only to save a result from striking unseen (and never while you're walking).

**With your hand on the camera**: nothing. `Reframe` isn't called.

### The situations it recognises, while you watch

**A stop on a result.** Results coming within 4 seconds are sorted by time and grouped by place. A result joins the group before it if their bodies together spread no more than 1.35 times what the wider of the two spreads alone (taking 4.5 units as the least either spreads). A result somewhere else starts a new group. Each group is a stop.

- *Its subjects*: each result's target at weight 1, to be centred within the middle 45% of the frame. Each attacker at 0.5, to be in the frame. Since Nov 28 it also takes the targets and attackers of results already scheduled at the same place for the next 10 seconds, at 0.5, so that the shot chosen now still works when they join.
- *When the camera sets off*: the strike's tick, less half a second, less the flight time. The flight time is the longer of crossing the ground (85 ticks for 10 units) and lowering the pitch to 14° at 15°/s.
- *How its shot is found*: three tries in order. First, the shot the camera is already on, exactly, if it serves and can be turned to in time. Second, the last stop's shot re-aimed, if the new place is within 2 units. Third, a fresh search: low (10° to 28° first, liking 14°), side-on to the action, 7.5 to 11.5 units back, every 15° round. The search charges for turning, and charges heavily if the turn can't be made in time. If an attacker is far away, more than 11.5 units, the shot is taken *in depth*: from the target's far side, so the attacker is small in the background.
- *Its motion*: one of three slow moves laid over the shot (below).
- *When it ends*: a second after its last result, with some lingering if the next thing is at the same place.

**Two stops as one.** If there's no time to fly from one result to the next, and one shot can hold both, it takes that shot for both.

**A walkers' stop.** Used only when no result's stop is featured.

- *Who counts as a walker*: a body that has visibly walked at least half a unit, until half a second after it stops. Not the actor of the action being led with, not your character, not a reserve joining.
- *Who matters*: a walker whose walk is at least 3 units and ends within 8 units of someone on the other side.
- *The subjects*: those walkers at 0.5, and the bodies they're walking at, at 1.
- *The shot*: the same low, side-on search, aimed at the middle of the group pulled half way toward whoever is being walked at. It follows that middle as it moves. Its distance only ever grows, up to 11.5. It isn't taken if it would mean turning more than 60°.

**No stop: B's shot, adjusted.** When nothing is featured, B's own shot for the lead action comes through `Reframe`, and a chain of rules gets a say, the first that applies winning:

1. The *brace*, then the *hold*: the frozen shot from before and after a strike.
2. The *pin*: the shot a cut went to, kept while it still sees the results playing.
3. A shot of the director's own from an earlier tick, kept while it still sees what it was taken for.
4. The *draw-back*: B's shot pulled straight back, same aim and rotation, to bring walkers into the frame. Up to 2.5 times B's distance for walkers who matter, 1.4 times for the rest. Once widened it stays widened until 2.5 seconds after the last walker stops.
5. B's shot as it is, if it sees the results held. Else pulled back to fit them (up to 40 units). Else re-aimed at the middle of everyone.
6. The shot being shown, if *it* sees the results.
7. A new shot of the director's own, by up to five searches of decreasing ambition.

Then, still watching with no stop:

8. The *quiet*: for up to a second while the rules are still running ahead to find out what's next, freeze the goal, so the camera doesn't set off somewhere just before your turn cuts.
9. The *hold-off*: if B's shot just changed, and a result's stop is known to begin within the time it would take to get to B's new shot plus a second, don't go. Keep the present goal until the stop begins.
10. *Lower*: B's shots for an action are often high and far (20° to 40°, up to 35 units), and that looks wrong while watching. If B's shot is above 22.5° or farther than 11.5, try it at 14°, 18° or 22° with the same aim and rotation. Failing that, for a walk, replace it with a low shot aimed at the walker, 7.5 to 11.5 back, that moves with them. The choice is remembered for the whole action.
11. Distance at least 7.5.

**The slow moves.** Chosen once per shot, by what's in it, with no dice so that replays match:

- An *orbit* for a melee (attacker within 3.5 units of the target): 3.75° to 6.5° a second, faster from farther back.
- A *push in* otherwise: 6% of the distance a second, to at most 18% closer, with a 3°/s turn.
- A *pan* for walkers: 2° a second.

The direction continues the way the camera was already turning. Otherwise it alternates. The same move is never used twice running.

The drift looks half a second ahead every 10 ticks. If going on would lose someone it must keep, it tries the other way, then stops turning and pushes in or draws out slowly instead. If an AI's walk rail is moving the shot, the drift waits. That wait is one known cause of the one-to-two-second stretches of stillness measured on your tapes.

**Flights between stops.** The aim's limit goes up to 20 units/s². The shot stands back by up to 30% in the middle of the flight, to at most 13 units, and comes down as it arrives. That's your "short gentle zoom out, followed by an eased flyover".

### While you have the stick

Rules 1 to 7 of the chain above still run, except that no hold is made. So in your turn the director can pull your follow shot back for walkers, pull it back or replace it for a result still playing, and cut to a result (not while you walk). Then:

- An over-the-shoulder shot is kept to at least 10° of pitch.
- When you stand still, the shot is turned up to 45° toward the pack, in 3° steps, until the pack is inside the middle 70% of the frame. The turn is kept as you walk on, until you have a new target.

Stops, the quiet, the hold-off, *Lower* and the drift don't apply.

### Cuts

There are two separate cut rules.

**B's cut**, inside its own step. It cuts when any of these holds:

- one of its own shot makers asked (the volley's release and hit);
- the goal is more than 30 units, 120° or 35° of pitch away, and you aren't walking;
- a turn of yours opens and the shot shown doesn't serve it and is more than 8 units or 30° off, or your character is out of the frame;
- a turn of yours opens on a shot that is back the other way from the way the view has been drifting.

The last two are the cut you like: the hard cut that says a party member is yours.

**The director's cut**, after B's step: a result is striking within 10 ticks unseen, or one is playing off the screen. While watching it's spared if the move under way will see the result by the time it strikes.

And there are three ways the director turns B's cut off. The hold and the brace disable it. A director's shot (`Steady`) cancels a cut B asked for. The same flag, while watching, doubles the distance B must be from its goal before it cuts.

## 8. Whom each mode frames

| Mode | About (weight 1) | In the frame (0.5 or less) | Left out |
| --- | --- | --- | --- |
| Your turn, an enemy ahead | your character, the target | the pack, fading by distance | allies; enemies over 8 units from the target; the pack while you're over 14 away |
| Your turn, none ahead | your character | under the director: walkers by the draw-back | everyone else |
| Aiming a blow | attacker, body under the cursor | nobody | everyone else |
| Aiming at range | the reticle (a 1-unit sphere) | nobody | everyone, the attacker too |
| Aiming a spell | the affected bodies | a point on the range ring | the caster unless affected |
| An action (B alone) | actor, its destination, its targets | the original camera's owner | everyone else |
| A result's stop | each target | each attacker; later results' bodies at the same place | far attackers in depth, needing only to be in frame; everyone else |
| A walkers' stop | whoever is walked at | the walkers who matter, and others headed the same way | reserves joining; the farthest walkers when they don't fit |
| No stop, watching | B's subjects | results held; walkers by the draw-back | reserves joining |

## 9. Where it fights itself

The handoff has the counts: 36 writers of the goal, 218 tuning values, about 70 special cases citing one of your notes. What follows is what the counts mean in practice. One question, several rules, each with its own answer, and whichever rule is in charge this tick wins.

**"How far back?" during a walk you watch.** Each of these can set the distance:

1. B's rail shot: whatever fits the destination and target, up to 35.
2. *Lower*: whatever fits at 14°, 18° or 22°, if that's within 11.5.
3. *Lower*'s shot of the walker: 7.5 to 11.5.
4. The walkers' stop: 7.5 to 11.5, only growing.
5. The draw-back: up to 2.5 times the goal's, up to 40, held for 2.5 seconds after.
6. The floor of 7.5.
7. A flight's rise: 1.3 times, to 13.

Your note 2139, "zooming in and out a bit", was the distance going 12.1, 8.6, 10.4, 7.9 through one walk: the first three of these taking turns, chosen afresh each tick. It was fixed by making that choice once per action. All seven are still there.

**"How high?"**

- B's follow shot: 4° to 30°, capped at 18°, or 24° to clear.
- B's action plans: 12° to 40° liking 20°, or 10° to 40° liking 14° when watching.
- The melee aim: 12° to 40°.
- Ranged 55°, area 80°.
- Stops: 10° to 28° liking 14°, up to 80° if nothing lower works.
- The shot finder for a cut: 20° to 80°, liking 30°.
- *Lower*: a threshold at 22.5°.

Three separate eases move the pitch between these at 15°/s, 15°/s and 20°/s, under the mover's own 20°/s ceiling. You've said high shots are unwelcome. Nothing in the code states that once. Each rule has its own idea of low.

**"Does this shot show these bodies?"** About seven tests, differing in whether other bodies count as blocking, how wide the bodies are taken to be (1×, 1.2×, 1.25×), how central the subject must be (0.45, 0.49, 0.6, or just in frame), and whether one hidden body is tolerated. The composer asks a version that ignores bodies entirely, because it's asking about a future where they haven't been placed. So the composer can promise the director a shot that the director then finds blocked. That's where the remaining cuts while watching come from: "a hit about to land on a target hidden behind its attacker".

**"Should this be a cut?"** B's rule, the director's rule, and three ways of suppressing B's. One helper refuses to *move* to a shot that would amount to a cut when a result is only upcoming, and then the director's cut goes there anyway ten ticks before the strike.

**"What shot was I on?"** B alone has about fourteen memories of a shot: where it is, where it's headed, the goal, the plan, the stood shot, the melee base, the melee target's shot, each earlier target's shot, the volley's, the walk's, the ended, the trailing, the framing. The director has about six more: the stop's, the hold's, the brace's, the pin's, its own, the last kept. The keep rules of the last two rounds each ask one or two of these.

**The two brains talk through flags.** The director can't tell B "the subject is these four bodies". It can only set switches on B before B runs and replace B's answer after: `Steady`, `Holding`, `Stopped`, `HeldOff`, `TurnPending`, `Together`, `Move`, `TravelCap`, `TurnCap`, `TurnTop`, `DriftSees`. Each was added to stop one specific thing B did that was wrong for Start Early. B, for its part, still plans a rail shot for every AI walk and a volley for every arrow as if it were alone, and the director then decides each tick whether to use it.

**Why the tapes can't be the oracle.** Each fix was written against a moment on a tape and tested by a number measured over that tape. Both are true of that fight. Neither says which behaviour was the *point*. So the next fix can't tell whether the rule it's bending was something you require or a side effect of a threshold. The code can't tell either. "The result must be seen as it strikes" and "a walkers' stop isn't taken past 60° round" are written the same way: an `if` with a comment citing a tick.

## 10. Opinion: how to group the modes

You listed eight situations: players controlled, enemies walking, enemies casting, enemies attacking, players controlled while enemies walk, reserves walking on, players casting, players attacking. I'd group them on two questions, in this order.

### First: who has the stick?

This is your own rule and it should stay the top split. The code has three states (Watch, Control, Hand). I'd split Control in two, since the contracts differ:

| State | When | The camera's contract |
| --- | --- | --- |
| **Mine, free** | Your turn, walking or standing, or in a menu | Third-person follow. Still when you're still. No cuts. |
| **Mine, aiming** | Any targeting state | Still except when the cursor changes. Entering shows a move. |
| **Watching** | No turn of yours open | Always in gentle motion. Results are the subject. No cuts if avoidable. |
| **Hand** | You're orbiting | Yours entirely. |

**Your own committed action** is the seam between the two. The code treats it as watching from a few ticks after you commit (section 3): your blow gets a result's stop and the drift like an enemy's would. The user's answer (Nov 28): it's a hybrid of control and watching. The camera needn't be still for it and needn't move for it. It should do whatever serves the next shot. That fits what is known at that moment, because the rules have just run ahead: how your action ends and what the enemies do next are both in the recording, so "the next shot" can be chosen then. One thing I haven't checked on a tape: for your own arrow or spell at range, the camera's release-and-hit cuts (section 5.5) are B's and still come from inside its own shot maker.

### Second: what shape is the action?

Within Watching, I'd stop grouping by who acts or what they do. An enemy, Sholeh under the AI, a reserve and your own committed action are the same thing to a camera. Every action in this game has the same arc: it starts somewhere (the *source*), something travels (the actor walks, or a missile or spell flies), and something lands somewhere (the *result*). The camera's job for any of them is one sentence: **be where it lands, by the time it lands, having shown how it got there.**

What changes the shot is the geometry of that arc:

| Shape | Examples | One shot or two |
| --- | --- | --- |
| **Close**: source and result within a few units, nothing travels far | a melee swing, a touch spell, a buff on a neighbour | One two-shot of both, side-on, orbiting. |
| **Approach**: the actor walks to the result | walk then strike; closing in with no strike; a reserve walking on; a flee | One shot, taken at the *destination*, that the walker comes into. The walk and the strike are one subject from the moment the walk is scheduled. |
| **Far**: the actor stays, something flies | an arrow, a thrown flask, a ranged spell | Either one shot in depth with the source small behind the target, or a release shot and then the result. A choice of grammar, made once. |
| **Many**: one action, several results at once | Fireball | One shot of all the results. The source if it fits. |

Then one rule for several actions overlapping in time. Their results are already at least a second apart, so the question is only whether they're at one place (one shot serves them in turn) or two (travel between). The composer already answers that and already leaves time for the travel.

And one more state, **the lull**: nothing scheduled, the rules still working out what's next, or everything played and your turn about to open. It needs its own answer because your rule forbids stillness there. Today that answer is spread over the quiet, the hold-off, the drift's blocked-push and a lingering stop.

### Your eight, mapped

| You listed | Becomes |
| --- | --- |
| Players controlled | Mine, free |
| Players casting, players attacking | Mine, aiming; then your committed action, an action like any other, free to hold or move as the next shot needs |
| Enemies attacking | Watching: close. Usually the end of an approach, so the same shot. |
| Enemies walking | Watching: approach |
| Enemies casting | Watching: close, far or many, by geometry |
| Reserves walking on | Watching: an approach with nobody at its end. You've said they're fine seen at a distance, so never a subject on their own unless it's the lull. |
| Players controlled and enemies walking | Mine, free. By the composer's rule those walkers can't reach you and have no strike coming, so they're scenery. I'd give them no camera move at all in your turn, or only one that costs nothing. You've said you're of two minds here. |
| (Players controlled and enemies attacking) | Doesn't occur. |

This isn't far from where the restructure was already heading. The handoff's own conclusion was that the walk and its strike must become "one subject with one shot from the moment it's scheduled". What I'm adding is that this is the general case, not a special one, and that the *grouping* should be decided by you before any more code is.

## 11. The rules (the user's, Nov 28)

The user read a draft of this list and corrected it. What follows is theirs, in their words. Every camera change is judged against it before any tape is, and it changes only on their word.

**Never broken.**

1. The stick is always relative to the camera.
2. No fast turns while I'm walking my character. A cut isn't as disastrous as you might think, but it's not ideal, and we'd have to create mitigations for it. Unintuitively, a cut is better than a turn that's too fast.
3. Every result is on-screen and not occluded when it strikes.
4. While I'm watching, the camera may never start at rest.
5. Entering targeting is entering a three-dimensional menu with no other physical indicators, and should behave like one. The camera should move moderately faster than usual to get into position, and target shots should stay consistent until the menu has been closed.

**Strong rules.**

6. The view has hard limits on yaw, broken only rarely by targeting.
7. A hard cut means a party member is now ready to be controlled; avoid cutting while watching.
8. A low shot is better than an aerial one. Wide aerial shots not pointing downwards are also nice.
9. A move is made once, until it ends.
10. My own committed action is neither control nor watching: the camera may hold or move, whichever serves the next shot.

**Preferences.**

11. Motion directs the eye to what happens next, not just "it's somewhere in frame".
12. The attacker is in the shot with the target.
13. I see an approach coming.
14. Slow camera movements vary.
15. Avoid flipping sides (the 180° rule).
16. A control shot is legible about what it's looking at.

**What the corrections change in the code.** The draft had been assembled from earlier notes, and four of its lines turned out not to be rules.

- *"When I stand still, the camera is still" is gone.* The user: the camera "doesn't necessarily have to come to a complete rest when the stick stops moving. It can take a long time to settle, 5+ seconds." So the follow shot's standing freeze (section 5.1) isn't required.
- *"A shot that still shows what it should is kept" is gone as a rule of its own.* "A move is made once" stays. Keeping a shot is then a cost (what it costs to move), weighed with everything else, and not a gate in front of everything else.
- *A cut while walking is allowed where the only other choice is a turn that's too fast.* B's "never cut while the player walks" was written as absolute (section 7, cuts). Mitigations are still to be designed, and they can only be on the camera's side, since rule 1 stands. My suggestion: a cut made while the player walks keeps its rotation close to the old one, so the stick means nearly the same thing after it.
- *The melee aim's entry rule now covers all targeting*, as a menu. That reaches the ranged aim's 55° shot too, which rule 8 also disfavours.

Open, asked of the user: rule 4 says "may never *start* at rest". Whether a watched shot that arrives moving may then settle decides how much of the drift's blocked-push machinery (section 7) is needed.

## 12. The user's design (Nov 28)

Written by the user after reading sections 1 to 10. These are their ideas, summarised; their words are quoted.

**B is not the backbone.** "B's shots are likely not going to be kept by the end of the project at all, and as such, we should not trust them to be the backbone of any camera decisionmaking." It's a better camera than the original, but its shot selection isn't what the user wants, and nothing it does is to be protected.

**Scored candidates, chained.** The present way of finding a goal shot works fairly well but "backs itself up into a corner and we end up with a situation where it's forced to do a 160 degree pan immediately". Instead, each shot wanted gets a handful of candidate shots, some of them random, and they're scored on:

- which actors are visible;
- actors hiding other actors;
- actors hidden by terrain;
- how much a given angle suits a given kind of attack;
- how easy it is to move from this shot into the next one, and into the ones after that. Done right, the camera gets a "rail" chained through every shot of a scene, up to the next player-controlled section.

**Following a party member.**

- *A nudge, not a magnet.* Shots shouldn't force the targeted enemy into the frame. The pull toward an enemy is "an adjustment that slides that way while the camera is already moving". With only a nudge at stake, the target cone can be wider.
- *The opening cut is where an enemy gets framed.* A hard cut into a new party member's turn is free to be aggressive about it. In particular, reserves spawn and "you'd never know because a new turn comes up not facing them". The original has that problem too.
- *The camera follows a point ahead of the character, not the character.* The point is on a smoothed, delayed leash. It moves ahead as they run, fully extended after about two seconds, and returns gently to their feet as they stop. It has a speed limit: on a quick reversal at full speed it can't swing round the character, so it stays where they were facing for a moment and then slides under their feet until it agrees with the new heading.
- *A long settle.* The camera needn't be at rest when the stick stops. Five seconds or more to settle is fine.
- *A pack is one target.* "If we're not looking at the far edge of a group of wolves, that's probably fine." As the character approaches, the target bends toward them, elastically, staying inside the pack's radius.

**Aiming a blow.** The ideal shot is 45° to 90° behind and to the side of the character, scoring best in the middle of that band. The entry should move more: "10 degrees is too small, 30-50 would probably be ideal." The camera's move is standing in for a menu and should feel like one. Once a shot is chosen for a target, it's that target's shot until the player backs out or attacks.

## 13. Opinion: how I'd build that

**The chain isn't expensive.** The user worried it was "walking straight into O^n". It isn't, because the cost of moving between two shots depends only on those two shots. With N shots wanted in a scene and K candidates for each, the best whole chain is a shortest path through N layers of K points: about N × K² comparisons. Six shots with 64 candidates each is some 25,000 small sums, once per replan. Looking any number of shots ahead costs the same.

**Most of the parts exist.** Every finder in the camera already scores a grid of candidates (`ShotFinder.Best` and `Planned`, `BeatShots.Find` and `FindStop`). B's plan for an AI's turn already charges for turning away from where the next player's shot will want to be, which is the chain, one link long. What's missing is one scorer in place of four, and the chain.

**The list in section 11 is the scorer's shape.** A never-broken rule makes a candidate invalid. A strong rule is a large cost. A preference is a small one. Then a change of taste is a change to one weight, and "which vibes are rules" is answered by which tier a line sits in.

**Five cautions.**

1. *Random, but from the battle's own dice.* A tape replays to the bit, and the composer's schedule depends on answers the director gives it, so a candidate set that differs between runs would change the fight. Seed the candidates from the action's index, or use a fixed scattered set that isn't a grid. Either gives what randomness is wanted for: not being stuck on 15° steps.
2. *Choose once per shot, not once per tick.* Fresh candidates every tick would bring the churn back. A chain is planned when the schedule grows, the shot the camera is on or heading for is always one of the candidates, and a shot already set off for is changed only if it has become invalid. That's rule 9.
3. *The chain is as long as the schedule.* A tenth of results are scheduled only as their stop begins (section 6). The plan should take what is recorded but not yet timed (who, whom, where) as a last soft link, and expect to be extended.
4. *Score each candidate at its own moment.* The recording knows where every body will be drawn on the tick a result strikes. Scoring there ends the disagreement in which the composer is promised a shot that a body then blocks (section 9).
5. *What a "shot wanted" is has to come first.* It's section 10's action arcs: a walk and the strike that ends it as one thing. That needs the composer to answer for scheduled walks, which it can cheaply (section 6).

**The follow camera is trek's.** A point ahead of the character on an eased leash, further out the longer they hold their course, coming home as they stop, is the reach the user designed for trek on Nov 21 (`EnhancedTrekCamera.Reach`), on the camera they call done. So the first thing to find out is whether a party member's free turn can be trek's camera, with the nudge toward a condensed pack and a low pitch laid over it, in place of `TurnShot` and its 45 tuning values.

**What this deletes when it's in.** B's turn shot with its cone, framings, swings, side steps and standing freeze. B's action plans, rail and volley while watching. The director's chain of keeps, its three finders, `Lower`, the draw-backs and the hold-off. Most of the flags between the two. What stays: the mover, the drift in some form, the lens and sight tests reduced to one, the composer.

**An order.**

1. *A dry run of the chain over the five tapes*, changing nothing in the game. At each moment, plan with only what the schedule held then, and print the chain beside what the camera did: the largest turn between consecutive shots, and how many transitions couldn't be made in the time there was. If the chain has no corners where the camera had them, the idea is proved before anything is replaced.
2. *Targeting as a menu.* Small, self-contained and felt at once. The user's numbers are specific enough to build from.
3. *The follow camera*, starting with whether trek's can be used.
4. *The chain takes over watching*, behind a `--battle-camera` switch so one tape can be replayed under both. B is left as it is for Camera: Enhanced with the original turns until the new camera can replace it there too.
