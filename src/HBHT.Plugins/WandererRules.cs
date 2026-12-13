using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// What a wanderers record asks of its fields together (docs/systems/wanderers.md#wandering-noticing-and-chasing), and what an npc or encounter that plays by one asks: requests,
/// a skill and a stat where they're named, a sneak the core can work out, a wait the wanderer's timer
/// holds, and a wanderers record where one is named or, where none is, the default.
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
        var unnamed = false;
        foreach (var party in chunk.Objects.OfType<PartyObject>())
        {
            if (party.Wanderers is not { } named)
            {
                unnamed = true;
                continue;
            }
            if (named.Type != RecordTypes.Wanderers)
                yield return ($"objects[{party.Index}].wanderers", $"{named} isn't a wanderers record.");
            else if (set.TryGet<WanderersRecord>(named) is null)
                yield return ($"objects[{party.Index}].wanderers", $"There's no {named} in any plugin.");
        }
        if (unnamed && set.TryGet<WanderersRecord>(WanderersRecord.Default) is null)
            yield return ("objects", $"Its npcs and encounters that name no wanderers play by {WanderersRecord.Default}, which no plugin has.");
    }

    private static IEnumerable<(string, string)> Wanderers(WanderersRecord w)
    {
        var notice = w.Notice;
        if (notice.Stat is { } stat && stat.Type != RecordTypes.Stat)
            yield return ("notice.stat", "A wanderer's perception is the base of a stat, or its entity's own with none.");
        for (var i = 0; i < notice.Ranges.Count; i++)
        {
            if (notice.Ranges[i].Request.Type != RecordTypes.Request)
                yield return ($"notice.ranges[{i}].request", "A range is for what the player asks his body for: a request.");
        }
        if (w.Sneak.Skill.Type is not (RecordTypes.Skill or RecordTypes.WeaponSkill))
            yield return ("sneak.skill", "The party hides by a skill.");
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
