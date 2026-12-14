namespace HBHT.Plugins.Records;

/// <summary>
/// How camping goes (<c>aidyn:camping/0</c>, the only one): the ambush, the heal and the Campsite. The camp scenes are the triggers'
/// on <c>camp.started</c>. Each terrain's
/// chance of an ambush, and whether camping is allowed there at all, is its <see cref="TerrainRecord.Camp"/>.
/// </summary>
/// <param name="CannotCamp">What's said where the terrain allows no camping.</param>
/// <param name="Ambushes">While this flag is set, camping can be ambushed.</param>
/// <param name="Skill">The skill whose best level lowers the ambush's chance: Ranger (<c>aidyn:skill/6</c>).</param>
/// <param name="AmbushBase">
/// The ambush's chance in percent is trunc((<paramref name="AmbushBase"/> − the party's best modified <paramref name="Skill"/>, from 0
/// to <paramref name="SkillCap"/>) × <paramref name="AmbushScale"/> × the terrain's factor), in single precision.
/// </param>
/// <param name="SkillCap">The most of the party's best <paramref name="Skill"/> that counts against the chance.</param>
/// <param name="AmbushScale">What the chance is multiplied by, before the terrain's factor.</param>
/// <param name="Heal">The share of maximum hit points and of every battery's capacity that camping restores.</param>
/// <param name="Hours">
/// How long a camp is, in the clock's hours: that much passes for the members' potions and other effects as they heal, and on the clock as
/// a script marked <see cref="ScriptRecord.Rests"/> ends. 8 (<c>GameState.Lapse</c>, <c>0x8007C098</c>).
/// </param>
/// <param name="Checking">Set while <c>camp.started</c> fires, which the camp scenes' flags read.</param>
/// <param name="Campsite">
/// With no camp scene, no trigger on <c>camp.started</c> taking over, this script object starts: the first in the Campsite's map
/// (<c>0x185C</c>) in the original.
/// </param>
/// <param name="AmbushLevels">
/// The highest average party level of each of the ambush's tiers but the last (<see cref="TerrainRecord.Ambushes"/>): 5, 10,
/// 15 and 20 (<c>CampEncounters.Load</c>).
/// </param>
public sealed record CampingRecord(
    RecordId Id,
    string CannotCamp,
    [property: RefersTo(RecordTypes.Flag)] RecordId Ambushes,
    [property: RefersTo(RecordTypes.Skill)] RecordId Skill,
    int AmbushBase,
    int SkillCap,
    float AmbushScale,
    float Heal,
    int Hours,
    [property: RefersTo(RecordTypes.Flag)] RecordId Checking,
    [property: RefersTo(RecordTypes.MapObject)] RecordId Campsite,
    IReadOnlyList<int> AmbushLevels);
