using System.Text.Json.Nodes;

namespace HBHT.Plugins.Editing;

/// <summary>
/// Works out what a mod's objects for a record must say for it to merge into what's wanted (docs/systems/mod-writer.md#the-smallest-patch):
/// the mirror of <see cref="MergePatch"/>, whose rules it goes by and which checks every field it writes. It knows nothing of files or
/// text: it changes the objects it's handed.
/// </summary>
internal sealed class PatchWriter
{
    private readonly Type? _type;
    private readonly IReadOnlyList<JsonObject> _sites;
    private readonly bool _own;
    private readonly string _plugin;
    private readonly ListOps.Layouts _layouts;

    /// <param name="type">The record's class.</param>
    /// <param name="sites">The mod's objects for the record, in the order they merge. The record's definition is first if it's the mod's.</param>
    /// <param name="own">Whether the record is the mod's, so that the first of <paramref name="sites"/> defines it.</param>
    /// <param name="plugin">The mod.</param>
    /// <param name="layouts">The record's lists as last written whole before the mod, which its operations anchor to.</param>
    public PatchWriter(Type? type, IReadOnlyList<JsonObject> sites, bool own, string plugin, ListOps.Layouts layouts)
    {
        (_type, _sites, _own, _plugin, _layouts) = (type, sites, own, plugin, layouts);
    }

    /// <summary>Where what no object of the mod's says yet goes: the definition of its own record, else its last patch.</summary>
    private static JsonObject Home(IReadOnlyList<JsonObject> sites, bool own) => own ? sites[0] : sites[^1];

    /// <summary>
    /// Changes the sites so that the record, <paramref name="before"/> without the mod (empty for its own) and <paramref name="current"/>
    /// with it, becomes <paramref name="want"/>. What can't be said is a <see cref="ModEditException"/>, after which the sites are no use.
    /// </summary>
    public void Write(JsonObject before, JsonObject current, JsonObject want)
    {
        foreach (var field in Names(want, current))
        {
            // A keyed list's order is the mod's to give only where it writes the list whole.
            var ordered = _own && _sites.Skip(1).All(s => !s.ContainsKey(field));
            if (RecordJson.SameField(_type, field, current[field], want[field], ordered))
                continue;
            Field(before, current, want, _type, field, "", _sites, _own, literal: _own);
            if (Merges(field, before, want[field], ordered) is { } problem)
                throw new ModEditException(problem);
        }
    }

    /// <summary>Whether a field merges into what's wanted, by the loader's own merge: null if it does, else what's wrong.</summary>
    private string? Merges(string field, JsonObject before, JsonNode? want, bool ordered)
    {
        var target = new JsonObject();
        if (before[field] is { } was)
            target[field] = was.DeepClone();
        var layouts = _layouts.Clone();
        for (var i = 0; i < _sites.Count; i++)
        {
            if (!_sites[i].TryGetPropertyValue(field, out var value))
                continue;
            if (i == 0 && _own)
                target[field] = value?.DeepClone();
            else if (!MergePatch.TryApply(target, new JsonObject { [field] = value?.DeepClone() }, _type, _ => { }, _plugin, layouts, out var problems))
                return string.Join('\n', problems.Select(p => p.Message));
        }
        return RecordJson.SameField(_type, field, target[field], want, ordered) ? null
            : $"A patch can't make {field} what it's to be.";
    }

    private static IEnumerable<string> Names(JsonObject first, JsonObject then) => first.Select(f => f.Key).Concat(then.Select(f => f.Key)).Distinct().ToList();

    private static void RemoveFrom(IEnumerable<JsonObject> sites, string field)
    {
        foreach (var site in sites)
            site.Remove(field);
    }

