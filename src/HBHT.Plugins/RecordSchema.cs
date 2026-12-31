using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization.Metadata;

namespace HBHT.Plugins;

/// <summary>
/// Marks a record's list as keyed (ADR 0005): its elements have identity, given by these members of the element
/// type, and a patch merges them element by element by that identity rather than replacing the list
/// (<see cref="MergePatch"/>). A list without it is replaced whole.
/// </summary>
/// <param name="keys">The element type's members that identify an element, by their C# names, such as <c>nameof(MapObject.Index)</c>.</param>
[AttributeUsage(AttributeTargets.Property)]
public sealed class KeyedListAttribute(params string[] keys) : Attribute
{
    public IReadOnlyList<string> Keys { get; } = keys;

    /// <summary>
    /// Whether its one key, an integer, is also the element's position, which the engine finds it by: a script's nodes. The record's
    /// definer numbers its elements; a plugin that patches one in names it in its own namespace (<c>"mymod:offerWork"</c>), and the
    /// loader gives it a position after the numbered ones (<see cref="PositionalLists"/>). Only a record's top-level list is positional.
    /// </summary>
    public bool Positional { get; init; }
}

/// <summary>
/// Marks a property whose integers name elements of the record's positional list (<see cref="KeyedListAttribute.Positional"/>) by their
/// keys: a script node's <c>index</c> and <c>links</c>. Each may be a number or a plugin's name for an element; the record is read
/// with the names turned into positions (<see cref="PositionalLists.Resolve(System.Text.Json.Nodes.JsonObject, Type, Func{string, int}, out Dictionary{string, Dictionary{int, string}}?)"/>), and <see cref="PluginSet.Validate"/> refuses a key
/// that names no element.
/// </summary>
/// <param name="list">The positional list's JSON name, a top-level field of the record, such as <c>nodes</c>.</param>
[AttributeUsage(AttributeTargets.Property)]
public sealed class KeyOfAttribute(string list) : Attribute
{
    public string List { get; } = list;
}

/// <summary>
/// Marks a record's property that holds record IDs (a <see cref="RecordId"/>, a nullable one, a list of them, or a map keyed by them
/// or holding them) with the record types its IDs may name, by their <see cref="RecordTypes"/> names: <c>[property: RefersTo(RecordTypes.Scene,
/// RecordTypes.Actor)]</c>. <see cref="PluginSet.Validate"/> refuses an ID of another type, or one no plugin has
/// (docs/systems/plugins.md#references), and the JSON Schema says the types (<see cref="RecordSchema.JsonSchema"/>). Every such property of a
/// record type says it, but a record's own <c>id</c>: a test holds them to it.
/// </summary>
/// <param name="types">The types its IDs may name, at least one.</param>
[AttributeUsage(AttributeTargets.Property)]
public sealed class RefersToAttribute(params string[] types) : Attribute
{
    public IReadOnlyList<string> Types { get; } = types;
}

/// <summary>
/// Marks a property that holds script ops with where they run (<see cref="Records.ScriptOp.Use"/>), which decides which of them it can hold: an op that runs in any of
/// <paramref name="use"/>'s places. Every property that holds ops says it: a test holds them to it.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class OpPlaceAttribute(Records.OpUse use) : Attribute
{
    public Records.OpUse Use { get; } = use;
}

/// <summary>Marks text that's one of the words the game knows, or a list of them, by what the words are (<see cref="Forms.Vocabulary"/>), so that an editor offers them.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class OneOfAttribute(string words) : Attribute
{
    public string Words { get; } = words;
}

/// <summary>
/// What the record types say about their JSON, read from the serializer's own metadata so that the merge and the
/// record types can't drift: each property's JSON name and type, which lists are keyed and by what, and which
/// class a polymorphic object's discriminator names.
/// </summary>
public static class RecordSchema
{
    /// <summary>A keyed list's element type and the JSON names of the fields that identify an element.</summary>
    /// <param name="Positional">Whether its key is its element's position (<see cref="KeyedListAttribute.Positional"/>).</param>
    public sealed record KeyedList(Type ElementType, IReadOnlyList<string> Keys, bool Positional = false)
    {
        /// <summary>
        /// An element's key as the setter paths spell it, such as <c>12</c> or <c>9,8</c>: its key fields' values, joined by
        /// commas, strings without their quotes. Null for an element that isn't an object or lacks one of the fields.
        /// </summary>
        public string? KeyOf(JsonNode? element)
        {
            if (element is not JsonObject o)
                return null;
            var parts = new string[Keys.Count];
            for (var i = 0; i < parts.Length; i++)
            {
                if (o[Keys[i]] is not JsonValue value)
                    return null;
                parts[i] = value.TryGetValue(out string? text) ? text : value.ToJsonString();
            }
            return string.Join(',', parts);
        }

        /// <summary>The key fields, worded for an error: "index", or "row and column".</summary>
        public string Describe => Keys.Count == 1 ? Keys[0] : string.Join(", ", Keys.Take(Keys.Count - 1)) + " and " + Keys[^1];
    }

    /// <summary>
    /// A property as JSON: its name there, its type, how its list is keyed, if it's a keyed list, the C# property it is, and the record
    /// types its IDs may name (<see cref="RefersToAttribute"/>), or null for a property that holds none.
    /// </summary>
    /// <param name="KeyOf">The positional list whose keys its integers are (<see cref="KeyOfAttribute"/>), or null.</param>
    public sealed record Property(string Name, Type Type, KeyedList? Keyed, PropertyInfo? Member = null, IReadOnlyList<string>? Targets = null, string? KeyOf = null)
    {
        /// <summary>Whether its value holds record IDs: an ID, or a list or map with them in it (<see cref="HoldsIds"/>).</summary>
        public bool HoldsIds => RecordSchema.HoldsIds(Type);

