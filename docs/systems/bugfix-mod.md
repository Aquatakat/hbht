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

### Talks

In `talks.json`, with what shows each in a comment. `FixesTalksTests` plays them with the mod and without.

**Gold.**

- Offering the ogres by the goblin stronghold their toll (`0x03D7`), and paying the frightened Jundar for his spell (`0x04D2`), gave the party the gold. It's taken.

**Talks that set the wrong flag.**

- One of Cadme's goodbyes (`0x03B9`) set Cedric's thanks for the cellar, 42, and ended his quest. It sets her own, 113, as her others do.
- One of the Pome refugee's (`0x046F`) set 426, which has Damek only shout. It sets her own, 408.
- Rheda, asked in Port Saiid to wait with her news (`0x040F`), was gone. She waits, by `fixes:flag/rheda_told_later`, and greets them with the lines the talk has for a second visit, which could never play.
- The journal's note about Elisheva, 398, came from two of Baldric's answers that don't mention Elisheva (`0x046A`). It comes from the tale that does. It's also what has him leave.
- With Donovan there, going another way round the bridge troll (`0x046B`) made him vanish, as only 401 was set. 3666 is set too, as it is without Donovan.

**Who's there, and when.**

- Tamberlain (`0x0459`) was swapped for a Tamberlain who knows less as soon as Ardra was mentioned. That answer now leads on to his news of the zombies and the trolls. He's also there for a party that beat the trolls before meeting him (5397 went by 399), and then says nothing of them.
- The Shadow (`0x04E1`) sent Alaron to Fyrsil, who has always gone by then. It asks if he's ready, as it does once he's been back over the Jundar Gate.
- The frightened commoner's scene in the bog (`0x052E`) could come round again. Its gate, 5537, goes by its done flag, 658.
- Brenna's talk in the Darkling Bog (`0x0476`) could never play: its gate, 5130, is an And that wants her dead and the talk already had. It's a Mask, as its operand and the gates of the talks beside it say.
- Becan's shop and training closed for good once he had been spoken to at supper. They stay (5551) until he joins or the party returns to Gwernia. Once he has joined and left he's not in the shop again, as he says he'll be [in Terminor](#becan-at-the-inn).

**Lines that go by what may not have happened.**

- Becan (`0x039F`) was moved by a message from Phelan that Alaron may not have. Phelan's two talks (`0x03C0`, and `0x03A4`, which never plays) set `fixes:flag/message_for_becan` where he gives it. With it, Alaron passes it on before Becan makes up his mind, once (`fixes:flag/becan_has_message`). Without it, Becan joins for having met him. A save from before the mod has no message, even if Phelan gave one.
- Alaron speaks of the roll of knights to Becan only if he has read it in the throne room. That's flag 28, which nothing went by.
- A dryad who was won over and never fought (`0x03FA`) asked for peace. Only one who was fought, 229, asks.
- Pandara (`0x03FC`) said where to find the Amaranth, which Alaron always has by then. She doesn't.
- Gotzone and Zurene's welcome (`0x03BB`) skips what it says of the palace once the King has been met, 140. Alaron has one new line there.
- On the road from Talewok (`0x044B`), Godric is asked about the wizards' gold only if he owned up to it, 331.
- On the island, Amann (`0x0423`) spoke of a port and a town. A few words are changed.
- At the campfire (`0x0432`), Becan points out Arturo only if he's there. Without him he has one new line.
- At the camp after Kitarak (`0x03D2`), Becan has Ramsay's banner only if it was found, 155.

**Links to the wrong line.**

- Becan's campfire talk of knights ran on into the middle of his talk of funerals (`0x0432`).
- The talk about Pandara (`0x03FD`) ran on into the next subject without Rheda, or without Abrecan. Brenna answers the first with what she says of the amulet, and the second goes to its own last line.
- Two of Alaron's answers after Rooughah (`0x04F7`) had lost their first lines.
- Without Rheda, the tower's scene (`0x048F`) skipped what Niesen asks Alaron, and had only what he says to the answer.

**Who says it, and the words.**

