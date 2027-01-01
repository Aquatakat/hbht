using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;

namespace HBHT.Plugins.Editing;

/// <summary>What an edit came to (<see cref="ModProject.Set(RecordId, JsonObject, string?)"/>).</summary>
/// <param name="Changed">Whether the mod's files say anything else now.</param>
/// <param name="OrderNotKept">
/// The keyed lists, by field, whose elements were handed over in an order a patch can't give: a patch to another's keyed list leaves what's
/// there where it is and adds its own at the end. Empty where the order was kept, or means nothing, as a script's nodes'.
/// </param>
public sealed record RecordEdit(RecordId Record, bool Changed, IReadOnlyList<string> OrderNotKept);

/// <summary>
/// A mod being edited (docs/systems/mod-writer.md): its files as they're to be, which <see cref="Save"/> writes. Hand
/// <see cref="Set(RecordId, JsonObject, string?)"/> a record as it should be, and the mod says what makes it so: the record's own fields where
/// it's the mod's, or the smallest patch to another's. Only the text of what changed is rewritten.
/// </summary>
/// <remarks>
/// A record is read and measured over the plugins the mod needs, its <see cref="PluginManifest.Dependencies"/> and theirs, and the base game
/// (<see cref="Beneath"/>), not over whatever else is installed: what the mod says must hold for a player who has only those. So start an
/// edit from <see cref="GetJson"/> or <see cref="TryGet"/> here, never from the installed set, whose records hold other mods' changes too.
/// <see cref="Contested"/> says which of the mod's edits another installed mod makes as well, and which wins.
/// <para>Not for more than one thread at a time.</para>
/// </remarks>
public sealed partial class ModProject
{
    private readonly IReadOnlyList<Plugin> _others;

    // The files as they're to be, and as they were last read or written. Their names are from the mod's folder, and not told apart by case,
    // as Windows doesn't.
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, byte[]> _disk = new(StringComparer.OrdinalIgnoreCase);

    // What's worked out of the files, kept until they change. A text is never changed, so what was read of it stands.
    private readonly ConditionalWeakTable<byte[], ModFile> _read = [];
    private (string Plugins, PluginSet Set)? _beneath;
    private PluginManifest? _manifest;
    private Dictionary<RecordId, List<(string File, int Index, ModObject Object)>>? _byRecord;
    private Dictionary<RecordId, List<(Plugin Plugin, JsonObject Patch)>>? _othersPatches;

    private ModProject(string directory, IReadOnlyList<Plugin> others) => (Directory, _others) = (Path.GetFullPath(directory), others);

    /// <summary>The mod's folder.</summary>
    public string Directory { get; }

    /// <summary>The mod's ID, its records' namespace.</summary>
    public string Id => Manifest.Id;

    public PluginManifest Manifest => _manifest ??= ReadManifest(_files[PluginManifest.FileName]);

    /// <summary>The mod's files as they're to be, its manifest, records, Lua and assets, from its folder.</summary>
    public IReadOnlyList<string> Files => [.. _files.Keys.Order(StringComparer.Ordinal)];

    /// <summary>
    /// The mod as it's being edited, saved or not, as a plugin to load (<see cref="PluginSet.With"/>,
    /// <see cref="PluginSet.LoadWithProblems(IEnumerable{Plugin})"/>). Later edits don't change it, so another thread may have it.
    /// </summary>
    public Plugin Snapshot() => new(Directory, Manifest)
    {
        Files = new Dictionary<string, byte[]>(_files.Where(f => !ModPaths.IsAsset(f.Key)), StringComparer.OrdinalIgnoreCase),
        Assets = AssetSnapshot(),
    };

    private static PluginManifest ReadManifest(byte[] text)
    {
        PluginJson.CheckText(text);
        return JsonSerializer.Deserialize<PluginManifest>(text.AsSpan(JsonSpan.Mark(text)), PluginJson.Options)!;
    }

    // ---- Making and opening ----------------------------------------------------------------------------------------------

