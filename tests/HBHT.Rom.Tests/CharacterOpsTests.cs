using System.Text.Json;
using HBHT.Core;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The <c>character.*</c> ops and Lua's <c>character</c> table (docs/systems/lua.md#characters, docs/systems/events.md#inside-a-battle) and
/// <c>battle.interrupt</c> with <c>battle.ending</c>, as a mod of hand-written triggers and Lua uses them over NA 1.0's base, on story save
/// A's party and the rats' battle (<see cref="TestBattles"/>). The mod has a skill and a spell of its own.
/// </summary>
public sealed class CharacterOpsTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static readonly RecordId Rat = TestBattles.Rat, Lore = RecordId.Parse("sage:skill/lore"), Spark = RecordId.Parse("sage:spell/spark"),
        Done = RecordId.Parse("sage:flag/done");

    /// <summary>The event the tests fire by hand, outside a battle: one nothing in the base is on with no subject.</summary>
    private const string Outside = "cinematic.ended";

    private PluginSet Load(string triggers, string? lua = null, bool clean = true)
    {
        var b = fixture.Data.Set;
        var spark = b.Get<SpellRecord>(RecordId.Hex(RecordTypes.Spell, 0x0303)) with { Id = Spark, Name = "Spark" };
        var lore = new SkillRecord(Lore, "Lore", "Knowing things.", TrainingCost: 500, BaseCap: 10, Cap: 15, Starts: 2);
        var mod = _temp.Add("sage", ["aidyn"], ("spells.json", $"[{JsonSerializer.Serialize(spark, PluginJson.Options)}]"),
            ("skills.json", $"[{JsonSerializer.Serialize(lore, PluginJson.Options)}]"),
            ("records.json", $$"""[{ "id": "{{Done}}" }, {{triggers}}]"""));
        if (lua is not null)
            TempPlugins.Lua(mod, "sage.lua", lua);
        var set = PluginSet.Load([fixture.Data.Dir, mod]);
        if (clean)
        {
            var report = set.ValidateHeld(unread: false);
            Assert.True(report.IsClean, report.Describe());
        }
        return set;
    }

    /// <summary>A trigger on <paramref name="on"/> calling <c>probe</c>, which reads the rat and Alaron and may write him and the flag.</summary>
    private static string Probe(string on, string condition = "") => $$"""
        { "id": "sage:trigger/probe", "on": "{{on}}", {{condition}}
          "do": [{ "op": "lua", "file": "sage:sage.lua", "handler": "probe", "reads": ["{{Rat}}"], "writes": ["{{Ids.Alaron}}", "{{Done}}"] }] }
        """;

    private static List<string> Fire(GameState game)
    {
        var said = new List<string>();
        game.Lua.Output = said.Add;
        game.Triggers.Fire(game, Outside, null, said.Add);
        said.AddRange(game.Lua.Problems);
        return said;
    }

    private static void ToTheEnd(TestBattles.Built built)
    {
        var zone = TestBattles.Zone(built);
        for (var i = 0; i < 20_000 && !built.Battle.Over; i++)
            built.Battle.Tick(zone);
        Assert.True(built.Battle.Over);
    }

    [Fact]
    public void ATriggerRaisesTheLeaderAndANamedMemberOutsideABattleAndPassesOverOneWhoIsntInTheParty()
    {
        var rheda = StorySaves.Game(fixture.Data.Set, 'A').Party.Slots[1]!.Entity;
        var set = Load($$"""
            { "id": "sage:trigger/teach", "on": "{{Outside}}", "do": [
              { "op": "character.raiseSkill", "skill": "{{Lore}}", "by": 3 },
              { "op": "character.raiseSpell", "entity": "{{rheda}}", "spell": "{{Spark}}", "to": 4 },
              { "op": "character.raiseStat", "entity": "{{rheda}}", "stat": "aidyn:stat/0", "by": 1 },
              { "op": "character.raiseProtection", "entity": "{{Rat}}", "by": 1 },
              { "op": "character.raiseProtection", "by": 2 }] }
            """);
        var game = StorySaves.Game(set, 'A');
        var (leader, member) = (game.Party.Leader!, game.Party.Get(rheda)!);
        var (protection, wits) = (leader.Protection, member.Stats.Trained(Stat.Intelligence));
        Assert.Empty(Fire(game));
        Assert.Equal((5, protection + 2), (leader.Skills.Base(SkillId.Of(Lore)), leader.Protection));
        Assert.Equal((4, wits + 1), (member.FindSpell(Spark)!.Level, member.Stats.Trained(Stat.Intelligence)));
        Assert.Null(leader.FindSpell(Spark));
    }

    [Fact]
    public void AScriptsEffectTeachesTheLeaderByAnOpAndByLua()
    {
        var set = Load(Probe(Outside), "function probe(e) character.raiseSpell('aidyn:entity/0x023F', 'sage:spell/spark', 2) end");
        var game = StorySaves.Game(set, 'A');
        var script = new ScriptRecord(Ids.Script(0x7000), 1, ScriptMode.Conversation, [
            new ScriptNode(0, ScriptNodeKind.Line, "Watch.", Effect: new ScriptOp.CharacterRaiseSpell(Spark) { By = 1 }, Links: [1]),
            new ScriptNode(1, ScriptNodeKind.Line, "Again.", Effect: new ScriptOp.Lua("sage:sage.lua", "probe") { Writes = [Ids.Alaron] }),
        ]);
        var runner = game.RunScript(script, new Quiet());
        runner.Start();
        runner.Continue();
        Assert.Equal(1, game.Party.Leader!.FindSpell(Spark)!.Level);
        runner.Continue();
        Assert.Equal(3, game.Party.Leader!.FindSpell(Spark)!.Level);
        Assert.Empty(game.Lua.Problems);
    }

    private sealed class Quiet : IScriptHost
    {
        public void Cue(ScriptCue cue)
        {
        }
    }

    [Fact]
    public void AHandlerWalksAMembersSkillsAndSpellsAModsAmongThemAndReadsItsOwnRaises()
    {
        var set = Load(Probe(Outside), """
            local A = 'aidyn:entity/0x023F'
            local function has(list, id)
              for i, v in ipairs(list) do if v == id then return i end end
            end
            function probe(e)
              print(character.isPresent(A), character.isPresent('aidyn:entity/0x026E'))
              print(#character.skills(A), has(character.skills(A), 'sage:skill/lore'), character.skill(A, 'sage:skill/lore'))
              print(character.stat(A, 'aidyn:stat/4'), character.baseStat(A, 'aidyn:stat/4'))
              print(character.baseSkill(A, 'aidyn:weaponskill/0'), character.skill(A, 'aidyn:weaponskill/0'))
              print(#character.spells(A), character.spell(A, 'sage:spell/spark'), has(character.spells(A), 'sage:spell/spark'))
              local hp, most = character.hp(A), character.maxHp(A)
              character.raiseSpell(A, 'sage:spell/spark', 3)
              character.raiseSkill(A, 'sage:skill/lore', 0)
              character.raiseSkill(A, 'sage:skill/lore', 200)
              character.raiseProtection(A, 2)
              character.raiseStat(A, 'aidyn:stat/4', 2)
              character.raiseStat(A, 'aidyn:stat/5', 1)
              print(#character.spells(A), character.spell(A, 'sage:spell/spark'), has(character.spells(A), 'sage:spell/spark'))
              print(character.baseSkill(A, 'sage:skill/lore'), character.hp(A) - hp, character.maxHp(A) - most)
              print(character.stat(A, 'aidyn:stat/4'), character.baseStat(A, 'aidyn:stat/4'))
            end
            """);
        var game = StorySaves.Game(set, 'A');
        var alaron = game.Party.Get(Ids.Alaron)!;
        // A wound and a ring: the modified and the base apart.
        alaron.Stats.ChangeCurrent(Stat.Strength, -3);
        Assert.False(alaron.Skills.CanLearn(SkillId.WeaponSkill(0)));
        var (strength, known) = (alaron.Stats.Base(Stat.Strength), alaron.Spells.Count);
        var learnable = alaron.Rules.SkillIds.Where(alaron.Skills.CanLearn).ToList();
        var (modified, room) = (alaron.Stats.Modified(Stat.Strength), alaron.Rules[Stat.Strength].BaseCap - alaron.Stats.Trained(Stat.Strength));
        var up = Math.Min(2, room);
        Assert.Equal(
        [
            "true\tfalse",
            $"{learnable.Count}\t{learnable.IndexOf(SkillId.Of(Lore)) + 1}\t2",
            $"{modified}\t{strength}",
            "nil\t0",
            $"{known}\t0",
            $"{known + 1}\t3\t{known + 1}",
            "10\t1\t1",
            $"{modified + up}\t{strength + up}",
        ], Fire(game));
        // And the sheet has them, as the handler read them.
        Assert.Equal((3, 10, strength + up), (alaron.FindSpell(Spark)!.Level, alaron.Skills.Base(SkillId.Of(Lore)), alaron.Stats.Base(Stat.Strength)));
    }

    [Theory]
    [InlineData("character.stat('aidyn:entity/0x0099', 'aidyn:stat/0')", "aidyn:entity/0x0099 isn't among the lua op's reads or writes")]
    [InlineData("character.hp('aidyn:entity/0x026E')", "aidyn:entity/0x026E isn't in the party; character.isPresent asks whether one is")]
    [InlineData("character.raiseProtection('aidyn:entity/0x026E', 1)", "aidyn:entity/0x026E isn't among the lua op's writes")]
    [InlineData("character.skill('aidyn:entity/0x023F', 'sage:skill/lor')", "no plugin has sage:skill/lor")]
    [InlineData("character.skill('aidyn:entity/0x023F', 'aidyn:stat/0')", "bad argument #2 to 'character.skill' (a skill's ID expected, got aidyn:stat/0)")]
    [InlineData("character.raiseSkill('aidyn:entity/0x023F', 'sage:skill/lore', 1.5)", "a whole number expected, got 1.5")]
    [InlineData("character.raiseSkill('aidyn:entity/0x023F', 'sage:skill/lore', -1)", "bad argument #3 to 'character.raiseSkill' (how much to raise by, from 0 to 255, expected, got -1)")]
    [InlineData("character.raiseStat('aidyn:entity/0x023F', 'aidyn:stat/6', 1)", "a member's Level follows their experience")]
    [InlineData("battle.interrupt()", "battle.interrupt runs only on round.ending and combatant.touching and aura.overwhelming")]
    public void AHandlersMistakeIsAnErrorAndChangesNothing(string body, string message)
    {
        var set = Load(Probe(Outside), $"function probe(e) character.raiseProtection('aidyn:entity/0x023F', 1) {body} end");
        var game = StorySaves.Game(set, 'A');
        var was = game.Party.Leader!.Protection;
        Assert.Contains(message, Assert.Single(Fire(game)), StringComparison.Ordinal);
        Assert.Equal(was, game.Party.Leader!.Protection);
    }

    [Fact]
    public void InsideABattleAHandlerReadsTheCombatantTheEventIsAboutAndRaisesNoOne()
    {
        var set = Load(Probe(BattleEvents.CombatantDied, $"\"subject\": \"{Rat}\","), """
            function probe(e)
              print(character.hp('aidyn:entity/0x026E'), character.maxHp('aidyn:entity/0x026E') > 0, character.hp('aidyn:entity/0x023F') > 0)
              if character.spell('aidyn:entity/0x023F', 'sage:spell/spark') == 0 then character.raiseSpell('aidyn:entity/0x023F', 'sage:spell/spark', 1) end
            end
            """);
        var built = TestBattles.Plain(set);
        var said = new List<string>();
        built.Game.Lua.Output = said.Add;
        TestBattles.Turn(built, TestBattles.Zone(built), _ => true);
        Assert.True(built.Battle.ForceWin());
        // One event for each rat, the rest of them still standing or fallen: the one read is the one that died.
        Assert.Equal(built.Battle.Combatants.Count(c => c.Entity == Rat), said.Count);
        Assert.True(said.Count > 1);
        Assert.All(said, s => Assert.Equal("0\ttrue\ttrue", s));
        Assert.Contains("character.raiseSpell runs inside a battle only on combatant.joining and battle.ending, where nothing plays with the sheet, not on combatant.died",
            Assert.Single(built.Game.Lua.Problems), StringComparison.Ordinal);
        Assert.Null(built.Game.Party.Get(Ids.Alaron)!.FindSpell(Spark));
    }

    [Fact]
    public void AJoiningEnemyIsRaisedInAnythingAndOnlyIt()
    {
        var set = Load($$"""
            { "id": "sage:trigger/join", "on": "combatant.joining", "subject": "{{Rat}}", "do": [
              { "op": "character.raiseStat", "entity": "{{Rat}}", "stat": "aidyn:stat/6", "by": 2 },
              { "op": "character.raiseSkill", "skill": "{{Lore}}", "to": 6 },
              { "op": "character.raiseSpell", "spell": "{{Spark}}", "by": 1 },
              { "op": "character.raiseProtection", "by": 7 },
              { "op": "character.raiseProtection", "entity": "{{Ids.Alaron}}", "by": 7 }] }
            """);
        var plain = TestBattles.Plain(fixture.Data.Set).Battle.Combatants.First(c => c.Entity == Rat).Sheet;
        var built = TestBattles.Plain(set);
        var rat = built.Battle.Combatants.First(c => c.Entity == Rat).Sheet;
        Assert.Equal((plain.Level + 2, plain.MaxHp + 2, plain.Protection + 7), (rat.Level, rat.MaxHp, rat.Protection));
        Assert.Equal((6, 1), (rat.Skills.Base(SkillId.Of(Lore)), rat.FindSpell(Spark)!.Level));
        Assert.Contains(built.Battle.Problems, p => p.Contains($"raises only the enemy joining, {Rat}, not {Ids.Alaron}", StringComparison.Ordinal));
        Assert.Equal(StorySaves.Game(set, 'A').Party.Leader!.Protection, built.Game.Party.Leader!.Protection);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABattleEndedByATriggerLeavesWithNothingWonAndIsToldSo(bool held)
    {
        var how = held ? """, "text": "The rats lose interest.", "frames": 10""" : "";
        var set = Load($$"""
            { "id": "sage:trigger/end", "on": "round.ending", "do": [{ "op": "battle.interrupt"{{how}} }] },
            { "id": "sage:trigger/learn", "on": "battle.ending", "if": [{ "op": "check.outcome", "outcome": "Interrupted" }],
              "do": [{ "op": "character.raiseSpell", "spell": "{{Spark}}", "by": 1 }, { "op": "flag.set", "flag": "{{Done}}" }] }
            """);
        var built = TestBattles.Plain(set);
        var battle = built.Battle;
        var gold = built.Game.Party.Gold;
        Assert.True(battle.EndRound());
        Assert.Equal(held ? CombatState.EndHold : CombatState.EndNow, battle.State);
        if (held)
            Assert.Equal("The rats lose interest.", battle.Lines.Shown);
        Assert.Null(built.Game.Party.Leader!.FindSpell(Spark));
        ToTheEnd(built);
        Assert.Equal((BattleOutcome.Interrupted, gold, null), (battle.Outcome, built.Game.Party.Gold, battle.Spoils));
        Assert.Equal(1, built.Game.Party.Leader!.FindSpell(Spark)!.Level);
        Assert.True(built.Game.Flags.IsSet(Done));
        Assert.Empty(battle.Problems);
    }

    [Fact]
    public void BattleEndingIsFiredOnceHoweverABattleEndsWithItsCombatantsThere()
    {
        var set = Load(Probe(BattleEvents.Ending), """
            function probe(e)
              print(e.outcome, character.isPresent('aidyn:entity/0x026E'), flag.isSet('sage:flag/done'))
              flag.set('sage:flag/done')
            end
            """);
        List<string> Play(Action<TestBattles.Built> end)
        {
            var built = TestBattles.Plain(set);
            var said = new List<string>();
            built.Game.Lua.Output = said.Add;
            TestBattles.Turn(built, TestBattles.Zone(built), _ => true);
            end(built);
            ToTheEnd(built);
            Assert.Empty(built.Game.Lua.Problems);
            return said;
        }
        Assert.Equal(["Won\tfalse\tfalse"], Play(b => Assert.True(b.Battle.ForceWin())));
        Assert.Equal(["Fled\ttrue\tfalse"], Play(b =>
        {
            Assert.True(b.Battle.Pause());
            b.Battle.Unpause(flee: true);
        }));
        Assert.Equal(["Lost\ttrue\tfalse"], Play(b =>
        {
            b.Battle.Collapse();
            Assert.True(b.Battle.Skip());
        }));
    }

    [Fact]
    public void WhatARaiseOrAnInterruptionCantBeIsTheModsProblem()
    {
        var set = Load($$"""
            { "id": "sage:trigger/a", "on": "round.ended", "do": [{ "op": "character.raiseProtection", "by": 1 }, { "op": "battle.interrupt" }] },
            { "id": "sage:trigger/b", "on": "battle.ended", "do": [{ "op": "character.raiseProtection" }, { "op": "character.raiseProtection", "by": 1, "to": 2 },
              { "op": "character.raiseProtection", "by": 0 }, { "op": "character.raiseStat", "stat": "aidyn:stat/6", "by": 1 }] },
            { "id": "sage:trigger/c", "on": "round.ending", "do": [{ "op": "battle.interrupt", "text": "Never seen" }, { "op": "battle.interrupt", "frames": -1 }] }
            """, clean: false);
        Assert.Equal(
        [
            ("sage:trigger/a", "do[0]", "character.raiseProtection runs inside a battle only on combatant.joining and battle.ending, where nothing plays with the sheet, not on round.ended."),
            ("sage:trigger/a", "do[1]", "battle.interrupt runs only on round.ending and combatant.touching and aura.overwhelming, where the battle can still do as it says, not on round.ended."),
            ("sage:trigger/b", "do[0]", "character.raiseProtection needs a by or a to, and not both."),
            ("sage:trigger/b", "do[1]", "character.raiseProtection needs a by or a to, and not both."),
            ("sage:trigger/b", "do[2]", "character.raiseProtection raises by, or to, 1 to 255."),
            ("sage:trigger/b", "do[3]", "A member's Level follows their experience, so party.addExperience raises it; character.raiseStat raises only a joining enemy's."),
            ("sage:trigger/c", "do[0]", "With no frames the battle leaves at once, so its text would never be seen."),
            ("sage:trigger/c", "do[1]", "A battle holds its field 0 frames or more."),
        ], set.ValidateHeld(unread: false).Problems.Select(p => (p.Record.ToString(), p.Path, p.Message)).OrderBy(p => p.Item1, StringComparer.Ordinal)
            .ThenBy(p => p.Path, StringComparer.Ordinal));
    }
}
