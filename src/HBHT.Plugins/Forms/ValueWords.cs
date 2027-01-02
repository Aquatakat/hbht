using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>
/// Values in words, short enough for a line: what an op, an effect or a map object does, with the names of what its links name. It's what a form's folded rows, the list of
/// what a mod changes and the steps to undo say.
/// </summary>
/// <param name="catalog">Where links' names come from.</param>
public sealed class ValueWords(PluginCatalog catalog)
{
    // As much as a line shows, and as deep as it's worth going.
    private const int Longest = 200, Deepest = 4;

    private static readonly JsonSerializerOptions OneLine = new(PluginJson.Options) { WriteIndented = false };

    /// <summary>A link's name: its record's, or its ID where it has none.</summary>
    public string Link(string? text) => text is null ? "none" : RecordId.TryParse(text, out var id) ? RecordNames.Of(catalog, id) : text;

    /// <summary>A value as a person would say it.</summary>
    public string Of(JsonNode? value, FieldType type) => PluginCatalog.Truncate(Say(value, type, 0), Longest);

    /// <summary>A value by the setter path it has in a record of a type, as a list of changes has it. JSON the type has no field for is as it's written.</summary>
    public string Of(JsonNode? value, string recordType, string path) => FieldType.At(recordType, path) is { } type ? Of(value, type)
        : value is null ? "none" : PluginCatalog.Truncate(value.ToJsonString(OneLine), Longest);

    /// <summary>A setter path in labels, "Weapon › Hit", with the records that a map's keys name by their names.</summary>
    public string Path(string recordType, string path)
    {
        var (labels, at, from) = (new List<string>(), "", 0);
        while (from < path.Length)
        {
            var isElement = path[from] == '[';
            if (path[from] == '.')
                from++;
            var holder = FieldType.At(recordType, at);
            var end = isElement ? path.IndexOf(']', from) + 1 : holder?.Kind == FieldKind.Map && !holder.Element!.IsNest ? path.Length
                : path.IndexOfAny(['.', '['], from) is >= 0 and var next ? next : path.Length;
            if (end <= 0)
                return path;
            var step = path[from..end];
            labels.Add(isElement ? int.TryParse(step[1..^1], out var place) && holder?.Keyed is null ? $"{place + 1}." : Link(step[1..^1])
                : holder?.Kind == FieldKind.Map ? Key(step, holder.Key!) : FieldWords.Label(holder?.Type, step));
            (at, from) = (path[..end], end);
        }
        return string.Join(" › ", labels);
    }

    /// <summary>A map's key in words: the record it names, or the key itself.</summary>
    public string Key(string key, FieldType type) => type.Kind == FieldKind.Link ? Link(key) : key;

    private string Say(JsonNode? value, FieldType type, int depth)
    {
        if (value is null)
            return "none";
        switch (type.Kind)
        {
            case FieldKind.Link:
                return Link(FieldText.Of(value, type));
            case FieldKind.Bound when type.LinkOf(value) is { } link:
                return Link(link);
            case FieldKind.Switch:
                return IsOn(value) ? "yes" : "no";
            case FieldKind.Choice:
                return FieldWords.Member(FieldText.Of(value, type)).ToLowerInvariant();
            case FieldKind.Flags:
                return string.Join(", ", FieldText.Flags(value).Select(m => FieldWords.Member(m).ToLowerInvariant()));
            case FieldKind.Text:
                var text = FieldText.Of(value, type).Replace('\n', ' ').Trim();
                return type.Words is { } words ? Vocabulary.Of(words).FirstOrDefault(w => w.Value == text)?.Label ?? text : text;
            case FieldKind.Map when value is JsonObject map:
                return map.Count == 0 ? "none" : Join(map.Select(e => $"{Key(e.Key, type.Key!)} {Say(e.Value, type.Element!, depth + 1)}"), map.Count, 6);
            case FieldKind.List when value is JsonArray list:
                return list.Count == 0 ? "none" : depth >= Deepest ? $"{list.Count} in a list" : Join(list.Select(e => Say(e, type.Element!, depth + 1)), list.Count, depth == 0 ? 5 : 3);
            case FieldKind.Object when value is JsonObject o:
                return depth >= Deepest ? "…" : Object(o, type, depth);
            case FieldKind.Whole when type.IsTime:
                return FieldText.Shown(value, type) is "1" ? "1 second" : $"{FieldText.Shown(value, type)} seconds";
            default:
                return FieldText.Of(value, type);
        }
    }

    // Only as many are worked out as are said, as a list may have hundreds.
    private static string Join(IEnumerable<string> parts, int count, int most) =>
        count <= most ? string.Join(", ", parts) : string.Create(CultureInfo.InvariantCulture, $"{string.Join(", ", parts.Take(most - 1))} and {count - most + 1:N0} more");

    private static bool IsOn(JsonNode? value) => value is JsonValue v && v.TryGetValue(out bool on) && on;

