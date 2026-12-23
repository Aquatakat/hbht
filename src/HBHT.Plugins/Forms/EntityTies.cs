using System.Globalization;
using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>A conversation someone has, and what it opens.</summary>
public sealed record Conversation(RecordId Script, bool OpensShop, bool OpensTraining);

/// <summary>
/// What hangs on an entity in other records: the shop they keep, the conversations they have, and where they stand. Who keeps the shop or does the training that a conversation opens is whoever the
/// player is talking to, so it's by the npc with the conversation that they're found, and by the op's own keeper only in one that no npc has.
/// </summary>
/// <param name="Shop">The shop they keep, or null.</param>
/// <param name="Conversations">What they say to the player who talks to them, as an npc, then the others that they speak in, in the order of the list of records.</param>
/// <param name="Own">How many of those, the first of them, are theirs as an npc.</param>
/// <param name="Places">The npcs and encounters that are them, or have them among the enemies, as map objects.</param>
public sealed record EntityTies(RecordId? Shop, IReadOnlyList<Conversation> Conversations, int Own, IReadOnlyList<RecordId> Places)
{
    /// <summary>Whether something opens the shop they keep.</summary>
    public bool OpensShop => Conversations.Any(c => c.OpensShop);

    public bool OpensTraining => Conversations.Any(c => c.OpensTraining);

    public static EntityTies Of(PluginCatalog catalog, RecordId entity)
    {
        var plugins = catalog.Plugins;
        var (places, own, others) = (new List<RecordId>(), new List<RecordId>(), new List<(RecordId Script, bool IsKeeper, bool IsTrainer)>());
        foreach (var from in catalog.ReferencesTo(entity).GroupBy(r => r.From))
        {
            if (from.Key.Type == RecordTypes.Script)
            {
                others.Add((from.Key, from.Any(r => r.Path.EndsWith(".keeper", StringComparison.Ordinal)), from.Any(r => r.Path.EndsWith(".trainer", StringComparison.Ordinal))));
                continue;
            }
            if (from.Key.Type != RecordTypes.Chunk || plugins.GetJson(from.Key)?["objects"] is not JsonArray objects)
                continue;
            foreach (var at in from.Select(r => Place(r.Path)).OfType<int>().Distinct().Where(i => i < objects.Count))
            {
                if (RecordSchema.Find(typeof(ChunkRecord), "objects")!.Keyed!.KeyOf(objects[at]) is not { } key)
                    continue;
                places.Add(ChunkRecord.ObjectId(from.Key, key));
                if (objects[at]?["entity"]?.ToString() == entity.ToString() && RecordId.TryParse(objects[at]?["script"]?.ToString(), out var script) && !own.Contains(script))
                    own.Add(script);
            }
        }
        // Their farewell has them by whom it's about, so it needn't name them.
        if (plugins.PeekString(entity, "farewell") is { } asked && RecordId.TryParse(asked, out var farewell) && !own.Contains(farewell) && !others.Exists(o => o.Script == farewell))
            others.Add((farewell, false, false));
        // What they only speak in is a cut-scene or someone else's conversation.
        return new EntityTies(plugins.ShopOf(entity)?.Id,
        [
            .. own.Select(s => new Conversation(s, Has(plugins, s, "shop.open"), Has(plugins, s, "training.open"))),
            .. others.Where(o => !own.Contains(o.Script)).Select(o => new Conversation(o.Script, o.IsKeeper && !IsAnNpcs(catalog, o.Script), o.IsTrainer && !IsAnNpcs(catalog, o.Script))),
        ], own.Count, places);
    }

    // The place in "objects[12].entity".
    private static int? Place(string path) => path.StartsWith("objects[", StringComparison.Ordinal) && int.TryParse(path["objects[".Length..path.IndexOf(']', StringComparison.Ordinal)], NumberStyles.None, CultureInfo.InvariantCulture, out var i) ? i : null;

    private static bool Has(PluginSet plugins, RecordId script, string op) =>
        (plugins.GetJson(script)?["nodes"] as JsonArray)?.Any(n => n?["effect"]?["op"]?.ToString() == op) == true;

    private static bool IsAnNpcs(PluginCatalog catalog, RecordId script) => catalog.PeekReferences(script).Any(r => r.From.Type == RecordTypes.Chunk && r.Path.EndsWith("].script", StringComparison.Ordinal));

    /// <summary>Makes a shop for someone who keeps none, with nothing in it yet, as one step, and returns what it's called.</summary>
    public static RecordId MakeShop(ModSession session, RecordId keeper)
    {
        var name = RecordNames.Of(session.Catalog, keeper);
        if (session.Plugins.ShopOf(keeper) is { } has)
            throw new ModEditException($"{name} keeps {has.Id} already, and a keeper runs one shop.");
        var mod = session.Mod?.Id ?? throw new ModEditException("Open a mod, or make one, to add a shop to it.");
        var id = RecordId.Parse($"{mod}:{RecordTypes.Shop}/{(RecordNames.KeyFor(session.Plugins, mod, RecordTypes.Shop, name) is { Length: > 0 } key ? key : RecordNames.KeyFor(session.Plugins, mod, RecordTypes.Shop, "shop"))}");
        session.Edit($"Give {name} a shop", m => m.Set(id, new JsonObject { ["id"] = id.ToString(), ["shopkeeper"] = keeper.ToString() }));
        return id;
    }
}
