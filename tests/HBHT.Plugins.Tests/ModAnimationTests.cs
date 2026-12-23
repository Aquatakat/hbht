using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>
/// A mod's own animation (docs/formats/animation.md#a-mods-animations) from a model written out, through a file shaped as Blender saves one, to the scene it plays on: what's taken, what's put right, and what's
/// refused and in what words. The model is a <see cref="Puppet"/>, made here.
/// </summary>
public sealed class ModAnimationTests : IDisposable
{
    private static readonly RecordId Scene = RecordId.Parse("aidyn:scene/0x0100"), Tall = RecordId.Parse("aidyn:scene/0x0101"), Other = RecordId.Parse("aidyn:scene/0x0102"), Still = RecordId.Parse("aidyn:scene/0x0103"),
        Wave = RecordId.Parse("mymod:animation/wave"), Games = RecordId.Hex(RecordTypes.Animation, 10), GamesStill = RecordId.Hex(RecordTypes.Animation, 11);

    private static readonly SceneJoints Joints = JointsOf(Puppet.Scene());

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static SceneJoints JointsOf(byte[] glb)
    {
        using var file = GlbReader.Parse(glb);
        return SceneJoints.Read(file);
    }

    private static byte[] Out() => AnimatedModel.Write(Puppet.Scene(), Scene, a => a == Games ? "talk" : null);

    private static BlenderFile Opened() => new(Out());

    private static ReadAnimation Read(BlenderFile file, string? wanted = null) => Read(file.Save(), wanted);

    private static ReadAnimation Read(byte[] file, string? wanted = null) => AnimationReader.Read(file, wanted, s => s == Scene ? Joints : null);

    private static string Refused(BlenderFile file) => Assert.Throws<InvalidDataException>(() => Read(file)).Message;

    private static float[] Four(Quaternion q) => [q.X, q.Y, q.Z, q.W];

    private static Quaternion About(Vector3 axis, float degrees) => Quaternion.CreateFromAxisAngle(axis, degrees * MathF.PI / 180);

    private static void Near(Vector3 wanted, Vector3 is_, float by = 1e-4f) => Assert.True(Vector3.Distance(wanted, is_) < by, $"{is_}, not {wanted}");

    private static void Near(Quaternion wanted, Quaternion is_) => Assert.True(MathF.Abs(Quaternion.Dot(wanted, is_)) > 1 - 1e-6f, $"{is_}, not {wanted}");

    private static SceneAsset With(byte[] scene, RecordId id, byte[] clip) => SceneAsset.Parse(ModClip.AddTo(scene, id, [(Wave, ModClip.Read(clip))]));

    // ---- Written out -----------------------------------------------------------------------------------------------------

    /// <summary>Each part stands at the joint it turns about, and what it draws is where it was.</summary>
    [Fact]
    public void AModelIsWrittenOutByItsJointsAndLooksTheSame()
    {
        var made = Out();
        var file = new BlenderFile(made);
        Assert.Equal(["aidyn:scene/0x0100", "transform 2", "transform 3", "transform 4", "transform 5"], file.Nodes.Select(n => (string?)n!["name"]));
        Assert.Equal([0.1f, -0.1f, 0f], file.Stands("transform 4", "translation").Select(v => MathF.Round(v, 5)));
        Assert.Equal(["borg6 10 talk"], file.Json["animations"]!.AsArray().Select(a => (string?)a!["name"]));

        var (was, now) = (SceneMesh.Read(Puppet.Scene()), SceneMesh.Read(OrdinaryModel.Read(made)));
        Assert.Equal(3, was.Count);
        foreach (var (a, b) in was.Zip(now))
        {
            Near(a.A, b.A);
            Near(a.B, b.B);
            Near(a.C, b.C);
        }
    }

