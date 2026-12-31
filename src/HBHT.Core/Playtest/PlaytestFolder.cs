using System.ComponentModel;
using System.Text.Json;
using HBHT.Plugins;
using HBHT.Plugins.Saves;
using HBHT.Plugins.Updates;

namespace HBHT.Core.Playtest;

/// <summary>
/// The data folder of one play test (docs/systems/runtime.md#a-play-test): the game is started with it as its <see cref="DataPaths.Root"/>, so that whatever it writes, its saves and
/// settings among it, goes there and not to the player's. It holds which plugins to play, with a mod's files as they're being edited, the save to start from and a copy of the player's
/// settings. Whoever made it deletes it once the game has ended.
/// </summary>
public sealed class PlaytestFolder
{
    /// <summary>The file that makes a data folder a play test's.</summary>
    public const string FileName = "playtest.json";

    private const string Prefix = "hbht-play-", StartName = "start" + SaveFile.Extension, LogName = "game.log";

    private readonly Contents _contents;

    /// <param name="Owner">The process that made it, which the game doesn't outlive.</param>
    /// <param name="Plugins">In the order they load.</param>
    /// <param name="Opens">A menu of a mod's own to begin with, or null.</param>
    private sealed record Contents(int Owner, string Name, IReadOnlyList<Listed> Plugins, RecordId? Opens = null);

    /// <param name="Folder">The plugin's own, with its assets.</param>
    /// <param name="Files">The folder in this one with its text files as they're being edited, or null for those in its own.</param>
    /// <param name="Assets">With those, where each of its asset files is, by its name (<see cref="Plugin.Assets"/>).</param>
    private sealed record Listed(string Folder, string? Files = null, IReadOnlyDictionary<string, PluginAsset>? Assets = null);

    private PlaytestFolder(string path, Contents contents) => (Path, _contents) = (path, contents);

    public string Path { get; }

    /// <summary>What's played, for the window's title: the mod's name.</summary>
    public string Name => _contents.Name;

    /// <summary>The process that made it.</summary>
    public int Owner => _contents.Owner;

    /// <summary>Where the game writes its log.</summary>
    public string Log => System.IO.Path.Combine(Path, LogName);

    /// <summary>The game's options: the save to start from, or with none, a new game from its opening; and the menu that comes up first, if any.</summary>
    public IReadOnlyList<string> Options => [.. File.Exists(Start) ? ["--save", Start] : (string[])["--opening", "on"], .. _contents.Opens is { } menu ? ["--open", menu.ToString()] : (string[])[]];

    private string Start => System.IO.Path.Combine(Path, StartName);

    // ---- Making one ------------------------------------------------------------------------------------------------------

    /// <summary>Makes a folder to play some plugins from, in the temporary files.</summary>
    /// <param name="plugins">What's played, all of it: a mod that's being edited as it is now, saved or not (<see cref="Plugin.Files"/>).</param>
    /// <param name="name">What to call it in the window's title, such as the mod's name.</param>
    /// <param name="start">The game to start from, or null for a new one with its opening.</param>
    /// <param name="settings">The player's settings file, which is copied.</param>
    /// <param name="opens">A menu of a mod's own that comes up as the game starts, or null.</param>
    public static PlaytestFolder Make(PluginSet plugins, string name, SaveGame? start, string settings, RecordId? opens = null)
    {
        var path = Directory.CreateTempSubdirectory(Prefix).FullName;
        try
        {
            var listed = new List<Listed>();
            foreach (var plugin in plugins.Plugins)
            {
                var files = plugin.Files is null ? null : $"edited/{plugin.Manifest.Id}";
                foreach (var (at, text) in plugin.Files ?? new Dictionary<string, byte[]>())
                {
                    var file = System.IO.Path.Combine(path, files!, at);
                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
                    File.WriteAllBytes(file, text);
                }
                listed.Add(new Listed(System.IO.Path.GetFullPath(plugin.Directory), files, plugin.Assets));
            }
            var folder = new PlaytestFolder(path, new Contents(Environment.ProcessId, name, listed, opens));
            File.WriteAllText(System.IO.Path.Combine(path, FileName), JsonSerializer.Serialize(folder._contents, PluginJson.Options));
            if (start is not null)
                SaveFile.Write(folder.Start, start);
            var mine = Settings.Load(settings);
            // In a window, so the editor is there behind it, and with no update offered, which would replace the program the editor runs from.
            (mine.Fullscreen, mine.CheckForUpdates) = (false, false);
            mine.Save(System.IO.Path.Combine(path, System.IO.Path.GetFileName(DataPaths.Settings)));
            return folder;
        }
        catch
        {
            TryDelete(path);
            throw;
        }
    }

    // ---- Playing it ------------------------------------------------------------------------------------------------------

    /// <summary>The play test whose folder this is, or null for any other data folder.</summary>
    public static PlaytestFolder? At(string folder)
    {
        var file = System.IO.Path.Combine(folder, FileName);
        return File.Exists(file) ? new PlaytestFolder(folder, JsonSerializer.Deserialize<Contents>(File.ReadAllText(file), PluginJson.Options)
            ?? throw new InvalidDataException($"{file} holds nothing.")) : null;
    }

    /// <summary>The plugins to play, checked as the installed ones are (<see cref="PluginSet.LoadInstalledChecked"/>): these alone, whatever else is installed.</summary>
    public PluginSet LoadPlugins() => PluginSet.LoadChecked([.. _contents.Plugins.Select(p => p.Files is null ? Plugin.Open(p.Folder)
        : Plugin.Open(System.IO.Path.Combine(Path, p.Files)) with { Directory = p.Folder, Files = FilesIn(System.IO.Path.Combine(Path, p.Files)), Assets = p.Assets })]);

    private static Dictionary<string, byte[]> FilesIn(string folder) => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        .ToDictionary(f => System.IO.Path.GetRelativePath(folder, f).Replace(System.IO.Path.DirectorySeparatorChar, '/'), File.ReadAllBytes, StringComparer.OrdinalIgnoreCase);

    // ---- Afterwards ------------------------------------------------------------------------------------------------------

    /// <summary>Deletes it with all that was saved in it. The game has to have ended.</summary>
    public void Delete()
    {
        // Windows lets go of a process's files a moment after it has ended.
        for (var tries = 0; !TryDelete(Path) && tries < 20; tries++)
            Thread.Sleep(50);
    }

    /// <summary>Deletes the folders of makers that ended without doing so, as one that crashed.</summary>
    public static void Sweep()
    {
        foreach (var path in Directory.EnumerateDirectories(System.IO.Path.GetTempPath(), Prefix + "*"))
        {
            try
            {
                if (At(path) is { } left && Installation.WaitForExit(left.Owner, TimeSpan.Zero))
                    TryDelete(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or Win32Exception)
            {
                // Another user's, or one that's being made or deleted now, or whose maker's number is a process's that can't be asked, as Windows gives it to another in time.
            }
        }
    }

    private static bool TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
