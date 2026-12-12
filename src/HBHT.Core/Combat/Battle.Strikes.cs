using HBHT.Plugins;
using System.Numerics;
using HBHT.Core.Calendar;
using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Core.Magic;
using HBHT.Core.Rng;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

/// <summary>What an attack came to (<c>Combatant.ResolveMelee</c> and <c>ResolveRanged</c>).</summary>
/// <param name="Chance">The chance it was rolled against.</param>
/// <param name="Roll">The d100.</param>
/// <param name="Adjusted">The roll after the skill turned it (<c>Combatant.AdjustRoll</c>): under the roll, a critical hit.</param>
/// <param name="Damage">The damage, 0 for a miss.</param>
/// <param name="Behind">Whether the attacker struck from behind (<c>Combatant.IsBehind</c>).</param>
public readonly record struct AttackOutcome(int Chance, int Roll, int Adjusted, int Damage, bool Behind)
{
    /// <summary>Whether it hit: the adjusted roll under the chance.</summary>
    public bool Hit => Adjusted < Chance;

    /// <summary>Whether the log calls it a critical hit: a hit whose roll the skill turned. It does nothing more.</summary>
    public bool Critical => Hit && Roll != Adjusted;
}

// Melee and ranged attacks (combatEntity.cpp, 0x800622C4-0x80063548): the chance, the roll, the damage and the log's lines.
// docs/systems/combat.md's "Melee and ranged" has the original's.
public sealed partial class Battle
{
    private const int AvoidsLine = 0x20, AttacksLine = 0x24, LosesLine = 0x30, LosesOneLine = 0x34, CriticalLine = 0x2C, MissesLine = 0x38;

    private HitFormulas? _formulas;

    /// <summary>
    /// How a blow lands, the combat record's hitting (<see cref="CombatRecord.Hitting"/>, docs/systems/combat-actions.md#an-attack): each attack's chance, critical roll
    /// and damage, the shield defence and protection.
    /// </summary>
    public HitFormulas Formulas => _formulas ??= new HitFormulas(
        _rules.Hitting ?? throw new InvalidOperationException("The combat record has no hitting rules (docs/systems/combat-actions.md#an-attack), which every battle needs."));

    /// <summary>
    /// The attacker's request by its weapon's animation (<c>Combat.AnimationByWeaponClass</c>, <c>0x800D27E0</c>,
    /// <c>Combatant.AnimationForWeapon</c>, <c>0x8005FEE4</c>), 18 for any other.
    /// </summary>
    public static readonly IReadOnlyList<int> AttackRequests = [16, 17, 13, 12, 15, 14];

    /// <summary>The attack request for a weapon animation not in <see cref="AttackRequests"/>.</summary>
    public const int OtherAttackRequest = 18;

    /// <summary>The request a weapon's animation asks of the attacker's body.</summary>
    public static int AttackRequest(int animation) =>
        animation >= 0 && animation < AttackRequests.Count ? AttackRequests[animation] : OtherAttackRequest;

    /// <summary>The weapon a combatant attacks with (the sheet's <c>+0x24</c>): a party member's in hand, an enemy's natural one.</summary>
    public static WeaponStats? WeaponOf(Combatant c) => c.Sheet.Equipment.Weapon?.Item.Weapon;

    /// <summary>
    /// Whether <paramref name="attacker"/> strikes <paramref name="target"/> from behind (<c>Combatant.IsBehind</c>,
    /// <c>0x8005FB54</c>): it faces the target (<c>Combatant.IsAimedAt</c>, <c>0x8005FA44</c>: the point its distance away
    /// along its facing is within half a unit of the target in X and Z, or the two stand at one point), and the target faces away:
    /// their facings' dot product, rounded half away from zero to six places, at least the hitting record's
    /// <see cref="Hitting.BehindDot"/> (1.0's 0.7071, 45°).
    /// </summary>
    public bool IsBehind(Combatant attacker, Combatant target)
    {
        if (!IsAimedAt(attacker, target.Cell))
            return false;
        var dot = Vector2.Dot(attacker.Facing, target.Facing) * 1e6f;
        dot = dot >= 0 ? MathF.Floor(dot + 0.5f) : -MathF.Floor(0.5f - dot);
        return dot / 1e6f >= Formulas.Rules.BehindDot;
    }

