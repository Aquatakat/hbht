# 0022. The runtime and the editor share a views library

Status: Accepted · Oct 21, 2026 · Revised Dec 13, 2026

## Context

[0010](0010-editor-reads-plugins.md) has the editor draw with the runtime's code, and [0012](0012-editor-holds-the-importer.md) has code flow one way. Linking the runtime's files into the editor's project compiles them twice, once into each assembly: two copies of every type, which collide once both ship as one program, `internal` members that work only because each project has the source, and no line showing what's shared, so a shared file that comes to use a runtime-only type breaks the editor's build instead of the runtime's.

## Decision

- **A Godot class library, `src/HBHT.Views`, holds what the runtime and the editor both draw with.** It references `HBHT.Core` and `HBHT.Plugins`, never `HBHT.Rom` ([0001](0001-importer-owns-the-rom.md)). The runtime and the editor reference it, and neither links another project's files.
- **Its namespace is `HBHT.Views`.** Not `HBHT.Godot`: inside any `HBHT.*` namespace, `Godot.Node` would then find `HBHT.Godot` first and stop resolving to Godot's. The runtime's classes that draw the core are its views ([0019](0019-how-the-core-tells-the-views.md)), and this is where the shared ones live.
- **Code flows one way: core, then views, then runtime, then editor.** The library uses nothing of the runtime's or the editor's. Something the runtime draws moves into the library when the editor first draws it too, and something built in the editor first moves into the runtime, or into the library if the editor keeps it as well, once the runtime uses it. The runtime still uses nothing of the editor's.
- **What the other projects call is `public`.** A member stays `internal` only when the library alone uses it.
- **Only the program's boot node is a script a scene attaches** (`res://Boot.cs`, in `src/HBHT`). The library's nodes, the runtime's and the editor's are made by code ([runtime](../systems/runtime.md)).

## Consequences

- The pause menu's tab interface (`IPauseTab`) is public in the library, beside the Party tab, which is one of the tabs and which the editor shows on its own. The runtime's System tab implements it there, and a tab that's a menu does by `MenuTab`.
- The program loads one `HBHT.Views.dll` for the runtime and the editor both.
- A shared file can't reach the runtime's own types any more, so the build says when one would.
