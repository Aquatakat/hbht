using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Characters;

/// <summary>
/// A stat (<c>aidyn:stat/n</c>, or a mod's), by its record: the original's attributes and level (<c>StatEnum</c>), which the engine
/// names where its own rules need one (hit points, what skills cost, the level), and a mod's, which play wherever a record names them
/// (docs/systems/characters.md#a-mods-own-stats-and-skills).
/// </summary>
public readonly struct Stat : IEquatable<Stat>
{
    /// <summary>The original's stats, <c>aidyn:stat/0</c>–<c>6</c>, always the rules' first.</summary>
    public const int BaseCount = 7;

    private static readonly string[] Names = ["Intelligence", "Willpower", "Dexterity", "Endurance", "Strength", "Stamina", "Level"];

    public static readonly Stat Intelligence = Base(0), Willpower = Base(1), Dexterity = Base(2), Endurance = Base(3), Strength = Base(4),
        Stamina = Base(5);

    /// <summary>The level. It's a stat because its points are hit points too, and the first damage takes.</summary>
    public static readonly Stat Level = Base(6);

    private Stat(RecordId record, int baseSlot)
    {
        Record = record;
        BaseSlot = baseSlot;
    }

    public RecordId Record { get; }

    /// <summary>Its place among the original's, 0–6, or −1 for a mod's.</summary>
    internal int BaseSlot { get; }

    /// <summary>One of the original's seven.</summary>
    public bool IsBase => BaseSlot >= 0;

    /// <summary>Its number in 1.0 (<c>StatEnum</c>), 0–6, or −1 for a mod's.</summary>
    public int Number => BaseSlot;

    /// <summary>The original's stats in 1.0's numbers, Intelligence to Level.</summary>
    public static IReadOnlyList<Stat> Original { get; } = [.. Enumerable.Range(0, BaseCount).Select(Base)];

    /// <summary>The stat a record names.</summary>
    public static Stat Of(RecordId record) => record.Type == RecordTypes.Stat
        ? new(record, BaseSlotOf(record))
        : throw new ArgumentException($"{record} isn't a stat.", nameof(record));

    /// <summary>The stat a record names, or null if it isn't a stat's.</summary>
    public static Stat? TryOf(RecordId record) => record.Type == RecordTypes.Stat ? new Stat(record, BaseSlotOf(record)) : null;

    private static Stat Base(int n) => new(RecordId.Decimal(RecordTypes.Stat, n), n);

    private static int BaseSlotOf(RecordId record) =>
        record.Namespace == RecordId.BaseNamespace && int.TryParse(record.Key, out var n) && n is >= 0 and < BaseCount ? n : -1;

    public bool Equals(Stat other) => BaseSlot == other.BaseSlot && (BaseSlot >= 0 || Record == other.Record);

    public override bool Equals(object? obj) => obj is Stat other && Equals(other);

    public override int GetHashCode() => BaseSlot >= 0 ? BaseSlot : Record.GetHashCode();

    public static bool operator ==(Stat a, Stat b) => a.Equals(b);

    public static bool operator !=(Stat a, Stat b) => !a.Equals(b);

    public override string ToString() => BaseSlot >= 0 ? Names[BaseSlot] : Record.ToString();
}

/// <summary>The original's skills, as 1.0 numbers them (<c>SkillEnum</c>), for the engine's own rules and the bot that need one by name.</summary>
public enum Skill
{
    Alchemist,
    Diplomat,
    Healer,
    Loremaster,
    Mechanic,
    Merchant,
    Ranger,
    Stealth,
    Thief,
    Troubadour,
    Warrior,
    Wizard,
}

