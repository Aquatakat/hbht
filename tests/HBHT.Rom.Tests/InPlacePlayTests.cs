using System.Numerics;
using HBHT.Core;
using HBHT.Core.Actors;
using HBHT.Core.Balance;
using HBHT.Core.Chunks;
using HBHT.Core.Cinematics;
using HBHT.Core.Combat;
using HBHT.Core.Controls;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Core.Trek;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>A mod's own person in place of Brenna and of the town guards (docs/formats/actors.md#one-in-place-of-another), brought in as an author would, and then the game's own scenes and battles played with them.</summary>
public sealed class InPlacePlayTests : IDisposable
{
    private static readonly RecordId Brenna = RecordId.Hex(RecordTypes.Entity, 0x0243), Guard = RecordId.Hex(RecordTypes.Entity, 0x0206), New = RecordId.Parse("faces:actor/brenna");

    private readonly TempPlugins _temp = new();
    private readonly Na10Import _fixture;
    private readonly ModSession _session;
    private readonly PluginSet _set;

    public InPlacePlayTests(Na10Import fixture)
    {
        _fixture = fixture;
        // Never saved, so nothing is written beside the import.
        _session = ModSession.New(Path.GetDirectoryName(fixture.Data.Dir)!, new PluginManifest("faces", "Faces", "1.0.0", ["aidyn"]));
        BringIn.Bring(_session, Desktop("brenna.glb"), Brenna);
        BringIn.Bring(_session, Desktop("guard.glb"), Guard);
        _set = _session.Plugins;
    }

    public void Dispose() => _temp.Dispose();

    private string Desktop(string name)
    {
        var path = Path.Combine(_temp.Root, name);
        Directory.CreateDirectory(_temp.Root);
        File.WriteAllBytes(path, MovingModels.Exported("person"));
        return path;
    }

    /// <summary>The game's guards are bystanders, whom a battle leaves out. This has them fight.</summary>
    private PluginSet Fighting()
    {
        _session.Edit("A fight", mod =>
        {
            var guard = mod.GetJson(Guard)!;
            guard["combat"]!["bystander"] = false;
            mod.Set(Guard, guard);
        });
        return _session.Plugins;
    }

    private static string Animation(ActorRecord actor, int state) => actor.StateAt(state)!.Animation.ToString();

    /// <summary>What Alaron's own head does in trek, one of a piece with a new model of him does too, as far as it goes.</summary>
    [Fact]
    public void ANewAlaronLooksAtWhatCatchesHisEye()
    {
        BringIn.Bring(_session, Desktop("alaron.glb"), Ids.Alaron);
        var set = _session.Plugins;
        var look = set.Get<DbRecord>(Ids.Alaron).Body!;
        var (gaze, body) = (new PlayerGaze(set), new Body(new Vector3(0, 1, 0), 0.5f, 1) { Heading = Vector2.UnitY });
        gaze.Step(look, 0, 1, body, null);
        var ahead = gaze.Turn!.Value.Turn;
        for (var i = 0; i < 60; i++)
            gaze.Step(look, 0, 1, body, new Vector3(-10, 1, 0));
        Assert.InRange(gaze.Turn!.Value.Turn - ahead, MathF.Min(50, gaze.Rig!.Head.Reach.Turn) - 10, MathF.Min(50, gaze.Rig.Head.Reach.Turn) + 10);
        Assert.InRange(gaze.Rig.Head.Reach.Turn, 20, 80);
    }

    [Fact]
    public void TheGameIsWholeWithThem()
    {
        var report = _session.CheckRest().Report;
        Assert.True(report.IsClean, report.Describe());
        // The one thing the game has Brenna do in a scene, she couldn't before either, so there's nothing to say.
        Assert.Empty(ModNotes.Of(_session));
        foreach (var who in new[] { Brenna, Guard })
        {
            var (was, body) = (_fixture.Data.Set.Get<DbRecord>(who).Body!, _set.Get<DbRecord>(who).Body!);
            Assert.Equal((was.Actor, was.Radius, was.Scale, was.TrekRadius), (body.Actor, body.Radius, body.Scale, body.TrekRadius));
            Assert.Equal(1.7f, body.Height, 0.01f);
        }
    }

