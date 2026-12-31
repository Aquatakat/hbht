# 0004. Record ID scheme

Status: Accepted · Sep 27, 2026 · Revised Dec 30, 2026

## Context

Every reference between records is an ID: a script sets a flag, a chest holds an item, a map object points at a script. Once mods and saves exist, changing the ID format breaks all of them, so this is the hardest decision to reverse.

The original has several separate numbering schemes:

| Space | Original form | Example |
| --- | --- | --- |
| Database records | `ItemID`, a u16. The high byte is the DB type (`DB_ENTITY`, `DB_WEAPON`, …) and the low byte is the index. | `0x023F`, entity 0x3F, Alaron |
| Chunks | A map set's number, and a cell's row and column in it, which the debug build prints as a letter and two digits | Map set 8, `C05` |
| Event flags | A u16 index into `GameStateFunnel`, 5,627 entries | `47` (`FLAG_MeetOriana` in the decomp) |
| Borg assets | An index into `Borg_List`. There is one index space across all 15 types. | `0x0003` (`BORG1_PlayerShadow`) |

Mods need their own names that can never collide with each other or with the base game.

## Decision

A record ID is a string:

```
<namespace>:<type>/<key>
```

- **Namespace:** `[a-z0-9_]+`. `aidyn` is reserved for the base game, and `hbht` for what the engine itself defines, which no plugin has a record of: whom a script means by their place, `hbht:who/leader` ([scripts](../systems/scripts.md#places-in-the-party)), and the ways of holding something, `hbht:grip/hilt` ([grips](../formats/actors.md#grips)). No plugin can have either for its ID, but for the importer's, which has `aidyn`. Each plugin owns one namespace, its plugin ID ([0005](0005-plugin-format.md)).
- **Type:** a record type from a fixed registry in `HBHT.Plugins`, such as `entity`, `item`, `flag`, `script`, `texture` or `chunk`. A type is what a modder would call one kind of thing: weapons, armor and the rest are all `item`, and everyone who stands, talks or fights is an `entity` ([0051](0051-how-content-comes-out-of-the-code.md)).
- **Key:** one or more `/`-separated segments. In mod namespaces, keys are names in `[a-z0-9_]+`, for example `mymod:flag/met_the_hermit`. In `aidyn`, keys mirror the original numbering, in one canonical spelling per type, and what the original has no number for is named, spelled as a mod's keys are:

| Space | `aidyn` key | Example |
| --- | --- | --- |
| DB records | The full u16 `ItemID`, as `0x` plus 4 uppercase hex digits | `aidyn:entity/0x023F` |
| Event flags | Decimal index | `aidyn:flag/47` |
| Borg assets | `Borg_List` index, as `0x` plus 4 uppercase hex digits | `aidyn:script/0x0B12` |
| Chunks | The map set's number, then the original's name for the cell. A cell with a row outside A–Z is `<row>_<column>` | `aidyn:chunk/8/C05`, `aidyn:chunk/0/0_13` |
| Nested records | The parent's key, then the index within it | `aidyn:mapobject/8/C05/17` |
| A plugin's Lua files, in any namespace | The file's path in its `lua/` folder, for the tools that list and open files. A record names one the way its op does ([lua](../systems/lua.md#the-file-as-an-entry)) | `aidyn:lua/shadow-merge.lua`, `mymod:lua/quests/hunt.lua` |
| Closed lists the original numbers (schools, elements, weapon skills, animation requests, aspects) | The original's number, in decimal | `aidyn:school/5` |
| What the original has no number for, such as its menus, which it has only as code | A name | `aidyn:menu/conversation`, `aidyn:menustyle/smaller`, `aidyn:menulook/conversation_box` |

**A map object is keyed by its chunk, then its key in the chunk**, in any namespace: a decimal for the base's objects and a chunk definer's, or, for an object a plugin adds to another's chunk, a name in the adding plugin's namespace (`aidyn:mapobject/8/C05/mymod:shrine`). So two plugins' objects can't collide with each other or with a number the chunk's definer takes later ([plugins](../systems/plugins.md#positional-lists), [maps](../formats/maps.md#a-mods-objects-in-a-base-chunk)).

The ID for a DB record keeps the type byte even though the record type already implies it. That way the key matches the original's code, AidynEditor and memory dumps exactly.

**A key names one thing.** The original shares a Borg9 between cells to save ROM, so a map object keyed by its Borg9 would be an object in up to five cells, which a save's memory of it or a mod's patch couldn't tell apart. So map objects are keyed by their chunk, and the importer copies a shared Borg9's objects into each. Where the original keeps one person or thing in two tables, the importer merges them into one record.

The parser rejects non-canonical spellings, such as lowercase hex, a missing `0x`, or leading zeros on decimals. One record therefore has exactly one ID string.

Human-readable names are **labels**, not IDs. A record can carry a `label` field (for example "Met Oriana"), and tools show it, but references always use the ID. Renaming a label never breaks anything.

A field that holds IDs says which record types they may name, on the record type, and a reference is held to it: an ID of another type, or one no loaded plugin has, is a load error blamed on the plugin that set it. A field's name doesn't settle its target; the declaration does ([plugins](../systems/plugins.md#references)).

### Runtime handles

At load time, IDs resolve to dense integer handles for each record type. Base records keep their original numbers as handles: `aidyn:flag/n` is flag handle `n`, so ported code and emulator comparisons use the same numbers. Mod records get handles after the base range, allocated in load order.

A chunk's map objects have handles within their chunk too, their **positions**, given as the chunk is read ([plugins](../systems/plugins.md#positional-lists)); an ID made from one carries the object's key again.

**Handles never leave the running process.** Saves store record IDs, or a table that maps IDs to the handles used in that save. Changing the load order or removing a mod can't silently point a save at the wrong flag, nor adding a mod a save's memory at the wrong chest.

## Consequences

- Two mods can't collide on a flag or item, because each has its own namespace.
- A mod patches a base record by naming it (`aidyn:item/0x0712`). It adds records in its own namespace.
- Comparisons with the original's code, AidynEditor and `bst.py` dumps need no translation table for base content.
- Changing a type or a key changes every reference to it, saves' among them, so it needs a step in the save format's upconverter ([0037](0037-save-format-2.md)).
- The original's limits, such as 256 records per DB type and u16 flag indices, don't apply to mods. Only the original records are bound by them.
- Save files are larger than raw handle arrays, which doesn't matter at this scale.
