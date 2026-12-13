using HBHT.Core.Characters;
using HBHT.Core.Flags;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Items;

/// <summary>What a loot table gave: gold, and items with their counts, in the order rolled.</summary>
public sealed record LootRoll(int Gold, IReadOnlyList<(RecordId Item, int Count)> Items);

/// <summary>How picking a lock went (<c>Party::Lockpicking</c>), and the message it shows.</summary>
public enum LockResult
{
    /// <summary>Picked: it cost the best thief the lock check's Stamina, 1.0's 10 less their level, at least 1.</summary>
    Picked,
    /// <summary>The party is empty.</summary>
    NoOne,
    /// <summary>
    /// "A little" beyond the best thief: past their level (counted up to <see cref="LockLevels.Most"/>) by less than
    /// <see cref="LockLevels.ALittle"/>, 1.0's 0 to 2.
    /// </summary>
    JustBeyond,
    /// <summary>"Definitely": past by less than <see cref="LockLevels.Definitely"/>, 1.0's 3 to 5.</summary>
    Beyond,
    /// <summary>"Far": past by more, or a lock of <see cref="LockLevels.Most"/> or more, 1.0's 10.</summary>
    FarBeyond,
    /// <summary>The best thief hasn't the Stamina it costs.</summary>
    TooTired,
}

/// <summary>
/// Rules for containers, locks and traps (<c>loot_func</c>, <c>get_chest_loot</c>, <c>Party::Lockpicking</c>,
/// <c>Party::DisarmSkill</c>, <c>TrapMenu</c>). Locked doors use the same locks and traps.
/// </summary>
public static class Containers
{
    /// <summary>
    /// Rolls a loot table (<c>get_chest_loot</c>): gold between its bounds, times <paramref name="goldMultiplier"/>
    /// (<see cref="CombatRecord.LootGoldMultiplier"/>, 1.0's shift left by one); a reagent, its kind picked
    /// before its chance is rolled; then the drops, each rolling its chance if it has one, then its count.
    /// </summary>
    public static LootRoll Roll(LootRecord loot, InventoryRecord rules, int goldMultiplier, IRandom random)
    {
        var gold = random.Range(loot.GoldMin, loot.GoldMax) * goldMultiplier;
        var items = new List<(RecordId, int)>();
        var reagents = Reagents(loot, rules);
        var reagent = reagents[random.Range(0, reagents.Count - 1)];
        Drop(reagent, loot.ReagentChance, loot.ReagentMin, loot.ReagentMax);
        foreach (var drop in loot.Drops)
            Drop(drop.Item, drop.Chance, drop.Least, drop.Most);
        return new LootRoll(gold, items);

        // item_chances: a percent roll, then the count between the bounds, which draws nothing for one number.
        void Drop(RecordId item, int chance, int min, int max)
        {
            if (chance == 0 || random.RollD(1, 100) > chance)
                return;
            var count = random.Range(min, max);
            if (count != 0)
                items.Add((item, count));
        }
    }

    /// <summary>What a loot table's reagent is picked from evenly: its own (<see cref="LootRecord.Reagents"/>), or spice, herb and gemstone.</summary>
    public static IReadOnlyList<RecordId> Reagents(LootRecord loot, InventoryRecord rules) =>
        loot.Reagents ?? [rules.Spice, rules.Herb, rules.Gemstone];

    /// <summary>
    /// The party's share of a herb, spice or gem source (<c>Party::HarvestSkill</c>), rolled as a chunk's objects are set up: the
    /// total of the skill with a <see cref="SkillChecks.Harvest"/> check (1.0's Ranger: the most skilled's Intelligence + Ranger × 7,
    /// the later on a tie, dead or not), times d100 / 100, from 0 to 1, in single precision. With no one, or no such check, 0.
    /// </summary>
    public static float HarvestShare(Party party, IRandom random)
    {
        if (party.Checks?.For(CheckUse.Harvest) is not var (skill, check) || SkillCheckRules.Maker(party, skill, check) is not { } ranger)
            return 0;
        float share = SkillCheckRules.Total(ranger, skill, check);
        float roll = random.RollD(1, 100);
        share *= roll / 100f;
        return share > 1f ? 1f : share < 0f ? 0f : share;
    }

