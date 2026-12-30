using HBHT.Core.Characters;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Items;

/// <summary>Why a character can't equip an item, or <see cref="None"/>.</summary>
/// <remarks>The original shows one message for <see cref="CantUse"/> and <see cref="NoRoom"/> (error 1).</remarks>
public enum EquipRefusal
{
    None,
    /// <summary>
    /// Not something worn, a weapon whose skill is at 0, a shield without the shield skill, Niesen and
    /// any weapon but his staff, a scroll without a spell, or none in the inventory.
    /// </summary>
    CantUse,
    /// <summary>Its aspect isn't the character's (error 2).</summary>
    WrongAspect,
    /// <summary>The character's base Strength is below what it needs (error 5).</summary>
    NeedsStrength,
    /// <summary>The character's base Intelligence is below what it needs (error 6).</summary>
    NeedsIntelligence,
    /// <summary>
    /// The character's base value of another stat it requires is below what it needs, such as a mod's (docs/systems/characters.md#a-mods-own-stats-and-skills); the
    /// general line says so (error 1).
    /// </summary>
    NeedsStat,
    /// <summary>
    /// All 12 gear slots are full, two rings or three scrolls are worn already, or the inventory can't
    /// take back what it replaces.
    /// </summary>
    NoRoom,
    /// <summary>It, or what it would replace, can't be taken off: the Archmage Staff.</summary>
    Fixed,
    /// <summary>In a battle, only the member whose turn it is changes anything, and only from the turn's pause (<see cref="Combat.Battle.Refuses"/>).</summary>
    NotTheirTurn,
    /// <summary>In a battle, body armor and shields stay as they are.</summary>
    NotInBattle,
    /// <summary>In a battle, a potion that isn't a flask is drunk from C-up's menu, not taken in hand (<see cref="Combat.Battle.HoldFlask"/>).</summary>
    DrunkInBattle,
}

/// <summary>
/// What a character has equipped (<c>CharSheet</c>'s weapon, armor and <c>CharGear</c>): a weapon,
/// body armor, a shield, and 12 slots of worn gear. Equipping applies what each does to the sheet, and
/// taking it off undoes it (<c>Entity::ApplyEquipment</c>, <c>FUN_80078874</c>).
/// </summary>
/// <remarks>
/// <para>
/// A stat bonus changes the modified value, or for Endurance the base value too, so it raises maximum
/// hit points. A bonus that would take Endurance to 0 or below leaves it at 1, as does one to the Level
/// while Endurance is at 0; taking one off does the same the other way, so the base value can drift
/// (<c>FUN_8007b6bc</c>, <c>FUN_8007b760</c>). The Stamina an item holds is its battery, which raises no one's.
/// </para>
/// <para>
/// A skill bonus applies only while the character's base level in it is above 0; raising a skill from 0
/// to 1 at a trainer applies the bonuses already worn (<see cref="SkillBonus"/>). Armor's and shields'
/// skill bonuses (Stealth) apply whatever the level (<see cref="Item.SkillBonusesApplyUnlearnt"/>).
/// </para>
/// <para>
/// Enchantments are on while armor or gear is worn, as effects that never run down (<see cref="Character.Effects"/>); a
/// weapon's isn't (it's cast as it strikes).
/// </para>
/// </remarks>
public sealed class Equipment
{
    /// <summary>How many pieces of gear a character can wear (<c>GEARTOTAL</c>).</summary>
    public const int GearSlots = 12;

    /// <summary>How many rings and scrolls can be worn (<c>itemtype_ring</c>, <c>itemtype_scroll</c>).</summary>
    public const int Rings = 2, Scrolls = 3;

    private readonly Character _owner;
    private readonly ItemInstance?[] _gear = new ItemInstance?[GearSlots];

    internal Equipment(Character owner) => _owner = owner;

    public ItemInstance? Weapon { get; private set; }

    /// <summary>Body armor.</summary>
    public ItemInstance? Armor { get; private set; }

