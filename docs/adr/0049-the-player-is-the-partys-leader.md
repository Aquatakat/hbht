# 0049. The player is the party's leader, whom the new game record names

Status: Accepted · Dec 12, 2026

## Context

1.0 names Alaron (`0x023F`, his place 153, his actor `0x25F9`) wherever it means the player: the name entry, whose lines move the player's body, the portrait over choices, the captions' names, the profile of sounds every body starts with, and the body that falls straight (`+0x70B`). In other places it takes the party's first slot. He's always in it, so the two never differ. The port kept both, so a mod that wanted another hero got Alaron's name, sounds and lines with them.

## Decision

- **The player is whoever leads the party**, the member in its first slot (`Party.Leader`, `GameState.Leader`). With no one in the party it's whom a new game starts with, the new game record's `leader`. The code names no entity. One answer is read everywhere: the name entry and Rename Character, a save slot's name, `{player}`, the speaker whose lines ask the player's body, the portrait over choices, the conversation camera, the player's model, scale, sounds and shadow, and the member whose death loses a battle.
- **There are two ways to play as someone else, for two kinds of mod:**
  - *The base story with another hero* patches `aidyn:entity/0x023F`: the name, portrait, body, sounds and sheet. The base plugin's scripts, flags and triggers name that record, so they follow.
  - *Another story* names its own `leader`. The base plugin's scripts then mean Alaron when they say Alaron, as a character who isn't the player.

  There's no alias that reads one entity as another in scripts. A mod that has Alaron in the story beside its own hero needs them apart.
- **What the data says about one person stays in the data.** The Goblin Ambush's `keelOver` and the Shadow's `merges` name Alaron on their records, and the battle goes by whom they name, where it took the first slot in some of their steps.
- **A default name isn't a field of its own**: it's the leader's entity's `name`.
- **Falling straight is the body's**: `fallsStraight` on an entity's `body`, in place of the test for Alaron's actor. The importer sets it on every entity of that actor, which is Alaron alone.
- **The sounds a cut-scene's actors keep are the sounds record's `body`**, Alaron's profile in the base game, and the leader among them has their own.
- **The cinematics' captions say `{player}` and `{PLAYER}`**, as scripts' text already did, rather than being searched for "Alaron".
- **A leader with member flags joins by them** as a new game starts, so no script offers them again.
- **The player's size in trek is the leader's body's and the place's.** 1.0 walks the player as a sphere of 0.5 whoever he is, which isn't Alaron's own 0.7. A body has a `trekRadius`, 0.5 left out, and a map set a `minPlayerRadius`, the smallest the player's sphere is there, since a place's gaps and steps are made for a size. The base game's sets have 0.5, so it plays as before whoever leads; a mod's set has no floor unless it says so ([movement](../systems/movement.md)). A share of the body's `radius` was considered and dropped by the user: it would make most of the base party smaller or bigger than the world is made for.
- **`PluginSet.Validate` refuses** a `leader` who isn't an entity, whom no plugin has, or who has no sheet or body.

## Consequences

- The base plugin plays as before. `ProtagonistTests` plays the game as someone else both ways.
- A save keeps who leads it, so one made before a mod named another leader goes on with the old one.
- If a script has the leader leave, whoever moves up is the player from then on, model and all.
- The four cinematics are pre-animated scenes with Alaron's model in them, so a mod with another hero replaces those scenes' assets or the cinematics.
- The original's saves still need Alaron first, as their format has his name and spells in places of their own.
