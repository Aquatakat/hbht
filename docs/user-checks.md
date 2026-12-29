# Checks for the user

What only the user can settle: by playing the original in the emulator, by listening, or in full-game testing. Each item says what to do and what to look for, and links to the doc that holds the port's reading. When one is settled, the finding goes in that doc and the item comes off this list.

Write a check as something a player does in the game and what they should see, in a line or two. Leave out what Claude can settle itself: anything a screenshot, a test or the editor shows, a command-line option, or a check that needs a mod nobody has made.

A check far into the story needn't be played to: Claude writes a save at the place, flags and party it needs into the Controller Pak beside 1.0's ROM, and says which slot holds it ([reference rig](reference-rig.md#setting-up-a-check)). A check that names a save older than Nov 13, 2026 needs it rewritten from the story pak.

## Open

- **Updating an installed HBHT**. The portable zip's update was run here; the MSI's and Linux's weren't. Once beta 5 is out and beta 6 follows, update an MSI install of beta 5 from the title menu: a UAC prompt, the installer's progress bar alone, and HBHT starting again on beta 6, with the import and saves as they were. On Linux, the same from the tarball's folder. And once, with no network: the title shows the version alone, with no wait ([updates](systems/updates.md#replacing-the-files)).
- **Fades, held sizes and solid bodies** (the test mod `out/user-checks/mods/dusk`, Overworld M07 by the castle gate; copy it into HBHT's `plugins` folder, and take it out after). Talk to the cook by the gate: does the Shadow fade in and out well, and does anyone look wrong while half gone? Then walk into the two bodies: the one in the gateway should stop you and the other shouldn't. Does being stopped by a body feel right? ([fading](systems/scripts.md), [a pose](systems/wanderers.md#a-pose))
- **Alaron's head.** Walk him past a chest, a door or a sign, close by and slowly. His head should turn to it and follow it, and come back once it's behind or he's away. As something gets well to his side it goes the last of the way in a jump, as the original's does: does that look wrong enough to smooth? ([heads](formats/actors.md#alarons-head))
- **Greyed menu items** (the editor). Right-click a line in a conversation and hold the mouse over **Start a side track**. Does a tooltip say why it's greyed? Tests couldn't show it in a real window.
- **A new scene's place** (the editor). Make a new cut-scene, pick a spot for it on the map, then close the editor and open it again. Is the scene still at that spot? ([how](systems/editor.md#a-scene-with-no-place-yet))