/// <summary>
/// A skill, a weapon skill or the shield skill (<c>aidyn:skill/n</c>, <c>aidyn:weaponskill/n</c>, a mod's), by its record. The original's
/// 24 are 1.0's <c>CharSkills</c> row: the twelve skills, the eleven weapon classes, then the shield (<c>aidyn:weaponskill/11</c>), always
/// the rules' first; a mod's follow (docs/systems/characters.md#a-mods-own-stats-and-skills).
/// </summary>
public readonly struct SkillId : IEquatable<SkillId>
{
    /// <summary>The original's skills, weapon skills and shield.</summary>
    public const int BaseCount = 24;

    private SkillId(RecordId record, int baseSlot)
    {
        Record = record;
        BaseSlot = baseSlot;
    }

    /// <summary><c>aidyn:skill/n</c>, <c>aidyn:weaponskill/n</c> (the shield 11), or a mod's.</summary>
    public RecordId Record { get; }

    /// <summary>Its place in 1.0's row of 24, or −1 for a mod's.</summary>
    internal int BaseSlot { get; }

    /// <summary>The shield skill, <c>aidyn:weaponskill/11</c>, which the engine asks for to carry a shield.</summary>
    public static SkillId Shield { get; } = Base(23);

    public static implicit operator SkillId(Skill skill) => Base((int)skill);

    public bool IsBase => BaseSlot >= 0;

    /// <summary>Its place in 1.0's row (<c>CharSkills</c>), 0–23, or −1 for a mod's.</summary>
    public int Number => BaseSlot;

    public bool IsSkill => Record.Type == RecordTypes.Skill;

    public bool IsWeapon => Record.Type == RecordTypes.WeaponSkill && BaseSlot != 23;

    public bool IsShield => BaseSlot == 23;

    /// <summary>The original's skill it is.</summary>
    public Skill Skill => BaseSlot is >= 0 and < 12 ? (Skill)BaseSlot : throw new InvalidOperationException($"{this} isn't one of the original's skills.");

    /// <summary>The original's 24, in 1.0's row.</summary>
    public static IReadOnlyList<SkillId> Original { get; } = [.. Enumerable.Range(0, BaseCount).Select(Base)];

    /// <summary>The weapon skill of the original's weapon class <paramref name="weaponClass"/>, <c>aidyn:weaponskill/n</c>.</summary>
    public static SkillId WeaponSkill(int weaponClass) => Base(12 + weaponClass);

    /// <summary>The skill a record names: <c>…:skill/…</c> or <c>…:weaponskill/…</c>.</summary>
    public static SkillId Of(RecordId record) => TryOf(record) ?? throw new ArgumentException($"{record} isn't a skill.", nameof(record));

    /// <summary>The skill a record names, or null if it isn't a skill's or a weapon skill's.</summary>
    public static SkillId? TryOf(RecordId record) =>
        record.Type is RecordTypes.Skill or RecordTypes.WeaponSkill ? new SkillId(record, SkillSlots.Slot(record) ?? -1) : null;

    private static SkillId Base(int slot) => new(SkillSlots.Id(slot), slot);

    public bool Equals(SkillId other) => BaseSlot == other.BaseSlot && (BaseSlot >= 0 || Record == other.Record);

    public override bool Equals(object? obj) => obj is SkillId other && Equals(other);

    public override int GetHashCode() => BaseSlot >= 0 ? BaseSlot : Record.GetHashCode();

    public static bool operator ==(SkillId a, SkillId b) => a.Equals(b);

    public static bool operator !=(SkillId a, SkillId b) => !a.Equals(b);

    public override string ToString() => BaseSlot switch
    {
        >= 0 and < 12 => ((Skill)BaseSlot).ToString(),
        >= 12 and < 23 => $"Weapon skill {BaseSlot - 12}",
        23 => "Shield",
        _ => Record.ToString(),
    };
}

/// <summary>
/// The tables characters are built and trained by: the stat, skill, weapon skill and progression
/// records (<c>base_stat_cap</c>, <c>EXP_TNL</c>, <c>CharSkills::GetSkillXpMod</c> and so on).
/// </summary>
public sealed class CharacterRules
{
    private readonly Dictionary<RecordId, int> _modStats = [];
    private readonly Dictionary<RecordId, int> _modSkills = [];

    /// <param name="stats">The original's seven in 1.0's numbers, then a mod's.</param>
    /// <param name="skills">The original's 24 in 1.0's row, then a mod's.</param>
    public CharacterRules(IReadOnlyList<StatRecord> stats, IReadOnlyList<SkillRecord> skills, ProgressionRecord progression)
    {
        if (stats.Count < Stat.BaseCount || Enumerable.Range(0, Stat.BaseCount).Any(i => stats[i].Id != Stat.Original[i].Record))
            throw new ArgumentException($"The stats start with the original's {Stat.BaseCount}, Intelligence to Level.", nameof(stats));
        if (skills.Count < SkillId.BaseCount || Enumerable.Range(0, SkillId.BaseCount).Any(i => skills[i].Id != SkillId.Original[i].Record))
            throw new ArgumentException($"The skills start with the original's {SkillId.BaseCount}, skills, weapon skills and the shield.", nameof(skills));
        if (progression.Levels is not [0, ..])
            throw new ArgumentException("Level 0 starts at 0 experience.", nameof(progression));
        if (progression.Steps is not [0, ..])
            throw new ArgumentException("The step table starts from a margin of 0.", nameof(progression));
        Stats = stats;
        Skills = skills;
        for (var i = Stat.BaseCount; i < stats.Count; i++)
        {
            if (Stat.TryOf(stats[i].Id) is not { IsBase: false } || !_modStats.TryAdd(stats[i].Id, i))
                throw new ArgumentException($"{stats[i].Id} is in the stats twice, or isn't a mod's stat.", nameof(stats));
        }
        for (var i = SkillId.BaseCount; i < skills.Count; i++)
        {
            if (SkillId.TryOf(skills[i].Id) is not { IsBase: false } || !_modSkills.TryAdd(skills[i].Id, i))
                throw new ArgumentException($"{skills[i].Id} is in the skills twice, or isn't a mod's skill.", nameof(skills));
        }
        StatIds = [.. stats.Select(s => Stat.Of(s.Id))];
        SkillIds = [.. skills.Select(s => SkillId.Of(s.Id))];
        // The menus' order: the skills, then the weapon skills, then the shield; the original's first in each, as SkillIds has them.
        SkillsShown = [.. SkillIds.Where(s => s.IsSkill), .. SkillIds.Where(s => s.IsWeapon), .. SkillIds.Where(s => s.IsShield)];
        Progression = progression;
        Checks = new SkillCheckRules(this, progression.Steps);
    }

