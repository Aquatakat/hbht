# The enhanced trek camera

The system doc of the enhanced trek camera, Camera: Enhanced in trek: the user's rules, what is built and why, the traps, what's left, and how to measure it. It's for whoever changes the camera next. Section 1 is the user's; the rest describes the code, and where building shows it wrong, change it here. The long account, every recording round's tables and the before-and-after of each change, is in [cameras](cameras.md)' trek section as of commit `7617d7c9`.

Under Camera: Original nothing changes: trek's camera is the original's follow camera ([cameras](cameras.md#the-follow-camera-cameramode0)). The aim is a camera nobody notices: calm, always moving a little, never stepped (the battle camera's cuts and swoops aren't its style).

**How it fits.** `FollowCamera` is left as it is, since the battle camera shares its insides. The enhanced camera, `EnhancedTrekCamera`, is a class of its own, stepped where `TrekLoop.Tick` would step `FollowCamera.Step`, unless a camera object holds the camera (`FollowCamera.Held`), when the follow camera's step runs as ever and does nothing. It writes the follow camera's `Position`, `Aim` and `LookXZ`, so the sky, the steering, the wanderers and the runtime read what they always did; the orbit's and anchor's calls (`StepPlayer`) still go to the follow camera, which only its own step reads. Whenever the follow camera isn't where it left it (a camera object, a conversation, trek coming back from a cut-scene or a battle, the style switched), it takes it up from there (`Adopt`: the aim its pivot) and glides on. A teleport and a fall's rescue call `FollowCamera.Arrive` and then `EnhancedTrekCamera.Arrive` (`TrekLoop.ArriveEnhanced`, section 9).

**The setting.** The options' Camera drives trek as well as battles (`SessionSettings.TrekCamera`, from `Settings.Camera`, `GameSession.Apply`). `--trek-camera original|enhanced[,Name=value,…]` overrides it for trek alone, for the run ([runtime](runtime.md)), with any of `TrekCameraTuning`'s numbers by name (`TrekCameraTuning.Parse`, by reflection over the record, so a new member needs nothing more). The F3 overlay shows the arm, the room, how far off its goal the yaw is and how fast it may turn for that, the look's pan, the reach and the tilt, the slope's pitch, how much he's going and whether it's waiting on the player's own turn.

**The battle's follow camera runs this class.** A party member's walk in a battle is followed by an `EnhancedTrekCamera` (`BattleFollow`, with `CameraTuning.FollowTrek()`'s numbers: `PlaceFixed`, `ReachPivot`, `ReachPanWalking`, `ReachInRange`, `WayFacingFull` are its options, all off in trek), [the battle camera](battle-camera.md#11-the-follow-camera). A change here moves it too: `StartEarlyTests` hold it.

**The files.** `src/HBHT.Core/Cameras/`: `EnhancedTrekCamera.cs` (the boom, the arm, arriving), its partials `.Reach.cs` (the reach and the look's pan), `.Sight.cs` (the sight lean), `.Slope.cs` and `.Destination.cs`; `Eased.cs` (the one motion, section 2); `TrekCameraTuning.cs` (every number, with what it means); `PathBendLean.cs`, `NudgeLean.cs`, `SneakFraming.cs`. `src/HBHT.Core/Trek/TrekLoop.Camera.cs` wires the leans and sneaking to trek, and the rig is in `src/HBHT.Core/Trek/` and `tools/camera/` (section 11).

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
13. Left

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

Every eased quantity of the camera moves one way (rules 5, 8 and 11), `Eased` (`Eased.cs`, `EasedTests`): the yaw, the pitch, the arm, the draw, and the place's length and pitch. Whatever is steering one gives it a goal and limits (`EasedLimits`) and nothing else, so a situation changes what a channel is asked and how fast it may go, never the shape of its motion, and nothing that uses one has a smoother of its own.

**The limits.** `Speed` (the fastest it may go), `Accel` and `Brake` (how fast its speed may rise and fall), `Jerk` (how fast that change may itself change, so every change of speed eases in) and `Fade` (seconds).

**A tick.** The speed it wants is toward the goal, the limit at most, and near the goal no more than lands on it (`Landing`): the brake's curve (70% of the brake, the rest left for a goal that moves and the jerk's delay) down to a toe, and inside the toe a share of what's left, a quarter of the fade's rate, which is what makes the landing critically damped. Its speed then closes on the speed wanted (`StepSpeed`):

- **Rising**, as fast as the accel and the jerk allow. A rise that faded too would be a delay between the stick and the view, and the stick, being the camera's (rule 1), feeds that back into his arc.
- **Falling**, as a first-order fade (63% of the way in `Fade`) within the brake, so a limit that drops, a goal that jumps and a stop all fade out and none is a dead stop.
- **Turned back**, the brake takes it only to rest; from there it's a rise. The acceleration it carries is cut to the limit that applies to it now, so a hard brake isn't carried into a gentle rise.

`Step` takes a goal, `StepBy` a signed distance (the yaw, whose way round is the caller's to say), `StepSpeed` a speed with no goal (the stop). `lead` is the goal's own speed where it's known, so a goal that glides is ridden rather than trailed (the pitch, led by how fast closeness is changing). `EasedLimits.Landing(speed, left, …)` is the limits under which something already moving lands on its goal slowing all the way: a settle carried on as the stick lets go.

**The yaw** (`StepYaw`, then `YawLimits`). The goal is worked out first (sections 3 and 4); then what the yaw may do this tick is worked out once, in `YawLimits`, and stepped:

- `Speed`: the follow's curve of how far off the goal is (`Follow`, rule 6; section 4), raised by what may raise it (a lean answered as it is, `LeanFollow`; a run at the lens; an unchosen view's swing; urgency; sneaking), scaled by how far he's really going (rule 7), and held down by what may hold it (the sight lean's bound, a standing settle's `StandTurn`).
- `Accel` and `Jerk`: by how wide the turn is (`OpenTurnAccel` to `TurnAccel`), blended toward the tight swing's, urgency's and sneaking's own by their weights.
- `Brake`: no harder than it quickens while the stick is held (`TurnHeldBrake` at least); `StopBrake` once it lets go.
- `Fade`: `TurnFade` (0.08 s) while it trails him, toward `SwingFade` (0.2) by how tight the swing is, `StandFade` (0.3) for a settle as he stands: a longer fade is a longer, gentler tail onto the goal. The stop's is `StopFade`.

The stick let go with no settle, it's `StepSpeed(0)`: it stops with him, once (rule 8). `TurnFade` sets how fast the trail lands on a goal that itself moves with the view (a lean, the stick held): at 0.15 the view trailed C15's bend and a forward-holder took the dead end (`HoldingForwardFollowsThePathRoundItsBend`), so it isn't the place to lengthen the trail's tail.

**The boom's fit is one move.** The room about him at the place's own pitch drives one `Eased`, the draw (`_draw`, toward `DrawGoal`), under the arm's own limits. Closeness, which the lift and the raised pitch both go by (section 6), has no clock of its own: at rest it's a smooth function of the draw over its last 2 (`CloseAt`: `CloseFloor`, or the boom's length if shorter, so a close arrival frame isn't lifted), and while the draw moves it closes, each tick, the same share of its way to where the draw's goal would rest it as the draw closes of its own (`StepClose`). So leaving a tight place the pivot's height and the tilt begin as the arm begins, are half done when it is, and end as it ends, however far the arm has to go; the eye keeps about its height over him the whole way out instead of dropping onto his back and climbing again. The same holds going in. The lift is added to the pivot after its spring (`StepPivot`, then `Lifted`), under the ceilings at once. A cut (an arrival, a view taken up) rests the draw and closeness together (`RestDraw`).

What was tried instead: closeness as a function of the draw over the place's whole length read as one move too, but it lifted a boom resting at 2 to 4, so close arrival frames were lifted (interior arrivals more than 110° from behind him went from 15.5% to 20.1%) and he stood out of frame more (3.0% to 4.1% in the census); and as a function of the draw over its last 2 alone, the height and tilt finished as the arm passed 2 and the arm ran on alone (their ends a median 0.79 s apart on the recordings, against 0.44 as built).

**The arm** (`Fit`). In ahead of a wall under `ArmIn`'s limits (12 a second, quick to start), out under `ArmOut`'s (2.5 a second, slow). Still moving in with nothing left to come in for, it takes the outward fade within the inward brake (`Toward`): the move in fades out, where the inward limits would stop it dead and the outward brake alone would let it coast on in. The backstop (section 6) is the one thing that isn't eased.

**The place.** A change of place (outdoors to an interior, sneaking's longer boom) eases the boom's length and pitch as two more `Eased` (`PlaceLength…`, `PlacePitch…`, `PlaceEase` their fade).

## 3. The situations

What has the yaw is one of six states (`TrekCameraState`, `EnhancedTrekCamera.States.cs`, public as `State`). Each is entered in one place (`Enter`), decides there what it decides once, and hands the yaw's one `Eased` a goal and limits (`YawLimits`); nothing else switches the yaw's motion. Sneaking isn't a state: its weight blends every state's goal and speed toward its own but his hand's (section 10). The log's `enhanced.state` names it, and `hands` is its index with bits for what else has a say (section 11).

| State | Entered | Goal | Limits | Left |
| --- | --- | --- | --- | --- |
| **Hand** (rule 4) | the tick he turns the camera, from any state | none: his turn moves the yaw at once and rests it | speed nothing | when `InputWait` (2 s) has passed since his last turn: to Hold |
| **Hold** (rules 4, 12, 13, 21) | an arrival, a view taken up from elsewhere (`Adopt`, `TakeUp`), or his hand's wait up | none: the view holds | speed nothing | as he walks: to Swing if the view is one he didn't choose and more than `UnchosenSwing` (90°) off behind where he's going, else to Trail |
| **Swing** (rule 12) | from Hold, an unchosen view far off | behind where he's going, as Trail's | the follow's, at least `TightTurn` by a ramp of how far off (from `SwingDone` 10° to `SwingFull` 40°), the tight rates; no urgency or wedge | within `SwingDone` of the goal, or his travel turned more than `SwingOwn` (90°) from where the swing was going (his own turn): to Trail, its way round kept; he stops: to Stop |
| **Trail** (rules 6, 7, 9, 10) | he walks from Hold, Stop or Stand, or a swing ends | behind where he's going (section 4), with the leans, the wedge, the whiskers and the sight lean | the follow's curve and everything section 2 lists; a turn more than `TurnFrom` off keeps its way round | he stops: to Stop |
| **Stop** (rule 8) | the stick lets go, or it's held and his travel has died (pressed into a wall) | carried on: behind the way he faced as it began; otherwise none | carried on: the even slowing from the speed it had (`EasedLimits.Landing`); otherwise speed nothing, at `StopBrake`, fading over `StopFade` | at rest (under `RestSpeed`, 1° a second) for `StandWait`: to Stand; he walks: to Trail |
| **Stand** (rules 14, 15) | from Stop | settling: behind the way he faced as it began; otherwise where his travel last put the goal, leans and all | settling: the follow's curve within `StandTurn`, quickening at `StandAccel`, fading over `StandFade`; otherwise the follow's curve by as much as the whiskers push (whole at `WhiskerTurnFull`, 20°) | he walks: to Trail |

**A Stop decides once.** It carries on only where the yaw is turning faster than `StopTurning` (15° a second) as it's entered and behind the way he faces is that way round (near a half turn, `HalfTurn` 150°, either way is: it takes the way it's turning, up to `TurnFurthest`, 200°), more than `StandFrom` (25°) round, and the boom keeps its room all along that way: `StandRoom` (70%) of its arm and `StandClear` (0.3) more than the fade's distance (`LeastAlong`). Otherwise it comes to rest. Either way it's one motion that only slows (rule 8): the view never turns back, never starts a new move, and the look's pan comes home in step with a carry (section 7). The carry's goal is fixed as it begins: with the stick taken up again before his travel is over `MovingSpeed`, he turns on the spot, and a goal behind his new facing had the carry, whose limits are fixed too, speed up toward it.

**A Stand decides once.** Where behind the way he faces is more than `StandFrom` round the short way and the boom keeps its room along it, the view comes round there (rule 15, "if it has the room to"): a settle, a motion of its own, which the look turns with. Otherwise it rests toward where his travel last put the goal: with room behind him that's where it already is, and with his back to a wall the whiskers' push turns it (section 5). The yaw was usually at rest before he stopped (a straight walk), so the Stand begins the tick after the Stop. A battle's follow camera sets `StandFrom` 360, so its Stands never settle: standing is still.

**The goal while he stands** is where his travel last put it, leans and all, in trek as in a battle: dropping the leans at the stop stepped the goal by a few degrees. With the destination on (a battle's), the goal stays where it was from the tick the stick lets go; with it off, it follows his eased way while that still runs on.

**Rule 2 is applied once**, where the limits are made: whatever raises the yaw's speed (a swing, urgency, sneaking, a lean answered directly), it's never over `TurnMost` (90° a second). Urgency and sneaking raise the speed toward `TurnMost` and their own accelerations (`UrgentTurnAccel`, `SneakTurnAccel`); `UrgentRise` (0.05 s) lets urgency take hold soon enough to turn first. The one exception is a run at the lens's allowance (`LensTurn`), a battle's follow camera's under the battle camera's own rule 2, off in trek.

**What each state switches on** elsewhere in the class: the wedge and urgency in a Trail; the sight lean in a Trail or a Swing; the whiskers in every state but Hand and Hold; the arm's look ahead takes the yaw as going toward its goal at `TightTurn` in a Swing and at `TurnMost` by urgency's weight (`Envelope`); a tucked turn's arm goal (`Fit`); the look's pan, which a Stand's settle turns with and a Stop's carry brings home in step (`StepLook`).

**Hands.** The log's `hands` is the state's index (bits 0 to 3) with 32 for a settle or a carry, 64 the wedge engaged, 128 the whiskers pushing, 256 urgency over 0.05 and 512 sneaking. A change in it is the camera changing hands, which the rig's `hands.py` counts.

## 4. Where behind is

**Behind where he's going.** The goal is behind his way, his travel eased over `WayEase` (0.22 s), or under `WayFacingFull` blended toward his facing (`WayOf`); not on into his turn by how fast he's turning, since the stick, being the camera's, would keep him turning. With the destination on (a battle's follow camera, `DestinationTime`), behind the bearing to a point ahead along his way instead, a share of the way from the yaw by how surely he's going there (`Destination`, which returns the bearing and its pull). Then the leans (section 10), the sight lean (section 7), the wedge and the whiskers (section 5) move it.

**The way round** (`KeepRound`, `ChooseRound`). A goal more than `TurnFrom` (100°) off is a turn, and its way round is chosen once and kept until the view is within `TurnDone` (20°) of the goal, he stops, or the goal has moved so far that way would take more than `TurnFurthest` (200°): then the short way, kept in its turn. It's applied to the bearing's error before the destination's pull scales it, so a pull short of whole can't lose it. One chooser, for a Trail's turns and a Swing's:

- the shorter way, or near a half turn (over `HalfTurn`, 150°, where either way is as long) the way the yaw is already turning;
- with the place's length all along that way (but for `ArrivalShortfall`), that's the way, an ordinary turn: on open ground a turn back is the follow, tick for tick;
- otherwise the way whose least room along its arc (`Arc`, read off the room's one reading, section 5, from the pivot now and from where it's going), plus `TurnBias` (0.15) of the length each for being the shorter and for being the way it's turning, is greater. So where the boom would close up along one way and the other keeps more room, the other: backed against a door, the swing goes round the open side (`BackedAgainstADoorItFramesHimFromTheSideAndSwingsBehindTheOpenWay`).

A Stop's carry and a Stand's settle choose their own way as they're entered (section 3) and keep it the same way.

**No tuck.** A turn whose way round loses room is the follow like any other: the arm's look ahead draws it in for the room the turn is about to lose, and urgency quickens the turn where turning keeps the length (section 5 has the measure that settled it).

**The follow's curve** (`Follow`, rule 6) is how fast the view comes round for a goal so far off: nothing within `TurnDead` (4°), `TurnMost` (90° a second) from `TurnFull` (45°), and between them `TurnPower` (1.8) of the way, so shallow angles stay slow. With the stick the camera's, how far off the goal is, is how far off forward he's holding it. It's scaled by `Conviction`, how far he has really gone lately (rule 7: a jitter against a wall turns nothing).

## 5. Reading the room

**One reading a tick** (`RoomRing`, `RoomRingTests`). After the pivot has moved and before the yaw steps (`ReadRoom`), the camera takes one reading of the room about the pivot: how far the boom is free (`Free`, section 6) at the place's own pitch and length at 72 bearings round (5° apart), counted from the boom's yaw, from the pivot now and from where it's going over the arm's look ahead (`PivotAhead`). A bearing is swept the first time a reader asks for it in the tick, so a tick costs only what's asked; between bearings the room is interpolated, so every reader sees one continuous room. It asks:

- `At(yaw)`: the room at a bearing; with `ahead`, the less of now and where the pivot is going.
- `Least(from, side, span)`: the least room along an arc that way round, not counting where it starts, and how far round it is: the least of what `At` reads along it.

Counting from the boom's yaw puts the readers that ask about the yaw itself and square to it on whole bearings. A tick of the census sweeps 13.9 times where each reader sweeping for itself took 14.1, and the census runs in the same time (23.6 s against 23.8).

**The readers.**

| Reader | Asks |
| --- | --- |
| `JudgeRoom` (`Room`, which the tight swing goes by) | `At` square to the yaw either side, now; the less of their mean and the boom's own free length |
| The whiskers (`StepWhiskers`), standing | `At` the goal and every 20° out to 120° either side of it, now, every other tick; nothing while he walks, where their push is nothing |
| The wedge (`StepWedge`), walking | `At` behind his travel and every 5° out to 40° either side, its opening's edge found finely between, now and ahead |
| Urgency (`StepUrgency`) | `At` the goal and up to 60° round toward it, now |
| The chooser (`ChooseRound`, `Arc`) | `Least` along each way round, now and ahead |
| A Stop's carry and a Stand's settle (`LeastAlong`) | `Least` along its way round, now |

Two readings of room aren't the ring's. The arm's look ahead (`Envelope`, section 6) asks where the boom itself will be: along its own pitch, with the yaw, the pitch and the pivot all moving together over the next half second, at eight points; that's one path, not a room about one pivot, and the ring's place's pitch would misread a boom raised in close quarters. And the draw's room (`_freeLevel`) and the arm's own (`_free`) are each one sweep along the boom as it is after the yaw has stepped, which the fit needs exactly.

**What each mechanism that reads the room earns.** Each switched off in turn, against everything on, over the user's 58 recordings replayed on the same path (49 minutes of trek, 39.5 walking), the arrival census and the measure walks. Cuts are backstop cuts a minute (recordings; census steering and up walkers); excursions the census's a minute; arm under 50% and 35% of the place's length, hidden and standing out of frame are shares of ticks; corners and steps are the yaw's a minute walking, hands its changes of hands a minute (section 11); the response is the median turn at 60-90, 90-135 and 135-180° off; ends apart the boom's channels' ends in an opening, median / 90th, seconds; engaged is how much of walking (standing, for the whiskers) the mechanism acts in.

| off | cuts | census cuts | excursions | under 50% / 35% | hidden | out of frame | corners / steps | hands | response | ends apart | c / d forward | engaged |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| nothing | 4.07 | 3.6 / 3.2 | 5.6 / 9.3 | 8.96 / 5.65 | 0.33 | 3.3 / 3.1 | 4.2 / 1.4 | 33.0 | 83.9 / 80.6 / 37.1 | 0.42 / 1.73 | 48.4 / 46.1 | |
| the wedge (`WedgeWidth=0`) | 4.07 | 3.7 / 3.2 | 5.7 / 9.5 | 9.03 / 5.75 | 0.33 | 3.4 / 3.3 | 4.3 / 1.5 | 31.4 | 84.0 / 80.6 / 37.0 | 0.42 / 2.17 | 48.4 / 46.1 | 2.1% |
| the whiskers (`WhiskerSpread=0`) | 4.05 | 3.7 / 3.6 | 5.8 / 9.4 | 9.16 / 5.82 | 0.31 | 3.4 / 3.4 | 4.0 / 1.4 | 28.2 | 83.6 / 80.8 / 34.3 | 0.42 / 2.04 | 48.4 / 46.2 | 9.6% |
| urgency (`UrgentFrom=1000`) | 4.73 | 3.6 / 3.2 | 5.7 / 9.3 | 10.41 / 6.46 | 0.27 | 3.1 / 2.8 | 3.1 / 1.3 | 25.1 | 82.5 / 80.5 / 34.8 | 0.47 / 2.06 | 50.4 / 45.8 | 9.5% |
| the tuck | 3.79 | 3.6 / 3.2 | 5.6 / 9.3 | 8.48 / 5.36 | 0.31 | 3.3 / 3.1 | 4.0 / 1.3 | 31.6 | 86.8 / 83.5 / 35.2 | 0.35 / 1.56 | 48.4 / 46.1 | 4.3% |
| the tight swing by room (`TightByRoom=false`) | 3.99 | 3.6 / 3.4 | 5.4 / 9.1 | 8.99 / 5.66 | 0.30 | 3.3 / 3.1 | 4.4 / 1.4 | 33.5 | 83.8 / 79.5 / 36.1 | 0.48 / 1.94 | 48.4 / 46.0 | |
| the chooser's room (`RoundByRoom=false`) | 4.22 | 3.6 / 3.2 | 5.6 / 9.3 | 9.09 / 5.82 | 0.33 | 3.3 / 3.1 | 4.2 / 1.5 | 32.8 | 83.4 / 80.8 / 36.0 | 0.43 / 1.67 | 48.4 / 46.1 | |
| the wedge and whiskers as one | 4.07 | 3.3 / 3.1 | 5.8 / 8.8 | 8.94 / 5.75 | 0.31 | 3.2 / 2.8 | 4.0 / 1.4 | 30.0 | 84.0 / 81.2 / 37.3 | 0.49 / 1.70 | 48.4 / 49.0 | |

A mechanism goes only where no measure the rules care about is worse beyond noise and the recordings' notes it was built for are no worse; the same camera's census varies by about 0.1 a minute in cuts and excursions from run to run, the recordings' shares by about 0.1 points.

- **The wedge stays, close.** Without it the recordings' cuts are the same, but the arm under 35% is 0.10 points more, and every census walker is a little worse (cuts and excursions 0.1 to 0.2 a minute, standing out of frame 0.1 to 0.2 points). None of the notes is worse.
- **The whiskers stay.** Without them the arm under 50% and 35% is 0.2 points more, the census's up walker cuts 3.6 against 3.2 and stands out of frame 3.4% against 3.1%.
- **Urgency stays, plainly** (rule 10): without it cuts are 4.73 against 4.07, the arm under 50% 10.4% against 9.0%, and seven notes have the camera closer in.
- **The tuck went.** A turn whose way round lost room tucked the arm in along the arc's least at 3 a second and held the yaw to wait for it. Without it every recording measure is better (cuts 3.79 against 4.07, the arm under 50% 8.48% against 8.96%, under 35% 5.36% against 5.65%), the census, the trace and the walks are the same tick for tick, five of the 82 notes have the camera further out and none closer or rougher, and M05's turn-backs still bring the arm in no faster than 5 a second (`ATurnBackIsOneCalmTuckAndOpenGroundIsUnchanged`). The look ahead and urgency do what it did, without holding the yaw back.
- **The tight swing by room stays, close.** Without it the recordings are no worse (cuts 3.99, the arm the same) and the trace's C15 bend turns more evenly (its change of turn 168 at the 95th against 178), but the census's up walker cuts 3.4 against 3.2, just past the census's noise.
- **The chooser's room stays.** Always the shorter way, cuts are 4.22 against 4.07, the arm under 35% 0.17 points more, and one note has the camera closer in; backed against a door it's what sends the swing round the open side.
- **The wedge and the whiskers as one** (one push to the nearest open bearing either side, its width, margin, trigger and ease going from the whiskers' to the wedge's by how far he's going) wasn't kept: the census's excursions were 0.1 to 0.2 a minute more for the steering walkers, the arm under 35% 0.1 points more, and one note rougher and closer in, against fewer cuts and d forward 49.0 against 46.1. The two stay as they are.

The settle's room test isn't switched off: rule 15 says "if it has the room to".

## 6. The spring arm

The boom turns about a pivot 1.05 over his sphere's centre (`Height`, the original's aim). The arm is the boom's length (the place's, section 2, drawn out by the look, section 7) or the room along it, whichever is shorter. Every measure of room, the arm, its look ahead, the arrival search, the sight test and the room the yaw reads (section 5), goes through one test, `Free`.

**What `Free` sweeps.** A sphere of 0.25 (`Radius`) out from the pivot, stopping 0.05 short (`Margin`):

- **Collision from either side** (`SpherePhysics.SweepEitherSide`, one sweep that turns each triangle to face it; passable and see-through triangles left out). Collision's triangles are one-sided, so a sweep that honoured their facing passed walls from behind.
- **A thin ray along its middle**: the sphere's sweep meets faces only, so a corner or an edge could slip between.
- **The drawn world's solid surfaces** where the host supplies them (`VisibleWorld.RaycastSolid`), since interiors' collision has almost no ceilings (93% of upward casts over interior floors hit nothing). Surfaces that absorb the ray don't count: M05's light shafts lie across its hallway every two units at head height and stopped every ray. A drawn surface met at a slant is kept the sphere's radius off square to it, not along the ray. An opaque surface whose texture scrolls (lava, a glow, `DrawnTriangle.Scrolls`) stops it under every setting; translucent scrolling ones (water, the light shafts) pass.

The camera is never outside the room, outdoors too: the original's follow camera has no wall avoidance outdoors.

**In at once at the backstop.** A wall nearer than the camera, which the look ahead didn't see coming (a body walking in, a door), takes the arm in to it at once (`Fit`), so the camera is never past a wall. Each such pull of more than 0.1 counts in `Cuts`, the rig's measure of what the look ahead missed. How the arm otherwise eases in and out is section 2's. Its shortest is nothing, not a token length: a camera kept 0.05 out from a pivot pressed to a door frame sat in it.

**The look ahead** (`Envelope`; rule 10). The arm rides the least room at eight points over where the boom is going: the yaw over the next half second of its turn (`ArmTurnLookahead`; in a swing at the swing's rate, `TightTurn`, and while urgent at `TurnMost` by urgency, so it doesn't draw in for a wall the turn is about to clear), the pitch where its speed takes it, and the pivot over the next 0.6 s (`ArmLookahead`) at its own speed, straight on. The pivot's look ahead (`PivotAhead`, which the yaw's room readings share) goes only in proportion as he really travels (pressed into a wall, the pivot's jitter isn't going anywhere), only while the stick moves him, and stops 0.6 short of a wall in its way. While he stands, the arm's goal is the most room the look ahead found over the last 0.1 s (`ArmConfirm`), so a dip of a few ticks doesn't drive it; walking, it's each tick's, since a wall the look ahead sees while he walks is coming. Section 12 has what was tried longer, along his arc and after the stick lets go.

**Close quarters** (rule 17). As the room about him at the place's own pitch (`_freeLevel`: the walls, not a ceiling over a raised boom) falls under the close floor (2, `CloseFloor`, or the boom's length if shorter), the boom parts from him by height, not by pitching down: the pivot rises up to 1.6 above his head (`CloseLift`), kept under the drawn ceiling and the collision's (a sloped roof, a beam), and the pitch rises up to 25° (`ClosePitch`) but is capped so the point 8 ahead of him at head height stays 4° inside the top of the runtime's 45°-high lens (`SightCap`). A ceiling nearer than the walls brings the pitch back down to the place's. With the arm at nothing the camera is about 2.5 over his sphere's centre and he sits at the bottom of the frame; the aim is the pivot, or a unit ahead of the eye along the look when the arm is shorter than that, so the look never degenerates. A camera held further out than the boom (an authored point, a view taken up) isn't in close quarters until the arm has come in. How closeness, the lift and the pitch ease is section 2's. Interiors are tight: GwerniaCastle M05 is a median 3.7 wide, and 57% of interior floor is within 1 of a wall.