    /// <summary>One of the model's animations, brought back as it was written out, plays as it did, to the tick.</summary>
    [Fact]
    public void AnAnimationTheModelHasComesBackAsItWas()
    {
        var read = Read(Out(), "borg6 10 talk");
        Assert.Empty(read.Notes);
        using var scene = With(Puppet.Scene(), Scene, read.Clip);
        // The file has the tick that begins it again at its end, so it's one longer.
        Assert.Equal(Puppet.Length + 1, scene.Clips(2).Clip(Wave)!.Length);
        for (var tick = 0; tick <= Puppet.Length; tick++)
            Near(scene.Skeleton.Locator(0, Games, tick)!.Value.Translation, scene.Skeleton.Locator(0, Wave, tick)!.Value.Translation);
    }

    // ---- Brought back ----------------------------------------------------------------------------------------------------

    /// <summary>24 frames a second, from Blender's frame 1, are sampled at the game's 60 between its keys, the last tick on the last key.</summary>
    [Fact]
    public void KeysAtBlendersRateBecomeOneATickFromItsFirstToItsLast()
    {
        var file = Opened().Without().Animate("Sink", [("transform 3", "translation", [1 / 24f, 7 / 24f, 13 / 24f], [0, 1, 0, 0, 0.4f, 0, 0, 0.4f, 0.6f])]);
        var clip = ModClip.Read(Read(file).Clip);
        Assert.Equal((Scene, 31), (clip.Scene, clip.Length));
        var hips = Assert.Single(clip.Tracks).Value;
        Near(new(0, 1, 0), hips.Places[0]);
        Near(new(0, 0.6f, 0), hips.Places[10]);
        Near(new(0, 0.4f, 0.2f), hips.Places[20]);
        Near(new(0, 0.4f, 0.6f), hips.Places[^1]);
        Assert.Single(hips.Rotations);
    }

    [Fact]
    public void StepAndCubicKeysAreSampledAsTheyreMeant()
    {
        float[] times = [0, 0.5f];
        var step = ModClip.Read(Read(Opened().Without().Animate("A", [("transform 3", "translation", times, [0, 1, 0, 0, 0, 0])], "STEP")).Clip).Tracks[3];
        Near(new(0, 1, 0), step.Places[29]);
        Near(new(0, 0, 0), step.Places[30]);
        // No tangents ease in and out; one out of the first key of a unit a second leads there at first.
        var cubic = ModClip.Read(Read(Opened().Without().Animate("A", [("transform 3", "translation", times, [0, 0, 0, 0, 1, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0])], "CUBICSPLINE")).Clip).Tracks[3];
        Near(new(0.125f * 0.5f, 0.5f, 0), cubic.Places[15]);
        Near(new(0, 0, 0), cubic.Places[30]);
    }

    /// <summary>A pose with one keyframe is an animation of a tick, which is all that someone who's only found in it needs.</summary>
    [Fact]
    public void OneKeyIsAPose()
    {
        var clip = ModClip.Read(Read(Opened().Without().Animate("Sit", [("transform 3", "translation", [1 / 24f], [0, 0.3f, 0])])).Clip);
        Assert.Equal(1, clip.Length);
        using var scene = With(Puppet.Scene(), Scene, ModClip.Write(Scene, Joints, "Sit", 1, clip.Tracks));
        Near(scene.Skeleton.Locator(0, null, 0)!.Value.Translation - new Vector3(0, 0.7f, 0), scene.Skeleton.Locator(0, Wave, 0)!.Value.Translation);
    }

