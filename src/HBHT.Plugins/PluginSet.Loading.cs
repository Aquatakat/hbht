using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins.Installed;

namespace HBHT.Plugins;

// Loading: opening the plugins, ordering them, and merging their files into the set. What a mod has wrong costs only what it's in, a
// plugin, a file or one object, and is kept as a LoadProblem (docs/systems/plugins.md#when-a-mod-is-broken); what the base plugin has wrong throws.
public sealed partial class PluginSet
{
    private readonly List<LoadProblem> _loadProblems;
    private readonly LostRecords _lost;
    // How many problems only follow from _loadProblems, and so aren't among them.
    private int _following;
    private SourceLines _lines = new();

    // By record, where the mods write it, in load order. The base plugin's definition isn't there.
    private readonly Dictionary<RecordId, List<RecordSource>> _sources;

    // By record, its JSON before each patch, the oldest first, so that one a patch made unreadable still reads as it was
    // (ReadAnyway). Null in a set that loads whole or not at all.
    private Dictionary<RecordId, List<JsonObject>>? _earlier;

    /// <summary>
    /// What loading left out: empty but for <see cref="LoadWithProblems(IEnumerable{string})"/> and <see cref="LoadInstalledWithProblems"/>, as every
    /// other way of loading throws them. <see cref="Validate"/>'s report has them too.
    /// </summary>
    public IReadOnlyList<LoadProblem> LoadProblems => _loadProblems;

    /// <summary>
    /// Where the mods write a record, in the order they loaded: its definition, if it's a mod's, and every patch that merged into it.
    /// The base plugin's own file isn't among them.
    /// </summary>
    public IReadOnlyList<RecordSource> Sources(RecordId id)
    {
        SetReads.Now?.Read.Add(id);
        return _sources.GetValueOrDefault(id) ?? [];
    }

    /// <summary>A record's lists as last written whole, with the operations on each: what a plugin loaded after these would anchor to.</summary>
    internal ListOps.Layouts LayoutsOf(RecordId id) => _layouts.GetValueOrDefault(id)?.Clone() ?? new ListOps.Layouts();

    /// <summary>
    /// The object in a plugin's files that last set a path of a record, or what encloses it (as <see cref="Setters"/> counts), else something in
    /// it, else the last of the plugin's for the record; null for the base plugin, and for a plugin that doesn't touch the record.
    /// </summary>
    public RecordSource? SourceOf(RecordId id, string path, string plugin)
    {
        if (_sources.GetValueOrDefault(id)?.Where(s => s.Plugin.Manifest.Id == plugin).ToList() is not { Count: > 0 } sources)
            return null;
        if (sources.Count == 1)
            return sources[0];
        var enclosing = Ancestors(path).SelectMany(a => new[] { a, a + ListOps.SetterSuffix }).ToHashSet(StringComparer.Ordinal);
        return sources.LastOrDefault(s => s.Paths.Any(enclosing.Contains)) ?? sources.LastOrDefault(s => s.Paths.Any(p => IsIn(p, path))) ?? sources[^1];
    }

    /// <summary>
    /// Loads plugin folders in the order given. Anything wrong with them is an <see cref="InvalidDataException"/> that lists it all
    /// (<see cref="ValidationReport.Describe"/>).
    /// </summary>
    public static PluginSet Load(IEnumerable<string> directories) => Whole(LoadWithProblems(directories));

    /// <summary>
    /// As <see cref="Load"/>, but a mod's mistake costs only what it's in, a plugin, a file or one object, and is
    /// kept in <see cref="LoadProblems"/>; only what's wrong with the base plugin throws.
    /// </summary>
    public static PluginSet LoadWithProblems(IEnumerable<string> directories)
    {
        var (problems, lost) = (new List<LoadProblem>(), new LostRecords());
        return LoadWithProblems([.. directories.Select(d => Open(d, problems, lost)).OfType<Plugin>()], problems, lost);
    }

    /// <summary>
    /// As <see cref="LoadWithProblems(IEnumerable{string})"/>, for plugins already opened, such as a mod as it's being edited, whose files are
    /// in memory (<see cref="Plugin.Files"/>). It loads as it would from its folder once saved.
    /// </summary>
    public static PluginSet LoadWithProblems(IEnumerable<Plugin> plugins) => LoadWithProblems(plugins, [], new LostRecords());