    private string Object(JsonObject o, FieldType type, int depth)
    {
        var concrete = type.ConcreteOf(o);
        // An errand is all one person's, whoever comes, so its steps needn't say whose they are.
        string? Field(string name) => RecordSchema.Find(concrete, name) is { } property && o[name] is { } value && !(type.Place == OpUse.Errand && value.ToString() == Who.Subject.ToString())
            ? Say(value, FieldType.Of(property), depth + 1) : null;
        string Number(string name) => o[name] is JsonValue v ? v.ToJsonString() : "0";
        if (type.KindField is { } kindField)
        {
            var kind = FieldText.Of(o[kindField], type);
            var name = kind.Length == 0 ? "Nothing yet" : FieldWords.KindName(type.Type, kind);
            if (concrete == type.Type)
                return name;
            if (type.Type == typeof(MapObject))
                return MapObjectWords(concrete, name, Field);
            return type.Type == typeof(ScriptOp) || type.Type == typeof(Effect) ? (OpWords.Sentence(type.Type, kind, Field) ?? Rest(name)) + Aside(concrete, Field) : Rest(name);

            string Rest(string start) => this.Rest(o, concrete, depth, kindField) is { Length: > 0 } rest ? $"{start}: {rest}" : start;
        }
        if (type.Type == typeof(Magnitude))
        {
            var (flat, per) = (Number("flat"), Number("perLevel"));
            return per == "0" ? flat : flat == "0" ? $"{per} a rank" : per[0] == '-' ? $"{flat} - {per[1..]} a rank" : $"{flat} + {per} a rank";
        }
        if (type.Type == typeof(Dice))
            return $"{Number("count")}d{(o.ContainsKey("sides") ? Number("sides") : "6")}{(Number("flat") is not "0" and var flat ? flat[0] == '-' ? $" - {flat[1..]}" : $" + {flat}" : "")}";
        if (type.Type == typeof(ScriptRange))
            return o["max"] is null ? $"{Number("min")} or more" : Number("min") == Number("max") ? Number("min") : $"{Number("min")} to {Number("max")}";
        if (type.Type == typeof(FlagGate))
            return $"while {Field("flag") ?? "no flag"} {(IsOn(o["inverted"]) ? "isn't" : "is")} set";
        if (type.Type == typeof(FlagWrite))
            return $"{(IsOn(o["clear"]) ? "clears" : "sets")} {Field("flag") ?? "no flag"}";
        if (type.Type == typeof(ScriptNode))
            return Node(Field);
        if (type.Type == typeof(MenuElement) && Field("parent") is { } parent)
            return this.Rest(o, concrete, depth, "parent") is { Length: > 0 } more ? $"in {parent}, {more}" : $"in {parent}";
        return this.Rest(o, concrete, depth, null) is { Length: > 0 } rest ? rest : "nothing set";
    }

    /// <summary>What a condition's range and an effect's side add to what it says.</summary>
    private static string Aside(Type type, Func<string, string?> field)
    {
        if (typeof(ScriptOp.Check).IsAssignableFrom(type) && field("between") is { } between)
            return $", from {between}";
        return typeof(Effect).IsAssignableFrom(type) && field("for") is { } to && to != "any" ? $", for {to} alone" : "";
    }

    /// <summary>A node: what's said and by whom, or what it decides by, with what it does.</summary>
    private static string Node(Func<string, string?> field)
    {
        var text = new StringBuilder(FieldWords.Member(field("kind") ?? ""));
        if (field("speaker") is { } speaker)
            text.Append(", ").Append(speaker);
        if (field("text") is { Length: > 0 } said)
            text.Append(": “").Append(PluginCatalog.Truncate(said, 100)).Append('”');
        else if (field("setup") is { } setup)
            text.Append(": ").Append(setup);
        if (field("condition") is { } condition)
            text.Append(": ").Append(condition);
        if (field("effect") is { } effect)
            text.Append(" → ").Append(effect);
        return text.ToString();
    }

    /// <summary>A map object: its kind, and the one or two things that tell it from others of it.</summary>
    private static string MapObjectWords(Type type, string name, Func<string, string?> field)
    {
        string[] tells = type == typeof(SceneObject) ? ["models"] : type == typeof(ContainerObject) ? ["kind", "item", "loot"] : type == typeof(SoundObject) ? ["sound"]
            : typeof(PartyObject).IsAssignableFrom(type) ? ["entity"] : type == typeof(ReferencePointObject) ? ["key"] : type == typeof(TripwireObject) ? ["does"]
            : type == typeof(TeleporterObject) ? ["label", "destination"] : type == typeof(ScriptObject) ? ["label", "plays"]
            : type == typeof(WanderNodeObject) ? ["errand"] : [];
        var said = string.Join(", ", tells.Select(field).Where(t => !string.IsNullOrEmpty(t)).Distinct());
        return said.Length == 0 ? name : $"{name}: {said}";
    }

    /// <summary>An object's fields in a row. What comes first says what the rest are about, so where that's a link, some text or a choice it goes without its label.</summary>
    private string Rest(JsonObject o, Type type, int depth, string? not)
    {
        var fields = new List<string>();
        foreach (var property in FieldType.PropertiesOf(type))
        {
            if (property.Name == not || o[property.Name] is not { } value || value is JsonArray { Count: 0 } or JsonObject { Count: 0 })
                continue;
            var (field, label) = (FieldType.Of(property), FieldWords.Label(type, property.Name).ToLowerInvariant());
            if (field.Kind == FieldKind.Switch)
            {
                if (IsOn(value))
                    fields.Add(label);
                continue;
            }
            var said = Say(value, field, depth + 1);
            fields.Add(fields.Count == 0 && field.Kind is FieldKind.Link or FieldKind.Text or FieldKind.Choice ? said : $"{label} {said}");
        }
        return Join(fields, fields.Count, depth == 0 ? 8 : 4);
    }
}
