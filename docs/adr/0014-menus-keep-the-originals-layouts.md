# 0014. The menus keep the original's layouts; new layouts are for mods

Status: Accepted · Oct 4, 2026

## Context

The UI screen can be taller than the original's 240 lines and any shape. The original's menus are bespoke art at one size, with labels, frames and torn edges painted into each tab's image, and growing them leaves seams and smears that can't all be patched; the World tab's map and calendar can't be grown at all. The user chose to keep the original's layouts over a wide layout built from pieces of the art.

## Decision

- **The menus are drawn as the original lays them out**, in its 320 × 240 frame at the screen's centre, at every screen size. A taller screen draws them smaller, as it does all the UI.
- **The tabs show side by side** on a screen wider than the frame, 320 apart as the scroll's images join, the one in use at the centre and those beside it faded into their parchment.
- **A different layout needs new art**, which is outside a reimplementation's scope. It's a modding feature for after 1.0: a mod replacing a menu entirely, built in the editor. How that works is decided then.

## Consequences

- Where the port has to change how the original's art looks, as when the World tab beside the one in use fades its painted calendar, it does it with the art's own pieces, at the art's own size.
- Menus for other screen shapes wait for menu replacement in the editor.
