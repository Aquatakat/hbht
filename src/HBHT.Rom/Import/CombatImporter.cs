using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Db;
using HBHT.Rom.Engine;
using HBHT.Rom.Quests;
using HBHT.Rom.Text;

namespace HBHT.Rom.Import;

/// <summary>Combat's record (<c>aidyn:combat/0</c>): who fights, who doesn't, and the flee rules.</summary>
/// <summary>What combat's tables in code say of each item: which weapons fly and which strike in melee, and how far each flask spreads the AI.</summary>
internal sealed record ItemFacts(
    IReadOnlyDictionary<RecordId, Missile> Missiles, IReadOnlySet<RecordId> StrikesInMelee, IReadOnlyDictionary<RecordId, int> AiSpread);

/// <summary>What combat's tables in code say of each entity: its combat traits, and how its body holds weapons.</summary>
internal sealed record EntityFacts(
    IReadOnlyDictionary<RecordId, EntityCombat> Combat, IReadOnlySet<RecordId> WeaponsInModel, IReadOnlySet<RecordId> OtherHand);

internal static class CombatImporter
{
    public static void Import(ImportContext ctx)
    {
        ctx.Report("Combat");
        ctx.WriteRecords("combat.json", new[] { BuildCombat(ctx.Engine, ReadText(ctx.Rom), BattleFacts.ReadTrim(ctx.Rom), ctx.ArenaChunks,
            WorldImporter.FirstScriptObject(ctx.Chunks, ctx.Archive, GameOverMap, ctx.Engine.GameOverScript), BattleFacts.ReadSpawns(ctx.Db),
            BattleFacts.ReadLocators(ctx.Rom)) });
        ctx.WriteRecords("ai.json", new[] { AiFacts.Read(ctx.Db) });
    }

    /// <summary>
    /// The battles with rules of their own, by their encounter flag, as 1.0 keys them: <c>Combat.ApplyFleeRuleByFlag</c>'s three
    /// (<c>0x800D26A0</c>: the Goblin Ambush's 978 forbids fleeing, Lugash's 5250 and the Marquis's 3749 allow it).
    /// The importer puts them on each source of the flag (docs/formats/maps.md#chunks-in-the-base-plugin): a script's battle flag, an npc's,
    /// an encounter's flag B. The Goblin Ambush's heal, hold on Alaron, quiet win and spared loss are the base plugin's triggers on its
    /// battle's events (<see cref="TriggerImporter.GoblinAmbush"/>).
    /// </summary>
    internal static IReadOnlyDictionary<int, BattleRules> BattleRules() => new Dictionary<int, BattleRules>
    {
        [GoblinAmbush] = new(Flee: FleeSay.Forbids),
        [5250] = new(Flee: FleeSay.Allows),
        [3749] = new(Flee: FleeSay.Allows),
    };

    /// <summary>The Goblin Ambush's encounter flag.</summary>
    internal const int GoblinAmbush = 978;

    /// <summary>
    /// The line Alaron says over the party's as the Goblin Ambush is lost, under his portrait (<c>TurnOrder.Defeat</c>, <c>0x8006A780</c>): the
    /// combat strings' <c>0x74</c>, line 29, which the base plugin's trigger on its <c>battle.lost</c> holds.
    /// </summary>
    internal static string SparedLine(GameDb db) => CombatLine(db, 0x74);

    /// <summary>
    /// Where the Goblin Ambush's end takes the party, however it ends (<c>Combat.Exit</c>'s branch, <c>0x80023060</c>), which a trigger on
    /// <c>battle.ended</c> carries (<see cref="TriggerImporter"/>): Oriana's hut, MiscInteriors E03, with flag 47 set.
    /// </summary>
    internal static readonly System.Numerics.Vector3 OrianasHut = new(5.9f, 0.5f, 3f);

    /// <summary>The flag the Goblin Ambush's end sets.</summary>
    internal const int GoblinAmbushEnded = 47;

