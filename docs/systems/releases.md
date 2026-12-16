# Releases and packages

HBHT ships as one program, `hbht`, the Godot project `src/HBHT`, which is the game and the editor ([one program](#one-program)), with `hbht-editor` beside it to start it as the editor, and no game content: players import their own ROM on first run. `tools/package.ps1` builds the packages for the machine it runs on, and the release workflow (`.github/workflows/release.yml`) runs it on Windows and Linux and publishes the result as a numbered beta release.

## The packages

| Package | File | Data folder |
| --- | --- | --- |
| Windows installer | `HBHT-beta-N-windows.msi` | `%LOCALAPPDATA%\HBHT` |
| Windows portable | `HBHT-beta-N-windows-portable.zip` | beside the executables (`portable.txt`) |
| Linux | `HBHT-beta-N-linux-x86_64.tar.gz` | `~/.local/share/HBHT` |

On Windows and Linux everything is in one folder, as Godot's .NET export lays it out, with `hbht-editor` beside it:

```
hbht(.exe)   hbht.pck   data_HBHT_<platform>_x86_64/
hbht-editor(.exe)
LICENSE   README.md   portable.txt (the portable zip only)
```

`<platform>` is `windows` or `linuxbsd`. The executable finds the PCK with its own name, and its .NET assemblies and runtime in the data folder named after its assembly, `HBHT`. The Windows zip has the files at its root (Explorer's Extract All makes the folder); the Linux tarball has them in a folder `HBHT-beta-N/`. `hbht-editor` finds `hbht`, and the program `portable.txt`, by these names, so they don't change.

## One program

Until Dec 13, 2026 the game and the editor were two Godot projects exported as two programs, and the game started the editor for its first run and quit, and the editor's Play started the game again. They shared the engine and nearly everything in their .NET data folders, so each package held two copies: on Windows a 43 MB executable and a data folder of about 50 MB each. The user had them made one program, which took the Windows folder from 184 MB to 96, the portable zip from 77.8 MB to 40.8 and the MSI from 51.4 to 32.0 (the commit before and after, packaged on the same machine with HBHT's template). Linux's tarball gains less, as the packaging script hard-linked the editor's copies to the game's, which tar stores once. What it is:

- **`src/HBHT` is the one Godot project,** with `project.godot`, the export presets and `Main.tscn`, whose `Boot` node starts one of three ways: the game; the editor, given `--edit`; or, with no current import (`BasePlugin.Diagnose`), the editor's import page alone in the game's window, whose **Play** starts the game in the same window by reloading the scene, which brings `Boot` back to decide again ([runtime](runtime.md#with-no-import)). The editor takes its own window size and title, "HBHT Editor", 1600 × 900 or the screen's usable area if that's smaller.
- **The game and the editor are class libraries,** `src/HBHT.Game` and `src/HBHT.Editor`, made like the views library ([ADR 0022](../adr/0022-views-library.md)): Godot's SDK for its source generators, without script paths, as `Boot` makes `Game` and `Editor` by code. The project references both. `HBHT.Game` still doesn't reference `HBHT.Rom` ([ADR 0001](../adr/0001-importer-owns-the-rom.md)); the editor does.
- **A game run loads only the game.** Each of `Boot`'s starts is a method of its own, and .NET loads an assembly when code naming it is first compiled, so the game's run has `HBHT`, `HBHT.Game`, `HBHT.Views`, `HBHT.Core` and `HBHT.Plugins` and never the editor's or `HBHT.Rom` (checked by listing the loaded assemblies in a run).
- **What the two projects set apart is now one project's:** the renderer the player chose (`user://renderer.cfg`, [ADR 0038](../adr/0038-the-renderer-is-the-players-choice.md)) and Godot's physics interpolation, which were the game's, and the larger global shader variable buffer, which was the editor's, for a whole map set's instance uniforms ([editor](editor.md)). The editor turns physics interpolation off on its own node. The buffer costs the game its memory only; Godot uploads the parts that change.
- **`hbht-editor`** is there so the editor has a file and a shortcut of its own. On Windows it's a 1.4 MB program, `src/HBHT.EditorLauncher`, published ahead of time (NativeAOT) so it needs no .NET of its own, with the logo and "HBHT Editor" in its version resource; on Linux a shell script, `packaging/linux/hbht-editor`, kept LF by `.gitattributes`. Each starts `hbht --edit --rendering-method forward_plus` beside it with its own arguments after, and the Windows one waits and ends with its exit code. Forward+ whatever the player chose for the game, as the editor did as a program of its own: it keeps linear light (N64 material's `RspLighting` without `OnScreenFramebuffer`), and Compatibility hands the 3D image to the screen as it is ([rendering](rendering.md#the-renderers)), so the editor draws dark there. `hbht --edit` alone follows the player's renderer.
- **`--edit`** and not `--editor`, which is Godot's own option and in development opens Godot's editor. The command line's parser (`CommandLine.Parse`) takes an option without a value, `--edit` among them, when another option or nothing follows it.

Releases 1 and 2 were alphas, "HBHT alpha N", published as prereleases; from 3 on they're betas, "HBHT beta N", published as full releases. The number carries on rather than starting again, as the MSI's upgrade needs it to rise.

### The release's name

"beta N" is written once, in `tools/release-name.ps1` (`$ReleaseStage`), which `package.ps1`, `release-notes.ps1` and the workflow dot-source. It names the packages (`Get-ReleaseFileStem`: `HBHT-beta-N-…`), titles the release on GitHub ("HBHT beta N") and starts the notes ("A beta of HBHT", while the stage is `beta`). `package.ps1` also writes it into the project as `config/release`, beside the number in `config/version`, so the game's title menu shows "HBHT beta N", and an older install offers "Update to beta N" from the release's title ([updates](updates.md#the-releases-name-and-number)). To call the releases something else, change `$ReleaseStage` before running the workflow; with none they're "vN". The number never changes with the name, and it's what an install compares to know a release is newer.

Every package is built with Godot's **release** templates, so `OS.IsDebugBuild()` is false in it, which is what keeps the debug keys out of a player's hands. The exports don't embed the PCK and have no console wrapper.

### The .NET runtime

Godot's .NET export publishes the project self-contained, so its data folder holds a whole .NET runtime of its own. The project imports `src/Godot.Export.props`, which trims it (`PublishTrimmed`, `TrimMode` partial): the framework's assemblies lose what neither app reaches, and those nothing reaches go, while ours and GodotSharp, which aren't marked trimmable, are kept whole, so reflection over them still works. That took each Windows data folder (there were two then, [one program](#one-program)) from 85 MB to 24, and the Windows packages from 158 MB (zip) and 120 (MSI) to 99.5 and 70; an import made by the trimmed editor is byte for byte the dev build's. Trimming turns two things off by default that the apps need, and the props turn them back on:

- **Native hosting** (`_EnableConsumingManagedCodeFromNativeHosting`): Godot starts .NET through hostfxr's `load_assembly_and_get_function_pointer`, which fails without it.
- **System.Text.Json's reflection** (`JsonSerializerIsReflectionEnabledByDefault`), which reads and writes the plugins and saves.

The trim warnings are about our own assemblies' reflection, which partial trimming leaves alone, so they're suppressed (`TreatWarningsAsErrors` would fail the export on them). After publishing, the props delete what only a debugger or a crash dump uses (the DAC `mscordaccore`, `mscordbi`, `createdump`, the PDB writer `Microsoft.DiaSymReader.Native`) and HTTP/3's `msquic.dll`, which trimming turns off: about 7 MB a platform. It keeps `HBHT.Plugins.xml` (1 MB, about 150 KB zipped), the records' doc comments, which publishing copies beside the assembly as a referenced project's documentation file: the editor's record pages and the JSON Schema read the fields' descriptions from it ([plugins](plugins.md#the-json-schema)), and without it they have none.

**ReadyToRun.** The export is published ReadyToRun (`PublishReadyToRun`): each assembly carries precompiled code beside its IL, so a battle's first ticks don't wait on the JIT ([runtime](runtime.md#how-the-core-is-built)). Trimming rewrites the framework's assemblies without the precompiled code the runtime pack ships them with (28 of the 34 `System.*` the game keeps have it in the pack, 27.5 MB; trimmed, 4.7 MB with none), so without this the packages JIT-compiled the framework as well as ours. Godot's export publishes with the runtime identifier, so crossgen runs. GodotSharp's is in too, 9 MB an app, the most of any assembly, on the user's word (Dec 6): start-up into a battle was no quicker with it, and what it saves a battle is unmeasured, but each binding the game calls is otherwise compiled at its first call, on the main thread, which a slower machine pays more for. Measured on Windows, the game's data folder against the trimmed one before:

| Variant | Ours (HBHT.*) | GodotSharp | Framework | Portable zip | Unpacked | MSI |
| --- | --- | --- | --- | --- | --- | --- |
| None (before) | 4.4 MB | 5.7 | 4.7 | 53.0 MB | 135.3 | 34.6 |
| Ours only | 11.6 | 5.7 | 4.7 | 60.9 | 151.0 | 39.0 |
| Ours and the framework | 11.6 | 5.7 | 11.6 | 67.7 | 164.8 | 44.2 |
| **Everything (shipped)** | 11.6 | 14.8 | 11.6 | 74.0 | 183.0 | 46.6 |
| Composite, everything | 42.6 (one 38 MB `HBHT.Game.r2r.dll`) | 5.7 | 4.9 | 88.4 | 218.4 | 66.3 |

The editor's own assemblies are 1.0 MB larger, 2.4 with it. Every variant exported, and the game started into a battle and the editor ran. From launch to the screenshot of a battle (`--battle aidyn:mapobject/0/F09/3 --screenshot`), three runs each, 6.1 to 6.5 s before, 5.5 to 5.7 with ours and the framework, 5.5 shipped, 5.9 composite. No command line times a battle's ticks in a package, so the hitch is the CLI's (cold, a session's first battle: 4 to 10 ticks past 16.7 ms under the JIT, 1 to 3 with ReadyToRun, 0 to 2 composite), whose JIT run had the framework's code precompiled as the packages before didn't. **Composite** isn't on: over the trimmed set it's larger, not smaller, than the rest (crossgen compiles the generics it sees across the whole image), for one or two ticks fewer. The exports' runtimeconfig carries `CallCountingDelayMs` 0, and the game's `JitReport` says it took. Crossgen for Linux on the `ubuntu-latest` runner is untested (NuGet fetches the Linux crossgen package; it should be the same).

What's left is mostly the engine, HBHT's own template ([the engine](#the-engine)).

### The engine

Both executables are HBHT's own build of the pinned Godot's .NET release template, made from its source for size: `tools/godot-template.ps1` builds it the first time it's wanted, with the SCons options in `tools/godot-template/hbht.py` and the build profile `tools/godot-template/hbht.gdbuild`, and keeps it in `.tools/godot-template/<key>/`, where the key hashes the pin, the two profiles and the script, so changing any of them builds it again. On Windows it's 44.5 MB against the stock template's 109.5, and the packages went from 99.5 MB (zip) and 70.4 (MSI) to 54.8 and 36.0. On Linux it's 33.2 MB against 73.7, and the tarball went from 42.4 MB to 26.2 (built and packaged in an Ubuntu container, as the runner will). What it changes:

- **`optimize=size` and full LTO**, under `production=yes`, without debug symbols.
- **The modules neither app uses** are off: GDScript, Jolt and Godot's own physics, navigation, OpenXR and the other XR, CSG and GridMap, the audio codecs (Ogg, Vorbis, MP3, Theora, interactive music), the image formats bar PNG, WebP and SVG, the network ones (mbedTLS, ENet, WebSocket, WebRTC, UPnP, multiplayer), Embree's raycast, regex, noise, visual shaders, ZIP and the texture compressors. Kept: mono, glTF (actors and chunks are glTF), FreeType and the advanced text server, SVG (the default theme's icons), WebP (the icon's import), glslang (Vulkan's shaders), meshoptimizer, bcdec, and astcenc, which ANGLE's library links against.
- **The build profile** leaves 260 classes unregistered, so the linker drops them: the 2D nodes, the 3D nodes nothing makes (particles, GI, fog, occluders, paths, sprites, the skeleton modifiers and IK), AnimationTree and its nodes, the audio effects, the tile sets, and a few controls (RichTextLabel, CodeEdit, ColorPicker, MenuBar and some others). It keeps everything either app names in its code and the classes Godot makes itself for those: the glTF loader's Skeleton3D, BoneAttachment3D and lights, Tree's TextEdit, FileDialog's MenuButton, the scroll bars. Godot's Engine Compilation Configuration editor can't see this: both apps make their nodes in C#, not in scenes. The list came from the types the assemblies refer to in GodotSharp (System.Reflection.Metadata over `HBHT.Game`, `HBHT.Views` and `HBHT.Editor`; `HBHT`'s boot node came after, and the check below covers it) and the engine's own `memnew` of the candidates; it saved 5 MB.
- **No Direct3D 12 and no WinRT.** Godot uses Vulkan on Windows and falls back to Direct3D 12 only where Vulkan fails; without it the fallback is Compatibility, which the game supports (it draws no decals, which the shadows are, [rendering](rendering.md#the-renderers)). D3D12 with its Mesa NIR cost 9.5 MB. WinRT is HDR output, the emoji picker and text-to-speech, which neither app uses, and needs a newer Windows SDK than Visual Studio 2019's.
- **ANGLE and AccessKit** stay, as in Godot's own builds, fetched by Godot's scripts from Godot's releases: ANGLE for Compatibility on the GPUs Godot sends to it, AccessKit for screen readers over the editor's controls. SDL stays for gamepads.

**What can't go:** GodotSharp looks up every method of a class in the class's static constructor, the first time the class is used, so a template missing one method fails the whole class. Godot's `disable_physics_3d`, `disable_navigation_3d` and `disable_xr` (and their 2D twins) take methods off classes the apps use (`Viewport.set_physics_object_picking`, `MeshInstance3D.create_trimesh_collision`, `RenderingServer.viewport_set_use_xr`), and the editor failed at its first `Viewport`. So only the modules behind them go, and the servers are Godot's dummies; both projects say so (`physics/2d/physics_engine` and `physics/3d/physics_engine` are `"Dummy"`), which keeps Godot from warning at every start.

**The checks.** Each template is checked as it's built (`Test-GodotTemplate`): the bind check, `tools/godot-template/bindcheck`, a .NET project exported with the new template and run headless, runs the static constructor of every GodotSharp class the template registers (524) and fails on any method it can't bind. It also lists the classes the template lacks, by their C# names, in `missing-classes.txt` beside it, and `tools/package.ps1` fails an export whose own assemblies refer to any of them (`Assert-GodotClassesInTemplate`), so an app that starts using a class the profile or a module took out stops the package rather than a player's game. To use one, take it out of `hbht.gdbuild`, or turn its module back on in `hbht.py`.

Checked on Windows against the stock template, both exported from the same tree: an import by the new editor (`--rom … --import 1`, into a scratch `HBHT_DATA`) is byte for byte the installed one and the CLI's (6,944 files); trek, a battle and the editor's map-set and actor pages draw; and deterministic movies match the stock template's frame for frame, all 180 of a battle under Forward+ and all 120 under Compatibility. A cut-scene's (script 0x0365) differ in 83 of 240 frames by one level in 255 on a few thousand pixels at most, which the stock template doesn't against itself: Godot's Windows templates are built with MinGW GCC 15 and HBHT's with MSVC, whose floating point rounds otherwise.

The other variants built on Windows: the `disable_*` options instead of the modules, 46.6 MB (41.6 with the profile), which GodotSharp can't bind; the fallback text server instead of the advanced one, 2 MB less, which shapes no right-to-left or complex scripts in the editor's file paths and fields; Direct3D 12, 9.5 MB more.

On Linux, in the container, the template bound as on Windows, both apps exported with it, and the game (a battle) and the editor ran headless, logging what the stock template's did (one shader error of the headless renderer).

Building it needs Python 3 and the platform's toolchain: Visual Studio 2019 16.11 or later with C++ on Windows; on Linux, Godot's buildroot toolchain, which the script fetches: the 2023.08 one, which Godot's 4.7.2 templates were built with, so the template needs glibc 2.28 as the stock one does (Godot's 2026.05 toolchain needs 2.34). On the user's 32-thread machine a Windows build takes 2 to 4 minutes. `tools/package.ps1 -StockTemplate` exports with Godot's stock template instead, on a machine without the toolchain.

### Windows

The **MSI** (`packaging/windows/HBHT.wxs`, WiX 6.0.2 from the repository's tool manifest, `dotnet-tools.json`) installs per machine into `Program Files\HBHT`, with Start menu shortcuts "HBHT" and "HBHT Editor" and the icon in Add/Remove Programs. Its one page shows the license (WixUI_Minimal). The `UpgradeCode` is fixed and the package has a `MajorUpgrade`, so installing a newer release replaces the old one, and an older one refuses. The installer never writes the player's data folder, so uninstalling leaves the imported game, saves and settings where they are. The shortcuts' component is kept by a per-user registry value (`HKCU\Software\Aquatakat\HBHT`), which Windows Installer's checks ICE43 and ICE57 require of a shortcut; the package passes `wix msi validate`.

The **portable zip** is the same folder with `portable.txt` beside the executables, which tells HBHT to keep its data in that folder.

The executables carry the logo (`assets/branding/hbht.ico`) and version resources: product name "HBHT" or "HBHT Editor", company and copyright Aquatakat, file and product version `N.0.0.0`. Neither package is signed, so SmartScreen may warn on the first run ("More info", then "Run anyway").

### Linux

A **tar.gz** of the folder, which keeps the executable bits; players unpack it anywhere and run `hbht`, or `hbht-editor` for the editor. The executables need the libraries any Godot 4 game does (Vulkan or OpenGL drivers, X11 or Wayland, ALSA or PulseAudio). Not AppImage, whose one entry point would leave the editor to `--edit`, nor Flatpak, which needs a manifest, a runtime and a repository, and sandboxes the paths the importer reads ROMs from.

### macOS

Not built. Alphas 1 and 2 had a disk image, exported with Godot's stock template, but nobody has ever opened it, as nobody here can test on a Mac, and no player has asked for one. Bringing it back is for when someone does. Commit c949cbc is the last with all of it: `New-MacPackage` in `tools/package.ps1`, the macOS branch of `Build-GodotTemplate` and `Test-GodotTemplate` in `tools/godot-template.ps1`, the bind check's macOS preset, the macOS runner in both workflows, the release notes' line and this section as it was. The export presets still have their macOS preset (universal, ad-hoc signed, with the .NET JIT's entitlements), the project imports ETC2/ASTC for it, and `tools/godot-pin.ps1` still fetches Godot for macOS and keeps the stock `macos.zip`, so the program runs on a Mac in development. Since the program became one ([one program](#one-program)), a disk image would hold one bundle, `HBHT.app`; the editor would want a second, small bundle that runs it with `--edit`, or a shortcut, which is unsettled.

What was learnt, for whoever takes it up:

- **The package.** A disk image (`hdiutil`, ULMO, which opens from macOS 10.15) with `HBHT.app` and `HBHT Editor.app`, which then had to stay side by side, and a link to Applications. Each bundle has its PCK and two data folders, `data_<assembly>_macos_arm64` and `_x86_64`, in `Contents/Resources`. Godot names a bundle's executable and PCK after the project, so the script renamed them to `hbht` and `hbht-editor`, with `CFBundleExecutable`, and signed each bundle again ad hoc (`codesign --force --deep --sign -`), since the rename breaks Godot's signature and Apple silicon runs nothing unsigned.
- **Gatekeeper.** With no Developer ID the apps aren't notarized: a player opens one, chooses Done, then **Open Anyway** in System Settings, Privacy & Security, for each app, or clears the quarantine with `xattr -dr com.apple.quarantine` on both. Run quarantined, from the disk image or Downloads, macOS runs each from a random read-only copy (App Translocation), where the game couldn't find the editor beside it for the first run; one program has no need to.
- **HBHT's template.** On GitHub's `macos-latest` it built: arm64 and x86_64, each about 6 to 8 minutes, MoltenVK linked in (`use_volk=no`, as Godot's own template does) from the Vulkan SDK Godot's script installs, joined with `lipo` into the bundle Godot's `macos.zip` holds. The bind check then exported (universal, ad-hoc signed) but was killed at launch, exit 137 with no output, twice: once without the JIT entitlements and once with them, so they weren't the cause, and it's unsettled. `codesign -dvv --entitlements -` on the exported bundle, and the system log's reason for the kill, would be the next things to look at. The stock universal template is 170.6 MB, and no stock export was ever run there either, so it may be killed the same way.
## Building locally

```powershell
tools/package.ps1 -Version 7     # the packages for this machine, as release 7
tools/package.ps1                # as release 0
```

The script:

1. Fetches the pinned Godot editor and the .NET export templates into `.tools/godot/` (`tools/godot-pin.ps1`, which `tools/godot.ps1` shares), each checked against the SHA-512 in the release's `SHA512-SUMS.txt`. The templates come as one 1.2 GB `.tpz` of every platform; only the four desktop release files are kept, in the self-contained editor's `editor_data/export_templates/4.7.2.stable.mono/`.
2. Builds HBHT's template for this platform, if `.tools/godot-template/` doesn't have it yet, and checks it ([the engine](#the-engine)): the source tarball from the same release, checked against the same sums, is unpacked into `.tools/godot-build/`, with SCons in a virtual environment there. `-StockTemplate` skips this and exports with the stock template; `-Template <file>` exports with that one.
3. Puts in place what the project's export needs and takes it away after: `config/version="N"` in `project.godot` (committed as `"0"`), which Godot gives to the Windows version resources, and `config/release`, the release's name (committed as `"dev"`, [the release's name](#the-releases-name)); copies of `assets/branding/hbht.ico` and `hbht.icns` as `icon.ico` and `icon.icns`, which the presets name (gitignored, and excluded from the PCK); and `HBHT.sln`, which Godot's .NET export refuses to run without, though it publishes the `.csproj` (the repository's solution is `HBHT.slnx`). `icon.png`, the project's `config/icon`, is a committed copy of `assets/branding/logo.png`, refreshed if they differ. With HBHT's template, the preset's `custom_template/release` names it for the run.
4. Imports and exports the project headless with its preset (`--export-release`). Godot exits 0 from a failed .NET export, so the script fails on any `ERROR:` line, and keeps Godot's output in `out/packages/work-<platform>/logs/`. It then fails if the export's assemblies use a class the template lacks.
5. Puts `hbht-editor` beside it: on Windows it publishes `src/HBHT.EditorLauncher` for `win-x64` with the release's number as its version (the ahead-of-time compiler links with Visual Studio's C++ tools, which it finds with `vswhere`, which the script puts on the path), and on Linux it copies the script.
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

Only the last job can write to the repository (`contents: write`); the rest read. The actions are GitHub's own, pinned to major versions.

To try the notes without a release: `tools/release-notes.ps1 -Version 2 -Previous HEAD~5 -RepositoryUrl https://github.com/Aquatakat/hbht`.

## Not done yet

- macOS isn't built ([macOS](#macos)); it's for when a player asks.
- Nothing is signed with a certificate: no Authenticode on Windows, which needs a paid certificate and secrets in the workflow.
- Linux is x86_64 only, and Windows x86_64 only; Godot has arm64 templates for both.
