using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>A record or asset in a <see cref="PluginCatalog"/>.</summary>
/// <param name="HasRecord">Whether a plugin defines the record. Scenes, textures and UI images are assets alone.</param>
/// <param name="Assets">Its asset files, by extension.</param>
/// <param name="Summary">A line about it for the editor's list, such as a map set's name and size.</param>
/// <param name="Imported">The Borg a base-game record names as its source, such as a chunk's Borg9, when its ID isn't one.</param>
public sealed record CatalogEntry(RecordId Id, bool HasRecord, IReadOnlyList<AssetFile> Assets, string Summary, int? Imported = null)
{
    /// <summary>
    /// The Borg a base-game record or asset was imported from: its key, for those keyed by archive index, else the one it names,
    /// as a chunk names its Borg9.
    /// </summary>
    public int? Borg => Id.Namespace == RecordId.BaseNamespace && RecordTypes.Info(Id.Type).Key == KeyKind.Borg
        ? Id.HexValue
        : Imported;

    public AssetFile? Asset(string extension) => Assets.FirstOrDefault(a => a.Extension == extension);
}

/// <summary>Where a record names another: the naming record, and the field's path in it, such as <c>objects[3].models[0].model</c>.</summary>
public sealed record RecordReference(RecordId From, string Path);

/// <summary>
/// What the editor browses in a <see cref="PluginSet"/>: every record and asset, with a summary
/// line each, and which records name which (Bethesda's "use info"). Any string field that parses
/// as a record ID counts as a reference, so new record types need no code here.
/// </summary>
public sealed class PluginCatalog
{
    private readonly Dictionary<RecordId, CatalogEntry> _entries;
    private readonly Dictionary<RecordId, List<RecordReference>> _references;
    // What the entries' summaries looked at besides their own records, for those that did.
    private readonly Dictionary<RecordId, SetReads> _reads;

    private PluginCatalog(PluginSet plugins, Dictionary<RecordId, CatalogEntry> entries, Dictionary<RecordId, List<RecordReference>> references,
        Dictionary<RecordId, SetReads> reads)
    {
        Plugins = plugins;
        _entries = entries;
        _references = references;
        _reads = reads;
        Entries = [.. entries.Values.OrderBy(e => e.Id, InOrder)];
    }

    /// <summary>The order of <see cref="Entries"/>: by type, then namespace, then key, shorter ones first.</summary>
    internal static Comparer<RecordId> InOrder { get; } = Comparer<RecordId>.Create((a, b) =>
        string.CompareOrdinal(a.Type, b.Type) is var type and not 0 ? type
        : string.CompareOrdinal(a.Namespace, b.Namespace) is var by and not 0 ? by
        : a.Key.Length != b.Key.Length ? a.Key.Length.CompareTo(b.Key.Length)
        : string.CompareOrdinal(a.Key, b.Key));

    public PluginSet Plugins { get; }

    /// <summary>By type, then namespace, then key.</summary>
    public IReadOnlyList<CatalogEntry> Entries { get; }

    public IEnumerable<string> Types => Entries.Select(e => e.Id.Type).Distinct();

    public CatalogEntry? Find(RecordId id)
    {
        SetReads.Now?.Entries.Add(id);
        return Peek(id);
    }

    /// <summary><see cref="Find"/> without noting that it was looked at.</summary>
    internal CatalogEntry? Peek(RecordId id) => _entries.GetValueOrDefault(id);

    /// <summary>The records that name <paramref name="id"/>, whether or not it exists, in the entries' order.</summary>
    public IReadOnlyList<RecordReference> ReferencesTo(RecordId id)
    {
        SetReads.Now?.Referred.Add(id);
        return [.. PeekReferences(id).OrderBy(r => r.From, InOrder)];
    }

    internal IReadOnlyList<RecordReference> PeekReferences(RecordId id) => _references.GetValueOrDefault(id) ?? [];