    /// <summary>
    /// The way Alaron faces in Oriana's hut after the Goblin Ambush, toward her: <c>Combat.Exit</c> (<c>0x80023060</c>) writes (1, 0)
    /// into trek's kept facing (<c>Zones.SavedPosition</c>'s at <c>0x800D9078</c>), which <c>InitGameTrek</c> copies into the body's
    /// own field (<c>+0x20</c>, <c>0x80020f40</c>), the original's reversed facing, so he faces (−1, 0).
    /// </summary>
    internal static readonly System.Numerics.Vector2 OrianasHutHeading = new(-1, 0);

    /// <summary>
    /// The combat record: the Skeleton 0xBB (<c>BattleSetup.FillEnemies</c>), arena 0 as the arena a script's battle takes when it names
    /// none, the game over's script object, the first in its map (<see cref="GameOverMap"/>) that plays the script the ROM's list names
    /// (<see cref="EngineTables.GameOverScript"/>), 1.0's rounds, fields, enemy counts, rewards and weapon skills'
    /// improvement (<see cref="BattleFacts"/>, docs/systems/combat.md#a-turn), its hitting (<see cref="HitFacts"/>, docs/systems/combat-actions.md#an-attack), and its AI, written beside it
    /// (<see cref="AiFacts"/>, docs/systems/combat-ai.md#the-ai-record). What the code keeps about one entity or item goes on it
    /// (<see cref="Entities"/>, <see cref="Items"/>), and about one battle on what starts it (<see cref="BattleRules"/>).
    /// </summary>
    /// <param name="trim">The share of each kind a party below the enemies' level is spared (<see cref="BattleFacts.ReadTrim"/>).</param>
    /// <param name="arenas">The arenas' chunks by number (<see cref="Arenas.Chunks"/>); without them, the Battlefields' A01.</param>
    /// <param name="gameOver">The game over's script object, if it's known.</param>
    /// <param name="spawns">The arenas' convention (<see cref="BattleFacts.ReadSpawns"/>); without the ROM's strings, 1.0's words.</param>
    /// <param name="locators">Where a body holds what it holds (<see cref="BattleFacts.ReadLocators"/>); without the ROM, 1.0's.</param>
    internal static CombatRecord BuildCombat(EngineTables tables, CombatText text, IReadOnlyList<float> trim, IReadOnlyList<RecordId>? arenas = null,
        RecordId? gameOver = null, SpawnRules? spawns = null, HeldLocators? locators = null)
    {
        RecordId At(int place) => EntityAt(tables, place);
        return new CombatRecord(
            RecordId.Decimal(RecordTypes.Combat, 0),
            Fallback: At(0xBB),
            DefaultArena: arenas is { Count: > 0 } ? arenas[0] : ChunkRecord.IdOf((int)Maps.MapSet.Battlefields, 1, 1),
            LootGoldMultiplier: 2,
            GameOver: gameOver is { } from ? new GameOverScene(from) : null,
            Text: text,
            Round: BattleFacts.Round,
            Field: BattleFacts.Field,
            Enemies: BattleFacts.Enemies(trim),
            Rewards: BattleFacts.Rewards,
            Improvement: BattleFacts.Weapon,
            Hitting: HitFacts.Hitting,
            Ai: AiFacts.Id,
            Spawns: spawns ?? BattleFacts.Spawns("{side}{set}{letter}", "good", "bad"),
            Fleeing: BattleFacts.Fleeing,
            Loses: BattleLoss.Leader,
            Visuals: BattleFacts.Visuals(locators ?? new HeldLocators(Hand: 0, Arm: 2, Bow: 1, Head: 3)),
            FlaskSkill: BattleFacts.FlaskSkill);
    }

    internal static RecordId EntityAt(EngineTables tables, int place) => DbRecordIds.Required(tables.EntityList[place], $"entity list place {place}");

