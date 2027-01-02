# Mods installed: on and off, the order, and packages

A player's side of mods: which are on, the order they load in, installing one from a file and taking one away. What a mod is made of and how it merges is in [plugins](plugins.md), and making one in [the editor](editor.md).

**The words.** A **mod** is what a player has and what the program calls it everywhere they look. **Plugin** is the format, which the imported game, `aidyn.base`, is in too: every mod is a plugin, and the game's own isn't a mod.

| What | Where |
| --- | --- |
| The player's choices, `mods.json` | `ModChoices` (`HBHT.Plugins/Installed`) |
| Turning on and off, moving, installing, removing | `ModLibrary` |
| Reading and unpacking a package | `ModArchive` |
| Making one | `ModPackage` (`HBHT.Plugins/Editing`) |
| The mods page | `ModsPage` (`src/HBHT`), in a `PageFrame`, in `PageStyle`'s look (Views) |
| By command | `hbht-cli mod list`, `on`, `off`, `order`, `install`, `uninstall`, `package` (`ModTool.Installed`) |

`ModLibraryTests` has the rules, and `ModCommandTests` the commands.

## What the player chose

`plugins/mods.json` has it, so that no mod's own files change: `off`, the folders of the mods that are off, and `order`, the IDs in the order the player put them. With no file, or one that can't be read, every mod is on.

- **What's off isn't opened at all** (`PluginSet.LoadInstalledWithProblems`), so a mod whose `plugin.json` can't be read can be turned off too, which is why `off` has folders rather than IDs. The runtime, the CLI and the editor with no mod open all go by it. A mod that's open in the editor, and what it needs, are loaded whether they're on or off, and so is a play test.
- **The order** is the player's as far as `dependencies` and `loadAfter` let it be (`PluginSet.LoadOrder`). A mod the file doesn't have goes after those it does, by its ID, but for the importer's, which go first. Of two mods that set the same field, the later has its way.
- **Turning one off turns off those that need it**, and turning one on turns on those it needs. Both say which. Turned back on, a mod doesn't bring back those that went off with it.
- **The importer's mods**, [the fixes](bugfix-mod.md) and [the restored content](restored-mod.md), can be turned off but not removed, as importing again would bring them back. An import leaves what's off as it is.

## The mods page

The boot node shows it in the game's place, as it does the import and update pages, in three cases:

- **Mods on the title's list** (`SystemItem.Mods`, above Quit Game, for a host with `ITitleHost.HasModsPage`): `PauseExit.Mods`, `Transition.ShowMods`, then `Game.Mods`. Back goes to the title at its logo.
- **The game couldn't start with mods on** (`Game._Ready`). Nothing on the page needs the mods loaded, so it's where a broken one is found and turned off. A run with `--screenshot` says what's wrong and ends instead, as scripts go by that.
- **`--mods`, or `--install <file>`**, which Windows starts the program with for a `.hbhp` that's opened. It asks before it installs that.

**Each change is kept as it's made.** Behind the page, `ModsPage.CheckAsync` loads what's on as the game would, and each mod's problems are shown in its row. With any, Back is off and a button turns off the mods that have them. Leaving with other mods than it came with has the game load its plugins again (`Game.ForgetPlugins`, with the sounds), so nothing restarts. What else is kept about plugins is kept by their `PluginSet`, and goes with it.

**With a controller** everything works but the system's file window, in whose place the page offers any archive in the plugins folder whose version isn't installed. Godot's own menu actions have no A and B, which `PageFrame` adds. Left and right are set for each row, as Godot's own search goes to other rows. A question is asked in the page's place, not in a window over it, so the focus can't leave it. The user tried it with a controller at the PC, and how it feels and its size are right (Jan 1, 2027). It hasn't been seen on a television.

What's removed or replaced goes to the Recycle Bin. By command it's deleted.

`--pad DpadDown,A` with `--screenshot` presses a controller's buttons first, by Godot's names for them. A real controller's presses reach a run that's out of sight too, so have nobody play meanwhile.

## The look

`PageStyle` has the colours and fonts of the site (`site/index.html`), Marcellus and Alegreya Sans, for the import, update and mods pages. The fonts are in the Views' assembly, and their licence, the OFL, in `THIRD-PARTY-NOTICES.txt`. `PageFrame` makes a page larger in a window taller than 960, for a large screen.

## Packages

A `.hbhp` ("Hoo Boy, Here's a Plugin") is a zip of a mod's folder. A `.zip` installs as well.

- **Made by** File > Package the mod… in the editor, which saves first, and `hbht-cli mod package`. Neither packages a mod with problems. It has `plugin.json`, the records, the Lua, the assets by their extensions, and any `.txt`, `.md` or licence. The rest, such as a `.blend` or a `.git`, is left out and named.
- **Read from** the top of the zip, or from the one folder in it that holds everything, as GitHub's are. Two mods in one are refused.
- **Refused:** the base game's own ID, the importer's mods and anything with an `import`, as those are made from a ROM; a name that leaves the folder or that Windows can't have; and more than 4 GB or 50,000 files.
- **Unpacked** in `plugins/.installing`, which the loader doesn't take for a mod, and moved in place whole. A mod that's replaced is set aside until then, and comes back if it can't be.
- **Opened from Windows** after the MSI's install, which registers `.hbhp` (`packaging/windows/HBHT.wxs`). The portable zip and Linux don't.

`plugin.json`'s `author` and `description` are for the page. Both may be left out.

## A save made with a mod that isn't on

Loading one leaves out what came from the mod, and the next save over it loses that for good. The load screen asks first, the port's (`SaveMenu.WithoutMods`), by the save's `plugins`. It gives the mod's ID, as a save has no name for it. The importer's mods count too.

## What's left

- Mods can't be changed in the middle of a game. It would be a save, a load of the plugins and a load of the save, which doesn't work from a cut-scene or a battle, and needs an answer for a player who's standing in a map the mod added.
- The editor doesn't say that a mod is off.
