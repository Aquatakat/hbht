using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>Where something goes: a place in a map set, and how far it's turned about the vertical from how it was, in radians.</summary>
/// <param name="Set">The map set, where it's another than it's in.</param>
public sealed record MapPlace(Vector3 At, float Turn = 0, MapSetRecord? Set = null);

/// <summary>
/// What's done to things on a map by hand: moved and turned here, copied, taken out and put in beside it. Each is one step to undo, with everything that goes with it: an npc's home node, a container's
/// look, the IDs of what goes into another chunk and whatever names them. It has no map in it, so whoever calls it says where the ground is (<c>MapGround</c>).
/// </summary>
/// <remarks>What can't be done is a <see cref="ModEditException"/>, worded for whoever tried, and changes nothing.</remarks>
public static partial class MapEdits
{
    private static readonly FieldType Chunk = FieldType.Of(typeof(ChunkRecord));
    private static readonly FieldPath Objects = FieldPath.Root.Field("objects");
    private static readonly RecordSchema.KeyedList Keyed = RecordSchema.Find(typeof(ChunkRecord), "objects")!.Keyed!;

    /// <summary>The fields of a map object that may name one in another chunk. The game looks for what the others name in its own.</summary>
    private static readonly HashSet<string> Afar = ["arrival", "cameraPoint"];

    private static FieldPath PathOf(RecordId id) => Objects.Element(ChunkRecord.KeyOf(id), Keyed);

    // ---- What there is ---------------------------------------------------------------------------------------------------

    /// <summary>What a person would pick for an object: the container for the scene that's its look, and else itself.</summary>
    public static RecordId ThingOf(PluginSet plugins, RecordId id) =>
        ChunkRecord.Find(plugins, id) is SceneObject { Link: { } link } && ChunkRecord.Find(plugins, link) is ContainerObject { Link: { } back } && back == id ? link : id;

    /// <summary>
    /// An object and what goes with it, itself first: a container's look, and the home node of an npc or an encounter that no one else uses, with the nodes they go on to if those are theirs alone too.
    /// </summary>
    public static IReadOnlyList<RecordId> With(PluginSet plugins, RecordId id)
    {
        if (plugins.TryGet<ChunkRecord>(ChunkRecord.ChunkOf(id)) is not { } chunk || chunk.Object(id) is not { } o)
            return [id];
        if (o.Link is { } link && chunk.Object(link) is { } other && other.Link == id && Vector3.Distance(other.Position, o.Position) < 0.5f)
            return [id, link];
        return o is PartyObject { Home: { } home } ? [id, .. NodesOf(chunk, id, home)] : [id];
    }

    /// <summary><see cref="With(PluginSet, RecordId)"/> for several, each once.</summary>
    public static IReadOnlyList<RecordId> With(PluginSet plugins, IEnumerable<RecordId> ids) => [.. ids.SelectMany(i => With(plugins, i)).Distinct()];

    /// <summary>The nodes someone wanders by that are theirs alone.</summary>
    private static List<RecordId> NodesOf(ChunkRecord chunk, RecordId party, RecordId home)
    {
        var all = new List<RecordId>();
        var next = new Queue<RecordId>([home]);
        while (next.TryDequeue(out var id))
        {
            if (all.Contains(id) || chunk.Object(id) is not WanderNodeObject node)
                continue;
            all.Add(id);
            foreach (var n in node.Next)
                next.Enqueue(n);
        }
        return AreTheirs(all) ? all : all.Count > 1 && AreTheirs([home]) ? [home] : [];

        bool AreTheirs(List<RecordId> nodes) => !chunk.Objects.Any(o => chunk.ObjectId(o) is var id && id != party && !nodes.Contains(id)
            && (o is PartyObject p && p.Home is { } h && nodes.Contains(h) || o is WanderNodeObject w && w.Next.Any(nodes.Contains)));
    }

    /// <summary>Whether an object is the mod's own: one it added to another's chunk, or any of a chunk of its own.</summary>
    public static bool IsOwn(string? mod, RecordId id) => mod is not null && (id.Namespace == mod || PositionalLists.IsName(ChunkRecord.KeyOf(id), out var by) && by == mod);

