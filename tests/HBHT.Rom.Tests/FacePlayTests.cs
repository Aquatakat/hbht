using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Core;
using HBHT.Core.Actors;
using HBHT.Core.Chunks;
using HBHT.Core.Cinematics;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Scripts;
using HBHT.Core.Staging;
using HBHT.Core.Trek;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>A mod's own person with eyes and a face (docs/formats/actors.md#heads and #expressions), in cut-scenes, composed shots, talk and trek, over NA 1.0's import.</summary>
public sealed class FacePlayTests : IDisposable
{
    private static readonly RecordId Mira = RecordId.Parse("faces:entity/mira"), M07 = RecordId.Parse("aidyn:chunk/0/M07"), Smile = RecordId.Parse("hbht:expression/smile"), Angry = RecordId.Parse("hbht:expression/angry");

    private readonly TempPlugins _temp = new();
    private readonly ModSession _session;

    public FacePlayTests(Na10Import fixture)
    {
        // Never saved, so nothing is written beside the import.
        _session = ModSession.New(Path.GetDirectoryName(fixture.Data.Dir)!, new PluginManifest("faces", "Faces", "1.0.0", ["aidyn"]));
        BringIn.Bring(_session, Desktop("mira.glb"), RecordId.Parse("faces:scene/mira"));
        Put("""{ "id": "faces:entity/mira", "name": "Mira", "body": { "actor": "faces:actor/mira", "radius": 0.5, "scale": 1, "height": 1.71 } }""");
    }

    public void Dispose() => _temp.Dispose();

    private PluginSet Set => _session.Plugins;

    private string Desktop(string name)
    {
        Directory.CreateDirectory(_temp.Root);
        var path = Path.Combine(_temp.Root, name);
        File.WriteAllBytes(path, MovingModels.Exported("person_face"));
        return path;
    }

    private void Put(string json) => _session.Edit("Put", mod => mod.Set(RecordId.Parse((string)JsonNode.Parse(json)!["id"]!), JsonNode.Parse(json)!.AsObject()));

    private ActorRecord Actor => Set.Get<ActorRecord>(RecordId.Parse("faces:actor/mira"));

    private void Clean()
    {
        var report = _session.CheckRest().Report;
        Assert.True(report.IsClean, report.Describe());
    }

    // ---- Eyes --------------------------------------------------------------------------------------------------------------

    private static Vector3 Ahead(HeadStand stand, HeadTurn head, float degrees, float far = 6) =>
        stand.Eyes + far * Vector3.Transform(new Vector3(-MathF.Sin(degrees * MathF.PI / 180), 0, MathF.Cos(degrees * MathF.PI / 180)), stand.Body);

