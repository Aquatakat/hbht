using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Core.Magic;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>
/// Spells, potions and the magic record as the importer writes them (src/HBHT.Rom/Import/MagicImporter.cs, whose real-data tests
/// check them against the ROM), for the rules the core's tests build by hand.
/// </summary>
internal static class MagicData
{
    private static RecordId Stat(HBHT.Core.Characters.Stat stat) => (stat).Record;

    private static RecordId SkillOf(Skill skill) => ((SkillId)skill).Record;

    public static readonly EffectDuration Cast = new(PerLevel: 1800);

    public static readonly MagicRecord Record = new(RecordId.Decimal(RecordTypes.Magic, 0),
        new CastChance(new Dictionary<RecordId, int> { [Stat(HBHT.Core.Characters.Stat.Intelligence)] = 4 }, 6, 5, new DayFactors(0.75f, 1.25f, 1.25f, 0.75f, 0.75f),
            HitData.CastCritical, new Dictionary<RecordId, int> { [Stat(HBHT.Core.Characters.Stat.Level)] = 1 }),
        new ResistRoll(new Dictionary<RecordId, int> { [Stat(HBHT.Core.Characters.Stat.Willpower)] = 3, [Stat(HBHT.Core.Characters.Stat.Endurance)] = 1 }, 0.75f, 1.25f,
            new Dictionary<RecordId, int> { [Stat(HBHT.Core.Characters.Stat.Level)] = 1 }), RoundTicks: 600, MostDisabled: 2, Improvement: BattleData.Spell, MaxLevel: 10,
        Cost: new CastCost(1, 1), LevelsPerTarget: 2, PotionMargin: 255);

    /// <summary>The inventory's record, with the reagents' items.</summary>
    public static readonly InventoryRecord Inventory = new(RecordId.Decimal(RecordTypes.Inventory, 0), StackLimit: 99, GeneralSlots: 20,
        Spice: RecordId.Hex(RecordTypes.Item, 0x1101), Herb: RecordId.Hex(RecordTypes.Item, 0x1102), Gemstone: RecordId.Hex(RecordTypes.Item, 0x1103),
        DefaultIcon: RecordId.Hex(RecordTypes.Image, 0), MerchantStep: 0.1f, SellShare: 0.5f, LeastSale: 2, Appraisal: ItemData.Judging, SkillBonusesApplyUnlearnt: [ItemKind.Body, ItemKind.Shield]);

    public static SpellRecord Spell(int id, string name, RecordId school, IReadOnlyList<Effect> effects, EffectDuration? duration = null,
        SpellTargetType type = SpellTargetType.Party, SpellTargetCount count = SpellTargetCount.ByLevel, Resisted resisted = Resisted.Never,
        int stamina = 6, bool noReagent = false, int? ai = null, int position = 0, SpellSpecial special = SpellSpecial.None) =>
        new(RecordId.Hex(RecordTypes.Spell, id), name, school, stamina, new SpellTargeting(type, count), 1, special, 3,
            noReagent ? null : Inventory.Spice, 100,
            Effects: effects, Duration: duration, Resisted: resisted, Appeal: ai, Position: position);

    public static readonly SpellRecord Endurance = Spell(0x0310, "Endurance", BaseSchools.Naming,
        [new StatEffect(Stat(HBHT.Core.Characters.Stat.Endurance), Magnitude.Per(2))], Cast, ai: 52, position: 19);

    public static readonly SpellRecord Weakness = Spell(0x0313, "Weakness", BaseSchools.Naming,
        [new StatEffect(Stat(HBHT.Core.Characters.Stat.Endurance), Magnitude.Per(-2))], Cast, SpellTargetType.Enemy, resisted: Resisted.Always, ai: 32);

    public static readonly SpellRecord Exhaustion = Spell(0x0318, "Exhaustion", BaseSchools.Necromancy,
        [new StatEffect(Stat(HBHT.Core.Characters.Stat.Stamina), Magnitude.Per(-2))], Cast, SpellTargetType.Enemy, resisted: Resisted.Always, ai: 34);

    public static readonly SpellRecord Clumsiness = Spell(0x032A, "Clumsiness", BaseSchools.Star,
        [new StatEffect(Stat(HBHT.Core.Characters.Stat.Dexterity), Magnitude.Per(-2))], Cast, SpellTargetType.Enemy, resisted: Resisted.Always, ai: 35);

    public static readonly SpellRecord Poison = Spell(0x0332, "Poison", BaseSchools.Unschooled, [new PoisonEffect(Magnitude.Per(0.5f))], Cast,
        SpellTargetType.Enemy, SpellTargetCount.One, Resisted.Always, ai: 21, special: SpellSpecial.Heavy);

    public static readonly SpellRecord RemovePoison = Spell(0x0338, "Remove Poison", BaseSchools.Elemental,
        [new CureEffect([Poison.Id], BeatsMargin: true)], count: SpellTargetCount.One, ai: 83);

    public static readonly SpellRecord CheatDeath = Spell(0x033F, "Cheat Death", BaseSchools.Necromancy, [new CheatDeathEffect(PerMargin: 2)], Cast,
        count: SpellTargetCount.One, ai: 82);

    public static readonly SpellRecord SpiritShield = Spell(0x031C, "Spirit Shield", BaseSchools.Necromancy,
        [new ProtectionEffect(Magnitude.Per(2), Magnitude.Per(1))], Cast, count: SpellTargetCount.All, ai: 61);

    public static readonly SpellRecord AirShield = Spell(0x0300, "Air Shield", BaseSchools.Elemental,
        [new ProtectionEffect(Magnitude.Per(2))], Cast, count: SpellTargetCount.All, ai: 61);

