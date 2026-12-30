using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>Where something's put on a map: a chunk, and a place in its coordinates.</summary>
public sealed record MapSpot(RecordId Chunk, Vector3 At);

// Putting things in: each made whole, with what it can't be without, so that it works in the game as it is. Numbers that no one has picked are the sample mod's or the base game's usual ones.
public static partial class MapEdits
{
    private static readonly FieldType MapObjectType = FieldType.Of(typeof(MapObject));

    /// <summary>The chunk's JSON as a step changes it, with what's put in it.</summary>
    private sealed class Maker(string mod, RecordId chunk, JsonObject json)
    {
        private RecordId Of(JsonNode key) => ChunkRecord.ObjectId(chunk, key.ToString());

        public RecordId Add(string kind, string name, Vector3 at, params (string Field, JsonNode? Value)[] fields)
        {
            var objects = ObjectsOf(json);
            var key = KeyFor(objects, mod, chunk, name);
            var made = (JsonObject)FormEdits.Starting(MapObjectType, kind)!;
            made["index"] = key;
            made["position"] = Place(at);
            objects.Add(made);
            var id = Of(key);
            foreach (var (field, value) in fields)
                FormEdits.Set(json, Chunk, PathOf(id).Field(field), value);
            return id;
        }

        /// <summary>The next number of a chunk of the mod's own is only known once what comes before is in it.</summary>
        public void Link(RecordId from, string field, JsonNode? to) => FormEdits.Set(json, Chunk, PathOf(from).Field(field), to);
    }

    private static RecordId Make(ModSession session, string what, RecordId chunk, Func<Maker, RecordId> make, Action<ModProject>? beside = null)
    {
        var mod = NeedsMod(session);
        RecordId made = default;
        session.Edit(what, project =>
        {
            beside?.Invoke(project);
            project.Change(chunk, json => made = make(new Maker(mod, chunk, json)));
        });
        return made;
    }

    private static JsonNode Text(RecordId id) => JsonValue.Create(id.ToString());

    private static string BodyOf(ModSession session, RecordId who)
    {
        var name = RecordNames.Of(session.Catalog, who);
        return session.Plugins.TryGet<DbRecord>(who)?.Body is not null ? name : throw new ModEditException($"{name} has no body yet, so nobody would be there: give them a model first.");
    }

    /// <summary>Someone to talk to, with a home node of their own that they keep close to. What they say is what they can't do without.</summary>
    /// <param name="script">Their conversation, there already or to be made with them.</param>
    public static RecordId Person(ModSession session, MapSpot spot, RecordId who, LinkPick script)
    {
        var name = BodyOf(session, who);
        var said = script.Name is { } title ? session.Starting(script.Id, script.From, title) : null;
        return Make(session, $"Place {name}", spot.Chunk, make =>
        {
            var person = make.Add("npc", RecordNames.KeyOf(session.Catalog, who), spot.At, ("radius", 4), ("entity", Text(who)), ("flags", "Walks"), ("script", Text(script.Id)));
            var post = make.Add("wanderNode", "post", spot.At, ("wanderRadius", 1), ("scatter", 1), ("wait", 240), ("flags", "Move"));
            make.Link(post, "next", new JsonArray(Text(post)));
            make.Link(person, "home", Text(post));
            return person;
        }, said is null ? null : mod => mod.Set(script.Id, said));
    }

