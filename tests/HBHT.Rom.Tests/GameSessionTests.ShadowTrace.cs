using System.Globalization;
using System.Text;
using HBHT.Core;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The Shadow's battles played whole through a session, tick for tick, down each of their ways: script <c>0x046E</c>'s, the Shadow alone,
/// with the party skipping its turns, without the Horn of Kynon (its aura, and its body reaching Alaron's) and with it (its quickness,
/// its walk at Alaron and the merge); in arena 1, where it doesn't reach him and vanishes at the fifth round's end; with the party so
/// hurt that the aura would fell one of them; with a party of three played by the AI; and Overworld B15's npc, the Shadow and four
/// Zombies under flag 1004, the party of three played by the AI, without the Horn and with it. Each way's trace (the battle's
/// state, its log, every combatant with its field, the streams, the clock and weather, and after it the flags, the leader's sheet and
/// where trek comes back) is what a change to how the Shadow is carried must leave as it was. With <c>HBHT_SHADOW_TRACE</c> naming a
/// folder, each trace is written there the first time and compared with what's there after.
/// </summary>
public sealed partial class GameSessionTests
{
    public enum ShadowWay { Vanishing, Merging, Overwhelmed, OverwhelmedWithHorn, Zombies, ZombiesWithHorn, Party, PartyWithHorn, Waiting }

