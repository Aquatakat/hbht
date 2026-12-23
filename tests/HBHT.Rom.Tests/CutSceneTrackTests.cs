using System.Numerics;
using HBHT.Core;
using HBHT.Core.Actors;
using HBHT.Core.Headless;
using HBHT.Core.Movement;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// Cut-scenes with side tracks (docs/systems/scripts.md#tracks) and a camera that goes round (docs/systems/scripts.md#going-round), a mod's over NA 1.0's import: the base game's people, moved by their
/// own animations, on a flat stage. <c>ScriptTrackTests</c> has the runner's own rules.
/// </summary>
public sealed class CutSceneTrackTests(Na10Import fixture) : IDisposable
{
    private static readonly Vector3 Corner = new(100, 0, 100);

    /// <summary>The marks from 1, in the stage's coordinates: two who talk, two camera places, two far ends and a door.</summary>
    private static readonly Vector3[] Marks = [new(40, 0, 50), new(43, 0, 50), new(41.5f, 1.6f, 44), new(50, 3, 60), new(30, 0, 50), new(53, 0, 50), new(41.5f, 0, 56), new(40.4f, 0, 50), new(42.6f, 0, 50)];

    private static readonly RecordId Alaron = Ids.Alaron, Brenna = Entity(0x0243), Commoner = Entity(0x022F), Door = RecordId.Parse("play:entity/door");

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>A cut-scene of a mod's, loaded with nothing wrong with it, on the stage.</summary>
    private CutScene Scene(string nodes, string more = "", bool isSound = true)
    {
        var set = fixture.Data.With(_temp, ("play", $$"""
            [ { "id": "play:entity/door", "name": "Door", "body": { "actor": "aidyn:actor/0x0CD9", "radius": 0.5, "scale": 1, "height": 2 } }, {{more}}
              { "id": "play:script/scene", "number": 0, "mode": "Cutscene", "entities": ["aidyn:entity/0x023F", "aidyn:entity/0x0243", "aidyn:entity/0x022F", "play:entity/door"], "nodes": [ {{nodes}} ] } ]
            """));
        if (isSound)
            Assert.True(set.ValidateHeld(unread: false).IsClean, set.ValidateHeld(unread: false).Describe());
        var map = new MapSetRecord(RecordId.Decimal(RecordTypes.MapSet, 99), "Test", 100);
        var chunk = new ChunkRecord(ChunkRecord.IdOf(99, 1, 1), map.Id, 1, 1, RecordId.Decimal(RecordTypes.Terrain, 0),
            [.. Marks.Select((m, i) => (MapObject)new ReferencePointObject(i + 1, m, 1, null, i + 1, $"point {i + 1}", null))]);
        var scene = new CutScene(GameState.NewGame(set), set.Get<ScriptRecord>(RecordId.Parse("play:script/scene")), new ScriptStart(), new CutSceneStage(map, chunk, Worlds.Ground(0, 100, Corner)));
        _set = set;
        scene.Start();
        return scene;
    }

    private PluginSet _set = null!;
    private readonly Dictionary<CutSceneActor, IActorMotion> _motions = [];

    private IActorMotion Motion(CutSceneActor actor)
    {
        if (!_motions.TryGetValue(actor, out var motion))
        {
            var record = _set.Get<ActorRecord>(actor.Look.Actor);
            _motions[actor] = motion = new ActorMotion(record, ActorClips.For(_set, record.Scene, record.RootTransform)!, new Lcg(1));
        }
        return motion;
    }

    private void Tick(CutScene scene, int n = 1)
    {
        for (var i = 0; i < n; i++)
            scene.Tick(Motion);
    }

    /// <summary>Ticks until something's so, and says how many it took.</summary>
    private int Until(CutScene scene, Func<bool> isSo, int most = 2000)
    {
        for (var i = 0; i < most; i++)
        {
            if (isSo())
                return i;
            Tick(scene);
        }
        Assert.Fail($"It didn't come about in {most} ticks: {scene.Runner.Status} {scene.Runner.Wait}, {string.Join(", ", scene.Runner.Tracks.Select(t => $"{t} {t.Rounds} {t.Runner.Wait}"))}, {string.Join(", ", scene.Actors.Select(a => $"{a.Entity.Key} {a.Body.Sphere.Position - Corner}"))}");
        return most;
    }

