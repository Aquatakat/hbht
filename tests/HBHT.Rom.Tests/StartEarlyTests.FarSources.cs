using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

/// <summary>
/// A result whose source stands too far to hold beside its subject at a stop's distance is shot from the subject's far side, the source
/// small in the frame beyond it (docs/systems/cameras.md, "The watch", far sources).
/// </summary>
public sealed partial class StartEarlyTests
{
    [Fact]
    public void AResultWhoseSourceIsFarIsShotWithTheSourceInTheFrameBeyondIt()
    {
        // The user's note 8111 (the goblins, Nov 25): a goblin 14.2 from Abrecan, its miss shot from beside it, it never in the frame.
        // The skeleton archers loose from across the field at the party standing together.
        var output = TestContext.Current.TestOutputHelper;
        var t = HBHT.Core.Combat.CameraTuning.Default;
        var (far, shown) = (0, 0);
        foreach (var (name, play) in new (string, Func<Action<Run>, Action<Run>, Run>)[]
        {
            ("archers", (p, b) => Play(host => InArena(Set, 24, [Skeleton(), Archer(), Skeleton(), Archer()], host), HBHT.Core.Combat.CombatTurns.StartEarly, p, begun: b)),
            ("archers alone", (p, b) => Play(host => InArena(Set, 24, [Archer(), Archer(), Archer(), Archer()], host), HBHT.Core.Combat.CombatTurns.StartEarly, p, begun: b)),
        })
        {
            var m = Measure(play);
            output?.WriteLine($"{name}: far sources shown {m.FarShown} of {m.FarSources}, in depth {m.DepthShots}, fallen back {m.DepthFallbacks}; seen as struck {m.SeenStruck} of {m.Struck}; stop most {m.FarStopMost:F1}; {m.WatchSummary}");
            foreach (var n in m.Notes.Where(n => n.StartsWith("far source", StringComparison.Ordinal)))
                output?.WriteLine("  " + n);
            (far, shown) = (far + m.FarSources, shown + m.FarShown);
            Assert.True(m.SeenStruck == m.Struck, $"seen as struck {m.SeenStruck} of {m.Struck}");
            // The near bodies set the distance: within a stop's ordinary reach.
            Assert.True(m.FarStopMost <= t.StopFar + 0.01f, $"a far source's stop at {m.FarStopMost:F1}");
        }
        Assert.True(far >= 3, $"{far} results with a far source");
        // Before: 6 of 16 (archers 3 of 9, archers alone 3 of 7); those left mostly a camera not yet round to its stop as the arrow lands.
        Assert.True(shown >= 0.7f * far, $"far sources shown {shown} of {far}");
    }
}
