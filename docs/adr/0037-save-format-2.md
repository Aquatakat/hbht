# 0037. Old saves are brought up as they're read

Status: Accepted · Nov 4, 2026 · Revised Dec 17, 2026

## Context

A save (`HBHT.Plugins.Saves`, [saves](../systems/saves.md)) names records by their IDs, and records its own fields by name. Renaming a record type or key, or reshaping a field the save holds, would leave players' saves unreadable or quietly missing what they held. The user's call: don't break players' saves, and bring them up silently.

## Decision

- **There's one save format, the current one** (`SaveGame.CurrentFormat`), and every writer writes only it: `GameState.Save`, `hbht-cli save new`, the checkpoint reader (`CheckpointSave`) and the Controller Pak reader (`PakSaves`).
- **An older save is brought up as it's read,** silently: `SaveFile.Parse` rewrites its JSON before the typed read (`SaveUpconverter`), one format at a time, so the typed save and everything after it see the current format. The game loads, plays and saves it again in the current format, with no prompt. A save with no `format` is format 1. A format newer than the port's is refused.
- **What can't be converted is dropped, never a failure,** and each drop is a line in the load's problems (`SaveGame.Upconverted`, which `GameState.Load` adds to `Problems`): `hbht-cli save show` prints them, the editor shows them, the runtime logs them.
- **A current save pays nothing** for the older formats' steps, such as the table from Borg9s to chunks that format 1's map objects need.
- **This is the rule for any change that would break a save**: a record type or key renamed, a field of the save reshaped. The change bumps the format and adds its step after the others. [saves](../systems/saves.md#older-formats) lists every step.

## Consequences

- A player's save from any earlier version loads into the current one. A save made by a newer version doesn't load in an older one.
- Parsing a save may take the plugin set, which an older format's step needs (format 1's map objects are found by the chunks' Borg9s); read without one, what the step can't settle is dropped, and the load says so.
- A step works by ID where it can, not by field, so it moves an ID wherever the save holds it, in fields added later too.
