using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.TestSupport;

/// <summary>A combat record for tests that need one but not the base game's.</summary>
public static class Combats
{
    /// <summary>
    /// A combat record that names nothing: <paramref name="fallback"/> as given, the Battlefields' A01 as the default arena, the menus'
    /// words blank, gold doubled, 1.0's rounds, fields, counts and rewards (<see cref="BattleData"/>), blows landing (<see cref="HitData"/>) as 1.0's do and its AI (<see cref="AiData"/>) named. Tests set what they need with <c>with</c>; who fights for the party and the rest are the
    /// entities' own (<see cref="EntityCombat"/>), and a battle's own rules are on what starts it (<see cref="BattleRules"/>).
    /// </summary>
    public static CombatRecord Rules(RecordId fallback) => new(
        RecordId.Decimal(RecordTypes.Combat, 0), fallback, ChunkRecord.IdOf(16, 1, 1), LootGoldMultiplier: 2,
        Text: new CombatText("", "", new SenseAuraText("", "", "", "", "", "", "", "", 2)),
        BattleData.Round, BattleData.Field, BattleData.Enemies, BattleData.Rewards, BattleData.Weapon, Hitting: HitData.Hitting, Ai: AiData.Id,
        Spawns: BattleData.Spawns, Fleeing: BattleData.Fleeing, Visuals: BattleData.Visuals, FlaskSkill: BattleData.FlaskSkill);
}

/// <summary>The base game's schools, by name.</summary>
public static class BaseSchools
{
    public static readonly RecordId Chaos = RecordIds.School(0), Elemental = RecordIds.School(1), Naming = RecordIds.School(2),
        Necromancy = RecordIds.School(3), Unschooled = RecordIds.School(4), Star = RecordIds.School(5);
}

/// <summary>The base game's aspects, by name.</summary>
public static class BaseAspects
{
    public static readonly RecordId Lunar = RecordIds.Aspect(1), Solar = RecordIds.Aspect(2);
}

/// <summary>The base game's container kinds, by name.</summary>
public static class BaseContainers
{
    public static readonly RecordId Chest = RecordIds.ContainerKind(0), Sack = RecordIds.ContainerKind(1), Crate = RecordIds.ContainerKind(2),
        Barrel = RecordIds.ContainerKind(3), Herb = RecordIds.ContainerKind(4), Spice = RecordIds.ContainerKind(5),
        Gem = RecordIds.ContainerKind(6), LooseItem = RecordIds.ContainerKind(7);
}

/// <summary>The base game's schools and elements (docs/systems/magic.md#the-records) and aspects (docs/systems/magic.md#the-records) as records, for rules tests make by hand.</summary>
public static class Kinds
{
    /// <summary>The six schools: Chaos learns every school's spells, and the unschooled's effects can't be dispelled.</summary>
    public static readonly IReadOnlyDictionary<RecordId, SchoolRecord> Schools = new[]
    {
        new SchoolRecord(RecordIds.School(0), "Chaos", RecordId.Hex(RecordTypes.Image, 0x01A9), LearnsEverySchool: true,
            Spellbook: [BaseSchools.Star, BaseSchools.Elemental, BaseSchools.Naming, BaseSchools.Necromancy]),
        new SchoolRecord(RecordIds.School(1), "Elemental", RecordId.Hex(RecordTypes.Image, 0x01A5)),
        new SchoolRecord(RecordIds.School(2), "Naming", RecordId.Hex(RecordTypes.Image, 0x01A6)),
        new SchoolRecord(RecordIds.School(3), "Necromancy", RecordId.Hex(RecordTypes.Image, 0x01A7)),
        new SchoolRecord(RecordIds.School(4), "Unschooled", Undispellable: true),
        new SchoolRecord(RecordIds.School(5), "Star", RecordId.Hex(RecordTypes.Image, 0x01A8)),
    }.ToDictionary(s => s.Id);

