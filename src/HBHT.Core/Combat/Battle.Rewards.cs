using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

/// <summary>
/// What a won battle gives (<c>Combat.TallyRewards</c>, <c>0x8005E2AC</c>): the gold, the experience each living member gained, the
/// loot, and who gained a level, for the post-battle window and the loot window (pause states 5 and 6).
/// </summary>
/// <param name="Gold">The gold pool, doubled, which the party has already been given.</param>
/// <param name="Experience">What each living member gained, before the award's multiplier (1.0's 1.5): the experience pool, or a share of it (<see cref="BattleRewards.Shared"/>).</param>
/// <param name="Loot">The loot, a pile the loot window offers.</param>
/// <param name="Levelled">The members whose level the award raised, in the party's order.</param>
public sealed record BattleSpoils(int Gold, int Experience, ItemPile Loot, IReadOnlyList<Character> Levelled);

/// <summary>The rewards of a won battle (<c>Combat.TallyRewards</c> and the loot it rolls). docs/systems/combat.md's "Rewards".</summary>
public sealed partial class Battle
{
    /// <summary>The gold pool (<c>+0x20</c>): every chest's gold, doubled once all are rolled.</summary>
    public int GoldPool { get; private set; }

    /// <summary>
    /// The experience pool (<c>+0x24</c>): every enemy's experience and what its loot is worth, then, where the members share it
    /// (<see cref="BattleRewards.Shared"/>), each one's share.
    /// </summary>
    public int ExperiencePool { get; private set; }

    /// <summary>The loot (<c>+0x4FB4</c>), made as the battle's won.</summary>
    public ItemPile? Loot { get; private set; }

    private readonly List<Character> _levelled = [];

    /// <summary>The enemies that fled, on the field (<see cref="Leave"/>) or as they arrived, for a record that doesn't pay them (<see cref="BattleRewards.FledPay"/>).</summary>
    private readonly List<RecordId> _fled = [];

    /// <summary>The members whose level the award raised, in the party's order.</summary>
    public IReadOnlyList<Character> Levelled => _levelled;

    /// <summary>
    /// The rewards (<c>Combat.TallyRewards</c>, <c>0x8005E2AC</c>, as the battle's won): for every entry of the enemy list, killed,
    /// fled or never come alike, its experience and its chest (<see cref="AddChestLoot"/>); then the bonus loot; then each living
    /// member gains the whole experience pool (<see cref="Character.AddExp"/>), where the combat record doesn't have the fled unpaid or
    /// the pool shared (<see cref="BattleRewards"/>, docs/systems/combat.md#a-turn); and last the gold pool is doubled. The draws are on
    /// the loot stream.
    /// </summary>
    internal void TallyRewards()
    {
        Loot = new ItemPile(Game.Party.Inventory.Catalog);
        GoldPool = ExperiencePool = 0;
        List<RecordId> unpaid = _rules.Rewards.FledPay ? [] : [.. _fled];
        foreach (var id in Enemies.Take(MaxEnemies))
        {
            if (unpaid.Remove(id))
                continue;
            if (Game.Plugins.TryGet<EntityRecord>(id)?.Sheet is not { } entity)
                continue;
            ExperiencePool += entity.Experience;
            if (entity.LootCategory != 0 && Game.Plugins.TryGet<LootRecord>(ChestOf(entity.LootCategory)) is { } chest)
                AddChestLoot(chest, entity);
        }
        // Combat.AddBonusLoot (0x8005E238): a chest rolled with no entity, or one of an item, which is worth no experience.
        if (Setup.BonusLoot is { } bonus)
        {
            if (bonus.Type == RecordTypes.Loot && Game.Plugins.TryGet<LootRecord>(bonus) is { } chest)
                AddChestLoot(chest, null);
            else
                Add(bonus, 1);
        }
        if (_rules.Rewards.Shared)
            ExperiencePool /= Math.Max(1, Game.Party.Slots.Count(m => m is { IsDead: false }));
        _levelled.Clear();
        foreach (var member in Game.Party.Slots)
        {
            if (member is null || member.IsDead)
                continue;
            var level = member.Stats.Base(Stat.Level);
            member.AddExp(ExperiencePool);
            if (member.Stats.Base(Stat.Level) > level)
                _levelled.Add(member);
        }
        GoldPool *= _rules.LootGoldMultiplier;
    }

    /// <summary>An entity's chest byte as its loot table: the chest DB's ID <c>0x7FF</c> + the byte.</summary>
    public static RecordId ChestOf(int lootCategory) => RecordId.Hex(RecordTypes.Loot, 0x7FF + lootCategory);

