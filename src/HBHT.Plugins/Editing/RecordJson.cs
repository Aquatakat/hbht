using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Editing;

/// <summary>Records' JSON compared by what it says rather than how it's spelt, for working out what an edit changed.</summary>
internal static class RecordJson
{
    /// <summary>A copy that shares nothing with what it's of and holds only what parsing gives, whatever CLR values a caller put in it.</summary>
    public static T Copy<T>(T node) where T : JsonNode => (T)JsonNode.Parse(node.ToJsonString(PluginJson.Options))!;

    public static JsonNode? Copy(JsonNode? node) => node is null ? null : JsonNode.Parse(node.ToJsonString(PluginJson.Options));

    /// <summary>
    /// Whether two values of a record's field read alike: a field's null, and what a record leaves out by its rule (false, 0, an empty list,
    /// docs/systems/plugins.md#how-records-are-written), is the same as none, and so are two spellings of a number, but for a whole number's as a fraction
    /// (<see cref="IsAmiss"/>). A keyed list's order counts only where <paramref name="ordered"/>, as a patch can't change it.
    /// </summary>
    public static bool SameField(Type? holder, string field, JsonNode? a, JsonNode? b, bool ordered = false) =>
        Field(holder, field, a, ordered) == Field(holder, field, b, ordered);

    /// <summary>Whether two values of a declared type read alike (<see cref="SameField"/>).</summary>
    public static bool Same(JsonNode? a, JsonNode? b, Type? type, bool ordered = false) => Canon(a, type, ordered) == Canon(b, type, ordered);

    /// <summary>
    /// Whether two values say exactly the same, a field's null apart from no field, as it is in a patch. Spacing, the order of fields and a number's spelling don't count, but
    /// 7.0 isn't 7, as without a type there's no telling whether it's read as a whole number.
    /// </summary>
    public static bool Identical(JsonNode? a, JsonNode? b) => Exact(a) == Exact(b);

    /// <summary>The text two values that read alike share.</summary>
    public static string Canon(JsonNode? node, Type? type, bool ordered = false)
    {
        var text = new StringBuilder();
        Write(text, node, type, null, ordered, nulls: false);
        return text.ToString();
    }

    /// <summary>The text two values share that are <see cref="Identical"/>.</summary>
    public static string Exact(JsonNode? node)
    {
        var text = new StringBuilder();
        Write(text, node, null, null, ordered: true, nulls: true);
        return text.ToString();
    }

    private static string? Field(Type? holder, string field, JsonNode? value, bool ordered)
    {
        if (value is null || holder is not null && LeavesOut(holder, field, value))
            return null;
        var property = RecordSchema.Held(holder, field);
        var text = new StringBuilder();
        Write(text, value, property?.Type, property?.Keyed, ordered, nulls: false);
        return text.ToString();
    }

    private static void Write(StringBuilder text, JsonNode? node, Type? type, RecordSchema.KeyedList? keyed, bool ordered, bool nulls)
    {
        type = type is null ? null : Nullable.GetUnderlyingType(type) ?? type;
        switch (node)
        {
            case null:
                text.Append("null");
                break;
            case JsonObject o:
                var map = type is null ? null : RecordSchema.DictionaryTypes(type);
                var concrete = type is null || map is not null ? null : RecordSchema.Concrete(type, o);
                text.Append('{');
                foreach (var (name, value) in o.OrderBy(f => f.Key, StringComparer.Ordinal))
                {
                    if (!nulls && (value is null || concrete is not null && LeavesOut(concrete, name, value)))
                        continue;
                    var property = RecordSchema.Find(concrete, name);
                    text.Append(JsonSerializer.Serialize(name)).Append(':');
                    Write(text, value, map?.Value ?? property?.Type, property?.Keyed, ordered, nulls);
                    text.Append(',');
                }
                text.Append('}');
                break;
            case JsonArray a:
                var element = type is null ? null : type == typeof(Rgba) ? typeof(int) : RecordSchema.ElementType(type);
                IEnumerable<JsonNode?> elements = keyed is null || ordered ? a : a.OrderBy(keyed.KeyOf, StringComparer.Ordinal);
                text.Append('[');
                foreach (var e in elements)
                {
                    Write(text, e, element, null, ordered, nulls);
                    text.Append(',');
                }
                text.Append(']');
                break;
            case JsonValue v when v.GetValueKind() == JsonValueKind.Number:
                var spelt = v.ToJsonString();
                text.Append(Number(spelt));
                if (nulls ? IsFraction(spelt) : IsAmiss(type, spelt))
                    text.Append(".0");
                break;
            default:
                text.Append(node.ToJsonString());
                break;
        }
    }