    /// <summary>What Blender does to names and what programs and authors put above the model make no difference.</summary>
    [Fact]
    public void RenamedPartsAndWhatsPutAboveThemMakeNoDifference()
    {
        var turn = About(Vector3.UnitX, 50);
        (string, string, float[], float[])[] Keys(string mark) => [($"transform 5{mark}", "rotation", [0, 1], [.. Four(Puppet.ArmAtRest), .. Four(turn)])];
        var plain = ModClip.Read(Read(Opened().Without().Animate("Wave", Keys(""))).Clip);

        var file = Opened().Without();
        foreach (var name in file.Nodes.Select(n => (string)n!["name"]!).ToList())
            file.Rename(name, name + ".001");
        file.Wrap("Collection", scale: 0.01f);
        file.Animate("Wave.002", Keys(".001"));
        var renamed = ModClip.Read(Read(file).Clip);
        Assert.Equal(plain.Tracks[5].Rotations, renamed.Tracks[5].Rotations);
        Assert.Equal(plain.Tracks.Keys, renamed.Tracks.Keys);

        // Turned as a whole, all of it turns, by its root.
        file = Opened().Without();
        file.Wrap("Turned", new(3, 0, 1), About(Vector3.UnitY, 90));
        var turned = ModClip.Read(Read(file.Animate("Wave", Keys(""))).Clip);
        Near(About(Vector3.UnitY, 90), turned.Tracks[2].Rotations[0]);
        Assert.Equal(plain.Tracks[5].Rotations.Count, turned.Tracks[5].Rotations.Count);
    }

    /// <summary>A program that works in centimetres has everything a hundred times as far apart.</summary>
    [Fact]
    public void AnotherSizeIsBroughtBackAndSaid()
    {
        var file = Opened().Without();
        foreach (var part in new[] { "transform 3", "transform 4", "transform 5" })
            file.Node(part)["translation"] = new JsonArray([.. file.Stands(part, "translation").Select(v => (JsonNode)(v * 100))]);
        file.Animate("Sink", [("transform 3", "translation", [0, 1], [0, 100, 0, 0, 40, 0])]);
        var read = Read(file);
        Assert.Contains(read.Notes, n => n.StartsWith("Its model is 100 times the size", StringComparison.Ordinal));
        var clip = ModClip.Read(read.Clip);
        Assert.Equal([3], clip.Tracks.Keys);
        Near(new(0, 0.4f, 0), clip.Tracks[3].Places[^1]);
        // It's kept with the clip, for mod check and the Problems panel.
        Assert.Equal(read.Notes, AssetCheck.Of(RecordTypes.Animation, read.Clip).Notes);
    }

    /// <summary>
    /// The game draws the root where the body stands, so a model sunk by its root would hang in the air: the parts under it are sunk instead. Forward is the body's own to go.
    /// </summary>
    [Fact]
    public void TheRootSunkSinksWhatsUnderIt()
    {
        var file = Opened().Without().Animate("Fall", [("transform 2", "translation", [0, 1], [0, 0, 0, 0.2f, -0.8f, 1.5f]), ("transform 2", "rotation", [0, 1], [0, 0, 0, 1, .. Four(About(Vector3.UnitX, -90))])]);
        using var scene = With(Puppet.Scene(), Scene, Read(file).Clip);
        var root = scene.Clips(2).Clip(Wave)!.Root!;
        Near(new(0, 0, 1.5f), root[60]);
        // On his back: what was up is behind, and all of it 0.8 down and 0.2 across, with the root's own place held at nothing.
        var hand = scene.Skeleton.Locator(0, null, 0)!.Value.Translation;
        Near(new(hand.X + 0.2f, hand.Z - 0.8f, -hand.Y), scene.Skeleton.Locator(0, Wave, 60, scene.Skeleton.Find("transform 2"))!.Value.Translation);
    }

    [Fact]
    public void WhatIsntTheModelsIsLeftOutAndWhatsMissingStaysAsItStands()
    {
        var file = Opened().Without();
        file.Nodes.Add(new JsonObject { ["name"] = "Camera" });
        file.Json["scenes"]![0]!["nodes"]!.AsArray().Add(file.Nodes.Count - 1);
        file.Node("transform 3")["children"] = new JsonArray(4);
        file.Animate("Wave", [("transform 5", "rotation", [0, 1], [0, 0, 0, 1, 1, 0, 0, 0]), ("Camera", "translation", [0, 1], [0, 0, 0, 1, 1, 1])]);
        var read = Read(file);
        Assert.Contains("transform 4 isn't in it, and stays as the model has it standing.", read.Notes);
        Assert.Contains("Camera isn't one of the model's parts, so what it does is left out.", read.Notes);
        Assert.Equal([5], ModClip.Read(read.Clip).Tracks.Keys);
    }

