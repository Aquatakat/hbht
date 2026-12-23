using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace HBHT.Plugins;

/// <summary>
/// The keyed lists whose keys are their elements' positions (<see cref="KeyedListAttribute.Positional"/>): a script's nodes, which the
/// script runner finds node <i>i</i> of at <i>i</i>. The record's definer numbers its elements; a plugin that adds one to another's record
/// names it in its own namespace, <c>"mymod:offerWork"</c>, so that two plugins' elements never share a key, nor one a number the
/// definer may take. A field that names an element (<see cref="KeyOfAttribute"/>, a node's <c>links</c>) may give either.
/// <para>
/// The record is read (<see cref="PluginSet.TryGet{T}"/>) with every name turned into a position, as ADR 0004's handles are: after the
/// numbered elements' highest, in the load order of the names' plugins, then by name. Positions never leave the process: a save holds
/// none. A removed element leaves its position empty; nothing shifts.
/// </para>
/// </summary>
public static partial class PositionalLists
{
    /// <summary>A name of an element: a plugin's ID, a colon, and a name of letters, digits and underscores.</summary>
    public const string NamePattern = "^[a-z0-9_]+:[A-Za-z0-9_]+$";

    [GeneratedRegex(NamePattern)]
    private static partial Regex Name();

    /// <summary>Whether <paramref name="text"/> is an element's name, and its plugin's ID.</summary>
    public static bool IsName(string text, out string plugin)
    {
        plugin = Name().IsMatch(text) ? text[..text.IndexOf(':', StringComparison.Ordinal)] : "";
        return plugin.Length > 0;
    }

