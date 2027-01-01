# Architecture decision records

A record here is a decision that binds work across systems: something a session working on one part would otherwise get wrong, or decide again differently. Each states its context, the decision and what follows from it.

- **Is it an ADR?** Only if it constrains code outside the system it came from, or settles how the project works. One system's design, such as a record's shape, a class's structure, a setting or a page's layout, goes in that system's doc under [systems](../systems/) or [formats](../formats/), with its reasons. A slice that moves content out of the code follows [0051](0051-how-content-comes-out-of-the-code.md) and writes no ADR.
- **Records are kept true.** When a decision changes, edit its record so it says what holds now, and add `Revised` and the date to its status. There's no chain of supersessions to follow: what a record says is in force.
- **A record that no longer earns its place is rescinded.** Its file stays, holding only its title and its status line, and its number isn't reused. Nothing cites it, and the table below says why and which doc has its subject.
- **Code and docs cite an ADR for a rule, and a system doc for how something is built.**

## In force

| # | Decision |
| --- | --- |
| [0001](0001-importer-owns-the-rom.md) | The runtime never reads the ROM. An importer turns it into the base plugin, `aidyn.base`, so the base game is a mod like any other |
| [0002](0002-godot-and-csharp.md) | Godot 4 with C#, as plain .NET projects the Godot project references |
| [0003](0003-headless-rules-core.md) | Game rules live in a headless C# library, `HBHT.Core`: state is plain data, presentation goes out through hosts, and nothing is read but what it's handed |
| [0004](0004-record-ids.md) | Record IDs are `<namespace>:<type>/<key>`. Base keys mirror the original's numbers, a key names one thing, and handles never leave the process |
| [0005](0005-plugin-format.md) | Plugins are JSON with comments, merged field by field, with keyed lists and a conflict report. Assets are open formats, but a sequence's events. The base plugin's chunks and scripts load lazily |
| [0006](0006-tick-model-and-rng.md) | The original's generator is ported exactly, behind named streams. Tests compare formulas, not stream positions |
| [0007](0007-rom-versions.md) | ROMs are identified by hash, every offset is in a per-version table, NA 1.0 comes first, 1.1 and edited ROMs import (an edit marked as one), and unknown ROMs are refused |
| [0008](0008-content-logic-layers.md) | Content logic goes in the first layer that can express it: records, triggers, engine features, then Lua. The base game gets no hook that mods don't |
| [0009](0009-code-organisation.md) | Code is organised by subsystem, not game mode, and classes are named for what they do. The editor is the one tool |
| [0010](0010-editor-reads-plugins.md) | The editor reads only plugins, and draws them with the runtime's code |
| [0012](0012-editor-holds-the-importer.md) | The editor holds the importer and is the game's first run. Code flows one way: core, views, runtime, editor |
| [0013](0013-settings-in-the-options-menu.md) | The port's settings are in the game's own options menu, on pages by kind, and are the player's, not a save's |
| [0014](0014-menus-keep-the-originals-layouts.md) | The menus keep the original's layouts at every screen size. New layouts are for mods, in the one menu format that the game's own menus are in |
| [0015](0015-the-port-no-longer-reads-the-decomp.md) | The port doesn't read the decomp. Its names already cited stay, as credit; new work cites the original's code by address, with names from the project's symbol map or the ROM's own strings |
| [0017](0017-the-core-steps-every-tick.md) | The core steps one tick at a time. Per-frame behaviour is matched to a frame each system names in `Cadence`, and the frame isn't a setting |
| [0018](0018-the-port-fixes-bugs-and-sets-enhancements.md) | A bug of the original's is fixed outright, as the user decides each. An enhancement is a setting. There's no fidelity toggle |
| [0019](0019-how-the-core-tells-the-views.md) | How the core tells the views: host calls and cues for what happens once, events for lifecycle, polling for continuous state, returned endings |
| [0020](0020-one-effect-vocabulary.md) | Spells, potions, enchantments and skill actions list effects in one vocabulary of types the core implements, and every carrier lands them in one place |
| [0022](0022-views-library.md) | The runtime and the editor share a views library, `HBHT.Views`, and neither links the other's files |
| [0023](0023-the-core-is-handed-its-settings-each-tick.md) | The core is handed its settings each tick, as an immutable record. Nothing in the core reads `Settings`, and the command line's are a layer over the player's |
| [0025](0025-chunks-load-off-the-main-thread.md) | Chunks load off the main thread only where it can't change the game. View-building code must be safe off the main thread, and the main thread never waits |
| [0026](0026-controls-are-bound-by-situation.md) | Controls are listed by what the player does in each situation and bound per device in the core. Conflicts are checked within a situation, and the essential controls always keep a binding |
| [0028](0028-the-project-is-hbht.md) | The project is HBHT. "aidyn" stays only for the game's names and the imported data |
| [0029](0029-content-fixes-wait-for-a-bugfix-mod.md) | The base import fixes no content. Content fixes go in a bugfix mod, which the importer writes beside it with a second for restored cut content, and a change to how assets are drawn can be an import option |
| [0037](0037-save-format-2.md) | A change that would break a save bumps the save format and adds a step that brings old saves up silently as they're read |
| [0038](0038-the-renderer-is-the-players-choice.md) | The renderer is the player's choice. The original's look is the same under all three, and every drawing change is checked under each |
| [0046](0046-the-engines-numbers-are-read-not-kept-in-flags.md) | Content reads the engine's numbers through condition ops, in derived flags' formulas too, not from runs of flags |
| [0049](0049-the-player-is-the-partys-leader.md) | The player is the party's leader, whom the new game record names. The code names no entity |
| [0051](0051-how-content-comes-out-of-the-code.md) | How content comes out of the code and how a record is shaped: one type per kind of thing, facts as fields on their record, formulas as fields in a closed vocabulary, and what each slice owes |

