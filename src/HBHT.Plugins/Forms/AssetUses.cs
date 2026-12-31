using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>What an asset with no name of its own is.</summary>
/// <param name="What">What it is, or where: "Female Commoner", "Barrel", "in Overworld J09". Empty where nothing has it.</param>
/// <param name="More">How many others it is as well, or where.</param>
/// <param name="Words">All that it's found by: whatever has it and what that is ("item", "container"), and wherever it is, in small letters.</param>
public sealed record AssetUse(string What, int More, string Words)
{
    /// <summary>Whether it's found by a search: it has each of the words that were typed.</summary>
    public bool Has(string search) => search.Length > 0 && search.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => Words.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether it's what was typed, from the start of a word, and not only where it stands: an arrow is one, and the map of the Barrows and what's in GoblinCamp are no arrow and no goblin.</summary>
    public bool Is(string search) => search.Length > 0 && !What.StartsWith("in ", StringComparison.Ordinal) && $" {What}".Contains($" {search}", StringComparison.OrdinalIgnoreCase);

    public static AssetUse None { get; } = new("", 0, "");

    /// <summary>For an image, which is drawn only where a record names it or the game's own code does (<see cref="MenuImages"/>), that neither has it.</summary>
    public static AssetUse Unused { get; } = new("nothing uses it", 0, "unused, nothing uses it");

    /// <summary>It in a few words: "Female Commoner and 3 more".</summary>
    public string Line => More == 0 ? What : string.Create(CultureInfo.InvariantCulture, $"{What} and {More:N0} more");
}

/// <summary>
/// What scenes, actors, images and textures are, told by what has them, as nearly all of them have only a number. It's followed up to something with a name: a scene is its actor's, which
/// is an entity's, which is "Goblin Scout". Scenery is told by where it stands, a container's model by its kind, a texture by what the scenes that have it are, and an image that the game's own code draws by
/// what the code says it is (<see cref="MenuImages.Of"/>).
/// </summary>
/// <remarks>Each is worked out as it's first asked for, from any thread, and kept for the catalog (<see cref="Of"/>). Textures need every scene's file looked at, so the first takes a moment.</remarks>
public sealed class AssetUses
{
    private static readonly ConditionalWeakTable<PluginCatalog, AssetUses> Made = [];

    // Which images each scene's file has, kept over edits, as those change no file.
    private static readonly ConcurrentDictionary<string, (DateTime Written, int[] Images)> Images = [];

    private readonly PluginCatalog _catalog;
    private readonly ConcurrentDictionary<RecordId, IReadOnlyList<Use>> _uses = [];
    private readonly ConcurrentDictionary<RecordId, AssetUse> _said = [];
    private readonly ConcurrentDictionary<RecordId, Dictionary<string, string>> _kinds = [];
    private readonly ConcurrentDictionary<RecordId, string> _names = [];
    private readonly Lazy<ILookup<RecordId, RecordId>> _scenesOf;

    private AssetUses(PluginCatalog catalog)
    {
        _catalog = catalog;
        _scenesOf = new Lazy<ILookup<RecordId, RecordId>>(ScenesOfTextures);
    }

    /// <summary>The one for a catalog.</summary>
    public static AssetUses Of(PluginCatalog catalog) => Made.GetValue(catalog, c => new AssetUses(c));

    /// <summary>Whether a type's records are known by what has them, as they've no names.</summary>
    public static bool IsFor(string type) => type is RecordTypes.Scene or RecordTypes.Actor or RecordTypes.Image or RecordTypes.Texture;

    /// <summary>What an asset is.</summary>
    public AssetUse this[RecordId id] => _said.GetOrAdd(id, Say);

    /// <inheritdoc cref="this[RecordId]"/>
    public AssetUse For(RecordId id) => this[id];

