using HBHT.Core.Characters;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Trek;

/// <summary>How a camp went.</summary>
public enum CampOutcome
{
    /// <summary>The terrain allows no camping.</summary>
    Refused,
    /// <summary>The party was ambushed: no heal and no time passing. Trek fades out into the battle (<see cref="TrekLoop.CueBattle"/>).</summary>
    Ambushed,
    /// <summary>The party healed and a camp scene started; eight hours pass when it ends.</summary>
    Camped,
}

/// <summary>Camping's ambush (<c>get_ranger_camping_bool</c>, <c>0x800788cc</c> in 1.0). See <see cref="CampingRecord"/>.</summary>
public static class Camping
{
    /// <summary>How likely an ambush is on a chunk's terrain (<see cref="TerrainRecord.Camp"/>), 0 where the party can't camp, as away from any chunk.</summary>
    public static float Factor(PluginSet plugins, RecordId? chunk) =>
        chunk is { } at && plugins.TryGet<ChunkRecord>(at) is { } record && plugins.TryGet<TerrainRecord>(record.Terrain) is { } terrain
            ? terrain.Camp : 0;

    /// <summary>Whether the party can camp in a chunk, which the World tab asks and a camp does (<see cref="TrekLoop.Camp"/>).</summary>
    public static bool Allowed(PluginSet plugins, RecordId? chunk) => Factor(plugins, chunk) > 0;

    /// <summary>
    /// The ambush's chance in percent on a terrain with this factor: trunc((15 − r) × 1/15 × factor) in single precision,
    /// where r is the party's best modified level in the camping record's skill, Ranger (<c>GetMostSkilledMember</c>), 0 if it's 0
    /// or less, at most 10. A skill no plugin has counts 0.
    /// </summary>
    public static int AmbushChance(CampingRecord rules, float factor, Party party)
    {
        var level = SkillId.TryOf(rules.Skill) is { } skill ? party.MostSkilled(skill)?.Skills.Modified(skill) ?? 0 : 0;
        var r = Math.Clamp(level, 0, rules.SkillCap);
        var chance = (rules.AmbushBase - r) * rules.AmbushScale * factor;
        return (ushort)chance;
    }

    /// <summary>Whether a camp is ambushed: only while the camping record's flag holds, then d100 against the chance.</summary>
    public static bool Ambushed(CampingRecord rules, float factor, Party party, Func<RecordId, bool> isSet, IRandom random) =>
        isSet(rules.Ambushes) && random.RollD(1, 100) <= AmbushChance(rules, factor, party);
}
