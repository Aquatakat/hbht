# The bugfix mod

Fixes to the original's content that the user chose, as a mod, `fixes`, that the importer writes beside the base plugin ([ADR 0029](../adr/0029-content-fixes-wait-for-a-bugfix-mod.md)). The base plugin stays the ROM's content, and a player can leave the mod out: **Leave the bugs in** on the import page, `--no-fixes` from the command line, or by deleting its folder.

## Why the importer makes it

The fixes move the game's own lines about: each companion's reply is taken out of a scene and put in a script of its own. Those lines come from the player's ROM and never go in the repository, so the repository holds how to make the mod (`BugfixMod`, in `HBHT.Rom/Import`) and the importer makes it, once the base plugin has been read back and validated. The two are then validated together before either goes into place, and both are the same bytes from the same ROM.

- **It's an import**: its manifest has an `import`, so the editor won't open it to change, as with the base plugin. A mod of anyone's patches it instead.
- **It loads right after the base plugin**, before every other mod (`PluginSet.LoadOrder` puts an import first), so a mod that changes the same field has the last word.
- **A folder called `fixes` that the importer didn't write is someone's mod.** The import stops before it has done anything, and says so.
- **Each fix checks the records it changes** and refuses what it doesn't know (`DoesntFit`). From the versions' own ROMs that's the importer's error. From a ROM hack the fix is left out, and the import says which, in its output and the log. Both of the hacks the user has take all of them.

To add a fix, write a method that returns its patches and list it in `BugfixMod.Write`, with a test in `BugfixModTests` that plays what it changes. A change to what's written needs a new `BasePlugin.ImporterVersion`, as any of the importer's does.

## The fixes

### Making room in a full party

1.0's twelve recruiting scenes each have their own copy of a chain that asks every companion in turn whether they'd leave ([characters](characters.md#joining-and-leaving)). In the mod there's one script, `fixes:script/make_room`, whose list has a script for each companion, `fixes:script/ask_becan` and so on, and each scene runs it ([scripts](scripts.md#calling-a-script)). A mod with a companion adds the script that asks them to that list, and is asked in the base game's own scenes too ([the guide](../modding.md#a-companion)).

- **The words are the game's.** Ten of the scenes have the same ones, but for a few small variants, and the mod has those of `0x0382`. Dougal's scene (`0x04EA`) and Niesen's (`0x0472`) have their own, so each has a flag up while it asks, `fixes:flag/asked_for_dougal` or `asked_for_niesen`, and a companion's script goes by it. Niesen's asks again until someone goes, and its flag goes up before the first time and down once someone has: put up and down each time round, it gives the bot 16,000 ways to plan over instead of 130. In Niesen's, Brenna and Rheda say nothing, as in the original. Donovan, Baird and Sholeh, whom the original doesn't ask there, say what they usually do.
- **Niesen's replies move the camera by marks**, which are of her scene's stage. Only her scene sets the flag, and a called script counts marks as its caller does, so they're found.
- **The order is the original's.** Farris and Dougal aren't asked, as there.
- **Who's there comes on by their place in the party** (`hbht:who/companion/1` to `/3`), at three of the marks the scene had for its eleven. So a mod's companion is there as well.
- **Script 1040's node 24** (`0x0410`), which lost its link and softlocked 1.0 ([scripts](scripts.md#faults)), is one of the nodes that brought in each companion, and goes with them: the harbour reunion plays through with Dougal there.

### Becan at the inn

Once he had been let go, Becan was gone for good. His shop in Erromon has him only until the supper at the inn there (flag 71), and the inn only until flag 194. Nothing starts the talk he has for later (`0x045B`), which says he's in Terminor.

- **He waits at the Ogre in Terminor** with the others (`aidyn:chunk/8/C05`), by `fixes:flag/becan_waits`: he has left the party (697), Shamsuk is beaten (458), as his talk speaks of Niesen being gone, and he's neither with them (375) nor dead (618).
- **His goodbyes say so**, where they had him back at his shop.
- **His talk can be had again.** Its first node ended it for good once he had rejoined (3162). He's asked back as often as he's let go.
- **With a full party he has them make room**, as the others at the inn do, where his talk only sent him away.
- "the group is fill" is "full".

### Words

- Sense Aura's "Total Hitpoints" is "Total Hit Points", as everywhere else ([combat-actions](combat-actions.md#spells-potions-and-skills-in-a-turn)).
