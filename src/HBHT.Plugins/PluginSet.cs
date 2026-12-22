using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>A plugin folder and its manifest.</summary>
public sealed record Plugin(string Directory, PluginManifest Manifest)
{
    /// <summary>
    /// The plugin's text files as they're to be, the manifest, records and Lua, by their names from its folder with forward slashes, for a mod
    /// with edits that aren't saved (<see cref="Editing.ModProject.Snapshot"/>): all of them, so the folder's own aren't looked at and
    /// needn't be there. Null for a plugin read from its folder. Its assets are the folder's either way.
    /// </summary>
    public IReadOnlyDictionary<string, byte[]>? Files { get; init; }

    /// <summary>The record files' names, in the order their objects are merged.</summary>
    internal IEnumerable<string> RecordFiles() => Files is { } files
        ? files.Keys.Where(Editing.ModPaths.IsRecords).Order(Editing.ModPaths.LoadOrder)
        : Editing.ModFile.Names(Directory).Order(Editing.ModPaths.LoadOrder);

    /// <summary>A JSON file's bytes, without its byte order mark.</summary>
    internal ReadOnlyMemory<byte> ReadJson(string file) => Files is { } files ? PluginJson.WithoutMark(files[file]) : PluginJson.ReadFile(Path.Combine(Directory, file));

