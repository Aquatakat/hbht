using System.Text.Json.Serialization;

namespace HBHT.Plugins.Records;

/// <summary>
/// How a blow lands (docs/systems/combat-actions.md#an-attack), on the combat record (<see cref="CombatRecord.Hitting"/>): each attack's chance, critical roll and
/// damage, the shield's defence, protection, and what counts as a blow from behind. Every formula is written in one vocabulary of
/// terms (<see cref="FormulaTerm"/>), summed, and factors (<see cref="FormulaFactor"/>), applied in order, with the conditions
/// (<see cref="HitCondition"/>) each may hang on, so a mod can write a new formula without knowing the engine.
/// docs/systems/combat-actions.md has 1.0's.
/// </summary>
/// <param name="Melee">A melee blow (<c>Combatant.MeleeChance</c>, <c>MeleeDamage</c>).</param>
/// <param name="Ranged">A shot (<c>Combat.RangedChance</c>; its damage is <c>MeleeDamage</c>'s, from the front).</param>
/// <param name="Thrown">A flask's throw (<c>Combatant.ThrowChance</c>). Its damage is the flask's blast, so it has none here.</param>
/// <param name="ShieldDefence">
/// A combatant's shield defence, which the chances read as <see cref="FormulaQuantity.ShieldDefence"/>: these terms, read of the one
/// defending, summed as a byte (<c>Combatant.ShieldDefence</c>, <c>0x8005F6B0</c>). They take no condition.
/// </param>
/// <param name="Protection">What a blow's damage is lessened by (<see cref="FormulaQuantity.Protection"/>).</param>
/// <param name="BehindDot">
/// A blow is from behind when the attacker faces the target and the two face the same way within this: their facings' dot product,
/// rounded half away from zero to six places, at least it (<c>Combatant.IsBehind</c>, <c>0x8005FB54</c>): 1.0's 0.7071, 45°.
/// </param>
public sealed record Hitting(
    AttackRule Melee,
    AttackRule Ranged,
    AttackRule Thrown,
    IReadOnlyList<FormulaTerm> ShieldDefence,
    ProtectionFormula Protection,
    float BehindDot);

/// <summary>An attack's chance to hit, the roll's critical, and the damage a hit does.</summary>
/// <param name="ToHit">The chance the d100 is rolled under.</param>
/// <param name="Critical">How a skill turns the roll; none, and it's never turned.</param>
/// <param name="Damage">A hit's damage; none for a throw, whose damage is its flask's.</param>
public sealed record AttackRule(ChanceFormula ToHit, CriticalRoll? Critical = null, DamageFormula? Damage = null);

/// <summary>
/// A chance to hit: the <see cref="Terms"/> summed, as 16 bits; each of the <see cref="Factors"/> that holds, in order, each truncated
/// to 16 bits; then the attacker's aspect and the Troubadour's performance, as every chance on the field; at least <see cref="Least"/>.
/// </summary>
/// <remarks>
/// The terms add in whole numbers and wrap at 16 bits, so their order doesn't matter; the factors multiply in single precision and
/// truncate, so theirs does, and an add after a factor isn't a term: none of 1.0's has one.
/// </remarks>
/// <param name="Terms">The terms that are summed first.</param>
/// <param name="Factors">The factors applied after, in order. Null for none.</param>
/// <param name="Least">The least the chance is.</param>
public sealed record ChanceFormula(IReadOnlyList<FormulaTerm> Terms, IReadOnlyList<FormulaFactor>? Factors = null, int Least = 0);

/// <summary>
/// A hit's damage: the <see cref="DiceCount"/> terms summed as a signed byte, so many dice of <see cref="Sides"/> sides rolled, kept as 16
/// bits unsigned; the <see cref="Terms"/> added, as 16 bits; at least <see cref="Least"/>. Then the target's resistances to the weapon's
/// element and the weapon's spell, which are the engine's.
/// </summary>
/// <param name="DiceCount">Terms summed to how many dice are rolled.</param>
/// <param name="Sides">How many sides each die has.</param>
/// <param name="Terms">Terms added to the dice's total.</param>
/// <param name="Least">The least the damage is.</param>
/// <param name="Frontal">
/// The damage reads every blow as from the front: <see cref="HitCondition.Behind"/> doesn't hold in it, and the target's
/// <see cref="FormulaQuantity.Protection"/> counts its shield. 1.0's shot (<c>ResolveRanged</c>).
/// </param>
public sealed record DamageFormula(
    IReadOnlyList<FormulaTerm> DiceCount,
    int Sides,
    IReadOnlyList<FormulaTerm> Terms,
    int Least = 0,
    bool Frontal = false);