    /// <summary>How many a source of <paramref name="count"/> gives with the Ranger's share: truncated to a byte, and at least 1 (<c>get_loot_reagent</c>).</summary>
    public static int Harvest(int count, float share)
    {
        float given = count;
        given *= share;
        var whole = (byte)(uint)given;
        return whole == 0 ? 1 : whole;
    }

    /// <summary>
    /// Picks a lock (<c>Party::Lockpicking</c>, <c>0x80078100</c>), by the skill with a <see cref="SkillChecks.Lock"/> check, 1.0's Thief:
    /// its picker, the most skilled, the later on a tie, dead or not, can pick a lock below their level, counted up to the skill's
    /// <see cref="LockLevels.Most"/> (1.0's 10), for the check's Stamina (10 less that level, at least 1). Their Stamina pays it as damage
    /// would, without touching Endurance. Nothing is rolled. A lock check without its levels, which validation refuses, has no picker.
    /// </summary>
    public static LockResult PickLock(Party party, int level)
    {
        if (party.Checks?.For(CheckUse.Lock) is not var (skill, check) || party.Checks.Of(skill)?.LockLevels is not { } levels
            || SkillCheckRules.Maker(party, skill, check) is not { } thief)
            return LockResult.NoOne;
        if (level >= levels.Most)
            return LockResult.FarBeyond;
        var picker = Math.Min(thief.Skills.Modified(skill), levels.Most);
        if (picker - 1 < level)
        {
            var past = (sbyte)(level - picker);
            return past < levels.ALittle ? LockResult.JustBeyond : past < levels.Definitely ? LockResult.Beyond : LockResult.FarBeyond;
        }
        var cost = check.Stamina?.Cost(picker) ?? 0;
        if (thief.Stats.Modified(Stat.Stamina) < cost)
            return LockResult.TooTired;
        thief.Stats.ChangeCurrent(Stat.Stamina, -cost);
        return LockResult.Picked;
    }

    /// <summary>
    /// Tries to disarm a trap (<c>Party::DisarmSkill</c>), by the skill with a <see cref="SkillChecks.Trap"/> check, 1.0's Mechanic: its
    /// maker (the member with the highest level above 0, the first on a tie, who has the Stamina it costs, 10 less their level, at
    /// least 1) rolls d100 against Intelligence × 4 + Mechanic × 10, and pays the Stamina if they pass; the step must reach the
    /// trap's level. With no one, it fails; a trap of 0 is disarmed all the same.
    /// </summary>
    public static bool Disarm(Party party, int level, IRandom random)
    {
        if (Disarmer(party) is not var (member, skill, check))
            return false;
        var step = party.Checks!.Check(member, skill, check, random);
        return level == 0 || step != 0 && step >= level;
    }

    /// <summary>
    /// Whether <see cref="Disarm"/> would disarm a trap of <paramref name="level"/> with <paramref name="random"/> as it stands, drawing
    /// from a copy of it and paying nothing: a look ahead, for the playthrough bot, at a roll the trap's menu holds still.
    /// </summary>
    public static bool WouldDisarm(Party party, int level, Lcg random)
    {
        if (Disarmer(party) is not var (member, skill, check))
            return false;
        var step = party.Checks!.Roll(SkillCheckRules.Total(member, skill, check), check, new Lcg(random.Seed));
        return level == 0 || step != 0 && step >= level;
    }

