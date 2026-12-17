using System.Globalization;
using HBHT.Plugins;

namespace HBHT.TestSupport;

/// <summary>Shorthands for the record IDs tests name over and over. The test projects import them as static usings.</summary>
public static class Ids
{
    /// <summary>Flag <paramref name="n"/>, <c>aidyn:flag/n</c>.</summary>
    public static RecordId Flag(int n) => RecordId.Decimal(RecordTypes.Flag, n);

    /// <summary>Entity <paramref name="n"/>, <c>aidyn:entity/0x…</c>.</summary>
    public static RecordId Entity(int n) => RecordId.Hex(RecordTypes.Entity, n);

    /// <summary>Alaron, who the base game's party is led by: who the player is.</summary>
    public static readonly RecordId Alaron = Entity(0x023F);

    /// <summary>The base game's crafting skills: the Alchemist's potions, the Mechanic's armor.</summary>
    public static readonly RecordId AlchemistSkill = RecordId.Decimal(RecordTypes.Skill, 0);
    public static readonly RecordId MechanicSkill = RecordId.Decimal(RecordTypes.Skill, 4);

    /// <summary>The script in Borg13 archive index <paramref name="borg"/>, <c>aidyn:script/0x…</c>.</summary>
    public static RecordId Script(int borg) => RecordId.Hex(RecordTypes.Script, borg);

    /// <summary>The base game's chunk named <paramref name="name"/> in map set <paramref name="mapSet"/>, <c>aidyn:chunk/8/C05</c> (docs/formats/maps.md#chunks-in-the-base-plugin).</summary>
    public static RecordId Chunk(int mapSet, string name) => RecordId.Parse($"{RecordId.BaseNamespace}:{RecordTypes.Chunk}/{mapSet}/{name}");

    /// <summary>Object <paramref name="index"/> of the base game's chunk <paramref name="name"/> in <paramref name="mapSet"/>, <c>aidyn:mapobject/8/C05/17</c>.</summary>
    public static RecordId MapObject(int mapSet, string name, int index) =>
        RecordId.Parse($"{RecordId.BaseNamespace}:{RecordTypes.MapObject}/{mapSet}/{name}/{index}");

    /// <summary>The base game's potion or flask <paramref name="potion"/>, <c>aidyn:item/0x10nn</c>.</summary>
    public static RecordId PotionId(BasePotion potion) => RecordIds.Potion((int)potion);

    /// <summary>A flag's number.</summary>
    public static int Number(RecordId flag) => int.Parse(flag.Key, CultureInfo.InvariantCulture);
}

/// <summary>
/// Shorthands for the record IDs of items, stats, skills, schools, elements and requests. Not imported statically, as
/// <see cref="Ids"/> is: their names are the core's types' (<c>Stat</c>, <c>Item</c>), so tests write <c>RecordIds.Stat(4)</c>.
/// </summary>
public static class RecordIds
{
    /// <summary>Item <paramref name="n"/>, <c>aidyn:item/0x…</c>: weapons 0x07…, body armor 0x05…, shields 0x06… and the rest (docs/systems/items.md#the-records).</summary>
    public static RecordId Item(int n) => RecordId.Hex(RecordTypes.Item, n);

    /// <summary>The base game's potion or flask <paramref name="n"/> (<see cref="BasePotion"/>), <c>aidyn:item/0x10nn</c>.</summary>
    public static RecordId Potion(int n) => Item(0x1000 + n);

    /// <summary>Image <paramref name="n"/>, its Borg8 archive index, <c>aidyn:image/0x…</c>.</summary>
    public static RecordId Image(int n) => RecordId.Hex(RecordTypes.Image, n);

    /// <summary>Spell <paramref name="n"/>, <c>aidyn:spell/0x…</c>.</summary>
    public static RecordId Spell(int n) => RecordId.Hex(RecordTypes.Spell, n);

    /// <summary>Stat <paramref name="n"/>, <c>aidyn:stat/n</c>: 0 Intelligence to 6 Level.</summary>
    public static RecordId Stat(int n) => RecordId.Decimal(RecordTypes.Stat, n);

    /// <summary>Skill <paramref name="n"/>, <c>aidyn:skill/n</c>: 0 Alchemist to 11 Wizard.</summary>
    public static RecordId Skill(int n) => RecordId.Decimal(RecordTypes.Skill, n);

    /// <summary>Weapon skill <paramref name="n"/>, <c>aidyn:weaponskill/n</c>: 0 Bite to 10 Tusk, and 11 the shield.</summary>
    public static RecordId WeaponSkill(int n) => RecordId.Decimal(RecordTypes.WeaponSkill, n);

    /// <summary>School <paramref name="n"/>, <c>aidyn:school/n</c>: 0 Chaos, 1 Elemental, 2 Naming, 3 Necromancy, 4 unschooled, 5 Star.</summary>
    public static RecordId School(int n) => RecordId.Decimal(RecordTypes.School, n);

    /// <summary>Element <paramref name="n"/>, <c>aidyn:element/n</c> (1 Earth to 16 Holy).</summary>
    public static RecordId Element(int n) => RecordId.Decimal(RecordTypes.Element, n);

    /// <summary>Aspect <paramref name="n"/>, <c>aidyn:aspect/n</c>: 1 Lunar, 2 Solar.</summary>
    public static RecordId Aspect(int n) => RecordId.Decimal(RecordTypes.Aspect, n);

    /// <summary>Container kind <paramref name="n"/>, <c>aidyn:containerkind/n</c>: 0 a chest to 3 a barrel, 4 herbs, 5 spice, 6 gems, 7 a loose item.</summary>
    public static RecordId ContainerKind(int n) => RecordId.Decimal(RecordTypes.ContainerKind, n);

    /// <summary>Animation request <paramref name="n"/>, <c>aidyn:request/n</c>.</summary>
    public static RecordId Request(int n) => RecordId.Decimal(RecordTypes.Request, n);
}

/// <summary>
/// The base game's potions and flasks, by the low byte of their item ID (the original's <c>PotionEnum</c>): potion <c>n</c> is
/// <c>aidyn:item/0x10nn</c>. The core knows potions only by their records (docs/systems/magic.md#how-effects-land); tests name the base game's by these.
/// </summary>
public enum BasePotion
{
    FireFlask,
    InfernoFlask,
    SleepGas,
    AcidFlask,
    Healing,
    Stamina,
    Curing,
    Antidote,
    Restore,
    Strength,
    Dexterity,
    /// <summary>Left out of the game: gaining one gives a Healing potion.</summary>
    Aspect,
    /// <summary>Left out of the game.</summary>
    Jumping,
    Clarity,
    Charisma,
    Defence,
    Stealth,
}
