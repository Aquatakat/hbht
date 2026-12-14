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
/// words are the Common strings', the combat strings' and the combat menu's C strings, each line's <c>%s</c> and <c>%d</c> named for
/// what 1.0 fills it with (<see cref="ActionText"/>).
/// </summary>
public static class SkillActionFacts
{
    /// <summary>
    /// The Common strings' lines the Party tab's popups take (<c>get_crafting_menu</c>): the Alchemist's title, the Mechanic's and its
    /// line with nothing to make, the Healer's title and its three tasks.
    /// </summary>
    public const int AlchemyLine = 454, NoArmorLine = 461, CreateArmorLine = 462, HealerTasksLine = 465, LayOnHandsLine = 466,
        HealWithHerbsLine = 467, RestoreLine = 468;

    /// <summary>
    /// The Common strings' result lines: healing's (<c>Party.LayOnHands</c> <c>0x80077778</c>, <c>Party.HealWithHerbs</c> <c>0x8007798C</c>:
    /// failed 438, at the most 439, healed 440, the healer then the target), Restore's (<c>Party.Restore</c> <c>0x80077C10</c>: restored
    /// 446 and at the most 470, the target then the stat), the potions' (<c>0x800033C4</c>, <c>0x80003404</c>, <c>0x80003444</c>: failed,
    /// made and missing, 455–457, and a flask's 458–460) and armor's (<c>0x80002C80</c>: failed 463, made 464).
    /// </summary>
    public const int HealFailedLine = 438, AtMaxHealthLine = 439, HealsByLine = 440, RestoredByLine = 446, StatAtMaxLine = 470,
        PotionFailedLine = 455, PotionMadeLine = 456, PotionMissingLine = 457, FlaskFailedLine = 458, FlaskMadeLine = 459,
        FlaskMissingLine = 460, ArmorFailedLine = 463, ArmorMadeLine = 464;

    /// <summary>
    /// The combat strings' offsets: healing's (<c>Combatant.ResolveHealer</c>: healed <c>0x10</c> at <c>0x80065A10</c>, failed <c>0x1C</c>
    /// at <c>0x80065A78</c>) and a performance's (<c>Combatant.StartTroubadour</c>: already performing <c>0xC0</c>, too weak <c>0xC4</c>,
    /// failed <c>0xC8</c>, performs <c>0xCC</c>; <c>TurnOrder.BeginTurn</c>: continues <c>0xD0</c> at <c>0x8006AAB0</c>).
    /// </summary>
    public const int HealsLine = 0x10, HealingFailsLine = 0x1C, PerformingLine = 0xC0, TooWeakLine = 0xC4, FailsToPerformLine = 0xC8,
        PerformsLine = 0xCC, ContinuesLine = 0xD0;

    private static readonly RecordId Intelligence = Stat(0), Willpower = Stat(1), Dexterity = Stat(2), Endurance = Stat(3),
        Strength = Stat(4), Stamina = Stat(5);

    /// <summary>The skills given their actions, from the Common strings, the combat strings and the combat menu's words, the herb the Healer uses.</summary>
    public static List<SkillRecord> With(List<SkillRecord> skills, GameDb db, RomImage rom, RecordId herb)
    {
        var common = db.Strings[RomStringTable.Common];
        var combat = db.Strings[RomStringTable.Combat];
        string Line(int n) => DialogueText.Unescape(common[n]);
        string Combat(int offset) => DialogueText.Unescape(combat[offset / 4]);
        string Battle(CodeTable table) => MenuTables.Text(rom, table);
        return [.. skills.Select((s, n) => For(n, Line, Combat, Battle, herb) is var (actions, title) ? s with { Actions = actions, ActionsTitle = title } : s)];
    }