    /// <summary>Why things can't go into another chunk, in words, or null where they can.</summary>
    public static string? Stays(PluginCatalog catalog, string? mod, IReadOnlyCollection<RecordId> moving) => moving.Select(id => Stays(catalog, mod, id, moving)).FirstOrDefault(why => why is not null);

    /// <summary>Why one of those that are moved can't go into another chunk, whatever the rest can.</summary>
    public static string? Stays(PluginCatalog catalog, string? mod, RecordId id, IReadOnlyCollection<RecordId> moving)
    {
        var chunk = ChunkRecord.ChunkOf(id);
        if (!IsOwn(mod, id))
            return $"{Capital(NameOf(catalog, id))} is {OwnerOf(catalog, id)}'s, so it stays in {RecordNames.Of(catalog, chunk)}: whatever names it names the chunk too.";
        foreach (var (from, to) in Ties(catalog.Plugins, chunk).Where(t => t.From == id || t.To == id))
        {
            if (!(moving.Contains(from) && moving.Contains(to)))
                return $"{Capital(NameOf(catalog, id))} works with {NameOf(catalog, from == id ? to : from)}, which has to be in its chunk: pick both to take them over the edge.";
        }
        return null;
    }

    /// <summary>Whose an object is, as a person says it: "the base game", or a plugin.</summary>
    public static string OwnerOf(PluginCatalog catalog, RecordId id) =>
        PositionalLists.IsName(ChunkRecord.KeyOf(id), out var by) ? by : catalog.Plugins.DefinedBy(ChunkRecord.ChunkOf(id)) is { } definer && definer != RecordId.BaseNamespace ? definer : "the base game";

    /// <summary>Which objects of a chunk name which, by the fields that have to name one of their own chunk's.</summary>
    private static IEnumerable<(RecordId From, RecordId To)> Ties(PluginSet plugins, RecordId chunk)
    {
        foreach (var o in plugins.GetJson(chunk)?["objects"] as JsonArray ?? [])
        {
            if (Keyed.KeyOf(o) is not { } key)
                continue;
            foreach (var tie in Ties(ChunkRecord.ObjectId(chunk, key), o!.AsObject()))
                yield return tie;
        }
    }

    private static IEnumerable<(RecordId From, RecordId To)> Ties(RecordId from, JsonObject o) =>
        o.Where(f => !Afar.Contains(f.Key)).SelectMany(f => Named(f.Value, RecordTypes.MapObject)).Where(to => to != from).Select(to => (from, to));

    /// <summary>The records of a type that a value names.</summary>
    private static IEnumerable<RecordId> Named(JsonNode? node, string type) => node switch
    {
        JsonObject o => o.SelectMany(p => Named(p.Value, type)),
        JsonArray a => a.SelectMany(v => Named(v, type)),
        JsonValue v when v.TryGetValue(out string? text) && RecordId.TryParse(text, out var id) && id.Type == type => [id],
        _ => [],
    };

    /// <summary>What to call a thing on a map: who stands there, "chest with Maren's Bow", a door by its label, or what kind of thing it is.</summary>
    public static string NameOf(PluginCatalog catalog, RecordId id)
    {
        switch (ChunkRecord.Find(catalog.Plugins, id))
        {
            case PartyObject party:
                return RecordNames.Of(catalog, party.Entity);
            case ContainerObject container:
                var kind = RecordNames.Of(catalog, container.Kind).ToLowerInvariant();
                return container.Item is { } item ? $"{kind} with {RecordNames.Of(catalog, item)}" : kind;
            case TeleporterObject { Label.Length: > 0 } door:
                return $"door {door.Label}";
            case { } o:
                var (what, key) = (MapObjectKinds.Name(o).ToLowerInvariant(), ChunkRecord.KeyOf(id));
                key = key[(key.IndexOf(':', StringComparison.Ordinal) + 1)..];
                // One that's named for what it is, "light2", is said once.
                var same = ModSession.IdFor(what);
                return key.StartsWith(same, StringComparison.Ordinal) ? $"{what} {key[same.Length..]}".TrimEnd() : $"{what} {key}";
            default:
                return id.ToString();
        }
    }

