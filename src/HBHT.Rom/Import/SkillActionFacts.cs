using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Db;
using HBHT.Rom.Text;
using HBHT.Rom.Engine;

namespace HBHT.Rom.Import;

/// <summary>
/// What each of the twelve skills lets a member do in 1.0 (docs/systems/characters.md#skill-actions): facts from its code, which the port ported from the machine code
/// before they came out into the skill records. The Healer's three tasks (<c>WidgetMenuHealer</c>, <c>Party::PrintHeal</c>,
/// <c>HerbHeal</c>, <c>HealingFunc2</c>; in a battle <c>Combatant.ResolveHealer</c>, <c>0x8006591C</c>), the Troubadour's Perform
/// (<c>Combatant.StartTroubadour</c>, <c>0x800662F4</c>, <c>TroubadourScale</c>, <c>0x80062C58</c>, <c>TurnOrder.EndRound</c>,
/// <c>0x8006A62C</c>), and the Alchemist's and the Mechanic's crafting (<c>WidgetPotionCraft</c>, <c>WidgetArmorCraft</c>). Their
/// words are the Common strings' and the combat menu's C strings.
/// </summary>
public static class SkillActionFacts
{
    /// <summary>
    /// The Common strings' lines the Party tab's popups take (<c>get_crafting_menu</c>): the Alchemist's title, the Mechanic's and its
    /// line with nothing to make, the Healer's title and its three tasks.
    /// </summary>
    public const int AlchemyLine = 454, NoArmorLine = 461, CreateArmorLine = 462, HealerTasksLine = 465, LayOnHandsLine = 466,
        HealWithHerbsLine = 467, RestoreLine = 468;

    private static readonly RecordId Intelligence = Stat(0), Willpower = Stat(1), Dexterity = Stat(2), Endurance = Stat(3),
        Strength = Stat(4), Stamina = Stat(5);

    /// <summary>The skills given their actions, from the Common strings and the combat menu's words, the herb the Healer uses.</summary>
    public static List<SkillRecord> With(List<SkillRecord> skills, GameDb db, RomImage rom, RecordId herb)
    {
        var common = db.Strings[RomStringTable.Common];
        string Line(int n) => DialogueText.Unescape(common[n]);
        string Battle(CodeTable table) => MenuTables.Text(rom, table);
        return [.. skills.Select((s, n) => For(n, Line, Battle, herb) is var (actions, title) ? s with { Actions = actions, ActionsTitle = title } : s)];
    }

    /// <summary>Skill <paramref name="skill"/>'s actions and their popup's title, or null for one that offers none.</summary>
    public static (IReadOnlyList<SkillAction> Actions, string? Title)? For(int skill, Func<int, string> common, Func<CodeTable, string> battle,
        RecordId herb) => skill switch
    {
        // Alchemist: its recipes in the potions' manner, under "Perform Alchemy".
        0 => ([new SkillAction("alchemy", common(AlchemyLine), SkillActionPlaces.Menu, Craft: CraftManner.Potion)], null),
        // Healer: under "Healer Tasks". Lay On Hands at another, offered in a battle from max(1, 11 − Healer) Stamina, costing 3, healing
        // 5 + Healer × 2. Heal With Herbs at anyone, a herb, then for max(1, 5 − Healer) Stamina Intelligence × 4 + Healer × 11, healing
        // 4 × the step. Restore, the pause menu's alone, a herb, then for max(0, 15 − Healer) Intelligence × 2 + Healer × 5, restoring
        // 2 × the step of Intelligence, Willpower, Dexterity, Endurance, Strength or Stamina (WidgetMenuHealer::PrintRestore's order).
        2 => ([
            new SkillAction("layOnHands", common(LayOnHandsLine), SkillActionPlaces.Menu | SkillActionPlaces.Battle, ActionTarget.OtherAlly,
                BattleName: Differing(battle(CodeTable.CombatLayOnHands), common(LayOnHandsLine)),
                Offered: new SkillStamina(11, Least: 1), Stamina: new SkillStamina(3, PerLevel: 0, Paid: StaminaPaid.First),
                Effects: [new HealEffect(Amount: new Magnitude(5, 2))]),
            new SkillAction("healWithHerbs", common(HealWithHerbsLine), SkillActionPlaces.Menu | SkillActionPlaces.Battle, ActionTarget.Ally,
                BattleName: Differing(battle(CodeTable.CombatHealWithHerbs), common(HealWithHerbsLine)),
                Uses: [new Ingredient(herb, 1)], Offered: new SkillStamina(5, Least: 1),
                Check: new SkillCheck(SkillCheckWho.Chosen, PerLevel: 11, Stats: Weights((Intelligence, 4)),
                    Stamina: new SkillStamina(5, Least: 1, Paid: StaminaPaid.First)),
                Effects: [new HealEffect(Amount: new Magnitude(0, 4))]),
            new SkillAction("restore", common(RestoreLine), SkillActionPlaces.Menu, ActionTarget.Ally, Uses: [new Ingredient(herb, 1)],
                Check: new SkillCheck(SkillCheckWho.Chosen, PerLevel: 5, Stats: Weights((Intelligence, 2)),
                    Stamina: new SkillStamina(15, Paid: StaminaPaid.First)),
                Effects: [new RestoreStatEffect(new Magnitude(0, 2), [Intelligence, Willpower, Dexterity, Endurance, Strength, Stamina])]),
        ], common(HealerTasksLine)),
        // Mechanic: its recipes in armor's manner, under "Create Armor", saying so with no hide for any.
        4 => ([new SkillAction("armorcraft", common(CreateArmorLine), SkillActionPlaces.Menu, Craft: CraftManner.Armor, None: common(NoArmorLine))], null),
        // Troubadour: Perform, the battle's alone, (Troubadour × 5 + Intelligence) × 2 against a d100, passing at it: 3 Stamina, then 1
        // a round; the party's chances × (1.05 + the step × 0.01), the enemies' × (0.95 − the step × 0.01).
        9 => ([
            new SkillAction("perform", battle(CodeTable.CombatPerform), SkillActionPlaces.Battle, ActionTarget.Self,
                Check: new SkillCheck(SkillCheckWho.Chosen, PerLevel: 10, Stats: Weights((Intelligence, 2)), PassesAtTotal: true),
                Effects: [new PerformanceEffect(new ChanceScale(1.05f, 0.01f), new ChanceScale(0.95f, -0.01f), Stamina: 3, StaminaPerRound: 1,
                    BattleFacts.Performance)]),
        ], null),
        _ => null,
    };

    // The battle row's words, where they differ from the Party tab's.
    private static string? Differing(string battle, string menu) => battle == menu ? null : battle;

    private static Dictionary<RecordId, int> Weights(params (RecordId Stat, int Weight)[] stats) => stats.ToDictionary(s => s.Stat, s => s.Weight);

    private static RecordId Stat(int n) => RecordId.Decimal(RecordTypes.Stat, n);
}
