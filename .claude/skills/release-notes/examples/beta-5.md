HBHT can now update itself, so this should be the last version you have to download by hand. For players, beta 5 also splits the camera setting in two, stops the A button from skipping attack results in Start Early battles, and fixes some menu bugs. Most of the work since beta 4 went into mod support: mods can now run Lua, script their own boss fights, and add to the base game's conversations and maps without overwriting each other. There's a sample mod and a guide to start from, though editor work hasn't begun yet.

## Automatic updates

HBHT now checks GitHub for a new release when it starts. An update option appears on the title menu.

## Cameras and combat

The combat and trek cameras can now be set to enhanced separately from one another. Start Early combat can now coexist with the original trek camera.

During Start Early, pressing A no longer skips showing you an enemy attack. If you press A again while an attack is happening, it's sped up by 1.5x until your turn.

A bug involving a skill you had at 0 ending up permanently lowered if you took equipment that offered that skill as a bonus was fixed.

## Menus and sound

The trainer's list shows its scroll arrows again. Switching lists while training or after a battle plays the same sound as on the party tab of the pause menu. Moving up and down on the party and world tabs of the pause menu play their sound once now rather than overlapped.

## Lua and scripted fights

Mods can run Lua in response to game events. Scripts can read and change flags, gold, items and character sheets.

Triggers were added to the start and end of combat, each round, each enemy joining, each death, and each blow before it lands. Custom boss fights can be made with triggers, Lua, or both. You can change a blow's damage, heal characters, perform a scripted loss, replace the victory message, or end the battle early. You can also use the same aura effect as the Shadow. The starting goblin ambush and the Shadow's battles use the same system.

## Adding to the base game

Mods can add lines to existing conversations, objects to existing maps, and states to existing animated actors. Each addition is given its own ID, so two mods can add to the same place. Lists can be edited one entry at a time, so adding an effect to a spell doesn't overwrite an effect added by another mod. Most of the time, the game only recalculates the state of the world based on flags when you enter and exit the map (and some other situations), but you can force the game to do so using `world.regate`. Mods can add their own footstep sounds. Stats and skills can be added (long names get truncated with "..."). Mods can't include their own models, animations, textures or sound files (yet!).

## Mod tools

A [modding guide](https://github.com/Aquatakat/hbht/blob/v5/docs/modding.md) has been started (all Claude-written so far) which walks through a [sample mod](https://github.com/Aquatakat/hbht/tree/v5/mods/sample), which adds a trainer with a quest, a bounty paid by a Lua script, and a rebalanced spell. Mods have to be created by hand-editing the JSON at this point, and the format is still likely to change.

The editor can open broken mods and list their problems. The editor's Atlas tab shows which triggers and Lua scripts use a flag, in addition to the conversations and map objects it already showed. A bug that showed NPCs and encounters on the map in the wrong colour was fixed.

## Changes to the mod format

The data format for the base game and for mods is subject to change as tools are built. So far, some values have new units. Light and sound timings are now in ticks (60 per second). Chances aim for fractions between 0 and 1. A bunch of flags that nothing in the game uses have been removed, and some flags that stored the time, weather, and terrain were changed from flags to calls to the engine.
