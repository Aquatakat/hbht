using System.Text.Json.Nodes;

namespace HBHT.Plugins.Editing;

/// <summary>How something a mod says differs from what's beneath the mod.</summary>
public enum ChangeKind
{
    /// <summary>There's none of it beneath: a record of the mod's own, a field the record left out, or an element of a list.</summary>
    Added,
    /// <summary>It's there beneath, and says something else.</summary>
    Changed,
    /// <summary>It's there beneath, and the mod takes it out.</summary>
    Removed,
}

/// <summary>An element of a plain list that isn't as it was.</summary>
/// <param name="Was">Its place in the list beneath, from 0, or null for one that's added.</param>
/// <param name="Is">Its place in the list now, or null for one that's taken out.</param>
public sealed record ElementChange(ChangeKind Kind, int? Was, int? Is, JsonNode? Beneath, JsonNode? Now);

/// <summary>A field of a record that isn't what it is beneath the mod, or an element a keyed list has gained or lost.</summary>
/// <param name="Path">
/// Where, as <see cref="PluginSet.Setters"/> spells it: <c>stamina</c>, <c>weapon.hit</c>, <c>sheet.skills.aidyn:skill/2</c>,
/// <c>objects[12].position</c>, or an element whole, <c>objects[mymod:shrine]</c>.
/// </param>
/// <param name="Beneath">What it is without the mod, or null for nothing.</param>
/// <param name="Now">What the mod makes it, or null for nothing.</param>
/// <param name="Elements">For a plain list on both sides, which of its elements differ; empty otherwise, or where it's too long to say.</param>
public sealed record FieldChange(string Path, ChangeKind Kind, JsonNode? Beneath, JsonNode? Now, IReadOnlyList<ElementChange> Elements);

/// <summary>What a mod makes of a record.</summary>
/// <param name="Kind"><see cref="ChangeKind.Added"/> for a record of the mod's own, which has nothing beneath, else <see cref="ChangeKind.Changed"/>.</param>
/// <param name="Fields">
/// What's different, in the record's order: for the mod's own, its fields. A patch that says only what's so without it has none.
/// </param>
public sealed record RecordChange(RecordId Id, ChangeKind Kind, IReadOnlyList<FieldChange> Fields);

/// <summary>
/// Everything a mod changes, worked out from the records as they are with it and without it rather than from how its files say it, so a change
/// said in two places is one, and one that comes to nothing is none (docs/systems/mod-writer.md#what-a-mod-changes). Each can be set back.
/// </summary>
public static class ModChanges
{
    /// <summary>Every record the mod has something to say of, in the order a list of records has.</summary>
    public static IReadOnlyList<RecordChange> Of(ModProject mod) => [.. mod.Records.OrderBy(id => id, PluginCatalog.InOrder).Select(id => Of(mod, id)).OfType<RecordChange>()];

    /// <summary>What the mod makes of a record, or null for one it says nothing of.</summary>
    public static RecordChange? Of(ModProject mod, RecordId id) =>
        mod.FilesOf(id).Count == 0 || mod.GetJson(id) is not { } now ? null : Between(id, mod.GetJsonBeneath(id), now);

    /// <summary>The difference between a record beneath a mod, or null for the mod's own, and with it. Neither is changed, nor may be while this is used.</summary>
    internal static RecordChange Between(RecordId id, JsonObject? beneath, JsonObject now)
    {
        if (beneath is null)
            return new RecordChange(id, ChangeKind.Added, [.. now.Where(f => f.Key != "id" && f.Value is not null).Select(f => new FieldChange(f.Key, ChangeKind.Added, null, f.Value, []))]);
        var fields = new List<FieldChange>();
        Fields(beneath, now, RecordTypes.ClassOf(id.Type), "", (found, _) => fields.Add(found));
        return new RecordChange(id, ChangeKind.Changed, fields);
    }

    /// <summary>
    /// Makes a field, or an element of a keyed list, what it is without the mod, with everything in it, and leaves the rest of the record as it is.
    /// The mod then says nothing of it, as if it had never been changed. What isn't changed, and a field of the mod's own record, which has nothing
    /// to go back to, is a <see cref="ModEditException"/>.
    /// </summary>
    /// <param name="path">A path <see cref="FieldChange.Path"/> gives, or one that encloses some: <c>weapon</c> sets back all of the weapon.</param>
    public static void SetBack(ModProject mod, RecordId id, string path)
    {
        if (mod.GetJson(id) is not { } now)
            throw new ModEditException($"There's no {id}.");
        if (mod.GetJsonBeneath(id) is not { } beneath)
            throw new ModEditException($"{id} is the mod's own, so there's nothing for {path} to go back to.");
        // Found first and then put back, as putting one back changes what's being gone through.
        var back = new List<Action>();
        Fields(beneath, now, RecordTypes.ClassOf(id.Type), "", (found, undo) =>
        {
            if (PluginSet.IsIn(found.Path, path))
                back.Add(undo);
        });
        if (back.Count == 0)
            throw new ModEditException($"The mod doesn't change {path} of {id}.");
        foreach (var undo in back)
            undo();
        mod.Set(id, now);
    }

