# Aidyn Chronicles Reimplementation: Roadmap

Sep 26, 2026 · Updated Dec 29, 2026

## Summary

A PC reimplementation of Aidyn Chronicles: The First Mage that runs on content imported from a user-supplied ROM, with a plugin-based mod system on top. Phase 0 laid the foundations, Phase 1 decoded the formats in parallel tracks, and everything since lands as playable vertical slices on a headless rules core.

**Quest logic is almost entirely data, not code.** The game runs on three data systems: an event-flag logic network (`GameStateFunnel`, [flags](systems/flags.md)), a dialogue and cut-scene bytecode (Borg13, [scripts](systems/scripts.md)), and map objects gated by flags (Borg9, [map-objects](systems/map-objects.md)). So extracting quests was a file-format problem, and the code-lifting work was in combat formulas, the AI, and the places where engine code hardcoded content ([hardcoded-content](hardcoded-content.md)). The game's content is keyed records in tables and one big asset archive ([rom](formats/rom.md)), which makes a Bethesda-style mod system a natural fit.

Combat, its AI, characters, movement and wanderers are ported from the machine code rather than parsed from data; the debug build "02.01d-PRERELEASE" names the original's source files and some functions (0.9).

## Where things stand

This is the one list of what's open. A task's status is in its phase's table below, and what was found and built is in the docs. When something finishes, take it off here, mark its task and suggest what's next. When a playtest or a finished task leaves work behind, add it here. What only the user can check is in [user-checks](user-checks.md).

### Next

The game plays end to end (M1–M5), Phase 4 is done, the [hardcoded content](hardcoded-content.md) log is closed (Dec 13, 2026), the data format audit is done (Dec 14, 2026), and the sample mod plays (Dec 15, 2026, [modding](modding.md)). What's left is the rest of [Phase 5](#phase-5-mod-system-and-tools):