    /// <summary>
    /// An enemy's chest (<c>Combat.AddChestLoot</c>, <c>0x8005E0F0</c>), rolled in this order: its gold; the enemy's own armor,
    /// shield and weapons, each by its chance (<c>Combat.RollEquipmentDrops</c>, <c>0x8005DC78</c>, not for the bonus loot's,
    /// which has no enemy); a reagent, by its chance, then which (<see cref="Containers.Reagents"/>) and how many; then the drops
    /// (<c>Combat.RollChestItem</c>, <c>0x8005DF38</c>), each between its counts (1.0's first two have counts, the rest one, which
    /// draws nothing). What each item is worth goes on the experience pool, a reagent's once whatever the count.
    /// </summary>
    /// <remarks>
    /// A container's roll (<see cref="Containers.Roll"/>) is the same table, read otherwise: it picks the reagent before rolling
    /// its chance, and never reads the equipment chances.
    /// </remarks>
    private void AddChestLoot(LootRecord chest, EntitySheet? entity)
    {
        var random = Game.Random.Loot;
        GoldPool += random.Range(chest.GoldMin, chest.GoldMax);
        if (entity is not null)
            RollEquipmentDrops(chest, entity, random);
        if (chest.ReagentChance != 0 && random.RollD(1, 100) <= chest.ReagentChance)
        {
            var reagents = Containers.Reagents(chest, Game.Plugins.Singleton<InventoryRecord>());
            var reagent = reagents[random.Range(0, reagents.Count - 1)];
            var count = random.Range(chest.ReagentMin, chest.ReagentMax);
            Add(reagent, count);
            ExperiencePool += ExperienceValue(reagent);
        }
        for (var i = 0; i < chest.Drops.Count; i++)
        {
            var drop = chest.Drops[i];
            if (drop.Chance == 0 || random.RollD(1, 100) > drop.Chance)
                continue;
            var count = random.Range(drop.Least, drop.Most);
            Add(drop.Item, count);
            ExperiencePool += count * ExperienceValue(drop.Item);
        }
    }

    /// <summary>
    /// The enemy's own gear (<c>Combat.RollEquipmentDrops</c>, <c>0x8005DC78</c>): its armor and shield, then its weapons slot by slot
    /// (<see cref="EntityWeapons"/>), each rolled by the chest's chance for the slot if it has one and the enemy the item, a weapon
    /// only of a weapon skill whose weapons drop (<see cref="SkillRecord.Drops"/>).
    /// </summary>
    private void RollEquipmentDrops(LootRecord chest, EntitySheet entity, IRandom random)
    {
        Roll(entity.Armor, chest.ArmorChance);
        Roll(entity.Shield, chest.ShieldChance);
        var chances = chest.WeaponChances;
        foreach (var (weapon, chance) in new[] { (entity.Weapons.Joins, chances.Joins), (entity.Weapons.Spare, chances.Spare), (entity.Weapons.Fights, chances.Fights) })
        {
            if (weapon is { } w && Game.Items.TryGet(w)?.Weapon is { } stats && Game.Plugins.TryGet<SkillRecord>(stats.Skill)?.Drops != true)
                continue;
            Roll(weapon, chance);
        }

        void Roll(RecordId? item, int chance)
        {
            if (chance == 0 || item is not { } given || random.RollD(1, 100) > chance)
                return;
            Add(given, 1);
            ExperiencePool += ExperienceValue(given);
        }
    }

    /// <summary>
    /// What an item adds to the experience pool as it's looted (<see cref="ItemRecord.LootExperience"/>); a potion's nothing.
    /// </summary>
    public int ExperienceValue(RecordId item) =>
        Game.Plugins.TryGet<ItemRecord>(item) is { Kind: not ItemKind.Potion } looted ? looted.LootExperience : 0;

    /// <summary>Puts <paramref name="count"/> of an item in the loot, if a plugin has it and the pile has room.</summary>
    private void Add(RecordId item, int count)
    {
        if (count > 0 && Game.Items.TryGet(item) is not null)
            Loot!.Add(item, count);
    }

    /// <summary>
    /// The bosses' flags (<c>Combat.SetKillFlags</c>, <c>0x80067860</c>): for each of the enemy list's first on the field
    /// (<see cref="EnemyCounts.OnField"/>, 1.0's four) that's a boss
    /// (<see cref="EntityCombat.BossFlag"/>), its flag, whether it fell or not. A win sets them twice, as the battle's won and once
    /// it has faded out.
    /// </summary>
    internal void SetKillFlags()
    {
        foreach (var id in Enemies.Take(_rules.Enemies.OnField))
        {
            if (Game.Plugins.TryGet<EntityRecord>(id)?.Combat?.BossFlag is { } boss)
                Game.Flags.TrySet(boss, true);
        }
    }
}
