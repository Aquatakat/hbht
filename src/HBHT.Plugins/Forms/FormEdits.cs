using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>
/// What can be done to a record's JSON by the gestures of a form: a value put in a field, an element added, copied, moved or taken out, an object made another kind. Each changes the record
/// handed to it, and what can't be is a <see cref="ModEditException"/> before anything is. They know nothing of mods: <see cref="RecordForm"/> is where they become edits.
/// </summary>
public static class FormEdits
{
    // ---- What a type says of a field -------------------------------------------------------------------------------------

    /// <summary>What a type says of one of its fields.</summary>
    /// <param name="IsRequired">Whether a record can't be read without it.</param>
    /// <param name="IsNullable">Whether it may be none.</param>
    /// <param name="Default">What it reads as where the record leaves it out, if that's anything but none, nothing, zero or no.</param>
    internal sealed record Fact(string Label, FieldType Type, string? Description, bool IsRequired, bool IsNullable, JsonNode? Default);

    private static readonly ConcurrentDictionary<Type, Dictionary<string, Fact>> Facts = new();

    private static Dictionary<string, Fact> FactsOf(Type type) => Facts.GetOrAdd(type, static t =>
    {
        var facts = new Dictionary<string, Fact>(StringComparer.Ordinal);
        foreach (var property in PluginJson.Strict.GetTypeInfo(t).Properties)
        {
            if (RecordSchema.Find(t, property.Name) is not { } schema)
                continue;
            var normal = property.AssociatedParameter is { HasDefaultValue: true, DefaultValue: { } value } && JsonSerializer.SerializeToNode(value, value.GetType(), PluginJson.Options) is { } json
                && !RecordJson.LeavesOut(t, property.Name, json) && json.ToJsonString() != "\"\"" ? json : null;
            facts[property.Name] = new Fact(FieldWords.Label(t, property.Name), FieldType.Of(schema), FieldWords.Plain(RecordSchema.Description(t, property.Name)), property.IsRequired, property.IsSetNullable, normal);
        }
        return facts;
    });

    internal static Fact? FactOf(Type holder, string field) => FactsOf(holder).GetValueOrDefault(field);

    /// <summary>Whether a record can't be read without the field.</summary>
    public static bool IsRequired(Type holder, string field) => FactOf(holder, field)?.IsRequired == true;

    internal static bool IsAmiss(Type type, string? kindField, JsonObject o) =>
        FactsOf(type).Any(f => f.Value.IsRequired && o[f.Key] is null) || o.Any(f => f.Key != kindField && f.Key != PluginSet.SchemaField && RecordSchema.Find(type, f.Key) is null);

    /// <summary>
    /// The link that the first thing to settle of an object is, such as a "set flag" op's flag or a shop's item: one it can't be without, so it's asked for before the object's made. Null for
    /// one with none.
    /// </summary>
    public static RecordSchema.Property? AsksFirst(FieldType type, string? kind = null)
    {
        if (type.Kind != FieldKind.Object)
            return null;
        var concrete = kind is null ? type.Type : type.Kinds.FirstOrDefault(k => k.Discriminator == kind).Type ?? type.Type;
        return FieldType.PropertiesOf(concrete).FirstOrDefault(p => FieldType.Of(p).Kind == FieldKind.Link && IsRequired(concrete, p.Name) && !IsWhoeverComes(type, p));
    }

    /// <summary>Whether a field is whom an errand's step is about, which is always whoever comes to the node (docs/systems/wanderers.md#errands).</summary>
    private static bool IsWhoeverComes(FieldType type, RecordSchema.Property property) => type.Place == OpUse.Errand && property.Targets?.Contains(RecordTypes.Who) == true;

