using System.Globalization;
using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>What records are called, for wherever one is named: by its name, its label or its text, and an asset or a record that has none by its type and key.</summary>
public static class RecordNames
{
    /// <summary>A record's name, such as "Maren's Bow", "Overworld I08" or "scene 0x34CF".</summary>
    public static string Of(PluginCatalog catalog, RecordId id) => Given(catalog, id) ?? $"{FieldWords.TypeName(id.Type)} {id.ShortName}";

    /// <summary>The name a record gives itself, or null for one that has none.</summary>
    public static string? Given(PluginCatalog catalog, RecordId id)
    {
        if (id.Type == RecordTypes.MapObject)
            return Object(catalog, id) is { } o ? OfObject(new ValueWords(catalog), o, ChunkRecord.KeyOf(id)) : null;
        if (id.Type == RecordTypes.Chunk)
            return ChunkPlace.Of(catalog.Plugins, id)?.ToString();
        if (id.Type == RecordTypes.Shop)
            return PluginCatalog.KeeperOf(catalog.Plugins, id) is { } keeper ? $"{keeper}'s shop" : null;
        if (id.Type == RecordTypes.Lua)
            return id.Key;
        if (Who.Is(id))
            return Who.NameOf(id);
        if (Grips.Is(id))
            return Grips.NameOf(id);
        if (Expressions.Is(id))
            return Expressions.NameOf(id);
        if (RecordTypes.ClassOf(id.Type) is null)
            return null;
        foreach (var field in CalledBy)
        {
            if (catalog.Plugins.PeekString(id, field) is { } name && !string.IsNullOrWhiteSpace(name))
                return PluginCatalog.Truncate(name.Trim().Replace('\n', ' '), 60);
        }
        return null;
    }

    // The fields that say what a record is called, whichever of them its type has, the first first.
    private static readonly string[] CalledBy = ["name", "label", "text"];

    /// <summary>
    /// The field of a type's records that has the words one's known by: its name or its label, or for a journal entry, which has neither, its text. Null for a type with nowhere to put any, as an actor,
    /// which goes by its ID alone.
    /// </summary>
    public static string? WordsOf(string type) => RecordTypes.ClassOf(type) is { } of ? CalledBy.FirstOrDefault(f => RecordSchema.Find(of, f)?.Type == typeof(string)) : null;

    /// <summary>Whether a type's records have a name or a label, which is what a new one's ID is made from.</summary>
    public static bool HasNames(string type) => WordsOf(type) is "name" or "label";

    /// <summary>A map object's, "Npc: Maren", or where its kind is all there is to say of it, with its number or name in its chunk.</summary>
    internal static string OfObject(ValueWords words, JsonNode? o, string key) =>
        words.Of(o, FieldType.Of(typeof(MapObject))) is var said && said.Contains(':', StringComparison.Ordinal) ? said : $"{said} {key}";

    private static JsonObject? Object(PluginCatalog catalog, RecordId id) =>
        FieldType.Of(typeof(ChunkRecord)) is var chunk && RecordSchema.Find(chunk.Type, "objects")!.Keyed is { } keyed
            ? (catalog.Plugins.GetJson(ChunkRecord.ChunkOf(id))?["objects"] as JsonArray)?.FirstOrDefault(o => keyed.KeyOf(o) == ChunkRecord.KeyOf(id)) as JsonObject : null;

    /// <summary>Whether there's something to open by an ID: a record, an asset, or an object its chunk has.</summary>
    public static bool IsThere(PluginCatalog catalog, RecordId id) => id.Type switch
    {
        RecordTypes.MapObject => Object(catalog, id) is not null,
        // One of the game's is in its scene's file, with none of its own.
        RecordTypes.Animation when id.Namespace == RecordId.BaseNamespace => true,
        RecordTypes.Who => true,
        RecordTypes.Grip when Grips.Is(id) => true,
        RecordTypes.Expression when Expressions.Is(id) => true,
        _ => catalog.Find(id) is not null,
    };

    /// <summary>The image that shows what a record is, an entity's portrait, an item's icon or an image itself; null for one with none.</summary>
    public static RecordId? PictureOf(PluginCatalog catalog, RecordId id)
    {
        if (id.Type is RecordTypes.Image or RecordTypes.Texture)
            return id;
        if (RecordTypes.TryInfo(id.Type)?.Class is not { } type)
            return null;
        foreach (var property in FieldType.PropertiesOf(type))
        {
            if (property.Targets is [RecordTypes.Image] && FieldType.Of(property).Kind == FieldKind.Link && catalog.Plugins.PeekString(id, property.Name) is { } image && RecordId.TryParse(image, out var picture))
                return picture;
        }
        return null;
    }