    private static void Read(CutScene scene) => Assert.True(scene.Press(scene.Runner.Continue), $"{scene.Runner.Status} {scene.Runner.Wait}");

    private static Vector3 At(int mark) => Corner + Marks[mark - 1];

    private static float Across(Vector3 a, Vector3 b) => Vector2.Distance(new(a.X, a.Z), new(b.X, b.Z));

    private static string? Text(CutScene scene) => scene.Page?.Line.Text;

    private const string Two = """
        { "op": "actor.spawn", "entity": "aidyn:entity/0x023F", "mark": 1 }, { "op": "actor.spawn", "entity": "aidyn:entity/0x0243", "mark": 2 },
        { "op": "actor.face", "entity": "aidyn:entity/0x023F", "mark": 2 }, { "op": "actor.face", "entity": "aidyn:entity/0x0243", "mark": 1 },
        { "op": "camera.cutTo", "mark": 3 }, { "op": "camera.lookAt", "entity": "aidyn:entity/0x023F", "and": "aidyn:entity/0x0243" }
        """;

    // ---- The scenes ---------------------------------------------------------------------------------------------------------

    /// <summary>Two people talk while the camera goes slowly round them for as long as the player takes, and it cuts as they're done.</summary>
    [Theory]
    [InlineData("""{ "op": "track.start", "track": "camera", "node": 5 }""")]
    [InlineData("""{ "op": "camera.goRound", "entity": "aidyn:entity/0x023F", "and": "aidyn:entity/0x0243", "degrees": 90, "ticks": 900, "loops": true }""")]
    public void TheCameraGoesRoundTwoWhoTalkForAsLongAsThePlayerTakes(string goes)
    {
        foreach (var reading in new[] { 1, 400 })
        {
            var scene = Scene($$"""
                { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "You came.", "links": [1], "setup": [ {{Two}}, {{goes}} ] },
                { "index": 1, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "You asked.", "links": [2] },
                { "index": 2, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "I did.", "links": [3] },
                { "index": 3, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "Well?", "effect": { "op": "script.end" },
                  "setup": [ { "op": "camera.cutTo", "mark": 4 }, { "op": "camera.lookAt", "entity": "aidyn:entity/0x0243" } ] },
                { "index": 5, "kind": "Line", "text": "", "setup": [ { "op": "camera.goRound", "entity": "aidyn:entity/0x023F", "and": "aidyn:entity/0x0243", "degrees": 90, "ticks": 900, "loops": true } ] }
                """);
            Tick(scene);
            var middle = (scene.Actor(Alaron)!.Head + scene.Actor(Brenna)!.Head) / 2;
            var (far, high) = (Across(At(3), middle), At(3).Y - middle.Y);
            // It starts where the cut put it, and is off no faster than a camera that's pushed.
            Assert.InRange(Vector3.Distance(scene.Camera.Position, At(3)), 0, 0.01f);
            Assert.InRange(Vector3.Distance(scene.Camera.Aim, middle), 0, 0.02f);
            var (angle, last, turned, most) = (Angle(scene.Camera.Position, middle), 0f, 0f, 0f);
            void Watch()
            {
                Tick(scene);
                var now = Angle(scene.Camera.Position, middle);
                var step = MathF.IEEERemainder(now - angle, 360);
                (angle, turned) = (now, turned + step);
                // Never a jump in its speed, nor a step nearer or further, and the two are always in the middle.
                Assert.InRange(step, 0, 0.11f);
                most = MathF.Max(most, MathF.Abs(step - last));
                last = step;
                Assert.InRange(MathF.Abs(Across(scene.Camera.Position, middle) - far), 0, 0.02f);
                Assert.InRange(MathF.Abs(scene.Camera.Position.Y - middle.Y - high), 0, 0.02f);
                Assert.InRange(Vector3.Distance(scene.Camera.Aim, middle), 0, 0.05f);
            }

            foreach (var line in new[] { "You came.", "You asked.", "I did." })
            {
                while (!scene.Accepts)
                    Watch();
                Assert.Equal(line, Text(scene));
                for (var i = 0; i < reading; i++)
                    Watch();
                // The box takes A under it, whenever.
                Read(scene);
            }
            Assert.InRange(most, 0, 0.006f);
            Assert.InRange(turned, reading == 1 ? 1 : 110, reading == 1 ? 10 : 130);
            // The last press brought up the last line, and the cut takes the camera from it for good.
            Tick(scene);
            Assert.Equal(At(4), scene.Camera.Position);
            Tick(scene, 200);
            Assert.Equal((At(4), "Well?"), (scene.Camera.Position, Text(scene)));
            Assert.Equal(0, scene.Cameras.Count);
            Read(scene);
            Assert.Empty(scene.Problems);
        }

        static float Angle(Vector3 from, Vector3 to) => MathF.Atan2(from.Z - to.Z, from.X - to.X) * 180 / MathF.PI;
    }

