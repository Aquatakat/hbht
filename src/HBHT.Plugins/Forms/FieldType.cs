using System.Collections.Concurrent;
using System.Numerics;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>What sort of value a field holds, which is how a form shows it and what can be typed or picked in it.</summary>
public enum FieldKind
{
    /// <summary>A whole number.</summary>
    Whole,
    /// <summary>Any number.</summary>
    Number,
    Text,
    /// <summary>True or false.</summary>
    Switch,
    /// <summary>One of an enum's members.</summary>
    Choice,
    /// <summary>Any of an enum's members together.</summary>
    Flags,
    /// <summary>The ID of another record.</summary>
    Link,
    /// <summary>The record's own ID, which can't be changed.</summary>
    Id,
    /// <summary>The key of an element of one of the record's lists (<see cref="KeyOfAttribute"/>): a node a script goes on to.</summary>
    Key,
    /// <summary>Two or three numbers.</summary>
    Vector,
    Colour,
    /// <summary>A plain list of numbers, written on one line.</summary>
    Numbers,
    /// <summary>A plain list of names, or of names and numbers, which one alone stands for too, written on one line.</summary>
    Names,
    /// <summary>Elements of one type, in order.</summary>
    List,
    /// <summary>Values by key, such as a sheet's levels by skill.</summary>
    Map,
    /// <summary>Fields of its own.</summary>
    Object,
    /// <summary>A size of a menu's element: pixels, a share, or a word (<see cref="MenuSize"/>).</summary>
    Size,
    /// <summary>What a menu's part is told: words, a picture's ID, a number, or true or false (<see cref="MenuGiven"/>).</summary>
    Told,
    /// <summary>What's either given or comes from what a menu knows (<see cref="MenuValue{T}"/>), typed on one line.</summary>
    Bound,
}

/// <summary>
/// A field's type as a form takes it, from what <see cref="RecordSchema"/> says of it: its kind, and what goes with that. A list has its elements' and a
/// map its keys' and values', so that everything in a record has one.
/// </summary>
public sealed class FieldType
{
    private static readonly ConcurrentDictionary<Type, FieldType> Objects = new();

    private FieldType(Type type, RecordSchema.Property? property)
    {
        IsNullable = Nullable.GetUnderlyingType(type) is not null;
        Type = type = Nullable.GetUnderlyingType(type) ?? type;
        Targets = property?.Targets;
        KeyOf = property?.KeyOf;
        Place = property?.Member?.GetCustomAttribute<OpPlaceAttribute>()?.Use ?? OpUse.None;
        Words = property?.Member?.GetCustomAttribute<OneOfAttribute>()?.Words;
        IsTime = property?.Name == "ticks" && typeof(ScriptOp).IsAssignableFrom(property.Member?.DeclaringType);
        Kinds = RecordSchema.DerivedTypes(type);
        KindField = Kinds.Count > 0 ? RecordSchema.DiscriminatorField(type) : null;
        if (type == typeof(RecordId))
        {
            // The one ID that names no other record is the record's own.
            Kind = property is not null && Targets is null ? FieldKind.Id : FieldKind.Link;
        }
        else if (type == typeof(MenuSize))
        {
            Kind = FieldKind.Size;
        }
        else if (type == typeof(MenuGiven))
        {
            Kind = FieldKind.Told;
        }
        else if (MenuValueConverter.TypeIn(type) is { } given)
        {
            (Kind, Element) = (FieldKind.Bound, new FieldType(given, property));
        }
        else if (RecordSchema.DictionaryTypes(type) is { } map)
        {
            (Kind, Key, Element) = (FieldKind.Map, new FieldType(map.Key, RecordSchema.HoldsIds(map.Key) ? property : null), new FieldType(map.Value, RecordSchema.HoldsIds(map.Value) ? property : null));
        }
        else if (RecordSchema.ElementType(type) is { } element)
        {
            Element = new FieldType(element, property) { IsElement = true };
            Keyed = property?.Keyed;
            // Numbers alone need no line each, but a key needs saying what it's the key of.
            Kind = Element.Kind is FieldKind.Whole or FieldKind.Number && Keyed is null ? FieldKind.Numbers
                : property?.Member?.GetCustomAttribute<JsonConverterAttribute>()?.ConverterType is { } reads && (reads == typeof(OneOrMoreConverter) || reads == typeof(OneOrMoreNamesConverter)) ? FieldKind.Names : FieldKind.List;
        }
        else if (KeyOf is not null)
        {
            Kind = FieldKind.Key;
        }
        else if (type == typeof(Vector2) || type == typeof(Vector3))
        {
            (Kind, Count) = (FieldKind.Vector, type == typeof(Vector2) ? 2 : 3);
        }
        else if (type == typeof(Rgba))
        {
            (Kind, Count) = (FieldKind.Colour, 4);
        }
        else if (type.IsEnum)
        {
            Kind = type.IsDefined(typeof(FlagsAttribute), false) ? FieldKind.Flags : FieldKind.Choice;
            Members = [.. Enum.GetNames(type).Where(n => Kind == FieldKind.Choice || Convert.ToInt64(Enum.Parse(type, n), System.Globalization.CultureInfo.InvariantCulture) != 0)];
        }
        else if (type == typeof(bool))
        {
            Kind = FieldKind.Switch;
        }
        else if (type == typeof(string))
        {
            Kind = FieldKind.Text;
        }
        else if (type == typeof(float) || type == typeof(double))
        {
            Kind = FieldKind.Number;
        }
        else if (type.IsPrimitive)
        {
            Kind = FieldKind.Whole;
            Range = RangeOf(type);
        }
        else
        {
            Kind = FieldKind.Object;
        }
    }

