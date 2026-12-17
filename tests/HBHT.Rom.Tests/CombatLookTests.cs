using System.Globalization;
using System.Reflection;
using System.Text.Json;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Magic;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The last of combat's content as the importer writes it (docs/systems/combat-ai.md#the-ai-record, combat-actions.md#what-the-bodies-hold): when a morale
/// check is called for, the party's danger, the flee points' names, what a battle draws, the weapon skills whose weapons strike in melee
/// and the skill a flask's throw trains, against 1.0's numbers and the core's tests' hand-made copies.
/// </summary>
public sealed class CombatLookTests(Na10Import fixture)
{
    private PluginSet Set => fixture.Data.Set;

    private CombatRecord Combat => Set.Singleton<CombatRecord>();

    private AiRecord Ai => Set.Get<AiRecord>(Combat.Ai!.Value);

    // 1.0's numbers: the flask's, the notes' and the markers' scenes, the digits' textures, the locators with the bow's, the body
    // of an entity with none and the skill a flask's throw trains.
    private static readonly RecordId Flask = RecordId.Hex(RecordTypes.Scene, 0x34C5), Notes = RecordId.Hex(RecordTypes.Scene, 0x1ABB),
        Ring = RecordId.Hex(RecordTypes.Scene, 0x0794), Aim = RecordId.Hex(RecordTypes.Scene, 0x0797);

    private const float NotesRaise = 1;

    private static readonly int[] Digits = [22, 17, 21, 20, 15, 14, 19, 18, 13, 16], Locators = [0, 2, 3];

    private static readonly EntityBody NoBody = new(RecordId.Hex(RecordTypes.Actor, 0x2D4A), 0.55f, 1, 1);

    private static readonly SkillId Thrown = SkillId.WeaponSkill(9);

    [Fact]
    public void TheImportedRecordsAreTheHandMadeCopiesAnd1Point0sNumbers()
    {
        Assert.Equal(JsonSerializer.Serialize(AiData.Ai, PluginJson.Options), JsonSerializer.Serialize(Ai, PluginJson.Options));
        Assert.Equal(JsonSerializer.Serialize(BattleData.Visuals, PluginJson.Options), JsonSerializer.Serialize(Combat.Visuals, PluginJson.Options));
        Assert.Equal(BattleData.FlaskSkill, Combat.FlaskSkill);

        var visuals = Combat.Visuals!;
        Assert.Equal((Flask, Notes, NotesRaise, Ring, Aim), (visuals.Flask, visuals.Notes, visuals.NotesRaise, visuals.Ring, visuals.Aim));
        Assert.Equal([.. Digits.Select(n => RecordId.Hex(RecordTypes.Texture, n))], visuals.Digits);
        // The ROM's table, and EquipVisuals' bow at 1.
        Assert.Equal((Locators[0], Locators[1], Locators[2], 1), (visuals.Locators.Hand, visuals.Locators.Arm, visuals.Locators.Head, visuals.Locators.Bow));
        Assert.Equal(NoBody, visuals.NoBody);
        Assert.Equal(Thrown, SkillId.Of(Combat.FlaskSkill!.Value));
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
    public void TheFleePointsAreNamedAlikeInTheBattleAndTheReachabilityCheck()
    {
        Assert.Equal([.. Enumerable.Range(0, 8).Select(i => string.Create(CultureInfo.InvariantCulture, $"flee{i}"))], Ai.Flight.PointNames);
        Assert.Equal([.. Enumerable.Range(0, 8).Select(i => string.Create(CultureInfo.InvariantCulture, $"flee{i}"))], Battle.FleePoints(Set));
        // Arenas 17 and 20 have none; the rest have theirs found by name, as Combat.FindFleePoints finds them.
        var named = Reach.ArenaPlacements(Set).Where(p => p.Name.StartsWith("flee", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(named);
        Assert.All(named, p => Assert.Contains(p.Name, Ai.Flight.PointNames));
        Assert.DoesNotContain(Reach.ArenaStarts(Set), s => named.Any(n => n.At == s.At));
    }

    [Fact]
    public void BreathAndSpitStrikeInMeleeAsWellAsShortWeapons()
    {
        var battle = TestBattles.Plain(Set).Battle;
        var weapons = Set.All<ItemRecord>(RecordTypes.Item).Select(i => i.Weapon).OfType<WeaponStats>().ToList();
        foreach (var w in weapons.Select(w => w with { Range = 10, StrikesInMelee = false }))
        {
            var skill = int.Parse(w.WeaponSkill.Key, CultureInfo.InvariantCulture);
            Assert.Equal(skill is 1 or 6, battle.AllowsMelee(w));
        }
        Assert.All(weapons.Where(w => w.Range == 0), w => Assert.True(battle.AllowsMelee(w)));
        Assert.Equal([1, 6], Set.All<SkillRecord>(RecordTypes.WeaponSkill).Where(s => s.StrikesInMelee).Select(s => int.Parse(s.Id.Key)).Order());
    }

    [Fact]
    public void AMoraleCheckIsCalledForWhenDueTiredOrFewAndNotFleeing()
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
            var expected = c.Ai.Flags.HasFlag(AiFlags.CheckDue) || c.Sheet.Stats.Modified(Stat.Stamina) <= 0
                || !c.Ai.Flags.HasFlag(AiFlags.Fleeing) && battle.ActiveCounts.Enemies <= battle.EnemiesOnField >> 1;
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
    public void WhatABodyHoldsIs1Point0s()
    {
        var built = TestBattles.Plain(Set);
        var battle = built.Battle;
        var c = battle.Combatants.First(c => !c.Hostile && c.Sheet.Equipment.Weapon?.Item.Weapon is { Missile: null });
        c.Action = CombatAction.Flask;
        c.EquipVisuals(battle.Rules);
        Assert.Equal(new HeldModel(Flask, Locators[Combatant.HandSlot]), c.Held[Combatant.HandSlot]);
        c.HoldNotes(battle.Visuals);
        Assert.Equal(new HeldModel(Notes, Locators[Combatant.NotesSlot], NotesRaise), c.Held[Combatant.NotesSlot]);
        c.DropNotes();
        Assert.Null(c.Held[Combatant.NotesSlot]);
    }
}