    /// <summary>Two run at one another and strike at the same moment, and the talk goes on once both are done.</summary>
    [Fact]
    public void TwoRunAtOneAnotherAndStrikeAtOnce()
    {
        var scene = Scene($$"""
            { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Have at you!", "links": [1], "setup": [
              { "op": "actor.spawn", "entity": "aidyn:entity/0x023F", "mark": 5 }, { "op": "actor.spawn", "entity": "aidyn:entity/0x0243", "mark": 6 }, { "op": "camera.cutTo", "mark": 3 }, { "op": "camera.lookAt", "mark": 1 } ] },
            { "index": 1, "kind": "Line", "text": "", "effect": { "op": "track.wait", "track": "alaron" }, "links": [2], "setup": [
              { "op": "track.start", "track": "alaron", "node": 10 }, { "op": "track.start", "track": "brenna", "node": 20 } ] },
            { "index": 2, "kind": "Line", "text": "", "effect": { "op": "track.wait", "track": "brenna" }, "links": [3] },
            { "index": 3, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "Is that all?", "effect": { "op": "script.end" } },
            { "index": 10, "kind": "Line", "text": "", "effect": { "op": "actor.runTo", "entity": "aidyn:entity/0x023F", "mark": 8 }, "links": [11] },
            { "index": 11, "kind": "Line", "text": "", "setup": [ { "op": "track.signal", "signal": "alaron is there" } ], "effect": { "op": "track.wait", "signal": "brenna is there" }, "links": [12] },
            { "index": 12, "kind": "Line", "text": "", "effect": { "op": "actor.animate", "entity": "aidyn:entity/0x023F", "request": "aidyn:request/12" } },
            { "index": 20, "kind": "Line", "text": "", "effect": { "op": "script.wait", "ticks": 60 }, "links": [21] },
            { "index": 21, "kind": "Line", "text": "", "effect": { "op": "actor.runTo", "entity": "aidyn:entity/0x0243", "mark": 9 }, "links": [22] },
            { "index": 22, "kind": "Line", "text": "", "setup": [ { "op": "track.signal", "signal": "brenna is there" } ], "effect": { "op": "track.wait", "signal": "alaron is there" }, "links": [23] },
            { "index": 23, "kind": "Line", "text": "", "effect": { "op": "actor.animate", "entity": "aidyn:entity/0x0243", "request": "aidyn:request/12" } }
            """);
        Until(scene, () => scene.Accepts);
        Read(scene);
        var (alaron, brenna) = (scene.Actor(Alaron)!.Body, scene.Actor(Brenna)!.Body);
        Tick(scene, 10);
        Assert.True(alaron.Moving && !brenna.Moving);
        // They run at the same time.
        Until(scene, () => alaron.Moving && brenna.Moving);
        Assert.Null(scene.Page);
        var struck = (Alaron: -1, Brenna: -1);
        for (var tick = 0; scene.Runner.Status == ScriptStatus.Waiting; tick++)
        {
            Assert.InRange(tick, 0, 2000);
            Tick(scene);
            struck.Alaron = struck.Alaron < 0 && alaron.Request == 12 ? tick : struck.Alaron;
            struck.Brenna = struck.Brenna < 0 && brenna.Request == 12 ? tick : struck.Brenna;
        }
        Assert.True(struck.Alaron > 0);
        Assert.Equal(struck.Alaron, struck.Brenna);
        Assert.InRange(Across(alaron.Sphere.Position, brenna.Sphere.Position), 0.5f, 3.2f);
        Assert.Equal("Is that all?", Text(scene));
        // Each blow has been played out: neither is in it any more.
        Assert.Empty(scene.Runner.Tracks);
        Assert.Equal(0, alaron.PutAtGoal + brenna.PutAtGoal);
        Assert.Empty(scene.Problems);
    }

