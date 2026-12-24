using System.Numerics;
using System.Text.Json;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>Composed shots as records (docs/systems/cinematics.md#composed-shots): how two mods each change one, and what's said of one that's wrong.</summary>
public sealed class ShotRuleTests : IDisposable
{
    private static readonly RecordId Walk = RecordId.Parse("mymod:shot/walk"), Film = RecordId.Parse("mymod:cinematic/film");

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private const string Base = """
        [ { "id": "aidyn:flag/0" }, { "id": "aidyn:flag/1" }, { "id": "aidyn:flag/3" },
          { "id": "aidyn:request/4", "label": "Talk" }, { "id": "aidyn:request/5", "label": "Cast" },
          { "id": "aidyn:item/0x0700", "name": "Stick", "kind": "Weapon" },
          { "id": "aidyn:actor/0x0010", "scene": "aidyn:scene/0x0011", "rootTransform": 0, "initialState": 0, "states": [
            { "index": 0, "animation": "aidyn:animation/0x0012", "branches": [ { "request": "aidyn:request/4", "chance": 100, "interrupts": true, "state": 0 } ] } ] },
          { "id": "aidyn:entity/0x0200", "name": "Ada", "body": { "actor": "aidyn:actor/0x0010", "radius": 0.5, "scale": 1, "height": 1.7 } },
          { "id": "aidyn:entity/0x0201", "name": "A voice" } ]
        """;

    private static string Shot(string cast = "", string camera = """{ "tick": 0, "position": [0, 2, 0], "aim": [0, 1, 5] }""", string place = "\"chunk\": \"aidyn:chunk/0/I08\"", string more = "") =>
        $$"""{ "id": "mymod:shot/walk", "place": { {{place}} }, "cast": [ {{cast}} ], "camera": { "path": [ {{camera}} ] }{{more}} }""";

    private static string Member(string more, string path = """{ "tick": 0, "position": [1, 0, 1] }""") => $$"""{ "key": "ada", "entity": "aidyn:entity/0x0200", "path": [ {{path}} ]{{more}} }""";

    private PluginSet Load(string shot, string film = """{ "shot": "mymod:shot/walk", "length": 100 }""", params (string Id, string Json)[] more) => PluginSet.LoadWithProblems(
    [
        _temp.Add("aidyn", null, ("base.json", Base)),
        _temp.Mod("mymod", $$"""[ {{shot}}, { "id": "mymod:cinematic/film", "name": "Film", "done": "aidyn:flag/3", "shots": [ {{film}} ] } ]"""),
        .. more.Select(m => _temp.Add(m.Id, ["mymod"], ("mod.json", m.Json))),
    ]);

    /// <summary>What's wrong by the rules, without the assets and chunks that these tests have none of.</summary>
    private static List<(string Path, string Message)> Problems(PluginSet set) =>
        [.. set.Validate().Problems.Where(p => (p.Record == Walk || p.Record == Film) && p.Kind == ProblemKind.Rule).Select(p => (p.Path, p.Message))];

    private void Says(string path, string message, string shot)
    {
        var problems = Problems(Load(shot));
        Assert.True(problems.Contains((path, message)), string.Join("\n", problems));
    }

    // ---- A move in place of keys -------------------------------------------------------------------------------------------------

    /// <summary>A shot whose camera goes by a move of so many ticks, beginning when its file says.</summary>
    private List<(string Path, string Message)> OfMove(string camera, int begins = 1, int length = 60)
    {
        var at = Path.Combine(_temp.Root, "mymod", "assets", "mymod", "cameramove", "crane.glb");
        Directory.CreateDirectory(Path.GetDirectoryName(at)!);
        File.WriteAllBytes(at, HBHT.Plugins.Assets.CameraMove.Write(begins, [.. Enumerable.Range(0, length).Select(i => new HBHT.Plugins.Assets.CameraSample(new Vector3(i, 0, 0), Quaternion.Identity, 45))]));
        return Problems(Load(Shot().Replace("\"camera\": { \"path\": [ { \"tick\": 0, \"position\": [0, 2, 0], \"aim\": [0, 1, 5] } ] }", $"\"camera\": {camera}", StringComparison.Ordinal)));
    }

    [Fact]
    public void AMoveNeedsNoKeysAndItsTimeIsLookedAt()
    {
        Assert.Empty(OfMove("""{ "move": "mymod:cameramove/crane" }"""));
        Assert.Empty(OfMove("""{ "move": "mymod:cameramove/crane", "moveStart": -30 }"""));
        // Keys that aren't followed may say anything, and are kept.
        Assert.Empty(OfMove("""{ "move": "mymod:cameramove/crane", "path": [ { "tick": 5, "fov": 30 } ] }"""));
        // A still one stands for the whole shot.
        Assert.Empty(OfMove("""{ "move": "mymod:cameramove/crane" }""", 0, 1));
        Assert.Contains(OfMove("""{ "move": "mymod:cameramove/crane", "moveStart": 101 }"""), p => p.Path.EndsWith("camera.moveStart", StringComparison.Ordinal));
        Assert.NotEmpty(OfMove("""{ "move": "mymod:cameramove/crane" }""", 200));
        Assert.Contains(OfMove("""{ "move": "mymod:cameramove/crane", "moveStart": -60 }"""), p => p.Path.EndsWith("camera.moveStart", StringComparison.Ordinal));
        Assert.Contains(OfMove("""{ "moveStart": 5, "path": [ { "tick": 0, "position": [0, 2, 0], "aim": [0, 1, 5] } ] }"""), p => p.Path.EndsWith("camera.moveStart", StringComparison.Ordinal));
        Assert.NotEmpty(OfMove("{ }"));
    }

    // ---- Dissolves and shakes ------------------------------------------------------------------------------------------------------

    /// <summary>What's said of a cinematic's dissolves, whose shots are all the same one, by how long each is and what it dissolves in over.</summary>
    private List<(string Path, string Message)> OfDissolves(params (int Length, int Dissolve)[] shots) =>
        Problems(Load(Shot(), string.Join(", ", shots.Select(s => $$"""{ "shot": "mymod:shot/walk", "length": {{s.Length}}, "dissolve": {{s.Dissolve}} }"""))));

    [Fact]
    public void ADissolveThatsTooLongSaysWhichShotIsTooShort()
    {
        // A shot of 103 ticks has 100 pictures.
        Assert.Empty(OfDissolves((103, 100), (103, 0)));
        Assert.Empty(OfDissolves((103, 0), (103, 60), (103, 40)));
        Assert.Equal([("shots[1].dissolve", "It's to dissolve in over 90 ticks, and the shot itself has only 60 pictures, so it's played over 60. Make the dissolve shorter, or that shot longer.")], OfDissolves((103, 0), (63, 90)));
        Assert.Equal([("shots[1].dissolve", "It's to dissolve in over 70 ticks, and the shot before it has only 60 pictures, and is to be seen first, so it's played over 59. Make the dissolve shorter, or that shot longer.")], OfDissolves((63, 0), (103, 70)));
        Assert.Equal([("shots[2].dissolve", "It's to dissolve in over 50 ticks, and the shot before it has only 40 of its 100 pictures left once it has dissolved in itself, so it's played over 40. Make the dissolve shorter, or that shot longer.")], OfDissolves((103, 0), (103, 60), (103, 50)));
        Assert.Equal([("shots[0].dissolve", "It's to dissolve in over 101 ticks, and the shot itself has only 100 pictures, so it's played over 100. Make the dissolve shorter, or that shot longer.")], OfDissolves((103, 101)));
        Assert.Equal([("shots[1].dissolve", "A dissolve is as many ticks as it takes. Leave it out for a cut.")], OfDissolves((103, 0), (103, -1)));
    }

    [Fact]
    public void AShakeThatCantBeOneSaysSo()
    {
        List<(string Path, string Message)> Of(string shake) => Problems(Load(Shot().Replace("\"camera\": {", $"\"camera\": {{ \"shakes\": [ {shake} ], ", StringComparison.Ordinal)));
        Assert.Empty(Of("""{ "tick": -29, "length": 250, "strength": 0.6 }, { "tick": 40, "length": 30, "strength": 30, "speed": 10 }"""));
        Assert.Equal([("camera.shakes[5].strength", "A shake turns the view by more than 0 degrees, and by 30 at the most.")], Of("""{ "tick": 5, "length": 20, "strength": 0 }"""));
        Assert.Equal([("camera.shakes[5].strength", "A shake turns the view by more than 0 degrees, and by 30 at the most.")], Of("""{ "tick": 5, "length": 20, "strength": 31 }"""));
        Assert.Equal([("camera.shakes[5].length", "A shake lasts for a tick at the least.")], Of("""{ "tick": 5, "length": 0, "strength": 1 }"""));
        Assert.Equal([("camera.shakes[5].speed", "A shake swings more than 0 times in a second, and 10 at the most.")], Of("""{ "tick": 5, "length": 20, "strength": 1, "speed": 0 }"""));
        Assert.Equal([("camera.shakes[-30]", "It's over at tick -1, before the shot's first picture, so nothing of it is seen.")], Of("""{ "tick": -30, "length": 30, "strength": 1 }"""));
        Assert.Equal([("camera.shakes[101]", "It's at tick 101, and the shot is over at 100.")], Of("""{ "tick": 101, "length": 30, "strength": 1 }"""));
    }

    [Fact]
    public void AGoodOneIsRight()
    {
        var set = Load(Shot(Member(""", "cues": [ { "tick": 100, "request": "aidyn:request/4", "mode": "Held" } ]"""), more: """, "supposes": { "aidyn:flag/3": false }"""));
        Assert.Empty(Problems(set));
        var shot = set.Get<ShotRecord>(Walk);
        Assert.Equal((false, ShotCueMode.Held, (float?)null), (shot.Supposes![RecordId.Parse("aidyn:flag/3")], shot.Cast[0].Cues![0].Mode, shot.Cast[0].Scale));
        // It's written as briefly as it was read.
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(set.GetJson(Walk)!["cast"], JsonSerializer.SerializeToNode(shot, PluginJson.Options)!["cast"]), JsonSerializer.Serialize(shot, PluginJson.Options));
    }

    /// <summary>Whether what they do carries them is theirs to say, and not a scene's, which its animation moves.</summary>
    [Fact]
    public void OnlySomeoneIsCarried()
    {
        var set = Load(Shot(Member(""", "cues": [ { "tick": 10, "request": "aidyn:request/4", "carries": "Never" }, { "tick": 50, "request": "aidyn:request/4" } ]""")));
        Assert.Empty(Problems(set));
        Assert.Equal([ShotCarries.Never, null], set.Get<ShotRecord>(Walk).Cast[0].Cues!.Select(c => c.Carries));
        Says("cast[sail].cues[10].carries", "A scene is never carried: its animation moves it about where it's put. Only an entity or an actor is.",
            Shot("""{ "key": "sail", "model": "aidyn:scene/0x0011", "path": [ { "tick": 0, "position": [0, 0, 0] } ], "cues": [ { "tick": 10, "animation": "aidyn:animation/0x0012", "carries": "Always" } ] }"""));
    }

    /// <summary>One mod has her come from further off and the other has the camera nearer in and somebody else there, and both have their way.</summary>
    [Fact]
    public void TwoModsEachChangeAKeyOfOne()
    {
        var set = Load(Shot(Member("", """{ "tick": 0, "position": [1, 0, 1] }, { "tick": 60, "position": [5, 0, 1] }"""), """{ "tick": 0, "position": [0, 2, 0], "aimAt": "ada" }, { "tick": 90, "fov": 30 }"""),
            more:
            [
                ("far", """[ { "patch": "mymod:shot/walk", "cast": [ { "key": "ada", "path": [ { "tick": 0, "position": [-3, 0, 1] } ] } ] } ]"""),
                ("near", """[ { "patch": "mymod:shot/walk", "cast": [ { "key": "bo", "entity": "hbht:who/leader", "path": [ { "tick": 0, "position": [2, 0, 2] } ] } ], "camera": { "path": [ { "tick": 90, "fov": 20 } ] } } ]"""),
            ]);
        Assert.Equal("", string.Join("\n", set.LoadProblems.Select(p => p.ToString())));
        Assert.Empty(Problems(set));
        var shot = set.Get<ShotRecord>(Walk);
        Assert.Equal(["ada", "bo"], shot.Cast.Select(m => m.Key));
        Assert.Equal([new Vector3(-3, 0, 1), new Vector3(5, 0, 1)], shot.Cast[0].Path.Select(k => k.Position!.Value));
        Assert.Equal([(null, "ada"), (20f, null)], shot.Camera.Path.Select(k => (k.Fov, k.AimAt)));
        Assert.Empty(set.Conflicts);
    }

    [Fact]
    public void ACinematicsShotIsBakedOrComposed()
    {
        Assert.Equal([("shots[0]", "It shows nothing: a shot needs a scene with the animation that plays on it, or a composed shot of its own (shot).")], Problems(Load(Shot(), """{ "length": 100 }""")));
        Assert.Equal([("shots[0].animation", "A scene needs the animation that plays on it, which its camera goes by.")], Problems(Load(Shot(), """{ "scene": "aidyn:scene/0x0011", "length": 100 }""")));
        Assert.Equal(["shots[0].scene", "shots[0].near"], Problems(Load(Shot(), """{ "shot": "mymod:shot/walk", "scene": "aidyn:scene/0x0011", "near": 1, "length": 100 }""")).Select(p => p.Path));
    }

    [Fact]
    public void ItsPlaceIsOnePlace()
    {
        Says("place", "It has to be somewhere: a chunk of the map, or a scene by itself.", Shot(place: ""));
        Says("place.scene", "It's in a chunk or in a scene, not both.", Shot(place: "\"chunk\": \"aidyn:chunk/0/I08\", \"scene\": \"aidyn:scene/0x0011\""));
        Says("place.hour", "An hour is from 0, midnight, to 24.", Shot(place: "\"chunk\": \"aidyn:chunk/0/I08\", \"hour\": 25"));
        Says("place.weather", "A scene by itself has no sky, so no weather.", Shot(place: "\"scene\": \"aidyn:scene/0x0011\", \"weather\": \"Rain\""));
        Says("supposes.aidyn:flag/1", "aidyn:flag/1 is always set, so nothing else can be supposed of it.", Shot(more: """, "supposes": { "aidyn:flag/1": false }"""));
    }

    [Fact]
    public void TheCastCanBeDrawnAndDoesWhatItCan()
    {
        Says("cast[x]", "It doesn't say who or what x is: an entity, or the model of a thing.", Shot("""{ "key": "x", "path": [ { "tick": 0, "position": [0, 0, 0] } ] }"""));
        Says("cast[x].entity", "aidyn:entity/0x0201 has no body, so there's nothing to draw.", Shot("""{ "key": "x", "entity": "aidyn:entity/0x0201", "path": [ { "tick": 0, "position": [0, 0, 0] } ] }"""));
        Says("cast[ada].path", "Nothing says where ada is: its path needs a position.", Shot(Member("", """{ "tick": 0, "facing": [1, 0, 0] }""")));
        Says("cast[ada].path[0].facing", "It has to point somewhere across the ground, as [0, 0, 1] does.", Shot(Member("", """{ "tick": 0, "position": [1, 0, 1], "facing": [0, 1, 0] }""")));
        Says("cast[ada].cues[5].request", "ada can't do that: aidyn:actor/0x0010 has no animation for aidyn:request/5.", Shot(Member(""", "cues": [ { "tick": 5, "request": "aidyn:request/5" } ]""")));
        Says("cast[ada].cues[5].animation", "Only a scene plays an animation by its name: an entity or an actor is asked for a request.", Shot(Member(""", "cues": [ { "tick": 5, "animation": "aidyn:animation/0x0012" } ]""")));
        Says("cast[ada].holds[5].item", "aidyn:item/0x0700 has no model, so it can't be seen in a hand.", Shot(Member(""", "holds": [ { "tick": 5, "item": "aidyn:item/0x0700" } ]""")));
        Says("cast[ada].scale", "Its scale is above 0: 1 is its own size.", Shot(Member(""", "scale": -1""")));
        // Whoever isn't there at all is a reference's problem.
        Assert.Contains(Load(Shot("""{ "key": "x", "entity": "aidyn:entity/0x0299", "path": [ { "tick": 0, "position": [0, 0, 0] } ] }""")).Validate().Problems, p => p is { Path: "cast[x].entity", Kind: ProblemKind.Dangling });
    }

    [Fact]
    public void TheCameraIsSomewhereAndAimedAtSomething()
    {
        Says("camera.path", "Nothing says where the camera is: one of its keys needs a position.", Shot(camera: """{ "tick": 0, "aim": [0, 0, 0] }"""));
        Says("camera.path", "Nothing says what the camera looks at: one of its keys needs an aim, or someone to aimAt.", Shot(camera: """{ "tick": 0, "position": [0, 0, 0] }"""));
        Says("camera.path[7].aimAt", "There's no one called \"bo\" in the cast, which has \"ada\".", Shot(Member(""), """{ "tick": 7, "position": [0, 0, 0], "aimAt": "bo" }"""));
        Says("camera.path[7].aimAt", "It's aimed at a spot or at someone, not both.", Shot(Member(""), """{ "tick": 7, "position": [0, 0, 0], "aim": [1, 0, 0], "aimAt": "ada" }"""));
        Says("camera.path[7].fov", "A camera sees from 1 to 170 degrees from top to bottom.", Shot(camera: """{ "tick": 7, "position": [0, 0, 0], "aim": [1, 0, 0], "fov": 180 }"""));
    }

    [Fact]
    public void WhatsKeyedPastTheEndIsSaid()
    {
        Says("cast[ada].cues[101]", "It's at tick 101, and the shot is over at 100.", Shot(Member(""", "cues": [ { "tick": 101, "request": "aidyn:request/4" } ]""")));
        Says("camera.path[300]", "It's at tick 300, and the shot is over at 100.", Shot(camera: """{ "tick": 0, "position": [0, 2, 0], "aim": [0, 1, 5] }, { "tick": 300, "fov": 20 }"""));
        // By the longest that it's played for, and not where nothing plays it.
        Assert.Empty(Problems(Load(Shot(camera: """{ "tick": 0, "position": [0, 2, 0], "aim": [0, 1, 5] }, { "tick": 300, "fov": 20 }"""), """{ "shot": "mymod:shot/walk", "length": 100 }, { "shot": "mymod:shot/walk", "length": 400 }""")));
    }
}