        /// <summary>
        /// Whether a list's elements, or a map's values, may be null, as C# declares them (<c>IReadOnlyList&lt;RecordId?&gt;</c>). The serializer
        /// checks a property against its nullability, but not what's in a list.
        /// </summary>
        public bool AllowsNullElements { get; } = Member is null
            || new NullabilityInfoContext().Create(Member).GenericTypeArguments is not [.., var held] || held.ReadState != NullabilityState.NotNull;
    }

    private static readonly ConcurrentDictionary<Type, IReadOnlyDictionary<string, Property>> _properties = new();

    /// <summary>The properties of <paramref name="type"/> by JSON name. Empty for a type that isn't an object, such as a list or a dictionary.</summary>
    public static IReadOnlyDictionary<string, Property> Properties(Type type) => _properties.GetOrAdd(type, static t =>
    {
        var info = PluginJson.Options.GetTypeInfo(t);
        if (info.Kind != JsonTypeInfoKind.Object)
            return new Dictionary<string, Property>(StringComparer.Ordinal);
        var properties = new Dictionary<string, Property>(StringComparer.Ordinal);
        foreach (var p in info.Properties)
        {
            var keyed = p.AttributeProvider?.GetCustomAttributes(typeof(KeyedListAttribute), inherit: true).OfType<KeyedListAttribute>().FirstOrDefault();
            KeyedList? list = null;
            if (keyed is not null)
            {
                var element = ElementType(p.PropertyType)
                    ?? throw new InvalidOperationException($"{t.Name}.{p.Name} is marked keyed but isn't a list.");
                list = new KeyedList(element, [.. keyed.Keys.Select(k => JsonName(element, k))], keyed.Positional);
                if (keyed.Positional && keyed.Keys.Count != 1)
                    throw new InvalidOperationException($"{t.Name}.{p.Name} is positional, so it has one key.");
            }
            var member = p.AttributeProvider as PropertyInfo;
            var refers = member?.GetCustomAttribute<RefersToAttribute>(inherit: true);
            if (refers is not null)
            {
                if (!HoldsIds(p.PropertyType))
                    throw new InvalidOperationException($"{t.Name}.{p.Name} says what it refers to but holds no record ID.");
                if (refers.Types.Count == 0)
                    throw new InvalidOperationException($"{t.Name}.{p.Name} says it refers to no type.");
                if (refers.Types.FirstOrDefault(n => !RecordTypes.IsKnown(n)) is { } unknown)
                    throw new InvalidOperationException($"{t.Name}.{p.Name} refers to \"{unknown}\", which isn't a record type.");
            }
            properties[p.Name] = new Property(p.Name, p.PropertyType, list, member, refers?.Types, member?.GetCustomAttribute<KeyOfAttribute>(inherit: true)?.List);
        }
        return properties;
    });

    /// <summary>The property of <paramref name="type"/> that JSON field <paramref name="name"/> is, or null for no type or no such property.</summary>
    public static Property? Find(Type? type, string name) => type is null ? null : Properties(type).GetValueOrDefault(name);

    /// <summary>
    /// What a field of an object of <paramref name="type"/> is: its property (<see cref="Find"/>), or in a map, its value under any key, so that an object there merges by its
    /// own fields. Null for no type, a field the type lacks, or a value that's a list, which a patch replaces whole.
    /// </summary>
    public static Property? Held(Type? type, string name) => type is null ? null
        : Find(type, name) ?? (DictionaryTypes(Nullable.GetUnderlyingType(type) ?? type) is { } map && ElementType(map.Value) is null
            ? new Property(name, map.Value, null) : null);

