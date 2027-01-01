# The importer and the base plugin (M1)

`hbht-cli import <rom>` turns a ROM into `aidyn.base`, the plugin the runtime loads (ADR 0001). It goes to `plugins/aidyn.base` in the data folder ([runtime](runtime.md#the-data-folder)): from the CLI, `HBHT_DATA` if set, else `%LOCALAPPDATA%\HBHT`. `--out` puts it elsewhere. It takes NA 1.0 and 1.1, and an edited ROM of either, a ROM hack ([below](#edited-roms)), and refuses the debug ROM (ADR 0007). The editor's import page runs the same importer ([editor](editor.md#the-import-page)).

## The player's choices

`BaseImporter.Import` takes an `ImportOptions` (in `HBHT.Plugins`), `ImportOptions.Default` if none, and the manifest records it (`import.options`), so the editor and a re-import can tell what was chosen.

The first two correct the ROM's own data where it gets in the way of play: the user's choice and a departure from the original (ADR 0018), and the player's at import, on by default. `MapCorrections` makes the map corrections on the parsed Borg9 before its chunks and its collision are written, so a model and its collision triangles move together. Each names its map set, chunk and object, and the importer refuses a ROM where they aren't what it corrects (the three ROMs agree). They're layer 1 ([ADR 0008](../adr/0008-content-logic-layers.md)): a mod puts one back by patching the map object's position and replacing its chunk's collision asset.

- **`FixMushroom`** (default on): `MapCorrections` moves the Roog Cave's mushroom out of the passage's neck ([movement](movement.md#the-roog-caves-mushroom)). `hbht-cli import <rom> --keep-mushroom` turns it off; the editor's import page offers **Fix the mushroom (recommended)** or **Don't fix the mushroom**.
- **`WeldSeams`** (default on): `SeamWelds` closes the cracks between meshes that miss by a hair, and `SceneGltf` writes the welded vertices where it puts them ([rendering](rendering.md#seams-between-meshes)). Off, the scenes' vertices are where the ROM has them. `hbht-cli import <rom> --keep-seams` turns it off; the editor's import page offers it as **Join the seams in the scenery (recommended)** or **Leave the seams**.
- **`BugfixMod`** (default on): `BugfixMod` writes the [bugfix mod](bugfix-mod.md) beside the base plugin, in a folder called `fixes`. Off, one that an earlier import wrote is taken away. `hbht-cli import <rom> --no-fixes` turns it off; the editor's import page offers **Fix the game's bugs (recommended)** or **Leave the bugs in**.

Welding is an import option, not a patch to records, because it changes the scenes' glTF assets, which are made from the player's own ROM: a mod couldn't ship it without carrying the ROM's geometry. The rule for the base plugin is that records and what plays are fixed in the import only where the game would otherwise break; a change to how imported assets are drawn, made the same way from every ROM and changing nothing of the rules, can be an option like this one.

A choice changes the records but not the importer version: `BasePlugin.Diagnose` goes by the version alone, so a base imported with other choices still loads, and importing again is the player's to ask for.

## The flow

`BaseImporter.Import` stages the plugin in a sibling folder (`<dir>.importing`) and moves it into place when it's done. An `ImportContext` holds what the families share: the ROM, its Borg archive and DB, each code-segment table read once on first use, and the writers for records and assets. An importer per family builds its records (`BaseImporter.Import` lists them); each system doc's "The records" says what its family writes.

**The order matters** through what the context hands on:

- `ScriptImporter` runs before `MapImporter`, which needs the scripts (`ctx.Scripts`) for the chunks' script objects.
- `MapImporter` runs before `TriggerImporter`, which builds the base game's triggers over the chunk records (`ctx.ChunkRecords`) and throws without them.
- `FlagImporter` builds the flags first, and other importers add flag labels and records as they go, so its flags are written last (`FlagImporter.WriteFlags`).
- `WorldImporter`'s `BuildCells` gives `MapImporter` each cell's chunk but its objects (scenes, collision, terrain, music, region, swap, fill, extended, shows). The chunk scenes' seam welds and the Overworld's cut are worked out once, in the context (`ctx.ChunkWelds`, `ctx.OverworldCuts`), since the map sets need the cut before `GraphicsImporter` exports the scenes it left ([below](#chunk-scenery)).

As the import ends, `BaseImporter` reads the whole plugin back and validates it (`PluginSet.Validate`), and refuses the import if a record doesn't read, before it replaces the last one: so the runtime's checked load can leave the base plugin's lazily indexed records unread ([plugins](plugins.md)).

## Edited ROMs

An edited ROM imports as its version does, from where `RomImage.Layout` puts things ([rom](../formats/rom.md#edited-roms)), so whatever it changes in the tables the importer reads comes through: Action Edition's import differs from 1.0's only in its entities, items, loot, recipes, shops, skills, stats and weapon skills, and in the labels that carry a renamed entity's or item's name. Before it imports, the CLI and the import page say what the ROM changes (`RomEdits.Describe`), and warn that a change to the game's code won't carry over. The manifest records the parts that differ (`import.edits`), and the editor's status line names the base plugin's ROM as the version's, edited, so a bug report from an edited game says so.

The importer's checks that 1.0's data is as the importer knows it hold for the versions. Three are checks of a name the code doesn't read, which an edited ROM may change, and pass over it, the code's position or ID going on as the version's:

- **A weapon's name at a position** the code switches on (Spikes, the weapons that fly, `CombatImporter.Items`): Action Edition renames the Bow of Accuracy the Poisoned Bow.
- **A twin's names** (`CharacterImporter.BuildEntities`, [characters](characters.md#the-records)): Aidyn Plus spells the entity Pochangarat, its dialogue entity Pochanargat. The entity keeps its own.
- **A spell's fact's name** (`MagicImporter.WithEffects`): Aidyn Plus calls Lightning Rainstorm.

An edited ROM's DB is made playable before it's imported (`EditedDb.Normalize`), so the base plugin reads back (`PluginSet.Validate`) and plays as the console does, as far as the port can:

- **The items' IDs** are the item list's (`PositionLists.TakeItemIds`). The game finds an item by its ID in the code's item list (`itemID_array`, `ItemDb.IndexOfId` `0x8006CCF4`, `ids.cpp`), makes it with that ID (`Item.InitGeneric` `0x80072B9C`), and never reads the ID that the DB record holds and `ItemDb.LoadRecord` (`0x8006D1BC`) copies. In the versions they're the same; Aidyn Plus changes its two Dispel scrolls' to `0x0046` and `0x0045` and not the list, which still names `0x1146` and `0x1145`, so its chests and shops still give the scrolls.
- **A bonus to a stat past Stamina** is dropped. 1.0 adds an item's bonus at the stats' block + `0x15` + the stat, unchecked (`Stats.AddModdedOnly` `0x8007B498`, from `Entity.ApplyItem` `0x8006F2A8`), in a block of `0x1C` bytes: seven stats' trained, current, base and modified values. Stat 6 is the Level, whose bonus no version has and the port doesn't take; past it is the heap's. Aidyn Plus's Life Stave raises stat 17, which on the console adds `0x100` to the size of the heap block after its wearer's stats (and takes it off again when unequipped): nothing the port could play, and likely a crash.
- **A spell without charges** is dropped, as it's never cast: the combat menu lists an item's spell only with charges left (`CombatMenu.HasCharges` `0x800885E0`). Aidyn Plus's Cursed Sickle and Cane of Flight have one, which the plugin format refuses ([items](items.md#the-records)).

## The base plugin

- **`plugin.json`** records the importer version (`BasePlugin.ImporterVersion`), the ROM's SHA-1 and version, the player's choices (`options`), and for an edited ROM the parts it changes (`edits`, [above](#edited-roms)). `BasePlugin.Diagnose`, which the runtime, the CLI and the editor all go by, refuses a base another importer version wrote, so the player imports again.
- **`records/`** holds a JSON file per family, and a file each for chunks, scripts, entities, actors, sequences and emitters, which the plugin set reads only once each is asked for ([plugins](plugins.md#lazy-loading)). Record IDs follow ADR 0004 ([maps](../formats/maps.md#chunks-in-the-base-plugin) for chunks and map objects).
- **`assets/aidyn/<type>/<key>`** holds the scenes as glbs (the same glTF as `hbht-cli scenes`, with locator nodes for what the game attaches at run time), the collision, the fills, textures and UI images as PNGs, and the audio ([audio](../formats/audio.md#in-the-base-plugin)). Scenes carry their own textures; the texture records are for what the engine draws with a texture alone, such as bodies' shadows and particles. A mod replaces an asset by putting a file at the same path in its own `assets/`. The core reads some itself, headlessly, through `HBHT.Plugins.Assets`.

## Chunk scenery

The importer changes how two things in the chunks' scenes are drawn, not what they are: the hairline seams between meshes, and the Overworld's far copies, which the original drew because it loads only the 3 × 3. The runtime then draws chunks and nothing stands in for one ([rendering](rendering.md#further-than-the-original)). Collision isn't touched.

### Welding the seams

`SeamWelds`, under `ImportOptions.WeldSeams` ([above](#the-players-choices); why the original shows the sky in dashes is [rendering's](rendering.md#seams-between-meshes)), finds the open edges (those only one triangle borders) of each scene's drawn triangles, at rest and without billboards.

- **A seam** is two open edges whose ends are each near the other's, whose triangles turn away from each other by more than 60° (`Fold`, so a decal over its ground isn't one), with the gap at most a quarter of either edge (`EdgeShare`).
- **Between chunks**, neighbours' scenes are welded scenery to scenery and water to water, within 16 of both cells (`Border`) and up to 0.25 apart (`ChunkGap`; past that the matches are mostly water against ground). **Within a scene**, up to 0.01 (`ModelGap`), on one node where the scene animates and across nodes where it doesn't. The islands' scenes, drawn whole ([below](#the-overworlds-far-copies)), weld wherever they meet, scenery or water, however far apart their chunks are (`Piece.Whole`).
- **Ground just under a shore rises onto it** (`SeamWelds.Shores`). A shore is an edge where see-through water meets opaque, drawn on both sides, so it isn't open and nothing pairs with it. Namer's Isle's seabed (`0xEC5`, `0x3611`) ends a hair under the shallows' outer edge with nothing under the open sea beyond, so the sky showed through under it. Each point of a seabed's open edge under a shore, within the welding gap, goes onto the shore's line; only the islands have one.
- Each group goes to its middle, snapped to 1/256, unless a point would move past its limit or two share an edge. A T-junction's point is moved onto the other mesh's edge. The Battlefields' 8 scenes that more than one chunk draws are left alone. `SceneGltf.Export` writes each welded vertex through its node's inverse matrix.
- **Not covered:** placed scene objects aren't welded to the scenery they stand on, since their scenes are shared between placements; a mod's scene isn't welded to the base plugin's neighbours (the welder is a library step over parsed scenes, so the editor can offer it for a mod's once the mod tools exist); and a T-junction is closed by moving its vertex, not splitting the edge, so a pixel can still show now and then.

### The Overworld's far copies

The original's Overworld chunks carry what's to be seen past the 3 × 3: a copy of a chunk two to four away, nearly vertex for vertex, a rough sheet of the land round them, and sheets of sea over cells with no chunk, out to 330 past their cells. A few copy a neighbour, and those neighbours are the ones the Borg9's byte 0x1A leaves unloaded ([maps](../formats/maps.md)). The port loads the chunks themselves, so the importer takes the copies out (`ChunkCuts`, `ctx.OverworldCuts`), the user's choice:

- **The cut.** A chunk's scenes keep their own cell, 16 past it (the seams' overlap), and what reaches across onto a neighbour with a chunk (cliffs, docks, beaches), but for whole triangles that copy the neighbour's own. The rest is cut at the cells' edges and each piece weighed against what its cell draws already, nearest chunks first: a piece mostly under or over what's drawn there is dropped, and otherwise moved into the cell's **fill** (`ChunkEntry.Fill`, `aidyn:fill/n`, `SceneGltf.ExportFill`), drawn with the cell's chunk.
- **Chunks for fills.** A cell with a fill and no chunk gets one, on map 0x3559 with no objects (as the original's own chunks of sea have), taking the terrain and the Extended of the chunk nearest it that gave to it. Almost all are sea.
- **Shows.** A chunk that lost anything over a cell **shows** the chunks that draw it there now (`ChunkEntry.Shows`), which the runtime's ring loads as scenery.
- **The islands are left whole** (`ChunkCuts.For`): Namer's Isle and Chaos Isle aren't cut and nothing is made from their art. From an island nothing else is loaded or shown, and from the mainland no island is, so there's nothing for their art to double; cut, their shallows had shown bare seabed. Terminor's G19 and H19 so keep 1.0's gaps where Chaos Isle's chunks drew sea over them.
- **Open sea as squares**, the user's design. The fills' sea was made for a glimpse: scraps at heights from −32 to −31.5, the one texture laid at four scales, some mirrored. So the cut runs twice. The first finds cells with no art of their own whose fill is flat scrolling water (`SeaHeight`); each becomes a square at its fill's height, and each run of touching squares is levelled to their mean (Gwernia's bay sits at −29.4, the rest about −32), since every step between squares opens a crack with the sky behind it at the low angle the sea is seen from. The second counts the squares as drawn, so other chunks' copies over them go, and cuts scrolling flat water at a square's height off at its edge. A square takes the opaque draw that covers the most of its cells, its texture laid square to the world and unmirrored, on a grid every 10 (`SquareSpacing`, since the fog is worked out per vertex). Cells of shallows keep their fills.
- **A square's edge takes the shape of the water beside it** (`SeaRims`): every point of the neighbour's water or fill on the shared edge goes into the square's edge at the neighbour's height, easing back to the square's own over 20 units inside, read at the point in the world so two squares agree. Three corners where the original's own pieces meet each other (L20|L21, S20|S21, T20|T21) stay as 1.0 has them.
- **Half-alpha sea off the open sea.** The shallows' water, each coastal chunk's second scene at half alpha, reaches some 60 into the next cell, and over opaque sea at its height the two flickered. So a fill's half-alpha sea is cut off, every 10, wherever opaque sea lies at its height, and opaque sea isn't taken for a copy of half-alpha sea.

## Conventions

- **Reading the ROM.** A reader of the ROM's bytes uses `Be` (big-endian fields, tables as arrays, lists up to a terminator, a Borg's bounds-checked slice) and `RomImage.Table` for a code-segment or DB table's range in the version's layout ([rom](../formats/rom.md#where-each-version-has-its-tables)).
- **`Rom` types and records.** A type in `HBHT.Rom` that is the ROM's form of something a plugin record also models takes a `Rom` prefix (`RomEntityRecord`, `RomCinematic` and so on), so no name in the two assemblies means two types and the importers need no `using` aliases. An enum both sides need is defined once, in `HBHT.Plugins` (the Borg9 reader parses straight into `CollisionFlags` and `CollisionRole`). Where the ROM's enum has members the record's leaves out, the importer casts one into the other, and `ParallelEnumTests` checks that the names and values still match.
- **Facts** are what the original's code holds as a switch or literal rather than a table. The importer carries them, checked against 1.0's machine code, and refuses a ROM where one doesn't fit (a sky image that isn't a UI image, a position list that doesn't match its DB). [hardcoded content](../hardcoded-content.md) maps each.
- **Corrections** to the ROM's data are the user's choice, one at a time, each an import option on by default, and keyed on the exact record, which the importer checks first (ADR 0018): `MapCorrections` for the maps, of which the Roog Cave's mushroom is the one ([movement](movement.md#the-roog-caves-mushroom)).
- **Bump `BasePlugin.ImporterVersion`** whenever what the importer writes changes, and say what changed in the commit; a stale base is then refused rather than read wrongly. Branches made in parallel each bump it, so renumber on merge.
- **Deterministic.** Two imports are byte-identical, which a test checks. JSON is indented, with vectors and colours on one line, so two imports diff cleanly.

The format the importer writes in, and how plugins load and merge, is in [plugins](plugins.md).
