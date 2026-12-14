using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.TestSupport;

/// <summary>
/// 1.0's rounds, fields, enemies, rewards, learning by use, spawns and fleeing (docs/systems/combat.md#a-turn), and map objects' memory, as the importer writes them (<c>BattleFacts</c>, and the ROM's
/// tables), for the records tests make by hand. A real-data test holds this copy to the import's.
/// </summary>
public static class BattleData
{
    public static readonly RoundRules Round = new(Stat(2), [Stat(0), Stat(1), Stat(2), Stat(4)], ClockTicks: 600);

    public static readonly FieldRules Field = new(Stat(2), Most: 13, Held: 1, Reach: 0.75f, ShootBeyond: 2);

    public static readonly EnemyCounts Enemies = new(Most: 12, OnField: 4, [0.3f, 0.2f, 0.1f]);

    public static readonly BattleRewards Rewards = new(Shared: false, PaysWhenFled: true);

    /// <summary>A weapon skill's, a performance's and a spell's chance to improve.</summary>
    public static readonly UseImprovement Weapon = new(8, 6, 5, 0.5f, 0.1f), Performance = new(8, 6, 8, 0.5f, 0.1f), Spell = new(5, 4, 3, 0.5f, 0.1f);

    /// <summary>Dexterity's turns a round.</summary>
    public static readonly IReadOnlyList<TurnBand> DexterityTurns = [new(1, 1), new(18, 1, 2), new(25, 2), new(30, 2, 3), new(35, 3)];

    /// <summary>Dexterity's field thresholds (<c>0x800E0C20</c>).</summary>
    public static readonly IReadOnlyList<int> DexterityField = [0, 0, 0, 3, 7, 12, 16, 21, 26, 28, 30, 33, 36, 38];

    /// <summary>The arenas' convention: <c>good</c> and <c>bad</c>, sets 4 to 1 by pace, reserves at 0, and 1.0's approaches and Ranger shifts.</summary>
    public static readonly SpawnRules Spawns = new("{side}{set}{letter}", "good", "bad", [4, 3, 2, 1],
        new Dictionary<RecordId, int> { [Request(3)] = 3, [Request(2)] = 2, [Request(25)] = 1 }, [0, 1, 2, 3, 4],
        [
            new(new DirectionRange(1, 3), new DirectionRange(5, 7)),
            new(new DirectionRange(1, 3), new DirectionRange(1, 3)),
            new(new DirectionRange(1, 3), new DirectionRange(1, 3), Ambush: true),
        ],
        Facing: 0, Behind: 1, Ambush: 2, RangerShifts: [2, 1, 0, 0, -1]);

    /// <summary>Fleeing by where a battle comes from: all but a camp ambush's and a cut-scene's.</summary>
    public static readonly BattleFleeing Fleeing = new(Caught: true, Used: true, Camp: false, Conversation: true, CutScene: false);

    /// <summary>
    /// What a battle draws: the flask <c>0x34C5</c>, the notes <c>0x1ABB</c> raised 1, the ring's <c>0x0794</c>, the aim's <c>0x0797</c>, 1.0's
    /// digits, the hand 0, the arm 2, a bow 1 and the head 3, and the bat for a body with none.
    /// </summary>
    public static readonly CombatVisuals Visuals = new(
        RecordId.Hex(RecordTypes.Scene, 0x34C5), RecordId.Hex(RecordTypes.Scene, 0x1ABB), 1, RecordId.Hex(RecordTypes.Scene, 0x0794),
        RecordId.Hex(RecordTypes.Scene, 0x0797), [.. new[] { 22, 17, 21, 20, 15, 14, 19, 18, 13, 16 }.Select(n => RecordId.Hex(RecordTypes.Texture, n))],
        new HeldLocators(Hand: 0, Arm: 2, Bow: 1, Head: 3), new EntityBody(RecordId.Hex(RecordTypes.Actor, 0x2D4A), 0.55f, 1, 1));

    /// <summary>The weapon skill a flask's throw trains: Thrown.</summary>
    public static readonly RecordId FlaskSkill = RecordId.Decimal(RecordTypes.WeaponSkill, 9);

    /// <summary>What map objects remember: 19 slots; lines, checks and containers 10 map loads, a beaten party 3, a put-out light 16.</summary>
    public static readonly MemoryRules Memory = new(19, 10, 10, 10, 3, 16);

    private static RecordId Stat(int n) => RecordId.Decimal(RecordTypes.Stat, n);

    private static RecordId Request(int n) => RecordId.Decimal(RecordTypes.Request, n);
}
