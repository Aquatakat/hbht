# 0050. The player's size in trek is his body's, held up by the map set's floor

Status: Rescinded · Dec 12, 2026 (accepted Dec 12, 2026) · Folded into 0049, which it corrected the day both were written. [movement](../systems/movement.md) has it as it is now; this record isn't kept up to date, and nothing should cite it.

## Context

1.0 walks the player through the world as a sphere of radius 0.5, whoever he is, and the port kept that for any leader. Every other body is its entity's: in battles and cut-scenes, and as wanderers, a body collides with the world as its `radius` and with other bodies as its `radius` times its `scale`. Alaron's `radius` is 0.7, a Cave Bear's 1, scaled 1.55. A mod that gives the player another body, most likely in maps of its own made for that, needs the sphere to suit it: 0.5 is too small for a bear, and too big for someone meant to fit through a smaller gap.

A share of `radius` (5/7, which makes Alaron's 0.5) was considered and dropped by the user: it makes most of the base game's party smaller or bigger than the world is made for, and says nothing about what a mod's maps want.

## Decision

- **An entity's `body` has a `trekRadius`**, its sphere's radius as the player walks in it, 0.5 left out, as every base entity's is. It's before the `scale`, as `radius` is.
- **A map set may have a `minPlayerRadius`**, the smallest the player's sphere is there, whoever leads. The floor is the place's because it says what the place is made for: how wide its gaps are, and how high its steps, since the original's movement climbs only ledges lower than the sphere's radius. The base game's 17 sets have 0.5, so a small hero neither slips through their gaps nor catches on their steps. A mod's set has none unless it says so, and a mod may lower a base set's, or take it away with `null`.
- **The size is settled as the leader or the map set changes** (`TrekLoop.FitPlayer`), before he's set down in the new set, and changing it leaves his feet where they are.
- **`PluginSet.Validate` refuses** either at 0 or below.

## Consequences

- The base game plays as before.
- There's no ceiling. A leader too big for a map catches in its doorways; that's the mod's to fit.
- To play small in a base map, a mod patches both the body and the map set's floor.
- What goes by the player's sphere follows it: his reach to npcs and containers, pushing, camera objects, his shadow. Modern movement's step height stays 0.5 whatever his size, so a small hero still climbs the base game's stairs under it.
- The reachability check and the playthrough bot walk the base game as 0.5 (`PlayerMotion.Radius`), so they don't test a mod's sizes.
- The importer is 94, and the game needs importing again.
