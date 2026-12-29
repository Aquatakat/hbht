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

/// <summary>What someone does at the nodes they come to (docs/systems/wanderers.md#errands): a round of two nodes, home at (15, 5) and a well at (23, 5), by an actor who can fill a bucket.</summary>
public sealed class ErrandTests : IDisposable
{
    private const int Fill = 9, FillTicks = 40, Swing = 12;

    private static readonly RecordId ChunkId = Chunk(0, "K11");

    private static readonly RecordId Woman = RecordId.Hex(RecordTypes.Entity, 0x300);

    private static readonly RecordId Empty = RecordId.Hex(RecordTypes.Item, 0x900), Full = RecordId.Hex(RecordTypes.Item, 0x901), Plain = RecordId.Hex(RecordTypes.Item, 0x902);

    private static readonly RecordId EmptyModel = RecordId.Hex(RecordTypes.Scene, 0x21), FullModel = RecordId.Hex(RecordTypes.Scene, 0x22);

    private static readonly Vector3 AtHome = new(15, 0, 5), AtWell = new(23, 0, 5), Away = new(-40, 0, 40);

    private readonly TempPlugins _temp = new();
    private readonly PluginSet _plugins;

    public ErrandTests()
    {
        var entity = (JsonObject)JsonSerializer.SerializeToNode(Characters.Alaron() with { Id = Woman, Perception = 10 }, PluginJson.Options)!;
        entity["body"] = JsonSerializer.SerializeToNode(new EntityBody(RecordId.Hex(RecordTypes.Actor, 1), 0.5f, 1, 2), PluginJson.Options);
        _plugins = _temp.Aidyn(("entities.json", new JsonArray(entity).ToJsonString()), WandererData.File, ("items.json", $$"""
            [ { "id": "{{Empty}}", "name": "Bucket", "kind": "Misc", "model": "{{EmptyModel}}" }, { "id": "{{Full}}", "name": "Full bucket", "kind": "Misc", "model": "{{FullModel}}" },
              { "id": "{{Plain}}", "name": "Thought", "kind": "Misc" } ]
            """), ("actor.json", $$"""
            { "id": "aidyn:actor/0x0001", "scene": "aidyn:scene/0x0001", "rootTransform": 2, "initialState": 0, "states": [
              { "index": 0, "animation": "aidyn:animation/0x0001", "branches": [ { "request": "aidyn:request/2", "chance": 100, "interrupts": true, "state": 2 }, { "request": "aidyn:request/3", "chance": 100, "interrupts": true, "state": 2 },
                { "request": "aidyn:request/{{Fill}}", "chance": 100, "interrupts": true, "state": 1 }, { "chance": 100, "state": 0 } ] },
              { "index": 1, "animation": "aidyn:animation/0x0002", "branches": [ { "request": "aidyn:request/{{Fill}}", "chance": 100, "state": 1 }, { "chance": 100, "interrupts": true, "state": 0 } ] },
              { "index": 2, "animation": "aidyn:animation/0x0003", "branches": [ { "request": "aidyn:request/2", "chance": 100, "state": 2 }, { "request": "aidyn:request/3", "chance": 100, "state": 2 }, { "chance": 100, "interrupts": true, "state": 0 } ] } ] }
            """));
    }

    public void Dispose() => _temp.Dispose();

    // ---- What it's made of -----------------------------------------------------------------------------------------------

    private static RecordId Of(int index) => ChunkRecord.ObjectId(ChunkId, index);

    private static ScriptOp Holds(RecordId item) => new ScriptOp.ActorHold(Who.Subject, item);

    private static ScriptOp Plays(int request, bool continues = false) => new ScriptOp.ActorAnimate(Who.Subject, Requests.Id(request), continues);

    private static readonly ScriptOp PutsAway = new ScriptOp.ActorPutAway(Who.Subject), Sets = new ScriptOp.FlagSet(Flag(100)), Clears = new ScriptOp.FlagClear(Flag(100));

    private static WanderNodeObject Node(int index, Vector3 at, int next, ScriptOp[]? errand, int wait = 20, WanderFlags flags = WanderFlags.Move) =>
        new(index, at, 0, null, 0.5f, 0, 0, wait, flags, [Of(next)]) { Errand = errand };

