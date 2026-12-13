using HBHT.Rom.Db;
using HBHT.Rom.Engine;

namespace HBHT.Rom.Import;

/// <summary>
/// What an edited ROM's DB needs before it's imported (docs/systems/importer.md#edited-roms): the items' IDs the code's item list
/// gives them (<see cref="PositionLists.TakeItemIds"/>), no bonus to a stat past the six an item can raise, and no spell without
/// charges.
/// </summary>
internal static class EditedDb
{
    public static GameDb Normalize(RomImage rom, GameDb db)
    {
        db = PositionLists.TakeItemIds(rom, db);
        return db with
        {
            Weapons = [.. db.Weapons.Select(w => w with { Bonuses = Known(w.Bonuses) })],
            Armor = [.. db.Armor.Select(a => a with { Bonuses = Known(a.Bonuses) })],
            Gear = [.. db.Gear.Select(g => g with { Bonuses = Known(g.Bonuses) })],
        };
    }

    /// <summary>
    /// The bonuses without a stat past Stamina's 5. The original adds the bonus at the stats' block + 0x15 + the stat, unchecked
    /// (<c>Stats.AddModdedOnly</c>, <c>0x8007B498</c>, from <c>Entity.ApplyItem</c> <c>0x8006F2A8</c>), and the block is 0x1C bytes:
    /// 6 is the Level, whose bonus isn't settled, and past it is the heap's, so Aidyn Plus's Life Stave, raising stat 17, changes the
    /// size of the heap block after its wearer's stats. That plays as nothing the port could carry, so the import drops it.
    /// </summary>
    /// <remarks>
    /// A spell with no charges is never cast: the combat menu lists an item's spell only with charges left
    /// (<c>CombatMenu.HasCharges</c>, <c>0x800885E0</c>), so the import drops it, which the plugin format would refuse (Aidyn Plus's
    /// Cursed Sickle and Cane of Flight have one).
    /// </remarks>
    private static EquipmentBonuses Known(EquipmentBonuses bonuses)
    {
        if (bonuses.Stat is not (<= 5 or 0xFF))
            bonuses = bonuses with { Stat = 0xFF, StatBonus = 0 };
        if (!bonuses.Spell.IsNone && bonuses.SpellCharges == 0)
            bonuses = bonuses with { Spell = ItemId.None };
        return bonuses;
    }
}