    /// <summary>Several things as one thing to say: by name, or how many there are, without those that only go along with another.</summary>
    public static string NameOf(PluginCatalog catalog, IReadOnlyCollection<RecordId> ids)
    {
        var things = ids.Select(i => ThingOf(catalog.Plugins, i)).Distinct().ToList();
        var along = things.SelectMany(t => With(catalog.Plugins, t).Skip(1)).ToHashSet();
        if (things.Any(t => !along.Contains(t)))
            things.RemoveAll(along.Contains);
        return things is [var one] ? NameOf(catalog, one) : $"{things.Count} things";
    }

    /// <summary>A text as a sentence starts.</summary>
    public static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>Whether something has a way to face, that turning it changes.</summary>
    public static bool Turns(MapObject? o) => o is SceneObject or ReferencePointObject { Facing: not null } or PartyObject;

    // ---- Moving ----------------------------------------------------------------------------------------------------------

    /// <summary>What <see cref="Move"/> did.</summary>
    /// <param name="Now">What each thing that went into another chunk is called now, by what it was.</param>
    /// <param name="Lost">What won't find something where it is now, in words, or null for nothing.</param>
    public sealed record Moved(SessionChange Change, IReadOnlyDictionary<RecordId, RecordId> Now, string? Lost);

    private sealed record Going(RecordId Id, RecordId Chunk, Vector3 Local, float Turn);

    /// <summary>
    /// Puts things where they're to be, as one step. One of the mod's that's put in another chunk becomes one of that chunk's, with what it's linked to, and everything the mod has that names it follows, its
    /// Lua among it. What can't leave its chunk is refused there (<see cref="Stays(PluginCatalog, string?, IReadOnlyCollection{RecordId})"/>).
    /// </summary>
    /// <param name="to">Where each goes, with those that go with them (<see cref="With(PluginSet, RecordId)"/>).</param>
    /// <param name="what">What the step is called: <c>Move</c>, <c>Turn</c>, <c>Lift</c>.</param>
    public static Moved Move(ModSession session, IReadOnlyDictionary<RecordId, MapPlace> to, string what = "Move")
    {
        var (catalog, plugins, mod) = (session.Catalog, session.Plugins, NeedsMod(session));
        var going = new List<Going>();
        foreach (var group in Linked(to.Keys, to.Keys.Select(ChunkRecord.ChunkOf).Distinct().SelectMany(c => Ties(plugins, c))))
        {
            var from = ChunkPlace.Of(plugins, ChunkRecord.ChunkOf(group[0])) ?? throw new ModEditException($"There's no {ChunkRecord.ChunkOf(group[0])}.");
            var lead = group.FirstOrDefault(i => from.Chunk.Object(i) is PartyObject or ContainerObject, group[0]);
            var set = to[lead].Set ?? from.Set;
            var there = ChunkAt(plugins, set, to[lead].At);
            if (there is null && set.Id != from.Set.Id)
                throw new ModEditException("No chunk is there, so nothing can be.");
            // Some of the game's own are outside every chunk, or in their neighbour's cell: they may be moved about where they are.
            if (there is null || there.Id != from.Chunk.Id && Stays(catalog, mod, group) is not null && ChunkAt(plugins, from.Set, from.Set.Origin(from.Chunk) + from.Chunk.Object(lead)!.Position)?.Id != from.Chunk.Id)
                there = from.Chunk;
            if (there.Id != from.Chunk.Id && Stays(catalog, mod, group) is { } why)
                throw new ModEditException(why);
            foreach (var id in group)
                going.Add(new Going(id, there.Id, to[id].At - set.Origin(there), to[id].Turn));
        }
        var now = new Dictionary<RecordId, RecordId>();
        var lost = LostMarks(catalog, going.Where(g => g.Chunk != ChunkRecord.ChunkOf(g.Id)).Select(g => g.Id));
        var change = session.Edit($"{what} {NameOf(catalog, [.. to.Keys])}", project =>
        {
            var taken = new Dictionary<RecordId, JsonObject>();
            foreach (var chunk in going.GroupBy(g => ChunkRecord.ChunkOf(g.Id)))
            {
                project.Change(chunk.Key, json =>
                {
                    foreach (var g in chunk)
                    {
                        Put(json, g);
                        if (g.Chunk == chunk.Key)
                            continue;
                        taken[g.Id] = (JsonObject)PathOf(g.Id).In(json)!;
                        FormEdits.Remove(json, Chunk, PathOf(g.Id));
                    }
                });
            }
            if (taken.Count > 0)
                TakeOver(project, catalog, [.. going.Where(g => taken.ContainsKey(g.Id))], taken, now);
        });
        return new Moved(change, now, lost);
    }