    /// <summary>The eight container kinds (docs/systems/items.md#container-kinds): four that stay once opened, three sources and the loose item.</summary>
    public static readonly IReadOnlyDictionary<RecordId, ContainerKindRecord> Containers = new[]
    {
        new ContainerKindRecord(BaseContainers.Chest, "Chest", Stays: true, Sound: RecordId.Hex(RecordTypes.Sequence, 0x0729)),
        new ContainerKindRecord(BaseContainers.Sack, "Sack", Stays: true, Sound: RecordId.Hex(RecordTypes.Sequence, 0x072A)),
        new ContainerKindRecord(BaseContainers.Crate, "Crate", Stays: true, Sound: RecordId.Hex(RecordTypes.Sequence, 0x072B)),
        new ContainerKindRecord(BaseContainers.Barrel, "Barrel", Stays: true, Sound: RecordId.Hex(RecordTypes.Sequence, 0x072C)),
        new ContainerKindRecord(BaseContainers.Herb, "Herb", Harvest: RecordIds.Item(0x0112)),
        new ContainerKindRecord(BaseContainers.Spice, "Spice", Harvest: RecordIds.Item(0x0111)),
        new ContainerKindRecord(BaseContainers.Gem, "Gem", Harvest: RecordIds.Item(0x0113)),
        new ContainerKindRecord(BaseContainers.LooseItem, "Loose item"),
    }.ToDictionary(k => k.Id);

    /// <summary>The base container kind <paramref name="id"/>, as a chunk's containers are loaded with.</summary>
    public static ContainerKindRecord Container(RecordId id) => Containers[id];

    private static readonly string[] ElementNames =
        ["", "Earth", "Solar", "Physical", "Necromancy", "Fire", "Lunar", "Naming", "Water", "Magic", "Air", "Star", "Elemental", "Chaos",
            "Cutting", "Smashing", "Holy"];

    /// <summary>The two aspects: Lunar's hour is the night, and its casters go by the moon; Solar's is the rest of the day.</summary>
    public static readonly IReadOnlyDictionary<RecordId, AspectRecord> Aspects = new[]
    {
        new AspectRecord(BaseAspects.Lunar, "Lunar", "Target must have Lunar aspect!", RecordId.Hex(RecordTypes.Image, 0x01A3),
            new DayFactors(0.75f, 0.75f, 0.75f, 0.75f, 1.25f), CastingByMoon: [0.5f, 0.75f, 1.25f, 1.5f]),
        new AspectRecord(BaseAspects.Solar, "Solar", "Target must have Solar aspect!", RecordId.Hex(RecordTypes.Image, 0x01A4),
            new DayFactors(1.25f, 1.25f, 1.25f, 1.25f, 0.75f)),
    }.ToDictionary(a => a.Id);

    /// <summary>
    /// The 16 elements: Physical covers Cutting and Smashing, and Magic the magical ones; the schools' meet their spells, Solar and Lunar
    /// their aspect's, and Magic any.
    /// </summary>
    public static readonly IReadOnlyDictionary<RecordId, ElementRecord> Elements = Enumerable.Range(1, 16).Select(n => new ElementRecord(
        RecordIds.Element(n), ElementNames[n], n switch
        {
            3 => [RecordIds.Element(14), RecordIds.Element(15)],
            9 => [.. new[] { 1, 2, 4, 5, 6, 7, 8, 10, 11, 12, 13 }.Select(RecordIds.Element)],
            _ => null,
        },
        School: n switch { 4 => BaseSchools.Necromancy, 7 => BaseSchools.Naming, 11 => BaseSchools.Star, 12 => BaseSchools.Elemental, 13 => BaseSchools.Chaos, _ => null },
        Aspect: n switch { 2 => BaseAspects.Solar, 6 => BaseAspects.Lunar, _ => null },
        MeetsEverySpell: n == 9)).ToDictionary(e => e.Id);
}