    /// <summary>Blender gives each object an action of its own, which an export may keep apart.</summary>
    [Fact]
    public void AnAnimationInPiecesIsOne()
    {
        var file = Opened().Animate("transform 3Action", [("transform 3", "translation", [0, 1], [0, 1, 0, 0, 0.4f, 0])])
            .Animate("transform 5Action.001", [("transform 5", "rotation", [0, 0.5f], [0, 0, 0, 1, 1, 0, 0, 0])]);
        var read = Read(file);
        Assert.Contains(read.Notes, n => n.StartsWith("It has 2 animations that each move parts of their own", StringComparison.Ordinal));
        var clip = ModClip.Read(read.Clip);
        Assert.Equal([3, 5], clip.Tracks.Keys.Order());
        Assert.Equal(61, clip.Length);
    }

    [Fact]
    public void OfSeveralAnimationsTheNewOneIsTakenOrTheOneThatsNamed()
    {
        var file = Opened().Animate("Sink", [("transform 3", "translation", [0, 1], [0, 1, 0, 0, 0.4f, 0])]);
        Assert.Equal(61, ModClip.Read(Read(file).Clip).Length);
        file.Animate("Rise", [("transform 3", "translation", [0, 2], [0, 1, 0, 0, 1.4f, 0])]);
        var which = Assert.Throws<WhichAnimationException>(() => Read(file));
        Assert.Equal(["Sink", "Rise"], which.Names);
        Assert.Equal(121, ModClip.Read(Read(file, "rise").Clip).Length);
        Assert.Contains("It has borg6 10 talk, Sink and Rise", Assert.Throws<InvalidDataException>(() => Read(file.Save(), "jump")).Message);
        // One of the model's that was made again is a copy by Blender's name for it.
        Assert.Equal(31, ModClip.Read(Read(Opened().Animate("borg6 10 talk.001", [("transform 3", "translation", [0, 0.5f], [0, 1, 0, 0, 0.4f, 0])])).Clip).Length);
    }

    // ---- Refused ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void WhatCantBeTakenIsRefusedInItsAuthorsWords()
    {
        (string, string, float[], float[])[] sink = [("transform 3", "translation", [0, 1], [0, 1, 0, 0, 0.4f, 0])];
        Assert.Contains("no animation in it", Refused(Opened().Without()));
        Assert.Contains("leaves the model standing", Refused(Opened().Without().Animate("Nothing", [("transform 3", "translation", [0, 1], [0, 1, 0, 0, 1, 0])])));
        Assert.Contains("five at most", Refused(Opened().Without().Animate("Long", [("transform 3", "translation", [0, 400], [0, 1, 0, 0, 0.4f, 0])])));

        var file = Opened().Without();
        file.Rename("aidyn:scene/0x0100", "Armature");
        Assert.Contains("which of the game's models", Refused(file.Animate("Sink", sink)));
        file = Opened().Without();
        file.Rename("aidyn:scene/0x0100", "aidyn:scene/0x0999");
        Assert.Contains("aidyn:scene/0x0999, which nothing installed has", Refused(file.Animate("Sink", sink)));

        file = Opened().Without();
        file.Node("aidyn:scene/0x0100")["children"] = new JsonArray(1, 3);
        file.Node("transform 3")["children"] = new JsonArray(4);
        Assert.Contains("transform 4 isn't under transform 3 any more", Refused(file.Animate("Sink", sink)));

        // Blender's own up, kept: every place has its Y and Z the other way about.
        file = Opened().Without();
        foreach (var part in new[] { "transform 3", "transform 4", "transform 5" })
        {
            var at = file.Stands(part, "translation");
            file.Node(part)["translation"] = new JsonArray(at[0], -at[2], at[1]);
        }
        Assert.Contains("+Y Up", Refused(file.Animate("Turn", [("transform 5", "rotation", [0, 1], [0, 0, 0, 1, 1, 0, 0, 0])])));

        file = Opened().Without();
        file.Nodes.Add(new JsonObject { ["name"] = "Bone" });
        file.Json["scenes"]![0]!["nodes"]!.AsArray().Add(file.Nodes.Count - 1);
        Assert.Contains("moves none of the model's parts", Refused(file.Animate("Bones", [("Bone", "translation", [0, 1], [0, 0, 0, 1, 1, 1])])));
        Assert.Contains("one of the game's own files", Assert.Throws<InvalidDataException>(() => Read(Puppet.Scene())).Message);
    }

