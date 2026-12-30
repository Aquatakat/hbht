using System.Numerics;
using HBHT.Core;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Items;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>The special battles, end to end on NA 1.0's data: Lugash's, Pochanargat's, the Goblin Ambush's and the Shadow's.</summary>
public sealed partial class GameSessionTests
{
    private static readonly RecordId Lugash = RecordId.Hex(RecordTypes.Entity, 0x0262), Pochanargat = RecordId.Hex(RecordTypes.Entity, 0x0224);

    /// <summary>A script's battle, as its cut-scene's end starts it (<see cref="BattleSetup.Scripted"/>), begun and faded in.</summary>
    private Battle ScriptBattle(GameSession session, int script, RecordId? inArena = null)
    {
        var dialogue = Data.Set.Get<ScriptRecord>(RecordId.Hex(RecordTypes.Script, script));
        var ops = dialogue.Nodes.SelectMany(n => n.Ops).ToList();
        var enemies = ops.OfType<ScriptOp.BattleAddEnemy>().Select(o => o.Entity).ToList();
        var arena = inArena ?? ops.OfType<ScriptOp.BattleArena>().First().Arena;
        var (place, terrain) = session.Trek.Here();
        var setup = BattleSetup.Scripted(enemies, arena, 0, 0, dialogue.Mode == ScriptMode.Cutscene, dialogue.Won, dialogue.BattleRules)
            with { Place = place, Terrain = terrain };
        session.CueBattle(setup);
        var step = SessionStep.Trek;
        for (var i = 0; i < 200 && step != SessionStep.BattleCued; i++)
            step = Tick(session);
        session.BeginBattle();
        return session.Battle!;
    }

    [Fact]
    public void LugashsCutScenesBattleMayBeFledAndBeatingHimSetsHisFlagButNotItsOwn()
    {
        var (session, _) = Start();
        var battle = ScriptBattle(session, 0x04D1);
        var lugash = Assert.Single(battle.Combatants, c => c.Entity == Lugash);

        // A cut-scene's battle can't be fled, but its encounter flag, 5250, has the last word; Lugash fights in the bosses' style.
        Assert.Equal(RecordId.Decimal(RecordTypes.Flag, 5250), battle.Setup.EncounterFlag);
        Assert.True(battle.CanFlee);
        Assert.Contains(lugash.Ai!.Style, (AiStyle[])[AiStyle.MeleeBoss, AiStyle.ArcherBoss]);

        // Won, his boss flag is set, and the encounter flag, derived, isn't.
        battle.Rout();
        battle.EndTurn(battle.Current!);
        Assert.Equal(CombatState.Victory, battle.State);
        Assert.Equal(SessionStep.CombatOver, TickUntil(session, SessionStep.CombatOver));
        Assert.True(session.Game.Flags.IsSet(RecordId.Decimal(RecordTypes.Flag, 533)));
        Assert.Equal(BattleOutcome.Won, battle.Outcome);
    }

    [Fact]
    public void LugashsSecondCutScenesBattleCantBeFled()
    {
        var (session, _) = Start();
        var battle = ScriptBattle(session, 0x04D6);
        Assert.Null(battle.Setup.EncounterFlag);
        Assert.False(battle.CanFlee);
    }

    [Fact]
    public void PochanargatNeverMovesCantBeFledAndBeatingHimSetsHisFlag()
    {
        var (session, _) = Start();
        var battle = ScriptBattle(session, 0x04FD);
        var pochanargat = Assert.Single(battle.Combatants, c => c.Entity == Pochanargat);
        Assert.Equal(0, pochanargat.Radius);
        Assert.False(battle.CanFlee);

        battle.Rout();
        battle.EndTurn(battle.Current!);
        Assert.Equal(SessionStep.CombatOver, TickUntil(session, SessionStep.CombatOver));
        Assert.True(session.Game.Flags.IsSet(RecordId.Decimal(RecordTypes.Flag, 3204)));
    }

    [Fact]
    public void TheDebugWinWaitsForAPlayersTurnThenWinsButNeverTheShadowsBattle()
    {
        var (session, host) = Start();
        var (battle, _, _) = RatBattle(session, host);
        for (var i = 0; i < 2000 && !(battle.State == CombatState.Turn && !battle.Fade.Fading && battle.Current is { Controlled: false }); i++)
        {
            Assert.False(battle.ForceWin());
            Tick(session);
        }
        Assert.True(battle.ForceWin());
        Assert.Equal(CombatState.Victory, battle.State);
        Assert.Equal(SessionStep.CombatOver, TickUntil(session, SessionStep.CombatOver));
        Assert.Equal(BattleOutcome.Won, battle.Outcome);

        var (shadows, _) = Start();
        var shadow = ScriptBattle(shadows, 0x046E);
        for (var i = 0; i < 600; i++)
        {
            Assert.False(shadow.ForceWin());
            Tick(shadows);
        }
        Assert.NotNull(shadow.Unbeatable);
    }

