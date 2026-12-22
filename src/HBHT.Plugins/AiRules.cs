using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// What an AI record asks of its fields together (docs/systems/combat-ai.md#the-ai-record), and what the records that name one ask: a style for every combatant, weights
/// that add to a byte score, morale rows and checks the core can evaluate where they're read, bounds that hold, flee points with names of
/// their own, a party danger not below 0, and an AI where one is named.
/// </summary>
internal static class AiRules
{
    /// <summary>What a reserve can be judged by before it's on the field: its record, the time and the leader.</summary>
    private static readonly MoraleCondition[] ArrivingConditions =
        [MoraleCondition.AspectOpposed, MoraleCondition.LeaderGone, MoraleCondition.LeaderMorale, MoraleCondition.Night, MoraleCondition.Day];

    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set) => record switch
    {
        AiRecord ai => Ai(ai),
        CombatRecord combat => Combat(combat),
        EntityRecord { Combat: { } combat } => Entity(combat),
        _ => [],
    };

    private static IEnumerable<(string, string)> Combat(CombatRecord combat)
    {
        if (combat.Ai is null)
            yield return ("ai", "A battle needs an AI to play its enemies: name an ai record.");
    }

    private static IEnumerable<(string, string)> Entity(EntityCombat combat)
    {
        var swaps = combat.Restyle ?? [];
        if (swaps.GroupBy(s => s.From).FirstOrDefault(g => g.Count() > 1) is { } twice)
            yield return ("combat.restyle", $"{twice.Key} is taken as one style, not {twice.Count()}.");
    }

    private static IEnumerable<(string, string)> Ai(AiRecord ai)
    {
        foreach (var missing in Uncovered(ai.Styles.Table).Take(1))
            yield return ("styles.table", $"No row gives a style to a combatant with {missing}: the table needs a row for every combatant.");

        var s = ai.Scores;
        foreach (var (name, weight) in new[]
        {
            ("ownCell", s.OwnCell), ("flanking", s.Flanking), ("above", s.Above), ("hurt", s.Hurt), ("rangedTarget", s.RangedTarget),
            ("ally", s.Ally), ("spellTarget", s.SpellTarget), ("spellLevel", s.SpellLevel),
        })
        {
            if (weight is < 0 or > 255)
                yield return ($"scores.{name}", "A weight adds to a score of a byte: it's from 0 to 255.");
        }

        var morale = ai.Morale;
        if (morale.Least > morale.Most)
            yield return ("morale.least", "Morale is held from its least to its most, which isn't below it.");
        if (morale.Roll.DiceCount < 1 || morale.Roll.Sides < 1)
            yield return ("morale.roll", "Morale is rolled against a die of a side at least.");
        for (var i = 0; i < morale.Rows.Count; i++)
        {
            foreach (var message in Row(morale.Rows[i], arriving: false))
                yield return ($"morale.rows[{i}]", message);
        }
        for (var i = 0; i < morale.Arriving.Count; i++)
        {
            foreach (var message in Row(morale.Arriving[i], arriving: true))
                yield return ($"morale.arriving[{i}]", message);
        }
        for (var i = 0; i < morale.Checks.Count; i++)
        {
            var check = morale.Checks[i];
            if (check.When.Concat(check.Unless ?? []).Contains(MoraleCondition.LeaderMorale))
                yield return ($"morale.checks[{i}]", "A check can't ask the leader's morale, which needs a least and a most: a morale row can.");
        }

        if (ai.Flight.Turns < 1)
            yield return ("flight.turns", "A flight lasts a turn at least.");
        if (ai.Flight.LeaveWithin < 0 || ai.Flight.WalkWithin < 0)
            yield return ("flight", "How near a flee point is near enough isn't below 0.");
        if (ai.Flight.Points < 0)
            yield return ("flight.points", "An arena's flee points aren't fewer than none.");
        if (string.IsNullOrEmpty(ai.Flight.KeyTemplate))
            yield return ("flight.name", "A flee point is found by its name: give one.");
        else if (ai.Flight.Points > 1 && !ai.Flight.KeyTemplate.Contains("{n}", StringComparison.Ordinal))
            yield return ("flight.name", "A flee point's name needs its {n}, or every point would share one.");
        if (ai.Danger.BlastRadii < 0)
            yield return ("danger.blastRadii", "How far apart a blast spell makes the enemies keep isn't below 0.");
        if (ai.Approach < 0)
            yield return ("approach", "How far past touching a target the AI walks straight at it isn't below 0.");
        if (ai.Arms.Wields.Count == 0)
            yield return ("arms.wields", "A combatant wields from a slot at least.");
        if (ai.Arms.Wields.Distinct().Count() != ai.Arms.Wields.Count)
            yield return ("arms.wields", "Each slot is tried once.");
        foreach (var (path, message) in ai.Mind is { } mind ? Mind(mind) : [])
            yield return ($"mind.{path}", message);
    }

    private static IEnumerable<(string, string)> Mind(MindRules mind)
    {
        if (mind.Clever <= mind.Dull)
            yield return ("clever", "The cleverest have more Intelligence than the dullest: clever is above dull.");
        foreach (var (name, number) in new[]
        {
            ("resolve", mind.Resolve), ("resolvePerMorale", mind.ResolvePerMorale), ("exposure", mind.Exposure), ("unsteady", mind.Unsteady), ("crowd", mind.Crowd), ("spent", mind.Spent), ("gathers", mind.Gathers), ("heavy", mind.Heavy), ("reel", mind.Reel), ("craft", mind.Craft), ("hurt", mind.Hurt),
            ("friendFelled", mind.FriendFelled), ("leaderFelled", mind.LeaderFelled), ("greatSpell", mind.GreatSpell), ("success", mind.Success),
            ("company", mind.Company), ("near", mind.Near), ("caution", mind.Caution), ("blur", mind.Blur), ("torn", mind.Torn),
        })
        {
            if (!(number >= 0))
                yield return (name, "It isn't below 0.");
        }
        if (mind.Recovery is not (>= 0 and <= 1))
            yield return ("recovery", "It's a share, from 0 to 1.");
        if (mind.MostHeld < 0)
            yield return ("mostHeld", "It holds back no fewer than 0 turns running.");
    }

    private static IEnumerable<string> Row(MoraleRow row, bool arriving)
    {
        var leader = row.When is MoraleCondition.LeaderGone or MoraleCondition.LeaderMorale;
        if (row.When == MoraleCondition.LeaderMorale)
        {
            if (row.Least is null && row.Most is null)
                yield return "The leader's morale is asked between a least and a most: give either.";
            if (row.Least > row.Most)
                yield return "The leader's least morale isn't above its most.";
        }
        else if (row.Least is not null || row.Most is not null)
        {
            yield return "Only the leader's morale has a least and a most.";
        }
        if (arriving)
        {
            if (!ArrivingConditions.Contains(row.When))
                yield return $"A reserve arriving isn't on the field yet: it's judged by {string.Join(", ", ArrivingConditions)} alone.";
            if (row.Own)
                yield return "A reserve's arriving is its own check: own says nothing there.";
        }
        else if (leader && !row.Own)
        {
            yield return "The leader's own morale is worked out without its own say: a row about the leader is own.";
        }
        if (row.When == MoraleCondition.CheckDue)
            yield return "Working morale out clears the check due before its rows are read: only a check asks it.";
    }

    /// <summary>The combatants, as the style table asks of them, that no row gives a style.</summary>
    private static IEnumerable<string> Uncovered(IReadOnlyList<StyleRow> table)
    {
        foreach (var weapon in Enum.GetValues<AiWeapon>())
            foreach (var spells in (bool[])[false, true])
                foreach (var clever in (bool[])[false, true])
                    foreach (var nearAndFar in weapon == AiWeapon.Ranged ? (bool[])[false, true] : [false])
                    {
                        if (!table.Any(r => r.Matches(weapon, spells, clever, nearAndFar)))
                            yield return $"{(weapon == AiWeapon.None ? "no weapon" : $"a {weapon.ToString().ToLowerInvariant()} weapon{(nearAndFar ? " that strikes in melee too" : "")}")}, "
                                + $"{(spells ? "spells" : "no spells")} and {(clever ? "wits" : "no wits")}";
                    }
    }
}
