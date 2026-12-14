using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Import;

/// <summary>
/// How a blow lands in 1.0 (docs/systems/combat-actions.md#an-attack): its chances, critical rolls, damage, shield defence and protection, as the hitting record's
/// terms and factors. Facts from its code, which the port ported from the machine code before they came out into the combat record:
/// <c>Combatant.MeleeChance</c> (<c>0x800622C4</c>), <c>Combat.RangedChance</c> (<c>0x80062F50</c>), <c>Combatant.ThrowChance</c>
/// (<c>0x80064EFC</c>) with <c>Combat.WeatherPenalty</c> (<c>0x80062D78</c>), <c>Combatant.AdjustRoll</c> (<c>0x80062594</c>),
/// <c>Combatant.MeleeDamage</c> (<c>0x80062AE4</c>), <c>Combatant.ShieldDefence</c> (<c>0x8005F6B0</c>),
/// <c>Combatant.ProtectionVsAttack</c> (<c>0x8005F71C</c>) and <c>Combatant.IsBehind</c> (<c>0x8005FB54</c>). docs/systems/combat-actions.md
/// has each step. Strength's tiers are the ROM's, on the Strength record (<see cref="Engine.CharacterTables.StrengthTiers"/>).
/// </summary>
/// <remarks>
/// 1.0 truncates its sum to 16 bits after each addition; addition wraps the same whatever its order, so the terms are summed once.
/// Its factors are each truncated in turn, in the order written here.
/// </remarks>
public static class HitFacts
{
    private static readonly RecordId Intelligence = Stat(0), Dexterity = Stat(2), Endurance = Stat(3), Strength = Stat(4), Level = Stat(6);

    private static readonly RecordId Thief = Skill(8), Warrior = Skill(10), Wizard = Skill(11);

    private static readonly RecordId Thrown = RecordId.Decimal(RecordTypes.WeaponSkill, 9), ShieldSkill = RecordId.Decimal(RecordTypes.WeaponSkill, 11);

    /// <summary>A roll at or under min(Warrior, a fifth of the chance) has a second d100 taken off.</summary>
    public static readonly CriticalRoll Critical = new(Warrior, 0.2f);

    /// <summary>A cast's roll: as a blow's, by Wizard (<c>Combatant.AttemptCast</c>'s <c>AdjustRoll</c>).</summary>
    public static readonly CriticalRoll CastCritical = new(Wizard, 0.2f);