    /// <summary>Goes through what differs between two objects, telling of each with what puts it back in <paramref name="now"/>.</summary>
    private static void Fields(JsonObject beneath, JsonObject now, Type? type, string prefix, Action<FieldChange, Action> found)
    {
        foreach (var name in now.Select(f => f.Key).Concat(beneath.Select(f => f.Key)).Distinct().ToList())
        {
            var (was, value, path) = (beneath[name], now[name], prefix + name);
            if (RecordJson.SameField(type, name, was, value))
                continue;
            var property = RecordSchema.Find(type, name);
            if (property?.Keyed is { } keyed && was is null or JsonArray && value is null or JsonArray)
            {
                // A list with nothing in it is the same as none, so one that isn't there is written only to put something back in it.
                var list = value as JsonArray ?? [];
                Elements(was as JsonArray ?? [], list, keyed, path, (change, undo) => found(change, () =>
                {
                    undo();
                    if (list.Parent is null)
                        now[name] = list;
                }));
            }
            else if (was is JsonObject w && value is JsonObject v && property is not null && !Rekinds(property.Type, w, v))
            {
                Fields(w, v, RecordSchema.Concrete(Nullable.GetUnderlyingType(property.Type) ?? property.Type, w), path + ".", found);
            }
            else
            {
                var elements = property is not null && RecordSchema.IsPlainList(property) && was is JsonArray a && value is JsonArray b
                    ? Elements(a, b, RecordSchema.ElementType(property.Type)) : [];
                found(new FieldChange(path, was is null ? ChangeKind.Added : value is null ? ChangeKind.Removed : ChangeKind.Changed, was, value, elements), () =>
                {
                    if (was is null)
                        now.Remove(name);
                    else
                        now[name] = was.DeepClone();
                });
            }
        }
    }

    /// <summary>What differs between two keyed lists, element by element.</summary>
    private static void Elements(JsonArray beneath, JsonArray now, RecordSchema.KeyedList keyed, string path, Action<FieldChange, Action> found)
    {
        var were = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        foreach (var element in beneath)
            were.TryAdd(keyed.KeyOf(element) ?? "", element);
        var still = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in now.ToList())
        {
            var key = keyed.KeyOf(element) ?? "";
            still.Add(key);
            var was = were.GetValueOrDefault(key);
            if (was is JsonObject w && element is JsonObject e && !Rekinds(keyed.ElementType, w, e))
                Fields(w, e, RecordSchema.Concrete(keyed.ElementType, w), $"{path}[{key}].", found);
            else if (was is null)
                found(new FieldChange($"{path}[{key}]", ChangeKind.Added, null, element, []), () => now.Remove(element));
            else if (!RecordJson.Same(was, element, keyed.ElementType))
                found(new FieldChange($"{path}[{key}]", ChangeKind.Changed, was, element, []), () => now[now.IndexOf(element)] = was.DeepClone());
        }
        foreach (var (key, was) in were.Where(e => !still.Contains(e.Key)))
        {
            found(new FieldChange($"{path}[{key}]", ChangeKind.Removed, was, null, []), () =>
            {
                // After the nearest that came before it and is still there.
                var keys = now.Select(keyed.KeyOf).ToList();
                var before = were.Keys.TakeWhile(k => k != key).Reverse().Select(k => keys.IndexOf(k)).FirstOrDefault(p => p >= 0, -1);
                now.Insert(before + 1, was?.DeepClone());
            });
        }
    }

    /// <summary>Which of a plain list's elements differ, in the list's order, those taken out where they were.</summary>
    private static List<ElementChange> Elements(JsonArray beneath, JsonArray now, Type? type)
    {
        var (was, value) = (beneath.Select(e => RecordJson.Canon(e, type)).ToList(), now.Select(e => RecordJson.Canon(e, type)).ToList());
        // An element that's still there counts for more than any that's only like one.
        if (Alignment.Of(was.Count, value.Count, (i, j) => was[i] == value[j] ? 100 : 49 * RecordJson.Likeness(beneath[i], now[j])) is not { } matches)
            return [];
        var changes = new List<ElementChange>();
        var (from, next) = (0, 0);
        foreach (var (old, at) in matches.Append((Old: was.Count, New: value.Count)))
        {
            for (; from < old; from++)
                changes.Add(new ElementChange(ChangeKind.Removed, from, null, beneath[from], null));
            for (; next < at; next++)
                changes.Add(new ElementChange(ChangeKind.Added, null, next, null, now[next]));
            if (old < was.Count && was[old] != value[at])
                changes.Add(new ElementChange(ChangeKind.Changed, old, at, beneath[old], now[at]));
            (from, next) = (old + 1, at + 1);
        }
        return changes;
    }

    /// <summary>Whether two objects are of different kinds, so that their fields have nothing to do with each other's.</summary>
    private static bool Rekinds(Type type, JsonObject was, JsonObject now) =>
        RecordSchema.DiscriminatorField(Nullable.GetUnderlyingType(type) ?? type) is { } kind && !RecordJson.Identical(was[kind], now[kind]);
}
