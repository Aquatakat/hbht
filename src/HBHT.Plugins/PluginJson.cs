using System.Buffers;
using System.Collections;
using System.Collections.Concurrent;
using System.Numerics;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.Unicode;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// Marks a record's number whose zero is one value among others, such as an index, a row, a coordinate or an hour, so that it's
/// written when it's 0 (docs/systems/plugins.md#how-records-are-written). Any other number of a record is left out at 0, which
/// it reads back as.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class KeepZeroAttribute : Attribute;

/// <summary>
/// How plugin source is read and written: JSON with comments and trailing commas (ADR 0005),
/// camelCase fields, enums as names, IDs as strings and vectors as arrays. Saves use the same. The importer writes
/// indented output so that two imports diff cleanly.
/// </summary>
/// <remarks>
/// A record's field is left out where it's none, nothing, zero or false (ADR 0051, <see cref="LeaveOutNone"/>), and reads back as
/// that: null, false, an empty list or map, or 0 where the zero means none (a number marked <see cref="KeepZeroAttribute"/>, or the
/// key of a keyed list, is written at 0). A field whose C# default is something else is written whatever its value.
/// </remarks>
public static class PluginJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
        IndentSize = 1,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new RecordIdConverter(), new Vector2Converter(), new Vector3Converter(), new RgbaConverter(), new JsonStringEnumConverter() },
        // Explicit, so a type's metadata can be asked for (RecordSchema, MapObjectKinds) before anything is read with these:
        // without it, GetTypeInfo throws until the first read fills the resolver in, as the editor's map view did at start.
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { LeaveOutNone } },
    };

    /// <summary>
    /// <see cref="Options"/> that write every field, null, false, empty and 0 among them, which nothing reads: two records written so
    /// are the same JSON only if they hold the same values, which is how the importer checks that what it wrote reads back as it built it.
    /// </summary>
    public static JsonSerializerOptions Complete { get; } = new(Options)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { WriteEverything } },
    };

    private static void WriteEverything(JsonTypeInfo info)
    {
        foreach (var property in info.Properties)
        {
            if (property.AttributeProvider is not PropertyInfo member || member.GetCustomAttribute<JsonIgnoreAttribute>() is not { Condition: JsonIgnoreCondition.Always })
                property.ShouldSerialize = null;
        }
    }

    public static JsonDocumentOptions DocumentOptions { get; } = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// <see cref="DocumentOptions"/> that refuse a field written twice in one object, which would otherwise throw only once something
    /// looks in it. Mods' files are read so.
    /// </summary>
    public static JsonDocumentOptions ModDocumentOptions { get; } = DocumentOptions with { AllowDuplicateProperties = false };

    /// <summary>A JSON file's bytes, without the byte order mark some editors start one with, which the parser refuses.</summary>
    public static ReadOnlyMemory<byte> ReadFile(string path) => WithoutMark(File.ReadAllBytes(path));

    internal static ReadOnlyMemory<byte> WithoutMark(ReadOnlyMemory<byte> bytes) =>
        bytes.Span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? bytes[3..] : bytes;

    /// <summary>
    /// Refuses a file's text that parses but has strings in it that can't be read, which would otherwise throw only once something reads one: text that isn't UTF-8,
    /// wherever it is in the file, and a <c>\u</c> escape that's half of a character. It's a <see cref="JsonException"/> with its line, as for text that doesn't parse.
    /// </summary>
    internal static void CheckText(ReadOnlyMemory<byte> file)
    {
        var text = WithoutMark(file).Span;
        if (LineNotUtf8(text) is { } line)
            throw new JsonException("A character here isn't UTF-8. In your text editor, save the file as UTF-8.", null, line - 1, null);
        if (text.IndexOf("\\u"u8) < 0)
            return;
        var reader = new Utf8JsonReader(text, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        while (reader.Read())
        {
            if (!reader.ValueIsEscaped)
                continue;
            try
            {
                _ = reader.GetString();
            }
            catch (InvalidOperationException e)
            {
                throw new JsonException("A \\u here spells half of a character. Write the character itself.", null, text[..(int)reader.TokenStartIndex].Count((byte)'\n'), null, e);
            }
        }
    }

    /// <summary>The first line, from 1, of a file's text with something in it that isn't UTF-8, or null for none, as in all that's been saved as UTF-8.</summary>
    internal static int? LineNotUtf8(ReadOnlySpan<byte> text)
    {
        if (Utf8.IsValid(text))
            return null;
        var at = 0;
        while (Rune.DecodeFromUtf8(text[at..], out _, out var length) == OperationStatus.Done)
            at += length;
        return text[..at].Count((byte)'\n') + 1;
    }

    /// <summary>
    /// <see cref="Options"/> that refuse what those overlook: a field the record type lacks, a <c>type</c> discriminator none
    /// of its kinds has, a null where the type allows none, and a missing field with no default (a constructor parameter
    /// that's neither nullable nor defaulted nor left out of the writer's output). <see cref="PluginSet.Validate"/> reads every
    /// record with them, and the JSON Schema is exported from them, so a schema says what validation says. Reads stay with
    /// <see cref="Options"/>: a view such as <see cref="DbRecord"/> reads part of a record, and a save skips what it doesn't know.
    /// </summary>
    public static JsonSerializerOptions Strict { get; } = new(Options)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { LeaveOutNone, Stricten } },
    };

    /// <summary>
    /// <see cref="Strict"/> but for what it needn't know: an unknown field or kind is skipped, as <see cref="Options"/> do, while a missing
    /// field or a null where the type allows none is refused. A set with a mod's mistakes in it reads the mod's records so
    /// (<see cref="PluginSet.LoadInstalledWithProblems"/>), so that whatever reads is whole.
    /// </summary>
    public static JsonSerializerOptions Whole { get; } = new(Options)
    {
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { LeaveOutNone, RequireFields } },
    };

    private static void Stricten(JsonTypeInfo info)
    {
        if (info.PolymorphismOptions is { } polymorphism)
            polymorphism.IgnoreUnrecognizedTypeDiscriminators = false;
        RequireFields(info);
    }

    private static void RequireFields(JsonTypeInfo info)
    {
        foreach (var property in info.Properties)
        {
            // ShouldSerialize is set by LeaveOutNone: such a field is left out when it's none, so it isn't required.
            if (property.AssociatedParameter is { HasDefaultValue: false, IsNullable: false } && property.ShouldSerialize is null)
                property.IsRequired = true;
        }
    }

    /// <summary>
    /// The rule a record's fields are written by (ADR 0051): what's none, nothing, zero or false is left out, and read back as that.
    /// It applies to the records' own types (<see cref="ChunkRecord"/>'s namespace), not to saves or settings, which keep every field.
    /// <list type="bullet">
    /// <item>A field whose constructor parameter defaults to something other than null, false or 0 is always written, so that
    /// leaving it out can't read back as another value.</item>
    /// <item>A <c>bool</c> is written when true, a flags enum when it has a flag, a list or map when it has an element, and a
    /// number when it isn't 0, unless it's marked <see cref="KeepZeroAttribute"/> or is a keyed list's key. Null is left out
    /// everywhere (<see cref="JsonIgnoreCondition.WhenWritingNull"/>).</item>
    /// <item>A list or map that isn't nullable reads back as an empty one where it was left out.</item>
    /// </list>
    /// A plain enum marked <see cref="JsonIgnoreCondition.WhenWritingDefault"/> is left out at its first member, where nearly every one is that.
    /// A nullable number or enum, any other plain enum, a string and a struct such as a vector are written whatever they hold, null aside.
    /// </summary>
    private static void LeaveOutNone(JsonTypeInfo info)
    {
        if (info.Kind != JsonTypeInfoKind.Object || info.Type.Namespace != typeof(ChunkRecord).Namespace)
            return;
        List<(PropertyInfo Member, Type Type)>? emptyWhenMissing = null;
        foreach (var property in info.Properties)
        {
            if (property.AttributeProvider is not PropertyInfo member || member.GetCustomAttribute<JsonIgnoreAttribute>() is { Condition: JsonIgnoreCondition.Always })
                continue;
            if (property.PropertyType.IsEnum && member.GetCustomAttribute<JsonIgnoreAttribute>() is { Condition: JsonIgnoreCondition.WhenWritingDefault })
            {
                property.ShouldSerialize = static (_, value) => Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture) != 0;
                continue;
            }
            if (property.AssociatedParameter is { HasDefaultValue: true } parameter && !IsNone(parameter.DefaultValue))
            {
                property.ShouldSerialize = null;
                continue;
            }
            var type = property.PropertyType;
            if (type == typeof(bool))
                property.ShouldSerialize = static (_, value) => (bool)value!;
            else if (type.IsEnum && type.IsDefined(typeof(FlagsAttribute)))
                property.ShouldSerialize = static (_, value) => Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture) != 0;
            else if (type.IsPrimitive)
                property.ShouldSerialize = member.IsDefined(typeof(KeepZeroAttribute)) || IsKey(info.Type, member.Name) ? null : static (_, value) => !IsNone(value);
            else if (type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type))
            {
                property.ShouldSerialize = static (_, value) => value is IEnumerable items && items.GetEnumerator() is var e && e.MoveNext();
                if (new NullabilityInfoContext().Create(member).ReadState != NullabilityState.Nullable && member.CanWrite)
                    (emptyWhenMissing ??= []).Add((member, type));
            }
        }
        if (emptyWhenMissing is { } lists)
        {
            var then = info.OnDeserialized;
            info.OnDeserialized = record =>
            {
                then?.Invoke(record);
                foreach (var (member, type) in lists)
                {
                    if (member.GetValue(record) is null)
                        member.SetValue(record, Empty(type));
                }
            };
        }
    }

    /// <summary>Whether a value is what a record leaves out: null, false or 0.</summary>
    private static bool IsNone(object? value) => value switch
    {
        null => true,
        bool b => !b,
        int i => i == 0,
        float f => f == 0,
        double d => d == 0,
        byte b => b == 0,
        uint u => u == 0,
        short s => s == 0,
        ushort u => u == 0,
        long l => l == 0,
        sbyte s => s == 0,
        ulong u => u == 0,
        _ => false,
    };

    /// <summary>The element types of the keyed lists (<see cref="KeyedListAttribute"/>), with the members that key them.</summary>
    private static readonly Lazy<IReadOnlyList<(Type Element, IReadOnlyList<string> Keys)>> KeyedElements = new(() =>
    [
        .. typeof(ChunkRecord).Assembly.GetTypes().Where(t => t.Namespace == typeof(ChunkRecord).Namespace)
            .SelectMany(t => t.GetProperties())
            .Where(p => p.IsDefined(typeof(KeyedListAttribute)))
            .Select(p => (Element: p.PropertyType.GetGenericArguments().Single(), p.GetCustomAttribute<KeyedListAttribute>()!.Keys)),
    ]);

    /// <summary>Whether a member of <paramref name="type"/> keys a keyed list it's an element of, which a patch finds it by, so it's always written.</summary>
    private static bool IsKey(Type type, string member) => KeyedElements.Value.Any(k => k.Element.IsAssignableFrom(type) && k.Keys.Contains(member));

    private static readonly ConcurrentDictionary<Type, object> Empties = new();

    /// <summary>An empty list or map of a record's field's type, as reading <c>[]</c> or <c>{}</c> gives.</summary>
    private static object Empty(Type type) => Empties.GetOrAdd(type, static t =>
        JsonSerializer.Deserialize(t.IsGenericType && t.GetGenericTypeDefinition() is var g
            && (g == typeof(IReadOnlyDictionary<,>) || g == typeof(IDictionary<,>) || g == typeof(Dictionary<,>)) ? "{}" : "[]", t, Options)!);

    private sealed class RecordIdConverter : JsonConverter<RecordId>
    {
        public override RecordId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            RecordId.TryParse(reader.GetString(), out var id, out var error) ? id : throw new JsonException(error);

        public override void Write(Utf8JsonWriter writer, RecordId value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToString());

        // An object keyed by record ID, such as a sheet's skills (docs/systems/characters.md#the-records), which merges key by key.
        public override RecordId ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            RecordId.TryParse(reader.GetString(), out var id, out var error) ? id : throw new JsonException(error);

        public override void WriteAsPropertyName(Utf8JsonWriter writer, RecordId value, JsonSerializerOptions options) =>
            writer.WritePropertyName(value.ToString());
    }

    /// <summary>
    /// A list of numbers that's one value, or a <see cref="JsonException"/> that says its shape: one with a path of its own, as reading the list
    /// throws, would keep the serializer from giving the field's.
    /// </summary>
    private static T[]? Numbers<T>(ref Utf8JsonReader reader, JsonSerializerOptions options, string shape)
    {
        try
        {
            return JsonSerializer.Deserialize<T[]>(ref reader, options);
        }
        catch (JsonException)
        {
            throw new JsonException(shape);
        }
    }

    private sealed class Vector2Converter : JsonConverter<Vector2>
    {
        public override Vector2 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            const string shape = "A 2D vector is [x, y].";
            return Numbers<float>(ref reader, options, shape) is [var x, var y] ? new Vector2(x, y) : throw new JsonException(shape);
        }

        public override void Write(Utf8JsonWriter writer, Vector2 value, JsonSerializerOptions options) =>
            writer.WriteRawValue($"[{JsonSerializer.Serialize(value.X)}, {JsonSerializer.Serialize(value.Y)}]");
    }

    private sealed class Vector3Converter : JsonConverter<Vector3>
    {
        public override Vector3 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            const string shape = "A vector is [x, y, z].";
            return Numbers<float>(ref reader, options, shape) is [var x, var y, var z] ? new Vector3(x, y, z) : throw new JsonException(shape);
        }

        // On one line, even in indented output.
        public override void Write(Utf8JsonWriter writer, Vector3 value, JsonSerializerOptions options) =>
            writer.WriteRawValue($"[{Number(value.X)}, {Number(value.Y)}, {Number(value.Z)}]");

        private static string Number(float value) => JsonSerializer.Serialize(value);
    }

    private sealed class RgbaConverter : JsonConverter<Rgba>
    {
        public override Rgba Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            const string shape = "A colour is [r, g, b, a], 0–255.";
            // Not byte[], which JSON reads as base64.
            return Numbers<int>(ref reader, options, shape) is [var r, var g, var b, var a] values && values.All(v => v is >= 0 and <= 255)
                ? new Rgba((byte)r, (byte)g, (byte)b, (byte)a)
                : throw new JsonException(shape);
        }

        public override void Write(Utf8JsonWriter writer, Rgba value, JsonSerializerOptions options) =>
            writer.WriteRawValue($"[{value.R}, {value.G}, {value.B}, {value.A}]");
    }
}