    public ItemInstance? Shield { get; private set; }

    /// <summary>The 12 gear slots. One taken off leaves a gap, which the next piece fills.</summary>
    public IReadOnlyList<ItemInstance?> Gear => _gear;

    /// <summary>
    /// How many pieces of gear are worn (<c>CharGear::usedItems</c>). Some of the original's loops stop
    /// at this many slots, so they miss gear past a gap (<see cref="Find"/>).
    /// </summary>
    public int GearCount { get; private set; }

    /// <summary>The weapon, armor, shield and gear, in that order.</summary>
    public IEnumerable<ItemInstance> All =>
        new[] { Weapon, Armor, Shield }.Concat(_gear).OfType<ItemInstance>();

    /// <summary>Body armor's and the shield's protection (<c>Entity::GetArmorProtect</c>). Gear's is in <see cref="Character.Protection"/>.</summary>
    public int ArmorProtection => (Armor?.Item.Protection ?? 0) + (Shield?.Item.Protection ?? 0);

    /// <summary>The shield's defense (<c>Entity::GetShieldDefence</c>), which combat reads.</summary>
    public int ShieldDefense => Shield?.Item.Record.Defense ?? 0;

    /// <summary>The spells on the character while armor and gear are worn (<c>Entity::ApplyEquipEffect</c>).</summary>
    public IEnumerable<ItemEnchantment> Enchantments =>
        new[] { Armor, Shield }.Concat(_gear).OfType<ItemInstance>().Select(i => i.Item.Bonuses.Enchantment).OfType<ItemEnchantment>();

    /// <summary>The resistances what's worn gives, which combat reads.</summary>
    public IEnumerable<KeyValuePair<RecordId, float>> Resistances => All.SelectMany(i => i.Item.Bonuses.Resistances ?? Resisting);

    private static readonly Dictionary<RecordId, float> Resisting = [];

    /// <summary>
    /// The equipped item with this ID, or null (<c>Entity::HasItemEquipped</c>). Weapons, armor and
    /// shields are looked for in their own slots, and gear only in the first <see cref="GearCount"/> slots.
    /// </summary>
    public ItemInstance? Find(RecordId id)
    {
        if (Weapon?.Id == id)
            return Weapon;
        if (Armor?.Id == id)
            return Armor;
        if (Shield?.Id == id)
            return Shield;
        return _gear.Take(GearCount).FirstOrDefault(g => g?.Id == id);
    }

    /// <summary>
    /// Whether the character can wield a weapon (<c>Entity::canEquipWeapon</c>): base Strength at least
    /// its need, and each other stat it requires (<see cref="Requirements"/>), its weapon skill above 0, and for an entity with a sole weapon, that weapon.
    /// </summary>
    public EquipRefusal CanWield(Item weapon)
    {
        if (weapon.Weapon is not { } record)
            return EquipRefusal.CantUse;
        if (Requirements(weapon) is var unmet and not EquipRefusal.None)
            return unmet;
        if (SkillId.TryOf(record.WeaponSkill) is not { } skill || _owner.Skills.Modified(skill) == 0)
            return EquipRefusal.CantUse;
        return _owner.SoleWeapon is { } sole && sole != weapon.Id ? EquipRefusal.CantUse : EquipRefusal.None;
    }

    /// <summary>Whether the character can carry a shield: its modified shield skill above 0 (<c>Entity::NoSheildSkill</c>).</summary>
    public bool CanCarryShield => _owner.Skills.Modified(SkillId.Shield) != 0;

    /// <summary>
    /// Whether the character can wear a piece of gear (<c>Entity::GearMinStatCheck</c>): a free slot,
    /// then base Strength, then base Intelligence, then each other stat it requires (<see cref="Requirements"/>).
    /// </summary>
    public EquipRefusal CanWear(Item gear) => GearCount == GearSlots ? EquipRefusal.NoRoom : Requirements(gear);

