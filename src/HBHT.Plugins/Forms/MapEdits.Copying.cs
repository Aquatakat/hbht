using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>Things copied off a map, to be put down again (<see cref="MapEdits.Paste"/>), as they were then.</summary>
/// <param name="Objects">Each as its chunk had it, with its ID and where it was in its map set, the one the rest are placed by first.</param>
public sealed record MapCopy(string Name, IReadOnlyList<(RecordId Id, JsonObject Json, Vector3 At)> Objects);

// Copying things, and taking them out.
public static partial class MapEdits
{
    /// <summary>Things as they are, with what each needs of its own, to put down again: for someone whose home node others use too, one like it.</summary>
    public static MapCopy Copy(ModSession session, IReadOnlyCollection<RecordId> ids)
    {
        var (plugins, all) = (session.Plugins, new List<RecordId>());
        foreach (var id in ids)
        {
            all.AddRange(With(plugins, id));
            if (ChunkRecord.Find(plugins, id) is PartyObject { Home: { } home })
                all.Add(home);
        }
        return new MapCopy(NameOf(session.Catalog, ids), [.. all.Distinct().Select(id =>
        {
            var place = ChunkPlace.Of(plugins, ChunkRecord.ChunkOf(id));
            return place?.Chunk.Object(id) is { } o && session.GetJson(id) is { } json ? (id, json, place.Set.Origin(place.Chunk) + o.Position) : throw new ModEditException($"There's no {id}.");
        })]);
    }

    /// <summary>
    /// Puts a copy down, the first of it at a place and the rest as they were about it, each in the chunk that's there with what it works with, as one step. Each copy is whole: what names another in it
    /// names that one's copy, and what's used up is used up by itself, by flags of its own.
    /// </summary>
    /// <returns>The copies, in the order of what they're of.</returns>
    public static IReadOnlyList<RecordId> Paste(ModSession session, MapCopy copy, MapSetRecord set, Vector3 at, string what = "Paste")
    {
        var (plugins, mod, by) = (session.Plugins, NeedsMod(session), at - copy.Objects[0].At);
        var chunks = new Dictionary<RecordId, ChunkRecord>();
        foreach (var group in Linked(copy.Objects.Select(o => o.Id), copy.Objects.SelectMany(o => Ties(o.Id, o.Json))))
        {
            var all = copy.Objects.Where(o => group.Contains(o.Id)).ToList();
            var lead = all.Find(o => o.Json["type"]?.ToString() is "npc" or "encounter" or "container") is { Json: not null } main ? main : all[0];
            var there = ChunkAt(plugins, set, lead.At + by) ?? throw new ModEditException(all.Exists(o => o.Id == copy.Objects[0].Id) ? "No chunk is there, so nothing can be."
                : "Some of it would be where there's no chunk, so it can't go there.");
            foreach (var id in group)
                chunks[id] = there;
        }
        var made = new Dictionary<RecordId, RecordId>();
        session.Edit($"{what} {copy.Name}", project =>
        {
            var (names, flags) = (new Dictionary<string, string>(), new List<JsonObject>());
            foreach (var (_, o, _) in copy.Objects)
            {
                foreach (var (flag, how) in UsedUpBy(session.Catalog, o).Where(f => !names.ContainsKey(f.Flag.ToString())))
                {
                    var label = plugins.PeekString(flag, "label") ?? $"{MapObjectKinds.Name(o["type"]!.ToString())} {how}";
                    flags.Add(Flag(session, mod, flag.Namespace == mod ? flag.Key.TrimEnd("_0123456789".ToCharArray()) : label, label, flags));
                    names[flag.ToString()] = flags[^1]["id"]!.ToString();
                }
            }
            var into = copy.Objects.GroupBy(o => chunks[o.Id].Id).ToList();
            foreach (var chunk in into)
            {
                project.Change(chunk.Key, json =>
                {
                    var objects = ObjectsOf(json);
                    foreach (var (id, was, stood) in chunk)
                    {
                        var o = (JsonObject)was.DeepClone();
                        o["index"] = KeyFor(objects, mod, chunk.Key, PositionalLists.IsName(ChunkRecord.KeyOf(id), out _) ? ChunkRecord.KeyOf(id) : KeyOfKind(session.Catalog, o));
                        o["position"] = Place(stood + by - set.Origin(chunks[id]));
                        o.Remove("cells");
                        objects.Add(o);
                        made[id] = ChunkRecord.ObjectId(chunk.Key, Keyed.KeyOf(o)!);
                        names[id.ToString()] = made[id].ToString();
                    }
                });
            }
            var copies = made.Values.ToHashSet();
            var renamed = new NewIds(names.ToDictionary(n => RecordId.Parse(n.Key), n => RecordId.Parse(n.Value)));
            foreach (var chunk in into)
            {
                project.Change(chunk.Key, json =>
                {
                    foreach (var id in chunk.Select(o => made[o.Id]))
                    {
                        var o = (JsonObject)PathOf(id).In(json)!;
                        renamed.Rename(o, FieldType.Of(typeof(MapObject)));
                        Untie(o, copies.Contains, i => chunks[chunk.First().Id].Object(i) is not null, id);
                    }
                });
            }
            foreach (var flag in flags)
                project.Set(IdOf(flag), flag);
        });
        return [.. copy.Objects.Select(o => made[o.Id])];
    }

