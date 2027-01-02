using System.Text.Json.Nodes;

namespace HBHT.Plugins.Editing;

/// <summary>A plugin a mod needs, or could.</summary>
/// <param name="Name">What it's called, or its ID for one that isn't installed.</param>
/// <param name="IsNeeded">Whether the mod says it needs it.</param>
/// <param name="Uses">How many of the mod's records change one of its or name one, which can't be what they say without it.</param>
/// <param name="WhyNot">Why whether it's needed can't be changed, in words, or null where it can.</param>
public sealed record ModNeed(string Id, string Name, string Version, bool IsNeeded, int Uses, string? WhyNot);

/// <summary>What a mod says of itself, its name, its version and the plugins it needs, to show and to change, each change a step to undo (docs/systems/editor.md#the-mods-own-page).</summary>
public sealed class ModDetails(ModSession session)
{
    private PluginManifest Manifest => session.Mod?.Manifest ?? throw new ModEditException("No mod is open.");

    /// <summary>The base game, then what it needs, then the other mods installed, by name.</summary>
    public IReadOnlyList<ModNeed> Needs()
    {
        var (manifest, mods) = (Manifest, ModSession.ModsIn(session.PluginsFolder));
        var needed = manifest.Dependencies ?? [];
        var uses = Uses();
        return
        [
            new ModNeed(RecordId.BaseNamespace, "Aidyn Chronicles", "", true, uses.GetValueOrDefault(RecordId.BaseNamespace), "Every mod is made over the base game for now."),
            .. mods.Select(m => m.Id).Union(needed).Where(id => id != manifest.Id && id != RecordId.BaseNamespace).Select(id =>
            {
                var mod = mods.FirstOrDefault(m => m.Id == id);
                return new ModNeed(id, mod?.Name ?? id, mod?.Version ?? "not installed", needed.Contains(id), uses.GetValueOrDefault(id),
                    !needed.Contains(id) && mod is not null && Reaches(mod, manifest.Id, mods, []) ? $"It needs {manifest.Name}, so {manifest.Name} can't need it." : null);
            }).OrderBy(n => n.IsNeeded ? 0 : 1).ThenBy(n => n.Name, StringComparer.CurrentCultureIgnoreCase),
        ];
    }

    private static bool Reaches(PluginManifest from, string to, IReadOnlyList<PluginManifest> mods, HashSet<string> seen) =>
        from.Dependencies?.Any(d => d == to || seen.Add(d) && mods.FirstOrDefault(m => m.Id == d) is { } next && Reaches(next, to, mods, seen)) == true;

    private Dictionary<string, int> Uses()
    {
        var uses = new Dictionary<string, int>();
        foreach (var id in session.Touched)
        {
            var named = new HashSet<string> { id.Namespace };
            Find(session.Mod!.GetJson(id) ?? session.Plugins.GetJson(id), named);
            foreach (var plugin in named)
                uses[plugin] = uses.GetValueOrDefault(plugin) + 1;
        }
        return uses;

        static void Find(JsonNode? node, HashSet<string> named)
        {
            switch (node)
            {
                case JsonObject o:
                    foreach (var (key, value) in o)
                    {
                        if (RecordId.TryParse(key, out var of))
                            named.Add(of.Namespace);
                        Find(value, named);
                    }
                    break;
                case JsonArray a:
                    foreach (var value in a)
                        Find(value, named);
                    break;
                case JsonValue v when v.TryGetValue(out string? text) && RecordId.TryParse(text, out var id):
                    named.Add(id.Namespace);
                    break;
            }
        }
    }

    public void SetName(string name) => Set("Rename the mod", Manifest with { Name = name.Trim() });

    public void SetVersion(string version) => Set("Change the mod's version", Manifest with { Version = version.Trim() });

    /// <summary>Who made the mod, for players. Nothing takes it out.</summary>
    public void SetAuthor(string author) => Set("Change the mod's author", Manifest with { Author = author.Trim() is { Length: > 0 } said ? said : null });

    /// <summary>What the mod does, for players. Nothing takes it out.</summary>
    public void SetDescription(string description) => Set("Change the mod's description", Manifest with { Description = description.Trim() is { Length: > 0 } said ? said : null });

    /// <summary>Has the mod need a plugin, or not. What it says of one it no longer needs stays as it is, and is a problem for as long as it does.</summary>
    public void Need(string id, bool needed)
    {
        if (id == RecordId.BaseNamespace)
            throw new ModEditException("Every mod is made over the base game for now.");
        var now = Manifest.Dependencies ?? [];
        if (now.Contains(id) == needed)
            return;
        var name = ModSession.ModsIn(session.PluginsFolder).FirstOrDefault(m => m.Id == id)?.Name ?? id;
        Set(needed ? $"Need {name}" : $"Stop needing {name}", Manifest with { Dependencies = needed ? [.. now, id] : [.. now.Where(d => d != id)] });
    }

    private void Set(string what, PluginManifest manifest)
    {
        var was = Manifest;
        if (manifest.Name != was.Name || manifest.Version != was.Version || manifest.Author != was.Author || manifest.Description != was.Description || manifest.Dependencies != was.Dependencies)
            session.Edit(what, mod => mod.SetManifest(manifest));
    }

    /// <summary>The plugin a record that isn't there is of, where it's installed and the mod doesn't need it, so that needing it may be all there is to do; or null.</summary>
    public static PluginManifest? Lacking(ModSession session, RecordId id) =>
        session.Mod is { } mod && id.Namespace != mod.Id && session.Plugins.Plugins.All(p => p.Manifest.Id != id.Namespace) ? ModSession.ModsIn(session.PluginsFolder).FirstOrDefault(m => m.Id == id.Namespace) : null;
}
