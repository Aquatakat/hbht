using System.IO.Compression;
using HBHT.Plugins.Installed;

namespace HBHT.Plugins.Editing;

/// <summary>A mod made into one file to give away (docs/systems/mods.md#packages).</summary>
/// <param name="Path">The file.</param>
/// <param name="Files">How many of the mod's files are in it.</param>
/// <param name="LeftOut">The files in the mod's folder that aren't, as the game has no use for them, by their names from it.</param>
public sealed record ModPackage(string Path, int Files, long Bytes, IReadOnlyList<string> LeftOut)
{
    private static readonly string[] Notes = [".txt", ".md"], NoteNames = ["LICENSE", "LICENCE", "COPYING", "README", "CREDITS", "OFL"];

    /// <summary>What a mod's package is called, <c>my_mod-1.0.0.hbhp</c>.</summary>
    public static string NameFor(PluginManifest mod) =>
        $"{mod.Id}-{string.Concat(mod.Version.Trim().Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' or '+' ? c : '_'))}{ModArchive.Extension}";

    /// <summary>
    /// Writes a mod's package as its folder is, so save it first: its records, Lua and assets, and what it has to read, such as a licence. What else is in its folder, such as a model's
    /// Blender file, is left out and told of. A package that's there already is written over, once the new one is whole.
    /// </summary>
    public static ModPackage Write(string modDirectory, string to)
    {
        var all = Directory.EnumerateFiles(modDirectory, "*", SearchOption.AllDirectories).Select(f => System.IO.Path.GetRelativePath(modDirectory, f).Replace('\\', '/')).Order(StringComparer.Ordinal).ToList();
        var assets = ModPaths.AssetNames(modDirectory).ToHashSet(StringComparer.Ordinal);
        var kept = all.Where(f => !IsHidden(f) && (f == PluginManifest.FileName || assets.Contains(f) || IsNote(f)
            || ModPaths.IsRecords(f) && f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            || f.StartsWith(LuaFiles.Folder + "/", StringComparison.Ordinal) && f.EndsWith(".lua", StringComparison.OrdinalIgnoreCase))).ToList();
        var partial = to + ".part";
        try
        {
            using (var zip = ZipFile.Open(partial, ZipArchiveMode.Create))
            {
                foreach (var file in kept)
                    zip.CreateEntryFromFile(System.IO.Path.Combine(modDirectory, file), file, CompressionLevel.SmallestSize);
            }
            File.Move(partial, to, overwrite: true);
        }
        finally
        {
            File.Delete(partial);
        }
        return new ModPackage(to, kept.Count, new FileInfo(to).Length, [.. all.Except(kept)]);
    }

    private static bool IsNote(string file) => Notes.Contains(System.IO.Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)
        || NoteNames.Contains(System.IO.Path.GetFileName(file), StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether it's in a folder such as <c>.git</c>, or is a file such as <c>.DS_Store</c>.</summary>
    private static bool IsHidden(string file) => file.Split('/').Any(part => part.StartsWith('.'));
}
