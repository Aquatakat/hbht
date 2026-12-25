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
- **Lists are declared in the schema.** A list whose elements have identity, such as shop stock, is keyed and merges element by element. Any other list is plain: a patch's array replaces it whole, and a patch's object of **list operations** edits it and keeps what other plugins added, anchored to the list as last written whole so mods' operations don't move each other's ([plugins](../systems/plugins.md)). A fact about one record is still a field on it and not an entry in a list elsewhere ([0051](0051-how-content-comes-out-of-the-code.md)).
- **A positional list** (one the engine reads by position, as a script's nodes or a chunk's map objects) is keyed by the definer's numbers and by names in an adding plugin's own namespace (`"mymod:offerWork"`), which the loader turns into positions after the numbered ones; positions never leave the process ([plugins](../systems/plugins.md#positional-lists)).
- The loader reports every field that more than one plugin set, with the winner. This is the conflict report. Plugins' operations on one list don't conflict with each other; a plugin that replaces the list conflicts with all of them.

### Assets

Asset files use open formats where one holds the asset faithfully, and are keyed by the record ID they provide or replace:

| Kind | Format |
| --- | --- |
| Meshes, scenes, animation | glTF 2.0 (`.glb`) |
| Textures and UI images | PNG |
| Samples | WAV (lossless: mono 16-bit) |
| Sequences | The original's event stream, byte for byte (`sequence/<key>.dcm`). A mod's own: a recording, OGG Vorbis or WAV (`sequence/<key>.ogg`, `.wav`) |

A sequence is the exception: no open format holds the original's event stream without rounding, so the record holds what describes it (tracks, loop, instruments naming samples) and the events are an asset the port's own sequencer plays ([audio](../formats/audio.md#in-the-base-plugin)). Whatever plays a sound names it by record ID, so a mod's recorded music stands behind one too ([a mod's own sounds](../systems/audio.md#a-mods-own-sounds)).

### Loading

Mods' records load eagerly. The base plugin writes its two big types, chunks and scripts, a record a file at a path that is its ID, and the loader indexes those by path and reads one the first time it's asked for ([plugins](../systems/plugins.md)). The game reads the few chunks and scripts it plays, which keeps loading fast without a cache of the merged set. Such a cache may come later as an optimisation; it would be private, never distributed and never edited.

## Consequences

- `aidyn.base` is written as JSON source like any other plugin, so importer changes can be diffed and modders can read what they're patching.
- Hex values that JSON can't express as literals appear only in IDs, which are strings anyway.
- Field-level merging needs a schema for every record type, including which lists are keyed. That schema is part of the plugin format and is versioned with it.
- A mod author can see what changed and why, from the conflict report, without special tools.