    /// <summary>
    /// What something new starts as: an object with the fields it can't be without, each as little as it can be, so that it reads as soon as may be. A link it needs is
    /// <paramref name="link"/>, or left for whoever made it to pick.
    /// </summary>
    /// <param name="kind">Which of its kinds an object is.</param>
    /// <param name="link">What <see cref="AsksFirst"/> asked for.</param>
    public static JsonNode? Starting(FieldType type, string? kind = null, RecordId? link = null)
    {
        switch (type.Kind)
        {
            case FieldKind.Link:
                return link is { } id ? FieldText.Link(id, type) : null;
            case FieldKind.Whole or FieldKind.Number or FieldKind.Key:
                return JsonValue.Create(0);
            case FieldKind.Text:
                return JsonValue.Create(type.Words is { } words ? Vocabulary.Of(words)[0].Value : "");
            case FieldKind.Switch:
                return JsonValue.Create(false);
            case FieldKind.Choice:
                return JsonValue.Create(type.Members[0]);
            case FieldKind.Vector:
                return new JsonArray([.. Enumerable.Repeat(0, type.Count).Select(n => (JsonNode)n)]);
            case FieldKind.Colour:
                return new JsonArray(255, 255, 255, 255);
            case FieldKind.Bound:
                return Starting(type.Element!, link: link);
            case FieldKind.List or FieldKind.Numbers or FieldKind.Names:
                return new JsonArray();
            case FieldKind.Map:
                return new JsonObject();
            case FieldKind.Object:
                var (made, concrete) = (new JsonObject(), type.Type);
                if (type.KindField is { } field)
                {
                    kind ??= type.Kinds[0].Discriminator;
                    concrete = type.Kinds.FirstOrDefault(k => k.Discriminator == kind).Type ?? throw new ModEditException($"There's no kind called {kind}.");
                    made[field] = kind;
                }
                var first = AsksFirst(type, kind);
                foreach (var property in FieldType.PropertiesOf(concrete).Where(p => IsRequired(concrete, p.Name)))
                {
                    // Something's scale starts as its own size, where another vector starts at nothing.
                    var value = property.Name == "scale" && property.Type == typeof(Vector3) ? new JsonArray(1, 1, 1)
                        : property.Name == "scale" && property.Type == typeof(float) ? JsonValue.Create(1)
                        : Starting(FieldType.Of(property), link: IsWhoeverComes(type, property) ? Who.Subject : property == first ? link : null);
                    if (value is not null && !RecordJson.LeavesOut(concrete, property.Name, value))
                        made[property.Name] = value;
                }
                return made;
            default:
                return null;
        }
    }

    // ---- Finding the way -------------------------------------------------------------------------------------------------

    /// <summary>What a path of a record leads to, by its types, going by the kinds its objects are. Null where it leads to no field.</summary>
    /// <param name="type">What <paramref name="record"/> is.</param>
    public static FieldType? TypeOf(JsonNode? record, FieldType type, FieldPath path)
    {
        if (path.Parent is not { } parent)
            return type;
        if (TypeOf(record, type, parent) is not { } holder)
            return null;
        return holder.Kind != FieldKind.Object ? holder.Element
            : RecordSchema.Find(holder.ConcreteOf(parent.In(record)), path.Name) is { } property ? FieldType.Of(property) : null;
    }

    private static FieldType Typed(JsonObject record, FieldType type, FieldPath path) => TypeOf(record, type, path) ?? throw new ModEditException($"There's no field {path} in it.");

    /// <summary>What's at a path, made as little as it can be where there's nothing yet.</summary>
    private static JsonNode Made(JsonObject record, FieldType type, FieldPath path)
    {
        if (path.In(record) is { } there)
            return there;
        if (path.Parent is null || path.At is not null)
            throw new ModEditException($"{path} isn't there any more.");
        var made = Starting(Typed(record, type, path))!;
        Place(Made(record, type, path.Parent), Typed(record, type, path.Parent), path, made);
        return made;
    }

    /// <summary>Writes a value where a path's last step says, a field among those it follows in its type.</summary>
    private static void Place(JsonNode holder, FieldType type, FieldPath path, JsonNode value)
    {
        switch (holder)
        {
            case JsonArray list:
                list[IndexOf(list, type, path)] = value;
                break;
            case JsonObject o when o.ContainsKey(path.Name) || type.Kind != FieldKind.Object:
                o[path.Name] = value;
                break;
            case JsonObject o:
                var names = FieldType.PropertiesOf(type.ConcreteOf(o)).Select(p => p.Name).ToList();
                var before = names.Take(Math.Max(0, names.IndexOf(path.Name))).Reverse().Select(n => o.IndexOf(n)).FirstOrDefault(i => i >= 0, -1);
                if (before < 0 && type.KindField is { } kind)
                    before = o.IndexOf(kind);
                o.Insert(before + 1, path.Name, value);
                break;
        }
    }

    private static int IndexOf(JsonArray list, FieldType type, FieldPath path)
    {
        var at = path.At ?? Enumerable.Range(0, list.Count).FirstOrDefault(i => type.Keyed?.KeyOf(list[i]) == path.Name, -1);
        return at >= 0 && at < list.Count ? at : throw new ModEditException($"{path} isn't there any more.");
    }