    [Fact]
    public void NoFileHoweverBrokenIsAnythingButRefused()
    {
        var good = Opened().Without().Animate("Sink", [("transform 3", "translation", [0, 1], [0, 1, 0, 0, 0.4f, 0])]).Save();
        var clip = Read(good).Clip;
        var random = new Random(7);
        for (var i = 0; i < 400; i++)
        {
            foreach (var from in new[] { good, clip })
            {
                var broken = from.ToArray();
                for (var n = random.Next(1, 6); n > 0; n--)
                    broken[random.Next(20, broken.Length)] = (byte)random.Next(32, 127);
                Try(() => Read(broken));
                Try(() => ModClip.AddTo(Puppet.Scene(), Scene, [(Wave, ModClip.Read(broken))]));
            }
        }

        static void Try(Action read)
        {
            try
            {
                read();
            }
            catch (Exception e) when (e is InvalidDataException or WhichAnimationException)
            {
            }
        }
    }

    // ---- On a scene ------------------------------------------------------------------------------------------------------

    /// <summary>The game's own animations keep every key they have, and hold at rest what a mod's moves and they don't, so that nothing's left as the mod's had it.</summary>
    [Fact]
    public void TheGamesAnimationsAreAsTheyWereAndHoldAtRestWhatOnlyTheModsMoves()
    {
        var file = Opened().Without().Animate("Kick", [("transform 4", "rotation", [0, 1], [0, 0, 0, 1, 1, 0, 0, 0])]);
        using var before = SceneAsset.Parse(Puppet.Scene());
        using var after = With(Puppet.Scene(), Scene, Read(file).Clip);
        var (was, now) = (before.Reader.Root.GetProperty("animations")[0], after.Reader.Root.GetProperty("animations"));
        var kept = GlbReader.Channels(now[0]).Take(3).ToList();
        Assert.Equal(GlbReader.Channels(was), kept);
        Assert.All(kept, c => Assert.Equal(before.Reader.Floats(c.Keys), after.Reader.Floats(c.Keys)));

        // The leg, which only the kick turns.
        Assert.Equal(["transform 3", "transform 4", "transform 5"], after.Driven.Of(SceneNames.Animation(Games)).Select(d => d.Node));
        Assert.Equal(["transform 3", "transform 4", "transform 5"], after.Driven.Of(SceneNames.Animation(Wave)).Select(d => d.Node));
        // The one that holds it still did so by moving nothing, and has to put the leg back now.
        Assert.Empty(after.Extras.StillAnimations);
        Assert.Equal(["transform 3", "transform 4", "transform 5"], after.Driven.Of(SceneNames.Animation(GamesStill)).Select(d => d.Node));
        Assert.Equal((7, Puppet.Length, 61), (after.Clips(2).Clip(GamesStill)!.Length, after.Clips(2).Clip(Games)!.Length, after.Clips(2).Clip(Wave)!.Length));
    }

