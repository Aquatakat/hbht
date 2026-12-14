using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Import;

/// <summary>
/// How 1.0's combat AI plays (docs/systems/combat-ai.md#the-ai-record), as the base plugin's <c>aidyn:ai/0</c>. Facts from its code, which the port ported from the
/// machine code before they came out onto the record: the style by <c>EnemyAI.Init</c> (<c>0x8005BA7C</c>, whose numbers are immediates in
/// its code, the style table at <c>0x800E0B80</c> being the styles' functions), the weights of <c>EnemyAI.ScoreAttackCells</c>
/// (<c>0x80058C7C</c>), <c>EnemyAI.AreaDanger</c> (<c>0x80058A48</c>) and <c>EnemyAI.ScoreSpellCells</c> (<c>0x800581C8</c>), the terms of
/// <c>EnemyAI.Morale</c> (<c>0x80056FA8</c>) and <c>EnemyAI.ReserveFleesOnArrival</c> (<c>0x80056E18</c>) with <c>EnemyAI.CheckFlee</c>'s
/// bound and roll (<c>0x800572AC</c>), the leader of <c>Combat.CreateEnemyCombatants</c>, the flight's floats (<c>0x800D2480</c>,
/// <c>0x800D2488</c>, <c>0x800D2498</c>) and turns (<c>EnemyAI.StartFleeing</c>, <c>0x8005B9E4</c>), when a check is called for
/// (<c>EnemyAI.MayCheckMorale</c>, <c>0x8005722C</c>), the party's danger (<c>Combat.CreatePartyCombatants</c>, <c>0x8005C7C8</c>) and the
/// entity's enemy build (<c>0x8006E2E8</c>–<c>0x8006E434</c>); but for the flee points' name, the combat strings' (<see cref="ReadFleeName"/>).
/// docs/systems/combat-ai.md has each.
/// </summary>
public static class AiFacts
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

    /// <summary>1.0's AI, its flee points named as its combat strings name them (<see cref="ReadFleeName"/>).</summary>
    public static AiRecord Read(Db.GameDb db) => Ai with { Flight = Ai.Flight with { KeyTemplate = ReadFleeName(db) } };

    /// <summary>The combat strings' line of the flee points' name: <c>0xD8</c>.</summary>
    private const int FleeNameLine = 0xD8 / 4;

    /// <summary>
    /// The flee points' name (<c>Combat.FindFleePoints</c>, and <c>EnemyAI.NearestFleePoint</c>, <c>0x8005AE3C</c>, which format it with the
    /// point's number): the combat strings' <c>flee%d</c> (<c>0xD8</c>), as <c>flee{n}</c>.
    /// </summary>
    public static string ReadFleeName(Db.GameDb db)
    {
        var format = db.Strings[RomStringTable.Combat][FleeNameLine];
        var at = format.IndexOf("%d", StringComparison.Ordinal);
        if (at < 0 || format.IndexOf('%', at + 2) >= 0 || format.IndexOf('%') != at)
            throw new InvalidDataException($"The flee points' name is {format}, not a name with one %d.");
        return string.Concat(format.AsSpan(0, at), "{n}", format.AsSpan(at + 2));
    }

    /// <summary>1.0's AI, its flee points named <c>flee{n}</c> as its combat strings have them.</summary>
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
            // EnemyAI.MayCheckMorale: the check due flag (+0x40's bit 1), no Stamina (<= 0), or not fleeing (bit 0) and the able enemies
            // (Combat+0x7) at most the field's count at the start (+0x6) shifted right by one.
            [
                new([MoraleCondition.CheckDue]),
                new([MoraleCondition.Exhausted]),
                new([MoraleCondition.EnemiesHalfOrFewer], Unless: [MoraleCondition.Fleeing]),
            ]),
        new LeaderRule(Intelligence),
        new FlightRules(Turns: 4, LeaveWithin: 1.5f, WalkWithin: 2.25f, Points: 8, KeyTemplate: "flee{n}"),
        Approach: 2.25f,
        new ArmsRule([WeaponSlot.Fights, WeaponSlot.Joins], WeaponSlot.Joins),
        // Combat.CreatePartyCombatants and CreateSholeh: twice a known blast spell's radius at the casting level.
        new PartyDanger(BlastRadii: 2));
}