**The furniture rule** (rule 20; `BoomLimits=furniture`, the default; `Furniture`, `Bare`). The boom, and every measure of room with it (all through `Free`, and the arrival's sight line in `Sees`), passes a collision triangle that is:

- a wall (under 0.45 up or down);
- **bare**: nothing solid drawn within 0.35 across it at its middle or 80% of the way to its top corners (a table's collision box rises well over the drawn table and its benches; a room's wall is drawn to its top), cached per triangle;
- whose top is under the lens by 0.4 (`FurnitureClear`), the lens's height taken at the place's own length and pitch from above his head, so the decision doesn't change as the pitch settles or the arm moves;
- and only where the camera's place beyond is over ground (probes down from the full length and two-thirds of it find ground within 6), so a low bare barrier at a ledge or a balcony still stops it.

Drawn-backed walls, tall bare walls (cave gaps, world-edge barriers), the backstop and the look ahead are as under collision. It's for G01's table (map set 4, about chunk-local 16, 8): a hollow ring of "player and camera" collision walls (surface 1), 1.6 to 2.0 over the floor, round a drawn table whose top is at 0.9 to 1.2, so the boom was cut by collision over a table one could see over. The original's interiors' camera sweeps against that collision and would collide with it too ([cameras](cameras.md#the-interiors-camera-cameramode1)). Over interiors (`CameraBarriers`), half the collision wall area has nothing solid drawn within 0.35 across it, and of the wholly bare walls the median top is 0.5 over the floor, 78% under 2.5: furniture boxes, kerbs and invisible barriers. Outdoors 94% of wall area is bare, mostly over 5 high: the world's edges. It was made the default on the user's play (the table's cut was the plainest fault left); `UnderTheFurnitureRuleTheBoomStaysWholeRoundG01sTable` holds it. Interior chunks with the most bare walls under 2.2 high: map set 10's B01, 13's E03, 6's E05, 15's C01. `BoomLimits=collision` is the limits without it.

**The drawn limits, a trial** (`BoomLimits=drawn`, off; `FreeDrawn`). The boom is limited by the drawn world's solid surfaces alone, met by five rays from the pivot (the middle kept the sphere's radius off square to the surface, four fanned to a sphere's radius round the far end, kept the margin off), and collision only keeps the camera over floor: a probe down from four points along the boom must find ground within 6, else the boom stops at the last that did. It passes the original's "player and camera" surface, since that's most walls and floors; the "player" surface's see-through walls pass under every setting. Its arrival sight test is the drawn ray alone. It isn't the default: in E01's cave it cut the arm far more (excursions 21.9 a minute against 2.7, the arm's median 0.62 against 3.35), and in 13 E03 it had more backstop cuts (13.1 against 8.7).

**The fade.** `Fade` gives how much of his model is drawn by the camera's distance from his head: whole from 1.2 out, gone by 0.5 (`FadeFrom`, `FadeGone`). `TrekLoop.PlayerFade` is it under Enhanced and 1 under Original, and the runtime's `Player.Fade` draws it each trek tick as scenery fades, through the materials' faded copies (`N64Material.SetFaded`), hiding the model at 0. Lifted over his head the camera rarely comes that close; it's for the moments it does (a swing through a pinch, section 13).

## 7. The look: the reach, the pan, the sight lean

The boom is where the camera is; the look is what it shows: the boom's own look back along it, panned (`_pan`) and tilted (section 8) off it (`Write`). The stick is read along the look (rule 1), so whatever pans the look turns his travel with it.

**The reach** (`EnhancedTrekCamera.Reach.cs`, numbers `Reach…`; rule 9, the user's design above). A point along where he's going, which the look frames with him.

- **The path ahead** is from his trajectory alone: his speed (his eased travel, eased again over 0.25 s, `ReachTurnEase`, since his steps come a 30 fps frame at a time and the arc's curvature took their ripple into the look), his way's direction and its turn rate, eased over 0.25 s. The reach's arc is from slow averages of both (1 s, `ReachSteadyEase`, the direction's lag made up from the slow rate), so a weave or a tap doesn't swing it. `PathAhead` is the quick arc, for the rig and the tests.
- **Steadiness** (`Steady`, 0 to 3 s, `ReachSteadyMost`) grows a second a second while his quick turn rate is within 15° a second of its slow average (`ReachSteadyBand`), falls at up to 4 a second past it (`ReachSteadyFall`), and falls as he stops. A held turn (a ring round a tree) is as steady as a straight road; beginning a turn, a tap or a weave leaves it near nothing.
- **How far** along the arc: his speed times 0.4 s (`ReachNear`) and 0.6 s more for each steady second (`ReachGrow`), so 2.2 s after three, no further round than 90° of his turn (`ReachArc`), times `Conviction` (how far he has really gone lately) so a tap reaches hardly anywhere. Only while the stick moves him and the camera isn't waiting on the player's turn. One critically damped state: out 90% in 0.5 s (`ReachRise`), in as his course changes in 0.8 s (`ReachIn`), home after the stick lets go in 2 s (`ReachHome`).
- **Walls.** The arc is swept (three chords) against what stops him walking (`SpherePhysics.SweepBarriers`, as the path's bend reads it), and the reach is pulled in to a wall at the rise's rate; the point itself never goes past the wall.

**The pan** (`StepLook`). The look is panned toward the point (taken as far from the pivot as it is from his head, so a pivot still gliding over him doesn't pan it) by `PanCurve` of the horizontal angle, seen from the eye, between the pivot and it: nothing within 10° (`ReachPanDead`; rule 14, a point the frame already holds draws nothing), 0.4 of it (`ReachShare`, 0 turns the reach's pan off) from 30° (`ReachPanFull`), a smoothstep between, at most 16° (`ReachPanMost`). Its approach is critically damped, 90% in 0.5 s (`ReachPanTime`), its speed at most 30° a second (`ReachPanTurn`) changing by at most 60° a second² (`ReachPanAccel`). The view's whole turn, boom and pan, stays within `TurnMost`: the pan gives way.

- **The draw-out.** The boom is longer by as much of 1.5 (`ReachLength`) as the pan is of its most, at once, so the two move together.
- **A lean takes the pan away**, by a smoothstep of the leans' sum, whole at 5° (`ReachLeanFull`): the lean shows where the way goes, and a pan toward his trajectory pulled the look back off a forest path's bend and a forward-holder with it. Sneaking's weight takes it away as well, and the player's own turn holds it.
- **After the stick lets go** the reach comes home and the pan with it, and the look turns back at most once, at no more than 5° a second (`ReachBack`). While the boom still turns the way it was going, the pan gives way so the look holds; where a settle carries the boom on behind the way he faces, the pan comes home in step with it, taking only its share of each tick's turn as it is of what the settle has left (`_carried`), so both end together and the look slows once. A settle from rest is a motion of its own, the look turning with the boom.

Held sticks with the reach (`AHeldShallowStickStaysGentleWithTheReach`, five seconds on open ground): the pan sharpens a held stick within its cap; under 12° a second at 10° and 45 at 20° is the bound the share was chosen by.

**The sight lean** (`EnhancedTrekCamera.Sight.cs`, numbers `Sight…`; rule 9, round a hill). A lean of the yaw's goal beside the bend's and the nudges: a slow closed loop on the eye, with hysteresis.

- **Asked** outdoors only, while the stick moves him with the view the camera's own, not sneaking, with the reach over 3 (`SightReach`) and his slow turn rate past 8° a second (`SightBend`); its side is the bend's outside, taken as it starts and kept while it's out.
- **Every fourth tick** it tests the lens's sight of the reach's point against collision (`ReachHidden`). Hidden for 0.45 s (`SightWait`: a trunk or a post going by doesn't start it) and seen from a place further round, scanned out 5° at a time to 60° beyond the lean now (`SightStep`, `SightScan`; a place behind something from the pivot ends the scan), it grows. Seen, and still seen from 9° further in (`SightInside`), it comes back. Otherwise it holds.
- **Its own motion**: at most 10° a second changing by 30 (`SightRate`, `SightAccel`), no faster than lets it stop at its bound or at nothing, to at most 30° (`SightBound`); it comes home the same way when not asked.
- **How the yaw answers it.** The follow sees the whole error, lean and all, so in a steady bend the eye goes out by as much as it leans; but the yaw turns no faster than the rest of the error asks plus 25° a second (`SightTurn`), so a 25° sight lean on a held 10° stick and an 11° pan asks for 42° a second, not the curve's 90. (How the yaw's speed is built from that is section 3's.)
- **The pan and the sight lean aren't summed**: the pan is read from where the eye is, so as the lean takes the eye outward the reach's angle shrinks and the pan gives way by itself.

Round 164049's mountain the point stays hidden for three quarters of the stretch whatever the numbers: the bend is tight enough (28° a second) that the reach's point, a quarter turn along the arc, is behind the hill from anywhere the boom can be. What the lean buys there is the view turned further into the bend.

## 8. Slopes

`EnhancedTrekCamera.Slope.cs` (rule 9, downhill).

- **The slope he's on** is how he climbs as he goes (his rise over his travel, eased over 0.4 s, `TiltEase`), averaged with the ground's from under him to 2.5 ahead of his travel (`SlopeAhead`, `GroundSlope`) where a probe down finds both (ground at least half up) and it's within 25° of the climb: on the Lighthouse's winding stair the point ahead of his travel is off the stair, and the probe alone gave nothing. Only while he travels.
- **How open the way ahead is**: swept level at head height every fourth tick, out to 10 (`TiltFar`), eased over 0.5 s: closed within 4 (`TiltNear`), open from 10, a smoothstep between.
- **Going up**, the boom's pitch goal lowers by half the slope (`SlopeShare`), at most 5° (`SlopeBound`), and the look tilts up by half (`TiltShare`), at most 8° (`TiltUp`).
- **Going down in the open**, the boom lowers instead of the look tilting down: by 0.4 of the slope (`DescendShare`), at most 8° (`DescendMost`), but no lower than keeps the camera 0.6 over the ground behind him (`GroundClear`, `GroundPitch`). The camera rests toward the slope behind him and looks out over it, the bottom of the slope and the skyline in the frame, never down at the ground in front of him.
- **Going down closed in** (a stairwell, nothing beyond), the boom rises by the slope's share as going up lowers it, and the look tilts down the stair by half the slope, at most 14° (`TiltDown`). Between open and closed, both by the openness.
- The tilt is scaled by `Conviction`. The pitch's slope part eases over 0.6 s (`SlopeEase`) and the tilt over 0.4 s.
- **Standing**, both keep to where his last steps put them: he's on the slope still. A pitch easing back to the place's and a tilt left frozen made a kink in the look's elevation at every stop on a slope, and a tilt easing back raised the look up to 14° in half a second as he stopped on a stair.

`GoingDownTheBoomLowersInTheOpenAndTheLookTiltsDownOnlyClosedIn`, `ThePitchFollowsTheSlopeAheadByPartOfIt` and `ThePitchFollowsTheSlope` (the measure walks up and down D08) hold it.

## 9. Arriving

`EnhancedTrekCamera.Arrive`, from `TrekLoop.ArriveEnhanced` after the follow camera's own arrival. It's placed on a cut (rules 13 and 21), so choosing among angles doesn't break the rule against stepped re-framing. Arriving forgets his travel, the look and the reach, and sets the place's length and pitch at once.

**A teleporter's own camera point** is an authored frame and is kept, its arm pulled in only if a wall is nearer, wherever it frames him: his chest in sight (`Sees`) and within 15° of the look up and down and 30° across (`Framed`). Many points are only where the original's follow camera starts from, at his feet or under his head, which it leaves the next tick (`Camera::Mode0` turns from there at once); of the census's arrivals with a point, 35 didn't show him at all, and those take the arrival frame instead. Camera objects hold the camera as before (`FollowCamera.Held`).

**The arrival search** (`PlaceArrival`; the user's design of Nov 14, 2026, rule 13's readings). Round from behind him 20° at a time (`ArrivalStep`), in three bands: rear to 60° (`RearBand`), side to 110° (`SideBand`), and front. Each band is tried first at the place's own length (3.5 in interiors, 5 outdoors, but for 15%, `ArrivalShortfall`) and then close, against the wall, with at least 2 of arm (`CloseFloor`) and his chest well inside the lens (`Framed`), before the next band; within a band nearest behind first, and of the two sides the longer arm. The arm is judged from above his head before any lift, and his chest must be in sight from the place both before and after the lift. With nothing in any band, the seen angle with the longest arm; with even that under 0.35 of the length (`ArrivalShortest`, a closet), behind him lifted over his head (`InAClosetItRisesOverHisHead`). Each candidate is placed whole (`PlaceFitted`: the arm fitted, the pivot lifted and the pitch capped as close quarters ask, and fitted again), so a close frame starts with its lift.

**A fall's rescue** isn't a door (`door: false`) and goes behind him, the way he was walking, fitted: the rescue of a body pressed into a corner, framed beside him, turned a walker holding forward along the new frame.

**`TrekArrival`** (`EnhancedTrekCamera.Arrival`) says how it was framed: its kind (`TrekArrivalKind`: behind, within 30°; side, to 120°; front three-quarter, to 165°; front; lifted; authored), the angle off behind him, the arm, whether it reached the length, and whether it's a close frame. The census reads it.

**The view holds until he walks** (rule 12). An arrival, an authored shot let go and any view taken up from elsewhere (`Adopt`) is unchosen. Only the stick moving him is travel (`Step`'s `walking`, from `TrekLoop`): a teleport's set-down, the push out of a wall after it, a fall's rescue or a wanderer's shove isn't, so standing after an arrival nothing turns. `StandingAfterAnArrivalTheViewHolds` stands him 3 s after every teleporter. How the swing behind him goes once he walks is section 3's.

## 10. The leans and sneaking

**The leans** (`ITrekCameraLean`, `EnhancedTrekCamera.Leans`) move the yaw's goal, each within its own bound and all within 40° (`LeanBound`), and the view comes round to them directly (`LeanFollow`, 1.5 a second's share of the lean), being eased already: through the follow's curve alone a bend's 17° lean turned the view too slowly, and a walker holding forward ran into C15's trees. They're asked only while he travels and the camera isn't waiting on the player's own turn, and scaled away by sneaking's weight; not asked for a quarter of a second, a lean starts again from nothing. As he stands they stay in the goal his travel last gave (section 3), so it doesn't step after a stop. Trek wires them in `TrekLoop.Camera.cs` (`WireEnhancedCamera`): the walls, the wanderers, A's choice and the Sneak button.

**The path's bend** (`PathBendLean`; rules 9 and 16). Every other tick, 13 level sweeps of a 0.2 sphere from his sphere's centre fan over ±75° of his travel, 12 long (`BendRays`, `BendRadius`, `BendSpread`, `BendReach`), against what stops him walking (`SpherePhysics.SweepBarriers`: either side, every triangle that isn't ground to him by the movement's own rule, `ModernRules.Ground`, nor a ceiling, and the see-through invisible walls with them; rising ground he can walk isn't a wall).

- The open heading is the mean of the fan's directions weighed by the square of each one's free share, so it turns continuously as the trees go by.
- The lean is its angle off his travel (`BendGain` 1), scaled by how blocked straight ahead is, the middle sweep alone: nothing with 12 free, whole at 4 (`BendNear`), smoothstepped, so a straight road or a corridor walked along its axis gets none. Up against the wall it fades again, from 2 free to nothing at 0.8: there's no bend to round there, and leaning wheeled him round along the wall, view and stick turning together.
- At most 35° (`BendBound`), eased over 0.7 s (`BendEase`), its speed at most 20° a second (`BendRate`) changing by at most 80 (`BendAccel`), no faster than lets it stop at its goal.

In Overworld C15 the tree walls are vertical surface-1 triangles and the path flat grass, so the sweeps tell them apart, and holding forward follows the path: the measure walks (c) and (d) round C15's bends (`HoldingForwardFollowsThePathRoundItsBend`). C14's pond, six units on, is bound by an invisible wall ten units down, at which it leans 12° (`AnInvisibleWallAheadLeansTheBend`).

**Nudges** (`NudgeLean`; rule 18). Toward what A would use if it reached 8 (`NudgeReach`; `MapObjectUse.Reach` with `farther`: every object of his chunk whose kind's test passes but for the distance, weighed by A's own score, with the nearest npc's body as A's body), and toward the nearest hunter within 15 (`HunterReach`).

- Each leans by its bearing off his travel (up to 60°) times a weight: whole to half its reach, smoothstepped to nothing at it; to nothing within a unit of him; times the square of the bearing's cosine, so nothing beside or behind him counts and it never turns the camera round; and times how far outside the frame's middle it is, nothing within 20° (`NudgeFrame`) and whole from 40°: what the view shows already draws no turn.
- A hunter's nudge gives 0.3 of its lean (`HunterShare`): the stick steers by the look, nudges and all, so a whole one drew a walker holding forward toward the hunter. `TheNudgeDriftsHimLittleTowardIt` holds his drift past E14's hunter within 0.5 of the original camera's, and past C15's npc within 2.5.
- The sum is within 12° (`NudgeBound`), eased over 0.5 s, changing at most 12° a second; it lets go while he sneaks.

The design's single "use button's pick" is A's own score over the whole chunk rather than the grid cell A looks in, since the cell's list is only what A reaches. Passing a container 5 to the side gives about 4°: it's ahead of him only briefly within the reach, and the weight is kept low there on purpose. Down G01's street (map set 8) the doors 7 to either side add almost nothing, and two npcs near the way each swell it to about 10° for a second and a half, one each way: one gentle lean per thing in the way, not a wag (`DownAStreetTheNudgeStaysBounded`).

**Sneaking** (`SneakFraming`; rule 19). While Sneak is held and a hunter (a wanderer that hunts and isn't calmed) is within its watch (its wanderers record's `notice.watch` times its perception: twice its perception in the base game), the framing holds that hunter, changing only for one nearer than 0.8 of its distance (`SneakSwitch`). A hunter it holds it keeps however far he sneaks from it, past its watch, until Sneak is let go or the wanderer is gone: the user's choice, above. Its weight rises over 0.4 s and falls over 0.8 s (`SneakIn`, `SneakOut`), smoothstepped. By the weight, the yaw's goal goes toward straight away from the hunter, standing or moving, so the hunter is in the frame beyond him; the boom is up to 1 longer and 5° higher (`SneakLength`, `SneakPitch`); the leans and the pan let go; and the yaw's limits blend toward sneaking's own (`SneakTurn…`, section 2). The player's turn still holds the camera for its 2 s. The measure walk past E14's encounter #4 has the hunter in the frame 97% of the time, against never under the original (`SneakingKeepsTheHunterInTheFrame`).

**After a conversation** (rule 12). The enhanced conversation camera ([cameras](cameras.md#the-enhanced-conversation-camera-camera-enhanced)) takes the camera from camera objects until the talk ends. On Port Saiid's piers (map set 2) the rooms' camera objects move only their aim, so at the end they took up from the last shot's place, about a unit over his shoulder, and as he walked off under it the view swung round him, up to 260° back and forth. So the end of a directed conversation cuts back to the camera's place and aim as the talk began (`TrekLoop`'s `_beforeTalk`), which the trek camera, or the camera object, takes up as it left it. `ConversationEndTrace` (talk, end, stand 3 s, walk away from the npc 3 s, steering correctly) over 35 talkers in every map set with one, 12 in Port Saiid, holds it in `ConversationEndCameraTests`: the most any turned is 223° all told (walking straight off from behind him is a half turn), and none turns back more than once.

## 11. Measuring it

Every tool runs headless over the installed plugins, under either camera and with any of the camera's numbers by name.

**The trace** (`CameraTrace` over `CameraWalk.Standard`; `hbht camera trace [original|enhanced]`; `TrekCameraTraceTests`). Fixed walks with Alaron's actor's root motion and the original's movement: (a) through I07's teleporter into GwerniaCastle M05 and down its hallway, (b) from the Overworld's M06 into I07, (c) C15's forest path from (2.8, 23.9) along +X into its bend. Per walk, under each camera: the share of ticks the view ahead is blocked close by (and after the first second), the boom past a wall ("past": from what it turns about, the enhanced pivot or the original's aim, to the camera, against collision from either side or the drawn world's solid surfaces), him hidden, his front shown while he moves ("front", from the second second), the turn's peak and 95th percentile and its change's, and the way ahead in frame (`CameraTrace.AheadInFrame`: the point 8 ahead along the way he faces, at head height, inside a 45°-high 16:9 lens and not behind a wall, of the ticks no wall is nearer than that ahead of him). The tests hold the original's trace tick for tick by a checksum (`TheOriginalCameraIsUnchangedTickForTick`), and the enhanced one never past a wall nor hiding him, never showing his front down M05's hallway, and no jerkier than the original (`TheEnhancedCameraStaysInsideTheWallsAndBehindHim`).

As of before the rebuild (`7617d7c9`'s camera; the enhanced rows taken before the leans and the follow's curve, as last tabled):

| walk | camera | blocked | after 1 s | past | hidden | front | turn peak / 95% | change peak / 95% | way ahead in frame |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| a | Original | 29% | 15% | 1% | 1% | 11% | 253 / 207 | 5,044 / 1,695 | 43% |
| a | Enhanced | 38% | 25% | 0 | 0 | 2% | 85 / 85 | 96 / 81 | 55% |
| b | Original | 46% | 16% | 0 | 0 | 39% | 96 / 82 | 962 / 456 | 0 |
| b | Enhanced | 46% | 17% | 0 | 0 | 31% | 87 / 87 | 799 / 242 | 0 |
| c | Original | 2% | 3% | 32% | 32% | 0 | 43 / 34 | 406 / 166 | 25% |
| c | Enhanced | 0 | 0 | 0 | 0 | 0 | 62 / 52 | 73 / 60 | 64% |

With the leans and the curve, (c) was 0 blocked, its turn 47 / 33, the turn's change 94 / 88 (110 at the 95th by the last count), the way ahead in frame 79%. On (a) his back is to the door, so the camera arrives beside him and swings behind as he runs off: the view ahead is blocked until it's round, and his front shows for a moment. On (b) I07's camera object holds the view for the first 80 ticks; the swing after it is the turning's peak. On (c) the original's camera is in the tree wall a third of the time. The nearest the eye came to his chest on the walks is 2.0.

**The arrival census** (`CameraCensus`; `hbht camera census`; `TrekCameraTraceTests`' `EveryArrivalUnderTheEnhancedCameraFramesHimAndComesRound`, about twenty seconds, side by side). Every teleporter in the plugins arrived through for 3 s under each camera, with three walkers (`CameraStick`): **steer**, a player steering correctly into the room, each tick pushing whatever way of the camera's heads him along the way he arrived facing; **rest**, the same after half a second at rest; and **up**, the stick held up from the first tick whatever the camera does (with a front view it walks him back toward the door, as in the original). Of 894, 464 are taken by a camera object and skipped, 6 can't be made, and 424 are traced (289 interior, 135 outdoor). Seen: his chest in the frame and in sight at the first tick. Past, hidden: ever, for a tick. Went in: ended at least half a unit further in along his arrival heading, not back through a door; back out: through a door or behind where he started. Round: at 1.5 s (in brackets, 3 s) the look within 45° of the way he faces with the way ahead in frame. Out: the share of the first 1.5 s his chest is out of frame or hidden. Lifted: the share of ticks the pivot is more than 0.5 over his head. Turn: the view's fastest turn in the first 2 s, the most and the 95th percentile, °/s. Wander: his greatest distance off his arrival line in the first 2 s, 95th percentile. Ahead: the way ahead in frame over the 3 s, mean.

As of before the rebuild (the enhanced rows taken before the leans, the follow's curve and the reach, as last tabled):

| | camera | walker | seen | past | hidden | went in | back out | round | out | lifted | turn | wander | ahead |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| interior | Original | steer | 84.8% | 33.6% | 38.1% | 95.8% | 0 | 19.7% | 28.5% | | 5,400 / 319 | 1.57 | 7.2% |
| | | rest | 84.8% | 33.9% | 38.1% | 91.7% | 0 | 18.7% | 21.2% | | 5,400 / 316 | 1.21 | 6.9% |
| | | up | 84.8% | 24.9% | 26.3% | 27.7% | 54.0% | 87.5% | 12.9% | | | 4.82 | 10.6% |
| | Enhanced | steer | 99.3% | 0 | 4.8% | 98.3% | 0 | 81.0% (84.1%) | 3.3% | 2.1% | 93 / 91 | 1.51 | 49.8% |
| | | rest | 99.3% | 0 | 5.2% | 93.4% | 0 | 76.5% (87.5%) | 8.0% | 4.2% | 93 / 91 | 1.26 | 48.7% |
| | | up | 99.3% | 0 | 4.5% | 78.5% | 10.7% | 96.5% (96.5%) | 2.7% | 2.0% | | 5.68 | 51.5% |
| outdoor | Original | steer | 34.8% | 71.1% | 71.1% | 97.0% | 0 | 71.1% | 61.6% | | 136 / 118 | 1.39 | 46.4% |
| | | rest | 34.8% | 71.1% | 71.1% | 97.0% | 0 | 61.5% | 63.8% | | 137 / 118 | 1.00 | 43.1% |
| | | up | 34.8% | 71.1% | 71.9% | 94.1% | 2.2% | 73.3% | 61.6% | | | 2.46 | 49.4% |
| | Enhanced | steer | 100% | 0 | 3.7% | 97.0% | 0 | 95.6% (91.9%) | 0.9% | 0.6% | 90 / 90 | 1.40 | 73.6% |
| | | rest | 100% | 0 | 3.7% | 97.0% | 0 | 93.3% (94.1%) | 1.8% | 1.0% | 90 / 90 | 0.98 | 70.7% |
| | | up | 100% | 0 | 6.7% | 87.4% | 7.4% | 99.3% (99.3%) | 2.1% | 1.4% | | 6.02 | 77.0% |

By the last count, with everything since: seen at the first tick 99.3% interior and 100% outdoor; the boom across collision in 3 interior arrivals (the furniture rule's passes, none under collision's own limits); ever hidden 5.2% and 3.0%; went in 97.6% and 97.0%; round by 1.5 s 78.5% and 94.8%; the swing's peak 93° a second. Round isn't monotonic, as it asks for the way ahead in frame too, which a wall a few units ahead takes away. The frames chosen: interior, rear 30.1% full and 13.5% close, side 29.4% and 8.0%, front 14.9% and 0, authored 3.5%, lifted 0.7%; outdoor, rear 60.0% and 14.1%, side 16.3% and 3.0%, front 3.7%, authored 3.0%. Without the close frames (`CloseFloor=99`) the interior's fronts were 27.7%. The original's 5,400°/s turns are its own cuts at the arrival. The two unseen at the first tick are lifted (Overworld O25's door into map set 9's D02, and map set 12's C03 into C01), a beam in the way of even the lifted view. Ever hidden is brief (1% to 10% of the 3 s, one 18% and one 26%), under every kind of frame, and in half of them the pivot is lifted at the time, likely passing under a lintel or a beam as the arm lets out; the census lists them.

**Tight places** (`CameraTour`, `CameraJerks`, `CameraFeel`). `CameraTour` plans a player's walk round a place: the floor sampled on a half-unit grid, the cells walkable from where he arrives (a step under 0.45, his width clear at hip height), each cell's clearance, and a route along the middle of the passages (a step costs more near a wall, much more within 0.75) to the furthest place, on to the place furthest from both and back, stopping 1.5 s at each, a waypoint every 1.5; `CameraTour.Around` circles a point, and a list of stops makes the turn-back walkers. `CameraTrace.Run(…, tour: true)` walks it steering correctly in the camera's frame, passing a waypoint he makes no headway to for a second and ending if three go by in a row. `CameraJerks` takes every run of ticks the camera's acceleration through space passes 150 a second², or its view's 400°/s², as one event, and puts it down to the boom's part that moved the camera most at its peak (pivot, arm, yaw, pitch) and within that to what drove it (the backstop, the arm's approach, the lift, the pivot following, the sight cap, the whiskers, a lean, the swing, the yaw's approach: `EnhancedTrekCamera.Last`, a `TrekCameraTick`). `CameraFeel` sums what a player would feel over a run: backstop cuts a minute, the camera's peak acceleration through space (cuts left out), and of the ticks he stands, the share he's out of the frame or the arm under the close floor. The tours used: Port Saiid's E01 cave (map set 2, from the Overworld's B15), GwerniaCastle's M05 corridors (from I07), map set 13's C03 (from M06) and E03 (from M01), map set 6's E05 (a room of tables, from the Overworld's P22), and G01's table, hugging (0.8 off, laps both ways) and 2 off. `TheWalkingWedgeStaysInsideItsClampAndOffOpenPaths`, `ATurnBackIsOneCalmTuckAndOpenGroundIsUnchanged` and the furniture test run them. "Excursions" across the rig are the arm falling 35% within half a second.

**The measure walks** (`CameraMeasures` over `MeasureWalk.Standard`; `hbht camera measure [<walk>]`; `TrekCameraMeasureTests`). "Forward" holds the stick forward alone; the others are steered along their path by the stick read along the look. Pressed is the share of ticks after the first second he moves under a quarter of his usual speed over a tenth of a second. The walks: (c) and (d) forward along C15 from (2.8, 23.9) and (38, 10), +X, which under the original's camera end pressed into the trees at the bend's corner (27.9, 21.4) and in a dead end at (69, 16.5) (the last count with the enhanced camera: all 50.4 of (c) and 46.4 of (d)'s 49.4, never pressed); open ground in C14 (40, 53) and the pond walk; up and down D08's slope; sneaking past E14's encounter #4 from (38, 27), 11 off at its nearest; a container (C14 #47) and an npc (C15 #32) passed 5 aside; drift past the npc and the hunter held forward; G01's street (map set 8) from (62, 20) along +Z.

**The recordings** ([cameras](cameras.md#the-camera-recordings)). The user's play under `--record`, replayed headless with `hbht camera replay <recording> --same-path --log-as <name> [--trek-camera enhanced,Name=value,…]`: his stick is turned by the look the recording's camera had each tick, so he walks the path he walked and only the camera differs, its camera log written beside the tape. A same-path replay can't show what he'd steer differently under the new camera, and holds him to the path only where no wanderer's walk reads the camera (in D09, with 24 wanderers, he ended 3.7 off). Over those logs:

- `tools/camera/trek_measures.py <log name>…`: the measures side by side (the look off his travel, where he is 2 s on off the screen, the lens against a wall, the arm, the turn rates and their change, turns back, standing turns, the ground ahead on a slope).
- `tools/camera/trek_response.py <folder prefix> <log name>…`: the view's turn toward his travel by how far off the view his travel is, the median, which is rule 6's measure, and turns back a minute.
- `tools/camera/trek_moments.py`: the stretch before each note of Nov 20, 2026.
- `tools/camera/trek_series.py <recording> <from> <to> <step> <log name>…`: a stretch tick by tick.
- `tools/camera/hands.py <log name>…`: the camera changing hands. How the boom's fit moves leaving a tight place (each opening's channels: how far apart they start and end, how long the last goes on alone, runs and reversals inside one move), the yaw's relays, corners (its acceleration changing by over 60° a second² in a tick) and steps (over 150), how often what has the yaw changes (the log's `hands`, section 3) and the corners and steps within 3 ticks of a change, and the arm's stalls. It reads the logs through `camlog.py`, which caches each as `.npz` beside it.

**The tests.** `tests/HBHT.Core.Tests/EnhancedTrekCameraTests.cs` holds the boom on small worlds: the arm from either side and under a drawn-only ceiling, arriving, a teleporter's point, the unchosen swing, backed against a door, a closet, the fade, the follow's curve, weaves and blips, standing and coming to rest, a turn landing, the reach and the pan, the sight lean, slopes, furniture beside a settle. `TrekCameraLeanTests.cs` holds the bend, the nudges and sneaking. `EasedTests.cs` holds the one motion. The real-data ones are `TrekCameraTraceTests`, `TrekCameraMeasureTests` and `ConversationEndCameraTests` in `tests/HBHT.Rom.Tests`. `StartEarlyTests` hold the battle's follow camera.

## 12. Traps

What was tried and taken out, each with why. The numbers are from the rig and the recordings as they were then.

**Turning the view**

- **A leash**, the boom turned by his step across the view. It answers every step at once and at every angle; the follow's curve does what it did in a turn, and its dead angle is what a leash can't have.
- **A pan toward the way he goes**, by a share of how far the boom had to come round. The look is what the stick goes by, so it turned his travel as it moved, and it eased home after he stopped ("a weird little jello movement").
- **The wall-ahead rule** (no swing behind him with a wall within 6 to 10 ahead): he was going to what was at the wall. It held the yaw in front of him for 1.25 s and 5 units of M05's hallway, and at nearly every start in E01's cave.
- **A settle behind his facing only from 100° round**: 78° off, a chest in a corner stayed out of the view.
- **Leading the view by how fast his travel turns.** The view turning for his turning kept a walker holding forward turning past C15's bend. Leading the yaw's *goal* by his way's turn rate (tried more than once) is worse: the boom's error is the stick's angle plus the pan, so it's a loop with gain over one through the curve's slope; a held 10° stick ran away to 50° a second. The reach pans the look within its cap and never moves the yaw's goal.
- **A lead of the boom's own turn** (`LeadTime` 0.4 s of it, at most 14°), replaced by the reach: it added 5° to 7° a second all through a wide turn, where the reach comes in as a turn begins. With the reach, `TurnAccel` at 150 left the view at 80° a second at 60° to 90° off and 75 at 90° to 135°; it's 200.
- **Leans on the look's pan** left the camera's place where it was but him off the middle of the view, and standing so (46% of standing ticks more than 5° off). Leans summed into the yaw's goal before that swung the camera's place the other way. They move the yaw's goal now and are answered directly (`LeanFollow`).
- **A lean of the yaw's goal the curve doesn't see.** In a steady bend the eye sits off behind his travel by the lean less the curve's error, so taking the lean out of the error the curve reads leaves the eye where it was, whatever the lean: a 30° sight lean bought 9° outward, and round a hill 10 across at 21° a second the point stayed hidden all the time. The curve must see the whole error; bound the rate the lean adds instead (`SightTurn`).
- **A sight lean let further and faster.** Over 164049, 125900 and 125741, where it's out the point is hidden 57% of the time against 72% without it; with `SightTurn` 40 or 60, 54%; with `SightTurn` 35, `SightRate` 15 and `SightBound` 45 together, 51%. Not worth the faster turn.
- **`TurnJerk` 800**: turns back 18.7 a minute against 16.0 at 1500, and the yaw's corners no fewer.
- **The eased arrival while urgency, the tight swing, a planned turn or sneaking acts**: the census's steering walker had more cuts (4.1 against 3.9 a minute) and excursions (5.9 against 4.9).
- **The yaw's speed as the curve's rate tick for tick**: a stick eased back dropped the turn at the brake and the view sat 9° to 12° off for 2.7 s (162804, "locked into an angle").
- **The urgent and tight accelerations as the yaw's brake** (600 and 240° a second²) stepped its speed by 8° and 15° a second in a tick as he stopped.
- **The stop seen late.** His eased travel kept the old lead alive 0.4 s after the stick let go; the look's bearing reversed in 13 of 18 turning stops. Every stop is read from the tick the stick lets go (`walking`).
- **A settle aimed behind his travel while his eased travel outlasts the stick**: his travel trails his facing through a bend, so the settle slowed toward a goal 9° short and changed its slowing when the goal moved (193354, tick 2570). The travel's goal doesn't override a settle that has taken it.
- **The pan let home at once as a settle carries on** held the look still until it was spent and then let it go on with the boom (the look at rest for a tenth of a second, then 12° a second). It comes home in step with the settle.
- **The standing settle given up as soon as the look ahead or the boom read short** of the room it asked for: it parked the view where a bed's post grazed the boom, and with the close quarters' lift under the upper bunk the arm flickered between 0.25 and 0.7 for five seconds (interior ticks under 40% of the arm 8.7% against 6.1%).
- **Choosing the way round by room when the short way round is whole** sent G01's table turn-backs the long way round, 5.1 s against 2.7. On open ground a turn-back is the follow, tick for tick.
- **Whiskers while walking**: a goal pushed off his travel steered him off C15's forest path between the trees behind him (holding forward got 27 of 50.4). Walking, the arm takes the tightness.
- **A wedge that acts merely because behind is short of room**: on a forest path the boom where it is often has room, and that's nothing to act on. And a wedge released on reaching its goal let go while behind was still cut.

**Reading his travel**

- **His travel eased by 0.2 of the gap a tick**: a body pressed into a wall jitters back and forth, which read as travel and turned the yaw, and the stick with it, round and round. It's 0.05.
- **A teleport's set-down read as travel.** Pushed out of a wall after it at about 0.9 a second, from GwerniaCastle A07 into A05 and Port Saiid's A09 into the Overworld the view wheeled round behind him though he never moved, ending on top of his head against the door. Only the stick's movement is travel.
- **A proportional pivot**: a body jittering against a cave wall moved it, and the camera, in steps of 600 a second² about two hundred times a minute. The pivot's speed and change are capped.
- **The reach's speed un-eased**: the arc's curvature took the 30 fps ripple of his steps into the look.
- **The reach's pan uncapped**: the trace's C15 bend turned more sharply than the original's camera (the turn's change 321 at the 95th percentile against 166).
- **A pan with no dead zone** on a straight road wove the look as a direct function of the reach's geometry, a loop through the player (look turning back on straight outdoor running 12.4 a minute; 2.5 with the dead zone).

**The arm**

- **Two one-sided sweeps** in place of one either-sided sweep; a drawn ray that absorbing surfaces stop (M05's light shafts stopped every ray).
- **Slower arm rates** (1.5, 3 and 1.5 s): a dip of half a second kept the arm close for two or three. **Faster** (4, 8 and 0.8 s): interior ticks under 40% of the arm fell (4.7% against 6.2%), but the census's excursions rose to 6.7 a minute against 4.7, the breathing an earlier round took out.
- **The arm in faster when the look ahead warns** (`ArmInAccel` 160, `ArmIn` 20): backstop cuts fell from 4.2 to 2.9 a minute, but interior ticks with the arm under 50% of its length rose to 11.5%. 162549's cut at tick 1255 (3.28 to 1.36 in a tick, the look ahead at 1.30 four ticks before) is still the backstop's.
- **`ArmConfirm` while walking**: waiting on a wall the look ahead saw left it to the backstop (census cuts 5.5 a minute against 3.7).
- **The look ahead carrying the pivot along his path's arc** (`PathAhead`): it was at his full speed at once and curled back toward the camera in a turn-back, and over the third round's recordings it drew the arm in for room that was there on 47% of the ticks it read under 2, against 28% straight on, with half again as many interior ticks under 40% of the arm; G01's table laps had an excursion and M05's turn-backs tucked at 6 a second. A bend's outside wall does make the straight-on look ahead read short, but the arm's way out answers it better.
- **A longer look ahead** (a second of turn) kept the arm short through turns that hadn't come, and standing at a wall more than doubled the ticks the arm was under the close floor. **A look ahead stopped at the wall itself** put the predicted pivot against the trunk and drew the arm in to nothing as he stopped short of a tree.
- **The look ahead after the stick lets go**: the pivot's glide onto its place, carried on at its speed, put the arm against a bunk bed beside him; carried to its place over him, it drew the arm in beside the same bed.
- **Close quarters from a camera held further out than the boom**: at (b)'s camera object hand-off the view taken up carried the close quarters of where the camera had last been, so the pivot lifted and the arm, longer than the boom, was cut back by the backstop as it rose (acceleration peak 867).
- **No look ahead at all**: the census's walkers pressed into a wall were out of frame a little less (1.7% against 2.3%), at 12.7 backstop cuts a minute.
- **A slow-averaged arm for E01's cave** wasn't built: the cave isn't narrower than the boom (the tour's median arm 3.35 of 3.5); its pops are swings round with the yaw 145° to 157° off.

**Arriving**

- **Behind him, the arm collapsed and the camera lifted over his head**: "poor as a framing device". **Front frames before close ones**: without the close frames the interior's fronts were 27.7% and the swing after a median 100° against 80°.
- **A teleporter's camera point taken wherever it is**: 35 of the census's didn't show him.
- **A fall's rescue framed like a door**: framed beside a body pressed into a corner, it turned a walker holding forward along the new frame.
- **A conversation's end taking up the last shot's place**: up to 260° of swing on Port Saiid's piers.

**The leans**

- **The bend's blockage from the nearest of the middle three sweeps** (12.5° apart): a wall he ran alongside within a couple of units met the side sweeps inside 4, so the lean was whole (25° to 34°) all along any wall.
- **The bend leaning up against the wall**: it wheeled him round along it, view and stick together; four of the census's interior arrivals saw his front for it.
- **The bend sweeping the eye's walls** (`SweepWalls`: under 0.45 up, see-through left out) read neither an invisible wall nor a bank of plain collision far shallower than a wall, which between them bind much of an open path: C14's pond leaned nothing.
- **A bend's lean ramping at full rate in a tick or two**: the lean and the pan moved bang-bang at their caps, and the lean's gate on the pan snapped it off in a step.
- **A shorter bend reach** (8) stops (d)'s walker rounding C15's bend.
- **A fan of where the ground carries on** (ground facing up, from 2 over him to 4 under, at 2 to 12 units over ±75°) was measured and not built: its open heading goes with where he is 2 s on by a correlation of 0.14, is on his turn's side for 47% of his turns, and is more than 10° off straight on 44% of the ticks he then goes straight.
- **Keeping a lean off while its leaned place wouldn't see his chest** didn't change how many arrivals hid him.
- **The stick read with the nudges taken out**: the user ruled it out (rule 1). A whole hunter's nudge then drew a walker toward the hunter: `HunterShare`.
- **Sneaking letting go at the watch's edge**: the user chose to let the player decide, by letting Sneak go.

**Slopes**

- **The look tilted down going downhill in the open**: with the boom raised by the slope's 5° the look was 27° to 36° below level, and the horizon off the top of the screen on 71% of descending ticks (6% on the flat). Going down in the open the boom lowers instead (15° at the median, horizon off 24%, the rest stairwells and close quarters).
- **The ground probe alone** found nothing on the Lighthouse's winding stair.

## 13. Left

What's open, each with what it would take.

- **Four tests of what the player sees sit a tick or a few percent past their thresholds** under the one motion, and are left failing for the user's word, none edited: `TrekCameraTraceTests.TheEnhancedCameraStaysInsideTheWallsAndBehindHim` (C15 bend's 95th-percentile turn change 178 against the original's 166: the swing behind him fades in, so its braking falls inside the count); `StartEarlyTests.ASideOnWalkBringsTheViewRoundALittle` (2° by tick 51 for 50, 5.9° by a second for 7: the turn before the walk fades out where it stopped dead); `AHeldStickMakesASmoothArcUnderTheFollowCamera` (45°: 6.7 for 6, the same ride between the curve's 25° a second and the cap's 34 in another phase); `TheWatchingEyeKeepsClearOfWhatIsDrawn` (the aim's ridden pan passes the same surface at the same 0.35 as it did, but its first tick is now just outside the clearance, so the next three aren't counted as inherited). Battle-only fades and jerks for the follow camera pass one and fail another.
- **The arm stalls more**: 0.81 times a minute against 0.55, coming out and pausing before it carries on. A look ahead whose dips are confirmed over a few ticks while he walks, as they are while he stands, would be the thing to try.
- **A room that blips shut for a few ticks** (a furniture decision changing as the pivot glides on after a stop) cuts the arm in at the backstop and lifts the pivot a third of a unit for a second, since closeness goes with the draw's move: beside GwerniaCastle I05's bunk beds it's cut to 0.26.
- **The battle's watch shows one tick of the wrong aim** when the follow camera is still moving as an action is committed and the plan's first cut comes as the bridge from it ends ([the battle camera](battle-camera.md)'s driver, not this class): an arm that fades out of its move in keeps the scripted fights clear of it.

- **Two close calls** (section 5). The wedge and the tight swing by room each stay by a margin near the census's noise; without the tight swing by room the C15 trace's bend turns more evenly. Repeating their experiments on more recordings would settle them.

- **The sight lean in play.** It was measured only on the tapes' paths: how a player steers under it, and whether 10° a second and 30° read as calm, is for playing. Many hidden points it doesn't try for are straight uphill runs, where the point, level with his head, is under the rising ground: a sight test against the point at the ground's height plus his head's would tell those apart. Interiors are left out (hidden 9% of ticks, a quarter second at the median, either side).
- **The arm against the backstop.** A faster way in where the look ahead warns early halves the cuts but keeps the arm close more often indoors (section 12); a way in that eases only for a warning held several ticks is untried.
- **The numbers want playing.** The curve's shape and how quickly it takes up, and the reach (`ReachShare`, `ReachPanMost`, `ReachGrow`), were set from recordings made under other cameras. A wide weave of a second or two each way is followed; whether that reads as decisive or as too much is the user's to say.
- **A held stick is a circle.** With the stick the camera's, a stick held at a fixed angle is a fixed angle between the view and his travel whatever the camera does, and he runs a circle; how fast the view turns sets only how tight. The reach and the longer boom show up to 16° and a little more of what's ahead and tighten the circle. Whether the view should turn slower for a stick held near a right angle (a wider circle, more of a run across the view) is untried.
- **The bend's lean fires running at a thing he means to reach** (a building's wall ahead, more open to one side): the view turns up to 18° off his way, and he with it (the user's "lots of wiggling back and forth outside", in part). It wants telling a path's bend from a wall he's going to.
- **Seeing round a bend on open ground.** On an arc 11 across at 24° a second the boom trails his way by about 25°; through 125900's long bend the look is panned 10° median toward a point 10 on and the boom 0.4 longer; whether that's enough is the user's to say. Further out and higher wasn't tried: pitching up loses the skyline. His trajectory can't say a corner is coming before he turns, only the world can; the bend's lean reads nothing through 125900's bend (grass all the way, a ledge, nothing in his way within 12). Over the third round's recordings the lean is over 2° on 23% of outdoor running ticks, points the side he's on 2 s later on 69% of them, and is there his way for 20% of his turns of more than 20°. Most of his turns outdoors are over open ground, his own choice.
- **A swing through a pinch.** Where the camera has to come round him in a place too tight for the boom (E01's passage a unit wide, from its teleporter's authored point in front of him; a corner of GwerniaCastle O09), it still passes within 1.2 of his head, his model fading. Three cures, the user's to choose among: a cut to behind him (which turns the stick's way under a held stick, so wants the stick kept to the look it had until it's let go or moved, which the user has ruled out for continuous cameras); letting the camera out of bounds through the swing (the user's idea; it wants the drawn world's rays to tell a surface's back from its front, which they don't); or over him, the pitch raised through the swing so the boom passes above his head.
- **Small rooms with something in the middle, and winding stairs.** The Lighthouse's fire room (he circles the fire; the camera at a tangent looks outward) and its stair (65° a second of turn). GwerniaCastle I05's bunk beds: standing beside one, a settle or a turn on the spot takes the boom across a post, the arm cuts to 0.4 and is close for a second and a half. These want a room's own camera, as the original's authored ones are: a place found for the room that sees its floor, kept while it serves and panned after him (the battle camera's rule of a shot kept while it serves; the user's idea of pinned cameras in tight interiors).
- **A turn-back early in an arrival's unchosen swing**, before his travel has turned 90° from it, still pops; the wandering walker's corner trails (60° to 90°, behind not cut).
- **Standing pressed into a wall**, the census's walkers are out of frame a little more often with the look ahead (2.3% against 1.7%).
- **Arrival bands don't prefer clearance beside the lens** between otherwise equal frames (Port Saiid A09 into C15 frames him with a building filling the right third).
- **Arrivals hidden for a tick.** With the leans on, more arrivals hide him for a tick (interior 11.3% and outdoor 5.9% against 8.5% and 4.4%, an earlier count); of 41, 30 still do with the bend, nudges and slope all off, the bend alone accounting for 8 and the nudges for 6. The cause isn't settled: likely a lean holding the camera off his travel past a jamb or under a lintel for a tick, or the bend steering him nearer a corner.
- **Interiors' corridors weren't measured for the bend**: its lean is nothing walking along the axis.