    /// <summary>
    /// Whether the character's base values reach every stat an item requires (<see cref="ItemRecord.Requirements"/>): Strength first, then
    /// Intelligence, which 1.0 checks and says its own lines for, then any other, such as a mod's. 1.0 checks a weapon's Strength
    /// and a piece of gear's Strength and Intelligence, which are all its items require, so the base game's are as 1.0 has them.
    /// </summary>
    public EquipRefusal Requirements(Item item)
    {
        if (_owner.Stats.Base(Stat.Strength) < item.RequiredStrength)
            return EquipRefusal.NeedsStrength;
        if (_owner.Stats.Base(Stat.Intelligence) < item.RequiredIntelligence)
            return EquipRefusal.NeedsIntelligence;
        foreach (var (id, least) in item.Record.Requirements ?? new Dictionary<RecordId, int>())
        {
            if (Stat.TryOf(id) is { } stat && stat != Stat.Strength && stat != Stat.Intelligence && _owner.Stats.Base(stat) < least)
                return EquipRefusal.NeedsStat;
        }
        return EquipRefusal.None;
    }

    /// <summary>Wields a weapon if <see cref="CanWield"/> allows (<c>Entity::EquipWeapon</c>). The old one must be taken off first.</summary>
    public EquipRefusal EquipWeapon(ItemInstance weapon)
    {
        var refusal = CanWield(weapon.Item);
        if (refusal != EquipRefusal.None)
            return refusal;
        Weapon = weapon;
        Bonus(weapon, 1);
        return EquipRefusal.None;
    }

    /// <summary>Wears body armor (<c>Entity::EquipArmor</c>), which anyone can. The old must be taken off first.</summary>
    public void EquipArmor(ItemInstance armor)
    {
        Armor = armor;
        Bonus(armor, 1);
        _owner.PutOnEnchantment(armor);
    }

    /// <summary>Carries a shield if <see cref="CanCarryShield"/> (<c>Entity::EquipSheild</c>). The old must be taken off first.</summary>
    public EquipRefusal EquipShield(ItemInstance shield)
    {
        if (!CanCarryShield)
            return EquipRefusal.CantUse;
        Shield = shield;
        Bonus(shield, 1);
        _owner.PutOnEnchantment(shield);
        return EquipRefusal.None;
    }

    /// <summary>
    /// Wears a piece of gear in the first free slot if <see cref="CanWear"/> allows, adding its
    /// protection and damage to the sheet's (<c>Entity::EquipGear</c>).
    /// </summary>
    public EquipRefusal EquipGear(ItemInstance gear)
    {
        var refusal = CanWear(gear.Item);
        if (refusal != EquipRefusal.None)
            return refusal;
        _gear[Array.IndexOf(_gear, null)] = gear;
        GearCount++;
        Bonus(gear, 1);
        _owner.Protection = (byte)(_owner.Protection + gear.Item.Protection);
        _owner.Damage = (byte)(_owner.Damage + gear.Item.Damage);
        _owner.PutOnEnchantment(gear);
        return EquipRefusal.None;
    }

    /// <summary>Takes the weapon off, undoing what it did (<c>Entity::UnequipWeapons</c>), and returns it.</summary>
    public ItemInstance? RemoveWeapon()
    {
        if (Weapon is not { } weapon)
            return null;
        Bonus(weapon, -1);
        Weapon = null;
        return weapon;
    }

    /// <summary>Takes the body armor off (<c>Entity::RemoveArmor</c>).</summary>
    public ItemInstance? RemoveArmor()
    {
        if (Armor is not { } armor)
            return null;
        _owner.TakeOffEnchantment(armor);
        Bonus(armor, -1);
        Armor = null;
        return armor;
    }

    /// <summary>Puts the shield away (<c>Entity::RemoveShield</c>).</summary>
    public ItemInstance? RemoveShield()
    {
        if (Shield is not { } shield)
            return null;
        _owner.TakeOffEnchantment(shield);
        Bonus(shield, -1);
        Shield = null;
        return shield;
    }