    private static bool IsAimedAt(Combatant attacker, Vector2 at)
    {
        var distance = Vector2.Distance(attacker.Cell, at);
        if (distance == 0)
            return true;
        var x = attacker.Facing.X * distance + attacker.Cell.X;
        var z = attacker.Facing.Y * distance + attacker.Cell.Y;
        return x >= at.X - 0.5f && x <= at.X + 0.5f && z >= at.Y - 0.5f && z <= at.Y + 0.5f;
    }

    /// <summary>
    /// The aspect on a chance (<c>Combatant.AspectScale</c>, <c>0x80062CF8</c>), by its record's factors for the part of the day
    /// (<see cref="AspectRecord.Fighting"/>, docs/systems/magic.md#the-records): a Lunar attacker's × 1.25 at night and × 0.75 by day, a Solar one's the other
    /// way round.
    /// </summary>
    public int AspectScale(Character c, int chance) =>
        c.Rules.AspectOf(c.Aspect)?.Fighting is { } factors ? (short)(int)(chance * factors.At((int)PartOfDay)) : chance;

    /// <summary>
    /// An attack's chance (docs/systems/combat-actions.md#an-attack): its formula's terms and factors (<see cref="HitFormulas.Chance"/>), then the attacker's aspect and
    /// the Troubadour's performance, at least the formula's least, as 16 bits as the original's.
    /// </summary>
    /// <param name="distance">The cells between the two, as the attack's caller truncates it.</param>
    public int Chance(AttackRule attack, Combatant a, Combatant t, bool behind, int distance)
    {
        var c = Formulas.Chance(attack.Chance, Scene(a, t, behind, distance));
        c = AspectScale(a.Sheet, c);
        c = Casting.TroubadourScale((short)c, TroubadourBonus, a.Hostile, Performance);
        return Math.Max(attack.Chance.Least, (int)(short)c);
    }

    /// <summary>The chance of a melee attack (<c>Combatant.MeleeChance</c>, <c>0x800622C4</c>), by the hitting record's melee.</summary>
    public int MeleeChance(Combatant a, Combatant t, bool behind) => Chance(Formulas.Rules.Melee, a, t, behind, CellsBetween(a, t));

    /// <summary>The chance of a ranged attack (<c>Combat.RangedChance</c>, <c>0x80062F50</c>), by the hitting record's ranged.</summary>
    public int RangedChance(Combatant a, Combatant t, bool behind) => Chance(Formulas.Rules.Ranged, a, t, behind, CellsBetween(a, t));

    /// <summary>The cells between two combatants, truncated to a byte (<c>Combatant.DistanceTo</c>, <c>0x8006035C</c>).</summary>
    private static int CellsBetween(Combatant a, Combatant t) => (byte)(int)Vector2.Distance(a.Cell, t.Cell);

    /// <summary>What a blow's formulas read of the battle as it stands (<see cref="HitScene"/>).</summary>
    internal HitScene Scene(Combatant a, Combatant t, bool behind, int distance, int step = 0) => new(
        HitSide.Of(a), HitSide.Of(t), behind, PartOfDay == PartOfDay.Night, WeatherClass, Game.Weather.Intensity, HeightDifference(a, t),
        distance, step);

    /// <summary>How much higher the attacker's cell is than the target's, in half units (<see cref="ArenaGrid.HeightDifference"/>).</summary>
    private int HeightDifference(Combatant a, Combatant t) =>
        Grid.HeightDifference(ArenaGrid.CellOf(t.Cell.X), ArenaGrid.CellOf(t.Cell.Y), ArenaGrid.CellOf(a.Cell.X), ArenaGrid.CellOf(a.Cell.Y));

    /// <summary>
    /// A melee attack (<c>Combatant.ResolveMelee</c>, <c>0x800628A4</c>): a d100, which Warrior can turn into a critical
    /// (<see cref="Casting.AdjustRoll"/>); under the chance it hits for <see cref="Damage"/>; either way, a d100 for the weapon
    /// skill's experience; and the log's lines, the attack shown and the result queued. Without a weapon, nothing.
    /// </summary>
    public AttackOutcome ResolveMelee(Combatant a, Combatant t) => Resolve(a, t, ranged: false);

