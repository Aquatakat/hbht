# ROM layout and versions (roadmap 0.2, 0.3)

What the three ROMs share, where they differ, how an edited ROM (a ROM hack) is read, and how the Borg archive is stored. `RomImage` identifies a ROM and `RomVersions` holds each version's offsets; `BorgArchive` reads the archive, and `Lzb` and `Lzo1x` decompress. The ROMs themselves and their hashes are in the [reference rig](../reference-rig.md).

## The layout (NA 1.0)

| Region | Contents |
| --- | --- |
| `0x0001000`–`0x00E7220` | Code segment. It also holds data tables, such as the map sets' chunk lists and the dialogue SFX tables ([code tables](code-tables.md)). |
| `0x00E7220`–`0x1F89C10` | **Borg archive**: about 30 MB holding every art, level, audio and dialogue asset. |
| `0x1F89C10` | `Borg_List`: the archive index. Each entry has type, compression, compressed and uncompressed sizes, and offset. |
| `0x1FC2BB0`–`0x1FEEFD0` | Fixed databases ([db](db.md)): Entity, Weapon, Armor, Spell, Item, Chest, DialogEntity, GameStateMod, GameStateFunnel, Audiokey, Journal, Theatre menu, cinematic text, controller and combat strings, CampEncounters, cheats, credits, and the item, stat and spell string tables. |

Compression comes in two schemes, LZB (most Borgs) and LZ01x (text), and strings also go through a decrypt step ([text](text.md)).

## The Borg types

| # | Type | Notes |
| --- | --- | --- |
| 1 | Texture | N64 texel formats, with odd rows interleaved ([textures](textures.md)) |
| 2 | Geometry | Vertices plus F3DEX display lists, mostly `G_TRI1` ([geometry](geometry.md)) |
| 3 | Camera | FOV and clip planes |
| 4 | Light | |
| 5 | Scene | Transform tree, a small instruction list, and particle emitters ([scenes](scenes.md)) |
| 6 | Animation | Keyframe tracks bound to a Borg5 ([animation](animation.md)) |
| 7 | Actor | A Borg5 plus a set of Borg6 animations with branch and transition data ([actors](actors.md)) |
| 8 | UI image | |
| 9 | Map chunk | Collision triangles, ground types and map objects ([maps](maps.md)) |
| 11 | Sample | Mono PCM, signed 8-bit or 16-bit BE, with no rate of its own ([audio](audio.md)) |
| 12 | Sequence | Music and sound effects: rows of events over up to 16 tracks |
| 13 | Script | Dialogue and cut-scene bytecode with about 60 opcodes ([dialogue](dialogue.md)) |
| 0, 10, 14 | Unused | Named GEN, CollisionMaterial and GameState |

## NA 1.0 vs 1.1 and the debug ROM

1.1 is a real second revision, and 1.0 is the primary target. Compared with 1.0:

- **Borg archive and `Borg_List`:** byte-identical, moved (see the table below).
- **Code segment:** changed (about 760k bytes differ even after allowing for the move). Its data is 1.0's, moved.
- **DB block:** every record is identical. The only change is new text: five Controller Pak error messages appended to `String/Common` and four to `String/Controller`, which grew and move everything after them.

The debug ROM's Borg archive and `Borg_List` are 1.0's too, and its DB block is 1.0's but for its credits, which are shorter (three names missing, one date different). Its code segment is a different build.

## Where each version has its tables

`RomVersions` holds one table of what the code reads: each code-segment table (`CodeTable`), each table of the DB block (`DbTable`) and each string table, with its length and NA 1.0's offset, and for a code-segment table the debug ROM's offset where the port has settled it. Readers take a table's range through `RomImage.Table`. The other versions are NA 1.0 moved: a list of steps, each moving the 1.0 offsets from where it starts up to the next step by one amount, and the string tables whose length changed. What each code-segment table holds, and which reader and record carry it, is in [code tables](code-tables.md).

| 1.0 offsets from | NA 1.1 moves them | What's there |
| --- | --- | --- |
| `0x008BAC4` | `-0xC4` | Code, through the spell visuals' refused and resisted actors |
| `0x008D710` | `-0xB4` | The spell visuals' functions |
| `0x008DDE4` | `-0x10` | The rest of the code, and the data up to the fonts |
| `0x00DAF08` | `+0x40` | The data from the fonts on, the Borg archive, `Borg_List`, and the DB block to `String/Common`, which grew from `0x2830` bytes to `0x2960` |
| `0x1FEA3B0` | `+0x170` | `String/Copyright` to `String/Controller`, which grew from `0x410` bytes to `0x510` |
| `0x1FED950` | `+0x270` | `String/Combat` to the end |

Each step starts at the first 1.0 offset where 1.1's bytes match at that move. The change between them lies in the bytes before, which match neither move or are zeros (`0xD8ABC`–`0xDAF08` for `+0x40`). 1.1's code before `0x8BAC4` moves by other amounts, mostly `-0xD0`, which no table needs yet.

The debug ROM moves 1.0's Borg archive and DB block by `+0xEB80`, and `String/PotionNames` by `+0xEB50`, after its credits, which are `0x6F0` bytes, not `0x720`. Its code segment's data is in nearly the same order as 1.0's but moves by a different amount almost table by table (`+0xB058` to `+0xEB80`), so its code-segment tables are their own column.

