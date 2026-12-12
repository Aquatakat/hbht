# 0049. The player is the party's leader, whom the new game record names

Status: Accepted · Dec 12, 2026 · That the player's sphere is 0.5 whoever leads is superseded by [0050](0050-the-players-size-is-the-bodys-and-the-map-sets.md)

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
- **The player's sphere in trek stays 0.5**, whoever leads. It isn't Alaron's: his record's radius is 0.7, which he has in battles and cut-scenes. The world's ways through are made for 0.5, and the reachability check and the playthrough bot walk by it.
- **`PluginSet.Validate` refuses** a `leader` who isn't an entity, whom no plugin has, or who has no sheet or body.

## Consequences

- The base plugin plays as before. `ProtagonistTests` holds the captions, sounds and falling rule to what the code did, and plays the game as someone else both ways.
- A save keeps who leads it, so one made before a mod named another leader goes on with the old one.
- If a script has the leader leave, whoever moves up is the player from then on, model and all.
- The importer is 93, and the game needs importing again.
- The four cinematics are pre-animated scenes with Alaron's model in them, so a mod with another hero replaces those scenes' assets or the cinematics.
- The original's saves still need Alaron first, as their format has his name and spells in places of their own.
