# Checks for the user

What only the user can settle: by playing the original in the emulator, by listening, or in full-game testing. Each item says what to do and what to look for, and links to the doc that holds the port's reading. When one is settled, the finding goes in that doc and the item comes off this list.

Write a check as something a player does in the game and what they should see, in a line or two. Leave out what Claude can settle itself: anything a screenshot, a test or the editor shows, a command-line option, or a check that needs a mod nobody has made.

A check far into the story needn't be played to: Claude writes a save at the place, flags and party it needs into the Controller Pak beside 1.0's ROM, and says which slot holds it ([reference rig](reference-rig.md#setting-up-a-check)). A check that names a save older than Nov 13, 2026 needs it rewritten from the story pak.

## Open

- **Updating an installed HBHT**. The portable zip's update was run here; the MSI's and Linux's weren't. Once beta 5 is out and beta 6 follows, update an MSI install of beta 5 from the title menu: a UAC prompt, the installer's progress bar alone, and HBHT starting again on beta 6, with the import and saves as they were. On Linux, the same from the tarball's folder. And once, with no network: the title shows the version alone, with no wait ([updates](systems/updates.md#replacing-the-files)).

## For when the user is back (from Dec 23, 2026)

Asked for by the user: what Claude built while they were away and wants a person's eye or hand on, the editor's included. In any order, and "it felt wrong" is a good answer. Each was tried by script and in pictures only.

**Before starting:** copy the folders in `out/user-checks/mods` into HBHT's `plugins` folder, beside `aidyn.base`. To play one, open it in the editor with **File > Open mod**, open the map it names, right-click the spot and choose **Play here**. That's a game of its own, so nothing in it touches your saves. Take the folders out again afterwards, or they're in your own game too.

### In the game

- **The woman at the well** (`village_life`, Overworld M07, around 48,45, by the castle gate). Follow her up the hill and back. Does she read as a villager with a job, or as clockwork? Does the bucket hang from her hand as a full one would, level and swaying a little, up the hill and down? Talk to her and stand in her way: does she carry on naturally? ([errands](systems/wanderers.md#errands))
- **The carriers** (`carriers`, M07, around 49,47). Five townsfolk go up the hill with buckets: a woman in red, a man in blue, a Mirari woman, a cook and a lad. Does each bucket look held by its handle, or does it float or cut into a leg or skirt? Is its sway too stiff, too lively or fine? A townsman paces with a sword around 40,58: does he grip it as the guards do? ([hands](formats/actors.md#hands), [what hangs](systems/items.md#what-hangs))
- **Room for one more** (`companions`, M07, around 43,48). Tam, Lil and Wren stand nearby: take all three, then talk to Ivo. Does being asked one person at a time feel right, or would you sooner see one list? Refuse all of them once, and once let someone go. ([in turn](systems/scripts.md#in-turn))
- **By the road** (`road`, Overworld I08, beside 17,77). Walk up and it plays: a woman runs past and the camera goes round while they talk. Read slowly, then hurry through it. Does the camera's pace suit a conversation? Does anything jump when you skip ahead? ([tracks](systems/scripts.md#tracks))
- **The fallen** (`ending`, M07, around 42,47, and `fallen`, M07, around 45,41). Bodies on the ground, one of whom can still talk, and a town guard whose fall was made for him. Do they look like people who fell there? Talk to one: is the view down at him good? ([a pose](systems/wanderers.md#a-pose))

- **Wat and the beetles** (`folk`, I08, around 19,75, near a new game's start). A woman and two beetles made in Blender, not from the ROM. Watch her walk: do her feet stay put, and does she turn naturally? Talk to her, take her along and fight the beetles: do blows land when they connect, and do the sword and shield sit right? Does she look as if she belongs beside Alaron, or too smooth or too flat? ([a mod's actors](formats/animation.md#a-mods-actors))

### In the editor

- **Leafing through a scene.** Open script `0x039B`, Sheridan's welcome, and go through it with the arrow keys. Is the picture where you want it and big enough? Does it keep up with you? ([the stage](systems/editor.md#a-cut-scene-on-its-stage))
- **From outside.** F6, then fly about. Does flying feel like it does on the map? Are the marks and the camera's frame readable, or is it clutter?
- **Playing it there.** F5 from a line, Shift+F5 from the start, with Space, the numbers and Escape. Do the keys go where you expect after you've clicked on a card?
- **Setting a shot.** With the `road` mod open, go to `road:script/talk`, press F6 and pick a line. Fly to a shot and press F4. Is it easy to get where you want, and is the shot what you expected? Aim near two people standing together: does it pick the one you meant? ([changing it there](systems/editor.md#changing-it-there))
- **Moving people and marks.** In the same view, click someone and drag them across a slope and past a tree. Do they stay under the mouse, and does letting go feel smooth? Raise a camera's mark by the dot over it: is the dot easy to find and grab? Move a mark that two lines share: is the question clear the first time you read it? Do you notice what it says under the picture, and is that enough?
- **Laying out a round.** On a map, right-click a wander node, choose **Where they go next…** and lay three or four corners. Is it plain what it's asking of you?
- **In turn.** In a new conversation, press **+ In turn**, then **+ Choice** twice. Does the card say what it does without the guide?

### In Blender

- **An animation.** Follow [the guide's steps](modding.md#animations) once with a base model: write it out, move a few parts, bring it back. A script has done it in Blender and nobody has by hand, so note where the steps are wrong or don't match the menus.
- **A person or a creature.** The same for [people and creatures](modding.md#people-and-creatures), with anything you like: a box with legs will do. Do the messages as it's brought in make sense?
