using System.Globalization;
using System.Reflection;
using System.Text.Json;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Magic;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.TestSupport;

namespace HBHT.Rom.Tests;

/// <summary>
/// The last of combat's content as the importer writes it (docs/systems/combat-ai.md#the-ai-record, combat-actions.md#what-the-bodies-hold): when a morale
/// check is called for, the party's danger, the flee points' names, what a battle draws, the weapon skills whose weapons strike in melee
/// and the skill a flask's throw trains, against the port's code for them before they came out of it, which this keeps a copy of.
/// </summary>
public sealed class CombatLookParityTests(Na10Import fixture)
{
    private PluginSet Set => fixture.Data.Set;

    private CombatRecord Combat => Set.Singleton<CombatRecord>();

    private AiRecord Ai => Set.Get<AiRecord>(Combat.Ai!.Value);

    // ---- The code as it was ----

    /// <summary><c>Battle.MayCheckMorale</c> as it was.</summary>
    private static bool OldMayCheckMorale(Battle b, Combatant c)
    {
        var ai = c.Ai!;
        if (ai.Flags.HasFlag(AiFlags.CheckDue) || c.Sheet.Stats.Modified(Stat.Stamina) <= 0)
            return true;
        return !ai.Flags.HasFlag(AiFlags.Fleeing) && b.ActiveCounts.Enemies <= b.EnemiesOnField >> 1;
    }

    /// <summary><c>Battle.PartyDanger</c> as it was: the flasks' spread, raised to twice a living member's blast spell's radius.</summary>
    private static int OldPartyDanger(Battle b)
    {
        var inventory = b.Game.Party.Inventory;
        var danger = b.Game.Items.All.Where(i => i.Record.AiSpread > 0 && inventory.Has(i.Id)).Select(i => i.Record.AiSpread).DefaultIfEmpty(0).Max();
        for (var k = 0; k < b.PartySize; k++)
        {
            if (b.Slots[k] is not { } member || member.Sheet.IsDead)
                continue;
            foreach (var known in member.Sheet.Spells)
            {
                if (known.Spell.Targeting.Blast)
                    danger = Math.Max(danger, 2 * Casting.Radius(known.Spell, Casting.Level(member.Sheet, SpellSource.From(known))));
            }
        }
        return danger;
    }

    /// <summary><c>Battle.FleePoint</c> as it was.</summary>
    private static string OldFleePoint(int i) => string.Create(CultureInfo.InvariantCulture, $"flee{i}");

    /// <summary><c>Battle.AllowsMelee</c> as it was, with its Breath and Spit.</summary>
    private static bool OldAllowsMelee(WeaponStats w) =>
        w.Range == 0 || w.WeaponSkill == RecordId.Decimal(RecordTypes.WeaponSkill, 1) || w.WeaponSkill == RecordId.Decimal(RecordTypes.WeaponSkill, 6)
        || w.StrikesInMelee;

    // The constants as they were: Battle.FlaskScene, Combatant.NotesScene and NotesRaise, CombatMarkers.Scene, AimMarkerView.Scene,
    // CombatNumbers.DigitTextures, Combatant.DefaultLocators with EquipVisuals' bow locators, Battle.NoBody and SkillId.Thrown.
    private static readonly RecordId OldFlask = RecordId.Hex(RecordTypes.Scene, 0x34C5), OldNotes = RecordId.Hex(RecordTypes.Scene, 0x1ABB),
        OldRing = RecordId.Hex(RecordTypes.Scene, 0x0794), OldAim = RecordId.Hex(RecordTypes.Scene, 0x0797);

    private const float OldNotesRaise = 1;

    private static readonly int[] OldDigits = [22, 17, 21, 20, 15, 14, 19, 18, 13, 16], OldLocators = [0, 2, 3];

    private static readonly EntityBody OldNoBody = new(RecordId.Hex(RecordTypes.Actor, 0x2D4A), 0.55f, 1, 1);

    private static readonly SkillId OldThrown = SkillId.WeaponSkill(9);

    // ---- The tests ----

