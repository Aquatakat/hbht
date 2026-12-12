# 0010. The editor reads only imported data

Status: Accepted · Sep 29, 2026 · Revised Dec 12, 2026

## Context

[0009](0009-code-organisation.md) makes the editor the one tool. Its first feature, when it was called the Inspector, was browsing raw Borgs from the ROM. Keeping that would make it read two sources: the ROM directly, and the plugins the importer writes. Every view added to it would have to pick a source, and views such as the quest atlas would be built twice: once over the ROM's types, and again over plugin records.

There are two models to follow. Bethesda's Construction Set edits Morrowind's ESM files, which are the game's own moddable data. OpenMW-CS edits content in OpenMW's own terms. Our ROM is not a moddable data format. It's closer to a compiled binary, and nobody will ship a ROM patch through this tool. Everything the runtime uses already goes through the importer ([0001](0001-importer-owns-the-rom.md)), and `aidyn.base` is our master file. So OpenMW-CS is the model to follow.

## Decision

- **The editor reads only plugins:** `aidyn.base` and any plugins over it, as the runtime loads them. It doesn't decode Borgs. It runs the importer and reads checkpoints ([0012](0012-editor-holds-the-importer.md)), but shows nothing from the ROM itself.
- **The editor sees exactly what the importer writes.** If the editor needs data to show something, that data is imported into the base plugin. Each format's validation gate is to decode it, import it, then view it in the editor.
- **The editor draws imported data with the runtime's code**, through the views library both use ([0022](0022-views-library.md)), so the editor and the game can't disagree.
- **There's no raw Borg browser.** Research into formats uses the CLI's dumps and exports and the tests.

## Consequences

- The editor shows a format only once it's imported. The CLI's exports (PNG, glTF, JSON, text) cover quick looks during decoding.
- The quest atlas is built over plugin records (`QuestIndex`), so it includes mod content.
- The editor's project references `HBHT.Plugins`, `HBHT.Core` and `HBHT.Views`, and `HBHT.Rom` only for running the importer and reading checkpoints.
