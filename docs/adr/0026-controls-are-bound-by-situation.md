# 0026. Controls are listed by what the player does in each situation, and bound per device in the core

Status: Accepted · Oct 24, 2026 · Revised Dec 12, 2026

## Context

The original binds N64 buttons, each of which does different things in different situations, so binding one button would change everything it does everywhere.

## Decision

- **Controls are listed by what the player does in each situation, not by the original's buttons** (`GameControls`, in `HBHT.Core.Controls`). The situations are trek, the menus, a battle and cut-scenes and conversations (`Situation`). Cut-scenes and conversations have no controls of their own: the menus' Move Cursor, Accept, Back and Close Menu are live there too, so a player never rebinds the two in pairs. They stay a situation so that conflicts are checked within them and the menus' other controls don't reach a conversation. A button that does different things in different situations is several controls that share a default: C-down is the menus' Details and combat's Spell Menu. Each control says what pressing it, and letting it go, is to the game (`MenuAction`), so the runtime translates an event by the controls of the situation it's in (`Situations.Of(GameMode)`).
- **Each control has bindings on two devices**, the keyboard with the mouse and a controller, kept in the core (`ControlBindings`); a direction (Move, Camera, a menu's cursor) takes a set of sources, each four directions at once (`InputSource`). The runtime turns them into Godot's input actions (`InputBindings.Apply`). `settings.json` keeps only the controls the player changed, so a control added later takes its default. [pause menu](../systems/pause-menu.md#controls) has the page.
- **The controller's defaults are the original's layout. The keyboard's put the mouse first**: mouse look, the left button A where A has no pointer to aim, the right button B. In the menus a left click is a pointer that takes what's under it, not a binding.
- **Conflicts are checked only within a situation**, and the newest binding wins: a control in the same situation that had the input loses it, a button its binding and a direction the source. Two directions may share a source. A battle's aiming is a situation of its own for this, so the shoulders can turn the camera on a turn and step a bow's target when aiming, as by default.
- **The player can't lock themselves out.** The essential controls (trek's Menu, the menus' Move Cursor, Accept and Back, and combat's Pause) always keep a binding on each device: clearing one is refused, a rebind that would take one's last binding is refused, and a file that leaves one with none gets its default back.
- **The debug keys aren't controls**: they stay fixed, and a control can't take them.

## Consequences

- A new thing the player does is a `GameControl` in its situation's place in `GameControls.All`, with defaults and what it is to the game; the runtime reads it by its ID, and the page lists it. Code reads the control's action, never a key.