    /// <summary>
    /// One field of an object. <paramref name="sites"/> are the mod's objects at the same place, and <paramref name="literal"/> says the
    /// object isn't there without the mod, so that what it holds is written as it is, not as a patch.
    /// </summary>
    private void Field(JsonObject? before, JsonObject current, JsonObject want, Type? type, string field, string prefix, IReadOnlyList<JsonObject> sites, bool own, bool literal)
    {
        var (was, now, to) = (before?[field], current[field], want[field]);
        var property = RecordSchema.Find(type, field);
        var path = prefix + field;
        var holders = sites.Where(s => s.ContainsKey(field)).ToList();
        if (RecordJson.SameField(type, field, was, to))
        {
            // What it is without the mod, which then says nothing of it.
            RemoveFrom(holders, field);
            return;
        }
        if (holders.Count == 0)
        {
            Home(sites, own)[field] = Change(was, to, property, path, literal);
            return;
        }
        if (property?.Keyed is { } keyed && to is JsonArray elements && was is null or JsonArray && holders.All(h => h[field] is JsonArray) && !(literal && holders.Count == 1))
        {
            Elements(was as JsonArray, now as JsonArray, elements, keyed, path, [.. holders.Select(h => (JsonArray)h[field]!)], own && holders[0] == sites[0]);
            foreach (var holder in holders.Where(h => h[field] is JsonArray { Count: 0 }))
                holder.Remove(field);
        }
        else if (property is not null && RecordSchema.IsPlainList(property) && to is JsonArray list && !literal)
        {
            List(was as JsonArray, list, property, field, path, holders);
        }
        else if (to is JsonObject wanted && now is JsonObject there && was is null or JsonObject && holders.All(h => h[field] is JsonObject)
            && !Rekinds(property?.Type, there, wanted) && !(was is JsonObject w && Rekinds(property?.Type, w, wanted)))
        {
            var held = holders.Select(h => (JsonObject)h[field]!).ToList();
            var filled = held.Select(h => h.Count > 0).ToList();
            var into = was as JsonObject;
            var concrete = property is null ? null : RecordSchema.Concrete(property.Type, into ?? wanted);
            foreach (var name in Names(wanted, there))
            {
                if (!RecordJson.SameField(concrete, name, there[name], wanted[name], ordered: into is null))
                    Field(into, there, wanted, concrete, name, path + ".", held, own && holders[0] == sites[0], literal: into is null);
            }
            for (var i = 0; i < held.Count; i++)
            {
                // Emptied by this, it says nothing; but an object only the mod has is there by being written.
                if (filled[i] && held[i].Count == 0 && (into is not null || i > 0))
                    holders[i].Remove(field);
            }
        }
        else
        {
            var change = Change(was, to, property, path, literal);
            // An object merges into what an earlier patch of the mod's made of it; anything else takes its place.
            if (change is JsonObject)
                RemoveFrom(holders.SkipLast(1), field);
            holders[^1][field] = change;
        }
    }

    /// <summary>The elements of a keyed list, each changed where the mod already writes it.</summary>
    private void Elements(JsonArray? before, JsonArray? current, JsonArray want, RecordSchema.KeyedList keyed, string path, IReadOnlyList<JsonArray> holders, bool own)
    {
        var (was, now, to) = (ByKey(before, keyed, path), ByKey(current, keyed, path), ByKey(want, keyed, path));
        foreach (var key in to.Keys.Concat(now.Keys).Distinct().ToList())
        {
            var (b, c, w) = (was.GetValueOrDefault(key), now.GetValueOrDefault(key), to.GetValueOrDefault(key));
            if (RecordJson.Same(c, w, keyed.ElementType))
                continue;
            var mine = holders.SelectMany(h => h.OfType<JsonObject>().Where(e => keyed.KeyOf(e) == key).Select(e => (List: h, Element: e))).ToList();
            if (RecordJson.Same(b, w, keyed.ElementType))
            {
                foreach (var (list, element) in mine)
                    list.Remove(element);
            }
            else if (b is null && mine.Count == 0 && Renamed(w!) is { } renamed)
            {
                // It stays where it was in the list, under its new key.
                Replace(renamed, RecordJson.Copy(w!));
            }
            else if (mine.Count == 0)
            {
                (own ? holders[0] : holders[^1]).Add(ElementChange(b, w, keyed, $"{path}[{key}]."));
            }
            else if (b is null)
            {
                // The mod's own element, written whole where it adds it.
                Replace(mine[0], RecordJson.Copy(w!));
                foreach (var (list, element) in mine.Skip(1))
                    list.Remove(element);
            }
            else if (w is null || Rekinds(keyed.ElementType, b, w) || Rekinds(keyed.ElementType, c ?? b, w) || mine.Any(m => m.Element.ContainsKey(MergePatch.RemoveField)))
            {
                Replace(mine[^1], ElementChange(b, w, keyed, $"{path}[{key}]."));
                foreach (var (list, element) in mine.SkipLast(1))
                    list.Remove(element);
            }
            else
            {
                var concrete = RecordSchema.Concrete(keyed.ElementType, b);
                var elements = mine.Select(m => m.Element).ToList();
                foreach (var name in Names(w, c!).Except(keyed.Keys))
                {
                    if (!RecordJson.SameField(concrete, name, c![name], w[name]))
                        Field(b, c, w, concrete, name, $"{path}[{key}].", elements, own: false, literal: false);
                }
                foreach (var (list, element) in mine.Where(m => m.Element.All(f => keyed.Keys.Contains(f.Key))))
                    list.Remove(element);
            }
        }

        // The mod's own element that this is under another key, where the mod writes it once.
        (JsonArray List, JsonObject Element)? Renamed(JsonObject element)
        {
            var gone = now.Where(n => !to.ContainsKey(n.Key) && !was.ContainsKey(n.Key) && RecordJson.AreOneRenamed(n.Value, element)).Select(n => n.Key).FirstOrDefault();
            var its = holders.SelectMany(h => h.OfType<JsonObject>().Where(e => gone is not null && keyed.KeyOf(e) == gone).Select(e => (List: h, Element: e))).ToList();
            return its.Count == 1 ? its[0] : null;
        }
    }

