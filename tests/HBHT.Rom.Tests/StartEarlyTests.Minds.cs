using HBHT.Core.Combat;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

public sealed partial class StartEarlyTests
{
    /// <summary>The turns that a mind held back, by the words of the log's line for each.</summary>
    private sealed class HeldTurns(Battle battle) : IBattleWatch
    {
        public List<(string Line, Combatant Who)> All { get; } = [];

        private bool _holds;

        void IBattleWatch.Thought(Thought t) => _holds = t.Chosen.Kind == PlanKind.Hold;

        void IBattleWatch.TurnEnding(Combatant c)
        {
            if (_holds)
                All.Add((battle.Lines.History[^1], c));
            _holds = false;
        }
    }

    [Theory]
    [InlineData(CombatTurns.Original)]
    [InlineData(CombatTurns.StartEarly)]
    public void ATurnHeldBackIsToldAndSoonOver(CombatTurns turns)
    {
        // A dozen wolves and goblins round a party that skips: each line for a turn held back is up long enough to read, beside the one it's
        // of, and is gone once something else has happened (docs/systems/combat-minds.md#held-turns).
        PartyEnemy Of(int entity) => new(RecordId.Hex(RecordTypes.Entity, entity), 1, 1);
        HeldTurns? held = null;
        var shown = new List<(string Line, int Ticks, bool Waited)>();
        var wrong = new List<string>();
        var run = Play(host =>
        {
            var built = InArena(Set, 3, [Of(0x21C), Of(0x21B), Of(0x24F), Of(0x253), Of(0x21B), Of(0x24F), Of(0x26E), Of(0x26E)], host);
            built.Battle.AiMode = BattleAi.Enhanced;
            built.Battle.Watch = held = new HeldTurns(built.Battle);
            return built;
        }, turns, Attacking, begun: run => run.Each = r =>
        {
            var gui = r.Drawing.Frame.Gui;
            var waits = r.Drawing.TakesPresses && r.Battle.WaitsOnPlayer;
            if (shown.Count == 0 || shown[^1].Line != gui.Log)
                shown.Add((gui.Log, 0, false));
            shown[^1] = (gui.Log, shown[^1].Ticks + 1, shown[^1].Waited | waits);
            if (gui.Log.Length > 0 && gui.LogPortrait is null)
                wrong.Add($"'{gui.Log}' with no portrait");
        });
        var lines = held!.All.Select(h => h.Line).ToHashSet();
        var seen = shown.Where(s => lines.Contains(s.Line)).ToList();
        foreach (var s in seen)
            TestContext.Current.TestOutputHelper?.WriteLine($"{s.Ticks} {s.Line}{(s.Waited ? ", the player's turn" : "")}");
        TestContext.Current.TestOutputHelper?.WriteLine($"{held.All.Count} held, {seen.Count} shown");
        Assert.True(held.All.Count >= 5, $"{held.All.Count} turns held back");
        Assert.Empty(wrong);
        Assert.Empty(lines.Except(shown.Select(s => s.Line)));
        // One that something happening cut short comes back.
        Assert.Empty(seen.Where((s, i) => s.Ticks < 30 && !s.Waited && !seen.Skip(i + 1).Take(3).Any(l => l.Line == s.Line && (l.Ticks >= 30 || l.Waited))));
        Assert.DoesNotContain(seen, s => !s.Waited && s.Ticks > 300);
        Assert.Equal(run.Battle.Lines.Text, shown[^1].Line);
    }
}
