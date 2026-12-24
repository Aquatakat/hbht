# Animation: Borg6 (roadmap 1B)

`Borg6Animation` (`HBHT.Rom.Graphics`) reads a Borg6, and `Borg6Player` plays it.

- **Borg6 (1,988 animations)** animate the transforms of Borg5 scenes. The file is a 0x10-byte header (the scene, the target count and offset, and the length in ticks), then 0x18-byte targets, 0x10-byte tracks, 8-byte keys and their floats, at offsets from the start of the data. Files are padded to 8 bytes.
- **A target is one transform,** with a 9-bit mask of the channels it drives: rotation XYZ, then position XYZ, then scale XYZ, one track per set bit. Most drive a model node. A few drive the camera or turn a light, all in cinematics. No animation drives a transform twice.
- **Tracks are polynomials stepped by forward differences.** A track's state is a value and its first three differences. Each 60 Hz tick adds each difference to the one before, as far as the current key's mask reaches: mask 1 holds, 2 and 3 step linearly, 6 and 7 quadratically, 14 and 15 cubically. The first key is always at tick 1 and sets a value (mask 15, 3, 1 or 7). Later keys mostly load only the differences (mask 14 or 2), so the curve carries on from its value; a few (mask 15) jump. Each key list ends with a marker at the animation's length, which the game never loads.
- **Timing** (`Borg6Player`, from `anim.cpp`): a track's counter starts at 1. On a tick where it equals the next key's tick, that key loads, then the state steps and the counter goes up. When the counter reaches the length, the track reloads its first key instead, without stepping. So the scene clock `aniTime` starts at 1, and at time *t* each value is its curve at *t*. The animation loops every `Length` ticks (`AnimationTests` checks every Borg6 bit for bit).
- **Driven channels are replaced, not offset.** Each tick the game zeroes a driven channel, then adds the value times the animation's weight, which is always 1. Bit *k* of the mask writes the *k*th float from the transform's rotation (`+0x10`): rotation, then position, then scale, in the file's order (`Borg6Target.Clear` `0x80096de0`, `Borg6Target.ApplyTransform` `0x80096ca0`). The differences are also added into four vectors per transform that nothing reads.
- **What the game supports and the data never uses:** target types 0, 2 and 3 (fields of other Borgs, such as a Borg2 material's tint), playback modes other than looping, tracks shorter than their animation, and blending several animations by weight.
- **102 animations have no targets.** They hold their scene still for their length.
- **glTF export:** each Borg6 goes into its scene's `.glb` as a glTF animation named `borg6 <index>`, baked at one sample per tick, from time 1 to time `Length + 1`, which is time 1 again, so a clip lasts exactly one loop. Linear interpolation matches the game at every tick. Driven model nodes get translation, rotation and scale, because the pivot makes the translation depend on the rotation. Billboards below a driven node get their world position, the camera gets its look-at, and lights get their direction. Each animation's `extras` hold its Borg6 and `length`, which the core times actors' states by (`ActorClips`, [actors](actors.md)), reading the per-tick samples from the glTF itself rather than through Godot. The animations with no targets can't be glTF animations, so they're listed in the scene's `extras` as `stillAnimations`; a scene whose animations are all still has no glTF animation and so no animation player, and the views' `ActorAnimator` runs its actor without one (13 actors, seven of them spells' and flasks' visuals, [combat](../systems/combat-actions.md#traps)).
- **Traps in Godot's glTF loader.** It resamples every track at the rate `GenerateScene` is given, 30 a second by default, so the views pass a sample a tick (`GlbFile.BakeFps`, from `SceneNames.AnimationSamplesPerSecond`, which the exporter writes its times by); at 30, every other tick falls between samples with translation and rotation interpolated apart, which moves a node turning fast about a pivot off the pivot ([cinematics](../systems/cinematics.md#drawing)). It also leaves out a track whose every key is the node's rest value, so a node an animation holds at rest would keep what the animation before left it, where the original writes every channel its Borg6 drives each tick (above): Phelan's lying states in the final cut-scene (`aidyn:actor/0x2918`) are such. The views pose those channels at rest from the glTF (`DrivenNodes`, read once a scene by `GlbScene.Driven`, and `TransformTracks`, after the player has posed the rest), in the runtime's actors and cinematics and the editor's model view. A transform a Borg6 doesn't drive at all keeps what the last animation left, as in the original.

The editor plays a scene's animations and an actor's states ([editor](../systems/editor.md)), and [rendering](../systems/rendering.md) has what's left of drawing them.

## A mod's animations

A mod can have animations of its own for the models the game has. One is an asset, `assets/<mod>/animation/<name>.glb`, `mymod:animation/fall`, which an actor's state names as it names one of the game's. How to make one is in [making a mod](../modding.md#animations).

**Written out** (`AnimatedModel`: `mod model`, and the editor's *Write this model out to animate…*). The importer's scenes have their pivots folded into the translations, so nearly every node stands at the model's feet, which nobody could animate by hand. So this makes another glTF of the scene: every transform at the joint it turns about (`SceneJoints`: the place is `T + pivot·S·R` less the parent's pivot), the vertices moved to suit, all under an empty named by the scene's ID, with the lights, camera and locators left out. The model's animations are there, baked the same way and named `borg6 <n>` and what an actor plays them for. The names tie the file to the model when it comes back.

**Brought back** (`AnimationReader`, behind `BringIn`). A file with such an empty is an animation and never a scene, whoever asks, so that the game's mesh can't be brought into a mod by mistake, and `AssetCheck` refuses such a file put in the folder as a scene by hand. What's read is only how the named parts move:

- It's sampled at 60 a second from its first key to its last, whatever rate the keys are at, by glTF's three interpolations. **It lasts one tick more than its seconds times 60**, so that the last tick is the author's last key: a held pose, or a death, is just what they ended on. The base's last as long as their loops do, and never show the sample that begins them again.
- Blender's `.001` is ignored. What's put above the model turns and moves the whole by its root, but doesn't size it. An empty put between two parts is folded into the lower one. A model a hundred times as large, by both how it stands and how it starts moving, is brought back to size. One exported with Blender's Z for its up is refused, as is a part under another parent, by its name and with what to do.
- Of several animations, the model's own are passed over. If those left move different parts, as when each object's action is exported by itself, they're one animation in pieces and are put together. Otherwise the author's asked which (`WhichAnimationException`, `--animation`).
- **The root (transform 2) only goes forward and turns.** The game draws it where the body stands and moves the body by how far it goes along Z, so what an author gives it up, down or across is given to the parts under it (`Settle`). Without that, whoever's lowered by the root would hang in the air.
  Going back is kept as going ahead is. In a composed shot such an animation [carries whoever plays it](../systems/cinematics.md#carried-by-an-animation).
- What's changed or left out is said, and kept in the file (`asset.extras.notes`) for `mod check` and the Problems panel to say again.

**The file** (`ModClip`, generator `hbht animation`) has the scene's joints, without a mesh, material or picture, and one animation, a sample a tick for the parts it moves. A file straight from Blender in the folder is refused with what to do.

**It belongs to joints, not to a model.** A clip plays on any scene that has each transform it moves under the same parent (`ModClip.Misfit`). So one made for a town guard does for all three (`0x2A58`, `0x2A82`, `0x2AAE`), whose joints are the same. A joint's place is kept as how far it's moved from rest, so a taller model keeps its own limbs. Naming one on a model it doesn't fit is a problem at the state, shot or fly-through that names it (`AnimationRules`).

**It plays as one of the scene's own.** Everything that plays an animation finds it in its scene's glTF: the core's timing, root motion and locators (`ActorClips`, `SceneSkeleton`), Godot's player, and the pose of what's held at rest (`DrivenNodes`). So a mod's are added to that glTF as it's read (`PluginSet.SceneFile`, `ModClip.AddTo`), with the pivots folded back in, and none of those has a second case. A scene has those that a record plays on it, and one with none is the base's file, byte for byte. The name in the glTF is `mod <mod> <name> clip` (`SceneNames.Animation`), as Godot changes `:` and `/`, and takes a name that begins or ends in *loop* for a wish.

A transform an animation doesn't drive keeps what the last one left (above). The base's animations of one actor all drive the same ones, so it never shows, but a mod's may move others. So in a scene with a mod's animations, each animation holds at rest what only another moves. The base's keep every key they had, and a still one becomes one that holds.

**With Blender itself**, 5.3, the town guard was written out, imported, keyed by a script and exported with *Active Actions merged*, and the fall came back and played with nothing to say of it. A person working by hand in its window hasn't been through it. The tests' files are made by code in the shape its exporter writes (`BlenderFile`).

## A mod's actors

A mod can have people and creatures of its own, on an armature or put together of parts. How to make one is in [making a mod](../modding.md#people-and-creatures). `MovingModel` takes an artist's glTF and makes what the importer writes of one of the game's: a scene of numbered transforms (`assets/<mod>/scene/<name>.glb`, generator `hbht moving model`) and [a clip](#a-mods-animations) of each animation (`<mod>:animation/<name>_walk`). `ActorMaking` makes the actor of them. After that nothing that plays an actor knows it for a mod's, but for the views' `SkinnedMeshes`.

**The scene.** `transform 2` is new, and stands at the model's origin: it's the root that moves the body. The file's nodes that draw something, bend something or mark a place are under it, numbered from 3 as they come, with all that they're under. The rest, such as an armature's IK targets, are left out. Each node keeps what its author called it in its extras (`bone`), and its rest is how the file has it standing.

**A mesh on an armature is kept whole.** The game's own people are stiff parts, and a skin could have been cut up into those, each triangle to the bone it follows most. That opens at every elbow and knee, which the original's artists hid by overlapping the parts and an artist with an armature hasn't. Keeping it costs a skeleton for each such body, and none of the base's has one. In the file:

- The mesh is a node of its own, `skin 0`, beside `transform 2` and not under it, with `JOINTS_0` as 16 bits and `WEIGHTS_0` as floats. Its extras say which transforms its `joints` are and the `binds` that take a vertex to each, twelve numbers a joint, rows of three as System.Numerics has them. It isn't a glTF skin, as Godot's importer would put the bones in a skeleton of its own, where nothing that poses an actor by its nodes would find them.
- Its vertices are where they stand as the file rests, so that whoever reads a scene without its extras (`SceneMesh`) sees the model standing.
- **Four bones to a vertex**, the four that move it the most, made up to a whole. A vertex with none stays with `transform 2`. Both are said.

`SkinnedMeshes` (Views) gives such a scene a `Skeleton3D` of the same bones as it's loaded, and copies each node's pose to its bone after anything poses the scene: `ActorAnimator`, the editor's model page and pictures, and the cinematics. So locators, blending and what's held at rest are by nodes, as they were. The GPU bends the mesh ahead of the N64 material's vertex stage, so the tint, the fog and the point lights are the same shader's ([rendering](../systems/rendering.md#a-mods-models)).

**Bones are known by name.** A clip of a mod's own model says which bone each of its tracks is, and is matched to the scene by that (`SceneJoints.Find`), as the numbers change when its author adds a bone.

**What an animation is for** is told by its name (`ModelWords.For`). One that's just what a request is called, a mod's own request too, is for that. Otherwise the words of the name are looked for in a list, the most telling first, so that *Run Attack* is an attack and *Hit and Die* a death. What programs put about a name (`Armature|`, `mixamo.com|`, `_Cycle`, `.001`) is ignored. Of two for the same thing the plainer name is taken, unless they move different parts, when they're one animation in pieces, as Blender exports each object's action by itself.

**What's missing** is made up for, and said, so that a model with an Idle and a Walk is enough:

| Without | |
| --- | --- |
| Idle | It stands as it was exported, which is a note as well, as that's with its arms out |
| Walk | It runs, or with neither it glides as it stands |
| Run, Sneak | It walks |
| One of the seven attacks | Any attack there is |
| Cast | Its gesture, its talk or its attack |
| Die | It topples stiff, on its back, or on its side where it's longer than it's tall |
| Talk, Hit, Dodge, any attack | It goes on standing. A battle goes on without: its blows land and its spells are cast all the same |

**The actor** has a state for each clip: 0 is standing, as in the game's, and the others are named for their clips (`mymod:walk`), so that they're the same ones when the model is brought in again. Standing leads to every request at once. What goes on (walk, run) leads back to itself, and at once to anything else. What's done once goes back to standing at its end, and a blow, a hit and a death give way to nothing before that, as the game's don't. A talk or a gesture gives way to anything but standing, since a speaker is asked to talk for a single tick.

**How fast it goes.** The body goes as fast as the walk has it, or the feet slide. An author who has the model going forward in the walk has said how fast. That's taken off what's drawn, as the body goes instead. In a walk on the spot, the foot on the ground goes back as fast as the ground should: so the speed is the middle of how fast the lowest fortieth of the model goes back, over the ticks that have something there. Where nothing says (a ghost, a snake), it's 1.3 a second walking and 4 running for someone 1.7 tall, about what the game's own do, and in proportion. A body isn't moved in the tick a state starts again nor the two after ([actors](actors.md)), so `transform 2` goes `L / (L − 3)` as fast in a clip of `L` ticks, to have come as far as the feet by the end. A loop that ends on the pose it began with loses that tick.

**Where things go on it** are the game's [locators](../systems/combat-actions.md#what-the-bodies-hold), found by name (`ModelWords.Places`): 0 what's in the right hand, 1 the bow, 2 the shield, 3 the head.

- **An empty** is the author's own word: `weapon`, `bow`, `shield`, `head`, or `locator 0`, at its place and by its turn, a blade up its Z in Blender. Its size is ignored, as a rig in hundredths would hold a sword of a hundredth.
- **A bone or a part** says only where: `hand.R` or `RightHand` for the weapon, the left hand for the bow, the left forearm (else hand) for the shield, `head`. Which way a bone lies is a matter of how it was drawn, so what's held is turned to suit as the model stands: a blade ahead, a shield facing out. It's put in the middle of what the bone moves, which is the fist.
- Fingers, IK controls and end bones aren't taken for a hand or a head.
- The actor's record can say another place for the two hands ([hands](actors.md#hands)).

**Tried with real exports.** The tests' person and creature are what Blender 5.3 exported (`tests/HBHT.TestSupport/Models`, with `make.py`, which builds them): the person again on an armature a hundred times too large, turned and shrunk, and the creature with an action to each part. What Blender doesn't write (more than four bones, 16-bit joints, cubic curves) is by hand (`MovingModels.Post`).

**What isn't done**: shape keys, which are left out as a still model's are; a second skin on one node; and replacing one of the game's models with one that moves, whose animations belong to the old one, so its actor is what to change.
