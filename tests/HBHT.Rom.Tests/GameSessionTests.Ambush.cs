using System.Globalization;
using System.Text;
using HBHT.Core;
using HBHT.Core.Combat;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The Goblin Ambush played whole through a session, tick for tick, down each of its ways: the party skipping its turns until Alaron keels
/// over and the loss is spared, the party falling at once so the leader's death loses it, and the enemies routed for a win. Each way's trace (the battle's state, its log, every combatant, the
/// streams, the clock and weather, and after it the flags, the party and where trek comes back) is what a change to how the ambush is
/// carried must leave as it was. With <c>HBHT_AMBUSH_TRACE</c> naming a folder, each trace is written there the first time and compared
/// with what's there after.
/// </summary>
public sealed partial class GameSessionTests
{
    public enum AmbushWay { Skipping, Collapsing, Winning }

    [Theory]
    [InlineData(AmbushWay.Skipping)]
    [InlineData(AmbushWay.Collapsing)]
    [InlineData(AmbushWay.Winning)]
    public void TheGoblinAmbushPlaysAsItDidDownEachWay(AmbushWay way)
    {
        var (trace, battle, session) = PlayAmbush(way);
        Assert.Equal(way == AmbushWay.Winning ? BattleOutcome.Won : BattleOutcome.Spared, battle.Outcome);
        if (way == AmbushWay.Winning)
            Assert.DoesNotContain(battle.CombatText(Battle.Victorious), battle.Log);
        // The party falling locks the spared line under Alaron; the leader's death writes no line.
        Assert.Equal(way == AmbushWay.Skipping, battle.Lines.Locked);
        Assert.NotNull(session);

        if (Environment.GetEnvironmentVariable("HBHT_AMBUSH_TRACE") is not { Length: > 0 } dir)
            return;
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"goblin-ambush-{way}.txt");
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

    private (List<string> Trace, Battle Battle, GameSession Session) PlayAmbush(AmbushWay way)
    {
        var (session, _) = Start();
        var game = session.Game;
        // Hurt, so that the heal as the battle begins shows.
        game.Party.Slots[0]!.TakeDamage(20);
        var trace = new List<string> { $"start {Describe(game)}" };
        var battle = ScriptBattle(session, 0x0365);
        trace.Add($"begun {Describe(battle)} {Describe(game)}");
        var turns = 0;
        var cheated = false;
        var tick = 0;
        while (!battle.Over)
        {
            Assert.True(++tick < 50_000, "The ambush never ended.");
            // The debug keys, as the first turn begins: every enemy falls, or the whole party.
            if (way != AmbushWay.Skipping && !cheated && battle.State != CombatState.Intro && !battle.Fade.Fading)
            {
                if (way == AmbushWay.Winning)
                    battle.Rout();
                else
                    battle.Collapse();
                cheated = true;
                trace.Add($"{tick} cheat {Describe(battle)}");
            }
            if (battle.Current is { Controlled: false } && battle.State == CombatState.Turn && !battle.Fade.Fading && battle.Lines.Hold is null)
            {
                turns++;
                Assert.True(battle.Skip());
                trace.Add($"{tick} turn {turns} {Describe(battle)}");
            }
            var step = Tick(session);
            trace.Add($"{tick} {step} {Describe(battle)} {Describe(game)}");
        }
        session.EndBattle();
        trace.Add($"ended {session.Mode} {battle.Outcome} {Describe(game)}");
        trace.Add($"flags {string.Join(",", Data.Set.All<FlagRecord>(RecordTypes.Flag).Where(f => game.Flags.IsSet(f.Id)).Select(f => f.Id.Key))}");
        trace.Add($"memory {string.Join(",", game.Memory.Entries.Select(e => $"{e.Key} {e.Value} {e.Lifetime}"))}");
        if (way != AmbushWay.Winning)
        {
            trace.Add($"trek {session.Trek.Chunks.MapSet.Id} {V(session.Trek.Player.Sphere.Position)} {V(session.Trek.Player.Heading)}");
            for (var i = 0; i < 240; i++)
            {
                var step = Tick(session);
                if (step == SessionStep.CutSceneCued)
                    session.BeginCutScene();
                trace.Add($"after {i} {step} {session.Mode} {Describe(game)}");
            }
        }
        return (trace, battle, session);
    }

    private static string Describe(Battle battle)
    {
        var b = new StringBuilder();
        b.Append(CultureInfo.InvariantCulture, $"{battle.State} r{battle.Round} c{battle.Current?.Slot} k{battle.KeelOverHits} o{battle.Outcome}");
        b.Append(CultureInfo.InvariantCulture, $" fade {battle.Fade.Mode}/{battle.Fade.Brightness:R} flee {battle.CanFlee}");
        b.Append(CultureInfo.InvariantCulture, $" log {battle.Log.Count}:'{battle.Lines.Text}' lock {battle.Lines.Locked}/{battle.Lines.LockedPortrait} gui {battle.Gui.LogPortrait}");
        foreach (var c in battle.Combatants)
            b.Append(CultureInfo.InvariantCulture,
                $" [{c.Slot} {c.Entity.Key} {c.Sheet.Hp}/{c.Sheet.MaxHp} str{c.Sheet.Stats.Current(Core.Characters.Stat.Strength)} {V(c.Body.Sphere.Position)} {V(c.Body.Heading)} {c.Body.Request} {c.Flags} {c.Gone} {c.Freed} {c.Sheet.Effects.Count}]");
        return b.ToString();
    }

    private static string Describe(GameState game)
    {
        var r = game.Random;
        var leader = game.Party.Slots[0];
        return string.Create(CultureInfo.InvariantCulture,
            $"| rng {r.Combat.Seed:X8} {r.Loot.Seed:X8} {r.World.Seed:X8} {r.Wander.Seed:X8} {r.Cosmetic.Seed:X8} {r.Twinkle.Seed:X8} {r.Animation.Seed:X8} {r.Sort.Seed:X8} {r.Lua.Seed:X8}"
            + $" | clock {game.Clock.Time} weather {game.Weather.Kind} {game.Weather.Precipitation} {game.Weather.Intensity:R} {game.Weather.Fog:R} {game.Weather.PartOfDay}"
            + $" | gold {game.Party.Gold} leader {leader?.Hp}/{leader?.MaxHp} str {leader?.Stats.Current(Core.Characters.Stat.Strength)}/{leader?.Stats.Modified(Core.Characters.Stat.Strength)}");
    }

    private static string V(System.Numerics.Vector3 v) => string.Create(CultureInfo.InvariantCulture, $"({v.X:R},{v.Y:R},{v.Z:R})");

    private static string V(System.Numerics.Vector2 v) => string.Create(CultureInfo.InvariantCulture, $"({v.X:R},{v.Y:R})");
}
