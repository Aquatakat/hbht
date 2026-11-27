using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

/// <summary>
/// The battle's opening under Start Early's director (docs/systems/cameras.md, "The battle's opening"): it opens on the shot its first
/// turn will have, so nothing resettles as the turn opens.
/// </summary>
public sealed partial class StartEarlyTests
{
    [Fact]
    public void ABattleOpensOnItsFirstTurnsShotPushingInAndTheTurnOpensWithNoCutOrStep()
    {
        // The user's goblin scouts (Nov 26, note 385): the battle began on the original's close shot of Abrecan, drifted 11° through the
        // intro, then eased 4° more and 3 of aim onto his turn's shot as it opened.
        var output = TestContext.Current.TestOutputHelper;
        var bad = new List<string>();
        foreach (var (name, play) in new (string, Func<Action<Run>, Action<Run>, Run>)[]
        {
            ("wolves", (p, b) => Wolves(p, b)),
            ("bandits", (p, b) => Bandits(p, b)),
            ("rats", (p, b) => Play(host => Plain(Set, host), CombatTurns.StartEarly, p, begun: b)),
        })
        {
            Shot? first = null, last = null;
            var (ticks, still, done, cuts) = (0, 0, false, -1);
            string? who = null;
            var (yawMost, aimMost) = (0f, 0f);
            play(Dwelling, r => r.Each = run =>
            {
                var cam = run.Drawing.Director.Camera;
                if (done || cam.Motion?.Current is not { } shot)
                    return;
                if (first is null)
                {
                    first = shot;
                    cuts = cam.Cuts;
                    who = run.Drawing.Frame.Current is { } c ? $"{c.Sheet.Name}{(c.Controlled ? " (AI)" : "")}" : "no one";
                    if (run.Drawing.Frame.Current is not { Controlled: false })
                        done = true;
                }
                ticks++;
                if (cam.Opened is { First: true } opened)
                {
                    done = true;
                    // The turn opens on the shot shown: no cut, no step from the tick before.
                    if (cam.Cuts != cuts)
                        bad.Add($"{name}: the turn opened with a cut");
                    if (last is { } before && (Vector3.Distance(before.Aim, shot.Aim) > 0.01f || MathF.Abs(Shot.Wrap(before.Yaw - shot.Yaw)) > 0.002f
                        || MathF.Abs(before.Distance - shot.Distance) > 0.01f))
                        bad.Add($"{name}: the turn opened with a step");
                    output?.WriteLine($"{name}: {who} first; {ticks} ticks to the opening, yaw moved {yawMost * 180 / MathF.PI:F2}°, aim {aimMost:F3}, still {still} ticks, kept {opened.Kept}");
                    return;
                }
                yawMost = MathF.Max(yawMost, MathF.Abs(Shot.Wrap(shot.Yaw - first.Value.Yaw)));
                aimMost = MathF.Max(aimMost, Vector3.Distance(shot.Aim, first.Value.Aim));
                if (last is { } was && was == shot)
                    still++;
                last = shot;
            });
            // Each of these has the party's first (story save A's Brenna); an AI's first opens on its action's planned shot already.
            Assert.True(done && who is not null && !who.EndsWith("(AI)", StringComparison.Ordinal), $"{name}: {who} first");
            if (yawMost > 0.5f * MathF.PI / 180 || aimMost > 0.05f)
                bad.Add($"{name}: yaw moved {yawMost * 180 / MathF.PI:F2}°, aim {aimMost:F3} before the turn opened");
            if (still > 0)
                bad.Add($"{name}: at rest {still} ticks before the turn opened");
        }
        Assert.True(bad.Count == 0, string.Join("; ", bad));
    }
}