    private static readonly RecordId Horn = RecordId.Hex(RecordTypes.Item, 0x0D03), Merged = RecordId.Decimal(RecordTypes.Flag, 566);

    [Fact]
    public void TheGoblinAmbushHealsAlaronThenHoldsHimToOneAHitAndTheSecondKeelsHimOver()
    {
        var (session, _) = Start();
        var leader = session.Game.Party.Slots[0]!;
        leader.TakeDamage(20);
        var battle = ScriptBattle(session, 0x0365);
        Assert.Equal(RecordId.Decimal(RecordTypes.Flag, 978), battle.Setup.EncounterFlag);

        // Combat.Init heals the first member.
        Assert.Equal(leader.MaxHp, leader.Hp);
        var alaron = Assert.Single(battle.Combatants, c => c.Entity == Ids.Alaron);
        var goblin = battle.Combatants.First(c => c.Hostile);

        // The base plugin's triggers on blow.landing: a blow takes 1 and says so; nothing that misses counts.
        Assert.Equal(0, battle.BeforeLanding(goblin, alaron, 0, null));
        Assert.Equal(0, alaron.HitsTaken);
        Assert.Equal(1, battle.BeforeLanding(goblin, alaron, 7, null));
        Assert.Equal("Alaron loses 1 hit point", battle.Lines.Queued);
        Assert.Equal(1, alaron.HitsTaken);
        Assert.True(alaron.Active);

        // The second takes his Strength to 0: he can't act, and at the next turn's change the party has fallen, though he lives.
        Assert.Equal(1, battle.BeforeLanding(goblin, alaron, 3, null));
        Assert.Equal(0, leader.Stats.Modified(Stat.Strength));
        Assert.False(alaron.Active);
        Assert.True(alaron.KeelingOver);
        battle.EndTurn(battle.Current!);
        Assert.Equal(CombatState.DefeatWait, battle.State);
        Assert.False(leader.IsDead);
        Assert.True(battle.Lines.Locked);

        // Spared, the battle's end is the triggers' on battle.ended about flag 978 (Combat.Exit's branch): his Strength back, flag 47,
        // Alaron healed, and trek coming back in Oriana's hut, facing her.
        Assert.Equal(SessionStep.CombatOver, TickUntil(session, SessionStep.CombatOver));
        Assert.Equal(BattleOutcome.Spared, battle.Outcome);
        session.EndBattle();
        Assert.Equal(leader.Stats.RawBase(Stat.Strength), leader.Stats.Current(Stat.Strength));
        Assert.Equal(leader.MaxHp, leader.Hp);
        Assert.True(session.Game.Flags.IsSet(RecordId.Decimal(RecordTypes.Flag, 47)));
        Assert.Equal(GameMode.Trek, session.Mode);
        Assert.Equal(Ids.Chunk(6, "E03"), session.Trek.Here().Chunk);
        Assert.Equal(new Vector2(-1, 0), session.Trek.Player.Heading);
    }

    [Fact]
    public void ATriggerThatTakesOverAfterAWinWaitsForThePostBattleWindowsToClose()
    {
        var (session, host) = Start();
        var game = session.Game;
        var roog = RecordId.Decimal(RecordTypes.Cinematic, 2);
        game.UseTriggers(new Core.Events.Triggers([.. Data.Set.All<TriggerRecord>(RecordTypes.Trigger),
            new TriggerRecord(RecordId.Decimal(RecordTypes.Trigger, 9000), Core.Events.GameEvents.BattleEnded, null,
                [new ScriptOp.CheckOutcome(BattleOutcome.Won)], [new ScriptOp.CinematicPlay(roog)])]));
        var (battle, _, _) = RatBattle(session, host);
        battle.Rout();
        battle.EndTurn(battle.Current!);
        Assert.Equal(SessionStep.CombatOver, TickUntil(session, SessionStep.CombatOver));
        Assert.Equal(BattleOutcome.Won, battle.Outcome);

        session.EndBattle();
        Assert.Equal(GameMode.Menu, session.Mode);
        Assert.Null(session.Cinematic);
        session.MenuClosed(Core.Ui.PauseExit.Close);
        Assert.Equal(GameMode.Cinematic, session.Mode);
        Assert.Equal(roog, session.Cinematic!.Record.Id);
    }

