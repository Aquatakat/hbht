using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>
/// The step table and the twelve skills' checks with 1.0's numbers, as the importer writes them (<c>SkillCheckFacts</c>,
/// <c>CharacterTables.SkillSteps</c>), for the hand-made rules of the core's tests.
/// </summary>
internal static class SkillCheckData
{
    public static readonly int[] Steps = [0, 26, 46, 62, 81, 96, 111, 122, 133, 144, 155, 166, 177, 188, 199, 210, 221, 232, 243, 255, 266];

    private static readonly RecordId Intelligence = RecordIds.Stat(0), Dexterity = RecordIds.Stat(2), Stamina = RecordIds.Stat(5);

    /// <summary>The checks of skill slot <paramref name="slot"/>; none past the twelve skills, or for Stealth.</summary>
    public static SkillChecks? For(int slot) => slot switch
    {
        0 => new(Script: Inverted(6, (Intelligence, 3)), Craft: new(SkillCheckWho.Chosen, PerLevel: 6, Stats: Weights((Intelligence, 3)))),
        1 => new(Script: new(SkillCheckWho.Party, Living: true, PerLevel: 10, Stats: Weights((Intelligence, 3)), Plus: 50, Summed: true,
            SecondRoll: new(3, 2))),
        2 => new(Script: Inverted(10, (Intelligence, 3))),
        3 => new(Script: new(SkillCheckWho.Party, Living: true, PerLevel: 6, Stats: Weights((Intelligence, 3)), Summed: true)),
        4 => new(Script: Inverted(10, (Intelligence, 2), (Dexterity, 2)),
            Trap: new(SkillCheckWho.Able, PerLevel: 10, Stats: Weights((Intelligence, 4)), Stamina: new(10, Least: 1)),
            Craft: new(SkillCheckWho.Chosen, PerLevel: 10, Stats: Weights((Intelligence, 2), (Dexterity, 2)), Stamina: new(5, Least: 1))),
        5 => new(Script: new(SkillCheckWho.Party, PerLevel: 10, Stats: Weights((Intelligence, 3)), Inverted: true)),
        6 => new(Script: new(SkillCheckWho.Party, PerLevel: 10, Plus: 80, Inverted: true),
            Harvest: new(PerLevel: 7, Stats: Weights((Intelligence, 1))),
            SecretDoor: new(SkillCheckWho.Best, PerLevel: 10, Stats: Weights((Intelligence, 3))),
            Ambush: new(SkillCheckWho.Able, PerLevel: 10, Stats: Weights((Intelligence, 3)), Stamina: new(5, Least: 1))),
        8 => new(Script: Inverted(10, (Intelligence, 4)), Lock: new(Stamina: new(10, Least: 1))),
        9 => new(Script: new(PerLevel: 1, Stats: Weights((Dexterity, 3)), NeedsSkill: true, Forgotten: true)),
        10 => new(Script: Inverted(7, (Intelligence, 1), (Stamina, 1))),
        11 => new(Script: Inverted(10, (Intelligence, 2))),
        _ => null,
    };

    private static SkillCheck Inverted(int perLevel, params (RecordId Stat, int Weight)[] stats) => new(PerLevel: perLevel, Stats: Weights(stats), Inverted: true);

    private static Dictionary<RecordId, int> Weights(params (RecordId Stat, int Weight)[] stats) => stats.ToDictionary(s => s.Stat, s => s.Weight);
}