    /// <summary>
    /// Takes off this worn item, wherever it is, whichever of the four removals undoes it, and returns it, or
    /// null if it isn't worn.
    /// </summary>
    public ItemInstance? Remove(ItemInstance item)
    {
        if (Weapon == item)
            return RemoveWeapon();
        if (Armor == item)
            return RemoveArmor();
        if (Shield == item)
            return RemoveShield();
        var slot = Array.IndexOf(_gear, item);
        return slot < 0 ? null : RemoveGear(slot);
    }

    /// <summary>Takes off the gear in a slot, and its protection and damage (<c>Entity::UnequipGear</c>).</summary>
    public ItemInstance? RemoveGear(int slot)
    {
        if (_gear[slot] is not { } gear)
            return null;
        _owner.TakeOffEnchantment(gear);
        Bonus(gear, -1);
        _owner.Protection = (byte)(_owner.Protection - gear.Item.Protection);
        _owner.Damage = (byte)(_owner.Damage - gear.Item.Damage);
        _gear[slot] = null;
        GearCount--;
        return gear;
    }

    /// <summary>
    /// Puts an item in a slot without applying it, for a sheet whose values already count it, such as a
    /// save's or a checkpoint's. Gear goes in <paramref name="gearSlot"/>. An enchantment is put on without
    /// changing the sheet, the user's fix: 1.0's load writes the save's empty effect slots over it
    /// (<c>PakSave.ReadPartySheet</c>, <c>0x800194D4</c>).
    /// </summary>
    public void Restore(ItemInstance item, int gearSlot = -1)
    {
        if (item.Item.Kind != ItemKind.Weapon)
            _owner.PutOnEnchantment(item, start: false);
        switch (item.Item.Kind)
        {
            case ItemKind.Weapon:
                Weapon = item;
                break;
            case ItemKind.Body:
                Armor = item;
                break;
            case ItemKind.Shield:
                Shield = item;
                break;
            default:
                if (_gear[gearSlot] is null)
                    GearCount++;
                _gear[gearSlot] = item;
                break;
        }
    }

    /// <summary>
    /// What the worn weapon, armor, shield and gear add to a skill: what a trainer applies when the
    /// skill goes from 0 to 1 (<c>WidgetSkillTrain::Purchase</c>, which looks at all 12 gear slots).
    /// </summary>
    /// <remarks>Armor's and the shield's count already (<see cref="Item.SkillBonusesApplyUnlearnt"/>), so they aren't among them.</remarks>
    public int SkillBonus(SkillId skill) => All.Where(i => !i.Item.SkillBonusesApplyUnlearnt)
        .SelectMany(i => i.Item.Bonuses.Skills ?? Empty)
        .Where(b => SkillId.TryOf(b.Key) == skill).Sum(b => b.Value);

    private static readonly Dictionary<RecordId, int> Empty = [];

    /// <summary>
    /// Pays a spell's Stamina cost from the batteries first, then from Stamina, if the two together
    /// can pay it all (<c>Entity::TestEquipStamina</c>). The batteries are the weapon's, the armor's,
    /// the shield's and the first <see cref="GearCount"/> gear slots', in that order.
    /// </summary>
    public bool PayStamina(int cost)
    {
        if (Pay(cost, apply: false) != 0)
            return false;
        Pay(cost, apply: true);
        return true;
    }

    // Entity::EquipStamina: the batteries in order, then what's left from Stamina. 0 if it's paid.
    private int Pay(int cost, bool apply)
    {
        var left = (short)cost;
        foreach (var item in new[] { Weapon, Armor, Shield }.Concat(_gear.Take(GearCount)))
            left = DrawBattery(item, left, apply);
        if (left < 1)
            return 0;
        var stamina = _owner.Stats.Modified(Stat.Stamina);
        var shortfall = (short)(left - stamina);
        if (shortfall < 0)
        {
            if (apply)
                _owner.Stats.ChangeCurrent(Stat.Stamina, -(sbyte)left);
            return 0;
        }
        if (apply)
            _owner.Stats.ChangeCurrent(Stat.Stamina, -(sbyte)stamina);
        return shortfall;
    }