    private static PluginSet LoadWithProblems(IEnumerable<Plugin> opened, List<LoadProblem> problems, LostRecords lost)
    {
        var plugins = new List<Plugin>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var plugin in opened)
        {
            if (ids.Add(plugin.Manifest.Id))
                plugins.Add(plugin);
            else
                problems.Add(new LoadProblem(plugin.Manifest.Id, $"Plugin {plugin.Manifest.Id} is loaded twice.") { File = PluginManifest.FileName });
        }
        return Merge(plugins, problems, lost);
    }

    /// <summary>
    /// Loads the base plugin and every other plugin in <paramref name="pluginsDirectory"/> that the player hasn't turned off (<see cref="ModChoices"/>): the base first, then the rest in
    /// <see cref="LoadOrder"/>. A plugin's folder must be named for its ID, as the ID is also its namespace; only the base
    /// plugin's, <see cref="BasePlugin.Folder"/>, differs (it holds <c>aidyn</c>). Anything wrong with them is an
    /// <see cref="InvalidDataException"/> that lists it all.
    /// </summary>
    public static PluginSet LoadInstalled(string pluginsDirectory) => Whole(LoadInstalledWithProblems(pluginsDirectory));

    /// <summary>
    /// As <see cref="LoadInstalled"/>, but with whatever could be loaded of mods with mistakes in them, which are kept in
    /// <see cref="LoadProblems"/>: for the editor, where they're fixed. A record of theirs that can't be read as its type reads as it was
    /// before the patch that broke it, or where it never read, as if it weren't there (<see cref="TryGet"/>). What's wrong with the base
    /// plugin still throws.
    /// </summary>
    public static PluginSet LoadInstalledWithProblems(string pluginsDirectory)
    {
        var basePlugin = Plugin.Open(Path.Combine(pluginsDirectory, BasePlugin.Folder));
        var (problems, lost) = (new List<LoadProblem>(), new LostRecords());
        var byId = new Dictionary<string, Plugin>(StringComparer.Ordinal) { [basePlugin.Manifest.Id] = basePlugin };
        var choices = ModChoices.Read(pluginsDirectory);
        foreach (var off in choices.Off)
            lost.AddOff(off);
        var others = Directory.EnumerateDirectories(pluginsDirectory)
            .Where(d => choices.IsOn(FolderOf(d)) && !string.Equals(Path.GetFileName(d), BasePlugin.Folder, StringComparison.OrdinalIgnoreCase) &&
                File.Exists(Path.Combine(d, PluginManifest.FileName)))
            .Order(StringComparer.Ordinal)
            .Select(d => Open(d, problems, lost)).OfType<Plugin>()
            .Select(p => (Plugin: p, Folder: FolderOf(p.Directory), p.Manifest.Id))
            // Of two folders with one ID, such as a mod and a copy of it, the one named for it is loaded.
            .OrderBy(p => p.Folder == p.Id ? 0 : 1)
            .ToList();
        foreach (var (plugin, folder, id) in others)
        {
            var first = byId.TryAdd(id, plugin);
            if (folder == id && first)
                continue;
            var message = folder == id ? $"Its ID is \"{id}\", which is the base game's."
                : $"The plugin in folder \"{folder}\" says its ID is \"{id}\"; a plugin's folder must be named for its ID."
                    + (first ? "" : $" It isn't loaded, as another plugin is {id}.");
            problems.Add(new LoadProblem(first ? id : folder, message) { File = PluginManifest.FileName });
        }
        byId.Remove(basePlugin.Manifest.Id);
        return Merge([basePlugin, .. LoadOrder([.. byId.Values], problems, lost, choices.Order)], problems, lost);
    }

    /// <summary>
    /// The plugins loaded again but for some and all that depend on them, however indirectly: a set without the mods that have problems, which a
    /// game can be played over.
    /// </summary>
    public PluginSet Without(IEnumerable<string> plugins)
    {
        var left = plugins.ToHashSet(StringComparer.Ordinal);
        // In load order, so a plugin comes after what it depends on.
        foreach (var plugin in Plugins)
        {
            if ((plugin.Manifest.Dependencies ?? []).Any(left.Contains))
                left.Add(plugin.Manifest.Id);
        }
        return LoadWithProblems(Plugins.Where(p => !left.Contains(p.Manifest.Id)));
    }

    /// <summary>
    /// This set with one more plugin loaded after its own, as <see cref="LoadWithProblems(IEnumerable{Plugin})"/> would load them all, but in a
    /// few milliseconds: what the plugin doesn't touch is this set's, the records as read among it, so a mod can be loaded again over what it needs
    /// at every edit. Neither set changes.
    /// </summary>
    public PluginSet With(Plugin plugin)
    {
        if (_loadIndex.ContainsKey(plugin.Manifest.Id))
            throw new ArgumentException($"Plugin {plugin.Manifest.Id} is loaded already.", nameof(plugin));
        var set = new PluginSet(this, plugin);
        set.MergeNext(plugin, [.. Plugins.Select(p => p.Manifest.Id)]);
        set._lines = new SourceLines();
        return set;
    }

    /// <summary>
    /// <see cref="LoadInstalled"/> after <see cref="BasePlugin.Require"/>, then <see cref="Validate"/> of every record but the base
    /// plugin's lazily indexed ones that nothing has read (docs/systems/plugins.md#lazy-loading), which are the importer's own, read back as the import ends
    /// (<c>BaseImporter</c>): it throws an <see cref="IOException"/> saying to import if the base plugin isn't there, or was written by
    /// an importer other than the current one, and an <see cref="InvalidDataException"/> with the <see cref="ValidationReport"/> if anything
    /// of a mod's couldn't be loaded or a record can't be read. The runtime and the CLI load by it, so a mod's mistake stops the game with its
    /// name rather than being played around: every mod's record is read, and so is every base record a mod patches.
    /// </summary>
    public static PluginSet LoadInstalledChecked(string pluginsDirectory)
    {
        BasePlugin.Require(pluginsDirectory);
        return Checked(LoadInstalledWithProblems(pluginsDirectory));
    }

    /// <summary>As <see cref="LoadInstalledChecked"/>, for just these plugins, in the order given, such as those a play test is of.</summary>
    public static PluginSet LoadChecked(IReadOnlyList<Plugin> plugins)
    {
        if (plugins.FirstOrDefault(p => p.Manifest.Id == RecordId.BaseNamespace) is { } basePlugin)
            BasePlugin.Require(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(basePlugin.Directory)))!);
        return Checked(LoadWithProblems(plugins));
    }

    private static PluginSet Checked(PluginSet set)
    {
        var report = set.Validate(unread: false);
        if (!report.IsClean)
            throw new InvalidDataException(report.Describe());
        set._earlier = null;
        return set;
    }

    /// <summary>The set, if nothing was left out of it; else an <see cref="InvalidDataException"/> that lists what was.</summary>
    private static PluginSet Whole(PluginSet set)
    {
        if (set._loadProblems.Count > 0)
            throw new InvalidDataException(new ValidationReport([], set._loadProblems, set._following).Describe());
        set._earlier = null;
        return set;
    }

    private static string FolderOf(string directory) => Path.GetFileName(directory.TrimEnd('/', '\\'));

    /// <summary>Opens a plugin's folder, or says in <paramref name="problems"/> why it can't be.</summary>
    private static Plugin? Open(string directory, List<LoadProblem> problems, LostRecords lost)
    {
        try
        {
            return Plugin.Open(directory);
        }
        catch (Exception e) when (e is InvalidDataException or JsonException || IsUnreadable(e))
        {
            var folder = FolderOf(directory);
            problems.Add(new LoadProblem(folder, $"The plugin can't be loaded: {Reason(e)}") { File = PluginManifest.FileName, Line = LineOf(e) });
            lost.AddBroken(folder);
            if (TextOf(Path.Combine(directory, PluginManifest.FileName)) is { } text)
                lost.AddManifest(text);
            return null;
        }
    }

    /// <summary>
    /// Puts plugins in the order they load: each after its <see cref="PluginManifest.Dependencies"/> and, when the plugin is
    /// present, its <see cref="PluginManifest.LoadAfter"/>, and otherwise as the player has them (<paramref name="chosen"/>), then by ID, with the importer's (<see cref="ImporterMods"/>) before all where the player hasn't said, so the order doesn't depend on the folders'
    /// names. A dependency that isn't among the plugins is left for <c>Merge</c> to report (the base plugin, which loads before
    /// all of these, is one), and a <c>LoadAfter</c> that isn't is ignored. A cycle is a problem naming the plugins in it, and is
    /// broken at a plugin that only loads after another in it, if there's one, else at the first by ID.
    /// </summary>
    internal static List<Plugin> LoadOrder(IReadOnlyList<Plugin> plugins, List<LoadProblem> problems, LostRecords lost, IReadOnlyList<string>? chosen = null)
    {
        var places = (chosen ?? []).Distinct(StringComparer.Ordinal).Select((id, at) => (id, at)).ToDictionary(p => p.id, p => p.at, StringComparer.Ordinal);
        var byId = new SortedDictionary<string, Plugin>(plugins.ToDictionary(p => p.Manifest.Id, StringComparer.Ordinal), StringComparer.Ordinal);

        // after[x] holds the plugins x loads after.
        var after = byId.ToDictionary(p => p.Key, p => new SortedSet<string>(
            (p.Value.Manifest.Dependencies ?? []).Concat(p.Value.Manifest.LoadAfter ?? []).Where(byId.ContainsKey),
            StringComparer.Ordinal), StringComparer.Ordinal);

        var ordered = new List<Plugin>();
        var placed = new HashSet<string>(StringComparer.Ordinal);
        while (ordered.Count < byId.Count)
        {
            // byId is sorted by ID, so the first plugin that's ready is the least ID of those that are. What the importer wrote goes before anyone's mods, which change the game as it's left by it.
            var next = byId.Keys.OrderBy(id => places.TryGetValue(id, out var at) ? at : byId[id].Manifest.Import is null ? int.MaxValue : -1).FirstOrDefault(id => !placed.Contains(id) && after[id].All(placed.Contains));
            if (next is null)
            {
                var stuck = new SortedSet<string>(byId.Keys.Where(id => !placed.Contains(id)), StringComparer.Ordinal);
                // What nothing stuck comes after is only after a cycle, not in one.
                for (var changed = true; changed;)
                {
                    var wanted = stuck.SelectMany(o => after[o]).ToHashSet(StringComparer.Ordinal);
                    changed = stuck.RemoveWhere(id => !wanted.Contains(id)) > 0;
                }
                problems.Add(new LoadProblem(stuck.Min!, $"These plugins depend on or load after each other in a cycle: {string.Join(", ", stuck)}.")
                {
                    File = PluginManifest.FileName,
                });
                lost.AddCycle(stuck);
                next = stuck.FirstOrDefault(id => !(byId[id].Manifest.Dependencies ?? []).Any(stuck.Contains)) ?? stuck.Min!;
            }
            placed.Add(next);
            ordered.Add(byId[next]);
        }
        return ordered;
    }

    private static PluginSet Merge(IReadOnlyList<Plugin> plugins, List<LoadProblem> problems, LostRecords lost)
    {
        var set = new PluginSet(plugins, problems, lost);
        var loaded = new HashSet<string>(StringComparer.Ordinal);
        foreach (var plugin in plugins)
        {
            set.MergeNext(plugin, loaded);
            loaded.Add(plugin.Manifest.Id);
        }
        set._lines = new SourceLines();
        return set;
    }

    /// <summary>Merges the next plugin's records, after those of the plugins <paramref name="loaded"/>.</summary>
    private void MergeNext(Plugin plugin, HashSet<string> loaded)
    {
        var id = plugin.Manifest.Id;
        foreach (var dependency in plugin.Manifest.Dependencies ?? [])
        {
            if (loaded.Contains(dependency))
                continue;
            var later = _loadIndex.ContainsKey(dependency);
            Report(plugin, new LoadProblem(id, $"Plugin {id} needs {dependency}{(later ? " to load before it" : _lost.IsOff(dependency) ? ", which is turned off" : ", which isn't installed")}.") { File = PluginManifest.FileName },
                follows: _lost.IsBroken(dependency) || _lost.InCycle(id, dependency));
            if (!later)
                _lost.AddMissing(dependency);
        }
        AddRecords(plugin);
        AddAssets(plugin, loaded);
    }

    /// <summary>
    /// Keeps what's wrong with a mod, or only counts it where it <paramref name="follows"/> from something else that was left out. What's
    /// wrong with the base plugin is an <see cref="InvalidDataException"/> at once, whichever way the set is loaded.
    /// </summary>
    private void Report(Plugin plugin, LoadProblem problem, bool follows = false)
    {
        if (plugin.Manifest.Id == RecordId.BaseNamespace)
            throw new InvalidDataException($"{Path.Combine(plugin.Directory, problem.File ?? "")}: {(problem.Record is { } record ? $"{record}: " : "")}{problem.Message}");
        if (follows)
            _following++;
        else
            _loadProblems.Add(problem);
    }

    private void AddRecords(Plugin plugin)
    {
        var isBase = plugin.Manifest.Id == RecordId.BaseNamespace;
        foreach (var name in plugin.RecordFiles())
        {
            if (isBase && LazyId(name) is { } lazy)
            {
                var path = Path.Combine(plugin.Directory, name.Replace('/', Path.DirectorySeparatorChar));
                if (_records.ContainsKey(lazy) || !_lazy.TryAdd(lazy, path))
                    throw new InvalidDataException($"{path}: {lazy} is defined twice.");
                _definedBy[lazy] = plugin.Manifest.Id;
                continue;
            }
            var file = new RecordFile(plugin, name);
            foreach (var (o, index) in ReadObjects(file))
                Add(file, index, o);
        }
    }

    /// <summary>A file being loaded, by its name from the plugin's folder.</summary>
    private sealed record RecordFile(Plugin Plugin, string Name);

    /// <summary>
    /// The objects of a record file, each with its place in the file's array, or null where the file is one object. What can't be read is
    /// reported and left out: the file for a syntax error or text that isn't UTF-8, or one object for a field written in it twice.
    /// </summary>
    private List<(JsonObject Object, int? Index)> ReadObjects(RecordFile file)
    {
        var objects = new List<(JsonObject, int?)>();
        void Problem(string message, int? line) => Report(file.Plugin, new LoadProblem(file.Plugin.Manifest.Id, message) { File = file.Name, Line = line });
        void Take(JsonNode? node, int? index)
        {
            if (node is JsonObject o)
                objects.Add((o, index));
            else
                Problem("A record file holds objects, or an array of them.", _lines.Of(file.Plugin, file.Name, index));
        }

        ReadOnlyMemory<byte> json;
        try
        {
            json = file.Plugin.ReadJson(file.Name);
        }
        catch (Exception e) when (IsUnreadable(e))
        {
            Problem($"The file can't be read: {Reason(e)}", null);
            return objects;
        }
        try
        {
            PluginJson.CheckText(json);
        }
        catch (JsonException e)
        {
            Unreadable(e);
            return objects;
        }
        JsonNode? root;
        try
        {
            // Looking for fields written twice takes time, and the importer writes none.
            root = JsonNode.Parse(json.Span, documentOptions: file.Plugin.Manifest.Id == RecordId.BaseNamespace ? PluginJson.DocumentOptions : PluginJson.ModDocumentOptions);
        }
        catch (JsonException e)
        {
            ReadOneByOne(e);
            return objects;
        }
        if (root is JsonArray array)
        {
            for (var i = 0; i < array.Count; i++)
                Take(array[i], i);
        }
        else
        {
            Take(root, null);
        }
        return objects;

        void Unreadable(JsonException e)
        {
            Problem($"The file can't be read: {Reason(e)}", LineOf(e));
            _lost.AddText(Encoding.UTF8.GetString(json.Span));
        }

        void ReadOneByOne(JsonException refused)
        {
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(json, PluginJson.DocumentOptions);
            }
            catch (JsonException)
            {
                Unreadable(refused);
                return;
            }
            using (document)
            {
                var root = document.RootElement;
                foreach (var (element, index) in root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().Select((e, i) => (e, (int?)i)) : [(root, null)])
                {
                    JsonNode? node;
                    try
                    {
                        node = JsonNode.Parse(element.GetRawText(), documentOptions: PluginJson.ModDocumentOptions);
                    }
                    catch (JsonException e)
                    {
                        Problem(Reason(e), _lines.Of(file.Plugin, file.Name, index) + (LineOf(e) ?? 1) - 1);
                        if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String)
                            _lost.AddUnparsed(id.GetString()!);
                        continue;
                    }
                    Take(node, index);
                }
            }
        }
    }

    /// <summary>
    /// The ID a base plugin's file names by its path, where it's in a type's <see cref="RecordTypeInfo.LazyFolder"/>
    /// (<c>records/chunks/8/C05.json</c> is <c>aidyn:chunk/8/C05</c>), or null for a file read as any other.
    /// </summary>
    private static RecordId? LazyId(string file)
    {
        var parts = file.Split('/')[1..];
        if (parts.Length < 2 || RecordTypes.Registry.FirstOrDefault(t => t.LazyFolder == parts[0]) is not { } type)
            return null;
        parts[^1] = Path.GetFileNameWithoutExtension(parts[^1]);
        return RecordId.TryParse($"{RecordId.BaseNamespace}:{type.Name}/{string.Join('/', parts[1..])}", out var id) ? id : null;
    }

    /// <summary>Adds an object of a plugin's file, a new record or a patch, or reports why it can't be.</summary>
    private void Add(RecordFile file, int? index, JsonObject o)
    {
        var pluginId = file.Plugin.Manifest.Id;
        void Refuse(string message, RecordId? record = null) =>
            Report(file.Plugin, new LoadProblem(pluginId, message, record) { File = file.Name, Line = _lines.Of(file.Plugin, file.Name, index) });

        o.Remove(SchemaField);
        var isPatch = o.ContainsKey("patch");
        if (o.ContainsKey("id") == isPatch)
        {
            Refuse("Each object needs exactly one of \"id\" and \"patch\".");
            return;
        }
        var named = o[isPatch ? "patch" : "id"];
        var text = named is JsonValue value && value.TryGetValue(out string? spelt) ? spelt : null;
        if (!RecordId.TryParse(text, out var id, out var error))
        {
            Refuse(text is null ? $"{named?.ToJsonString() ?? "null"} isn't a record ID." : $"\"{text}\" isn't a record ID: {error}.");
            if (text is not null && !isPatch)
                _lost.AddUnparsed(text);
            return;
        }
        if (isPatch)
        {
            AddPatch(file, index, id, o);
            return;
        }
        if (id.Namespace != pluginId)
        {
            Refuse($"{pluginId} can only add records in its own namespace. Patch it instead.", id);
            _lost.Add(id);
            return;
        }
        if (_lazy.ContainsKey(id) || !_records.TryAdd(id, (JsonObject)o.DeepClone()))
        {
            Refuse($"It's defined twice{(Sources(id) is [var first, ..] ? $", in {first.File} before this" : "")}.", id);
            return;
        }
        _definedBy[id] = pluginId;
        NoteSource(file, index, id, isPatch: false, [.. o.Select(f => f.Key).Where(f => f != "id")], o);
    }

    /// <summary>
    /// Merges a patch into its record, whole, or where any of it is wrong, not at all: each thing wrong is reported, and the record, its lists'
    /// layouts and its setters stay as they were.
    /// </summary>
    private void AddPatch(RecordFile file, int? index, RecordId id, JsonObject patch)
    {
        var pluginId = file.Plugin.Manifest.Id;
        void Refuse(string message, string path, bool follows) =>
            Report(file.Plugin, new LoadProblem(pluginId, message, id, path) { File = file.Name, Line = _lines.Of(file.Plugin, file.Name, index) }, follows);

        // A patch reads a lazily indexed record as it loads, so that it merges and the conflict report sees it (docs/systems/plugins.md#lazy-loading).
        if (!_setters.ContainsKey(id) && _lazy.ContainsKey(id) && Json(id) is { } read)
        {
            foreach (var (field, _) in read)
            {
                if (field != "id")
                    AddSetter(id, field, _definedBy[id]);
            }
        }
        var type = RecordTypes.ClassOf(id.Type);
        patch.Remove("patch");
        if (Json(id) is not { } target)
        {
            var loadsLater = _loadIndex.TryGetValue(id.Namespace, out var owner) && owner > LoadIndex(pluginId);
            Refuse("It's patched, but no earlier plugin defines it"
                + (loadsLater ? $": {id.Namespace} loads after {pluginId}, unless {pluginId}'s plugin.json names it in its dependencies." : "."), "",
                follows: _lost.Has(id) || _lost.InCycle(pluginId, id.Namespace));
            LoseElements(null);
            return;
        }
        // Merged into a copy, so that a patch refused partway leaves the record as it was. What nothing has looked into is shared with the
        // original rather than copied, so it costs little.
        var merged = (JsonObject)target.DeepClone();
        var layouts = _layouts.TryGetValue(id, out var written) ? written.Clone() : new ListOps.Layouts();
        var (touched, added) = (new List<string>(), new List<string>());
        if (!MergePatch.TryApply(merged, patch, type, touched.Add, pluginId, layouts, out var problems, added.Add))
        {
            foreach (var (path, message) in problems)
                Refuse(message, path, follows: _lost.HasElementAt(id, path));
            LoseElements(target);
            return;
        }
        _records[id] = merged;
        _layouts[id] = layouts;
        if (_earlier is { } earlier)
            Own(earlier, _below?._earlier, id, versions => [.. versions]).Add(target);
        foreach (var path in added)
            Own(_addedBy, _below?._addedBy, id, theirs => new(theirs))[path] = pluginId;
        NoteSource(file, index, id, isPatch: true, touched, patch);

        // The elements the patch would have added to the record's keyed lists.
        void LoseElements(JsonObject? target)
        {
            foreach (var (field, value) in patch)
            {
                if (value is not JsonArray elements || RecordSchema.Find(type, field)?.Keyed is not { } keyed)
                    continue;
                var there = (target?[field] as JsonArray ?? []).Select(keyed.KeyOf).ToHashSet();
                foreach (var key in elements.Select(keyed.KeyOf).OfType<string>().Where(k => !there.Contains(k)))
                    _lost.AddElement(id, key);
            }
        }
    }

    /// <summary>Notes the paths an object set, on the record for its plugin, and for a mod's, where the object is.</summary>
    private void NoteSource(RecordFile file, int? index, RecordId id, bool isPatch, List<string> paths, JsonObject says)
    {
        var pluginId = file.Plugin.Manifest.Id;
        foreach (var path in paths)
            AddSetter(id, path, pluginId);
        if (pluginId == RecordId.BaseNamespace)
            return;
        Own(_sources, _below?._sources, id, sources => [.. sources]).Add(new RecordSource(file.Plugin, file.Name, index, isPatch, paths) { Says = says });
    }

    /// <summary>What's kept of a record, to add to: made if there's none, and a copy where it's still the set's beneath (<see cref="With"/>).</summary>
    private static T Own<T>(Dictionary<RecordId, T> kept, Dictionary<RecordId, T>? beneath, RecordId id, Func<T, T> copy) where T : class, new()
    {
        if (!kept.TryGetValue(id, out var value))
            kept[id] = value = new T();
        else if (beneath is not null && beneath.TryGetValue(id, out var theirs) && ReferenceEquals(theirs, value))
            kept[id] = value = copy(value);
        return value;
    }

    private void AddSetter(RecordId id, string path, string pluginId)
    {
        var paths = Own(_setters, _below?._setters, id, theirs => theirs.ToDictionary(p => p.Key, p => new List<string>(p.Value)));
        if (!paths.TryGetValue(path, out var list))
            paths[path] = list = [];
        if (list.Count == 0 || list[^1] != pluginId)
            list.Add(pluginId);
    }

    private static bool IsUnreadable(Exception e) => e is IOException or UnauthorizedAccessException;

    /// <summary>A file's text, or null if it can't be read at all.</summary>
    private static string? TextOf(string path)
    {
        try
        {
            return Encoding.UTF8.GetString(PluginJson.ReadFile(path).Span);
        }
        catch (Exception e) when (IsUnreadable(e))
        {
            return null;
        }
    }

    private static int? LineOf(Exception e) => e is JsonException { LineNumber: { } line } ? (int)line + 1 : null;

    /// <summary>What went wrong reading a file, without the place, which a problem has of its own.</summary>
    private static string Reason(Exception e) => e is JsonException ? TrimMessage(e.Message) : e.Message;

    /// <summary>What went wrong reading a file and on which line, for a message that has nowhere else to say it.</summary>
    internal static string ReasonAndLine(Exception e) => LineOf(e) is { } line ? $"line {line}: {Reason(e)}" : Reason(e);
}
