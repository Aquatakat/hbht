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
/// What the record types say about their JSON, read from the serializer's own metadata so that the merge and the
/// record types can't drift: each property's JSON name and type, which lists are keyed and by what, and which
/// class a polymorphic object's discriminator names.
/// </summary>
public static class RecordSchema
{
    /// <summary>A keyed list's element type and the JSON names of the fields that identify an element.</summary>
    public sealed record KeyedList(Type ElementType, IReadOnlyList<string> Keys)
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
    public sealed record Property(string Name, Type Type, KeyedList? Keyed, PropertyInfo? Member = null, IReadOnlyList<string>? Targets = null)
    {
        /// <summary>Whether its value holds record IDs: an ID, or a list or map with them in it (<see cref="HoldsIds"/>).</summary>
        public bool HoldsIds => RecordSchema.HoldsIds(Type);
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
                list = new KeyedList(element, [.. keyed.Keys.Select(k => JsonName(element, k))]);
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
            properties[p.Name] = new Property(p.Name, p.PropertyType, list, member, refers?.Types);
        }
        return properties;
    });

    /// <summary>The property of <paramref name="type"/> that JSON field <paramref name="name"/> is, or null for no type or no such property.</summary>
    public static Property? Find(Type? type, string name) => type is null ? null : Properties(type).GetValueOrDefault(name);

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
    /// fields together (docs/systems/plugins.md#validation). A record object may carry <c>$schema</c>, which the loader ignores. With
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
        if (type == typeof(System.Numerics.Vector3) || type == typeof(System.Numerics.Vector2))
            return Tuple(type == typeof(System.Numerics.Vector3) ? 3 : 2, new JsonObject { ["type"] = "number" }, nullable);
        if (type == typeof(Records.Rgba))
            return Tuple(4, new JsonObject { ["type"] = "integer", ["minimum"] = 0, ["maximum"] = 255 }, nullable);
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
            if (property.Targets is { } targets)
                schema = Refers(schema, property.Type, targets);
            if ((Nullable.GetUnderlyingType(property.Type) ?? property.Type) is { IsEnum: true } e && e.IsDefined(typeof(FlagsAttribute), false))
            {
                var member = $"({string.Join('|', Enum.GetNames(e))})";
                schema["type"] = Nullable.GetUnderlyingType(property.Type) is null ? "string" : new JsonArray("string", "null");
                schema["pattern"] = $"^{member}(, *{member})*$";
                schema[FlagsKeyword] = new JsonArray([.. Enum.GetNames(e).Select(n => (JsonNode)n)]);
            }
            if (property.Member is { } m && RecordDocs.Of(m) is { } description)
                schema.Insert(0, "description", description);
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

    private static JsonObject Tuple(int count, JsonObject item, bool nullable) => new()
    {
        ["type"] = nullable ? new JsonArray("array", "null") : "array",
        ["items"] = item,
        ["minItems"] = count,
        ["maxItems"] = count,
    };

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
