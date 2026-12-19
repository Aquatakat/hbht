using System.Globalization;
using System.Text.Json.Nodes;

namespace HBHT.Plugins.Editing;

/// <summary>
/// The list operations (<see cref="ListOps"/>) that make a plain list into another, so that what other mods do to it survives
/// (docs/systems/mod-writer.md#a-plain-list).
/// </summary>
internal static class ListEdits
{
    private enum Kind
    {
        /// <summary>An element a plugin the mod needs added by its own operation. No operation reaches it.</summary>
        Fixed,
        /// <summary>One of the list as last written whole, which has an anchor.</summary>
        Written,
        /// <summary>One the mod's operations add.</summary>
        Added,
    }

    private sealed record Item(Kind Kind, JsonNode? Value, string Canon, string Slot, int Anchor, bool Removed = false);

    /// <summary>
    /// The operations to write where the mod has <paramref name="operations"/> now, or none, for the list at <paramref name="path"/> to be
    /// <paramref name="want"/>: the mod's own kept where they still hold. Null where operations can't say it: an element moved, or one that a
    /// plugin before the mod added by an operation changed or taken out.
    /// </summary>
    public static JsonObject? Write(ListOps.Layouts layouts, string path, JsonArray? before, JsonObject? operations, JsonArray want, Type? elementType)
    {
        var layout = layouts.Clone().For(path, before);
        var wanted = want.Select(e => RecordJson.Canon(e, elementType)).ToList();
        foreach (var from in operations is null ? new JsonObject?[] { null } : [operations, null])
        {
            if (Match(Items(layout, from, elementType), want, wanted, from) is not { } written)
                continue;
            var target = new JsonObject { ["list"] = before?.DeepClone() };
            var copy = layouts.Clone();
            copy.For(path, before);
            ListOps.Apply(target, "list", written, path, copy);
            if (((JsonArray)target["list"]!).Select(e => RecordJson.Canon(e, elementType)).SequenceEqual(wanted))
                return written;
        }
        return null;
    }

    private static string Slot(string operation, int anchor) => anchor < 0 ? operation : $"{operation}.{anchor.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>The list as it's rendered, each element with the operation that puts it there, and what the mod's operations take out where it was.</summary>
    private static List<Item> Items(ListOps.Layout layout, JsonObject? operations, Type? elementType)
    {
        var items = new List<Item>();
        void Add(Kind kind, IEnumerable<JsonNode?> elements, string operation, int anchor) =>
            items.AddRange(elements.Select(e => new Item(kind, e, RecordJson.Canon(e, elementType), Slot(operation, anchor), anchor)));
        IEnumerable<JsonNode?> Mine(string operation, int anchor) =>
            (anchor < 0 ? operations?[operation] : operations?[operation]?[anchor.ToString(CultureInfo.InvariantCulture)]) as JsonArray ?? [];
        var removed = (operations?[ListOps.Remove] as JsonArray ?? []).Select(a => (int)a!).ToHashSet();

        Add(Kind.Fixed, layout.Prepended, ListOps.Prepend, -1);
        Add(Kind.Added, Mine(ListOps.Prepend, -1), ListOps.Prepend, -1);
        for (var i = 0; i < layout.Written.Count; i++)
        {
            Add(Kind.Fixed, layout.Before[i], ListOps.Before, i);
            Add(Kind.Added, Mine(ListOps.Before, i), ListOps.Before, i);
            if (!layout.Removed[i])
                items.Add(new Item(Kind.Written, layout.Written[i], RecordJson.Canon(layout.Written[i], elementType), "", i, removed.Contains(i)));
            Add(Kind.Fixed, layout.After[i], ListOps.After, i);
            Add(Kind.Added, Mine(ListOps.After, i), ListOps.After, i);
        }
        Add(Kind.Fixed, layout.Appended, ListOps.Append, -1);
        Add(Kind.Added, Mine(ListOps.Append, -1), ListOps.Append, -1);
        return items;
    }