    /// <summary>What a record is called in the key of something that's for it: its own key where that's a name, <c>asked</c> for <c>sample:flag/asked</c>, or for the base game's, one made of what it's called.</summary>
    public static string KeyOf(PluginCatalog catalog, RecordId id) => ModSession.IdFor(id.Namespace != RecordId.BaseNamespace ? id.Key[(id.Key.LastIndexOf('/') + 1)..]
        : RecordTypes.TryInfo(id.Type)?.Singleton == true ? FieldWords.TypeName(id.Type) : Of(catalog, id));

    /// <summary>
    /// The key of a record that's made for another, from one of its links: the one its name makes, or for a type whose records have none, the key of what it's for, as a journal entry is
    /// <c>agreed_to_help</c> for the flag that gives it. What it says makes a poor key.
    /// </summary>
    public static string KeyFor(PluginCatalog catalog, string mod, string type, string typed, RecordId of) => KeyFor(catalog.Plugins, mod, type, HasNames(type) ? typed : KeyOf(catalog, of));

    /// <summary>The key a name makes, <c>marens_bow</c> for "Maren's Bow", with a number after it where the mod has a record by that; empty for a name with nothing to make it of. Of a text it's the first words.</summary>
    public static string KeyFor(PluginSet plugins, string mod, string type, string name)
    {
        const int Most = 48, MostOfText = 32;
        name = name.Trim();
        if (WordsOf(type) == "text" && name.Length > MostOfText && name.LastIndexOf(' ', MostOfText) is > 0 and var end)
            name = name[..end];
        var key = ModSession.IdFor(PluginCatalog.Truncate(name, Most).TrimEnd('…'));
        var free = key;
        for (var n = 2; key.Length > 0 && RecordId.TryParse($"{mod}:{type}/{free}", out var taken) && plugins.Contains(taken); n++)
            free = string.Create(CultureInfo.InvariantCulture, $"{key}_{n}");
        return free;
    }
}

/// <summary>A record a link may name.</summary>
/// <param name="Name">What it's called.</param>
/// <param name="Detail">More about it: what a list of records says, or for an asset, which says nothing itself, what uses it. Then its ID.</param>
public sealed record LinkChoice(RecordId Id, string Name, string Detail)
{
    /// <summary>For an asset with no name of its own, what it is, in a few words (<see cref="AssetUses"/>).</summary>
    public AssetUse? Use { get; init; }
}

/// <summary>
/// The records a link may name, to pick from by name, label, text or ID. It reads the catalog as it's made, which takes a moment for types with thousands, and may be kept as long as the
/// catalog is.
/// </summary>
public sealed class LinkSearch
{
    private readonly List<(LinkChoice Choice, string Named, string All)> _choices = [];
    private readonly int _near;