    /// <summary>Under another name she's Brenna still, animations and all, and her file brought in again is the same one (docs/systems/mod-writer.md#renaming).</summary>
    [Fact]
    public void RenamedSheStaysInHerPlaceAndIsBroughtInAgain()
    {
        var states = _set.Get<ActorRecord>(New).States.Count;
        var done = new RecordRename(_session, New).Do("the_captain");
        Assert.True(done.Renamed.Count > 4);
        var old = _set.Get<DbRecord>(Brenna).Body!.Actor;
        void IsHer()
        {
            Assert.Equal("faces:actor/the_captain", _session.Mod!.GetJson(old)!["replacedBy"]!.ToString());
            var her = _session.Plugins.Get<ActorRecord>(old);
            Assert.Equal((RecordId.Parse("faces:scene/the_captain"), states), (her.Scene, her.States.Count));
            Assert.All(her.States, s => Assert.StartsWith("faces:animation/the_captain_", s.Animation.ToString(), StringComparison.Ordinal));
            var report = _session.CheckRest().Report;
            Assert.True(report.IsClean, report.Describe());
            // It moves as it's asked to.
            var motion = ActorMotion.AsDrawn(_session.Plugins, her, new Lcg(0))!;
            Assert.NotNull(motion.Machine.Actor.StateAt(motion.Machine.State));
        }
        IsHer();
        var assets = _session.Mod!.Assets;
        BringIn.Bring(_session, Desktop("brenna.glb"), Brenna);
        IsHer();
        Assert.Equal(assets, _session.Mod.Assets);
        SheFightsAs("the_captain");
    }

    /// <summary>The scene she's found again in, and the one that asks of her what neither model can do, from beginning to end.</summary>
    [Theory]
    [InlineData("aidyn:script/0x03AD")]
    [InlineData("aidyn:script/0x03E1")]
    public void HerCutScenesPlayToTheirEnd(string id)
    {
        var script = _set.Get<ScriptRecord>(RecordId.Parse(id));
        var (chunk, from) = _fixture.Data.ChunkRecords.SelectMany(c => c.Objects.OfType<ScriptObject>(), (c, o) => (Chunk: c, From: o)).First(s => s.From.Plays == script.Id && s.From.Stage is not null);
        // With her in the party, as the second asks.
        var scene = new CutScene(StorySaves.Game(_set, 'A'), script, new ScriptStart(from.Marks, chunk.ObjectId(from.Index)), MovementCompare.Stage(_set, from.Stage!.Value)!);
        var (motions, played) = (new Dictionary<CutSceneActor, ActorMotion>(), new HashSet<string>());
        scene.Start();
        var ticks = 0;
        for (; !scene.Over && ticks < 100_000; ticks++)
        {
            if (scene.Accepts && scene.Page is { } page)
                scene.Press(page.Choices.Count > 0 && scene.Runner.Wait != ScriptWait.Player ? () => scene.Runner.Choose(0) : scene.Runner.Continue);
            scene.Tick(actor => motions.TryGetValue(actor, out var motion) ? motion : motions[actor] = ActorMotion.AsDrawn(_set, _set.Get<ActorRecord>(actor.Look.Actor), new Lcg(1))!);
            if (scene.Actor(Brenna) is { } her && motions.TryGetValue(her, out var hers))
                played.Add(hers.Machine.Actor.StateAt(hers.Machine.State)!.Animation.ToString());
        }
        Assert.True(scene.Over, $"Not over after {ticks} ticks, waiting for {scene.Runner.Wait}.");
        Assert.NotEmpty(played);
        Assert.All(played, a => Assert.StartsWith("faces:animation/brenna_", a));
    }

