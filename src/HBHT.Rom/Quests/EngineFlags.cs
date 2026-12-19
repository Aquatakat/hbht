using HBHT.Rom.Db;

namespace HBHT.Rom.Quests;

/// <summary>A flag engine code names directly.</summary>
public sealed record EngineFlag(ushort Flag, string Description);

/// <summary>
/// The flags engine code names directly, from the decomp and checked against 1.0's code. These are
/// facts the importer carries itself (ADR 0008 layer 1). The runs of flags it keeps its numbers in are
/// <see cref="Plugins.EngineNumbers"/>. Tables the code segment holds are read
/// from the ROM instead: see <see cref="EngineTables"/>.
/// </summary>
public static class EngineFlags
{
    /// <summary>Set when a flag with a journal entry turns on (<c>set_journalentry_flag</c>).</summary>
    public const ushort NewJournalEntry = 3617;

    /// <summary>While set, party skill checks in scripts roll 0–21 (<c>DialogEvalCallback</c>). A debug option.</summary>
    public const ushort RandomSkillChecks = 3717;

    /// <summary>Set while the game looks for a camp scene (<c>dialoug_ref_obj_func</c>).</summary>
    public const ushort CampCheck = 4240;

    /// <summary>Camping can be ambushed while set (<c>get_ranger_camping_bool</c>).</summary>
    public const ushort CampAmbushes = 5004;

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