    /// <summary>
    /// A ranged attack (<c>Combatant.ResolveRanged</c>, <c>0x80063324</c>): as <see cref="ResolveMelee"/> with the ranged chance, no
    /// Strength dice or blow from behind in the damage, the experience after the lines, and "misses" for a miss.
    /// </summary>
    public AttackOutcome ResolveRanged(Combatant a, Combatant t) => Resolve(a, t, ranged: true);

    private AttackOutcome Resolve(Combatant a, Combatant t, bool ranged)
    {
        if (WeaponOf(a) is not { } weapon)
            return default;
        var random = Game.Random.Combat;
        var attack = ranged ? Formulas.Rules.Ranged : Formulas.Rules.Melee;
        var behind = IsBehind(a, t);
        var chance = Chance(attack, a, t, behind, CellsBetween(a, t));
        var roll = random.RollD(1, 100);
        var adjusted = HitFormulas.Turn(roll, chance, attack.Critical, a.Sheet, random);
        var skill = WeaponSkill(a.Sheet, weapon);
        var strike = new AttackOutcome(chance, roll, adjusted, 0, behind);
        if (!strike.Hit)
        {
            GainExperience(a, skill, made: false, weapon.Skill);
            LogMiss(a, t, ranged);
            return strike;
        }
        var damage = Damage(a, chance, adjusted, t, attack, behind);
        if (!ranged)
            GainExperience(a, skill, made: true, weapon.Skill);
        var line = Line2(strike.Critical ? CriticalLine : AttacksLine, a, t);
        Write(line);
        Lines.Queue(line);
        if (damage == 0)
            LogMiss(a, t, ranged);
        else
            LogHpLoss(t, damage);
        if (ranged)
            GainExperience(a, skill, made: true, weapon.Skill);
        return strike with { Damage = damage };
    }

    /// <summary>
    /// A hit's damage (<c>Combatant.MeleeDamage</c>, <c>0x80062AE4</c>): the attack's damage formula (<see cref="BlowDamage"/>); through
    /// the target's resistances to the weapon's element; and the weapon's spell as it strikes (<see cref="Strike(Combatant, Combatant)"/>).
    /// </summary>
    private int Damage(Combatant a, int chance, int adjusted, Combatant t, AttackRule attack, bool behind)
    {
        var weapon = WeaponOf(a)!;
        var d = (short)BlowDamage(a, chance, adjusted, t, attack, behind);
        d = (short)ApplyResistance(t, d, weapon.DamageType);
        var proc = Strike(a, t);
        var extra = proc is { Result: CastResult.Damage, Damage: var e } ? e : 0;
        return (short)(extra + d);
    }

    /// <summary>
    /// A hit's damage before the target's resistances, by the attack's damage formula (<see cref="HitFormulas.Damage"/>), its dice drawn on
    /// the combat stream: the margin's step (<see cref="SkillCheckRules.Step"/>) read, and a blow from behind read as from the front where
    /// the formula is <see cref="DamageFormula.Frontal"/>. An attack with no damage does none.
    /// </summary>
    internal int BlowDamage(Combatant a, int chance, int adjusted, Combatant t, AttackRule attack, bool behind)
    {
        if (attack.Damage is not { } formula)
            return 0;
        var step = Game.Rules.Checks.Step((short)(chance - adjusted));
        return Formulas.Damage(formula, Scene(a, t, behind && !formula.Frontal, CellsBetween(a, t), step), Game.Random.Combat);
    }