    /// <summary>
    /// A new mod in a plugins folder, in a folder named for its ID, which <see cref="Save"/> makes. An ID that can't be a plugin's or a folder's,
    /// one that's taken, and a dependency that isn't installed are a <see cref="ModEditException"/>.
    /// </summary>
    public static ModProject Create(string pluginsDirectory, PluginManifest manifest)
    {
        CheckId(manifest.Id);
        if (File.Exists(Path.Combine(pluginsDirectory, PluginManifest.FileName)))
            throw new ModEditException($"{pluginsDirectory} is a plugin's own folder, not one that plugins go in.");
        return Create(Path.Combine(pluginsDirectory, manifest.Id), manifest, Installed(pluginsDirectory, except: null));
    }

    /// <summary>As <see cref="Create(string, PluginManifest)"/>, in any folder named for its ID, beside the plugins in <paramref name="others"/>, the base game's among them.</summary>
    public static ModProject Create(string directory, PluginManifest manifest, IEnumerable<string> others) => Create(directory, manifest, OpenAll(others));

    private static ModProject Create(string directory, PluginManifest manifest, IReadOnlyList<Plugin> others)
    {
        CheckId(manifest.Id);
        directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        CheckFolder(directory);
        if (Path.GetFileName(directory) != manifest.Id)
            throw new ModEditException($"A plugin's folder must be named for its ID, {manifest.Id}.");
        if (File.Exists(directory) || System.IO.Directory.Exists(directory) && System.IO.Directory.EnumerateFileSystemEntries(directory).Any())
            throw new ModEditException($"There's already something at {directory}.");
        if (others.Any(p => p.Manifest.Id == manifest.Id))
            throw new ModEditException($"There's already a plugin {manifest.Id}.");
        var project = new ModProject(directory, others);
        project.CheckManifest(manifest, was: null);
        var json = RecordJson.Copy((JsonObject)JsonSerializer.SerializeToNode(manifest, PluginJson.Options)!);
        project._files[PluginManifest.FileName] = Encoding.UTF8.GetBytes(JsonLayout.Lines(json, DefaultStyle, "") + DefaultStyle.NewLine);
        return project;
    }

    /// <summary>The mod <paramref name="id"/> in a plugins folder, beside everything else there.</summary>
    public static ModProject Open(string pluginsDirectory, string id)
    {
        CheckId(id);
        return Open(Path.Combine(pluginsDirectory, id), Installed(pluginsDirectory, except: id));
    }

    /// <summary>The mod in a folder anywhere, beside the plugins in <paramref name="others"/>, the base game's among them.</summary>
    public static ModProject Open(string directory, IEnumerable<string> others) => Open(directory, OpenAll(others));

    private static ModProject Open(string directory, IReadOnlyList<Plugin> others)
    {
        CheckFolder(directory);
        Plugin plugin;
        try
        {
            plugin = Plugin.Open(directory);
        }
        catch (Exception e) when (e is JsonException or InvalidDataException || IsUnreadable(e))
        {
            throw new ModEditException($"The mod can't be opened, as its {PluginManifest.FileName} can't be read: {PluginSet.ReasonAndLine(e)}", e);
        }
        CheckId(plugin.Manifest.Id);
        if (plugin.Manifest.Import is not null)
            throw new ModEditException("It's made from the ROM, and only the importer writes it. Change what it has with a patch in a mod of yours.");
        var project = new ModProject(directory, [.. others.Where(p => p.Manifest.Id != plugin.Manifest.Id)]);
        project.Reload();
        return project;
    }

    private static void CheckId(string? id)
    {
        if (id == RecordId.EngineNamespace)
            throw new ModEditException($"{RecordId.EnginesOwn}.");
        if (!IsPluginId(id))
            throw new ModEditException($"\"{id}\" can't be a mod's ID: it's lower-case letters, digits and underscores.");
        if (id == RecordId.BaseNamespace)
            throw new ModEditException($"\"{id}\" is the base game's ID, which only the importer writes.");
        if (ModPaths.IsReserved(id!))
            throw new ModEditException($"\"{id}\" can't be a mod's ID, as Windows can't have a folder of that name.");
    }

    private static bool IsPluginId(string? id) => RecordId.TryParse($"{id}:flag/0", out _);

    private static void CheckFolder(string directory)
    {
        if (Path.GetFullPath(directory).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Contains(BasePlugin.Folder, StringComparer.OrdinalIgnoreCase))
            throw new ModEditException($"{BasePlugin.Folder} is the base game's, which only the importer writes. Change it with a patch in a mod of yours.");
    }

