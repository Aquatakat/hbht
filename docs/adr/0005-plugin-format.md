# 0005. Plugin format

Status: Accepted · Sep 26, 2026 · Revised Dec 14, 2026

## Context

Plugins are the only way content reaches the engine, including the base game ([0001](0001-importer-owns-the-rom.md)). The source format has to diff cleanly in git and be editable by hand and by tools. Loading has to stay fast.

In Bethesda's formats, the last plugin to touch a record replaces all of it. Two mods that change different fields of the same record then conflict for no reason.

The options were JSON, YAML and TOML. YAML needs a third-party parser and has implicit-typing traps (`no` parses as false). TOML is awkward for deeply nested data such as a script's graph of nodes.

## Decision

### Source format

Plugin source is **JSON with comments**. It is parsed with `System.Text.Json`, with comments skipped and trailing commas allowed, so there is no extra dependency. JSON Schema files are generated from the C# record types, which gives modders validation and autocomplete in ordinary editors.

A plugin is a directory, or a zip of one:

```
mymod/
  plugin.json        manifest: id (= namespace), name, version (semver), dependencies, load-after hints
  records/**/*.json  records and patches; any file layout the author likes
  assets/            asset overrides and new assets
  lua/               Lua scripts (0008's layer 4)
```

### Records and patches

A record file holds new records (full objects with an ID in the plugin's own namespace) and patches to other plugins' records:

```jsonc
{
  // Patch one field of a base-game weapon; every other field is untouched.
  "patch": "aidyn:item/0x0712",
  "price": 900
}
```

- **Objects merge field by field**, following JSON Merge Patch (RFC 7386). A scalar replaces the old value, a nested object merges recursively, and `null` removes a field. An object of several kinds whose kind the patch changes is replaced, not merged into the old kind's fields.
- **Lists are declared in the schema.** A list whose elements have identity, such as shop stock or a chunk's map objects, is keyed and merges element by element. Any other list is plain. A patch's array replaces a plain list whole; a patch's object of **list operations** edits it and keeps what other plugins added: `$append` and `$prepend`, `$before` and `$after` an anchor, and `$remove` of anchors. An anchor is a position in the list as it was last written whole, by its definer or a plugin that replaced it, never as other plugins' operations left it, so mods that don't know each other can't move each other's anchors; one another mod removed still holds its place, and what's added at one place goes in load order. Matching an element by value was left out: the elements of most plain lists are ops and effects with no identity, and a position in the list a modder reads is always there. A fact about one record is still a field on it and not an entry in a list elsewhere ([0051](0051-how-content-comes-out-of-the-code.md)).
- **A positional list's keys are numbers and names.** Where the engine finds an element by its position, as the script runner finds node *i* at *i*, the definer numbers the elements and a plugin that adds one names it in its own namespace (`"mymod:offerWork"`), so two mods' elements never share a key, nor one a number the definer may take. One field holds either, so a link reads the same whichever it names. The loader gives each name a position after the numbered ones, in load order then by name, as [0004](0004-record-ids.md)'s handles are, and the record is read with positions; a removed element leaves its position empty. Positions never leave the process.
- The loader reports every field that more than one plugin set, with the winner. This is the conflict report. Plugins' operations on one list don't conflict with each other; a plugin that replaces the list conflicts with all of them.

### Assets

Asset files use open formats where one holds the asset faithfully, and are keyed by the record ID they provide or replace:

| Kind | Format |
| --- | --- |
| Meshes, scenes, animation | glTF 2.0 (`.glb`) |
| Textures and UI images | PNG |
| Samples | WAV (lossless, used by the importer: mono 16-bit), OGG (for mods) |
| Sequences | The original's event stream, byte for byte (`sequence/<key>.dcm`) |

A sequence is the exception. Every sound in the original is a Borg12 sequence, rows of events that its own sequencer steps, and no open format holds one without rounding its pitches, tempo and volumes; rendered to audio, the 476 of them would lose their loops and voice limits and take gigabytes. So the record holds what describes a sequence (its tracks, loop and instruments, each naming a sample), a modder replaces its samples by patching that, and the events are an asset the port's own sequencer plays ([audio](../formats/audio.md)). Recorded music from a mod will be a second kind of sound that the runtime streams, so whatever plays a sound names it by record ID.

### Loading

Mods' records load eagerly. The base plugin writes its two big types, chunks and scripts, a record a file at a path that is its ID, and the loader indexes those by path and reads one the first time it's asked for ([plugins](../systems/plugins.md)). The game reads the few chunks and scripts it plays, which keeps loading fast without a cache of the merged set. Such a cache may come later as an optimisation; it would be private, never distributed and never edited.

## Consequences

- `aidyn.base` is written as JSON source like any other plugin, so importer changes can be diffed and modders can read what they're patching.
- Hex values that JSON can't express as literals appear only in IDs, which are strings anyway.
- Field-level merging needs a schema for every record type, including which lists are keyed. That schema is part of the plugin format and is versioned with it.
- A mod author can see what changed and why, from the conflict report, without special tools.