    /// <summary>
    /// A weapon's damage through the target's resistances (<c>Combatant.ApplyResistance</c>, <c>0x80062704</c>): every resistance of
    /// its own and its gear's that meets the element (<c>ResistanceApplies</c>, <c>0x80061A30</c>: the element itself, Physical for
    /// Cutting and Smashing too, Magic for all the magical ones: <see cref="ElementRecord.Covers"/>), multiplied, the damage truncated
    /// and at least 1 unless one is 0 (immune), none below 0. A weakness makes an enemy's morale due a check. A weapon with no
    /// element meets none.
    /// </summary>
    public static int ApplyResistance(Combatant t, int damage, RecordId? element)
    {
        if (element is not { } e)
            return damage;
        float? product = null;
        foreach (var resistance in t.Sheet.Sheet.Resistances.Concat(t.Sheet.Equipment.Resistances))
        {
            if (t.Sheet.Rules.Elements.GetValueOrDefault(resistance.Element)?.Meets(e) ?? resistance.Element == e)
                product = (product ?? 1) * resistance.Damage;
        }
        if (product is not { } multiplier)
            return damage;
        var d = (short)(int)(damage * multiplier);
        if (multiplier != 0 && d < 1)
            d = 1;
        HitByWeakness(t, multiplier);
        return d < 0 ? 0 : d;
    }

    /// <summary>
    /// A weakness, a product of resistances over 1, makes a check due and costs morale from then on (the AI record's flags 0x12),
    /// on a combatant the AI plays: a blow's (<c>ApplyResistance</c>, <c>0x800627A4</c>) and a spell's damage alike
    /// (<c>Combatant.SpellDamage</c>, <c>0x80064A84</c>).
    /// </summary>
    public static void HitByWeakness(Combatant t, float? multiplier)
    {
        if (multiplier > 1 && t.Ai is { } ai && ai.Flags.HasFlag(AiFlags.Plays))
            ai.Flags |= AiFlags.CheckDue | AiFlags.HitLately;
    }

    /// <summary>
    /// A chance to learn from an attack (<c>Combatant.GainSkillExperience</c>, <c>0x80062650</c>): a d100, always; at or under what the
    /// combat record gives a skill at <paramref name="level"/> (<see cref="CombatRecord.Improvement"/>, docs/systems/combat.md#a-turn), the weapon skill's base
    /// rises a level (<see cref="CharacterSkills.Train"/>).
    /// </summary>
    /// <param name="level">The weapon skill's modified level as the attack was made.</param>
    private void GainExperience(Combatant a, int level, bool made, SkillId weapon)
    {
        if (Game.Random.Combat.RollD(1, 100) <= _rules.Improvement.Chance(level, made))
            a.Sheet.Skills.Train(weapon, 1);
    }

    /// <summary>A weapon skill's chance to learn, as <see cref="GainExperience(Combatant, int, bool, SkillId)"/>; a mod's own weapon skill isn't played, but the roll is.</summary>
    private void GainExperience(Combatant a, int level, bool made, RecordId weapon)
    {
        if (SkillId.TryFromRecord(weapon) is { } id)
            GainExperience(a, level, made, id);
        else
            Game.Random.Combat.RollD(1, 100);
    }

    /// <summary>The modified level of the weapon skill a weapon uses; a mod's own weapon skill, which a character doesn't hold, is 0.</summary>
    internal static int WeaponSkill(Character sheet, WeaponStats weapon) =>
        SkillId.TryFromRecord(weapon.Skill) is { } id ? sheet.Skills.Modified(id) : 0;

    // Combatant.LogMiss and LogMissed: the attack shown, and "avoids the attack" or "misses" queued.
    private void LogMiss(Combatant a, Combatant t, bool ranged)
    {
        Write(Line2(AttacksLine, a, t));
        Lines.Queue(ranged ? Line2(MissesLine, a, t) : Line(AvoidsLine, t));
    }

    // Combatant.LogHpLoss: "loses 1 hit point" or "loses %d hit points" queued.
    private void LogHpLoss(Combatant t, int damage) =>
        Lines.Queue(damage < 2 ? Line(LosesOneLine, t) : Line(LosesLine, t).Replace("%d", damage.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal));

    /// <summary>A line of the combat strings with two combatants' names.</summary>
    private string Line2(int offset, Combatant first, Combatant second)
    {
        var line = CombatText(offset);
        var at = line.IndexOf("%s", StringComparison.Ordinal);
        if (at >= 0)
            line = string.Concat(line.AsSpan(0, at), first.Sheet.Name, line.AsSpan(at + 2));
        at = line.IndexOf("%s", StringComparison.Ordinal);
        if (at >= 0)
            line = string.Concat(line.AsSpan(0, at), second.Sheet.Name, line.AsSpan(at + 2));
        return line;
    }
}