    /// <summary>Every stat's record: the original's seven in 1.0's numbers, then a mod's (<see cref="StatIds"/>).</summary>
    public IReadOnlyList<StatRecord> Stats { get; }

    /// <summary>Every stat: the original's seven in 1.0's numbers, then a mod's, by ID.</summary>
    public IReadOnlyList<Stat> StatIds { get; }

    /// <summary>Every skill's, weapon skill's and the shield's record (<see cref="SkillIds"/>).</summary>
    public IReadOnlyList<SkillRecord> Skills { get; }

    /// <summary>
    /// Every skill, weapon skill and the shield: the original's 24 in 1.0's row, then a mod's, by ID. The order the engine asks for a
    /// use in (<see cref="SkillCheckRules.For"/>).
    /// </summary>
    public IReadOnlyList<SkillId> SkillIds { get; }

    /// <summary>The order the menus list skills in: the skills, then the weapon skills, then the shield, the original's first in each.</summary>
    public IReadOnlyList<SkillId> SkillsShown { get; }

    public ProgressionRecord Progression { get; }

    /// <summary>The skill checks and the step table (docs/systems/characters.md#skill-checks).</summary>
    public SkillCheckRules Checks { get; }

    /// <summary>Where a character holds a stat, or −1 for one no plugin has.</summary>
    public int IndexOf(Stat stat) => stat.BaseSlot >= 0 ? stat.BaseSlot : _modStats.GetValueOrDefault(stat.Record, -1);

    /// <summary>Where a character holds a skill, or −1 for one no plugin has.</summary>
    public int IndexOf(SkillId skill) => skill.BaseSlot >= 0 ? skill.BaseSlot : _modSkills.GetValueOrDefault(skill.Record, -1);

    public bool Has(Stat stat) => IndexOf(stat) >= 0;

    public bool Has(SkillId skill) => IndexOf(skill) >= 0;

    /// <summary>A stat's record. One no plugin has is a <see cref="KeyNotFoundException"/>.</summary>
    public StatRecord this[Stat stat] => IndexOf(stat) is var i and >= 0 ? Stats[i] : throw new KeyNotFoundException($"No plugin has {stat.Record}.");

    /// <summary>A skill's record. One no plugin has is a <see cref="KeyNotFoundException"/>.</summary>
    public SkillRecord this[SkillId skill] => IndexOf(skill) is var i and >= 0 ? Skills[i] : throw new KeyNotFoundException($"No plugin has {skill.Record}.");

    /// <summary>A stat's record, or null for one no plugin has.</summary>
    public StatRecord? TryGet(Stat stat) => IndexOf(stat) is var i and >= 0 ? Stats[i] : null;

    /// <summary>A skill's record, or null for one no plugin has.</summary>
    public SkillRecord? TryGet(SkillId skill) => IndexOf(skill) is var i and >= 0 ? Skills[i] : null;

    /// <summary>What spells, potions and enchantments are made of.</summary>
    public required Magic.MagicRules Magic { get; init; }

    public TrainingPrices Training => Progression.Training;

    /// <summary>The schools (<c>aidyn:school/n</c>) by ID; none, and no school learns every school's spells.</summary>
    public IReadOnlyDictionary<RecordId, SchoolRecord> Schools { get; init; } = new Dictionary<RecordId, SchoolRecord>();

    /// <summary>The elements (<c>aidyn:element/n</c>) by ID.</summary>
    public IReadOnlyDictionary<RecordId, ElementRecord> Elements { get; init; } = new Dictionary<RecordId, ElementRecord>();

    /// <summary>The aspects (<c>aidyn:aspect/n</c>, docs/systems/magic.md#the-records) by ID; one that isn't here has no time of day or icon.</summary>
    public IReadOnlyDictionary<RecordId, AspectRecord> Aspects { get; init; } = new Dictionary<RecordId, AspectRecord>();

