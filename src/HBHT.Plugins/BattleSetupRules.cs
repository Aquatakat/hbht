using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// What a battle's setup and ending ask of their fields (docs/systems/combat.md#the-arenas, #in-and-out), which their shapes alone can't say:
/// the arenas' convention names a point and has a set for every pace, an ally's letter is a letter, a battle's own spared loss only where
/// it's spared, and map objects' memory has room and lasts (docs/systems/saves.md#map-objects-memory).
/// </summary>
internal static class BattleSetupRules
{
    /// <summary>The directions a combatant faces, 0–7 (<c>Battle.Directions</c>).</summary>
    private const int Directions = 8;

    /// <summary>The memories a save as the original's has room for (the Controller Pak's chart, <c>PakSave.ChartEntries</c>).</summary>
    private const int ChartRoom = 19;

    /// <summary>The longest a memory can last: its lifetime is a signed byte.</summary>
    private const int LongestMemory = sbyte.MaxValue;

    /// <summary>The hours of a day, which a spared loss wakes in.</summary>
    private const int HoursADay = 24;

    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set) => record switch
    {
        CombatRecord combat => Combat(combat),
        EntityRecord { Combat: { } combat } => Entity(combat),
        GameRecord game => Memory(game.Memory),
        ScriptRecord script => [.. Rules("battleRules", script.BattleRules), .. Paces(script, set)],
        ChunkRecord chunk => chunk.Objects.OfType<PartyObject>().SelectMany(o => Rules($"objects[{o.Index}].battleRules", o.BattleRules)),
        _ => [],
    };

    private static IEnumerable<(string, string)> Combat(CombatRecord combat)
    {
        if (combat.Fleeing is null)
            yield return ("fleeing", "A battle needs to know when the party may flee, by where it comes from.");
        if (combat.Spawns is not { } spawns)
        {
            yield return ("spawns", "A battle needs the arenas' convention: where each side starts.");
            yield break;
        }
        foreach (var part in new[] { "{side}", "{set}", "{letter}" })
        {
            if (!spawns.Name.Contains(part, StringComparison.Ordinal))
                yield return ("spawns.name", $"A spawn's name needs its {part}, or two spawns would share a name.");
        }
        if (string.IsNullOrEmpty(spawns.Party) || string.IsNullOrEmpty(spawns.Enemies) || spawns.Party == spawns.Enemies)
            yield return ("spawns.party", "The two sides need words of their own, which aren't the same.");
        if (spawns.Sets.Count == 0)
            yield return ("spawns.sets", "The sides need a set to start in.");
        if (spawns.Sets.Any(s => s < 0) || spawns.Reserves.Any(s => s < 0))
            yield return ("spawns.sets", "A set's number isn't below 0.");
        if (spawns.Reserves.Count == 0)
            yield return ("spawns.reserves", "The reserves need a set to come in at.");
        foreach (var (request, pace) in spawns.Paces)
        {
            if (request.Type != RecordTypes.Request)
                yield return ($"spawns.paces.{request}", $"A pace is noted by what the player's doing, and {request} isn't a request.");
            if (pace < 0 || pace >= spawns.Sets.Count)
                yield return ($"spawns.paces.{request}", $"A pace is one the sets have a set for: 0 to {spawns.Sets.Count - 1}.");
        }
        if (spawns.Approaches.Count == 0)
        {
            yield return ("spawns.approaches", "A battle is come to somehow: the approaches need one at least.");
            yield break;
        }
        for (var i = 0; i < spawns.Approaches.Count; i++)
        {
            foreach (var (side, range) in new[] { ("party", spawns.Approaches[i].Party), ("enemies", spawns.Approaches[i].Enemies) })
            {
                if (range.From < 0 || range.To >= Directions || range.From > range.To)
                    yield return ($"spawns.approaches[{i}].{side}", $"A side faces one of the directions 0 to {Directions - 1}, from the least to the most.");
            }
        }
        foreach (var (field, value) in new[] { ("facing", spawns.Facing), ("behind", spawns.Behind), ("ambush", spawns.Ambush) })
        {
            if (value < 0 || value >= spawns.Approaches.Count)
                yield return ($"spawns.{field}", $"The byte names an approach: 0 to {spawns.Approaches.Count - 1}.");
        }
    }

    private static IEnumerable<(string, string)> Entity(EntityCombat combat)
    {
        if (combat.SpawnLetter is not { } letter)
            yield break;
        if (letter is not [>= 'a' and <= 'z'])
            yield return ("combat.spawnLetter", "A spawn's letter is one of a to z.");
        if (!combat.FightsForParty)
            yield return ("combat.spawnLetter", "Only one who fights for the party starts at a letter of its own.");
    }

    private static IEnumerable<(string, string)> Memory(MemoryRules? memory)
    {
        if (memory is null)
        {
            yield return ("memory", "The game needs to know how much map objects remember, and for how long.");
            yield break;
        }
        if (memory.Slots is < 1 or > ChartRoom)
            yield return ("memory.slots", $"Map objects remember 1 to {ChartRoom} things, all a save as the original's has room for.");
        foreach (var (field, loads) in new[]
        {
            ("lines", memory.Lines), ("checks", memory.Checks), ("opened", memory.Opened), ("beaten", memory.Beaten), ("putOut", memory.PutOut),
        })
        {
            if (loads is < 1 or > LongestMemory)
                yield return ($"memory.{field}", $"A memory lasts 1 to {LongestMemory} map loads: at 0 it's forgotten as it's made.");
        }
    }

    private static IEnumerable<(string, string)> Rules(string at, BattleRules? rules)
    {
        if (rules is null)
            yield break;
        if (!rules.NonLethal && (rules.SparedLine is not null || rules.Wakes is not null))
            yield return (at, "Only a battle that's spared when it's lost (nonLethal) has a spared line or a waking hour.");
        if (rules.SparedFrames < 0)
            yield return ($"{at}.sparedFrames", "A spared loss holds the field 0 frames or more.");
        if (rules.Wakes is < 0 or >= HoursADay)
            yield return ($"{at}.wakes", $"The party wakes at an hour of the day, 0 to {HoursADay - 1}.");
    }

    /// <summary>A script's paces are each one the arenas' convention has a set for.</summary>
    private static IEnumerable<(string, string)> Paces(ScriptRecord script, PluginSet set)
    {
        if (set.TrySingleton<CombatRecord>()?.Spawns is not { Sets.Count: var sets })
            yield break;
        foreach (var node in script.Nodes)
        {
            var ops = (node.Setup ?? []).Select((op, i) => ($"nodes[{node.Index}].setup[{i}]", op));
            if (node.Effect is { } effect)
                ops = ops.Append(($"nodes[{node.Index}].effect", effect));
            foreach (var (path, op) in ops)
            {
                if (op is ScriptOp.BattleAnimationByte { Value: var pace } && (pace < 0 || pace >= sets))
                    yield return (path, $"A battle's pace is one the combat record's spawns have a set for: 0 to {sets - 1}.");
            }
        }
    }
}
