using System.Numerics;
using HBHT.Core;
using HBHT.Core.Actors;
using HBHT.Core.Cinematics;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Scripts;
using HBHT.Core.Staging;
using HBHT.Core.Trek;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>Where the heads of the game's people are, and people looking at things (docs/formats/actors.md#heads), over NA 1.0's import.</summary>
public sealed class HeadTests(Na10Import fixture) : IDisposable
{
    private static readonly RecordId Shadow = RecordId.Parse("aidyn:entity/0x0226"), M07 = RecordId.Parse("aidyn:chunk/0/M07"), Hut = RecordId.Parse("aidyn:chunk/6/E03");

    private readonly TempPlugins _temp = new();

    private PluginSet Set => fixture.Data.Set;

    public void Dispose() => _temp.Dispose();

    private static ActorRecord Actor(PluginSet set, int number) => set.Get<ActorRecord>(RecordId.Hex(RecordTypes.Actor, number));

    /// <summary>Every entity's actor with the transforms that are its head, each looked at in red on a contact sheet. Alaron's is his locator 3.</summary>
    private const string Heads = """
        0x25C8:18 0x25F9:3 0x2607:12 0x263D:13 0x267B:10 0x26AC:25 0x26E4:26+25 0x271B:13 0x2729:19 0x275D:16 0x2772:9 0x2787:9
        0x279C:9 0x27B0:11 0x27C4:11 0x27E6:11 0x2808:12 0x2831:13 0x284E:8 0x2859:19 0x2894:20 0x28CE:19 0x28DC:18+11 0x28E9:16
        0x2918:17 0x294A:10 0x296D:13 0x2978:12 0x29A8:18 0x29E3:12+11 0x2A1F:22 0x2A43:11 0x2A58:21 0x2A82:21 0x2AAE:21 0x2AB9:22
        0x2AD3:20 0x2AEC:20 0x2B29:17 0x2B41:11 0x2B75:20 0x2BB3:14 0x2BD7:11 0x2BE3:20 0x2BFF:12 0x2C17:12 0x2C31:18 0x2C6A:22
        0x2C77:14 0x2C83:11 0x2CA3:14 0x2CC0:9 0x2CCD:12 0x2D03:17 0x2D27:16 0x2D4A:7 0x2D70:9 0x2D8F:4 0x2DB7:6 0x2DE0:14
        0x2E36:22 0x2E5B:7 0x2E82:15 0x2EB6:15 0x2EE1:14 0x2EF2:4 0x2F1E:12 0x2F66:21 0x2F8D:14 0x2FBA:33 0x2FE1:15 0x3009:10
        0x3019:11 0x302A:12 0x3066:12 0x3094:6 0x30C5:16 0x30F1:15 0x3120:11 0x3148:23 0x3176:11 0x31A2:10 0x31C8:10 0x31FE:10
        0x3224:10 0x324D:11 0x3276:8 0x32CC:16 0x32F8:17 0x336A:12 0x33AD:17 0x33DB:24+25 0x3402:5 0x3434:14 0x3463:24 0x3489:11
        """;