    /// <summary>Skill <paramref name="skill"/>'s actions and their popup's title, or null for one that offers none.</summary>
    public static (IReadOnlyList<SkillAction> Actions, string? Title)? For(int skill, Func<int, string> common, Func<int, string> combat,
        Func<CodeTable, string> battle, RecordId herb)
    {
        // The lines' %s and %d, named for what 1.0's sprintf fills them with, in its order.
        string Named(string line, params string[] names)
        {
            foreach (var name in names)
            {
                var at = line.IndexOf('%');
                var end = at + 1;
                while (end < line.Length && line[end] is 'l' or 'h')
                    end++;
                if (at < 0 || end >= line.Length || line[end] is not ('s' or 'd' or 'u' or 'i'))
                    throw new InvalidDataException($"\"{line}\" has no conversion for {name}.");
                line = string.Concat(line.AsSpan(0, at), name, line.AsSpan(end + 1));
            }
            return line;
        }
        var healed = new ActionText(
            Done: Named(common(HealsByLine), ActionText.User, ActionText.Target, ActionText.Amount),
            NotNeeded: Named(common(AtMaxHealthLine), ActionText.Target),
            Failed: Named(common(HealFailedLine), ActionText.User),
            BattleDone: Named(combat(HealsLine), ActionText.User, ActionText.Target),
            BattleFailed: Named(combat(HealingFailsLine), ActionText.User));
        return skill switch
        {
            // Alchemist: its recipes in the potions' manner, under "Perform Alchemy".
            // Its lines: made, failed and missing, a flask's its own (by the recipe's kind, 0x800033C4's sltiu 4).
            0 => ([new SkillAction("alchemy", common(AlchemyLine), SkillActionPlaces.Menu, Craft: CraftManner.Potion,
                Text: new ActionText(Done: common(PotionMadeLine), Failed: common(PotionFailedLine), Missing: common(PotionMissingLine),
                    Flask: new CraftLines(common(FlaskMadeLine), common(FlaskFailedLine), common(FlaskMissingLine))))], null),
            // Healer: under "Healer Tasks". Lay On Hands at another, offered in a battle from max(1, 11 − Healer) Stamina, costing 3, healing
            // 5 + Healer × 2. Heal With Herbs at anyone, a herb, then for max(1, 5 − Healer) Stamina Intelligence × 4 + Healer × 11, healing
            // 4 × the step. Restore, the pause menu's alone, a herb, then for max(0, 15 − Healer) Intelligence × 2 + Healer × 5, restoring
            // 2 × the step of Intelligence, Willpower, Dexterity, Endurance, Strength or Stamina (WidgetMenuHealer::PrintRestore's order).
            2 => ([
                new SkillAction("layOnHands", common(LayOnHandsLine), SkillActionPlaces.Menu | SkillActionPlaces.Battle, ActionTarget.OtherAlly,
                    BattleName: Differing(battle(CodeTable.CombatLayOnHands), common(LayOnHandsLine)),
                    Offered: new SkillStamina(11, Least: 1), Stamina: new SkillStamina(3, PerLevel: 0, Paid: StaminaPaid.First),
                    Effects: [new HealEffect(Amount: new Magnitude(5, 2))], Text: healed),
                new SkillAction("healWithHerbs", common(HealWithHerbsLine), SkillActionPlaces.Menu | SkillActionPlaces.Battle, ActionTarget.Ally,
                    BattleName: Differing(battle(CodeTable.CombatHealWithHerbs), common(HealWithHerbsLine)),
                    Uses: [new Ingredient(herb, 1)], Offered: new SkillStamina(5, Least: 1),
                    Check: new SkillCheck(SkillCheckWho.Chosen, PerLevel: 11, Stats: Weights((Intelligence, 4)),
                        Stamina: new SkillStamina(5, Least: 1, Paid: StaminaPaid.First)),
                    Effects: [new HealEffect(Amount: new Magnitude(0, 4))], Text: healed),
                new SkillAction("restore", common(RestoreLine), SkillActionPlaces.Menu, ActionTarget.Ally, Uses: [new Ingredient(herb, 1)],
                    Check: new SkillCheck(SkillCheckWho.Chosen, PerLevel: 5, Stats: Weights((Intelligence, 2)),
                        Stamina: new SkillStamina(15, Paid: StaminaPaid.First)),
                    Effects: [new RestoreStatEffect(new Magnitude(0, 2), [Intelligence, Willpower, Dexterity, Endurance, Strength, Stamina])],
                    Text: new ActionText(
                        Done: Named(common(RestoredByLine), [ActionText.Target, ActionText.Stat, ActionText.Amount]),
                        NotNeeded: Named(common(StatAtMaxLine), [ActionText.Target, ActionText.Stat]),
                        Failed: healed.Failed)),
            ], common(HealerTasksLine)),
            // Mechanic: its recipes in armor's manner, under "Create Armor", saying so with no hide for any.
            4 => ([new SkillAction("armorCraft", common(CreateArmorLine), SkillActionPlaces.Menu, Craft: CraftManner.Armor,
                Text: new ActionText(Done: common(ArmorMadeLine), Failed: common(ArmorFailedLine), None: common(NoArmorLine)))], null),
            // Troubadour: Perform, the battle's alone, (Troubadour × 5 + Intelligence) × 2 against a d100, passing at it: 3 Stamina, then 1
            // a round; the party's chances × (1.05 + the step × 0.01), the enemies' × (0.95 − the step × 0.01).
            9 => ([
                new SkillAction("perform", battle(CodeTable.CombatPerform), SkillActionPlaces.Battle, ActionTarget.Self,
                    Check: new SkillCheck(SkillCheckWho.Chosen, PerLevel: 10, Stats: Weights((Intelligence, 2)), PassesAtTotal: true),
                    Effects: [new PerformanceEffect(new ChanceScale(1.05f, 0.01f), new ChanceScale(0.95f, -0.01f), Stamina: 3, StaminaPerRound: 1,
                        BattleFacts.Performance)],
                    Text: new ActionText(
                        BattleDone: Named(combat(PerformsLine), [ActionText.User]),
                        BattleFailed: Named(combat(FailsToPerformLine), [ActionText.User]),
                        TooWeak: Named(combat(TooWeakLine), [ActionText.User]),
                        AlreadyPerforming: Named(combat(PerformingLine), [ActionText.Performer]),
                        Continues: Named(combat(ContinuesLine), [ActionText.User]))),
            ], null),
            _ => null,
        };
    }

    // The battle row's words, where they differ from the Party tab's.
    private static string? Differing(string battle, string menu) => battle == menu ? null : battle;

    private static Dictionary<RecordId, int> Weights(params (RecordId Stat, int Weight)[] stats) => stats.ToDictionary(s => s.Stat, s => s.Weight);

    private static RecordId Stat(int n) => RecordId.Decimal(RecordTypes.Stat, n);
}
