namespace HBHT.Plugins;

/// <summary>
/// A plugin's <c>plugin.json</c> (ADR 0005). Its ID is also the namespace its records live in.
/// </summary>
/// <param name="Dependencies">Plugins that must be loaded, and load, before this one.</param>
/// <param name="LoadAfter">Plugins this one loads after when they're present.</param>
/// <param name="Import">Set on what the importer writes, the base plugin and its two mods (<see cref="ImporterMods"/>): what it was made from.</param>
/// <param name="Author">Who made it, as they'd be called, for players.</param>
/// <param name="Description">What it does, in a sentence or two, for players.</param>
public sealed record PluginManifest(
    string Id,
    string Name,
    string Version,
    IReadOnlyList<string>? Dependencies = null,
    IReadOnlyList<string>? LoadAfter = null,
    ImportInfo? Import = null,
    string? Author = null,
    string? Description = null)
{
    public const string FileName = "plugin.json";
}

/// <summary>
/// Where <c>aidyn.base</c> came from (ADR 0001). The runtime re-imports when the importer's
/// <see cref="BasePlugin.ImporterVersion"/> or the ROM changes.
/// </summary>
/// <param name="Rom">The ROM's SHA-1.</param>
/// <param name="RomVersion">The version's name, or for an edited ROM, a ROM hack, the name of the version it was made from.</param>
/// <param name="Options">The player's choices for the import. An import without them, before they were recorded, had the defaults.</param>
/// <param name="Edits">
/// For an edited ROM, the parts of it that differ from <paramref name="RomVersion"/>'s (the ROM's <c>RomParts</c>, such as
/// <c>db/Items</c> or <c>code</c>, docs/formats/rom.md#edited-roms); null for the version itself.
/// </param>
public sealed record ImportInfo(int Importer, string Rom, string RomVersion, ImportOptions? Options = null, IReadOnlyList<string>? Edits = null)
{
    /// <summary>The version's name, with ", edited" for an edited ROM.</summary>
    public string Describe() => Edits is null ? RomVersion : RomVersion + ", edited";
}

/// <summary>
/// The player's choices for an import, which the base plugin's manifest records (<see cref="ImportInfo.Options"/>), so the editor
/// and a re-import can tell.
/// </summary>
/// <param name="FixMushroom">
/// Have the bugfix mod move the Roog Cave's mushroom out of the passage's neck
/// (docs/systems/importer.md#the-players-choices). Without it, the mushroom stands where the ROM has it.
/// </param>
/// <param name="WeldSeams">
/// Join the seams where the scenery's meshes miss each other by a hair, which the console shows as dashes of sky
/// (docs/systems/rendering.md#seams-between-meshes). Without it, the meshes are where the ROM has them.
/// </param>
/// <param name="BugfixMod">
/// Have the other fixes in the bugfix mod, which goes beside the base plugin (docs/systems/bugfix-mod.md). With neither these nor the mushroom's, there's no mod, and one an earlier import wrote is taken away.
/// </param>
/// <param name="RestoredMod">
/// Have the restored content, scenes the original has and never plays, as a mod beside the base plugin (docs/systems/restored-mod.md). Without it there's none, and one an earlier import wrote is taken away.
/// </param>
public sealed record ImportOptions(bool FixMushroom = true, bool WeldSeams = true, bool BugfixMod = true, bool RestoredMod = true)
{
    public static ImportOptions Default { get; } = new();
}

/// <summary>
/// The mods the importer writes beside the base plugin from the same ROM, as they move the game's own lines about: the bug fixes (docs/systems/bugfix-mod.md) and the restored content
/// (docs/systems/restored-mod.md). Each goes without the other.
/// </summary>
public static class ImporterMods
{
    /// <summary>Their IDs, which are their folders' names too.</summary>
    public const string Fixes = "fixes", Restored = "restored";

    /// <summary>Both, in the order they load.</summary>
    public static IReadOnlyList<string> All { get; } = [Fixes, Restored];

