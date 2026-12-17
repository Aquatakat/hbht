# 0028. The project is HBHT, and keeps "aidyn" only where it names the game or the data

Status: Accepted · Oct 25, 2026 · Revised Dec 17, 2026

## Context

"Aidyn" is a trademark, and the project is a port, not the game. The project is **Hoo Boy, Here's Trouble**, HBHT for short. Some names still spell the game's, and some are part of what the importer wrote and what players already have, which a rename mustn't break.

## Decision

- **The project's own names are HBHT's.** The solution and projects are `HBHT.*`, with folders, root namespaces and assembly names to match (`CLAUDE.md` lists them). The command line tool is `hbht`, the program `hbht` and the editor's launcher `hbht-editor`. The data folder is `HBHT_DATA`, else `HBHT` in the local application data folder, the tests' ROMs come from `HBHT_ROMS`, and the other environment variables are `HBHT_*`.
- **What keeps "aidyn"**, so that existing imports, saves and settings load without importing again:
  - the record ID namespace `aidyn:` (`aidyn:flag/…`, `aidyn:chunk/…`), `RecordId.BaseNamespace`, and the paths made from it, `assets/aidyn/<type>/<key>` in a plugin;
  - the base plugin `aidyn.base`: its folder and its manifest ID `aidyn`, which saves list and mods name as a dependency;
  - the game's own names: "Aidyn Chronicles: The First Mage", the ROM and checkpoint file names, the ROM header's `AIDYN CHRONICLES`, the decomp (`blackgamma7/Aidyn`) and AidynEditor as credit, and the symbol map's names of the original's code;
  - the Ghidra scripts' bookmark category and project name `Aidyn`, which the databases under `out/ghidra` hold;
  - the test support's `TempPlugins.Aidyn`, which writes the plugin `aidyn`.
- **No serializer writes a .NET type or namespace name** into plugins, saves or settings (the polymorphic records use explicit discriminators, such as an effect's `type`), so a project or namespace rename changes none of their text.