    /// <summary>What a whole number's type can hold. Not by its fields' names: the packages' runtime is trimmed of constants, which nothing but their names leads to.</summary>
    private static (double Least, double Most) RangeOf(Type type) => Type.GetTypeCode(type) switch
    {
        TypeCode.SByte => (sbyte.MinValue, sbyte.MaxValue),
        TypeCode.Byte => (byte.MinValue, byte.MaxValue),
        TypeCode.Int16 => (short.MinValue, short.MaxValue),
        TypeCode.UInt16 => (ushort.MinValue, ushort.MaxValue),
        TypeCode.Int32 => (int.MinValue, int.MaxValue),
        TypeCode.UInt32 => (uint.MinValue, uint.MaxValue),
        TypeCode.Int64 => (long.MinValue, long.MaxValue),
        TypeCode.UInt64 => (ulong.MinValue, ulong.MaxValue),
        _ => throw new ArgumentException($"{type} isn't a whole number."),
    };

    /// <summary>A record's type as a whole, or any object's.</summary>
    public static FieldType Of(Type type) => Objects.GetOrAdd(type, static t => new FieldType(t, null));

    private static readonly ConcurrentDictionary<RecordSchema.Property, FieldType> Properties = new(ReferenceEqualityComparer.Instance);

    /// <summary>What a property holds.</summary>
    public static FieldType Of(RecordSchema.Property property) => Properties.GetOrAdd(property, static p => new FieldType(p.Type, p));

    /// <summary>
    /// What's at a setter path of a record type, by the types alone, so that it needs no record: where an object may be of several kinds, the first with the field. Null for a path the
    /// type lacks.
    /// </summary>
    public static FieldType? At(string recordType, string path)
    {
        var at = RecordTypes.ClassOf(recordType) is { } holder ? Of(holder) : null;
        for (var rest = path.AsSpan(); at is not null && rest.Length > 0;)
        {
            rest = rest.TrimStart('.');
            if (at.Element is { } element && at.Kind != FieldKind.Map && rest[0] == '[' && rest.IndexOf(']') is > 0 and var close)
            {
                at = element;
                rest = rest[(close + 1)..];
                continue;
            }
            // A map's keys are IDs, which have no dots or brackets in them, but for a font's, whose values hold nothing further.
            var end = at.Kind == FieldKind.Map && !at.Element!.IsNest ? -1 : rest.IndexOfAny(".[");
            var name = (end < 0 ? rest : rest[..end]).ToString();
            rest = end < 0 ? [] : rest[end..];
            var type = at;
            at = at.Kind == FieldKind.Map ? at.Element : at.Kind != FieldKind.Object ? null
                : (RecordSchema.Find(type.Type, name) ?? type.Kinds.Select(k => RecordSchema.Find(k.Type, name)).FirstOrDefault(p => p is not null)) is { } property ? Of(property) : null;
        }
        return at;
    }