    [Fact]
    public void EveryonesHeadIsFoundButForThoseWhoHaveNoneToTurn()
    {
        var known = Heads.Split((char[])[' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries).Select(h => h.Split(':')).ToDictionary(h => h[0], h => h[1]);
        var found = Set.All<DbRecord>(RecordTypes.Entity).Select(e => e.Body?.Actor).OfType<RecordId>().Distinct().Select(a => Set.Get<ActorRecord>(a))
            .Select(a => (Key: a.Id.Key, Head: SceneHead.For(Set, a))).Where(a => a.Head is not null).ToDictionary(a => a.Key, a => string.Join('+', a.Head!.Nodes.Select(n => n.Split(' ')[1])));
        Assert.Equal(known.OrderBy(k => k.Key), found.OrderBy(k => k.Key));
    }

    /// <summary>Brenna's hood hides her face past 40°, and Alaron's head turns as far as anyone's may.</summary>
    [Fact]
    public void AHoodedHeadTurnsLessFarThanABareOne()
    {
        var (alaron, brenna) = (SceneHead.For(Set, Actor(Set, 0x25F9))!.Reach, SceneHead.For(Set, Actor(Set, 0x29E3))!.Reach);
        Assert.Equal(HeadReach.Usual, alaron);
        Assert.Equal(40, brenna.Turn);
        Assert.All(Set.All<ActorRecord>(RecordTypes.Actor).Select(a => SceneHead.For(Set, a)?.Reach).OfType<HeadReach>(), r =>
        {
            Assert.InRange(r.Turn, 40, 70);
            Assert.InRange(r.Nod, 20, 30);
            Assert.InRange(r.Tilt, 10, 25);
        });
    }

    [Fact]
    public void AnActorsRecordSaysOverWhatsFound()
    {
        var mod = _temp.Add("nod", ["aidyn"], ("a.json", """
            [ { "patch": "aidyn:actor/0x29E3", "look": { "turn": 20, "head": ["transform 12"] } }, { "patch": "aidyn:actor/0x2C17", "look": { "nod": 200, "head": ["transform 99"] } } ]
            """));
        var set = PluginSet.Load([fixture.Data.Dir, mod]);
        var head = SceneHead.For(set, Actor(set, 0x29E3))!;
        Assert.Equal(["transform 12"], head.Nodes);
        Assert.Equal(20, head.Reach.Turn);
        var report = set.ValidateHeld(unread: false).Describe();
        Assert.Contains("look.nod", report);
        Assert.Contains("look.head[0]", report);
        Assert.DoesNotContain("0x29E3", report);
    }

    /// <summary>Whichever way it's told to go, that's the way the face then is, to their own body, for a head of its own, one with its hood, and a beast's; and with the way it has already, nothing moves.</summary>
    [Theory]
    [InlineData(0x25F9)]
    [InlineData(0x29E3)]
    [InlineData(0x2C17)]
    [InlineData(0x2D8F)]
    public void AHeadGoesWhereItsTold(int actor)
    {
        var rig = HeadRig.For(Set, Actor(Set, actor))!;
        foreach (var clock in new[] { 1, 9, 23 })
        {
            var stand = rig.Stand(0, clock)!.Value;
            var still = HeadRig.Move(stand, stand.Own);
            Assert.True(Vector3.Distance(stand.Eyes, Vector3.Transform(stand.Eyes, still)) < 1e-3f);
            foreach (var to in new HeadTurn[] { new(40, 0, 0), new(-30, 15, 0), new(10, -10, 12) })
            {
                var faces = stand.Body * TurnOf(stand.Own);
                var way = Vector3.TransformNormal(Vector3.Transform(Vector3.UnitZ, faces), HeadRig.Move(stand, to));
                var its = Vector3.Transform(way, Quaternion.Inverse(stand.Body));
                // To their right is -X, as X is their left.
                Assert.Equal(to.Turn, -MathF.Atan2(its.X, its.Z) * 180 / MathF.PI, 0.05f);
                Assert.Equal(to.Nod, -MathF.Asin(its.Y) * 180 / MathF.PI, 0.05f);
                var side = Vector3.TransformNormal(Vector3.Transform(Vector3.UnitX, faces), HeadRig.Move(stand, to));
                Assert.Equal(MathF.Sign(to.Tilt), MathF.Abs(side.Y) < 1e-3f ? 0 : MathF.Sign(side.Y));
                Assert.Equal(stand.Pivot, Vector3.Transform(stand.Pivot, HeadRig.Move(stand, to)), (a, b) => Vector3.Distance(a, b) < 1e-3f);
            }
        }
    }

    private static Quaternion TurnOf(HeadTurn way) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, -way.Turn * MathF.PI / 180) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, way.Nod * MathF.PI / 180)
        * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, way.Tilt * MathF.PI / 180);

    [Fact]
    public void ALookGoesNoFurtherThanTheHeadAndGivesUpBehind()
    {
        var rig = HeadRig.For(Set, Actor(Set, 0x29E3))!;
        var stand = rig.Stand(0, 1)!.Value;
        HeadTurn To(float degrees) => rig.Toward(stand, stand.Eyes + 5 * Vector3.Transform(new Vector3(-MathF.Sin(degrees * MathF.PI / 180), 0, MathF.Cos(degrees * MathF.PI / 180)), stand.Body));
        Assert.Equal(30, To(30).Turn, 0.1f);
        Assert.Equal(rig.Head.Reach.Turn, To(120).Turn, 0.1f);
        Assert.Equal(-rig.Head.Reach.Turn, To(-120).Turn, 0.1f);
        Assert.InRange(To(179).Turn, 0, 3);
        Assert.InRange(To(-179).Turn, -3, 0);
    }

    // ---- In a cut-scene -------------------------------------------------------------------------------------------------

    private static string Op(string more) => $$"""{ "op": "actor.look", "entity": "{{Ids.Alaron}}"{{more}} }""";

    private PluginSet Dusk() => PluginSet.Load([fixture.Data.Dir, _temp.Add("dusk", ["aidyn"], ("scene.json", $$"""
        [ { "id": "dusk:script/dusk", "number": 0, "mode": "Cutscene", "entities": ["{{Ids.Alaron}}", "{{Shadow}}"], "nodes": [
            { "index": 0, "kind": "Line", "text": "", "links": [1], "setup": [
              { "op": "actor.spawn", "entity": "{{Ids.Alaron}}", "mark": 3001 }, { "op": "actor.spawn", "entity": "{{Shadow}}", "mark": 3002 }, { "op": "camera.cutTo", "mark": 3003 },
              { "op": "camera.lookAt", "entity": "{{Ids.Alaron}}" }, { "op": "actor.face", "entity": "{{Ids.Alaron}}", "mark": 3005 } ], "effect": { "op": "script.wait", "ticks": 60 } },
            { "index": 1, "kind": "Line", "text": "", "links": [2], "setup": [{{Op($", \"at\": \"{Shadow}\", \"ticks\": 20")}}], "effect": { "op": "script.wait", "ticks": 40 } },
            { "index": 2, "kind": "Line", "text": "", "links": [3], "effect": { "op": "actor.walkTo", "entity": "{{Shadow}}", "mark": 3004 } },
            { "index": 3, "kind": "Line", "text": "", "links": [4], "setup": [{{Op(", \"tilt\": 15, \"nod\": 10, \"ticks\": 0")}}], "effect": { "op": "script.wait", "ticks": 10 } },
            { "index": 4, "kind": "Line", "text": "", "links": [5], "setup": [{{Op(", \"ticks\": 10")}}], "effect": { "op": "script.wait", "ticks": 30 } },
            { "index": 5, "kind": "Line", "text": "", "effect": { "op": "script.end" } } ] },
          { "patch": "{{M07}}", "objects": [
            { "type": "referencePoint", "index": "dusk:a", "position": [40, -26.2, 56], "radius": 1, "mark": 3001, "key": "" },
            { "type": "referencePoint", "index": "dusk:b", "position": [44, -26.2, 58], "radius": 1, "mark": 3002, "key": "" },
            { "type": "referencePoint", "index": "dusk:e", "position": [46, -26.2, 56], "radius": 1, "mark": 3005, "key": "" },
            { "type": "referencePoint", "index": "dusk:d", "position": [44, -26.2, 54], "radius": 1, "mark": 3004, "key": "" },
            { "type": "referencePoint", "index": "dusk:c", "position": [41, -24.6, 50.6], "radius": 1, "mark": 3003, "key": "" } ] } ]
        """))]);

    /// <summary>He comes to them over his ticks, follows them as they walk by from one side of him to the other, has his head tilted at once, and is as his animation has him once he's told no more.</summary>
    [Fact]
    public void SomeoneInACutSceneLooksAtAnotherAndFollowsThem()
    {
        var set = Dusk();
        var report = set.ValidateHeld(unread: false);
        Assert.True(report.IsClean, report.Describe());
        var run = new StageRun(new StageGiven(set, GameState.NewGame(set).Save() with { Plugins = [] }, new Dictionary<RecordId, int>()), new StageStart(RecordId.Parse("dusk:script/dusk"), new ScriptStart(), M07, null), StageRoute.Natural);
        while (run.Step())
            Assert.True(run.Film.Frames.Count < 5000);
        Assert.Empty(run.Film.Problems.ToList());
        var frames = run.Film.Frames.ToList().Where(f => f.Bodies.Length == 2).ToList();
        var gazes = frames.Select(f => f.Bodies[0].Gaze?.Head).ToList();
        Assert.All(gazes.Take(25), g => Assert.Null(g));
        var first = gazes.FindIndex(g => g is not null);
        var come = Enumerable.Range(first, 21).Select(i => gazes[i]!.Value.Turn).ToList();
        // Slowly at first and at last, and never by a jump.
        Assert.InRange(MathF.Abs(come[1] - come[0]), 0, 1);
        Assert.InRange(come.Zip(come.Skip(1), (a, b) => MathF.Abs(b - a)).Max(), 0.5f, 4);
        Assert.True(MathF.Abs(come[20]) > 15);
        // They go from one side of him to the other, and he with them.
        var tilted = gazes.FindIndex(g => g is { Tilt: > 10 });
        Assert.True(gazes[tilted - 1]!.Value.Turn * come[20] < 0);
        Assert.InRange(gazes.Skip(first + 21).Take(tilted - first - 22).Zip(gazes.Skip(first + 22), (a, b) => MathF.Abs(b!.Value.Turn - a!.Value.Turn)).Max(), 0.1f, 3);
        Assert.Equal(15, gazes[tilted]!.Value.Tilt, 3f);
        Assert.Null(gazes[^1]);
        Assert.All(frames, f => Assert.Null(f.Bodies[1].Gaze));
    }

    // ---- In a composed shot -------------------------------------------------------------------------------------------------

    private PluginSet Shot(string looks) => PluginSet.Load([fixture.Data.Dir, _temp.Add("hut", ["aidyn"], ("shot.json", $$"""
        [ { "id": "hut:shot/look", "place": { "chunk": "{{Hut}}" }, "cast": [
              { "key": "he", "entity": "{{Ids.Alaron}}", "path": [{ "tick": 0, "position": [4.4, 0, 5.2], "facing": [0, 0, 1] }], "looks": {{looks}} },
              { "key": "she", "entity": "{{Shadow}}", "path": [{ "tick": 0, "position": [2.4, 0, 7.5] }, { "tick": 60, "position": [2.4, 0, 7.5] }, { "tick": 160, "position": [6, 0, 7.5] }] } ],
            "camera": { "path": [{ "tick": 0, "position": [4.4, 1.6, 9], "aimAt": "he" }] } } ]
        """))]);

    private static ShotPlay Play(PluginSet set)
    {
        var record = set.Get<ShotRecord>(RecordId.Parse("hut:shot/look"));
        return new ShotPlay(set, new ShotStage(set, GameState.NewGame(set).Save(), record), record);
    }

    /// <summary>Any tick gone straight to, forward or back, is what playing to it has, and what's under his head goes with it.</summary>
    [Fact]
    public void ALookInAShotIsTheSameInWhateverOrderItsShown()
    {
        var set = Shot("""[{ "tick": 10, "at": "she" }, { "tick": 100, "at": "she", "tilt": 10, "ticks": 40 }, { "tick": 120, "turn": -30, "ticks": 30 }, { "tick": 170, "ticks": 10 }]""");
        var (one, other) = (Play(set), Play(set));
        var played = Enumerable.Range(0, 200).Select(t => (one.Cast[0].GazeAt(t)?.Head, one.Cast[0].Locator(t, 3))).ToList();
        Assert.Null(played[9].Item1);
        Assert.Null(played[185].Item1);
        Assert.True(played[60].Item1!.Value.Turn * played[118].Item1!.Value.Turn < 0);
        Assert.Equal(-30, played[160].Item1!.Value.Turn, 6f);
        Assert.InRange(played.Skip(10).Take(170).Select(p => p.Item1!.Value.Turn).ToList() is var t ? t.Zip(t.Skip(1), (a, b) => MathF.Abs(b - a)).Max() : 0, 0.5f, 6);
        foreach (var tick in new Random(4).GetItems(Enumerable.Range(0, 200).ToArray(), 60))
            Assert.Equal(played[tick], (other.Cast[0].GazeAt(tick)?.Head, other.Cast[0].Locator(tick, 3)));
        // His head, on his locator 3, faces her.
        var at = played[60].Item2!.Value;
        var her = one.Cast[1].AimAt(60) - at.Translation;
        var face = Vector3.TransformNormal(Vector3.UnitZ, at);
        Assert.True(Vector3.Dot(Vector3.Normalize(new Vector3(her.X, 0, her.Z)), Vector3.Normalize(new Vector3(face.X, 0, face.Z))) > 0.995f);
    }

    /// <summary>What's written out for Blender has the head where the shot has it, and all else of them as it was.</summary>
    [Fact]
    public void AShotWrittenOutHasTheHeadTurned()
    {
        // Each of his parts, by the node, with the turn it has on a tick.
        static List<Quaternion> Turns(PluginSet set)
        {
            using var read = GlbReader.Parse(ShotOut.Write(set, Play(set), 30, key => key));
            var (nodes, animation) = (read.Root.GetProperty("nodes"), read.Root.GetProperty("animations")[0]);
            var his = nodes.EnumerateArray().Select((n, i) => (Name: n.TryGetProperty("name", out var name) ? name.GetString() : null, i)).Where(n => n.Name == "he part").Select(n => n.i).ToList();
            return [.. his.Select(node =>
            {
                var channel = animation.GetProperty("channels").EnumerateArray().FirstOrDefault(c => c.GetProperty("target").TryGetProperty("node", out var n) && n.GetInt32() == node && c.GetProperty("target").GetProperty("path").GetString() == "rotation");
                if (channel.ValueKind == System.Text.Json.JsonValueKind.Undefined)
                {
                    var r = nodes[node].GetProperty("rotation").EnumerateArray().Select(v => v.GetSingle()).ToArray();
                    return new Quaternion(r[0], r[1], r[2], r[3]);
                }
                var at = read.Floats(animation.GetProperty("samplers")[channel.GetProperty("sampler").GetInt32()].GetProperty("output").GetInt32());
                return new Quaternion(at[^4], at[^3], at[^2], at[^1]);
            })];
        }
        var (was, now) = (Turns(Shot("[]")), Turns(Shot("""[{ "tick": 0, "turn": 40, "ticks": 0 }]""")));
        var moved = was.Zip(now, (a, b) => 2 * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(a, b)), 0, 1)) * 180 / MathF.PI).ToList();
        Assert.Contains(moved, m => m > 39 && m < 41);
        // One part of him is his head.
        Assert.Single(moved, m => m > 1);
    }

    [Fact]
    public void ALookAtNoOneInTheCastIsAProblem()
    {
        var report = Shot("""[{ "tick": 10, "at": "nobody" }, { "tick": 20, "at": "he" }, { "tick": 30, "at": "she", "position": [0, 0, 0] }, { "tick": 40, "turn": 5, "ticks": -1 }]""").ValidateHeld(unread: false).Describe();
        foreach (var part in new[] { "looks[10].at", "looks[20].at", "looks[30]", "looks[40].ticks" })
            Assert.Contains(part, report);
    }

    // ---- In trek ---------------------------------------------------------------------------------------------------------

    /// <summary>Those the original flags for it: chests, doors, signs and the like. Its flag is on 507 of the map files' objects, some of which several chunks have.</summary>
    [Fact]
    public void WhatCatchesHisEyeIsWhatTheOriginalFlags()
    {
        var kinds = Set.All<ChunkRecord>(RecordTypes.Chunk).SelectMany(c => c.Objects).Where(o => o.CatchesEye).GroupBy(o => o.GetType().Name).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal("ContainerObject 142, ReferencePointObject 1, SavePointObject 3, SceneObject 223, ScriptObject 100, TeleporterObject 38", string.Join(", ", kinds.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => $"{k.Key} {k.Value}")));
    }

    /// <summary>His head comes round to what's beside him with a soft start and end, no further than a neck goes with ease, and goes back to how his neck has it once there's nothing.</summary>
    [Fact]
    public void AlaronsHeadComesRoundWithNoJump()
    {
        var look = Set.Get<DbRecord>(Ids.Alaron).Body!;
        var (gaze, body) = (new PlayerGaze(Set), new Body(new Vector3(0, 1, 0), 0.5f, 1) { Heading = Vector2.UnitY });
        gaze.Step(look, 0, 1, body, null);
        var ahead = gaze.Turn!.Value;
        Assert.InRange(MathF.Abs(ahead.Turn), 0, 15);
        var ways = new List<float> { ahead.Turn };
        for (var i = 0; i < 90; i++)
        {
            gaze.Step(look, 0, 1, body, new Vector3(-10, 1, 0));
            ways.Add(gaze.Turn!.Value.Turn);
        }
        var steps = ways.Zip(ways.Skip(1), (a, b) => b - a).ToList();
        Assert.InRange(steps[0], 0, 1);
        Assert.InRange(steps.Max(), 1, 3);
        Assert.InRange(ways[^1], 40, 65);
        for (var i = 0; i < 90; i++)
            gaze.Step(look, 0, 1, body, null);
        Assert.Equal(ahead.Turn, gaze.Turn!.Value.Turn, 0.5f);
        Assert.Equal(ahead.Nod, gaze.Turn!.Value.Nod, 0.5f);
        // Nobody else's head is a scene of its own.
        gaze.Step(Set.Get<DbRecord>(Shadow).Body!, 0, 1, body, null);
        Assert.Null(gaze.Turn);
    }

    /// <summary>Something that goes from one side of straight behind him to the other is looked at over the one shoulder, until it's well round to the other.</summary>
    [Fact]
    public void AlaronKeepsToOneShoulder()
    {
        var look = Set.Get<DbRecord>(Ids.Alaron).Body!;
        var (gaze, body) = (new PlayerGaze(Set), new Body(new Vector3(0, 1, 0), 0.5f, 1) { Heading = Vector2.UnitY });
        var place = new Vector3(0.05f, 1, -5);
        void Turn(float degrees, int ticks)
        {
            var way = MathF.PI / 180 * degrees;
            body.Heading = new Vector2(MathF.Sin(way), MathF.Cos(way));
            for (var i = 0; i < ticks; i++)
                gaze.Step(look, 0, 1, body, place);
        }
        Turn(0, 90);
        var side = gaze.Turn!.Value.Turn;
        Assert.InRange(MathF.Abs(side), 35, 65);
        for (var i = 0; i < 40; i++)
        {
            Turn(i % 2 == 0 ? 10 : -10, 5);
            Assert.Equal(side, gaze.Turn!.Value.Turn, 1f);
        }
        // Turned well away to either side, one of the two is the other shoulder's.
        Turn(60, 90);
        var one = gaze.Turn!.Value.Turn;
        Turn(0, 90);
        Turn(-60, 90);
        Assert.True(one * gaze.Turn!.Value.Turn < 0);
    }

    /// <summary>What's at his feet he looks down at, and what's over him up at.</summary>
    [Fact]
    public void AlaronLooksDownAtWhatsLow()
    {
        var look = Set.Get<DbRecord>(Ids.Alaron).Body!;
        float NodAt(float height)
        {
            var (gaze, body) = (new PlayerGaze(Set), new Body(new Vector3(0, 1, 0), 0.5f, 1) { Heading = Vector2.UnitY });
            for (var i = 0; i < 90; i++)
                gaze.Step(look, 0, 1, body, new Vector3(0, height, 4));
            return gaze.Turn!.Value.Nod;
        }
        Assert.InRange(NodAt(0.5f) - NodAt(4), 5, 60);
    }

    /// <summary>His head goes only as far as his eyes need: not at all for what's a little to one side, by what's past their reach for what's further round, and he nods less for what's low the further he's turned.</summary>
    [Fact]
    public void AlaronsHeadGoesOnlyAsFarAsHisEyesNeed()
    {
        var look = Set.Get<DbRecord>(Ids.Alaron).Body!;
        Assert.Equal(At(0).Turn, At(15).Turn, 1f);
        Assert.Equal(At(0).Turn, At(-15).Turn, 1f);
        Assert.InRange(At(60).Turn - At(50).Turn, 7, 13);
        Assert.Equal(At(90).Turn, At(100).Turn, 1f);
        Assert.True(At(90).Nod < At(0).Nod - 5);

        HeadTurn At(float round)
        {
            var (gaze, body) = (new PlayerGaze(Set), new Body(new Vector3(0, 1, 0), 0.5f, 1) { Heading = Vector2.UnitY });
            var way = round * MathF.PI / 180;
            for (var i = 0; i < 90; i++)
                gaze.Step(look, 0, 1, body, new Vector3(-1.5f * MathF.Sin(way), 0.5f, 1.5f * MathF.Cos(way)));
            return gaze.Turn!.Value;
        }
    }

    /// <summary>He doesn't look for what's behind him, and lets go of what he passes.</summary>
    [Fact]
    public void HeLetsGoOfWhatHePasses()
    {
        var chunk = Set.Get<ChunkRecord>(RecordId.Parse("aidyn:chunk/0/M08"));
        var sack = (ContainerObject)chunk.Object(48)! with { Link = null };
        var (map, world, at) = (Loaded(chunk with { Objects = [sack] }), new CollisionWorld(), sack.Position + new Vector3(3, 0, 0));
        Vector2 Facing(float round) => new(-MathF.Cos(round * MathF.PI / 180), MathF.Sin(round * MathF.PI / 180));
        Assert.Null(new PlayerGaze(Set).Choose([map], world, at, Facing(110)));
        var gaze = new PlayerGaze(Set);
        Assert.Equal(sack.Position, gaze.Choose([map], world, at, Facing(90)));
        for (var i = 0; i < 100; i++)
            Assert.Equal(sack.Position, gaze.Choose([map], world, at, Facing(110)));
        for (var i = 0; i < 60; i++)
            gaze.Choose([map], world, at, Facing(150));
        Assert.Null(gaze.Choose([map], world, at, Facing(110)));
    }

    /// <summary>The sack by the camp south of Gwernia castle, which 1.0 flags, and the chest on the ledge there, which it doesn't: he looks at each, and at neither once it's been emptied.</summary>
    [Fact]
    public void HeLooksAtAnyContainerWithSomethingInIt()
    {
        var chunk = Set.Get<ChunkRecord>(RecordId.Parse("aidyn:chunk/0/M08"));
        var (sack, chest) = ((ContainerObject)chunk.Object(48)!, (ContainerObject)chunk.Object(46)!);
        Assert.True(sack.CatchesEye);
        Assert.False(chest.CatchesEye);
        var world = new CollisionWorld();
        foreach (var o in new[] { sack, chest })
        {
            var map = Loaded(chunk);
            Assert.Equal(o.Position, new PlayerGaze(Set).Choose([map], world, o.Position + new Vector3(2, 0, 0), -Vector2.UnitX));
            map.SetActiveInPlay(o.Index, false);
            Assert.NotEqual(o.Position, new PlayerGaze(Set).Choose([map], world, o.Position + new Vector3(2, 0, 0), -Vector2.UnitX));
        }
    }

    /// <summary>Between two things much as near he keeps to the one he has, and goes to the other once it's well nearer. One that's gone he looks after for a moment.</summary>
    [Fact]
    public void HeSettlesOnOneThing()
    {
        var chunk = Set.Get<ChunkRecord>(RecordId.Parse("aidyn:chunk/0/M08"));
        var one = (ContainerObject)chunk.Object(48)!;
        var other = one with { Index = 1000, Position = one.Position + new Vector3(8, 0, 0), Link = null };
        var map = Loaded(chunk with { Objects = [one with { Link = null }, other] });
        var (gaze, world, middle) = (new PlayerGaze(Set), new CollisionWorld(), one.Position + new Vector3(4, 0, 0));
        Vector3? At(float along) => gaze.Choose([map], world, middle + new Vector3(along, 0, 0), Vector2.UnitY);
        Assert.Equal(one.Position, At(-0.1f));
        for (var i = 0; i < 200; i++)
            Assert.Equal(one.Position, At(i % 2 == 0 ? 0.3f : -0.3f));
        Assert.Equal(other.Position, At(2));
        // Not back at once, however near.
        Assert.Equal(other.Position, At(-3));
        for (var i = 0; i < 60; i++)
            At(-3);
        Assert.Equal(one.Position, At(-3));
        Assert.Equal(one.Position, At(200));
        for (var i = 0; i < 60; i++)
            At(200);
        Assert.Null(At(200));
    }

    private LoadedMap Loaded(ChunkRecord chunk)
    {
        var game = GameState.NewGame(Set);
        return LoadedMap.Activate(chunk, Worlds.Chunk(), game.Flags, game.Memory, kind => Set.Get<ContainerKindRecord>(kind), game.Party, game.Random.World);
    }
}
