using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Engine;

namespace HBHT.Rom.Import;

/// <summary>
/// 1.0's numbers for a battle's rounds, fields, enemies and rewards, and for learning by use (docs/systems/combat.md#a-turn). Facts from its code, whose
/// immediates they are, but for what the ROM keeps as tables: the field by Dexterity (<see cref="CharacterTables.DexterityFields"/>), on
/// Dexterity's record, the enemies' trim (<see cref="ReadTrim"/>) and a spell's share (<see cref="CastingFactors.Improvement"/>).
/// docs/systems/combat.md and combat-actions.md have how each plays.
/// </summary>
public static class BattleFacts
{
    private static readonly RecordId Dexterity = Stat(2);

    /// <summary>Who has turns (<c>Combatant.TurnsPerRound</c>, <c>0x8005F4D0</c>; <c>Combatant.UpdateActive</c>, <c>0x8006615C</c>), and the time one takes (<c>World.AdvanceTurn</c>, <c>0x8007C01C</c>).</summary>
    public static RoundRules Round { get; } = new(Dexterity, [Stat(0), Stat(1), Dexterity, Stat(4)], ClockTicks: 600);

    /// <summary>Dexterity's turns a round, the comparisons of <c>Combatant.TurnsPerRound</c> (<c>0x8005F4D0</c>).</summary>
    public static IReadOnlyList<TurnBand> DexterityTurns { get; } = [new(1, 1), new(18, 1, 2), new(25, 2), new(30, 2, 3), new(35, 3)];

    /// <summary>
    /// The field (<c>Combatant.UpdateRadius</c>, <c>0x8005F29C</c>), the reach (<c>Combatant.IsWithinReach</c>, <c>0x8006011C</c>, the float at
    /// <c>0x800D2810</c>) and the nearest a bow shoots (<c>Combatant.CanReachWithWeapon</c>).
    /// </summary>
    public static FieldRules Field { get; } = new(Dexterity, Most: 13, Held: 1, Reach: 0.75f, ShootBeyond: 2);

    /// <summary>The list's 12 and the field's 4 (<c>BattleSetup.FillEnemies</c>, <c>0x80009374</c>; <c>Combat.Setup</c>), with the ROM's trim.</summary>
    public static EnemyCounts Enemies(IReadOnlyList<float> trim) => new(Most: 12, OnField: 4, trim);

    /// <summary>Every living member gains the whole pool, the fled paying as the killed (<c>Combat.TallyRewards</c>, <c>0x8005E2AC</c>).</summary>
    public static BattleRewards Rewards { get; } = new(Shared: false, FledPay: true);

    /// <summary>A weapon skill's chance to rise (<c>Combatant.GainSkillExperience</c>, <c>0x80062650</c>).</summary>
    public static UseImprovement Weapon { get; } = new(From: 8, Below: 6, Above: 5, Failed: 0.5f, Share: 0.1f);

    /// <summary>The Troubadour's as it performs (<c>Combatant.GainSmallExperience</c>, <c>0x8006620C</c>, whose division by 10 the share gives).</summary>
    public static UseImprovement Performance { get; } = new(From: 8, Below: 6, Above: 8, Failed: 0.5f, Share: 0.1f);

    /// <summary>A spell's as it's cast (<c>Combatant.ResolveCastRoll</c>, <c>0x80063DF4</c>), with the ROM's share.</summary>
    public static UseImprovement Spell(float share) => new(From: 5, Below: 4, Above: 3, Failed: 0.5f, share);

    /// <summary>
    /// The enemies' trim by thirds of their level (<see cref="CodeTable.LevelTrim"/>): the table's first three. Its fourth, for a party at
    /// or over their level, is 0 and never read (<c>BattleSetup.TrimByLevel</c> returns first).
    /// </summary>
    public static IReadOnlyList<float> ReadTrim(RomImage rom) =>
        Be.F32s(rom.Table(CodeTable.LevelTrim)) is [.. var shares, 0f] && shares.Length == 3 && shares.All(s => s is > 0 and < 1)
            ? shares
            : throw new InvalidDataException("The enemies' level trim isn't three shares and a 0.");

    private static RecordId Stat(int n) => RecordId.Decimal(RecordTypes.Stat, n);
}
