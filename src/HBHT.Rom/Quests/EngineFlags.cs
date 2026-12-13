using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Db;

namespace HBHT.Rom.Quests;

/// <summary>A run of plain flags that engine code writes, rather than any data.</summary>
/// <param name="Bits">How many flags hold the value, least significant bit first.</param>
/// <param name="Reads">The condition op that reads the number itself, which formulas over the run become (ADR 0046), or null for none.</param>
public sealed record EngineFlagRange(ushort First, int Bits, string Description, ScriptOp.Check? Reads = null)
{
    public ushort Last => (ushort)(First + Bits - 1);
}

/// <summary>A flag engine code names directly.</summary>
public sealed record EngineFlag(ushort Flag, string Description);

/// <summary>
/// The flags engine code names directly, from the decomp and checked against 1.0's code. These are
/// facts the importer carries itself (ADR 0008 layer 1). Tables the code segment holds are read
/// from the ROM instead: see <see cref="EngineTables"/>.
/// </summary>
public static class EngineFlags
{
    // The runs of flags the engine writes its state into (SetFlagArray_on_Time, set_weather_flags
    // and set_terrain_flags). The importer makes a formula over one a comparison with the number (ADR 0046).
    public static EngineFlagRange MoonPhase { get; } = new(2299, 2, "Moon phase", new ScriptOp.CheckWorld(WorldValue.MoonPhase));
    public static EngineFlagRange TimeOfDay { get; } = new(2301, 3, "Time of day", new ScriptOp.CheckWorld(WorldValue.PartOfDay));
    public static EngineFlagRange DayOfSeason { get; } = new(2304, 6, "Day of the season", new ScriptOp.CheckWorld(WorldValue.DayOfSeason));
    public static EngineFlagRange Season { get; } = new(2310, 3, "Season", new ScriptOp.CheckWorld(WorldValue.Season));
    public static EngineFlagRange DayOfWeek { get; } = new(2313, 3, "Day of the week", new ScriptOp.CheckWorld(WorldValue.DayOfWeek));
    public static EngineFlagRange Week { get; } = new(2316, 3, "Week of the season", new ScriptOp.CheckWorld(WorldValue.Week));
    public static EngineFlagRange Rain { get; } = new(2319, 2, "Rain", new ScriptOp.CheckWorld(WorldValue.Precipitation));
    // Four flags for 28 terrain types, so types from 16 on wrap round. No formula reads them.
    public static EngineFlagRange Terrain { get; } = new(2321, 4, "Terrain type");

    /// <summary>Set when a flag with a journal entry turns on (<c>set_journalentry_flag</c>).</summary>
    public const ushort NewJournalEntry = 3617;

    /// <summary>While set, party skill checks in scripts roll 0–21 (<c>DialogEvalCallback</c>). A debug option.</summary>
    public const ushort RandomSkillChecks = 3717;

    /// <summary>Set while the game looks for a camp scene (<c>dialoug_ref_obj_func</c>).</summary>
    public const ushort CampCheck = 4240;

    /// <summary>Camping can be ambushed while set (<c>get_ranger_camping_bool</c>).</summary>
    public const ushort CampAmbushes = 5004;

    /// <summary>
    /// Runs of flags for the party's best stats and skills, which derived flags read, but which 1.0 never writes:
    /// <c>Flags.SyncPartyStat</c> (<c>0x8001f9b0</c>) and <c>Flags.SyncPartySkill</c> (<c>0x8001fac8</c>) work out the highest modified
    /// value among the living members, but look the run up in their tables (<c>0x800daf04</c> and <c>0x800daf2c</c>: the first flag, the last, the number as last written, and the stat or skill) with a count of 0 (<c>0x8001fb0c</c>), so the lookup always
    /// fails. None is set in any checkpoint. The port reads the numbers, the user's choice.
    /// </summary>
    public static IReadOnlyList<EngineFlagRange> Best { get; } =
    [
        new(2325, 5, "Party's best Intelligence", new ScriptOp.CheckBestStat(RecordId.Decimal(RecordTypes.Stat, 0))),
        new(2330, 5, "Party's best Willpower", new ScriptOp.CheckBestStat(RecordId.Decimal(RecordTypes.Stat, 1))),
        new(2335, 5, "Party's best Endurance", new ScriptOp.CheckBestStat(RecordId.Decimal(RecordTypes.Stat, 3))),
        new(2340, 5, "Party's best Dexterity", new ScriptOp.CheckBestStat(RecordId.Decimal(RecordTypes.Stat, 2))),
        new(2345, 5, "Party's best Strength", new ScriptOp.CheckBestStat(RecordId.Decimal(RecordTypes.Stat, 4))),
        new(2350, 5, "Party's best Mechanic", new ScriptOp.CheckBestSkill(RecordId.Decimal(RecordTypes.Skill, 4))),
        new(2355, 5, "Party's best Thief", new ScriptOp.CheckBestSkill(RecordId.Decimal(RecordTypes.Skill, 8))),
        new(2360, 5, "Party's best Loremaster", new ScriptOp.CheckBestSkill(RecordId.Decimal(RecordTypes.Skill, 3))),
        new(2365, 5, "Party's best Wizard", new ScriptOp.CheckBestSkill(RecordId.Decimal(RecordTypes.Skill, 11))),
    ];