    /// <summary>Townsfolk run past behind a conversation, over and over, and whoever talks is none the wiser.</summary>
    [Fact]
    public void TownsfolkRunPastBehindATalk()
    {
        var scene = Scene($$"""
            { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "What's the hurry?", "links": [1], "setup": [ {{Two}},
              { "op": "actor.spawn", "entity": "aidyn:entity/0x022F", "mark": 5 }, { "op": "track.start", "track": "folk", "node": 5, "loops": true } ] },
            { "index": 1, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "Fire.", "links": [2] },
            { "index": 2, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Where?", "effect": { "op": "actor.walkTo", "entity": "aidyn:entity/0x023F", "mark": 7 }, "links": [3] },
            { "index": 3, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "There.", "setup": [ { "op": "track.stop", "track": "folk" } ], "effect": { "op": "script.end" } },
            { "index": 5, "kind": "Line", "text": "", "effect": { "op": "actor.runTo", "entity": "aidyn:entity/0x022F", "mark": 7 }, "links": [6] },
            { "index": 6, "kind": "Line", "text": "", "effect": { "op": "actor.runTo", "entity": "aidyn:entity/0x022F", "mark": 5 } }
            """);
        var folk = scene.Actor(Commoner)!.Body;
        Until(scene, () => scene.Accepts);
        // There and back and there again, with the same line up.
        for (var i = 0; i < 2; i++)
        {
            Until(scene, () => Across(folk.Sphere.Position, At(7)) < 1.5f);
            Until(scene, () => Across(folk.Sphere.Position, At(5)) < 1.5f);
        }
        Assert.Equal("What's the hurry?", Text(scene));
        Read(scene);
        Read(scene);
        // The talk's own walk is waited for by itself, though someone's always running.
        Until(scene, () => scene.Accepts);
        Read(scene);
        Assert.Equal(ScriptWait.Move, scene.Runner.Wait);
        var alaron = scene.Actor(Alaron)!.Body;
        Until(scene, () => !alaron.Steered);
        Assert.InRange(Until(scene, () => scene.Runner.Wait is null, 40), CutScene.StillTicks - 2, CutScene.StillTicks);
        Assert.Equal("There.", Text(scene));
        // Stopped, they pull up and stand, neither where they were off to.
        Tick(scene, 40);
        var at = folk.Sphere.Position;
        Tick(scene, 60);
        Assert.InRange(Across(folk.Sphere.Position, at), 0, 0.2f);
        Assert.False(folk.Steered);
        Assert.Equal(0, folk.PutAtGoal);
        Assert.Empty(scene.Problems);
    }

    /// <summary>A door opens three seconds in, whatever line's being read: it's someone whose body is a door's.</summary>
    [Fact]
    public void ADoorOpensThreeSecondsInWhateverIsBeingRead()
    {
        int? first = null;
        foreach (var reading in new[] { 5, 500 })
        {
            var scene = Scene($$"""
                { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Hush.", "links": [1], "setup": [ {{Two}}, { "op": "actor.spawn", "entity": "play:entity/door", "mark": 7 }, { "op": "track.start", "track": "door", "node": 5 } ] },
                { "index": 1, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "What?", "links": [2] },
                { "index": 2, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Listen.", "links": [3] },
                { "index": 3, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "I hear nothing.", "links": [4] },
                { "index": 4, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "There!", "effect": { "op": "script.end" } },
                { "index": 5, "kind": "Line", "text": "", "effect": { "op": "script.wait", "ticks": 180 }, "links": [6] },
                { "index": 6, "kind": "Line", "text": "", "effect": { "op": "actor.animate", "entity": "play:entity/door", "request": "aidyn:request/2" } }
                """);
            var door = scene.Actor(Door)!;
            var frames = new List<(int Tick, int Playing, int Frame)>();
            string? line = null;
            for (var tick = 0; tick < 400; tick++)
            {
                if (scene.Accepts && tick % reading == reading - 1 && Text(scene) != "There!")
                    Read(scene);
                Tick(scene);
                var motion = (ActorMotion)Motion(door);
                if (door.Body.Request == 2)
                    line ??= Text(scene);
                frames.Add((tick, door.Body.Request, motion.Frame));
            }
            var opened = frames.First(f => f.Playing == 2).Tick;
            first ??= opened;
            Assert.Equal((first, reading == 5 ? "There!" : "Hush."), (opened, line));
            Assert.Equal(179, opened);
            Assert.Empty(scene.Problems);
        }
    }

