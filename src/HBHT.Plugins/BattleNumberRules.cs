using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// What a battle's numbers ask of their fields (docs/systems/combat.md#a-turn), which their shapes alone can't say: rounds and fields that go by a stat
/// characters hold and whose record has the table, counts there's room for, tables that rise, and chances that aren't below 0.
/// </summary>
internal static class BattleNumberRules
{
    /// <summary>The enemies there's room for in a battle's list, and on its field (<c>Battle.MaxEnemies</c>, <c>Battle.OnField</c>).</summary>
    private const int ListRoom = 12, FieldRoom = 4;

    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set) => record switch
    {
        CombatRecord combat => Combat(combat, set),
        StatRecord stat => Stat(stat),
        MagicRecord magic => Improvement("improvement", magic.Improvement),
        SkillRecord { Actions: { } actions } => actions.SelectMany(a => (a.Effects ?? []).OfType<PerformanceEffect>()
            .SelectMany(p => p.Improvement is { } improvement ? Improvement($"actions[{a.Key}].effects", improvement) : [])),
        LootRecord { Reagents.Count: 0 } => [("reagents", "A loot table's reagent is one of these: name one at least, or leave them out for spice, herb and gemstone.")],
        _ => [],
    };

    private static IEnumerable<(string, string)> Combat(CombatRecord combat, PluginSet set)
    {
        var round = combat.Round;
        if (Held(round.TurnsBy) is { } turnsBy)
            yield return ("round.turnsBy", turnsBy);
        else if (round.TurnsBy.Type == RecordTypes.Stat && set.TryGet<StatRecord>(round.TurnsBy) is { } stat && stat.Turns is not { Count: > 0 })
            yield return ("round.turnsBy", $"{round.TurnsBy} gives no turns a round: its record needs its turns.");
        for (var i = 0; i < round.Acting.Count; i++)
        {
            if (Held(round.Acting[i]) is { } acting)
                yield return ($"round.acting[{i}]", acting);
        }
        if (round.ClockTicks < 0)
            yield return ("round.clockTicks", "A turn doesn't move the clock back.");

        var field = combat.Field;
        if (Held(field.By) is { } fieldBy)
            yield return ("field.by", fieldBy);
        else if (field.By.Type == RecordTypes.Stat && set.TryGet<StatRecord>(field.By) is { } stat && stat.Field is not { Count: > 0 })
            yield return ("field.by", $"{field.By} gives no field: its record needs its field.");
        if (field.Held < 0 || field.Held > field.Most)
            yield return ("field.held", "A field held is from 0 cells to the most a field has.");
        if (field.Reach < 0)
            yield return ("field.reach", "A reach isn't below 0.");
        if (field.ShootBeyond < 0)
            yield return ("field.shootBeyond", "A distance isn't below 0 cells.");

        var enemies = combat.Enemies;
        if (enemies.Most is < 1 or > ListRoom)
            yield return ("enemies.most", $"A battle has room for 1 to {ListRoom} enemies.");
        if (enemies.OnField is < 1 or > FieldRoom)
            yield return ("enemies.onField", $"A field has room for 1 to {FieldRoom} enemies at once.");
        if (enemies.Trim.Any(t => t is not (>= 0 and <= 1)))
            yield return ("enemies.trim", "The share of a kind that's spared is from 0 to 1.");

        foreach (var problem in Improvement("improvement", combat.Improvement))
            yield return problem;
    }

    private static IEnumerable<(string, string)> Stat(StatRecord stat)
    {
        if (stat.Turns is { } turns)
        {
            if (turns.Zip(turns.Skip(1)).Any(p => p.First.From >= p.Second.From))
                yield return ("turns", "A stat's bands of turns rise, each from above the one before.");
            if (turns.Any(b => b.Turns < 0 || b.Alternate < 0))
                yield return ("turns", "A band gives 0 turns a round or more.");
        }
        if (stat.Field is { } field && field.Zip(field.Skip(1)).Any(p => p.First > p.Second))
            yield return ("field", "A stat's field thresholds rise or repeat, none below the one before.");
    }

    private static IEnumerable<(string, string)> Improvement(string at, UseImprovement improvement)
    {
        if (improvement.Above < 0 || improvement.Failed < 0 || improvement.Share < 0)
            yield return (at, "A chance to improve by use has no points, failed or share below 0.");
    }

    /// <summary>What's wrong with a stat a battle reads of a combatant: characters hold the original's seven alone (docs/systems/characters.md#the-records).</summary>
    private static string? Held(RecordId stat) =>
        stat.Type == RecordTypes.Stat && stat.Namespace != RecordId.BaseNamespace ? $"{stat} is a stat no character holds: they hold the original's alone." : null;
}