    /// <param name="types">The types it may be of (<see cref="FieldType.Targets"/>).</param>
    /// <param name="near">
    /// The record the link is in: the objects of a chunk are offered to its own before any others, which are found only by what's searched for.
    /// </param>
    public LinkSearch(PluginCatalog catalog, IReadOnlyList<string> types, RecordId? near = null)
    {
        // Those who go by a place come first, as they're few and there's no list to see them in.
        if (types.Contains(RecordTypes.Who))
        {
            foreach (var who in Who.All)
                Add(new LinkChoice(who, Who.NameOf(who), $"{Who.Means(who)} · {who}"));
        }
        if (types.Contains(RecordTypes.Grip))
        {
            foreach (var grip in Grips.All)
                Add(new LinkChoice(grip, Grips.NameOf(grip), $"{Grips.Means(grip)} · {grip}"));
        }
        if (types.Contains(RecordTypes.Expression))
        {
            foreach (var expression in Expressions.All)
                Add(new LinkChoice(expression, Expressions.NameOf(expression), $"{Expressions.Means(expression)} · {expression}"));
        }
        // A mod's own sounds come before the game's hundreds, which have only numbers.
        var entries = catalog.Entries.Where(e => types.Contains(e.Id.Type));
        if (types.Contains(RecordTypes.Sequence))
            entries = entries.OrderBy(e => e.Id.Type == RecordTypes.Sequence && e.Id.Namespace != RecordId.BaseNamespace ? 0 : 1);
        foreach (var entry in entries)
        {
            var given = RecordNames.Given(catalog, entry.Id);
            var name = given ?? $"{FieldWords.TypeName(entry.Id.Type)} {entry.Id.ShortName}";
            // What the summary says that the name doesn't.
            var detail = given is not null && entry.Summary.StartsWith(given.TrimEnd('…'), StringComparison.Ordinal) ? given.EndsWith('…') ? "" : entry.Summary[given.Length..].TrimStart(',', ' ') : entry.Summary;
            // What has no name is known by what has it.
            var use = given is null && AssetUses.IsFor(entry.Id.Type) ? AssetUses.Of(catalog)[entry.Id] : null;
            if (given is null && (use?.Line ?? Users(catalog, entry.Id)) is { Length: > 0 } users)
                detail = entry.HasRecord && detail.Length > 0 ? $"{users}; {detail}" : users;
            Add(new LinkChoice(entry.Id, name, detail.Length == 0 ? entry.Id.ToString() : $"{detail} · {entry.Id}") { Use = use }, use?.Words);
        }
        if (!types.Contains(RecordTypes.MapObject))
            return;
        var words = new ValueWords(catalog);
        var home = near is { Type: RecordTypes.MapObject } o ? ChunkRecord.ChunkOf(o) : near;
        foreach (var chunk in catalog.Entries.Where(e => e.Id.Type == RecordTypes.Chunk && e.HasRecord).OrderBy(e => e.Id == home ? 0 : 1))
        {
            var place = RecordNames.Of(catalog, chunk.Id);
            foreach (var element in catalog.Plugins.GetJson(chunk.Id)?["objects"] as JsonArray ?? [])
            {
                if (RecordSchema.Find(typeof(ChunkRecord), "objects")!.Keyed!.KeyOf(element) is { } key)
                    Add(new LinkChoice(ChunkRecord.ObjectId(chunk.Id, key), RecordNames.OfObject(words, element, key), $"in {place}"));
            }
            if (chunk.Id == home)
                _near = _choices.Count;
        }

        void Add(LinkChoice choice, string? words = null) => _choices.Add((choice, choice.Name.ToLowerInvariant(), $"{choice.Name} {choice.Id} {choice.Detail} {words}".ToLowerInvariant()));
    }

    /// <summary>How many there are in all.</summary>
    public int Count => _choices.Count;

    private static string Users(PluginCatalog catalog, RecordId id)
    {
        var users = catalog.PeekReferences(id).Select(r => r.From).Distinct().ToList();
        return users.Count == 0 ? "" : $"for {string.Join(", ", users.Take(2).Select(u => RecordNames.Of(catalog, u)))}{(users.Count > 2 ? string.Create(CultureInfo.InvariantCulture, $" and {users.Count - 2:N0} more") : "")}";
    }

    /// <summary>
    /// Those that hold every word that's typed, the likeliest first: whose key or whole name it is, then whose name starts with it, has a word that does, or has it at all, then
    /// those with no name that are what's typed, and last those with it elsewhere, whole words first. With nothing typed, all in their order.
    /// </summary>
    /// <param name="found">How many there are, of which the first <paramref name="most"/> are given.</param>
    public IReadOnlyList<LinkChoice> Find(string text, int most, out int found)
    {
        text = text.Trim().ToLowerInvariant();
        if (text.Length == 0)
        {
            found = _near > 0 ? _near : _choices.Count;
            return [.. _choices.Take(Math.Min(found, most)).Select(c => c.Choice)];
        }
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var all = _choices.Select((c, i) => (c.Choice, At: i, Rank: Rank(c, text, words))).Where(c => c.Rank < 9).ToList();
        found = all.Count;
        return [.. all.OrderBy(c => c.Rank).ThenBy(c => c.At < _near ? 0 : 1).ThenBy(c => c.At).Take(most).Select(c => c.Choice)];
    }

    private static int Rank((LinkChoice Choice, string Named, string All) choice, string text, string[] words)
    {
        var (key, id) = (choice.Choice.Id.Key, choice.Choice.Id.ToString());
        if (string.Equals(key, text, StringComparison.OrdinalIgnoreCase) || string.Equals(id, text, StringComparison.OrdinalIgnoreCase) || choice.Named == text)
            return 0;
        if (!words.All(w => choice.All.Contains(w, StringComparison.Ordinal)))
            return 9;
        return choice.Named.StartsWith(text, StringComparison.Ordinal) ? 1
            : choice.Named.Contains(" " + text, StringComparison.Ordinal) ? 2
            : words.All(w => choice.Named.Contains(w, StringComparison.Ordinal)) ? 3
            : id.Contains(text, StringComparison.OrdinalIgnoreCase) || choice.Choice.Use?.Is(text) == true ? 4
            // "male" is a word of "for Male Commoner", and only part of one of "for Female Commoner".
            : words.All(w => choice.All.StartsWith(w, StringComparison.Ordinal) || choice.All.Contains(" " + w, StringComparison.Ordinal)) ? 5 : 6;
    }
}