    /// <summary>What a copy of an object without a name is named for: who it is, or what kind of thing.</summary>
    private static string KeyOfKind(PluginCatalog catalog, JsonObject o)
    {
        var of = (o["entity"] ?? o["kind"]) is JsonValue v && RecordId.TryParse(v.ToString(), out var id) ? RecordNames.KeyOf(catalog, id) : "";
        return of.Length > 0 ? of : o["type"]?.ToString() == "wanderNode" ? "post" : ModSession.IdFor(MapObjectKinds.Name(o["type"]?.ToString() ?? "object"));
    }

    /// <summary>
    /// Takes out what a copy names in its chunk that isn't there. A wander node leads somewhere, if only back to itself, and only to those copied with it: the ones the original leads to may be a long way
    /// off, and would keep the copy in their chunk.
    /// </summary>
    private static void Untie(JsonObject o, Func<RecordId, bool> isCopy, Func<RecordId, bool> isThere, RecordId itself)
    {
        foreach (var (field, value) in o.Where(f => !Afar.Contains(f.Key)).ToList())
        {
            if (Named(value, RecordTypes.MapObject).All(IsKept))
                continue;
            if (value is JsonArray list)
            {
                var kept = list.Where(v => Named(v, RecordTypes.MapObject).All(IsKept)).Select(v => v!.DeepClone()).ToList();
                o[field] = kept.Count > 0 ? new JsonArray([.. kept]) : new JsonArray(itself.ToString());
            }
            else
            {
                o.Remove(field);
            }

            bool IsKept(RecordId id) => isCopy(id) || field != "next" && isThere(id);
        }
    }

    /// <summary>
    /// The flags that an object sets as it's used up, each with how: opened, taken, blown up, beaten or talked to, and for a door found, picked or disarmed. Another with the same ones would be used up
    /// with it. One that it waits for before it's there, or before a door is open, is for something else to set, whatever it does to it after. That someone's been talked to or beaten is their conversation's
    /// where it asks, unless they're gone by it: the copy has that conversation too, which would never hear of another flag.
    /// </summary>
    private static IEnumerable<(RecordId Flag, string How)> UsedUpBy(PluginCatalog catalog, JsonObject o)
    {
        var used = o["used"]?["clear"]?.GetValue<bool>() == true ? null : o["used"]?["flag"];
        (JsonNode? Flag, string How)[] all = o["type"]?.ToString() switch
        {
            "container" => [(o["opened"], "opened"), (o["exploded"], "blown up"), (used, "taken")],
            "encounter" => [(used, "beaten")],
            "npc" => [(Its(o["won"]), "beaten"), (Its(used), "talked to")],
            "teleporter" => [(o["found"], "found"), (o["picked"], "picked"), (o["disarmed"], "disarmed")],
            _ => [],
        };
        return from f in all
               where f.Flag is not null && !new[] { o["visible"], o["enabled"] }.Any(g => g?["flag"]?.ToString() == f.Flag.ToString() && g["inverted"]?.GetValue<bool>() != true)
               select (RecordId.Parse(f.Flag.ToString()), f.How);

        JsonNode? Its(JsonNode? flag) => flag is null || new[] { o["visible"], o["enabled"] }.Any(g => g?["flag"]?.ToString() == flag.ToString())
            || !catalog.ReferencesTo(RecordId.Parse(flag.ToString())).Any(r => r.From.ToString() == o["script"]?.ToString()) ? flag : null;
    }