    [Fact]
    public void WithTheHornTheShadowIsQuickAndReachingAlaronMergesThenItsCinematicPlaysAndTrekComesBack()
    {
        var (session, host) = Start();
        var game = session.Game;
        game.Party.Inventory.Add(Horn);
        var alaronSheet = game.Party.Slots[0]!;
        var (strength, stamina, protection) = (alaronSheet.Stats.Base(Stat.Strength), alaronSheet.Stats.Base(Stat.Stamina), alaronSheet.Protection);
        var shield = alaronSheet.Skills.RawBase(SkillId.Shield);
        var battle = ScriptBattle(session, 0x046E);
        var shadow = battle.Unbeatable!;
        var alaron = battle.Combatants.Single(c => c.Entity == Ids.Alaron);
        Assert.Equal(30, shadow.Sheet.Stats.Base(Stat.Dexterity));
        Assert.Equal(Ids.Alaron, shadow.Seeks);
        Assert.True(battle.CanFlee);
        Assert.True(battle.Barring([new TeleportEffect()]) is not null && battle.Barring([new HealEffect(1, 1)]) is not null);

        // Within 10 of it, Alaron's field is 1.
        Assert.True(battle.NearAura(alaron) && battle.NearAura(shadow));
        alaron.UpdateRadius(battle);
        Assert.Equal(1, alaron.Radius);

        // Its body reaching his: state 17, the boost, and the battle leaves for the cinematic.
        shadow.Body.Field = null;
        shadow.Body.Sphere.Position = alaron.Body.Sphere.Position + new Vector3(1, 0, 0);
        Tick(session);
        Assert.Equal(CombatState.EndNow, battle.State);
        Assert.Equal(SessionStep.CombatOver, TickUntil(session, SessionStep.CombatOver));
        Assert.Equal(BattleOutcome.Interrupted, battle.Outcome);
        Assert.True(game.Flags.IsSet(Merged));
        Assert.Equal((strength + 6, stamina + 10, protection + 5), (alaronSheet.Stats.Base(Stat.Strength), alaronSheet.Stats.Base(Stat.Stamina), alaronSheet.Protection));
        Assert.Equal((10, 10), (alaronSheet.Skills.Base(Skill.Stealth), alaronSheet.Skills.Base(Skill.Wizard)));
        // The Shadow's shield of 8 raises his, the original's turned-round test turned the right way.
        Assert.True(alaronSheet.Skills.RawBase(SkillId.Shield) > shield);
        Assert.All(Enumerable.Range(0x31C, 5), n => Assert.Equal(10, alaronSheet.FindSpell(RecordId.Hex(RecordTypes.Spell, n))!.Level));

        host.Transitions.Clear();
        session.EndBattle();
        Assert.Equal(GameMode.Cinematic, session.Mode);
        Assert.Equal(RecordId.Decimal(RecordTypes.Cinematic, 1), session.Cinematic!.Record.Id);
        Assert.False(game.Flags.IsSet(RecordId.Decimal(RecordTypes.Flag, 1004)));
        PlayOut(session);
        Assert.True(game.Flags.IsSet(RecordId.Decimal(RecordTypes.Flag, 569)));
        Assert.IsType<Transition.ResumeTrek>(host.Transitions.Last());
        Assert.Equal(GameMode.Trek, session.Mode);
    }

