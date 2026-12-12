# 0013. The port's settings live in the game's own options menu, on pages by kind

Status: Accepted · Oct 3, 2026 · Revised Dec 12, 2026

## Context

Ports like this one usually put their graphics and fidelity settings in a launcher outside the game. Every enhancement is a setting ([0018](0018-the-port-fixes-bugs-and-sets-enhancements.md)), and the runtime had gathered several with nowhere to change them but the command line and debug keys: the UI screen's height and filter, the draw distance, the sky's placement and the pace.

The original's options menu has room for two volumes, a resolution toggle that needs the Expansion Pak, and Rename Character. Its layout is all capitals under headings.

## Decision

- **The settings are in the options menu**, which the pause menu's System tab opens, and later the title screen's menu. They aren't in a launcher. The engine's settings are part of the engine, so the menu should feel like part of the game.
- **The main page links to a page for each kind of setting**: Audio (the original's volumes, with their rope bars), Video (the window and how the 3D world is drawn into it), Enhancements (what goes beyond the original's look and feel) and Controls ([0026](0026-controls-are-bound-by-situation.md)), then Rename Character in a game. Each page is under the same Options title, so no new header art is needed. Labels and values are in Title Case, as the original's own menu labels are, the user's choice over its capitals. [pause menu](../systems/pause-menu.md) has the pages.
- **The settings are the player's, not the game's.** They're kept in `settings.json` in the data folder, not in saves. The original writes its volumes and resolution into every save, so loading a game set them back. The port doesn't.
- **The options menu's model is shared.** `OptionsMenu` in the core builds its rows over `Settings` and takes whether it's in a game, which adds Rename Character. The title screen's menu will open the same model without it, as the original's title options leave out its GAME rows.

## Consequences

- A new setting is a property on `Settings` and a row on the page for its kind. [0023](0023-the-core-is-handed-its-settings-each-tick.md) says how it reaches the core, and how the command line sets one for a run.
- A page past about ten rows needs splitting or scrolling.
- `settings.json` skips keys it doesn't know, so a setting renamed or dropped doesn't fail an old file.
