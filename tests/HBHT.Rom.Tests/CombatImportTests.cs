using HBHT.Core.Characters;
using System.Text.Json;
using System.Numerics;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Db;
using HBHT.Rom.Engine;
using HBHT.Rom.Import;

namespace HBHT.Rom.Tests;

/// <summary>
/// The combat record's weapons that fly (importer 42), and its boss flags, the Goblin Ambush's rules and the game over, the scripts'
/// endings and the camp ambushes (importer 43), checked against the ROM and 1.0's machine code.
/// </summary>
public sealed class CombatImportTests(Na10Import fixture)
{
    private CombatRecord Combat => fixture.Data.Set.Get<CombatRecord>(RecordId.Decimal(RecordTypes.Combat, 0));

    private static readonly RecordId Arrow = RecordId.Hex(RecordTypes.Scene, 0x348F);

    /// <summary>Each weapon that flies by its record, the weapon DB's name, the arrow or null, <c>WeaponMuzzle</c>'s speed and turn.</summary>
    public static TheoryData<int, string, bool, float, float> Flying => new()
    {
        { 0x0760, "Bow of Accuracy", true, 9.9f, 0 },
        { 0x075F, "Bow of Shielding", true, 8, 0 },
        { 0x075E, "Bow of Thunder", true, 9, 0 },
        { 0x0755, "Heartseeker Bow", true, 9, 0 },
        { 0x0718, "Great Bow", true, 9, 0 },
        { 0x0719, "Hunter's Bow", true, 8, 0 },
        { 0x071A, "Long Bow", true, 8, 0 },
        { 0x071C, "Short Bow", true, 5, 0 },
        { 0x075A, "Dragon Fang", false, 8, 0 },
        { 0x071D, "Throwing Iron", false, 8, 0 },
        { 0x0765, "Throwing Knife", false, 5, 0 },
        { 0x074D, "Cyclops Hurlstar", false, 5, 0 },
        { 0x0763, "Dart of Distance", false, 8, 0 },
        { 0x075D, "Poison Dart", false, 5, 0 },
        { 0x072F, "Hatchet", false, 5, 0 },
        { 0x0730, "Javelin", false, 5, 90 },
    };

    private IReadOnlyList<ItemRecord> Flyers => [.. fixture.Data.Set.All<ItemRecord>(RecordTypes.Item).Where(i => i.Weapon?.Missile is not null)];

    private IReadOnlyList<EntityRecord> Entities => [.. fixture.Data.Set.All<EntityRecord>(RecordTypes.Entity)];

    [Fact]
    public void SixteenWeaponsFly()
    {
        Assert.Equal(16, Flyers.Count);
        Assert.Equal(16, Flyers.Select(m => m.Id).Distinct().Count());
    }

    [Theory]
    [MemberData(nameof(Flying))]
    public void AWeaponThatFliesIsAnArrowOrItsOwnModel(int id, string name, bool bow, float speed, float turn)
    {
        var item = Assert.Single(Flyers, m => m.Id == RecordIds.Item(id));
        var missile = item.Weapon!.Missile!;
        Assert.Equal(name, item.Name);
        Assert.Equal(bow ? Arrow : (RecordId?)null, missile.Scene);
        Assert.Equal(speed, missile.Speed);
        Assert.Equal(turn, missile.Turn);
        // What a thrown one flies as, its own model, is on its record.
        if (!bow)
            Assert.NotNull(item.Model);
    }

    [Fact]
    public void BowsAreTheBowsOfTheMissileClassAndThrownWeaponsTheThrownOnes()
    {
        Assert.All(Flyers.Where(m => m.Weapon!.Missile!.Scene is not null), m => Assert.Equal(RomIds.WeaponSkill(WeaponClass.Missile), m.Weapon!.WeaponSkill));
        Assert.All(Flyers.Where(m => m.Weapon!.Missile!.Scene is null), m => Assert.Equal(RomIds.WeaponSkill(WeaponClass.Thrown), m.Weapon!.WeaponSkill));
        Assert.Equal(8, Flyers.Count(m => m.Weapon!.Missile!.Scene is not null));
    }

