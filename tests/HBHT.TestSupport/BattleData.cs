using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.TestSupport;

/// <summary>
/// 1.0's rounds, fields, enemies, rewards and learning by use (docs/systems/combat.md#a-turn) as the importer writes them (<c>BattleFacts</c>, and the ROM's
/// tables), for the records tests make by hand. A real-data test holds this copy to the import's.
/// </summary>
public static class BattleData
{
    public static readonly RoundRules Round = new(Stat(2), [Stat(0), Stat(1), Stat(2), Stat(4)], ClockTicks: 600);

    public static readonly FieldRules Field = new(Stat(2), Most: 13, Held: 1, Reach: 0.75f, ShootBeyond: 2);

    public static readonly EnemyCounts Enemies = new(Most: 12, OnField: 4, [0.3f, 0.2f, 0.1f]);

    public static readonly BattleRewards Rewards = new(Shared: false, FledPay: true);

    /// <summary>A weapon skill's, a performance's and a spell's chance to improve.</summary>
    public static readonly UseImprovement Weapon = new(8, 6, 5, 0.5f, 0.1f), Performance = new(8, 6, 8, 0.5f, 0.1f), Spell = new(5, 4, 3, 0.5f, 0.1f);

    /// <summary>Dexterity's turns a round.</summary>
    public static readonly IReadOnlyList<TurnBand> DexterityTurns = [new(1, 1), new(18, 1, 2), new(25, 2), new(30, 2, 3), new(35, 3)];

    /// <summary>Dexterity's field thresholds (<c>0x800E0C20</c>).</summary>
    public static readonly IReadOnlyList<int> DexterityField = [0, 0, 0, 3, 7, 12, 16, 21, 26, 28, 30, 33, 36, 38];

    private static RecordId Stat(int n) => RecordId.Decimal(RecordTypes.Stat, n);
}
