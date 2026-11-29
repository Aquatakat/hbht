using HBHT.Core.Combat;
using HBHT.Core.Ui;
using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

public sealed partial class StartEarlyTests
{
    /// <summary>
    /// The composer's timeline (docs/battle-camera-design.md, section 5), held each drawn tick against what is then drawn, over the five
    /// fights the churn is measured over and the rats' fight twice more, A pressed to skip every hold and every AI's walk: every result
    /// that strikes was in it with its drawn strike tick and its target's place from the tick its action was scheduled, and neither
    /// changed but with the version; every walk of 3 units or more was in it before its first step; BodyAt, asked ahead, says where every
    /// body is drawn as each result strikes; the version rises exactly when what the timeline reports changes; and every result listed is
    /// in exactly one moment of every plan made as the version rose, and of the plan standing as it strikes (section 6).
    /// </summary>
    [Fact]
    public void TheTimelineForetellsWhatIsDrawn()
    {
        var output = TestContext.Current.TestOutputHelper;
        var failures = new List<string>();
        // A press, noted for the check: the meanwhile's own, run before the drawn tick it changes.
        Action<Run> Noting(TimelineCheck check, Func<Run, bool> press) => r => check.Pressed |= press(r);
        (string Name, Func<TimelineCheck, Run> Play)[] fights =
        [
            .. ChurnBaseline.Keys.Select(name => (name, (Func<TimelineCheck, Run>)(check => ChurnPlay(name).Play(ChurnPlay(name).Player ?? (Action<Run>)Dwelling, r => r.Each = x => check.Step(x.Drawing))))),
            ("rats skipping holds", check => Play(host => Plain(Set, host), CombatTurns.StartEarly, Attacking, begun: r => r.Each = x => check.Step(x.Drawing),
                meanwhile: Noting(check, r => (r.Drawing.Composer.Pending is not null || r.Drawing.AimHeld) && r.Drawing.Press(MenuAction.Accept)))),
            // A hold skipped only every 40th drawn tick it waits, so forecasts made after a press have strikes to come.
            ("rats skipping some holds", check => Play(host => Plain(Set, host), CombatTurns.StartEarly, Attacking, begun: r => r.Each = x => check.Step(x.Drawing),
                meanwhile: Noting(check, r => r.Drawing.Composer.Pending is not null && r.Drawing.Composer.Drawn % 40 == 0 && r.Drawing.Press(MenuAction.Accept)))),
            ("rats skipping walks", check => Play(host => Plain(Set, host), CombatTurns.StartEarly, Attacking, begun: r => r.Each = x => check.Step(x.Drawing),
                meanwhile: Noting(check, r => r.Drawing.Walking && r.Drawing.Press(MenuAction.Accept)))),
        ];
        var skippedRises = 0;
        var inMoments = 0;
        foreach (var (name, play) in fights)
        {
            var check = new TimelineCheck(name) { Moments = CameraTuning.Default };
            play(check);
            check.Finish();
            output?.WriteLine(check.ToString());
            failures.AddRange(check.Failures.Take(8));
            if (name.Contains("skipping", StringComparison.Ordinal))
                skippedRises += check.PressRises;
            inMoments += check.InOneMoment;
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
        // The hard case happened: A re-timed what the timeline had given.
        Assert.True(skippedRises > 0, "no press re-timed the timeline");
        // Every result was in exactly one moment of the plan standing as it struck (a failure above if not).
        Assert.True(inMoments > 0, "no result was held against the moments");
    }
}