    /// <summary>
    /// What a patch may key an element of a positional list by: an element it adds by a name in <paramref name="plugin"/>'s namespace; one
    /// it merges into or removes by the key it has. An <see cref="InvalidDataException"/> otherwise.
    /// </summary>
    internal static void CheckPatchKey(JsonValue key, bool exists, bool remove, string? plugin, string path)
    {
        // An example name for the list's elements: a map object's, or a script node's.
        var example = $"{plugin ?? "mymod"}:{(path.StartsWith("objects[", StringComparison.Ordinal) ? "shrine" : "offerWork")}";
        if (key.TryGetValue(out string? text))
        {
            if (!IsName(text, out var owner))
                throw new InvalidDataException($"{path}: \"{text}\" isn't a name for an element: a plugin's ID, a colon and a name, such as \"{example}\".");
            if (!exists && !remove && plugin is not null && owner != plugin)
                throw new InvalidDataException($"{path}: {plugin} adds an element named in {owner}'s namespace; it names its own \"{plugin}:…\".");
        }
        else if (!key.TryGetValue(out int number) || number < 0)
        {
            throw new InvalidDataException($"{path}: a key is a number the record's definer gave, or a plugin's name for its own.");
        }
        else if (!exists && !remove)
        {
            throw new InvalidDataException($"{path}: there's no element {number} to patch, and only the record's definer numbers its elements: name a new one in your namespace, such as \"{example}\".");
        }
    }

    /// <summary>A place a positional list's key is written: a field of an object, or an element of a list in one.</summary>
    internal readonly record struct KeyRef(string Path, JsonObject Holder, string Field, int? Element, string List, bool IsOwnKey)
    {
        public JsonNode? Value => Element is { } i ? (Holder[Field] as JsonArray)?[i] : Holder[Field];

        public void Set(JsonNode value)
        {
            if (Element is { } i)
                ((JsonArray)Holder[Field]!)[i] = value;
            else
                Holder[Field] = value;
        }
    }

    /// <summary>The record's positional lists, by their JSON names.</summary>
    internal static IEnumerable<RecordSchema.Property> Lists(Type type) =>
        RecordSchema.Properties(type).Values.Where(p => p.Keyed is { Positional: true });

    /// <summary>Every place in <paramref name="json"/>, an object of <paramref name="type"/>, that writes a positional list's key.</summary>
    internal static List<KeyRef> Refs(JsonObject json, Type type)
    {
        var refs = new List<KeyRef>();
        Walk(json, type, "", refs, null);
        return refs;
    }

    /// <param name="of">The list that it's an element of, or null for none.</param>
    private static void Walk(JsonObject json, Type type, string prefix, List<KeyRef> refs, RecordSchema.KeyedList? of)
    {
        type = RecordSchema.Concrete(type, json);
        foreach (var (field, value) in json)
        {
            if (value is null || RecordSchema.Find(type, field) is not { } property)
                continue;
            var path = prefix + field;
            if (property.KeyOf is { } list)
            {
                // The list's own key field, in one of its elements, rather than another field that names one, such as a node's then.
                var own = of?.Keys[0] == field && prefix.StartsWith(list + "[", StringComparison.Ordinal) && prefix.IndexOf('.', StringComparison.Ordinal) == prefix.Length - 1;
                if (value is JsonArray keys)
                {
                    for (var i = 0; i < keys.Count; i++)
                        refs.Add(new KeyRef($"{path}[{i}]", json, field, i, list, false));
                }
                else
                {
                    refs.Add(new KeyRef(path, json, field, null, list, own));
                }
            }
            else if (value is JsonArray elements && RecordSchema.ElementType(property.Type) is { } elementType)
            {
                for (var i = 0; i < elements.Count; i++)
                {
                    if (elements[i] is JsonObject o)
                        Walk(o, elementType, $"{path}[{property.Keyed?.KeyOf(o) ?? i.ToString(System.Globalization.CultureInfo.InvariantCulture)}].", refs, property.Keyed);
                }
            }
            else if (value is JsonObject nested && RecordSchema.DictionaryTypes(Nullable.GetUnderlyingType(property.Type) ?? property.Type) is { } map)
            {
                foreach (var (key, item) in nested)
                {
                    if (item is JsonObject o)
                        Walk(o, map.Value, $"{path}.{key}.", refs, null);
                }
            }
            else if (value is JsonObject o)
            {
                Walk(o, Nullable.GetUnderlyingType(property.Type) ?? property.Type, path + ".", refs, null);
            }
        }
    }

    /// <summary>
    /// The positions of a positional list's elements by key, as <see cref="RecordSchema.KeyedList.KeyOf"/> spells them: a number is its
    /// own; the names follow the highest number, ordered by <paramref name="loadIndex"/> of their plugins, then by name.
    /// </summary>
    public static Dictionary<string, int> Positions(JsonArray? elements, string keyField, Func<string, int> loadIndex)
    {
        var positions = new Dictionary<string, int>(StringComparer.Ordinal);
        var names = new List<string>();
        var next = 0;
        foreach (var element in elements ?? [])
        {
            if ((element as JsonObject)?[keyField] is not JsonValue key)
                continue;
            if (key.TryGetValue(out int number))
            {
                positions.TryAdd(number.ToString(System.Globalization.CultureInfo.InvariantCulture), number);
                next = Math.Max(next, number + 1);
            }
            else if (key.TryGetValue(out string? name) && IsName(name, out _))
            {
                names.Add(name);
            }
        }
        foreach (var name in names.Distinct(StringComparer.Ordinal)
            .OrderBy(n => loadIndex(n[..n.IndexOf(':', StringComparison.Ordinal)])).ThenBy(n => n, StringComparer.Ordinal))
            positions[name] = next++;
        return positions;
    }

    /// <summary>
    /// <paramref name="json"/> as the engine reads it: every name of a positional list's element turned into its position
    /// (<see cref="Positions"/>), a key that names no element into -1, and each positional list in order of position. A record that names
    /// none is returned as it is; otherwise a copy. <paramref name="names"/> are the names of the elements a plugin named, by list and position, which
    /// <see cref="Name"/> attaches to the record read from it. Null when nothing was named.
    /// </summary>
    public static JsonObject Resolve(JsonObject json, Type type, Func<string, int> loadIndex, out Dictionary<string, Dictionary<int, string>>? names)
    {
        names = null;
        var concrete = RecordSchema.Concrete(type, json);
        var lists = Lists(concrete).ToList();
        if (lists.Count == 0 || !Refs(json, concrete).Any(r => r.Value is JsonValue v && v.TryGetValue(out string? _)))
            return json;
        var copy = (JsonObject)json.DeepClone();
        names = [];
        foreach (var list in lists)
        {
            var keyField = list.Keyed!.Keys[0];
            var positions = Positions(copy[list.Name] as JsonArray, keyField, loadIndex);
            var named = names[list.Name] = [];
            foreach (var (key, position) in positions)
            {
                if (IsName(key, out _))
                    named[position] = key;
            }
            foreach (var r in Refs(copy, concrete).Where(r => r.List == list.Name))
            {
                if (r.Value is JsonValue v && v.TryGetValue(out string? name))
                    r.Set(JsonValue.Create(positions.GetValueOrDefault(name, -1)));
            }
            if (copy[list.Name] is JsonArray elements)
            {
                var sorted = elements.Select(e => e?.DeepClone()).OrderBy(e => (e as JsonObject)?[keyField] is JsonValue k && k.TryGetValue(out int p) ? p : int.MaxValue).ToList();
                copy[list.Name] = new JsonArray([.. sorted]);
            }
        }
        return copy;
    }

    /// <summary>
    /// A setter path into the record as it's read (<c>objects[471].arrival</c>) as the merged record spells it, a named element by its name
    /// (<c>objects[mymod:door].arrival</c>).
    /// </summary>
    public static string Rename(string path, Dictionary<string, Dictionary<int, string>>? names)
    {
        if (names is null)
            return path;
        foreach (var (list, named) in names)
        {
            var open = list.Length;
            if (!path.StartsWith(list + "[", StringComparison.Ordinal) || path.IndexOf(']', open) is not (> 0 and var close)
                || !int.TryParse(path.AsSpan(open + 1, close - open - 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var position)
                || !named.TryGetValue(position, out var name))
                continue;
            return $"{list}[{name}]{path[(close + 1)..]}";
        }
        return path;
    }

    // The names of elements a plugin named, beside the elements read rather than in them, so a record's equality is untouched.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, string> _names = [];

    /// <summary>
    /// The name a plugin gave an element of a positional list, such as <c>mymod:shrine</c>, or null for a numbered one: what the element's
    /// key is in JSON and in any ID that names it, where its key field holds its position. Known for an element of a record the plugin set read;
    /// an element made in code, or copied with <c>with</c>, has none.
    /// </summary>
    public static string? NameOf(object element) => _names.TryGetValue(element, out var name) ? name : null;

    /// <summary>Attaches the names <see cref="Resolve(JsonObject, Type, Func{string, int}, out Dictionary{string, Dictionary{int, string}}?)"/> gave to the elements of <paramref name="record"/> read from its copy.</summary>
    public static T Name<T>(T record, Dictionary<string, Dictionary<int, string>>? names) where T : class
    {
        if (names is null)
            return record;
        var properties = RecordSchema.Properties(record.GetType());
        foreach (var (list, named) in names)
        {
            if (named.Count == 0 || !properties.TryGetValue(list, out var property) || property.Member?.GetValue(record) is not System.Collections.IEnumerable elements
                || property.Keyed is not { } keyed || RecordSchema.Properties(keyed.ElementType).GetValueOrDefault(keyed.Keys[0])?.Member is not { } keyMember)
                continue;
            foreach (var element in elements)
            {
                if (element is not null && keyMember.GetValue(element) is int position && named.TryGetValue(position, out var name))
                    _names.AddOrUpdate(element, name);
            }
        }
        return record;
    }
}
