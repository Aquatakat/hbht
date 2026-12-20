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
    /// Puts a copy down, the first of it at a place and the rest as they were about it, as one step. Each copy is whole: what names another in it names that one's copy, and a container or an encounter is
    /// opened or beaten by itself, with a flag of its own.
    /// </summary>
    /// <returns>The copies, in the order of what they're of.</returns>
    public static IReadOnlyList<RecordId> Paste(ModSession session, MapCopy copy, MapSetRecord set, Vector3 at, string what = "Paste")
    {
        var (plugins, mod, made) = (session.Plugins, NeedsMod(session), new List<RecordId>());
        // All in the chunk the first is put in, as what works together has to be in one.
        var chunk = ChunkAt(plugins, set, at) ?? throw new ModEditException("No chunk is there, so nothing can be.");
        session.Edit($"{what} {copy.Name}", project =>
        {
            var flags = new List<JsonObject>();
            project.Change(chunk.Id, json =>
            {
                var (objects, names, added) = (ObjectsOf(json), new Dictionary<string, string>(), new List<JsonObject>());
                foreach (var (id, was, stood) in copy.Objects)
                {
                    var o = (JsonObject)was.DeepClone();
                    o["index"] = KeyFor(objects, mod, chunk.Id, PositionalLists.IsName(ChunkRecord.KeyOf(id), out _) ? ChunkRecord.KeyOf(id) : KeyOfKind(session.Catalog, o));
                    o["position"] = Place(at + (stood - copy.Objects[0].At) - set.Origin(chunk));
                    o.Remove("cells");
                    objects.Add(o);
                    added.Add(o);
                    made.Add(ChunkRecord.ObjectId(chunk.Id, Keyed.KeyOf(o)!));
                    names[id.ToString()] = made[^1].ToString();
                }
                foreach (var o in added)
                {
                    Rename(o, names);
                    Untie(o, i => made.Contains(i) || chunk.Object(i) is not null, ChunkRecord.ObjectId(chunk.Id, Keyed.KeyOf(o)!));
                    OwnFlags(session, o, flags, mod);
                }
            });
            foreach (var flag in flags)
                project.Set(RecordId.Parse((string)flag["id"]!), flag);
        });
        return made;
    }

    /// <summary>What a copy of an object without a name is named for: who it is, or what kind of thing.</summary>
    private static string KeyOfKind(PluginCatalog catalog, JsonObject o)
    {
        var of = (o["entity"] ?? o["kind"]) is JsonValue v && RecordId.TryParse(v.ToString(), out var id) ? KeyOfRecord(catalog, id) : "";
        return of.Length > 0 ? of : o["type"]?.ToString() == "wanderNode" ? "post" : ModSession.IdFor(MapObjectKinds.Name(o["type"]?.ToString() ?? "object"));
    }

    /// <summary>What an object is named for a record: the record's own key where that's a name, or one made from what it's called.</summary>
    private static string KeyOfRecord(PluginCatalog catalog, RecordId id) =>
        ModSession.IdFor(id.Namespace == RecordId.BaseNamespace ? RecordNames.Given(catalog, id) ?? FieldWords.TypeName(id.Type) : id.Key[(id.Key.LastIndexOf('/') + 1)..]);

    /// <summary>Takes out what an object names in its chunk that isn't there. A wander node leads somewhere, if only back to itself.</summary>
    private static void Untie(JsonObject o, Func<RecordId, bool> isThere, RecordId itself)
    {
        foreach (var (field, value) in o.Where(f => !Afar.Contains(f.Key)).ToList())
        {
            if (Named(value, RecordTypes.MapObject).All(isThere))
                continue;
            if (value is JsonArray list)
            {
                var kept = list.Where(v => Named(v, RecordTypes.MapObject).All(isThere)).Select(v => v!.DeepClone()).ToList();
                o[field] = kept.Count > 0 ? new JsonArray([.. kept]) : new JsonArray(itself.ToString());
            }
            else
            {
                o.Remove(field);
            }
        }
    }

    /// <summary>Gives a copied container or encounter flags of its own for having been opened or beaten: with the same ones, opening either would empty both.</summary>
    private static void OwnFlags(ModSession session, JsonObject o, List<JsonObject> flags, string mod)
    {
        foreach (var (holder, field) in new[] { (o, "opened"), (o, "exploded"), (o, "won"), (o["type"]?.ToString() == "encounter" ? o["used"] as JsonObject : null, "flag") })
        {
            // A scene object's opened is a model.
            if (holder?[field] is not JsonValue value || !RecordId.TryParse(value.ToString(), out var was) || was.Type != RecordTypes.Flag)
                continue;
            var label = session.Plugins.PeekString(was, "label") ?? $"{MapObjectKinds.Name(o["type"]!.ToString())} {(field == "flag" ? "beaten" : field)}";
            flags.Add(Flag(session, mod, was.Namespace == mod ? was.Key.TrimEnd("_0123456789".ToCharArray()) : label, label, flags));
            holder[field] = flags[^1]["id"]!.ToString();
        }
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
        var flags = all.SelectMany(i => Named(session.GetJson(i), RecordTypes.Flag)).Where(f => f.Namespace == mod).Distinct().Where(f => catalog.PeekReferences(f).All(IsIts)).ToList();
        var naming = all.SelectMany(catalog.ReferencesTo).Where(r => !IsIts(r)).Select(r => r.From).Distinct().ToList();
        session.Edit($"Take out {NameOf(catalog, ids)}", project =>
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
