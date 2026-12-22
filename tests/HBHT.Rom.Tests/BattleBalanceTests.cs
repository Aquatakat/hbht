using System.Text.Json;
using HBHT.Core;
using HBHT.Core.Balance;
using HBHT.Core.Combat;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Rom.Tests;

/// <summary>
/// The battle balance tool over the real data (docs/systems/battle-balance.md): the story pak's party against a few enemies, as a fight set
/// of its own, so the tests need no run of the bot's.
/// </summary>
public class BattleBalanceTests(Na10Import import)
{
    private static readonly RecordId Goblin = RecordId.Hex(RecordTypes.Entity, 0x0215);

    private static FightSetup Against(RecordId enemy, int count, int arena = 3) => new(BattleSource.Wanderer, null, null, null,
        [new PartyEnemy(enemy, count, count)], Battlefield.Chunk(arena), Ambush: false, CutScene: false, EncounterFlag: null, Approach: 0, Pace: 2,
        count, count, null);

    private static SaveGame Party(PluginSet set) => SaveFile.Parse(SaveFile.Serialize(StorySaves.Game(set, 'A').Save()), set);

    /// <summary>All of a battle's end that its rules or its draws could have changed.</summary>
    private static string StateOf(Battle battle)
    {
        var random = battle.Game.Random;
        return string.Join('\n', battle.Combatants.Select(c =>
                $"{c.Slot} {c.Entity} {c.Sheet.Hp} {c.Flags} {c.Cell} {c.Body.Sphere.Position} {c.Facing} {c.Moves} {c.Sheet.TotalExp}"))
            + $"\n{battle.Round} {battle.Outcome} {random.Combat.Seed:X} {random.Loot.Seed:X} {random.World.Seed:X} {random.Wander.Seed:X} "
            + $"{random.Cosmetic.Seed:X} {random.Twinkle.Seed:X} {random.Lua.Seed:X} {random.Animation.Seed:X} {random.Sort.Seed:X}";
    }

    [Theory]
    [InlineData("ai")]
    [InlineData("player")]
    public void AWatchedBattlePlaysToTheTickAsOneUnwatched(string policy)
    {
        var set = import.Data.Set;
        var save = Party(set);
        for (var seed = 1u; seed <= 2; seed++)
        {
            var states = new List<string>();
            var ticks = new List<int>();
            foreach (var watch in (bool[])[false, true])
            {
                var result = FightRunner.Play(set, save, Against(Goblin, 4), seed, PartyPolicies.All[policy](), SessionSettings.Original,
                    watch: watch, end: b => states.Add(StateOf(b)));
                ticks.Add(result.Ticks);
                Assert.Equal(watch, result.Turns.Count > 0);
            }
            Assert.Equal(ticks[0], ticks[1]);
            Assert.Equal(states[0], states[1]);
        }
    }

    [Fact]
    public void TheSameRunIsTheSameOnAnyNumberOfThreadsAndAVariantAgainstItselfIsNoDifferent()
    {
        var set = import.Data.Set;
        var folder = Directory.CreateTempSubdirectory("hbht-balance-");
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, "a.sav"), SaveFile.Serialize(StorySaves.Game(set, 'A').Save()));
            new FightSet(folder.FullName,
            [
                new Fight("001 goblins", "a.sav", 0, FightStage.Early, 5, "", Against(Goblin, 6)),
                new Fight("002 rats", "a.sav", 1, FightStage.Late, 5, "", Against(TestBattles.Rat, 3)),
            ]).Write();
            var fights = FightSet.Read(folder.FullName);
            Assert.Equal(Against(Goblin, 6).ToSetup().Enemies, fights.Fights[0].Setup.ToSetup().Enemies);
            Assert.Equal((6, 6), fights.Fights[0].Setup.ToSetup().Size);

            var plan = new BalancePlan(fights.Fights, 4, ["ai", "player"], ["original", "original"], 1);
            var one = BalanceRun.Play(set, fights, plan with { VariantNames = ["original"] });
            var many = BalanceRun.Play(set, fights, plan with { Threads = 4 });
            Assert.Equal(JsonSerializer.Serialize(one), JsonSerializer.Serialize(many.Take(2)));

            var report = new BalanceReport(set, plan, many);
            Assert.All(report.Comparisons, c => Assert.All((Estimate[])[c.Won, c.TakenShare, c.TakenChange, c.DealtChange, c.Downed, c.Rounds, c.Idle, c.Reprieves],
                e => Assert.Equal(default, e)));
            Assert.Equal(6, report.Comparisons.Count);

            // Every turn has an outcome, and every idle one a reason.
            foreach (var cell in report.Cells)
            {
                Assert.Equal(1, cell.Turns.Outcomes.Values.Sum(e => e.Value), 6);
                Assert.Equal(1, cell.Turns.Reasons.Values.Sum(e => e.Value), 6);
                Assert.True(cell.Turns.Outcomes[TurnOutcome.Attacked].Value > 0.1);
            }
            Assert.Contains("Why the idle turns", report.ToText(), StringComparison.Ordinal);
            using var json = JsonDocument.Parse(report.ToJson());
            Assert.Equal(2, json.RootElement.GetProperty("fights").GetArrayLength());
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