    /// <summary>With each eye turned as it says, its middle stays where it was and what it faces is the place.</summary>
    [Theory]
    [InlineData(0, 20)]
    [InlineData(40, 60)]
    [InlineData(-30, -10)]
    public void AnEyeFacesWhatItLooksAt(float head, float place)
    {
        var rig = HeadRig.For(Set, Actor)!;
        Assert.True(rig.HasEyes);
        foreach (var clock in new[] { 1, 40 })
        {
            var stand = rig.Stand(0, clock)!.Value;
            var (to, at) = (new HeadTurn(head, 5, 0), Ahead(stand, default, place));
            var moved = HeadRig.Move(stand, to);
            for (var eye = 0; eye < 2; eye++)
            {
                var turn = rig.EyeToward(stand, to, eye, at);
                Assert.InRange(MathF.Abs(turn.Turn), 10, EyeReach.Usual.Turn);
                var move = HeadRig.EyeMove(stand, to, eye, turn);
                var middle = Vector3.Transform(eye == 0 ? stand.First : stand.Second, moved);
                Assert.True(Vector3.Distance(middle, Vector3.Transform(middle, move)) < 1e-4f);
                var faces = Vector3.Normalize(Vector3.TransformNormal(Vector3.TransformNormal(Vector3.Transform(Vector3.UnitZ, stand.Body * Turned(stand.Own)), moved), move));
                Assert.True(Vector3.Dot(faces, Vector3.Normalize(at - middle)) > 0.9999f);
            }
        }

        static Quaternion Turned(HeadTurn t) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, -t.Turn * MathF.PI / 180) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, t.Nod * MathF.PI / 180) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, t.Tilt * MathF.PI / 180);
    }

    /// <summary>What goes round behind is given up on from either side without a jump, whichever way the head is.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(60)]
    public void EyesNeverJumpAsSomethingGoesRound(float head)
    {
        var rig = HeadRig.For(Set, Actor)!;
        var stand = rig.Stand(0, 1)!.Value;
        var turns = Enumerable.Range(0, 721).Select(i => rig.EyeToward(stand, new HeadTurn(head, 0, 0), 0, Ahead(stand, default, i / 2f)).Turn).ToList();
        Assert.Equal(EyeReach.Usual.Turn, turns.Max(), 0.5f);
        Assert.Equal(-EyeReach.Usual.Turn, turns.Min(), 0.5f);
        Assert.InRange(turns.Zip(turns.Skip(1), (a, b) => MathF.Abs(a - b)).Max(), 0, 1.6f);
    }

    /// <summary>The eyes are there while the head has hardly set off, and in the middle once it has come round; what the head can't reach they go on to; and a glance moves nothing else, and ends with them back.</summary>
    [Fact]
    public void EyesGoFirstAndComeBackAsTheHeadArrives()
    {
        var rig = HeadRig.For(Set, Actor)!;
        var stand = rig.Stand(0, 1)!.Value;
        HeadLook Look(int tick, float? place, float turn = 0, bool eyes = false) => new(tick, 20, place is { } p ? _ => Ahead(stand, default, p) : null, new HeadTurn(turn, 0, 0), eyes);
        Gaze? At(int tick, params HeadLook[] looks)
        {
            var (heads, eyes) = (new List<HeadLook>(), new List<HeadLook>());
            foreach (var look in looks)
            {
                eyes.Add(HeadLooks.ForEyes(look, heads.Count > 0 ? heads[^1] : null));
                if (!look.EyesOnly)
                    heads.Add(look);
            }
            return HeadLooks.At(heads, eyes, tick, rig, stand);
        }
        foreach (var look in new[] { Look(10, 30), Look(10, null, 30) })
        {
            Assert.Null(At(9, look));
            var soon = At(16, look)!.Value;
            Assert.InRange(soon.Head!.Value.Turn, 2, 12);
            Assert.InRange(soon.First.Turn, 15, 30);
            var there = At(30, look)!.Value;
            Assert.Equal(30, there.Head!.Value.Turn, 0.5f);
            Assert.InRange(MathF.Abs(there.First.Turn), 0, 1.5f);
        }
        var far = At(60, Look(10, 95))!.Value;
        Assert.Equal(rig.Head.Reach.Turn, far.Head!.Value.Turn, 0.1f);
        Assert.InRange(far.First.Turn, 95 - rig.Head.Reach.Turn - 4, EyeReach.Usual.Turn);
        // And back: the eyes ahead of it, and then nothing at all.
        Assert.InRange(At(66, Look(10, 30), Look(60, null))!.Value.First.Turn, -30, -10);
        Assert.Null(At(80, Look(10, 30), Look(60, null)));
        var glance = At(40, Look(10, 25, eyes: true))!.Value;
        Assert.Null(glance.Head);
        Assert.InRange(glance.First.Turn, 22, 28);
        Assert.Null(At(70, Look(10, 25, eyes: true), Look(60, null, eyes: true)));
        // A glance aside from someone that's being looked at ends with them looked at again.
        var after = At(100, Look(10, 95), Look(40, 60, eyes: true), Look(80, null, eyes: true))!.Value;
        Assert.Equal(far.First.Turn, after.First.Turn, 0.5f);
        Assert.Equal(far.Head, after.Head);
    }

    // ---- In a composed shot ------------------------------------------------------------------------------------------------

    private ShotPlay Play()
    {
        Put("""
            { "id": "faces:shot/close", "place": { "chunk": "aidyn:chunk/6/E03" }, "cast": [
                { "key": "mira", "entity": "faces:entity/mira", "path": [{ "tick": 0, "position": [4.4, 0, 5.2], "facing": [0, 0, 1] }],
                  "cues": [{ "tick": 100, "request": "aidyn:request/4", "mode": "Repeated" }],
                  "looks": [{ "tick": 10, "at": "he" }, { "tick": 60, "position": [1, 1, 6], "eyesOnly": true }, { "tick": 90, "eyesOnly": true }, { "tick": 140 }],
                  "expressions": [{ "tick": 20, "expression": "hbht:expression/smile" }, { "tick": 26, "expression": "hbht:expression/angry", "strength": 0.5 }, { "tick": 150, "ticks": 0 }] },
                { "key": "he", "entity": "aidyn:entity/0x023F", "path": [{ "tick": 0, "position": [2.4, 0, 7.5] }, { "tick": 60, "position": [2.4, 0, 7.5] }, { "tick": 160, "position": [6, 0, 7.5] }] } ],
              "camera": { "path": [{ "tick": 0, "position": [4.4, 1.6, 9], "aimAt": "mira" }] } }
            """);
        Clean();
        var record = Set.Get<ShotRecord>(RecordId.Parse("faces:shot/close"));
        return new ShotPlay(Set, new ShotStage(Set, GameState.NewGame(Set).Save(), record), record);
    }

    [Fact]
    public void AFaceInAShotIsTheSameInWhateverOrderItsShown()
    {
        var (one, other) = (Play(), Play());
        var rig = FaceRig.For(Set, Actor)!;
        string At(ShotPlay play, int tick)
        {
            var (her, into) = (play.Cast[0], new float[rig.Shapes.Count]);
            var pose = her.At(tick);
            var (shows, blink) = (her.ShowsAt(tick), rig.BlinkAt(pose.State, her.Seed, tick));
            rig.Weigh(pose.State, pose.Clock, shows, blink, into);
            return $"{her.GazeAt(tick)} {string.Join(',', into)} {string.Join(',', rig.Bones(shows, blink))}";
        }
        var played = Enumerable.Range(0, 260).Select(t => At(one, t)).ToList();
        foreach (var tick in new Random(4).GetItems(Enumerable.Range(0, 260).ToArray(), 80))
            Assert.Equal(played[tick], At(other, tick));
        Assert.Equal((0, 0.5f), (one.Cast[0].ShowsAt(120)!.Of(Smile), one.Cast[0].ShowsAt(120)!.Of(Angry)));
        Assert.Null(one.Cast[0].ShowsAt(150));
        // He's painted, as all of the game's are.
        Assert.Null(FaceRig.For(Set, Set.Get<ActorRecord>(Set.Get<DbRecord>(Ids.Alaron).Body!.Actor)));
        Assert.NotEqual(one.Cast[0].GazeAt(80)!.Value.First, one.Cast[0].GazeAt(58)!.Value.First);
    }

    /// <summary>An animation's own mouth goes on under an expression, and the two of them come to no more than all of it.</summary>
    [Fact]
    public void AnExpressionIsOverWhatTheAnimationDoes()
    {
        _session.Edit("Say", mod => mod.Change(Actor.Id, r => r["expressions"] = JsonNode.Parse("""[{ "expression": "hbht:expression/surprised", "shapes": { "mouth_open": 0.6 }, "pose": "Surprised" }]""")));
        var rig = FaceRig.For(Set, Actor)!;
        var talk = Actor.States.Single(s => s.Animation.Key == "mira_talk").Index;
        var shows = new FaceMix([(RecordId.Parse("hbht:expression/surprised"), 1)]);
        float Open(int clock, FaceMix? with)
        {
            var into = new float[rig.Shapes.Count];
            rig.Weigh(talk, clock, with, 0, into);
            return into[5];
        }
        Assert.Equal((1f, 1f), (Open(27, null), Open(27, shows)), (a, b) => MathF.Abs(a.Item1 - b.Item1) + MathF.Abs(a.Item2 - b.Item2) < 0.02f);
        Assert.Equal(Open(17, null) + 0.6f, Open(17, shows), 0.001f);
        Assert.Equal(3, rig.Bones(shows, 0).Count());
        Assert.Empty(rig.Bones(null, 1));
    }

    /// <summary>The dead don't blink, nor does one whose record says not to; and who's told to shut their eyes keeps them shut.</summary>
    [Fact]
    public void NobodyDeadBlinks()
    {
        var rig = FaceRig.For(Set, Actor)!;
        int State(string key) => Actor.States.Single(s => s.Animation.Key == $"mira_{key}").Index;
        float Most(FaceRig of, int state) => Enumerable.Range(0, 1000).Max(t => of.BlinkAt(state, 7, t));
        Assert.Equal((1, 1, 0), (Most(rig, State("idle")), Most(rig, State("walk")), Most(rig, State("die"))));
        var into = new float[rig.Shapes.Count];
        rig.Weigh(State("idle"), 1, new FaceMix([(Expressions.Blink, 1)]), 0.5f, into);
        Assert.Equal([1, 1], into.Take(2));
        _session.Edit("Stare", mod => mod.Change(Actor.Id, r => r["unblinking"] = true));
        Clean();
        Assert.Equal(0, Most(FaceRig.For(Set, Actor)!, State("idle")));
    }

    // ---- In a cut-scene ----------------------------------------------------------------------------------------------------

    [Fact]
    public void SomeoneInACutSceneLooksWithTheirEyesAndShowsWhatTheyreTold()
    {
        Put("""
            { "id": "faces:script/dusk", "number": 0, "mode": "Cutscene", "entities": ["faces:entity/mira", "aidyn:entity/0x023F"], "nodes": [
                { "index": 0, "kind": "Line", "text": "", "links": [1], "setup": [
                  { "op": "actor.spawn", "entity": "faces:entity/mira", "mark": 3001 }, { "op": "actor.spawn", "entity": "aidyn:entity/0x023F", "mark": 3002 }, { "op": "camera.cutTo", "mark": 3003 }, { "op": "actor.face", "entity": "faces:entity/mira", "mark": 3005 } ],
                  "effect": { "op": "script.wait", "ticks": 40 } },
                { "index": 1, "kind": "Line", "text": "", "links": [2], "setup": [
                  { "op": "actor.look", "entity": "faces:entity/mira", "at": "aidyn:entity/0x023F" }, { "op": "actor.express", "entity": "faces:entity/mira", "expression": "hbht:expression/smile", "ticks": 10 },
                  { "op": "actor.express", "entity": "aidyn:entity/0x023F", "expression": "hbht:expression/smile" } ], "effect": { "op": "script.wait", "ticks": 40 } },
                { "index": 2, "kind": "Line", "text": "", "links": [3], "setup": [ { "op": "actor.look", "entity": "faces:entity/mira", "turn": -15, "eyesOnly": true }, { "op": "actor.express", "entity": "faces:entity/mira" } ], "effect": { "op": "script.wait", "ticks": 40 } },
                { "index": 3, "kind": "Line", "text": "", "effect": { "op": "script.end" } } ] }
            """);
        _session.Edit("Marks", mod => mod.Change(M07, r =>
        {
            foreach (var (n, x, z) in new[] { (3001, 40f, 56f), (3002, 44f, 58f), (3003, 41f, 50.6f), (3005, 46f, 56f) })
                r["objects"]!.AsArray().Add(JsonNode.Parse(FormattableString.Invariant($$"""{ "type": "referencePoint", "index": "faces:m{{n}}", "position": [{{x}}, -26.2, {{z}}], "radius": 1, "mark": {{n}}, "key": "" }""")));
        }));
        Clean();
        var run = new StageRun(new StageGiven(Set, GameState.NewGame(Set).Save() with { Plugins = [] }, new Dictionary<RecordId, int>()), new StageStart(RecordId.Parse("faces:script/dusk"), new ScriptStart(), M07, null), StageRoute.Natural);
        while (run.Step())
            Assert.True(run.Film.Frames.Count < 5000);
        Assert.Empty(run.Film.Problems.ToList());
        var hers = run.Film.Frames.ToList().Where(f => f.Bodies.Length == 2).Select(f => f.Bodies[0]).ToList();
        var first = hers.FindIndex(b => b.Gaze is not null);
        // Her eyes are well on their way as her head sets off, and come back as it arrives.
        Assert.True(MathF.Abs(hers[first + 5].Gaze!.Value.First.Turn) > 2 * MathF.Abs(hers[first + 5].Gaze!.Value.Head!.Value.Turn));
        Assert.InRange(MathF.Abs(hers[first + 25].Gaze!.Value.First.Turn), 0, 3);
        Assert.Equal(1, hers[first + 25].Shows!.Of(Smile));
        // A glance, with her head still on him, and her face as it was.
        var (before, last) = (hers[first + 30], hers[^1]);
        Assert.Equal(-15, last.Gaze!.Value.First.Turn, 0.1f);
        Assert.Equal(before.Gaze!.Value.Head!.Value.Turn, last.Gaze!.Value.Head!.Value.Turn, 6f);
        Assert.Null(last.Shows);
        Assert.Equal(hers.Count - 1, hers[^1].Age - hers[0].Age);
    }

    // ---- In trek -----------------------------------------------------------------------------------------------------------

    private sealed class Quiet : IScriptHost
    {
        public void Cue(ScriptCue cue)
        {
        }
    }

    /// <summary>Those talking in trek have what the talk says, the leader by their place, and lose it as it ends.</summary>
    [Fact]
    public void ThoseWhoTalkInTrekShowWhatTheTalkSays()
    {
        Put("""
            { "id": "faces:script/talk", "number": 0, "mode": "Conversation", "nodes": [
                { "index": 0, "kind": "Line", "text": "You!", "speaker": "faces:entity/mira", "links": [1], "setup": [ { "op": "actor.express", "entity": "faces:entity/mira", "expression": "hbht:expression/smile" },
                  { "op": "actor.express", "entity": "hbht:who/leader", "expression": "hbht:expression/angry" }, { "op": "actor.express", "entity": "aidyn:entity/0x0243", "expression": "hbht:expression/angry" } ] },
                { "index": 1, "kind": "Line", "text": "Go on.", "speaker": "faces:entity/mira", "setup": [ { "op": "actor.express", "entity": "faces:entity/mira", "expression": "hbht:expression/angry" } ], "effect": { "op": "script.end" } } ] }
            """);
        Clean();
        var game = GameState.NewGame(Set);
        var mapId = Ids.Chunk(0, "K11");
        var home = ChunkRecord.ObjectId(mapId, 0);
        var map = LoadedMap.Activate(TestChunk.Of(mapId, [new WanderNodeObject(0, new Vector3(10, 0, 10), 0, null, 1, 0, 0, 1000, WanderFlags.Move, []),
            new NpcObject(1, new Vector3(10, 0, 10), 20, null, Mira, home, PartyFlags.Walks, RecordId.Parse("faces:script/talk"))]), Worlds.Chunk(), game.Flags, game.Memory, Kinds.Container, game.Party, new HBHT.Core.Rng.Lcg());
        var wanderers = new Wanderers(Set);
        var her = Assert.Single(wanderers.Load(map, 100, Worlds.Ground(-50, 80), game.Memory));
        var (player, face) = (new PlayerMotion(new Vector3(8, 0.5f, 8), Vector2.UnitY), new FaceShown());
        var talk = Conversation.TalkTo(game, her, new Quiet(), player, face)!;
        void Pass(int ticks)
        {
            for (var i = 0; i < ticks; i++)
            {
                talk.Tick();
                her.Shows.Step();
                face.Step();
            }
        }
        Pass(20);
        Assert.Equal((1, 0, 1), (her.Shows.Now!.Of(Smile), her.Shows.Now.Of(Angry), face.Now!.Of(Angry)));
        talk.Press(talk.Runner.Continue);
        Pass(20);
        Assert.Equal((0, 1), (her.Shows.Now!.Of(Smile), her.Shows.Now.Of(Angry)));
        talk.Press(talk.Runner.Continue);
        Assert.True(talk.Ended);
        talk.End(wanderers, new HBHT.Core.Cameras.FollowCamera(player.Sphere.Position, Vector2.UnitY));
        Pass(20);
        Assert.Null(her.Shows.Now);
        Assert.Null(face.Now);
    }

    /// <summary>A new Alaron's eyes are on what catches his eye before his head is, and stay on it with his head part of the way round, and go back to the middle as there's nothing.</summary>
    [Fact]
    public void ANewAlaronsEyesGoAheadOfHisHead()
    {
        BringIn.Bring(_session, Desktop("alaron.glb"), Ids.Alaron);
        var look = Set.Get<DbRecord>(Ids.Alaron).Body!;
        var (gaze, body) = (new PlayerGaze(Set), new Body(new Vector3(0, 1, 0), 0.5f, 1) { Heading = Vector2.UnitY });
        void Look(int ticks, Vector3? at)
        {
            for (var i = 0; i < ticks; i++)
                gaze.Step(look, 0, 1, body, at);
        }
        Look(5, null);
        Assert.Equal(default, gaze.Gaze!.Value.First);
        var place = new Vector3(-4, 2.2f, 5);
        Look(5, place);
        Assert.InRange(gaze.Gaze!.Value.First.Turn, 15, EyeReach.Usual.Turn);
        Look(60, place);
        Assert.InRange(gaze.Gaze!.Value.First.Turn, 12, 28);
        Look(60, null);
        Assert.Equal(default, gaze.Gaze!.Value.First);
    }
}