    /// <summary>docs/modding.md's example, as it has it.</summary>
    internal static string Guide()
    {
        var guide = File.ReadAllText(Path.Combine(TestRoms.RepoRoot(), "docs", "modding.md")).ReplaceLineEndings("\n");
        var from = guide.IndexOf("```jsonc\n", guide.IndexOf("## A cut-scene where", StringComparison.Ordinal), StringComparison.Ordinal) + "```jsonc\n".Length;
        return guide[from..guide.IndexOf("```", from, StringComparison.Ordinal)];
    }

    /// <summary>The guide's cut-scene in the game, on its stage in I08, read quickly and slowly: the same to the last bit each time it's read the same way.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(600)]
    public void TheGuidesSceneGoesOnBehindItsTalk(int reading)
    {
        var set = fixture.Data.With(_temp, ("road", Guide()));
        Assert.True(set.ValidateHeld(unread: false).IsClean, set.ValidateHeld(unread: false).Describe());
        Assert.Equal(Play(), Play());

        List<Vector3> Play()
        {
            var host = HeadlessHost.NewGame(set);
            Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
            host.Conversations = new Reads(reading);
            host.Session.Cue(set.Get<ScriptRecord>(RecordId.Parse("road:script/talk")), new ScriptStart(), RecordId.Parse("aidyn:chunk/0/I08"));
            CutScene? scene = null;
            Assert.Equal(HostRun.Done, host.RunUntil(h => (scene = h.Transitions.Select(t => t.Transition).OfType<Transition.StartCutScene>().LastOrDefault()?.Scene) is { Page: not null } s && s.Runner.Script.Id.Key == "talk", 2_000));
            var (cameras, folk) = (new List<Vector3>(), new List<Vector3>());
            Assert.Equal(HostRun.Done, host.RunUntil(h =>
            {
                if (!scene!.Over && scene.Page is { Line.Text: not "They will." })
                {
                    cameras.Add(scene.Camera.Position);
                    folk.Add(scene.Actor(Commoner)!.Body.Sphere.Position);
                }
                return scene.Over && h.PlayerHasControl;
            }, 30_000));
            Assert.Empty(scene!.Problems);
            Assert.Empty(host.Warnings);
            Assert.All(cameras.Zip(cameras.Skip(1)), c => Assert.InRange(Vector3.Distance(c.First, c.Second), 0, 0.02f));
            if (reading == 600)
            {
                // A good way round, and there and back behind them.
                Assert.InRange(cameras.Count, 1700, 2500);
                Assert.True(cameras.Max(c => c.Z) - cameras.Min(c => c.Z) > 8);
                Assert.True(folk.Max(f => f.X) - folk.Min(f => f.X) > 11);
            }
            return [.. cameras, .. folk];
        }
    }

    private sealed class Reads(int ticks) : IConversationPolicy
    {
        public int ReadTicks => ticks;

        public int Choose(ChoiceContext page) => 0;
    }

    // ---- Whose what is ------------------------------------------------------------------------------------------------------

