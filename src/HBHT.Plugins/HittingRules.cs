using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// What the combat record's hitting asks of its formulas together (docs/systems/combat-actions.md#an-attack), which their shapes alone can't say: each term reads one
/// thing, or is a constant; a factor is one of its three kinds; and each formula reads only what it can be evaluated with.
/// </summary>
internal static class HittingRules
{
    /// <summary>Where a term or factor is read.</summary>
    private enum Place
    {
        Chance,
        Damage,
        ShieldDefence,
        Protection,
    }

    public static IEnumerable<(string Path, string Message)> Problems(Hitting hitting)
    {
        foreach (var (key, attack) in new[] { ("melee", hitting.Melee), ("ranged", hitting.Ranged), ("thrown", hitting.Thrown) })
        {
            var at = $"hitting.{key}";
            foreach (var problem in Terms($"{at}.chance.terms", attack.Chance.Terms, Place.Chance))
                yield return problem;
            var factors = attack.Chance.Factors ?? [];
            for (var i = 0; i < factors.Count; i++)
            {
                foreach (var message in Factor(factors[i]))
                    yield return ($"{at}.chance.factors[{i}]", message);
            }
            if (attack.Critical is { } critical)
            {
                if (!IsSkill(critical.Skill))
                    yield return ($"{at}.critical.skill", "A critical roll is turned by a skill or a weapon skill.");
                if (critical.Share < 0)
                    yield return ($"{at}.critical.share", "A critical roll's share of the chance isn't below 0.");
            }
            if (key == "thrown")
            {
                if (attack.Damage is not null)
                    yield return ($"{at}.damage", "A throw's damage is its flask's blast: it has no damage formula.");
            }
            else if (attack.Damage is not { } damage)
            {
                yield return ($"{at}.damage", "A melee blow and a shot do damage: they need a damage formula.");
            }
            else
            {
                if (damage.Sides < 1)
                    yield return ($"{at}.damage.sides", "A die has a side at least.");
                if (damage.Dice.Count == 0)
                    yield return ($"{at}.damage.dice", "A hit rolls dice: the dice need a term.");
                foreach (var problem in Terms($"{at}.damage.dice", damage.Dice, Place.Damage))
                    yield return problem;
                foreach (var problem in Terms($"{at}.damage.terms", damage.Terms, Place.Damage))
                    yield return problem;
            }
        }
        foreach (var problem in Terms("hitting.shieldDefence", hitting.ShieldDefence, Place.ShieldDefence))
            yield return problem;
        foreach (var problem in Terms("hitting.protection.terms", hitting.Protection.Terms, Place.Protection))
            yield return problem;
        foreach (var problem in Terms("hitting.protection.then", hitting.Protection.Then ?? [], Place.Protection))
            yield return problem;
        if (hitting.BehindDot is < -1 or > 1)
            yield return ("hitting.behindDot", "The facings' dot product a blow from behind needs is between −1 and 1.");
    }

    private static IEnumerable<(string, string)> Terms(string at, IReadOnlyList<FormulaTerm> terms, Place place)
    {
        for (var i = 0; i < terms.Count; i++)
        {
            foreach (var message in Term(terms[i], place))
                yield return ($"{at}[{i}]", message);
        }
    }

    private static IEnumerable<string> Term(FormulaTerm term, Place place)
    {
        var reads = Reads(term);
        if (reads == 0 && term.Plus == 0)
            yield return "A term reads a stat, a skill or a quantity (of), or is a constant (plus).";
        if (term.BySkill is { } by && (reads == 0 || !IsSkill(by)))
            yield return "bySkill multiplies what a term reads by a skill's or weapon skill's level.";
        if (term.Over is < 1)
            yield return "A term is divided (over) by 1 at least.";
        if (term.Of == FormulaQuantity.Rain)
            yield return "Rain is a fraction: only a factor reads it.";
        foreach (var message in Read(term, place))
            yield return message;
        foreach (var message in Condition(term.When, term.Beyond, place))
            yield return message;
    }

    private static IEnumerable<string> Factor(FormulaFactor factor)
    {
        var kinds = (factor.Times is null ? 0 : 1) + (factor.Per is null ? 0 : 1) + (factor.Share is null ? 0 : 1);
        var reads = Reads(factor);
        if (kinds != 1)
            yield return "A factor is one of times, per and share.";
        else if (factor.Times is not null && reads > 0)
            yield return "A factor of times reads nothing; per and share read what they're per.";
        else if (factor.Times is null && reads == 0)
            yield return "A factor of per or share reads what it's per: a stat, a skill or a quantity (of).";
        foreach (var message in Read(factor, Place.Chance))
            yield return message;
        foreach (var message in Condition(factor.When, factor.Beyond, Place.Chance))
            yield return message;
    }

    /// <summary>How many things a term or factor reads: a stat beside a <see cref="FormulaQuantity.Tier"/> names its tiers.</summary>
    private static int Reads(IFormulaRead read) =>
        (read.Stat is null || read.Of == FormulaQuantity.Tier ? 0 : 1) + (read.Skill is null ? 0 : 1) + (read.Of is null ? 0 : 1);

    private static IEnumerable<string> Read(IFormulaRead read, Place place)
    {
        if (Reads(read) > 1)
            yield return "A term or factor reads one thing: a stat, a skill or a quantity (of).";
        if (read.Stat is { } stat && stat.Type != RecordTypes.Stat)
            yield return $"{stat} isn't a stat.";
        if (read.Skill is { } skill && !IsSkill(skill))
            yield return $"{skill} isn't a skill or a weapon skill.";
        if (read.Of == FormulaQuantity.Tier && read.Stat is null)
            yield return "A tier is of a stat: name it (stat).";
        if (read.Base && (read.Stat is null || read.Of is not null))
            yield return "base reads a stat's base value.";
        var defending = place is Place.ShieldDefence or Place.Protection;
        if (defending && read.Target)
            yield return "A shield defence or protection reads the one defending: it has no target.";
        if (read.Of is { } of)
        {
            if (of == FormulaQuantity.Step && place != Place.Damage)
                yield return "Only damage reads the hit's step.";
            if (defending && of is FormulaQuantity.Distance or FormulaQuantity.Height or FormulaQuantity.Rain or FormulaQuantity.Step)
                yield return "A shield defence or protection is the one defending's alone: it reads no distance, height, rain or step.";
            if (place == Place.Protection && of == FormulaQuantity.Protection)
                yield return "Protection can't read itself.";
            if (place == Place.ShieldDefence && of is FormulaQuantity.ShieldDefence or FormulaQuantity.Protection)
                yield return "A shield defence can't read itself, or protection, which may read it.";
        }
    }

    private static IEnumerable<string> Condition(HitCondition? when, int? beyond, Place place)
    {
        if (place == Place.ShieldDefence && (when is not null || beyond is not null))
            yield return "A shield defence is the one defending's alone: it hangs on no condition.";
        else if (place == Place.Protection && (when is not (null or HitCondition.Behind or HitCondition.Front) || beyond is not null))
            yield return "Protection hangs only on whether the blow is from behind (Behind or Front).";
        if (beyond is < 0)
            yield return "A distance (beyond) isn't below 0 cells.";
    }

    private static bool IsSkill(RecordId id) => id.Type is RecordTypes.Skill or RecordTypes.WeaponSkill;
}