    /// <summary>Whether a list or map anywhere in a record's JSON holds a null that its type doesn't allow (<see cref="Property.AllowsNullElements"/>).</summary>
    public static bool HoldsNull(JsonObject json, Type type)
    {
        type = Concrete(type, json);
        foreach (var (field, value) in json)
        {
            if (Find(type, field) is not { } property)
                continue;
            if (value is JsonArray elements && ElementType(property.Type) is { } elementType)
            {
                if (elements.Any(e => e is null ? !property.AllowsNullElements : e is JsonObject o && HoldsNull(o, elementType)))
                    return true;
            }
            else if (value is JsonObject map && DictionaryTypes(property.Type) is { } types)
            {
                if (map.Any(f => f.Value is null ? !property.AllowsNullElements : f.Value is JsonObject o && HoldsNull(o, types.Value)))
                    return true;
            }
            else if (value is JsonObject nested && HoldsNull(nested, property.Type))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// The class an object is read as: for a polymorphic type, the derived type its discriminator names,
    /// else <paramref name="type"/> itself.
    /// </summary>
    public static Type Concrete(Type type, JsonObject json)
    {
        var info = PluginJson.Options.GetTypeInfo(type);
        if (info.PolymorphismOptions is not { } polymorphism)
            return type;
        var discriminator = json[polymorphism.TypeDiscriminatorPropertyName] is JsonValue v && v.TryGetValue(out string? text) ? text : null;
        foreach (var derived in polymorphism.DerivedTypes)
        {
            if (derived.TypeDiscriminator as string == discriminator)
                return derived.DerivedType;
        }
        return type;
    }

    /// <summary>The field a polymorphic type's discriminator is in (<c>type</c>, or a script op's <c>op</c>), or null for a type that isn't one.</summary>
    public static string? DiscriminatorField(Type type) => PluginJson.Options.GetTypeInfo(type).PolymorphismOptions?.TypeDiscriminatorPropertyName;

    /// <summary>The derived types a polymorphic type reads as, by discriminator, or empty for a type that isn't polymorphic.</summary>
    public static IReadOnlyList<(string Discriminator, Type Type)> DerivedTypes(Type type) =>
        PluginJson.Options.GetTypeInfo(type).PolymorphismOptions is { } p
            ? [.. p.DerivedTypes.Select(d => ((string)d.TypeDiscriminator!, d.DerivedType))]
            : [];

    /// <summary>
    /// Whether a property of <paramref name="type"/> holds record IDs itself, not through an object of its own: a <see cref="RecordId"/>, a
    /// nullable one, or a list or map with them as elements, keys or values, however deep.
    /// </summary>
    public static bool HoldsIds(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(RecordId))
            return true;
        if (Records.MenuValueConverter.TypeIn(type) is { } bound)
            return HoldsIds(bound);
        if (DictionaryTypes(type) is { } kv)
            return HoldsIds(kv.Key) || HoldsIds(kv.Value);
        return ElementType(type) is { } element && HoldsIds(element);
    }

    /// <summary>A map type's key and value types, or null for a type that isn't a map.</summary>
    public static (Type Key, Type Value)? DictionaryTypes(Type type)
    {
        var map = type.IsGenericType && type.GetGenericTypeDefinition() is var g && (g == typeof(IReadOnlyDictionary<,>) || g == typeof(IDictionary<,>))
            ? type
            : type.GetInterfaces().FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>));
        return map is null ? null : (map.GetGenericArguments()[0], map.GetGenericArguments()[1]);
    }

    /// <summary>An ID a record holds: where (a setter path, as <see cref="FieldConflict.Path"/> spells them), its text, and the property it's in.</summary>
    public readonly record struct Reference(string Path, string Text, Property Property);

    /// <summary>
    /// Every record ID that <paramref name="json"/>, an object of <paramref name="type"/>, holds in a property that holds IDs
    /// (<see cref="Property.HoldsIds"/>), however deep, by the kinds its discriminators name: a map's keys and values among them, but not a
    /// record's own <c>id</c>. Text that isn't
    /// a string where an ID goes is passed over, for strict reading to refuse.
    /// </summary>
    public static IEnumerable<Reference> References(JsonObject json, Type type) => References(json, type, "");

    private static IEnumerable<Reference> References(JsonObject json, Type type, string prefix)
    {
        type = Concrete(type, json);
        foreach (var (field, value) in json)
        {
            // A record's own ID is no reference.
            if (value is null || prefix.Length == 0 && field == "id" || Find(type, field) is not { } property)
                continue;
            var path = prefix + field;
            if (property.HoldsIds)
            {
                foreach (var (at, text) in Ids(value, property.Type, path))
                    yield return new Reference(at, text, property);
            }
            else if (value is JsonArray elements && ElementType(property.Type) is { } elementType)
            {
                for (var i = 0; i < elements.Count; i++)
                {
                    if (elements[i] is JsonObject o)
                    {
                        var key = property.Keyed?.KeyOf(o) ?? i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        foreach (var r in References(o, elementType, $"{path}[{key}]."))
                            yield return r;
                    }
                }
            }
            else if (value is JsonObject nested && DictionaryTypes(Nullable.GetUnderlyingType(property.Type) ?? property.Type) is { } map)
            {
                // A map of objects, such as the combat record's paces: each value's own IDs.
                foreach (var (key, item) in nested)
                {
                    if (item is JsonObject o)
                    {
                        foreach (var r in References(o, map.Value, $"{path}.{key}."))
                            yield return r;
                    }
                }
            }
            else if (value is JsonObject o)
            {
                foreach (var r in References(o, property.Type, path + "."))
                    yield return r;
            }
        }
    }

    // The IDs in a value of a type that holds them: the value itself, a list's elements, a map's keys and values.
    private static IEnumerable<(string Path, string Text)> Ids(JsonNode value, Type type, string path)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(RecordId))
        {
            if (value is JsonValue v && v.TryGetValue(out string? text))
                yield return (path, text);
        }
        else if (Records.MenuValueConverter.TypeIn(type) is { } bound)
        {
            var (given, at) = value is JsonObject from ? (from[Records.MenuValueConverter.Otherwise], $"{path}.{Records.MenuValueConverter.Otherwise}") : (value, path);
            foreach (var r in given is null ? [] : Ids(given, bound, at))
                yield return r;
            var stops = (value as JsonObject)?[Records.MenuValueConverter.Stops] as JsonArray;
            for (var i = 0; i < stops?.Count; i++)
            {
                foreach (var r in stops[i] is JsonArray and [_, { } there] ? Ids(there, bound, $"{path}.{Records.MenuValueConverter.Stops}[{i}][1]") : [])
                    yield return r;
            }
        }
        else if (DictionaryTypes(type) is { } map)
        {
            if (value is not JsonObject o)
                yield break;
            foreach (var (key, item) in o)
            {
                if (HoldsIds(map.Key))
                    yield return ($"{path}.{key}", key);
                if (item is not null && HoldsIds(map.Value))
                {
                    foreach (var r in Ids(item, map.Value, $"{path}.{key}"))
                        yield return r;
                }
            }
        }
        else if (ElementType(type) is { } element && value is JsonArray elements)
        {
            for (var i = 0; i < elements.Count; i++)
            {
                if (elements[i] is { } item)
                {
                    foreach (var r in Ids(item, element, $"{path}[{i}]"))
                        yield return r;
                }
            }
        }
    }

    /// <summary>
    /// Whether a property is a plain list: a list that isn't keyed, a map or a string, which a patch replaces whole or edits with list
    /// operations (<see cref="ListOps"/>).
    /// </summary>
    public static bool IsPlainList(Property property)
    {
        var type = Nullable.GetUnderlyingType(property.Type) ?? property.Type;
        return property.Keyed is null && DictionaryTypes(type) is null && ElementType(type) is not null;
    }

    /// <summary>The element type of a list type, or null for a type that isn't one.</summary>
    public static Type? ElementType(Type type)
    {
        if (type == typeof(string))
            return null;
        var enumerable = type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>)
            ? type
            : type.GetInterfaces().FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>));
        return enumerable?.GetGenericArguments()[0];
    }

    private static string JsonName(Type type, string member)
    {
        var info = PluginJson.Options.GetTypeInfo(type);
        return info.Properties.FirstOrDefault(p => p.AttributeProvider is MemberInfo m && m.Name == member)?.Name
            ?? throw new InvalidOperationException($"{type.Name} has no member {member} to key a list by.");
    }

    // ---- What a field is, for an editor ------------------------------------------------------------------------------------

    /// <summary>What a record type's field is, as an editor's record page shows it and the JSON Schema says it.</summary>
    /// <param name="Type">The property's C# type.</param>
    /// <param name="Description">Its doc comment as plain text, or null for none (or no <c>HBHT.Plugins.xml</c> beside the assembly).</param>
    /// <param name="Targets">The record types its IDs refer to (<see cref="RefersToAttribute"/>), or null for a field that holds none.</param>
    /// <param name="Members">An enum's members, or null for a field that isn't one.</param>
    /// <param name="Flags">Whether it's a flags enum, whose members it joins with commas.</param>
    public sealed record FieldInfo(Type Type, string? Description, IReadOnlyList<string>? Targets, IReadOnlyList<string>? Members, bool Flags);

    /// <summary>A property's description, its doc comment as plain text, or null for none.</summary>
    public static string? Description(Type type, string field) => Find(type, field)?.Member is { } member ? RecordDocs.Of(member) : null;

    /// <summary>What an enum's member means, its doc comment as plain text, or null for none.</summary>
    public static string? Description(Type type, Enum member) => RecordDocs.OfMember(type, member.ToString());

    /// <summary>A type's description, its doc comment as plain text, or null for none.</summary>
    public static string? Description(Type type) => RecordDocs.Of(type);

    /// <summary>
    /// A field of a record type by its path: JSON names joined by dots, through objects, a list's elements (a <c>[…]</c> after a name is
    /// passed over, so a setter path such as <c>objects[12].position</c> reads) and a map's values (a segment of their key, as
    /// <c>sheet.skills.aidyn:skill/1</c>). A polymorphic object's kind may follow its field as <c>&lt;kind&gt;</c>
    /// (<c>objects&lt;scene&gt;.models.model</c>); without one, the first of its kinds with the field. Null for a path the type lacks.
    /// </summary>
    public static FieldInfo? Field(string recordType, string path)
    {
        if (RecordTypes.ClassOf(recordType) is not { } type)
            return null;
        Property? property = null;
        foreach (var raw in path.Split('.'))
        {
            var segment = raw;
            string? kind = null;
            if (segment.IndexOf('<', StringComparison.Ordinal) is var open and >= 0 && segment.EndsWith('>'))
                (segment, kind) = (segment[..open], segment[(open + 1)..^1]);
            if (segment.IndexOf('[', StringComparison.Ordinal) is var bracket and >= 0)
                segment = segment[..bracket];
            // A map's key: what follows is in its value, or the key names the map's own value.
            var holder = Nullable.GetUnderlyingType(type) ?? type;
            if (property is not null && DictionaryTypes(holder) is { } map)
            {
                type = map.Value;
                continue;
            }
            type = Unwrap(holder);
            property = Find(type, segment) ?? DerivedTypes(type).Select(d => Find(d.Type, segment)).FirstOrDefault(p => p is not null);
            if (property is null)
                return null;
            type = property.Type;
            if (kind is not null)
            {
                var element = Unwrap(type);
                if (DerivedTypes(element).FirstOrDefault(d => d.Discriminator == kind).Type is not { } derived)
                    return null;
                type = derived;
            }
        }
        if (property is null)
            return null;
        var enumType = Nullable.GetUnderlyingType(property.Type) ?? property.Type;
        return new FieldInfo(property.Type, property.Member is { } member ? RecordDocs.Of(member) : null, property.Targets,
            enumType.IsEnum ? Enum.GetNames(enumType) : null, enumType.IsEnum && enumType.IsDefined(typeof(FlagsAttribute), false));

        // A list's element type, a nullable's underlying type, or the type itself.
        static Type Unwrap(Type t)
        {
            t = Nullable.GetUnderlyingType(t) ?? t;
            return t != typeof(string) && DictionaryTypes(t) is null && ElementType(t) is { } element ? Unwrap(element) : t;
        }
    }

    // ---- JSON Schema (ADR 0005) ------------------------------------------------------------------------------------------

    /// <summary>The pattern a record ID matches (ADR 0004), loosely: the parser is the judge of the key's spelling.</summary>
    public const string IdPattern = "^[a-z0-9_]+:[a-z0-9_]+/.+$";

    /// <summary>The pattern of an ID of one of <paramref name="types"/>, in any namespace.</summary>
    public static string IdPatternOf(IEnumerable<string> types) => $"^[a-z0-9_]+:({string.Join('|', types)})/.+$";

    /// <summary>The annotation that names the record types a reference field's IDs refer to, for an editor's picker.</summary>
    public const string RefersToKeyword = "x-refersTo";

    /// <summary>The annotation that lists a flags enum's members, which its field joins with commas.</summary>
    public const string FlagsKeyword = "x-flags";

    /// <summary>
    /// The JSON Schema (draft 2020-12) of a record of <paramref name="type"/> as a plugin defines it, exported from
    /// <see cref="PluginJson.Strict"/> so that it refuses what strict reading refuses: a field the type lacks, a missing field without a
    /// default, a kind no <c>type</c> discriminator names, an enum's misspelt member (a flags enum's, a comma-separated string, by a
    /// pattern), and an ID of a type its field doesn't refer to (by a pattern, and named under <see cref="RefersToKeyword"/>); vectors and
    /// colours are arrays. Each property carries its doc comment as its <c>description</c> (<see cref="Description(Type, string)"/>). It doesn't say
    /// what <see cref="PluginSet.Validate"/> checks across records or fields: whether an ID names a record a plugin has, and the rules of
    /// fields together (docs/systems/plugins.md). A record object may carry <c>$schema</c>, which the loader ignores. With
    /// <paramref name="patch"/>, the schema of a patch to one instead: <c>patch</c> names the record, every field is optional and may be
    /// <c>null</c> to remove it, and a keyed list's elements may carry <c>$remove</c> (<see cref="MergePatch"/>).
    /// </summary>
    public static JsonObject JsonSchema(Type type, bool patch = false)
    {
        var exporter = new JsonSchemaExporterOptions
        {
            TreatNullObliviousAsNonNullable = true,
            TransformSchemaNode = (context, node) => Transform(context, node, patch),
        };
        var schema = (JsonObject)PluginJson.Strict.GetJsonSchemaAsNode(type, exporter);
        Decorate(schema, type);
        if (RecordDocs.Of(type) is { } about)
            schema.Insert(0, "description", about);
        var properties = (JsonObject)schema["properties"]!;
        properties.Insert(0, PluginSet.SchemaField, new JsonObject { ["type"] = "string" });
        if (patch)
        {
            Loosen(schema);
            var moved = new List<(string From, string To)>();
            PatchLists(schema, type, "#", moved);
            // The exporter points a repeated type's schema at its first ($ref), which may have moved under an anyOf.
            Repoint(schema, moved);
            properties.Remove("id");
            properties.Insert(1, "patch", IdSchema(nullable: false));
            schema["required"] = new JsonArray("patch");
        }
        schema.Insert(0, "$schema", "https://json-schema.org/draft/2020-12/schema");
        return schema;
    }

    private static JsonNode Transform(JsonSchemaExporterContext context, JsonNode node, bool patch)
    {
        var type = context.TypeInfo.Type;
        var nullable = Nullable.GetUnderlyingType(type) is { } underlying;
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(RecordId))
            return IdSchema(nullable);
        if (ShapeOf(context.TypeInfo.Type) is { } shape)
            return shape;
        if (Records.MenuValueConverter.TypeIn(type) is { } bound)
            return BoundSchema(bound, GivenSchema(bound, nullable), GivenSchema(bound, nullable: false), bound == typeof(Records.MenuGiven) || bound == typeof(RecordId) ? GivenSchema(bound, nullable: true) : null);
        if (node is JsonObject array && array["items"] is JsonObject elements && context.PropertyInfo?.AttributeProvider is PropertyInfo member)
        {
            // A list of a nullable reference type, such as the sounds record's kinds, holds nulls; the exporter doesn't read that annotation.
            var nullability = new NullabilityInfoContext().Create(member);
            var element = nullability.ElementType ?? nullability.GenericTypeArguments.FirstOrDefault();
            if (element?.ReadState == NullabilityState.Nullable)
                AllowNull(elements);
        }
        if (context.TypeInfo.Kind == JsonTypeInfoKind.Object && node is JsonObject obj && obj["properties"] is JsonObject)
        {
            // Required is what strict reading requires (PluginJson.Strict), not every constructor parameter without a default:
            // a nullable one is left out of the file when it's null.
            var required = context.TypeInfo.Properties.Where(p => p.IsRequired).Select(p => (JsonNode?)p.Name).ToArray();
            if (required.Length > 0)
                obj["required"] = new JsonArray(required);
            else
                obj.Remove("required");
        }
        if (context.TypeInfo.PolymorphismOptions is { } polymorphism && node is JsonObject polymorphic && polymorphic["anyOf"] is JsonArray branches)
        {
            // The base kind, which has no discriminator, is a kind no record may be (PluginSet.Validate refuses an object without one).
            for (var i = branches.Count - 1; i >= 0; i--)
            {
                if (branches[i]?["properties"]?[polymorphism.TypeDiscriminatorPropertyName]?["const"] is null)
                    branches.RemoveAt(i);
            }
        }
        if (patch && context.PropertyInfo?.AttributeProvider?.IsDefined(typeof(KeyedListAttribute), inherit: true) == true && node is JsonObject list)
        {
            // A keyed list's element may say "$remove": true, in every kind the element may be.
            foreach (var element in list["items"] is JsonObject items ? (items["anyOf"] as JsonArray)?.OfType<JsonObject>() ?? [items] : [])
            {
                if (element["properties"] is JsonObject elementProperties)
                    elementProperties.Insert(0, MergePatch.RemoveField, new JsonObject { ["type"] = "boolean" });
            }
        }
        return node;
    }

    /// <summary>The schema of a value a converter of ours writes, which the exporter knows nothing of, or null for any other type.</summary>
    private static JsonObject? ShapeOf(Type type)
    {
        var underlying = Nullable.GetUnderlyingType(type);
        return ShapeOf(underlying ?? type, underlying is not null);
    }

    private static JsonObject? ShapeOf(Type type, bool nullable) => type == typeof(System.Numerics.Vector3) ? Tuple(3, new JsonObject { ["type"] = "number" }, nullable)
            : type == typeof(System.Numerics.Vector2) ? Tuple(2, new JsonObject { ["type"] = "number" }, nullable)
            : type == typeof(Records.Rgba) ? Tuple(4, new JsonObject { ["type"] = "integer", ["minimum"] = 0, ["maximum"] = 255 }, nullable)
            : type == typeof(Records.MenuSize) ? SizeSchema(nullable)
            : type == typeof(Records.MenuGiven) ? new JsonObject { ["type"] = nullable ? new JsonArray("string", "number", "boolean", "null") : new JsonArray("string", "number", "boolean") } : null;

    /// <summary>
    /// Adds what the exporter doesn't say to an object's schema, by its type's properties: each one's description, the types an ID
    /// field refers to, and a flags enum's members; and into its properties' objects, lists' elements, maps' values and kinds.
    /// </summary>
    private static void Decorate(JsonObject node, Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (node["anyOf"] is JsonArray branches && DiscriminatorField(type) is { } discriminator)
        {
            foreach (var branch in branches.OfType<JsonObject>())
            {
                var kind = (string?)branch["properties"]?[discriminator]?["const"];
                if (DerivedTypes(type).FirstOrDefault(d => d.Discriminator == kind).Type is { } derived)
                    Decorate(branch, derived);
            }
            return;
        }
        if (node["properties"] is not JsonObject properties)
        {
            if (node["items"] is JsonObject items && ElementType(type) is { } element)
                Decorate(items, element);
            else if (node["additionalProperties"] is JsonObject values && DictionaryTypes(type) is { } map)
                Decorate(values, map.Value);
            return;
        }
        foreach (var (name, value) in properties.ToList())
        {
            if (Find(type, name) is not { } property)
                continue;
            var schema = value as JsonObject ?? [];
            // The exporter writes a nullable struct's schema with a default as the default alone.
            var converter = property.Member?.GetCustomAttribute<System.Text.Json.Serialization.JsonConverterAttribute>()?.ConverterType;
            if (converter == typeof(Records.OneOrMoreConverter))
                schema["type"] = new JsonArray("integer", "string", "array", "null");
            else if (converter == typeof(Records.OneOrMoreNamesConverter))
                schema["type"] = new JsonArray("string", "array");
            var spelt = ShapeOf(property.Type);
            if (Records.MenuValueConverter.TypeIn(Nullable.GetUnderlyingType(property.Type) ?? property.Type) is { } bound && bound != typeof(RecordId))
                spelt = BoundSchema(bound, GivenSchema(bound, nullable: true), GivenSchema(bound, nullable: false), bound == typeof(Records.MenuGiven) ? GivenSchema(bound, nullable: true) : null);
            if (!schema.ContainsKey("type") && !schema.ContainsKey("anyOf") && spelt is not null)
            {
                foreach (var (keyword, says) in spelt)
                    schema[keyword] = says?.DeepClone();
            }
            if (property.Targets is { } targets)
                schema = Refers(schema, property.Type, targets);
            if ((Nullable.GetUnderlyingType(property.Type) ?? property.Type) is { IsEnum: true } e && e.IsDefined(typeof(FlagsAttribute), false))
            {
                var member = $"({string.Join('|', Enum.GetNames(e))})";
                schema["type"] = Nullable.GetUnderlyingType(property.Type) is null ? "string" : new JsonArray("string", "null");
                schema["pattern"] = $"^{member}(, *{member})*$";
                schema[FlagsKeyword] = new JsonArray([.. Enum.GetNames(e).Select(n => (JsonNode)n)]);
            }
            if (property.KeyOf is not null)
                schema = KeySchema(schema);
            if (property.Member is { } m && RecordDocs.Of(m) is { } description)
                schema.Insert(0, "description", description);
            if (name == "bind" && schema.ContainsKey("description"))
                schema["description"] = $"{schema["description"]} {BoundNames(m => type == typeof(Records.MenuRows) ? m.Lists.Select(l => l.Name) : m.Values.Where(v => !v.IsMoving).Concat(m.OfLists).Select(v => v.Name).Concat(m.Lists.Select(l => l.Name)))}";
            properties[name] = schema;
            Decorate(schema, property.Type);
        }
    }

    /// <summary>The schema of a value of <paramref name="type"/>, a reference field's or within one, with its IDs held to <paramref name="targets"/>.</summary>
    private static JsonObject Refers(JsonObject schema, Type type, IReadOnlyList<string> targets)
    {
        var underlying = Nullable.GetUnderlyingType(type);
        type = underlying ?? type;
        if (type == typeof(RecordId))
        {
            // The exporter writes a nullable struct's schema with a default as the default alone.
            var nullable = underlying is not null || schema["type"] is JsonArray types && types.Any(t => (string?)t == "null");
            var id = IdSchema(nullable, targets);
            if (schema.TryGetPropertyValue("default", out var defaultValue))
                id["default"] = defaultValue?.DeepClone();
            return id;
        }
        if (Records.MenuValueConverter.TypeIn(type) is { } bound)
            return BoundSchema(bound, IdSchema(underlying is not null, targets), IdSchema(nullable: false, targets), targets.Contains(RecordTypes.Image) ? IdSchema(nullable: true, targets) : null);
        if (DictionaryTypes(type) is { } map)
        {
            if (HoldsIds(map.Key))
                schema["propertyNames"] = new JsonObject { ["pattern"] = IdPatternOf(targets) };
            if (HoldsIds(map.Value))
                schema["additionalProperties"] = Refers(schema["additionalProperties"] as JsonObject ?? [], map.Value, targets);
            schema[RefersToKeyword] = Targets(targets);
        }
        else if (ElementType(type) is { } element)
        {
            schema["items"] = Refers(schema["items"] as JsonObject ?? [], element, targets);
        }
        return schema;
    }

    private static JsonArray Targets(IReadOnlyList<string> targets) => [.. targets.Select(t => (JsonNode)t)];

    private static JsonObject IdSchema(bool nullable, IReadOnlyList<string> targets)
    {
        var id = IdSchema(nullable);
        id["pattern"] = IdPatternOf(targets);
        id[RefersToKeyword] = Targets(targets);
        return id;
    }

    private static JsonObject IdSchema(bool nullable) => new()
    {
        ["type"] = nullable ? new JsonArray("string", "null") : "string",
        ["pattern"] = IdPattern,
    };

    /// <summary>An element's size: pixels, a share, or a word (<see cref="Records.MenuSize"/>).</summary>
    private static JsonObject SizeSchema(bool nullable) => new()
    {
        ["type"] = nullable ? new JsonArray("integer", "string", "null") : new JsonArray("integer", "string"),
        ["pattern"] = @"^(content|fill|\d+(\.\d+)?%)$",
        ["examples"] = new JsonArray("fill", "content", "50%"),
    };

    /// <summary>A property that's given or comes from a menu's model (<see cref="Records.MenuValue{T}"/>).</summary>
    /// <param name="of">What the property is.</param>
    /// <param name="given">What it can be given as.</param>
    /// <param name="stop">What it can be at a stop.</param>
    /// <param name="otherwise">For one that the menu can have and that there may be none of, what it is then. Null for any other.</param>
    private static JsonObject BoundSchema(Type of, JsonObject given, JsonObject stop, JsonObject? otherwise)
    {
        var hasBetween = Records.MenuValueConverter.HasBetween(of);
        // A row's own values are said by what the element calls a row, which no schema knows.
        bool Fits(MenuValueInfo v) => of == typeof(Records.MenuGiven) || (of == typeof(RecordId) ? v.Kind is MenuValueKind.Flag or MenuValueKind.Choice || v.Kind == MenuValueKind.Image && otherwise is not null : of == typeof(bool) ? v.Kind == MenuValueKind.Flag
            : v.IsNumeric || v.Kind == MenuValueKind.Choice || of == typeof(Records.Rgba) && v.Kind == MenuValueKind.Color);
        var properties = new JsonObject
        {
            [Records.MenuValueConverter.Bind] = new JsonObject
            {
                ["type"] = "string",
                ["description"] = "What it comes from: " + BoundNames(m => m.Values.Where(Fits).Select(v => v.Name).Concat(m.Lists.SelectMany(l => l.Values.Where(Fits).Select(v => $"a row of {l.Name}'s {v.Name}")))),
            },
        };
        if (otherwise is not null)
            properties[Records.MenuValueConverter.Otherwise] = otherwise;
        if (Records.MenuValueConverter.HasStops(of))
        {
            properties[Records.MenuValueConverter.Stops] =
                Stops(hasBetween ? "What it is at some of the numbers it goes by, from the least, each as [number, what it is there]. Between two it goes evenly, and past the ends it stays. A flag is 0 or 1. For a value that's one of a few names, each is [name, what it is then]."
                    : "What it is by one of a few names, each as [name, what it is then], one that's left out being as the first. By a flag, it's what it is at 0, which is off, and at 1, which is on.");
        }
        if (Records.MenuValueConverter.HasEach(of))
        {
            JsonObject Amount(string description)
            {
                var amount = new JsonObject { ["type"] = new JsonArray("number", "null"), ["description"] = description };
                if (of == typeof(Records.MenuSize))
                    (amount["type"], amount["pattern"]) = (new JsonArray("number", "string", "null"), @"^-?\d+(\.\d+)?%$");
                return amount;
            }
            properties[Records.MenuValueConverter.From] = Amount("With each: what it is while the number it goes by is 0, or none for 0.");
            properties[Records.MenuValueConverter.Each] = Amount($"How much more it is for each one of the number it goes by, in place of stops{(of == typeof(Records.MenuSize) ? ": pixels, or a share such as \"100%\"" : "")}. It needn't be whole.");
        }
        if (hasBetween)
        {
            properties[Records.MenuValueConverter.Toward] = new JsonObject
            {
                ["type"] = new JsonArray("object", "null"),
                ["description"] = "For one that goes by a track: other stops while that's going to one of its own or is there, by its name.",
                ["additionalProperties"] = Stops("What it is along the way there."),
            };
        }
        var bound = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = new JsonArray(Records.MenuValueConverter.Bind),
            ["additionalProperties"] = false,
        };
        return new JsonObject { ["anyOf"] = new JsonArray(given, bound) };

        JsonObject Stops(string description) => new()
        {
            ["type"] = new JsonArray("array", "null"),
            ["description"] = description,
            ["items"] = new JsonObject
            {
                ["type"] = "array",
                ["prefixItems"] = new JsonArray(new JsonObject { ["type"] = new JsonArray("number", "string") }, stop.DeepClone()),
                ["minItems"] = 2,
                ["maxItems"] = 2,
            },
        };
    }

    /// <summary>What a bindable property is where it's given.</summary>
    private static JsonObject GivenSchema(Type type, bool nullable) => type == typeof(RecordId) ? IdSchema(nullable) : ShapeOf(type, nullable) ?? Plain(type, nullable);

    private static JsonObject Plain(Type type, bool nullable)
    {
        var name = type == typeof(bool) ? "boolean" : type == typeof(int) ? "integer" : "number";
        return new JsonObject { ["type"] = nullable ? new JsonArray(name, "null") : name };
    }

    /// <summary>What the menus' models have (<see cref="MenuModels"/>), for the description of a field that names it.</summary>
    private static string BoundNames(Func<MenuModel, IEnumerable<string>> names) => string.Join(" ", MenuModels.All.Where(m => names(m).Any()).Select(m => $"In a menu of the kind {m.Kind}, {string.Join(", ", names(m))}."));

    private static JsonObject Tuple(int count, JsonObject item, bool nullable) => new()
    {
        ["type"] = nullable ? new JsonArray("array", "null") : "array",
        ["items"] = item,
        ["minItems"] = count,
        ["maxItems"] = count,
    };

    /// <summary>
    /// A positional list's key, or a list of them (<see cref="KeyOfAttribute"/>): a number, or a plugin's name for an element
    /// (<see cref="PositionalLists.NamePattern"/>).
    /// </summary>
    private static JsonObject KeySchema(JsonObject schema)
    {
        var key = new JsonObject
        {
            ["anyOf"] = new JsonArray(
                new JsonObject { ["type"] = "integer", ["minimum"] = 0 },
                new JsonObject { ["type"] = "string", ["pattern"] = PositionalLists.NamePattern }),
        };
        if (schema["items"] is JsonObject)
        {
            schema["items"] = key;
            return schema;
        }
        if (schema["type"] is JsonArray types && types.Any(t => (string?)t == "null"))
            ((JsonArray)key["anyOf"]!).Add(new JsonObject { ["type"] = "null" });
        return key;
    }

    /// <summary>
    /// Lets a patch's plain list (<see cref="IsPlainList"/>), in <paramref name="node"/>'s properties and theirs, be either a list, which
    /// replaces it, or an object of list operations (<see cref="ListOps"/>) on elements of its kind.
    /// </summary>
    private static void PatchLists(JsonObject node, Type type, string pointer, List<(string From, string To)> moved)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (node["anyOf"] is JsonArray branches && DiscriminatorField(type) is { } discriminator)
        {
            for (var i = 0; i < branches.Count; i++)
            {
                var kind = (string?)branches[i]?["properties"]?[discriminator]?["const"];
                if (branches[i] is JsonObject branch && DerivedTypes(type).FirstOrDefault(d => d.Discriminator == kind).Type is { } derived)
                    PatchLists(branch, derived, $"{pointer}/anyOf/{i}", moved);
            }
            return;
        }
        if (node["properties"] is not JsonObject properties)
        {
            if (node["items"] is JsonObject items && ElementType(type) is { } element)
                PatchLists(items, element, pointer + "/items", moved);
            else if (node["additionalProperties"] is JsonObject values && DictionaryTypes(type) is { } map)
                PatchLists(values, map.Value, pointer + "/additionalProperties", moved);
            return;
        }
        foreach (var (name, value) in properties.ToList())
        {
            if (Find(type, name) is not { } property || value is not JsonObject schema)
                continue;
            var at = $"{pointer}/properties/{name.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal)}";
            PatchLists(schema, property.Type, at, moved);
            if (!IsPlainList(property))
                continue;
            var items = schema["items"]?.DeepClone() ?? new JsonObject();
            JsonObject Elements() => new() { ["type"] = "array", ["items"] = items.DeepClone() };
            JsonObject Anchored() => new()
            {
                ["type"] = "object",
                ["propertyNames"] = new JsonObject { ["pattern"] = "^(0|[1-9][0-9]*)$" },
                ["additionalProperties"] = Elements(),
            };
            var operations = new JsonObject
            {
                ["type"] = "object",
                ["description"] = "List operations, which edit the list and leave what other plugins added: $append and $prepend add elements at the ends, "
                    + "$before and $after add them by an anchor, a position in the list as last written whole, and $remove takes anchors out.",
                ["properties"] = new JsonObject
                {
                    [ListOps.Prepend] = Elements(),
                    [ListOps.Before] = Anchored(),
                    [ListOps.After] = Anchored(),
                    [ListOps.Remove] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "integer", ["minimum"] = 0 } },
                    [ListOps.Append] = Elements(),
                },
                ["additionalProperties"] = false,
            };
            var description = schema["description"]?.DeepClone();
            schema.Remove("description");
            var either = new JsonObject();
            if (description is not null)
                either["description"] = description;
            properties[name] = either;
            either["anyOf"] = new JsonArray(schema, operations);
            moved.Add((at, at + "/anyOf/0"));
        }
    }

    /// <summary>Points every <c>$ref</c> under <paramref name="node"/> at where its target moved, in the order the targets moved.</summary>
    private static void Repoint(JsonNode? node, List<(string From, string To)> moved)
    {
        switch (node)
        {
            case JsonObject o:
                if (o["$ref"] is JsonValue r && r.TryGetValue(out string? target))
                {
                    foreach (var (from, to) in moved)
                    {
                        if (target == from || target.StartsWith(from + "/", StringComparison.Ordinal))
                            target = to + target[from.Length..];
                    }
                    o["$ref"] = target;
                }
                foreach (var (_, value) in o.ToList())
                    Repoint(value, moved);
                break;
            case JsonArray a:
                foreach (var value in a)
                    Repoint(value, moved);
                break;
        }
    }

    /// <summary>Makes an object's schema a patch's: nothing required, and every property may be null, all the way down.</summary>
    private static void Loosen(JsonObject schema)
    {
        schema.Remove("required");
        if (schema["properties"] is JsonObject properties)
        {
            foreach (var (name, property) in properties)
            {
                if (property is JsonObject p && name != MergePatch.RemoveField)
                {
                    AllowNull(p);
                    Loosen(p);
                }
            }
        }
        foreach (var branch in (schema["anyOf"] as JsonArray)?.OfType<JsonObject>().ToList() ?? [])
            Loosen(branch);
        if (schema["items"] is JsonObject items)
            Loosen(items);
        // A map's values are patched field by field, and null takes one out.
        if (schema["additionalProperties"] is JsonObject values)
        {
            AllowNull(values);
            Loosen(values);
        }
    }

    private static void AllowNull(JsonObject property)
    {
        switch (property["type"])
        {
            case JsonValue value when value.TryGetValue(out string? one) && one != "null":
                property["type"] = new JsonArray(one, "null");
                break;
            case JsonArray types when !types.Any(t => (string?)t == "null"):
                types.Add("null");
                break;
            case null when property["enum"] is JsonArray values && !values.Any(v => v is null):
                values.Add(null);
                break;
        }
    }
}