    /// <summary>A new flag, by a name that none has.</summary>
    /// <param name="beside">Those being made with it.</param>
    private static JsonObject Flag(ModSession session, string mod, string name, string label, IReadOnlyList<JsonObject> beside)
    {
        for (var n = 1; ; n++)
        {
            var key = RecordNames.KeyFor(session.Plugins, mod, RecordTypes.Flag, n == 1 ? name : string.Create(CultureInfo.InvariantCulture, $"{name} {n}"));
            var id = $"{mod}:{RecordTypes.Flag}/{(key.Length > 0 ? key : "flag")}";
            if (!beside.Any(b => b["id"]!.ToString() == id))
                return new JsonObject { ["id"] = id, ["label"] = label };
        }
    }

    /// <summary>Takes things out, with what goes with them and the mod's flags that nothing else names, as one step.</summary>
    /// <returns>What still names any of them, each a problem until it doesn't.</returns>
    public static IReadOnlyList<RecordId> Remove(ModSession session, IReadOnlyCollection<RecordId> ids)
    {
        var (catalog, plugins, mod) = (session.Catalog, session.Plugins, NeedsMod(session));
        var all = With(plugins, ids);
        var chunks = all.GroupBy(ChunkRecord.ChunkOf).ToDictionary(c => c.Key, c => c.ToList());
        var lua = session.Mod!.LuaSources().Select(f => f.Source).ToList();
        var flags = all.SelectMany(i => Named(session.GetJson(i), RecordTypes.Flag)).Where(f => f.Namespace == mod).Distinct()
            .Where(f => catalog.PeekReferences(f).All(IsIts) && new NewIds(new Dictionary<RecordId, RecordId> { [f] = f }) is var its && !lua.Exists(its.AreIn)).ToList();
        var naming = all.SelectMany(catalog.ReferencesTo).Where(r => !IsIts(r)).Select(r => r.From).Distinct().ToList();
        var with = flags.Count switch { 0 => "", 1 => ", and the flag nothing else names", var n => $", and {n} flags nothing else names" };
        session.Edit($"Take out {NameOf(catalog, ids)}{with}", project =>
        {
            foreach (var (chunk, objects) in chunks)
            {
                project.Change(chunk, json =>
                {
                    foreach (var id in objects)
                        FormEdits.Remove(json, Chunk, PathOf(id));
                });
            }
            foreach (var flag in flags)
                project.Remove(flag);
        });
        return naming;

        // Whether it's one of those taken out that names it. A reference's path has places and not keys: objects[12].link.
        bool IsIts(RecordReference r) => chunks.TryGetValue(r.From, out var objects) && r.Path.StartsWith("objects[", StringComparison.Ordinal)
            && int.TryParse(r.Path["objects[".Length..r.Path.IndexOf(']', StringComparison.Ordinal)], NumberStyles.None, CultureInfo.InvariantCulture, out var at)
            && Keyed.KeyOf((plugins.GetJson(r.From)?["objects"] as JsonArray)?[at]) is { } key && objects.Contains(ChunkRecord.ObjectId(r.From, key));
    }
}
