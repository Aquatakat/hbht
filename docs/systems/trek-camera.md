# The enhanced trek camera

The reference for the enhanced trek camera, Camera: Enhanced in trek: the user's rules, how the camera keeps them, its traps and its known limits, and how to measure it. The user signed it off as finished: a change here is a bug fix, and should leave the camera behaving as it does. Section 1 is the user's; the rest describes the code.

Under Camera: Original nothing changes: trek's camera is the original's follow camera ([cameras](cameras.md#the-follow-camera-cameramode0)). The aim is a camera nobody notices: calm, always moving a little, never stepped (the battle camera's cuts and swoops aren't its style).

**How it fits.** `FollowCamera` is left as it is, since the battle camera shares its insides. The enhanced camera, `EnhancedTrekCamera`, is a class of its own, stepped where `TrekLoop.Tick` would step `FollowCamera.Step`, unless a camera object holds the camera (`FollowCamera.Held`), when the follow camera's step runs as ever and does nothing. It writes the follow camera's `Position`, `Aim` and `LookXZ`, so the sky, the steering, the wanderers and the runtime read what they always did; the orbit's and anchor's calls (`StepPlayer`) still go to the follow camera, which only its own step reads. Whenever the follow camera isn't where it left it (a camera object, a conversation, trek coming back from a cut-scene or a battle, the style switched), it takes it up from there (`Adopt`: the aim its pivot) and glides on. A teleport and a fall's rescue call `FollowCamera.Arrive` and then `EnhancedTrekCamera.Arrive` (`TrekLoop.ArriveEnhanced`, section 9).

**The setting.** The options' Camera drives trek as well as battles and conversations (`SessionSettings.TrekCamera`, from `Settings.Camera`, `GameSession.Apply`), and `--camera original|enhanced` sets it for a run ([runtime](runtime.md)). The runtime plays `TrekCameraTuning`'s defaults and takes none of its numbers; every number is there, with what it means, and the headless tools take them by name (`TrekCameraTuning.Parse`, by reflection over the record; section 11). The F3 overlay shows the camera's state: the arm, the room, the yaw's error and allowed turn, the pan, the reach, the tilt and the slope's pitch.

**The battle's follow camera runs this class.** A party member's walk in a battle is followed by an `EnhancedTrekCamera` (`BattleFollow`, with `CameraTuning.FollowTrek()`'s numbers: the camera's `PlaceFixed` property and the tuning's `ReachPivot`, `ReachPanWalking`, `ReachInRange`, `WayFacingFull`, `DestinationTime`, `LensTurn` and a `StandFrom` of 360, all off in trek), [the battle camera](battle-camera.md#11-the-follow-camera). A change here moves it too: `StartEarlyTests` hold it.

## Contents

1. The rules
2. One motion
3. The situations
4. Where behind is
5. Reading the room
6. The spring arm
7. The look: the reach, the pan, the sight lean
8. Slopes
9. Arriving
10. The leans and sneaking
11. Measuring it
12. Traps
13. Known limits

## 1. The rules

In the user's words, and binding. Every motion of the camera answers to this list; a rule is never a prescription of one motion. A rule's number is its name, which the code and docs cite.

**Never broken.**

1. The stick is always relative to the camera.
2. The view never turns at an unreasonable speed while walking, and it never cuts. About 90 degrees per second is its fastest.
3. The camera stays in the bounds of the level, and my character is never obscured by a wall.
4. My hand on the camera takes the camera at once, the view I set is left alone until I've walked on for a moment.

**Strong rules.**

5. The camera should share a similar motion in most situations: its turn, tilt, height and distance start, carry on, and end as a single set of movements. Situations may or may not call for different types of motion. If they do, the change is gradual and unnoticeable.
6. Calm at shallow stick angles, decisive at wide ones. A few degrees off forward doesn't turn the view. A short weave or blip doesn't turn the camera wildly. 45 degrees off is answered decisively. Running at the lens, the camera comes around promptly.
7. The camera attempts to answer to where I'm going, not every step. A movement that's only erratic for a moment doesn't affect it, and jitter against a wall turns nothing.
8. When I stop, the camera stops with me, once. It fades out rather than coasting, braking hard, or slowing in multiple stages.
9. I can always see where I'm headed. The camera frames my destination. Around a bend, it attempts to show what's around it. Downhill it attempts to keep the skyline in the picture.
10. Turn first, shorten second. Where a wall is about to squeeze the camera, it finds somewhere there's room before it closes in on me, and it sees the squeeze coming instead of hitting the wall.
11. Every move fades in and fades out. Nothing is stepped: no jump in speed, no dead stop, no snap back.
12. A view I didn't choose (arrival in the map, the end of a conversation, an authored camera letting go) holds until I walk, then returns to the normal camera in one swing, chosen once.
13. Arriving in the map, my character is in sight from the first frame, and from behind when there's room. Close against a wall is fine.

**Preferences.**

14. Standing, I'm in the middle of the frame. A thing the view already frames doesn't draw a pan.
15. Standing a while, the view comes around behind the way I'm facing if it has the room to.
16. In a tight corridor, the camera attempts to sit in the grooves: steady behind me, not hunting from side to side (rules 7 and 9).
17. When there's no room behind me, the camera goes up and over rather than close on my back.
18. Nudges are slight. Toward something I could use or something hunting me, the view leans and never turns, and nothing already in frame draws one.
19. Sneaking past something that hunts, the camera shows it beyond me, and holds that until sneaking ends.
20. The camera passes over low furniture rather than being stopped by it. Where a small room leaves it nowhere good to be, awkward is acceptable.
21. An authored camera's shot is kept as authored, and the camera glides on from it when let go.

### What the user has said a rule means

Their words from the recordings and their asks, under the rule each explains.

**Rule 1.** Of the stick under any camera (Nov 14): "A player will instinctively move the stick the correct direction regardless of where the camera is or how it's moving, unless it's whipping around at an unreasonable speed. Changing it breaks the contract players have between cameras and 3D games".

**Rule 3.** Of the swing through Port Saiid E01's passage: the camera would "clip right into Alaron".

**Rule 5.** Of the camera that followed by a leash, a pan and the approach at once: "it feels very sproingy... the sheer volume of movement feels disorienting". Of coming to rest: "it feels like two systems are slowing the camera down at two different rates".

**Rule 6.** Of the same camera: "too slow when doing a wide movement (say 45 degrees off forward) and now too fast when doing a shallow movement (say 5 degrees off forward)". Of a turn whose speed fell at once as the stick eased back: it "locked into an angle".

**Rule 7.** "if an erratic movement is only an erratic movement for a few couple ms it probably shouldn't affect the camera that much". Of the pan weaving on a straight road: "moving to the left and then the right when I'm just running in a straight line".

**Rule 8.** Of the view turning on after he stood: "a weird little jello movement"; of the stop: "the bit of a jerky stop"; and once the stop was one motion, "The deceleration when the camera comes to a stop after Alaron has stopped moving feels a tad abrupt".

**Rule 9.** Of a descent: "the goal of a camera is to frame your ultimate destination. It's difficult to figure out what that actually is, but you can figure out what it definitely isn't, and it definitely isn't that ground in front of me." Of a wall-ahead rule in M05's hallway: "leaving the destination of the hallway completely invisible until we're past the halfway mark". Of a stick held at a fixed angle: "no idea what's in front of me until I stop". The reach, as they designed it (Nov 21): "Standing still, it sits right on him. Walking, it extends outwards from him a bit. Running, it extends outward from him further. Running in a straight line for longer, it extends further still. If he begins to turn, it comes back closer to him and turns into an arc. Then the camera attempts to frame both Alaron and the calculated position." Round a hill: "I'd guess my lookahead calculated point is occluded by the hill to the left. Walking around this mountain would be flawless if the camera were shifted around Alaron so that we could see where it landed." In a bend in Port Saiid: "it really feels like we could pull out and away so that we can see". And of the camera once it had the reach: "I can always see where Alaron is headed, and the camera doesn't feel too fast".

**Rule 10.** In Port Saiid's E01 cave: "allow the camera to move into a non-ideal clamped angle in order to avoid obstacles". Round GwerniaCastle G01's table: "if we're going to collide with collision, allow the camera to move and follow a little quicker in order to avoid it". And of the arm: "pre-plan and try to pull the camera in to avoid hard hits on walls".

**Rule 11.** Of the first follow (Nov 14): it "ended kind of abruptly before it finished rotating". After a stop: "disorienting when the camera kind of snaps back to Alaron after he comes to rest". Down a winding hallway: "a tad more smoothing on each adjustment". Of a settle: "where the camera swings to settle behind Alaron as he moves, just needs a tad more deceleration right at the end".

**Rule 12.** The unchosen view's swing at 180° a second was "too strong".

**Rule 13.** Of an arrival behind him lifted over his head: it "works better gameplay wise but it's poor as a framing device", and "you can immediately feel why they went with facing Alaron". Then: "if we get something that's pinned to the inside of the wall at closer than ideal, we just take it and let the camera start butted up against an interior wall".

**Rule 19.** Sneaking's framing is "about right", and "it's hard to say when the sneak leash should let go of the camera... not a bad idea to let the player decide that by stopping their sneak".

**Rule 20.** Beside GwerniaCastle I05's bunk beds the camera would "zoom in super close to get around the bed": the awkward small room the rule accepts.

## 2. One motion

Every eased quantity of the camera moves one way (rules 5, 8 and 11), `Eased`: the yaw, the pitch, the arm, the draw, and the place's length and pitch. Whatever is steering one gives it a goal and limits (`EasedLimits`: speed, accel, brake, jerk and fade) and nothing else, so a situation changes what a channel is asked and how fast it may go, never the shape of its motion, and nothing that uses one has a smoother of its own.

**A tick.** The speed it wants is toward the goal, the limit at most, and near the goal no more than lands on it (`Landing`, critically damped at the end). Its speed then closes on the speed wanted (`StepSpeed`, the tick's inner step, which `Step` and `StepBy` call):

- **Rising**, as fast as the accel and the jerk allow. A rise that faded too would be a delay between the stick and the view, and the stick, being the camera's (rule 1), feeds that back into his arc.
- **Falling**, as a first-order fade within the brake, so a limit that drops, a goal that jumps and a stop all fade out and none is a dead stop.
- **Turned back**, the brake takes it only to rest; from there it's a rise, with the acceleration it carries cut to the limit that applies now.

`Step` takes a goal and `StepBy` a signed distance (the yaw, whose way round is the caller's to say); `lead` is the goal's own speed where it's known, so a goal that glides is ridden rather than trailed. `EasedLimits.Landing` is the limits under which something already moving lands on its goal slowing all the way: a settle carried on as the stick lets go.

**The yaw** (`StepYaw`). The goal is worked out first (sections 3 and 4); then what the yaw may do this tick is worked out once, in `YawLimits`, from the follow's curve (section 4), what may raise it (a lean, urgency, an unchosen view's swing, sneaking), how far he's really going (rule 7), and what may hold it down; and stepped. A Stop with no carry steps the yaw with no goal under `StopBrake`, fading over `StopFade`: it stops with him, once (rule 8). `TurnFade` sets how fast the trail lands on a goal that itself moves with the view (a lean, the stick held), so it isn't the place to lengthen the trail's tail: longer, a walker holding forward took C15's dead end.

**The boom's fit is one move.** The room about him at the place's own pitch drives one `Eased`, the draw (toward `DrawGoal`). Closeness, which the lift and the raised pitch both go by (section 6), has no clock of its own: at rest it's a smooth function of the draw over its last 2 (`CloseAt`), and while the draw moves it closes, each tick, the same share of its way as the draw does (`StepClose`). So leaving a tight place the pivot's height and the tilt begin, run and end with the arm, and the eye keeps its height over him instead of dropping onto his back and climbing again. The lift is added to the pivot after its spring (`StepPivot`, then `Lifted`). A cut rests the draw and closeness together (`RestDraw`).

**The arm** (`Fit`) comes in ahead of a wall quickly and goes out slowly (`ArmIn`, `ArmOut`). Still moving in with nothing left to come in for, it takes the outward fade within the inward brake (`Toward`), so the move in fades out rather than stopping dead or coasting on. The backstop (section 6) is the one thing that isn't eased.

**The place.** A change of place (outdoors to an interior, sneaking's longer boom) eases the boom's length and pitch as two more `Eased`.

## 3. The situations

What has the yaw is one of six states (`TrekCameraState`, public as `State`). Each is entered in one place (`Enter`), decides there what it decides once, and hands the yaw's one `Eased` a goal and limits; nothing else switches the yaw's motion. Sneaking isn't a state: its weight blends every state's goal and speed toward its own but his hand's (section 10). The log's `state` names it, and `hands` is its index with bits for what else has a say (`CameraLog`; `hands.py` counts its changes).

| State | Entered | Goal | Limits | Left |
| --- | --- | --- | --- | --- |
| **Hand** (rule 4) | the tick he turns the camera, from any state | none: his turn moves the yaw at once and rests it | speed nothing | when `InputWait` has passed since his last turn: to Hold |
| **Hold** (rules 4, 12, 13, 21) | an arrival, a view taken up from elsewhere (`Adopt`, `TakeUp`), or his hand's wait up | none: the view holds | speed nothing | as he walks: to Swing if the view is one he didn't choose and more than `UnchosenSwing` off behind where he's going, else to Trail |
| **Swing** (rule 12) | from Hold, an unchosen view far off | behind where he's going, as Trail's | the follow's, at least `TightTurn` by a ramp of how far off, the tight rates; no urgency or wedge | within `SwingDone` of the goal, or his travel turned more than `SwingOwn` from where the swing was going (his own turn): to Trail, its way round kept; he stops: to Stop |
| **Trail** (rules 6, 7, 9, 10) | he walks from Hold, Stop or Stand, or a swing ends | behind where he's going (section 4), with the leans, the wedge, the whiskers and the sight lean | the follow's curve and everything section 2 lists; a turn more than `TurnFrom` off keeps its way round | he stops: to Stop |
| **Stop** (rule 8) | the stick lets go, or it's held and his travel has died (pressed into a wall) | carried on: behind the way he faced as it began; otherwise none | carried on: the even slowing from the speed it had (`EasedLimits.Landing`); otherwise speed nothing, at `StopBrake`, fading over `StopFade` | at rest (under `RestSpeed`) for `StandWait`: to Stand; he walks: to Trail |
| **Stand** (rules 14, 15) | from Stop | settling: behind the way he faced as it began; otherwise where his travel last put the goal, leans and all | settling: the follow's curve within `StandTurn`; otherwise the follow's curve by as much as the whiskers push | he walks: to Trail |

**A Stop decides once.** It carries on only where the yaw is turning faster than `StopTurning` as it's entered, behind the way he faces is that way round (near a half turn, `HalfTurn`, either way is), more than `StandFrom` round, and the boom keeps its room all along that way (`LeastAlong`). Otherwise it comes to rest. Either way it's one motion that only slows (rule 8): the view never turns back, never starts a new move, and the look's pan comes home in step with a carry (section 7). The carry's goal and limits are fixed as it begins.

**A Stand decides once.** Where behind the way he faces is more than `StandFrom` round the short way and the boom keeps its room along it, the view comes round there (rule 15, "if it has the room to"): a settle, which the look turns with. Otherwise it rests toward where his travel last put the goal, which with his back to a wall the whiskers turn (section 5). A battle's follow camera sets `StandFrom` 360, so its Stands never settle.

**The goal while he stands** is where his travel last put it, leans and all, in trek as in a battle: dropping the leans at the stop stepped the goal by a few degrees. With the destination on (a battle's), the goal stays where it was from the tick the stick lets go; with it off, it follows his eased way while that still runs on.

**Rule 2 is applied once**, where the limits are made: whatever raises the yaw's speed, it's never over `TurnMost`. The one exception is a run at the lens's allowance (`LensTurn`), a battle's follow camera's under the battle camera's own rule 2, off in trek.

## 4. Where behind is

**Behind where he's going.** The goal is behind his way, his travel eased over `WayEase`, or under `WayFacingFull` blended toward his facing (`WayOf`); not on into his turn by how fast he's turning, since the stick, being the camera's, would keep him turning. With the destination on (a battle's follow camera, `DestinationTime`), behind the bearing to a point ahead along his way instead, a share of the way from the yaw by how surely he's going there (`Destination`). Then the leans (section 10), the sight lean (section 7), the wedge and the whiskers (section 5) move it.

**The way round** (`KeepRound`, `ChooseRound`). A goal more than `TurnFrom` off is a turn, and its way round is chosen once and kept until the view is within `TurnDone` of the goal, he stops, or that way would take more than `TurnFurthest`: then the short way, kept in its turn. It's applied to the bearing's error before the destination's pull scales it, so a pull short of whole can't lose it. One chooser, for a Trail's turns and a Swing's:

- the shorter way, or near a half turn the way the yaw is already turning;
- with the place's length all along that way, that's the way: on open ground a turn back is the follow, tick for tick;
- otherwise the way whose least room along its arc (`Arc`, from the room's one reading, section 5), plus `TurnBias` each for being the shorter and for being the way it's turning, is greater. So backed against a door, the swing goes round the open side.

A Stop's carry and a Stand's settle choose their own way as they're entered (section 3). A turn whose way round loses room has no tuck: the arm's look ahead draws it in for the room the turn is about to lose, and urgency quickens the turn where turning keeps the length.

**The follow's curve** (`Follow`, rule 6) is how fast the view comes round for a goal so far off: nothing within `TurnDead`, `TurnMost` from `TurnFull`, and a power curve between, so shallow angles stay slow. With the stick the camera's, how far off the goal is, is how far off forward he's holding it. It's scaled by `Conviction`, how far he has really gone lately (rule 7: a jitter against a wall turns nothing).

## 5. Reading the room

**One reading a tick** (`RoomRing`). After the pivot has moved and before the yaw steps (`ReadRoom`), the camera takes one reading of the room about the pivot: how far the boom is free (`Free`, section 6) at the place's own pitch and length at 72 bearings round, counted from the boom's yaw, from the pivot now and from where it's going over the arm's look ahead (`PivotAhead`). A bearing is swept the first time a reader asks for it in the tick, and between bearings the room is interpolated, so every reader sees one continuous room. It asks `At(yaw)`, the room at a bearing (with `ahead`, the less of now and ahead), and `Least(from, side, span)`, the least room along an arc that way round.

| Reader | Asks |
| --- | --- |
| `JudgeRoom` (`Room`, which the tight swing goes by) | `At` square to the yaw either side, now; the less of their mean and the boom's own free length |
| The whiskers (`StepWhiskers`), standing | `At` the goal and out to 120° either side, now, every other tick; nothing while he walks |
| The wedge (`StepWedge`), walking | `At` behind his travel and out to 40° either side, its opening's edge found finely between, now and ahead |
| Urgency (`StepUrgency`) | `At` the goal and up to 60° round toward it, now |
| The chooser (`ChooseRound`, `Arc`) | `Least` along each way round, now and ahead |
| A Stop's carry and a Stand's settle (`LeastAlong`) | `Least` along its way round, now |

Two readings of room aren't the ring's. The arm's look ahead (`Envelope`, section 6) asks where the boom itself will be, along its own pitch, with the yaw, the pitch and the pivot all moving: one path, not a room about one pivot, and the ring's place's pitch would misread a boom raised in close quarters. And the draw's room (`_freeLevel`) and the arm's own (`_free`) are each one sweep along the boom as it is after the yaw has stepped, which the fit needs exactly.

The wedge, the whiskers, urgency, the tight swing by room and the chooser's room each earned their place by switching it off against the recordings and the censuses; a tuck of the arm for a turn's lost room was taken out the same way. The settle's room test is rule 15's own.

## 6. The spring arm

The boom turns about a pivot over his sphere's centre (`Height`, the original's aim). The arm is the boom's length (the place's, drawn out by the look, section 7) or the room along it, whichever is shorter. Every measure of room, the arm, its look ahead, the arrival search, the sight test and the room the yaw reads, goes through one test, `Free`.

**What `Free` sweeps.** A sphere (`Radius`) out from the pivot, stopping `Margin` short:

- **Collision from either side** (`SpherePhysics.SweepEitherSide`, one sweep that turns each triangle to face it; passable and see-through triangles left out). Collision's triangles are one-sided, so a sweep that honoured their facing passed walls from behind; two one-sided sweeps aren't the same.
- **A thin ray along its middle**: the sphere's sweep meets faces only, so a corner or an edge could slip between.
- **The drawn world's solid surfaces** where the host supplies them (`VisibleWorld.RaycastSolid`), since interiors' collision has almost no ceilings. Surfaces that absorb the ray don't count: M05's light shafts lie across its hallway at head height and would stop every ray. A drawn surface met at a slant is kept the sphere's radius off square to it. An opaque surface whose texture scrolls (lava, a glow, `DrawnTriangle.Scrolls`) stops it; translucent scrolling ones (water, the light shafts) pass.

The camera is never outside the room, outdoors too: the original's follow camera has no wall avoidance outdoors. Collision can't be left to the drawn world alone: in E01's cave that cut the arm far more.

**In at once at the backstop.** A wall nearer than the camera, which the look ahead didn't see coming (a body walking in, a door), takes the arm in to it at once (`Fit`), so the camera is never past a wall. Each such pull counts in `Cuts`, the rig's measure of what the look ahead missed. Its shortest is nothing, not a token length: a camera kept a little out from a pivot pressed to a door frame sat in it.

**The look ahead** (`Envelope`; rule 10). The arm rides the least room at eight points over where the boom is going: the yaw over the next moment of its turn (`ArmTurnLookahead`; in a swing at `TightTurn`, while urgent toward `TurnMost`, so it doesn't draw in for a wall the turn is about to clear), the pitch where its speed takes it, and the pivot over `ArmLookahead` at its own speed, **straight on**, not along his arc. The pivot's look ahead (`PivotAhead`) goes only in proportion as he really travels, only while the stick moves him, and stops short of a wall in its way. While he stands, the arm's goal is the most room found over `ArmConfirm`, so a dip of a few ticks doesn't drive it; walking, it's each tick's, since a wall the look ahead sees while he walks is coming.

**Close quarters** (rule 17). As the room about him at the place's own pitch (`_freeLevel`: the walls, not a ceiling over a raised boom) falls under `CloseFloor` (or the boom's length if shorter), the boom parts from him by height, not by pitching down: the pivot rises over his head (`CloseLift`), kept under the drawn ceiling and the collision's, and the pitch rises (`ClosePitch`) but is capped so the way ahead at head height stays inside the top of the runtime's 45°-high lens (`SightCap`). A ceiling nearer than the walls brings the pitch back down. With the arm at nothing he sits at the bottom of the frame; the aim is the pivot, or a unit ahead of the eye when the arm is shorter than that, so the look never degenerates. A camera held further out than the boom (an authored point, a view taken up) isn't in close quarters until the arm has come in.

**The furniture rule** (rule 20; `Furniture`, `Bare`). The boom, and every measure of room with it (all through `Free`, and the arrival's sight line in `Sees`), passes a collision triangle that is:

- a wall;
- **bare**: nothing solid drawn just across it at its middle or toward its top corners (a table's collision box rises well over the drawn table; a room's wall is drawn to its top), cached per triangle;
- whose top is under the lens by `FurnitureClear`, the lens's height taken at the place's own length and pitch, so the decision doesn't change as the pitch settles or the arm moves;
- and only where the camera's place beyond is over ground, so a low bare barrier at a ledge or a balcony still stops it.

Drawn-backed walls and tall bare walls (cave gaps, world-edge barriers) stop the boom as any collision does. It's for GwerniaCastle G01's table: a hollow ring of "player and camera" collision walls over the floor, round a drawn table lower than them, so the boom was cut by collision over a table one could see over. The original's interiors' camera sweeps against that collision and would collide with it too ([cameras](cameras.md#the-interiors-camera-cameramode1)).

## 7. The look: the reach, the pan, the sight lean

The boom is where the camera is; the look is what it shows: the boom's own look back along it, panned (`_pan`) and tilted (section 8) off it (`Write`). The stick is read along the look (rule 1), so whatever pans the look turns his travel with it.

**The reach** (`EnhancedTrekCamera.Reach.cs`; rule 9, the user's design above). A point along where he's going, which the look frames with him.

- **The path ahead** is from his trajectory alone: his eased speed, his way's direction and its turn rate. His speed is eased again (`ReachTurnEase`), since his steps come a 30 fps frame at a time and the arc's curvature would take their ripple into the look. The reach's arc is from slow averages (`ReachSteadyEase`), so a weave or a tap doesn't swing it. `PathAhead` is the quick arc, for the tests.
- **Steadiness** (`Steady`) grows while his turn rate stays near its slow average and falls past it and as he stops. A held turn (a ring round a tree) is as steady as a straight road; beginning a turn, a tap or a weave leaves it near nothing.
- **How far** along the arc grows with his speed and his steadiness, no further round than `ReachArc` of his turn, times `Conviction`, so a tap reaches hardly anywhere; only while the stick moves him and the camera isn't waiting on the player's turn. One critically damped state, with its own times out, in and home.
- **Walls.** The arc is swept against what stops him walking (`SpherePhysics.SweepBarriers`), and the point never goes past a wall.

**The pan** (`StepLook`). The look is panned toward the point (taken as far from the pivot as it is from his head, so a pivot still gliding over him doesn't pan it) by `PanCurve` of the angle between the pivot and it seen from the eye: nothing within `ReachPanDead` (rule 14, a point the frame already holds draws nothing), a share of it (`ReachShare`) beyond, capped (`ReachPanMost`), with capped speed and acceleration. Uncapped, the pan turned the C15 bend twice as sharply as the original; with no dead zone, it wove on a straight road. The view's whole turn, boom and pan, stays within `TurnMost`: the pan gives way.

- **The draw-out.** The boom is longer by a share of `ReachLength` as the pan is of its most, at once, so the two move together.
- **A lean takes the pan away**, by a smoothstep of the leans' sum: the lean shows where the way goes, and a pan toward his trajectory pulled the look back off a forest path's bend and a forward-holder with it. Sneaking's weight takes it away as well, and the player's own turn holds it.
- **After the stick lets go** the reach comes home and the pan with it, and the look turns back at most once, slowly (`ReachBack`). While the boom still turns the way it was going, the pan gives way so the look holds; where a Stop's carry goes on behind the way he faces, the pan comes home in step with it, taking its share of each tick's turn (`_carried`), so both end together and the look slows once. A settle from rest is a motion of its own, the look turning with the boom.

**The sight lean** (`EnhancedTrekCamera.Sight.cs`; rule 9, round a hill). A lean of the yaw's goal beside the bend's and the nudges: a slow closed loop on the eye, with hysteresis.

- **Asked** outdoors only, while the stick moves him with the view the camera's own, not sneaking, with the reach out far enough (`SightReach`) and him turning (`SightBend`); its side is the bend's outside, taken as it starts and kept while it's out.
- **Every fourth tick** it tests the lens's sight of the reach's point against collision (`ReachHidden`). Hidden for `SightWait` (a trunk or a post going by doesn't start it) and seen from a place further round, scanned outward, it grows. Seen, and still seen from `SightInside` further in, it comes back. Otherwise it holds. It has its own capped motion, to at most `SightBound`, and comes home the same way when not asked.
- **How the yaw answers it.** The follow sees the whole error, lean and all, so in a steady bend the eye goes out by as much as it leans; a lean the curve didn't see would leave the eye where it was, whatever the lean. Instead the yaw turns no faster than the rest of the error asks plus `SightTurn`.
- **The pan and the sight lean aren't summed**: the pan is read from where the eye is, so as the lean takes the eye outward the reach's angle shrinks and the pan gives way by itself.

Round a tight bend of a hill the point can stay hidden whatever the numbers, behind the hill from anywhere the boom can be; what the lean buys there is the view turned further into the bend.

## 8. Slopes

`EnhancedTrekCamera.Slope.cs` (rule 9, downhill).

- **The slope he's on** is how he climbs as he goes, averaged with the ground's from under him to a little ahead of his travel (`SlopeAhead`, `GroundSlope`) where a probe finds both and they agree: on the Lighthouse's winding stair the point ahead of his travel is off the stair, and the probe alone gave nothing. Only while he travels.
- **How open the way ahead is**: swept level at head height every fourth tick, from closed (`TiltNear`) to open (`TiltFar`).
- **Going up**, the boom's pitch lowers by part of the slope and the look tilts up.
- **Going down in the open**, the boom lowers instead of the look tilting down, but no lower than keeps the camera over the ground behind him (`GroundClear`): the camera rests toward the slope behind him and looks out over it, the bottom of the slope and the skyline in the frame. A look tilted down there put the horizon off the top of the screen.
- **Going down closed in** (a stairwell), the boom rises and the look tilts down the stair. Between open and closed, both by the openness. The tilt is scaled by `Conviction`.
- **Standing**, both keep to where his last steps put them: he's on the slope still. A pitch easing back to the place's and a tilt left frozen made a kink in the look at every stop on a slope, and a tilt easing back raised the look sharply as he stopped on a stair.

## 9. Arriving

`EnhancedTrekCamera.Arrive`, from `TrekLoop.ArriveEnhanced` after the follow camera's own arrival. It's placed on a cut (rules 13 and 21), so choosing among angles doesn't break the rule against stepped re-framing. Arriving forgets his travel, the look and the reach, and sets the place's length and pitch at once.

**A teleporter's own camera point** is an authored frame and is kept, its arm pulled in only if a wall is nearer, wherever it frames him: his chest in sight (`Sees`) and within the look (`Framed`). Many points are only where the original's follow camera starts from, at his feet or under his head, which it leaves the next tick (`Camera::Mode0` turns from there at once); a point that doesn't show him takes the arrival frame instead. Camera objects hold the camera as before (`FollowCamera.Held`).

**The arrival search** (`PlaceArrival`, rule 13). Round from behind him a step at a time, in three bands: rear (`RearBand`), side (`SideBand`), and front. Each band is tried first at the place's own length (but for `ArrivalShortfall`) and then close, against the wall, with at least `CloseFloor` of arm and his chest well inside the lens, before the next band; within a band nearest behind first, and of the two sides the longer arm. The arm is judged from above his head before any lift, and his chest must be in sight from the place both before and after the lift. With nothing in any band, the seen angle with the longest arm; with even that under `ArrivalShortest` of the length (a closet), behind him lifted over his head. Each candidate is placed whole (`PlaceFitted`), so a close frame starts with its lift.

**A fall's rescue** isn't a door (`door: false`) and goes behind him, the way he was walking, fitted: framed like a door beside a body pressed into a corner, it turned a walker holding forward along the new frame.

**`TrekArrival`** (`EnhancedTrekCamera.Arrival`) says how it was framed (`TrekArrivalKind`: behind, side, front three-quarter, front, lifted, authored), the angle off behind him, the arm, whether it reached the length, and whether it's a close frame. The census reads it.

**The view holds until he walks** (rule 12). An arrival, an authored shot let go and any view taken up from elsewhere (`Adopt`) is unchosen. Only the stick moving him is travel (`Step`'s `walking`, from `TrekLoop`): a teleport's set-down, the push out of a wall after it, a fall's rescue or a wanderer's shove isn't, so standing after an arrival nothing turns. How the swing behind him goes once he walks is section 3's.

## 10. The leans and sneaking

**The leans** (`ITrekCameraLean`, `EnhancedTrekCamera.Leans`) move the yaw's goal, each within its own bound and all within `LeanBound`, and the view comes round to them directly (`LeanFollow`), being eased already: through the follow's curve alone a walker holding forward ran into C15's trees. A lean on the look's pan instead left him off the middle of the view. They're asked only while he travels and the camera isn't waiting on the player's own turn, and scaled away by sneaking's weight; not asked for a quarter of a second, a lean starts again from nothing. As he stands they stay in the goal his travel last gave (section 3). Trek wires them in `TrekLoop.WireEnhancedCamera`: the walls, the wanderers, A's choice and the Sneak button.

**The path's bend** (`PathBendLean`; rules 9 and 16). Every other tick, a fan of level sphere sweeps from his sphere's centre over his travel, against what stops him walking (`SpherePhysics.SweepBarriers`: either side, every triangle that isn't ground to him by the movement's own rule, `ModernRules.Ground`, nor a ceiling, and the see-through invisible walls with them). Not `SweepWalls`, the eye's sweep, which reads neither an invisible wall nor a bank of collision shallower than a wall, which between them bind much of an open path (C14's pond).

- The open heading is the mean of the fan's directions weighed by the square of each one's free share, so it turns continuously as the trees go by.
- The lean is its angle off his travel, scaled by how blocked straight ahead is, by **the middle sweep alone** (the side sweeps meet a wall he runs alongside, which would lean all along any wall), so a straight road or a corridor walked along its axis gets none. Up against the wall it fades again: leaning there wheeled him round along the wall, view and stick turning together.
- It's bounded (`BendBound`) and eased, with capped speed and acceleration, so the lean and the pan's gate on it don't move bang-bang.

In Overworld C15 the tree walls are vertical surface-1 triangles and the path flat grass, so the sweeps tell them apart, and holding forward follows the path round C15's bends.

**Nudges** (`NudgeLean`; rule 18). Toward what A would use if it reached `NudgeReach` (`MapObjectUse.Reach` with `farther`: every object of his chunk whose kind's test passes but for the distance, weighed by A's own score over the whole chunk, with the nearest npc's body as A's body), and toward the nearest hunter within `HunterReach`.

- Each leans by its bearing off his travel times a weight that fades with distance, with nearness to him, with the square of the bearing's cosine (so nothing beside or behind him counts and it never turns the camera round), and with how far outside the frame's middle it is (`NudgeFrame`): what the view shows already draws no turn.
- A hunter's nudge gives only `HunterShare` of its lean: the stick steers by the look, nudges and all (the user ruled out reading it with the nudges taken out, rule 1), so a whole one drew a walker holding forward toward the hunter.
- The sum is bounded (`NudgeBound`) and eased; it lets go while he sneaks. Something passed to the side gives only a few degrees, on purpose.

**Sneaking** (`SneakFraming`; rule 19). While Sneak is held and a hunter (a wanderer that hunts and isn't calmed) is within its watch (its wanderers record's `notice.watch` times its perception), the framing holds that hunter, changing only for one clearly nearer (`SneakSwitch`). A hunter it holds it keeps however far he sneaks from it, past its watch, until Sneak is let go or the wanderer is gone: the user's choice. Its weight rises and falls smoothly (`SneakIn`, `SneakOut`). By the weight, the yaw's goal goes toward straight away from the hunter, standing or moving, so the hunter is in the frame beyond him; the boom is longer and higher (`SneakLength`, `SneakPitch`); the leans and the pan let go; and the yaw's limits blend toward sneaking's own. The player's turn still holds the camera for its `InputWait`.

**After a conversation** (rule 12). The enhanced conversation camera ([cameras](cameras.md#the-enhanced-conversation-camera-camera-enhanced)) takes the camera from camera objects until the talk ends. The end of a directed conversation cuts back to the camera's place and aim as the talk began (`TrekLoop`'s `_beforeTalk`), which the trek camera, or the camera object, takes up as it left it: on Port Saiid's piers the rooms' camera objects move only their aim, and taking up from the last shot's place, over his shoulder, swung the view round him as he walked off. `ConversationEndCameraTests` holds it over talkers in every map set.

## 11. Measuring it

Every tool runs headless over the installed plugins, under either camera; `camera measure` and `camera replay` take the enhanced camera's numbers by name.

**The trace** (`CameraTrace` over `CameraWalk.Standard`; `hbht camera trace [original|enhanced]`; `TrekCameraTraceTests`). Fixed walks with Alaron's actor's root motion and the original's movement: through I07's teleporter into GwerniaCastle M05 and down its hallway, from the Overworld's M06 into I07, and along C15's forest path into its bend. Per walk, under each camera: how often the view ahead is blocked, the boom is past a wall, he's hidden or his front shows; the turn and its change; and the way ahead in frame (`CameraTrace.AheadInFrame`). The tests hold the original's trace tick for tick by a checksum, a guard that the original camera is untouched by work on this one.

**The arrival census** (`CameraCensus`; `hbht camera census`). Every teleporter in the plugins arrived through for 3 s under each camera, with three walkers (`CameraStick`): steering correctly into the room, the same after half a second at rest, and the stick held up from the first tick whatever the camera does. Arrivals a camera object takes are skipped. Its columns say how the arrival framed him, whether he went in, how soon the view came round, and how fast it turned; the census lists the few arrivals that don't see him.

**Tight places** (`CameraTour`, `CameraFeel`). `CameraTour` plans a player's walk round a place (the walkable floor from where he arrives, a route along the middle of the passages to its far places and back, stopping at each; `CameraTour.Around` circles a point), and `CameraTrace.Run(…, tour: true)` walks it steering correctly in the camera's frame. `CameraFeel` sums what a player would feel over a run: backstop cuts a minute, the camera's peak acceleration, and of the ticks he stands, the share he's out of the frame or the arm close. "Excursions" across the rig are the arm falling sharply within half a second.

**The measure walks** (`TrekWalkMeasures` over `MeasureWalk.Standard`; `hbht camera measure [<walk>]`; `TrekCameraMeasureTests`). Walks along C15's bends, over open ground and a slope, past a hunter sneaking, past a container and an npc, and down G01's street, "forward" holding the stick forward alone and the rest steered along their path by the stick read along the look. It's the tool for what a player would steer differently under a changed camera, which a replay can't show.

**The recordings** ([recordings](recordings.md)). The user's play under `--record`, replayed headless with `hbht camera replay <recording> --same-path --log-as <name> [--trek-camera enhanced,Name=value,…]`: his stick is turned by the look the recording's camera had each tick, so he walks the path he walked and only the camera differs, its camera log written beside the tape. A same-path replay holds him to the path only where no wanderer's walk reads the camera. Over those logs, the scripts in `tools/camera/` (each one's docstring says what it reads):

- `trek_measures.py <log name>…`: the trek camera's measures side by side.
- `trek_response.py <folder prefix> <log name>…`: the view's turn toward his travel by how far off it his travel is, rule 6's measure, and turns back a minute.
- `trek_series.py <recording> <from> <to> <step> <log name>…`: a stretch tick by tick.
- `hands.py <log name>…`: the camera changing hands: how the boom's channels move together leaving a tight place, the yaw's corners and steps and how near they fall to a change of the log's `hands`, and the arm's stalls. It reads the logs through `camlog.py`, which caches each as `.npz` beside it.

## 12. Traps

What a change can break without meaning to.

- **A stop is read from the tick the stick lets go** (`walking`), not from his eased travel, which outlasts the stick and kept the old lead alive, reversing the look in most turning stops. Likewise a settle that has taken its goal isn't overridden by his eased travel, which trails his facing through a bend.
- **Only the stick's movement is travel.** A teleport's set-down, the push out of a wall after it, a fall's rescue and a wanderer's shove aren't: read as travel, a set-down wheeled the view round behind him though he never moved.
- **His travel eases slowly** (a small share of the gap a tick): a body pressed into a wall jitters, and a quicker ease read that as travel and turned the yaw, and the stick with it, round and round. For the same reason the pivot's speed and change are capped.
- **Nothing leads the yaw's goal by his turning.** The boom's error is the stick's angle plus the pan, so a goal led by his turn rate is a loop with gain over one through the curve's slope: a held stick runs away. The reach pans the look within its cap instead.
- **A lean the curve can't see doesn't move the eye.** The follow must see the whole error; bound the rate a lean adds instead (`SightTurn`).
- **The yaw's speed isn't the curve's rate tick for tick**: a stick eased back dropped the turn at the brake and the view sat off for seconds. And the urgent and tight accelerations aren't the yaw's brake: that stepped its speed as he stopped.
- **The pan comes home in step with a carry**: let home at once, it held the look still and then let it go on with the boom.
- **Walking, there are no whiskers**: a goal pushed off his travel steered him off C15's forest path between the trees. Walking, the arm takes the tightness. **The wedge acts on its opening, not merely because behind is short**, and isn't released on reaching its goal while behind is still cut.
- **The arm's look ahead goes straight on**, not along `PathAhead`'s arc, which curled back toward the camera in a turn-back; it doesn't wait on `ArmConfirm` while he walks, and doesn't run on after the stick lets go (the pivot's glide onto its place put the arm against a bunk bed). A longer look ahead kept the arm short through turns that hadn't come; one stopped at the wall itself drew the arm in to nothing as he stopped short of a tree.
- **Closeness goes by the draw's last 2 and moves with it** (`StepClose`): over the whole length it lifted close arrival frames; over the last 2 alone the lift finished before the arm did. A camera held further out than the boom isn't in close quarters until the arm has come in, or the arm is cut by the backstop as the pivot rises.
- **The standing settle isn't given up** as soon as the look ahead reads short of its room: it parked the view on a bed's post and the arm flickered.
- **The chooser's room applies only when the short way isn't whole**: on open ground a turn-back is the follow, tick for tick.
- **A conversation's end doesn't take up the last shot's place** (`_beforeTalk`, section 10).
- **The original camera's trace is held by checksum** (section 11): `FollowCamera` is shared with the battle camera and Camera: Original, so a change there must leave it bit for bit.

## 13. Known limits

The camera as signed off, where it doesn't do what one might expect; none is a bug to fix.

- Four measures sit a little past the original camera's, accepted by the user on playing, and the tests hold them where they are: the C15 bend's turn change, and the battle follow's side-on walk after jinks, its held turn rates and its circle made by hand.
- The arm stalls coming out, pausing before it carries on.
- A room can blip shut for a few ticks as the pivot glides on after a stop (a furniture decision changing), cutting the arm in at the backstop and lifting the pivot for a second: beside GwerniaCastle I05's bunk beds. In small rooms with something in the middle (I05's bunks, the Lighthouse's fire room and stair) a settle or a turn on the spot can take the boom across a post.
- With the leans on, a few more arrivals hide him for a tick.
- The bend's lean fires running at a thing he means to reach, such as a building's wall ahead that's more open to one side: the view turns off his way, and he with it.
- A swing through a pinch narrower than the boom (Port Saiid E01's passage, from its teleporter's authored point in front of him) passes close to his head, his model fading.
- A stick held at a fixed angle is a fixed angle between the view and his travel whatever the camera does, so he runs a circle; the camera's speed sets only how tight.
