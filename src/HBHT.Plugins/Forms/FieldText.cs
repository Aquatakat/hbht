using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>
/// Values as a person types them: numbers, vectors, colours and lists of numbers as text, and back. What can't be one is refused in words that say what can
/// (<see cref="ModEditException"/>).
/// </summary>
public static partial class FieldText
{
    /// <summary>A value as it's typed, or an empty text for none.</summary>
    public static string Of(JsonNode? value, FieldType type) => value switch
    {
        null => "",
        JsonValue v when v.TryGetValue(out string? text) => text,
        JsonObject o when type.Kind == FieldKind.Bound && o[MenuValueConverter.Bind] is { } bind && o[MenuValueConverter.Toward] is null =>
            $"{{{bind}}}" + (o[MenuValueConverter.Stops] is JsonArray stops ? " " + string.Join("; ", stops.Select(s => s is JsonArray and [var at, var there] ? $"{(at is JsonValue name && name.TryGetValue(out string? called) ? called : at?.ToJsonString())}: {Of(there, type.Element!)}" : s?.ToJsonString())) : "")
                + (o[MenuValueConverter.From] is { } from ? $" {MenuValueConverter.From} {Amount(from)}" : "") + (o[MenuValueConverter.Each] is { } each ? $" {MenuValueConverter.Each} {Amount(each)}" : "")
                + (o[MenuValueConverter.Otherwise] is { } otherwise ? $" or {Of(otherwise, type.Element!)}" : ""),
        JsonArray a when type.Kind is FieldKind.Vector or FieldKind.Colour or FieldKind.Numbers => string.Join(", ", a.Select(n => n?.ToJsonString() ?? "none")),
        // A colour that's given where one could have come from the menu.
        JsonArray when type.Kind == FieldKind.Bound => Of(value, type.Element!),
        JsonArray a when type.Kind == FieldKind.Names => string.Join(", ", a.Select(n => Of(n, type.Element!))),
        _ => value.ToJsonString(PluginJson.Options),
    };

    private const double TicksASecond = 60;

    /// <summary>A value as a form shows it to be typed over: as <see cref="Of"/> has it, but for how long an op takes, which is in seconds.</summary>
    public static string Shown(JsonNode? value, FieldType type) => type.IsTime && value is JsonValue v && v.GetValueKind() == JsonValueKind.Number ? Seconds(v) : Of(value, type);

    /// <summary>Ticks as seconds. Two decimals tell every tick from the next.</summary>
    internal static string Seconds(JsonNode ticks) => (double.Parse(ticks.ToJsonString(), CultureInfo.InvariantCulture) / TicksASecond).ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>The value of what's typed over what <see cref="Shown"/> has: seconds are to the nearest tick.</summary>
    public static JsonNode? ReadShown(string text, FieldType type) => type.IsTime && text.Trim().Length > 0
        ? Whole(Math.Round(double.Parse(Number(text.Trim()).ToJsonString(), CultureInfo.InvariantCulture) * TicksASecond).ToString("0", CultureInfo.InvariantCulture), type) : Read(text, type);

    private static string Amount(JsonNode amount) => amount is JsonValue v && v.TryGetValue(out string? share) ? share : amount.ToJsonString();