    private static void Replace((JsonArray List, JsonObject Element) at, JsonObject with) => at.List[at.List.IndexOf(at.Element)] = with;

    private static Dictionary<string, JsonObject> ByKey(JsonArray? elements, RecordSchema.KeyedList keyed, string path)
    {
        var byKey = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var element in elements ?? [])
        {
            if (keyed.KeyOf(element) is not { } key)
                throw new ModEditException($"{path} is a list keyed by {keyed.Describe}, and one of its elements has none.");
            if (!byKey.TryAdd(key, (JsonObject)element!))
                throw new ModEditException($"Two elements of {path} are keyed {key}.");
        }
        return byKey;
    }

    private void List(JsonArray? before, JsonArray want, RecordSchema.Property property, string field, string path, IReadOnlyList<JsonObject> holders)
    {
        var last = holders[^1];
        var element = RecordSchema.ElementType(property.Type);
        if (last[field] is JsonArray)
        {
            // The author replaces the list, and goes on doing so.
            last[field] = RecordJson.Copy(want);
            return;
        }
        // A field the author has said something else of by hand, which isn't a list, starts again.
        if (holders.All(h => h[field] is JsonObject))
        {
            // Over the operations the mod's earlier patches have on it.
            var layouts = _layouts.Clone();
            var target = new JsonObject { [field] = before?.DeepClone() };
            foreach (var holder in holders.SkipLast(1))
                ListOps.Apply(target, field, (JsonObject)holder[field]!, path, layouts);
            if (ListEdits.Write(layouts, path, target[field] as JsonArray, (JsonObject?)last[field], want, element) is { } operations)
            {
                last[field] = operations;
                return;
            }
        }
        RemoveFrom(holders.SkipLast(1), field);
        last[field] = (JsonNode?)ListEdits.Write(_layouts, path, before, null, want, element) ?? RecordJson.Copy(want);
    }

    /// <summary>What a patch that says nothing of a value yet must say of it, for <paramref name="was"/> to become <paramref name="to"/>.</summary>
    private JsonNode? Change(JsonNode? was, JsonNode? to, RecordSchema.Property? property, string path, bool literal)
    {
        if (to is null || literal)
            return RecordJson.Copy(to);
        if (property?.Keyed is { } keyed && to is JsonArray elements && was is JsonArray or null)
        {
            var (before, wanted) = (ByKey(was as JsonArray, keyed, path), ByKey(elements, keyed, path));
            return new JsonArray([.. wanted.Keys.Concat(before.Keys).Distinct()
                .Where(k => !RecordJson.Same(before.GetValueOrDefault(k), wanted.GetValueOrDefault(k), keyed.ElementType))
                .Select(k => ElementChange(before.GetValueOrDefault(k), wanted.GetValueOrDefault(k), keyed, $"{path}[{k}]."))]);
        }
        if (property is not null && RecordSchema.IsPlainList(property) && to is JsonArray list && was is JsonArray or null)
            return (JsonNode?)ListEdits.Write(_layouts, path, was as JsonArray, null, list, RecordSchema.ElementType(property.Type)) ?? RecordJson.Copy(list);
        if (was is JsonObject b && to is JsonObject w && !Rekinds(property?.Type, b, w))
            return Changes(b, w, property is null ? null : RecordSchema.Concrete(property.Type, b), path + ".", []);
        return RecordJson.Copy(to);
    }

    private JsonObject Changes(JsonObject was, JsonObject to, Type? type, string prefix, IReadOnlyList<string> skip)
    {
        var changes = new JsonObject();
        foreach (var name in Names(to, was).Except(skip))
        {
            if (!RecordJson.SameField(type, name, was[name], to[name]))
                changes[name] = Change(was[name], to[name], RecordSchema.Find(type, name), prefix + name, literal: false);
        }
        return changes;
    }

    /// <summary>A patch's element for a keyed list: a new one whole, one of another kind whole, a changed one's key and changes, or its key and <c>$remove</c>.</summary>
    private JsonObject ElementChange(JsonObject? was, JsonObject? to, RecordSchema.KeyedList keyed, string prefix)
    {
        if (to is not null && (was is null || Rekinds(keyed.ElementType, was, to)))
            return RecordJson.Copy(to);
        var element = new JsonObject();
        foreach (var key in keyed.Keys)
            element[key] = RecordJson.Copy((to ?? was)![key]);
        if (to is null)
            element[MergePatch.RemoveField] = true;
        else
        {
            foreach (var (name, value) in Changes(was!, to, RecordSchema.Concrete(keyed.ElementType, was!), prefix, keyed.Keys))
                element[name] = value?.DeepClone();
        }
        return element;
    }

    /// <summary>Whether two objects of a type are of two kinds, so that a patch replaces the one with the other.</summary>
    private static bool Rekinds(Type? type, JsonObject was, JsonObject to) =>
        type is not null && RecordSchema.DiscriminatorField(Nullable.GetUnderlyingType(type) ?? type) is { } kind && !RecordJson.Identical(was[kind], to[kind]);
}
