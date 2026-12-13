# 0012. The editor holds the importer, its import page is the first run, and code flows one way

Status: Accepted · Oct 3, 2026 · Revised Dec 13, 2026

## Context

[0010](0010-editor-reads-plugins.md) made the editor read only plugins. It still references `HBHT.Rom`, for two things: the editor runs the importer (**Import ROM…**), and it loads checkpoints, which `HBHT.Rom.Rig` reads from an emulator's save state without a ROM.

That raised what a player sees on first running the game, and where the importer lives at the end: in a third utility, in the runtime, or in the editor.

Separately, the runtime and the editor share code, and sharing had come to run both ways. Features are often built in the editor first, since it's easier to drive and screenshot there, and then moved to the runtime. Nothing said which way the code should end up flowing.

## Decision

### First run is the editor's import page

The game and the editor are one program, `hbht` ([releases](../systems/releases.md#one-program)), whose Godot project starts one or the other; `hbht-editor` starts it as the editor.

1. The player runs the game. With no base plugin, or one an older importer wrote, the program shows the editor's import page in the game's window instead of the game.
2. The page imports the ROM into the data folder's `aidyn.base`.
3. It offers **Play**, which starts the game in the same window.

Run as the editor with no current import, the editor opens on the same page, and goes on into its record browser once it has imported.

The importer stays a library in `HBHT.Rom.Import`, which the editor and `hbht import` both run. There's no third program.

### Which projects read the ROM

- **The runtime never references `HBHT.Rom`** ([0001](0001-importer-owns-the-rom.md)). The program's own project references the runtime and the editor, and only it holds both; a run as the game doesn't load the editor or `HBHT.Rom`.
- **The editor references it** for the importer and for reading checkpoints. It still never decodes Borgs to show them: what it shows is what the importer wrote ([0010](0010-editor-reads-plugins.md)).

### Code flows one way: core, then views, then runtime, then editor

- **Rules go in the core** ([0003](0003-headless-rules-core.md)), including the order a game mode steps its subsystems in. The runtime's loops stay thin: for example, the core's `TrekLoop` runs trek, and the runtime draws it.
- **What the runtime and the editor both draw with is the views library** ([0022](0022-views-library.md)), which uses nothing of either.
- **The runtime uses nothing of the editor's.**
- **Building something in the editor first is fine.** Once the runtime uses it, it moves into the runtime, or into the views if the editor keeps it too.

## Consequences

- The editor's **Import ROM…** opens the same page, with progress shown.
- Nothing in `HBHT.Game` uses `HBHT.Editor`. The program's boot node, which knows both, decides which starts.