    /// <summary>Whether a number is spelt as a fraction, 7.0 or 7e0, where the type is a whole one. Its reader refuses that, so it isn't the 7 it looks like, but a mistake to put right.</summary>
    private static bool IsAmiss(Type? type, string spelt) => IsFraction(spelt) && type is not null && (Nullable.GetUnderlyingType(type) ?? type) is { IsEnum: false } of
        && Type.GetTypeCode(of) is >= TypeCode.SByte and <= TypeCode.UInt64;

    private static bool IsFraction(string spelt) => spelt.AsSpan().ContainsAny('.', 'e', 'E');

    // One spelling of a number: 7, 7.0 and 70e-1 are 7.
    private static string Number(string spelt)
    {
        if (decimal.TryParse(spelt, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && (d != 0 || double.Parse(spelt, CultureInfo.InvariantCulture) == 0))
            return d == 0 ? "0" : d.ToString("0.############################", CultureInfo.InvariantCulture);
        return double.Parse(spelt, CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture);
    }

    private static readonly ConcurrentDictionary<Type, HashSet<string>> LeftOut = new();

    /// <summary>Whether a record of the type leaves the field out at this value, so that having it and not are the same.</summary>
    public static bool LeavesOut(Type type, string field, JsonNode? value)
    {
        var none = value switch
        {
            null => true,
            JsonArray a => a.Count == 0,
            JsonObject o => o.Count == 0,
            JsonValue v => v.GetValueKind() == JsonValueKind.False
                || v.GetValueKind() == JsonValueKind.Number && v.ToJsonString() is var spelt && Number(spelt) == "0" && !IsAmiss(RecordSchema.Find(type, field)?.Type, spelt),
            _ => false,
        };
        return none && LeftOut.GetOrAdd(type, static t =>
            [.. PluginJson.Options.GetTypeInfo(t).Properties.Where(p => p.ShouldSerialize is not null).Select(p => p.Name)]).Contains(field);
    }

    /// <summary>How alike two values are, from 0 to 1: the share of fields an object has that are the other's, an element with another key sharing none.</summary>
    public static double Likeness(JsonNode? a, JsonNode? b)
    {
        if (a is JsonObject x && b is JsonObject y)
        {
            foreach (var key in Keys)
            {
                if (x.ContainsKey(key) || y.ContainsKey(key))
                {
                    if (!Identical(x[key], y[key]))
                        return 0;
                    if (x[key] is not null)
                        return 0.5 + Share(x, y) / 2;
                }
            }
            return Share(x, y);
        }
        return a is JsonArray && b is JsonArray ? 0.1 : a is JsonValue && b is JsonValue ? 0.05 : 0;
    }

    // The fields that name an object of a file or a list, where it has one.
    private static readonly string[] Keys = ["id", "patch", "index", "key", "portal"];

    /// <summary>Whether two values are objects with one key, so that they're one element, however it's changed.</summary>
    public static bool HaveOneKey(JsonNode? a, JsonNode? b) =>
        a is JsonObject x && b is JsonObject y && Keys.FirstOrDefault(k => x.ContainsKey(k) || y.ContainsKey(k)) is { } key && x[key] is not null && Identical(x[key], y[key]);

    /// <summary>Whether two values are objects with everything but their key the same, so that one is the other renamed.</summary>
    public static bool AreOneRenamed(JsonNode? a, JsonNode? b) =>
        a is JsonObject x && b is JsonObject y && x.Count == y.Count && x.Count > 2 && Keys.FirstOrDefault(x.ContainsKey) is { } key && y.ContainsKey(key)
        && x.All(f => f.Key == key || y.TryGetPropertyValue(f.Key, out var other) && Identical(f.Value, other));

    private static double Share(JsonObject x, JsonObject y) =>
        x.Count == 0 || y.Count == 0 ? 0 : (double)x.Count(f => y.TryGetPropertyValue(f.Key, out var other) && Identical(f.Value, other)) / Math.Max(x.Count, y.Count);

    /// <summary>Adds a field to an object after the nearest of those it follows in <paramref name="order"/> that the object has, or with none, at the end.</summary>
    public static void Place(JsonObject o, string name, JsonNode? value, JsonObject order)
    {
        for (var i = order.IndexOf(name) - 1; i >= 0; i--)
        {
            if (o.IndexOf(order.GetAt(i).Key) is >= 0 and var at)
            {
                o.Insert(at + 1, name, value);
                return;
            }
        }
        o.Add(name, value);
    }

    /// <summary>
    /// <paramref name="now"/> with its fields in the order <paramref name="was"/> has them, and those it doesn't have where
    /// <paramref name="order"/>, the record, does, in the objects in it too.
    /// </summary>
    public static JsonObject Arrange(JsonObject now, JsonObject was, JsonObject order)
    {
        var arranged = new JsonObject();
        foreach (var (name, _) in was.Where(f => now.ContainsKey(f.Key)))
            arranged[name] = Value(name);
        foreach (var (name, _) in order.Concat(now).Where(f => now.ContainsKey(f.Key)))
        {
            if (!arranged.ContainsKey(name))
                Place(arranged, name, Value(name), order);
        }
        return arranged;

        JsonNode? Value(string name) => now[name] is JsonObject a && was[name] is JsonObject b && order[name] is JsonObject c ? Arrange(a, b, c) : now[name]?.DeepClone();
    }

    /// <summary>
    /// The JSON of a record a caller edited as its class. <paramref name="raw"/> is the record's JSON as the mod has it, <paramref name="canon"/>
    /// that read and written again, and <paramref name="want"/> the edited record written: what reading and writing alone changes (a float's
    /// last digits, a 0 written out, a field the class lacks) stays as it is in <paramref name="raw"/>.
    /// </summary>
    public static JsonNode? Carry(JsonNode? raw, JsonNode? canon, JsonNode? want, Type? type, RecordSchema.KeyedList? keyed = null)
    {
        type = type is null ? null : Nullable.GetUnderlyingType(type) ?? type;
        if (Exact(canon) == Exact(want))
            return Copy(raw);
        if (raw is JsonObject r && canon is JsonObject c && want is JsonObject w)
        {
            if (type is not null && RecordSchema.DiscriminatorField(type) is { } kind && !Identical(c[kind], w[kind]))
                return Copy(want);
            var map = type is null ? null : RecordSchema.DictionaryTypes(type);
            var concrete = type is null || map is not null ? null : RecordSchema.Concrete(type, c);
            var carried = new JsonObject();
            foreach (var (name, value) in r)
            {
                var property = RecordSchema.Find(concrete, name);
                if (!c.ContainsKey(name))
                    carried[name] = w.TryGetPropertyValue(name, out var set) ? Copy(set) : Copy(value);
                else if (w.TryGetPropertyValue(name, out var now))
                    carried[name] = Carry(value, c[name], now, map?.Value ?? property?.Type, property?.Keyed);
            }
            foreach (var (name, value) in w)
            {
                if (!carried.ContainsKey(name))
                    Place(carried, name, Copy(value), w);
            }
            return carried;
        }
        if (raw is JsonArray ra && canon is JsonArray ca && want is JsonArray wa && ra.Count == ca.Count)
        {
            var element = type is null ? null : RecordSchema.ElementType(type);
            var carried = new JsonArray();
            if (keyed is not null)
            {
                foreach (var e in wa)
                {
                    var (was, read) = (ra.FirstOrDefault(x => keyed.KeyOf(x) == keyed.KeyOf(e)), ca.FirstOrDefault(x => keyed.KeyOf(x) == keyed.KeyOf(e)));
                    carried.Add(was is null || read is null ? Copy(e) : Carry(was, read, e, element));
                }
                return carried;
            }
            var canons = ca.Select(Exact).ToList();
            var next = 0;
            for (var j = 0; j < wa.Count; j++)
            {
                var at = canons.IndexOf(Exact(wa[j]), next);
                if (at >= 0)
                    next = at + 1;
                carried.Add(at >= 0 ? Copy(ra[at]) : wa.Count == ca.Count ? Carry(ra[j], ca[j], wa[j], element) : Copy(wa[j]));
            }
            return carried;
        }
        return Copy(want);
    }
}
