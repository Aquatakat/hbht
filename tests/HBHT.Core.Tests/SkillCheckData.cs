using HBHT.Core.Characters;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>
/// The step table and the twelve skills' checks with 1.0's numbers, as the importer writes them (<c>SkillCheckFacts</c>,
/// <c>CharacterTables.SkillSteps</c>), for the hand-made rules of the core's tests.
/// </summary>
internal static class SkillCheckData
{
    public static readonly int[] Steps = [0, 26, 46, 62, 81, 96, 111, 122, 133, 144, 155, 166, 177, 188, 199, 210, 221, 232, 243, 255, 266];

    private static readonly RecordId Intelligence = RecordIds.Stat(0), Dexterity = RecordIds.Stat(2), Stamina = RecordIds.Stat(5);

    /// <summary>The checks of skill slot <paramref name="slot"/>; none past the twelve skills, or for Stealth.</summary>
    public static SkillChecks? For(int slot) => slot switch
    {
        0 => new(Script: Inverted(6, (Intelligence, 3)), Craft: new(SkillCheckWho.Chosen, PerLevel: 6, Stats: Weights((Intelligence, 3)))),
        1 => new(Script: new(SkillCheckWho.Party, Living: true, PerLevel: 10, Stats: Weights((Intelligence, 3)), Plus: 50, Summed: true,
            SecondRoll: new(3, 2))),
        2 => new(Script: Inverted(10, (Intelligence, 3))),
        3 => new(Script: new(SkillCheckWho.Party, Living: true, PerLevel: 6, Stats: Weights((Intelligence, 3)), Summed: true)),
        4 => new(Script: Inverted(10, (Intelligence, 2), (Dexterity, 2)),
            Trap: new(SkillCheckWho.Able, PerLevel: 10, Stats: Weights((Intelligence, 4)), Stamina: new(10, Least: 1)),
            Craft: new(SkillCheckWho.Chosen, PerLevel: 10, Stats: Weights((Intelligence, 2), (Dexterity, 2)), Stamina: new(5, Least: 1))),
        5 => new(Script: new(SkillCheckWho.Party, PerLevel: 10, Stats: Weights((Intelligence, 3)), Inverted: true),
            Barter: new(Living: true, NeedsSkill: true, Stamina: new(15)),
            Appraise: new(SkillCheckWho.Best, PerLevel: 6, Stats: Weights((Intelligence, 1)))),
        6 => new(Script: new(SkillCheckWho.Party, PerLevel: 10, Plus: 80, Inverted: true),
            Harvest: new(PerLevel: 7, Stats: Weights((Intelligence, 1))),
            SecretDoor: new(SkillCheckWho.Best, PerLevel: 10, Stats: Weights((Intelligence, 3))),
            Ambush: new(SkillCheckWho.Able, PerLevel: 10, Stats: Weights((Intelligence, 3)), Stamina: new(5, Least: 1))),
        8 => new(Script: Inverted(10, (Intelligence, 4)), Lock: new(Stamina: new(10, Least: 1)), LockLevels: new(10, 3, 6)),
        9 => new(Script: new(PerLevel: 1, Stats: Weights((Dexterity, 3)), NeedsSkill: true, Forgotten: true)),
        10 => new(Script: Inverted(7, (Intelligence, 1), (Stamina, 1))),
        11 => new(Script: Inverted(10, (Intelligence, 2))),
        _ => null,
    };

    private static SkillCheck Inverted(int perLevel, params (RecordId Stat, int Weight)[] stats) => new(PerLevel: perLevel, Stats: Weights(stats), Inverted: true);

    private static Dictionary<RecordId, int> Weights(params (RecordId Stat, int Weight)[] stats) => stats.ToDictionary(s => s.Stat, s => s.Weight);
}

/// <summary>
/// The skills' actions with 1.0's numbers, as the importer writes them (<c>SkillActionFacts</c>), for the hand-made rules of the core's
/// tests: their words the menu tests' common lines, <c>"466|%s|%s|%d"</c> for line 466, their results' that line's number and the placeholders
/// in 1.0's order (<c>"440|{user}|{target}|{amount}"</c>), and the herb <see cref="TradeData.Herb"/>.
/// </summary>
internal static class SkillActionData
{
    public static readonly RecordId Herb = RecordId.Hex(RecordTypes.Item, 0x0900 + 901);

    private static readonly RecordId Intelligence = RecordIds.Stat(0);

