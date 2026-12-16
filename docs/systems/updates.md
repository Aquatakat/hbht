# Updates

A release build asks GitHub for the latest release as it starts. If there's a newer one, the title menu offers it under the version line, and choosing it downloads the package for the install and puts it in place. Then HBHT starts again on the new release. It's the port's own: the original, on a cartridge, had none. The user asked for it (Dec 15, 2026), laid out the menu, and chose to keep the release's name in the packaging scripts rather than the game.

## The release's name and number

A release has a **number**, which rises by one each release and is its tag `vN`, and a **name**, "beta 4", which is its title on GitHub less "HBHT ". `tools/package.ps1` writes both into the project before it exports (committed as `0` and `dev`):

- `application/config/version`: the number. Godot gives it to the Windows exe's version resource, which has to be numeric. This is what an install compares.
- `application/config/release`: the name. Godot leaves it alone, and the title menu shows it.

The name comes from `tools/release-name.ps1`, which `package.ps1`, `release-notes.ps1` and the release workflow dot-source ([releases](releases.md#the-releases-name)). A local build without `-Version` is a development build, "dev", which never checks for updates. The runtime reads both through `ProgramUpdates.Number` and `Name` (`HBHT.Views`).

## The check

`ProgramUpdates.Check`, from `Game._Ready`, runs once per run, off the main thread, while the intro cards play. It runs only if all of these hold:

- The build is a release (number above 0).
- The program knows how it was installed ([the packages](#the-packages)).
- The player hasn't turned it off. **Check for Updates** on the title's options main page is the setting (`Settings.CheckForUpdates`, on by default), set off as Rename Character is in a game. A game's own options don't show the row: Rename Character takes that place there.

It asks `GET https://api.github.com/repos/Aquatakat/hbht/releases/latest` (`Release.LatestAsync`) with no sign-in. That allows 60 calls an hour per IP, so it never runs into the limit. The request carries a User-Agent of `HBHT`, which GitHub's API requires, and gives up after 10 s. The latest release is the newest that isn't a draft or a prerelease, so alphas 1 and 2, which were prereleases, never come back. The reply is read by hand with `JsonDocument` (`Release.Parse`), so trimming doesn't touch it.

A release found counts as **newer** (`ProgramUpdates.Newer`) when its tag's number is higher than this build's and it has a package for this install. Anything that goes wrong (no network, the limit, a reply it can't read) is only logged, and the title shows the version line alone.

## The title menu

Under Quit Game, a row's pitch down (19), the version shows dimmed in the load screen's blank grey (160): "HBHT beta 4" (`SystemMenu.Version`, from `IPauseMenuHost.Release`). The cursor passes over it.

When the check finds a newer release, **Update to beta 5** joins the list 13 under the version: a row like the others, but closer to the version line, so the two read as one note set apart from the rows. The menu asks the host each tick (`SystemMenu.NewerRelease`), so Update appears even if the check comes back after the menu is up, for example when the cards were skipped. The list's box grows to take both lines (`SystemTabView.TitleListBox`), and the mouse finds Update where it's drawn.

The pause menu never offers it. Choosing it ends the title at once, as Quit Game does (`PauseExit.Update`, then `Transition.InstallUpdate`). The game saves the settings, and the boot node starts the scene again on the update page (`Boot._updating`).

## The packages

How the program was installed says which package updates it (`Installation.Detect`, `InstallKind`). Each package is found among the release's assets by the end of its name ([releases](releases.md#the-packages)):

| Install | Found by | Package |
| --- | --- | --- |
| Installer | Windows, running from `HBHT` in Program Files, where the MSI puts it and the player has no say | `-windows.msi` |
| Folder | any other folder on Windows: the portable zip's, with or without `portable.txt` | `-windows-portable.zip` |
| Folder | Linux | `-linux-x86_64.tar.gz` |
| None | a development build, or macOS | |

## The update page

`UpdatePage` (in `src/HBHT`, so a game run never loads the editor's assemblies) is laid out like the import page. It shows the new release's changes, the bullets of its notes without their commit links (`Release.Changes`), then starts downloading at once. A folder install downloads into `update/` beside the program; the installer downloads into `%TEMP%\HBHT-update`, as Program Files can't be written to.

`Installation.DownloadAsync` checks the size the release lists and, where GitHub gives one, the asset's SHA-256 (its `digest`, which every package from beta 4 on has). If either differs, nothing is left behind. While downloading, Back cancels and starts the game again. If the update fails, the page says why and offers Try Again, Open the Release Page and Back. A folder install in a folder the program can't write to (a portable zip unpacked into Program Files, say) doesn't try at all: the page says why and offers the release page.

## Replacing the files

- **Windows folder.** Windows won't let a running program's files be overwritten. A running exe and its DLLs can be renamed, but Godot holds `hbht.pck` open, so the running program can't swap itself. The page unpacks the zip into `update/new` and starts the new `hbht.exe --headless --finish-update <old process id>` from there, then quits. That run never shows a window (`Boot.FinishUpdate`). It waits up to a minute for the old program to quit, then runs `Installation.Apply`. Apply sets each of the package's top-level files and folders aside into `update/old`, then copies the new ones into their places. It copies rather than moves because the new program is running from those files. Then it starts the updated `hbht.exe` and quits. The code that puts the update in place is always the new release's, so a later release can fix it.
- **Linux.** A running program's files can be replaced, so the page runs `Apply` itself, moving the new files in, then starts the new `hbht` and quits. The tarball's folder keeps its old name, `HBHT-beta-4`, around the new files.
- **What Apply leaves.** It touches only what the package has. A portable install's `data/` (the import, saves and settings) stays, as do the player's own files, and so does whether `portable.txt` is there. The zip has one, but an install whose player took it away keeps its data in `%LOCALAPPDATA%\HBHT`, and putting it back would hide that data behind a new, empty data folder. The package's data folder (`data_HBHT_windows_x86_64`) replaces the old one whole. If a step fails, what was put in comes out and what was set aside goes back, and the old program starts as it was. The error is in Godot's log (`user://logs`).
- **The installer.** The program can't wait for the MSI itself, since the MSI replaces it. The page starts a command prompt with no window, then quits. The prompt waits two seconds (`ping`) for the program to quit and runs `start /wait msiexec /i <msi> /passive`: the progress bar alone, and the UAC prompt, as the MSI installs per machine. Then, if the install succeeded (`if not errorlevel 1`), the prompt starts `Program Files\HBHT\hbht.exe`, unelevated, as the prompt is. The MSI's major upgrade replaces the old release ([releases](releases.md#windows)). Exit code 3010 (installed, restart needed) doesn't start it. `start /wait` hands the prompt msiexec's exit code, which `&&` wouldn't see (it sees only that `start` ran), so the check is `if not errorlevel 1`.
- **Cleaning up.** As the next run starts, the boot node deletes `update/` beside the program and `%TEMP%\HBHT-update` (`Installation.CleanUp`). Anything a closing program still holds is deleted on a later start.

The downloads come from HttpClient, so Windows marks none of them as from the internet, and SmartScreen doesn't warn about the update as it can about a first download.

## Checked, and what's left

The library's rules are tested (`UpdatesTests`): reading the release and its notes (the generated list and the user's own prose under a rule), the package for each install, the download's checks, unpacking, what `Apply` keeps and replaces, and cleaning up. The title menu's rows are tested in `TitleMenuTests`.

The Windows folder update was run on Dec 15, 2026, from a portable package of this tree built as release 3. It found GitHub's beta 4 and offered it, and Update downloaded the zip, checked it against GitHub's size and digest, unpacked it, and started its program to finish. Beta 4 predates the finishing step, so that step was run on its own, from a copy of release 3 staged in `update/new`. It replaced the files, kept a file of the player's, and started the updated program, which cleared `update/` as it started.

Releases before beta 5 have no updater, so their players update by hand once. The first full update is beta 5 to beta 6. The MSI's update and Linux's haven't been run yet ([user checks](../user-checks.md)).
