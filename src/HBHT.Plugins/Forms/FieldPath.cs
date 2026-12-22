using System.Globalization;
using System.Text.Json.Nodes;

namespace HBHT.Plugins.Forms;

/// <summary>
/// Where a field is in a record, as steps from the record: a field by its name, a keyed list's element by its key, a plain list's by its place and a map's
/// value by its key. Written out it's a setter path (<see cref="FieldConflict.Path"/>), <c>objects[12].position</c>, which <see cref="Find"/> reads again.
/// </summary>
public sealed class FieldPath : IEquatable<FieldPath>
{
    private enum Step
    {
        Field,
        Element,
        Item,
        Entry,
    }

    private readonly (Step Step, string Name, RecordSchema.KeyedList? Keyed)[] _steps;

    private FieldPath((Step, string, RecordSchema.KeyedList?)[] steps, string text) => (_steps, Text) = (steps, text);

    /// <summary>The record itself.</summary>
    public static FieldPath Root { get; } = new([], "");

    /// <summary>The path as setter paths are spelt.</summary>
    public string Text { get; }

    public bool IsRoot => _steps.Length == 0;

    /// <summary>What it's in, or null for the record.</summary>
    public FieldPath? Parent => IsRoot ? null : _steps[..^1].Aggregate(Root, (path, step) => path.With(step));

    /// <summary>The last step's name: a field's, an element's key or place, or a map's key.</summary>
    public string Name => IsRoot ? "" : _steps[^1].Name;

    /// <summary>The place of an element of a plain list, or null for anything else.</summary>
    public int? At => !IsRoot && _steps[^1].Step == Step.Item ? int.Parse(_steps[^1].Name, CultureInfo.InvariantCulture) : null;

    /// <summary>Whether it's an element of a list, rather than a field or a map's value.</summary>
    public bool IsElement => !IsRoot && _steps[^1].Step is Step.Element or Step.Item;

    /// <summary>Whether it's one of the fields that the element of a keyed list it's in is found by.</summary>
    public bool IsKey => _steps.Length > 1 && _steps[^2] is { Step: Step.Element, Keyed: { } keyed } && keyed.Keys.Contains(Name);

    public int Depth => _steps.Length;

    public FieldPath Field(string name) => With((Step.Field, name, null));

    /// <summary>A keyed list's element, by its key as the list spells it.</summary>
    public FieldPath Element(string key, RecordSchema.KeyedList keyed) => With((Step.Element, key, keyed));

    /// <summary>A plain list's element, by its place from 0.</summary>
    public FieldPath Item(int at) => With((Step.Item, at.ToString(CultureInfo.InvariantCulture), null));

    /// <summary>A map's value, by its key.</summary>
    public FieldPath Entry(string key) => With((Step.Entry, key, null));

    private FieldPath With((Step Step, string Name, RecordSchema.KeyedList? Keyed) step) => new([.. _steps, step],
        step.Step is Step.Element or Step.Item ? $"{Text}[{step.Name}]" : Text.Length == 0 ? step.Name : $"{Text}.{step.Name}");

    /// <summary>Whether this is <paramref name="other"/> or in it.</summary>
    public bool IsIn(FieldPath other) => _steps.Length >= other._steps.Length && !other._steps.Where((step, i) => step.Step != _steps[i].Step || step.Name != _steps[i].Name).Any();

    /// <summary>Where this is once <paramref name="was"/> is at <paramref name="now"/>, as an element with another key is: the same for what isn't in it.</summary>
    public FieldPath Following(FieldPath was, FieldPath now) => IsIn(was) ? _steps[was._steps.Length..].Aggregate(now, (path, step) => path.With(step)) : this;

    /// <summary>What's there in a record, or null for nothing.</summary>
    public JsonNode? In(JsonNode? record) => _steps.Aggregate(record, (at, step) => step.Step switch
    {
        Step.Element => (at as JsonArray)?.FirstOrDefault(e => step.Keyed!.KeyOf(e) == step.Name),
        Step.Item => at is JsonArray a && int.Parse(step.Name, CultureInfo.InvariantCulture) is var i && i < a.Count ? a[i] : null,
        _ => (at as JsonObject)?[step.Name],
    });

    /// <summary>
    /// Reads a setter path of a record that's an object of <paramref name="type"/>, as far as the record goes: what it names that isn't there, such as a field that's missing, is
    /// the last step.
    /// </summary>
    public static FieldPath Find(string text, JsonObject record, Type type)
    {
        var path = Root;
        JsonNode? node = record;
        var at = FieldType.Of(type);
        while (text.Length > path.Text.Length)
        {
            var rest = text[path.Text.Length..];
            FieldPath? next = null;
            FieldType? nextType = null;
            if (rest[0] == '[' && node is JsonArray elements && at is { Kind: FieldKind.List, Element: { } element })
            {
                var keys = Enumerable.Range(0, elements.Count).Select(i => at.Keyed?.KeyOf(elements[i]) ?? i.ToString(CultureInfo.InvariantCulture));
                if (keys.Where(k => StartsWith(rest, $"[{k}]")).MaxBy(k => k.Length) is { } key)
                    (next, nextType) = (at.Keyed is { } keyed ? path.Element(key, keyed) : path.Item(int.Parse(key, CultureInfo.InvariantCulture)), element);
            }
            else if (node is JsonObject entries && at is { Kind: FieldKind.Map, Element: { } value })
            {
                if (entries.Where(e => StartsWith(rest, $".{e.Key}")).MaxBy(e => e.Key.Length) is { Key: { } key })
                    (next, nextType) = (path.Entry(key), value);
            }
            else if (at.Kind == FieldKind.Object && rest.TrimStart('.') is var fields)
            {
                var name = fields.IndexOfAny(['.', '[']) is >= 0 and var end ? fields[..end] : fields;
                next = path.Field(name);
                nextType = RecordSchema.Find(at.ConcreteOf(node), name) is { } property ? FieldType.Of(property) : null;
            }
            if (next is null)
                break;
            path = next;
            node = path.In(record);
            if (nextType is null || node is null)
                break;
            at = nextType;
        }
        return path;

        static bool StartsWith(string rest, string step) => rest.StartsWith(step, StringComparison.Ordinal) && (rest.Length == step.Length || rest[step.Length] is '.' or '[');
    }

    public bool Equals(FieldPath? other) => other is not null && _steps.Length == other._steps.Length && IsIn(other);

    public override bool Equals(object? obj) => Equals(obj as FieldPath);

    public override int GetHashCode() => Text.GetHashCode(StringComparison.Ordinal);

    public override string ToString() => Text;
}