- Two of Golnar's lines were Godric's (`0x04CB`), one of Baird's was Alaron's (`0x045E`), and fifteen of Alaron's were whoever's he was talking to (`0x0375`, `0x038E`, `0x03AC`, `0x03BB`, `0x03DB`).
- Gechina has the King's name right (`0x03B8`), and five typing mistakes are put right in the scenes round Shamsuk's Tower.
- **Niesen in Terminor** (`0x045A`) is greeted by name whether or not she and Alaron have met. If they haven't (979), she says who she is.
- **A line about the letter** (`0x03A0` node 60) is Alaron's, where the original has Abrecan say it.

### Places

`places.json`, which has the records' numbers.

- **Chests and sacks are opened once.** Fifteen had no flag to say they were empty, or cleared it, and filled up again once [the game had forgotten them](saves.md#map-objects-memory). Each goes by the flag it already set, so one that's been opened in a save is empty, or has a new one. Three with traps came back whole after the trap had gone off, and stay destroyed.
- **Chests and pickups have flags of their own.** Fourteen flags were shared by things in unrelated places, so a herb near Erromon emptied a chest in Darkling Bog, and beating a Manticore took some herbs away. One thing keeps each flag. In a save that had taken one of them, another may be there again, once. The flags that only monsters share are left.
- **The 400 gold chest in Darkling Bog** is in one place (`0/O16`). The original has it in `0/O17` too, alike to its flags (1139 to 1141), so the other was empty once either had been opened. The user took it for one chest that was moved. The one kept has monsters by it.
- **There's one Trahern's Sword.** Told that Alaron hasn't got it, Trahern filled the chest again, though it had been taken and sold. `fixes:flag/trahern_sword_taken` goes up as it's taken, and after that he doesn't bring it up unless Alaron has it. Left in the chest, it can still be fetched.
- **A stall in Ugarit's market** has the talk that opens its shop, where its keeper had a passer-by's.
- **The unwritten book in Erromon's library**, a developer's note, is gone.
- **Shamsuk's Tower**: the secret door from M05 to M07, which waited on a flag that nothing sets, can be found. E11's south and east secret doors lead to the passages that lead back to them, where they led to each other's and the north one's.
- **Zaratas stays on his throne** until the Horn is taken, and says to come back with it. He was there only until he had been met.
- **The four inscriptions in Ugarit's Home of Celestial Power** can be read. They waited on flag 0, which is never set.
- **The first two dragon shrines** have flags of their own (3279 and 3280), where they had the last two's. The first dragon waits for its offering, and the last two move at theirs.
- **The gardener in the Emperor's Garden** (`0x04BF`) had no one to speak for her. She's among the plants beside the palace in Ugarit (`aidyn:chunk/13/M10`) by day, and goes between two places there.
- **The first zombies by Darkling Bog** set flag 392 as the lone one in the bog does, where they set a derived flag. Either counts as having found them, and then both are gone.
- **The Shadow west of Talewok** is remembered (362) however the talk goes. His journal entry appears and he goes, as his gate was written for.
- **The journal** has the voyage begin (297) as the ship sails, where it had the storm (302), which the landing still adds, and has Cradawgh's Isle reached (309) as the ship anchors there.
- **Only the book about Yorwood** counts as having read of the raid. Closing the one on the Jundar wars did too.

### Companions

Who joins, who's there and what's said of them, in `companions.json`.

**Who joins**

- **Abrecan** (`0x03A9`), asked to come and then told that Gabrion is to be said goodbye to first, agreed, didn't join, and had the goodbye marked as said. He joins, and the goodbye is still to be had.
- **Sholeh** (`0x04C4`) at Ugarit's inn said she'd join and didn't, once she had given advice. She joins. And she's no longer in the desert while she's in the party (5432).
- **Becan without Abrecan**, under Shamsuk's Tower. A tripwire (`12/G17/2`) stands in for the scene by Oisin's portal (`0x0493`) in a party that can't have it, but did nothing with Becan there, and the scene wants Abrecan too. So the way on to Oriana's never opened. The tripwire goes off unless both are there.

**Who's there**

- **Brenna outside the castle** (`0x03AD`) has a half for when she's in the party already, with her axe and armor, and its gate wanted her not to be. It plays for that too, until Erromon has been entered. The Brenna who stands there keeps the original's gate.
- **Gabrion's goodbye** (5366) wanted his first talk to have been had, which goes once the party is gathered, so gathering it first left the kitchen empty. It only wants the party gathered.
- **The first scene with Lugash** (`0x04D1`) went round its tests of who's there, and brought on Dougal, Sholeh, Baird and Donovan whoever was. Each is tested for.
- **The Shadow** went from everywhere after Zaratas as Alaron took its hand (5248), though the fight can be fled. It waits until they've merged.
- **Farris and the Staff.** The scene where it's destroyed (`0x04E3`) wanted him in the party, which he has always left by then. It goes by his having kept the Staff (462) and by Alaron having Lodin's Sword (548), which he holds in it. After it, none of the scenes where Farris has the Staff plays (5143, 5146, 5170, 5181, 5182, 5186).
- **A dead Farris** isn't in those either, where 5143, 5181 and 5186 didn't ask. The scenes in Oisin on the way to Shamsuk don't ask still, as the story goes through them. He's on Port Saiid's dock only until he's met in the tower.
- **The scenes by Oisin's portal** that speak of the tower as done (5139, 5140, 5141) went by having walked up to it. They go by having been through it (2133), as the scene they lead to does.
- **Godric and Rheda's camp** before Talewok (5061) doesn't come once Talewok has been entered.

**What's said**

- **Scenes that were cut short** go on: everyone answers before the dragon, where Sholeh's vow ended it (`0x04E9`), and Becan tells of Lonely Mountain at the camp (`0x049C`).
- **Lines that went to the wrong one**: Alaron's hard words to Yeraza are said without Brenna too (`0x04ED`), his yes to Niesen is taken as one with Brenna and Rheda there (`0x045A`), and Amann asks who he is before he answers it (`0x0426`).
- **A dead Rheda.** Niesen in Talewok is told that she died, and then has no message for her (`0x0401`, with two lines of the mod's). By the bog, Alaron doesn't say that she's at work on the cure (`0x0460`). Where she's alive but not there, both are as they were.
- **Sholeh is quoted** in the plans for the Barrow only once she has been talked to (`0x04C3`).
- **The journal's Dougal** died for the Horn however he died. That entry (70) goes by the scene at Yeraza's door too (581), which is only played with him there.
- **Where they'll wait.** Arturo says the bridge near Port Saiid until Terminor is reached, in the words that Godric's scene had for it. Godric, left behind by Niesen's scene, is told to wait in Talewok, where he does. Both are in the scripts that [ask for room](#making-room-in-a-full-party).
- **Godric in Port Saiid** (`0x041D`) has a menu that only a Godric in the party came to, and he's never that there. He comes to it after his poem, past the lines about the party's journey. Two of its choices ended the talk, and go on to the sailors instead, as he always spoke of them.

### Farewells and other lost scenes

In `farewells.json`, but for what the party says of the Horn, which is in `BugfixMod`.

- **The farewells.** Brenna, Rheda, Arturo, Sholeh, Keelin, Godric, Baird and Donovan each have one for after Phelan's death (`0x04FE`, flag 599). In 1.0 the coronation's film and the credits follow that scene at once, so none plays, and the last three have no script object. In the mod they play between the scene and the film.
  - **Who comes** has travelled with Alaron, in the party now or not, and is alive (`fixes:flag/brenna_has_a_farewell` and so on). The original asks that only of Brenna, and only of who's in the party now.
  - **One after another, with no trek between.** Each has a stage of its own, in Brenna's room, by the throne and so on, and the original's five objects lie within a step of each other in `4/A01`, each with a radius of 50. So they were made to follow each other, not to be found in the castle. `fixes:trigger/farewells` has trek start again there, and a cut-scene's end then goes on to the first object there that's open (`GameSession.Chained`, the original's own way from one scene to the next).
  - **The film always follows.** The scene's own trigger (`aidyn:trigger/3`) plays it only when no one has a farewell. After each farewell there's a trigger that plays it if no one else has one. They name the others rather than go by one flag for everyone, which the bot's planner can't see through. Were one of the scenes not to start, trek would come back among the objects, and walking on would play the next.
  - **Godric's is staged in Gechina's tower room (`4/O05`), Donovan's in the armoury (`4/E07`) and Baird's by the throne (`4/I01`)**, the mod's choice. The first two have a stage's marks that nothing else uses. Outside the castle, where Keelin's is, Baird's head is out of the picture.
  - A word of Arturo's is put right. A mod's own farewell is a script object there, a check of its flag in each of those triggers.
- **Lugash remembers Alaron**, by `fixes:flag/met_lugash`. In 1.0 he goes by flag 532, which a tripwire clears as the party is put out of his room, so he greets a party that comes back as strangers. He has his greeting for them in both his scenes now (`0x04D1`, `0x04D6`).
- **Having run from him, the party talks of Lodin's sword** (`0x04D0`), which nothing started. It plays once, if Baird is there, who begins it, and if they don't have the sword. Abrecan and Godric are in it if they're in the party. Without Abrecan, it's Baird who names Maxxen.
- **Dougal is at Terminor's inn from when Shamsuk is beaten**, and not only once the party has the Horn, so what he says on the way to it can be heard. He's still there after it, for whoever hasn't asked him.
  - Yeraza's door, where he turns on Alaron over the Horn, waits until there is one.
  - The party speaks of someone to play the Horn, as it's asked to make room for him, only once Zaratas has told of it (518). Until then it says what it says for anyone.
- **Keelin asks to be met**, by the shops in Port Saiid (`0/C15`). Nothing started that talk (`0x0405`), which her greeting at the inn answers. She's there from when she's seen on the bridge (245) until Alaron says he'll come, has met her at the inn, or has been to Terminor's gate (363), where she can be found after. Asked again before she has gone, she says where she'll be.

### Scenes and letters that never came up

In `scenes.json`. All of it was finished, and nothing in 1.0 gets to it.

- **Shamsuk's letters.** Three of the seven are read in his tower (`12/G03`), before the shrines there, by a party with a good enough Loremaster. The other four are in no room. In the mod Ardra's (`0x0489`) is on the bed in the room before the shrines (`G05`), Yeraza's (`0x048A`) on the alchemist's bench (`E07`), Cradawgh's (`0x0488`) on the ledge under the library's shelves (`K03`) and Rabisat's (`0x048B`) on the table in the room with the altar (`K05`). They need a Loremaster above 4, as the easiest of the three does, which Niesen is. The three have nothing to see where they are. These have a sheet of paper, the model of the letter to Txomin, as they're among furniture, and it's only there for a party that could read it.
- **Niesen's scenes at the tower.** The tripwire that marks the tower as reached (`0/P17` object 3, flag 438) is as wide as the scenes there and goes off first ([why](map-objects.md#walking-into-objects-and-onto-triangles)). In the mod it's only as wide as the door, inside the smallest of them. So he panics in the bog as the tower comes near (`0x047A`), and wants to charge in at its foot (`0x0487`), which marks the tower as reached itself. Where he has died there's no charge, and the door marks it. He stays in the party throughout, which is what opens the door.
- **Cradawgh's spirit at night.** He comes between the two (`0x047B`), if it's night. His scene ended at once if Niesen had panicked, which is what it waits for: node 6's ways were the wrong way round. Once he has come, he comes again after Niesen's death (`0x047C`), which needed no change.
- **Brenna on the beach at Cradawgh's Isle** (`0x042B`). It was an earlier version of the landing, staged in the same place, and in it Amann says what he says in the one that plays (`0x042A`). In the mod it follows that one, with Brenna there and Amann left out. It doesn't play once the party has been inland (316) or fought at the pyre (319). The landing sets its done flag, 309, so it has one of its own, `fixes:flag/brenna_talked_on_the_beach`.
- **The desert's other talks.** Three scenes past the Jundar Gate each hold two talks, and go by whether its riddle has been faced (478). No one gets there without, so one of each never plays: Brenna's plans and the palace (`0x04A6`), Arturo on souls (`0x04A7`), and Godric on what he borrowed from Zaratas (`0x04A8`). The two say nothing twice. In the mod the first plays where it did, and the other near Ugarit (`0/R27`, and by its gate in `0/S27` for Godric), once the first has been. The scene tells by its own done flag which it's to play. None does once Ugarit has been entered (492), or for Godric's, Zaratas met (518). Godric's first is about wanting to get into the palace, and his second about having been. Abrecan and Arturo's first is south of the straight way (`0/P26`), so a party that keeps to the road hears neither, as it didn't hear the first before.

### Words

- Sense Aura's "Total Hitpoints" is "Total Hit Points", as everywhere else ([combat-actions](combat-actions.md#spells-potions-and-skills-in-a-turn)).
