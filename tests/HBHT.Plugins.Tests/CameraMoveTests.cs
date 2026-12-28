using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;

namespace HBHT.Plugins.Tests;

/// <summary>A camera's move read from what an artist's program saved (docs/systems/cinematics.md#a-move-from-blender): what Blender itself exported, and by code what it takes to go wrong.</summary>
public sealed class CameraMoveTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    // ---- What Blender exported -----------------------------------------------------------------------------------------------

    /// <summary>A crane under a shot's empty that was moved and turned, with a lean and a lens that changes, 24 frames a second: each tick is what Blender had it be.</summary>
    [Theory]
    [InlineData("camera")]
    [InlineData("camera_apart")]
    public void ItIsOnEachTickWhatBlenderHadItBe(string name)
    {
        var read = CameraMoveReader.Read(MovingModels.Exported(name));
        var (move, was) = (CameraMove.Read(read.File), MovingModels.CameraWas());
        Assert.Equal("mymod:shot/walk", read.Shot.ToString());
        // Frame 1 of 24 is at tick 2.5, and frame 25 at 62.5.
        Assert.Equal((2, 62, 0), (move.Begins, move.Length, move.Notes.Count));
        Assert.Equal(62, was.Length);
        Assert.Empty(move.Cuts);
        // Every fifth tick is on a frame. Between two frames it's on the straight way from the one to the other, where Blender's own curve bends a little.
        for (var i = 0; i < was.Length; i++)
        {
            var (s, w) = (move.At(i), was[i]);
            var off = (move.Begins + i) % 5 == 0 ? 1f : 100;
            Near(new(w[0], w[1], w[2]), s.Place, 2e-4f * off, i);
            Near(new(w[3], w[4], w[5]), Vector3.Transform(-Vector3.UnitZ, s.Turn), 5e-5f * off, i);
            Near(new(w[6], w[7], w[8]), Vector3.Transform(Vector3.UnitY, s.Turn), 5e-5f * off, i);
            Assert.True(MathF.Abs(w[9] - s.Fov) < 0.0015f * off, $"{i}: {w[9]} was seen, and {s.Fov} is");
        }
        Assert.Equal("It's 1.03 s long, 62 ticks, with a lens that goes from 39.8° to 13.6°.", read.Says);
    }

    private static void Near(Vector3 was, Vector3 now, float most, int at) => Assert.True(Vector3.Distance(was, now) < most, $"{at}: {was} it was, and {now} it is");

    /// <summary>Without <i>Export Animation Pointer</i>, which is off until it's turned on, Blender leaves the lens as it is on the first frame.</summary>
    [Fact]
    public void ALensThatIsntInTheFileStaysAsItWas()
    {
        var file = Edited("camera_apart", root =>
        {
            var animations = root["animations"]!.AsArray();
            animations.Remove(animations.Single(a => a!["channels"]!.AsArray().Any(c => (string?)c!["target"]!["path"] == "pointer")));
        });
        Assert.EndsWith("with a lens of 39.8° throughout.", CameraMoveReader.Read(file).Says);
    }

    // ---- By code -------------------------------------------------------------------------------------------------------------

    private static byte[] Edited(string name, Action<JsonObject> edit)
    {
        var glb = MovingModels.Exported(name);
        var file = new BlenderFile(glb);
        edit(file.Json);
        return TestArt.Glb(file.Json, glb.AsSpan(28 + BitConverter.ToInt32(glb, 12)).ToArray());
    }

    /// <summary>A camera as Blender saves one, still, to be moved.</summary>
    private static BlenderFile Camera(Vector3 at = default) => new BlenderFile(CameraMove.Write(0, [new CameraSample(at, Quaternion.Identity, 45)])).Without();

    private static float[] Places(params Vector3[] at) => [.. at.SelectMany(v => new[] { v.X, v.Y, v.Z })];

    private static CameraMove Move(BlenderFile file, string? camera = null, string? animation = null) => CameraMove.Read(CameraMoveReader.Read(file.Save(), camera, animation).File);

    /// <summary>Two seconds at each of the rates films are made at, from frame 1 as Blender's are, along a line at one speed: every tick is on it.</summary>
    [Theory]
    [InlineData(24, 2, 117)]
    [InlineData(30, 2, 117)]
    [InlineData(60, 1, 119)]
    public void AnyFrameRateIsOnTheGamesTicks(int fps, int begins, int length)
    {
        var times = Enumerable.Range(1, fps * 2 - 1).Select(f => f / (float)fps).ToArray();
        var move = Move(Camera().Animate("CameraAction", [("camera", "translation", times, Places([.. times.Select(t => new Vector3(t, 0, -2 * t))]))]));
        Assert.Equal(begins, move.Begins);
        Assert.Equal(length, move.Length);
        for (var i = 0; i < move.Length; i++)
        {
            var time = Math.Clamp((begins + i) / 60f, times[0], times[^1]);
            Near(new(time, 0, -2 * time), move.At(i).Place, 1e-4f, i);
        }
        // Before it began and after it's over it's where it was then.
        Assert.Equal((move.Samples[0], move.Samples[^1]), (move.At(-20), move.At(9999)));
    }

    /// <summary>A cut between two frames of a slower film is a cut in the game too, and not a rush from the one place to the other.</summary>
    [Fact]
    public void ACutStaysACut()
    {
        var times = Enumerable.Range(0, 25).Select(f => f / 24f).ToArray();
        var move = Move(Camera().Animate("CameraAction", [("camera", "translation", times, Places([.. times.Select((t, f) => f < 12 ? new Vector3(t, 0, 0) : new Vector3(20 + t, 0, 0))]))]));
        // Frame 12 is on tick 30.
        Assert.Equal([30], move.Cuts);
        Assert.All(Enumerable.Range(0, 30), i => Assert.True(move.At(i).Place.X < 1));
        Assert.True(move.At(30).Place.X > 20);
    }

    [Fact]
    public void WhatCarriesItCountsAndItsSizeDoesnt()
    {
        var file = Camera(new Vector3(0, 0, 2));
        file.Wrap("dolly", new Vector3(1, 0, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2), 3);
        var move = Move(file);
        // Three times as far out, turned with it, and it sees what it saw.
        Near(new(7, 0, 0), move.At(0).Place, 1e-4f, 0);
        Near(-Vector3.UnitX, Vector3.Transform(-Vector3.UnitZ, move.At(0).Turn), 1e-4f, 0);
        Assert.Equal((1, 45f), (move.Length, move.At(0).Fov));
        Assert.Contains("Bake All Objects Animations", Assert.Single(move.Notes));
    }

    [Fact]
    public void OfSeveralCamerasAndOfSeveralAnimationsTheAuthorSaysWhich()
    {
        var file = Camera();
        file.Rename("camera", "wide");
        file.Json["cameras"]!.AsArray().Add(file.Json["cameras"]![0]!.DeepClone());
        file.Nodes.Add(new JsonObject { ["name"] = "close", ["camera"] = 1, ["translation"] = new JsonArray(5, 0, 0) });
        file.Json["scenes"]![0]!["nodes"]!.AsArray().Add(1);
        var which = Assert.Throws<WhichCameraException>(() => CameraMoveReader.Read(file.Save()));
        Assert.Equal(["close", "wide"], which.Names.Order());
        Assert.Equal(5, Move(file, "Close").At(0).Place.X);
        Assert.Equal("It has no camera called far. It has wide and close.", Assert.Throws<InvalidDataException>(() => CameraMoveReader.Read(file.Save(), "far")).Message);

        file = Camera();
        foreach (var (name, x) in new[] { ("Take 1", 1f), ("Take 2", 2f) })
            file.Animate(name, [("camera", "translation", [0, 1], Places(default, new(x, 0, 0)))]);
        Assert.Equal(["Take 1", "Take 2"], Assert.Throws<WhichAnimationException>(() => CameraMoveReader.Read(file.Save())).Names);
        Assert.Equal(2, Move(file, animation: "take 2").Samples[^1].Place.X);
        // The one it was written out with is passed over for the author's.
        Assert.Equal(1, Move(Camera().Animate(ShotModel.Animation, [("camera", "translation", [0, 1], Places(default, new(9, 0, 0)))]).Animate("Mine", [("camera", "translation", [0, 1], Places(default, new(1, 0, 0)))])).Samples[^1].Place.X);
    }

    [Fact]
    public void AFileThatCantBeUsedSaysWhy()
    {
        void Says(string words, byte[] file) => Assert.Contains(words, Assert.Throws<InvalidDataException>(() => CameraMoveReader.Read(file)).Message);
        Says("There's no camera in it. In Blender's export, turn on Cameras", Edited("camera", root =>
        {
            foreach (var node in root["nodes"]!.AsArray())
                node!.AsObject().Remove("camera");
        }));
        Says("+Y Up on", Edited("camera", root => root["nodes"]!.AsArray().Single(n => (string?)n!["name"] == "up")!["translation"] = new JsonArray(0, 0, 1)));
        Says("set its lens's Type to Perspective", Edited("camera", root => root["cameras"]![0]!["type"] = "orthographic"));
        Says("one may be five at most", Camera().Animate("Long", [("camera", "translation", [0, 301], Places(default, Vector3.One))]).Save());
    }

    // ---- As a file of the mod's ----------------------------------------------------------------------------------------------

    private string Desktop(string name, byte[] content)
    {
        var path = Path.Combine(_temp.Root, "desktop", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    [Fact]
    public void ItIsKeptAloneAndReadBackAsItWas()
    {
        _temp.Add("aidyn", null, ("base.json", "[]"));
        var session = ModSession.New(_temp.Root, new PluginManifest("mymod", "My Mod", "1.0.0", ["aidyn"]));
        var path = Desktop("Big Crane.glb", MovingModels.Exported("camera"));
        Assert.Equal([RecordTypes.CameraMove], BringIn.TypesFor(path));
        var (_, made) = BringIn.BringAll(session, [path]);
        var id = Assert.Single(made);
        Assert.Equal("mymod:cameramove/big_crane", id.ToString());
        Assert.True(session.CheckRest().Report.IsClean, session.CheckRest().Report.Describe());
        var move = CameraMove.For(session.Plugins, id)!;
        Assert.Equal(CameraMove.Read(CameraMoveReader.Read(File.ReadAllBytes(path)).File).Samples, move.Samples);
        // Written again it's the same, to the byte.
        Assert.Equal(File.ReadAllBytes(session.Plugins.FindAsset(id, "glb")!), CameraMove.Write(move.Begins, move.Samples));
        session.Undo();
        Assert.Null(CameraMove.For(session.Plugins, id));
    }

    /// <summary>What a shot was written out as is the game's place and people, and is refused as anything of the mod's, whoever puts it there.</summary>
    [Fact]
    public void AShotThatWasWrittenOutIsNeverAModel()
    {
        _temp.Add("aidyn", null, ("base.json", "[]"));
        var session = ModSession.New(_temp.Root, new PluginManifest("mymod", "My Mod", "1.0.0", ["aidyn"]));
        var path = Desktop("walk.glb", MovingModels.Exported("camera"));
        Assert.Throws<ModEditException>(() => BringIn.Bring(session, path, RecordId.Parse("mymod:scene/walk")));
        var plugins = Path.Combine(_temp.Root, "somewhere", "plugins");
        Assert.Contains("which a mod must never have", BringIn.WhyNotThere(Path.Combine(plugins, "mymod", "walk.glb"), plugins));
        Assert.Null(BringIn.WhyNotThere(path, plugins));
        // A mod that's being made somewhere else.
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(path)!, "plugin.json"), "{}");
        Assert.NotNull(BringIn.WhyNotThere(path, plugins));
    }

    [Fact]
    public void AFilePutInTheFolderByHandIsAProblem()
    {
        _temp.Add("aidyn", null, ("base.json", "[]"));
        _temp.Mod("mymod", "[]");
        var at = Path.Combine(_temp.Root, "mymod", "assets", "mymod", "cameramove", "crane.glb");
        Directory.CreateDirectory(Path.GetDirectoryName(at)!);
        File.WriteAllBytes(at, MovingModels.Exported("camera"));
        Assert.Contains("bring in what Blender saved", ModSession.Open(_temp.Root, "mymod").CheckRest().Report.Describe());
    }
}