    /// <summary>Someone who fights: an encounter of one, who wanders about where they're put, hunts the player there, and is gone once beaten.</summary>
    public static RecordId Enemy(ModSession session, MapSpot spot, RecordId who)
    {
        var name = BodyOf(session, who);
        if (session.Plugins.TryGet<EntityRecord>(who)?.Sheet is null)
            throw new ModEditException($"{name} has no character sheet, so they can't fight.");
        var key = RecordNames.KeyOf(session.Catalog, who);
        var beaten = Flag(session, NeedsMod(session), $"{key} beaten", $"Beat the {name} in {RecordNames.Of(session.Catalog, spot.Chunk)}", []);
        return Make(session, $"Place {name}", spot.Chunk, make =>
        {
            var enemy = make.Add("encounter", key, spot.At, ("radius", 15), ("used", new JsonObject { ["flag"] = beaten["id"]!.ToString() }), ("entity", Text(who)), ("flags", "Walks"), ("hunts", true),
                ("enemies", new JsonArray(new JsonObject { ["entity"] = who.ToString(), ["min"] = 1, ["max"] = 1 })), ("minSize", 1), ("maxSize", 1));
            var post = make.Add("wanderNode", "post", spot.At, ("wanderRadius", 2), ("scatter", 1), ("wait", 60), ("flags", "Move"));
            make.Link(post, "next", new JsonArray(Text(post)));
            make.Link(enemy, "home", Text(post));
            return enemy;
        }, mod => mod.Set(IdOf(beaten), beaten));
    }

    private static RecordId IdOf(JsonObject record) => RecordId.Parse((string)record["id"]!);

    /// <summary>
    /// A container of a kind, with the look the base game gives that kind, and a flag for its having been opened. A source, herbs or gems, is gathered and never opened: as the base game's are, it and its look
    /// are there until the flag that using it sets.
    /// </summary>
    /// <param name="holds">An item it has in it, or a loot table it rolls, or null to leave it empty for now.</param>
    public static RecordId Container(ModSession session, MapSpot spot, RecordId kind, RecordId? holds = null)
    {
        var (catalog, name) = (session.Catalog, RecordNames.Of(session.Catalog, kind).ToLowerInvariant());
        var what = holds is { } inside ? $"{name} with {RecordNames.Of(catalog, inside)}" : name;
        var key = ModSession.IdFor(name);
        var isSource = session.Plugins.TryGet<ContainerKindRecord>(kind)?.Harvest is not null;
        var done = isSource ? "Gathered" : "Opened";
        var flag = Flag(session, NeedsMod(session), $"{key} {done}", $"{done} the {(holds is null ? $"{name} in {RecordNames.Of(catalog, spot.Chunk)}" : what)}", []);
        var look = LookOf(session.Plugins, kind, holds);
        return Make(session, $"Place {what}", spot.Chunk, make =>
        {
            var container = make.Add("container", key, spot.At, ("radius", 10), ("kind", Text(kind)), ("reach", 2),
                ("item", holds is { Type: RecordTypes.Item } item && !isSource ? Text(item) : null), ("loot", holds is { Type: RecordTypes.Loot } loot ? Text(loot) : null), ("gold", isSource ? 1 : 0));
            var seen = make.Add("scene", $"{key}_look", spot.At, [.. look.Select(f => (f.Key, f.Value?.DeepClone())), ("link", Text(container))]);
            make.Link(container, "link", Text(seen));
            var id = flag["id"]!.ToString();
            if (isSource)
            {
                make.Link(container, "used", new JsonObject { ["flag"] = id });
                foreach (var part in new[] { container, seen })
                    make.Link(part, "visible", new JsonObject { ["flag"] = id, ["inverted"] = true });
            }
            else
            {
                make.Link(container, "opened", id);
            }
            return container;
        }, mod => mod.Set(IdOf(flag), flag));
    }

