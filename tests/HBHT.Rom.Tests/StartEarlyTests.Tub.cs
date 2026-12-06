using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using HBHT.Core.Physics;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

/// <summary>Rule 21's meaning (docs/battle-camera-design.md, section 2): bare collision is nothing to the lens.</summary>
public sealed partial class StartEarlyTests
{
    /// <summary>
    /// In the octagon M15 and on the boat I11, a party member on the field is seen from eyes beyond the battlefield whose line to him the
    /// arena's collision crosses (its tub of walls) and nothing drawn does; and those eyes are allowed.
    /// </summary>
    [Fact]
    public void ABodyInTheTubIsSeenFromBeyondItWhereNothingDrawnStandsBetween()
    {
        foreach (var chunk in (string[])["M15", "I11"])
        {
            var built = InArena(Set, Battlefield.Number(Ids.Chunk(16, chunk)), [new PartyEnemy(RecordId.Hex(RecordTypes.Entity, 0x0279), 1, 1)]);
            var battle = built.Battle;
            var t = new CameraTuning() with { Planner = 1 };
            var field = CameraScene.FieldOf(battle)!.Value;
            var arena = new CameraArena(battle.Lens, field, t);
            var hero = battle.Combatants.First(c => !c.Hostile);
            var bodies = battle.Combatants.Select(c => new CameraBody(c, c.Body.Sphere.Position, c.Body.ScaledRadius)).ToList();
            var s = new ShotSubject(hero.Body.Sphere.Position, hero.Body.ScaledRadius);
            var (tried, seen) = (0, 0);
            var why = new int[3];
            for (var yaw = 0; yaw < 360; yaw += 5)
            {
                for (var distance = 6f; distance <= 30; distance += 1)
                {
                    var pose = new Shot(s.At, yaw * MathF.PI / 180, 14 * MathF.PI / 180, distance);
                    var eye = pose.Eye;
                    if (eye.X >= field.Min.X && eye.Z >= field.Min.Y && eye.X <= field.Max.X && eye.Z <= field.Max.Y)
                        continue;
                    long n = 0;
                    if (!SpherePhysics.Blocked(battle.World, s.At, eye, 0.05f, skipSeeThrough: false))
                    {
                        why[0]++;
                        continue;
                    }
                    if (battle.Lens!.Blocked(eye, s.At, ref n) || battle.Lens.Blocked(eye, s.At + new Vector3(0, s.Radius, 0), ref n))
                    {
                        why[1]++;
                        continue;
                    }
                    if (arena.EyeFault(eye) is not null || !arena.Framed(pose, s))
                    {
                        why[2]++;
                        continue;
                    }
                    tried++;
                    if (arena.Sees(pose, s, bodies) is null)
                        seen++;
                    break;
                }
            }
            Assert.True(tried > 0, $"{chunk}: no eye beyond the tub with nothing drawn between (collision clear {why[0]}, drawn between {why[1]}, eye refused or unframed {why[2]}; lens {battle.Lens?.Solid}, body {s.At})");
            Assert.True(seen == tried, $"{chunk}: seen from {seen} of {tried} eyes beyond the tub");
            TestContext.Current.TestOutputHelper?.WriteLine($"{chunk}: seen from all {tried} yaws' nearest eye beyond the tub");
        }
    }
}