    /// <summary>Reads every record and lists every asset. The base plugin takes a second or two.</summary>
    public static PluginCatalog Build(PluginSet plugins)
    {
        // Nearly all of it is reading the records' files, which the processors share, each record's part put together in order after.
        var records = plugins.Ids.ToArray();
        var named = new Dictionary<RecordId, List<RecordReference>>[records.Length];
        Parallel.For(0, records.Length, i => FindReferences(records[i], plugins.GetJson(records[i]), named[i] = []));
        var references = new Dictionary<RecordId, List<RecordReference>>();
        foreach (var (to, from) in named.SelectMany(n => n))
        {
            if (references.TryGetValue(to, out var list))
                list.AddRange(from);
            else
                references[to] = from;
        }

        var assets = plugins.Assets().Concat(plugins.Lua.All).ToLookup(a => a.Id);
        var all = records.Concat(assets.Select(g => g.Key)).Distinct().ToArray();
        var made = new (CatalogEntry Entry, SetReads? Reads)[all.Length];
        Parallel.For(0, all.Length, i =>
        {
            var read = new Dictionary<RecordId, SetReads>();
            made[i] = (Entry(plugins, all[i], assets[all[i]], references, read), read.GetValueOrDefault(all[i]));
        });
        var (entries, reads) = (new Dictionary<RecordId, CatalogEntry>(all.Length), new Dictionary<RecordId, SetReads>());
        foreach (var (entry, read) in made)
        {
            entries[entry.Id] = entry;
            if (read is not null)
                reads[entry.Id] = read;
        }
        return new PluginCatalog(plugins, entries, references, reads);
    }

    /// <summary>
    /// The catalog of the plugins after a mod's edits, as <see cref="Build"/> would make it, from this one: what names and what's named by the
    /// records that changed, and the lines that say something of them. This one stays as it is.
    /// </summary>
    internal PluginCatalog Update(PluginSet plugins, SetChange change)
    {
        var (entries, references, reads) = (new Dictionary<RecordId, CatalogEntry>(_entries), new Dictionary<RecordId, List<RecordReference>>(_references),
            new Dictionary<RecordId, SetReads>(_reads));
        var (were, are) = (new Dictionary<RecordId, List<RecordReference>>(), new Dictionary<RecordId, List<RecordReference>>());
        foreach (var id in change.Records)
        {
            FindReferences(id, Plugins.GetJson(id), were);
            FindReferences(id, plugins.GetJson(id), are);
        }
        var renamed = were.Keys.Union(are.Keys).ToList();
        foreach (var id in renamed)
        {
            List<RecordReference> now = [.. (references.GetValueOrDefault(id) ?? []).Where(r => !change.Records.Contains(r.From)), .. are.GetValueOrDefault(id) ?? []];
            if (now.Count > 0)
                references[id] = now;
            else
                references.Remove(id);
        }

        // An asset with no record says how many records use it, and a map set how many chunks it has.
        var again = change.Records.Concat(change.Named.Where(n => n.Type != RecordTypes.MapObject)).Concat(change.LuaFiles)
            .Concat(renamed.Where(id => entries.GetValueOrDefault(id) is { HasRecord: false }))
            .Concat(_reads.Where(r => change.Affects(r.Value)).Select(r => r.Key)).ToHashSet();
        var (before, after) = (ChunkIndex.For(Plugins), ChunkIndex.For(plugins));
        if (before != after && change.Records.Any(id => id.Type == RecordTypes.Chunk && before.CellOf(id) != after.CellOf(id)))
            again.UnionWith(entries.Keys.Where(id => id.Type is RecordTypes.Chunk or RecordTypes.MapSet or RecordTypes.Trigger));
        var assets = again.Count == 0 ? null : plugins.Assets().Concat(plugins.Lua.All).Where(a => again.Contains(a.Id)).ToLookup(a => a.Id);
        foreach (var id in again)
        {
            reads.Remove(id);
            if (plugins.Contains(id) || assets!.Contains(id))
                entries[id] = Entry(plugins, id, assets![id], references, reads);
            else
                entries.Remove(id);
        }
        return new PluginCatalog(plugins, entries, references, reads);
    }

    /// <summary>This catalog over another set of plugins with the same records.</summary>
    internal PluginCatalog Over(PluginSet plugins) => new(plugins, _entries, _references, _reads);

    private static CatalogEntry Entry(PluginSet plugins, RecordId id, IEnumerable<AssetFile> assets, Dictionary<RecordId, List<RecordReference>> references,
        Dictionary<RecordId, SetReads> reads)
    {
        var files = assets.OrderBy(a => a.Extension, StringComparer.Ordinal).ToList();
        var json = plugins.GetJson(id);
        var read = new SetReads();
        var summary = read.Note(() =>
        {
            try
            {
                return Summary(plugins, id, json, files, ChunkIndex.For(plugins), references.GetValueOrDefault(id)?.Count ?? 0);
            }
            catch (Exception e) when (e is InvalidOperationException or FormatException or IOException or JsonException)
            {
                return $"‹{e.Message}›";
            }
        });
        // Where the chunks are is every entry's to know, and looked at as a whole when it changes.
        read.Types.Remove(RecordTypes.Chunk);
        read.Read.Remove(id);
        if (read.Read.Count + read.Named.Count + read.Types.Count > 0 || read.Everything)
            reads[id] = read;
        return new CatalogEntry(id, json is not null, files, summary, ImportedBorg(id, json));
    }