    /// <summary>Where one goes for a base plugin at <paramref name="baseDirectory"/>: beside it.</summary>
    public static string DirectoryFor(string baseDirectory, string id) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(baseDirectory))!, id);

    /// <summary>Whether what's at <paramref name="directory"/> is the importer's to replace: it's the one it wrote, or there's nothing there.</summary>
    public static bool IsOurs(string directory)
    {
        if (!Directory.Exists(directory))
            return true;
        try
        {
            return Plugin.Open(directory).Manifest.Import is not null;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

/// <summary>The base game's plugin, which the importer writes from the user's ROM.</summary>
public static class BasePlugin
{
    /// <summary>The folder it's imported to, under <see cref="DataPaths.Plugins"/>.</summary>
    public const string Folder = "aidyn.base";

    /// <summary>
    /// Raised whenever the importer's output changes, so an existing import is redone:
    /// <see cref="Diagnose"/> refuses a base plugin another version wrote. Branches made in parallel
    /// each raise it, so renumber on merge; the commit says what changed.
    /// </summary>
    public const int ImporterVersion = 131;

    /// <summary>
    /// What's wrong with the imported base plugin under <paramref name="pluginsDirectory"/>, worded for the player, or null if
    /// it's there and the current importer wrote it: it hasn't been imported, or it was imported by another importer, so
    /// it's to be imported again. It reads only the base plugin's manifest. The runtime, the CLI and the editor all go by this.
    /// </summary>
    public static string? Diagnose(string pluginsDirectory)
    {
        var directory = Path.Combine(pluginsDirectory, Folder);
        if (!File.Exists(Path.Combine(directory, PluginManifest.FileName)))
            return $"The game hasn't been imported. Run: hbht-cli import <rom>\n(looked in {directory})";
        ImportInfo? import;
        try
        {
            import = Plugin.Open(directory).Manifest.Import;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            return $"The import can't be read ({e.Message}). Run: hbht-cli import <rom>";
        }
        return import?.Importer == ImporterVersion
            ? null
            : $"The import is out of date (imported by importer {import?.Importer.ToString() ?? "unknown"}, now {ImporterVersion}). Run: hbht-cli import <rom>";
    }

    /// <summary>Whether there's a base plugin under <paramref name="pluginsDirectory"/>, current or not.</summary>
    public static bool IsImported(string pluginsDirectory) => File.Exists(Path.Combine(pluginsDirectory, Folder, PluginManifest.FileName));

    /// <summary>What the base plugin under <paramref name="pluginsDirectory"/> was imported from, or null if there's none to read.</summary>
    public static ImportInfo? ImportOf(string pluginsDirectory)
    {
        if (!IsImported(pluginsDirectory))
            return null;
        try
        {
            return Plugin.Open(Path.Combine(pluginsDirectory, Folder)).Manifest.Import;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Throws an <see cref="IOException"/> with <see cref="Diagnose"/>'s words if the base plugin isn't there and current.</summary>
    public static void Require(string pluginsDirectory)
    {
        if (Diagnose(pluginsDirectory) is { } problem)
            throw new IOException(problem);
    }
}

/// <summary>
/// Where the importer writes and the runtime reads, outside the repository: the data folder (<see cref="Root"/>), with the plugins,
/// the saves and the settings.
/// </summary>
public static class DataPaths
{
    /// <summary>The environment variable that sets the data folder outright, which tests, tools and development use.</summary>
    public const string Variable = "HBHT_DATA";

    /// <summary>The file beside a portable install's executables that keeps its data beside them.</summary>
    public const string PortableMarker = "portable.txt";

    /// <summary>The data folder's name in a portable install's folder, and in the local application data folder.</summary>
    public const string PortableFolder = "data", InstalledFolder = "HBHT";

    private static string? _appFolder;

    /// <summary>
    /// The folder the exported program runs from, which its boot node hands in first thing (<c>AppFolder.Use</c>), so a portable
    /// install is found. The CLI, the tests and the program in development never set it.
    /// </summary>
    public static void UseAppFolder(string? folder) => _appFolder = folder;

    /// <summary>
    /// The data folder: <c>HBHT_DATA</c> if set; else a portable install's <c>data</c> beside the executables, when the app folder
    /// holds <c>portable.txt</c> or already holds an import there (<c>data/plugins/aidyn.base</c>); else <c>HBHT</c> in the local
    /// application data folder (<c>%LOCALAPPDATA%</c> on Windows, <c>~/.local/share</c> on Linux).
    /// </summary>
    public static string Root => Resolve(Environment.GetEnvironmentVariable(Variable), _appFolder,
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    /// <summary><see cref="Root"/>'s rule over what it reads: the variable's value, the app folder and the local application data folder.</summary>
    public static string Resolve(string? variable, string? appFolder, string localApplicationData)
    {
        if (variable is { Length: > 0 })
            return variable;
        if (appFolder is { Length: > 0 })
        {
            var portable = Path.Combine(appFolder, PortableFolder);
            if (File.Exists(Path.Combine(appFolder, PortableMarker)) || Directory.Exists(Path.Combine(portable, "plugins", BasePlugin.Folder)))
                return portable;
        }
        return Path.Combine(localApplicationData, InstalledFolder);
    }

    /// <summary>
    /// The ROM the editor's import page last imported from, a path on one line, which it offers again: beside the plugins folder
    /// it imported into, so in the data folder for the data folder's own.
    /// </summary>
    public static string LastRomFor(string pluginsDirectory) => Path.Combine(Beside(pluginsDirectory), "rom.txt");

    /// <summary>The folder a plugins folder is in, where what's kept about it goes: the data folder, for the data folder's own.</summary>
    public static string Beside(string pluginsDirectory) => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(pluginsDirectory))) ?? pluginsDirectory;

    public static string Plugins => Path.Combine(Root, "plugins");

    public static string Base => Path.Combine(Plugins, BasePlugin.Folder);

    /// <summary>Where saved games go (<see cref="Saves.SaveGame"/>).</summary>
    public static string Saves => Path.Combine(Root, "saves");

    /// <summary>The player's settings: volumes, graphics and fidelity (<c>HBHT.Core.Settings</c>).</summary>
    public static string Settings => Path.Combine(Root, "settings.json");
}