    [Fact]
    public void OnlySpikesMayStrikeInMelee()
    {
        var spikes = Assert.Single(fixture.Data.Set.All<ItemRecord>(RecordTypes.Item), i => i.Weapon?.StrikesInMelee == true);
        Assert.Equal(RecordIds.Item(0x071B), spikes.Id);
        Assert.Equal("Spikes", spikes.Name);
        // It is a thrown weapon that does not fly: it is in neither list.
        Assert.Null(spikes.Weapon!.Missile);
    }

    /// <summary>The lists are the same set in every version, which <c>CodeTable.BowKindWeapons</c> and <c>ThrownKindWeapons</c> find.</summary>
    [Theory]
    [MemberData(nameof(TestRoms.Versions), MemberType = typeof(TestRoms))]
    public void TheListsOfWeaponsThatFlyAreTheSameInEveryVersion(RomVersionId id)
    {
        var rom = TestRoms.Get(id);
        Assert.Equal([53, 55, 59, 54, 58, 56, 57, 60, 0xFF], rom.Table(CodeTable.BowKindWeapons).ToArray());
        Assert.Equal([99, 98, 97, 101, 102, 96, 94, 95, 0xFF], rom.Table(CodeTable.ThrownKindWeapons).ToArray());
    }
    /// <summary>The combat menus' and Sense Aura's strings with their 1.0 addresses (<c>0x800D…</c>), as the ROM has them.</summary>
    public static TheoryData<int, string> TextAt => new()
    {
        { 0x4880, "Lay On Hands" },
        { 0x4890, "Heal With Herbs" },
        { 0x48A0, "Perform" },
        { 0x4858, "No spells or skills available" },
        { 0x4834, "No potions or item spells available" },
        { 0x3250, "Follower" },
        { 0x325C, "Leader" },
        { 0x3264, "%d Total Hitpoints" },
        { 0x3278, "Level %lu" },
        { 0x3284, "Total Armor Protection %d" },
        { 0x3214, "Immune to %s" },
        { 0x3224, "Resistant to %s" },
        { 0x3234, "Vulnerable to %s" },
    };

    /// <summary>1.0 loads the code segment at <c>0x80000400</c> from ROM <c>0x1000</c>; <paramref name="address"/> is <c>0x800D…</c> less its top.</summary>
    private static int RomOffset(int address) => (int)(0x800D0000L + address - 0x80000400L + 0x1000);

    private static string CString(RomImage rom, int address)
    {
        var data = rom.Data[RomOffset(address)..];
        return System.Text.Encoding.ASCII.GetString(data[..data.IndexOf((byte)0)]);
    }

    [Theory]
    [MemberData(nameof(TextAt))]
    public void TheTextIsTheRomsCStringAtItsAddress(int address, string text)
    {
        Assert.Equal(text, CString(TestRoms.Get(RomVersionId.Na10), address));
        var c = Combat.Text!;
        var aura = c.Aura;
        // The plugin has Sense Aura's printf forms as {name} placeholders.
        var placeheld = address switch
        {
            0x3264 => text.Replace("%d", "{hitPoints}", StringComparison.Ordinal),
            0x3278 => text.Replace("%lu", "{level}", StringComparison.Ordinal),
            0x3284 => text.Replace("%d", "{protection}", StringComparison.Ordinal),
            0x3214 or 0x3224 or 0x3234 => text.Replace("%s", "{element}", StringComparison.Ordinal),
            _ => text,
        };
        Assert.Equal(placeheld, address switch
        {
            0x4880 => BattleWords(2, "layOnHands"), 0x4890 => BattleWords(2, "healWithHerbs"), 0x48A0 => BattleWords(9, "perform"),
            0x4858 => c.NoSpells, 0x4834 => c.NoItems,
            0x3250 => aura.Follower, 0x325C => aura.Leader, 0x3264 => aura.HitPoints, 0x3278 => aura.Level, 0x3284 => aura.Protection,
            0x3214 => aura.Immune, 0x3224 => aura.Resistant, 0x3234 => aura.Vulnerable,
            _ => throw new ArgumentOutOfRangeException(nameof(address)),
        });
    }