    private static List<Plugin> Installed(string pluginsDirectory, string? except) => !System.IO.Directory.Exists(pluginsDirectory) ? [] : OpenAll(
        System.IO.Directory.EnumerateDirectories(pluginsDirectory)
            .Where(d => Path.GetFileName(d) != except && File.Exists(Path.Combine(d, PluginManifest.FileName))).Order(StringComparer.Ordinal));

    /// <summary>The plugins that open, each ID once. One that doesn't is the loader's to report.</summary>
    private static List<Plugin> OpenAll(IEnumerable<string> directories)
    {
        var plugins = new Dictionary<string, Plugin>(StringComparer.Ordinal);
        foreach (var directory in directories)
        {
            try
            {
                var plugin = Plugin.Open(directory);
                plugins.TryAdd(plugin.Manifest.Id, plugin);
            }
            catch (Exception e) when (e is JsonException or InvalidDataException || IsUnreadable(e))
            {
            }
        }
        return [.. plugins.Values];
    }

    private static bool IsUnreadable(Exception e) => e is IOException or UnauthorizedAccessException;

    // ---- What it's measured over -----------------------------------------------------------------------------------------

    /// <summary>The base game and the plugins the mod needs, without the mod: what every edit is measured against.</summary>
    public PluginSet Beneath
    {
        get
        {
            var needs = Needs(Manifest);
            var plugins = InOrder().TakeWhile(p => p.Directory != Directory).Where(p => needs.Contains(p.Manifest.Id)).Select(p => p.Directory).ToList();
            // One that's there but can't be opened is the loader's to report, rather than one that isn't installed.
            plugins.AddRange(needs.Where(n => _others.All(p => p.Manifest.Id != n)).Order(StringComparer.Ordinal)
                .Select(n => Path.Combine(Path.GetDirectoryName(Directory)!, n)).Where(d => File.Exists(Path.Combine(d, PluginManifest.FileName))));
            var key = string.Join('\n', plugins);
            if (_beneath is not { } beneath || beneath.Plugins != key)
                _beneath = beneath = (key, PluginSet.LoadWithProblems(plugins));
            return beneath.Set;
        }
    }

    /// <summary>The base game, the plugins a manifest depends on, and those they do.</summary>
    private HashSet<string> Needs(PluginManifest manifest)
    {
        var needs = new HashSet<string>(StringComparer.Ordinal) { RecordId.BaseNamespace };
        var left = new Queue<string>(manifest.Dependencies ?? []);
        while (left.TryDequeue(out var id))
        {
            if (needs.Add(id) && _others.FirstOrDefault(p => p.Manifest.Id == id) is { } plugin)
            {
                foreach (var dependency in plugin.Manifest.Dependencies ?? [])
                    left.Enqueue(dependency);
            }
        }
        return needs;
    }

    /// <summary>The mod and every plugin beside it, in the order they load.</summary>
    private List<Plugin> InOrder()
    {
        var basePlugin = _others.Where(p => p.Manifest.Id == RecordId.BaseNamespace).ToList();
        return [.. basePlugin, .. PluginSet.LoadOrder([.. _others.Except(basePlugin), new Plugin(Directory, Manifest)], [], new LostRecords())];
    }

    // ---- Reading records -------------------------------------------------------------------------------------------------

    /// <summary>Whether a plugin the mod needs, or the mod, has the record.</summary>
    public bool Contains(RecordId id) => Beneath.Contains(id) || id.Namespace == Id && ObjectsFor(id).Any(o => !o.Object.IsPatch);

    /// <summary>The records the mod defines or patches, each once, in the order its files do.</summary>
    public IReadOnlyList<RecordId> Records => [.. _files.Keys.Where(IsRecords).Order(ModPaths.LoadOrder)
        .SelectMany(f => Parse(f).Objects.Select(o => o.Id)).OfType<RecordId>().Distinct().Where(id => Look(id).Live.Count > 0)];

    /// <summary>
    /// The record as the mod leaves it, over the plugins it needs: a copy to change and hand back to
    /// <see cref="Set(RecordId, JsonObject, string?)"/>. Null if there's none.
    /// </summary>
    public JsonObject? GetJson(RecordId id) => Look(id).Current;