/// <summary>
/// Protection against a blow (<c>Combatant.ProtectionVsAttack</c>, <c>0x8005F71C</c>): the <see cref="Terms"/>, read of the one
/// defending, summed, none if under 1, as a byte; then the <see cref="Then"/> terms added, as a byte. Its conditions are
/// <see cref="HitCondition.Behind"/> and <see cref="HitCondition.Front"/>; Sense Aura reads it as from the front.
/// </summary>
/// <param name="Terms">Terms, read of the one defending, summed.</param>
/// <param name="Then">Terms added to that sum after it's floored at 0. Null for none.</param>
public sealed record ProtectionFormula(IReadOnlyList<FormulaTerm> Terms, IReadOnlyList<FormulaTerm>? Then = null);

/// <summary>
/// How a skill turns a roll (<c>Combatant.AdjustRoll</c>, <c>0x80062594</c>): a d100 at or under the roller's modified level of
/// <see cref="Skill"/>, and at or under <see cref="Share"/> of the chance, has a second d100 taken off it, a critical. Its only
/// effect is the bigger margin, and the log's line.
/// </summary>
/// <param name="Skill">
/// The skill or weapon skill (<c>aidyn:skill/n</c> or <c>aidyn:weaponskill/n</c>) whose modified level the d100 must be at
/// or under.
/// </param>
/// <param name="Share">The share of the chance, 0 to 1, the d100 must also be at or under.</param>
public sealed record CriticalRoll([property: RefersTo(RecordTypes.Skill, RecordTypes.WeaponSkill)] RecordId Skill, float Share);

/// <summary>
/// What a formula reads (<see cref="IFormulaRead"/>): a stat or a skill by its record, or one of these. Each is of the attacker, or of
/// the target with <c>target</c>; in a shield defence or protection, of the one defending.
/// </summary>
public enum FormulaQuantity
{
    /// <summary>The weapon's hit (<see cref="WeaponStats.Hit"/>); 0 without one.</summary>
    WeaponHit,
    /// <summary>The modified level of the weapon's own skill (<see cref="WeaponStats.WeaponSkill"/>); 0 without one.</summary>
    WeaponSkill,
    /// <summary>The weapon's dice (<see cref="WeaponStats.Damage"/>); 0 without one.</summary>
    WeaponDamage,
    /// <summary>The shield's defense (<see cref="ItemRecord.Defense"/>); 0 without one.</summary>
    Shield,
    /// <summary>The shield defence the hitting record's <see cref="Hitting.ShieldDefence"/> sums.</summary>
    ShieldDefence,
    /// <summary>The shield's protection; 0 without one.</summary>
    ShieldProtection,
    /// <summary>Body armor's protection; 0 without it.</summary>
    ArmorProtection,
    /// <summary>The sheet's protection: its own, its gear's and its spells'.</summary>
    SheetProtection,
    /// <summary>What the potions working on it add to its protection: the Defence potion's, and Acid's corrosion less.</summary>
    PotionProtection,
    /// <summary>Its protection against this blow, by the hitting record's <see cref="Hitting.Protection"/>.</summary>
    Protection,
    /// <summary>
    /// How many of the stat's tiers (<see cref="StatRecord.Tiers"/>, the stat named beside it) its modified value is above: the first
    /// it's at or under, else as many as there are.
    /// </summary>
    Tier,
    /// <summary>The cells between the two, truncated to a byte.</summary>
    Distance,
    /// <summary>How much higher the attacker's cell stands than the target's, in the arena's height steps.</summary>
    Height,
    /// <summary>How hard it's raining, 0 to 1. A fraction, so only a factor reads it.</summary>
    Rain,
    /// <summary>The step (<see cref="ProgressionRecord.Steps"/>) of the hit's margin, the chance less the turned roll. Only damage reads it.</summary>
    Step,
}

/// <summary>What a term or factor may hang on. The target's are of the one attacked.</summary>
public enum HitCondition
{
    /// <summary>The blow is from behind (<see cref="Hitting.BehindDot"/>).</summary>
    Behind,
    /// <summary>The blow isn't from behind.</summary>
    Front,
    /// <summary>It's night (<c>PartOfDay</c>).</summary>
    Night,
    /// <summary>It isn't night.</summary>
    Day,
    /// <summary>The battle's weather class is clear, 0 (<c>World+4</c>).</summary>
    Clear,
    /// <summary>The battle's weather class is fog, 1.</summary>
    Fog,
    /// <summary>The battle's weather class is a storm, 2.</summary>
    Storm,
    /// <summary>The attacker has no Stamina.</summary>
    Exhausted,
    /// <summary>The target has no Stamina.</summary>
    TargetExhausted,
    /// <summary>The target is held fast (an immobilising effect on it).</summary>
    TargetHeld,
    /// <summary>The target isn't held fast.</summary>
    TargetFree,
    /// <summary>The attacker has moved or acted this round (its moves, <c>+0x22</c>, aren't 0).</summary>
    Moving,
    /// <summary>The attacker hasn't moved or acted this round.</summary>
    Still,
    /// <summary>The target has moved or acted this round.</summary>
    TargetMoving,
    /// <summary>The target hasn't moved or acted this round.</summary>
    TargetStill,
    /// <summary>The attacker has moved this turn (its flag 3, <c>Combatant.HasMoved</c>).</summary>
    Moved,
    /// <summary>The target has moved this turn.</summary>
    TargetMoved,
}