    /// <summary><c>Entity.AppendResistanceLine</c> (<c>0x8006FFB0</c>) compares with the float at <c>0x800D3248</c>: 2.0.</summary>
    [Fact]
    public void AMultiplierBelowTwoIsResistantAndTwoOrMoreVulnerable()
    {
        var rom = TestRoms.Get(RomVersionId.Na10);
        Assert.Equal(2.0f, Be.F32(rom.Data, RomOffset(0x3248)));
        Assert.Equal(2.0f, Combat.Text!.Aura.ResistantBelow);
    }

    /// <summary>The element names are <c>String/Common</c>'s lines 241 to 257, which <c>0x800E0C00</c> points at, one per element in its order.</summary>
    [Fact]
    public void TheElementNamesAreOneForEachElementInOrder()
    {
        // The names are the element records' now (None has no record).
        var elements = Enum.GetValues<Db.Element>().Where(e => e != Db.Element.None).ToList();
        var names = elements.ToDictionary(e => e, e => fixture.Data.Set.Get<ElementRecord>(RomIds.Element(e)).Name);
        Assert.Equal(
            ["Earth", "Solar", "Physical", "Necromancy", "Fire", "Lunar", "Naming", "Water", "Magic", "Air", "Star", "Elemental",
             "Chaos", "Cutting", "Smashing", "Holy"],
            elements.Select(e => names[e]));
        // The names read as the enum's own, so the order is the code's: the element byte indexes the pointer.
        Assert.All(elements, e => Assert.Equal(e.ToString(), names[e]));
        Assert.Equal(16, Set.All<ElementRecord>(RecordTypes.Element).Count());
    }

    /// <summary>The menus' strings sit elsewhere in each version but read the same, as do the element names' Common lines.</summary>
    [Theory]
    [MemberData(nameof(TestRoms.Versions), MemberType = typeof(TestRoms))]
    public void TheTextIsTheSameInEveryVersion(RomVersionId id)
    {
        var rom = TestRoms.Get(id);
        var text = CombatImporter.ReadText(rom);
        var na10 = Combat.Text!;
        Assert.Equal(BattleWords(2, "layOnHands"), MenuTables.Text(rom, CodeTable.CombatLayOnHands));
        Assert.Equal(BattleWords(2, "healWithHerbs"), MenuTables.Text(rom, CodeTable.CombatHealWithHerbs));
        Assert.Equal(BattleWords(9, "perform"), MenuTables.Text(rom, CodeTable.CombatPerform));
        Assert.Equal(na10.NoSpells, text.NoSpells);
        Assert.Equal(na10.NoItems, text.NoItems);
        Assert.Equal(na10.Aura, text.Aura);
    }

    private PluginSet Set => fixture.Data.Set;

    // A skill's action's row in the battle's skill list (docs/systems/characters.md#skill-actions), whose words were the combat text's.
    private string BattleWords(int skill, string key) =>
        Set.Get<SkillRecord>(RecordId.Decimal(RecordTypes.Skill, skill))!.Actions!.Single(a => a.Key == key) is var action ? action.BattleName ?? action.Name : "";

    [Fact]
    public void TheBossFlagsAreSetKillFlagsCasesByEntity()
    {
        // The jump table's cases by entity list place, read as the entities the old fact table named by ID.
        Assert.Equal(Quests.EngineFlags.BossFlags.OrderBy(b => b.Value).Select(b => (Import.DbRecordIds.For(b.Key), RecordId.Decimal(RecordTypes.Flag, b.Value))),
            Entities.Where(e => e.Combat?.Defeated is not null).OrderBy(e => int.Parse(e.Combat!.Defeated!.Value.Key)).Select(e => ((RecordId?)e.Id, e.Combat!.Defeated!.Value)));
    }

    [Fact]
    public void TheGameOverStartsFromItsDialogueObjectInTheDreamscape()
    {
        var gameOver = Combat.GameOver!;
        var dreamscape = (ScriptObject)ChunkRecord.Find(Set, gameOver.ScriptObject)!;
        Assert.Equal(RecordId.Hex(RecordTypes.Script, 0x0512), dreamscape.Plays);
        Assert.Equal(Ids.MapObject(6, "C03", 2), gameOver.ScriptObject);
        Assert.NotNull(dreamscape.Stage);
        Assert.Equal(new[] { 0x0512, 0x0513, 0x0514 }.Select(n => RecordId.Hex(RecordTypes.Script, n)), Set.All<TriggerRecord>(RecordTypes.Trigger)
            .Where(t => t.Do is [ScriptOp.GameOver]).Select(t => t.Subject!.Value));
    }