    /// <summary>
    /// What the code keeps of each entity by its place in the entity list (<see cref="EngineTables.EntityList"/>), read from the ROM;
    /// the places are carried as facts, checked in 1.0's code: Sholeh is 0xA4 (<c>Combat.FindSholeh</c>); the Shadow 0xAC, with whom
    /// the party can flee (<c>Combat.ForbidFleeForBosses</c>) and whom no one can attack or cast at (<c>Combatant.CanAttack</c>,
    /// <c>Combatant.CanCast</c> through <c>Combat.ShadowSlot</c>), who bars healing (<c>Entity.HealPercent</c>, <c>0x800715DC</c>)
    /// and Teleportation (<c>Combatant.ResistRoll</c>, <c>0x80064298</c>), and whose aura, touch on Alaron and merge are <see cref="ShadowAura"/>,
    /// <see cref="ShadowReach"/> and <see cref="ShadowMerge"/>; Pochanargat 0xAB, who never moves in battle
    /// (<c>Combatant.UpdateRadius</c>); the bystanders 0–0x56, 0x82–0x90 and 0x92–0x96 (<c>Combat.IsExcludedEnemy</c>); the bosses who
    /// forbid fleeing the twelve of <c>Combat.NoFleeEntities</c> (<c>0x800D2688</c>); the thirteen the AI gives the bosses' styles
    /// (<c>EnemyAI.HasBossStyle</c>, <c>0x8005BA40</c>, by its jump table at <c>0x800D24B0</c>), as their AI's restyling
    /// (<see cref="AiFacts.BossRestyle"/>); the boss flags (<see cref="BossFlags"/>);
    /// and the bodies that hold their weapons in their models and their bows the other way round.
    /// </summary>
    /// <param name="healingBarred">The Common strings' <see cref="HealingBarredLine"/>.</param>
    /// <param name="vortex">The combat strings' <see cref="VortexLine"/>, the Shadow's aura's line.</param>
    internal static EntityFacts Entities(EngineTables tables, string healingBarred, string vortex = "")
    {
        RecordId At(int place) => EntityAt(tables, place);
        static bool Bystander(int place) => place <= 0x56 || place is >= 0x82 and <= 0x90 or >= 0x92 and <= 0x96;
        var combat = new Dictionary<RecordId, EntityCombat>();
        void Set(int place, Func<EntityCombat, EntityCombat> change) =>
            combat[At(place)] = change(combat.GetValueOrDefault(At(place)) ?? new EntityCombat());

        // Combat.CreateSholeh: she starts at the spawns' d whatever the party's size.
        Set(0xA4, c => c with { FightsForParty = true, SpawnLetter = "d" });
        foreach (var place in Enumerable.Range(0, tables.EntityList.Count).Where(Bystander))
            Set(place, c => c with { Bystander = true });
        foreach (var place in NoFleePlaces)
            Set(place, c => c with { Flee = FleeSay.Forbids });
        Set(ShadowPlace, c => c with
        {
            Flee = FleeSay.Allows, Untargetable = true, Bars = new EffectBar(["heal", "teleport"], healingBarred),
            Aura = ShadowAura(vortex), Touches = new Touch(At(AlaronPlace), ShadowReach), Merge = ShadowMerge,
        });
        Set(0xAB, c => c with { Rooted = true });
        foreach (var (place, flag) in BossFlags)
            Set(place, c => c with { Defeated = DbRecordIds.Flag(flag) });
        foreach (var place in BossStylePlaces)
            Set(place, c => c with { Restyle = AiFacts.BossRestyle });
        return new EntityFacts(combat, UndrawnWeaponPlaces.Select(At).ToHashSet(), OtherHandPlaces.Select(At).ToHashSet());
    }

    /// <summary>The Common strings' "The Shadow's presence prevents all healing." (<c>DAT_800DA0D8</c> + 0x6D4).</summary>
    internal const int HealingBarredLine = 437;

