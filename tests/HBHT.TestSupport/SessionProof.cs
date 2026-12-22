using HBHT.Plugins;
using HBHT.Plugins.Editing;
using Xunit;

namespace HBHT.TestSupport;

/// <summary>
/// What a <see cref="ModSession"/> must come to after any edits: the plugins as they'd load once the mod is saved, the catalog that would be built
/// over them, and the problems a whole check would find.
/// </summary>
public static class SessionProof
{
    /// <summary>Writes a mod as it's being edited into a folder of its own, its ID's name in <paramref name="folder"/>, and returns that.</summary>
    public static string Write(Plugin mod, string folder)
    {
        var directory = Path.Combine(folder, mod.Manifest.Id);
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
        foreach (var (file, text) in mod.Files!)
        {
            var path = Path.Combine(directory, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, text);
        }
        foreach (var (file, asset) in mod.Assets!)
        {
            var path = Path.Combine(directory, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(asset.Path, path);
        }
        return directory;
    }

    /// <summary>The plugins beneath a mod and the mod as it is now, written to a folder and all loaded from the disk.</summary>
    public static PluginSet Saved(ModProject mod, string folder) =>
        PluginSet.LoadWithProblems([.. mod.Beneath.Plugins.Select(p => p.Directory), Write(mod.Snapshot(), folder)]);

    /// <summary>Holds two sets to be the same but for where their plugins are: every record, what set each field and where, and what loading left out.</summary>
    public static void Same(PluginSet saved, PluginSet held)
    {
        Assert.Equal(saved.LoadProblems.Select(p => $"{p.Plugin} {p}"), held.LoadProblems.Select(p => $"{p.Plugin} {p}"));
        Assert.Equal(saved.Plugins.Select(p => p.Manifest.Id), held.Plugins.Select(p => p.Manifest.Id));
        Assert.Equal(saved.Ids.Select(i => i.ToString()).Order(StringComparer.Ordinal), held.Ids.Select(i => i.ToString()).Order(StringComparer.Ordinal));
        foreach (var id in saved.Ids.Where(i => saved.Sources(i).Count > 0 || held.Sources(i).Count > 0))
        {
            Assert.Equal(saved.GetJson(id)!.ToJsonString(), held.GetJson(id)!.ToJsonString());
            Assert.Equal(saved.DefinedBy(id), held.DefinedBy(id));
            Assert.Equal(Sources(saved, id), Sources(held, id));
            foreach (var path in saved.Sources(id).SelectMany(s => s.Paths).Append("").Distinct())
                Assert.Equal(saved.Setters(id, path), held.Setters(id, path));
        }
        Assert.Equal(Conflicts(saved), Conflicts(held));
        Assert.Equal(Assets(saved), Assets(held));

        static IEnumerable<string> Assets(PluginSet set) =>
            set.Assets().OrderBy(a => a.Id.ToString(), StringComparer.Ordinal).Select(a => $"{a.Id} {a.Extension} {a.Plugin} {new FileInfo(a.Path).Length}");

        static IEnumerable<string> Sources(PluginSet set, RecordId id) =>
            set.Sources(id).Select(s => $"{s.Plugin.Manifest.Id} {s.File} {s.Index} {s.IsPatch} {string.Join(' ', s.Paths)}");
        static IEnumerable<string> Conflicts(PluginSet set) => set.Conflicts.Select(c => $"{c.Record} {c.Path} {string.Join(' ', c.Plugins)}");
    }

    /// <summary>Holds a catalog that followed its edits to be the one that would be built over its plugins.</summary>
    public static void Same(PluginCatalog built, PluginCatalog followed)
    {
        Assert.Equal(built.Entries.Select(Line), followed.Entries.Select(Line));
        foreach (var id in built.Entries.SelectMany(e => built.ReferencesTo(e.Id).Select(r => r.From).Append(e.Id)).Distinct())
            Assert.Equal(built.ReferencesTo(id).Select(r => $"{r.From} {r.Path}"), followed.ReferencesTo(id).Select(r => $"{r.From} {r.Path}"));

        static string Line(CatalogEntry e) => $"{e.Id} {e.HasRecord} {e.Summary} {e.Imported} {string.Join(' ', e.Assets.Select(a => $"{a.Plugin}:{a.Extension}"))}";
    }

    /// <summary>
    /// Holds what a session says of its problems to <paramref name="whole"/>'s, a whole check of the same plugins: it finds only what that does, says
    /// there are none only where that does, and once everything is checked, finds it all.
    /// </summary>
    public static void Same(ValidationReport whole, SessionCheck check)
    {
        var (all, found) = (Lines(whole), Lines(check.Report));
        if (check.IsWhole)
            Assert.Equal(all, found);
        else
            Assert.Empty(found.Except(all));
        Assert.True(whole.IsClean || !check.IsClean);

        static List<string> Lines(ValidationReport report) => [.. report.All.Select(p => $"{p.Plugin} {p}").Append($"following {report.Following}")
            .Where(l => l != "following 0")];
    }
}
