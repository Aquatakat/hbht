# 0009. Code is organised by subsystem, and the editor is the one tool

Status: Accepted · Sep 28, 2026 · Revised Dec 12, 2026

## Context

The project is written across many sessions, and none of them sees all of it at once. Where code goes and what it's called has to be predictable, or the same idea gets built twice under two names.

Two things prompted this record:

- **The first core code was named after a game mode.** The player's movement, the sphere physics and the outdoor camera went into `HBHT.Core.Trek`. The original shares all of them with combat. `gameCombat.cpp` starts the same zone engine (`InitZoneEngine(GameMode_Combat)`) and steps it each frame, `combat/control.cpp` moves the active combatant with `Actor::Move`, and `CombatCamera.cpp` drives the same `Camera` class and collision test. `gametrek.cpp` and `gameCombat.cpp` are sibling game states over shared systems, and neither extends the other.
- **There were two sets of viewers.** Three.js pages in `tools/` (scene, map and quest atlas) came first, beside the Godot tool then called the Inspector, and each session extended whichever one it opened.

## Decision

### The core is organised by subsystem

- `HBHT.Core` namespaces name **subsystems**: `Physics` (collision and the sphere physics), `Movement` (moving bodies through the world), `Cameras`, and later `Flags`, `Scripts` (the Borg13 VM), `Characters`, `Items`, `Combat` rules and so on. What the whole core shares, such as the tick `Cadence`, sits at the root.
- **Game modes are thin loops that compose subsystems**, as the original's game states do. Trek and combat get their own namespaces only for what belongs to that mode alone: in trek, wandering, stealth and starting encounters; in combat, turn order, targeting and AI. Neither mode inherits from the other.
- A class that ports one of the original's variants is named after what it does, not the mode that happens to use it first: the trek camera that follows the player is `FollowCamera`, not `TrekCamera`. Where the original keeps one object and switches its mode, so does the port: `FollowCamera` is one camera with the original's outdoor and interior modes, not a class for each ([cameras](../systems/cameras.md)).
- **Terms follow the glossary in CLAUDE.md.** Where the original's name for something clashes with ours, such as `Actor` or `World`, the code uses ours and cites the original's in a `<c>` tag in the doc comment. New citations name the original's code by address and our symbol map's name ([0015](0015-the-port-no-longer-reads-the-decomp.md)).

### The editor is the one tool

- **There's one tool for looking at and changing the game's data, `HBHT.Editor`, in the manner of Bethesda's Creation Kit.** It opens the imported plugins, the same data the runtime loads ([0010](0010-editor-reads-plugins.md)), and edits them. Edits save as a plugin's field-level patches ([0005](0005-plugin-format.md)) over `aidyn.base`, and never into `aidyn.base` itself, which only the importer writes ([0001](0001-importer-owns-the-rom.md)).
- **New ways to view or check data go into the editor**, not into a page or program of their own. The HTML viewers are gone. Quick looks at the ROM during research are the CLI's dumps.

## Consequences

- A session adding a system looks for its subsystem first, and adds one only if none fits. CLAUDE.md lists the core's folders.
- Editing in the editor is Phase 5's.