    /// <summary><c>Combat.NoFleeEntities</c> (<c>0x800D2688</c>), in its order.</summary>
    internal static readonly IReadOnlyList<int> NoFleePlaces = [0xA8, 0xAA, 0xAB, 0xAD, 0xAE, 0xB4, 0xB3, 0xB2, 0xB1, 0xB0, 0xAF, 0xB5];

    /// <summary>The places <c>EnemyAI.HasBossStyle</c> (<c>0x8005BA40</c>) gives the bosses' styles.</summary>
    internal static readonly IReadOnlyList<int> BossStylePlaces = [0x57, 0x58, 0x59, 0x5E, 0x5F, 0x7A, 0xA7, 0xA8, 0xA9, 0xAB, 0xAD, 0xBA, 0xBC];

    /// <summary>The weapon classes whose weapons can drop as loot (<c>Combat.DropWeaponClasses</c>, <c>0x800D26C8</c>).</summary>
    internal static readonly IReadOnlyList<WeaponClass> DroppedClasses =
        [WeaponClass.Hafted, WeaponClass.Missile, WeaponClass.Pole, WeaponClass.Sword, WeaponClass.Thrown];

    internal static ItemFacts ItemFacts(ImportContext ctx) =>
        Items(ctx.Db, ctx.Items, ctx.Rom.Table(CodeTable.BowKindWeapons), ctx.Rom.Table(CodeTable.ThrownKindWeapons), edited: ctx.Rom.Edits is not null);

    /// <summary>
    /// What the code keeps of each item: the weapons that fly are the ROM's two lists of weapon DB positions
    /// (<c>Combat.BowKindWeapons</c> <c>0x800E0C08</c> and <c>Combat.ThrownKindWeapons</c> <c>0x800E0C14</c>, read per version), each with
    /// the numbers <see cref="Muzzles"/> carries; a listed weapon with no fact, a fact for none listed, or a name that differs is an
    /// error. Spikes, position 100, is the one ranged weapon allowed in melee. The flasks' radii are <see cref="FlaskDangers"/>.
    /// An <paramref name="edited"/> ROM's weapon at a position may have another name: the code goes by the position, so the facts are its.
    /// </summary>
    internal static ItemFacts Items(GameDb db, ItemTables items, ReadOnlySpan<byte> bowList, ReadOnlySpan<byte> thrownList, bool edited = false) => new(
        Missiles(db, items, Positions(bowList), Positions(thrownList), edited).ToDictionary(m => m.Weapon, m => m.Missile),
        new HashSet<RecordId> { Weapon(db, SpikesPosition, "Spikes", edited) },
        FlaskDangers.ToDictionary(f => RecordId.Hex(RecordTypes.Item, f.Item), f => f.Radius));

    /// <summary>
    /// The entities whose weapon isn't drawn in the hand, by their places in the entity list (<c>Combatant.HasNoWeaponAttachment</c>,
    /// <c>0x80066C5C</c>, the bytes at <c>0x800D2A0C</c> up to <c>0xFF</c>), carried as a fact: Shamsuk, the Gorgon, the Chaos Lieutenant,
    /// the Harpy, the Marquis, the Minotaur, the Minotaur Lord and Niesen.
    /// </summary>
    internal static readonly IReadOnlyList<int> UndrawnWeaponPlaces = [0xAD, 0x75, 0xA6, 0x76, 0xAA, 0x80, 0xA5, 0xA2];

    /// <summary>
    /// The entities who hold a bow at locator 0 and its arrow at 1 (<c>EntityBody.Hand</c>, <c>0x8006C8BC</c>, whose switch gives these
    /// places 0 and every other 1), carried as a fact: the bandit bosses and woodsmen, Becan and Keelin.
    /// </summary>
    internal static readonly IReadOnlyList<int> OtherHandPlaces = [0x57, 0x58, 0x59, 0x5C, 0x5D, 0x5E, 0x5F, 0x6C, 0x7A, 0x9C, 0xA1];

