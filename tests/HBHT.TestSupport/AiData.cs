using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.TestSupport;

/// <summary>
/// 1.0's AI (docs/systems/combat-ai.md#the-ai-record) as the importer writes it (<c>AiFacts</c>, which a real-data test holds this copy to), for the combat records
/// tests make by hand (<see cref="Combats.Rules"/>) and the plugins they write.
/// </summary>
public static class AiData
{
    /// <summary>The base game's AI.</summary>
    public static readonly RecordId Id = RecordId.Decimal(RecordTypes.Ai, 0);

    private static readonly RecordId Intelligence = RecordId.Decimal(RecordTypes.Stat, 0);

    /// <summary>The thirteen bosses' styles (<c>EnemyAI.HasBossStyle</c>, <c>0x8005BA40</c>): 9 for 6, and 10 for 7 and 8.</summary>
    public static readonly IReadOnlyList<StyleSwap> BossRestyle =
    [
        new(AiStyle.MeleeCaster, AiStyle.MeleeBoss), new(AiStyle.ArcherCaster, AiStyle.ArcherBoss),
        new(AiStyle.SkirmisherCaster, AiStyle.ArcherBoss),
    ];

    /// <summary>1.0's AI.</summary>
    public static AiRecord Ai { get; } = new(
        Id,
        new AiStyles(
            new CleverRule(Intelligence, 15),
            [
                // No weapon, 5; a melee weapon, 0, 1 clever, or with any spell 6; a ranged one, 2, 3 clever, 4 if it strikes in melee
                // too, or with a spell 7, or 8 if it strikes in melee too.
                new(AiStyle.Caster, Weapon: AiWeapon.None),
                new(AiStyle.MeleeCaster, Weapon: AiWeapon.Melee, Spells: Need.Required),
                new(AiStyle.Clever, Weapon: AiWeapon.Melee, Clever: Need.Required),
                new(AiStyle.Brute, Weapon: AiWeapon.Melee),
                new(AiStyle.SkirmisherCaster, Weapon: AiWeapon.Ranged, Spells: Need.Required, NearAndFar: Need.Required),
                new(AiStyle.ArcherCaster, Weapon: AiWeapon.Ranged, Spells: Need.Required),
                new(AiStyle.Skirmisher, Weapon: AiWeapon.Ranged, NearAndFar: Need.Required),
                new(AiStyle.Archer, Weapon: AiWeapon.Ranged, Clever: Need.Required),
                new(AiStyle.Shooter, Weapon: AiWeapon.Ranged),
            ]),
        new AiScoring(OwnCell: 25, Flanking: 20, Above: 50, Hurt: 15, RangedTarget: 10, Ally: 5, SpellTarget: 10, SpellLevel: 1),
        new MoraleRules(
            [
                new(MoraleCondition.AspectOpposed, -1),
                new(MoraleCondition.HitByWeakness, -2),
                new(MoraleCondition.Exhausted, -1),
                new(MoraleCondition.EnemiesUnderHalf, -1),
                new(MoraleCondition.Afflicted, -1),
                new(MoraleCondition.PartyUnderHalf, 2),
                new(MoraleCondition.TargetExhausted, 3),
                new(MoraleCondition.Steady, 2),
                new(MoraleCondition.LeaderGone, -4, Own: true),
                new(MoraleCondition.LeaderMorale, 1, Own: true, Least: 8, Most: 10),
                new(MoraleCondition.LeaderMorale, 2, Own: true, Least: 11),
            ],
            [
                new(MoraleCondition.AspectOpposed, -1),
                new(MoraleCondition.LeaderGone, -4),
                new(MoraleCondition.LeaderMorale, 1, Least: 8, Most: 10),
                new(MoraleCondition.LeaderMorale, 2, Least: 11),
            ],
            Least: 2, Most: 11, Fearless: 12, new MoraleRoll(2, 6),
            [
                new([MoraleCondition.CheckDue]),
                new([MoraleCondition.Exhausted]),
                new([MoraleCondition.EnemiesHalfOrFewer], Unless: [MoraleCondition.Fleeing]),
            ]),
        new LeaderRule(Intelligence),
        new FlightRules(Turns: 4, LeaveWithin: 1.5f, WalkWithin: 2.25f, Points: 8, KeyTemplate: "flee{n}"),
        Approach: 2.25f,
        new ArmsRule([WeaponSlot.Fights, WeaponSlot.Joins], WeaponSlot.Joins),
        new PartyDanger(BlastRadii: 2));
}
