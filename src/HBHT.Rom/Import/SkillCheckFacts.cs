using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Import;

/// <summary>
/// What each of the twelve skills is checked for in 1.0, and how (docs/systems/characters.md#skill-checks): facts from its code, which the port ported from the
/// machine code before they came out into the skill records (<c>Party::SkillCheck</c> and the activities' own checks).
/// </summary>
/// <remarks>
/// 1.0 writes some sums as products: the Mechanic's party check is (Mechanic × 5 + Intelligence + Dexterity) × 2, here Mechanic × 10 +
/// Intelligence × 2 + Dexterity × 2, the same in whole numbers; armor's masks the sum to 15 bits before doubling it, which leaves the
/// doubled sum's 16 bits as they are. Each total is taken as 16 bits, as 1.0 does, and the party's best and summed values as bytes.
/// </remarks>
public static class SkillCheckFacts
{
    private static readonly RecordId Intelligence = Stat(0), Dexterity = Stat(2), Stamina = Stat(5);

    /// <summary>The checks of skill <paramref name="skill"/> (0 Alchemist to 11 Wizard), or null for one checked for nothing.</summary>
    public static SkillChecks? For(int skill) => skill switch
    {
        // Alchemist: the most skilled's Intelligence × 3 + Alchemist × 6, the step the roll's less that. Brewing rolls it the right
        // way round, for the brewer the menu picked, free (Party::CraftPotion).
        0 => new(
            Script: Inverted(6, (Intelligence, 3)),
            Craft: new SkillCheck(SkillCheckWho.Chosen, PerLevel: 6, Stats: Weights((Intelligence, 3)))),
        // Diplomat: the living together, their best Intelligence × 3 + their summed Diplomat × 10 + 50; a first step under 3 gives 2,
        // and from 3 a second roll counts.
        1 => new(Script: new SkillCheck(SkillCheckWho.Party, Living: true, PerLevel: 10, Stats: Weights((Intelligence, 3)), Plus: 50,
            Summed: true, SecondRoll: new SkillCheckSecondRoll(3, 2))),
        // Healer: Intelligence × 3 + Healer × 10, inverted.
        2 => new(Script: Inverted(10, (Intelligence, 3))),
        // Loremaster: the living together, their best Intelligence × 3 + their summed Loremaster × 6.
        3 => new(Script: new SkillCheck(SkillCheckWho.Party, Living: true, PerLevel: 6, Stats: Weights((Intelligence, 3)), Summed: true)),
        // Mechanic: (Mechanic × 5 + Intelligence + Dexterity) × 2, inverted. A trap: the able mechanic's Intelligence × 4 + Mechanic ×
        // 10, for max(10 − Mechanic, 1) Stamina on a pass (Party::DisarmSkill). Armor: (Mechanic × 5 + Intelligence + Dexterity) × 2,
        // for max(5 − Mechanic, 1) on a pass (Party::CraftArmor's ArmorCraftCheck).
        4 => new(
            Script: Inverted(10, (Intelligence, 2), (Dexterity, 2)),
            Trap: new SkillCheck(SkillCheckWho.Able, PerLevel: 10, Stats: Weights((Intelligence, 4)), Stamina: new SkillStamina(10, Least: 1)),
            Craft: new SkillCheck(SkillCheckWho.Chosen, PerLevel: 10, Stats: Weights((Intelligence, 2), (Dexterity, 2)),
                Stamina: new SkillStamina(5, Least: 1))),
        // Merchant: everyone's best Intelligence × 3, dead or not, + the best Merchant × 10, inverted. Bartering: the most skilled of the
        // living, above 0, for 15 − Merchant (Party::Barter). Appraising: the best of Intelligence + Merchant × 6, dead or not
        // (Party::ApraisePrice).
        5 => new(
            Script: new SkillCheck(SkillCheckWho.Party, PerLevel: 10, Stats: Weights((Intelligence, 3)), Inverted: true),
            Barter: new SkillCheck(Living: true, NeedsSkill: true, Stamina: new SkillStamina(15)),
            Appraise: new SkillCheck(SkillCheckWho.Best, PerLevel: 6, Stats: Weights((Intelligence, 1)))),
        // Ranger: the best Ranger × 10 + 80, inverted, with no attribute. The harvest: the most skilled's Intelligence + Ranger × 7
        // (Party::HarvestSkill). A secret door: the best of Intelligence × 3 + Ranger × 10 (Party::SecretLock). The ambush roll: the
        // able ranger's Intelligence × 3 + Ranger × 10, for max(1, 5 − Ranger) on a pass (Party.BattleAmbushRoll, 0x80076C60).
        6 => new(
            Script: new SkillCheck(SkillCheckWho.Party, PerLevel: 10, Plus: 80, Inverted: true),
            Harvest: new SkillCheck(PerLevel: 7, Stats: Weights((Intelligence, 1))),
            SecretDoor: new SkillCheck(SkillCheckWho.Best, PerLevel: 10, Stats: Weights((Intelligence, 3))),
            Ambush: new SkillCheck(SkillCheckWho.Able, PerLevel: 10, Stats: Weights((Intelligence, 3)), Stamina: new SkillStamina(5, Least: 1))),
        // Stealth: 1.0's check is a stub, 0.
        7 => null,
        // Thief: Intelligence × 4 + Thief × 10, inverted. A lock: the most skilled, for max(10 − Thief, 1) (Party::Lockpicking,
        // 0x80078100: 10 less the picker at 0x80078234, at least 1). The picker's level counted up to 10 (0x80078194), a lock of 10 or more
        // far beyond anyone (0x80078158); "a little" under 3 past the picker (0x800781C8), "definitely" under 6 (0x800781D0).
        8 => new(
            Script: Inverted(10, (Intelligence, 4)),
            Lock: new SkillCheck(Stamina: new SkillStamina(10, Least: 1)),
            LockLevels: new LockLevels(Most: 10, ALittle: 3, Definitely: 6)),
        // Troubadour: the most skilled's Troubadour + Dexterity × 3, none at 0, and not remembered (SKILL_Troubador).
        9 => new(Script: new SkillCheck(PerLevel: 1, Stats: Weights((Dexterity, 3)), NeedsSkill: true, Forgotten: true)),
        // Warrior: Intelligence + Warrior × 7 + Stamina, inverted.
        10 => new(Script: Inverted(7, (Intelligence, 1), (Stamina, 1))),
        // Wizard: (Wizard × 5 + Intelligence) × 2, inverted.
        11 => new(Script: Inverted(10, (Intelligence, 2))),
        _ => null,
    };

    // The most skilled member's check, the step the roll's less the total.
    private static SkillCheck Inverted(int perLevel, params (RecordId Stat, int Weight)[] stats) =>
        new(PerLevel: perLevel, Stats: Weights(stats), Inverted: true);

    private static Dictionary<RecordId, int> Weights(params (RecordId Stat, int Weight)[] stats) => stats.ToDictionary(s => s.Stat, s => s.Weight);

    private static RecordId Stat(int n) => RecordId.Decimal(RecordTypes.Stat, n);
}
