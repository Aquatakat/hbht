using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.TestSupport;

namespace HBHT.Core.Tests;

/// <summary>The opening shot (docs/systems/battle-camera.md, section 11) with no enemy on the field and reserves to come.</summary>
public sealed class CameraOpeningTests
{
    private static readonly CameraTuning Tuning = CameraTuning.Default;
    private const float Deg = MathF.PI / 180;
    private static readonly (Vector2, Vector2) Bounds = (new Vector2(-40, -40), new Vector2(40, 40));

    private static Combatant Body(int slot, bool hostile)
    {
        var entity = Characters.Alaron() with { Id = Entity(0x2000 + slot) };
        var look = new EntityBody(RecordId.Hex(RecordTypes.Actor, 0x33DB), 0.7f, 1, 1);
        return new Combatant(slot, Characters.Create(entity), look, new Body(Vector3.Zero, 0.7f),
            CombatantFlags.Active | (hostile ? CombatantFlags.Hostile : 0));
    }

    private readonly Combatant _hero = Body(0, false), _wolf = Body(4, true);
    private readonly Dictionary<Combatant, Vector3> _places = [];

    private CameraField Field() =>
        new(new CameraArena(Worlds.Ground(-50, 50).Lens(), Bounds, Tuning), (c, _) => _places.TryGetValue(c, out var p) ? p : null, [_hero, _wolf]);

    private static float Bearing(Vector3 from, Vector3 to) => Shot.YawOf(Vector2.Normalize(new Vector2(to.X - from.X, to.Z - from.Z)));

    // The reserves' points, on the ground: the nearest of them north-east, the view last had looking west.
    private static readonly IReadOnlyList<(string Name, Vector3 At)> Reserves =
        [("bad0b", new Vector3(14, 0, 14)), ("bad0a", new Vector3(10, 0, 8)), ("bad0c", new Vector3(12, 0, 6))];

    private static readonly Shot Last = new(new Vector3(0, 1, 0), Shot.YawOf(-Vector2.UnitX), 12 * Deg, 8);

    [Fact]
    public void WithNoEnemyOnTheFieldTheOpeningLooksToWhereTheNearestReserveWillStand()
    {
        _places[_hero] = new Vector3(0, 1, 0);
        var choice = CameraOpening.Choose(_hero, Last, 0, Field(), Reserves)!;
        Assert.Equal("bad0a", choice.Reserve);
        Assert.Null(choice.Nearest);
        var off = MathF.Abs(Shot.Wrap(choice.Pose.Yaw - Bearing(_places[_hero], Reserves[1].At))) / Deg;
        Assert.True(off <= Tuning.PlannerOpenBand + 0.01f, $"{off:F1}° off the bearing to bad0a");
        // Over the shoulder, as for an enemy, and the point in frame.
        Assert.True(MathF.Abs(off - Tuning.PlannerOpenShoulder) < 0.5f, $"{off:F1}° off, not over the shoulder");
        Assert.DoesNotContain(choice.Judgement.Terms, x => x.Name == CameraOpening.NearestHidden);

        // With none to come, it looks the way the view last had.
        var none = CameraOpening.Choose(_hero, Last, 0, Field())!;
        Assert.Null(none.Reserve);
        Assert.True(MathF.Abs(Shot.Wrap(none.Pose.Yaw - Last.Yaw)) / Deg <= Tuning.PlannerOpenBand + 0.01f);
    }

    [Fact]
    public void WithALivingEnemyTheReservesSpawnsAreIgnored()
    {
        _places[_hero] = new Vector3(0, 1, 0);
        _places[_wolf] = new Vector3(-6, 1, -6);
        var field = Field();
        var with = CameraOpening.Choose(_hero, Last, 0, field, Reserves)!;
        var without = CameraOpening.Choose(_hero, Last, 0, field)!;
        Assert.Null(with.Reserve);
        Assert.Equal(_wolf, with.Nearest);
        Assert.Equal(without.Pose, with.Pose);
        Assert.Equal(without.Judgement.Cost, with.Judgement.Cost);
    }
}
