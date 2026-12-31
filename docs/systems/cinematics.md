# Cinematics and the Theatre (roadmap M2)

How the port plays the four pre-animated cinematics, a mod's own with [shots composed](#composed-shots) of the game's places and people, and the System tab's Theater, which plays them again. Addresses are 1.0's: `Cinematic.Load` `0x80053880`, `Cinematic.Tick` `0x80053934`, `Cinematic.StartShot` `0x80053e4c`, `Cinematic.EndCase` `0x80053c20`, the captions in `cinematictext.cpp` (`0x800545d0`–`0x80054ca0`), the box `TextBand` (`0x80055800`), and the menu in `theatermenu.cpp` (`Theatre.Build` `0x80044444`). The symbol map has the rest. The tables themselves are in [hardcoded-content](../formats/code-tables.md#scripts-and-cinematics).

`CinematicPlayer` (`HBHT.Core.Cinematics`) is one playing, which the session steps a tick at a time and ends itself (`GameSession.Cinematic`, its `EndCinematic` transition going out before what follows); `CinematicLayer` draws what each tick left in the runtime and plays the music it says; `CinematicScreen`, with the shot's `CinematicView` in it, is the picture, which [the editor's timeline](editor.md#a-cinematics-timeline) draws with too (`HBHT.Views`); and `TheatreMenu` is the page.

## The records

`aidyn:cinematic/0`–`3` are the opening ("Gabrion's Search"), the Shadow's ("Shadow Self Merge"), Roog's ("Rooughah Naming") and the ending ("Coronation of Alaron"). Each has its Theatre title, its done flag (3, 569, 590, 601), and its shots: the scene, its Borg6 and the animation's length, the music, the near and far planes, and the shot's captions and fades. The table stores the captions' and fades' times halved; the importer doubles them into ticks from the shot's start, as the game does (each shot's last fade ends on its animation's last tick). A caption list is always one shot's.

## Playing

The original runs a cinematic as game mode 0xE, stepped by the frame's ticks, uncapped. The port steps it a tick at a time, so it plays at 60 frames a second.

- **It starts** (`Cinematic.Load`, `Cinematic.Begin` `0x80053b74`) by clearing every sound and stopping trek's music, asking for it again so it starts over afterwards, copying the leader's name for the captions, freeing the HUD and making the caption box. Presses made before it are drained.
- **A shot** (`Cinematic.StartShot`) loads its scene with the clock at 1 and the table's planes on its camera, and plays its music. The scene steps before it draws, so the first picture is time 2, and it draws while the time it would step to is under the length − 1 (`0x80053a28`): the last picture is length − 2. The tick that fails draws nothing and frees the shot and its music (`Cinematic.FreeShot`, `0x80053ad8`); the next starts the next shot and draws it. So there's one tick between shots with nothing drawn, which the port shows as the last picture held, and nothing else between them: no fade but the table's, and in a mod's, [a dissolve](#dissolves).
- **The end:** after the last shot, two more undrawn ticks pass before `EndCase`.
- **B or Start**, newly pressed, skip the rest of it, from its first tick (`Cinematic.ReadInput`, `0x80053d18`); nothing else is taken. The press frees the shot at once, and the end comes the tick after. In the port B skips so (`CinematicPlayer.Skip`), and Start brings up [the short pause](pause-menu.md#the-short-pause) with Skip, Options and Quit Game, its cursor on Skip, so Start then A still skips. While it's up the cinematic holds its shot and time, and its music holds with it (`GameAudio.Hold`), so it resumes in step; closing it goes on from there.
- **The music** is the shot's sequence, looped and centred, at the louder of the sound and music volumes as they are when it starts, each × `255.0f` and truncated (`0x80053f48`), with the pan the literal 0x80 (`0x80053ed4`), the engine's centre. Each shot stops its own, so nothing plays across shots or after the end.

### Music across cuts

**The port's own,** for mods that recut shots: one piece can play on over several. The original always starts a shot's music with it, and none of the base game's shots use this.

- **A shot does one of three things:** with `music` it starts that from its beginning, even where the same sequence was playing; with `musicGoesOn` what the shot before was playing plays on, at the volume it started at; with neither it's silent. A chain of shots that go on carries one piece through them all, and going on from a silent shot is silence.
- **The undrawn tick between shots** keeps the music only if the next shot goes on with it. A skip and the end stop it whatever comes next, and the short pause holds it as any.
- **`musicGoesOn` on the first shot, or beside `music`,** is a problem (`RecordRules`). Played anyway, the first shot is silent and `music` wins.
- **`CinematicPlayer` decides:** after each tick `Music` is what sounds and `MusicStarted` whether it starts then, and `CinematicLayer` only does as they say.
- **`CinematicMusic.At(cinematic, shot, time)`** works the same out from the record, with the ticks it has been playing, each cut's undrawn tick among them: for starting midway (`--cinematic`, by `GameAudio.StartMidway`) and for scrubbing. Times are the scene's, as `CinematicPlayer.Time` has them, so a shot's first picture is 2, and one after its last picture, its length − 2, is the undrawn tick.

### Dissolves

**The port's own,** for mods. A shot with `dissolve` comes in through the one before it over that many ticks, as a video editor's cross dissolve does, both going on moving. None of the base game's shots has one, and a cinematic without is played as the rest of this says.

- **The one that's going plays its own last ticks,** and the next starts that much sooner, so a dissolve shortens the cinematic: by its length, and by the undrawn tick between two shots, of which there's none here. It couldn't go on past its length, as a baked scene has nothing there. An author who wants more of it makes the shot longer.
- **How much is seen of each** goes by even steps. On the i-th of D ticks the next is i/(D + 1) of the picture (`CinematicLeaving.Seen` is the other's), so that the ticks on either side are the first and the last step, and no picture is there twice.
- **Never more than two at once.** One is played over no more than the pictures the next has, nor than the last has left once it has dissolved in itself, or all but one where it cut in, as it's to be seen first (`CinematicShot.Dissolves`). `ShotRules` says when that's less than was asked for, and which shot is too short.
- **Captions and fades are due by their own shot's clock** all through, so what's timed to someone's words stays with them. There's still one caption and one fade at a time, over both pictures: a new one takes the last's place, and where both shots have one on a tick it's the newer shot's. What the last shot has left to say once it's gone is never seen.
- **Music** that the next shot starts, starts as the shot does. One that goes on goes on. One with neither leaves the last's playing till that's gone.
- **In the timeline** a tick in one is of the shot that's more to be seen, so what's put in there goes in that one's list (`CinematicTimeline.ShotAt`).
- **The first shot's** is from the game as it was: `CinematicLayer.Play` keeps what was on the window, which fades over the picture and under the captions. A cut-scene ends in black, so one whose end goes on to such a cinematic (`script.ended`, by `Triggers.GoesOnToDissolve`) stays as it is for 10 ticks more, with the conversation box gone, and isn't faded out. Where a condition on that trigger is Lua, which isn't run to find out, it fades as ever and the shot comes in from black. After a battle and in a new game there's only black.
- **Out of the last shot into the world isn't done.** `TrekLoop.Resume` and `CutScene.Start` each fade in from black at their own rate, with trek's world built afresh where it had gone, and a cut-scene's box and presses wait for the fade. It would take a flag on the cinematic that has whichever comes next begin with no fade, the last picture kept over it by the runtime till the world has been drawn once, and presses held till it's gone.

### Sounds

**The port's own.** A shot's `sounds` are what its author has heard in it, beside its music: `sound`, any sequence there is, at `start`, by the clock its captions go by. The base game's cinematics have none, and for a cinematic with none and no [composed shot](#composed-shots) nothing here is made (`CinematicSounds.HasAny`), so they're heard as they were.

- **The list is the cinematic's shot's, as captions and music are,** for baked and composed shots alike. A list in the `shot` record, as effects have, would leave baked shots without any, or be a second list with a second lane. The cost is that a composed shot played by two cinematics has its sounds in each.
- **`length`** left out, it plays once. With one, what's over sooner begins again, and what's longer is cut short.
- **`volume`** is a share of 1. The engine's gain goes by its square, as for all it plays, so 0.5 is a quarter of the height. **`fadeIn`** and **`fadeOut`** are ticks, and one that's cut short dies away over two at the least, so that it doesn't click.
- **It goes on past its shot,** over a cut and through a dissolve, in full, till it's over or the cinematic's last picture is. Its length is counted in every tick, those that draw nothing among them. One set to begin after its shot's last picture is never heard, which `ShotRules` says.
- **`on`** someone or something of a composed shot's cast, or at a `position` in it (both: that far from them, turned as they are), it's heard from the shot's camera ([how](#heard-from-the-camera)), each tick anew. With the shot gone it stays as it was last. Otherwise it's in the middle.

`CinematicSounds.At` says what's heard on any tick, from the tick alone, and `CinematicSoundMixer` has `GameAudio` play it: what comes on starts as far in as it is, what's there has its loudness and side set, and what's gone stops. It goes by what each sound is (`CinematicSoundId`), so nothing plays twice, and stops only what it started. So playing from the middle, scrubbing and playing again are the same, a skip, an end and the editor's pause stop all of it, and the game's short pause holds it with the rest (`GameAudio.Hold`).

### Captions

- **A shot's list** replaces the last and starts its clock at 0 (`Cinematic.SelectCaptions`, `0x80054ca0`); a shot without one leaves the last list and its clock as they were. The clock counts the drawn ticks, so it's the scene's time less 1.
- **A caption** shows from the tick its start falls due, for its end less its start (`Cinematic.ShowDueCaption` `0x800549ac`, `ReadCaption` `0x80054a90`, `DrawCaption` `0x80054784`). One shows at a time, and a new one replaces it at once; none in the data overlap. There's no fade in or out, and the box shows only while a caption does.
- **The party leader's name** goes where a caption says "Alaron", and in capitals where it says "ALARON" (`Text.ReplaceAll`, `0x800548f0`). The importer writes those as `{player}` and `{PLAYER}`, scripts' own token and its capitals, and `ScriptRunner.Named` fills both.
- **The ending's last two captions never show:** its fourth shot (Borg6 `0x2098`, 1481 long) lists "Friends, here is your King." at 2160 and "Long live Gwernia!" at 2400, after the shot has ended. The port does the same.

### Fades

The table's fades (`Cinematic.StepFades`, `0x800541f0`) run on a clock from each shot's start, on the drawn ticks, with the overlay's colour carried across shots.

- **A fade starts** on the tick its start falls between the clock before and after. That tick takes the ticks since it was due as well as its own: a fade due at 0 starts two ticks in.
- **Its ramp** is its length less 4 ticks, and the overlay stays 64 ticks after its ramp and hold, then stops being drawn at all. A fade of under 10 ticks (the Shadow's lightning, 8) ramps for its whole length and stops at once.
- **Colours:** black (0, 0, 0), white and red (255, 0, 0) rise from nothing; a clear one keeps the colour showing and falls from full. The colour starts black, so a clear fade on a cinematic's first shot comes in from black; the opening's first shot has none, so it cuts in. The alpha is the progress × `255.0f`, truncated (`ColorBytes.Single`, `0x800543fc`), over the whole screen, captions too.

## Drawing

- **The picture** is the whole 320 × 240 screen, cleared to black, through the scene's own Borg3 camera (all 45° at 4:3) with the table's planes. The port draws it in a world of its own, framed to the cinematic's aspect ratio (`CinematicRecord.Aspect`, 4:3 for all four) with black beside or above and below it, captions and fades inside the frame, the user's choice: drawn across a wide window, the shots show past the sets' edges (the castle's outside in the opening, actors waiting off to the side in the Shadow's).
- **The scene's own lights** light it, tinted by their animated transforms ([rendering](rendering.md#a-scenes-own-lights)). Nothing else brightens or dims a shot: its prim is white and its tint 1 (`BorgAnimLoadScene` sets it, and no cinematic calls `Scene.SetTint`), and nothing of the world applies: no sky, weather, tint or fog.
- **Billboards** face the camera, and **scrolling textures** move a step each picture, as each draw of a scene moves them.
- **Environment-mapped lists**, such as the opening's door hinges, look from the camera toward each node, as in 1.0, where a cinematic's scene keeps its own camera as its eye (the port looks from the camera everywhere) ([rendering](rendering.md#environment-maps)).
- **Nodes both turned and scaled** are posed from their tracks a whole transform at a time (`TransformTracks`), not by Godot's player alone, which sets a node's rotation and scale apart. The opening's spell in shot 2, a hemisphere flattened as it spins, needs it. Actors and the editor's model view are posed the same way.
- **Each tick stands on its own sample.** The original builds every node's matrix from its tracks' values each tick (scale, rotate about the pivot, translate: `Borg5Scene.PivotRotate`, `0x8009497c`), so a node turning about a pivot away from its origin keeps the pivot where it is however fast it turns. **Trap:** interpolating translation and rotation apart moves such a node off its pivot, as the purple cube on Ardra's sceptre in the ending's fourth shot shows (scene 0x2097's transform 145, turning 99.9966° a tick). So the port's clips have a sample a tick, which the views have Godot bake at that rate (`GlbFile.BakeFps`, [animation](../formats/animation.md)), not Godot's default of 30, and a shot's scene stays out of Godot's physics interpolation and stands on its ticks' poses; only its camera is smoothed (`CinematicView.Show`).
- **Mirrored models show their insides,** as on the N64, which culls a triangle by how it winds on screen whatever its matrix ([rendering](rendering.md#mirrored-models)). The Shadow in Shadow Self Merge is Alaron scaled by −1 across, so the original draws the inside of its far side, which reads as a darker Shadow facing the camera.
- **Particle emitters** don't run: the pool is stepped only from the zone engine's frame.

### The caption box

It's a `TextBand` with its grow flag (`TextBand.Create`, made by `Cinematic.CaptionsCreate` `0x800545d0`), a widget of its own that only the captions and the battle's log box use ([ui](ui.md#the-log-box)), not the conversation box's: the band `0x1C4` from (0, 200) to (300, 230) and the gradient `0x1C3` 11 tall above it, with the text at 25 across and 5 down, in the main font, (225, 225, 225, 200), wrapping at 295. It grows upward (`TextBand.SetText`, `0x80055a80`): when the text with 5 above and below is taller than 30, the top is 230 less that, so two lines put it at 198, three at 187 and four at 176. On the console the left bar hides its left end and the bottom bar its foot, so it touches the screen's bottom and left. It stops 4 short of the right bar because `SetText` lays it out again to the rectangle's right, 300, where the constructor had 320.

**The port** (`CaptionBox`, with the menu look `caption` for the text's colour and font and for the box) doesn't keep the right edge's slip, and lays the box out in the original's frame anchored to the screen's foot, so the text wraps as authored at any of the UI's sizes, the user's choice. The battle's log box is the same widget, but the port floats it as the conversation box instead ([ui](ui.md#the-log-box)).

## Composed shots

**The port's own.** A cinematic's shot is baked, a scene with its animation, as all of the base game's are, or composed: a `shot` record of its own, made of the game's own places and people, which the cinematic's shot names in place of the two. `length`, `music`, `captions` and `fades` are the cinematic's for both kinds, and one cinematic can mix them. [Modding](../modding.md#a-shot-of-your-own) has an example to copy, which a test plays.

### The record

`ShotRecord` has every field's meaning. In outline:

- **`place`**: a `chunk`, drawn with those around it, or a `scene` by itself; `hour` (noon) and `weather` (clear), which don't go by the game's, so that a shot looks the same whenever it plays.
- **`supposes`**: flags and what they're to be, over the game's own. Shamsuk's tower stands in a shot that supposes 458 clear, long after it has come down. A derived flag can be supposed too, and is then what's said whatever it's worked out from.
- **`cast`**, by `key`: an `entity`, a place in the party (`hbht:who/companion/1`) or the `model` of a thing, with its `path`, `cues`, `holds` and `looks`. A hold's `scale` is `actor.hold`'s, the size of what's held where it isn't its own. It and the looks are in the fields and not on the timeline.
- **`looks`**, by the `tick` each begins, are `actor.look`'s ([looking](scripts.md#looking-at-something)): `at` one of the cast by their key, or a `position`, a `turn`, a `nod` and a `tilt`, and the `ticks` it takes. Where a head is on a tick is worked out as it's asked for (`ShotActor.GazeAt`), and not kept with the poses, as whoever they look at can be changed without them. It comes of the tick alone, like the rest. `eyesOnly` is a glance, for a mod's own model whose eyes turn.
- **`expressions`**, by the `tick` each begins, are `actor.express`'s ([an expression](scripts.md#an-expression)): the `expression`, or none to take it off, its `strength` and the `ticks` it takes (`ShotActor.ShowsAt`). A model that blinks does so by its key in the cast and the tick, so a shot is the same each time and in whatever order it's looked at.
- **`camera`**: a `path` of `position`, `aim` or `aimAt`, `fov` and `roll`, or a `move` [from Blender](#a-move-from-blender) in place of it, and its [`shakes`](#a-camera-that-shakes).
- **`effects`**, by `key`: [what burns and bursts](#effects) in it.
- **`silent`**: which of [what it's heard to do](#what-a-composed-shot-is-heard-to-do) by itself isn't.
- **`weather`**: how [the weather and the wind](#weather-wind-and-lightning) change over it, by a `path` of keys, and `lightning`.

Everything that happens is a key with its `tick`, on the clock captions go by (the scene's time less 1, so a shot's pictures are ticks 1 to `length` − 3), and every list is keyed by its tick, so that two mods can each patch one key of the same path. **A key says only what it changes.** What it leaves out goes on between the keys about it that do say it, so a camera turns at one pace and moves at another.

`ShotRules` says what's wrong: a place that's neither or both, an entity with no body, an animation the actor hasn't got, an `aimAt` that's no one in the cast, and a key past the end of the longest shot that plays it.

### Why it's so

- **A shot is its own record,** not part of the cinematic's, so that two cinematics can show it at different lengths, and an edit to it leaves the order, the captions and the music alone.
- **On foot the ground gives the height,** and the one that's typed only says which floor, as in a house, where the roof is ground too. So walking follows the lie of the land with no keys for it, and nobody's feet hang or sink. `flies` puts someone at the height that's typed; a thing always is.
- **Nobody's feet slide.** The walk isn't played by the clock but by the way they go: each tick it's moved on until its steps have come as far as they have. They take the walk or the run, whichever's own pace is nearer what the keys ask (the walk, for the few whose run is no faster), ease into it and out over 15 ticks, and their steps are made a little longer or shorter so that the last ends where they do. So a pace far from their own hurries or slows the steps rather than sliding them. `ShotActor.PacesOf` gives anyone's own: Alaron 1.4 and 4.2 a second, Brenna 1.9 and 5.5, Shamsuk 0.9 for both.
- **They face the way they walk,** then turn to the key's `facing`, 10° a tick. They never walk backwards or sidle, the user's choice, as the game's animations have no such steps: a step back is an animation that [carries them](#carried-by-an-animation).
- **A cue starts on its own tick,** breaking off what they were doing, where the original waits for an animation's next way out. In a shot the time is what the author has.
- **The camera** goes through its keys on a cubic whose slopes never overshoot (`ShotTrack`), from rest to rest. `"easing": "None"` is a straight line at one speed and `cut` a cut: nothing before one leads up to it, and what a cut leaves out stays as it was and goes on from there. What only a later cut says first, the lens or the lean, is the usual until then.
- **Aimed at someone who isn't there,** a companion's place that no one has, a key is passed over, and the camera goes by those about it. A camera with no other aim looks at where they'd be, at a man's eye level, so an author need only think of an empty place where it matters. An author who wants a shot without them gives it another key.

### Carried by an animation

A step back, a stagger or a shove is an animation, made for whoever does it, whose root (`transform 2`) goes where they go. A cue that plays one takes them over the ground by just as much as the root has gone by each tick, at their scale, along the way they faced as it began. So a foot the author has planted stays planted (`ShotActor.Carried.cs`).

**Whether a cue carries follows from its animation:** it does if the animation ends 0.1 or more from where it began, ahead or back, at the actor's own size. So an author who brings in a step back has one with nothing to set. Over the 104 actors that the game's entities have:

| | Where the root ends, at their size in the game | How far it goes meanwhile | Carry |
| --- | --- | --- | --- |
| Idle, Talk, Cast, Gesture, Helped, Use, Gesture 20 and 21 | within 0.04 of where it began | up to 0.94 | none |
| Hit | the same for the middle one, up to 0.58 off (the Darkenbat's) | 0.35 for the middle one, up to 5.3 | 5 of 66 |
| Dodge | within 0.08 | 0.32 for the middle one, up to 2.3 | none of 66 |
| Attacks | within 0.06 of where it began, but for the Gorgon's swing (0.10) and three thrusts (0.2 to 0.64) | up to 2.9 | 3 |
| Gesture 22 | the same, but Farris's goes 2.15 ahead | | Farris's |
| Dying | 0.66 off for the middle one, up to 3.3, back or ahead | | 50 of 68 |
| Walk, Run, Sneak | a step or two ahead | | none |

By any rule that carried whatever moves its root, a gesture would stop someone on their way, and one cut short would leave them aside. By this one nobody drifts by talking or gesturing, and someone who dies ends where their body falls, as in a battle. Walking, running and sneaking are on the spot as cues, whatever their roots do, as their path is what walks them.

`carries` on the cue says otherwise: `Always` carries all the way through, for a lunge that comes back or a blow that sends someone reeling, whose feet slide without it; `Never` plays it on the spot.

**What becomes of the rest of their path.** An animation is of a piece, and half a step is no step, so it's their walk that gives way:

- **They stay where it leaves them,** until a key has them somewhere else. A key in the same place as the one before only says that they stay, so it leaves them there. A walk from it starts from where they are.
- **A walk that's to start meanwhile** starts once it's over, and is there by its mark's tick all the same, a little faster. Until then they face as they did.
- **A walk under way as it begins** stops where they've got to, they're carried from there, and they walk on to the same mark by its tick.
- **A mark whose time comes meanwhile** isn't reached: they'd have to jump to it in the middle of a step. They stay where they're left until the next mark that's somewhere else. The timeline says so, in amber.
- **A key that has them there at once** does, and what's left of the animation carries them on from there, the way they face there.
- **One that only turns them** turns them, and they still go the way they were going.
- **Another cue that cuts it short** leaves them as far as they'd got, and carries them from there if it does.
- **Over and over,** each time starts where the last ended, until another cue, or until they've somewhere to walk to: then they finish the one they're at and walk. Another cue that's repeated goes on over a walk, and they glide; a step back over a walk ahead would be neither.
- **Held,** they stay where and as it ends. Sent off, they glide in that pose, as from any that's held, until they're told to stand again.

On foot the ground gives the height on the way, as in walking, and nothing stops them at a wall, as nothing does when they walk. What flies, or is an actor by itself, goes on along its path meanwhile and is as far off it as it's been carried. It makes that up on its way to the next place, and is just there at its tick. A scene isn't carried: its animation moves it about where it's put.

Where someone goes is then no longer known from the keys alone, since how they face as a cue begins comes of all before it. So `Walks`, `Ways` and `Carries` play an actor who has such a cue as far as is asked, and nobody else.

#### To the side and turning

[An animation that's brought in](../formats/animation.md#a-mods-animations) has its root go only ahead and back. What the author gave it to the side is given to the parts under it, and its turn stays as it's drawn. So in a shot:

- **A stagger to the side** is seen to go there, with their shadow and the camera's aim left behind, and they're back over their place on the tick it's over. Held, they stay as they're seen.
- **One that turns them** is seen to turn, and they face as before the tick after. It takes them as far back or ahead as the root went along the way they faced at first, and none of what it went to the side.

A shot could carry both, but only if the clip kept them. That's for `AnimationReader.Settle` to write beside what it does now, the root's place across and its turn a tick, as extras of the clip: trek and battles move a body by the root's Z alone and draw the root's turn, so the root's own track has to stay as it is. `ShotActor` would then go by both, take the turn off what's drawn and give it to the way they face, and leave them facing so.

### A move from Blender

A camera that wants more than keys give is moved in Blender, against the shot written out for it, and brought back. [Modding](../modding.md#a-camera-moved-in-blender) has the steps, and [the editor](editor.md#a-move-from-blender) what the timeline does.

**The move is an asset of its own type,** `mymod:cameramove/crane`, `assets/<mod>/cameramove/<name>.glb`, which the shot's camera names: `"camera": { "move": "mymod:cameramove/crane", "moveStart": 61 }`. It's a glTF with one camera and one animation, a sample a tick of its place, its turn and, if it changes, its lens (`CameraMove`). Only whole ticks are ever shown, so nothing of it is lost. A minute is about 130 KB.

- **Not keys in the record.** A key a tick would be hundreds to a shot, which nobody could read, merge or drag, and fewer would lose what the move was made for. As an asset, a newer file takes the older one's place without the record changing, and another mod can put its own in, or move `moveStart`, by one field. It isn't an `animation`, as those move a model's joints and are looked for by the scene they fit.
- **It's in the shot's own coordinates,** from its chunk's corner, as keys are.
- **`moveStart`** is the shot's tick that the first sample is on. Left out, it's when the file has it, by its own clock at 60 a second, so that a move made against the shot is where it was made to be. Under 1, the shot comes in on it part-way.
- **A length that differs is no fault.** Before a move the camera waits at its first sample, and after it rests at its last. `ShotRules` says only where none of it would be seen, and bringing one in says how the two go together (`ShotEdits.Fits`).
- **It's the whole of the camera.** Keys beside it are kept, not followed: a key that overrode one thing of a move for a while would need its own rules for blending in and out, and two shots of the one, with a cut between, do the same plainly.
- **A cut** in a move is a jump of over eight times the steps on either side of it (`CameraMove.Cuts`), which the view then goes straight to. In a film of fewer frames than ticks it's on the later frame, with nothing in between.

**Written out** (`ShotOut`, `ShotModel`; `mod model <shot>`): under an empty named by the shot's ID, `place` has what the chunks draw, `cast` each of the cast by name, and `shot camera` the camera as it goes now, keys or move. It's all one animation, a pose a tick from tick 1, as Blender plays only the first of several on opening a file. The cast do in it all that they do in the shot, parts posed by the core's own `SceneSkeleton`, so that a camera can be timed to a turn of the head. What's in their hands, the sky, particles and light aren't there, and a mod's own model on an armature stands at rest. Every mesh's name begins `hbht shot `, so that the game's models are known for what they are wherever the file comes back: it's refused as a scene, and never written into a mod's folder (`BringIn.WhyNotThere`).

**Brought back** (`CameraMoveReader`, behind `BringIn`). Only the camera and what carries it is read, up to the shot's empty and relative to it, so an author can move or turn that out of the way. What Blender 5.3's exporter does, tried by script with real exports, each compared with what Blender said of the camera on all 300 ticks:

| In Blender | In the file | So |
| --- | --- | --- |
| *Cameras* is off until it's turned on | no camera | refused, saying which box |
| A lens with keys | nothing, without a word, unless *Animation Pointer (Experimental)* is on. Then `KHR_animation_pointer` to `/cameras/0/perspective/yfov`, a value a frame, turned to the picture's height by the render's shape | read; without it the lens is the first frame's, and what's said on bringing it in names it |
| Its cameras look along −Z with +Y up, as glTF's do, in a world that's Z up | the turn is in the camera's own node, under an empty too | nothing to do. *+Y Up* turned off is told by the empty `up`, and refused |
| *Active actions merged*, *Actions*, *Scene* | one animation, or one for each object and one for the lens | those that move different parts are put together |
| A constraint | nothing of it, in the first two, unless *Bake All Objects Animations* is on | a camera that doesn't move is said to, with that box named |
| 24 or 30 frames a second | keys at those times, frame 1 at a twenty-fourth | even between frames, off by up to 0.001 of a unit and 0.02° |

At 60 frames a second a crane with a lean and a changing lens came back within 0.0001 of a unit, 0.0005° in how it's turned and 0.0001° in its lens. The tests' files are Blender's too, of nothing of the game's (`make_camera.py`).

### How it's shown

- **Everything is a function of the tick,** so a tick gone straight to is what playing to it shows. Where that can't be worked out from the keys, as an actor's animations come of all the ticks before, the shot is played for each of the cast from their first key as far as is asked for, once, and kept (`ShotActor`; `ActorTape` for the place's own actors). Clouds and lamps are worked out for the tick (`Clouds.ShowAt`, `WorldLights.BeginFrameAt`). Every roll is from a fixed seed.
- **Nothing in the game changes.** A shot has a `GameState` of its own, loaded from a save of the game (`ShotStage`), with a new game's date and its own chunks. The cinematic's done flag is all that's left after.
- **`ShotPlay`** is a shot over its stage, `ShotView` what the camera has on a tick. `With` is the shot as its record is now over the same stage, with only those of the cast made again who are otherwise, which is what the editor's edits and drags are. **`ShotWorld`** draws it with trek's own views, everything whole and at its nearest detail, and **`ComposedView`** has it in a viewport with a sky. `CinematicScreen` holds both kinds, for the game and the timeline.
- **The next shot is made before its cut** (`ComposedShots`): the next two are started on, on another thread, as soon as a shot is on, and the next is drawn once out of sight. On the user's PC with a debug build a cut to a composed shot that's ready takes 1 to 4 ms, and the frame at the cut 20 to 23 in place of 17. Drawing it ahead takes up to 16 ms, once, during the shot before, which can hold a frame there. A dissolve costs no more to start than a cut. While it lasts the game drew a frame in 2.6 ms with both of two shots in the woods, and 1.7 and 1.5 with each alone. One that isn't, as the first shot never is and one after a very short shot may not be, holds the picture for 95 ms (the ship) to 215 (Oriana's hut). A baked shot's scene is read ahead too: its cut takes 9 ms, from 52.

### Two skies at once

The sky's tint, fog and light are the renderer's globals, which every world shares, and a night shot that dissolves into a day one needs both. So there are two sets of them. `N64Material.SetOtherSky` sets the second, and the shader takes it for a camera whose layers have the one that `SetOtherSkyLayers` names, as it already tells a camera that sees no sky. A `ComposedView` that's the other of two (`IsOther`) has that layer on its camera and its `SkyView` sets those. No layer is named but while a cinematic with composed shots plays, so in trek, battles and cut-scenes the shader's choice is always the usual set.

Each picture is drawn whole in a viewport of its own, and `CinematicScreen` puts the one that's going over the other with its share as its alpha. So a baked shot and a composed one go together in any way, and a dissolve's picture is its two shots' own, mixed: within one step of 255 on every pixel of a night into a day, under Forward+ and OpenGL.

### Particles by the tick

What burns, bursts and falls is played with the engine's own particles, which are worked out frame by frame from dice, so a tick can't be gone straight to. Each thing in a shot is a run of its own (`ShotRun`): the rain and snow (`ShotRain`), each of the cast or of the place's actors whose scene has emitters (`ShotBurning`), and each effect (`ShotBurst`). `ShotParticles` has them all.

- **A run has its own pool and its own dice,** seeded by what it is, an effect by its key. So one is the same whatever others there are, on any machine, and one that's edited is played again by itself.
- **It's kept as it stood every 60 frames** (`ParticleHead.Remember`), as far as it has been played. Going to a tick plays on from the one before it that was kept, so no tick that's been passed is more than two seconds of playing away.
- **What the rain falls by is kept too,** the camera, the wind and how hard it falls on each frame, so an edit to a camera key or the weather plays it again only from the first frame that's otherwise.
- **Nothing is the game's:** the pool, the dice, the wind, the weather and the lights are the shot's stage's. Two shots in a dissolve have two of everything.
- **What it costs**, in a 30 s shot under rain at the Enhanced density with three fires, a spell that repeats and one of the cast, in Release: a tick near its end takes 60 to 90 ms gone to cold (420 the very first time in a run of the program), a drag of the playhead back 2 ms a move and 5 for the slowest once they've been passed, and playing on 0.04 ms a tick. Dragging a key of the camera takes 33 ms a move there, as all of the rain after it is played again.
- **Drawn** by `ShotParticlesView`, through the same `ParticleSlots` that trek's `ParticlesView` draws with: runs from the furthest to the nearest, and what falls last.

**What already burns.** An actor's emitters run as they do in the game, by the animations it plays: about 70 of the game's people and creatures have some, the Fire Elemental and the Hellhound among them. The base game's places have none: no map object's scene has an emitter, and their hearths, torches and chimney smoke are textures that scroll and flat pictures, which were drawn already. A mod's placed actor that has them burns too (`ShotStage.Burn`).

### Weather, wind and lightning

`place.weather` is what a shot begins with, and `weather.path` what it comes to: each key says what changes, and what it says is come to evenly from the key before that says it, or all at once with `cut`. `ShotAir` works out any tick from the keys alone.

- **Rain and snow** are the game's own (`WeatherParticles`, [weather](weather.md#rain-and-snow)): about the camera, landing on what they land on in trek, with its splashes, and as dense as the player has them set. From rain to snow the one dies away half-way, and the other sets in.
- **`hard`** is 1 for the hardest that the game has, and goes to 4. The game's hardest is a few drops in a still picture: enough as someone walks about in it, and hardly there in a shot.
- **The ship** (terrain 18) is under the game's rain sky in any weather, as in the game. Where the terrain has no sky, as in the hut, nothing falls, and Problems says so.
- **The wind** in the game moves the clouds and what falls, and nothing else. A shot's is said by its strength, 0 to 1 of the game's strongest, and its way. `gusts` come and go by the tick, from fixed swings as a shake's are, with a little of a turn to them, down to nearly nothing and up to half as strong again. What it did before is still in the air, so the rain takes a moment to follow it. With nothing said the wind is a new game's.
- **Sails, trees and cloth don't move by it.** That would need the vertices moved in `N64Material`'s shader, by the wind and by how far each is from what holds it, and a way to say which meshes bend and where they're held, as nothing in the scenes does.
- **Lightning** lights things up on the tick that's said and the one after, a frame of the original's, with the sky's flash.

### Effects

`effect` names one of three:

- **The explosion** of a trapped chest, `aidyn:explosion/0`, whole or by its `part`: the `Fire`, which goes on for as long as it's to and gives light, or the `Burst` of sparks.
- **A spell's, a potion's or a flask's actor,** which plays what a battle has it play (request 5), with its emitters at its own places, on whom it's `on` and on whom it goes `toward`. There are about 60 (`ShotEffects.Of`, which names them by the spells and items that have them). Four that nothing uses are listed by number.
- **An `emitters` record** by itself, of a mod's own or the game's: all of its emitters start at once, where it's put.

- **Without a `length`** one plays once, as long as it does in the game. With one, what's over sooner begins again. At its end no more comes, and what's in the air dies away.
- **On someone** it goes where they go, turned as they are, and a cut takes what's in the air along. If they aren't in the party it isn't there either.
- **`scale`** is of everything: how large, how far and how fast.
- **Its light** falls on the cast and on the place's actors, not on the ground or walls, as the game's lights do.

### What a composed shot is heard to do

A composed shot is heard by itself, as the place would be in the game, without anything being asked for. Each part is on, and `silent` turns it off: `rain`, `thunder`, `steps`, `voices`, `effects`, `place`. A cast member's own `silent` is for their steps, voice and weapon. `ShotSounds` has all of it, by the tick.

- **Rain** is the game's loop, as loud as the game has it for how hard it falls (full from two thirds of the game's hardest). Past the hardest, up to three more are laid over it, each from another part of the loop. Snow and wind are silent: the game has no sound for either. So is all weather where no sky is drawn, as none falls there.
- **Thunder** comes `thunder` ticks after its lightning, 45 where it isn't said, one of the game's four, and softer the later: half as loud after five seconds. A stroke within a second of another is a flicker of it, with none unless it says so. It's heard to its end over a cut.
- **The cast's steps** are by the ground under each foot, and **their voices and weapons** by the audio keys of what they do, as in trek and battles (`AudioKeys`), heard from where they were. Each has two sounds at once: a third stops the first, as in the game. What's walked by an animation is heard as much as what goes by the path.
- **Effects:** an explosion has one of the game's four, and a spell's actor the sound that spell has as it's cast, each time it begins again. Potions, flasks and emitters have none in the game, nor has a fire. Put one in by hand.
- **Its place** has the sounds its map has there by the hour and what it supposes: those that go on, and those that come now and then, by waits of their own length on the cinematic's clock. Not the map's music, nor the few (30) that play once as the player walks up.

**In a dissolve** what a shot makes itself is heard as far as it's seen, by its power, so that two as loud make one as loud. What both have, the same rain or the same place, is one sound that goes on, as it does over a cut. The first shot's comes in with it from the game.

What's picked at random is by the shot's own numbers, from its ID and its cast's places, never the game's: it's the same each time. Nothing of the game's audio or weather is touched.

#### Heard from the camera

Trek hears from what its camera looks at, which is the player. A shot's camera may look at anything, and a move from Blender has only a point 5 in front of it, so a shot is heard from where the camera is: all of it within 5, and none from 35 off (`ShotSounds.From`, trek's reach). It's on the side it's seen on, less so within 5. A place's own sounds have their own radius for both.

### A camera that shakes

`camera.shakes` is when it shakes, each with its `length`, `strength` in degrees and `speed` in swings a second (2). They're over whatever the camera does, by keys or by a move from Blender, and those that are on together add up.

- **It turns the view, and hardly moves it:** up and down most, less to the sides and in leaning over, and a hundredth of a unit for each degree. It never turns the way it looks by more than the strength (`ShotShaking`). The little that it moves stops 0.15 short of the ground or a wall, as far as those can be known: a scene by itself has none.
- **Weight:** it swings from one side to the other, no two as far, and slows at each end as something heavy does. Each way it goes has a pace of its own, and over them is a little of a quicker tremble. Noise at every tick looks like a fault in the picture.
- **It comes in** over a seventh of its length, half a second at the most, and dies away over the last two fifths, two seconds at the most. For one that's there already in the first picture, its tick is before 0.
- **By the tick alone,** from fixed numbers, so it's the same however a tick is reached and on any machine. A change to those changes every mod's shakes, and a test holds them.
- **`ShotPlay.ViewAt` is the camera without them, and `SeenAt` with.** What reads the view back takes the first: setting the camera from the view (F4), flying from it, the camera from outside and the file for Blender. With the second it would be in the keys or the move, and shake twice. Nor is a shake a cut.

### Traps

- **Trek's own sky rests** while a cinematic with composed shots plays (`Game.PlayCinematic`), as both would set the same colours.
- **Setting a global texture each frame has Godot remake every material,** so only the usual sky's backdrop does (`SkyBackdropView`). The other's needn't, as that's for fog toward the sky, which only trek's extended draw distance has.
- **A scene by itself sets that it has no sky** each frame that it's shown: its cast was lit by whichever sky had been set last.
- **Godot crashes where two threads pack a scene at once,** so `Models.Pack` lets one at a time.
- **A scene off the main thread may wait on the renderer,** so the main thread mustn't wait for it without answering: `ComposedShots.Take` syncs as it waits.

### What it hasn't got

- A cast moved in Blender in the same file: only the camera comes back.
- A sound for wind, snow or a fire, which the game has none of: a mod's own can be put in. A shot's sounds have no echo for their place. No way to go from one shot to the next but a cut and a dissolve.
- Ground beyond the 3×3 chunks round the place, so a high camera sees the edge.
- Lamps among the map's objects don't light the cast, as in cut-scenes. What hangs from a held item doesn't swing, stars don't twinkle and there's no lens flare.
- Sidling, and turning by an animation: what one does to the side or turns is only how they're drawn ([below](#to-the-side-and-turning)). A mod's own model on an armature isn't carried by any animation but its walk and run, as nothing else its root does is taken for going anywhere (`MovingModel`).

## The Theatre

The System tab's Theater opens the Theatre's page (`OptionsMenu.ShowTheatre`, `0x8003fe34`). It's laid out in the 320 × 240 frame (`Theatre.Build`):

- **The title** `0x0100` ("Theater", 87 × 24), centred on x 160 at y 50.
- **The rows**, one a cinematic in the DB's order, each by its flag (`Theatre.AddRows`, `0x800447e8`): its title once its done flag is set, and 16 dashes until then. They're 16 apart from y 90, centred on x 160 in (103, 70, 60), a title with the space the DB ends it with. The cursor's row pulses from (103, 64, 64) toward (197, 174, 176) by 15ths, a step a frame, back and forth over 0 to 14; it starts on the first row and wraps.
- **What it looks like** is a menu's that's a record, [`aidyn:menu/theatre`](menus.md#the-theatre), whose list scrolls when mods have more cinematics than fit. Which there are and which have been seen is `TheatreMenu`'s.
- **A on a title** (`Theatre.Play`, `0x80044aa4`) rolls the menu up as closing does, and the cinematic plays; on the dashes it plays only A's sound. Up and down play the cursor's sound (0x073B), A 0x0740 and B 0x0741, as on the rest of the menu.
- **B or Start** go back to the list, the cursor still on Theater.
- **After it** the done flag is set again, and nothing else of its end happens: the opening's script, Roog's True Name and the ending's credits are for the story's own playing. Trek comes back where the player stood, rebuilt, its music starting over, fading in from black as after a cut-scene, and once the fade-in has finished the menu reopens on the Theatre's page (`Theatre.Reopen`, `0x800d955c`, which trek's state 8 reads; the port's `GameSession.CinematicEnded`, then `Transition.ReopenMenu`). The original also runs ten frames of trek after the menu rolls up, before the cinematic; the port starts it at once.

## What starts them

`Cinematic.Load(index, kind, return mode)` has four callers, and `EndCase` does what the kind says after each (its table at `0x800D20B0`). [Events](events.md#the-base-plugins) has each call site and ending with its addresses, and the base plugin's trigger that carries it in the port: the opening from the title's New Game (`game.started`), Roog's and the ending from their cut-scenes' ends (`script.ended`), and what follows each from `cinematic.ended`.

- **Every kind sets the done flag first**, in `EndCase`'s common part, and from the Theatre (kind 0) nothing else happens.
- **The Shadow's** is loaded by combat as the Shadow merges with Alaron (`Combat.StartShadowCinematic`, `0x80023984`, `Load(1, 4, 1)`), so it plays once the battle has gone, and `Cinematic.EndShadow` (`0x80054150`) brings trek back where the battle began.
- **A save of a new game**, which stands nowhere (`GameState.StartsAsNewGame`), fires `game.started` when the menu's Load starts it; the original's Continue never plays the opening, as its saves are all made in trek ([saves](saves.md#the-format)).
- **The command line** plays any of them, and what follows it in the story (`--cinematic`, [runtime](runtime.md)).