    [Theory]
    [InlineData(ShadowWay.Vanishing)]
    [InlineData(ShadowWay.Merging)]
    [InlineData(ShadowWay.Overwhelmed)]
    [InlineData(ShadowWay.OverwhelmedWithHorn)]
    [InlineData(ShadowWay.Zombies)]
    [InlineData(ShadowWay.ZombiesWithHorn)]
    [InlineData(ShadowWay.Party)]
    [InlineData(ShadowWay.PartyWithHorn)]
    [InlineData(ShadowWay.Waiting)]
    public void TheShadowPlaysAsItDidDownEachWay(ShadowWay way)
    {
        var (trace, battle) = PlayShadow(way);
        var horn = way is ShadowWay.Merging or ShadowWay.OverwhelmedWithHorn or ShadowWay.ZombiesWithHorn or ShadowWay.PartyWithHorn;
        // Without the Horn it vanishes; with it, it merges (or, with the Zombies, the party may fall first).
        if (way is ShadowWay.Zombies or ShadowWay.ZombiesWithHorn)
            Assert.Contains(battle.Outcome, (BattleOutcome[])[horn ? BattleOutcome.Merged : BattleOutcome.Vanished, BattleOutcome.Lost]);
        else
            Assert.Equal(horn ? BattleOutcome.Merged : BattleOutcome.Vanished, battle.Outcome);

        if (Environment.GetEnvironmentVariable("HBHT_SHADOW_TRACE") is not { Length: > 0 } dir)
            return;
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"shadow-{way}.txt");
        if (!File.Exists(path))
        {
            File.WriteAllLines(path, trace);
            return;
        }
        var recorded = File.ReadAllLines(path);
        for (var i = 0; i < Math.Min(recorded.Length, trace.Count); i++)
            Assert.True(recorded[i] == trace[i], $"Line {i} differs.\nwas: {recorded[i]}\nnow: {trace[i]}");
        Assert.Equal(recorded.Length, trace.Count);
    }

    private (List<string> Trace, Battle Battle) PlayShadow(ShadowWay way)
    {
        var (session, _) = Start();
        var game = session.Game;
        var horn = way is ShadowWay.Merging or ShadowWay.OverwhelmedWithHorn or ShadowWay.ZombiesWithHorn or ShadowWay.PartyWithHorn;
        var zombies = way is ShadowWay.Zombies or ShadowWay.ZombiesWithHorn;
        var ai = zombies || way is ShadowWay.Party or ShadowWay.PartyWithHorn;
        if (horn)
            game.Party.Inventory.Add(Horn);
        if (ai)
        {
            // Two more members, the first the records name after Alaron, so the AI has a party to play.
            foreach (var member in Data.Set.All<EntityRecord>(RecordTypes.Entity).Where(e => e.Member is not null && e.Id != Ids.Alaron)
                         .OrderBy(e => e.Id.Key, StringComparer.Ordinal).Take(2))
                game.AddMember(member.Id);
        }
        if (way is ShadowWay.Overwhelmed or ShadowWay.OverwhelmedWithHorn)
        {
            foreach (var member in game.Party.Members)
                member.TakeDamage(member.Hp - 3);
        }
        var trace = new List<string> { $"start {Describe(game)} {DescribeSheet(game.Party.Slots[0]!)}" };
        var battle = zombies ? ZombieBattle(session) : way == ShadowWay.Waiting ? ScriptBattle(session, 0x046E, Battlefield.Chunk(1)) : ScriptBattle(session, 0x046E);
        trace.Add($"begun {DescribeShadow(battle)} {Describe(game)}");
        if (ai)
        {
            foreach (var member in battle.Combatants.Where(c => !c.Hostile))
                Assert.True(battle.PlayByAi(member));
        }
        var turns = 0;
        var tick = 0;
        while (!battle.Over)
        {
            Assert.True(++tick < 60_000, "The Shadow's battle never ended.");
            if (!ai && battle.Current is { Controlled: false } && battle.State == CombatState.Turn && !battle.Fade.Fading && battle.Lines.Hold is null)
            {
                turns++;
                Assert.True(battle.Skip());
                trace.Add($"{tick} turn {turns} {DescribeShadow(battle)}");
            }
            var step = Tick(session);
            trace.Add($"{tick} {step} {DescribeShadow(battle)} {Describe(game)}");
        }
        session.EndBattle();
        trace.Add($"ended {session.Mode} {battle.Outcome} {Describe(game)} {DescribeSheet(game.Party.Slots[0]!)}");
        trace.Add($"flags {string.Join(",", Data.Set.All<FlagRecord>(RecordTypes.Flag).Where(f => game.Flags.IsSet(f.Id)).Select(f => f.Id.Key))}");
        trace.Add($"memory {string.Join(",", game.Memory.Entries.Select(e => $"{e.Key} {e.Value} {e.Lifetime}"))}");
        for (var i = 0; i < 240 && session.Mode != GameMode.Title; i++)
        {
            session.Cinematic?.Player.Skip();
            var step = Tick(session);
            if (step == SessionStep.CutSceneCued)
                session.BeginCutScene();
            trace.Add($"after {i} {step} {session.Mode} {Describe(game)}");
        }
        if (session.Mode == GameMode.Trek)
            trace.Add($"trek {session.Trek.Chunks.MapSet.Id} {V(session.Trek.Player.Sphere.Position)} {V(session.Trek.Player.Heading)}");
        return (trace, battle);
    }

    /// <summary>Overworld B15's npc 10 (script <c>0x0406</c>, flag 1004): the Shadow and four Zombies, begun and faded in.</summary>
    private Battle ZombieBattle(GameSession session)
    {
        var (id, _, npc) = Data.Of<NpcObject>().First(p => p.Map.Id == Ids.Chunk(0, "B15") && p.Object.Index == 10);
        var dialogue = Data.Set.Get<ScriptRecord>(npc.Script);
        var arena = dialogue.Nodes.SelectMany(n => n.Ops).OfType<ScriptOp.BattleArena>().FirstOrDefault()?.Arena ?? Battlefield.Chunk(1);
        var (place, terrain) = session.Trek.Here();
        var setup = BattleSetup.WithParty(BattleSource.Script, id, npc, place, terrain, ambush: false) with { Arena = arena };
        Assert.Equal(RecordId.Decimal(RecordTypes.Flag, 1004), setup.EncounterFlag);
        session.CueBattle(setup);
        var step = SessionStep.Trek;
        for (var i = 0; i < 200 && step != SessionStep.BattleCued; i++)
            step = Tick(session);
        session.BeginBattle();
        return session.Battle!;
    }

    /// <summary>The battle as <see cref="Describe(Battle)"/> has it, and each combatant's field and Dexterity, and the log's queued line.</summary>
    private static string DescribeShadow(Battle battle)
    {
        var b = new StringBuilder(Describe(battle));
        b.Append(CultureInfo.InvariantCulture, $" q'{battle.Lines.Queued}'");
        foreach (var c in battle.Combatants)
            b.Append(CultureInfo.InvariantCulture, $" <{c.Slot} f{c.Radius} d{c.Sheet.Stats.Current(Stat.Dexterity)} {V(c.Cell)} {c.Active}>");
        return b.ToString();
    }

    /// <summary>A sheet's stats, protection, skills and spells: what the merge raises.</summary>
    private static string DescribeSheet(Character c)
    {
        var b = new StringBuilder();
        foreach (var stat in new[] { Stat.Intelligence, Stat.Willpower, Stat.Dexterity, Stat.Endurance, Stat.Strength, Stat.Stamina })
            b.Append(CultureInfo.InvariantCulture, $" {stat}{c.Stats.Base(stat)}/{c.Stats.Current(stat)}/{c.Stats.Modified(stat)}");
        b.Append(CultureInfo.InvariantCulture, $" prot{c.Protection}");
        foreach (var skill in c.Rules.SkillIds)
            b.Append(CultureInfo.InvariantCulture, $" {skill}{c.Skills.RawBase(skill)}/{c.Skills.Modified(skill)}");
        foreach (var spell in c.Spells)
            b.Append(CultureInfo.InvariantCulture, $" {spell.Spell.Id.Key}@{spell.Level}");
        return b.ToString();
    }
}