    /// <summary>
    /// What Alaron gains as the Shadow merges with him, the base plugin's Lua handler (<c>aidyn:shadow-merge.lua</c>, docs/systems/lua.md#the-base-plugin),
    /// against 1.0's numbers (<c>Combat.MergeShadow</c>, <c>0x800675C0</c>, docs/systems/combat.md#the-special-battles), the two sheets set so that
    /// each of its rules shows.
    /// </summary>
    [Fact]
    public void AlaronGainsTheMergesNumbersFromTheShadowsSheetAsItStands()
    {
        static RecordId Spell(int n) => RecordId.Hex(RecordTypes.Spell, n);
        static void Skilled(Character c, SkillId skill, int level)
        {
            c.Skills.Train(skill, level - c.Skills.Base(skill));
            Assert.Equal(level, c.Skills.Base(skill));
        }
        void Knows(Character c, int spell, int level)
        {
            if (c.FindSpell(Spell(spell)) is null)
                c.LearnSpell(Data.Set.Get<SpellRecord>(Spell(spell)));
            c.FindSpell(Spell(spell))!.Level = level;
        }

        var (session, _) = Start();
        var game = session.Game;
        game.Party.Inventory.Add(Horn);
        var his = game.Party.Slots[0]!;
        var battle = ScriptBattle(session, 0x046E);
        var its = battle.Unbeatable!.Sheet;
        // Below it, level with it, above it, and one it has none of as it stands, though its base is above his.
        Skilled(its, Skill.Mechanic, 7);
        Skilled(his, Skill.Mechanic, 3);
        Skilled(its, Skill.Merchant, 5);
        Skilled(his, Skill.Merchant, 5);
        Skilled(its, Skill.Ranger, 2);
        Skilled(his, Skill.Ranger, 9);
        Skilled(its, Skill.Thief, 6);
        its.Skills.Modify(Skill.Thief, -6);
        // The same of spells, with one he has at its most and one he doesn't know.
        foreach (var (spell, has, knows) in new[] { (0x031C, 6, 1), (0x031D, 4, 4), (0x031E, 3, 7), (0x031F, 10, 10), (0x0320, 8, 0) })
        {
            Knows(its, spell, has);
            if (knows > 0)
                Knows(his, spell, knows);
        }
        Assert.Null(his.FindSpell(Spell(0x0320)));
        Assert.Equal((8, 8), (its.Skills.Base(SkillId.Shield), its.Skills.Modified(SkillId.Shield)));
        Assert.InRange(his.Skills.Base(SkillId.Shield), 0, 7);
        var unlearnable = his.Rules.SkillIds.Where(s => !his.Skills.CanLearn(s)).ToList();
        Assert.NotEmpty(unlearnable);
        var others = his.Rules.SkillIds.Where(s => its.Skills.Modified(s) == 0).ToDictionary(s => s, his.Skills.RawBase);
        var (stats, protection) = (Stat.Original.Select(s => (his.Stats.Trained(s), his.Stats.RawBase(s))).ToList(), his.Protection);

        // Its aura about to fell him merges them too.
        var alaron = battle.Combatants.Single(c => c.Entity == Ids.Alaron);
        his.TakeDamage(his.Hp - 1);
        var lost = Stat.Original.Select(s => (his.Stats.Trained(s) - his.Stats.Current(s), his.Stats.Current(s) - his.Stats.RawModified(s))).ToList();
        alaron.Cell = battle.Unbeatable!.Cell;
        Assert.True(battle.EndRound());
        Assert.Equal(CombatState.EndNow, battle.State);
        // The battle has been asked to end, but he gains nothing before its last tick, when battle.ending is fired.
        Assert.Equal((protection, false), (his.Protection, game.Flags.IsSet(Merged)));
        Assert.Equal(SessionStep.CombatOver, Tick(session));

        // Intelligence, Willpower and Endurance +3, Strength +6, Stamina +10, in the trained and base values and, his wounds staying, the
        // current and modified.
        var by = new[] { 3, 3, 0, 3, 6, 10, 0 };
        Assert.Equal(stats.Select((s, i) => (s.Item1 + by[i], s.Item2 + by[i])), Stat.Original.Select(s => (his.Stats.Trained(s), his.Stats.RawBase(s))));
        Assert.Equal(lost, Stat.Original.Select(s => (his.Stats.Trained(s) - his.Stats.Current(s), his.Stats.Current(s) - his.Stats.RawModified(s))));
        Assert.Equal(protection + 5, his.Protection);
        // 3 to its 7, 5 up two, 9 up to the most; Stealth and Wizard to its 10; and the shield to its 8, 1.0's turned-round test turned the right way.
        Assert.Equal((7, 7, 10), (his.Skills.Base(Skill.Mechanic), his.Skills.Base(Skill.Merchant), his.Skills.Base(Skill.Ranger)));
        Assert.Equal((10, 10, 8), (his.Skills.Base(Skill.Stealth), his.Skills.Base(Skill.Wizard), his.Skills.Base(SkillId.Shield)));
        // Nothing of what it has none of as it stands, its Thief among them, nor of what he can never learn.
        Assert.Contains(Skill.Thief, others.Keys);
        Assert.All(others, s => Assert.Equal(s.Value, his.Skills.RawBase(s.Key)));
        Assert.All(unlearnable, s => Assert.False(his.Skills.CanLearn(s)));
        // 1 to its 6, 4 up two, 7 up two, 10 at the most, and the one he didn't know learnt at its 8.
        Assert.Equal([6, 6, 9, 10, 8], Enumerable.Range(0x031C, 5).Select(n => his.FindSpell(Spell(n))!.Level));
        Assert.True(game.Flags.IsSet(Merged));
        Assert.Empty(battle.Problems);
        Assert.Empty(game.Lua.Problems);
    }

