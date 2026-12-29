using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// What a wanderers record asks of its fields together (docs/systems/wanderers.md#wandering-noticing-and-chasing), and what an npc or encounter that plays by one asks: requests,
/// a skill and a stat where they're named, a sneak the core can work out, a wait the wanderer's timer
/// holds, and a wanderers record where one is named or, where none is, the default. And of a wander node's errand, that whoever comes there can do what it says.
/// </summary>
internal static class WandererRules
{
    /// <summary>The longest a wanderer can stand: its timer is 16 bits, which it reads as signed.</summary>
    private const int MostStands = short.MaxValue;

    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set) => record switch
    {
        WanderersRecord wanderers => Wanderers(wanderers),
        ChunkRecord chunk => Chunk(chunk, set),
        _ => [],
    };

    private static IEnumerable<(string, string)> Chunk(ChunkRecord chunk, PluginSet set)
    {
        foreach (var node in chunk.Objects.OfType<WanderNodeObject>())
        {
            foreach (var (i, op) in (node.Errand ?? []).Index())
            {
                foreach (var problem in Errand(op))
                    yield return ($"objects[{ChunkRecord.KeyOf(chunk.ObjectId(node))}].errand[{i}]", problem);
            }
        }
        var unnamed = false;
        foreach (var party in chunk.Objects.OfType<PartyObject>())
        {
            if (party.Wanderers is null)
                unnamed = true;
        }
        if (unnamed && set.TryGet<WanderersRecord>(WanderersRecord.Default) is null)
            yield return ("objects", $"Its npcs and encounters that name no wanderers play by {WanderersRecord.Default}, which no plugin has.");
    }

    /// <summary>What's wrong with an op of a node's errand (docs/systems/wanderers.md#errands).</summary>
    private static IEnumerable<string> Errand(ScriptOp op)
    {
        if (op.Use == OpUse.None)
            yield return "An errand has an op this build doesn't know, which does nothing.";
        else if ((op.Use & OpUse.Errand) == 0)
            yield return $"{op.Name} can't run in an errand. Whoever comes to a node can turn (actor.face), play an animation (actor.animate), take something up and put it away (actor.hold, actor.putAway), "
                + "wait (script.wait), make a sound (sound.play), set and clear flags (flag.set, flag.clear) and have the map go by them again (world.regate). Give anything else to a script, or a trigger.";
        var who = op switch
        {
            ScriptOp.ActorFace face => face.Entity,
            ScriptOp.ActorAnimate animate => animate.Entity,
            ScriptOp.ActorHold hold => hold.Entity,
            ScriptOp.ActorPutAway away => away.Entity,
            _ => Who.Subject,
        };
        if (who != Who.Subject)
            yield return $"An errand is done by whoever comes to the node, {Who.Subject}, and not by {who}.";
        if (op is ScriptOp.ScriptWait { Ticks: < 0 })
            yield return "A wait is 0 ticks or more.";
        if (op is ScriptOp.ActorHold { Scale: <= 0 })
            yield return ScriptOp.ActorHold.NoSize;
    }

    private static IEnumerable<(string, string)> Wanderers(WanderersRecord w)
    {
        var notice = w.Notice;
        if (w.Sneak.Full <= 0)
            yield return ("sneak.full", "The level that hides the party as much as it can is above 0.");
        if (w.Chase.Stands is < 0 or > MostStands)
            yield return ("chase.stands", $"A wanderer's timer holds 0 to {MostStands} ticks.");
        if (w.Chase.Within < 0 || w.Chase.Ambush < 0)
            yield return ("chase", "How near a hunter runs and ambushes isn't below 0.");
        if (w.Chase.Sight is { Radius: < 0 })
            yield return ("chase.sight.radius", "The ambush's sight sweeps a sphere whose radius isn't below 0.");
        if (w.Face < 0)
            yield return ("face", "How near a wanderer faces the player isn't below 0.");
    }
}