    /// <summary>What a side track does with the camera and the actors is nothing to the player's A; what the script itself does is as it always was.</summary>
    [Fact]
    public void OnlyTheScriptsOwnMovesDropAPress()
    {
        var scene = Scene($$"""
            { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "One.", "links": [1], "setup": [ {{Two}}, { "op": "track.start", "track": "camera", "node": 5 } ] },
            { "index": 1, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "Two.", "links": [2], "setup": [ { "op": "camera.turnTo", "entity": "aidyn:entity/0x0243", "ticks": 50 } ] },
            { "index": 2, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Three.", "setup": [ { "op": "camera.goRound", "entity": "aidyn:entity/0x0243", "degrees": 20, "ticks": 40 } ], "effect": { "op": "script.end" } },
            { "index": 5, "kind": "Line", "text": "", "setup": [ { "op": "camera.moveTo", "mark": 4, "ticks": 500 } ], "effect": { "op": "camera.wait" }, "links": [6] },
            { "index": 6, "kind": "Line", "text": "", "effect": { "op": "script.wait", "ticks": 1000 } }
            """);
        Until(scene, () => !scene.Fade.Fading);
        Assert.True(scene.Accepts && scene.Cameras.Busy);
        var track = Assert.Single(scene.Runner.Tracks);
        Read(scene);
        // The script turns the aim while the track still moves the place.
        Assert.False(scene.Accepts);
        Assert.False(scene.Press(scene.Runner.Continue));
        Assert.InRange(Until(scene, () => scene.Accepts), 50, 52);
        Assert.Equal(ScriptWait.Camera, track.Runner.Wait);
        Assert.InRange(Vector3.Distance(scene.Camera.Aim, scene.Actor(Brenna)!.Eyes), 0, 0.05f);
        Assert.InRange(Vector3.Distance(scene.Camera.Position, At(4)), 1, 20);
        // It takes the place from the track, whose wait for its move is then over.
        Read(scene);
        Tick(scene, 3);
        Assert.Equal(ScriptWait.Timer, track.Runner.Wait);
        Assert.InRange(Until(scene, () => scene.Accepts), 38, 42);
        Assert.Empty(scene.Problems);
    }

    /// <summary>The last to send someone has them, and the other's wait for them is over.</summary>
    [Fact]
    public void TheLastToSendSomeoneHasThem()
    {
        var scene = Scene($$"""
            { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "One.", "links": [1], "setup": [ {{Two}}, { "op": "track.start", "track": "a", "node": 5 } ] },
            { "index": 1, "kind": "Line", "text": "", "effect": { "op": "actor.walkTo", "entity": "aidyn:entity/0x0243", "mark": 7 }, "links": [2] },
            { "index": 2, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Two.", "effect": { "op": "script.end" } },
            { "index": 5, "kind": "Line", "text": "", "effect": { "op": "actor.runTo", "entity": "aidyn:entity/0x0243", "mark": 6 }, "links": [6] },
            { "index": 6, "kind": "Line", "text": "", "effect": { "op": "script.wait", "ticks": 1000 } }
            """);
        Until(scene, () => scene.Accepts);
        var track = Assert.Single(scene.Runner.Tracks);
        Assert.Equal(ScriptWait.Move, track.Runner.Wait);
        Assert.Same(track, scene.Actor(Brenna)!.SentBy);
        Read(scene);
        Assert.Null(scene.Actor(Brenna)!.SentBy);
        Until(scene, () => track.Runner.Wait == ScriptWait.Timer, CutScene.StillTicks + 2);
        Assert.Equal(ScriptWait.Move, scene.Runner.Wait);
        Until(scene, () => scene.Accepts);
        Assert.InRange(Across(scene.Actor(Brenna)!.Body.Sphere.Position, At(7)), 0, 1.3f);
    }

    /// <summary>A press has its speaker talk, but not one who's on their way for a side track, whom it would hold up.</summary>
    [Fact]
    public void ASpeakerWhomATrackHasRunningRunsOn()
    {
        var scene = Scene($$"""
            { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "One.", "links": [1], "setup": [ {{Two}} ] },
            { "index": 1, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "Two.", "links": [2], "setup": [ { "op": "track.start", "track": "a", "node": 5 } ] },
            { "index": 2, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Three.", "effect": { "op": "script.end" } },
            { "index": 5, "kind": "Line", "text": "", "effect": { "op": "actor.runTo", "entity": "aidyn:entity/0x0243", "mark": 6 } }
            """);
        Until(scene, () => scene.Accepts);
        Read(scene);
        Assert.NotEqual(Body.Talk, scene.Actor(Brenna)!.Body.Request);
        Read(scene);
        Assert.Equal(Body.Talk, scene.Actor(Alaron)!.Body.Request);
    }