    /// <summary>In a composed shot one with fingers closes them on what they take over some ticks, whichever tick it's put at first, and has them closed from the start on what they begin with; and what's written out to Blender has them so (docs/formats/actors.md#grips).</summary>
    [Fact]
    public void AShotsHandsCloseOnWhatTheyTake()
    {
        File.WriteAllBytes(Path.Combine(_temp.Root, "fingers.glb"), MovingModels.Exported("person_grips"));
        BringIn.Bring(_session, Path.Combine(_temp.Root, "fingers.glb"), Brenna);
        var set = _session.Plugins;
        var actor = set.Get<ActorRecord>(set.Get<DbRecord>(Brenna).Body!.Actor);
        var staff = RecordId.Hex(RecordTypes.Item, 0x0721);
        var hand = ActorGrips.For(set, actor)!.Hands.First();
        Assert.True(hand.IsRight);

        var takes = With(new ShotHold(60, staff), new ShotHold(120));
        Assert.Null(takes.FingersAt(59));
        Assert.Null(takes.FingersAt(140));
        var held = Assert.Single(takes.FingersAt(100)!);
        Assert.Equal((Grips.Haft, 1f), (held.Pose!.Grip!.Value, held.Share));
        Assert.InRange(takes.FingersAt(62)!.Single().Share, 0.01f, 0.5f);
        Assert.Equal(2, takes.FingersAt(123)!.Count);
        Assert.Equal(1, Assert.Single(With(new ShotHold(0, staff)).FingersAt(0)!).Share);

        var skeleton = ActorScenes.Of(set).Get(actor.Scene)!.Skeleton;
        var (node, turn) = held.Pose.Turns.First();
        var idle = actor.StateAt(actor.InitialState)!.Animation;
        Assert.NotEqual(skeleton.At(skeleton.Find(node), idle, 0), skeleton.At(skeleton.Find(node), idle, 0, fingers: [held]));
        // Not what's above them.
        var palm = skeleton.Find(SceneNames.Transform(hand.Hand));
        Assert.Equal(skeleton.At(palm, idle, 0), skeleton.At(palm, idle, 0, fingers: [held]));

        ShotActor With(params ShotHold[] holds) => new(set, new ShotMember("one", [new ShotPathKey(0, Vector3.Zero)], Brenna, Holds: holds), ScriptCast.Of(GameState.NewGame(set)), _ => null, default, 1);
    }

    private sealed class Host(PluginSet plugins) : NullTrekHost
    {
        private readonly Dictionary<Wanderer, ActorMotion> _motions = [];

        public ActorMotion Of(Wanderer wanderer) => _motions.TryGetValue(wanderer, out var motion) ? motion
            : _motions[wanderer] = ActorMotion.AsDrawn(plugins, plugins.Get<ActorRecord>(wanderer.Look.Actor), new Lcg(), wanderer.Pose)!;

        public override IRootMotion Motion(Wanderer wanderer) => Of(wanderer);
    }