    /// <summary>The triggers in their numbers' order, but for the four toggling cheats', which were added after them all (<see cref="CheatTests"/>).</summary>
    private List<TriggerRecord> BeforeTheToggles()
    {
        var all = Set.All<TriggerRecord>(RecordTypes.Trigger).OrderBy(t => int.Parse(t.Id.Key, System.Globalization.CultureInfo.InvariantCulture)).ToList();
        Assert.All(all[^4..], t => Assert.Equal("cheat.entered", t.On));
        return all[..^4];
    }

    [Fact]
    public void TheGoblinAmbushIsNonLethalAndEndsInOrianasHut()
    {
        // The rules are on what starts the battle (docs/formats/maps.md#chunks-in-the-base-plugin): script 0x0365 and the three npcs that fight under its flag, 978.
        var script = Set.Get<ScriptRecord>(RecordId.Hex(RecordTypes.Script, 0x0365));
        var rule = script.BattleRules!;
        Assert.Equal(RecordId.Decimal(RecordTypes.Flag, 978), script.Won);
        Assert.True(rule is { Flee: FleeSay.Forbids });
        // However it ends, a trigger on battle.ended about its flag carries Combat.Exit's branch: the leader's Strength back, flag 47,
        // the party in Oriana's hut, Alaron healed.
        var end = Assert.Single(Set.All<TriggerRecord>(RecordTypes.Trigger), t => t.On == "battle.ended" && t.Subject == script.Won);
        Assert.Null(end.If);
        var alaron = RecordId.Hex(RecordTypes.Entity, 0x023F);
        Assert.Equal<ScriptOp>([new ScriptOp.PartyRestoreStat(RecordId.Decimal(RecordTypes.Stat, 4)), new ScriptOp.FlagSet(RecordId.Decimal(RecordTypes.Flag, 47)),
            new ScriptOp.TrekReturnTo(Ids.Chunk(6, "E03"), new Vector3(5.9f, 0.5f, 3f), new Vector2(-1, 0)), new ScriptOp.PartyHeal(alaron)], end.Do);
        Assert.NotNull(Set.TryGet<ChunkRecord>(Ids.Chunk(6, "E03")));
        foreach (var (chunk, index) in new[] { ("H08", 8), ("H08", 13), ("I08", 26) })
            Assert.Equal(rule, Assert.IsType<NpcObject>(Set.Get<ChunkRecord>(Ids.Chunk(0, chunk)).Object(index)).BattleRules);
        // Lugash's fight (flag 5250) may be fled and has no more rules, and the Marquis's (3749) the same.
        Assert.Equal(new BattleRules(Flee: FleeSay.Allows), Set.Get<ScriptRecord>(RecordId.Hex(RecordTypes.Script, 0x04D1)).BattleRules);
        Assert.Equal(new BattleRules(Flee: FleeSay.Allows), Assert.IsType<NpcObject>(Set.Get<ChunkRecord>(Ids.Chunk(0, "E23")).Object(2)).BattleRules);
        Assert.All(Set.All<ChunkRecord>().SelectMany(c => c.Objects).OfType<EncounterObject>(), e => Assert.Null(e.BattleRules));
        // The rest is the base plugin's triggers on its battle's events about its flag (docs/systems/events.md#the-base-plugins), by the
        // battle's ops: the heal, the quiet win, the spared loss held 120 frames and waking at 6:00, and where the party fell rather than the
        // leader died (the event about no party member), the combat strings' 0x74 under Alaron's portrait.
        var ops = Set.All<TriggerRecord>(RecordTypes.Trigger).Where(t => t.Subject == script.Won && t.On != "battle.ended")
            .Select(t => (t.On, t.If, t.Do)).ToList();
        Assert.Equal(4, ops.Count);
        Assert.Equal((BattleEvents.Started, (IReadOnlyList<ScriptOp>?)null), (ops[0].On, ops[0].If));
        Assert.Equal<ScriptOp>([new ScriptOp.BattleHeal()], ops[0].Do);
        Assert.Equal((BattleEvents.Won, (IReadOnlyList<ScriptOp>?)null), (ops[1].On, ops[1].If));
        Assert.Equal<ScriptOp>([new ScriptOp.BattleVictoryLine()], ops[1].Do);
        Assert.Equal((BattleEvents.Lost, (IReadOnlyList<ScriptOp>?)null), (ops[2].On, ops[2].If));
        Assert.Equal<ScriptOp>([new ScriptOp.BattleSpare(6), new ScriptOp.BattleHold(120)], ops[2].Do);
        Assert.Equal(BattleEvents.Lost, ops[3].On);
        Assert.Equal<ScriptOp>([new ScriptOp.CheckSubjectSide(BattleSide.Party) { Between = new ScriptRange(0, 0) }], ops[3].If!);
        var line = Assert.IsType<ScriptOp.BattleLockLine>(Assert.Single(ops[3].Do));
        Assert.Equal(alaron, line.Speaker);
        Assert.False(string.IsNullOrEmpty(line.Text));
        // Combatant.ShadowFightTrick holds Alaron to 1 a hit in its battle, and the second keels him over: two triggers on blow.landing about
        // him, under the ambush's flag, after the four above and before the Shadow's nine, so no trigger's number moved.
        var all = BeforeTheToggles();
        var inAmbush = new ScriptOp.CheckEncounter(script.Won!.Value);
        const int shadows = 9;
        Assert.Equal((BattleEvents.BlowLanding, (RecordId?)alaron), (all[^(shadows + 2)].On, all[^(shadows + 2)].Subject));
        Assert.Equal<ScriptOp>([inAmbush], all[^(shadows + 2)].If!);
        Assert.Equal<ScriptOp>([new ScriptOp.BattleDamage(1)], all[^(shadows + 2)].Do);
        Assert.Equal((BattleEvents.BlowLanding, (RecordId?)alaron), (all[^(shadows + 1)].On, all[^(shadows + 1)].Subject));
        Assert.Equal<ScriptOp>([inAmbush, new ScriptOp.CheckHitsTaken { Between = new ScriptRange(1, 1) }], all[^(shadows + 1)].If!);
        Assert.Equal<ScriptOp>([new ScriptOp.BattleKeelOver()], all[^(shadows + 1)].Do);
        Assert.Equal(BattleEvents.Lost, all[^(shadows + 3)].On);
        Assert.All(all[^shadows..], t => Assert.Contains(t.On, (string[])[BattleEvents.Joining, BattleEvents.RoundEnding, BattleEvents.Touching, BattleEvents.AuraOverwhelming, BattleEvents.Ending]));
    }