    private static string Line(int n) => $"{n}|%s|%s|%d";

    // A result line: its number, then what 1.0 fills it with, in order, up to three.
    private static string Says(int n, params string[] placeholders) => string.Join('|', [n.ToString(System.Globalization.CultureInfo.InvariantCulture),
        .. placeholders, .. Enumerable.Repeat("", 3 - placeholders.Length)]);

    private static readonly ActionText Healed = new(Says(440, ActionText.User, ActionText.Target, ActionText.Amount), Says(439, ActionText.Target),
        Says(438, ActionText.User), BattleDone: "{user} heals {target}", BattleFailed: "{user} fails to perform healing");

    /// <summary>The actions of skill slot <paramref name="slot"/>, and their popup's title.</summary>
    public static (IReadOnlyList<SkillAction>? Actions, string? Title) For(int slot) => slot switch
    {
        0 => ([new SkillAction("alchemy", Line(454), SkillActionPlaces.Menu, Craft: CraftManner.Potion,
            Text: new ActionText(Says(456), Failed: Says(455), Missing: Says(457), Flask: new CraftLines(Says(459), Says(458), Says(460))))], null),
        2 => ([LayOnHands, HealWithHerbs, Restore], Line(465)),
        4 => ([new SkillAction("armorCraft", Line(462), SkillActionPlaces.Menu, Craft: CraftManner.Armor,
            Text: new ActionText(Says(464), Failed: Says(463), None: Says(461)))], null),
        9 => ([Perform], null),
        _ => (null, null),
    };

    public static readonly SkillAction LayOnHands = new("layOnHands", Line(466), SkillActionPlaces.Menu | SkillActionPlaces.Battle,
        ActionTarget.OtherAlly, Offered: new SkillStamina(11, Least: 1), Stamina: new SkillStamina(3, PerLevel: 0, Paid: StaminaPaid.First),
        Effects: [new HealEffect(Amount: new Magnitude(5, 2))], Text: Healed);

    public static readonly SkillAction HealWithHerbs = new("healWithHerbs", Line(467), SkillActionPlaces.Menu | SkillActionPlaces.Battle,
        ActionTarget.Ally, Uses: [new Ingredient(Herb, 1)], Offered: new SkillStamina(5, Least: 1),
        Check: new SkillCheck(SkillCheckWho.Chosen, PerLevel: 11, Stats: new Dictionary<RecordId, int> { [Intelligence] = 4 },
            Stamina: new SkillStamina(5, Least: 1, Paid: StaminaPaid.First)),
        Effects: [new HealEffect(Amount: new Magnitude(0, 4))], Text: Healed);

    public static readonly SkillAction Restore = new("restore", Line(468), SkillActionPlaces.Menu, ActionTarget.Ally, Uses: [new Ingredient(Herb, 1)],
        Check: new SkillCheck(SkillCheckWho.Chosen, PerLevel: 5, Stats: new Dictionary<RecordId, int> { [Intelligence] = 2 },
            Stamina: new SkillStamina(15, Paid: StaminaPaid.First)),
        Effects: [new RestoreStatEffect(new Magnitude(0, 2), [.. new[] { 0, 1, 2, 3, 4, 5 }.Select(RecordIds.Stat)])],
        Text: new ActionText(Says(446, ActionText.Target, ActionText.Stat, ActionText.Amount), Says(470, ActionText.Target, ActionText.Stat),
            Says(438, ActionText.User)));

    public static readonly SkillAction Perform = new("perform", "Perform", SkillActionPlaces.Battle, ActionTarget.Self,
        Check: new SkillCheck(SkillCheckWho.Chosen, PerLevel: 10, Stats: new Dictionary<RecordId, int> { [Intelligence] = 2 }, PassesAtTotal: true),
        Effects: [new PerformanceEffect(new ChanceScale(1.05f, 0.01f), new ChanceScale(0.95f, -0.01f), Stamina: 3, StaminaPerRound: 1,
            BattleData.Performance)],
        Text: new ActionText(BattleDone: "{user} performs", BattleFailed: "{user} fails to perform", TooWeak: "{user} is too weak to perform",
            AlreadyPerforming: "{performer} is already performing", Continues: "{user} continues to perform"));

    /// <summary>The Healer's action <paramref name="action"/>, as a member takes it up.</summary>
    public static SkillActionChoice Healer(SkillAction action) => new(Skill.Healer, action);
}