The tables' bytes are 1.0's in every version except where the build put addresses in them: the spell visuals' code and jump tables, and the pointer tables (`Cinematics`, `CinematicFades`, `MinimapSections`). `RomLayoutTests` checks every table in every version against 1.0's: the same bytes, the same strings (but for the three that changed), the same instructions without their immediates, jump table entries landing at the same place in the same function, and pointers to the same bytes.

A new table is one row: its length, 1.0's offset and, optionally, the debug ROM's. 1.1 needs nothing more unless the table is before `0x8BAC4`.

## How the code finds the archive and the DB block

The code reads the ROM through the cart's uncached window, `0xB0000000` + the ROM offset, building each address with a `lui` and the `addiu` that completes it. The boot code (`seed.cpp`) hands `Borg.Init` (`0x80098908`, `n64borg.cpp`) `Borg_List`'s address in `$a0` and the archive's in `$a1`, at 1.0's ROM `0x1B324`–`0x1B334` (`lui $a0`, `addiu $a0`, `lui $a1`, the `jal`, `addiu $a1` in its delay slot; 1.1's `0x1B224`, the debug ROM's `0x1F334`): `RomLayout.BorgLoader`. `Borg.Init` reads the list's 8-byte header with `RomCopy`. Nothing else in the code addresses the archive. Each table of the DB block is reached the same way, by the addresses of its start and its end, from the functions that load it: the weapons' start at `0x6E830`, `0x6E960` and `0x6EB14`, for one. The only other cart addresses the code builds are the library's, past the ROM (`0xB1FFFFxx`, `0xB2000000`).

## Edited ROMs

Players use community edits of the game, ROM hacks such as Aidyn Plus and Action Edition, and the importer takes them (ADR 0007). `RomImage` reads a ROM whose SHA-1 is no version's as an edit of one (`RomEdits.Identify`):

- **The version** is the one whose Borg loader the ROM has at the version's `BorgLoader`, the five instructions with their registers, giving a `Borg_List` that reads (a count, and every entry's type, compression and bytes inside the ROM). Of the versions that fit, the one it changes least. A ROM that fits none is refused as unknown, with its SHA-1, as any other N64 ROM is.
- **Its archive** is where its loader says, so a hack that adds Borgs, which has to move `Borg_List` since the DB block follows it, is followed: a Borg may be anywhere from the archive's start to the ROM's end, past 32 MB too. The list's header still gives the archive's size, but `BorgArchive` no longer holds the gap from the archive to the list to it.
- **Its DB block** is where the version has it. A hack that moves or resizes a table has to change the addresses the code builds of it, so `RomParts.ReferencesHash`, the hash of every cart address the code builds past the archive with where it's built (but the loader's), must be the version's. A ROM whose differ is refused, saying it moves or resizes the database's tables, which HBHT can't follow yet: following them would mean reading each table's start and end from the code, which no hack needs.
- **What it changes** is the parts whose bytes differ from the version's (`RomParts`): `code`, the code segment from `0x1000` to the archive but for its tables, the map sets' chunk lists and the loader's addresses; `borgs`, `Borg_List` and every Borg it lists; `mapsets`, the chunk lists; and each table of the code segment (`code/<CodeTable>`) and of the DB block (`db/<DbTable>`, `strings/<RomStringTable>`). `RomFingerprints` holds 1.0's and 1.1's, the first 8 bytes of each part's SHA-256, with each version's Borg count and references hash; `RomEditsTests` prints them anew if they change. The debug ROM has none, since it's for research only.

`RomImage.Edits` holds what an edited ROM changes (null for a version, or an edit of nothing the importer reads, such as the header's name, which imports as the version does), and `RomImage.Version` is the version it was made from. A change to `code` is the one the import can't carry, since the port doesn't run the original's code: the player is told so. The import itself is in [importer](../systems/importer.md#edited-roms).

The two known hacks, Aidyn Plus (December 2023, SHA-1 `d57f9459…`) and Action Edition (February 2026, `4bbb9fcd…`), are edits of 1.0 that change only tables the importer reads, in place: the entity, weapon, armor, item, chest and shop databases (and the spells, for Aidyn Plus), and the code's potion prices and recipes and training costs (and the entities' models, for Aidyn Plus; the stats' training costs, for Action Edition). Neither changes the code, the Borg archive or a string table.

## The Borg archive

- **All three ROMs share one Borg archive**, byte for byte, at their own offsets.
- **The `Borg_List` header** is the entry count followed by the archive's size in bytes, which equals `Borg_List − archive start` in every version (`BorgArchiveTests` holds it; an edited ROM needn't, [above](#edited-roms)).
- **Stored sizes are padded to 8 bytes** with zeros, and entries start on 16-byte boundaries. An LZB stream therefore ends 0–7 bytes before its stored size.
- **Compression:** a Borg is LZB or stored raw; none uses LZ01x, which only text does. LZB is UCL's NRV2B with an 8-bit bit buffer. LZ01x is LZO1X from LZO 1.06.
