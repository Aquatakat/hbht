using HBHT.Core.Characters;
using HBHT.Core.Magic;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

/// <summary>One side of a blow, as its formulas read it: the sheet, and what the battle knows of the combatant.</summary>
/// <param name="Held">An immobilising effect is on it.</param>
/// <param name="Moves">How many times it has moved this round (<see cref="Combatant.Moves"/>).</param>
/// <param name="Moved">It has moved this turn (<see cref="CombatantFlags.Moved"/>).</param>
public readonly record struct HitSide(Character Sheet, bool Held = false, int Moves = 0, bool Moved = false)
{
    /// <summary>A combatant as it stands.</summary>
    public static HitSide Of(Combatant c) => new(c.Sheet, c.IsImmobilised, c.Moves, c.Flags.HasFlag(CombatantFlags.Moved));
}

/// <summary>
/// What a blow's formulas are read in (docs/systems/combat-actions.md#an-attack): the two sides, whether it's from behind, the night, the battle's weather class and
/// rain, how much higher the attacker stands, the cells between them, and the hit's step for its damage. A shield defence or
/// protection reads the one defending as <see cref="Attacker"/>, with no target.
/// </summary>
public readonly record struct HitScene(
    HitSide Attacker,
    HitSide? Target = null,
    bool Behind = false,
    bool Night = false,
    int WeatherClass = 0,
    float Rain = 0,
    int Height = 0,
    int Distance = 0,
    int Step = 0);

/// <summary>
/// The hitting record's formulas (<see cref="Hitting"/>, docs/systems/combat-actions.md#an-attack), read in place of the code that held 1.0's: a chance's terms summed
/// as 16 bits and its factors applied in order, each truncated to 16 bits; a hit's dice and damage; the shield defence and
/// protection; and the critical roll. What comes after a chance's factors (the aspect, the Troubadour, the floor) and after the
/// damage (the resistances, the weapon's spell) is the battle's.
/// </summary>
public sealed class HitFormulas(Hitting rules)
{
    /// <summary>The record they read.</summary>
    public Hitting Rules { get; } = rules;

    /// <summary>A chance's terms and factors, before the aspect, the Troubadour and its floor, as 16 bits.</summary>
    public int Chance(ChanceFormula formula, in HitScene scene)
    {
        var sum = 0;
        foreach (var term in formula.Terms)
            sum += Term(term, scene);
        int c = (short)sum;
        foreach (var factor in formula.Factors ?? [])
        {
            if (!Holds(factor.When, factor.Beyond, scene))
                continue;
            if (factor.Times is { } times)
                c = (short)(int)(c * times);
            else if (factor.Per is { } per)
                c = (short)(int)(c * (Fraction(factor, scene) * per + 1.0f));
            else if (factor.Share is { } share)
                c = (short)(int)(Fraction(factor, scene) * share * c + c);
        }
        return c;
    }

    /// <summary>
    /// A hit's damage before the target's resistances: the dice terms as a signed byte, rolled with <see cref="DamageFormula.Sides"/>
    /// sides and kept as 16 bits unsigned, the terms added as 16 bits, at least <see cref="DamageFormula.Least"/>.
    /// </summary>
    public int Damage(DamageFormula formula, in HitScene scene, IRandom random)
    {
        var dice = 0;
        foreach (var term in formula.DiceCount)
            dice += Term(term, scene);
        var rolled = (ushort)random.RollD((sbyte)dice, formula.Sides);
        var sum = 0;
        foreach (var term in formula.Terms)
            sum += Term(term, scene);
        var d = (short)(rolled + sum);
        return Math.Max((short)formula.Least, d);
    }

    /// <summary>A combatant's shield defence (<see cref="Hitting.ShieldDefence"/>, <c>Combatant.ShieldDefence</c>, <c>0x8005F6B0</c>), a byte.</summary>
    public int ShieldDefence(Character c)
    {
        var scene = new HitScene(new HitSide(c));
        var sum = 0;
        foreach (var term in Rules.ShieldDefence)
            sum += Term(term, scene);
        return (byte)sum;
    }

    /// <summary>
    /// A combatant's protection against a blow (<see cref="Hitting.Protection"/>, <c>Combatant.ProtectionVsAttack</c>, <c>0x8005F71C</c>):
    /// its terms, none if under 1, as a byte; then its others, as a byte.
    /// </summary>
    public int Protection(Character c, bool behind)
    {
        var scene = new HitScene(new HitSide(c), Behind: behind);
        var total = 0;
        foreach (var term in Rules.Protection.Terms)
            total += Term(term, scene);
        total = total < 1 ? 0 : total & 0xFF;
        foreach (var term in Rules.Protection.Then ?? [])
            total += Term(term, scene);
        return total & 0xFF;
    }

    /// <summary>
    /// A roll turned by a critical (<see cref="CriticalRoll"/>, <c>Combatant.AdjustRoll</c>, <c>0x80062594</c>): the roller's level of its
    /// skill; with none, the roll as it is.
    /// </summary>
    public static int Turn(int roll, int chance, CriticalRoll? critical, Character roller, IRandom random) =>
        critical is null ? (short)roll : Casting.AdjustRoll(roll, chance, SkillLevel(roller, critical.Skill), critical.Share, random);