    [Fact]
    public void TheImportedRecordsAreTheHandMadeCopiesAndTheOldConstants()
    {
        Assert.Equal(JsonSerializer.Serialize(AiData.Ai, PluginJson.Options), JsonSerializer.Serialize(Ai, PluginJson.Options));
        Assert.Equal(JsonSerializer.Serialize(BattleData.Visuals, PluginJson.Options), JsonSerializer.Serialize(Combat.Visuals, PluginJson.Options));
        Assert.Equal(BattleData.FlaskSkill, Combat.FlaskSkill);

        var visuals = Combat.Visuals!;
        Assert.Equal((OldFlask, OldNotes, OldNotesRaise, OldRing, OldAim), (visuals.Flask, visuals.Notes, visuals.NotesRaise, visuals.Ring, visuals.Aim));
        Assert.Equal([.. OldDigits.Select(n => RecordId.Hex(RecordTypes.Texture, n))], visuals.Digits);
        // The ROM's table, and EquipVisuals' bow at 1.
        Assert.Equal((OldLocators[0], OldLocators[1], OldLocators[2], 1), (visuals.Locators.Hand, visuals.Locators.Arm, visuals.Locators.Head, visuals.Locators.Bow));
        Assert.Equal(OldNoBody, visuals.NoBody);
        Assert.Equal(OldThrown, SkillId.Of(Combat.FlaskSkill!.Value));
        Assert.Equal(2, Ai.Danger.BlastRadii);
        Assert.True(Set.Validate().IsClean);
    }

    [Fact]
    public void TheLocatorsAreTheRomsInEveryVersion()
    {
        foreach (var id in RomVersions.All.Select(v => v.Id))
            Assert.Equal(new HeldLocators(0, 2, 1, 3), Import.BattleFacts.ReadLocators(TestRoms.Get(id)));
    }