    /// <summary>The plugin's Lua files, by their paths in <c>lua/</c>.</summary>
    internal IEnumerable<string> LuaFiles()
    {
        var folder = Path.Combine(Directory, HBHT.Plugins.LuaFiles.Folder);
        return Files is { } files ? files.Keys.Where(f => f.StartsWith(HBHT.Plugins.LuaFiles.Folder + "/", StringComparison.Ordinal)).Select(f => f[(HBHT.Plugins.LuaFiles.Folder.Length + 1)..])
            : !System.IO.Directory.Exists(folder) ? []
            : System.IO.Directory.EnumerateFiles(folder, "*.lua", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/'));
    }

    /// <summary>A file's text, or null if it isn't there.</summary>
    internal string? ReadText(string file)
    {
        if (Files is { } files)
        {
            if (!files.TryGetValue(file, out var text))
                return null;
            using var reader = new StreamReader(new MemoryStream(text));
            return reader.ReadToEnd();
        }
        var path = Path.Combine(Directory, file.Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    /// <summary>Reads a folder's <c>plugin.json</c>. One that can't be read, or whose ID isn't one, throws what's wrong with it, without the file's name.</summary>
    public static Plugin Open(string directory)
    {
        var text = PluginJson.ReadFile(Path.Combine(directory, PluginManifest.FileName));
        PluginJson.CheckText(text);
        var manifest = JsonSerializer.Deserialize<PluginManifest>(text.Span, PluginJson.Options)
            ?? throw new InvalidDataException("It holds nothing.");
        if (!RecordId.TryParse($"{manifest.Id}:flag/0", out _))
            throw new InvalidDataException($"\"{manifest.Id}\" isn't a valid plugin ID ([a-z0-9_]+).");
        if ((manifest.Dependencies ?? []).Concat(manifest.LoadAfter ?? []).Any(id => id is null))
            throw new InvalidDataException("Its dependencies and loadAfter are lists of plugins' IDs, and one is null.");
        return new Plugin(directory, manifest);
    }
}

/// <summary>
/// A field that more than one plugin patched, and which one won (ADR 0005's conflict report). The record's definer isn't
/// among them: the base plugin sets every field of its records, and one mod patching a field is a patch, not a conflict.
/// </summary>
/// <param name="Path">
/// A field, such as <c>damage</c>, one of a nested object, such as <c>weapon.hit</c>, or through a keyed list (<see cref="KeyedListAttribute"/>)
/// a keyed element or a field in one: <c>objects[12]</c>, <c>objects[12].position</c>, <c>chunks[9,8].music</c>. A nested object a patch
/// replaces, as it had none or changed its kind, is set as a whole.
/// </param>
/// <param name="Plugins">The plugins that patched it, in load order; the last one's value holds.</param>
public sealed record FieldConflict(RecordId Record, string Path, IReadOnlyList<string> Plugins)
{
    public string Winner => Plugins[^1];
}

/// <summary>A record's asset file: the one <see cref="PluginSet.FindAsset"/> picks.</summary>
/// <param name="Plugin">The ID of the plugin it comes from.</param>
public sealed record AssetFile(RecordId Id, string Extension, string Path, string Plugin);

/// <summary>
/// The records and assets of plugins loaded in order, merged field by field (ADR 0005).
/// </summary>
/// <remarks>
/// A record file under <c>records/</c> holds one object or an array of them. An object with an
/// <c>id</c> is a new record in its plugin's namespace; one with a <c>patch</c> merges into an
/// earlier plugin's record as a JSON Merge Patch (RFC 7386), except that a keyed list merges element by element
/// (<see cref="MergePatch"/>). An object's <c>$schema</c>, for editors, is ignored. The base plugin's records of a type with a
/// <see cref="RecordTypeInfo.LazyFolder"/>, a file each named for its key, are indexed by their path and read when first asked for
/// (docs/systems/plugins.md#lazy-loading).
/// </remarks>
public sealed partial class PluginSet
{
    // The records read: every plugin's but the base plugin's lazily indexed ones (_lazy) until each is first asked for.
    private readonly ConcurrentDictionary<RecordId, JsonObject> _records = [];
    // The base plugin's records a file each, by ID, read on first use (docs/systems/plugins.md#lazy-loading). Fixed once the set has loaded.
    private readonly Dictionary<RecordId, string> _lazy;
    private readonly Lock _lazyLock = new();
    // By record, then setter path (FieldConflict.Path), the plugins that set it, in load order.
    private readonly Dictionary<RecordId, Dictionary<string, List<string>>> _setters;
    private readonly Dictionary<RecordId, string> _definedBy;
    // By record, then setter path, the plugin that added a keyed list's element, for those the record's definer didn't have.
    private readonly Dictionary<RecordId, Dictionary<string, string>> _addedBy;
    // By record a plugin patched, its lists as last written whole, which later plugins' list operations anchor to (ListOps).
    private readonly Dictionary<RecordId, ListOps.Layouts> _layouts;
    private readonly Dictionary<string, int> _loadIndex;

    // The set this one is with one more plugin (With), which keeps every record that plugin doesn't touch: _records and _typed have the rest.
    private readonly PluginSet? _below;

    /// <summary>An editor's pointer at the schema, allowed on any record object and ignored.</summary>
    public const string SchemaField = "$schema";

    // Records read as types, once each and after the merge: nothing changes the merged JSON once the set has loaded.
    // The runtime's audio thread and the editor's loading tasks read records as well as the main thread.
    private readonly ConcurrentDictionary<(RecordId, Type), object> _typed = new();
    private readonly ConcurrentDictionary<(string Type, Type), object> _typedAll = new();

    private PluginSet(IReadOnlyList<Plugin> plugins, List<LoadProblem> problems, LostRecords lost)
    {
        Plugins = plugins;
        (_loadProblems, _lost) = (problems, lost);
        _loadIndex = IndexOf(plugins);
        (_lazy, _setters, _definedBy, _addedBy, _layouts, _sources, _earlier) = ([], [], [], [], [], [], []);
    }

    /// <summary>A set with one more plugin, before that's merged. What the dictionaries hold is the other set's until it's written to (<c>Own</c>).</summary>
    private PluginSet(PluginSet below, Plugin plugin)
    {
        Plugins = [.. below.Plugins, plugin];
        (_loadProblems, _lost, _following) = ([.. below._loadProblems], below._lost.Copy(), below._following);
        _loadIndex = IndexOf(Plugins);
        _below = below;
        _lazy = below._lazy;
        (_setters, _definedBy, _addedBy, _layouts, _sources, _earlier) =
            (new(below._setters), new(below._definedBy), new(below._addedBy), new(below._layouts), new(below._sources), new(below._earlier ?? []));
    }

    private static Dictionary<string, int> IndexOf(IReadOnlyList<Plugin> plugins) =>
        plugins.Select((p, i) => (p.Manifest.Id, i)).ToDictionary(p => p.Id, p => p.i, StringComparer.Ordinal);

    /// <summary>The set this one is with one more plugin (<see cref="With"/>), or null.</summary>
    internal PluginSet? Below => _below;

    /// <summary>The records the last plugin defines or patches, for a set made by <see cref="With"/>.</summary>
    internal IEnumerable<RecordId> Touched => _records.Keys;

    /// <summary>The set that keeps a record as merged: this one, or where the last plugin doesn't touch it, the one beneath.</summary>
    private PluginSet KeeperOf(RecordId id) => _below is null || _records.ContainsKey(id) ? this : _below.KeeperOf(id);

    /// <summary>In load order.</summary>
    public IReadOnlyList<Plugin> Plugins { get; }

    /// <summary>The plugins' Lua files, compiled as they're first asked for, once for the set (docs/systems/lua.md).</summary>
    public LuaFiles Lua => LazyInitializer.EnsureInitialized(ref _lua, () => new LuaFiles(this));

    private LuaFiles? _lua;

    /// <summary>
    /// Every record's ID, read or not. The lazy index comes whole first, then the records read that aren't in it: the lazy index
    /// never changes after loading, while another thread may read one of its records at any moment, which listing the read records
    /// first and then the lazy ones not yet read let fall out of both.
    /// </summary>
    public IEnumerable<RecordId> Ids
    {
        get
        {
            SetReads.Now?.NoteEverything();
            return AllIds;
        }
    }

    private IEnumerable<RecordId> AllIds => _below is { } below ? below.AllIds.Concat(_records.Keys.Where(id => !below.HasRecord(id)))
        : _lazy.Keys.Concat(_records.Keys.Where(id => !_lazy.ContainsKey(id)));

    /// <summary>
    /// Every field that more than one plugin patched, by record then path (ADR 0005's conflict report): a field, at any depth of
    /// nested objects (<c>weapon.hit</c>), or a keyed list's element or a field in one. The record's definer doesn't count.
    /// </summary>
    public IEnumerable<FieldConflict> Conflicts => _setters
        .SelectMany(r => r.Value.Where(s => !s.Key.EndsWith(ListOps.SetterSuffix, StringComparison.Ordinal)).Select(s => new FieldConflict(r.Key, s.Key,
            ConflictingSetters(r.Value, s.Key, s.Value.Where(p => p != _definedBy.GetValueOrDefault(r.Key))))))
        .Where(c => c.Plugins.Count > 1)
        .OrderBy(c => c.Record.ToString(), StringComparer.Ordinal).ThenBy(c => c.Path, StringComparer.Ordinal);

    // A list replaced whole beside another plugin's operations on it conflicts with them; operations alone never do (ListOps).
    private List<string> ConflictingSetters(Dictionary<string, List<string>> paths, string path, IEnumerable<string> setters)
    {
        var plugins = setters.ToList();
        if (plugins.Count > 0 && paths.TryGetValue(path + ListOps.SetterSuffix, out var operators))
            return InLoadOrder(plugins.Union(operators, StringComparer.Ordinal));
        return plugins;
    }

    /// <summary>
    /// Reads every record of a type with a class (<see cref="RecordTypes.ClassOf"/>) strictly (<see cref="PluginJson.Strict"/>),
    /// once, and reports every one that can't be read, blaming the plugin that last set the field at fault: a field the type
    /// lacks, a kind no discriminator names, a null or a missing field the type doesn't allow, a value of the wrong shape, and
    /// a keyed list with two elements of one key. The records that read are kept, so later reads of them are what this read;
    /// a problem is a problem whichever plugin has it: an unknown field or
    /// kind in a mod is never what its author meant, and is an error rather than a warning so that it's found and not played
    /// around. The report starts with what loading left out (<see cref="LoadProblems"/>), and a problem that only follows from that, such as a
    /// reference to a record that was skipped, is counted there rather than listed.
    /// </summary>
    /// <param name="unread">
    /// Whether to read and check the base plugin's lazily indexed records that nothing has read yet (docs/systems/plugins.md#lazy-loading), as the editor and
    /// the import do; without, as the runtime starts, they're left unread.
    /// </param>
    public ValidationReport Validate(bool unread = true)
    {
        var targets = new ReferenceTargets(this);
        return Report(AllIds.Where(id => unread || IsRead(id)).Select(id => Check(id, targets, unread)));
    }

    /// <summary>What's wrong with one record.</summary>
    /// <param name="Following">How many more things are, which only follow from what loading left out.</param>
    internal readonly record struct RecordCheck(IReadOnlyList<RecordProblem> Problems, int Following);

    /// <summary>
    /// Checks one record, for <see cref="Validate"/> and for a set that's checked a part at a time (<see cref="SetChecks"/>), which goes by what
    /// this looked at in the set outside the record (<see cref="SetReads"/>), so whatever it asks of the set must be noted there.
    /// </summary>
    private RecordCheck Check(RecordId id, ReferenceTargets targets, bool unread = true)
    {
        if (RecordTypes.ClassOf(id.Type) is not { } type)
            return new RecordCheck([], 0);
        var (problems, following) = (new List<RecordProblem>(), 0);
        JsonObject json;
        try
        {
            json = Json(id)!;
        }
        catch (InvalidDataException e)
        {
            return new RecordCheck([new RecordProblem(id, "", Blame(id, ""), e.Message)], 0);
        }
        object? read = null;
        var readable = PositionalLists.Resolve(json, type, LoadIndex, out var names);
        try
        {
            read = PositionalLists.Name(readable.Deserialize(type, PluginJson.Strict)!, names);
        }
        catch (Exception e) when (IsMisread(e))
        {
            // The serializer's path is into the list as it's read, in order of position: a named element's key is its name again.
            var path = PositionalLists.Rename(SetterPath(readable, type, (e as JsonException)?.Path, out var at, out var value), names);
            problems.Add(new RecordProblem(id, path, Blame(id, path), EnumMessage(at, value) ?? TrimMessage(e.Message)));
        }
        // Read strictly even if a lenient read (TryGet, or a rule over an earlier record) has kept the record already; the one kept is still
        // the first one read. One with a null in a list isn't, as neither the rules nor any reader expects it.
        var record = CheckShape(id, json, type, "", problems) && read is not null ? KeeperOf(id)._typed.GetOrAdd((id, type), read) : null;
        following += CheckKeys(id, json, type, problems);
        // A base record no other plugin set was checked as the import ended (docs/systems/plugins.md#references).
        if (unread || _setters.TryGetValue(id, out var set) && set.Values.Any(p => p.Any(plugin => plugin != RecordId.BaseNamespace)))
        {
            foreach (var (path, to, message, kind) in targets.Problems(json, type))
            {
                if (kind == ProblemKind.Dangling && _lost.Has(to))
                    following++;
                else
                    problems.Add(new RecordProblem(id, path, Blame(id, path), message, kind));
            }
        }
        foreach (var (path, message) in RecordRules.All.SelectMany(rules => rules(record, this)))
            problems.Add(new RecordProblem(id, path, Blame(id, path, rule: true), message, ProblemKind.Rule));
        following += problems.RemoveAll(p => _lost.HasElementAt(p.Record, p.Path));
        return new RecordCheck(problems, following);
    }

    /// <summary>The report of the records' checks, with what loading left out and what's only seen across records.</summary>
    private ValidationReport Report(IEnumerable<RecordCheck> checks)
    {
        var (problems, following) = (new List<RecordProblem>(), _following);
        foreach (var check in checks)
        {
            problems.AddRange(check.Problems);
            following += check.Following;
        }
        // docs/formats/maps.md#chunks-in-the-base-plugin: one chunk to a cell, the later plugin's claim the problem.
        foreach (var (chunk, holder) in ChunkIndex.For(this).Clashes)
            problems.Add(new RecordProblem(chunk, "", Blame(chunk, ""), $"It claims the cell {holder} already has.", ProblemKind.Rule));
        // docs/systems/items.md#shops: one shop to a keeper, the later plugin's claim the problem. The base's own second would be the ROM's,
        // of which 1.0 opens the first.
        foreach (var (shop, keeper, runs) in ShopIndex.For(this).Clashes)
        {
            if (Blame(shop, "shopkeeper") is var plugin && plugin != RecordId.BaseNamespace)
                problems.Add(new RecordProblem(shop, "shopkeeper", plugin, $"{keeper} already runs {runs}, and a keeper runs one shop: patch {runs}'s stock to change what they sell.", ProblemKind.Rule));
        }
        var lines = new SourceLines();
        return new ValidationReport([.. problems.OrderBy(p => p.Record.ToString(), StringComparer.Ordinal)
            .Select(p => SourceOf(p.Record, p.Path, p.Plugin) is { } source ? p with { File = source.File, Line = lines.Of(source.Plugin, source.File, source.Index) } : p)],
            _loadProblems, following);
    }

    /// <summary>What reading JSON as a record's type throws where it isn't one: mostly a <see cref="JsonException"/>, and for an object of no kind, of a type that's only its kinds, a <see cref="NotSupportedException"/>.</summary>
    private static bool IsMisread(Exception e) => e is JsonException or NotSupportedException;

    /// <summary>
    /// What a record's references name, for <see cref="Validate"/> (docs/systems/plugins.md#references): an ID of a type its field allows
    /// (<see cref="RefersToAttribute"/>), and one some plugin has. A type with a class is had as a record; a map object as an element of its
    /// chunk's objects; an asset (a scene, texture, image, sample, collision or fill) as a file under a plugin's <c>assets/</c>, of any
    /// extension; an animation, a clip in its scene's glTF with no file of its own, by its type alone, since finding it means reading its scene.
    /// A mod's own animation is refused: the engine finds a clip by its number (<c>SceneNames.Animation</c>), which a mod's key isn't.
    /// </summary>
    private sealed class ReferenceTargets(PluginSet set)
    {
        // A chunk's objects as they're keyed in JSON: a number or a plugin's name, as an ID's last segment spells it.
        private static readonly RecordSchema.KeyedList KeyedObjects = RecordSchema.Properties(typeof(ChunkRecord))["objects"].Keyed!;

        private readonly Dictionary<RecordId, HashSet<string>?> _objects = [];

        public IEnumerable<(string Path, RecordId To, string Message, ProblemKind Kind)> Problems(JsonObject json, Type type)
        {
            foreach (var reference in RecordSchema.References(json, type))
            {
                // Strict reading refuses what isn't an ID.
                if (!RecordId.TryParse(reference.Text, out var to) || reference.Property.Targets is not { } allowed)
                    continue;
                if (!allowed.Contains(to.Type))
                    yield return (reference.Path, to, $"{to} is {Article(to.Type)}, where {reference.Property.Name} names {Either(allowed)}.", ProblemKind.Reference);
                else if (to.Type == RecordTypes.Animation && to.Namespace != RecordId.BaseNamespace)
                    yield return (reference.Path, to, $"{to} names a mod's own animation, which the engine can't play yet: an actor plays the base game's clips, aidyn:animation/0xHHHH, by their numbers.", ProblemKind.Dangling);
                else if (!Has(to) && EngineNumbers.Of(to) is { } number)
                    yield return (reference.Path, to, number.Instead(to), ProblemKind.Dangling);
                else if (!Has(to))
                    yield return (reference.Path, to, $"{to} names {(RecordTypes.Info(to.Type).Class is null && to.Type != RecordTypes.MapObject ? "an asset" : "a record")} no plugin has.", ProblemKind.Dangling);
            }
        }

        private bool Has(RecordId id)
        {
            SetReads.Now?.Named.Add(id);
            if (RecordTypes.ClassOf(id.Type) is not null)
                return set.HasRecord(id);
            if (id.Type == RecordTypes.MapObject)
            {
                var chunk = ChunkRecord.ChunkOf(id);
                if (!_objects.TryGetValue(chunk, out var indexes))
                {
                    indexes = null;
                    try
                    {
                        if (set.Json(chunk)?["objects"] is JsonArray objects)
                            indexes = [.. objects.Select(KeyedObjects.KeyOf).OfType<string>()];
                    }
                    catch (InvalidDataException)
                    {
                        // Its chunk's file is at fault, which Validate reports where it reads it.
                    }
                    _objects[chunk] = indexes;
                }
                return indexes?.Contains(ChunkRecord.KeyOf(id)) == true;
            }
            if (id.Type == RecordTypes.Animation)
                return true;
            return set.HasAsset(id);
        }

        private static string Article(string type) => ("aeiou".Contains(type[0], StringComparison.Ordinal) ? "an " : "a ") + type;

        private static string Either(IReadOnlyList<string> types) => types.Count == 1 ? Article(types[0])
            : string.Join(", ", types.Take(types.Count - 1).Select(Article)) + " or " + Article(types[^1]);
    }

    /// <summary>
    /// The plugin that last set <paramref name="path"/> or what encloses it, else the record's definer. The base game's own records read, so where
    /// that's the base plugin it's the mod that last set something in <paramref name="path"/>, such as one that took a field out, or
    /// for a rule of fields together (<paramref name="rule"/>), the mod that last patched the record, which may have set the field it goes with.
    /// </summary>
    private string Blame(RecordId id, string path, bool rule = false)
    {
        var blamed = Setters(id, path) is { Count: > 0 } setters ? setters[^1] : _definedBy.GetValueOrDefault(id) ?? "?";
        return blamed == RecordId.BaseNamespace && _sources.TryGetValue(id, out var sources)
            && (sources.LastOrDefault(s => s.Paths.Any(p => IsIn(p, path))) ?? (rule ? sources[^1] : null)) is { } source ? source.Plugin.Manifest.Id : blamed;
    }

    /// <summary>Whether a setter path is <paramref name="enclosing"/> or in it; every path is in the whole record, <c>""</c>.</summary>
    internal static bool IsIn(string path, string enclosing) => enclosing.Length == 0
        || path.StartsWith(enclosing, StringComparison.Ordinal) && (path.Length == enclosing.Length || path[enclosing.Length] is '.' or '[');

    /// <summary>
    /// The setter path (<see cref="FieldConflict.Path"/>) that a serializer's path, such as <c>$.objects[3].reach</c>, falls
    /// in: a keyed list's position becomes its element's key, so that the setters of that element are found; an unkeyed
    /// list's position stays, and the setters of the list are.
    /// </summary>
    private static string SetterPath(JsonObject record, Type type, string? jsonPath, out RecordSchema.Property? at, out JsonNode? value)
    {
        var path = "";
        JsonNode? node = record;
        Type? current = type;
        RecordSchema.Property? property = null;
        var rest = jsonPath is { Length: > 1 } && jsonPath.StartsWith('$') ? jsonPath.AsSpan(1) : [];
        while (rest.Length > 0)
        {
            if (rest[0] == '.')
            {
                var end = rest[1..].IndexOfAny(".[");
                var field = end < 0 ? rest[1..].ToString() : rest[1..(end + 1)].ToString();
                rest = end < 0 ? [] : rest[(end + 1)..];
                path = path.Length == 0 ? field : path + "." + field;
                property = RecordSchema.Find(current, field);
                node = (node as JsonObject)?[field];
                current = property is null ? null : node is JsonObject o ? RecordSchema.Concrete(property.Type, o) : property.Type;
            }
            else if (rest[0] == '[')
            {
                var close = rest.IndexOf(']');
                if (close < 0 || !int.TryParse(rest[1..close], CultureInfo.InvariantCulture, out var position))
                    break;
                rest = rest[(close + 1)..];
                var list = node as JsonArray;
                node = list is not null && position < list.Count ? list[position] : null;
                var elementType = current is null ? null : RecordSchema.ElementType(current);
                path += $"[{(property?.Keyed?.KeyOf(node) ?? position.ToString(CultureInfo.InvariantCulture))}]";
                current = elementType is null ? null : node is JsonObject element ? RecordSchema.Concrete(elementType, element) : elementType;
                property = null;
            }
            else
            {
                break;
            }
        }
        (at, value) = (property, node);
        return path;
    }

    /// <summary>What's wrong with a name an enum's field has that isn't one of its members, which the serializer says only of the field's object.</summary>
    private static string? EnumMessage(RecordSchema.Property? at, JsonNode? value)
    {
        if (at is null || (Nullable.GetUnderlyingType(at.Type) ?? at.Type) is not { IsEnum: true } type
            || value is not JsonValue v || !v.TryGetValue(out string? text))
            return null;
        var names = string.Join(", ", Enum.GetNames(type));
        return type.IsDefined(typeof(FlagsAttribute), false)
            ? $"\"{text}\" isn't {type.Name}' members, separated by commas: {names}."
            : $"\"{text}\" isn't one of {type.Name}' members: {names}.";
    }

    [GeneratedRegex(@"System\.Collections\.Generic\.IReadOnlyList`1\[([^\[\]]+)\]")]
    private static partial Regex ListType();

    [GeneratedRegex(@"^The JSON property '(.+)' could not be mapped to any \.NET member")]
    private static partial Regex UnknownField();

    [GeneratedRegex(@"was missing required properties including: (.+)\.$")]
    private static partial Regex MissingFields();

    private static string TrimMessage(string message)
    {
        foreach (var place in new[] { " Path: $", " LineNumber: " })
        {
            var cut = message.IndexOf(place, StringComparison.Ordinal);
            if (cut >= 0)
                message = message[..cut];
        }
        if (UnknownField().Match(message) is { Success: true } unknown)
            return $"There's no field called \"{unknown.Groups[1].Value}\" here.";
        if (MissingFields().Match(message) is { Success: true } missing)
            return $"It needs its {missing.Groups[1].Value.Replace('\'', '"')}.";
        return ListType().Replace(message.Replace("HBHT.Plugins.Records.", "", StringComparison.Ordinal), "a list of $1")
            .Replace(" Consider updating its nullability annotation.", "", StringComparison.Ordinal);
    }

    /// <summary>
    /// What's wrong with the keys of a record's positional lists (<see cref="PositionalLists"/>): an element named in a namespace other than
    /// the plugin's that added it, and a key written to name an element that isn't there, which names the plugin that removed it, if one did.
    /// Returns how many name one that loading left out, which aren't problems of their own.
    /// </summary>
    private int CheckKeys(RecordId id, JsonObject json, Type type, List<RecordProblem> problems)
    {
        var concrete = RecordSchema.Concrete(type, json);
        var lists = PositionalLists.Lists(concrete).ToList();
        var following = 0;
        if (lists.Count == 0)
            return following;
        var exact = _setters.GetValueOrDefault(id);
        var refs = PositionalLists.Refs(json, concrete);
        foreach (var list in lists)
        {
            var keyed = list.Keyed!;
            var keys = new HashSet<string>(((json[list.Name] as JsonArray) ?? []).Select(keyed.KeyOf).OfType<string>(), StringComparer.Ordinal);
            foreach (var r in refs.Where(r => r.List == list.Name))
            {
                if (r.Value is not JsonValue value)
                    continue;
                var key = value.TryGetValue(out string? text) ? text : value.ToJsonString();
                if (text is not null && !PositionalLists.IsName(text, out _))
                {
                    problems.Add(new RecordProblem(id, r.Path, Blame(id, r.Path), $"\"{text}\" isn't a name for one of {list.Name}: a plugin's ID, a colon and a name, such as \"mymod:offerWork\"."));
                    continue;
                }
                if (r.IsOwnKey)
                {
                    // The plugin that added it names it: the definer, or the first to patch it in.
                    var adder = exact?.GetValueOrDefault($"{list.Name}[{key}]") is [var first, ..] && first != _definedBy.GetValueOrDefault(id) ? first : _definedBy.GetValueOrDefault(id);
                    if (text is not null && PositionalLists.IsName(text, out var owner) && adder is not null && owner != adder)
                        problems.Add(new RecordProblem(id, r.Path, adder, $"{adder} names one of its {list.Name} in {owner}'s namespace; it names its own \"{adder}:…\"."));
                    continue;
                }
                if (keys.Contains(key))
                    continue;
                if (_lost.HasElement(id, key))
                {
                    following++;
                    continue;
                }
                var writer = Blame(id, r.Path);
                var remover = exact?.GetValueOrDefault($"{list.Name}[{key}]") is { Count: > 0 } touched ? touched[^1] : null;
                if (remover is null)
                {
                    // The base game's names are all there, but for a mod that replaces the list.
                    var replacer = writer == RecordId.BaseNamespace ? Blame(id, $"{list.Name}[{key}]") : writer;
                    problems.Add(new RecordProblem(id, r.Path, replacer, $"It names {list.Name}[{key}], which isn't there.", ProblemKind.Rule));
                    continue;
                }
                var blamed = LoadIndex(remover) > LoadIndex(writer) ? remover : writer;
                problems.Add(new RecordProblem(id, r.Path, blamed,
                    $"It names {list.Name}[{key}], which {remover} removed, and {writer} {(writer == remover ? "still names it" : "names it")}.", ProblemKind.Rule));
            }
        }
        return following;
    }

    /// <summary>
    /// What strict reading lets through: an object of a polymorphic type without its discriminator, which reads as the base
    /// kind, a null in a list or map whose elements can't be, and a keyed list with two elements of one key. <paramref name="type"/> is the
    /// declared type, before the discriminator. Returns false for a null, which no reader expects.
    /// </summary>
    private bool CheckShape(RecordId id, JsonObject json, Type type, string prefix, List<RecordProblem> problems)
    {
        var whole = true;
        var kinds = RecordSchema.DerivedTypes(type);
        if (kinds.Count > 0 && json[RecordSchema.DiscriminatorField(type)!] is null)
        {
            var path = prefix.TrimEnd('.');
            problems.Add(new RecordProblem(id, path, Blame(id, path), $"{(path.Length == 0 ? "The record" : path)} lacks its type: one of {string.Join(", ", kinds.Select(k => k.Discriminator))}."));
        }
        type = RecordSchema.Concrete(type, json);
        foreach (var (field, value) in json)
        {
            if (RecordSchema.Find(type, field) is not { } property)
                continue;
            if (value is JsonArray elements && RecordSchema.ElementType(property.Type) is { } elementType)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (var i = 0; i < elements.Count; i++)
                {
                    var key = property.Keyed?.KeyOf(elements[i]);
                    var path = $"{prefix}{field}[{key ?? i.ToString(CultureInfo.InvariantCulture)}]";
                    if (key is not null && !seen.Add(key))
                        problems.Add(new RecordProblem(id, path, Blame(id, path), $"Two elements of {prefix}{field} are keyed {key}."));
                    else if (elements[i] is JsonObject o)
                        whole &= CheckShape(id, o, elementType, path + ".", problems);
                    else if (elements[i] is null && !property.AllowsNullElements)
                        whole = Null(path);
                }
            }
            else if (value is JsonObject nested)
            {
                if (RecordSchema.DictionaryTypes(property.Type) is not { } map)
                {
                    whole &= CheckShape(id, nested, property.Type, $"{prefix}{field}.", problems);
                    continue;
                }
                foreach (var (key, held) in nested)
                {
                    if (held is JsonObject o)
                        whole &= CheckShape(id, o, map.Value, $"{prefix}{field}.{key}.", problems);
                    else if (held is null && !property.AllowsNullElements)
                        whole = Null($"{prefix}{field}.{key}");
                }
            }
        }
        return whole;

        bool Null(string path)
        {
            problems.Add(new RecordProblem(id, path, Blame(id, path), $"{path} is null, where there's to be a value."));
            return false;
        }
    }

    public bool Contains(RecordId id)
    {
        SetReads.Now?.Named.Add(id);
        return HasRecord(id);
    }

    private bool HasRecord(RecordId id) => _records.ContainsKey(id) || (_below?.HasRecord(id) ?? _lazy.ContainsKey(id));

    /// <summary>Whether the record has been read: every record but the base plugin's lazily indexed ones, until each is asked for (docs/systems/plugins.md#lazy-loading).</summary>
    public bool IsRead(RecordId id) => _records.ContainsKey(id) || _below?.IsRead(id) == true;

    /// <summary>The ID of the plugin that defines the record, or null if none does.</summary>
    public string? DefinedBy(RecordId id)
    {
        SetReads.Now?.Read.Add(id);
        return _definedBy.GetValueOrDefault(id);
    }

    /// <summary>Whether a mod says anything of a record, having made it or patched it, or for a map object, anything of it in its chunk.</summary>
    public bool IsModded(RecordId id)
    {
        if (id.Type != RecordTypes.MapObject)
            return Sources(id).Count > 0;
        var path = $"objects[{ChunkRecord.KeyOf(id)}]";
        return Sources(ChunkRecord.ChunkOf(id)).Any(s => !s.IsPatch || s.Paths.Any(p => IsIn(p, path)));
    }

    /// <summary>
    /// The plugins that set a field of the record, in load order, the definer among them. The last one's value holds.
    /// <paramref name="path"/> is a field, at any depth, or through a keyed list an element or a field in one, as
    /// <see cref="FieldConflict.Path"/> spells them; what set an enclosing path counts too, so <c>objects[12].position</c>
    /// lists whoever set the position, added or removed object 12, or replaced the list. An element a plugin added to another's record is that
    /// plugin's: whoever set the list before it didn't set anything of the element.
    /// </summary>
    public IReadOnlyList<string> Setters(RecordId id, string path)
    {
        SetReads.Now?.Read.Add(id);
        if (!_setters.TryGetValue(id, out var paths))
        {
            // A lazily indexed record no plugin patched: its definer set every field it has, and the whole record where it
            // can't be read (Validate blames a file that holds another record on it).
            if (!_lazy.ContainsKey(id))
                return [];
            try
            {
                return Json(id) is { } json && json.ContainsKey(TopField(path)) ? [_definedBy[id]] : [];
            }
            catch (InvalidDataException)
            {
                return path.Length == 0 ? [_definedBy[id]] : [];
            }
        }
        var plugins = new HashSet<string>(StringComparer.Ordinal);
        var added = _addedBy.GetValueOrDefault(id);
        foreach (var ancestor in Ancestors(path))
        {
            foreach (var plugin in (paths.GetValueOrDefault(ancestor) ?? []).Concat(paths.GetValueOrDefault(ancestor + ListOps.SetterSuffix) ?? []))
                plugins.Add(plugin);
            if (added?.GetValueOrDefault(ancestor) is { } by)
                plugins.RemoveWhere(p => LoadIndex(p) < LoadIndex(by));
        }
        return InLoadOrder(plugins);
    }

    /// <summary>The plugins other than the record's definer that patched any of its fields, in load order.</summary>
    public IReadOnlyList<string> Patchers(RecordId id)
    {
        SetReads.Now?.Read.Add(id);
        if (!_setters.TryGetValue(id, out var paths))
            return [];
        var definer = _definedBy.GetValueOrDefault(id);
        return InLoadOrder(paths.Values.SelectMany(p => p).Where(p => p != definer).ToHashSet(StringComparer.Ordinal));
    }

    /// <summary>A setter path's top-level field: <c>objects</c> of <c>objects[12].position</c>.</summary>
    private static string TopField(string path)
    {
        var end = path.AsSpan().IndexOfAny('.', '[');
        return end < 0 ? path : path[..end];
    }

    /// <summary>Where a plugin stands in the load order, from 0, the base plugin's; past the end for a plugin that isn't loaded.</summary>
    public int LoadIndex(string plugin) => _loadIndex.GetValueOrDefault(plugin, int.MaxValue);

    /// <summary>
    /// Records in the order a list shows them: by their plugins' load order, the base game's first, then by key, by number
    /// where a key is one (a decimal or a base record's <c>0xHHHH</c>) and by name after those. A mod's keys are names
    /// (<see cref="RecordId"/>), so nothing may read one as a number.
    /// </summary>
    public IEnumerable<T> InOrder<T>(IEnumerable<T> records, Func<T, RecordId> id) => records
        .OrderBy(r => LoadIndex(id(r).Namespace))
        .ThenBy(r => KeyNumber(id(r)) is null ? 1 : 0)
        .ThenBy(r => KeyNumber(id(r)) ?? 0)
        .ThenBy(r => id(r).Key, StringComparer.Ordinal);

    private static long? KeyNumber(RecordId id) => id.Namespace != RecordId.BaseNamespace ? null
        : long.TryParse(id.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n
        : id.Key.StartsWith("0x", StringComparison.Ordinal) && long.TryParse(id.Key.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out n) ? n
        : null;

    private List<string> InLoadOrder(IEnumerable<string> plugins) => [.. plugins.OrderBy(p => _loadIndex.GetValueOrDefault(p, int.MaxValue))];

    /// <summary>
    /// A path and the paths that enclose it: <c>objects[12].position</c> is in <c>objects[12]</c>, which is in <c>objects</c>;
    /// <c>grid.origin</c> is in <c>grid</c>, where only <c>grid</c> is ever set.
    /// </summary>
    private static IEnumerable<string> Ancestors(string path)
    {
        var depth = 0;
        for (var i = 0; i < path.Length; i++)
        {
            switch (path[i])
            {
                case '[':
                    if (depth++ == 0)
                        yield return path[..i];
                    break;
                case ']':
                    if (--depth == 0 && i + 1 < path.Length)
                        yield return path[..(i + 1)];
                    break;
                case '.' when depth == 0 && i > 0 && path[i - 1] != ']':
                    yield return path[..i];
                    break;
            }
        }
        yield return path;
    }

    /// <summary>
    /// Every asset file, from the plugin that <see cref="FindAsset"/> would take it from. Files whose
    /// path isn't a record ID are left out.
    /// </summary>
    public IEnumerable<AssetFile> Assets()
    {
        SetReads.Now?.NoteEverything();
        return AssetFiles.Values;
    }

    private Dictionary<(RecordId, string), AssetFile>? _assetFiles;
    private HashSet<RecordId>? _assetIds;

    // Listed once: a set is what it was when it loaded.
    private Dictionary<(RecordId, string), AssetFile> AssetFiles => LazyInitializer.EnsureInitialized(ref _assetFiles, ListAssets);

    /// <summary>The IDs with an asset, or for a set with one more plugin (<see cref="With"/>), those that plugin has one for.</summary>
    internal HashSet<RecordId> AssetIds => LazyInitializer.EnsureInitialized(ref _assetIds, () => [.. AssetFiles.Values
        .Where(a => _below is null || a.Plugin == Plugins[^1].Manifest.Id).Select(a => a.Id)]);

    private bool HasAsset(RecordId id) => AssetIds.Contains(id) || _below?.HasAsset(id) == true;

    private Dictionary<(RecordId, string), AssetFile> ListAssets()
    {
        var found = _below is { } below ? new Dictionary<(RecordId, string), AssetFile>(below.AssetFiles) : [];
        foreach (var plugin in _below is null ? Plugins : [Plugins[^1]])
        {
            var root = Path.Combine(plugin.Directory, "assets");
            if (!Directory.Exists(root))
                continue;
            foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                // assets/<namespace>/<type>/<key>.<extension>, with nested keys as folders.
                var parts = Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var extension = Path.GetExtension(path);
                if (parts.Length < 3 || extension.Length < 2)
                    continue;
                parts[^1] = Path.GetFileNameWithoutExtension(parts[^1]);
                if (!RecordId.TryParse($"{parts[0]}:{parts[1]}/{string.Join('/', parts[2..])}", out var id))
                    continue;
                found[(id, extension[1..])] = new AssetFile(id, extension[1..], path, plugin.Manifest.Id);
            }
        }
        return found;
    }

    /// <summary>The merged record as JSON, read now if it hadn't been. It's the set's own: read it, don't change it.</summary>
    public JsonObject? GetJson(RecordId id)
    {
        SetReads.Now?.Read.Add(id);
        return Json(id);
    }

    /// <summary>The record's JSON without noting that it was looked at, or null for one that can't be read either.</summary>
    internal JsonObject? Peek(RecordId id)
    {
        try
        {
            return Json(id);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>
    /// The record's JSON: read already, or one of the base plugin's lazily indexed records, read now, as the same
    /// object for whichever threads ask (docs/systems/plugins.md#lazy-loading). A file that holds another record than its path names is an
    /// <see cref="InvalidDataException"/>.
    /// </summary>
    private JsonObject? Json(RecordId id)
    {
        if (_records.TryGetValue(id, out var json))
            return json;
        if (_below is { } below)
            return below.Json(id);
        if (!_lazy.TryGetValue(id, out var file))
            return null;
        JsonNode? read;
        try
        {
            // Outside the lock, so that threads reading different records don't wait for each other. Two that read one at once both parse it, and the first in is the record.
            read = JsonNode.Parse(File.ReadAllBytes(file), documentOptions: PluginJson.DocumentOptions);
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"{file}: {e.Message}", e);
        }
        var node = read as JsonObject
            ?? throw new InvalidDataException($"{file}: a file of the base plugin's {id.Type} records holds one object, {id}.");
        node.Remove(SchemaField);
        if (node["id"] is not JsonValue value || !value.TryGetValue(out string? text) || text != id.ToString())
            throw new InvalidDataException($"{file}: its path names {id}, so it holds that record and no other.");
        lock (_lazyLock)
        {
            if (!_records.TryGetValue(id, out json))
                _records[id] = json = node;
            return json;
        }
    }

    /// <summary>
    /// A top-level string field of a record, such as a chunk's <c>borg</c>, without reading the record if it hasn't been: a lazily
    /// indexed record's file is scanned for the field and not kept (docs/systems/plugins.md#lazy-loading). Null if the record or the field isn't there, or
    /// the field isn't a string.
    /// </summary>
    public string? PeekString(RecordId id, string field)
    {
        SetReads.Now?.Read.Add(id);
        if (_records.TryGetValue(id, out var json))
            return json[field] is JsonValue value && value.TryGetValue(out string? text) ? text : null;
        if (_below is { } below)
            return below.PeekString(id, field);
        if (!_lazy.TryGetValue(id, out var file))
            return null;
        var reader = new Utf8JsonReader(File.ReadAllBytes(file),
            new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            return null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var found = reader.ValueTextEquals(field);
            reader.Read();
            if (found)
                return reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
            reader.Skip();
        }
        return null;
    }

    /// <summary>The merged record, read as <typeparamref name="T"/>, which must be its type's class or a view of it (<see cref="RecordTypeInfo.Reads"/>).</summary>
    public T Get<T>(RecordId id) where T : class =>
        TryGet<T>(id) ?? throw new KeyNotFoundException(Contains(id) ? $"{id} can't be read as its type." : $"No record {id}.");

    /// <summary>
    /// The merged record, read as <typeparamref name="T"/>, or null if no plugin has it. It's read once: every call for
    /// the same record and type returns the same object, which <see cref="All{T}(string)"/> holds too. A
    /// <typeparamref name="T"/> that the record's type doesn't read as, such as a weather record asked of the combat ID, is
    /// an <see cref="ArgumentException"/>, whether or not the record exists. In a set loaded with a mod's mistakes in it
    /// (<see cref="LoadInstalledWithProblems"/>), a record the mod left unreadable is read as it was before, or is null too, and so is an ID of a type that
    /// doesn't read so.
    /// </summary>
    public T? TryGet<T>(RecordId id) where T : class
    {
        // With a mod's mistakes in the set, an ID of the wrong type may be one, where a record names another.
        if (_earlier is not null && !RecordTypes.Info(id.Type).Reads(typeof(T)))
            return null;
        CheckReads<T>(id.Type);
        SetReads.Now?.Read.Add(id);
        // What the last plugin doesn't touch is read once for every set over the one beneath.
        if (KeeperOf(id) is var keeper && keeper != this)
            return keeper.TryGet<T>(id);
        return Json(id) is { } json
            ? _typed.GetOrAdd((id, typeof(T)), static (key, state) => state.set.Read<T>(key.Item1, state.json), (set: this, json)) as T
            : null;
    }

    // What _typed holds for a record that can't be read, in a set with a mod's mistakes in it.
    private static readonly object Unreadable = new();

    private object Read<T>(RecordId id, JsonObject json) where T : class
    {
        var type = RecordTypes.ClassOf(id.Type);
        return _earlier is { } earlier && type is not null && _sources.ContainsKey(id)
            ? ReadAnyway<T>(id, json, type, earlier) ?? Unreadable
            : Read<T>(json, type, PluginJson.Options);
    }

    /// <summary>
    /// A record a mod wrote or patched, in a set that keeps going past mistakes: whole, however it's misspelt (an unknown field is skipped, as any
    /// read does, but a missing one or a null where the type allows none isn't let through, as nothing that uses the record expects one), or
    /// where it can't be, as it was before the last patch that left it readable. The base game's own version is always the last resort, so what the engine
    /// can't do without is there; a mod's own record that never read is null.
    /// </summary>
    private T? ReadAnyway<T>(RecordId id, JsonObject json, Type type, Dictionary<RecordId, List<JsonObject>> earlier) where T : class
    {
        foreach (var version in (earlier.GetValueOrDefault(id) ?? []).Append(json).Reverse())
        {
            // The usual read of a record that has nothing wrong, the one Validate's check makes too.
            foreach (var options in new[] { PluginJson.Strict, PluginJson.Whole })
            {
                try
                {
                    if (RecordSchema.HoldsNull(version, type))
                        break;
                    return Read<T>(version, type, options);
                }
                catch (Exception e) when (IsMisread(e))
                {
                }
            }
        }
        return null;
    }

    /// <summary>
    /// A record's merged JSON read as <typeparamref name="T"/>: its positional lists' names turned into positions
    /// (<see cref="PositionalLists.Resolve(JsonObject, Type, Func{string, int}, out Dictionary{string, Dictionary{int, string}}?)"/>), and the elements a plugin named knowing their names.
    /// </summary>
    private T Read<T>(JsonObject json, Type? type, JsonSerializerOptions options) where T : class
    {
        if (type is null)
            return json.Deserialize<T>(options)!;
        var readable = PositionalLists.Resolve(json, type, LoadIndex, out var names);
        return PositionalLists.Name(readable.Deserialize<T>(options)!, names);
    }

    /// <summary>Every merged record of a type, in the order of their IDs' spelling, each the object <see cref="TryGet{T}"/> returns, without those it returns none for.</summary>
    public IReadOnlyList<T> All<T>(string type) where T : class
    {
        CheckReads<T>(type);
        SetReads.Now?.Types.Add(type);
        return (IReadOnlyList<T>)_typedAll.GetOrAdd((type, typeof(T)), static (key, set) => set.IdsOf(key.Type)
            .Select(set.TryGet<T>).OfType<T>().ToList().AsReadOnly(), this);
    }

    /// <summary>The IDs of every record of a type, read or not, in the order of their spelling.</summary>
    public IReadOnlyList<RecordId> IdsOf(string type)
    {
        SetReads.Now?.Types.Add(type);
        return [.. AllIds.Where(id => id.Type == type).OrderBy(id => id.ToString(), StringComparer.Ordinal)];
    }

    /// <summary>Every merged record of the one type whose class is <typeparamref name="T"/> (<see cref="RecordTypes.Of{T}"/>).</summary>
    public IReadOnlyList<T> All<T>() where T : class => All<T>(RecordTypes.Of<T>().Name);

    /// <summary>
    /// The record of a type there's only one of, <c>aidyn:&lt;type&gt;/0</c>, such as <c>aidyn:camping/0</c>, the type being
    /// the one whose class is <typeparamref name="T"/> (<see cref="RecordTypes.SingletonOf{T}"/>). Plugins patch it rather
    /// than add another.
    /// </summary>
    public T Singleton<T>() where T : class => Get<T>(RecordTypes.SingletonOf<T>().SingletonId);

    /// <summary>As <see cref="Singleton{T}"/>, or null if no plugin has it.</summary>
    public T? TrySingleton<T>() where T : class => TryGet<T>(RecordTypes.SingletonOf<T>().SingletonId);

    private static void CheckReads<T>(string type)
    {
        if (!RecordTypes.Info(type).Reads(typeof(T)))
            throw new ArgumentException($"A {type} record doesn't read as {typeof(T).Name}.", nameof(T));
    }

    /// <summary>
    /// The file that provides <paramref name="id"/>'s asset, from the last plugin that has one:
    /// <c>assets/&lt;namespace&gt;/&lt;type&gt;/&lt;key&gt;.&lt;extension&gt;</c>.
    /// </summary>
    public string? FindAsset(RecordId id, string extension)
    {
        SetReads.Now?.Named.Add(id);
        var relative = Path.Combine([id.Namespace, id.Type, .. id.Key.Split('/')]) + "." + extension;
        for (var i = Plugins.Count - 1; i >= 0; i--)
        {
            var path = Path.Combine(Plugins[i].Directory, "assets", relative);
            if (File.Exists(path))
                return path;
        }
        return null;
    }

    private readonly ConcurrentDictionary<RecordId, (int Width, int Height)> _imageSizes = new();

    /// <summary>
    /// An image asset's width and height in pixels, from its PNG's header, read once; 0 × 0 if no plugin has it. The
    /// core places sprites and centres the minimap's pieces by it.
    /// </summary>
    public (int Width, int Height) ImageSize(RecordId image)
    {
        SetReads.Now?.Named.Add(image);
        // Looked up before it's added: the sky asks every frame, and the factory is a new delegate each call.
        return _imageSizes.TryGetValue(image, out var known) ? known
            : _imageSizes.GetOrAdd(image, id => FindAsset(id, "png") is { } png && HBHT.Plugins.Assets.PngHeader.Size(png) is { } size ? size : (0, 0));
    }
}

/// <summary>
/// How a patch merges into a record (ADR 0005): JSON Merge Patch (RFC 7386), where a scalar or a list replaces the old
/// value, an object merges field by field and <c>null</c> removes a field, except that an object whose discriminator the patch changes
/// (<c>type</c>, <c>op</c>) is replaced by the patch's, as its old kind's fields mean nothing to the new; a plain list given an object
/// of operations rather than a list is edited by them (<see cref="ListOps"/>); and a keyed list
/// (<see cref="KeyedListAttribute"/>) merges element by element. Each element of the patch's list names its element by
/// the key fields: one the record has merges into it as an object does, one it lacks is added at the end, and one with
/// <c>"$remove": true</c> is removed. In a positional list (a script's nodes) an element a patch adds is keyed by a name in the patching
/// plugin's namespace, never a number (<see cref="PositionalLists"/>). A record that lacks the list has it empty
/// (docs/systems/plugins.md#how-records-are-written), so the patch's elements are added to an empty one. A keyed list patched with
/// something other than a list is replaced like any other value.
/// </summary>
public static class MergePatch
{
    /// <summary>The field that removes a keyed list's element: <c>{ "index": 12, "$remove": true }</c>.</summary>
    public const string RemoveField = "$remove";

    /// <summary>
    /// Merges every field of <paramref name="patch"/> into <paramref name="target"/>, a record of class <paramref name="type"/>
    /// (null for a type without one, which merges as plain JSON), and tells <paramref name="touched"/> each path set: a
    /// field at any depth of nested objects, a keyed element added or removed, or a field in one (<see cref="FieldConflict.Path"/>), and
    /// a list's operations under its path and <see cref="ListOps.SetterSuffix"/>. What's wrong with the patch is an
    /// <see cref="InvalidDataException"/> (<see cref="TryApply"/>).
    /// </summary>
    /// <param name="plugin">The patching plugin, whose namespace an element it adds to a positional list is named in; null checks none.</param>
    /// <param name="layouts">The record's lists as last written whole, which list operations anchor to; null for this patch alone.</param>
    public static void Apply(JsonObject target, JsonObject patch, Type? type, Action<string> touched, string? plugin = null, ListOps.Layouts? layouts = null)
    {
        if (!TryApply(target, patch, type, touched, plugin, layouts, out var problems))
            throw new InvalidDataException(string.Join('\n', problems.Select(p => p.Message)));
    }

    /// <summary>
    /// <see cref="Apply"/>, or false with everything in the patch that can't merge: each field's or element's setter path, and what's wrong,
    /// which names the path too. The rest has merged by then, so <paramref name="target"/>, <paramref name="layouts"/> and what was touched are
    /// no use: hand it copies.
    /// </summary>
    /// <param name="added">Told the path of each keyed list's element the patch adds, which <paramref name="touched"/> is too.</param>
    public static bool TryApply(JsonObject target, JsonObject patch, Type? type, Action<string> touched, string? plugin, ListOps.Layouts? layouts,
        out IReadOnlyList<(string Path, string Message)> problems, Action<string>? added = null)
    {
        var merger = new Merger(touched, added, plugin, layouts ?? new ListOps.Layouts());
        merger.Apply(target, patch, type, "", null);
        problems = merger.Problems;
        return merger.Problems.Count == 0;
    }

    private sealed class Merger(Action<string> touched, Action<string>? added, string? plugin, ListOps.Layouts layouts)
    {
        /// <summary>What can't be merged, by setter path.</summary>
        public List<(string Path, string Message)> Problems { get; } = [];

        public void Apply(JsonObject target, JsonObject patch, Type? type, string prefix, IReadOnlyList<string>? skip)
        {
            foreach (var (field, value) in patch)
            {
                if (skip?.Contains(field) == true)
                    continue;
                var path = prefix + field;
                try
                {
                    ApplyField(target, field, value, type, path);
                }
                catch (InvalidDataException e)
                {
                    Problems.Add((path, e.Message));
                }
            }
        }

        private void ApplyField(JsonObject target, string field, JsonNode? value, Type? type, string path)
        {
            var property = RecordSchema.Find(type, field);
            if (property?.Keyed is { } keyed && value is JsonObject)
                throw new InvalidDataException($"{path} is a list keyed by {keyed.Describe}: a patch names its elements in a list, and list operations are for plain lists.");
            if (property is not null && value is JsonObject map && RecordSchema.DictionaryTypes(Nullable.GetUnderlyingType(property.Type) ?? property.Type) is not null
                && map.FirstOrDefault(f => ListOps.All.Contains(f.Key)).Key is { } operation)
                throw new InvalidDataException($"{path} is a map, which a patch merges key by key: \"{operation}\" is a list operation, and it isn't a list.");
            if (property?.Keyed is { } keyedList && value is JsonArray elements && (target[field] ?? (target[field] = new JsonArray())) is JsonArray existing)
            {
                foreach (var element in elements)
                {
                    try
                    {
                        ApplyElement(existing, element, keyedList, path);
                    }
                    catch (InvalidDataException e)
                    {
                        Problems.Add((keyedList.KeyOf(element) is { } key ? $"{path}[{key}]" : path, e.Message));
                    }
                }
            }
            else if (property is not null && RecordSchema.IsPlainList(property) && value is JsonObject operations)
            {
                ListOps.Apply(target, field, operations, path, layouts);
                touched(path + ListOps.SetterSuffix);
            }
            else if (value is JsonObject nested && target[field] is JsonObject into && property is not null && !Rekinds(property.Type, into, nested))
            {
                // Field by field, each path its own setter's (docs/systems/plugins.md).
                Apply(into, nested, RecordSchema.Concrete(property.Type, into), path + ".", null);
            }
            else
            {
                if (value is JsonObject replacing && property is not null && target[field] is JsonObject)
                    target[field] = Replacement(replacing, property.Type);
                else
                    Merge(target, field, value);
                layouts.Forget(path);
                touched(path);
            }
        }

        private void ApplyElement(JsonArray existing, JsonNode? patch, RecordSchema.KeyedList keyed, string path)
        {
            if (patch is not JsonObject o || keyed.KeyOf(o) is not { } key)
                throw new InvalidDataException($"{path} is a list keyed by {keyed.Describe}: each element of a patch is an object with {(keyed.Keys.Count == 1 ? "it" : "them")}.");
            var elementPath = $"{path}[{key}]";
            var at = -1;
            for (var i = 0; i < existing.Count && at < 0; i++)
            {
                if (keyed.KeyOf(existing[i]) == key)
                    at = i;
            }
            var remove = o[RemoveField] is JsonValue flag && flag.TryGetValue(out bool wanted) && wanted;
            if (keyed.Positional)
                PositionalLists.CheckPatchKey((JsonValue)o[keyed.Keys[0]]!, exists: at >= 0, remove, plugin, elementPath);
            if (remove)
            {
                if (at >= 0)
                    existing.RemoveAt(at);
            }
            else if (at < 0)
            {
                var element = (JsonObject)o.DeepClone();
                element.Remove(RemoveField);
                existing.Add(element);
                added?.Invoke(elementPath);
            }
            else if (Rekinds(keyed.ElementType, (JsonObject)existing[at]!, o))
            {
                existing[at] = Replacement(o, keyed.ElementType);
            }
            else
            {
                var current = (JsonObject)existing[at]!;
                Apply(current, o, RecordSchema.Concrete(keyed.ElementType, current), elementPath + ".", [.. keyed.Keys, RemoveField]);
                return;
            }
            layouts.Forget(elementPath);
            touched(elementPath);
        }
    }

    /// <summary>
    /// Whether a patch changes a polymorphic object's kind: its discriminator names another, so it replaces the object rather than merging
    /// into the old kind's fields.
    /// </summary>
    private static bool Rekinds(Type type, JsonObject current, JsonObject patch) =>
        RecordSchema.DiscriminatorField(Nullable.GetUnderlyingType(type) ?? type) is { } field && patch[field] is JsonValue kind
            && !JsonNode.DeepEquals(kind, current[field]);

    /// <summary>A patch's object as the whole new value, its nulls left out and its discriminator first, where the serializer reads it.</summary>
    private static JsonObject Replacement(JsonObject patch, Type type)
    {
        var replaced = new JsonObject();
        var discriminator = RecordSchema.DiscriminatorField(Nullable.GetUnderlyingType(type) ?? type);
        foreach (var (field, value) in patch.OrderBy(f => f.Key == discriminator ? 0 : 1))
        {
            if (field != RemoveField)
                Merge(replaced, field, value);
        }
        return replaced;
    }

    /// <summary>JSON Merge Patch of one field: <c>null</c> removes it, an object merges into an object, anything else replaces.</summary>
    private static void Merge(JsonObject target, string field, JsonNode? patch)
    {
        if (patch is null)
        {
            target.Remove(field);
        }
        else if (patch is JsonObject patchObject)
        {
            if (target[field] is not JsonObject existing)
                target[field] = existing = [];
            foreach (var (key, value) in patchObject)
                Merge(existing, key, value);
        }
        else
        {
            target[field] = patch.DeepClone();
        }
    }
}