    /// <summary>
    /// The Shadow's aura (carried as facts read in 1.0's code; docs/systems/combat.md#the-special-battles): the radius, the float at
    /// <c>0x800CE3CC</c>, within which a field is 1 (<c>Combat.NearShadow</c>, <c>0x80023F34</c>) and paths are cut
    /// (<c>EnemyAI.ShadowSmoothPath</c>, <c>0x8005A734</c>), and which <c>Combat.ShadowAura</c> (<c>0x80023AD0</c>) hurts by, passing over
    /// those of chaos; its line, the combat strings' <c>0x80</c>.
    /// </summary>
    internal static Aura ShadowAura(string vortex) => new(Radius: 10, Says: vortex, Harms: new TargetFilter(NotCategories: [EntityCategory.Chaos]));

    /// <summary>What the Shadow's body and Alaron's radii are lengthened by for them to touch (<c>Combat.CheckShadowMerge</c>, <c>0x80023884</c>, the float at <c>0x800CE3C8</c>).</summary>
    internal const float ShadowReach = 0.5f;

    /// <summary>
    /// What merging with the Shadow gives (<c>Combat.MergeShadow</c>, <c>0x800675C0</c>): Strength +6, Intelligence, Willpower and Endurance
    /// +3, Stamina +10, protection +5, skills and spells raised by the difference or 2, spells to at most 10, then flag 566.
    /// </summary>
    internal static readonly MergeBoost ShadowMerge = new(
        [Gain(4, 6), Gain(0, 3), Gain(1, 3), Gain(3, 3), Gain(5, 10)],
        Protection: 5, Least: 2, SpellCap: 10, Merged: DbRecordIds.Flag(566));

    /// <summary>The combat strings' "%s caught in the vortex of the Shadow" (offset <c>0x80</c>), the Shadow's aura's line.</summary>
    internal const int VortexLine = 0x80;

    /// <summary>The combat strings' "The Shadow dissipates" (offset <c>0xF0</c>), which <c>Combat.ShadowDissipates</c> (<c>0x800239B4</c>) shows as it vanishes.</summary>
    internal const int DissipatesLine = 0xF0;

    /// <summary>A line of the combat strings, by its byte offset, as the battle takes them.</summary>
    internal static string CombatLine(GameDb db, int offset) => DialogueText.Unescape(db.Strings[RomStringTable.Combat][offset / 4]);

    /// <summary>
    /// The Shadow's base Dexterity as it's made while the party carries the Horn of Kynon (<c>Combatant.Init</c>, <c>0x8005EAE0</c>,
    /// <c>Stats.AddTrained</c>), which gives it the turns to reach Alaron.
    /// </summary>
    internal const int ShadowDexterity = 30;

    /// <summary>The round ends the Shadow's aura works without the Horn; it vanishes at the next (<c>Combat.ShadowAura</c>'s <c>sltiu v1, 4</c>).</summary>
    internal const int ShadowVanishRounds = 4;

    /// <summary>The frames state 29 counts to, from where the rounds left the count (<c>Combat.StateShadowDissipates</c>, <c>0x800229D8</c>).</summary>
    internal const int ShadowVanishFrames = 60;

    private static StatGain Gain(int stat, int amount) => new(RecordId.Decimal(RecordTypes.Stat, stat), amount);

    /// <summary>The Shadow's place in the entity list (its ID's low byte at <c>0x800E28EC</c>).</summary>
    internal const int ShadowPlace = 0xAC;

    /// <summary>The Horn of Kynon, whose carrying makes the Shadow merge rather than vanish (<c>Combat.PartyHasHorn</c>, <c>0x80023AA4</c>).</summary>
    internal const int HornOfKynon = 0x0D03;

    /// <summary>
    /// <c>Combat.PartyPotionTier</c>'s tests (<c>0x8005C750</c>), in its order: the first flask the party holds gives the radius. The
    /// radii fall in that order, so the first held is the one with the greatest, which is how the port reads <see cref="ItemRecord.AiSpread"/>.
    /// </summary>
    internal static readonly IReadOnlyList<(int Item, int Radius)> FlaskDangers = [(0x1001, 7), (0x1000, 5), (0x1002, 4), (0x1003, 4)];

