# 0007. ROM version support

Status: Accepted · Sep 27, 2026 · Revised Dec 13, 2026

## Context

Players bring their own ROM, so the importer sees whatever version and byte order they have. The port's research is over NA 1.0. NA 1.1 is a real revision whose Borg archive is 1.0's and whose DB block differs only by new Controller Pak messages; its code segment is a rebuild with fixes ([formats/rom.md](../formats/rom.md)). The debug ROM (02.01d-PRERELEASE) has 1.0's archive and DB block but its own code. PAL versions exist but haven't been examined.

Many players play community edits, ROM hacks such as Aidyn Plus and Action Edition. Those so far change only tables in place, the databases and some of the code's tables, but a hack that adds content to the Borg archive is possible, and one that changes the game's code is common in other games.

## Decision

- **Byte order:** normalise to big-endian (`.z64`) before anything else. Detect the order from the first word: `80 37 12 40` is `.z64`, `37 80 40 12` is `.v64` (byte-swapped), and `40 12 37 80` is `.n64` (word-swapped).
- **Identification:** a version is identified by the SHA-1 of the normalised image. Hash tables live in `HBHT.Rom` beside the offsets.
- **Offsets:** every ROM offset comes from a per-version table: `Borg_List`, the DB block and each table in it, the code-segment data tables ([code tables](../formats/code-tables.md)) and the boot code's Borg loader. No offset is hardcoded outside the table.
- **Support:**
  1. **NA 1.0** is the primary target (SHA-1 `47ae795a…fc826c`), and the port's rules are its.
  2. **NA 1.1** imports too, from its own offsets. Its assets are shared with 1.0, so it gets the same `aidyn.base` records apart from the DB changes.
  3. **PAL** is later, after someone examines it.
- **Edited ROMs are imported and marked.** A ROM whose hash is no version's is read as an edit of the version whose boot code it has ([edited ROMs](../formats/rom.md#edited-roms)): its archive where its boot code says, its tables where the version has them. What it changes, by a hash of each part the importer reads, is shown to the player before the import and recorded in the base plugin's manifest, and the editor names the import as edited, so a bug report from an edited game says so. That answers the risk that made hacks refused at first, a subtly wrong `aidyn.base` making every report suspect: the import is the hack's tables read where the version keeps them, and it says it's edited. What the importer can't follow is refused with the reason: a hack that moves or resizes the DB block's tables (its code addresses them elsewhere), and any ROM whose boot code is no version's.
- **An edit of the game's code doesn't carry over.** The port doesn't run the original's code, so an edited ROM's code changes are reported to the player as not carried, and its rules stay 1.0's.
- **Unknown ROMs are refused**, with a message that shows the hash.
- **The debug ROM is for research only.** `HBHT.Rom` and the editor can read it through its own offset table, but the importer never builds `aidyn.base` from it, nor from an edit of it.

## Consequences

- Game rules are ported from 1.0's behaviour. 1.1's code fixes are bugs like any other: as each is identified, the user decides whether the port takes it ([0018](0018-the-port-fixes-bugs-and-sets-enhancements.md)).
- Content differences between versions and edits show up as differences in `aidyn.base`, and deterministic imports ([0001](0001-importer-owns-the-rom.md)) make them easy to diff.
- The importer's checks that 1.0's data is as it knows it are checks of the versions. An edited ROM may break the ones that check a name or a value the code never reads, and the importer passes over those for it, or drops what can't play as the console plays it, and says so in [the importer's doc](../systems/importer.md#edited-roms).
- A player with a ROM that isn't supported gets a clear error.