    [Fact]
    public void TheFleePointsAreNamedAsTheyWereInTheBattleAndTheReachabilityCheck()
    {
        Assert.Equal([.. Enumerable.Range(0, 8).Select(OldFleePoint)], Ai.Flight.PointNames);
        Assert.Equal([.. Enumerable.Range(0, 8).Select(OldFleePoint)], Battle.FleePoints(Set));
        // Arenas 17 and 20 have none; the rest have theirs found by name, as Combat.FindFleePoints finds them.
        var named = Reach.ArenaPlacements(Set).Where(p => p.Name.StartsWith("flee", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(named);
        Assert.All(named, p => Assert.Contains(p.Name, Ai.Flight.PointNames));
        Assert.DoesNotContain(Reach.ArenaStarts(Set), s => named.Any(n => n.At == s.At));
    }

    [Fact]
    public void EveryWeaponStrikesInMeleeAsItDid()
    {
        var built = TestBattles.Plain(Set);
        var weapons = Set.All<ItemRecord>(RecordTypes.Item).Select(i => i.Weapon).OfType<WeaponStats>().ToList();
        var seen = new HashSet<string>();
        foreach (var w in weapons)
        {
            // Each weapon as it is, and with a range, so the skills' rule is tried on every class.
            foreach (var weapon in (WeaponStats[])[w, w with { Range = 10 }, w with { Range = 10, StrikesInMelee = false }])
            {
                Assert.Equal(OldAllowsMelee(weapon), built.Battle.AllowsMelee(weapon));
                seen.Add($"{weapon.WeaponSkill} {OldAllowsMelee(weapon)}");
            }
        }
        Assert.Contains("aidyn:weaponskill/1 True", seen);
        Assert.Contains("aidyn:weaponskill/6 True", seen);
        Assert.Contains("aidyn:weaponskill/4 False", seen);
        Assert.Equal([1, 6], Set.All<SkillRecord>(RecordTypes.WeaponSkill).Where(s => s.StrikesInMelee).Select(s => int.Parse(s.Id.Key)).Order());
    }

    [Fact]
    public void AMoraleCheckIsCalledForAsItWas()
    {
        var built = TestBattles.Plain(Set);
        var battle = built.Battle;
        var ais = battle.Combatants.Where(c => c.Ai is not null).ToList();
        Assert.NotEmpty(ais);
        var random = new Random(91);
        var seen = new HashSet<string>();
        for (var scene = 0; scene < 4000; scene++)
        {
            var c = ais[random.Next(ais.Count)];
            c.Ai!.Flags = (AiFlags)random.Next(64) | AiFlags.Plays;
            var stamina = c.Sheet.Stats.RawModified(Stat.Stamina);
            c.Sheet.Stats.ChangeModified(Stat.Stamina, (random.Next(3) == 0 ? random.Next(-3, 1) : random.Next(1, 20)) - stamina);
            battle.ActiveCounts = (0, random.Next(0, battle.PartySize + 1), random.Next(0, battle.EnemiesOnField + 1));
            var expected = OldMayCheckMorale(battle, c);
            Assert.Equal(expected, battle.MayCheckMorale(c));
            seen.Add($"{expected} due {c.Ai.Flags.HasFlag(AiFlags.CheckDue)} tired {c.Sheet.Stats.Modified(Stat.Stamina) == 0} "
                + $"fleeing {c.Ai.Flags.HasFlag(AiFlags.Fleeing)} few {battle.ActiveCounts.Enemies <= battle.EnemiesOnField >> 1}");
        }
        // Every way each of the four comes out.
        foreach (var due in (bool[])[false, true])
            foreach (var tired in (bool[])[false, true])
                foreach (var fleeing in (bool[])[false, true])
                    foreach (var few in (bool[])[false, true])
                    {
                        var expected = due || tired || !fleeing && few;
                        Assert.Contains($"{expected} due {due} tired {tired} fleeing {fleeing} few {few}", seen);
                    }
    }

    [Fact]
    public void ThePartysDangerIsAsItWas()
    {
        var built = TestBattles.Plain(Set);
        var (battle, game) = (built.Battle, built.Game);
        var partyDanger = typeof(Battle).GetMethod("PartyDanger", BindingFlags.NonPublic | BindingFlags.Instance)!;
        int Danger() => (int)partyDanger.Invoke(battle, [])!;
        Assert.Equal(battle.Danger, Danger());
        Assert.Equal(OldPartyDanger(battle), Danger());

        var blasts = Set.All<SpellRecord>(RecordTypes.Spell).Where(s => s.Targeting.Blast).ToList();
        var flasks = game.Items.All.Where(i => i.Record.AiSpread > 0).ToList();
        Assert.NotEmpty(blasts);
        Assert.NotEmpty(flasks);
        var members = Enumerable.Range(0, battle.PartySize).Select(k => battle.Slots[k]).OfType<Combatant>().ToList();
        var random = new Random(5);
        var seen = new HashSet<int>();
        for (var round = 0; round < 40; round++)
        {
            var member = members[random.Next(members.Count)].Sheet;
            member.LearnSpell(blasts[random.Next(blasts.Count)], random.Next(1, 11));
            if (random.Next(3) == 0)
                game.Party.Inventory.Add(flasks[random.Next(flasks.Count)].Id, 1);
            var expected = OldPartyDanger(battle);
            Assert.Equal(expected, Danger());
            seen.Add(expected);
        }
        Assert.True(seen.Count > 3, string.Join(", ", seen));
    }

    [Fact]
    public void WhatABodyHoldsIsWhatTheOldConstantsHeld()
    {
        var built = TestBattles.Plain(Set);
        var battle = built.Battle;
        var c = battle.Combatants.First(c => !c.Hostile && c.Sheet.Equipment.Weapon?.Item.Weapon is { Missile: null });
        c.Action = CombatAction.Flask;
        c.EquipVisuals(battle.Rules);
        Assert.Equal(new HeldModel(OldFlask, OldLocators[Combatant.HandSlot]), c.Held[Combatant.HandSlot]);
        c.HoldNotes(battle.Visuals);
        Assert.Equal(new HeldModel(OldNotes, OldLocators[Combatant.NotesSlot], OldNotesRaise), c.Held[Combatant.NotesSlot]);
        c.DropNotes();
        Assert.Null(c.Held[Combatant.NotesSlot]);
    }
}
