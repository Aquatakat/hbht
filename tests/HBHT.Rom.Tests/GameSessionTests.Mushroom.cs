using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using HBHT.Rom.Import;
using HBHT.Rom.Maps;

namespace HBHT.Rom.Tests;

/// <summary>
/// The Roog Cave's mushroom (docs/systems/movement.md#the-roog-caves-mushroom): where the ROM puts it, in the neck of D01's
/// passage, Alaron wedges against it walking or sneaking north to south; the bugfix mod moves it, the user's choice, and he passes
/// it every way he moves.
/// </summary>
public sealed partial class GameSessionTests
{
    /// <summary>The way through the neck from the south, in D01's coordinates, west of the mushroom wherever it is.</summary>
    private static readonly Vector2[] RoogNeck =
        [new(12.4f, 20.0f), new(11.2f, 20.5f), new(10.85f, 21.5f), new(10.5f, 22.4f), new(10.0f, 23.0f), new(9.3f, 23.9f), new(9.0f, 24.6f), new(9.0f, 25.6f)];

    /// <summary>D01's collision as a body meets it, with what plugins did to it, and where the chunk starts.</summary>
    private static (CollisionWorld World, Vector3 Origin) RoogWorld(PluginSet plugins)
    {
        var ground = new MapGround(plugins, plugins.Get<MapSetRecord>(RecordId.Decimal(RecordTypes.MapSet, (int)MapSet.RoogCave)));
        var d01 = plugins.Get<ChunkRecord>(Ids.Chunk((int)MapSet.RoogCave, "D01"));
        ground.Add(d01);
        return (ground.World, ground.Set.Origin(d01.Row, d01.Column));
    }

    [Fact]
    public void TheRoogCavesMushroomIsStillInTheWayWhereItsMovedTo()
    {
        // Straight at it from the open ground north of it, he's held off it or goes round, and never stands in it.
        var (world, origin) = RoogWorld(Data.Fixed);
        var mushroom = new Vector2(11.11f, 23.24f);
        var nearest = float.MaxValue;
        var from = new Vector2(9.6f, 24.6f);
        var heading = Vector2.Normalize(mushroom - from);
        var player = new PlayerMotion(origin + new Vector3(from.X, PlayerMotion.Radius + 0.01f, from.Y), heading) { Movement = MovementMode.Original };
        var animation = ActorMotion.AsDrawn(Data.Set, Data.Set.Get<ActorRecord>(AlaronActor), new Lcg(0))!;
        for (var i = 0; i < 300; i++)
        {
            player.Step(world, new MoveInput(new Vector2(0, 1)), heading, animation);
            nearest = MathF.Min(nearest, Vector2.Distance(new Vector2(player.Sphere.Position.X - origin.X, player.Sphere.Position.Z - origin.Z), mushroom));
        }
        Assert.InRange(nearest, 0.5f, 1.2f);
    }

    [Fact]
    public void AlaronWalksRunsAndSneaksPastTheRoogCavesMushroomBothWaysWhereTheROMsWedgesHim()
    {
        var (imported, origin) = RoogWorld(Data.Fixed);
        var (original, _) = RoogWorld(Data.Set);

        var gaits = new (string Name, MoveInput Input)[]
        {
            ("run", new MoveInput(new Vector2(0, 1))), ("walk", new MoveInput(new Vector2(0, 0.6f))), ("sneak", new MoveInput(new Vector2(0, 1), Sneak: true)),
        };
        var stuck = new List<string>();
        var romStuck = new List<string>();
        foreach (var (name, input) in gaits)
        foreach (var northward in new[] { true, false })
        foreach (var side in new[] { -0.2f, -0.1f, 0f, 0.1f, 0.2f })
        {
            var way = northward ? RoogNeck : [.. RoogNeck.Reverse()];
            var what = $"{name} {(northward ? "north" : "south")} from {side}";
            if (ThroughRoogNeck(imported, origin, way, side, input) is { } at)
                stuck.Add($"{what}: held at {at}");
            if (ThroughRoogNeck(original, origin, way, side, input) is not null)
                romStuck.Add(what);
        }
        Assert.Empty(stuck);
        // Where the ROM has it, walking or sneaking south wedge him beside it from every start; north, and running, he passes.
        Assert.Equal([.. from gait in new[] { "walk", "sneak" } from side in new[] { -0.2f, -0.1f, 0f, 0.1f, 0.2f } select $"{gait} south from {side}"],
            romStuck);
    }

    /// <summary>
    /// Alaron, with his run animation, set down at the way's start moved <paramref name="side"/> across it, steering for each of its
    /// points in turn: null once he's through, or where he's held after 15 seconds.
    /// </summary>
    private Vector3? ThroughRoogNeck(CollisionWorld world, Vector3 origin, Vector2[] way, float side, MoveInput input,
        MovementMode movement = MovementMode.Original)
    {
        var toLocal = new Vector2(origin.X, origin.Z);
        var heading = Vector2.Normalize(way[1] - way[0]);
        var start = way[0] + new Vector2(-heading.Y, heading.X) * side;
        var player = new PlayerMotion(origin + new Vector3(start.X, PlayerMotion.Radius + 0.01f, start.Y), heading) { Movement = movement };
        var animation = ActorMotion.AsDrawn(Data.Set, Data.Set.Get<ActorRecord>(AlaronActor), new Lcg(0))!;
        for (var i = 0; i < 10; i++)
            player.Step(world, new MoveInput(Vector2.Zero), heading, animation);
        var next = 1;
        for (var i = 0; i < 900; i++)
        {
            var at = new Vector2(player.Sphere.Position.X, player.Sphere.Position.Z) - toLocal;
            if (Vector2.Distance(at, way[^1]) < 0.5f)
                return null;
            while (next < way.Length - 1 && Vector2.Distance(at, way[next]) < 0.5f)
                next++;
            // Up on the stick, the camera looking at the next point.
            player.Step(world, input, Vector2.Normalize(way[next] - at), animation);
            Assert.False(player.FellOut);
        }
        return player.Sphere.Position - origin;
    }
}
