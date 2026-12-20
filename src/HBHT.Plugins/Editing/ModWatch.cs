using HBHT.Plugins.Records;

namespace HBHT.Plugins.Editing;

/// <summary>
/// Says when something has changed a mod's files and is done: a person in a text editor, the command line, or git checking out another branch. Call <see cref="Look"/> a few times a
/// second, and once it says so, <see cref="ModSession.Refresh"/>.
/// </summary>
/// <remarks>
/// It looks at the files' sizes and times rather than have the system tell of each change. A mod has a few dozen files, so a look costs under a millisecond, and it needs no more than
/// that to come through what a watch on a folder loses track of: the folder renamed, gone and back, or hundreds of files written at once. It's for one thread at a time, which needn't
/// be the session's.
/// </remarks>
/// <param name="directory">The mod's folder, which needn't be there yet.</param>
public sealed class ModWatch(string directory)
{
    // How long a file that was JSON and isn't may be one that's half written, and how long files may go on changing before what's there is told of anyway.
    private static readonly TimeSpan HalfWritten = TimeSpan.FromSeconds(3), Longest = TimeSpan.FromSeconds(6);

    private static readonly string[] Folders = [ModPaths.Records, LuaFiles.Folder, "assets"];

    // As last told of, and as last seen.
    private Dictionary<string, (long Size, DateTime Written)> _told = Stat(directory) ?? [];
    private Dictionary<string, (long Size, DateTime Written)>? _seen;
    private TimeSpan? _since;

    /// <summary>Whether files have changed since it last said so, or was made, and have stopped: two looks running saw the same, and none of them is half written.</summary>
    /// <param name="now">The time, from any beginning.</param>
    public bool Look(TimeSpan now)
    {
        // Something's moving it.
        if (Stat(directory) is not { } files)
            return false;
        if (Same(files, _told))
        {
            (_seen, _since) = (null, null);
            return false;
        }
        _since ??= now;
        var waited = now - _since.Value;
        var rests = _seen is not null && Same(files, _seen);
        _seen = files;
        if (waited < Longest && (!rests || waited < HalfWritten && files.Any(f => !(_told.TryGetValue(f.Key, out var was) && was == f.Value) && IsHalfWritten(f.Key))))
            return false;
        (_told, _seen, _since) = (files, null, null);
        return true;
    }

    private static Dictionary<string, (long, DateTime)>? Stat(string directory)
    {
        var files = new Dictionary<string, (long, DateTime)>(StringComparer.Ordinal);
        try
        {
            Note(new FileInfo(Path.Combine(directory, PluginManifest.FileName)));
            foreach (var folder in Folders.Select(f => new DirectoryInfo(Path.Combine(directory, f))).Where(f => f.Exists))
            {
                foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories))
                    Note(file);
            }
            return files;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        void Note(FileInfo file)
        {
            // What a save writes beside a file, to put in its place, isn't the mod's.
            if (file.Exists && file.Extension != ".tmp")
                files[Path.GetRelativePath(directory, file.FullName).Replace('\\', '/')] = (file.Length, file.LastWriteTimeUtc);
        }
    }

    private static bool Same(Dictionary<string, (long, DateTime)> a, Dictionary<string, (long, DateTime)> b) => a.Count == b.Count && a.All(f => b.TryGetValue(f.Key, out var other) && other == f.Value);

    private bool IsHalfWritten(string file)
    {
        if (file != PluginManifest.FileName && !(ModPaths.IsRecords(file) && file.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
            return false;
        try
        {
            return ModFile.Read(File.ReadAllBytes(Path.Combine(directory, file))).Error is not null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }
}
