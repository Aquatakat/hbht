using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Core.Actors;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Core.Trek;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>Someone found in a pose (docs/systems/wanderers.md#a-pose), from a plugin of one entity whose actor has a death and a talk, but no swing.</summary>
public sealed class PoseTests : IDisposable
{
    private const int Swing = 12;

    private static readonly RecordId ChunkId = Chunk(0, "K11");

    private static readonly RecordId Who = RecordId.Hex(RecordTypes.Entity, 0x300);

    private static readonly Vector3 There = new(5, 0, 5);

    private readonly TempPlugins _temp = new();
    private readonly PluginSet _plugins;

    public PoseTests()
    {
        var entity = (JsonObject)JsonSerializer.SerializeToNode(Characters.Alaron() with { Id = Who, Perception = 10 }, PluginJson.Options)!;
        entity["body"] = JsonSerializer.SerializeToNode(new EntityBody(RecordId.Hex(RecordTypes.Actor, 1), 0.5f, 1, 2), PluginJson.Options);
        _plugins = _temp.Aidyn(("entities.json", new JsonArray(entity).ToJsonString()), WandererData.File, ("actor.json", """
            { "id": "aidyn:actor/0x0001", "scene": "aidyn:scene/0x0001", "rootTransform": 2, "initialState": 0, "states": [
              { "index": 0, "animation": "aidyn:animation/0x0001", "branches": [
                { "request": "aidyn:request/9", "chance": 100, "interrupts": true, "state": 1 }, { "request": "aidyn:request/4", "chance": 100, "interrupts": true, "state": 2 } ] },
              { "index": 1, "animation": "aidyn:animation/0x0002", "branches": [ { "chance": 100, "state": 0 } ] },
              { "index": 2, "animation": "aidyn:animation/0x0003", "branches": [ { "chance": 100, "state": 0 } ] } ] }
            """));
    }

    public void Dispose() => _temp.Dispose();

    private static NpcPose Pose(int request, bool repeats = false, bool solid = false) => new(RecordId.Decimal(RecordTypes.Request, request)) { Start = repeats ? 0 : null, Stop = repeats ? 1 : null, Solid = solid };

    /// <summary>Someone at (5, 5) whose home node is well away from them, and who'd hunt.</summary>
    private static NpcObject Npc(NpcPose? pose, PartyFlags flags = PartyFlags.Walks, int index = 1) =>
        new(index, There, 20, null, Who, ChunkRecord.ObjectId(ChunkId, 0), flags, Script(1)) { Pose = pose, Hunts = true, Facing = Vector3.UnitX };

    private (Wanderers Wanderers, CollisionWorld World) Load(params NpcObject[] people)
    {
        var node = new WanderNodeObject(0, new Vector3(12, 0, 5), 0, null, 1, 3, 0, 0, WanderFlags.Move, [ChunkRecord.ObjectId(ChunkId, 0)]);
        var map = LoadedMap.Activate(TestChunk.Of(ChunkId, [node, .. people]), Worlds.Chunk(0), ItemData.Flags(), new MapObjectMemory(BattleData.Memory), Kinds.Container, ItemData.NewParty(), new Lcg());
        var (wanderers, world) = (new Wanderers(_plugins), Worlds.Flat());
        Assert.Equal(people.Length, wanderers.Load(map, 100, world, new MapObjectMemory(BattleData.Memory)).Count);
        return (wanderers, world);
    }

    /// <summary>What an animation is asked for, and would carry its body by.</summary>
    private sealed class Asked : IRootMotion
    {
        public List<int> Requests { get; } = [];

        public float Tick(int request)
        {
            Requests.Add(request);
            return 0.1f;
        }
    }

    [Theory]
    [InlineData(Body.Dying, false)]
    [InlineData(Body.Talk, true)]
    public void TheyKeepToTheirPlaceAndTheirWayWhoeverComes(int request, bool repeats)
    {
        var (wanderers, world) = Load(Npc(Pose(request, repeats)));
        var one = Assert.Single(wanderers.All);
        Assert.Equal(repeats ? new BodyPose(request, 0, 1) : new BodyPose(request), one.Pose);
        Assert.False(one.Hunts);
        var (at, motion) = (one.Body.Sphere.Position, new Asked());
        var player = new CollisionSphere { Radius = 0.5f, Position = at + new Vector3(1.5f, 0, 1) };
        for (var i = 0; i < 400; i++)
        {
            // A random that's drawn from throws.
            Assert.Empty(wanderers.Tick(world, player.Position, Body.Run, null, new ScriptedRandom()));
            wanderers.Step(world, player, player.Position, one.Map.Key, at, _ => motion);
        }
        Assert.Equal((at, Vector2.UnitX), (one.Body.Sphere.Position, one.Body.Heading));
        // Held, its animation is left as it was put; repeated, it's asked for on every tick, and its root carries them nowhere.
        Assert.Equal(repeats ? Enumerable.Repeat(request, 400) : [], motion.Requests);
    }

    [Fact]
    public void ThePlayerWalksOverABodyAndRoundWhoeverStands()
    {
        foreach (var (pose, stops) in new[] { (Pose(Body.Dying), false), (Pose(Body.Dying, solid: true), true), (Pose(Body.Talk, true), true), (Pose(Body.Dying, true), true) })
        {
            var (wanderers, world) = Load(Npc(pose));
            var one = Assert.Single(wanderers.All);
            var at = one.Body.Sphere.Position;
            var player = new CollisionSphere { Radius = 0.5f, Position = at + new Vector3(0.3f, 0, 0) };
            var (nearest, distance) = wanderers.Step(world, player, at + new Vector3(2, 0, 0), one.Map.Key, at, _ => new Asked());
            Assert.Equal(stops, player.Position != at + new Vector3(0.3f, 0, 0));
            Assert.Equal(at, one.Body.Sphere.Position);
            // Either way he can use them.
            Assert.Same(one, nearest);
            Assert.True(Wanderers.Reaches(one, distance, player));
            Assert.Equal(!stops, wanderers.HasRoom(one.Map, one.Party, new CollisionSphere { Radius = 0.5f, Position = at }));
        }
    }

    [Fact]
    public void ABodyWithNothingToSayIsntInTheWayOfWhoeverKneelsByIt()
    {
        var (wanderers, world) = Load(Npc(Pose(Body.Dying), PartyFlags.Silent), Npc(Pose(Body.Talk, true), index: 2) with { Position = There + new Vector3(1.4f, 0, 0) });
        var at = wanderers.All[0].Body.Sphere.Position;
        var player = new CollisionSphere { Radius = 0.5f, Position = at };
        Assert.Same(wanderers.All[1], wanderers.Step(world, player, at, wanderers.All[0].Map.Key, at, _ => new Asked()).Nearest);
    }

    [Fact]
    public void ASolidBodyWithNothingToSayIsInTheWayAndStillNotTheNearest()
    {
        var (wanderers, world) = Load(Npc(Pose(Body.Dying, solid: true), PartyFlags.Silent), Npc(Pose(Body.Talk, true), index: 2) with { Position = There + new Vector3(1.4f, 0, 0) });
        var at = wanderers.All[0].Body.Sphere.Position;
        var player = new CollisionSphere { Radius = 0.5f, Position = at - new Vector3(0.6f, 0, 0) };
        Assert.Same(wanderers.All[1], wanderers.Step(world, player, player.Position, wanderers.All[0].Map.Key, at, _ => new Asked()).Nearest);
        Assert.Equal(1, at.X - player.Position.X, 1e-3f);
    }

    /// <summary>They're in the way about their middle, which is turned as they are: here a body that fell back from where it stood, facing along X.</summary>
    [Fact]
    public void TheMiddleOfABodyIsTurnedAsItLies()
    {
        var its = new BodyPose(Body.Dying, Solid: true, Middle: new Vector2(0.25f, -1));
        var sphere = new CollisionSphere { Radius = 0.5f, Position = new Vector3(5, 0.5f, 5) };
        foreach (var (heading, middle) in new[] { (Vector2.UnitY, new Vector3(5.25f, 0.5f, 4)), (Vector2.UnitX, new Vector3(4, 0.5f, 4.75f)), (-Vector2.UnitY, new Vector3(4.75f, 0.5f, 6)) })
            Assert.True(Vector3.Distance(middle, its.InTheWay(sphere, heading).Position) < 1e-4f, $"{heading}");
    }

    [Fact]
    public void WhoeversModelHasNoneOfItStandsAndWanders()
    {
        var (wanderers, _) = Load(Npc(Pose(Swing)), Npc(null, index: 2), Npc(Pose(Body.Dying), index: 3));
        Assert.Equal([null, null, new BodyPose(Body.Dying)], wanderers.All.Select(w => w.Pose));
        // Off to their home node, but for the one who lies there.
        Assert.Equal([true, true, false], wanderers.All.Select(w => w.Body.Moving));
        Assert.Equal([true, true, false], wanderers.All.Select(w => w.Hunts));
    }

    /// <summary>A stretch of a pose is played from its start to its stop and over again, whatever its state leads to, with nothing rolled, and moves nobody.</summary>
    [Fact]
    public void AStretchGoesRoundWithinItsState()
    {
        var actor = _plugins.Get<ActorRecord>(RecordId.Hex(RecordTypes.Actor, 1));
        var machine = new ActorStateMachine(actor, _ => 20, new ScriptedRandom()) { Request = Body.Talk };
        machine.Enter(2, 5);
        var played = new List<int>();
        for (var i = 0; i < 9; i++)
        {
            Assert.Equal(machine.Clock == 8, machine.TickWithin(5, 8));
            Assert.False(machine.RootMoves);
            played.Add(machine.Clock);
        }
        Assert.Equal([6, 7, 8, 5, 6, 7, 8, 5, 6], played);
        Assert.Equal(2, machine.State);
    }

    [Fact]
    public void AStartAloneIsHeldAndAStopAloneGoesOnFromTheBeginning()
    {
        var talk = RecordId.Decimal(RecordTypes.Request, Body.Talk);
        foreach (var (pose, its) in new[]
        {
            (new NpcPose(talk), new BodyPose(Body.Talk)), (new NpcPose(talk) { Start = 0.4f }, new BodyPose(Body.Talk, 0.4f)),
            (new NpcPose(talk) { Stop = 0.4f }, new BodyPose(Body.Talk, 0, 0.4f)), (new NpcPose(talk) { Start = 0.2f, Stop = 0.7f }, new BodyPose(Body.Talk, 0.2f, 0.7f)),
        })
            Assert.Equal(its, BodyPose.Of(_plugins, Npc(pose)));
    }

    /// <summary>Someone partway into a death is on the ground from its middle on, held or stirring.</summary>
    [Fact]
    public void WhoeverIsPastTheMiddleOfADeathLies() => Assert.Equal([true, true, false, false],
        new[] { new BodyPose(Body.Dying), new BodyPose(Body.Dying, 0.8f, 1), new BodyPose(Body.Dying, 0.1f), new BodyPose(Body.Dying, 0, 1) }.Select(p => p.Lies));

    [Fact]
    public void AnActorTakesWhatStandingLeadsTo()
    {
        var actor = _plugins.Get<ActorRecord>(RecordId.Hex(RecordTypes.Actor, 1));
        Assert.Equal([0, 2, 1, null], new[] { Body.Idle, Body.Talk, Body.Dying, Swing }.Select(actor.StateFor));
        var machine = new ActorStateMachine(actor, _ => 20, new ScriptedRandom());
        machine.Enter(1, int.MaxValue);
        Assert.Equal((1, 20), (machine.State, machine.Clock));
    }
}
