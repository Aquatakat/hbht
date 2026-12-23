using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>Who does a wander node's errand (<see cref="WanderNodeObject.Errand"/>, docs/systems/wanderers.md#errands), what they can play, and what in it won't come out as it may be meant.</summary>
public static class Errands
{
    /// <summary>The nodes someone goes by from their home on, that first.</summary>
    public static IReadOnlyList<WanderNodeObject> Round(ChunkRecord chunk, PartyObject who)
    {
        var all = new List<WanderNodeObject>();
        if (who.Home is { } home && chunk.Object(home) is WanderNodeObject first)
            all.Add(first);
        for (var i = 0; i < all.Count; i++)
            all.AddRange(all[i].Next.Select(chunk.Object).OfType<WanderNodeObject>().Where(n => !all.Contains(n)).Distinct().ToList());
        return all;
    }

    /// <summary>Everyone who comes to a node.</summary>
    public static IReadOnlyList<PartyObject> WhoComes(ChunkRecord chunk, WanderNodeObject node) =>
        [.. chunk.Objects.OfType<PartyObject>().Where(p => p is not NpcObject { Pose: not null } && Round(chunk, p).Contains(node))];

    /// <summary>The requests that anyone who comes to a node has an animation for, or null where no one does, or their models aren't known.</summary>
    public static IReadOnlyList<RecordId>? Playable(PluginSet plugins, ChunkRecord chunk, WanderNodeObject node)
    {
        var has = WhoComes(chunk, node).Select(p => p.Entity).Distinct().Select(e => Poses.For(plugins, e)).OfType<IReadOnlyList<RecordId>>().ToList();
        return has.Count == 0 ? null : [.. has.SelectMany(r => r).Distinct().OrderBy(r => r, PluginCatalog.InOrder)];
    }

    private const string Holds = "The woman in blue, aidyn:actor/0x279C, has one, and so do the town guards and everyone who fights with a weapon.";

    /// <summary>What of a chunk's errands won't be done, or may not come round right.</summary>
    internal static IEnumerable<ModNote> Notes(PluginCatalog catalog, ChunkRecord chunk)
    {
        var plugins = catalog.Plugins;
        foreach (var node in chunk.Objects.OfType<WanderNodeObject>().Where(n => n.Errand is { Count: > 0 }))
        {
            var who = WhoComes(chunk, node);
            if (who.Count == 0)
                yield return Note(node, "errand", "Nobody comes here, so nobody does it: have it be someone's home, or one of the nodes that follow from it.");
            foreach (var (i, op) in node.Errand!.Index())
            {
                var at = $"errand[{i}]";
                switch (op)
                {
                    case ScriptOp.ActorFace face when !chunk.Objects.OfType<ReferencePointObject>().Any(p => p.Mark == face.Mark):
                        yield return Note(node, $"{at}.mark", $"No reference point in this chunk has the mark {face.Mark}, so nobody turns.");
                        break;
                    case ScriptOp.ActorHold hold when plugins.TryGet<ItemRecord>(hold.Item) is { Model: null }:
                        yield return Note(node, $"{at}.item", $"{RecordNames.Of(catalog, hold.Item)} has no model, so nothing's seen in their hand: give it one.");
                        break;
                    case ScriptOp.ActorHold:
                        foreach (var entity in who.Select(p => p.Entity).Distinct().Where(e => !HasHand(plugins, e)))
                            yield return Note(node, at, $"{RecordNames.Of(catalog, entity)}'s model has no hand to hold anything in, as most townsfolk's haven't, so nothing's seen in it. {Holds}");
                        break;
                    case ScriptOp.ActorAnimate animate:
                        foreach (var entity in who.Select(p => p.Entity).Distinct())
                        {
                            if (Poses.For(plugins, entity) is { } has && !has.Contains(animate.Request))
                                yield return Note(node, $"{at}.request", $"{RecordNames.Of(catalog, entity)}'s model has no {RecordNames.Of(catalog, animate.Request)}, so they go straight on. "
                                    + $"It has {string.Join(", ", has.Select(r => RecordNames.Of(catalog, r)))}.");
                        }
                        break;
                }
            }
        }
        foreach (var party in chunk.Objects.OfType<PartyObject>().Where(p => p is not NpcObject { Pose: not null }))
        {
            var round = Round(chunk, party);
            if (round.Count > 0 && round.Any(n => n.Errand?.Any(o => o is ScriptOp.ActorHold) == true) && round[0].Errand?.Any(o => o is ScriptOp.ActorHold or ScriptOp.ActorPutAway) != true)
                yield return Note(round[0], "errand", $"{RecordNames.Of(catalog, party.Entity)} takes something up on their round, and is back here with empty hands each time the area loads. "
                    + "Say here what they set out with, or that they put it away, so that every round is the same.");
        }

        static bool HasHand(PluginSet plugins, RecordId entity) => plugins.TryGet<DbRecord>(entity)?.Body is not { } body || plugins.TryGet<ActorRecord>(body.Actor) is not { } actor
            || SceneJoints.For(plugins, actor.Scene) is not { } joints || joints.HasHand;

        ModNote Note(WanderNodeObject node, string field, string says) => new(chunk.Id, $"objects[{ChunkRecord.KeyOf(chunk.ObjectId(node))}].{field}", says);
    }
}