    /// <summary>The value that text is, or null for none, which an empty one is for all but text. One that can't be a value of the type throws.</summary>
    public static JsonNode? Read(string text, FieldType type)
    {
        if (type.Kind == FieldKind.Text)
            return JsonValue.Create(text);
        text = text.Trim();
        if (text.Length == 0)
            return null;
        switch (type.Kind)
        {
            case FieldKind.Whole:
                return Whole(text, type);
            case FieldKind.Number:
                return Number(text);
            case FieldKind.Numbers:
                if (type.Element!.Kind == FieldKind.Number)
                    RefuseDecimalCommas(text);
                return new JsonArray([.. Parts(text).Select(p => Read(p, type.Element!))]);
            case FieldKind.Names:
                var names = Parts(text).Select(p => MenuGate.NumberOf(p) is { } number ? JsonValue.Create(number) : JsonValue.Create(p)).ToList();
                return names is [var alone] ? alone : new JsonArray([.. names]);
            case FieldKind.Vector:
                RefuseDecimalCommas(text, type.Count);
                var parts = Parts(text);
                if (parts.Length != type.Count)
                    throw new ModEditException(type.Count == 2 ? "Two numbers go here, such as 1.5, -2." : "Three numbers go here, such as 1.5, 0, -2.");
                return new JsonArray([.. parts.Select(Number)]);
            case FieldKind.Colour:
                return Colour(text);
            case FieldKind.Key:
                if (PositionalLists.IsName(text, out _))
                    return JsonValue.Create(text);
                return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var key) ? JsonValue.Create(key)
                    : throw new ModEditException("This is the number or the name of one of the record's own, such as 12 or mymod:offer_work.");
            case FieldKind.Link or FieldKind.Id:
                return RecordId.TryParse(text, out var id, out var error) ? Link(id, type) : throw new ModEditException($"That isn't a record's ID: {error}");
            case FieldKind.Choice:
                return JsonValue.Create(type.Members.FirstOrDefault(m => string.Equals(m, text, StringComparison.OrdinalIgnoreCase))
                    ?? throw new ModEditException($"It's one of {string.Join(", ", type.Members)}."));
            case FieldKind.Flags:
                return Flags(text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries), type);
            case FieldKind.Size:
                return MenuSize.Parse(text.ToLowerInvariant().Replace(" ", "", StringComparison.Ordinal)) is { } size ? JsonSerializer.SerializeToNode(size, PluginJson.Options)
                    : throw new ModEditException(MenuSize.Shape);
            case FieldKind.Told:
                return bool.TryParse(text, out var flag) ? JsonValue.Create(flag)
                    : float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && float.IsFinite(number) ? Number(text)
                    // In quotes it's words whatever they are.
                    : JsonValue.Create(text is ['"', .., '"'] and { Length: > 1 } ? text[1..^1] : text);
            case FieldKind.Bound:
                return Bound(text, type.Element!);
            case FieldKind.Switch:
                return bool.TryParse(text, out var on) ? JsonValue.Create(on) : throw new ModEditException("It's either true or false.");
            default:
                throw new ModEditException("It can't be typed as text.");
        }
    }

    /// <summary>
    /// What's given, or in braces the name of what it comes from: with what it is while there's none after "or", <c>{speaker.portrait} or aidyn:image/0x0125</c>, or with what it is at some of
    /// its numbers, <c>{time.hour} 5: 0; 7: 1</c>, or for some of its names, <c>{row.kind} Spell: 1; Skill: 0</c>, or with what it is at 0 and how much more for each one,
    /// <c>{ally.number} from -10 each 28</c>. Or the JSON of any of them.
    /// </summary>
    private static JsonNode? Bound(string text, FieldType given)
    {
        if (!text.StartsWith('{'))
            return Read(text, given);
        if (EachText().Match(text) is { Success: true } counted && MenuValueConverter.HasEach(given.Type))
        {
            var many = new JsonObject { [MenuValueConverter.Bind] = counted.Groups[1].Value };
            foreach (var (field, amount) in new[] { (MenuValueConverter.From, counted.Groups[2]), (MenuValueConverter.Each, counted.Groups[3]) })
            {
                if (amount.Value.EndsWith('%') && given.Type != typeof(MenuSize))
                    throw new ModEditException("Only a width or a height is a share: this is a number, such as 28 or -0.5.");
                if (amount.Success)
                    many[field] = amount.Value.EndsWith('%') ? JsonValue.Create(amount.Value) : Number(amount.Value);
            }
            return many;
        }
        if (BoundText().Match(text) is { Success: true } typed && !(typed.Groups[2].Success && MenuValueConverter.HasBetween(given.Type)))
        {
            var bound = new JsonObject { [MenuValueConverter.Bind] = typed.Groups[1].Value };
            if (typed.Groups[2].Success)
                bound[MenuValueConverter.Otherwise] = Read(typed.Groups[2].Value, given);
            if (typed.Groups[3].Success)
                bound[MenuValueConverter.Stops] = Stops(typed.Groups[3].Value, given);
            return bound;
        }
        try
        {
            if (JsonNode.Parse(text, documentOptions: PluginJson.ModDocumentOptions) is JsonObject json)
                return json;
        }
        catch (JsonException)
        {
        }
        throw new ModEditException(MenuValueConverter.HasBetween(given.Type) ? "In braces goes the name of what it goes by, such as {raised}, and after it what it is at which number, such as {raised} 0: 56; 1: 0."
                + (MenuValueConverter.HasEach(given.Type) ? " Or how much more it is for each one, from what it is at 0: {ally.number} from -10 each 28." : "")
            : given.Targets?.Contains(RecordTypes.MenuLook) == true ? "In braces goes the name of what it goes by, and after it which look for which of its names, such as {where} Trek: my_mod:menulook/dark; Title: my_mod:menulook/pale. For a flag they're 0 and 1."
            : "In braces goes the name of what it comes from, such as {speaker.portrait}, and after \"or\" what it is while there's none.");
    }

    private static JsonArray Stops(string text, FieldType given)
    {
        var stops = new JsonArray();
        foreach (var stop in text.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (stop.IndexOf(':', StringComparison.Ordinal) is not (> 0 and var colon) || !MenuValueConverter.HasStops(given.Type))
                throw new ModEditException(MenuValueConverter.HasStops(given.Type) ? $"What it is at a number is written with a colon between, and a semicolon before the next, such as 0: 56; 1: 0. This isn't: {stop}"
                    : "This is either true or false by itself, so it has no stops.");
            var at = stop[..colon].Trim();
            stops.Add(new JsonArray(StopName().IsMatch(at) ? JsonValue.Create(at) : Number(at), Read(stop[(colon + 1)..], given)));
        }
        return stops;
    }

    /// <summary>One of the names that a value can be, which a stop is for.</summary>
    [GeneratedRegex(@"^[A-Za-z]\w*$")]
    private static partial Regex StopName();

    [GeneratedRegex(@"^\{\s*([A-Za-z][\w.]*)\s*\}(?:\s+or\s+(\S.*)|\s*:?\s+((?:-?[\d.]|[A-Za-z]\w*\s*:).*))?$", RegexOptions.Singleline)]
    private static partial Regex BoundText();

    [GeneratedRegex(@"^\{\s*([A-Za-z][\w.]*)\s*\}\s+(?:from\s+(-?[\d.]+%?)\s*,?\s+)?each\s+(-?[\d.]+%?)$")]
    private static partial Regex EachText();

    /// <summary>A link to a record, refused where the field names records of other types.</summary>
    public static JsonNode Link(RecordId id, FieldType type) => type.Targets is not { } targets || targets.Contains(id.Type) ? JsonValue.Create(id.ToString())
        : throw new ModEditException($"{id} is {FieldWords.A(FieldWords.TypeName(id.Type))}, and this is for {FieldWords.Either(targets)}.");

    /// <summary>An enum's members together, in their order, or null for none of them.</summary>
    public static JsonNode? Flags(IEnumerable<string> members, FieldType type)
    {
        var picked = members.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (picked.FirstOrDefault(p => !type.Members.Contains(p, StringComparer.OrdinalIgnoreCase)) is { } unknown)
            throw new ModEditException($"{unknown} isn't one of {string.Join(", ", type.Members)}.");
        return picked.Count == 0 ? null : JsonValue.Create(string.Join(", ", type.Members.Where(picked.Contains)));
    }

    /// <summary>The members a flags field has on.</summary>
    public static IReadOnlySet<string> Flags(JsonNode? value) =>
        (value is JsonValue v && v.TryGetValue(out string? text) ? text : "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Refuses numbers with commas for their decimal points, as much of the world writes them, which would read as twice as many. A comma with a digit on both sides is only taken for one between
    /// numbers where there's a point as well (1.5,2), or where there's nothing else between them, spaces among it, and more than one: 1,5,2 or 17,-20,77. In brackets it's JSON, whose commas are never points.
    /// </summary>
    /// <param name="count">How many numbers there have to be, or 0 for any. Where it's two, a lone comma is between them: 100,200.</param>
    private static void RefuseDecimalCommas(string text, int count = 0)
    {
        if (BetweenDigits().IsMatch(text) && !text.StartsWith('[') && !text.Contains('.', StringComparison.Ordinal)
            && (text.Count(c => c == ',') == 1 && count != 2 || text.Any(c => c == ';' || char.IsWhiteSpace(c))))
            throw new ModEditException("A decimal has a point, not a comma, so it can't be told what this is: type 1.5 for one and a half, or 1, 5 for one and five.");
    }

    [GeneratedRegex(@"(?<=\d),(?=\d)")]
    private static partial Regex BetweenDigits();

    private static string[] Parts(string text) => text.Trim('[', ']', '(', ')').Split([',', ' ', ';', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries);

    private static JsonNode Whole(string text, FieldType type)
    {
        if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) || number != decimal.Truncate(number))
            throw new ModEditException("A whole number goes here, such as 12.");
        if (type.Range is var (least, most) && ((double)number < least || (double)number > most))
            throw new ModEditException(least == 0 && number < 0 ? "It can't be below 0." : $"It's from {least:0} to {most:0}.");
        return JsonValue.Create((long)number);
    }

    private static JsonNode Number(string text) =>
        // Kept as it's spelt, as long as JSON spells it so.
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number) && float.IsFinite((float)number)
            ? decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var exact) ? JsonValue.Create(exact) : JsonValue.Create(number)
            : throw new ModEditException("A number goes here, such as 1.5.");

    private static JsonNode Colour(string text)
    {
        if (text.StartsWith('#') && text.Length is 7 or 9 && uint.TryParse(text[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex))
        {
            if (text.Length == 7)
                hex = hex << 8 | 0xFF;
            return new JsonArray((int)(hex >> 24), (int)(hex >> 16 & 0xFF), (int)(hex >> 8 & 0xFF), (int)(hex & 0xFF));
        }
        var parts = Parts(text).Select(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n <= 255 ? n : -1).ToList();
        if (parts.Count == 3)
            parts.Add(255);
        return parts.Count == 4 && !parts.Contains(-1) ? new JsonArray([.. parts.Select(p => (JsonNode)p)])
            : throw new ModEditException("A colour goes here: red, green, blue and how solid it is, each from 0 to 255, or #RRGGBB.");
    }

    /// <summary>Whether two values are the same, however they're spelt.</summary>
    public static bool Same(JsonNode? a, JsonNode? b) => a is null ? b is null : b is not null && (JsonNode.DeepEquals(a, b) || RecordJson.Canon(a, null) == RecordJson.Canon(b, null));
}