    // Entity::AddEquipStamina.
    private static short DrawBattery(ItemInstance? item, short cost, bool apply)
    {
        if (cost == 0)
            return 0;
        if (item?.Battery is not { } battery || battery == 0)
            return cost;
        var left = (short)(cost - battery);
        if (left < 0)
        {
            if (apply)
                item.Battery = (sbyte)-left;
            return 0;
        }
        if (apply)
            item.Battery = 0;
        return left;
    }

    /// <summary>
    /// Refills each worn item's battery by <paramref name="fraction"/> of its capacity, truncated, up to
    /// full (<c>ItemCampStamina</c>), as camping does.
    /// </summary>
    public void RechargeBatteries(float fraction)
    {
        foreach (var item in new[] { Weapon, Armor, Shield }.Concat(_gear.Take(GearCount)))
        {
            if (item is not null)
                Recharge(item, fraction);
        }
    }

    /// <summary>Refills an item's battery by <paramref name="fraction"/> of its capacity, truncated, up to full (<c>ItemCampStamina</c>).</summary>
    public static void Recharge(ItemInstance item, float fraction)
    {
        if (item.Battery is not { } battery || item.Item.BatteryCapacity is not { } capacity)
            return;
        var gain = (sbyte)(int)(capacity * fraction);
        item.Battery = capacity < battery + gain ? (sbyte)capacity : (sbyte)(battery + gain);
    }

    // An item's bonuses going on (sign 1; Entity::ApplyEquipment, Entity.ApplyItem 0x8006F2A8) or coming off (sign -1;
    // FUN_80078874): the skill bonuses, each if the skill's base level isn't 0 or the item's kind counts them unlearnt (armor's
    // Stealth, which Skills.AddModifiedNotify 0x8007A6EC adds whatever the level), then the stat bonuses, which Bounded limits
    // either way (armor's Dexterity a modified-only add, Stats.AddModdedOnly 0x8007B498, as any but Endurance is). A mod's skill or stat
    // takes its bonus as the original's do. Body armor and shields take theirs the same way (Entity::EquipArmorOrShield,
    // RemoveArmorOrShield).
    private void Bonus(ItemInstance item, int sign)
    {
        var bonuses = item.Item.Bonuses;
        foreach (var (skill, amount) in bonuses.Skills ?? Empty)
        {
            if (SkillId.TryOf(skill) is { } id && (item.Item.SkillBonusesApplyUnlearnt || _owner.Skills.Base(id) != 0))
                _owner.Skills.Modify(id, sign * amount);
        }
        foreach (var (stat, bonus) in bonuses.Stats ?? Empty)
        {
            if (Stat.TryOf(stat) is not { } which)
                continue;
            var amount = sign * Bounded(which, (sbyte)bonus, adding: sign > 0);
            if (which == Stat.Endurance)
                _owner.Stats.ChangeBase(which, amount);
            else
                _owner.Stats.ChangeModified(which, amount);
        }
    }

    /// <summary>
    /// How much of a bonus to Endurance or the Level applies, so it can't take it to 0
    /// (<c>FUN_8007b6bc</c> adding, <c>FUN_8007b760</c> taking off). The Level is bounded only while
    /// Endurance is at 0. Other stats take the whole bonus.
    /// </summary>
    private sbyte Bounded(Stat stat, sbyte amount, bool adding)
    {
        if (stat == Stat.Level ? _owner.Stats.Modified(Stat.Endurance) != 0 : stat != Stat.Endurance)
            return amount;
        var value = (sbyte)_owner.Stats.Modified(stat);
        return adding
            ? -amount < value ? amount : (sbyte)(1 - value)
            : amount < value ? amount : (sbyte)(value - 1);
    }
}