    /// <summary>Who disarms (<see cref="SkillCheckWho"/> of the <see cref="SkillChecks.Trap"/> check), the skill and the check; null with no one.</summary>
    public static (Character Member, SkillId Skill, SkillCheck Check)? Disarmer(Party party) =>
        party.Checks?.For(CheckUse.Trap) is var (skill, check) && SkillCheckRules.Maker(party, skill, check) is { } member
            ? (member, skill, check) : null;

    /// <summary>
    /// A trap going off (<c>TrapMenu::TakeDamage</c>): each living member takes the trap's level × its die
    /// (<see cref="SprungTrap.Die"/>, 1.0's d4), at least 1, from Endurance alone, down to 1. A first die that gives less than 2 gives 1
    /// without a second roll; otherwise a second is the one that counts.
    /// </summary>
    public static IReadOnlyList<(Character Member, int Damage)> TrapDamage(Party party, int level, SprungTrap trap, IRandom random)
    {
        var hurt = new List<(Character, int)>();
        foreach (var member in party.Members.Where(m => !m.IsDead))
        {
            var damage = level * random.RollD(1, trap.Die) < 2 ? 1 : (short)(level * random.RollD(1, trap.Die));
            var endurance = member.Stats.Modified(Stat.Endurance);
            member.Stats.ChangeCurrent(Stat.Endurance, damage < endurance ? -damage : 1 - endurance);
            hurt.Add((member, damage));
        }
        return hurt;
    }
}

/// <summary>What using a container leads to next.</summary>
public enum ContainerStep
{
    /// <summary>It's been opened or destroyed: there's nothing to use.</summary>
    Gone,
    /// <summary>A source, of herbs, say: <see cref="Container.Harvest"/>.</summary>
    Harvest,
    /// <summary>Its trap must be disarmed first: <see cref="Container.Disarm"/>.</summary>
    Trapped,
    /// <summary>Its lock must be picked first: <see cref="Container.PickLock"/>.</summary>
    Locked,
    /// <summary>It can be opened: <see cref="Container.Open"/>.</summary>
    Open,
}

/// <summary>
/// A container as it is in the world (<c>loot_func</c>): its trap and lock, which disarming and picking
/// clear until its chunk is loaded again, and its flags.
/// </summary>
public sealed class Container(ContainerObject record, ContainerKindRecord kind)
{
    public ContainerObject Record { get; } = record;

    /// <summary>What it is (<see cref="ContainerObject.Kind"/>).</summary>
    public ContainerKindRecord Kind { get; } = kind;

    public int TrapLevel { get; private set; } = record.TrapLevel;

    public int LockLevel { get; private set; } = record.LockLevel;

    /// <summary>Its gold, or a source's count, which a trap going off or the chest found empty clears.</summary>
    public int Gold { get; private set; } = record.Gold;

    /// <summary>Its loot table, which a trap going off clears.</summary>
    public RecordId? Loot { get; private set; } = record.Loot;

    /// <summary>
    /// Whether the player can use it from within its radius (<c>container_obj_check</c>): a herb, spice,
    /// gem or custom container always; a chest, sack, crate or barrel until it's opened, and only if it
    /// holds gold, a loot table or an item.
    /// </summary>
    public bool Usable(FlagNetwork flags) => !Kind.Stays
        || !(Record.Opened is { } opened && flags.IsSet(opened)) && (Gold != 0 || Loot is not null || Record.Item is not null);

    /// <summary>Found opened as its chunk loads: no lock, trap or gold (<c>exploding_container_check</c>).</summary>
    internal void Empty()
    {
        LockLevel = 0;
        TrapLevel = 0;
        Gold = 0;
    }

    /// <summary>
    /// What using it leads to: nothing once its opened or exploded flag is set; a source is harvested
    /// whatever its trap and lock; otherwise its trap comes before its lock.
    /// </summary>
    public ContainerStep Next(FlagNetwork flags)
    {
        if (Record.Opened is { } opened && flags.IsSet(opened) || Record.Exploded is { } exploded && flags.IsSet(exploded))
            return ContainerStep.Gone;
        if (Kind.Harvest is not null)
            return ContainerStep.Harvest;
        return TrapLevel != 0 ? ContainerStep.Trapped : LockLevel != 0 ? ContainerStep.Locked : ContainerStep.Open;
    }