    /// <summary>As the script ends its tracks go no further, while what they set going does, under the fade.</summary>
    [Fact]
    public void WhatATrackSetGoingGoesOnUnderTheFadeAsTheSceneEnds()
    {
        var scene = Scene($$"""
            { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Bye.", "setup": [ {{Two}}, { "op": "track.start", "track": "camera", "node": 5 } ], "effect": { "op": "script.end" } },
            { "index": 5, "kind": "Line", "text": "", "setup": [ { "op": "camera.goRound", "entity": "aidyn:entity/0x023F", "and": "aidyn:entity/0x0243", "degrees": 360, "ticks": 600, "loops": true } ] }
            """);
        Until(scene, () => scene.Accepts);
        Read(scene);
        var before = scene.Camera.Position;
        Tick(scene, 20);
        Assert.InRange(Vector3.Distance(before, scene.Camera.Position), 0.5f, 5);
        Until(scene, () => scene.Over);
    }

    /// <summary>One whose place in the party no one has isn't gone round, and the other is by themself.</summary>
    [Fact]
    public void OfTwoGoneRoundOneMayNotBeThere()
    {
        var scene = Scene($$"""
            { "index": 0, "kind": "Line", "speaker": "aidyn:who/leader", "text": "Alone.", "effect": { "op": "script.end" }, "setup": [ { "op": "actor.spawn", "entity": "aidyn:who/leader", "mark": 1 }, { "op": "camera.cutTo", "mark": 3 },
              { "op": "camera.lookAt", "entity": "aidyn:who/leader", "and": "aidyn:who/companion1" }, { "op": "camera.goRound", "entity": "aidyn:who/companion1", "and": "aidyn:who/leader", "degrees": 0, "ticks": 60, "distance": 3, "height": 1, "loops": true } ] }
            """);
        Tick(scene, 200);
        var head = scene.Actor(Alaron)!.Head;
        Assert.InRange(Vector3.Distance(scene.Camera.Aim, head), 0, 0.05f);
        Assert.InRange(Across(scene.Camera.Position, head), 2.95f, 3.05f);
        Assert.InRange(scene.Camera.Position.Y - head.Y, 0.95f, 1.05f);
        Assert.Empty(scene.Problems);
    }

    /// <summary>What isn't on the stage is said once, and nothing hangs on it.</summary>
    [Fact]
    public void ATrackForSomeoneWhoIsntThereIsSaidAndDone()
    {
        var scene = Scene($$"""
            { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "One.", "links": [1], "setup": [ {{Two}}, { "op": "track.start", "track": "a", "node": 5 } ], "effect": { "op": "track.wait", "track": "a" } },
            { "index": 1, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Two.", "links": [2], "setup": [ { "op": "track.start", "track": "b", "node": 7 } ] },
            { "index": 2, "kind": "Line", "speaker": "aidyn:entity/0x023F", "text": "Three.", "effect": { "op": "script.end" } },
            { "index": 5, "kind": "Line", "text": "", "effect": { "op": "actor.animate", "entity": "aidyn:entity/0x022F", "request": "aidyn:request/12" }, "links": [6] },
            { "index": 6, "kind": "Line", "text": "", "effect": { "op": "actor.runTo", "entity": "aidyn:entity/0x022F", "mark": 1 } },
            { "index": 7, "kind": "Line", "text": "", "effect": { "op": "actor.animate", "entity": "aidyn:entity/0x022F", "request": "aidyn:request/12" }, "links": [7] }
            """);
        Until(scene, () => scene.Accepts);
        Read(scene);
        Until(scene, () => scene.Accepts, 60);
        Assert.Equal("Two.", Text(scene));
        Tick(scene, 3);
        Read(scene);
        Assert.Contains(scene.Problems, p => p.Contains("0x022F isn't spawned to animate", StringComparison.Ordinal));
        Assert.Contains(scene.Problems, p => p.Contains("0x022F isn't spawned to walk", StringComparison.Ordinal));
    }
}
