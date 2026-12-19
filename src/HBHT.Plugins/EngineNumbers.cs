using System.Globalization;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>A run of plain flags 1.0's engine writes one of its numbers into, least significant bit first.</summary>
/// <param name="First">The first flag's number.</param>
/// <param name="Bits">How many flags hold the number.</param>
/// <param name="Description">The number, as a sentence names it: "the moon's phase".</param>
/// <param name="Reads">The condition op that reads the number itself, or null for the terrain's, which <c>check.terrain</c> tests by its record.</param>
public sealed record EngineNumber(int First, int Bits, string Description, ScriptOp.Check? Reads = null)
{
    public int Last => First + Bits - 1;

    /// <summary>What a mod that names one of the flags is told: what it was, and what to test in its place.</summary>
    internal string Instead(RecordId flag)
    {
        var op = Reads switch
        {
            ScriptOp.CheckWorld world => $"check.world with value {world.Value}",
            ScriptOp.CheckBestStat best => $"check.bestStat with stat {best.Stat}",
            ScriptOp.CheckBestSkill best => $"check.bestSkill with skill {best.Skill}",
            _ => "check.terrain with the terrain",
        };
        return $"{flag} is no flag here: 1.0 keeps {Description} in it, and the port reads that number itself. Use {op}, in a condition or a flag's Check formula.";
    }
}

/// <summary>
/// The numbers 1.0 keeps in runs of flags, for its derived flags to read back, which the port reads as they are (ADR 0046,
/// docs/systems/flags.md#the-engines-numbers). The runs' flags have no records: the importer makes the formulas over them checks of the
/// numbers, an older save or the original's that has them set loads without them, validation tells a mod that names one what to use, and
/// a save written for the original has them as the original would.
/// </summary>
public static class EngineNumbers
{
    public static EngineNumber MoonPhase { get; } = new(2299, 2, "the moon's phase", new ScriptOp.CheckWorld(WorldValue.MoonPhase));
    public static EngineNumber PartOfDay { get; } = new(2301, 3, "the part of the day", new ScriptOp.CheckWorld(WorldValue.PartOfDay));
    public static EngineNumber DayOfSeason { get; } = new(2304, 6, "the day of the season", new ScriptOp.CheckWorld(WorldValue.DayOfSeason));
    public static EngineNumber Season { get; } = new(2310, 3, "the season", new ScriptOp.CheckWorld(WorldValue.Season));
    public static EngineNumber DayOfWeek { get; } = new(2313, 3, "the day of the week", new ScriptOp.CheckWorld(WorldValue.DayOfWeek));
    public static EngineNumber Week { get; } = new(2316, 3, "the week of the season", new ScriptOp.CheckWorld(WorldValue.Week));
    public static EngineNumber Precipitation { get; } = new(2319, 2, "the rain", new ScriptOp.CheckWorld(WorldValue.Precipitation));
    /// <summary>Four flags for 28 terrains, so those from 16 on wrap round. No formula reads them.</summary>
    public static EngineNumber Terrain { get; } = new(2321, 4, "the terrain");

    /// <summary>
    /// The party's best stats and skills, which derived flags read, but which 1.0 never writes:
    /// <c>Flags.SyncPartyStat</c> (<c>0x8001f9b0</c>) and <c>Flags.SyncPartySkill</c> (<c>0x8001fac8</c>) work out the highest modified
    /// value among the living members, but look the run up in their tables (<c>0x800daf04</c> and <c>0x800daf2c</c>: the first flag, the
    /// last, the number as last written, and the stat or skill) with a count of 0 (<c>0x8001fb0c</c>), so the lookup always
    /// fails. None is set in any checkpoint. The port reads the numbers, the user's choice.
    /// </summary>
    public static IReadOnlyList<EngineNumber> Best { get; } =
    [
        Stat(2325, "Intelligence", 0), Stat(2330, "Willpower", 1), Stat(2335, "Endurance", 3), Stat(2340, "Dexterity", 2), Stat(2345, "Strength", 4),
        Skill(2350, "Mechanic", 4), Skill(2355, "Thief", 8), Skill(2360, "Loremaster", 3), Skill(2365, "Wizard", 11),
    ];

    /// <summary>The numbers 1.0 writes: the calendar's, the rain's and the terrain's.</summary>
    public static IReadOnlyList<EngineNumber> Written { get; } =
        [MoonPhase, PartOfDay, DayOfSeason, Season, DayOfWeek, Week, Precipitation, Terrain];

    /// <summary>Every number 1.0 has a run of flags for.</summary>
    public static IReadOnlyList<EngineNumber> All { get; } = [.. Written, .. Best];

    /// <summary>The number a flag of 1.0's holds a bit of, or null for a flag that's one for itself.</summary>
    public static EngineNumber? Of(RecordId flag) =>
        flag is { Namespace: RecordId.BaseNamespace, Type: RecordTypes.Flag } && int.TryParse(flag.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            ? All.FirstOrDefault(r => n >= r.First && n <= r.Last) : null;

    private static EngineNumber Stat(int first, string name, int stat) =>
        new(first, 5, $"the party's best {name}", new ScriptOp.CheckBestStat(RecordId.Decimal(RecordTypes.Stat, stat)));

    private static EngineNumber Skill(int first, string name, int skill) =>
        new(first, 5, $"the party's best {name}", new ScriptOp.CheckBestSkill(RecordId.Decimal(RecordTypes.Skill, skill)));
}