    public static readonly SpellRecord Haste = Spell(0x0317, "Haste", BaseSchools.Necromancy, [new FieldRadiusEffect(Magnitude.Per(1))], Cast,
        count: SpellTargetCount.All, ai: 73);

    public static readonly SpellRecord StellarGravity = Spell(0x032F, "Stellar Gravity", BaseSchools.Star,
        [new FieldRadiusEffect(Magnitude.Per(-1))], Cast, SpellTargetType.Enemy, SpellTargetCount.One, Resisted.Always, ai: 41);

    public static readonly SpellRecord WebOfStarlight = Spell(0x0330, "Web Of Starlight", BaseSchools.Star,
        [new ImmobiliseEffect(2), new DamagePerRoundEffect(new Dice(2))], Cast, SpellTargetType.Enemy, SpellTargetCount.One, Resisted.Always,
        ai: 43);

    public static readonly SpellRecord WraithTouch = Spell(0x0333, "Wraith Touch", BaseSchools.Necromancy,
        [new DrainStatEffect([Stat(HBHT.Core.Characters.Stat.Intelligence), Stat(HBHT.Core.Characters.Stat.Willpower), Stat(HBHT.Core.Characters.Stat.Dexterity),
            Stat(HBHT.Core.Characters.Stat.Strength)], new Dice(2))], new EffectDuration(Battle: true), SpellTargetType.Enemy, SpellTargetCount.One,
        Resisted.Always, ai: 36);

    public static readonly SpellRecord DispelNaming = Spell(0x0322, "Dispel Naming", BaseSchools.Unschooled, [new DispelEffect(BaseSchools.Naming)],
        type: SpellTargetType.Area, count: SpellTargetCount.All, ai: 81);

    public static readonly SpellRecord Photosynthesis = Spell(0x0339, "Photosynthesis", BaseSchools.Star, [new HealPerRoundEffect(PerMargin: 1)], Cast,
        ai: 83);

    public static readonly SpellRecord VsNaming = Spell(0x031E, "vs. Naming", BaseSchools.Unschooled,
        [new WardEffect(BaseSchools.Naming, Magnitude.Per(6))], Cast, ai: 71);

    public static readonly SpellRecord Weakening2 = Spell(0x0302, "Debilitation", BaseSchools.Elemental,
        [new StatEffect(Stat(HBHT.Core.Characters.Stat.Strength), Magnitude.Per(-2))], Cast, SpellTargetType.Enemy, resisted: Resisted.Always, ai: 31);

    public static readonly SpellRecord[] Spells =
    [
        Endurance, Weakness, Exhaustion, Clumsiness, Poison, RemovePoison, CheatDeath, SpiritShield, AirShield, Haste, StellarGravity,
        WebOfStarlight, WraithTouch, DispelNaming, Photosynthesis, VsNaming, Weakening2,
    ];

    private static readonly EffectDuration PotionTime = new(Flat: 648000);

    /// <summary>A potion's effects and duration, as the importer writes them.</summary>
    public static (IReadOnlyList<Effect>? Effects, EffectDuration? Duration) Potion(BasePotion potion) => potion switch
    {
        BasePotion.FireFlask => ([new BlastEffect(new Dice(4))], null),
        BasePotion.InfernoFlask => ([new BlastEffect(new Dice(8))], null),
        BasePotion.SleepGas => ([new BlastEffect(new Dice(0, 6, 15), Stamina: true)], null),
        BasePotion.AcidFlask => ([new BlastEffect(new Dice(2)), new CorrodeEffect(new Dice(2), Magnitude.Per(-1))], PotionTime),
        BasePotion.Healing => ([new HealEffect(15, 25)], null),
        BasePotion.Curing => ([new HealEffect(40, 60)], null),
        BasePotion.Stamina => ([new CureEffect([Exhaustion.Id]), new StaminaEffect(Magnitude.Fixed(0), ToBase: true)], null),
        BasePotion.Antidote => ([new CureEffect([Poison.Id])], null),
        BasePotion.Restore => ([new CureEffect([WraithTouch.Id, Weakening2.Id, Weakness.Id, Exhaustion.Id,
            RecordId.Hex(RecordTypes.Spell, 0x0336), Clumsiness.Id])], null),
        BasePotion.Strength => ([new StatEffect(Stat(HBHT.Core.Characters.Stat.Strength), Magnitude.Fixed(10))], PotionTime),
        BasePotion.Dexterity => ([new StatEffect(Stat(HBHT.Core.Characters.Stat.Dexterity), Magnitude.Fixed(10))], PotionTime),
        BasePotion.Clarity => ([new SkillEffect(SkillOf(Skill.Loremaster), Magnitude.Fixed(3))], PotionTime),
        BasePotion.Charisma => ([new SkillEffect(SkillOf(Skill.Diplomat), Magnitude.Fixed(3))], PotionTime),
        BasePotion.Defence => ([new ProtectionEffect(Magnitude.Fixed(15))], PotionTime),
        BasePotion.Stealth => ([new SkillEffect(SkillOf(Skill.Stealth), Magnitude.Fixed(3))], PotionTime),
        _ => (null, null),
    };

    /// <summary>How a potion is used, as the importer writes it: the flasks thrown, Stealth only in trek, the rest anywhere.</summary>
    public static PotionUse Use(BasePotion potion) => potion switch
    {
        < BasePotion.Healing => PotionUse.Throw,
        BasePotion.Stealth => PotionUse.DrinkInTrek,
        _ => PotionUse.DrinkInTrek | PotionUse.DrinkInBattle,
    };

    public static readonly MagicRules Rules = new(Record, Spells, Enum.GetValues<BasePotion>().Select(PotionData.Of), Inventory);
}
