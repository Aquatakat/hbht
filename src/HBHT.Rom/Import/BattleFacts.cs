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
    public static BattleRewards Rewards { get; } = new(Shared: false, PaysWhenFled: true);

    /// <summary>A weapon skill's chance to rise (<c>Combatant.GainSkillExperience</c>, <c>0x80062650</c>).</summary>
    public static UseImprovement Weapon { get; } = new(Pivot: 8, Below: 6, Above: 5, Failed: 0.5f, Share: 0.1f);

    /// <summary>The Troubadour's as it performs (<c>Combatant.GainSmallExperience</c>, <c>0x8006620C</c>, whose division by 10 the share gives).</summary>
    public static UseImprovement Performance { get; } = new(Pivot: 8, Below: 6, Above: 8, Failed: 0.5f, Share: 0.1f);

    /// <summary>A spell's as it's cast (<c>Combatant.ResolveCastRoll</c>, <c>0x80063DF4</c>), with the ROM's share.</summary>
    public static UseImprovement Spell(float share) => new(Pivot: 5, Below: 4, Above: 3, Failed: 0.5f, share);

    /// <summary>
    /// The enemies' trim by thirds of their level (<see cref="CodeTable.LevelTrim"/>): the table's first three. Its fourth, for a party at
    /// or over their level, is 0 and never read (<c>BattleSetup.TrimByLevel</c> returns first).
    /// </summary>
    public static IReadOnlyList<float> ReadTrim(RomImage rom) =>
        Be.F32s(rom.Table(CodeTable.LevelTrim)) is [.. var shares, 0f] && shares.Length == 3 && shares.All(s => s is > 0 and < 1)
            ? shares
            : throw new InvalidDataException("The enemies' level trim isn't three shares and a 0.");

    /// <summary>
    /// The arenas' convention (docs/systems/combat.md#the-arenas) with the ROM's words: the combat strings' <c>%s%u%c</c> (<c>0xDC</c>), as
    /// <c>{side}{set}{letter}</c>, and <c>good</c> and <c>bad</c> (<c>0xF4</c>, <c>0xF8</c>), which <c>Combat.SpawnPosition</c>
    /// (<c>0x8005C294</c>) formats.
    /// </summary>
    public static SpawnRules ReadSpawns(Db.GameDb db)
    {
        var lines = db.Strings[RomStringTable.Combat];
        var format = lines[SpawnFormatLine];
        if (format != "%s%u%c")
            throw new InvalidDataException($"The spawns' name is {format}, not %s%u%c.");
        return Spawns("{side}{set}{letter}", lines[PartySideLine], lines[EnemySideLine]);
    }

    /// <summary>The combat strings' lines the spawns' names are made of: <c>0xDC</c>, <c>0xF4</c> and <c>0xF8</c>.</summary>
    private const int SpawnFormatLine = 0xDC / 4, PartySideLine = 0xF4 / 4, EnemySideLine = 0xF8 / 4;

    /// <summary>
    /// 1.0's spawns, facts from its code but for the words. <c>Combat.SpawnPosition</c> (<c>0x8005C294</c>) takes the set as 4 − the animation
    /// byte, the reserves' 0, and the direction as <c>Range(5, 7)</c> for the enemies with collision byte 0, else <c>Range(1, 3)</c>; with
    /// collision byte 2 the sides swap and the party's set moves by the Ranger's roll: to 4 (3 when running) on 0, one on with 1 (not at
    /// pace 0), one back with 4 or more (not running), which is a shift of 2, 1, 0, 0 or −1 held within sets 1–4. <c>Combat.FindFreeSpawn</c>
    /// (<c>0x8005D5B0</c>) looks through sets 0–4. <c>Wanderer.Tick</c> (<c>0x8000FAD4</c>–<c>0x8000FB78</c>) notes 3 running, 2 walking and
    /// 1 sneaking; <c>IMapObjectHost.Talk</c> (<c>0x80010AA8</c>–<c>0x80010B74</c>) writes collision 0 facing the party, else 1, and
    /// <c>Wanderer.Tick</c> and <c>CampEncounters.Load</c> (<c>0x800096DC</c>) 2.
    /// </summary>
    public static SpawnRules Spawns(string name, string party, string enemies) => new(
        name, party, enemies,
        Sets: [4, 3, 2, 1],
        Paces: new Dictionary<RecordId, int> { [Request(3)] = 3, [Request(2)] = 2, [Request(25)] = 1 },
        Reserves: [0, 1, 2, 3, 4],
        Approaches:
        [
            new(new DirectionRange(1, 3), new DirectionRange(5, 7)),
            new(new DirectionRange(1, 3), new DirectionRange(1, 3)),
            new(new DirectionRange(1, 3), new DirectionRange(1, 3), Ambush: true),
        ],
        Facing: 0, Behind: 1, Ambush: 2,
        RangerShifts: [2, 1, 0, 0, -1]);

    /// <summary>
    /// Whether the party may flee by where the battle comes from: <c>BattleSetup.FromMonsterParty</c> (<c>0x800094B4</c>) allows it,
    /// <c>CampEncounters.Load</c> (<c>0x800096DC</c>) forbids it, and <c>encounterDat_func</c> (<c>0x80050804</c>) allows it unless the script
    /// is a cut-scene.
    /// </summary>
    public static BattleFleeing Fleeing { get; } = new(Caught: true, Used: true, Camp: false, Conversation: true, CutScene: false);

    /// <summary>
    /// The locators a body's three attachment slots start on (<see cref="CodeTable.AttachmentLocators"/>, <c>0x800CDC0C</c>): the hand's, the
    /// shield arm's and the head's, with a bow's at 1 (<c>Combatant.EquipVisuals</c>, <c>0x80066AEC</c>, through <c>ChangeAttachmentNode</c>,
    /// an immediate).
    /// </summary>
    public static HeldLocators ReadLocators(RomImage rom) =>
        Be.U16s(rom.Table(CodeTable.AttachmentLocators)) is [var hand, var arm, var head]
            ? new HeldLocators(hand, arm, Bow: 1, head)
            : throw new InvalidDataException("The attachment slots' locators aren't three.");

    /// <summary>
    /// What a battle draws that's no one record's, 1.0's: the flask <c>0x34C5</c> (<c>Combatant.EquipVisuals</c>, <c>0x80066AEC</c>, and
    /// <c>LoadWeaponScene</c>, <c>0x80066CF8</c>), the notes <c>0x1ABB</c> raised 1.0 (<c>Combatant.StartTroubadour</c>, <c>0x800662F4</c>;
    /// <c>RenderPlayers</c>, <c>0x80013DCC</c>), the ring's teardrop <c>0x0794</c> (<c>CombatMarkers.Init</c>, <c>0x800854A8</c>), the aim's
    /// cylinder <c>0x0797</c> (<c>CombatSpellFx.DrawNumber</c>, <c>0x8008ABD8</c>), the digits' textures, which <c>CombatStatIndicator</c>'s
    /// code writes into its table at <c>0x800E31C0</c>, and the bat for a body with none (<c>EntityDB::GetBorg7</c>), all immediates in the
    /// code; the locators the ROM's (<see cref="ReadLocators"/>).
    /// </summary>
    public static CombatVisuals Visuals(HeldLocators locators) => new(
        Flask: RecordId.Hex(RecordTypes.Scene, 0x34C5),
        Notes: RecordId.Hex(RecordTypes.Scene, 0x1ABB),
        NotesRaise: 1,
        Ring: RecordId.Hex(RecordTypes.Scene, 0x0794),
        Aim: RecordId.Hex(RecordTypes.Scene, 0x0797),
        Digits: [.. new[] { 22, 17, 21, 20, 15, 14, 19, 18, 13, 16 }.Select(n => RecordId.Hex(RecordTypes.Texture, n))],
        locators,
        NoBody: new EntityBody(RecordId.Hex(RecordTypes.Actor, 0x2D4A), 0.55f, 1, 1));

    /// <summary>The weapon skill a flask's throw trains (<c>Combatant.ThrowFlask</c>, <c>0x80065600</c>): Thrown, weapon class 9.</summary>
    public static RecordId FlaskSkill { get; } = RecordId.Decimal(RecordTypes.WeaponSkill, 9);

    private static RecordId Request(int n) => RecordId.Decimal(RecordTypes.Request, n);

    private static RecordId Stat(int n) => RecordId.Decimal(RecordTypes.Stat, n);
}