    /// <summary>
    /// A model standing there, drawn as the base game draws the same one, if it does. A scene of a mod's own blocks the way (<see cref="SceneObject.Blocks"/>) if any face of it can. The base game's models
    /// have their collision in the chunks they stand in, and an actor's may move.
    /// </summary>
    public static RecordId Scenery(ModSession session, MapSpot spot, RecordId model)
    {
        var usual = Usual(session.Plugins, "scene", o => (o["models"] as JsonArray)?[0]?["model"]?.ToString() == model.ToString() && o["link"] is null, "models", "radius", "flags", "tint")
            ?? new JsonObject { ["radius"] = 50, ["models"] = new JsonArray(new JsonObject { ["model"] = model.ToString(), ["drawDistance"] = 50 }), ["flags"] = "Solid" };
        if (model is { Type: RecordTypes.Scene, Namespace: not RecordId.BaseNamespace } && SolidShape.Of(SolidShape.FileOf(session.Plugins, model), made: false).Count > 0)
            usual["blocks"] = true;
        return Make(session, $"Place {RecordNames.Of(session.Catalog, model)}", spot.Chunk, make =>
            make.Add("scene", RecordNames.Given(session.Catalog, model) is { } name ? ModSession.IdFor(name) : "scene", spot.At, [.. usual.Select(f => (f.Key, f.Value?.DeepClone()))]));
    }

    /// <summary>A door and where it leads: beside it for now, to be moved or cut and pasted to wherever that is, which the door follows.</summary>
    /// <param name="arrival">Where whoever goes through comes out, in the chunk.</param>
    /// <param name="facing">The way they face.</param>
    /// <returns>The door and the point it leads to.</returns>
    public static (RecordId Door, RecordId Arrival) Door(ModSession session, MapSpot spot, Vector3 arrival, Vector3 facing)
    {
        RecordId to = default;
        var door = Make(session, "Place a door", spot.Chunk, make =>
        {
            to = make.Add("referencePoint", "arrival", arrival, ("radius", 2), ("facing", Numbers(facing, 4)));
            return make.Add("teleporter", "door", spot.At, ("radius", 2), ("arrival", Text(to)));
        });
        return (door, to);
    }

    /// <summary>The other kinds of thing that can be put on a map by themselves, and the type of record each can't be without, or null for none.</summary>
    public static readonly IReadOnlyList<(string Kind, string Name, string? Needs)> Others =
    [
        ("light", "Light", null), ("sound", "Sound", RecordTypes.Sequence), ("savePoint", "Save point", null), ("tripwire", "Tripwire that sets a flag", RecordTypes.Flag),
        ("script", "Spot that starts a script", RecordTypes.Script), ("referencePoint", "Reference point", null), ("wanderNode", "Wander node", null),
        ("opening", "Opening in a wall", null),
    ];

    /// <summary>One of <see cref="Others"/>, with the record it needs, there already or to be made with it.</summary>
    public static RecordId Other(ModSession session, MapSpot spot, string kind, LinkPick? needs = null)
    {
        var (_, name, type) = Others.Single(o => o.Kind == kind);
        if (type is not null && needs?.Id.Type != type)
            throw new ModEditException($"{name} needs {FieldWords.A(FieldWords.TypeName(type))}.");
        // A cut-scene's needs a stage too, or it would never play.
        if (kind == "script" && needs is { Name: null, Id: var played } && session.Plugins.TryGet<ScriptRecord>(played) is { Mode: ScriptMode.Cutscene })
            return CutScene(session, spot, played);
        var made = needs is { Name: { } title } pick ? session.Starting(pick.Id, pick.From, title) : null;
        var link = needs is { } n ? Text(n.Id) : null;
        IEnumerable<(string, JsonNode?)> fields = kind switch
        {
            "light" => Usual(session.Plugins, kind, _ => true, "radius", "from", "to", "kind", "period", "occludable")?.Select(f => (f.Key, f.Value?.DeepClone())) ?? [("radius", 5)],
            "sound" => (Usual(session.Plugins, kind, o => o["sound"]?.ToString() == needs!.Value.Id.ToString(), "radius", "volume", "minWait", "maxWait", "flags")
                ?? new JsonObject { ["radius"] = 30, ["volume"] = 1, ["flags"] = "Loop" }).Select(f => (f.Key, f.Value?.DeepClone())).Append(("sound", link)),
            "tripwire" => [("radius", 3), ("tangible", true), ("does", new JsonObject { ["type"] = "setFlag", ["flag"] = link })],
            "script" => [("radius", 2), ("plays", link)],
            "referencePoint" => [("radius", 2), ("facing", new JsonArray(0, 0, 1))],
            "opening" => [("size", new JsonArray(2, 3, 2)), ("hides", true)],
            "wanderNode" => [("wanderRadius", 1), ("scatter", 1), ("wait", 240), ("flags", "Move")],
            _ => [("radius", 2)],
        };
        return Make(session, $"Place {FieldWords.A(name.ToLowerInvariant())}", spot.Chunk, make =>
        {
            var id = make.Add(kind, kind == "wanderNode" ? "post" : ModSession.IdFor(MapObjectKinds.Name(kind)), spot.At, [.. fields]);
            if (kind == "wanderNode")
                make.Link(id, "next", new JsonArray(Text(id)));
            return id;
        }, made is null ? null : mod => mod.Set(needs!.Value.Id, made));
    }

