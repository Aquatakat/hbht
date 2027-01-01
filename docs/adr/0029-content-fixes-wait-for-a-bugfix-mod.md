# 0029. The base import fixes no content; fixes go in a bugfix mod

Status: Accepted · Oct 25, 2026 · Revised Jan 1, 2027

## Context

[0018](0018-the-port-fixes-bugs-and-sets-enhancements.md) says the port fixes the original's bugs outright, one at a time, as the user decides. It was written about the engine: what the code does. Some bugs are in the content instead, the data the importer writes into the base plugin.

The harbour reunion shows the difference ([scripts](../systems/scripts.md#faults)). Node 24 of script 1040, where Dougal's actor is made, has lost its link to node 25. With Dougal in the party, 1.0 runs off the end of the script and softlocks. The runner already ends any script that runs out of nodes, as `EndDialogue` would, so the port doesn't softlock: the scene just ends early. Linking node 24 to node 25 in the import would play the whole scene, but it would mean editing imported data by hand, one script at a time, in the plugin that's meant to be the ROM's content as the ROM has it.

The Roog Cave's mushroom, which blocks the way through, was once moved by the importer. It's in the mod now that a mod can open a collision mesh and give a model a shape.

## Decision

- **The base import fixes no content.** The base plugin is the ROM's content as the ROM has it.
- **Where the engine already keeps the game going, that's enough.** A content bug the runner or the rules turn into something playable, such as a scene that ends early, stays as the ROM has it.
- **A change to how imported assets are drawn can be an import option instead**, where it's made the same way from every ROM, changes nothing of the rules, and a mod couldn't carry it without shipping the ROM's own geometry. Welding the seams between meshes is the one so far (`ImportOptions.WeldSeams`, on by default, [rendering](../systems/rendering.md#seams-between-meshes)).
- **Content fixes go in a bugfix mod**, as patches to the base plugin's records, each the user's choice. The importer writes it beside the base plugin, on by default ([bugfix-mod](../systems/bugfix-mod.md)): a fix can move the game's own lines about, and those come from the player's ROM and can't be in the repository. One the user has chosen and isn't made yet is listed in the [roadmap](../roadmap.md#next).
- **Cut content that's brought back is a second mod**, made and written in the same way ([restored-mod](../systems/restored-mod.md)). What the game promises a player and doesn't deliver is a bug, and is fixed in the first.

## Consequences

- A player who leaves the fixes out has the original's content, its faults included. The mushroom is a choice of its own, as he can wedge there.
- Without the bugfix mod, script 1040's node 24 isn't fixed: with Dougal in the party, the harbour reunion ends where Dougal's actor is made, and Keelin can't be recruited there.
- A content fix in the bugfix mod is a patch a player can leave out, like any mod.