    /// <summary>The record as it is without the mod, or null for the mod's own: a copy.</summary>
    public JsonObject? GetJsonBeneath(RecordId id) => (JsonObject?)Beneath.GetJson(id)?.DeepClone();

    /// <summary><see cref="GetJson"/> read as the record's class, or null if there's none. A record that doesn't read is a <see cref="JsonException"/>.</summary>
    public T? TryGet<T>(RecordId id) where T : class
    {
        if (!RecordTypes.Info(id.Type).Reads(typeof(T)))
            throw new ArgumentException($"A {id.Type} record doesn't read as {typeof(T).Name}.", nameof(id));
        return GetJson(id) is { } json ? Read<T>(json, RecordTypes.ClassOf(id.Type)!, out _) : null;
    }

    private T Read<T>(JsonObject json, Type type, out Dictionary<string, Dictionary<int, string>>? names) where T : class
    {
        var order = InOrder().Select(p => p.Manifest.Id).ToList();
        var readable = PositionalLists.Resolve(json, type, id => order.IndexOf(id) is >= 0 and var at ? at : int.MaxValue, out names);
        return PositionalLists.Name(readable.Deserialize<T>(PluginJson.Options)!, names);
    }

    /// <summary>The files the mod writes the record in, in the order they merge: none for a record it doesn't touch.</summary>
    public IReadOnlyList<string> FilesOf(RecordId id) => [.. AssetCheck.ExtensionOf(id.Type) is not null ? [] : Look(id).Live.Select(l => l.File).Distinct(), .. AssetFile(id) is { } its ? [its] : Array.Empty<string>()];

    /// <summary>
    /// The fields of a record that the mod sets and an installed plugin it doesn't need sets too, with those plugins in load order, where the
    /// last one's holds (<see cref="FieldConflict.Winner"/>): an edit whose winner isn't the mod is one the player won't see with both
    /// installed. A field of the mod's own record that another patches is among them, and two plugins' operations on one list aren't, as both apply.
    /// </summary>
    public IReadOnlyList<FieldConflict> Contested(RecordId id)
    {
        var look = Look(id);
        if (look.Current is null || look.Live.Count == 0)
            return [];
        _othersPatches ??= ReadOthers();
        var (type, needs, order) = (RecordTypes.ClassOf(id.Type), Needs(Manifest), InOrder());
        var mine = order.FindIndex(p => p.Directory == Directory);
        var contested = new SortedDictionary<string, HashSet<int>>(StringComparer.Ordinal);
        foreach (var (plugin, patch) in _othersPatches.GetValueOrDefault(id) ?? [])
        {
            var at = order.FindIndex(p => p.Manifest.Id == plugin.Manifest.Id);
            if (at < 0 || needs.Contains(plugin.Manifest.Id))
                continue;
            // Over the record as the mod leaves it, or for a plugin before it, as it was. One that can't merge, the loader refuses.
            var target = (JsonObject?)(at > mine ? look.Current : look.Before)?.DeepClone();
            var touched = new List<string>();
            if (target is null || !MergePatch.TryApply(target, (JsonObject)patch.DeepClone(), type, touched.Add, plugin.Manifest.Id, look.Layouts.Clone(), out _))
                continue;
            foreach (var path in look.Touched.SelectMany(t => touched.Select(o => Shared(t, o))).OfType<string>())
            {
                if (!contested.TryGetValue(path, out var plugins))
                    contested[path] = plugins = [mine];
                plugins.Add(at);
            }
        }
        return [.. contested.Select(c => new FieldConflict(id, c.Key, [.. c.Value.Order().Select(p => order[p].Manifest.Id)]))];
    }

    /// <summary>What two plugins' setter paths both set, the one of them that's in the other; null where neither is, or both are operations on a list.</summary>
    private static string? Shared(string a, string b)
    {
        static bool IsOperations(string path) => path.EndsWith(ListOps.SetterSuffix, StringComparison.Ordinal);
        static string Bare(string path) => IsOperations(path) ? path[..^ListOps.SetterSuffix.Length] : path;
        static bool IsIn(string path, string holder) => path.StartsWith(holder, StringComparison.Ordinal) && (path.Length == holder.Length || path[holder.Length] is '.' or '[');
        if (IsOperations(a) && IsOperations(b))
            return null;
        (a, b) = (Bare(a), Bare(b));
        return IsIn(a, b) ? a : IsIn(b, a) ? b : null;
    }