    /// <summary>
    /// Has a cut-scene start at a spot, staged in the chunk that's in, as the player walks up to it: once, as the base game's all do by a flag. That's the script's <c>done</c>, which is made if it has none.
    /// </summary>
    public static RecordId CutScene(ModSession session, MapSpot spot, RecordId script)
    {
        var (mod, name) = (NeedsMod(session), RecordNames.Of(session.Catalog, script));
        if (session.Plugins.TryGet<ScriptRecord>(script) is not { Mode: ScriptMode.Cutscene } record)
            throw new ModEditException($"{name} isn't a cut-scene, so it has no stage.");
        var made = record.Done is null ? Flag(session, mod, $"{name} seen", $"Saw {name}", []) : null;
        var done = record.Done ?? IdOf(made!);
        return Make(session, $"Have {name} start in {RecordNames.Of(session.Catalog, spot.Chunk)}", spot.Chunk, make =>
            make.Add("script", RecordNames.KeyOf(session.Catalog, script), spot.At, ("radius", 4), ("tangible", true), ("enabled", new JsonObject { ["flag"] = done.ToString(), ["inverted"] = true }),
                ("plays", Text(script)), ("stage", Text(spot.Chunk))), made is null ? null : project =>
        {
            project.Set(done, made);
            project.Change(script, json => json["done"] = done.ToString());
        });
    }

    /// <summary>
    /// A wander node that someone goes on to from another, or from the home of an npc or an encounter, laid into the way they go: it leads on to where that one led, and that one to it alone. One that
    /// only led back to itself makes a round of two, so a round is laid out by adding each node after the last. They don't stop at it till it's given a wait or an errand, as most are corners.
    /// </summary>
    public static RecordId GoOn(ModSession session, MapSpot spot, RecordId from)
    {
        var plugins = session.Plugins;
        var node = ChunkRecord.Find(plugins, from) is PartyObject { Home: { } home } ? home : from;
        if (ChunkRecord.Find(plugins, node) is not WanderNodeObject last)
            throw new ModEditException($"{Capital(NameOf(session.Catalog, from))} is neither a wander node nor someone with one for a home, so nobody goes on from there.");
        if (ChunkRecord.ChunkOf(node) != spot.Chunk)
            throw new ModEditException("People go from node to node in the chunk they're in, and that's in another.");
        return Make(session, "Place where they go next", spot.Chunk, make =>
        {
            var id = make.Add("wanderNode", "post", spot.At, ("wanderRadius", 0.5), ("scatter", 0), ("wait", 0), ("flags", "Move"));
            RecordId[] on = last.Next.Count == 0 ? [node] : [.. last.Next];
            make.Link(id, "next", new JsonArray([.. on.Select(Text)]));
            if (on.Length > 1 && last.Chance != 0)
                make.Link(id, "chance", JsonValue.Create(last.Chance));
            make.Link(node, "next", new JsonArray(Text(id)));
            return id;
        });
    }

    // ---- As the base game has them ---------------------------------------------------------------------------------------