    /// <summary>One made for a model fits another with the same joints, whose limbs keep the lengths they have.</summary>
    [Fact]
    public void ItPlaysOnAnotherModelWithTheSameJoints()
    {
        var turn = About(Vector3.UnitX, 90);
        var clip = Read(Opened().Without().Animate("Fold", [("transform 3", "rotation", [0, 1], [0, 0, 0, 1, .. Four(turn)])])).Clip;
        var tall = Puppet.Scene(tall: 2);
        Assert.Null(ModClip.Read(clip).Misfit(JointsOf(tall), Tall));
        using var scene = With(tall, Tall, clip);
        var (rest, hips) = (scene.Skeleton.Locator(0, null, 0)!.Value.Translation, new Vector3(0, 2, 0));
        Near(hips + Vector3.Transform(rest - hips, turn), scene.Skeleton.Locator(0, Wave, 60)!.Value.Translation);

        var other = JointsOf(Puppet.Scene(legUnder: 2));
        // One that doesn't move the leg plays there all the same.
        Assert.Null(ModClip.Read(clip).Misfit(other, Other));
        clip = Read(Opened().Without().Animate("Kick", [("transform 4", "rotation", [0, 1], [0, 0, 0, 1, 1, 0, 0, 0])])).Clip;
        Assert.Equal("It was made for aidyn:scene/0x0100, and aidyn:scene/0x0102 has its transform 4 under transform 2, not under transform 3, so it can't play there: write that model out and animate it.",
            ModClip.Read(clip).Misfit(other, Other));
    }

    /// <summary>Its name in the glTF is one that Godot keeps as it is and doesn't take for a wish to loop.</summary>
    [Fact]
    public void ItsNameInTheSceneSaysWhichItIs()
    {
        foreach (var id in new[] { Wave, RecordId.Parse("my_mod:animation/loop"), Games })
        {
            var name = SceneNames.Animation(id);
            Assert.DoesNotContain(name, c => c is ':' or '/' or ',' or '[');
            Assert.False(name.EndsWith("loop", StringComparison.Ordinal) || name.StartsWith("loop", StringComparison.Ordinal));
            Assert.True(SceneNames.TryAnimation(name, out var back));
            Assert.Equal(id, back);
        }
        Assert.False(SceneNames.TryAnimation("Wave", out _));
        Assert.False(SceneNames.TryAnimation("mod clip", out _));
    }

    // ---- In a mod --------------------------------------------------------------------------------------------------------

