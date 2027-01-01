# The restored content

Scenes and things that the original has finished, or nearly, and never comes to, as a mod, `restored`, that the importer writes beside the base plugin and [the bugfix mod](bugfix-mod.md). It was part of that one until the user had the two apart (Jan 1, 2027): a fix is for everyone, and this is for who wants more of the game than it shows. A player can leave it out: **Leave it out** on the import page, `--no-restored` from the command line, or by deleting its folder.

It's made, loaded and written as the bugfix mod is, [as that doc has it](bugfix-mod.md#why-the-importer-makes-it), from `src/HBHT.Rom/Import/Restored/*.json`. Neither needs the other.

## The farewells

In `farewells.json`.

Brenna, Rheda, Arturo, Sholeh, Keelin, Godric, Baird and Donovan each have one for after Phelan's death (`0x04FE`, flag 599). In 1.0 the coronation's film and the credits follow that scene at once, so none plays, and the last three have no script object. In the mod they play between the film and the credits: Brenna speaks of the coronation as past, and Arturo has been promised his knighthood.
- **Who comes** has travelled with Alaron, in the party now or not, and is alive (`restored:flag/brenna_has_a_farewell` and so on). The original asks that only of Brenna, and only of who's in the party now.
- **One after another, with no trek between.** Each has a stage of its own, in Brenna's room, by the throne and so on, and the original's five objects lie within a step of each other in `4/A01`, each with a radius of 50. So they were made to follow each other, not to be found in the castle. `restored:trigger/farewells` has trek start again there as the film ends, and the film's end and each cut-scene's then goes on to the first object there that's open (`GameSession.Chained`, the original's own way from one scene to the next).
- **The credits always follow.** The film's own trigger (`aidyn:trigger/8`) rolls them only when no one has a farewell. After each farewell there's a trigger that rolls them if no one else has one. They name the others rather than go by one flag for everyone, which the bot's planner can't see through. Were one of the scenes not to start, trek would come back among the objects, and walking on would play the next.
- **Love is only spoken of where there was some.** Brenna's and Keelin's each have an answer of Alaron's that leads to it. Keelin's is offered to one who has had their talk alone (354), where she asks for a kiss and he says there may be someone. Brenna's wants her teasing about the women he has met (329), which it goes back to, and their night at the inn in Talewok (206). Without them the menu is there without that answer.
- **Godric's is staged in Gechina's tower room (`4/O05`), Donovan's in the armoury (`4/E07`) and Baird's by the throne (`4/I01`)**, the mod's choice. The first two have a stage's marks that nothing else uses. Outside the castle, where Keelin's is, Baird's head is out of the picture.
- A word of Arturo's is put right. A mod's own farewell is a script object there, a check of its flag in each of those triggers.

## Cameras

In `cameras.json`. Scenes that were never played were never looked at, and most of their shots aim at marks, which are at a chest or at nothing (the user, Jan 1, 2027).