    /// <summary>What a container of a kind looks like in the base game: for a loose item, as that item does lying about.</summary>
    private static JsonObject LookOf(PluginSet plugins, RecordId kind, RecordId? holds)
    {
        string[] fields = ["radius", "models", "tint", "flags", "opened", "destroyed"];
        var of = BaseObjects(plugins);
        // A container's link leads to its look.
        var looks = of.ToDictionary(o => o.Id);
        HashSet<RecordId> Of(Func<JsonObject, bool> which) => [.. of.Where(o => o.Json["type"]?.ToString() == "container" && o.Json["kind"]?.ToString() == kind.ToString() && which(o.Json))
            .Select(o => RecordId.TryParse(o.Json["link"]?.ToString(), out var look) ? look : default).Where(looks.ContainsKey)];
        var its = holds is { } item && plugins.TryGet<ContainerKindRecord>(kind) is { Stays: false } ? Of(o => o["item"]?.ToString() == item.ToString()) : [];
        if (its.Count == 0)
            its = Of(_ => true);
        return Commonest(its.Select(i => looks[i].Json), fields) ?? new JsonObject { ["radius"] = 30, ["flags"] = "Solid" };
    }

    /// <summary>The fields that most of the base game's objects of a kind have in common, or null where it has none.</summary>
    private static JsonObject? Usual(PluginSet plugins, string kind, Func<JsonObject, bool> which, params string[] fields) =>
        Commonest(BaseObjects(plugins).Where(o => o.Json["type"]?.ToString() == kind && which(o.Json)).Select(o => o.Json), fields);

    private static JsonObject? Commonest(IEnumerable<JsonObject> objects, string[] fields) =>
        objects.Select(o => new JsonObject(fields.Where(f => o[f] is not null).Select(f => new KeyValuePair<string, JsonNode?>(f, o[f]!.DeepClone()))))
            .GroupBy(o => o.ToJsonString()).MaxBy(g => g.Count())?.First();

    private static readonly ConditionalWeakTable<PluginSet, IReadOnlyList<(RecordId Id, JsonObject Json)>> BaseMaps = [];

    /// <summary>Every map object of the plugins beneath the mod. Reading them all takes a second the first time, unless the whole check has.</summary>
    private static IReadOnlyList<(RecordId Id, JsonObject Json)> BaseObjects(PluginSet plugins) => BaseMaps.GetValue(plugins.Below ?? plugins, static beneath =>
        [.. beneath.IdsOf(RecordTypes.Chunk).SelectMany(c => (beneath.GetJson(c)?["objects"] as JsonArray ?? []).OfType<JsonObject>().Where(o => Keyed.KeyOf(o) is not null).Select(o => (ChunkRecord.ObjectId(c, Keyed.KeyOf(o)!), o)))]);

    // ---- A container's look ----------------------------------------------------------------------------------------------

    /// <summary>Whether a container of the mod's comes and goes by a flag that its look doesn't, so that the one's there without the other.</summary>
    public static bool LookIsLeft(PluginSet plugins, string? mod, RecordId id) =>
        IsOwn(mod, id) && ChunkRecord.Find(plugins, id) is ContainerObject { Link: { } link } container && ChunkRecord.Find(plugins, link) is SceneObject look && look.Visible != container.Visible;

    /// <summary>Has a container's look come and go with it, as one step.</summary>
    public static SessionChange GateLook(ModSession session, RecordId id)
    {
        if (ChunkRecord.Find(session.Plugins, id)?.Link is not { } look)
            throw new ModEditException($"{Capital(NameOf(session.Catalog, id))} has no look.");
        return session.Edit($"Have the look of {NameOf(session.Catalog, id)} come and go with it", mod => mod.Change(ChunkRecord.ChunkOf(id), json =>
            FormEdits.Set(json, Chunk, PathOf(look).Field("visible"), PathOf(id).Field("visible").In(json))));
    }
}