    /// <summary>A guard of the game's, where the game has him, says what he says with the new one's Talk.</summary>
    [Fact]
    public void AGuardTalksWithHisOwnHands()
    {
        var chunk = _set.Get<ChunkRecord>(RecordId.Parse("aidyn:chunk/0/I13"));
        var post = chunk.Objects.OfType<NpcObject>().First(n => n.Entity == Guard);
        var (game, host, mapSet) = (GameState.NewGame(_set), new Host(_set), _set.Get<MapSetRecord>(RecordId.Decimal(RecordTypes.MapSet, 0)));
        var trek = GameSession.Start(game, host, new ZoneEngine(game, new ChunkStreamer(_set, game, new CollisionWorld(), mapSet, new VisibleWorld())),
            GameStart.OfNewGame(_set) with { Set = mapSet, Chunk = "I13", Local = post.Position + new Vector3(0, 1, 2) }).Trek;
        trek.Peaceful = true;
        var guard = trek.Wanderers.All.Single(w => w.Map.Record.ObjectId(w.Party) == chunk.ObjectId(post.Index));
        for (var tick = 0; tick < 60; tick++)
            trek.Tick(() => new PlayerInput(Vector2.Zero));
        ((IMapObjectHost)trek).Talk(guard.Map, guard.Party);
        Assert.NotNull(trek.Conversation?.Runner.Page);
        var played = new HashSet<string>();
        for (var tick = 0; tick < 300; tick++)
        {
            // Alaron has the first word.
            if (tick % 100 == 50 && trek.Conversation is not null)
                trek.Press(MenuAction.Accept);
            trek.Tick(() => new PlayerInput(Vector2.Zero));
            var machine = host.Of(guard).Machine;
            played.Add(Animation(machine.Actor, machine.State));
        }
        Assert.Contains("faces:animation/guard_talk", played);
    }

    /// <summary>She swings with an animation of her own, her blow lands when her own model's does, and what she holds is in her hand.</summary>
    [Fact]
    public void SheFightsWithHerOwnAnimations() => SheFightsAs("brenna");

    private void SheFightsAs(string key)
    {
        var built = TestBattles.Plain(Fighting(), enemies: [new PartyEnemy(Guard, 2, 2)]);
        var her = built.Battle.Combatants.Single(c => c.Sheet.Name == "Brenna");
        var guard = built.Battle.Combatants.First(c => !c.Party);
        foreach (var (who, name) in new[] { (her, key), (guard, "guard") })
        {
            var actor = who.Actor!.Machine.Actor;
            Assert.Equal($"faces:animation/{name}_attack", Animation(actor, actor.StateFor(12)!.Value));
            Assert.Equal($"faces:animation/{name}_die", Animation(actor, actor.StateFor(Battle.DeathRequest)!.Value));
            var hand = who.Actor.Locator(0);
            Assert.NotNull(hand);
            Assert.InRange(hand.Value.Translation.Y, 0.7f, 1.1f);
        }
    }

    [Fact]
    public void BattlesArePlayedThrough()
    {
        var set = Fighting();
        var save = StorySaves.Game(set, 'A').Save();
        Parallel.For(1, 5, seed =>
        {
            var setup = FightSetup.Of(new BattleSetup(BattleSource.Wanderer, null, null, null, [new PartyEnemy(Guard, 4, 4)], Arena: Battlefield.Chunk(3), Ambush: false, CutScene: false, EncounterFlag: null, Approach: 0, Pace: 2)
                { Size = (4, 4) });
            var result = FightRunner.Play(set, save, setup, (uint)seed, PartyPolicies.All["player"](), SessionSettings.Original);
            Assert.NotEqual(FightEnd.Stalemate, result.End);
            Assert.True(result.Dealt > 0);
        });
    }

    /// <summary>Two feet to a stride, each heard as it comes down, where the game's own say it once at the end of each step.</summary>
    [Fact]
    public void HerStepsAreWhereHerFeetComeDown()
    {
        var motion = ActorMotion.AsDrawn(_set, _set.Get<ActorRecord>(_set.Get<DbRecord>(Brenna).Body!.Actor), new Lcg(0))!;
        var falls = motion.StepsIn(Body.Walk);
        Assert.Equal(2, falls!.Count);
        Assert.Equal(0.5f, falls[1] - falls[0], 0.06f);
        Assert.Null(ActorMotion.AsDrawn(_fixture.Data.Set, _fixture.Data.Set.Get<ActorRecord>(_set.Get<DbRecord>(Brenna).Body!.Actor), new Lcg(0))!.StepsIn(Body.Walk));
        Assert.Equal(New, _set.ActorAsWritten(_set.Get<DbRecord>(Brenna).Body!.Actor)!.ReplacedBy);
    }
}