    /// <summary>
    /// The Borg9 a base chunk came from, which keys the collision it names (<see cref="ChunkRecord.Collision"/>, <c>aidyn:collision/0x1436</c>).
    /// </summary>
    private static int? ImportedBorg(RecordId id, JsonObject? json) =>
        id.Namespace == RecordId.BaseNamespace && id.Type == RecordTypes.Chunk && BorgOf(json?["collision"]) is { } borg ? borg : null;

    /// <summary>The archive index a base asset's ID is keyed by, such as 0x1436 of <c>aidyn:collision/0x1436</c>, or null.</summary>
    internal static int? BorgOf(JsonNode? id) =>
        id is JsonValue value && value.TryGetValue(out string? text) && RecordId.TryParse(text, out var parsed)
        && parsed.Namespace == RecordId.BaseNamespace && RecordTypes.TryInfo(parsed.Type)?.Key == KeyKind.Borg
            ? parsed.HexValue
            : null;

    private static void FindReferences(RecordId from, JsonObject? record, Dictionary<RecordId, List<RecordReference>> references)
    {
        // The way to where it's looking: fields' names and elements' places. It's written out only for a reference, as a chunk has tens of thousands of other values.
        var way = new List<(string? Field, int At)>();
        foreach (var (field, value) in record ?? [])
        {
            if (field != "id")
                In(value, (field, 0));
        }

        void In(JsonNode? node, (string?, int) step)
        {
            way.Add(step);
            switch (node)
            {
                case JsonObject o:
                    foreach (var (key, value) in o)
                        In(value, (key, 0));
                    break;
                case JsonArray a:
                    for (var i = 0; i < a.Count; i++)
                        In(a[i], (null, i));
                    break;
                case JsonValue v when v.GetValueKind() == JsonValueKind.String && v.GetValue<string>() is var text && text.IndexOf(':', StringComparison.Ordinal) is > 0 and var colon
                    && (text.IndexOf('/', colon) > 0 && RecordId.TryParse(text, out var to) || text.EndsWith(".lua", StringComparison.Ordinal) && LuaFiles.TryIdOf(text, out to)):
                    if (!references.TryGetValue(to, out var list))
                        references[to] = list = [];
                    list.Add(new RecordReference(from, Path()));
                    break;
                // A menu names flags and settings its own way, in a bind or among words.
                case JsonValue v when from.Type == RecordTypes.Menu && v.GetValueKind() == JsonValueKind.String:
                    foreach (var named in MenuModels.NamedIn(v.GetValue<string>()).Distinct())
                    {
                        if (!references.TryGetValue(named, out var its))
                            references[named] = its = [];
                        its.Add(new RecordReference(from, Path()));
                    }
                    break;
            }
            way.RemoveAt(way.Count - 1);
        }

        string Path()
        {
            var path = new StringBuilder();
            foreach (var (name, at) in way)
                _ = name is null ? path.Append(CultureInfo.InvariantCulture, $"[{at}]") : path.Append(path.Length == 0 ? "" : ".").Append(name);
            return path.ToString();
        }
    }

    /// <summary>
    /// What a map object is, such as "Npc: Male Commoner" or "Teleporter patioL2": its kind's name
    /// (<see cref="MapObjectKinds"/>), and the one detail that tells it from others of its kind.
    /// </summary>
    public string Describe(MapObject? o) => o switch
    {
        ScriptObject d => $"Script object {d.Label}",
        PartyObject m => $"{MapObjectKinds.Name(m)}: {Find(m.Entity)?.Summary ?? m.Entity.ToString()}",
        TeleporterObject t => $"Teleporter {t.Label}",
        ContainerObject c => Plugins.TryGet<ContainerKindRecord>(c.Kind)?.Name ?? $"Container: {c.Kind}",
        TripwireObject t => t.Does switch
        {
            SetFlagAction => "Tripwire: sets a flag",
            AnimateAction => "Tripwire: animates",
            ChangeCollisionAction => "Tripwire: changes collision",
            _ => "Tripwire",
        },
        ReferencePointObject r => $"Reference point {r.Key}",
        SceneObject s => s.Models.Count > 0 ? $"Scene object: {s.Models[0].Model}" : "Scene object",
        WanderNodeObject { Errand.Count: > 0 } n => $"{MapObjectKinds.Name(n)} with an errand",
        { } other => MapObjectKinds.Name(other),
        null => "Object",
    };

