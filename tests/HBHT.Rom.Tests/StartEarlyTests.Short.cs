using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

/// <summary>
/// A watching stretch too short to reach and read a new shot before a turn of the player's opens sets off on none (docs/systems/cameras.md,
/// "The watch", a turn's opening): the user's note 725 in the wolves' fight of Nov 25, a pan with a wolf's walk begun 14 ticks before
/// Alaron's turn cut it off.
/// </summary>
public sealed partial class StartEarlyTests
{
    /// <summary>
    /// One watching stretch ended by a turn of the player's opening: its ticks, how far the aim and yaw went in it, how far the goal set
    /// off from the one it began with for what isn't a result (<see cref="EnhancedCamera.Planned"/>, before the drift: a new shot), and the
    /// ticks the run-ahead was still looking.
    /// </summary>
    private sealed record ShortStretch(string Fight, int From, int Ticks, float Aim, float Yaw, bool Struck, float GoalAim, float GoalYaw, int Looked)
    {
        public bool SetOff => GoalAim > 0.5f || GoalYaw > 2;

        public override string ToString() => $"{Fight} {From}+{Ticks}: aim {Aim:F1}, yaw {Yaw:F1}°, goal set off {GoalAim:F1} and {GoalYaw:F1}°{(Struck ? ", a result struck in it" : "")}, looking {Looked} ticks";
    }

    private static List<ShortStretch> Stretches(string fight, Func<Action<Run>, Run> play)
    {
        var found = new List<ShortStretch>();
        var tick = 0;
        (int From, int Ticks, Vector3 Aim, float Yaw, float Went, float Turned, bool Struck, Shot Goal, float GoalAim, float GoalYaw, int Looked)? cur = null;
        play(r => r.Each = run =>
        {
            tick++;
            var cam = run.Drawing.Director.Camera;
            if (cam.Motion is not { } m)
                return;
            var shot = m.Current;
            if (cam.Watch == true && !cam.Released)
            {
                var c = cur ?? (tick, 0, shot.Aim, shot.Yaw, 0f, 0f, false, cam.Planned, 0f, 0f, 0);
                c.Ticks++;
                c.Went += Vector3.Distance(shot.Aim, c.Aim);
                c.Turned += MathF.Abs(Shot.Wrap(shot.Yaw - c.Yaw)) * 180 / MathF.PI;
                (c.Aim, c.Yaw) = (shot.Aim, shot.Yaw);
                c.Struck |= run.Drawing.Composer.PlayingNow().Any();
                c.Looked += run.Drawing.Composer.Looking ? 1 : 0;
                if (run.Drawing.Director.Stop is not { Kind: "result" or "both" })
                {
                    c.GoalAim = MathF.Max(c.GoalAim, Vector3.Distance(cam.Planned.Aim, c.Goal.Aim));
                    c.GoalYaw = MathF.Max(c.GoalYaw, MathF.Abs(Shot.Wrap(cam.Planned.Yaw - c.Goal.Yaw)) * 180 / MathF.PI);
                }
                cur = c;
                return;
            }
            if (cur is { } done && cam.Opened is { First: true })
                found.Add(new ShortStretch(fight, done.From, done.Ticks, done.Went, done.Turned, done.Struck, done.GoalAim, done.GoalYaw, done.Looked));
            cur = null;
        });
        return found;
    }

    [Fact]
    public void AWatchUnderHalfASecondBeforeATurnOpensSetsOffOnNoNewShot()
    {
        var output = TestContext.Current.TestOutputHelper;
        PartyEnemy Bandit() => new(RecordId.Hex(RecordTypes.Entity, 0x021B), 1, 1);
        var boss = new PartyEnemy(RecordId.Hex(RecordTypes.Entity, 0x021C), 1, 1);
        Action<Run> LookPlan() { var plan = BattlePlan.Parse(Looking); return run => run.Input = plan.Tick(run.Drawing) is { } input ? () => input : null; }
        var all = new List<ShortStretch>();
        foreach (var (name, play) in new (string, Func<Action<Run>, Run>)[]
        {
            ("wolves", b => Wolves(Dwelling, b)),
            ("bandits", b => Bandits(Dwelling, b)),
            ("rats", b => Play(host => Plain(Set, host), CombatTurns.StartEarly, Dwelling, begun: b)),
            ("wolves split", b => Wolves(Splitting(Turns(), Ticks()), b)),
            ("bandits split", b => Bandits(Splitting(Turns(), Ticks()), b)),
            ("serving rats", b => Play(host => Plain(Set, host), CombatTurns.StartEarly, LookPlan(), begun: b)),
            ("serving bandits", b => Play(host => Plain(Set, host, [Bandit(), Bandit(), Bandit(), boss, Bandit(), Bandit(), Bandit(), Bandit()]),
                CombatTurns.StartEarly, LookPlan(), begun: b)),
            ("serving archers", b => Play(host => InArena(Set, 24, [Skeleton(), Archer(), Skeleton(), Archer()], host), CombatTurns.StartEarly, LookPlan(), begun: b)),
        })
            all.AddRange(Stretches(name, play));
        foreach (var floor in (int[])[30, 60, 90])
        {
            var under = all.Where(s => s.Ticks < floor).ToList();
            output?.WriteLine($"under {floor}: {under.Count} stretches, {under.Count(s => s.SetOff)} set off, aim {under.Sum(s => s.Aim):F1} in all, yaw {under.Sum(s => s.Yaw):F0}° in all");
        }
        foreach (var s in all.Where(s => s.Ticks < 90))
            output?.WriteLine("  " + s);
        // Under a second, none sets off on a new shot but for a result: the run-ahead still looking for the turn, the watch is quiet
        // (BattleComposer.Looking). The camera may still coast to rest from the shot it had.
        Assert.True(all.Count >= 40, $"{all.Count} stretches");
        Assert.All(all.Where(s => s.Ticks < 60 && !s.Struck), s => Assert.False(s.SetOff, $"{s}"));
    }
}
