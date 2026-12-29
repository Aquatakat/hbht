using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>A mod's own model's face (docs/formats/animation.md#shape-keys, docs/formats/actors.md#expressions): its shape keys and what its animations do with them, the poses of its face, and which expressions those make.</summary>
public sealed class FaceTests : IDisposable
{
    private static readonly RecordId Scene = RecordId.Parse("mymod:scene/person"), Actor = RecordId.Parse("mymod:actor/person"), Smile = RecordId.Parse("hbht:expression/smile"), Smirk = RecordId.Parse("mymod:expression/smirk");

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static ReadModel Read(byte[] file, params (RecordId, string)[] labels) => MovingModel.Read(file, Scene, [(Requests.Id(0), "Idle"), (Requests.Id(2), "Walk"), (Requests.Id(4), "Talk"), .. labels]);

    private static SceneFace FaceOf(ReadModel model)
    {
        using var scene = SceneAsset.Parse(ModClip.AddTo(model.Scene, Scene, [.. model.Clips.Select(c => (Animation(c.Key), ModClip.Read(c.Clip)))]));
        return scene.Face!;
    }

    private static RecordId Animation(string key) => RecordId.Parse($"mymod:animation/{key}");

    private static float[] At(SceneFace face, string? animation, int key)
    {
        var into = new float[face.Shapes.Count];
        face.At(animation is null ? null : Animation(animation), key, into);
        return into;
    }

    // ---- Shape keys ------------------------------------------------------------------------------------------------------

    /// <summary>A corner goes as far, and the same way, as it does in the author's file, whatever its armature stands by, and by as much as its animation has.</summary>
    [Fact]
    public void AShapeKeyMovesWhatItMovesAndByAsMuchAsItsAnimationHas()
    {
        var holder = System.Numerics.Matrix4x4.CreateScale(0.5f) * System.Numerics.Matrix4x4.CreateRotationX(MathF.PI / 2);
        var post = new MovingModels.Post(armature: holder).Shape("puff", 6, 0.25f).Shape("sag", 6, 0.1f, still: 0.5f)
            .Animate("Idle", "upper", "rotation", [0, 1], [0, 0, 0, 1, 0, 0, 0, 1]).Animate("Talk", "Post", "weights", [0, 0.5f, 1], [0, 0.5f, 1, 0.5f, 0, 0.5f]);
        var model = Read(post.Save());
        var face = FaceOf(model);
        Assert.Equal(["puff", "sag"], face.Shapes.Select(s => s.Name));
        Assert.Equal([0, 0.5f], At(face, null, 0));
        Assert.Equal([0, 0.5f], At(face, "idle", 30));
        Assert.Equal([1, 0.5f], At(face, "talk", 30));
        Assert.Equal(0.5f, At(face, "talk", 15)[0], 0.02f);
        // It goes round from the end to the start.
        Assert.InRange(At(face, "talk", 59)[0], 0, 0.05f);
        using var file = GlbReader.Parse(model.Scene);
        var targets = file.Root.GetProperty("meshes")[0].GetProperty("primitives")[0].GetProperty("targets");
        var moves = file.Floats(targets[0].GetProperty("POSITION").GetInt32());
        var moved = Assert.Single(moves.Chunk(3), v => v.Any(c => MathF.Abs(c) > 1e-6f));
        Assert.Equal(0.25f, MathF.Sqrt(moved.Sum(c => c * c)), 0.001f);
        Assert.DoesNotContain(model.Notes, n => n.Contains("shape", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void WhatBlenderSavesOfAFaceComesThrough()
    {
        var model = Read(MovingModels.Exported("person_face"));
        var face = FaceOf(model);
        Assert.Equal(["blink.L", "blink.R", "smile", "frown.L", "frown.R", "mouth_open"], face.Shapes.Select(s => s.Name));
        // Her Talk is an animation for the armature and one for the mesh, whose second is half a second in.
        Assert.Equal(["attack", "die", "hit", "idle", "run", "talk", "walk"], model.Clips.Select(c => c.Key).Order());
        Assert.Equal(1, At(face, "talk", 26)[5], 0.01f);
        Assert.Equal(0.2f, At(face, "talk", 16)[5], 0.01f);
        Assert.All(Enumerable.Range(0, 60), t => Assert.Equal(0, At(face, "walk", t).Sum()));
        // The poses are taken out of the animations, each with what it moves of the face and none of the rest.
        Assert.Equal(["Angry", "Sad", "Smirk", "Surprised"], face.Poses.Select(p => p.Name).Order());
        Assert.Equal([2, 2, 1, 3], face.Poses.OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => p.Bones.Count));
        Assert.Contains(model.Notes.Concat(model.Says), n => n.Contains("mouth_open") && n.Contains("isn't named for an expression"));
    }

    /// <summary>A still model has nothing to move them, and says so; and an animation for another's model has none to move.</summary>
    [Fact]
    public void AModelThatDoesntMoveHasNone() =>
        Assert.Contains(AssetCheck.Of(RecordTypes.Scene, new MovingModels.Post().Shape("smile", 5, 0.1f).Animate("x", "x", "scale", [0], [1, 1, 1]) is var p && p.Json.Remove("animations") && p.Json["nodes"]![3]!.AsObject().Remove("skin") ? p.Save() : []).Notes,
            n => n.Contains("Its shape keys are left out"));

    // ---- By name -----------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("smile", "smile")]
    [InlineData("smile", "Smile.L Smile.R")]
    [InlineData("smile", "mouthSmileLeft mouthSmileRight")]
    [InlineData("smile", "Face_Smile", "mouthSmileLeft")]
    [InlineData("smile", "Happy", "Joyless")]
    [InlineData("smile", "smile", "Happy", "smile_wide")]
    [InlineData("blink", "eyeBlinkLeft eyeBlinkRight", "eyeSquintLeft")]
    [InlineData("blink", "eyes_closed")]
    [InlineData("blink", "Fcl_EYE_Close", "Fcl_EYE_Joy")]
    [InlineData("frown", "mouthFrown_L mouthFrown_R", "browDownLeft")]
    [InlineData("angry", "Expression Angry")]
    [InlineData("surprised", "Surprise", "browInnerUp")]
    [InlineData("sad", "", "saddle", "jawOpen")]
    public void AnExpressionIsFoundByWhatArtistsCallIt(string key, string found, params string[] others)
    {
        string[] wanted = found.Split(' ') is var parts && (found.StartsWith("Expression", StringComparison.Ordinal) || found.Length == 0) ? found.Length == 0 ? [] : [found] : parts;
        Assert.Equal(wanted, Expressions.Named(RecordId.Parse($"hbht:expression/{key}"), key, [.. others, .. wanted]));
    }

    [Theory]
    [InlineData("eye.L", true)]
    [InlineData("mixamorig:RightEye", true)]
    [InlineData("Eyeball_L", true)]
    [InlineData("DEF-eye.R", true)]
    [InlineData("eyelid.L", false)]
    [InlineData("eye_lid_upper.L", false)]
    [InlineData("eyebrow.R", false)]
    [InlineData("eye_target", false)]
    [InlineData("eye_ik.L", false)]
    public void AnEyeIsKnownByItsName(string name, bool isEye) => Assert.Equal(isEye, ModelWords.IsEye(name));

    [Fact]
    public void OnlyTheEnginesOwnAreInItsNamespace()
    {
        Assert.All(Expressions.All, e => Assert.True(Expressions.Is(e)));
        Assert.True(RecordId.TryParse("mymod:expression/smirk", out _));
        Assert.False(RecordId.TryParse("hbht:expression/smirk", out _));
    }

    // ---- In a mod ----------------------------------------------------------------------------------------------------------

    private ModSession Session()
    {
        _temp.Add("aidyn", [], ("requests.json", string.Concat("[", string.Join(",", Enumerable.Range(0, 26).Select(i => $$"""{ "id": "aidyn:request/{{i}}", "label": "request {{i}}" }""")), "]")));
        var session = ModSession.New(_temp.Root, new PluginManifest("mymod", "Mine", "1.0.0", ["aidyn"]));
        session.Edit("Smirk", mod => mod.Set(Smirk, new JsonObject { ["id"] = Smirk.ToString(), ["label"] = "smirk" }));
        var path = Path.Combine(_temp.Root, "desktop", "person.glb");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, MovingModels.Exported("person_face"));
        BringIn.Bring(session, path, Scene);
        return session;
    }

    private static FaceMake? Make(ModSession session, RecordId expression) => ActorFace.For(session.Plugins, session.Plugins.Get<ActorRecord>(Actor))!.Expressions.GetValueOrDefault(expression);

    [Fact]
    public void AnActorHasTheExpressionsItsModelIsNamedForAndWhatItsRecordSays()
    {
        var session = Session();
        Assert.True(session.CheckRest().Report.IsClean, session.CheckRest().Report.Describe());
        Assert.Equal([(2, 1f)], Make(session, Smile)!.Shapes);
        Assert.Equal([(0, 1f), (1, 1f)], Make(session, Expressions.Blink)!.Shapes);
        Assert.Equal("Smirk", Assert.Single(Make(session, Smirk)!.Poses).Name);
        Assert.Null(Make(session, RecordId.Parse("hbht:expression/afraid")));

        void Say(string expressions) => session.Edit("Say", mod => mod.Change(Actor, r => r["expressions"] = JsonNode.Parse(expressions)));
        Say("""[{ "expression": "hbht:expression/smile", "shapes": { "smile": 0.6, "mouth_open": 0.2 } }, { "expression": "hbht:expression/afraid", "pose": "Surprised" }, { "expression": "hbht:expression/sad" }]""");
        Assert.True(session.CheckRest().Report.IsClean, session.CheckRest().Report.Describe());
        Assert.Equal([(2, 0.6f), (5, 0.2f)], Make(session, Smile)!.Shapes);
        Assert.Equal("Surprised", Assert.Single(Make(session, RecordId.Parse("hbht:expression/afraid"))!.Poses).Name);
        Assert.Null(Make(session, RecordId.Parse("hbht:expression/sad")));

        Say("""[{ "expression": "hbht:expression/smile", "shapes": { "grin": 1 }, "pose": "Merry" }, { "expression": "mymod:expression/none" }]""");
        var report = session.CheckRest().Report.Describe();
        foreach (var part in new[] { "no shape key called grin", "blink.L, blink.R, smile", "no pose of its face called Merry", "mymod:expression/none names a record no plugin has" })
            Assert.Contains(part, report, StringComparison.Ordinal);
    }

    [Fact]
    public void BroughtInAgainItsFaceIsNewAndWhatItsAuthorSaidOfItStays()
    {
        var session = Session();
        session.Edit("Say", mod => mod.Change(Actor, r => (r["expressions"], r["unblinking"], r["look"]) = (JsonNode.Parse("""[{ "expression": "hbht:expression/smile", "shapes": { "smile": 0.6 } }]"""), true, JsonNode.Parse("""{ "eyesTurn": 20 }"""))));
        BringIn.Bring(session, Path.Combine(_temp.Root, "desktop", "person.glb"), Scene);
        var actor = session.Plugins.Get<ActorRecord>(Actor);
        Assert.Equal((true, 20f), (actor.Unblinking, actor.Look!.EyesTurn));
        Assert.Equal([(2, 0.6f)], Make(session, Smile)!.Shapes);
        Assert.Equal(6, SceneJoints.For(session.Plugins, Scene)!.Face!.Shapes.Count);
        Assert.True(session.CheckRest().Report.IsClean, session.CheckRest().Report.Describe());
    }

    /// <summary>Someone told to have what their model hasn't is said of a script and of a shot, and one with it isn't.</summary>
    [Fact]
    public void AnExpressionThatAModelHasntGotIsSaid()
    {
        var session = Session();
        session.Edit("People", mod =>
        {
            void Put(string json) => mod.Set(RecordId.Parse((string)JsonNode.Parse(json)!["id"]!), JsonNode.Parse(json)!.AsObject());
            Put("""{ "id": "mymod:entity/mira", "name": "Mira", "body": { "actor": "mymod:actor/person", "radius": 0.5, "scale": 1, "height": 1.7 } }""");
            Put("""
                { "id": "mymod:script/talk", "number": 0, "mode": "Conversation", "nodes": [{ "index": 0, "kind": "Line", "text": "Hm.", "effect": { "op": "script.end" }, "setup": [
                  { "op": "actor.express", "entity": "mymod:entity/mira", "expression": "hbht:expression/smile" }, { "op": "actor.express", "entity": "mymod:entity/mira", "expression": "hbht:expression/afraid" }] }] }
                """);
            Put("""
                { "id": "mymod:shot/close", "place": { "scene": "mymod:scene/person" }, "camera": { "path": [{ "tick": 0, "position": [0, 1, 3], "aimAt": "mira" }] },
                  "cast": [{ "key": "mira", "entity": "mymod:entity/mira", "path": [{ "tick": 0, "position": [0, 0, 0] }], "expressions": [{ "tick": 5, "expression": "hbht:expression/smile" }, { "tick": 9, "expression": "hbht:expression/afraid" }] }] }
                """);
        });
        Assert.True(session.CheckRest().Report.IsClean, session.CheckRest().Report.Describe());
        var notes = ModNotes.Of(session).Where(n => n.Says.Contains("face stays", StringComparison.Ordinal)).ToList();
        Assert.Equal(["mymod:script/talk", "mymod:shot/close"], notes.Select(n => n.Record.ToString()).Order(StringComparer.Ordinal));
        Assert.All(notes, n => Assert.Contains("their model has no afraid", n.Says, StringComparison.Ordinal));
        Assert.Equal("cast[mira].expressions[9].expression", notes.Single(n => n.Record.Type == RecordTypes.Shot).Path);
    }

    [Fact]
    public void AnExpressionIsPickedFromAllThereAre()
    {
        var found = new LinkSearch(Session().Catalog, [RecordTypes.Expression]).Find("", 50, out _);
        Assert.Equal([.. Expressions.All, Smirk], found.Select(f => f.Id));
        Assert.Equal("smile", found[0].Name);
    }

    [Fact]
    public void HerEyesAreFoundAndHerRecordCorrectsThem()
    {
        var session = Session();
        SceneHead Head() => SceneHead.For(session.Plugins, session.Plugins.Get<ActorRecord>(Actor))!;
        var joints = SceneJoints.For(session.Plugins, Scene)!;
        Assert.Equal(new[] { "eye.L", "eye.R" }.Select(e => SceneNames.Transform(joints.Find(e)!.Transform)).Order(), Head().Eyes.Order());
        Assert.Equal(EyeReach.Usual, Head().EyeReach);
        session.Edit("Look", mod => mod.Change(Actor, r => r["look"] = JsonNode.Parse("""{ "eyes": ["eye.R"], "eyesTurn": 20 }""")));
        Assert.Equal([SceneNames.Transform(joints.Find("eye.R")!.Transform)], Head().Eyes);
        Assert.Equal(new EyeReach(20, EyeReach.Usual.Nod), Head().EyeReach);
        session.Edit("Look", mod => mod.Change(Actor, r => r["look"] = JsonNode.Parse("""{ "eyes": ["eye.R", "eye.L", "eye.X"], "eyesNod": 90 }""")));
        var report = session.CheckRest().Report.Describe();
        foreach (var part in new[] { "look.eyesNod", "No more than 2 eyes", "look.eyes[2]" })
            Assert.Contains(part, report, StringComparison.Ordinal);
    }
}