    private static NpcObject Npc(int index = 10, Vector3? at = null) => new(index, at ?? AtHome, 30, null, Woman, Of(0), PartyFlags.Walks, Script(1));

    /// <summary>The bucket woman's round: she sets out with it empty, and fills it.</summary>
    private static MapObject[] Round(params ScriptOp[] atWell) =>
        [Node(0, AtHome, 1, [Holds(Empty), Clears]), Node(1, AtWell, 0, atWell.Length > 0 ? atWell : [Plays(Fill), Holds(Full), Sets])];

    /// <summary>An actor's state machine with a walk that carries its body.</summary>
    private sealed class Motion(ActorStateMachine machine) : IActorMotion
    {
        public int StateLength => machine.Length(machine.State);
        public int Frame => machine.Clock;
        public int State => machine.State;
        public bool Entered { get; private set; }
        public int Fills { get; private set; }

        public float Tick(int request)
        {
            machine.Request = request;
            Entered = machine.Tick();
            if (Entered && machine.State == 1)
                Fills++;
            return machine.State == 2 ? 0.05f : 0;
        }
    }

    private sealed class Stage
    {
        private readonly CollisionWorld _world = Worlds.Flat();
        private readonly Dictionary<Wanderer, Motion> _motions = [];
        private readonly ActorRecord _actor;
        private readonly Lcg _random = new(7);

        public Stage(PluginSet plugins, params MapObject[] objects)
        {
            _actor = plugins.Get<ActorRecord>(RecordId.Hex(RecordTypes.Actor, 1));
            Wanderers = new Wanderers(plugins) { Does = (_, op) => Done.Add(op) };
            Map = LoadedMap.Activate(TestChunk.Of(ChunkId, objects), Worlds.Chunk(0), ItemData.Flags(), new MapObjectMemory(BattleData.Memory), Kinds.Container, ItemData.NewParty(), new Lcg());
            Load();
        }

        public Wanderers Wanderers { get; }
        public LoadedMap Map { get; }
        public List<ScriptOp> Done { get; } = [];
        public Wanderer One => Wanderers.All[0];
        public Vector3 Player { get; set; } = Away;
        public int Doing { get; set; } = Body.Idle;
        public Vector3? Aim { get; set; }

        public void Load() => Wanderers.Load(Map, 100, _world, new MapObjectMemory(BattleData.Memory));

        public Motion MotionOf(Wanderer w) => _motions.TryGetValue(w, out var m) ? m : _motions[w] = new Motion(new ActorStateMachine(_actor, s => s == 1 ? FillTicks : 10, new Lcg(0)));

        public void Tick(int ticks = 1, bool talking = false)
        {
            for (var i = 0; i < ticks; i++)
            {
                if (!talking)
                    Wanderers.Tick(_world, Player, Doing, null, _random, aim: Aim);
                Wanderers.Step(_world, new CollisionSphere { Radius = 0.5f, Position = Player }, Aim ?? One.Body.Sphere.Position, Map.Key, One.Body.Sphere.Position, MotionOf);
            }
        }

        public int Until(Func<bool> done, int most = 2000)
        {
            for (var i = 0; i < most; i++)
            {
                if (done())
                    return i;
                Tick();
            }
            Assert.Fail($"It never came to that: at {One.Body.Sphere.Position}, node {One.Node?.Index}, holding {One.Held}, asked {One.Body.Request}.");
            return most;
        }

        public bool IsBy(Vector3 place) => Vector2.Distance(new(One.Body.Sphere.Position.X, One.Body.Sphere.Position.Z), new(place.X, place.Z)) < 1.1f;
    }

    // ---- The round -------------------------------------------------------------------------------------------------------

