using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using HBHT.Plugins.Editing;

namespace HBHT.Plugins.Forms;

/// <summary>
/// Paths and values as someone types them at a command line, where there's no list to pick from: what isn't a field is refused, with what is. <see cref="FieldPath.Find"/> is for paths
/// that are known to be right.
/// </summary>
public static partial class TypedPath
{
    /// <summary>
    /// Reads a path, <c>weapon.missile.speed</c>, <c>nodes[3].text</c> or <c>sheet.skills.aidyn:skill/2</c>, by the record's type: what it leads to needn't be set yet, but a list's
    /// element has to be there. A path that can't be is a <see cref="ModEditException"/> that says what can.
    /// </summary>
    /// <param name="record">The record, or null to go by the type alone, where any element will do: <c>nodes.effect</c>.</param>
    public static (FieldPath Path, FieldType Type) Read(string text, JsonObject? record, FieldType type)
    {
        var (path, at, node, rest) = (FieldPath.Root, type, (JsonNode?)record, text.Trim());
        while (rest.Length > 0)
        {
            rest = rest.TrimStart('.');
            if (rest.Length == 0)
                throw new ModEditException($"{text.Trim()} ends with a dot, so it doesn't say which field.");
            string step;
            switch (at.Kind)
            {
                case FieldKind.Object:
                    (step, rest) = Cut(rest);
                    var holder = at.ConcreteOf(node);
                    var fields = FieldType.PropertiesOf(holder);
                    if (holder == at.Type && at.Kinds.Count > 0)
                        fields = [.. fields, .. record is null ? at.Kinds.SelectMany(k => FieldType.PropertiesOf(k.Type)) : []];
                    var property = fields.FirstOrDefault(f => f.Name == step) ?? fields.FirstOrDefault(f => string.Equals(f.Name, step, StringComparison.OrdinalIgnoreCase));
                    if (property is null && step == at.KindField)
                        throw new ModEditException($"{Where(path)}{step} says what kind it is, which goes with the rest of it: give {Name(path)} whole, as JSON.");
                    if (property is null)
                    {
                        throw new ModEditException(at.Kinds.Count > 0 && node is null && record is not null ? $"There's nothing at {Name(path)} yet, so it has no {step}: give it whole, as JSON with its \"{at.KindField}\"."
                            : $"{Name(path)} has no field {step}.{Likely(step, [.. fields.Select(f => f.Name)])}");
                    }
                    (path, at, node) = (path.Field(property.Name), FieldType.Of(property), (node as JsonObject)?[property.Name]);
                    break;
                case FieldKind.List when record is null:
                    // Any element's, with its place or without.
                    if (rest[0] == '[')
                        (_, rest) = Cut(rest);
                    (path, at) = (path.Item(0), at.Element!);
                    break;
                case FieldKind.List:
                    (step, rest) = Cut(rest);
                    var elements = node as JsonArray ?? [];
                    var keys = elements.Select((e, i) => at.Keyed?.KeyOf(e) ?? i.ToString(CultureInfo.InvariantCulture)).ToList();
                    // The mod's name may be left off what it named, as where there's only one that ends so.
                    var key = keys.Contains(step) ? step : keys.Where(k => k.EndsWith(":" + step, StringComparison.Ordinal)).ToList() is [var only] ? only
                        : throw new ModEditException($"{Name(path)} has no {step}{(keys.Count == 0 ? ": there's nothing in it." : $": it has {Some(keys)}.")}");
                    path = at.Keyed is { } keyed ? path.Element(key, keyed) : path.Item(int.Parse(key, CultureInfo.InvariantCulture));
                    (at, node) = (at.Element!, elements[keys.IndexOf(key)]);
                    break;
                case FieldKind.Map:
                    step = (node as JsonObject)?.Select(e => e.Key).Where(k => Starts(rest, k)).MaxBy(k => k.Length)
                        ?? (at.Element!.IsNest ? Key().Match(rest).Value : rest);
                    rest = rest[step.Length..];
                    if (at.Key!.Kind == FieldKind.Link)
                        _ = FieldText.Read(step, at.Key);
                    (path, at, node) = (path.Entry(step), at.Element!, (node as JsonObject)?[step]);
                    break;
                default:
                    throw new ModEditException($"{Name(path)} is one value, with nothing in it called {rest}.");
            }
        }
        return (path, at);
    }

    /// <summary>The value that text is: JSON where the field holds others, with its comments left out, and otherwise as a form takes it (<see cref="FieldText.Read"/>), a list's values with commas between.</summary>
    public static JsonNode? Value(string text, FieldType type)
    {
        var typed = text.Trim();
        if (type.Kind is FieldKind.List && typed.Length > 0 && typed[0] != '[' && !type.Element!.IsNest)
            return new JsonArray([.. typed.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(t => FieldText.Read(t, type.Element!))]);
        if (!type.IsNest && !(typed.StartsWith('[') && type.Kind is FieldKind.Numbers or FieldKind.Names or FieldKind.Colour))
            return FieldText.Read(text, type);
        if (typed.Length == 0)
            return null;
        JsonNode? json;
        try
        {
            json = JsonNode.Parse(typed, documentOptions: PluginJson.ModDocumentOptions);
        }
        catch (JsonException e)
        {
            throw new ModEditException($"This is {(type.Kind == FieldKind.List ? "a list" : "an object")}, so it goes as JSON, and {typed[..Math.Min(40, typed.Length)]} can't be read: {e.Message}", e);
        }
        return json is JsonArray == type.Kind is FieldKind.List or FieldKind.Numbers or FieldKind.Names or FieldKind.Colour ? json
            : throw new ModEditException(type.Kind == FieldKind.List ? "This is a list, in [ and ]." : "This is an object, in { and }.");
    }

    /// <summary>What was probably meant by a name there isn't, or what there is, in a sentence of its own; nothing where there's too much to say.</summary>
    public static string Likely(string typed, IReadOnlyList<string> names)
    {
        var near = Near(typed, names).Take(3).ToList();
        return near.Count > 0 ? $" Did you mean {string.Join(" or ", near)}?" : names.Count is > 0 and <= 40 ? $" There's {string.Join(", ", names)}." : "";
    }

    /// <summary>The name that was probably meant by one there isn't, or null where none is like it.</summary>
    public static string? Nearest(string typed, IReadOnlyList<string> names) => Near(typed, names).FirstOrDefault();

    // A slip, a part of the name, such as "cost" for "manaCost", or one that ends otherwise, "Enemy" for "Enemies".
    private static IEnumerable<string> Near(string typed, IReadOnlyList<string> names) => typed.Length == 0 ? []
        : names.Select(n => (Name: n, Off: Distance(typed.ToLowerInvariant(), n.ToLowerInvariant()))).Where(n => n.Off <= Math.Max(1, Math.Min(typed.Length, n.Name.Length) / 3)
            || typed.Length > 2 && n.Name.Contains(typed, StringComparison.OrdinalIgnoreCase) || typed.Length > 4 && n.Off <= 3 && n.Name.StartsWith(typed[..^1], StringComparison.OrdinalIgnoreCase)).OrderBy(n => n.Off).Select(n => n.Name).Distinct();

    private static string Some(List<string> keys) => keys.Count <= 12 ? string.Join(", ", keys) : $"{keys.Count}, from {keys[0]} to {keys[^1]}";

    private static string Name(FieldPath path) => path.IsRoot ? "The record" : path.Text;

    private static string Where(FieldPath path) => path.IsRoot ? "" : path.Text + ".";

    private static bool Starts(string rest, string step) => rest.StartsWith(step, StringComparison.Ordinal) && (rest.Length == step.Length || rest[step.Length] is '.' or '[');

    /// <summary>The first step, without its brackets, and what's left.</summary>
    private static (string Step, string Left) Cut(string rest)
    {
        if (rest.StartsWith('['))
        {
            var close = rest.IndexOf(']', StringComparison.Ordinal);
            return close < 0 ? throw new ModEditException($"{rest} has no ].") : (rest[1..close], rest[(close + 1)..]);
        }
        var end = rest.IndexOfAny(['.', '[']);
        return end < 0 ? (rest, "") : (rest[..end], rest[end..]);
    }

    [GeneratedRegex(@"^[^.\[]+")]
    private static partial Regex Key();

    /// <summary>How many letters one is from the other: put in, left out, changed, or two the wrong way round.</summary>
    private static int Distance(string a, string b)
    {
        var far = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++)
        {
            for (var j = 0; j <= b.Length; j++)
            {
                far[i, j] = i == 0 ? j : j == 0 ? i : Math.Min(Math.Min(far[i - 1, j], far[i, j - 1]) + 1, far[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                    far[i, j] = Math.Min(far[i, j], far[i - 2, j - 2] + 1);
            }
        }
        return far[a.Length, b.Length];
    }
}