    private Dictionary<RecordId, List<(Plugin, JsonObject)>> ReadOthers()
    {
        var patches = new Dictionary<RecordId, List<(Plugin, JsonObject)>>();
        foreach (var plugin in _others.Where(p => p.Manifest.Id != RecordId.BaseNamespace))
        {
            foreach (var file in ModFile.Names(plugin.Directory).Order(ModPaths.LoadOrder))
            {
                byte[] text;
                try
                {
                    text = File.ReadAllBytes(Path.Combine(plugin.Directory, file));
                }
                catch (Exception e) when (IsUnreadable(e))
                {
                    continue;
                }
                foreach (var o in ModFile.Read(text).Objects.Where(o => o is { IsPatch: true, Id: not null }))
                {
                    if (!patches.TryGetValue(o.Id!.Value, out var list))
                        patches[o.Id.Value] = list = [];
                    list.Add((plugin, Fields(o.Json!)));
                }
            }
        }
        return patches;
    }

    private ModFile Parse(string file) => _read.GetValue(_files[file], ModFile.Read);

    private static bool IsRecords(string file) => ModPaths.IsRecords(file);

    /// <summary>Every object of the mod's files that defines or patches a record, in the order they load.</summary>
    private List<(string File, int Index, ModObject Object)> ObjectsFor(RecordId id)
    {
        if (_byRecord is null)
        {
            _byRecord = [];
            foreach (var file in _files.Keys.Where(IsRecords).Order(ModPaths.LoadOrder))
            {
                foreach (var (o, index) in Parse(file).Objects.Select((o, i) => (o, i)))
                {
                    if (o.Id is not { } of)
                        continue;
                    if (!_byRecord.TryGetValue(of, out var list))
                        _byRecord[of] = list = [];
                    list.Add((file, index, o));
                }
            }
        }
        return _byRecord.GetValueOrDefault(id) ?? [];
    }

    /// <summary>A record, without the mod and with it, and the mod's objects that make the difference.</summary>
    /// <param name="Live">
    /// Those that merge, in order: not a patch that can't, nor one before its record's definition, nor a second definition, which the loader skips.
    /// </param>
    /// <param name="Touched">The setter paths they set.</param>
    /// <param name="Layouts">The record's lists as last written whole without the mod.</param>
    private sealed record Looked(JsonObject? Before, JsonObject? Current, IReadOnlyList<(string File, int Index, ModObject Object)> Live,
        IReadOnlyList<string> Touched, ListOps.Layouts Layouts);

    private Looked Look(RecordId id)
    {
        var type = RecordTypes.ClassOf(id.Type);
        var before = GetJsonBeneath(id);
        var current = (JsonObject?)before?.DeepClone();
        var layouts = Beneath.LayoutsOf(id);
        var over = layouts.Clone();
        var (live, touched) = (new List<(string, int, ModObject)>(), new List<string>());
        foreach (var at in ObjectsFor(id))
        {
            var fields = Fields(at.Object.Json!);
            if (!at.Object.IsPatch)
            {
                if (current is not null || id.Namespace != Id)
                    continue;
                touched.AddRange(fields.Select(f => f.Key).Where(f => f != "id"));
                current = fields;
            }
            else
            {
                if (current is null)
                    continue;
                var (merged, next, sets) = ((JsonObject)current.DeepClone(), over.Clone(), new List<string>());
                if (!MergePatch.TryApply(merged, fields, type, sets.Add, Id, next, out _))
                    continue;
                (current, over) = (merged, next);
                touched.AddRange(sets);
            }
            live.Add(at);
        }
        return new Looked(before, current, live, [.. touched.Distinct()], layouts);
    }

    /// <summary>What an object of a file says of its record: a copy, without what says it's a patch or where its schema is.</summary>
    private static JsonObject Fields(JsonObject o)
    {
        var fields = (JsonObject)o.DeepClone();
        fields.Remove("patch");
        fields.Remove(PluginSet.SchemaField);
        return fields;
    }
}