    public FieldKind Kind { get; }

    /// <summary>The C# type, without its <c>?</c>.</summary>
    public Type Type { get; }

    /// <summary>Whether it's a number, enum or ID that may be none, which isn't the same as 0.</summary>
    public bool IsNullable { get; }

    /// <summary>The record types a link may name.</summary>
    public IReadOnlyList<string>? Targets { get; }

    /// <summary>The list whose elements a <see cref="FieldKind.Key"/> is the key of, by its field's name.</summary>
    public string? KeyOf { get; }

    /// <summary>Where ops held here run, which decides which can be here; none for what isn't an op.</summary>
    public OpUse Place { get; }

    /// <summary>For text that's one of some words the game knows, what words those are (<see cref="Vocabulary"/>); null for any text.</summary>
    public string? Words { get; }

    /// <summary>Whether it's how long an op takes, which the record has in ticks and a form in seconds (<see cref="FieldText.Shown"/>).</summary>
    public bool IsTime { get; }

    /// <summary>An enum's members.</summary>
    public IReadOnlyList<string> Members { get; } = [];

    /// <summary>The kinds an object may be, by what its <see cref="KindField"/> says: an op's, an effect's, a map object's. Empty for an object of one kind.</summary>
    public IReadOnlyList<(string Discriminator, Type Type)> Kinds { get; }

    /// <summary>The field that says which of <see cref="Kinds"/> an object is.</summary>
    public string? KindField { get; }

    /// <summary>How a keyed list tells its elements apart; null for a plain list, whose elements go by their place.</summary>
    public RecordSchema.KeyedList? Keyed { get; }

    /// <summary>A list's elements' type, or a map's values', or what a bound property is where it's given.</summary>
    public FieldType? Element { get; }

    /// <summary>A map's keys' type.</summary>
    public FieldType? Key { get; }

    /// <summary>How many numbers a vector or a colour has.</summary>
    public int Count { get; }

    /// <summary>The least and most a whole number can be.</summary>
    public (double Least, double Most)? Range { get; }

    private bool IsElement { get; init; }

    /// <summary>Whether it holds others: a list, a map or an object.</summary>
    public bool IsNest => Kind is FieldKind.List or FieldKind.Map or FieldKind.Object;

    /// <summary>Whether its value is a record's ID, or for one that can come from the menu, may be.</summary>
    public bool IsLink => Kind == FieldKind.Link || Kind == FieldKind.Bound && Element!.Kind == FieldKind.Link;

    /// <summary>The ID of a record as a value of the type has it alone, or null for one that names none, or that goes by something.</summary>
    public string? LinkOf(JsonNode? value) => IsLink && value is JsonValue v && v.TryGetValue(out string? id) ? id : null;

    /// <summary>The C# type an object of this one is, by its kind.</summary>
    public Type ConcreteOf(JsonNode? value) => Kinds.Count > 0 && value is JsonObject o ? RecordSchema.Concrete(Type, o) : Type;

    /// <summary>The properties an object of a type has in its JSON, in their order; what's worked out from the others isn't one.</summary>
    public static IReadOnlyList<RecordSchema.Property> PropertiesOf(Type type) => Declared.GetOrAdd(type, static t =>
        [.. RecordSchema.Properties(t).Values.Where(p => p.Member?.GetCustomAttribute<JsonIgnoreAttribute>() is not { Condition: JsonIgnoreCondition.Always })]);

    private static readonly ConcurrentDictionary<Type, IReadOnlyList<RecordSchema.Property>> Declared = new();

    public override string ToString() => Kind switch
    {
        FieldKind.List => $"a list of {Element}",
        FieldKind.Map => $"a map of {Element} by {Key}",
        _ => $"{Kind} ({Type.Name})",
    };
}