    /// <summary>The record of an aspect, or null for none.</summary>
    public AspectRecord? AspectOf(RecordId? aspect) => aspect is { } id ? Aspects.GetValueOrDefault(id) : null;

    /// <summary>The unschooled, <c>aidyn:school/4</c>: anyone may learn its spells, and a dispel of it takes nothing off (<see cref="SchoolRecord.Undispellable"/>, the port's rule).</summary>
    public static readonly RecordId Unschooled = RecordId.Decimal(RecordTypes.School, 4);

    /// <summary>Whether a character of <paramref name="school"/> learns every school's spells: Chaos.</summary>
    public bool LearnsEverySchool(RecordId school) => Schools.GetValueOrDefault(school)?.LearnsEverySchool == true;

    /// <summary>Whether a dispel naming <paramref name="school"/> takes nothing off (<see cref="SchoolRecord.Undispellable"/>); a school without a record can be dispelled.</summary>
    public bool IsUndispellable(RecordId school) => Schools.GetValueOrDefault(school)?.Undispellable == true;

    /// <summary>The rules from the loaded plugins: the original's stats and skills in 1.0's numbers, then a mod's (<see cref="ModOrder"/>).</summary>
    public static CharacterRules From(PluginSet plugins) => new(
        [.. Stat.Original.Select(s => plugins.Get<StatRecord>(s.Record)),
            .. ModOrder(plugins.All<StatRecord>(RecordTypes.Stat).Where(s => !Stat.Of(s.Id).IsBase), s => s.Id)],
        [.. SkillId.Original.Select(s => plugins.Get<SkillRecord>(s.Record)),
            .. ModOrder(plugins.All<SkillRecord>(RecordTypes.Skill).Where(s => !SkillId.Of(s.Id).IsBase), s => s.Id),
            .. ModOrder(plugins.All<SkillRecord>(RecordTypes.WeaponSkill).Where(s => !SkillId.Of(s.Id).IsBase), s => s.Id)],
        plugins.Singleton<ProgressionRecord>())
    {
        Magic = HBHT.Core.Magic.MagicRules.From(plugins),
        Schools = plugins.All<SchoolRecord>(RecordTypes.School).ToDictionary(s => s.Id),
        Elements = plugins.All<ElementRecord>(RecordTypes.Element).ToDictionary(e => e.Id),
        Aspects = plugins.All<AspectRecord>(RecordTypes.Aspect).ToDictionary(a => a.Id),
    };

    /// <summary>A mod's stats or skills in the order the rules hold them: by namespace, then by key, numerically where it's a number.</summary>
    public static IEnumerable<T> ModOrder<T>(IEnumerable<T> records, Func<T, RecordId> id) => records
        .OrderBy(r => id(r).Namespace, StringComparer.Ordinal)
        .ThenBy(r => long.TryParse(id(r).Key, out _) ? 0 : 1)
        .ThenBy(r => long.TryParse(id(r).Key, out var n) ? n : 0)
        .ThenBy(r => id(r).Key, StringComparer.Ordinal);

    /// <summary>
    /// The level <paramref name="exp"/> reaches: the last whose threshold it's reached
    /// (<c>Entity::GetLevel</c>). Past the table, the last level.
    /// </summary>
    public int LevelFor(uint exp)
    {
        var levels = Progression.Levels;
        for (var level = 0; level < levels.Count; level++)
        {
            if (exp < (uint)levels[level])
                return (ushort)(level - 1);
        }
        return levels.Count - 1;
    }

    /// <summary>The experience the level after <paramref name="exp"/>'s starts at, or null past the last (<c>Entity::GetEXPTNL</c>).</summary>
    public uint? NextLevelExp(uint exp)
    {
        var next = (ushort)(LevelFor(exp) + 1);
        return next < Progression.Levels.Count ? (uint)Progression.Levels[next] : null;
    }

    /// <summary>
    /// What raising a stat, skill or spell from <paramref name="level"/> costs in experience: (level + 1)² × its
    /// <paramref name="cost"/> (<c>CharStats::GetTraningPrice</c>, <c>CharSkills::GetSkillXpMod</c>, <c>WidgetSpellTrain::Confirm</c>).
    /// </summary>
    public static int TrainingCost(int level, int cost) => (level + 1) * (level + 1) * cost;

    /// <summary>A trainer's gold price for raising a skill or spell from <paramref name="level"/> (<c>GetSkillTrainGoldPrice</c>).</summary>
    public int GoldPrice(int level) =>
        (byte)level != 0 ? ((byte)level + 1) * Training.GoldPerLevel : Training.FirstLevelGold;
}