    [Fact]
    public void SheGoesRoundWithTheBucketAndFillsItAtTheWell()
    {
        var stage = new Stage(_plugins, [.. Round(), Npc()]);
        for (var round = 1; round <= 3; round++)
        {
            stage.Until(() => stage.One.Held == EmptyModel);
            // Nothing's in it all the way up, nor while she fills it.
            stage.Until(() =>
            {
                Assert.Equal(EmptyModel, stage.One.Held);
                return stage.MotionOf(stage.One).Fills == round;
            });
            Assert.True(stage.IsBy(AtWell));
            Assert.InRange(stage.Until(() => stage.One.Held == FullModel), FillTicks - 2, FillTicks + 2);
            Assert.True(stage.IsBy(AtWell));
            // She waits the node's time from when it's done, and not from when she set off for it.
            Assert.InRange(stage.Until(() => stage.One.Body.Moving), 18, 23);
            stage.Until(() => stage.IsBy(AtHome) && !stage.One.Body.Moving);
            Assert.Equal(FullModel, stage.One.Held);
        }
        stage.Until(() => stage.One.Held == EmptyModel);
        Assert.Equal([Clears, Sets, Clears, Sets, Clears, Sets, Clears], stage.Done);
        Assert.Equal(3, stage.MotionOf(stage.One).Fills);
    }

    [Fact]
    public void EachTimeItsTakenUpItsTheSizeThatSays()
    {
        var stage = new Stage(_plugins, [Node(0, AtHome, 1, [new ScriptOp.ActorHold(Who.Subject, Empty, 0.6f)]), Node(1, AtWell, 0, [Holds(Full)]), Npc()]);
        Assert.Equal((EmptyModel, 0.6f), (stage.One.Held, stage.One.HeldScale));
        stage.Until(() => stage.One.Held == FullModel);
        Assert.Equal(1, stage.One.HeldScale);
    }

    [Fact]
    public void SheAppearsAsHerHomesErrandLeavesHerAndComesRoundRightWheneverHerChunkLoads()
    {
        var stage = new Stage(_plugins, [.. Round(), Npc()]);
        Assert.Equal(EmptyModel, stage.One.Held);
        Assert.Empty(stage.Done);
        stage.Tick();
        Assert.Equal([Clears], stage.Done);
        // Gone in the middle of filling it, and on her way home with it full.
        foreach (var goes in new Func<bool>[] { () => stage.MotionOf(stage.One).Fills == 1, () => stage.One.Held == FullModel && stage.One.Body.Moving })
        {
            stage.Until(goes);
            Assert.Single(stage.Wanderers.Unload(stage.Map));
            stage.Load();
            Assert.True(stage.IsBy(AtHome));
            Assert.Equal(EmptyModel, stage.One.Held);
            stage.Done.Clear();
            stage.Until(() => stage.One.Held == FullModel);
            Assert.Equal([Clears, Sets], stage.Done);
        }
    }

    [Fact]
    public void PlacedAwayFromHomeSheGoesThereFirstWithNothing()
    {
        var stage = new Stage(_plugins, [.. Round(), Npc(at: new Vector3(19, 0, 12))]);
        Assert.Null(stage.One.Held);
        stage.Until(() => stage.One.Held is not null);
        Assert.True(stage.IsBy(AtHome));
        Assert.Equal([Clears], stage.Done);
    }

    [Fact]
    public void AnAnimationThatContinuesIsKeptUpTillTheyGoOn()
    {
        var stage = new Stage(_plugins, Node(0, AtHome, 1, [Plays(Fill, continues: true), Holds(Empty)], wait: 200), Node(1, AtWell, 0, null), Npc());
        // As they appear they're at it already.
        stage.Tick(3);
        Assert.Equal(Fill, stage.One.Body.Request);
        Assert.False(stage.One.Body.Moving);
        stage.Tick(150);
        Assert.Equal((Fill, EmptyModel), (stage.One.Body.Request, stage.One.Held));
        Assert.InRange(stage.MotionOf(stage.One).Fills, 3, 5);
        stage.Until(() => stage.One.Body.Moving);
        stage.Tick(2);
        Assert.Equal(Body.Walk, stage.One.Body.Request);
        // And back at it for the node's time, which is a part of its errand.
        stage.Until(() => stage.One.Body.Request == Fill);
        Assert.True(stage.IsBy(AtHome));
        Assert.InRange(stage.Until(() => stage.One.Body.Moving), 195, 205);
    }