    [Fact]
    public void TheShadowsAuraAndTouchAreItsEntitysAndItsRulesAreTriggersAfterEveryOtherTheMergesALuaHandler()
    {
        var shadowId = RecordId.Hex(RecordTypes.Entity, 0x0226);
        var shadow = Set.Get<EntityRecord>(shadowId);
        Assert.Equal("Shadow", shadow.Name);
        var combat = shadow.Combat!;
        var alaron = RecordId.Hex(RecordTypes.Entity, 0x023F);
        // Its aura: 10 (0x800CE3CC), the vortex line (the combat strings' 0x80), harming all but those of chaos; its touch on Alaron, 0.5 (0x800CE3C8).
        Assert.Equal((10f, "%s caught in the vortex of the Shadow"), (combat.Aura!.Radius, combat.Aura.Says));
        Assert.Equal([EntityCategory.Chaos], combat.Aura.Harms!.NotCategories);
        Assert.Equal(new Touch(alaron, 0.5f), combat.Touches);
        // No other entity has either.
        Assert.Equal([shadowId], Entities.Where(e => e.Combat is { } c && (c.Aura is not null || c.Touches is not null)).Select(e => e.Id));

        // Its rules are the last nine triggers before the toggling cheats', about the Horn of Kynon.
        var horn = Set.All<ItemRecord>(RecordTypes.Item).Single(i => i.Name == "Horn of Kynon").Id;
        var carried = new ScriptOp.CheckItem(horn);
        var notCarried = new ScriptOp.CheckItem(horn) { Between = new ScriptRange(0, 0) };
        var standing = new ScriptOp.CheckEnemy(shadowId) { Between = new ScriptRange(1) };
        var vanish = new ScriptOp.BattleInterrupt { Text = "The Shadow dissipates", Frames = 60, Entity = shadowId };
        var merge = new ScriptOp.BattleInterrupt { Entity = shadowId };
        var flag = RecordId.Decimal(RecordTypes.Flag, 566);
        var all = BeforeTheToggles();
        var rules = all[^9..].Select(t => (t.On, t.Subject, If: t.If ?? [], t.Do)).ToList();
        (string, RecordId?, IReadOnlyList<ScriptOp>, IReadOnlyList<ScriptOp>)[] expected =
        [
            (BattleEvents.Joining, shadowId, [carried], [new ScriptOp.CharacterRaiseStat(RecordId.Decimal(RecordTypes.Stat, 2)) { To = 30 }, new ScriptOp.BattleSeek(alaron)]),
            (BattleEvents.RoundEnding, null, [standing, notCarried, new ScriptOp.CheckRound { Between = new ScriptRange(5) }], [vanish]),
            (BattleEvents.RoundEnding, null, [standing, carried], [new ScriptOp.BattleAura(shadowId)]),
            (BattleEvents.RoundEnding, null, [standing, notCarried, new ScriptOp.CheckRound { Between = new ScriptRange(1, 4) }], [new ScriptOp.BattleAura(shadowId, Squared: true)]),
            (BattleEvents.Touching, shadowId, [carried], [merge]),
            (BattleEvents.Touching, shadowId, [notCarried], [vanish]),
            (BattleEvents.AuraOverwhelming, shadowId, [carried], [merge]),
            (BattleEvents.AuraOverwhelming, shadowId, [notCarried], [vanish]),
        ];
        // The ninth gives Alaron what the merge does, the base plugin's one Lua handler, which says what it touches.
        var gives = rules[^1];
        rules.RemoveAt(rules.Count - 1);
        Assert.Equal((BattleEvents.Ending, (RecordId?)null), (gives.On, gives.Subject));
        Assert.Equal<ScriptOp>([new ScriptOp.CheckOutcome(BattleOutcome.Interrupted), standing, carried], gives.If);
        var lua = Assert.IsType<ScriptOp.Lua>(Assert.Single(gives.Do));
        Assert.Equal(("aidyn:shadow-merge.lua", "merge", null), (lua.File, lua.Handler, lua.Args));
        Assert.Equal([shadowId], lua.Reads!);
        Assert.Equal([alaron, flag], lua.Writes!);
        Assert.Null(Set.Lua.Get(lua.File).Problem);
        // Copied from the port's own file with Unix line ends, whatever the checkout's.
        var copied = Assert.Single(Directory.GetFiles(Path.Combine(Set.Plugins.Single(p => p.Manifest.Id == "aidyn").Directory, "lua")));
        Assert.DoesNotContain('\r', File.ReadAllText(copied));
        Assert.Equal(expected.Length, rules.Count);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal((expected[i].Item1, expected[i].Item2), (rules[i].On, rules[i].Subject));
            Assert.Equal(expected[i].Item3, rules[i].If);
            Assert.Equal(expected[i].Item4, rules[i].Do);
        }

