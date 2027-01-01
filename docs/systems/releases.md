# Releases and packages

HBHT ships as one program, `hbht`, the Godot project `src/HBHT`, which is the game and the editor ([one program](#one-program)), with `hbht-editor` beside it to start it as the editor and `hbht-cli`, [the command line](#the-command-line), and no game content: players import their own ROM on first run. `tools/package.ps1` builds the packages for the machine it runs on, and the release workflow (`.github/workflows/release.yml`) runs it on Windows and Linux and publishes the result as a numbered beta release.

## The packages

| Package | File | Data folder |
| --- | --- | --- |
| Windows installer | `HBHT-beta-N-windows.msi` | `%LOCALAPPDATA%\HBHT` |
| Windows portable | `HBHT-beta-N-windows-portable.zip` | beside the executables (`portable.txt`) |
| Linux | `HBHT-beta-N-linux-x86_64.tar.gz` | `~/.local/share/HBHT` |

On Windows and Linux everything is in one folder, as Godot's .NET export lays it out, with `hbht-editor` beside it:

```
hbht(.exe)   hbht.pck   data_HBHT_<platform>_x86_64/
hbht-editor(.exe)   hbht-cli(.exe)
LICENSE   README.md   THIRD-PARTY-NOTICES.txt   portable.txt (the portable zip only)
```

`THIRD-PARTY-NOTICES.txt` has the licences of the libraries that HBHT is made with, which ask to be passed on with it: add one there as it's added to a project that ships. `<platform>` is `windows` or `linuxbsd`. The executable finds the PCK with its own name, and its .NET assemblies and runtime in the data folder named after its assembly, `HBHT`. The Windows zip has the files at its root (Explorer's Extract All makes the folder); the Linux tarball has them in a folder `HBHT-beta-N/`. `hbht-editor` finds `hbht`, and the program `portable.txt`, by these names, so they don't change.

## One program

The game and the editor are one Godot project, exported as one program, since they share the engine and nearly all of the .NET data folder.

- **`src/HBHT` is the one Godot project,** with `project.godot`, the export presets and `Main.tscn`, whose `Boot` node starts one of three ways: the game; the editor, given `--edit`; or, with no current import (`BasePlugin.Diagnose`), the editor's import page alone in the game's window, whose **Play** starts the game in the same window by reloading the scene, which brings `Boot` back to decide again ([runtime](runtime.md#with-no-import)). The editor takes its own window size, title and icon.
- **The game and the editor are class libraries,** `src/HBHT.Game` and `src/HBHT.Editor`, made like the views library ([ADR 0022](../adr/0022-views-library.md)): Godot's SDK for its source generators, without script paths, as `Boot` makes `Game` and `Editor` by code. `HBHT.Game` doesn't reference `HBHT.Rom` ([ADR 0001](../adr/0001-importer-owns-the-rom.md)); the editor does.
- **A game run loads only the game.** Each of `Boot`'s starts is a method of its own, and .NET loads an assembly when code naming it is first compiled, so the game's run never loads the editor's assemblies or `HBHT.Rom`. Keep it so: a game path that names an editor type loads them.
- **The project's settings serve both.** The raised global shader variable buffer is the editor's, for a whole map set's instance uniforms ([editor](editor.md)), and costs the game only its memory; Godot uploads the parts that change. The editor turns physics interpolation off on its own node.
- **`hbht-editor`** is there so the editor has a file and a shortcut of its own: on Windows a small NativeAOT program, `src/HBHT.EditorLauncher`, so it needs no .NET of its own; on Linux a shell script, `packaging/linux/hbht-editor`, kept LF by `.gitattributes`. Each starts `hbht --edit --rendering-method forward_plus` beside it with its own arguments after. Forward+ whatever the player chose for the game, as the editor keeps linear light and Compatibility hands the 3D image to the screen as it is ([rendering](rendering.md#the-renderers)), so the editor draws dark there. `hbht --edit` alone follows the player's renderer.
- **`--edit`** and not `--editor`, which is Godot's own option and in development opens Godot's editor. The command line's parser (`CommandLine.Parse`) takes an option without a value, `--edit` among them, when another option or nothing follows it.

The release number carries on across the alphas and betas rather than starting again, as the MSI's upgrade needs it to rise.

## The icons

The game and the editor each have an icon, drawn in `assets/branding` and made into the files in `src/HBHT` by `tools/icons.py` ([branding](../../assets/branding/README.md)). Under 32 pixels an icon is a drawing of its own, without the letters.

- **The files'.** `hbht.exe` and the installer have `icon.ico`, which the export preset and `package.ps1` name, and `hbht-editor.exe`, whose Start menu shortcut shows it, has `editor.ico`.
- **The window's.** The editor runs in `hbht.exe`, so its window would have the game's. `Boot` puts each one's own on it (`WindowIcon`). On Windows that hands the window the `.ico`'s frames at the two sizes it asks for at the display's scale, as Godot's own ways (`SetIcon` and `SetNativeIcon`) have Windows stretch one picture to both, which shows. So both `.ico` files are in the Windows PCK (the preset's `include_filter`). Elsewhere it's the PNG.
- **Until `Boot` runs,** the window has the project's `config/icon`, the game's `icon.png`, the editor's too.

## The command line

`hbht-cli` (`src/HBHT.Cli`) is in every package, beside the program, so that an author with only the package, and an AI beside them, can [work on a mod by command](../modding-by-command.md). It isn't `hbht`, in development either, as that's the game.

It runs on the .NET runtime the program brings. `src/HBHT` references it in an export alone, so its assembly and what it uses of the framework go in the data folder, kept through trimming (`TrimmerRootAssembly`), with the runtime's settings it needs (`hbht-cli.runtimeconfig.json`). `tools/package.ps1` (`Move-CommandLine`) puts the small program that .NET makes to start it beside `hbht`, with the path of its assembly, which that program holds, changed to one through the data folder; then runs it. It adds 1.1 MB to the folder and half that to a download, where one with a runtime of its own would add some 70. It's a console program, which the game, having no console on Windows, couldn't be. It finds a portable install's data as the program does, by the folder it's beside.

The installer doesn't put it on the path: `"C:\Program Files\HBHT\hbht-cli.exe" mod help` starts it.

## The release's name

"beta N" is written once, in `tools/release-name.ps1` (`$ReleaseStage`), which `package.ps1`, `release-notes.ps1` and the workflow dot-source. It names the packages (`Get-ReleaseFileStem`: `HBHT-beta-N-…`), titles the release on GitHub ("HBHT beta N") and starts the notes ("A beta of HBHT", while the stage is `beta`). `package.ps1` also writes it into the project as `config/release`, beside the number in `config/version`, so the game's title menu shows "HBHT beta N", and an older install offers "Update to beta N" from the release's title ([updates](updates.md#the-releases-name-and-number)). To call the releases something else, change `$ReleaseStage` before running the workflow; with none they're "vN". The number never changes with the name, and it's what an install compares to know a release is newer.

Every package is built with Godot's **release** templates, so `OS.IsDebugBuild()` is false in it, which is what keeps the debug keys out of a player's hands. The exports don't embed the PCK and have no console wrapper.

## The .NET runtime

Godot's .NET export publishes the project self-contained, so its data folder holds a whole .NET runtime of its own. The project imports `src/Godot.Export.props`, which trims it (`PublishTrimmed`, `TrimMode` partial): the framework's assemblies lose what the program doesn't reach, while ours and GodotSharp, which aren't marked trimmable, are kept whole, so reflection over them still works. Trimming turns two things off by default that the program needs, and the props turn them back on:

- **Native hosting** (`_EnableConsumingManagedCodeFromNativeHosting`): Godot starts .NET through hostfxr's `load_assembly_and_get_function_pointer`, which fails without it.
- **System.Text.Json's reflection** (`JsonSerializerIsReflectionEnabledByDefault`), which reads and writes the plugins and saves.

The trim warnings are about our own assemblies' reflection, which partial trimming leaves alone, so they're suppressed (`TreatWarningsAsErrors` would fail the export on them). After publishing, the props delete what only a debugger or a crash dump uses (the DAC `mscordaccore`, `mscordbi`, `createdump`, the PDB writer `Microsoft.DiaSymReader.Native`) and HTTP/3's `msquic.dll`, which trimming turns off. It keeps `HBHT.Plugins.xml`, the records' doc comments, which publishing copies beside the assembly: the editor's record pages and the JSON Schema read the fields' descriptions from it ([plugins](plugins.md#the-json-schema)), and without it they have none.

Two kinds of mistake show only in a package, so run one after work on the editor:

- **The framework has no more than what's reached by code.** A member looked up by its name may not be there: a number type's `MinValue` isn't.
- **A Godot object can be collected during a call on it.** GodotSharp doesn't hold it for the call, and in optimized code a local is dead after its last use, so a collection on another thread frees it under Godot, which crashes. Where its last use is a long call, as `GltfDocument.GenerateScene` is in `GlbFile.Load`, a `GC.KeepAlive` after it holds it. A debug build keeps its locals to the method's end and never does this.

**ReadyToRun.** The export is published ReadyToRun (`PublishReadyToRun`), every assembly, GodotSharp's included, the owner's choice: each carries precompiled code beside its IL, so a battle's first ticks don't wait on the JIT ([runtime](runtime.md#how-the-core-is-built)). Trimming rewrites the framework's assemblies without the precompiled code the runtime pack ships them with, so without it the packages JIT the framework as well as ours. **Composite** isn't on: over the trimmed set it's larger, not smaller, for a tick or two fewer. The exports' runtimeconfig carries `CallCountingDelayMs` 0, and the game's `JitReport` says it took. Crossgen for Linux on the `ubuntu-latest` runner is untested (NuGet fetches the Linux crossgen package; it should be the same).

## The engine

Both executables are HBHT's own build of the pinned Godot's .NET release template, made from its source for size, under half the stock template's: `tools/godot-template.ps1` builds it the first time it's wanted, with the SCons options in `tools/godot-template/hbht.py` and the build profile `tools/godot-template/hbht.gdbuild`, and keeps it in `.tools/godot-template/<key>/`, where the key hashes the pin, the two profiles and the script, so changing any of them builds it again. What it changes:

- **`optimize=size` and full LTO**, under `production=yes`, without debug symbols.
- **The modules neither the game nor the editor uses** are off (`hbht.py` lists them). Kept, as the program needs them: mono, glTF (actors and chunks are glTF), FreeType and the advanced text server, SVG (the default theme's icons), WebP (the icon's import), glslang (Vulkan's shaders), meshoptimizer, bcdec, and astcenc, which ANGLE's library links against.
- **The build profile** leaves the classes nothing makes unregistered, so the linker drops them. It keeps everything the program names in its code and the classes Godot makes itself for those (the glTF loader's Skeleton3D, BoneAttachment3D and lights, Tree's TextEdit, FileDialog's MenuButton, the scroll bars). Godot's Engine Compilation Configuration editor can't see this, as the program makes its nodes in C#, not in scenes.
- **No Direct3D 12 and no WinRT.** Godot uses Vulkan on Windows and falls back to Direct3D 12 only where Vulkan fails; without it the fallback is Compatibility, which the game supports (it draws no decals, which the shadows are, [rendering](rendering.md#the-renderers)). WinRT is HDR output, the emoji picker and text-to-speech, which the program doesn't use, and needs a newer Windows SDK than Visual Studio 2019's.
- **ANGLE and AccessKit** stay, as in Godot's own builds, fetched by Godot's scripts from Godot's releases: ANGLE for Compatibility on the GPUs Godot sends to it, AccessKit for screen readers over the editor's controls. SDL stays for gamepads.

**What can't go:** GodotSharp looks up every method of a class in the class's static constructor, the first time the class is used, so a template missing one method fails the whole class. Godot's `disable_physics_3d`, `disable_navigation_3d` and `disable_xr` (and their 2D twins) take methods off classes the program uses (`Viewport.set_physics_object_picking`, `MeshInstance3D.create_trimesh_collision`, `RenderingServer.viewport_set_use_xr`). So only the modules behind them go, and the servers are Godot's dummies; the project says so (`physics/2d/physics_engine` and `physics/3d/physics_engine` are `"Dummy"`), which keeps Godot from warning at every start.

**The checks.** Each template is checked as it's built (`Test-GodotTemplate`): the bind check, `tools/godot-template/bindcheck`, a .NET project exported with the new template and run headless, runs the static constructor of every GodotSharp class the template registers and fails on any method it can't bind. It also lists the classes the template lacks, by their C# names, in `missing-classes.txt` beside it, and `tools/package.ps1` fails an export whose own assemblies refer to any of them (`Assert-GodotClassesInTemplate`), so a program that starts using a class the profile or a module took out stops the package rather than a player's game. To use one, take it out of `hbht.gdbuild`, or turn its module back on in `hbht.py`.

**Movies differ from the stock template's by a level.** Godot's Windows templates are built with MinGW GCC and HBHT's with MSVC, whose floating point rounds otherwise: a cut-scene's deterministic movie differs from the stock template's by one level in 255 on a few pixels of some frames. Compare movies made with the same template.

Building it needs Python 3 and the platform's toolchain: Visual Studio 2019 16.11 or later with C++ on Windows; on Linux, Godot's buildroot toolchain, which the script fetches: the 2023.08 one, which Godot's 4.7.2 templates were built with, so the template needs glibc 2.28 as the stock one does (Godot's 2026.05 toolchain needs 2.34). `tools/package.ps1 -StockTemplate` exports with Godot's stock template instead, on a machine without the toolchain.

## Windows

The **MSI** (`packaging/windows/HBHT.wxs`, WiX 6.0.2 from the repository's tool manifest, `dotnet-tools.json`) installs per machine into `Program Files\HBHT`, with Start menu shortcuts "HBHT" and "HBHT Editor" and the icon in Add/Remove Programs. Its one page shows the license (WixUI_Minimal). The `UpgradeCode` is fixed and the package has a `MajorUpgrade`, so installing a newer release replaces the old one, and an older one refuses. The installer never writes the player's data folder, so uninstalling leaves the imported game, saves and settings where they are. The shortcuts' component is kept by a per-user registry value (`HKCU\Software\Aquatakat\HBHT`), which Windows Installer's checks ICE43 and ICE57 require of a shortcut; the package passes `wix msi validate`.

The **portable zip** is the same folder with `portable.txt` beside the executables, which tells HBHT to keep its data in that folder.

The executables carry their [icons](#the-icons) and version resources. Neither package is signed, so SmartScreen may warn on the first run ("More info", then "Run anyway").

## Linux

A **tar.gz** of the folder, which keeps the executable bits; players unpack it anywhere and run `hbht`, or `hbht-editor` for the editor. The executables need the libraries any Godot 4 game does (Vulkan or OpenGL drivers, X11 or Wayland, ALSA or PulseAudio). Not AppImage, whose one entry point would leave the editor to `--edit`, nor Flatpak, which needs a manifest, a runtime and a repository, and sandboxes the paths the importer reads ROMs from.

## macOS

Not built, as nobody here can test on a Mac and no player has asked for one. Commit c949cbc is the last with all of it: `New-MacPackage` in `tools/package.ps1`, the macOS branch of `Build-GodotTemplate` and `Test-GodotTemplate` in `tools/godot-template.ps1`, the bind check's macOS preset, the macOS runner in both workflows, the release notes' line and this section as it was. The export presets still have their macOS preset (universal, ad-hoc signed, with the .NET JIT's entitlements), the project imports ETC2/ASTC for it, and `tools/godot-pin.ps1` still fetches Godot for macOS, so the program runs on a Mac in development. A disk image would now hold one bundle, `HBHT.app`; the editor would want a second, small bundle that runs it with `--edit`, or a shortcut, which is unsettled.

For whoever takes it up:

- **The bundle.** Godot names a bundle's executable and PCK after the project, and renaming them breaks Godot's signature, so a renamed bundle has to be signed again ad hoc (`codesign --force --deep --sign -`): Apple silicon runs nothing unsigned.
- **Gatekeeper.** With no Developer ID the app isn't notarized: a player opens it, then **Open Anyway** in System Settings, Privacy & Security, or clears the quarantine with `xattr -dr com.apple.quarantine`. Run quarantined, macOS runs it from a random read-only copy (App Translocation).
- **Unsettled:** HBHT's template built on GitHub's `macos-latest` (MoltenVK linked in, `use_volk=no`, arm64 and x86_64 joined with `lipo`), but the bind check's export was killed at launch, exit 137 with no output, with the JIT entitlements and without. `codesign -dvv --entitlements -` on the exported bundle, and the system log's reason for the kill, are the next things to look at. No stock export was run there either, so it may be killed the same way.

## Building locally

```powershell
tools/package.ps1 -Version 7     # the packages for this machine, as release 7
tools/package.ps1                # as release 0
```

The script:

1. Fetches the pinned Godot editor and the .NET export templates into `.tools/godot/` (`tools/godot-pin.ps1`, which `tools/godot.ps1` shares), checked against the release's SHA-512 sums.
2. Builds HBHT's template for this platform, if `.tools/godot-template/` doesn't have it yet, and checks it ([the engine](#the-engine)). `-StockTemplate` skips this and exports with the stock template; `-Template <file>` exports with that one.
3. Puts in place what the project's export needs and takes it away after: `config/version="N"` in `project.godot` (committed as `"0"`), which Godot gives to the Windows version resources, and `config/release`, the release's name (committed as `"dev"`, [the release's name](#the-releases-name)); and `HBHT.sln`, which Godot's .NET export refuses to run without, though it publishes the `.csproj` (the repository's solution is `HBHT.slnx`). With HBHT's template, the preset's `custom_template/release` names it for the run.
4. Imports and exports the project headless with its preset (`--export-release`). Godot exits 0 from a failed .NET export, so the script fails on any `ERROR:` line, and keeps Godot's output in `out/packages/work-<platform>/logs/`. It then fails if the export's assemblies use a class the template lacks.
5. Puts `hbht-cli` beside it, and `hbht-editor`: on Windows it publishes `src/HBHT.EditorLauncher` (NativeAOT, which links with Visual Studio's C++ tools), and on Linux it copies the script.
6. Lays out the folder in `out/packages/work-<platform>/` and writes the packages to `out/packages/`.

`-Version` is at most 255, an MSI's highest major version. The MSI's `ProductVersion` is `N.0.0` (Windows Installer compares only the first three fields), the executables' `N.0.0.0`.

The export presets (`src/HBHT/export_presets.cfg`, committed) hold nothing machine-specific: no export path, no signing identity. If the Godot editor's Export dialog is opened it writes them back with every option spelled out, which is harmless. A universal or arm64 macOS export requires ETC2/ASTC texture import, so the project turns it on; neither imports any VRAM-compressed texture, so it changes nothing else.

## The release workflow

Run **Release** by hand from the repository's Actions tab (`workflow_dispatch`). It:

1. Picks the number: one more than the highest tag `v<number>`, or 1 with none. Two runs never overlap (`concurrency: release`).
2. Runs `dotnet test` on Windows. The real-data tests skip, as CI has no ROMs.
3. Builds HBHT's template on each runner with **Godot template** (`.github/workflows/godot-template.yml`), unless the Actions cache has it: the cache key hashes the pin, the two profiles and `tools/godot-template.ps1`, as the script's own key does. A build takes up to four hours before it's given up on. Run **Godot template** by hand to build ahead of a release after changing any of them. GitHub drops a cache entry nobody has read for a week, so a release more than a week after the last builds the templates again.
4. Runs `tools/package.ps1 -Version N` on `windows-latest` and `ubuntu-latest`, with .NET from `global.json`, `.tools/godot` cached by the hash of `tools/godot-pin.ps1` and the template restored from the cache (the job fails without it), and uploads the packages (and Godot's logs, if it fails).
5. Writes the description with `tools/release-notes.ps1`: what to download and how to open it, then one bullet per commit since the previous `v*` tag, newest first, each the first sentence of its message (cut at 280 characters) with a link to the commit, at most 100, and a link to the full comparison. The first release, with no tag before it, says so and links the history instead.
6. Creates the release `vN`, "HBHT beta N", on the commit the workflow ran on, with the three packages attached (`gh release create`, which makes the tag). Installs from beta 5 on find it there and offer to update to it ([updates](updates.md)), so its title and its packages' names are what they read.

The user replaces step 5's list of commits with a written changelog, under a `---`, which is where the update page starts reading ([updates](updates.md#the-update-page)). The `release-notes` skill (`.claude/skills/release-notes`) drafts it.

Only the last job can write to the repository (`contents: write`); the rest read. The actions are GitHub's own, pinned to major versions.

To try the notes without a release: `tools/release-notes.ps1 -Version 2 -Previous HEAD~5 -RepositoryUrl https://github.com/Aquatakat/hbht`.

## Not done yet

- `hbht-cli` hasn't been started from a Linux package. It's made as on Windows, and the script runs it once and stops if it doesn't answer.
- macOS isn't built ([macOS](#macos)); it's for when a player asks.
- Nothing is signed with a certificate: no Authenticode on Windows, which needs a paid certificate and secrets in the workflow.
- Linux is x86_64 only, and Windows x86_64 only; Godot has arm64 templates for both.