    /// <summary>Every number 1.0 keeps in a run of flags (<c>gameStateFunnel.cpp</c>).</summary>
    public static IReadOnlyList<EngineFlagRange> Numbers { get; } =
        [MoonPhase, TimeOfDay, DayOfSeason, Season, DayOfWeek, Week, Rain, Terrain, .. Best];

    /// <summary>
    /// Winning a battle with one of these entities in its first four enemy slots sets the flag
    /// (<c>set_boss_flag</c>). It applies to every battle won, however it started.
    /// </summary>
    public static IReadOnlyDictionary<ItemId, ushort> BossFlags { get; } = new Dictionary<ItemId, ushort>
    {
        [new(0x021D)] = 154,  // Kitarak
        [new(0x0224)] = 3204, // Pochanargat
        [new(0x0213)] = 458,  // Shamsuk (the decomp's Ehud)
        [new(0x0297)] = 3738, // Ksathra
        [new(0x0296)] = 3737, // Shatrevar
        [new(0x0295)] = 3736, // Mehrdad
        [new(0x0294)] = 3735, // Golnar
        [new(0x0293)] = 3734, // Nasim
        [new(0x0292)] = 3733, // Behrooz
        [new(0x0298)] = 3739, // Assim
        [new(0x0262)] = 533,  // Lugash
    };

    /// <summary>The help menu's script, which only code starts (<c>gametrek.cpp</c>): the game record's <c>help</c>.</summary>
    public const int HelpScript = 1355;

    /// <summary>Other flags the engine sets.</summary>
    public static IReadOnlyList<EngineFlag> Writes { get; } =
    [
        new(NewJournalEntry, "A new journal entry is waiting"),
        new(CampCheck, "Checking for camp dialogue"),
        new(47, "Awoke in Oriana's hut"),
        new(566, "Merged with the Shadow in combat"),
        new(622, "Sholeh is dead"),
        // 3611 and 3612 are set the first time each happens, for the help on spells and on potions.
        new(3611, "Learned a spell from a trainer"),
        new(3612, "Bought a potion"),
        // The cheats (docs/hardcoded-content.md#cheats): !SLASHING and !DARKSIDE show an item; retail allows !CHEATER and !BINGO once each.
        new(3673, "Used the !SLASHING cheat"),
        new(3675, "Used the !DARKSIDE cheat"),
        new(3693, "Used the !CHEATER cheat"),
        new(3694, "Used the !BINGO cheat"),
    ];

    /// <summary>Flags engine code reads, apart from those it also writes.</summary>
    public static IReadOnlyList<EngineFlag> Reads { get; } =
    [
        // What the engine does with each: 590 is Alaron's True Name.
        new(590, "Alaron has his True Name"),
        // 3442: as the Rooughah scene (Borg13 1268) ends, the Roog cinematic plays if it is set.
        new(3442, "Played the whole song for Rooughah"),
        new(RandomSkillChecks, "Skill checks roll at random"),
        // 5004: camping can be ambushed.
        new(CampAmbushes, "At least two of Abrecan, Godric and Rheda are in the party"),
        // 5017: the lighthouse chunks swap to their lit scenes.
        new(5017, "The lighthouse is lit"),
        // Read after some map object actions, only to bring the network up to date; the result is never used.
        new(5626, "Journal entry 70 is listed"),
    ];

    /// <summary>
    /// Derived flags from here on are journal triggers: flag <c>JournalTriggers + i</c> turns on with
    /// journal entry <c>i</c>'s flag, and turning on shows the "new entry" notice.
    /// </summary>
    public const ushort JournalTriggers = 5556;
}