    // ---- Changing ----------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Makes a field, an element or a map's value something, with what holds it made where it isn't there, or with none, clears it. What a record leaves out where it's none, zero or no is left out.
    /// </summary>
    public static void Set(JsonObject record, FieldType type, FieldPath path, JsonNode? value)
    {
        var parent = path.Parent ?? throw new ModEditException("A record is changed a field at a time.");
        var holder = Typed(record, type, parent);
        // 7 over 7.0 isn't, as the game may refuse the one and not the other.
        if (RecordJson.Identical(path.In(record), value))
            return;
        if (holder.Kind == FieldKind.Object)
        {
            var concrete = holder.ConcreteOf(parent.In(record));
            // A text with nothing in it is none, where there may be none.
            if (value is null || RecordJson.LeavesOut(concrete, path.Name, value)
                || value is JsonValue v && v.TryGetValue(out string? text) && text.Length == 0 && FactOf(concrete, path.Name)?.IsNullable == true)
            {
                (parent.In(record) as JsonObject)?.Remove(path.Name);
                return;
            }
        }
        else if (value is null)
        {
            Remove(record, type, path);
            return;
        }
        Place(Made(record, type, parent), holder, path, value.DeepClone());
    }

    /// <summary>Adds an element to a list, at its end, and returns where it is. A keyed list's is given a key by <paramref name="name"/>.</summary>
    /// <param name="link">What the element names, for a list of links, or one whose elements start with one (<see cref="AsksFirst"/>).</param>
    public static FieldPath Add(JsonObject record, FieldType type, FieldPath list, ElementNames name, string? kind = null, RecordId? link = null)
    {
        var of = Typed(record, type, list);
        var element = of.Element is { } e && of.Kind == FieldKind.List ? e : throw new ModEditException($"{list} isn't a list.");
        var made = (element.Kind == FieldKind.Choice
            // Another of the same would say nothing.
            ? element.Members.Select(m => (JsonNode)m).FirstOrDefault(m => list.In(record) is not JsonArray there || !there.Any(t => FieldText.Same(t, m))) ?? Starting(element)
            : Starting(element, kind, link)) ?? throw new ModEditException($"Pick {FieldWords.Either(element.Targets ?? [])} to add.");
        return Insert(record, type, list, of, made, null, name, link);
    }

    /// <summary>Adds a copy of an element after it, and returns where it is.</summary>
    public static FieldPath Duplicate(JsonObject record, FieldType type, FieldPath path, ElementNames name)
    {
        var list = path.Parent!;
        var copy = path.In(record)?.DeepClone() ?? throw new ModEditException($"{path} isn't there any more.");
        return Insert(record, type, list, Typed(record, type, list), copy, path, name, null);
    }

    private static FieldPath Insert(JsonObject record, FieldType type, FieldPath list, FieldType of, JsonNode made, FieldPath? after, ElementNames name, RecordId? link)
    {
        var elements = (JsonArray)Made(record, type, list);
        var at = after is null ? elements.Count : IndexOf(elements, of, after) + 1;
        if (of.Keyed is { } keyed)
        {
            var o = (JsonObject)made;
            foreach (var key in keyed.Keys)
            {
                if (FieldType.Of(RecordSchema.Find(of.Element!.ConcreteOf(o), key)!).Kind is var kind && kind == FieldKind.Link && after is not null)
                    throw new ModEditException("The list has one of each, so it can't have this twice.");
                if (kind != FieldKind.Link)
                    Key(o, of.Element!.KindField, key, name.Next(elements, keyed, o, link, after?.Name));
            }
            if (keyed.KeyOf(o) is { } taken && elements.Any(x => keyed.KeyOf(x) == taken))
                throw new ModEditException($"{(link is { } there ? there.ToString() : taken)} is in the list already.");
        }
        elements.Insert(at, made);
        return of.Keyed is { } k ? list.Element(k.KeyOf(made) ?? "", k) : list.Item(at);
    }

    // A key comes first in its element, after its kind.
    private static void Key(JsonObject o, string? kind, string field, JsonNode key)
    {
        if (o.ContainsKey(field))
            o[field] = key;
        else
            o.Insert(kind is null ? 0 : o.IndexOf(kind) + 1, field, key);
    }

