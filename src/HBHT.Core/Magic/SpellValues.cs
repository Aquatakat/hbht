using HBHT.Core.Calendar;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Magic;

/// <summary>
/// What the enemies' AI makes of a spell (<c>EnemyAI.SpellValue</c>, <c>0x80057498</c>, ADR 0020): the spell's own value, or with
/// none its first effect's type's, the highest the loaded spells give that type; and 0 when its type finds nothing to do now.
/// The enemies' AI scores spells by it.
/// </summary>
public static class SpellValues
{
    /// <param name="candidates">Those the spell may be cast at (target set B's candidates).</param>
    /// <param name="inPlay">Every combatant in play, which Darkness and Light weigh.</param>
    public static int Value(MagicRules rules, SpellRecord spell, Combatant caster, IReadOnlyList<Combatant> candidates,
        IEnumerable<Combatant> inPlay, PartOfDay partOfDay)
    {
        var effects = spell.Effects ?? [];
        var value = spell.Appeal ?? (effects.Count > 0 ? Default(rules, effects[0].GetType()) : 0);
        foreach (var effect in effects)
        {
            var worth = effect switch
            {
                // 0x8005B734: Remove Poison only when a candidate is poisoned.
                CureEffect cure => candidates.Any(c => c.Sheet.Effects.Any(e => cure.Spells.Contains(e.Source))),
                // 0x8005B60C, 0x8005B6AC: Control Elem and Banishing only at an elemental, Control Zombies at a zombie.
                CharmEffect or BanishEffect => spell.Filter is null || candidates.Any(c => Casting.Allows(spell.Filter, c.Sheet)),
                PartOfDayEffect hold => ChangesAspects(caster.Sheet.Rules, partOfDay, hold.Part) && Balance(caster, inPlay, partOfDay) > 0,
                DispelEffect dispel => Harm(dispel.School, caster, candidates) > 0,
                _ => true,
            };
            if (!worth)
                return 0;
        }
        return value;
    }

    /// <summary>The highest value the loaded spells give a type, by their first effect, for a spell with none of its own.</summary>
    public static int Default(MagicRules rules, Type effect) =>
        rules.Spells.Where(s => s.Appeal is not null && s.Effects is [var first, ..] && first.GetType() == effect)
            .Select(s => s.Appeal!.Value).DefaultIfEmpty(0).Max();

    /// <summary>
    /// Whether holding <paramref name="brought"/> would change which aspects the time is against, by their fighting
    /// (<see cref="AspectRecord.Opposed"/>): the AI casts a <see cref="PartOfDayEffect"/> only then. 1.0 casts Darkness only when it isn't
    /// night and Light only at night (<c>EnemyAI.SpellValue</c>'s 4s, <c>0x80057498</c>), which the base aspects' factors, one for the four
    /// day parts and another for night, say alike; a mod's spell that brings the dusk is cast when the dusk would change who's hindered.
    /// </summary>
    public static bool ChangesAspects(CharacterRules rules, PartOfDay now, PartOfDay brought) =>
        rules.Aspects.Values.Any(a => a.Opposed((int)now) != a.Opposed((int)brought));

    // Darkness by day and Light at night: +1 for each combatant the light now hinders on the caster's side, or helps on the
    // other's, and −1 for the rest (Combatant.AspectOpposesTime, 0x800615B4: a Lunar one is hindered by day, a Solar one at night).
    private static int Balance(Combatant caster, IEnumerable<Combatant> inPlay, PartOfDay partOfDay) => inPlay.Sum(c =>
        (c.Sheet.Rules.AspectOf(c.Sheet.Aspect)?.Opposed((int)partOfDay) == true) == (c.Hostile == caster.Hostile) ? 1 : -1);

    // A dispel: +1 for each of the school's timed effects that harms the caster's side or helps the other's, −1 for the rest.
    private static int Harm(RecordId school, Combatant caster, IReadOnlyList<Combatant> candidates) =>
        candidates.Sum(c => c.Sheet.Effects.Where(e => e.School == school && e.Timer != ActiveEffect.Never)
            .Sum(e => e.Harmful == (c.Hostile == caster.Hostile) ? 1 : -1));
}