        // A merge plays its cinematic, a trigger on battle.ended about any battle: one interrupted with the merge's flag set, the cinematic not seen.
        var merged = Assert.Single(Set.All<TriggerRecord>(RecordTypes.Trigger), t => t.On == "battle.ended" && t.Subject is null);
        var cinematic = Assert.IsType<ScriptOp.CinematicPlay>(Assert.Single(merged.Do)).Cinematic;
        var seen = RecordId.Decimal(RecordTypes.Flag, 569);
        Assert.Equal(seen, Set.Get<CinematicRecord>(cinematic).Done);
        Assert.Equal<ScriptOp>([new ScriptOp.CheckOutcome(BattleOutcome.Interrupted), new ScriptOp.CheckFlag(flag),
            new ScriptOp.CheckFlag(seen) { Between = new ScriptRange(0, 0) }], merged.If!);
    }

    [Fact]
    public void TerrainsHaveTheCampEncountersFiveTiersAndTerrain27None()
    {
        static RecordId Entity(int id) => RecordId.Hex(RecordTypes.Entity, id);
        var plains = Set.Get<TerrainRecord>(RecordId.Decimal(RecordTypes.Terrain, 0)).Ambushes!;
        Assert.Equal(5, plains.Count);
        Assert.Equal([new PartyEnemy(Entity(0x026E), 1, 3), new PartyEnemy(Entity(0x0215), 1, 1)], plains[0].Enemies);
        Assert.Equal([new PartyEnemy(Entity(0x0210), 2, 4), new PartyEnemy(Entity(0x0211), 2, 4)], plains[4].Enemies);
        Assert.All(Enumerable.Range(0, 27), t => Assert.Equal(5, Set.Get<TerrainRecord>(RecordId.Decimal(RecordTypes.Terrain, t)).Ambushes!.Count));
        Assert.Empty(Set.Get<TerrainRecord>(RecordId.Decimal(RecordTypes.Terrain, 27)).Ambushes);
        Assert.Equal([5, 10, 15, 20], Set.Singleton<CampingRecord>().AmbushLevels!);
    }

    /// <summary>
    /// The entities whose weapon isn't drawn in the hand (<c>Combatant.HasNoWeaponAttachment</c>, the list at <c>0x800D2A0C</c>, read here
    /// from a checkpoint's RAM), and those who hold a bow the other way round (<c>EntityBody.Hand</c>'s switch), as the importer
    /// carries them (importer 51).
    /// </summary>
    [Fact]
    public void TheWeaponsNotDrawnAndTheOtherHandsAreTheCodesEntities()
    {
        // They are flags on the entities' bodies now, so by ID rather than in the code's order.
        Assert.Equal(new[] { "Shamsuk", "Gorgon", "Chaos Lieutenant", "Harpy", "Marquis", "Minotaur", "Minotaur Lord", "Niesen" }.Order(StringComparer.Ordinal),
            Entities.Where(e => e.Body!.WeaponsModelled).Select(e => e.Name).Order(StringComparer.Ordinal));
        Assert.Equal(new[] { "Bandit Boss", "Bandit Boss", "Bandit Boss", "Bandit Woodsman", "Bandit Woodsman", "Bandit Boss", "Bandit Boss",
            "Bandit Woodsman", "Bandit Boss", "Becan", "Keelin" }.Order(StringComparer.Ordinal),
            Entities.Where(e => e.Body!.BowHand == BowHand.Other).Select(e => e.Name).Order(StringComparer.Ordinal));

        // The table at 0x800D2A0C, as the code segment loads it from the ROM.
        var rom = TestRoms.Get(RomVersionId.Na10);
        Assert.Equal([.. CombatImporter.UndrawnWeaponPlaces, 0xFF],
            Enumerable.Range(0, CombatImporter.UndrawnWeaponPlaces.Count + 1).Select(i => (int)rom.Data[(int)(0x800D2A0Cu - 0x80000400u + 0x1000u) + i]));
    }

    /// <summary>
    /// Who decides fleeing and who can't be targeted, read from 1.0's machine code: two rules that name one entity, the Shadow (the
    /// entity list's place <c>0xAC</c>), each in its own code, which the record keeps as two lists. <c>Combat.ForbidFleeForBosses</c>
    /// (<c>0x8005CCCC</c>) lets the party flee for the place it compares with at <c>0x8005CCE8</c> and forbids it for the places at
    /// <c>0x800D2688</c>, up to <c>0xFF</c>; <c>Combatant.CanAttack</c> (<c>0x80060590</c>) refuses a target whose entity is the entity
    /// list's byte at <c>0x800E28EC</c> plus <c>0x200</c> (<c>0x800605A8</c> and <c>0x800605C8</c>); and <c>Combat.CreateBody</c> sets
    /// <c>Combat.ShadowSlot</c>, whose caster or target <c>Combatant.CanCast</c> refuses, for the place it compares with at
    /// <c>0x8005C528</c>.
    /// </summary>
    [Fact]
    public void FleeingAndTheUntargetableAreTheCodesTwoRules()
    {
        var rom = TestRoms.Get(RomVersionId.Na10);
        uint Word(uint address) => Be.U32(rom.Data, (int)(address - 0x80000400u + 0x1000));
        var list = rom.Table(CodeTable.EntityList).ToArray();
        RecordId At(int place) => RecordId.Hex(RecordTypes.Entity, 0x200 + list[place]);

        // addiu v0, zero, 0xAC; addiu v1, zero, 0xAC.
        Assert.Equal(0x240200ACu, Word(0x8005CCE8));
        Assert.Equal(0x240300ACu, Word(0x8005C528));
        // lui v1, 0x800E; lbu v0, 0x28EC(v1): the entity list (CodeTable.EntityList, 0x800E2840) at 0xAC.
        Assert.Equal(0x3C03800Eu, Word(0x800605A8));
        Assert.Equal(0x906228ECu, Word(0x800605C8));
        Assert.Equal(list[0xAC], rom.Data[(int)(0x800E28ECu - 0x80000400u + 0x1000)]);

        var noFlee = new List<int>();
        for (var a = 0x800D2688u; rom.Data[(int)(a - 0x80000400u + 0x1000)] is var b && b != 0xFF; a++)
            noFlee.Add(b);
        Assert.Equal(12, noFlee.Count);
        Assert.Equal(noFlee.Select(At).OrderBy(i => i.Key, StringComparer.Ordinal),
            Entities.Where(e => e.Combat?.Flee == FleeSay.Forbids).Select(e => e.Id).OrderBy(i => i.Key, StringComparer.Ordinal));

        Assert.Equal([At(0xAC)], Entities.Where(e => e.Combat?.Flee == FleeSay.Allows).Select(e => e.Id));
        Assert.Equal([At(0xAC)], Entities.Where(e => e.Combat?.Untargetable == true).Select(e => e.Id));
        Assert.NotNull(Set.Get<EntityRecord>(At(0xAC)).Combat!.Aura);
        Assert.Equal("Shadow", Set.Get<EntityRecord>(At(0xAC)).Name);
    }

    /// <summary>The combat traits that one entity alone has, now carried by the entities themselves (docs/systems/characters.md#the-records).</summary>
    [Fact]
    public void SholehAloneFightsForThePartyTheShadowAloneIsUntargetableAndPochanargatAloneIsRooted()
    {
        Assert.Equal(["Sholeh"], Entities.Where(e => e.Combat?.FightsForParty == true).Select(e => e.Name));
        Assert.Equal(["Shadow"], Entities.Where(e => e.Combat?.Untargetable == true).Select(e => e.Name));
        Assert.Equal(["Shadow"], Entities.Where(e => e.Combat?.Flee == FleeSay.Allows).Select(e => e.Name));
        Assert.Equal(["Pochanargat"], Entities.Where(e => e.Combat?.Rooted == true).Select(e => e.Name));
        Assert.Equal(["Oriana"], Entities.Where(e => e.TrainsFree).Select(e => e.Name));
        Assert.Single(fixture.Data.Set.All<ItemRecord>(RecordTypes.Item), i => i.Weapon?.StrikesInMelee == true);
        Assert.Equal("Spikes", fixture.Data.Set.All<ItemRecord>(RecordTypes.Item).Single(i => i.Weapon?.StrikesInMelee == true).Name);
    }

    [Fact]
    public void TheImportedHittingTiersAndCastCriticalAre1Point0s()
    {
        Assert.Equal([4, 9, 17, 24, 28, 32, 36, 39], Set.Get<StatRecord>((Stat.Strength).Record).Tiers);
        Assert.All(Stat.Original.Where(s => s != Stat.Strength), s => Assert.Null(Set.Get<StatRecord>((s).Record).Tiers));
        // The core's tests' hand-made copy is the import's.
        Assert.Equal(JsonSerializer.Serialize(HitData.Hitting, PluginJson.Options),
            JsonSerializer.Serialize(Set.Singleton<CombatRecord>().Hitting, PluginJson.Options));
        Assert.Equal(HitData.CastCritical, Set.Singleton<MagicRecord>().Casting.Critical);
        Assert.True(Set.Validate().IsClean);
    }
}