## Rescinded

All on Dec 12, 2026, when the folder was cut back to what binds.

| # | Was | Why, and where its subject is now |
| --- | --- | --- |
| [0011](0011-one-follow-camera.md) | One follow camera, with the original's modes | The follow camera's class structure, one subsystem's design. [cameras](../systems/cameras.md#the-follow-camera-cameramode0) |
| [0016](0016-sequences-keep-the-originals-events.md) | Sequences keep the original's event stream | Folded into 0005, which lists a sequence's asset beside the other formats. [audio](../formats/audio.md#in-the-base-plugin) |
| [0021](0021-instant-effects-land-in-one-place.md) | Instant effects land in one place, and potions and areas are data | Folded into 0020; where each effect lands is the magic system's design. [magic](../systems/magic.md#how-effects-land) |
| [0024](0024-the-options-are-pages-by-kind.md) | The options are pages by kind, in Title Case | Folded into 0013; the pages' layout is the options menu's design. [pause menu](../systems/pause-menu.md#options) |
| [0027](0027-conversations-take-the-menus-controls.md) | Cut-scenes and conversations take the menus' controls | Folded into 0026. [pause menu](../systems/pause-menu.md#controls) |
| [0030](0030-the-import-welds-the-seams.md) | The import welds the seams between meshes, as an option on by default | Its rule is folded into 0029; welding is one import option's design. [rendering](../systems/rendering.md#seams-between-meshes) |
| [0031](0031-one-item-type.md) | One item type: weapons and armor are items with a kind | The item record's shape; its principles are 0051's. [items](../systems/items.md#the-records) |
| [0032](0032-one-entity-type.md) | One entity type: a character sheet is optional, and dialogue entities are entities | The entity record's shape; its principles are 0051's. [characters](../systems/characters.md#the-records) |
| [0033](0033-closed-enums-become-records.md) | Closed enums become records: schools, elements, weapon skills and animation requests | Four record types' shapes; the principle is 0051's and the keys are 0004's. [magic](../systems/magic.md#the-records) |
| [0034](0034-scripts-as-typed-ops-with-a-node-speaker.md) | Scripts as typed ops with a node speaker | The script record's shape and its ops. [scripts](../systems/scripts.md#the-format) |
| [0035](0035-chunks-as-records.md) | Chunks as records: one record per cell, keyed by its map set and name | The chunk record's shape; the keys are 0004's. [maps](../formats/maps.md#chunks-in-the-base-plugin) |
| [0036](0036-lazy-loading-by-file-layout.md) | Lazy loading by file layout | Folded into 0005; how the loader reads the base plugin is its own design. [plugins](../systems/plugins.md#lazy-loading) |
| [0039](0039-changing-the-renderer-restarts-the-game.md) | Changing the renderer restarts the game | Folded into 0038; how the restart works is the runtime's design. [rendering](../systems/rendering.md#the-renderers) |
| [0040](0040-the-mouse-comes-first-on-the-keyboard.md) | The mouse comes first on the keyboard, and a click in the menus takes what's under it | The keyboard's defaults are folded into 0026; the rest is the menus' and the runtime's input design. [pause menu](../systems/pause-menu.md#controls) |
| [0041](0041-skill-checks-are-on-the-skill-records.md) | Skill checks are on the skill records | One slice's record shape, an application of 0008 and 0051. [characters](../systems/characters.md#skill-checks) |
| [0042](0042-skill-actions-are-on-the-skill-records.md) | Skill actions are on the skill records | One slice's record shape, an application of 0008 and 0051. [characters](../systems/characters.md#skill-actions) |
| [0043](0043-hitting-is-on-the-combat-record.md) | Hitting is on the combat record | One slice's record shape, an application of 0008 and 0051. [combat actions](../systems/combat-actions.md#an-attack) |
| [0044](0044-the-ai-is-a-record.md) | The AI is a record | One slice's record shape, an application of 0008 and 0051. [combat ai](../systems/combat-ai.md#the-ai-record) |
| [0045](0045-the-wanderers-are-a-record.md) | The wanderers are a record | One slice's record shape, an application of 0008 and 0051. [wanderers](../systems/wanderers.md#wandering-noticing-and-chasing) |
| [0047](0047-a-battles-numbers-are-on-the-records.md) | A battle's numbers are on the records | One slice's record shape, an application of 0008 and 0051. [combat](../systems/combat.md#a-turn) |
| [0048](0048-aspects-and-elements-are-records.md) | Aspects are records, and an element says which spells it meets | One slice's record shape, an application of 0008 and 0051. [magic](../systems/magic.md#the-records) |
| [0050](0050-the-players-size-is-the-bodys-and-the-map-sets.md) | The player's size in trek is his body's, held up by the map set's floor | Folded into 0049, which it corrected the day both were written. [movement](../systems/movement.md) |
