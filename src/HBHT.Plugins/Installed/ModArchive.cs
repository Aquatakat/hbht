using System.IO.Compression;
using System.Text.Json;
using HBHT.Plugins.Editing;

namespace HBHT.Plugins.Installed;

/// <summary>
/// A mod in one file, to give to someone: a zip, which HBHT's own packages are too under the name <c>.hbhp</c>, "Hoo Boy, Here's a Plugin"
/// (docs/systems/mods.md#packages). Its <c>plugin.json</c> is at the top, or in the one folder that holds everything, as a zip made by hand or by GitHub has it.
/// </summary>
/// <param name="Path">The file.</param>
/// <param name="Manifest">What the mod in it says of itself.</param>
/// <param name="Inside">The folder in the archive that the mod is in, with a slash after it, or nothing.</param>
public sealed record ModArchive(string Path, PluginManifest Manifest, string Inside)
{
    /// <summary>The name of HBHT's own packages, which Windows opens with it.</summary>
    public const string Extension = ".hbhp";

    /// <summary>The most an archive may unpack to, so that a small one made to fill a disk doesn't.</summary>
    internal const long MostBytes = 4L << 30;
    internal const int MostFiles = 50_000;
    private const int MostManifest = 1 << 20;

    /// <summary>Whether a file is one by its name.</summary>
    public static bool IsNamedOne(string path) => System.IO.Path.GetExtension(path).ToLowerInvariant() is Extension or ".zip";

    /// <summary>Reads what mod an archive has, without unpacking it. One that has none, or one that can't be installed, is a <see cref="ModEditException"/>.</summary>
    public static ModArchive Open(string path)
    {
        using var zip = OpenZip(path);
        var (manifest, inside) = ReadManifest(zip, path);
        return new ModArchive(path, manifest, inside);
    }

    private static ZipArchive OpenZip(string path)
    {
        try
        {
            return ZipFile.OpenRead(path);
        }
        catch (InvalidDataException e)
        {
            throw new ModEditException($"{System.IO.Path.GetFileName(path)} isn't a zip, or it's damaged. Download it again.", e);
        }
    }

    private static (PluginManifest Manifest, string Inside) ReadManifest(ZipArchive zip, string path)
    {
        var file = System.IO.Path.GetFileName(path);
        var manifests = zip.Entries.Select(e => (Entry: e, Name: NameOf(e))).Where(e => !IsSystems(e.Name) && e.Name.Split('/')[^1] == PluginManifest.FileName)
            .GroupBy(e => e.Name.Count(c => c == '/')).OrderBy(g => g.Key).FirstOrDefault()?.ToList();
        if (manifests is null)
            throw new ModEditException($"There's no mod in {file}: it has no {PluginManifest.FileName}.");
        if (manifests.Count > 1)
            throw new ModEditException($"There are {manifests.Count} mods in {file}. Unpack it, and install each on its own.");
        var (entry, name) = manifests[0];
        if (entry.Length > MostManifest)
            throw new ModEditException($"The {PluginManifest.FileName} in {file} is too large to be one.");
        PluginManifest manifest;
        try
        {
            using var stream = entry.Open();
            using var text = new MemoryStream();
            CopyAtMost(stream, text, MostManifest, file);
            manifest = Plugin.ReadManifest(PluginJson.WithoutMark(text.ToArray()));
        }
        catch (Exception e) when (e is JsonException or InvalidDataException)
        {
            throw new ModEditException($"The mod in {file} can't be installed, as its {PluginManifest.FileName} can't be read: {e.Message}", e);
        }
        if (manifest.Import is not null || manifest.Id == RecordId.BaseNamespace || ImporterMods.All.Contains(manifest.Id))
            throw new ModEditException($"{file} has the game's own content in it, which HBHT takes only from your ROM.");
        if (ModPaths.IsReserved(manifest.Id))
            throw new ModEditException($"The mod in {file} can't be installed: Windows can't have a folder called {manifest.Id}.");
        return (manifest, name[..^PluginManifest.FileName.Length]);
    }

    /// <summary>Unpacks the mod into a folder that isn't there yet. What's in the archive beside the mod's folder is left.</summary>
    internal void Unpack(string into)
    {
        using var zip = OpenZip(Path);
        var root = System.IO.Path.GetFullPath(into) + System.IO.Path.DirectorySeparatorChar;
        var (left, files) = (MostBytes, 0);
        foreach (var entry in zip.Entries)
        {
            var name = NameOf(entry);
            if (!name.StartsWith(Inside, StringComparison.Ordinal) || name.EndsWith('/') || IsSystems(name))
                continue;
            name = name[Inside.Length..];
            if (++files > MostFiles)
                throw new ModEditException($"{System.IO.Path.GetFileName(Path)} has too many files in it to be a mod.");
            // A name can climb out of the folder, or be one that Windows takes for something else.
            if (name.Split('/').Any(part => part.Length == 0 || part is "." or ".." || part.EndsWith('.') || part.EndsWith(' ') || part.Any(c => c < ' ' || "<>:\"|?*".Contains(c)) || ModPaths.IsReserved(part)))
                throw new ModEditException($"The mod can't be installed, as \"{name}\" in it can't be a file's name on every system.");
            var target = System.IO.Path.GetFullPath(System.IO.Path.Combine(root, name));
            if (!target.StartsWith(root, StringComparison.Ordinal))
                throw new ModEditException($"The mod can't be installed, as \"{name}\" in it is outside its folder.");
            if (File.Exists(target))
                throw new ModEditException($"The mod can't be installed, as \"{name}\" is in it twice.");
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
            try
            {
                using var from = entry.Open();
                using var to = new FileStream(target, FileMode.CreateNew);
                left -= CopyAtMost(from, to, left, System.IO.Path.GetFileName(Path));
            }
            catch (InvalidDataException e)
            {
                throw new ModEditException($"{System.IO.Path.GetFileName(Path)} is damaged: \"{name}\" can't be unpacked. Download it again.", e);
            }
        }
    }

    private static long CopyAtMost(Stream from, Stream to, long most, string file)
    {
        var (buffer, done) = (new byte[81920], 0L);
        while (from.Read(buffer) is > 0 and var read)
        {
            if ((done += read) > most)
                throw new ModEditException($"{file} unpacks to more than a mod can be.");
            to.Write(buffer, 0, read);
        }
        return done;
    }

    /// <summary>An entry's name with forward slashes, which some programs write the other way.</summary>
    private static string NameOf(ZipArchiveEntry entry) => entry.FullName.Replace('\\', '/');

    /// <summary>What a Mac puts in every zip it makes.</summary>
    private static bool IsSystems(string name) => name.StartsWith("__MACOSX/", StringComparison.Ordinal) || name.EndsWith(".DS_Store", StringComparison.Ordinal);
}