/// <summary>What a term or factor reads: one of a stat, a skill or a <see cref="FormulaQuantity"/>, of the attacker or the target.</summary>
public interface IFormulaRead
{
    /// <summary>A stat's modified value, or its base with <see cref="ReadsBase"/>; with <see cref="FormulaQuantity.Tier"/>, the stat whose tiers.</summary>
    RecordId? Stat { get; }

    /// <summary>A skill's or weapon skill's modified level.</summary>
    RecordId? Skill { get; }

    /// <summary>Something else.</summary>
    FormulaQuantity? Of { get; }

    /// <summary>The stat's base value rather than its modified one.</summary>
    bool ReadsBase { get; }

    /// <summary>The target's, rather than the attacker's.</summary>
    bool ReadsTarget { get; }
}

/// <summary>
/// A term of a sum: what it reads (a <see cref="Stat"/>, a <see cref="Skill"/> or a quantity, <see cref="Of"/>; or nothing, for
/// a constant), times the modified level of <see cref="WeaponSkill"/>, less <see cref="Less"/>, divided by <see cref="Over"/> (truncated
/// toward 0), times <see cref="Times"/>, plus <see cref="Plus"/>, in whole numbers; counted only when <see cref="When"/> holds and
/// the two are more than <see cref="Beyond"/> cells apart.
/// </summary>
/// <param name="Stat">A stat (<c>aidyn:stat/n</c>) it reads, its modified value or its base with <paramref name="ReadsBase"/>.</param>
/// <param name="Skill">A skill or weapon skill it reads, its modified level.</param>
/// <param name="Of">Something else it reads.</param>
/// <param name="ReadsBase">Reads the stat's base value rather than its modified one.</param>
/// <param name="ReadsTarget">Reads the target's rather than the attacker's.</param>
/// <param name="WeaponSkill">A weapon skill whose modified level it's multiplied by.</param>
/// <param name="Less">What's taken off the product.</param>
/// <param name="Over">What it's divided by first; none, not divided.</param>
/// <param name="Times">What it's multiplied by; none, 1. A negative takes it off.</param>
/// <param name="Plus">What's added at the end.</param>
/// <param name="When">The condition it counts under; none, always.</param>
/// <param name="Beyond">It counts only when the two are more than this many cells apart; none, at any distance.</param>
public sealed record FormulaTerm(
    [property: RefersTo(RecordTypes.Stat)] RecordId? Stat = null,
    [property: RefersTo(RecordTypes.Skill, RecordTypes.WeaponSkill)] RecordId? Skill = null,
    FormulaQuantity? Of = null,
    bool ReadsBase = false,
    bool ReadsTarget = false,
    [property: RefersTo(RecordTypes.WeaponSkill)] RecordId? WeaponSkill = null,
    int Less = 0,
    int? Over = null,
    int? Times = null,
    int Plus = 0,
    HitCondition? When = null,
    int? Beyond = null) : IFormulaRead;

/// <summary>
/// A factor on a chance, applied when <see cref="When"/> holds and the two are more than <see cref="Beyond"/> cells apart, in single
/// precision and truncated to 16 bits: one of the chance × <see cref="Times"/>; the chance × (q × <see cref="Per"/> + 1); or q ×
/// <see cref="Share"/> × the chance + the chance; q what it reads (as <see cref="FormulaTerm"/> does). The last two differ only in their
/// rounding: 1.0's melee height takes a share, its shot's height and rain a per.
/// </summary>
/// <param name="Times">The chance is multiplied by this.</param>
/// <param name="Per">The chance is multiplied by (what it reads × this + 1).</param>
/// <param name="Share">The chance gains what it reads × this × the chance.</param>
/// <param name="Stat">A stat (<c>aidyn:stat/n</c>) it reads, its modified value or its base with <paramref name="ReadsBase"/>.</param>
/// <param name="Skill">A skill or weapon skill it reads, its modified level.</param>
/// <param name="Of">Something else it reads.</param>
/// <param name="ReadsBase">Reads the stat's base value rather than its modified one.</param>
/// <param name="ReadsTarget">Reads the target's rather than the attacker's.</param>
/// <param name="When">The condition it applies under; none, always.</param>
/// <param name="Beyond">It applies only when the two are more than this many cells apart; none, at any distance.</param>
public sealed record FormulaFactor(
    float? Times = null,
    float? Per = null,
    float? Share = null,
    [property: RefersTo(RecordTypes.Stat)] RecordId? Stat = null,
    [property: RefersTo(RecordTypes.Skill, RecordTypes.WeaponSkill)] RecordId? Skill = null,
    FormulaQuantity? Of = null,
    bool ReadsBase = false,
    bool ReadsTarget = false,
    HitCondition? When = null,
    int? Beyond = null) : IFormulaRead;