- **The farewells.** Out of someone's eyes, the shot is of the other's face. From a mark, it's of the two of them, but for Keelin's and Baird's, whose own were mostly right. Keelin's opens on both, and its last is from another mark, as she walks off to the one it was from and stood in front of it. In Arturo's the camera is moved from behind him, and in Godric's to where both are seen.
- **Rheda walks into Alaron** as she talks in hers (`0x0502`): her talking takes her forward and back, and cut short by a press, more forward than back. At up to two seconds a line she was in him by the end. No one else's does. So she goes back (`actor.walkTo`, which stops a unit short of its mark) in the lines that are seen out of her eyes, where she's hidden. To look at a scene like this, play it at several paces: the editor's pictures of a line are of one.
- **The visions** in Niesen's long scene (`0x047A`): all five stood on the stage from its start to its end, on top of each other and in front of the camera. Each is now unseen until their turn, fades in as it comes, and out once it's over ([fading](scripts.md#fading-someone)). Niesen isn't a vision and stays. Cradawgh stands where Shamsuk and Alaron turn to as he comes, and not away behind them, and Oriana's last steps, which no one would see, are left out.
- **Cradawgh's last visit** (`0x047C`) has his lines from Alaron's eyes, on his face. He stoops, and his record's height is over his head, so these shots use `face` ([scripts](scripts.md#at-a-face)).

## Scenes and letters that never came up

In `scenes.json`. All of it was finished, and nothing in 1.0 gets to it.

- **Shamsuk's letters.** Three of the seven are read in his tower (`12/G03`), before the shrines there, by a party with a good enough Loremaster. The other four are in no room. In the mod Ardra's (`0x0489`) is on the bed in the room before the shrines (`G05`), Yeraza's (`0x048A`) on the alchemist's bench (`E07`), Cradawgh's (`0x0488`) on the ledge under the library's shelves (`K03`) and Rabisat's (`0x048B`) on the table in the room with the altar (`K05`). They need a Loremaster above 4, as the easiest of the three does, which Niesen is. The three have nothing to see where they are. These have a sheet of paper, the model of the letter to Txomin, as they're among furniture, and it's only there for a party that could read it.
- **Niesen's scenes at the tower.** The tripwire that marks the tower as reached (`0/P17` object 3, flag 438) is as wide as the scenes there and goes off first ([why](map-objects.md#walking-into-objects-and-onto-triangles)). In the mod it's only as wide as the door, inside the smallest of them. So he panics in the bog as the tower comes near (`0x047A`), and wants to charge in at its foot (`0x0487`), which marks the tower as reached itself. Where he has died there's no charge, and the door marks it. He stays in the party throughout, which is what opens the door.
- **Cradawgh's spirit at night.** He comes between the two (`0x047B`), if it's night. His scene ended at once if Niesen had panicked, which is what it waits for: node 6's ways were the wrong way round. Once he has come, he comes again after Niesen's death (`0x047C`), which needed no change.
- **Brenna on the beach at Cradawgh's Isle** (`0x042B`). It was an earlier version of the landing, staged in the same place, and in it Amann says what he says in the one that plays (`0x042A`). In the mod it follows that one, with Brenna there and Amann left out. It doesn't play once the party has been inland (316) or fought at the pyre (319). The landing sets its done flag, 309, so it has one of its own, `restored:flag/brenna_talked_on_the_beach`.
- **The desert's other talks.** Three scenes past the Jundar Gate each hold two talks, and go by whether its riddle has been faced (478). No one gets there without, so one of each never plays: Brenna's plans and the palace (`0x04A6`), Arturo on souls (`0x04A7`), and Godric on what he borrowed from Zaratas (`0x04A8`). The two say nothing twice. In the mod the first plays where it did, and the other near Ugarit (`0/R27`, and by its gate in `0/S27` for Godric), once the first has been. The scene tells by its own done flag which it's to play. None does once Ugarit has been entered (492), or for Godric's, Zaratas met (518). Godric's first is about wanting to get into the palace, and his second about having been. Abrecan and Arturo's first is south of the straight way (`0/P26`), so a party that keeps to the road hears neither, as it didn't hear the first before.

## Other things

- **Having run from Lugash, the party talks of Lodin's sword** (`0x04D0`), which nothing started. It plays once, if Baird is there, who begins it, and if they don't have the sword. Abrecan and Godric are in it if they're in the party. Without Abrecan, it's Baird who names Maxxen. (`lugash.json`)
- **The gardener in the Emperor's Garden** (`0x04BF`) had no one to speak for her. She's among the plants beside the palace in Ugarit (`aidyn:chunk/13/M10`) by day, and goes between two places there. (`places.json`)

## The Aspect Potion

The potion called "A" (`aidyn:item/0x100B`) has no effect and no description, and 1.0 turns it into a Healing Potion as the party gains it. There are eight: three each in two chests on the Overworld (G09 and H12), one in a chest in `14/A03` and one in the maze under Shamsuk's Tower. In the mod it stays what it is, the **Aspect Potion**: for a day, a Solar drinker is Lunar and a Lunar one Solar. No recipe makes it and no shop sells it, as in the original. Its effect, `aspect`, is there for any mod ([magic](magic.md#the-effect-vocabulary)).