    /// <summary>That cut-scenes won't find the points that leave a chunk, in words, or null where none do: a script names a point by its mark, and looks for it only in the chunk it's staged in.</summary>
    private static string? LostMarks(PluginCatalog catalog, IEnumerable<RecordId> leaving)
    {
        var marks = leaving.Select(id => (Chunk: ChunkRecord.ChunkOf(id), (ChunkRecord.Find(catalog.Plugins, id) as ReferencePointObject)?.Mark)).Where(p => p.Mark is not null).GroupBy(p => p.Chunk, p => p.Mark)
            .Select(c => $"Cut-scenes staged in {RecordNames.Of(catalog, c.Key)} won't find mark {string.Join(" or ", c.Order())} there any more.").ToList();
        return marks.Count > 0 ? string.Join(" ", marks) : null;
    }

    /// <summary>Adds objects taken out of their chunks to those they're in now, and has whatever names them name them there.</summary>
    private static void TakeOver(ModProject project, PluginCatalog catalog, List<Going> going, Dictionary<RecordId, JsonObject> taken, Dictionary<RecordId, RecordId> now)
    {
        foreach (var chunk in going.GroupBy(l => l.Chunk))
        {
            project.Change(chunk.Key, json =>
            {
                var objects = ObjectsOf(json);
                foreach (var g in chunk)
                {
                    taken[g.Id]["index"] = KeyFor(objects, project.Id, chunk.Key, ChunkRecord.KeyOf(g.Id));
                    objects.Add(taken[g.Id]);
                    now[g.Id] = ChunkRecord.ObjectId(chunk.Key, Keyed.KeyOf(taken[g.Id])!);
                }
            });
        }
        // What names them is all the mod's: no plugin that it's over can know of them.
        var names = now.ToDictionary(n => n.Key.ToString(), n => n.Value.ToString());
        foreach (var record in going.Select(g => g.Chunk).Concat(now.Keys.SelectMany(catalog.PeekReferences).Select(r => r.From)).Distinct().Where(project.Contains).ToList())
            project.Change(record, json => Rename(json, names));
        // All at once, as one may be called now what another was.
        var any = AnyOf(names.Keys);
        foreach (var (file, source) in LuaOf(project).ToList())
        {
            var renamed = any.Replace(source, m => names[m.Value]);
            if (renamed != source)
                project.SetLua(file, renamed);
        }
    }

    /// <summary>A mod's Lua files.</summary>
    private static IEnumerable<(string File, string Source)> LuaOf(ModProject project) =>
        project.Files.Where(f => f.StartsWith($"{LuaFiles.Folder}/", StringComparison.Ordinal)).Select(f => f[(LuaFiles.Folder.Length + 1)..]).Select(f => (f, project.Lua(f) ?? ""));

    /// <summary>Finds IDs in a text: not where one's only the start of a longer one.</summary>
    private static Regex AnyOf(IEnumerable<string> ids) => new($"(?:{string.Join('|', ids.Select(Regex.Escape))})(?![A-Za-z0-9_/:])");