**The editor** in earnest, by [the plan below](#the-editors-plan), its first goal the sample mod made in it from an empty folder to finished, equal to `mods/sample` as it loads. Then [what mods need next](#what-mods-need-next), worked out with the user from the kinds of mods people will want. The ground under it was gone over first (Dec 19, 2026): it opens past a broken mod, the atlas sees triggers, `world.regate` brings objects out on the spot, the menus hold a mod's stats and skills, and a mod's files can be written without disturbing what their author wrote ([mod writer](systems/mod-writer.md)).

The **enhanced battle AI** ([Phase 6](#phase-6-enhancements-optional-post-parity)) and **the rest of a mod's own assets** (collision and fonts) are independent of it and can go at any time.

### The editor's plan

Agreed with the user Dec 19, 2026. What every slice holds to is in [the editor's principles](systems/editor.md#principles). E1 to E3 go in order; E4 to E8 need only them, and are mostly independent of each other.

| Slice | What | Status |
| --- | --- | --- |
| **E1 The mod session** | New, open and save a mod, over what it depends on and nothing else; undo and redo; previews, problems and the atlas following edits that aren't saved yet; files changed outside; and a JSON tab, the one way to make an edit until E3 ([the session](systems/editor.md#the-session)) | Done Dec 19, 2026 |
| **E2 The workspace** | Records open in tabs that split side by side and tear off into windows of their own, and come back with the mod. A tab out of sight costs nothing. Panels for what the mod changes, each record and field with its way back, and for its problems ([the workspace](systems/editor.md#the-workspace)) | Done Dec 19, 2026 |
| **E3 Forms** | A form for any record and map object, made from its type: fields by their meaning, what isn't set named at the end of each section, links picked, opened or made from the field, ops and effects in words, and new records by name ([the form](systems/editor.md#the-form)). A test makes the sample's records but its chunks, script and Lua by the form's gestures alone | Done Dec 19, 2026 |
| **E3b Pages** | An entity laid out as a character sheet, with their model and what hangs on them, a shop as a table with what it asks and pays, and the mod's name, version and dependencies. A change or a problem opens its field ([pages of their own](systems/editor.md#pages-of-their-own)) | Done Dec 19, 2026 |
| **E4 Tools for an AI** | `hbht-cli mod`, over the editor's session and form: find, show, change and check records, many edits as one, questions of the map (the ground, what's near, whether he can walk there), conversations played as text, and pictures. `mod help` prints [the guide](modding-by-command.md) an AI starts from. The editor follows files changed outside as they change, as steps that undo. The packages carry it ([releases](systems/releases.md#the-command-line)) | Done Dec 19, 2026 |
| **E5 Placing on the map** | People stand on the map where the game first has them. Things are picked and then dragged along the ground, put in whole from a menu, the list or a person's page, copied, turned, lifted and taken out, each as one step with what goes with them, across chunks too. What isn't the mod's moves only once that's said ([placing on the map](systems/editor.md#placing-on-the-map)). `hbht-cli mod place` and `put` do the same | Done Dec 19, 2026, for the user to try |
| **E6 Conversations** | A script's page to write in: lines read down a card, what parts goes beside and what comes together below, long jumps are named, and nobody places a card. Text is typed in the card with Enter for the next, choices, tests and effects are added by key or button, and it plays from any line as it stands ([conversations](systems/editor.md#conversations)). The sample's talk is written by its gestures in a test and plays the same | An early version, Dec 19, 2026. The user wrote a talk in it and is pleased with how it reads; cut-scenes they'll judge by real edits |
| **E7 Lua** | A mod's Lua files open in tabs, from the list, the op that calls one or a problem. Completions come from the API and the mod's records by name, mistakes are marked in a writer's words with a button where one can be put right, and F5 tries a handler over a copy of the editor's game ([Lua](systems/editor.md#lua)). `hbht-cli mod fire` tries a trigger by command | Done Dec 19, 2026 |
| **E8 Thumbnails** | The list as a grid of pictures for scenes, actors, images and textures, made in the background and kept on disk. Entities stay a list of names | Done (Dec 19, 2026), [pictures](systems/editor.md#pictures) |
| **E9 The sample, made by hand** | **Play here** (Dec 19, 2026) starts the game from the editor at a spot, in a window and a folder of its own, with the mod as it is, saved or not, and the editor's game's flags and party ([trying it in the game](systems/editor.md#trying-it-in-the-game)). The user made Maren's quest from an empty mod with it and played it through (Dec 21, 2026); it loads with no problems, and does what `mods/sample`'s does in words and numbers of its own | Done |

Beside them, when it's needed: renaming a record of the mod's own, with what names it in the mod ([mod writer](systems/mod-writer.md#whats-left-out)), as the editor makes IDs from names before the author has settled on them.

### What mods need next

Agreed with the user Dec 22, 2026, from going over what someone might do with Gwernia: a new ending, playing on after the crown, villagers with small errands, another start, new companions. Most of that can be made today; these are what stands in the way. They go roughly in this order.

| Slice | What | Status |
| --- | --- | --- |
| **T1 Shared scripts and party slots** | A script calls another on the same stage and goes on when it returns, with flags to say how it went. A script names whoever is in the party by their place in it (the leader and up to three companions) where it names an entity today, so it needs a mark a place rather than one for each person who might come. ([places](systems/scripts.md#places-in-the-party), [calling a script](systems/scripts.md#calling-a-script)) | Done Dec 22, 2026 |
| **T2 Asking someone to leave, as scripts** | One shared script asks whoever is in the party, any recruiting scene calls it and then looks for room, and each mod adds its own companion's lines to it ([how](modding.md#a-companion)). The shared script is a call with a list of scripts ([U1](systems/scripts.md#calling-a-script)), which mods can each add to, where they'd overwrite one another in a chain of Ifs. The places in the party are the engine's own IDs, `hbht:who/…`. The base game's twelve recruiting scenes stay as the ROM has them (the user's call, Dec 22, 2026): rewriting them is a mod's work | Done Dec 22, 2026 |
| **T3 Held poses** | Someone placed on the map can hold the end of an animation, such as a body lying where it fell ([a pose](systems/wanderers.md#a-pose)). No town guard or commoner has a fall to hold, so theirs waits for T7 | Done Dec 22, 2026 |
| **T4 Errands** | A wander node has whoever arrives do something: play an animation, take up or put away an item, turn, wait, make a sound, set a flag. A woman fills her bucket at the well and carries it down again ([how](modding.md#a-woman-at-the-well), [design](systems/wanderers.md#errands)) | Done Dec 22, 2026 |
| **T5 Tracks** | Part of a cut-scene runs beside the rest, so the camera pans or people move while the player reads at their own pace, and the two can wait for each other. Today a wait is the whole stage's, and A is dropped while the camera moves. With it, a camera move that goes round a point | Done Dec 22, 2026 ([tracks](systems/scripts.md#tracks), [going round](systems/scripts.md#going-round)). In cut-scenes alone: a conversation in trek has no stage |
| **T6 Staging in the editor** | A cut-scene on its map: its actors, marks and cameras shown at the line that's chosen, a camera set from the view (**Use this view**) with its marks made by the editor, and played on the map from any line | Seeing and playing done Dec 22, 2026 ([design](systems/editor.md#a-cut-scene-on-its-stage)), changing it there Dec 23 ([design](systems/editor.md#changing-it-there)). Left: putting people in by dragging them onto the stage |
| **T7 A mod's own animations** | An animation from a glTF for a model the base game has, such as a guard's fall ([how](modding.md#animations), [design](formats/animation.md#a-mods-animations)) | Done Dec 22, 2026. Tried through Blender by script, and not yet by hand |
| **T8 A mod's own animated actors** | People and creatures with a model of a mod's own that move, on an armature or in parts, brought in from one .glb with their actor made for them ([how](modding.md#people-and-creatures), [design](formats/animation.md#a-mods-actors)) | Done Dec 23, 2026, tried with files that Blender exported by script |
| **T9 Hands for the townsfolk** | Everyone in the game with arms can hold something: their hands are found from how the model was drawn, and an actor's `hands` can correct them ([hands](formats/actors.md#hands)). An item with `hangs` stays upright as it's carried ([what hangs](systems/items.md#what-hangs)) | Done Dec 24, 2026. Left: a script's hold is the right hand's alone, and no shield arm is found |

Smaller, found on the way: a placed model of a mod's isn't solid, a record can't be renamed, and several lines of a script can't be copied at once.

### Composed shots

Agreed with the user Dec 24, 2026, from five scenes they'd like to add one day. A cinematic's shot was one baked animation in a sealed scene of its own, which a mod can recut and can't make. A composed shot is made of the game's own parts: a place on the map, a cast with their moves and animations, and a camera, all to the shot's clock. Cut-scenes stay as they are, at the player's pace, and a trigger leads from one to the other. All of it is in main since the user tried it, Dec 28, 2026.

| Slice | What | Status |
| --- | --- | --- |
| **C0 The timeline** | A cinematic's page as a video editor has it: shots, captions, fades and music in lanes under the game's picture, played and scrubbed. Music that goes on across a cut | Done Dec 28, 2026. Left: the Problems panel says nothing of a caption that never shows, and a mod's own animation put on a shot by its fields may not show until the mod is opened again |
| **C1 Composed shots, played** | The format, and the game and the timeline's picture playing it: a place, a cast that can name whoever is in the party, and a keyed camera, where any tick can be shown without playing to it | Done Dec 28, 2026. Left: a first shot holds the picture for up to a fifth of a second as it's made |
| **C2 The camera, made in the timeline** | A composed shot made from the page, its camera's keys in a lane, and the camera set from the view, with the shot seen from outside | Done Dec 28, 2026. Left: what the camera is aimed at has no handle from outside |
| **C2b The cast, made in the timeline** | A lane for each of the cast, with where they go and what they play and hold, and people put in and moved in the view | Done Dec 28, 2026. Left: several at once can be sent and moved, but not edited together on their rows, and eight moved together late in a shot take 18 ms a move of the mouse |
| **C2c Animations that carry** | An animation in a shot that moves whoever plays it over the ground, as it was animated: a step back, a stagger, a shove. Walking stays as it is, facing the way they go (the user's call, Dec 24, 2026: the game's animations have no way of stepping back). One that's wanted often is given to the actor as a state of its own, and is then among those a shot offers | Done Dec 28, 2026. Any animation that ends somewhere else than it began carries, falls among them. Left: one that goes to the side or turns whoever plays it, which needs the bringing in of animations to keep what it now drops, and a mod's own models on an armature |
| **C3 A camera from Blender** | A camera's move brought in from a glTF, as animations are, against the place and the cast written out for it | Done Dec 28, 2026. The whole way there and back was tried in Blender by script. Left: no keys go beside a move |
| **C4 Crossfades and shake** | One shot dissolving into the next with both moving, and a camera that shakes | Done Dec 28, 2026. A cinematic can dissolve in from a cut-scene too. Left: dissolving out of the last shot into the world |
| **C5 Weather and effects** | Rain, snow, wind and lightning, and fires, smoke and bursts, in lanes | Done Dec 28, 2026. Left: wind moves only what falls and the clouds, so a sail or a tree that bends in it needs new drawing, and rain is faint in a still picture even at its hardest |
| **C5b Sound effects** | Sounds in a lane, with the rain's and the thunder's, and the cast's steps, voices and weapons | Done Dec 28, 2026. Left: snow, wind and fire are silent, as the game has no sound for them |
| **C6 A mod's own sounds and music** | Brought in from a file, for anything in a mod that plays one | Done Dec 28, 2026, WAV and OGG. Left: music always comes round again, and a file dropped on a timeline goes in the mod and not on the lane |

### From the user's try-out

The user tried what T1 to T9 and the staging built (Dec 28, 2026): the errands, the carriers, making room in the party, the road scene, the bodies and the people made in Blender all work as they stand. These came of it, agreed with the user the same day.

| Slice | What | Status |
| --- | --- | --- |
| **U1 Several scripts from one call** | `script.call` runs a list of scripts in order, which mods append to, and may stop early, as once there's room in the party ([calling a script](systems/scripts.md#calling-a-script), [how](modding.md#a-companion)). It took the place of a node of its own for this, which the user couldn't follow | Done Dec 28, 2026 |
| **U2 Marks and new scenes on the stage** | A mark that's behind or under something is drawn darker. Someone whose mark has no ground under it is said in red (the user moved mark 39 of `0x039B`, which is both a camera's and Alaron's first place, and he fell out of the world). A script with no stage yet is given one by picking a spot on the map, with the view above the ground ([editor](systems/editor.md#a-scene-with-no-place-yet)) | Done |
| **U3 Fades, held sizes, solid bodies** | An op that fades an actor out or in, with their shadow and what they hold, for those who should vanish rather than stand past the frame's edge in widescreen. A size for what's held, each time it's held. A body on the ground can be made solid, and isn't otherwise ([fading](systems/scripts.md#fading-someone), [a pose](systems/wanderers.md#a-pose)) | Done Dec 28, 2026. Left: someone fading shows over water or glass in front of them, and nothing sets a hold's size on a shot's timeline but its fields |
| **U4 The conversation camera's jump, and light on everyone** | A new page whose shot comes out as the one that's shown keeps it, drift and all. Fires, lamps and windows on the map light everyone near them, in cut-scenes too, where 1.0 lights the player alone; the user chose it from before-and-after pictures, with no setting ([point lights](systems/rendering.md#point-lights)) | Done Dec 28, 2026 ([cameras](systems/cameras.md#the-enhanced-conversation-camera-camera-enhanced)) |
| **U5 The script page** | Whether it's a conversation or a cut-scene is on the toolbar, which changes it, and asked for a new one. What the right-click menu and the lists of steps can't do here is greyed, with why. Notes on a script and on its lines. Icons for a script's steps and for the record types | Done Dec 28, 2026 ([editor](systems/editor.md#what-a-script-is)) |

### Bodies

Agreed with the user Dec 28, 2026: what a mod can do with how people stand, look and move. Roughly in this order.

| Slice | What | Status |
| --- | --- | --- |
| **B1 Places in an animation** | A pose starts, and may stop, anywhere in its animation, and one that stops goes round between the two with an ease ([a pose](systems/wanderers.md#a-pose)). In the editor, these and when a blow lands or a sound plays are dialled in on the model ([editor](systems/editor.md#a-place-in-an-animation)) | Done Dec 28, 2026. Left: a start and a stop for `actor.animate` and a shot's cues |
| **B2 Looking** | A cut-scene has someone look at a person or a mark, or turn, nod or tilt their head, eased, over whatever they're doing. Which part is the head is found from how the model was drawn, as hands are, and an actor's record can correct it. Each actor has how far it can turn, as a hood may not turn as far as a bare head: worked out where it can be, and to be judged by eye. Alaron's head turns by itself toward what's near, smoother than 1.0's and to every container ([heads](formats/actors.md#alarons-head), [looking](systems/scripts.md#looking-at-something)) | Done Dec 28, 2026. Left: looks on the timeline, which are in the fields alone, and talkers in trek, who can't be told to |
| **B3 A new model for one of the game's own people** | A model on an armature, with fingers if its artist likes, in place of one of the game's, for everyone who has it ([how](modding.md#a-new-model-for-one-of-the-games-people), [design](formats/actors.md#one-in-place-of-another)) | Done Dec 28, 2026, tried with a person made here in place of Brenna and the town guards, in trek, conversations, cut-scenes and battles. No artist has made one yet |
| **B4 Grips** | A weapon says how it's gripped, a few kinds in all, and a model with fingers has a pose of them for each ([how](modding.md#fingers), [design](formats/actors.md#grips)) | Done Dec 29, 2026, tried with a person made here, in battles, a cut-scene and the editor. No artist has made one yet |
| **B5 Eyes and faces** | A mod's own people with shape keys that their animations move, eyes that go to a look ahead of the head, expressions by name for a scene, a talk or a shot to ask for, and a blink of their own ([how](modding.md#a-face), [design](formats/actors.md#expressions)) | Done Dec 29, 2026, tried on a person that Blender exported by script. Left: a shot written out for Blender has no shape keys in it |

**Animations aren't shared between models** (the user's call). The game's 104 bodies have 97 layouts of joints, so carrying one from body to body would need its parts matched and its feet corrected. A new request is animated for each actor that's to have it. Looking is the one thing everyone gets.

A trap for B2: locator 3, which spells take for the head, is on the chest's joint for nearly everyone. A rough rule, the middle branches off the chest that rise above the shoulders, found a head on 70 of the 84 with both hands known. Some have several, as Brenna's hair is a branch of its own beside her neck.

### Music as notes

The user's idea, Dec 28, 2026: the samples are good and the music isn't, so a composer should be able to rewrite it on the same samples, and not only put recordings in its place.

| Task | Status |
| --- | --- |
| **N1 To a tracker and back** | A sequence written out as an XM and brought back as notes ([audio](systems/audio.md#music-from-a-tracker)), begun with the Jundar interiors' music, which comes back the same. Done Dec 28, 2026, by command, and by dropping one on the editor |

### Wording audit

The user's request, Dec 29, 2026, for later. Claude wrote most of the text that mod authors read, and people have started to recognise its habits: the phrases, sentence structures and terms it favours. Audit that text and rewrite those parts in a more neutral tone.

- **In scope:** the modding guides ([modding](modding.md), [by command](modding-by-command.md)), the editor's labels, help and problem messages, and `hbht-cli`'s output.
- **Out of scope:** the README and the site, which the user wrote almost entirely; the original game's text; and wording the user chose, such as [the enhanced AI's log lines](systems/combat-minds.md).
- **The game's own menus and messages** mostly stay. They have little room, so dense wording suits them: "Combat Turns: Start Early" is about the longest row that fits, and "Pace: Brisk" is an odd choice of word that describes a 1.3x walking speed well.
- **First step:** collect the habits from the text itself and agree on a list with the user. The list then guides the rewrite and anything written afterwards.
- Some tests compare messages word for word, and will need updating with them.

### Left over from finished work

- **The Lua host** (Dec 17, 2026, [lua](systems/lua.md#whats-left)) left these:
  - The VM's `..` has no length cap, so a doubling loop reaches 2 GB before it fails as a Lua error. The fix is a check in Lua-CSharp's `CONCAT`; raising it upstream is the user's call.
  - No `require` across a plugin's files, `print` goes to no console, and the ops that take over (`cinematic.play`, `script.start` and the rest) aren't in the API.
  - A spell's `lua` effect loads and does nothing.
- **The UI's layout that's still in the views** ([ui](systems/ui.md)), to come back to: a popup's layout and its mouse hit-testing are worked out in the views' `UiPainter` from the measured text, where the core lays text out and could own both, in a layout a test can reach; each of eleven views builds a `UiPainter` of its own, so each decodes the same fonts and panel pieces into textures of its own; and the aim marker's view sweeps the world for its floor on every drawn frame, which the battle's frame could carry as it does the ring's ground.
- **The data format audit** (Dec 14, 2026, [plugins](systems/plugins.md), [ADR 0051](adr/0051-how-content-comes-out-of-the-code.md#names-and-values)) left these:
  - A map set's minimap sections are still found by position, which a save's seen pieces go by, so a mod can't add one to a base map set without a step in the save format. A terrain surface has no record, so a footsteps record's `surfaces` is a list by surface number.
  - Values every base record shares and that aren't none, zero or false are written on each (an entity body's `setOffTurn`, `stopPace`, `stopReach`, `stride` and `trekRadius` among them, the port's own tuning): candidates for a rules record.
  - An entity's `defeated` flag can't be a trigger yet: 1.0 sets it on a win if the boss was among the first four listed, fallen or not, and `check.enemy` counts only those standing.
  - The schema's descriptions come from `HBHT.Plugins.xml` beside the assembly; that a packaged release carries it hasn't been looked at ([releases](systems/releases.md)).
  - A map object copied with `with` loses the name it was read with (nothing copies one today).
- **A mod's own skills and stats** (Dec 13, 2026, [characters](systems/characters.md#a-mods-own-stats-and-skills)): the engine's own rules (hit points, Stamina's cost, the Level, Wizard's spells, the shield) stay about the original's stats and skills, and a mod's are left out of a 1.0 Controller Pak save. A stat or skill whose name is cut short in a list can't be read whole anywhere, as its details have no title.
- **The mod session** (Dec 19, 2026, [editor](systems/editor.md#the-session)) left these:
  - A change on disk to a mod that this one depends on shows only once this one is opened again.
  - A flag that the editor's game lost with its record doesn't come back as that's undone.
  - Files changed outside are a step, so reading them clears what could be redone.
  - Edits made in the second or two while a mod is closing are lost.
  - The game loads a Lua file that isn't UTF-8 with its accents gone and says nothing, though the editor won't edit one.
- **The workspace** (Dec 19, 2026, [editor](systems/editor.md#the-workspace)) left these:
  - A preview that plays over the editor's game (an item, a shop, a character, the Party tab) is made again at every edit, which closes a shop's window open in it.
  - The map of a tab stays loaded until the tab closes, and browsing chunk by chunk adds to it.
  - The Changes panel says nothing of the mod's Lua, its name, version and dependencies.
  - The release's Godot template has `CodeEdit`, `CodeHighlighter` and `ColorPicker` again (`hbht.gdbuild`), so the next package builds the template afresh. A Windows package made with Godot's own template runs the game, the editor and `hbht-cli` (Dec 19, 2026); one with HBHT's hasn't been made since, nor a Linux one.
- **The form and the pages** (Dec 19, 2026, [editor](systems/editor.md#the-form)) left these:
  - A body made by picking a model starts with no radius or height, so a copy is the way to a working character.
  - Alaron is said to train, as the import names him in the op of trainers no npc is found for.
  - The form offers what the check always refuses: a formula for a Logic flag's check, a weapon on an amulet, and `lockLevels` where nothing checks the lock.
  - A map set's spawn is found by a number alone, so two mods that add one can pick the same, and giving one another number doesn't change the teleporters that lead to it.
  - What was typed and refused in a plain list's element doesn't go back with it as a change to the list is undone.
  - A mod installed while another is open can't be made a dependency until that one is opened again.
- **The command line for mods** (Dec 19, 2026, [editor](systems/editor.md#the-command-line-for-mods)) left these:
  - `check` says nothing of a thing placed in the air or out of reach. `ground` and `walk` do, if asked.
  - A record tells of its first unreadable field alone, so an AI finds a new record's missing fields one check at a time.
- **Conversations** (Dec 19, 2026, [editor](systems/editor.md#conversations)) left these, for after the user has tried it:
  - Several lines can't be chosen at once, to copy or move them to another branch or script.
  - A talk made from nothing has no one to say its lines until a map object has it for its script, or its writer picks who speaks, so the first lines are no one's and an answer may be given to Alaron.
  - A book, a sign and the help are shown in a conversation's box.
  - The form offers a condition's *Between* on a node, where the game refuses it.
  - A line put before the first of another plugin's script rewrites its node 0 in the patch, over another mod's change to it.
  - Where a cut-scene's marks are isn't shown.
  - A line that goes back to the choices is one with no link, which goes to whichever were shown last. The gestures name the menu where one has to be told from another.
- **Placing on the map** (Dec 19, 2026, [editor](systems/editor.md#placing-on-the-map)) left these:
  - Where a new game starts is marked and can't be dragged, and how far something reaches or someone wanders is a number with no handle.
  - Trigger triangles stay where they are when what they set off is moved, as they're the chunk's collision.
  - Camera objects aren't in the Add menu, and nothing shows what's been cut and not yet pasted.
  - A copied npc has the first one's conversation, so they share what it remembers, and a copied reference point has the same mark.
  - A tripwire takes along only a scene within half a unit of it, which leaves 30 of the base game's behind as they're moved.
  - `place` and `put` with no height take the highest floor there is and don't say there were others.
- **The Lua page** (Dec 19, 2026, [editor](systems/editor.md#lua)) left these:
  - An op's `reads` can't say "whoever the event's about", so a handler that reads the dead one's sheet has to list every entity that may be. That's the host's ([lua](systems/lua.md)).
  - A handler that nothing calls can't be tried, and who struck can't be picked for a trial.
- **Play here** (Dec 19, 2026, [editor](systems/editor.md#trying-it-in-the-game)) left these: the game's window opens in the middle of the screen each time rather than where the last one was, and a message of the game's doesn't open a Lua file at its line.
- **Thumbnails** (Dec 19, 2026, [editor](systems/editor.md#pictures)) left these: scenery is told only by where it stands, as nothing in the data says "bush"; a picture dragged to a form's field hasn't been tried, nor a picker in a torn-off window; pictures are drawn while the main window's keys and mouse are still, whatever's done in a torn-off one; and a model that fails to draw in a way that isn't foreseen is tried again without end.
- **The quest atlas** ([editor](systems/editor.md)): the world map pieces', the minimaps' and the camping record's flags aren't in it, nor an edge from a trigger to the script or cinematic it's about, and a disabled trigger isn't shown at all.
- **Writing a mod's files** ([mod writer](systems/mod-writer.md#whats-left-out)): renaming a record and moving one to another file aren't done. Moving an element within someone else's plain list writes the whole list, so other mods' edits to it can be lost.
- **A broken mod in the editor** ([plugins](systems/plugins.md#when-a-mod-is-broken)): each record tells of its first unreadable field alone, so fixing one can bring up the next. With no mod open, a change on disk shows only once the plugins folder is picked again.
- **Releases** ([releases](systems/releases.md#not-done-yet)): no macOS build, no signing, no arm64; each for when it's asked for.
- **The packages' ReadyToRun** (Dec 6, 2026, [releases](systems/releases.md#the-net-runtime)): run on Windows only: whether Linux's precompiled build runs hasn't been checked, and the package's startup line says `HBHT.Plugins` isn't optimized, which wasn't looked at in the export.

## Phases

Sizes are relative: S, M, L, XL. **Bold** tasks block other work. Phase 0 settled how the reimplementation is built, in the binding [ADRs](adr/README.md). Phases 0 to 4 are done; their tables keep what each task number means.

### Phase 0: Foundations

| Task | Status |
| --- | --- |
| **0.1 Reference rig:** an emulator with a debugger, the NA 1.0 and debug ROMs, checkpoints ([reference-rig](reference-rig.md)) | Done |
| **0.2 ROM identification:** hashing, byte order, the header, per-version offsets (`RomImage`) | Done |
| **0.3 Borg archive reader:** `Borg_List`, the LZB and LZ01x decompressors | Done |
| **0.4 DB table readers,** cross-checked against AidynEditor | Done |
| **0.5 Architecture decisions** as ADRs | Done |
| **0.6 Asset inspector,** which becomes the editor ([ADR 0010](adr/0010-editor-reads-plugins.md), [editor](systems/editor.md)) | Done Sep 30, 2026; grows into the mod editor (Phase 5) |

#### The code index and the symbol map

These tasks give the rig the project's own way to find a system's code, names for it, and the layout of what it touches. The [reference rig](reference-rig.md) says how to use each.

| Task | Status |
| --- | --- |
| **0.7 Code index:** every function, its callers, callees, data, strings and jump tables | Done Oct 4, 2026, exported from Ghidra (0.14) |
| **0.8 Symbol map:** `tools/symbols/`, which every research run adds to | Seeded Oct 4, 2026; ongoing |
| **0.9 Source files and the two builds** (`tools/builds.py`) | Done Oct 4, 2026 |
| **0.10 RAM maps:** `bst.py --diff` between checkpoints | Done Oct 4, 2026 |
| **0.11 gdb on a checkpoint** (`tools/gdb.ps1`, 1.0's only) | Done Oct 4, 2026 |
| **0.12 Traces:** the code an action runs (`tools/trace.ps1`) | Done Oct 4, 2026 |
| **0.13 Combat captures** (the user): 14 checkpoints of one battle, from the field before it to the loot | Done Oct 18, 2026; lost Nov 13, 2026 |
| **0.14 A decompiler of our own:** Ghidra headless over 1.0, with the symbol map | Done Oct 4, 2026 |

### Phase 1: Format decoding

Each track ended with an exporter to an open format and a viewer in the editor.

| Track | Contents | Status |
| --- | --- | --- |
| **1A Static graphics** | Borg1 textures, Borg8 UI images, Borg2 models, Borg3 cameras, Borg4 lights, Borg5 scenes | Done |
| **1B Animation** | Borg6 tracks, Borg7 actors, Borg5 particles | Done Sep 27, 2026 |
| **1C Maps** | Map sets' chunks, Borg9 collision and map objects | Done Sep 27, 2026 |
| **1D Audio** | Borg11 samples, Borg12 sequences, the audiokey table ([audio](systems/audio.md)) | Done Oct 10, 2026 |
| **1E Quest atlas** | Borg13 scripts, the flag network, flag cross-references, journal links (`hbht-cli flag <n>`, the editor's Atlas tab) | Done |
| **1F Text & UI assets** | String tables, fonts, portraits, menu images | Done |
| **1G Saves** | The original's Controller Pak saves (`hbht-cli save from-pak`, [saves](systems/saves.md#the-originals-save)); no button for it, the user's choice | Done Oct 2026 |
| **1H Hardcoded content** | Every piece of content in code, each given an [ADR 0008](adr/0008-content-logic-layers.md) layer ([code-tables](formats/code-tables.md)) | Done Oct 19, 2026; its log closed Dec 13, 2026 |

### Phase 2: Rules core (headless, test-driven)

The source files are the debug build's.

| Task | Source | Status |
| --- | --- | --- |
| **2.1 Flag engine** | `gamestatefunnel.cpp` | Done |
| **2.2 Characters** | `gameclasses/` | Done Sep 30, 2026 |
| **2.3 Items & inventory** | `data/itemdb.cpp`, `chestdb.cpp`, `shopdb.cpp` | Done Oct 1, 2026 |
| **2.4 Borg13 VM** | `dialogue.cpp` | Done |
| **2.5 Combat rules** ([combat](systems/combat.md)) | `combatengine/combat.cpp`, `combatEntity.cpp`, `turn.cpp`, `src/gamecombat.cpp` | Done Oct 19, 2026 |
| **2.6 Enemy AI** ([combat ai](systems/combat-ai.md)) | `combatengine/aiInfo.cpp`, `aiscores.cpp` | Done Oct 19, 2026 |
| **2.7 Time & camping** ([camping](systems/camping.md)) | `sundial.cpp`, `menus/campmenucontroller.cpp` | Done Oct 18, 2026 |
| **2.8 Save/load** ([saves](systems/saves.md)) | `questdata.cpp`, `saveParty.cpp` | Done Oct 1, 2026 |
| **2.9 Differential tests** | | Done Nov 7, 2026: 1.0's own functions run on its RAM and the user's logged battles, against the port's; the findings are in the combat docs, and the tests and tooling are gone |
| **2.10 Events and triggers** ([events](systems/events.md)) | The 1H audit | Done Oct 19, 2026 |

### Phase 3: Godot runtime

Vertical slices, each one playable ([runtime](systems/runtime.md)).

| Slice | Contents | Status |
| --- | --- | --- |
| **M1: Walk Gwernia** | Chunks, terrain, the N64 material, collision, the player, the camera, the sky | Done Sep 29, 2026 |
| **M2: Talk and trade** | Map objects, wanderers, conversations, shops, the pause menu, the journal, cut-scenes, training, camping, the HUD | Done Oct 4, 2026 |
| **M3: Fight** | Arenas, the turn UI, targeting, spell visuals, the combat log, XP and loot ([combat](systems/combat.md#the-port)) | Done Oct 19, 2026 |
| **M4: The prologue** | The opening through leaving Gwernia | Done Oct 22, 2026 |
| **M5: Full playthrough parity** | Every region, every quest and the ending | Done Dec 11, 2026, on the user's word |

### Phase 4: Content parity

Done Dec 11, 2026, on the user's word: their own playthrough end to end, and the playthrough bot's flag coverage. Every flag that's used and can change has a name ([flags](systems/flags.md#labels)); what's left unset can't be set in 1.0 either. Which of the original's bugs the port fixes is settled one at a time in each system's doc ([ADR 0018](adr/0018-the-port-fixes-bugs-and-sets-enhancements.md)).

#### The playthrough bot

Done Nov 14, 2026. `hbht-cli playthrough` plays the game headless from a start to a goal, the ending among them, and `cover` sets every flag reachable over a tree of saves. How it's built and what it found are in [playthrough](systems/playthrough.md).

### Phase 5: Mod system and tools

The base game is a plugin, so the mod format is exercised all the time; Phase 5 exposes it and builds tooling on top. The open tasks are in the order [above](#next).

| Task | Size | Status |
| --- | --- | --- |
| Scripting: a Borg13 superset for dialogue and cut-scenes, plus sandboxed Lua event handlers on the 2.10 events ([ADR 0008](adr/0008-content-logic-layers.md)). Mods can't load .NET assemblies | L | The host done Dec 17, 2026 ([lua](systems/lua.md)): the `lua` op runs a plugin's handler in triggers and scripts, sandboxed, budgeted and all or nothing, with the ops a trigger runs as its API. The battle's first ops the same day ([events](systems/events.md#inside-a-battle)): a member healed, a line held, the victory line changed, a loss spared and held. Then a blow before it lands (`blow.landing`): its damage changed, its target keeled over, and the hits a combatant has taken counted. Then an enemy joining, a round ending, a body touching another and an aura about to fell someone, with an aura's hurt, a walk set and a battle ended with no winner. Dec 18: a battle leaving (`battle.ending`), and characters, their sheets read and their stats, skills, spells and protection raised |
| **One-offs out of the data.** Fields that configure an engine feature for a single use, such as the Goblin Ambush's `battleRules` (`keelOver`, `healsLeader`, `winsQuietly`, `nonLethal`) and the combat record's `shadow` rule (`merges`, `boost`, `vanishRounds`), with whatever else the audit finds. As layer 3 they're features no mod will reuse, in record types every modder reads; as triggers over general ops, or Lua handlers where triggers can't say them, they're content, and the record types stay general. Some need events inside a battle (an effect landing, every tick) that the core doesn't fire yet. Needs the Lua host | M | `healsLeader`, `winsQuietly` and `nonLethal` with its line, hold and waking hour moved Dec 17, 2026: triggers on the battle's new ops ([events](systems/events.md#the-base-plugins)), and ADR 0008 edited. `keelOver` the same day, two triggers on `blow.landing` (`battle.damage`, `battle.keelOver`, `check.hitsTaken`), so `battleRules` is `flee` alone. The Shadow's rule the same day: its aura and touch on its entity and eight triggers on the battle's new events, so the combat record has no `shadow` ([combat](systems/combat.md#how-the-port-carries-the-shadow)). Its merge, at first a field and an op of its own, became a Lua handler over general character functions Dec 18 ([lua](systems/lua.md#the-base-plugin)). The audit's other one-offs (`defeated`, Sholeh fighting for the party, `rooted`, `restyle`) stay features of their entities: each is an idea a mod's boss reuses as it is. Done Dec 18, 2026 |
| Asset overrides (glTF, PNG, OGG) and new assets | M | Pictures, textures and still models done Dec 22, 2026 ([plugins](systems/plugins.md#a-mods-assets), [modding](modding.md#your-own-art)). Animations for the base game's models the same day ([animation](formats/animation.md#a-mods-animations)). Animated actors came Dec 24 and sounds and music (WAV, OGG) Dec 28 ([audio](systems/audio.md#a-mods-own-sounds)). Left: collision (a placed model isn't solid), fonts and fills. Smaller: a replaced texture keeps the old one's blending, so holes in place of a solid one aren't cut out |
| Kinds of weather as records, so a mod can add one with its own look (a sandstorm for the desert); clear, fog, rain and snow are the engine's four today ([hardcoded content](hardcoded-content.md#whats-left)). Later, the user's call | M | |
| **Editor.** Grow the editor into a Construction Set over the audited format, by [its plan](#the-editors-plan). Left for after the plan: the HUD and the World tab, which the runtime draws and the editor doesn't yet; its map object pages using doors, tripwires and teleporters; and how it shows a cut-scene on its map, past the reference points it draws, which is to be worked out with the user | XL | Planned Dec 19, 2026 |
| A bugfix mod: the content fixes the user chooses, as patches to the base plugin ([ADR 0029](adr/0029-content-fixes-wait-for-a-bugfix-mod.md)), for what crashed or softlocked the original and wording the game is inconsistent in. So far: script 1040's node 24 linked to node 25, so the harbour reunion plays with Dougal in the party ([scripts](systems/scripts.md#faults)), and Sense Aura's "Hitpoints" as "Hit Points" ([combat-actions](systems/combat-actions.md#spells-potions-and-skills-in-a-turn)) | S | |
| The cheats' toggles and `!version`, which need engine options first ([hardcoded content](hardcoded-content.md#cheats)) | S | |
| **Total conversions,** much later, the user's call. A mod made with no dependencies is a base of its own beside the import, `merlonia.base` with the ID `merlonia`, as `aidyn.base` has `aidyn`. A game plays over one base, and a mod's dependencies say which. Today `aidyn.base` is always loaded first and always beneath a mod, whatever its manifest says, and the one constant `RecordId.BaseNamespace` means two things to tell apart: which plugin is the base, and which numbered records the engine asks for itself (`RecordId.Hex`, `Decimal`). It needs a mod's own assets first, since a base brings its own fonts, menus and maps. Until then the editor has every new mod depend on `aidyn` | L | |

Done:

- **Writing edits into a mod's files** (Dec 19, 2026, [mod writer](systems/mod-writer.md)): `ModProject` takes a record as it should be, works out what the mod must say and rewrites that text alone, with undo. A test makes the sample mod with it from an empty folder.
- **Gating again from a script** (Dec 19, 2026): `world.regate`, which a conversation, a trigger or a Lua handler runs to bring out or take away what its flags now say, as the conversation ends ([map objects](systems/map-objects.md#gating-again)).
- **The data format audit** (Dec 14, 2026, importer 109): every record type gone over as one format ([plugins](systems/plugins.md), [ADR 0051](adr/0051-how-content-comes-out-of-the-code.md#names-and-values)); what it left is [above](#left-over-from-finished-work).
- **Mods' namespaces** (Dec 15, 2026): a mod's keys are names, and what lists or numbers records takes a mod's (`PluginSet.InOrder`, `ModKeysTests`).
- **Documentation and a sample mod** (Dec 15, 2026): [modding](modding.md) and `mods/sample`, played by `SampleModTests` and the playthrough bot.
- **The plugin loader:** load order, dependencies, field-level merges, the conflict report (`PluginSet`, `hbht-cli conflicts`, `hbht-cli schema`).
- **Edited ROMs and NA 1.1**, in the editor as in the CLI (Dec 13, 2026, [rom](formats/rom.md#edited-roms), [importer](systems/importer.md#edited-roms)): Aidyn Plus and Action Edition import. A hack that moves or resizes a DB table is refused, which no hack needs yet.
- **Content out of code** (Dec 13, 2026): the [hardcoded content](hardcoded-content.md) log is closed, and how a record is shaped is [ADR 0051](adr/0051-how-content-comes-out-of-the-code.md).
- **A mod's own skills and stats** (Dec 13, 2026, [characters](systems/characters.md#a-mods-own-stats-and-skills)): checked, offered, trained, shown and saved as the original's.
- **Cheat codes** (Nov 15, 2026, [events](systems/events.md#cheats)): those that set a flag, give experience or gold or say something are the base plugin's triggers. The model swaps aren't planned.

### Phase 6: Enhancements (optional, post-parity)

Each a setting on the options menu ([ADR 0018](adr/0018-the-port-fixes-bugs-and-sets-enhancements.md)), its design in its system's doc. Widescreen, higher resolution, higher frame rate, longer draw distance and quality-of-life options such as visible stealth feedback fit here. Some came early and are the default: the floating conversation box, a UI screen of any shape, and rebindable controls with mouse look ([pause menu](systems/pause-menu.md#controls)). The faithful mode, with its overscan bars, is left for here ([ui](systems/ui.md#a-faithful-mode-later)).

| Task | Size | Status |
| --- | --- | --- |
| **The enhanced battle AI,** the last planned in-engine enhancement: Battle AI, Original or Enhanced. Enemies find their way over the arena's real ground, around the bodies on it ([combat paths](systems/combat-paths.md)), and decide by minds of their own: what each has seen the party do, its Intelligence, Strength and morale, and what has been done to it and its friends. One that holds back does so for a reason the log tells, which the player can bring about ([combat minds](systems/combat-minds.md)). `hbht-cli battle balance` measures it against the original's ([battle balance](systems/battle-balance.md#where-the-enhanced-ai-stands)): near it for a party played sensibly, harder for one played by the original's AI. Original stays the default and keeps combat parity | M | Built Dec 22, 2026. The gryphons at sea and the two Dracoverns at Q19 are far harder than the original's stuck ones, and stay so (the user's call) |

## Risk register

| Risk | Impact | Mitigation |
| --- | --- | --- |
| Scope fatigue over several years | Project dies | Vertical slices so something is always playable. The editor is useful to the community on its own. |
| Legal | Takedown | Never distribute ROM-derived assets or data; plugins ship only as deltas and original assets. The port never copied the decomp's code (the README credits its early research). |