    /// <summary>
    /// The combat menus' and Sense Aura's words, C strings in the code segment (<see cref="CodeTable.CombatNoSpells"/> on; the skills'
    /// rows' are their actions', <see cref="SkillActionFacts"/>); the element
    /// names are the elements' own (<see cref="KindImporter"/>). Sense Aura's <c>Entity.AppendResistanceLine</c> picks the resistance
    /// line by the multiplier <c>m</c> (<c>0x8006FFB0</c>): "Immune" for <c>m &lt;= 0</c>, "Resistant" for <c>0 &lt; m &lt; 2.0</c>
    /// (the float at <c>0x800D3248</c>), "Vulnerable" for <c>m &gt;= 2.0</c>. Their printf forms become <c>{name}</c> placeholders: the
    /// hit points' <c>%d</c> <c>{hitPoints}</c>, the level's <c>%lu</c> <c>{level}</c>, the protection's <c>%d</c> <c>{protection}</c> and a
    /// resistance's <c>%s</c> <c>{element}</c>.
    /// </summary>
    internal static CombatText ReadText(RomImage rom)
    {
        string Line(CodeTable table) => MenuTables.Text(rom, table);
        string Filled(CodeTable table, string printf, string name) => Line(table).Replace(printf, name, StringComparison.Ordinal);
        var below = rom.Table(CodeTable.AuraResistantBelow);
        return new CombatText(Line(CodeTable.CombatNoSpells), Line(CodeTable.CombatNoItems),
            new SenseAuraText(Line(CodeTable.AuraFollower), Line(CodeTable.AuraLeader), Filled(CodeTable.AuraHitpoints, "%d", SenseAuraText.HitPointsName),
                Filled(CodeTable.AuraLevel, "%lu", SenseAuraText.LevelName), Filled(CodeTable.AuraProtection, "%d", SenseAuraText.ProtectionName),
                Filled(CodeTable.AuraImmune, "%s", SenseAuraText.ElementName), Filled(CodeTable.AuraResistant, "%s", SenseAuraText.ElementName),
                Filled(CodeTable.AuraVulnerable, "%s", SenseAuraText.ElementName), Be.F32(below, 0)));
    }

    /// <summary>Alaron's place in the entity list (<c>0x99</c>), whom the Goblin Ambush's end heals and whose line its loss shows.</summary>
    internal const int AlaronPlace = 153;

    /// <summary>
    /// The Dreamscape's map (Borg9 <c>0xD5F</c>), in which <c>Combat.StartGameOverScript</c> (<c>0x8001F860</c>) looks for the
    /// script object that starts the game over script (<c>CodeTable.GameOverScenes</c>' first; its other two are never read).
    /// </summary>
    internal const int GameOverMap = 0x0D5F;

    /// <summary>
    /// <c>Combat.SetKillFlags</c>' jump table (<c>0x800D2B60</c>, 19 cases from entity list place <c>0xA8</c>), read case by case in
    /// 1.0's code: the places that set a flag, and the flag. The rest (the Lizard Man Boss, the Marquis, the Shadow, Sheridan and
    /// four more) set none.
    /// </summary>
    internal static readonly IReadOnlyList<(int Place, int Flag)> BossFlags =
    [
        (0xA8, 154),  // Kitarak
        (0xAB, 3204), // Pochanargat
        (0xAD, 458),  // Shamsuk
        (0xAF, 3738), // Ksathra
        (0xB0, 3737), // Shatrevar
        (0xB1, 3736), // Mehrdad
        (0xB2, 3735), // Golnar
        (0xB3, 3734), // Nasim
        (0xB4, 3733), // Behrooz
        (0xB5, 3739), // Assim
        (0xBA, 533),  // Lugash
    ];

    /// <summary>The weapon DB position of Spikes, the one ranged weapon that may strike in melee too (<c>Weapon.AllowsMelee</c>, <c>0x8007B730</c>).</summary>
    private const int SpikesPosition = 100;