    /// <summary>Adds a value to a map under a key, and returns where it is.</summary>
    public static FieldPath AddEntry(JsonObject record, FieldType type, FieldPath map, string key)
    {
        var of = Typed(record, type, map);
        if (of.Kind != FieldKind.Map)
            throw new ModEditException($"{map} isn't a map.");
        if (key.Length == 0)
            throw new ModEditException("It needs a key.");
        if (of.Key!.Kind == FieldKind.Link)
            key = (string)FieldText.Read(key, of.Key)!;
        if (map.In(record) is JsonObject there && there.ContainsKey(key))
            throw new ModEditException($"{key} is in it already.");
        // A level or a share of nothing would say no more than leaving it out.
        ((JsonObject)Made(record, type, map))[key] = of.Element!.Kind is FieldKind.Whole or FieldKind.Number ? 1 : Starting(of.Element);
        return map.Entry(key);
    }

    /// <summary>Takes a field, an element or a map's value out.</summary>
    public static void Remove(JsonObject record, FieldType type, FieldPath path)
    {
        switch (path.Parent?.In(record))
        {
            case JsonArray list:
                list.RemoveAt(IndexOf(list, Typed(record, type, path.Parent), path));
                break;
            case JsonObject o:
                o.Remove(path.Name);
                break;
        }
    }

    /// <summary>Moves an element so many places down its list, or up, and returns where it is.</summary>
    public static FieldPath Move(JsonObject record, FieldType type, FieldPath path, int by)
    {
        var (list, of) = ((JsonArray)path.Parent!.In(record)!, Typed(record, type, path.Parent));
        var from = IndexOf(list, of, path);
        var to = Math.Clamp(from + by, 0, list.Count - 1);
        var element = list[from];
        list.RemoveAt(from);
        list.Insert(to, element);
        return of.Keyed is null ? path.Parent.Item(to) : path;
    }

    /// <summary>Makes an object one of its type's other kinds. What both kinds have stays: a flag that was set is the flag that's cleared.</summary>
    public static void SetKind(JsonObject record, FieldType type, FieldPath path, string kind, RecordId? link = null)
    {
        var of = Typed(record, type, path);
        var made = (JsonObject)Starting(of, kind, link)!;
        if (path.In(record) is JsonObject was)
        {
            var (before, after) = (of.ConcreteOf(was), of.ConcreteOf(made));
            foreach (var property in FieldType.PropertiesOf(after))
            {
                if (was[property.Name] is { } value && RecordSchema.Find(before, property.Name) is { } same && same.Type == property.Type
                    && (same.Targets is null || FieldType.Of(property).Kind != FieldKind.Link || RecordId.TryParse((string?)value, out var id) && property.Targets!.Contains(id.Type))
                    && !(link is not null && property == AsksFirst(of, kind)))
                {
                    made.Remove(property.Name);
                    Place(made, of, path.Field(property.Name), value.DeepClone());
                }
            }
        }
        Set(record, type, path, made);
    }
}

/// <summary>
/// The keys that new elements of a record's keyed lists are given. In another's record they're names in the mod's namespace, so that two mods' elements are never one, wherever a name can be the key: a
/// map set's spawn is found by a number alone.
/// </summary>
/// <param name="mod">The mod whose elements they are.</param>
/// <param name="isOwn">Whether the record is the mod's own, whose elements are numbered, or named without its namespace.</param>
public sealed class ElementNames(string mod, bool isOwn)
{
    /// <summary>A key no element has: the next number, or a name made from what the element is or names.</summary>
    /// <param name="copied">The key of the element it's a copy of.</param>
    public JsonNode Next(JsonArray elements, RecordSchema.KeyedList keyed, JsonObject element, RecordId? link, string? copied)
    {
        var taken = elements.Select(keyed.KeyOf).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var type = RecordSchema.Find(RecordSchema.Concrete(keyed.ElementType, element), keyed.Keys[0])!.Type;
        if (type == typeof(int) && (isOwn || !keyed.Positional))
            return taken.Select(t => int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n + 1 : 0).DefaultIfEmpty(0).Max();
        var name = copied is not null ? copied[(copied.IndexOf(':', StringComparison.Ordinal) + 1)..].TrimEnd("0123456789".ToCharArray()) : "";
        if (name.Length == 0 && link is { } to && to.Namespace == mod)
            name = ModSession.IdFor(to.Key);
        if (name.Length == 0)
            name = RecordSchema.DiscriminatorField(keyed.ElementType) is { } kind && element[kind] is { } said ? (string)said! : FieldWords.Label(keyed.ElementType.Name.Replace("Script", "", StringComparison.Ordinal)).ToLowerInvariant().Replace(' ', '_');
        var start = isOwn ? name : $"{mod}:{name}";
        var free = start;
        for (var n = 2; taken.Contains(free); n++)
            free = string.Create(CultureInfo.InvariantCulture, $"{start}{n}");
        return free;
    }
}