    private static JsonObject? Match(List<Item> items, JsonArray want, List<string> wanted, JsonObject? operations)
    {
        if (Alignment.Of(items.Count, want.Count, (i, j) => items[i].Canon == wanted[j] ? items[i].Kind == Kind.Fixed ? 1000 : 100
            : items[i].Kind == Kind.Added ? 49 * RecordJson.Likeness(items[i].Value, want[j]) : 0) is not { } matches)
            return null;

        var slots = new Dictionary<string, List<JsonNode?>>(StringComparer.Ordinal);
        var anchors = new Dictionary<string, (string Operation, int Anchor)>(StringComparer.Ordinal);
        void Put(string operation, int anchor, JsonNode? value)
        {
            var slot = Slot(operation, anchor);
            anchors[slot] = (operation, anchor);
            if (!slots.TryGetValue(slot, out var list))
                slots[slot] = list = [];
            list.Add(value);
        }
        void PutAt(Item item, JsonNode? value) => Put(item.Anchor < 0 ? item.Slot : item.Slot[..item.Slot.IndexOf('.', StringComparison.Ordinal)], item.Anchor, value);

        var matched = new HashSet<int>(matches.Select(m => m.Old));
        var gone = items.Where((x, i) => x.Kind == Kind.Written && !matched.Contains(i)).ToList();
        var (from, next) = (0, 0);
        foreach (var (old, now) in matches.Append((Old: items.Count, New: want.Count)))
        {
            // The elements wanted between two that stay, and what was there. What takes an element's place goes by its anchor.
            var replaced = Enumerable.Range(from, old - from).Select(i => items[i]).Where(x => x.Kind == Kind.Written).ToList();
            for (var j = next; j < now; j++)
            {
                if (gone.Any(g => g.Canon == wanted[j]))
                    return null;
                if (replaced.Count > 0)
                    Put(ListOps.After, replaced[Math.Min(j - next, replaced.Count - 1)].Anchor, want[j]);
                else
                    Insert(from > 0 ? items[from - 1] : null, old < items.Count ? items[old] : null, want[j]);
            }
            if (old < items.Count && items[old].Kind == Kind.Added)
                PutAt(items[old], want[now]);
            (from, next) = (old + 1, now + 1);
        }

        void Insert(Item? after, Item? before, JsonNode? value)
        {
            if (after?.Kind == Kind.Added)
                PutAt(after, value);
            else if (before?.Kind == Kind.Added)
                PutAt(before, value);
            else if (before is null)
                Put(ListOps.Append, -1, value);
            else if (after is null)
                Put(ListOps.Prepend, -1, value);
            else if (after.Kind == Kind.Fixed)
                PutAt(after, value);
            else
                Put(ListOps.After, after.Anchor, value);
        }

        // Over the mod's own operations, so that what it says twice or in its own order stays so.
        var written = operations is null ? [] : RecordJson.Copy(operations);
        var removed = gone.Select(g => g.Anchor).ToHashSet();
        var stay = items.Where((x, i) => x.Kind == Kind.Written && matched.Contains(i)).Select(x => x.Anchor).ToHashSet();
        var kept = (written[ListOps.Remove] as JsonArray ?? []).Select(a => (int)a!).Where(a => !stay.Contains(a)).ToList();
        var remove = kept.Concat(removed.Except(kept).Order()).ToList();
        if (remove.Count > 0)
            written[ListOps.Remove] = new JsonArray([.. remove.Select(a => JsonValue.Create(a))]);
        else
            written.Remove(ListOps.Remove);
        foreach (var operation in new[] { ListOps.Prepend, ListOps.Before, ListOps.After, ListOps.Append })
        {
            var mine = slots.Where(s => anchors[s.Key].Operation == operation).OrderBy(s => anchors[s.Key].Anchor).ToList();
            if (mine.Count == 0)
            {
                written.Remove(operation);
            }
            else if (operation is ListOps.Prepend or ListOps.Append)
            {
                written[operation] = List(mine[0].Value);
            }
            else
            {
                var byAnchor = written[operation] as JsonObject ?? [];
                if (byAnchor.Parent is null)
                    written[operation] = byAnchor;
                var names = mine.ToDictionary(s => anchors[s.Key].Anchor.ToString(CultureInfo.InvariantCulture), s => s.Value, StringComparer.Ordinal);
                foreach (var old in byAnchor.Select(a => a.Key).Where(a => !names.ContainsKey(a)).ToList())
                    byAnchor.Remove(old);
                foreach (var (anchor, elements) in names)
                    byAnchor[anchor] = List(elements);
            }
        }
        return written.Count == 0 ? null : written;
    }

    private static JsonArray List(IEnumerable<JsonNode?> elements) => [.. elements.Select(RecordJson.Copy)];
}

/// <summary>Which elements of a list are still there in another, in order: the matching with the highest score.</summary>
internal static class Alignment
{
    // Past this many pairs to weigh, a list isn't matched at all. The base game's longest plain list is far inside it.
    private const int Most = 16_000_000;

    /// <summary>
    /// The pairs matched, by what <paramref name="score"/> gives a pair, where 0 is no match, or null for lists too long to match.
    /// </summary>
    public static List<(int Old, int New)>? Of(int old, int now, Func<int, int, double> score)
    {
        if ((long)(old + 1) * (now + 1) > Most)
            return null;
        // best[i, j] is the best score of what's left from i and j on.
        var best = new double[old + 1, now + 1];
        var scores = new double[old, now];
        for (var i = old - 1; i >= 0; i--)
        {
            for (var j = now - 1; j >= 0; j--)
            {
                var s = scores[i, j] = score(i, j);
                best[i, j] = Math.Max(Math.Max(best[i + 1, j], best[i, j + 1]), s > 0 ? best[i + 1, j + 1] + s : 0);
            }
        }
        var matches = new List<(int, int)>();
        for (var (i, j) = (0, 0); i < old && j < now;)
        {
            if (scores[i, j] > 0 && best[i, j] == best[i + 1, j + 1] + scores[i, j])
                matches.Add((i++, j++));
            else if (best[i, j] == best[i + 1, j])
                i++;
            else
                j++;
        }
        return matches;
    }
}