    /// <summary>What a bow flies as: Borg5 <c>0x348F</c>, the arrow (<c>Combatant.LoadWeaponScene</c>, <c>0x80066CF8</c>).</summary>
    private const int ArrowScene = 0x348F;

    /// <summary>The positions in a list that ends with <c>0xFF</c>.</summary>
    private static List<int> Positions(ReadOnlySpan<byte> list)
    {
        var positions = new List<int>();
        foreach (var position in list)
        {
            if (position == 0xFF)
                return positions;
            positions.Add(position);
        }
        throw new InvalidDataException("A weapon list doesn't end.");
    }

    private static RecordId Weapon(GameDb db, int position, string name, bool edited) =>
        edited || db.Weapons[position].Name == name
            ? DbRecordIds.Required(db.Weapons[position].Id)
            : throw new InvalidDataException($"Weapon position {position} is {db.Weapons[position].Name}, not {name}.");

    /// <summary>
    /// <c>Combatant.WeaponMuzzle</c> (<c>0x80066DD0</c>) is a switch on the weapon's position in the DB (jump table <c>0x800D2A18</c>,
    /// positions 53 to 102), which sets three numbers: the first (<see cref="Missile.Speed"/>) from the floats at <c>0x800D2AE0</c> to
    /// <c>0x800D2B44</c>, a second that the port doesn't use (20, 6, 12 or 8 for some, else 0), and the third (<see cref="Missile.Turn"/>),
    /// 90 for position 102 alone. A position it doesn't list gets 4.0 and 8. Read case by case from the disassembly.
    /// </summary>
    private static readonly IReadOnlyDictionary<int, (string Name, float Speed, float Turn)> Muzzles = new Dictionary<int, (string, float, float)>
    {
        [53] = ("Bow of Accuracy", 9.9f, 0),
        [54] = ("Bow of Shielding", 8, 0),
        [55] = ("Bow of Thunder", 9, 0),
        [56] = ("Heartseeker Bow", 9, 0),
        [57] = ("Great Bow", 9, 0),
        [58] = ("Hunter's Bow", 8, 0),
        [59] = ("Long Bow", 8, 0),
        [60] = ("Short Bow", 5, 0),
        [94] = ("Dragon Fang", 8, 0),
        [95] = ("Throwing Iron", 8, 0),
        [96] = ("Throwing Knife", 5, 0),
        [97] = ("Cyclops Hurlstar", 5, 0),
        [98] = ("Dart of Distance", 8, 0),
        [99] = ("Poison Dart", 5, 0),
        [101] = ("Hatchet", 5, 0),
        [102] = ("Javelin", 5, 90),
    };

    /// <summary>The weapons that fly: the bow list's with the arrow, then the thrown list's with their own models (<c>LoadWeaponScene</c>).</summary>
    private static List<(RecordId Weapon, Missile Missile)> Missiles(GameDb db, ItemTables items, List<int> bows, List<int> thrown, bool edited)
    {
        var listed = bows.Concat(thrown).ToList();
        if (listed.Count != Muzzles.Count || listed.Except(Muzzles.Keys).Any())
            throw new InvalidDataException($"The weapons that fly are {string.Join(", ", listed)}, but the facts are for {string.Join(", ", Muzzles.Keys)}.");
        return [.. bows.Select(p => Flying(p, true)).Concat(thrown.Select(p => Flying(p, false)))];

        (RecordId, Missile) Flying(int position, bool bow)
        {
            var (name, speed, turn) = Muzzles[position];
            // A weapon with no model loads no scene at all, so it couldn't fly.
            if (!items.WeaponModels.ContainsKey(position))
                throw new InvalidDataException($"{name} (position {position}) flies but has no model.");
            return (Weapon(db, position, name, edited), new Missile(bow ? RecordId.Hex(RecordTypes.Scene, ArrowScene) : null, speed, turn));
        }
    }
}