    [Fact]
    public void WithoutTheHornTheShadowsAuraHurtsFourRoundsAndItVanishesAtTheFifth()
    {
        var (session, _) = Start();
        var game = session.Game;
        var battle = ScriptBattle(session, 0x046E);
        var shadow = battle.Unbeatable!;
        var alaron = battle.Combatants.Single(c => c.Entity == Ids.Alaron);
        Assert.Equal(1, shadow.Sheet.Stats.Base(Stat.Dexterity));
        Assert.Null(shadow.Seeks);

        // 8 from it: (10 − 8)² = 4 a round, the base plugin's triggers on round.ending.
        alaron.Cell = shadow.Cell + new Vector2(8, 0);
        for (var round = 1; round <= 4; round++)
        {
            var hp = alaron.Sheet.Hp;
            Assert.False(battle.EndRound());
            Assert.Equal(hp - 4, alaron.Sheet.Hp);
            Assert.Equal(round, shadow.AuraRounds);
            alaron.Cell = shadow.Cell + new Vector2(8, 0);
        }
        var before = alaron.Sheet.Hp;
        Assert.True(battle.EndRound());
        Assert.Equal(before, alaron.Sheet.Hp);
        Assert.Equal(CombatState.EndHold, battle.State);
        Assert.Equal("The Shadow dissipates", battle.Lines.Shown);

        // The line holds 56 frames, then the fade, and the battle leaves with nothing won.
        Assert.Equal(SessionStep.CombatOver, TickUntil(session, SessionStep.CombatOver));
        Assert.Equal(BattleOutcome.Interrupted, battle.Outcome);
        session.EndBattle();
        Assert.False(game.Flags.IsSet(Merged));
        Assert.Equal(GameMode.Trek, session.Mode);
    }

    [Fact]
    public void WithoutTheHornAnAuraThatWouldKillVanishesTheShadow()
    {
        var (session, _) = Start();
        var battle = ScriptBattle(session, 0x046E);
        var alaron = battle.Combatants.Single(c => c.Entity == Ids.Alaron);
        // 1 from it: (10 − 1)² = 81, more than his hit points, which it leaves as they are: aura.overwhelming, and the triggers vanish it.
        alaron.Cell = battle.Unbeatable!.Cell + new Vector2(1, 0);
        var hp = alaron.Sheet.Hp;
        Assert.True(hp <= 81);
        Assert.True(battle.EndRound());
        Assert.Equal((CombatState.EndHold, hp), (battle.State, alaron.Sheet.Hp));
    }

    [Fact]
    public void PotionsHealNothingAndTheHealerIsRefusedWhileTheShadowIsInTheBattle()
    {
        var (session, _) = Start();
        var game = session.Game;
        var potion = Data.Set.All<ItemRecord>(RecordTypes.Item).First(i => i.Name == "Healing Potion").Id;
        game.Party.Inventory.Add(potion, 2);
        var battle = ScriptBattle(session, 0x046E);
        var alaron = battle.Combatants.Single(c => c.Entity == Ids.Alaron);
        alaron.Sheet.TakeDamage(10);
        var hp = alaron.Sheet.Hp;
        var draws = game.Random.Combat.Seed;
        Assert.Equal(DrinkResult.Drunk, Potions.Drink(game.Party, alaron.Sheet, game.Party.Inventory.Catalog[potion], game.Random.Combat, alaron, battle));
        Assert.Equal((hp, draws), (alaron.Sheet.Hp, game.Random.Combat.Seed));

        var layOnHands = new SkillActionChoice(Skill.Healer,
            Data.Set.Get<SkillRecord>(RecordId.Decimal(RecordTypes.Skill, 2))!.Actions!.Single(a => a.Key == "layOnHands"));
        Assert.Equal(HealOutcome.Barred, SkillActions.Use(game.Party, alaron.Sheet, layOnHands, alaron.Sheet, game.Random.Combat, barred: true,
            on: (alaron, alaron, battle)).Outcome);

        // The Healer's turn says why, rather than 1.0's "fails to perform healing" over it (the user's choice).
        alaron.SkillAction = layOnHands;
        Assert.Equal(0, battle.ResolveHealer(alaron, alaron));
        Assert.Equal((hp, "The Shadow's presence prevents all healing."), (alaron.Sheet.Hp, battle.Lines.Shown));
        Assert.Equal(battle.Lines.Shown, battle.Lines.Queued);
    }
}