    // How much each tells of what it is, the most first.
    private enum Says
    {
        /// <summary>A name: whose body it is, which item, which barrel.</summary>
        What,
        /// <summary>What something with a name shows: a spell's light.</summary>
        Effect,
        /// <summary>Where it stands, or whose ground it is.</summary>
        Where,
        /// <summary>A record that names it and has no name itself.</summary>
        Record,
    }

    /// <param name="Of">What sort of thing it's by: "item", "container".</param>
    private readonly record struct Use(Says Says, string Name, string Of);

    private AssetUse Say(RecordId id)
    {
        var uses = Uses(id, 0);
        if (uses.Count == 0)
            return id.Type == RecordTypes.Image ? AssetUse.Unused : AssetUse.None;
        var best = uses.Min(u => u.Says);
        var first = uses.Where(u => u.Says == best).Select(u => u.Name).Distinct().ToList();
        return new AssetUse((best == Says.Where ? "in " : "") + first[0], first.Count - 1, string.Join(' ', uses.OrderBy(u => u.Says).Select(u => u.Name).Concat(uses.Select(u => u.Of)).Distinct()).ToLowerInvariant());
    }

    private IReadOnlyList<Use> Uses(RecordId id, int depth)
    {
        // An actor of a scene of a head: a mod's records might go round.
        if (depth > 3)
            return [];
        if (_uses.TryGetValue(id, out var known))
            return known;
        var uses = new List<Use>();
        var drawn = MenuImages.Of(id);
        // What it is in the game's own menus says more than which of them have it.
        foreach (var reference in _catalog.PeekReferences(id).Where(r => drawn is null || r.From.Type is not (RecordTypes.Menu or RecordTypes.MenuLook)).OrderBy(r => r.From, PluginCatalog.InOrder))
            uses.AddRange(Told(reference, depth));
        if (drawn is not null)
            uses.Add(new Use(Says.What, drawn, "menu"));
        if (id.Type == RecordTypes.Texture)
        {
            foreach (var scene in _scenesOf.Value[id])
                uses.AddRange(Uses(scene, depth + 1) is { Count: > 0 } by ? by : [new Use(Says.Record, NameOf(scene), "")]);
        }
        return _uses[id] = [.. uses.Distinct()];
    }

    private IEnumerable<Use> Told(RecordReference reference, int depth)
    {
        var (from, path) = reference;
        var type = FieldWords.TypeName(from.Type);
        switch (from.Type)
        {
            case RecordTypes.Actor:
                var whose = Uses(from, depth + 1);
                return whose.Count == 0 ? [new Use(Says.Record, NameOf(from), type)] : path.StartsWith("head", StringComparison.Ordinal) ? whose.Select(u => u with { Name = $"head of {u.Name}" }) : whose;
            case RecordTypes.Item or RecordTypes.Spell:
                return [path.Contains("missile", StringComparison.Ordinal) ? new Use(Says.What, $"missile of {NameOf(from)}", type)
                    : path.StartsWith("presentation", StringComparison.Ordinal) ? new Use(Says.Effect, $"effect of {NameOf(from)}", type) : new Use(Says.What, NameOf(from), type)];
            case RecordTypes.Chunk:
                var where = new Use(Says.Where, path.Contains("lternateScene", StringComparison.Ordinal) ? $"{NameOf(from)}, see-through" : NameOf(from), "");
                if (!path.StartsWith("objects[", StringComparison.Ordinal))
                    return [where];
                if (KindsIn(from).GetValueOrDefault(path[8..path.IndexOf(']', StringComparison.Ordinal)]) is not { } kind)
                    return [where];
                var state = path.Contains(".opened", StringComparison.Ordinal) ? ", opened" : path.Contains(".destroyed", StringComparison.Ordinal) ? ", destroyed" : "";
                return [new Use(Says.What, kind + state, "container"), where];
            case RecordTypes.Emitters when _catalog.Peek(RecordId.Parse($"{from.Namespace}:{RecordTypes.Scene}/{from.Key}")) is { } scene:
                return Uses(scene.Id, depth + 1) is { Count: > 0 } by ? by : [new Use(Says.Record, NameOf(scene.Id), "")];
            case RecordTypes.MapSet:
                return [new Use(Says.What, $"map of {NameOf(from)}", type)];
            default:
                return [new Use(RecordNames.Given(_catalog, from) is null ? Says.Record : Says.What, NameOf(from), type)];
        }
    }

