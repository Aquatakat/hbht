# 0009. Code is organised by subsystem, and the editor is the one tool

Status: Accepted · Sep 28, 2026 · Revised Dec 12, 2026

## Context

The project is written across many sessions, and none of them sees all of it at once. Where code goes and what it's called has to be predictable, or the same idea gets built twice under two names.

The original's game modes are sibling states over shared systems: `gameCombat.cpp` starts the same zone engine as `gametrek.cpp`, moves its combatants with the same movement code and drives the same camera class. So code named after the mode that first used it ends up shared under the wrong name.

## Decision

### The core is organised by subsystem

- `HBHT.Core` namespaces name **subsystems**: `Physics` (collision and the sphere physics), `Movement` (moving bodies through the world), `Cameras`, `Flags`, `Scripts` (the Borg13 VM), `Characters`, `Items`, `Combat` and the rest (`CLAUDE.md` lists them). What the whole core shares, such as the tick `Cadence`, sits at the root.
- **Game modes are thin loops that compose subsystems**, as the original's game states do. Trek and combat get their own namespaces only for what belongs to that mode alone: in trek, wandering, stealth and starting encounters; in combat, turn order, targeting and AI. Neither mode inherits from the other.
- A class that ports one of the original's variants is named after what it does, not the mode that happens to use it first: the trek camera that follows the player is `FollowCamera`, not `TrekCamera`. Where the original keeps one object and switches its mode, so does the port: `FollowCamera` is one camera with the original's outdoor and interior modes, not a class for each ([cameras](../systems/cameras.md)).
- **Terms follow the glossary in CLAUDE.md.** Where the original's name for something clashes with ours, such as `Actor` or `World`, the code uses ours and cites the original's in a `<c>` tag in the doc comment. Citations of the decomp's names already written stay; new ones name the original's code by address and the project's symbol map's name, which [0015](0015-the-port-no-longer-reads-the-decomp.md) replaces this rule with for new work.

### The editor is the one tool

- **There's one tool for looking at and changing the game's data, `HBHT.Editor`, in the manner of Bethesda's Creation Kit.** It opens the imported plugins, the same data the runtime loads ([0010](0010-editor-reads-plugins.md)), and edits them. Edits save as a plugin's field-level patches ([0005](0005-plugin-format.md)) over `aidyn.base`, and never into `aidyn.base` itself, which only the importer writes ([0001](0001-importer-owns-the-rom.md)).
- **New ways to view or check data go into the editor**, not into a page or program of their own. The HTML viewers are gone. Quick looks at the ROM during research are the CLI's dumps.

## Consequences

- A session adding a system looks for its subsystem first, and adds one only if none fits. CLAUDE.md lists the core's folders.
- Editing in the editor is Phase 5's.
