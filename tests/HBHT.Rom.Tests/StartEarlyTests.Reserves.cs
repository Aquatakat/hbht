using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

/// <summary>
/// The camera through fights with reserves (docs/systems/cameras.md, "Reserves"): a lull with the enemies' field empty and reserves still
/// to come isn't the battle's end, and the walkers' draw-back widens only the shot it was taken over.
/// </summary>
public sealed partial class StartEarlyTests
{
    [Fact]
    public void InALullWithReservesToComeAPlayersTurnOpensOnTheirOwnShotAndTheDrawBackWidensNoCutOrOpening()
    {
        // The user's goblin scouts (Nov 25, note 5532): with the four on the field dead and eight reserves to come, Alaron's turn stayed on
        // the held shot of the last death, he at the frame's edge 20 away. And note 7161: an arrow's cut, the hit's and Rheda's opening
        // widened to 26–28 by a walkers' draw-back taken over another shot.
        var t = CameraTuning.Default;
        var output = TestContext.Current.TestOutputHelper;
        var lullOpenings = new List<string>();
        var badLull = new List<string>();
        var widened = new List<string>();
        var farOpenings = new List<string>();
        var (cutsSeen, openingsSeen) = (0, 0);
        // The rats' fight with its field felled at the party's first turn, the six reserves still to come: the rest of the round is a lull.
        var felled = false;
        void Felling(Run run)
        {
            var battle = run.Battle;
            if (!felled && battle.State == CombatState.Turn && battle.Current is { Controlled: false } && battle.ReservesToCome)
            {
                felled = true;
                foreach (var c in battle.Combatants.Where(c => c.Hostile && !c.Sheet.IsDead && !c.Freed).ToList())
                    c.Sheet.TakeDamage(c.Sheet.Hp, c);
            }
            Dwelling(run);
        }
        foreach (var (name, play) in new (string, Func<Action<Run>, Run>)[]
        {
            ("rats felled", b => Play(host => Plain(Set, host), CombatTurns.StartEarly, Felling, begun: b)),
            ("rats", b => Play(host => Plain(Set, host), CombatTurns.StartEarly, Dwelling, begun: b)),
            ("bandits", b => Bandits(Dwelling, b)),
        })
        {
            var (tick, cuts) = (0, 0);
            var due = new List<(int At, Combatant Who, int Opened)>();
            var joined = false;
            play(r => r.Each = run =>
            {
                tick++;
                var cam = run.Drawing.Director.Camera;
                var director = run.Drawing.Director;
                var frame = run.Drawing.Frame;
                var cut = cam.Cuts != cuts;
                cuts = cam.Cuts;
                cutsSeen += cut ? 1 : 0;
                joined |= frame.Bodies.Any(b => (b.Standing & BodyState.Joining) != 0);
                if (cam.Opened is { } o)
                {
                    openingsSeen++;
                    if (o.First && o.Fresh.Distance > t.ShoulderDistance + 0.01f)
                        farOpenings.Add($"{name} {tick}: opened at {o.Fresh.Distance:F1}");
                    var who = run.Drawing.Composer.Live?.Current ?? run.Battle.Current;
                    // A lull as drawn: no enemy on the field that can act, the battle not over (so reserves are still to come).
                    var lull = !run.Battle.Over && !frame.Bodies.Any(b => (b.Standing & BodyState.Hostile) != 0
                        && (b.Standing & BodyState.Active) != 0 && (b.Standing & (BodyState.Dead | BodyState.Freed)) == 0);
                    // The felled fight only till its reserves come on: its felled bodies never fall, and it goes on oddly after.
                    if (o.First && lull && who is not null && !(name == "rats felled" && joined))
                        due.Add((tick + 30, who, tick));
                }
                // The draw-back never widens a cut while watching (a beat's shot, a result's, the director's own), a turn's opening cut to, or
                // a result stop. (A cut in the player's turn back to its own shot, from an aim, keeps the walkers' draw-back that shot has.)
                if (director.Framed is "back, walkers" or "back, easing in" &&(cut && (cam.Watch != false || cam.Opened is not null) || cam.Stopped))
                    widened.Add($"{name} {tick}: framed {director.Framed}, kind {cam.Kind}, distance {cam.Goal.Distance:F1}{(cut ? ", cut" : "")}");
                foreach (var d in due.Where(d => d.At == tick).ToList())
                {
                    due.Remove(d);
                    if (cam.Motion is not { } m || !frame.Bodies.Any(b => b.Combatant == d.Who))
                        continue;
                    var body = frame.Bodies.First(b => b.Combatant == d.Who);
                    var shot = m.Current;
                    var (x, _, _) = ShotFraming.OnScreen(shot, body.Centre, cam.Tuning.Lens);
                    var from = Vector3.Distance(shot.Eye, body.Centre);
                    var line = $"{name} {d.Opened}: {d.Who.Sheet.Name} at x {x:F2}, {from:F1} from the eye, \"{cam.Kind}\"";
                    lullOpenings.Add(line);
                    if (MathF.Abs(x) > 0.6f || from > t.ShoulderDistance || cam.Kind.StartsWith("held", StringComparison.Ordinal))
                        badLull.Add(line);
                }
            });
        }
        foreach (var l in lullOpenings)
            output?.WriteLine(l);
        output?.WriteLine($"{cutsSeen} cuts, {openingsSeen} openings");
        Assert.NotEmpty(lullOpenings);
        Assert.True(badLull.Count == 0, string.Join("; ", badLull));
        Assert.True(farOpenings.Count == 0, string.Join("; ", farOpenings));
        Assert.True(widened.Count == 0, string.Join("; ", widened));
    }
}
