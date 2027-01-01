# The bugfix mod

Fixes to the original's content that the user chose, as a mod, `fixes`, that the importer writes beside the base plugin ([ADR 0029](../adr/0029-content-fixes-wait-for-a-bugfix-mod.md)). The base plugin stays the ROM's content, and a player can leave the mod out: **Leave the bugs in** on the import page, `--no-fixes` from the command line, or by deleting its folder. The mushroom in the Roog Cave is a choice of its own there ([movement](movement.md#the-roog-caves-mushroom)).

## Why the importer makes it

The fixes move the game's own lines about: each companion's reply is taken out of a scene and put in a script of its own. Those lines come from the player's ROM and never go in the repository, so the repository holds how to make the mod (`BugfixMod`, in `HBHT.Rom/Import`) and the importer makes it, once the base plugin has been read back and validated. The two are then validated together before either goes into place, and both are the same bytes from the same ROM.

- **It's an import**: its manifest has an `import`, so the editor won't open it to change, as with the base plugin. A mod of anyone's patches it instead.
- **It loads right after the base plugin**, before every other mod (`PluginSet.LoadOrder` puts an import first), so a mod that changes the same field has the last word.
- **A folder called `fixes` that the importer didn't write is someone's mod.** The import stops before it has done anything, and says so.
- **Each fix checks the records it changes** and refuses what it doesn't know (`DoesntFitException`). From the versions' own ROMs that's the importer's error. From a ROM hack the fix is left out, and the import says which, in its output and the log. Both of the hacks the user has take all of them.

### Adding a fix

Most are data, in `src/HBHT.Rom/Import/Fixes/*.json`, a file to a theme (`FixFile`). Each has:

- **`fix`**, its name, said where a ROM hack leaves it out.
- **`finds`**, the parts of the game's records that it goes by, as they're expected. Name what the fix would be wrong without, not whole records.
- **`records`**, what it adds to the mod: patches, and records of the mod's own.
- **`needs`**, the fixes it can't be without, if any, and **`shapes`**, blocks for a scene object's `shape`.

**The game's words never go in them.** A fix that moves a line or changes a word says where the line is, and the importer puts it in: `{ "$text": "aidyn:script/0x0382/110", "$swap": [["old", "new"]] }` for a text, and `"$node": "aidyn:script/0x0382/110"` in a node to copy that one. A word or two to swap or to recognize is all right. Lines that the original lacks are written for the mod, and are as few and as short as they can be.

What has to be worked out from the records, such as the recruiting scenes, is a method of `BugfixMod`. Each fix has a test that plays what it changes, and a change to what's written needs a new `BasePlugin.ImporterVersion`.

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

### What Fyrsil teaches

Fyrsil (`aidyn:entity/0x140D`) offers to train Alaron before Lugash, and has no sheet to teach from. 1.0 read the wrong table, and had him teach what an Ugarit stallholder knows ([pause-menu](pause-menu.md)). The port opened nothing. What he teaches in the mod is made up for it, the user's choice: Wizard to 10, Loremaster to 8, vs. Star and vs. Necromancy to 10, and Dispel Star, Dispel Necro and Sense Aura to 8. Every spell Lugash has is Star or Necromancy, and Sense Aura suits a blind man who tells fortunes.

### The Aspect Potion

The potion called "A" (`aidyn:item/0x100B`) has no effect and no description, and 1.0 turns it into a Healing Potion as the party gains it. There are eight: three each in two chests on the Overworld (G09 and H12), one in a chest in `14/A03` and one in the maze under Shamsuk's Tower. In the mod it stays what it is, the **Aspect Potion**: for a day, a Solar drinker is Lunar and a Lunar one Solar. No recipe makes it and no shop sells it, as in the original. Its effect, `aspect`, is there for any mod ([magic](magic.md#the-effect-vocabulary)).

### Words

- Sense Aura's "Total Hitpoints" is "Total Hit Points", as everywhere else ([combat-actions](combat-actions.md#spells-potions-and-skills-in-a-turn)).