    /// <summary>What a map object's ID names and where, such as "Teleporter patioL2, in JundarInteriors K07".</summary>
    public string Describe(RecordId mapObject)
    {
        var chunk = ChunkRecord.ChunkOf(mapObject);
        var where = ChunkPlace.Of(Plugins, chunk)?.ToString() ?? $"chunk {chunk.Key}";
        return $"{Describe(ChunkRecord.Find(Plugins, mapObject))}, in {where}";
    }

    private static string Summary(PluginSet plugins, RecordId id, JsonObject? json, List<AssetFile> files, ChunkIndex chunks, int usedBy)
    {
        var parts = new List<string>();
        switch (id.Type)
        {
            case RecordTypes.MapSet when json is not null:
                parts.Add($"{(string?)json["label"]}, {Plural(chunks.In(id).Count, "chunk")}");
                break;
            case RecordTypes.Chunk:
                if (chunks.CellOf(id) is { } cell && plugins.TryGet<MapSetRecord>(cell.MapSet) is { } set)
                    parts.Add($"{set.Label} {ChunkRecord.NameOf(cell.Row, cell.Column)}");
                if (json is not null)
                {
                    var objects = json["objects"] as JsonArray ?? [];
                    parts.Add(objects.Count == 0 ? "no objects" : string.Join(", ", objects.OfType<JsonObject>()
                        .GroupBy(o => (string?)o["type"] ?? "?").Select(g => Plural(g.Count(), MapObjectKinds.Name(g.Key).ToLowerInvariant()))));
                }
                break;
            case RecordTypes.Actor when json is not null:
                parts.Add($"{Count(json["states"], "state")}, scene {Key(json["scene"])}");
                if (json["head"] is JsonObject head)
                    parts.Add($"head {Key(head["scene"])}");
                break;
            case RecordTypes.Terrain when json is not null:
                parts.Add($"sky {Key(json["skyImage"])}" + ((bool?)json["skyDrawn"] != true ? ", not drawn" : ""));
                break;
            case RecordTypes.Flag when json is not null:
                if (json["formula"] is JsonObject formula)
                    parts.Add("derived: " + formula.Deserialize<Records.FlagFormula>(PluginJson.Options)!.Describe());
                else if ((bool?)json["initial"] == true)
                    parts.Add("starts set");
                if ((string?)json["label"] is { } label)
                    parts.Add(label);
                if (json["journal"] is { } journal)
                    parts.Add($"journal entry {Key(journal)}");
                break;
            case RecordTypes.Trigger when plugins.TryGet<TriggerRecord>(id) is { } trigger:
                parts.Add(Describe(plugins, trigger, chunks));
                break;
            case RecordTypes.Journal when json is not null:
                parts.Add(Truncate((string?)json["text"] ?? "", 80));
                break;
            case RecordTypes.Script when json is not null:
                if ((string?)json["label"] is { } scriptLabel)
                    parts.Add(scriptLabel);
                var nodes = json["nodes"] as JsonArray ?? [];
                var first = nodes.OfType<JsonObject>().Select(n => (string?)n["text"]).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
                parts.Add($"{(string?)json["mode"]}, {Count(nodes, "node")}" + (first is null ? "" : $": {Truncate(first.Replace("\n", " ", StringComparison.Ordinal), 60)}"));
                break;
            case RecordTypes.Sequence when json is not null && ((string?)json["label"] is not null || plugins.FindRecording(id) is not null):
                if ((string?)json["label"] is { } called)
                    parts.Add(called);
                if (plugins.FindRecording(id) is { } recording && Assets.AssetCheck.Recording(recording) is { } sound)
                    parts.Add(string.Create(CultureInfo.InvariantCulture, $"{((bool?)json["recording"]?["music"] == true ? "music" : "a sound")}, {(sound.Seconds < 60 ? $"{sound.Seconds:0.#} s" : $"{(int)sound.Seconds / 60}:{(int)sound.Seconds % 60:00}")}"));
                break;
            case RecordTypes.Lua when plugins.Lua.SourceOf(id) is { } source:
                parts.Add(LuaSource.Of(source).Handlers is not { } handlers ? "functions that can't be told from here" : handlers.Count > 0 ? string.Join(", ", handlers.Keys) : "no functions to call");
                parts.Add(usedBy == 0 ? "called by nothing" : $"called by {Plural(usedBy, "record")}");
                break;
            case RecordTypes.Entity when json is not null:
                parts.Add((string?)json["name"] ?? "");
                break;
            case RecordTypes.Item when json is not null:
                parts.Add($"{(string?)json["name"]}, {(string?)json["kind"]}");
                break;
            case RecordTypes.Spell or RecordTypes.School or RecordTypes.Element or RecordTypes.Aspect or RecordTypes.Cinematic or RecordTypes.MenuStyle or RecordTypes.Setting when json is not null:
                parts.Add((string?)json["name"] ?? "");
                break;
            case RecordTypes.Shop when json is not null:
                parts.Add(KeeperOf(plugins, id) is { } keeper ? $"{keeper}'s shop" : "nobody's shop");
                parts.Add(json["stock"] is JsonArray { Count: > 0 } stock ? $"{Plural(stock.Count, "item")}" : "with nothing in it");
                break;
            case RecordTypes.Loot or RecordTypes.Request or RecordTypes.Grip or RecordTypes.Expression or RecordTypes.Shot or RecordTypes.Menu or RecordTypes.MenuLook when json is not null:
                parts.Add((string?)json["label"] ?? "");
                break;
            case RecordTypes.Stat when json is not null:
                parts.Add($"{(string?)json["name"]}, cap {(int?)json["baseCap"]}/{(int?)json["cap"]}");
                break;
            case RecordTypes.Skill or RecordTypes.WeaponSkill when json is not null:
                parts.Add($"{(string?)json["name"]}, training cost {(int?)json["trainingCost"] ?? 0}");
                break;
            case RecordTypes.Progression when json is not null:
                parts.Add(Count(json["levels"], "level"));
                break;
            case RecordTypes.Sky when json is not null:
                parts.Add($"{Count(json["stars"], "star")}, {Count(json["clouds"], "cloud")}, {Count(json["lensFlare"], "flare piece")}");
                break;
        }
        if (files.FirstOrDefault(f => f.Extension == "png") is { } png && Assets.PngHeader.Size(png.Path) is var (w, h))
            parts.Add($"{w}×{h}");
        if (json is null && parts.Count == 0)
            parts.Add(usedBy == 0 ? "used by nothing" : $"used by {Plural(usedBy, "record")}");
        return string.Join(", ", parts);
    }

    /// <summary>
    /// When a trigger goes off and what it does: its event, what that must be about (the subject, or the cheat code it checks for), and its
    /// ops, such as "A battle is over, about flag 978 (Met a goblin ambusher): set flag, heal in full".
    /// </summary>
    private static string Describe(PluginSet plugins, TriggerRecord trigger, ChunkIndex chunks)
    {
        var about = trigger.Subject is { } subject ? $", about {Named(subject)}"
            : (trigger.If ?? []).OfType<ScriptOp.CheckName>().FirstOrDefault(n => n.Between is null) is { } typed ? $" (“{typed.Text}”)"
            : "";
        var does = trigger.Do.Count == 0 ? "does nothing" : string.Join(", ", trigger.Do.Select(o => o.Name is { } op ? OpWords.Name(op) : "an op this build doesn't know").Distinct().Select(op => char.ToLowerInvariant(op[0]) + op[1..]));
        return $"{TriggerEvents.Of(trigger.On)?.Label ?? $"on {trigger.On}"}{about}{(trigger.Disabled ? ", disabled" : "")}: {does}";

        string Named(RecordId id)
        {
            if (chunks.CellOf(id) is { } cell && plugins.TryGet<MapSetRecord>(cell.MapSet) is { } set)
                return $"{set.Label} {ChunkRecord.NameOf(cell.Row, cell.Column)}";
            var name = plugins.PeekString(id, "name") ?? plugins.PeekString(id, "label");
            return $"{id.Type} {id.ShortName}" + (string.IsNullOrEmpty(name) ? "" : $" ({Truncate(name, 60)})");
        }
    }

    /// <summary>What a shop's keeper is called, or null where there's no telling.</summary>
    internal static string? KeeperOf(PluginSet plugins, RecordId shop) =>
        plugins.PeekString(shop, "shopkeeper") is { } text && RecordId.TryParse(text, out var keeper) && plugins.PeekString(keeper, "name") is { Length: > 0 } name ? name : null;

    /// <summary>The text cut to <paramref name="length"/> characters, with an ellipsis where it was.</summary>
    public static string Truncate(string text, int length) => text.Length <= length ? text : text[..(length - 1)] + "…";

    private static string Key(JsonNode? id) => (string?)id is { } s && RecordId.TryParse(s, out var r) ? r.ShortName : "?";

    private static string Count(JsonNode? list, string one) => Plural((list as JsonArray)?.Count ?? 0, one);

    private static string Plural(int n, string one) => string.Create(CultureInfo.InvariantCulture,
        $"{n:N0} {(n == 1 ? one : one.EndsWith('y') ? one[..^1] + "ies" : one + "s")}");
}
