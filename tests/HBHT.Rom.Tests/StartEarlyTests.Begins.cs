using System.Globalization;
using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;

namespace HBHT.Rom.Tests;

/// <summary>
/// The battle camera's slice 24 (docs/systems/battle-camera.md, sections 10 and 11): under the planner a battle begins on the new camera's
/// first shot. Its intro is a push in onto the first turn's opening where that turn is a party member's, so the turn opens on it with no
/// cut and no jump; else the driver's first plan from a free start. No drawn tick is the old shot making's but a turn's opening and its
/// standing hold, which show the opener's pose.
/// </summary>
public sealed partial class StartEarlyTests
{
    [Fact]
    public void ABattleBeginsOnItsFirstShot()
    {
        var misses = new List<string>();
        var (intros, openings, held) = (0, 0, 0);
        foreach (var name in PlannerFightNames)
        {
            var (play, player) = ChurnPlay(name);
            var ticks = new List<(int D, CombatState State, bool Old, bool Cut, Shot Pose, Combatant? Current)>();
            CameraDriver? driver = null;
            play(player ?? Dwelling, r =>
            {
                r.Battle.CombatCamera.Tuning = r.Battle.CombatCamera.Tuning.Parse("PlannerThread=2");
                var director = r.Drawing.Director;
                driver = director.Driver;
                r.Watch!.Trace = (f, composer, d, cut) =>
                    ticks.Add((d, f.State, !director.Driver.Active && !director.Follow.Active && !director.Aim.Active && f.State != CombatState.Intro, cut, director.Camera.Motion!.Current, f.Current));
            });
            var log = driver!.Log!;
            // The intro: every tick the new camera's.
            var intro = ticks.Where(x => x.State == CombatState.Intro).ToList();
            intros += intro.Count;
            foreach (var x in intro.Where(x => x.Old))
                misses.Add($"{name} {x.D}: the intro drawn by the old shot making");
            // Where the old shot making still draws (a turn's opening and its standing hold), it shows the opener's pose for the turn.
            foreach (var x in ticks.Where(x => x.Old))
            {
                held++;
                if (log.Openings.LastOrDefault(o => o.Tick <= x.D) is not { Choice: { } c } o || o.Who != x.Current)
                {
                    misses.Add($"{name} {x.D}: drawn by the old shot making in no opening ({x.State})");
                    continue;
                }
                // The opener's pose, or where kept the pose shown as the turn opened; and never moved from it.
                var pose = o.Kept ? ticks.First(y => y.D >= o.Tick).Pose : c.Pose;
                if (Vector3.Distance(x.Pose.Eye, pose.Eye) > 0.05f || Vector3.Distance(x.Pose.Aim, pose.Aim) > 0.05f)
                    misses.Add(string.Create(CultureInfo.InvariantCulture, $"{name} {x.D}: drawn by the old shot making {Vector3.Distance(x.Pose.Eye, pose.Eye):F2} off the opener's pose for {o.Who.Sheet.Name} at {o.Tick}"));
            }
            // The battle's first turn, a party member's: it opens on the intro's pose, uncut and with no jump.
            var first = intro.FirstOrDefault();
            if (first.Current is { } who && !who.Controlled && log.Openings.FirstOrDefault() is { } opened && opened.Who == who)
            {
                openings++;
                if (!opened.Kept)
                    misses.Add($"{name}: {who.Sheet.Name}'s first turn opened on a cut at {opened.Tick}");
                var span = ticks.Where(x => x.D > first.D && x.D <= opened.Tick + 5).ToList();
                for (var i = 1; i < span.Count; i++)
                {
                    if (span[i].Cut)
                        misses.Add($"{name} {span[i].D}: a cut in the first turn's intro or opening");
                    var step = Vector3.Distance(span[i].Pose.Eye, span[i - 1].Pose.Eye);
                    if (step > 0.1f)
                        misses.Add(string.Create(CultureInfo.InvariantCulture, $"{name} {span[i].D}: the eye jumped {step:F2} from the tick before, opening {opened.Tick}"));
                }
            }
        }
        TestContext.Current.TestOutputHelper?.WriteLine($"intro ticks {intros}, first turns a party member's {openings}, ticks the old shot making drew (openings and their holds) {held}");
        Assert.True(misses.Count == 0, string.Join("; ", misses.Take(20)));
        Assert.True(intros > 0 && openings > 0, $"intro ticks {intros}, party first turns {openings}");
    }
}