    /// <summary>Picks its lock; picked, it's unlocked until its chunk is loaded again.</summary>
    public LockResult PickLock(Party party)
    {
        var result = Containers.PickLock(party, LockLevel);
        if (result == LockResult.Picked)
            LockLevel = 0;
        return result;
    }

    /// <summary>
    /// Tries to disarm its trap. Disarmed, the trap is gone until its chunk is loaded again. Failing sets
    /// it off: the container is destroyed with what it held, its exploded flag is set, and the living
    /// members are hurt (<see cref="Containers.TrapDamage"/>), which this returns.
    /// </summary>
    public IReadOnlyList<(Character Member, int Damage)>? Disarm(Party party, FlagNetwork flags, SprungTrap trap, IRandom random)
    {
        var level = TrapLevel;
        TrapLevel = 0;
        if (Containers.Disarm(party, level, random))
            return null;
        // open_explosive_chest.
        Gold = 0;
        Loot = null;
        flags.TrySetAndProcess(Record.Exploded, true);
        return Containers.TrapDamage(party, level, trap, random);
    }

    /// <summary>
    /// Opens it (<c>loot_func</c>): sets its opened and used flags, and rolls its loot table, then adds
    /// the item it always holds. With no items it gives its gold alone; otherwise the gold and items open
    /// the loot window.
    /// </summary>
    public (ItemPile Items, int Gold) Open(FlagNetwork flags, ItemCatalog items, Func<RecordId, LootRecord> loot, IRandom random)
    {
        // MapObjectUse.Loot (0x800105ec) writes the opened flag and reads 5626, a flag in the slot or not; then the used flag,
        // plainly (0x80017acc), which the network sees when something next reads a derived flag.
        flags.TrySetAndProcess(Record.Opened, true);
        if (Record.Used is { } used)
            flags.TrySet(used.Flag, !used.Clear);
        return Contents(items, loot, random);
    }

    /// <summary>What opening it gives, without setting its flags: its loot table rolled, or its gold, and the item it always holds.</summary>
    public (ItemPile Items, int Gold) Contents(ItemCatalog items, Func<RecordId, LootRecord> loot, IRandom random)
    {
        var pile = new ItemPile(items);
        var gold = Gold;
        if (Loot is { } table)
        {
            var roll = Containers.Roll(loot(table), items.Rules, items.LootGoldMultiplier, random);
            gold = roll.Gold;
            foreach (var (item, count) in roll.Items)
                pile.Add(item, count);
        }
        if (Record.Item is { } always)
            pile.Add(always);
        return (pile, gold);
    }

    /// <summary>
    /// Harvests a source (<c>get_loot_reagent</c>) of its kind's item (<see cref="ContainerKindRecord.Harvest"/>): its count, which the record keeps
    /// as gold, times the Ranger's share (<see cref="Containers.HarvestShare"/>), at least 1. It sets its
    /// used flag and is gone; it gives no gold.
    /// </summary>
    public ItemPile Harvest(float share, FlagNetwork flags, ItemCatalog items)
    {
        // get_loot_reagent writes it through MapObjects.WriteUsed (0x80011760), which reads 5626 with a flag in the slot or not.
        flags.TrySetAndProcess(Record.Used?.Flag, Record.Used is not { Clear: true });
        return Reagent(share, items);
    }

    /// <summary>What harvesting a source gives, without setting its flag.</summary>
    public ItemPile Reagent(float share, ItemCatalog items)
    {
        var pile = new ItemPile(items);
        pile.Add(Kind.Harvest ?? throw new InvalidOperationException($"A {Kind.Name} isn't harvested."), Containers.Harvest(Gold, share));
        return pile;
    }
}