    /// <summary>Has a record name others in place of some it names.</summary>
    private static void Rename(JsonNode node, IReadOnlyDictionary<string, string> names)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var (name, value) in o.ToList())
                {
                    if (value is JsonValue v && v.TryGetValue(out string? text) && names.TryGetValue(text, out var now))
                        o[name] = now;
                    else if (value is not null)
                        Rename(value, names);
                }
                if (o.Any(p => names.ContainsKey(p.Key)))
                {
                    var held = o.ToList();
                    o.Clear();
                    foreach (var (name, value) in held)
                        o[names.GetValueOrDefault(name, name)] = value;
                }
                break;
            case JsonArray a:
                for (var i = 0; i < a.Count; i++)
                {
                    if (a[i] is JsonValue v && v.TryGetValue(out string? text) && names.TryGetValue(text, out var now))
                        a[i] = now;
                    else if (a[i] is { } value)
                        Rename(value, names);
                }
                break;
        }
    }

    /// <summary>Puts an object at its place in its chunk's JSON, turned so far.</summary>
    private static void Put(JsonObject chunk, Going g)
    {
        var path = PathOf(g.Id);
        if (path.In(chunk) is not JsonObject o)
            throw new ModEditException($"There's no {g.Id} any more.");
        var at = Place(g.Local);
        var was = g.Chunk == ChunkRecord.ChunkOf(g.Id) ? o["position"] as JsonArray : null;
        // The original's places are finer than ours are written, so what's only lifted or turned keeps the ones it had.
        for (var i = 0; i < 3 && was is { Count: 3 }; i++)
        {
            if (Math.Abs((double)was[i]! - g.Local[i]) < 0.005)
                at[i] = was[i]!.DeepClone();
        }
        if (was is null || !FieldText.Same(was, at))
        {
            // The cells the original lists it in are those about where it was (docs/formats/maps.md#the-grid-in-the-base-plugin). Without them it's found by its own place, as a mod's object is.
            if (!(was is { Count: 3 } && FieldText.Same(was[0], at[0]) && FieldText.Same(was[2], at[2])))
                FormEdits.Set(chunk, Chunk, path.Field("cells"), null);
            FormEdits.Set(chunk, Chunk, path.Field("position"), at);
        }
        if (g.Turn == 0)
            return;
        if (o["rotation"] is JsonArray { Count: 3 } rotation)
            FormEdits.Set(chunk, Chunk, path.Field("rotation"), Numbers(Turned(Vector(rotation), g.Turn), 4));
        else if (WayOf(o) is { } way)
            FormEdits.Set(chunk, Chunk, path.Field("facing"), Numbers(Vector3.Transform(way, Matrix4x4.CreateRotationY(g.Turn)), 4));
    }

    /// <summary>The way an object's <c>facing</c> has it face: for someone with none, the way the game has them appear. Null for what has no way to face.</summary>
    private static Vector3? WayOf(JsonObject o)
    {
        var way = o["facing"] is JsonArray { Count: 3 } facing ? Vector(facing) : (Vector3?)null;
        return o["type"]?.ToString() is "npc" or "encounter" && way is null or { X: 0, Z: 0 } ? PartyObject.FirstFacing : way;
    }

    /// <summary>A scene object's rotation (<see cref="SceneObject.Rotation"/>) turned further about the vertical.</summary>
    public static Vector3 Turned(Vector3 rotation, float by)
    {
        // Nearly everything only turns about the vertical, and goes on saying so.
        if (rotation is { X: 0, Z: 0 })
            return new Vector3(0, MathF.IEEERemainder(rotation.Y + by, MathF.Tau), 0);
        var m = Matrix4x4.CreateRotationX(rotation.X) * Matrix4x4.CreateRotationY(rotation.Y) * Matrix4x4.CreateRotationZ(rotation.Z) * Matrix4x4.CreateRotationY(by);
        return new Vector3(MathF.Atan2(m.M23, m.M33), MathF.Asin(Math.Clamp(-m.M13, -1, 1)), MathF.Atan2(m.M12, m.M11));
    }

    private static Vector3 Vector(JsonArray a) => new((float)a[0]!, (float)a[1]!, (float)a[2]!);

    /// <summary>A place as it's written: to the hundredth, which is less than anyone sees and what a person would type.</summary>
    private static JsonArray Place(Vector3 at) => Numbers(at, 2);

    // With nothing added, less than nothing that rounds to it would be written -0.
    private static JsonArray Numbers(Vector3 v, int digits) => [.. new[] { v.X, v.Y, v.Z }.Select(n => (JsonNode)(Math.Round((double)n, digits) + 0.0))];

    /// <summary>Things by what they're tied to among them, as those have to be in one chunk.</summary>
    private static List<List<RecordId>> Linked(IEnumerable<RecordId> ids, IEnumerable<(RecordId From, RecordId To)> ties)
    {
        var groups = ids.Select(i => new List<RecordId> { i }).ToList();
        foreach (var (from, to) in ties)
        {
            var (a, b) = (groups.Find(g => g.Contains(from)), groups.Find(g => g.Contains(to)));
            if (a is null || b is null || a == b)
                continue;
            a.AddRange(b);
            groups.Remove(b);
        }
        return groups;
    }

    /// <summary>The chunk a place in a map set is in, or null where there's none.</summary>
    public static ChunkRecord? ChunkAt(PluginSet plugins, MapSetRecord set, Vector3 at) =>
        plugins.ChunkAt(set.Id, (int)MathF.Floor(at.X / set.CellSize), (int)MathF.Floor(at.Z / set.CellSize));

    private static string NeedsMod(ModSession session) => session.Mod?.Id ?? throw new ModEditException("Open a mod, or make one, to change the map.");

    private static JsonArray ObjectsOf(JsonObject chunk)
    {
        if (chunk["objects"] is not JsonArray objects)
            chunk["objects"] = objects = [];
        return objects;
    }

    /// <summary>A key no object of a chunk has: a number in a chunk of the mod's own, and in another's a name in the mod's namespace, the one that's wanted where that's free.</summary>
    private static JsonNode KeyFor(JsonArray objects, string mod, RecordId chunk, string wanted)
    {
        var taken = objects.Select(Keyed.KeyOf).OfType<string>().ToHashSet(StringComparer.Ordinal);
        if (chunk.Namespace == mod)
            return taken.Select(t => int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n + 1 : 0).DefaultIfEmpty(0).Max();
        var name = wanted[(wanted.IndexOf(':', StringComparison.Ordinal) + 1)..];
        if (name.Length == 0 || char.IsAsciiDigit(name[0]))
            name = $"object{name}";
        var stem = name.TrimEnd("0123456789".ToCharArray()).TrimEnd('_');
        for (var n = 2; taken.Contains($"{mod}:{name}"); n++)
            name = string.Create(CultureInfo.InvariantCulture, $"{stem}{n}");
        return $"{mod}:{name}";
    }

    /// <summary>Puts things back where they are without the mod, and facing as they do there, as one step.</summary>
    public static SessionChange PutBack(ModSession session, IReadOnlyCollection<RecordId> ids)
    {
        NeedsMod(session);
        return session.Edit($"Put back {NameOf(session.Catalog, ids)}", mod =>
        {
            foreach (var chunk in ids.GroupBy(ChunkRecord.ChunkOf))
            {
                var beneath = mod.GetJsonBeneath(chunk.Key);
                mod.Change(chunk.Key, json =>
                {
                    foreach (var id in chunk)
                    {
                        if (PathOf(id).In(beneath) is not JsonObject was)
                            continue;
                        foreach (var field in Placing.Where(f => !FieldText.Same(was[f], PathOf(id).Field(f).In(json))))
                            FormEdits.Set(json, Chunk, PathOf(id).Field(field), was[field]);
                    }
                });
            }
        });
    }

    // The fields that moving something changes.
    private static readonly string[] Placing = ["position", "rotation", "facing", "cells"];

    /// <summary>Whether the mod has a thing that isn't its own somewhere else than it is without it, or facing another way.</summary>
    public static bool IsMoved(ModSession session, RecordId id) => session.ChangeTo(ChunkRecord.ChunkOf(id)) is { Kind: ChangeKind.Changed } change
        && change.Fields.Any(f => Placing.Any(p => PluginSet.IsIn(f.Path, PathOf(id).Field(p).Text)));
}