    private string Base()
    {
        string Actor(string id, string scene) => $$"""{ "id": "{{id}}", "scene": "{{scene}}", "rootTransform": 2, "initialState": 0, "states": [{ "index": 0, "animation": "aidyn:animation/0x000A", "branches": [] }] }""";
        var dir = _temp.Add(BasePlugin.Folder, null, ("a.json", $"[{Actor("aidyn:actor/0x0200", Scene.ToString())}, {Actor("aidyn:actor/0x0201", Other.ToString())}, {{ \"id\": \"aidyn:request/9\", \"label\": \"Dying\" }}]"));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
        foreach (var (id, glb) in new[] { (Scene, Puppet.Scene()), (Tall, Puppet.Scene(tall: 2)), (Other, Puppet.Scene(legUnder: 2)), (Still, Puppet.Scene(hasAnimations: false)) })
        {
            var path = Path.Combine(dir, "assets", "aidyn", "scene", id.Key + ".glb");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, glb);
        }
        return dir;
    }

    private string Desktop(string name, byte[] content)
    {
        var path = Path.Combine(_temp.Root, "desktop", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    private static string Kicks(string actor) =>
        $$"""{ "patch": "{{actor}}", "states": [{ "index": "mymod:kick", "animation": "mymod:animation/kick", "branches": [] }, { "index": 0, "branches": [{ "request": "aidyn:request/9", "chance": 100, "interrupts": true, "state": "mymod:kick" }] }] }""";

    [Fact]
    public void ItsBroughtInUsedAndKeptByTheMod()
    {
        Base();
        _temp.Add("mymod", ["aidyn"], ("actors.json", Kicks("aidyn:actor/0x0200")));
        var session = ModSession.Open(_temp.Root, "mymod");
        Assert.Contains("mymod:animation/kick names an asset no plugin has", Assert.Single(session.CheckRest().Report.Problems).Message);
        var kick = Opened().Without().Animate("Kick", [("transform 4", "rotation", [0, 1], [0, 0, 0, 1, 1, 0, 0, 0])]).Save();
        var path = Desktop("Kick.glb", kick);
        Assert.Equal([RecordTypes.Animation], BringIn.TypesFor(path));
        var (_, made) = BringIn.BringAll(session, [path]);
        var id = Assert.Single(made);
        Assert.Equal("mymod:animation/kick", id.ToString());
        Assert.True(session.CheckRest().Report.IsClean, session.CheckRest().Report.Describe());
        Assert.True(RecordNames.IsThere(session.Catalog, id));

        // Only the scene that's played on has it, and nothing of the model came with it.
        var file = session.Plugins.SceneFile(Scene)!;
        Assert.Equal([id], file.Clips.Select(c => c.Id));
        Assert.Empty(session.Plugins.SceneFile(Tall)!.Clips);
        Assert.Equal([id], session.Plugins.SceneFile(Tall, id)!.Clips.Select(c => c.Id));
        Assert.Equal(61, ActorClips.For(session.Plugins, Scene, 2)!.Clip(id)!.Length);
        Assert.Equal(File.ReadAllBytes(session.Plugins.FindAsset(Tall, "glb")!), session.Plugins.SceneFile(Tall)!.Read());
        var kept = new BlenderFile(session.Mod!.Asset(id)!);
        Assert.All(new[] { "meshes", "materials", "images", "textures" }, part => Assert.Null(kept.Json[part]));

        // Another in its place is seen, and undoing it brings the first back.
        BringIn.Bring(session, Desktop("Kick.glb", Opened().Without().Animate("Kick", [("transform 4", "rotation", [0, 2], [0, 0, 0, 1, 1, 0, 0, 0])]).Save()), id);
        Assert.Equal(121, ActorClips.For(session.Plugins, Scene, 2)!.Clip(id)!.Length);
        Assert.NotEqual(file, session.Plugins.SceneFile(Scene));
        session.Undo();
        Assert.Equal(61, ActorClips.For(session.Plugins, Scene, 2)!.Clip(id)!.Length);
        session.Save();
        Assert.True(ModSession.Open(_temp.Root, "mymod").CheckRest().Report.IsClean);
    }

    [Fact]
    public void WhatAModMayntHaveIsRefused()
    {
        Base();
        var mod = _temp.Add("mymod", ["aidyn"], ("actors.json", Kicks("aidyn:actor/0x0201")));
        var session = ModSession.Open(_temp.Root, "mymod");
        var path = Desktop("kick.glb", Opened().Without().Animate("Kick", [("transform 4", "rotation", [0, 1], [0, 0, 0, 1, 1, 0, 0, 0])]).Save());
        // The game's model isn't the mod's to have, by either way in.
        Assert.Contains("can't be a model", Assert.Throws<ModEditException>(() => BringIn.Bring(session, path, RecordId.Parse("mymod:scene/kick"))).Message);
        Assert.Contains("isn't the mod's to have", AssetCheck.Of(RecordTypes.Scene, Out()).Problem);
        // Nor is there a file of the game's animations to take the place of.
        Assert.Contains("inside its models", Assert.Throws<ModEditException>(() => BringIn.Bring(session, path, Games)).Message);

        // On an actor whose model is put together another way it's a problem at the state that names it.
        BringIn.Bring(session, path, RecordId.Parse("mymod:animation/kick"));
        var problem = Assert.Single(session.CheckRest().Report.Problems);
        Assert.Equal(("mymod", "aidyn:actor/0x0201", "states[mymod:kick].animation"), (problem.Plugin, problem.Record.ToString(), problem.Path));
        Assert.Contains("mymod:animation/kick doesn't fit. It was made for aidyn:scene/0x0100", problem.Message);

        // Copied into the folder as Blender saved it, it says what to do.
        var raw = Path.Combine(mod, "assets", "mymod", "animation", "kick.glb");
        Directory.CreateDirectory(Path.GetDirectoryName(raw)!);
        File.Copy(path, raw);
        Assert.Contains("bring in what Blender saved", ModSession.Open(_temp.Root, "mymod").CheckRest().Report.Describe());
    }
}
