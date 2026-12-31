# 0014. The menus keep the original's layouts; new layouts are for mods

Status: Accepted · Oct 4, 2026 · Revised Dec 31, 2026

## Context

The UI screen can be taller than the original's 240 lines and any shape. The original's menus are bespoke art at one size, with labels, frames and torn edges painted into each tab's image, and growing them leaves seams and smears that can't all be patched; the World tab's map and calendar can't be grown at all. The user chose to keep the original's layouts over a wide layout built from pieces of the art.

## Decision

- **The menus are drawn as the original lays them out**, in its 320 × 240 frame at the screen's centre, at every screen size. A taller screen draws them smaller, as it does all the UI.
- **The tabs show side by side** on a screen wider than the frame, 320 apart as the scroll's images join, the one in use at the centre and those beside it faded into their parchment.
- **A different layout is a mod's**, as it needs new art, which is outside a reimplementation's scope.
- **There's one menu system, and the game's own menus are in it.** Menus and HUDs are records in the base plugin, in a format of our own, which a mod patches by the element or replaces whole ([menus](../systems/menus.md)). The game's keep the original's layout there. What the core does goes by none of them: a menu shows what it's told and asks for what the player's buttons could. The user chose this over a format for mods' menus alone, which would leave two systems to keep.
- **Godot's scenes aren't the format.** One can run code as it loads with no script file in it, and two mods can't patch one by the field.

## Consequences

- Where the port has to change how the original's art looks, as when the World tab beside the one in use fades its painted calendar, it does it with the art's own pieces, at the art's own size.
- A menu for another shape of screen, or at the window's own pixels, is a mod's to make, and needs nothing more of the engine.
- The title's cards, the credits and a cinematic's captions aren't menus. The code lays them out, and a mod changes their looks.
- What the base game's menus need, the format has, so a mod's can do all that they do ([0008](0008-content-logic-layers.md#no-private-back-door)).