    private string NameOf(RecordId id) => _names.GetOrAdd(id, i => RecordTypes.TryInfo(i.Type)?.Singleton == true ? FieldWords.TypeName(i.Type) : RecordNames.Of(_catalog, i));

    /// <summary>What a chunk's scene objects are the models of, by their place in it: the kind of the container that links to each.</summary>
    private Dictionary<string, string> KindsIn(RecordId chunk) => _kinds.GetOrAdd(chunk, id =>
    {
        var kinds = new Dictionary<string, string>();
        if (_catalog.Plugins.Peek(id)?["objects"] is not JsonArray objects || RecordSchema.Find(typeof(ChunkRecord), "objects")?.Keyed is not { } keyed)
            return kinds;
        var links = new Dictionary<string, string>();
        foreach (var o in objects)
        {
            if ((string?)o?["type"] == "container" && Text(o["link"]) is { } to && Text(o["kind"]) is { } of && RecordId.TryParse(of, out var kind))
                links[to] = NameOf(kind);
        }
        if (links.Count == 0)
            return kinds;
        for (var i = 0; i < objects.Count; i++)
        {
            if (keyed.KeyOf(objects[i]) is { } key && links.TryGetValue(ChunkRecord.ObjectId(id, key).ToString(), out var name))
                kinds[i.ToString(CultureInfo.InvariantCulture)] = name;
        }
        return kinds;
    });

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    private ILookup<RecordId, RecordId> ScenesOfTextures()
    {
        var scenes = _catalog.Entries.Where(e => e.Id.Type == RecordTypes.Scene && e.Asset("glb") is not null).Select(e => (e.Id, e.Asset("glb")!.Path)).ToArray();
        var images = new int[scenes.Length][];
        Parallel.For(0, scenes.Length, i => images[i] = ImagesIn(scenes[i].Path));
        return scenes.SelectMany((s, i) => images[i].Select(n => (Texture: RecordId.Hex(RecordTypes.Texture, n), s.Id))).ToLookup(x => x.Texture, x => x.Id);
    }

    /// <summary>The numbers of the textures in a scene's file, which names each by the Borg it came from.</summary>
    private static int[] ImagesIn(string path)
    {
        try
        {
            var written = File.GetLastWriteTimeUtc(path);
            if (Images.TryGetValue(path, out var known) && known.Written == written)
                return known.Images;
            using var file = File.OpenRead(path);
            Span<byte> header = stackalloc byte[20];
            file.ReadExactly(header);
            var json = new byte[Math.Clamp(BinaryPrimitives.ReadInt32LittleEndian(header[12..]), 0, (int)Math.Max(0, file.Length - header.Length))];
            file.ReadExactly(json);
            var found = new List<int>();
            var reader = new Utf8JsonReader(json);
            reader.Read();
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var isImages = reader.ValueTextEquals("images");
                reader.Read();
                if (!isImages)
                {
                    reader.Skip();
                    continue;
                }
                using var images = JsonDocument.ParseValue(ref reader);
                foreach (var image in images.RootElement.EnumerateArray())
                {
                    if (image.TryGetProperty("name", out var name) && SceneNames.TryImage(name.GetString() ?? "", out var borg1) && borg1 is >= 0 and <= 0xFFFF)
                        found.Add(borg1);
                }
                break;
            }
            int[] all = [.. found.Distinct()];
            Images[path] = (written, all);
            return all;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // What's wrong with it is its own page's to say.
            return [];
        }
    }
}