    [Fact]
    public void WaitsAndTurnsTakeTheirTimeInOrder()
    {
        var mark = new ReferencePointObject(5, AtWell + new Vector3(0, 0, 6), 0, null, 3, "well", null);
        var stage = new Stage(_plugins, [.. Round(new ScriptOp.ActorFace(Who.Subject, 3), Sets, new ScriptOp.ScriptWait(50), Clears), mark, Npc()]);
        stage.Until(() => stage.IsBy(AtWell) && !stage.One.Body.Moving);
        stage.Done.Clear();
        stage.Until(() => stage.Done.Count == 1);
        var way = Vector2.Normalize(new Vector2(mark.Position.X - stage.One.Body.Sphere.Position.X, mark.Position.Z - stage.One.Body.Sphere.Position.Z));
        Assert.True(Vector2.Dot(way, stage.One.Body.Heading) > 0.99f);
        Assert.InRange(stage.Until(() => stage.Done.Count == 2), 50, 52);
        Assert.Equal([Sets, Clears], stage.Done);
    }

    [Fact]
    public void ANodeToTurnToHasItsErrandOnceTheyveTurned()
    {
        var stage = new Stage(_plugins, Node(0, AtHome, 1, null), Node(1, AtWell, 2, [Plays(Fill), Sets], flags: WanderFlags.Rotate), Node(2, AtHome, 1, null), Npc());
        stage.Until(() => stage.MotionOf(stage.One).Fills == 1);
        Assert.True(stage.IsBy(AtHome));
        Assert.True(Vector2.Dot(Vector2.UnitX, stage.One.Body.Heading) > 0.99f);
        stage.Until(() => stage.Done.Count == 1);
    }

    [Fact]
    public void ANodeThatFollowsItselfIsDoneOverAndOver()
    {
        var stage = new Stage(_plugins, Node(0, AtHome, 0, [Plays(Fill), Sets]), Npc());
        stage.Until(() => stage.Done.Count == 4);
        Assert.True(stage.IsBy(AtHome));
        // The first is what she appears with.
        Assert.Equal(3, stage.MotionOf(stage.One).Fills);
    }

    [Fact]
    public void SeveralAtOneNodeEachDoItForThemselves()
    {
        var stage = new Stage(_plugins, [.. Round(), Npc(), Npc(11, new Vector3(15, 0, 14))]);
        var (first, second) = (stage.Wanderers.All[0], stage.Wanderers.All[1]);
        Assert.Equal((EmptyModel, null), (first.Held, second.Held));
        stage.Until(() => first.Held == FullModel);
        stage.Until(() => second.Held == EmptyModel);
        stage.Until(() => second.Held == FullModel, 4000);
        Assert.True(stage.MotionOf(first).Fills >= 1 && stage.MotionOf(second).Fills >= 1);
    }

    // ---- What gets in the way --------------------------------------------------------------------------------------------

    [Fact]
    public void TalkedToInTheMiddleSheStartsWhatSheWasAtAgainTheWaySheWasFacing()
    {
        var stage = new Stage(_plugins, [.. Round(Sets, Plays(Fill), Holds(Full)), Npc()]);
        stage.Until(() => stage.MotionOf(stage.One).Fills == 1);
        stage.Tick(15);
        var (body, way) = (stage.One.Body, stage.One.Body.Heading);
        // What a conversation does (Conversation.TalkTo, Tick and End).
        stage.Player = body.Sphere.Position + new Vector3(0, 0, 2);
        body.Held = true;
        body.Face(Vector2.UnitY);
        body.Request = Body.Idle;
        stage.Tick(200, talking: true);
        Assert.True(Vector2.Dot(Vector2.UnitY, body.Heading) > 0.99f);
        Assert.Equal(EmptyModel, stage.One.Held);
        body.Held = false;
        stage.One.Resume();
        // He's still beside her, and she turns back to her work.
        stage.Until(() => stage.MotionOf(stage.One).Fills == 2);
        Assert.True(Vector2.Dot(way, body.Heading) > 0.99f);
        Assert.InRange(stage.Until(() => stage.One.Held == FullModel), FillTicks - 2, FillTicks + 2);
        // The flag before it was set once.
        Assert.Equal([Clears, Sets], stage.Done);
    }

