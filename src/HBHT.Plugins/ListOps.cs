using System.Globalization;
using System.Text.Json.Nodes;

namespace HBHT.Plugins;

/// <summary>
/// A patch's edits to a plain list (<see cref="RecordSchema.IsPlainList"/>) that leave the rest of it alone, so that plugins that don't
/// know each other can each add to one list (ADR 0005, docs/systems/plugins.md#list-operations). Where a patch's value for a plain list
/// is an array it replaces the list, as JSON Merge Patch does; where it's an object, its fields are operations:
/// <list type="bullet">
/// <item><c>$append</c> and <c>$prepend</c>: elements to add at the end or the start;</item>
/// <item><c>$before</c> and <c>$after</c>: by an anchor, the elements to add before or after it, <c>{ "2": [ … ] }</c>;</item>
/// <item><c>$remove</c>: the anchors to take out, <c>[ 1, 3 ]</c>.</item>
/// </list>
/// An anchor is a position in the list as it was last written whole: by the record's definer, or by a plugin that replaced it. So two
/// plugins' operations never depend on each other's: an anchor another plugin removed still holds its place, and elements added at one
/// place, or at the ends, go in load order. Elements another plugin added have no anchor.
/// </summary>
public static class ListOps
{
    public const string Append = "$append";
    public const string Prepend = "$prepend";
    public const string Before = "$before";
    public const string After = "$after";
    public const string Remove = "$remove";

    /// <summary>Every operation, in the order a patch's are applied.</summary>
    public static IReadOnlyList<string> All { get; } = [Prepend, Before, After, Remove, Append];

    /// <summary>
    /// The suffix of the setter path the operations on a list are noted under (<see cref="FieldConflict.Path"/>): <c>nodes[5].links[+]</c>.
    /// Plugins' operations on one list never conflict with each other; a plugin that replaces the list conflicts with them.
    /// </summary>
    public const string SetterSuffix = "[+]";

    /// <summary>
    /// Applies a patch's <paramref name="operations"/> to the list at <paramref name="path"/> in <paramref name="target"/>, field
    /// <paramref name="field"/>, keeping its anchors in <paramref name="layouts"/> (a fresh one per record when null).
    /// </summary>
    public static void Apply(JsonObject target, string field, JsonObject operations, string path, Layouts? layouts)
    {
        layouts ??= new Layouts();
        var layout = layouts.For(path, target[field] as JsonArray);
        foreach (var (name, value) in operations)
        {
            switch (name)
            {
                case Append:
                    layout.Appended.AddRange(Elements(value, path, name));
                    break;
                case Prepend:
                    layout.Prepended.AddRange(Elements(value, path, name));
                    break;
                case Before or After:
                    if (value is not JsonObject anchors)
                        throw new InvalidDataException($"{path}.{name} is an object of anchors, each a position in the list, to the elements to add: {{ \"2\": [ … ] }}.");
                    foreach (var (anchor, elements) in anchors)
                        (name == Before ? layout.Before : layout.After)[Anchor(anchor, layout, path, name)].AddRange(Elements(elements, path, $"{name}.{anchor}"));
                    break;
                case Remove:
                    if (value is not JsonArray removed)
                        throw new InvalidDataException($"{path}.{Remove} is a list of anchors, each a position in the list.");
                    foreach (var anchor in removed)
                    {
                        if (anchor is not JsonValue v || !v.TryGetValue(out int at))
                            throw new InvalidDataException($"{path}.{Remove} holds {anchor?.ToJsonString() ?? "null"}, which isn't a position in the list.");
                        layout.Removed[Anchor(at.ToString(CultureInfo.InvariantCulture), layout, path, name)] = true;
                    }
                    break;
                default:
                    throw new InvalidDataException($"{path} has the operation \"{name}\", which isn't one: a list takes {string.Join(", ", All)}, or a list to replace it.");
            }
        }
        target[field] = layout.Render();
    }

    private static IEnumerable<JsonNode?> Elements(JsonNode? value, string path, string operation) => value is JsonArray elements
        ? elements.Select(e => e?.DeepClone()).ToList()
        : throw new InvalidDataException($"{path}.{operation} is a list of the elements to add.");

    private static int Anchor(string text, Layout layout, string path, string operation)
    {
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var at) || at >= layout.Written.Count)
        {
            throw new InvalidDataException(
                $"{path}.{operation} names the anchor {text}, but the list as last written whole has {layout.Written.Count} element{(layout.Written.Count == 1 ? "" : "s")}: an anchor is a position in it, from 0.");
        }
        return at;
    }

    /// <summary>A record's lists as last written whole, with the operations on each, by setter path.</summary>
    public sealed class Layouts
    {
        private readonly Dictionary<string, Layout> _byPath = new(StringComparer.Ordinal);

        internal Layout For(string path, JsonArray? current)
        {
            if (!_byPath.TryGetValue(path, out var layout))
                _byPath[path] = layout = new Layout([.. (current ?? []).Select(e => e?.DeepClone())]);
            return layout;
        }

        /// <summary>A copy to apply a patch to, so that one refused partway leaves these as they were. The elements, which nothing changes, are shared.</summary>
        internal Layouts Clone()
        {
            var copy = new Layouts();
            foreach (var (path, layout) in _byPath)
                copy._byPath[path] = layout.Clone();
            return copy;
        }

        /// <summary>Forgets the layouts at and under <paramref name="path"/>, whose list was written whole or whose element went.</summary>
        public void Forget(string path)
        {
            foreach (var key in _byPath.Keys.Where(k => k == path || k.StartsWith(path + ".", StringComparison.Ordinal) || k.StartsWith(path + "[", StringComparison.Ordinal)).ToList())
                _byPath.Remove(key);
        }
    }

    internal sealed class Layout(List<JsonNode?> written)
    {
        public List<JsonNode?> Written { get; } = written;
        public List<JsonNode?> Prepended { get; } = [];
        public List<JsonNode?> Appended { get; } = [];
        public List<JsonNode?>[] Before { get; } = [.. written.Select(_ => new List<JsonNode?>())];
        public List<JsonNode?>[] After { get; } = [.. written.Select(_ => new List<JsonNode?>())];
        public bool[] Removed { get; } = new bool[written.Count];

        public Layout Clone()
        {
            var copy = new Layout(Written);
            copy.Prepended.AddRange(Prepended);
            copy.Appended.AddRange(Appended);
            for (var i = 0; i < Written.Count; i++)
            {
                copy.Before[i].AddRange(Before[i]);
                copy.After[i].AddRange(After[i]);
                copy.Removed[i] = Removed[i];
            }
            return copy;
        }

        public JsonArray Render()
        {
            var list = new JsonArray();
            foreach (var e in Prepended)
                list.Add(e?.DeepClone());
            for (var i = 0; i < Written.Count; i++)
            {
                foreach (var e in Before[i])
                    list.Add(e?.DeepClone());
                if (!Removed[i])
                    list.Add(Written[i]?.DeepClone());
                foreach (var e in After[i])
                    list.Add(e?.DeepClone());
            }
            foreach (var e in Appended)
                list.Add(e?.DeepClone());
            return list;
        }
    }
}