    /// <summary>A term's value, 0 unless its condition holds.</summary>
    private int Term(FormulaTerm term, in HitScene scene)
    {
        if (!Holds(term.When, term.Beyond, scene))
            return 0;
        var q = term.Stat is null && term.Skill is null && term.Of is null ? 0 : Value(term, scene);
        if (term.WeaponSkill is { } by)
            q *= SkillLevel(Side(term, scene).Sheet, by);
        q -= term.Less;
        if (term.Over is { } over && over > 1)
            q /= over;
        return q * (term.Times ?? 1) + term.Plus;
    }

    /// <summary>What a factor reads, in single precision: the rain's intensity is a fraction.</summary>
    private float Fraction(FormulaFactor factor, in HitScene scene) =>
        factor.Of == FormulaQuantity.Rain ? scene.Rain : Value(factor, scene);

    private static HitSide Side(IFormulaRead read, in HitScene scene) => read.ReadsTarget
        ? scene.Target ?? throw new InvalidOperationException("A shield defence or protection reads only the one defending.")
        : scene.Attacker;

    private int Value(IFormulaRead read, in HitScene scene)
    {
        var c = Side(read, scene).Sheet;
        if (read.Of is { } of)
        {
            var weapon = c.Equipment.Weapon?.Item.Weapon;
            return of switch
            {
                FormulaQuantity.WeaponHit => weapon?.Hit ?? 0,
                FormulaQuantity.WeaponSkill => weapon is null ? 0 : Battle.WeaponSkill(c, weapon),
                FormulaQuantity.WeaponDamage => weapon?.Damage ?? 0,
                FormulaQuantity.Shield => c.Equipment.ShieldDefense,
                FormulaQuantity.ShieldDefence => ShieldDefence(c),
                FormulaQuantity.ShieldProtection => c.Equipment.Shield?.Item.Protection ?? 0,
                FormulaQuantity.ArmorProtection => c.Equipment.Armor?.Item.Protection ?? 0,
                FormulaQuantity.SheetProtection => c.Protection,
                FormulaQuantity.PotionProtection => c.PotionProtection,
                FormulaQuantity.Protection => Protection(c, scene.Behind),
                FormulaQuantity.Tier => Tier(c, read.Stat),
                FormulaQuantity.Distance => scene.Distance,
                FormulaQuantity.Height => scene.Height,
                FormulaQuantity.Step => scene.Step,
                // The rain is read only as a factor's fraction (Fraction): validation refuses it in a sum.
                _ => 0,
            };
        }
        if (read.Stat is { } stat)
            return Stat.TryOf(stat) is { } s ? read.ReadsBase ? c.Stats.Base(s) : c.Stats.Modified(s) : 0;
        return read.Skill is { } skill ? SkillLevel(c, skill) : 0;
    }

    /// <summary>How many of a stat's tiers its modified value is above (<c>Combatant.StrengthTier</c>, <c>0x80062008</c>, for Strength).</summary>
    private static int Tier(Character c, RecordId? stat)
    {
        if (stat is not { } id || Stat.TryOf(id) is not { } s)
            return 0;
        var tiers = c.Rules[s].Tiers ?? [];
        var value = c.Stats.Modified(s);
        for (var i = 0; i < tiers.Count; i++)
        {
            if (value <= tiers[i])
                return i;
        }
        return tiers.Count;
    }

    /// <summary>A skill's or weapon skill's modified level; one no plugin has is 0.</summary>
    private static int SkillLevel(Character c, RecordId skill) =>
        SkillId.TryOf(skill) is { } id ? c.Skills.Modified(id) : 0;

    /// <summary>Whether a condition holds, and the two are more than <paramref name="beyond"/> cells apart.</summary>
    private static bool Holds(HitCondition? when, int? beyond, in HitScene scene)
    {
        if (beyond is { } cells && scene.Distance <= cells)
            return false;
        if (when is not { } condition)
            return true;
        HitSide Target(in HitScene s) => s.Target ?? throw new InvalidOperationException($"{condition} asks of a target, and there's none.");
        return condition switch
        {
            HitCondition.Behind => scene.Behind,
            HitCondition.Front => !scene.Behind,
            HitCondition.Night => scene.Night,
            HitCondition.Day => !scene.Night,
            HitCondition.Clear => scene.WeatherClass == 0,
            HitCondition.Fog => scene.WeatherClass == 1,
            HitCondition.Storm => scene.WeatherClass == 2,
            HitCondition.Exhausted => scene.Attacker.Sheet.Stats.Modified(Stat.Stamina) == 0,
            HitCondition.TargetExhausted => Target(scene).Sheet.Stats.Modified(Stat.Stamina) == 0,
            HitCondition.TargetHeld => Target(scene).Held,
            HitCondition.TargetFree => !Target(scene).Held,
            HitCondition.Moving => scene.Attacker.Moves != 0,
            HitCondition.Still => scene.Attacker.Moves == 0,
            HitCondition.TargetMoving => Target(scene).Moves != 0,
            HitCondition.TargetStill => Target(scene).Moves == 0,
            HitCondition.Moved => scene.Attacker.Moved,
            HitCondition.TargetMoved => Target(scene).Moved,
            _ => false,
        };
    }
}