    /// <summary>1.0's hitting.</summary>
    public static Hitting Hitting { get; } = new(
        Melee: new AttackRule(
            // The attacker's modified Strength and Endurance, base Level, the weapon's hit, 6 × its skill, 2 × Warrior; less the
            // target's 2 × Dexterity and shield defence unless it's held, and its base Level; 20 from behind; Thief × 10
            // (Combatant.SkillTerm, 0x80062ED8). × 1.15 at a target with no Stamina, the height as c + h × 0.05 × c, × 0.8 with no
            // Stamina of its own, × 0.9 at night; at least 5.
            new ChanceFormula(
                [
                    new(Stat: Strength), new(Stat: Endurance), new(Stat: Level, ReadsBase: true), new(Of: FormulaQuantity.WeaponHit),
                    new(Of: FormulaQuantity.WeaponSkill, Times: 6), new(Skill: Warrior, Times: 2),
                    new(Stat: Dexterity, ReadsTarget: true, Times: -2, When: HitCondition.TargetFree),
                    new(Stat: Level, ReadsBase: true, ReadsTarget: true, Times: -1),
                    new(Of: FormulaQuantity.ShieldDefence, ReadsTarget: true, Times: -1, When: HitCondition.TargetFree),
                    new(Plus: 20, When: HitCondition.Behind), new(Skill: Thief, Times: 10),
                ],
                [
                    new(Times: 1.15f, When: HitCondition.TargetExhausted), new(Share: 0.05f, Of: FormulaQuantity.Height),
                    new(Times: 0.8f, When: HitCondition.Exhausted), new(Times: 0.9f, When: HitCondition.Night),
                ],
                Least: 5),
            Critical,
            // (The weapon's dice + Strength's tier) d6, + the margin's step + the base Level − protection, + Thief × 2 from behind, at least 1.
            new DamageFormula(
                [new(Of: FormulaQuantity.WeaponDamage), new(Stat: Strength, Of: FormulaQuantity.Tier)], 6,
                [
                    new(Of: FormulaQuantity.Step), new(Stat: Level, ReadsBase: true), new(Of: FormulaQuantity.Protection, ReadsTarget: true, Times: -1),
                    new(Skill: Thief, Times: 2, When: HitCondition.Behind),
                ],
                Least: 1)),
        Ranged: new AttackRule(
            // The attacker's modified Intelligence and Dexterity, base Level, the hit, 6 × the skill, 2 × Warrior; less (distance − 5)
            // past 6; less the target's base Level, and its 2 × Dexterity and shield defence unless it's held; 20 from behind. × 1.2 at
            // a target that hasn't moved or acted, × 1.15 at one with no Stamina, × (h × 0.05 + 1), × 0.9 with no Stamina of its own,
            // × (1 − rain × 0.3), × 0.7 at night, × 0.8 at a target that has moved or acted; at least 5.
            new ChanceFormula(
                [
                    new(Stat: Intelligence), new(Stat: Dexterity), new(Stat: Level, ReadsBase: true), new(Of: FormulaQuantity.WeaponHit),
                    new(Of: FormulaQuantity.WeaponSkill, Times: 6), new(Skill: Warrior, Times: 2),
                    new(Of: FormulaQuantity.Distance, Less: 5, Times: -1, Beyond: 6),
                    new(Stat: Level, ReadsBase: true, ReadsTarget: true, Times: -1),
                    new(Stat: Dexterity, ReadsTarget: true, Times: -2, When: HitCondition.TargetFree),
                    new(Of: FormulaQuantity.ShieldDefence, ReadsTarget: true, Times: -1, When: HitCondition.TargetFree),
                    new(Plus: 20, When: HitCondition.Behind),
                ],
                [
                    new(Times: 1.2f, When: HitCondition.TargetStill), new(Times: 1.15f, When: HitCondition.TargetExhausted),
                    new(Per: 0.05f, Of: FormulaQuantity.Height), new(Times: 0.9f, When: HitCondition.Exhausted),
                    new(Per: -0.3f, Of: FormulaQuantity.Rain), new(Times: 0.7f, When: HitCondition.Night),
                    new(Times: 0.8f, When: HitCondition.TargetMoving),
                ],
                Least: 5),
            Critical,
            // MeleeDamage with no Strength dice, and no blow from behind: the shield always counts, and Thief never.
            new DamageFormula(
                [new(Of: FormulaQuantity.WeaponDamage)], 6,
                [new(Of: FormulaQuantity.Step), new(Stat: Level, ReadsBase: true), new(Of: FormulaQuantity.Protection, ReadsTarget: true, Times: -1)],
                Least: 1, Frontal: true)),
        Thrown: new AttackRule(
            // The thrower's modified Intelligence and Dexterity, base Level, 6 × Thrown, 2 × Warrior and 40; less half the target's
            // shield defence, its modified Dexterity and base Level; less (distance − 5) past 6; 20 from behind; +10 at a target with no
            // Stamina, −20 at one that has moved or acted, −25 having moved; the night's −30, fog's −10 or a storm's −20 and in either
            // the distance again (Combat.WeatherPenalty); at least 5.
            new ChanceFormula(
                [
                    new(Stat: Intelligence), new(Stat: Dexterity), new(Stat: Level, ReadsBase: true), new(Skill: Thrown, Times: 6),
                    new(Skill: Warrior, Times: 2), new(Plus: 40),
                    new(Of: FormulaQuantity.ShieldDefence, ReadsTarget: true, Over: 2, Times: -1),
                    new(Stat: Dexterity, ReadsTarget: true, Times: -1), new(Stat: Level, ReadsBase: true, ReadsTarget: true, Times: -1),
                    new(Of: FormulaQuantity.Distance, Less: 5, Times: -1, Beyond: 6),
                    new(Plus: 20, When: HitCondition.Behind), new(Plus: 10, When: HitCondition.TargetExhausted),
                    new(Plus: -20, When: HitCondition.TargetMoving), new(Plus: -25, When: HitCondition.Moved),
                    new(Plus: -30, When: HitCondition.Night),
                    new(Plus: -10, When: HitCondition.Fog), new(Of: FormulaQuantity.Distance, Less: 5, Times: -1, When: HitCondition.Fog, Beyond: 6),
                    new(Plus: -20, When: HitCondition.Storm), new(Of: FormulaQuantity.Distance, Less: 5, Times: -1, When: HitCondition.Storm, Beyond: 6),
                ],
                Least: 5),
            Critical),
        // The shield's defense × the shield skill, + Warrior, which counts without a shield too; a byte.
        ShieldDefence: [new(Of: FormulaQuantity.Shield, WeaponSkill: ShieldSkill), new(Skill: Warrior)],
        // TotalProtection (0x8005F570): the sheet's, body armor's, a fifth of Warrior and the potions', none if under 1, a byte; then the
        // shield's unless the blow is from behind, a byte.
        Protection: new ProtectionFormula(
            [
                new(Of: FormulaQuantity.SheetProtection), new(Of: FormulaQuantity.ArmorProtection), new(Skill: Warrior, Over: 5),
                new(Of: FormulaQuantity.PotionProtection),
            ],
            [new(Of: FormulaQuantity.ShieldProtection, When: HitCondition.Front)]),
        BehindDot: 0.7071f);

    private static RecordId Stat(int n) => RecordId.Decimal(RecordTypes.Stat, n);

    private static RecordId Skill(int n) => RecordId.Decimal(RecordTypes.Skill, n);
}
