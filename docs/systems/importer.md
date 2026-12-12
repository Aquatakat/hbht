# The importer and the base plugin (M1)

`hbht import <rom>` turns a ROM into `aidyn.base`, the plugin the runtime loads (ADR 0001). It goes to `plugins/aidyn.base` in the data folder ([runtime](runtime.md#the-data-folder)): from the CLI, `HBHT_DATA` if set, else `%LOCALAPPDATA%\HBHT`. `--out` puts it elsewhere. It refuses the debug ROM (ADR 0007). The editor's import page runs the same importer, asking for NA 1.0 alone ([editor](editor.md#the-import-page)).

## The player's choices

`BaseImporter.Import` takes an `ImportOptions` (in `HBHT.Plugins`), `ImportOptions.Default` if none, and the manifest records it (`import.options`), so the editor and a re-import can tell what was chosen.

Each choice corrects the ROM's own data where it gets in the way of play: the user's choice and a departure from the original (ADR 0018), and the player's at import, on by default. `MapCorrections` makes the map corrections on the parsed Borg9 before its chunks and its collision are written, so a model and its collision triangles move together. Each names its map set, chunk and object, and the importer refuses a ROM where they aren't what it corrects (the three ROMs agree). They're layer 1 ([ADR 0008](../adr/0008-content-logic-layers.md)): a mod puts one back by patching the map object's position and replacing its chunk's collision asset.

- **`FixMushroom`** (default on): `MapCorrections` moves the Roog Cave's mushroom out of the passage's neck ([movement](movement.md#the-roog-caves-mushroom)). `hbht import <rom> --keep-mushroom` turns it off; the editor's import page offers **Fix the mushroom (recommended)** or **Don't fix the mushroom**.
- **`WeldSeams`** (default on): `SeamWelds` closes the cracks between meshes that miss by a hair, and `SceneGltf` writes the welded vertices where it puts them ([rendering](rendering.md#seams-between-meshes)). Off, the scenes' vertices are where the ROM has them. `hbht import <rom> --keep-seams` turns it off; the editor's import page offers it as **Join the seams in the scenery (recommended)** or **Leave the seams**.

Welding is an import option, not a patch to records, because it changes the scenes' glTF assets, which are made from the player's own ROM: a mod couldn't ship it without carrying the ROM's geometry. Doing it at import also works the welds out once, so the editor shows what the game shows and nothing changes as the chunk streamer loads neighbours in any order. The rule for the base plugin is that records and what plays are fixed in the import only where the game would otherwise break, and a change to how imported assets are drawn, made the same way from every ROM and changing nothing of the rules, can be an option like this one. A mod that replaces a chunk's scene isn't welded to the base plugin's neighbours; the welder is a library step over parsed scenes, so the editor can offer it for a mod's scenes once the mod tools exist.

A choice changes the records but not the importer version: `BasePlugin.Diagnose` goes by the version alone, so a base imported with other choices still loads, and importing again is the player's to ask for.

## The flow

`BaseImporter.Import` stages the plugin in a sibling folder (`<dir>.importing`) and moves it into place when it's done. An `ImportContext` holds what the families share: the ROM, its Borg archive and DB, each code-segment table read once on first use (`EngineTables`, `BodySoundTables`, `AudioTables` and the rest), and the writers for records and assets. An importer per family then builds its records, in this order:

- `WorldImporter`: map sets with their minimaps, terrains, weather, the World tab's map, camping, the new game, the title, the sky. Its `BuildCells` gives `MapImporter` each cell's chunk but its objects (scenes, collision, terrain, music, region, swap, fill, extended, shows); the Overworld's chunks take what `ChunkCuts` took out of their scenes (their `fill` and `shows`, and a chunk for each fill over a cell with none) and which ones Draw Distance's Extended draws further round (`extended`, `MapSets.Extended`) ([rendering](rendering.md#draw-distance)).
- `KindImporter`: the schools, elements and animation requests ([actors](../formats/actors.md)) and the aspects ([magic](magic.md#the-records)).
- `CombatImporter`: the combat record (`aidyn:combat/0`) and its `text`, and the battles' own rules by encounter flag (`CombatImporter.BattleRules`), which `ScriptImporter` and `MapImporter` write as `battleRules` on what starts each battle ([combat](combat.md#a-battles-own-rules)) ([combat](combat.md), [hardcoded content](../hardcoded-content.md#bespoke-behaviours)).
- `MagicImporter`: spells' and potions' effects and presentation, and the magic record (`aidyn:magic/0`) ([magic](magic.md)). The original's code switches on a spell's kind, so each effect is a fact, and the importer fails on a spell without one, a fact without a spell, or a name or entity place that differs.
- `FlagImporter`: flags, the journal, the state flags.
- `CharacterImporter`: entities, the dialogue entities among them ([characters](characters.md#the-records)), spells, stats, skills, weapon skills, progression.
- `ItemImporter`: items, weapons and armor among them ([items](items.md#the-records)), loot, shops, recipes, inventory.
- `TextImporter`: strings, fonts ([text](../formats/text.md)).
- `ScriptImporter`: Borg13 scripts, a file each ([dialogue](../formats/dialogue.md)).
- `CinematicImporter`: the four cinematics, the credits.
- `TriggerImporter`: the base game's triggers, `aidyn:trigger/<n>` in `triggers.json` ([events](events.md)).
- `MapImporter`: the chunks, a file each, with their map objects, grids and drawn neighbours, and each Borg9's collision ([maps](../formats/maps.md#chunks-in-the-base-plugin)).
- `GraphicsImporter`: actors, scenes and their emitters, textures, UI images, and the fills. The chunk scenes' seam welds and the Overworld's cut are worked out once, in the context (`ctx.ChunkWelds`, `ctx.OverworldCuts`), since the map sets need the cut first; a chunk scene's export draws what the cut left it (`SceneGltf.Export`'s `cut`).
- `AudioImporter`: the sounds record, sequences, samples.

`BodySoundImporter` and `MinimapImporter` build the sounds and the map sets' minimaps the others write. As the import ends, `BaseImporter` reads the whole plugin back and validates it (`PluginSet.Validate`), and refuses the import if a record doesn't read, before it replaces the last one: so the runtime's checked load can leave the base plugin's lazily indexed records unread ([plugins](plugins.md)).

## The base plugin

- **`plugin.json`** records the importer version (`BasePlugin.ImporterVersion`), the ROM's SHA-1 and version, and the player's choices (`options`). `BasePlugin.Diagnose`, which the runtime, the CLI and the editor all go by, refuses a base another importer version wrote, so the player imports again.
- **`records/`** holds a JSON file per family (`entities.json`, `combat.json`, `triggers.json` and so on), each record's system doc describing it. The loader reads every JSON file under `records/`, whatever the layout (ADR 0005), so the split is only for reading and diffing, but for chunks and scripts, a file each (`records/chunks/<set>/<name>.json`, `records/scripts/0xHHHH.json`), which the plugin set reads only once each is asked for ([plugins](plugins.md#lazy-loading)).
- **`assets/aidyn/<type>/<key>`** holds every scene as a glb (`aidyn:scene/0xHHHH`, the same glTF as `hbht scenes`), with locator nodes (`locator <i>`) for what the game attaches at run time; every Borg9's collision (`aidyn:collision/0xHHHH`, in a chunk's own coordinates, named by each chunk copied from it); the fills (`aidyn:fill/<n>`, glbs in their chunk's coordinates); every texture and UI image as a PNG (`aidyn:texture/0xHHHH`, full size only, and `aidyn:image/0xHHHH`, which includes the sky gradients); every Borg12's events (`sequence/0xHHHH.dcm`) and every Borg11 (`sample/0xHHHH.wav`, [audio](../formats/audio.md#in-the-base-plugin)). Scenes carry their own textures; the texture records are for what the engine draws with a texture alone, such as bodies' shadows and particles. A mod replaces an asset by putting a file at the same path in its own `assets/`. The core reads some itself, headlessly, through `HBHT.Plugins.Assets`: collision (`CollisionMesh`), scenes' triangles (`SceneMesh`), actors' timing and root motion (`ActorClips`), and images' sizes (`PluginSet.ImageSize`).
- **Record IDs** follow ADR 0004: `aidyn:<type>/<key>`, the key a DB `ItemID` or Borg index as `0xHHHH` or a decimal index; a chunk's its map set's number and its cell's name, and a map object's its chunk's key then its index ([maps](../formats/maps.md#chunks-in-the-base-plugin)). Map sets are numbered as the original's `EnumMapDatA`; a chunk (`aidyn:chunk/8/C05`) holds its Borg9's map objects of every type but the code objects ([maps](../formats/maps.md#chunks-in-the-base-plugin)).

## Conventions

- **Reading the ROM.** A reader of the ROM's bytes uses `Be` (big-endian fields, tables as arrays, lists up to a terminator, a Borg's bounds-checked slice) and `RomImage.Table` for a code-segment or DB table's range in the version's layout ([rom](../formats/rom.md#where-each-version-has-its-tables)).
- **`Rom` types and records.** A type in `HBHT.Rom` that is the ROM's form of something a plugin record also models takes a `Rom` prefix (`RomEntityRecord`, `RomCinematic` and so on), so no name in the two assemblies means two types and the importers need no `using` aliases. An enum both sides need is defined once, in `HBHT.Plugins` (the Borg9 reader parses straight into `CollisionFlags` and `CollisionRole`). Where the ROM's enum has members the record's leaves out, the importer casts one into the other, and `ParallelEnumTests` checks that the names and values still match.
- **Facts** are what the original's code holds as a switch or literal rather than a table. The importer carries them, checked against 1.0's machine code, and refuses a ROM where one doesn't fit (a sky image that isn't a UI image, a position list that doesn't match its DB). [hardcoded content](../hardcoded-content.md) maps each.
- **Corrections** to the ROM's data are the user's choice, one at a time, each an import option on by default, and keyed on the exact record, which the importer checks first (ADR 0018): `MapCorrections` for the maps, of which the Roog Cave's mushroom is the one ([movement](movement.md#the-roog-caves-mushroom)).
- **Bump `BasePlugin.ImporterVersion`** whenever what the importer writes changes, with a line in its comment saying what changed; a stale base is then refused rather than read wrongly. Branches made in parallel each bump it, so renumber on merge.
- **Deterministic.** Two imports are byte-identical, which a test checks. JSON is indented, with vectors and colours on one line, so two imports diff cleanly.

The format the importer writes in, and how plugins load and merge, is in [plugins](plugins.md).
