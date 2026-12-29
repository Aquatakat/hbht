using System.Numerics;
using HBHT.Core;
using HBHT.Core.Actors;
using HBHT.Core.Chunks;
using HBHT.Core.Controls;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Trek;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>People found in a pose (docs/systems/wanderers.md#a-pose) by the new game's start in NA 1.0's Overworld, with the game's own actors and trek played over them.</summary>
public sealed class PoseTests : IDisposable
{
    // Level ground with no one by, as WorldRegateTests has it.
    private const float X = 40, Y = -20.7f, Z = 79.5f;

    private const string Bandit = "aidyn:entity/0x021B", Commoner = "aidyn:entity/0x0204", TownGuard = "aidyn:entity/0x0206";

    private static readonly RecordId Fallen = RecordId.Parse("poses:flag/fallen");

    private readonly TempPlugins _temp = new();
    private readonly PluginSet _set;

    public PoseTests(Na10Import fixture)
    {
        _set = PluginSet.Load([fixture.Data.Dir, _temp.Add("poses", ["aidyn"], ("flags.json", """{ "id": "poses:flag/fallen", "label": "The second has fallen" }"""),
            ("talk.json", $$"""
            { "id": "poses:script/last", "number": 0, "mode": "Conversation", "label": "Last words", "nodes": [
              { "index": 0, "kind": "Line", "speaker": "{{Bandit}}", "text": "They came over the wall.", "links": [1] },
              { "index": 1, "kind": "Line", "speaker": "{{Bandit}}", "text": "Tell them.", "effect": { "op": "script.end" } } ] }
            """),
            ("i08.json", $$"""
            { "patch": "aidyn:chunk/0/I08", "objects": [
              {{Npc("fallen", 0, Bandit, """ "pose": { "request": "aidyn:request/9" }, """)}},
              {{Npc("standing", 2, Bandit, "")}},
              {{Npc("crying", -4, Commoner, """ "pose": { "request": "aidyn:request/4", "start": 0, "stop": 1 }, """)}},
              {{Npc("nodding", -6, Commoner, """ "pose": { "request": "aidyn:request/4", "start": 0.2, "stop": 0.6 }, """)}},
              {{Npc("guard", 6, TownGuard, """ "pose": { "request": "aidyn:request/9" }, """)}},
              {{Npc("second", -2, Bandit, """ "pose": { "request": "aidyn:request/9" }, "enabled": { "flag": "poses:flag/fallen" }, """)}} ] }
            """))]);
    }

    public void Dispose() => _temp.Dispose();

    private static string Npc(string name, float across, string who, string more)
    {
        var at = FormattableString.Invariant($"[{X + across}, {Y}, {Z}]");
        return $$"""
            { "type": "npc", "index": "poses:{{name}}", "position": {{at}}, "radius": 4, "entity": "{{who}}", "facing": [0, 0, 1], {{more}} "home": "aidyn:mapobject/0/I08/poses:{{name}}_home", "flags": "Walks", "script": "poses:script/last" },
            { "type": "wanderNode", "index": "poses:{{name}}_home", "position": {{at}}, "wanderRadius": 1, "wait": 240, "flags": "Move", "next": ["aidyn:mapobject/0/I08/poses:{{name}}_home"] }
            """;
    }

    /// <summary>A host whose bodies' animations are the core's, as the runtime's and the headless host's are.</summary>
    private sealed class Host(PluginSet plugins) : NullTrekHost
    {
        private readonly Dictionary<Wanderer, ActorMotion> _motions = [];

        public ActorMotion Of(Wanderer wanderer) => _motions.TryGetValue(wanderer, out var motion) ? motion
            : _motions[wanderer] = ActorMotion.AsDrawn(plugins, plugins.Get<ActorRecord>(wanderer.Look.Actor), new Core.Rng.Lcg(), wanderer.Pose)!;

        public override IRootMotion Motion(Wanderer wanderer) => Of(wanderer);
    }

    private (TrekLoop Trek, Host Host) Start(float z = Z - 1.6f)
    {
        var (game, host) = (GameState.NewGame(_set), new Host(_set));
        var mapSet = _set.Get<MapSetRecord>(RecordId.Decimal(RecordTypes.MapSet, 0));
        var streamer = new ChunkStreamer(_set, game, new CollisionWorld(), mapSet, new VisibleWorld());
        var start = GameStart.OfNewGame(_set) with { Set = mapSet, Chunk = "I08", Local = new Vector3(X, Y + 1, z) };
        var trek = GameSession.Start(game, host, new ZoneEngine(game, streamer), start).Trek;
        trek.Peaceful = true;
        return (trek, host);
    }

    private static void Tick(TrekLoop trek, int ticks = 1)
    {
        for (var i = 0; i < ticks; i++)
            trek.Tick(() => new PlayerInput(Vector2.Zero));
    }

    private static Wanderer? One(TrekLoop trek, string name) => trek.Wanderers.All.SingleOrDefault(w => w.Map.Record.ObjectId(w.Party).ToString().EndsWith($"poses:{name}", StringComparison.Ordinal));

    /// <summary>Where a pose has them: at the last tick of the state their actor's request leads to.</summary>
    private static void IsHeld(Host host, Wanderer one)
    {
        var motion = host.Of(one);
        Assert.Equal((motion.Machine.Actor.StateFor(Body.Dying), motion.StateLength), (motion.Machine.State, motion.Frame));
        Assert.True(motion.StateLength > 60);
    }

    [Fact]
    public void TheModLoadsClean()
    {
        var report = _set.ValidateHeld(unread: false);
        Assert.True(report.IsClean, report.Describe());
    }

    [Fact]
    public void ABodyLiesWhereItsPlacedFromTheFirstAndStaysThroughATalk()
    {
        var (trek, host) = Start();
        var body = One(trek, "fallen")!;
        var (at, heading) = (body.Body.Sphere.Position, body.Body.Heading);
        IsHeld(host, body);
        Assert.Equal((X, Z), (at.X - body.Map.Origin.X, at.Z - body.Map.Origin.Z));
        Assert.Equal(Vector2.UnitY, heading);
        Tick(trek, 60);
        ((IMapObjectHost)trek).Talk(body.Map, body.Party);
        Assert.Same(body, trek.Conversation!.With);
        for (var i = 0; trek.Conversation is not null; i++)
        {
            Assert.True(i < 40, "The conversation never ended.");
            Tick(trek, 20);
            trek.Press(MenuAction.Accept);
        }
        Tick(trek, 300);
        IsHeld(host, body);
        Assert.Equal((at, heading), (body.Body.Sphere.Position, body.Body.Heading));
        Assert.False(body.Body.Moving || body.Body.Held);
        // The one of the same kind by them stands, and turns to the player.
        var other = One(trek, "standing")!;
        Assert.Null(other.Pose);
        Assert.NotEqual(host.Of(other).Machine.Actor.StateFor(Body.Dying), host.Of(other).Machine.State);
        Assert.NotEqual(Vector2.UnitY, other.Body.Heading);
    }

    [Fact]
    public void ThePlayerWalksRightOverABody()
    {
        var (trek, _) = Start(Z - 4);
        var at = One(trek, "fallen")!.Body.Sphere.Position;
        trek.PlayerAnimation = ActorMotion.AsDrawn(_set, _set.Get<ActorRecord>(trek.PlayerLook!.Actor), new Core.Rng.Lcg())!;
        Tick(trek, 5);
        var nearest = float.MaxValue;
        for (var i = 0; i < 240 && trek.Player.Sphere.Position.Z < at.Z + 1; i++)
        {
            // Along +z, whichever way the camera looks.
            var look = Vector2.Normalize(new Vector2(trek.Camera.Aim.X - trek.Camera.Position.X, trek.Camera.Aim.Z - trek.Camera.Position.Z));
            trek.Tick(() => new PlayerInput(new Vector2(-look.X, look.Y)));
            nearest = MathF.Min(nearest, Vector2.Distance(new(at.X, at.Z), new(trek.Player.Sphere.Position.X, trek.Player.Sphere.Position.Z)));
        }
        Assert.True(trek.Player.Sphere.Position.Z >= at.Z + 1, $"{trek.Player.Sphere.Position} from {at}");
        Assert.True(nearest < 0.4f, $"{nearest}");
    }

    [Fact]
    public void WhoRepeatsGoesOnWithItWhereTheyStand()
    {
        var (trek, host) = Start();
        var one = One(trek, "crying")!;
        var (at, talk) = (one.Body.Sphere.Position, host.Of(one).Machine.Actor.StateFor(Body.Talk));
        Assert.Equal((talk, 1), (host.Of(one).Machine.State, host.Of(one).Frame));
        var talking = 0;
        for (var i = 0; i < 600; i++)
        {
            Tick(trek);
            talking += host.Of(one).Machine.State == talk ? 1 : 0;
        }
        // All but the tick between one time and the next.
        Assert.True(talking > 580, $"{talking}");
        Assert.Equal((at, Vector2.UnitY), (one.Body.Sphere.Position, one.Body.Heading));
    }

    [Fact]
    public void WhoHasAStretchOfItGoesRoundInThat()
    {
        var (trek, host) = Start();
        var one = One(trek, "nodding")!;
        var (at, motion) = (one.Body.Sphere.Position, host.Of(one));
        var (state, from, to) = (motion.State, AnimationShare.Tick(0.2f, motion.StateLength), AnimationShare.Tick(0.6f, motion.StateLength));
        Assert.Equal(motion.Machine.Actor.StateFor(Body.Talk), state);
        Assert.Equal((from, to - from + 1), (motion.Frame, motion.StretchLength));
        var turns = 0;
        for (var i = 1; i <= 600; i++)
        {
            Tick(trek);
            Assert.Equal((state, from + i % motion.StretchLength), (motion.State, motion.Frame));
            turns += motion.Turned ? 1 : 0;
        }
        Assert.Equal(600 / motion.StretchLength, turns);
        Assert.Equal((at, Vector2.UnitY), (one.Body.Sphere.Position, one.Body.Heading));
    }

    [Fact]
    public void TheyreBackAsTheyLayWithTheirChunkAndComeByAFlagAndARegate()
    {
        var (trek, host) = Start();
        var before = One(trek, "fallen")!;
        Assert.Null(One(trek, "second"));
        trek.Rebuild();
        var after = One(trek, "fallen")!;
        Assert.NotSame(before, after);
        Assert.Equal(before.Body.Sphere.Position, after.Body.Sphere.Position);
        IsHeld(host, after);

        // One whose flag is set comes even where the player stands, as he isn't in their way.
        trek.Player.Sphere.Position += new Vector3(-2, 0, 1.6f);
        trek.Game.Flags.Set(Fallen, true);
        trek.Game.RegateAsked = true;
        Tick(trek);
        IsHeld(host, One(trek, "second")!);
        trek.Game.Flags.Set(Fallen, false);
        trek.Game.RegateAsked = true;
        Tick(trek);
        Assert.Null(One(trek, "second"));
        Assert.Same(after, One(trek, "fallen"));
    }

    /// <summary>The game's guards and most of its townsfolk have no death to lie at the end of; everyone who has one gets to it straight from standing.</summary>
    [Fact]
    public void WhoCanLieDownIsWhoCanDie()
    {
        var (trek, _) = Start();
        Assert.Null(One(trek, "guard")!.Pose);
        var dying = RecordId.Decimal(RecordTypes.Request, Body.Dying);
        bool CanLie(string who) => Poses.For(_set, RecordId.Parse(who))!.Contains(dying);
        Assert.Equal([true, false, false], new[] { Bandit, Commoner, TownGuard }.Select(CanLie));
        foreach (var actor in _set.All<ActorRecord>(RecordTypes.Actor).Where(a => a.States.Any(s => s.Branches.Any(b => b.Number == Body.Dying))))
            Assert.NotNull(actor.StateFor(Body.Dying));
        // No one of the base game's has a pose.
        Assert.DoesNotContain(_set.All<ChunkRecord>(RecordTypes.Chunk).Where(c => c.Id.ToString() != "aidyn:chunk/0/I08").SelectMany(c => c.Objects).OfType<NpcObject>(), n => n.Pose is not null);
    }
}
