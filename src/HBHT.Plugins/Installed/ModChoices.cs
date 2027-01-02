using System.Text.Json;
using HBHT.Plugins.Editing;

namespace HBHT.Plugins.Installed;

/// <summary>
/// What the player chose of the mods in a plugins folder, kept there as <c>mods.json</c> so that no mod's own files change
/// (docs/systems/mods.md#what-the-player-chose): which are off, and the order they load in.
/// </summary>
/// <param name="Order">Plugins' IDs as the player put them. One that isn't here loads after those that are, by its ID, but for the importer's, which load first.</param>
/// <param name="Off">The folders of the mods that are off. By folder, as one whose <c>plugin.json</c> can't be read has to be turned off too.</param>
public sealed record ModChoices(IReadOnlyList<string> Order, IReadOnlyList<string> Off)
{
    public const string FileName = "mods.json";

    public static ModChoices None { get; } = new([], []);

    /// <summary>The choices kept in a plugins folder. With no file, or one that can't be read, there are none: every mod is on.</summary>
    public static ModChoices Read(string pluginsDirectory)
    {
        try
        {
            var path = Path.Combine(pluginsDirectory, FileName);
            if (!File.Exists(path))
                return None;
            var read = JsonSerializer.Deserialize<ModChoices>(File.ReadAllText(path), PluginJson.Options);
            return new ModChoices([.. (read?.Order ?? []).OfType<string>()], [.. (read?.Off ?? []).OfType<string>()]);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            return None;
        }
    }

    public void Write(string pluginsDirectory)
    {
        Directory.CreateDirectory(pluginsDirectory);
        var path = Path.Combine(pluginsDirectory, FileName);
        // Whole or not at all: a file cut short would turn every mod on.
        var partial = path + ".new";
        File.WriteAllText(partial, JsonSerializer.Serialize(this, PluginJson.Options));
        File.Move(partial, path, overwrite: true);
    }

    /// <summary>Whether any mod in a plugins folder is on.</summary>
    public static bool AnyOn(string pluginsDirectory)
    {
        var choices = Read(pluginsDirectory);
        return Directory.Exists(pluginsDirectory) && Directory.EnumerateDirectories(pluginsDirectory).Any(d => !string.Equals(Path.GetFileName(d), BasePlugin.Folder, StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.Combine(d, PluginManifest.FileName)) && choices.IsOn(Path.GetFileName(d)));
    }

    public bool IsOn(string folder) => !Off.Contains(folder, StringComparer.Ordinal);
}