    [Fact]
    public void SheTurnsToWhoeverComesNearOnTheWayButNotAtHerWork()
    {
        var stage = new Stage(_plugins, [.. Round(), Npc()]);
        stage.Until(() => stage.One.Body.Sphere.Position.X > 18);
        stage.Player = stage.One.Body.Sphere.Position + new Vector3(0, 0, 2);
        stage.Tick(120);
        Assert.True(Vector2.Dot(Vector2.UnitY, stage.One.Body.Heading) > 0.99f);
        Assert.InRange(stage.One.Body.Sphere.Position.X, 17.9f, 18.6f);
        // Once he's gone she goes on to where she was going.
        stage.Player = Away;
        stage.Until(() => stage.MotionOf(stage.One).Fills == 1);
        Assert.True(stage.IsBy(AtWell));
        var way = stage.One.Body.Heading;
        stage.Player = stage.One.Body.Sphere.Position + new Vector3(0, 0, 2);
        stage.Tick(20);
        Assert.Equal((way, Fill), (stage.One.Body.Heading, stage.One.Body.Request));
    }

    [Fact]
    public void PushedOffHerPlaceSheGoesBackToIt()
    {
        var stage = new Stage(_plugins, [.. Round(), Npc()]);
        stage.Until(() => stage.MotionOf(stage.One).Fills == 1);
        stage.Tick(5);
        stage.One.Body.Sphere.Position += new Vector3(0, 0, 3);
        stage.Until(() => stage.One.Held == FullModel);
        Assert.True(stage.IsBy(AtWell));
        Assert.Equal(2, stage.MotionOf(stage.One).Fills);
    }

    [Fact]
    public void WhatTheirModelHasNoAnimationForIsPassedOver()
    {
        var stage = new Stage(_plugins, [.. Round(Plays(Swing), Holds(Plain), Holds(Full)), Npc()]);
        stage.Until(() => stage.One.Held == FullModel);
        Assert.Equal(0, stage.MotionOf(stage.One).Fills);
    }

    [Fact]
    public void AnErrandWaitsWhereBodiesDontStep()
    {
        var stage = new Stage(_plugins, [.. Round(), Npc()]);
        stage.Until(() => stage.MotionOf(stage.One).Fills == 1);
        stage.Aim = new Vector3(500, 0, 500);
        stage.Tick(500);
        Assert.Equal(EmptyModel, stage.One.Held);
        stage.Aim = null;
        stage.Until(() => stage.One.Held == FullModel);
    }

    [Fact]
    public void SomeoneInAPoseHasWhatTheirHomeGivesThemAndDoesNothing()
    {
        var stage = new Stage(_plugins, [.. Round(), Npc() with { Pose = new NpcPose(Requests.Id(Fill)) }]);
        Assert.Equal(EmptyModel, stage.One.Held);
        stage.Tick(500);
        Assert.Equal(EmptyModel, stage.One.Held);
        Assert.Empty(stage.Done);
    }

    [Fact]
    public void AHunterLeavesItForThePlayerAndTakesItUpAgain()
    {
        var stage = new Stage(_plugins, [.. Round(), Npc() with { Hunts = true }]);
        stage.Until(() => stage.MotionOf(stage.One).Fills == 1);
        stage.Tick(5);
        stage.Player = stage.One.Body.Sphere.Position + new Vector3(9, 0, 0);
        stage.Doing = Body.Walk;
        for (var i = 0; i < 20; i++)
            stage.Tick();
        Assert.True(stage.One.Chasing);
        Assert.Equal(EmptyModel, stage.One.Held);
        stage.Player = Away;
        stage.Until(() => stage.One.Held == FullModel);
        Assert.True(stage.IsBy(AtWell));
    }

    [Fact]
    public void ARoundWithoutErrandsDrawsAndMovesAsItDid()
    {
        // The same people by nodes with none and with an empty one, which is none.
        var (none, empty) = (new Stage(_plugins, Node(0, AtHome, 1, null), Node(1, AtWell, 0, null), Npc()), new Stage(_plugins, Node(0, AtHome, 1, []), Node(1, AtWell, 0, []), Npc()));
        for (var i = 0; i < 1500; i++)
        {
            none.Tick();
            empty.Tick();
            Assert.Equal((none.One.Body.Sphere.Position, none.One.Body.Heading, none.One.Timer), (empty.One.Body.Sphere.Position, empty.One.Body.Heading, empty.One.Timer));
        }
        Assert.Null(none.One.Held);
    }
}
