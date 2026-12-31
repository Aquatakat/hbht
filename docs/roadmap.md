# Aidyn Chronicles Reimplementation: Roadmap

Sep 26, 2026 · Updated Dec 30, 2026

This file has two things: [what's open](#where-things-stand), and [what the task numbers mean](#task-numbers). How anything was built is in its system's doc.

## Where things stand

The game plays end to end, on the user's word (Dec 11, 2026). Phases 0 to 4 are done, and so is every slice planned so far for the editor, for what mods need, for composed shots, for bodies and for music as notes. What's left is the rest of Phase 5 (the mod system and its tools), one item of Phase 6, and the smaller items listed by area below.

This is the one list of open work. When something finishes, take it off, and leave at most its number and a link under [Task numbers](#task-numbers). When a playtest or a finished task leaves work behind, add it here. What only the user can check is in [user-checks](user-checks.md).

### Next

The larger tasks, in order. Sizes, where one was given, are relative: S, M, L.

| Task | Size |
| --- | --- |
| **Moddable menus,** [below](#moddable-menus): every menu and HUD as records a mod can patch or replace, the game's own among them. | L |
| **The rest of the editor:** the World tab, which the runtime draws and the editor doesn't yet, and using doors, tripwires and teleporters from their map object pages. Then the [smaller items](#the-editor) | |
| **A bugfix mod:** the content fixes the user chooses, as patches to the base plugin ([ADR 0029](adr/0029-content-fixes-wait-for-a-bugfix-mod.md)). So far: link script 1040's node 24 to node 25, so that the harbour reunion plays with Dougal in the party ([scripts](systems/scripts.md#faults)); and Sense Aura's "Hitpoints" becomes "Hit Points" ([combat-actions](systems/combat-actions.md#spells-potions-and-skills-in-a-turn)). Those are the least of it. The user knows of more from playing, each to be looked into and settled by itself: Becan disappears in some circumstances; the end of Shamsuk's Tower can be done out of order, which keeps Farris, who's only meant to be along for a while, in the party; and Fyrsil offers to barter but has no shop. The rest are to be found by going through the game town by town, so it's a run of slices with no known end, not one | L |
| **The cheats' toggles and `!version`,** which need engine options first ([hardcoded content](hardcoded-content.md#cheats)) | S |
| **The wording audit,** [below](#wording-audit). For later | |
| **Kinds of weather as records,** so that a mod can add one with its own look ([hardcoded content](hardcoded-content.md#whats-left)). For later, the user's call | M |
| **A faithful mode,** a setting for the original's screen and overscan bars ([ui](systems/ui.md#a-faithful-mode-later)). Phase 6. Quality-of-life options, such as visible stealth feedback, would go there too | |
| **Total conversions,** [below](#total-conversions). Much later, the user's call | L |

### Wording audit

The user's request, Dec 29, 2026, for later. Claude wrote most of the text that mod authors read, and people have started to recognise its habits: the phrases, sentence structures and terms it favours. Audit that text and rewrite those parts in a more neutral tone.

- **In scope:** the modding guides ([modding](modding.md), [by command](modding-by-command.md)), the editor's labels, help and problem messages, and `hbht-cli`'s output.
- **Out of scope:** the README and the site, which the user wrote almost entirely; the original game's text; and wording the user chose, such as [the enhanced AI's log lines](systems/combat-minds.md).
- **The game's own menus and messages** mostly stay. They have little room, so dense wording suits them: "Combat Turns: Start Early" is about the longest row that fits, and "Pace: Brisk" is an odd choice of word that describes a 1.3x walking speed well.
- **First step:** collect the habits from the text itself and agree on a list with the user. The list then guides the rewrite and anything written afterwards.
- Some tests compare messages word for word, and will need updating with them.

### Moddable menus

The user's request, Dec 30, 2026. A menu or a HUD becomes a record that a mod can patch by the element or replace whole, and the game's own move to it one screen at a time, so there's one menu system in the end ([ADR 0014](adr/0014-menus-keep-the-originals-layouts.md)). A screen's old view goes once its new one looks the same. Pixel-exact isn't the bar: the user accepts a small difference, such as a feathered corner's shading.

What the design holds to, which a prototype (G0, in two rounds, Dec 30, 2026, on the branch `spike/menus-g0`, not for merging) bore out on a message box, the Party tab's item list with its details, and the scroll:

- **A format of our own, not Godot scenes.** A `.tscn` can run code as it loads, with no script file in it, and two mods can't patch one by the field. The format names nothing of Godot's. Built from Godot's controls, the item list took about half the code, but text wrapped at other words and the pixels didn't match.
- **Five layout rules:** a place (a fraction of the parent, a pivot and an offset), a size by axis (a number, a share, the content's or what's left, with a largest), a row or column with margins, a bound list that scrolls, and a clip, whose edge may be soft.
- **Elements are keyed by name,** each with its `parent` and `order`, in one flat map rather than nested, so that two mods can patch one menu. How things look, and the styles that the player picks among, are records of their own ([menus](systems/menus.md#styles)).
- **The core keeps the rules.** It publishes what a menu knows and the commands it takes, and a menu shows the one and asks for the other. It never writes state. The core holds which element and row is chosen, never pixels or measured text, so that no font, window size or mod's layout reaches a save or a tape.
- **A menu's resolution is its own:** `lines`, as many whole lines as its style has with the player's filter, or `native`, drawn at the output's pixels in units of its own. A 3D scene in a `lines` menu is drawn at the menu's lines, as the scroll's rollers are now, so that it matches the art around it.
- **Fonts** are a mod's own, bitmap or TTF/OTF. **Boxes** are drawn without textures: feather by side, border, rounded corners. A 9-slice is there for art.
- **Components.** A menu can hold another as an element, with parameters and a slot for what goes inside it.
- **The scroll is a component, not a part built into the engine,** the user's suggestion, and is one now, with the pause menu's frame round it ([menus](systems/menus.md#the-pause-menu)). Any box can mask what's in it, and a mask's edge is a property like any other: fixed, eased over a transition, set by Lua, or following a named part of a 3D scene in the same menu. The scroll is two 3D scenes, and a masked slot for the tabs whose edges follow the rollers. Following is worked out on each drawn frame, after the scenes are posed; Lua runs by the tick, so an edge it sets lags on a faster display. The parts a menu follows are named in the scene's or actor's record.
- **What the scroll asks of the format,** each an option any menu can use, which a second round proved against today's scroll in every way it opens, holds, turns back and closes, at five sizes:
  - **A track** joins animations into one movement with named stops, and a transition says which stop to head for. An element can have a furthest stop of its own, as the World end's roller does in a battle. The way back has animations of its own, matched to the way out by position, as the original's closings aren't its openings backwards (up to about 10 pixels off). Tracks are the core's, in whole ticks, so that the core no longer asks the view for the animation's frame.
  - **A transition's input length,** apart from its animation's.
  - **A camera that follows a part** once it's far enough from the middle, with how far its picture moves. A fixed one, or an orthographic one, draws the rollers wrong. **Which parts a 3D scene shows,** as each roller is drawn from a copy of the scroll.
  - **Parameters for a component,** and **a group that fades as one picture,** without which one roller shows faintly through the other as the Party tab's scroll fades.
  - It differs from today's in two ways, both accepted: no sliver of the world shows between a roller and the paper, and closing from the Party tab in the last two ticks of the scroll's running on takes 1 or 2 ticks less.
- **Lua for menus has a sandbox of its own,** which reads the game and asks only for the menu's commands. Its state goes when the menu closes.
- **A mod whose menu has a problem is refused as the game starts,** as any mod with a problem is, naming the element, and the editor shows the base game's in its place ([menus](systems/menus.md#what-validation-refuses)). There's always a way out: a press is the game's, whatever a menu shows. The import page and error messages can't be replaced.

| Slice | | Size |
| --- | --- | --- |
| **G7** | The World tab, the journal and books. The pause menu's frame shows each tab's old view until it's a menu, which then goes in its place. Once every view is a menu, the game's three styles stop counting as there by themselves (`MenuStyles.For`) | M |
| **G8** | The battle HUD, over [what the battle screen says](systems/ui.md#what-it-says-and-where-it-goes), which knows no place of it. A mod's can go [alongside](systems/menus.md#more-than-one-hud) it once its kind is in `MenuModels.Huds` | L |
| **G10** | Editing a menu by sight, which is [done](systems/editor.md#editing-a-menu-by-sight), the guide, and a replaced menu in the sample mod | L |

### Total conversions

A mod made with no dependencies would be a base of its own beside the import: `merlonia.base` with the ID `merlonia`, as `aidyn.base` has `aidyn`. A game plays over one base, and a mod's dependencies say which.

- Today `aidyn.base` is always loaded first and beneath every mod, whatever its manifest says, and the editor has every new mod depend on `aidyn`.
- `RecordId.BaseNamespace` means two things that have to be told apart: which plugin is the base, and which numbered records the engine asks for itself (`RecordId.Hex`, `Decimal`).
- It needs the rest of a mod's own assets first, as a base brings its own fonts, menus and maps.

### A mod's own assets

- **Collision:** an [opening](systems/plugins.md#openings) cuts a way through a base chunk's wall, but a thick wall's cut sides are hollow. A base chunk's surfaces and trigger triangles can't be changed without a collision file of the mod's own. A placed model can be [solid](systems/plugins.md#solid-models), but its footsteps sound like the default surface, and its shape doesn't move with an animation.
- Fills can't be brought in. A font from a TTF or an OTF is [drawn a character at a time](formats/text.md#a-font-from-a-ttf-or-an-otf): no kerning, and no Arabic, Hebrew or Indic.
- A replaced texture keeps the old one's blending, so holes in place of a solid one aren't cut out ([plugins](systems/plugins.md#a-mods-assets)).
- Bringing in an animation drops its movement to the side and its turn, so neither carries a body in a shot ([cinematics](systems/cinematics.md#to-the-side-and-turning)). A mod's own model on an armature is carried by no animation but its walk and run.
- Animations, animated actors, people in place of the game's, fingers and faces have been tried only with files made by script, not with an artist's.
- **Music as notes:** what isn't written to or read from a tracker's module is in [audio](systems/audio.md#music-from-a-tracker).

### The editor

**The session and the workspace** ([editor](systems/editor.md#the-session))

- A change on disk to a mod that this one depends on shows only once this one is opened again, and a mod installed while another is open can't be made a dependency until then. With no mod open, a change on disk shows only once the plugins folder is picked again.
- A flag that the editor's game lost with its record doesn't come back when that's undone.
- Reading files changed outside is a step, so it clears what could be redone.
- Edits made in the second or two while a mod is closing are lost.
- The game loads a Lua file that isn't UTF-8 with its accents gone and says nothing. The editor won't edit one.
- A preview that plays over the editor's game (an item, a shop, a character, the Party tab) is made again at every edit, which closes a shop's window open in it.
- A tab's map stays loaded until the tab closes, and browsing chunk by chunk adds to it.
- The Changes panel doesn't show changes to the mod's name, version and dependencies.
- A record tells of its first unreadable field alone, in the editor and by command, so fixing one can bring up the next.

**Writing a mod's files** ([mod writer](systems/mod-writer.md#whats-left-out))

- A record can't be moved to another file.
- A save made before a rename doesn't find the record by its new name.
- Moving an element within another plugin's plain list writes the whole list, so other mods' edits to it can be lost.

**The form and the pages** ([editor](systems/editor.md#the-form))

- A body made by picking a model starts with no radius or height, so a copy is the way to a working character.
- Alaron is said to train, as the import names him in the op of trainers no npc is found for.
- The form offers what the check always refuses: a formula for a Logic flag's check, a weapon on an amulet, `lockLevels` where nothing checks the lock, and a condition's *Between* on a script's node.
- A map set's spawn is found by a number alone, so two mods that add one can pick the same. Giving one another number doesn't change the teleporters that lead to it.
- Text that was typed and refused in a plain list's element isn't restored when a change to the list is undone.

**Conversations** ([editor](systems/editor.md#conversations))

- Several lines can't be chosen at once, to copy or move them to another branch or script.
- A talk made from nothing has no one to say its lines until a map object has it for its script or its writer picks who speaks, and an answer may be given to Alaron.
- A book, a sign and the help are shown in a conversation's box.
- A line put before the first of another plugin's script rewrites its node 0 in the patch, over another mod's change to it.

**A cut-scene's stage** ([editor](systems/editor.md#a-cut-scene-on-its-stage))

- People can't be put in by dragging them onto the stage.

**Placing on the map** ([editor](systems/editor.md#placing-on-the-map))

- Trigger triangles stay where they are when what they set off is moved, as they're the chunk's collision.
- Camera objects aren't in the Add menu, and nothing shows what's been cut and not yet pasted.
- A copied npc has the first one's conversation, so they share what it remembers. A copied reference point has the same mark.
- A tripwire takes along only a scene within half a unit of it, which leaves 30 of the base game's behind when they're moved.

**The Lua page** ([editor](systems/editor.md#lua))

- A handler that nothing calls can't be tried, and who struck can't be picked for a trial.

**Play here** ([editor](systems/editor.md#trying-it-in-the-game))

- The game's window opens in the middle of the screen each time, not where the last one was.
- A message of the game's doesn't open a Lua file at its line.

**Pictures** ([editor](systems/editor.md#pictures))

- Scenery is told only by where it stands, as nothing in the data says "bush".
- Not tried: a picture dragged to a form's field, and a picker in a torn-off window.
- Pictures are drawn while the main window's keys and mouse are still, whatever's done in a torn-off one.
- A model that fails to draw in an unforeseen way is tried again without end.

**The quest atlas** ([editor](systems/editor.md))

- It lacks the flags of the world map's pieces, the minimaps and the camping record, and an edge from a trigger to the script or cinematic it's about. A disabled trigger isn't shown at all.

**The command line for mods** ([editor](systems/editor.md#the-command-line-for-mods))

- `check` says nothing of a thing placed in the air or out of reach. `ground` and `walk` do, if asked.
- `place` and `put` with no height take the highest floor there is and don't say there were others.

### Cut-scenes, conversations and bodies

- `actor.animate` and a shot's cues can't start or stop partway through an animation, as a [pose](systems/wanderers.md#a-pose) can.
- Talkers in trek can't be told to look at something ([looking](systems/scripts.md#looking-at-something)).
- A script's `actor.hold` is the right hand's alone, and no shield arm is found on the game's models ([hands](formats/actors.md#hands)).
- Someone fading shows over water or glass in front of them ([rendering](systems/rendering.md#draw-distance)).

### Cinematics and composed shots

The [timeline](systems/editor.md#a-cinematics-timeline) and the [shots](systems/cinematics.md#what-it-hasnt-got):

- The Problems panel says nothing of a caption that never shows.
- A mod's own animation put on a shot in its fields may not show until the mod is opened again.
- A first shot holds the picture for up to a fifth of a second as it's made.
- What the camera is aimed at has no handle from outside.
- Several of the cast can be sent and moved together, but not edited together on their rows. Eight moved together late in a shot take 18 ms a move of the mouse.
- Looks are in the fields alone, not on the timeline, and so is the size of what's held.
- A camera's move from Blender can't have keys beside it.
- A shot written out for Blender has no shape keys in it.
- The last shot can't dissolve into the world ([dissolves](systems/cinematics.md#dissolves)).
- Wind moves only what falls and the clouds. A sail or a tree that bends in it needs new drawing.
- Rain is faint in a still picture even at its hardest.
- Snow, wind and fire are silent, as the game has no sound for them.
- Music always comes round again.
- A sound dropped on a timeline goes in the mod and not on the lane.

### Lua

The reasons and the likely fixes are in [lua](systems/lua.md#whats-left).

- The VM's `..` has no length cap, so a doubling loop reaches 2 GB before it fails. The fix is in Lua-CSharp's `CONCAT`; raising it upstream is the user's call.
- There's no `require` across a plugin's files, and `print` goes to no console in the game.
- The ops that take over (`cinematic.play`, `script.start` and the rest) aren't in the API.
- A spell's `lua` effect loads and does nothing.
- An op's `reads` can't say "whoever the event's about", so a handler that reads the dead one's sheet has to list every entity that may be.

### The data format

- A map set's minimap sections are found by position, which a save's seen pieces go by, so a mod can't add one to a base map set without a step in the save format.
- A terrain surface has no record, so a footsteps record's `surfaces` is a list by surface number.
- Values that every base record shares and that aren't none, zero or false are written on each, such as an entity body's `setOffTurn` ([plugins](systems/plugins.md#how-records-are-written)). They're candidates for a rules record.
- An entity's `defeated` flag can't be a trigger yet: 1.0 sets it on a win if the boss was among the first four listed, fallen or not, and `check.enemy` counts only those standing.
- A map object copied with `with` loses the name it was read with. Nothing copies one today.
- A mod's own skills and stats are left out of a 1.0 Controller Pak save. One whose name is cut short in a list can't be read whole anywhere, as its details have no title ([characters](systems/characters.md#a-mods-own-stats-and-skills)).

### The menus' layout

Work that's in the views and could be the core's, where a test can reach it ([ui](systems/ui.md)):

- `UiPainter` works out a popup's layout and its mouse hit-testing from the measured text.
- The aim marker's view sweeps the world for its floor on every drawn frame. The battle's frame could carry it, as it does the ring's ground.

### Releases

What isn't built, such as macOS, signing and arm64, is in [releases](systems/releases.md#not-done-yet), each for when it's asked for.

- No package has been made with HBHT's own Godot template since the template took back `CodeEdit`, `CodeHighlighter` and `ColorPicker` (Dec 19, 2026), nor a Linux one. The next one builds the template afresh.
- Whether Linux's precompiled (ReadyToRun) build runs hasn't been checked.
- A package's startup line says `HBHT.Plugins` isn't optimized. Why hasn't been looked at.
- That the schema's descriptions, from `HBHT.Plugins.xml`, are there in a package hasn't been checked.

## Task numbers

Code comments, docs and commits cite these. All are done, but for what's listed above and the symbol map, which every research run adds to.

### Phase 0: Foundations

- **0.1** the [reference rig](reference-rig.md) · **0.2** ROM identification and **0.3** the Borg archive reader ([rom](formats/rom.md)) · **0.4** the [DB table](formats/db.md) readers · **0.5** the [ADRs](adr/README.md) · **0.6** the asset inspector, which became the [editor](systems/editor.md)
- In the [reference rig](reference-rig.md): **0.7** the code index · **0.8** the symbol map · **0.9** the source files and the two builds · **0.10** RAM maps · **0.11** gdb on a checkpoint · **0.12** traces · **0.14** Ghidra

### Phase 1: Format decoding

- **1A** static graphics: [textures](formats/textures.md), [geometry](formats/geometry.md), [scenes](formats/scenes.md)
- **1B** [animation](formats/animation.md), [actors](formats/actors.md) and [particles](formats/particles.md)
- **1C** [maps](formats/maps.md) · **1D** [audio](formats/audio.md) · **1F** [text](formats/text.md) and UI assets · **1G** the original's [saves](systems/saves.md#the-originals-save)
- **1E** the quest atlas: [scripts](formats/dialogue.md), [flags and the journal](formats/quests.md)
- **1H** the content hardcoded in the original's code ([code-tables](formats/code-tables.md), [hardcoded-content](hardcoded-content.md))

### Phase 2: Rules core

- **2.1** [flags](systems/flags.md) · **2.2** [characters](systems/characters.md) · **2.3** [items](systems/items.md) · **2.4** the [Borg13 VM](systems/scripts.md) · **2.5** [combat](systems/combat.md) rules and [magic](systems/magic.md)
- **2.6** the enemies' [AI](systems/combat-ai.md) · **2.7** time and [camping](systems/camping.md) · **2.8** [saves](systems/saves.md) · **2.10** [events and triggers](systems/events.md)
- **2.9** differential tests: 1.0's own functions run on its RAM, against the port's. The findings are in the combat docs, and the tests and their tools are gone

### Phase 3: Godot runtime

Playable slices ([runtime](systems/runtime.md)): **M1** walk Gwernia · **M2** talk and trade · **M3** fight · **M4** the prologue · **M5** the whole game

### Phase 4: Content parity

The user's playthrough and the [playthrough bot](systems/playthrough.md)'s [flag coverage](systems/flag-coverage.md).

### Phase 5: Mod system and tools

The [plugin format](systems/plugins.md), the [mod writer](systems/mod-writer.md), [Lua](systems/lua.md), the [modding guide](modding.md) and the [editor](systems/editor.md), with these slices:

- **The editor:** **E1** [the session](systems/editor.md#the-session) · **E2** [the workspace](systems/editor.md#the-workspace) · **E3** [forms](systems/editor.md#the-form) · **E3b** [pages](systems/editor.md#pages-of-their-own) · **E4** [`hbht-cli mod`](modding-by-command.md) · **E5** [placing on the map](systems/editor.md#placing-on-the-map) · **E6** [conversations](systems/editor.md#conversations) · **E7** [the Lua page](systems/editor.md#lua) · **E8** [pictures](systems/editor.md#pictures) · **E9** [Play here](systems/editor.md#trying-it-in-the-game), and the sample mod made by hand
- **What mods need:** **T1** [shared scripts](systems/scripts.md#calling-a-script) and [places in the party](systems/scripts.md#places-in-the-party) · **T2** [asking someone to leave](modding.md#a-companion) · **T3** [held poses](systems/wanderers.md#a-pose) · **T4** [errands](systems/wanderers.md#errands) · **T5** [tracks](systems/scripts.md#tracks) · **T6** [a cut-scene on its stage](systems/editor.md#a-cut-scene-on-its-stage) · **T7** [animations](formats/animation.md#a-mods-animations) · **T8** [animated actors](formats/animation.md#a-mods-actors) · **T9** [hands](formats/actors.md#hands)
- **From the user's try-out:** **U1** [several scripts from one call](systems/scripts.md#calling-a-script) · **U2** [marks and new scenes on the stage](systems/editor.md#a-scene-with-no-place-yet) · **U3** [fades](systems/scripts.md#fading-someone), held sizes and solid bodies · **U4** [the conversation camera's jump](systems/cameras.md#the-enhanced-conversation-camera-camera-enhanced) and [light on everyone](systems/rendering.md#point-lights) · **U5** [the script page](systems/editor.md#what-a-script-is)
- **[Composed shots](systems/cinematics.md#composed-shots):** **C0** [the timeline](systems/editor.md#a-cinematics-timeline) · **C1** the shots, played · **C2** [the camera](systems/editor.md#a-composed-shots-camera) · **C2b** [the cast](systems/editor.md#a-composed-shots-cast) · **C2c** [animations that carry](systems/cinematics.md#carried-by-an-animation) · **C3** [a camera from Blender](systems/cinematics.md#a-move-from-blender) · **C4** [dissolves](systems/cinematics.md#dissolves) and [shake](systems/cinematics.md#a-camera-that-shakes) · **C5** [weather](systems/cinematics.md#weather-wind-and-lightning) and [effects](systems/cinematics.md#effects) · **C5b** [sound effects](systems/cinematics.md#sounds) · **C6** [a mod's own sounds and music](systems/audio.md#a-mods-own-sounds)
- **Bodies:** **B1** [places in an animation](systems/editor.md#a-place-in-an-animation) · **B2** [looking](systems/scripts.md#looking-at-something) · **B3** [a new model for one of the game's people](formats/actors.md#one-in-place-of-another) · **B4** [grips](formats/actors.md#grips) · **B5** [eyes and faces](formats/actors.md#expressions)
- **Music as notes:** **N1** [to a tracker and back](systems/audio.md#music-from-a-tracker)
- **Moddable menus:** **G0** the prototype · **G1** drawing: [one painter](systems/ui.md#the-screen), [boxes](systems/ui.md#boxes), [a mod's fonts](formats/text.md#a-mods-own-font) and [native resolution](systems/ui.md#a-native-screen) · **G2** [the rules out of the menus](systems/ui.md#what-a-menu-may-ask) and [the pointer on the tape](systems/recordings.md#where-a-replay-can-part) · **G3** [the format](systems/menus.md), [the conversation box](systems/menus.md#the-conversation-box) on it, [its preview in the editor](systems/editor.md#a-menus-page) and [the player's menu styles](systems/menus.md#styles) · **G4** [the trek HUD](systems/menus.md#the-trek-hud) and [the popups](systems/menus.md#the-popup) on it, [buttons in a text](systems/menus.md#buttons-in-a-text) and [a HUD in the guide](modding.md#a-hud-of-your-own) · **G5** [the Theatre](systems/menus.md#the-theatre), [the System tab](systems/menus.md#the-system-tab), and [the title and the short pause](systems/menus.md#the-title-and-the-short-pause) · **G6** [the Party tab, loot, shops, training, what a battle came to, and what's over them](systems/menus.md#the-party-tabs-menus), with [a Party tab of a mod's own](modding.md#the-party-tab-and-shops) in the guide · **G7** [the scroll and the pause menu's frame](systems/menus.md#the-pause-menu), [parts](systems/menus.md#parts) and [a 3D scene in a menu](modding.md#something-in-3d) · **G9** [menus of a mod's own](systems/menus.md#a-menu-of-a-mods-own), [a menu's Lua](systems/menus.md#a-menus-lua), [HUDs alongside the game's](systems/menus.md#more-than-one-hud) and [a player's switches](systems/menus.md#a-players-switches), with [three in the guide](modding.md#a-menu-of-your-own)

### Phase 6: Enhancements

Each is a setting on the options menu, with its design in its system's doc ([ADR 0018](adr/0018-the-port-fixes-bugs-and-sets-enhancements.md)). The last one built is the enhanced battle AI ([minds](systems/combat-minds.md), [paths](systems/combat-paths.md)).

## Risks

- **Scope fatigue over several years.** The work goes in slices, so that something is always playable, and the editor is useful by itself.
- **Legal.** No ROM-derived assets or data are ever distributed: plugins ship only as deltas and original assets. The port never copied the decomp's code.
