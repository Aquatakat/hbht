using System.Text;
using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;

namespace HBHT.Plugins.Tests;

/// <summary>A mod's own pictures and models (docs/systems/plugins.md#a-mods-assets): what's taken, what's refused and in what words, and bringing them in. All of it is made here.</summary>
public sealed class ModAssetsTests : IDisposable
{
    private static readonly RecordId Hat = RecordId.Parse("mymod:image/hat"), Icon = RecordId.Parse("aidyn:image/0x0012"), Hut = RecordId.Parse("mymod:scene/hut"),
        Grass = RecordId.Parse("aidyn:texture/0x0A12");

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private string Base()
    {
        var dir = _temp.Add(BasePlugin.Folder, null, ("a.json", """[{ "id": "aidyn:item/0x0712", "kind": "Misc", "name": "Club", "icon": "aidyn:image/0x0012" }]"""));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
        Write(dir, "aidyn/image/0x0012.png", TestArt.Png(16, 16));
        Write(dir, "aidyn/texture/0x0A12.png", TestArt.Png(32, 32));
        return dir;
    }

    private static string Write(string plugin, string name, byte[] content)
    {
        var path = Path.Combine(plugin, "assets", name.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    // ---- Loading ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void AModReplacesAndAddsImagesOfAnySize()
    {
        var (game, mod) = (Base(), _temp.Mod("mymod", """
            [{ "id": "mymod:item/hat", "kind": "Misc", "name": "Hat", "icon": "mymod:image/hat" }, { "id": "mymod:entity/odo", "name": "Odo", "portrait": "mymod:image/odo" }]
            """));
        var (club, hat) = (Write(mod, "aidyn/image/0x0012.png", TestArt.Png(128, 128)), Write(mod, "mymod/image/hat.png", TestArt.Png(200, 200)));
        Write(mod, "mymod/image/odo.png", TestArt.Png(512, 512));
        Write(mod, "mymod/image/sign.png", TestArt.Png(100, 50));
        var set = PluginSet.Load([game, mod]);

        Assert.Equal(club, set.FindAsset(Icon, "png"));
        Assert.Equal(hat, set.FindAsset(Hat, "png"));
        // Each is drawn at its place's size, and one with no place at its own.
        Assert.Equal((16, 16), set.ImageSize(Icon));
        Assert.Equal((16, 16), set.ImageSize(Hat));
        Assert.Equal((40, 40), set.ImageSize(RecordId.Parse("mymod:image/odo")));
        Assert.Equal((100, 50), set.ImageSize(RecordId.Parse("mymod:image/sign")));
        Assert.Empty(set.Conflicts);
    }

    [Fact]
    public void ATexturesReplacementIsFoundByTheNameTheModelsHaveItBy()
    {
        var (game, mod) = (Base(), _temp.Add("mymod", ["aidyn"]));
        Assert.Null(PluginSet.Load([game, mod]).ReplacedTextures.For(SceneNames.Image(0x0A12)));
        var grass = Write(mod, "aidyn/texture/0x0A12.png", TestArt.Png(256, 256));
        var replaced = PluginSet.Load([game, mod]).ReplacedTextures;
        Assert.Equal(grass, replaced.For(SceneNames.Image(0x0A12)));
        Assert.Null(replaced.For(SceneNames.Image(0x0A13)));
        Assert.Null(replaced.For("planks"));
        Assert.Equal([grass], replaced.In(TestArt.Hut(j => j["images"]![0]!["name"] = SceneNames.Image(0x0A12))));
        Assert.Empty(replaced.In(TestArt.Hut()));
    }

    [Fact]
    public void OfTwoModsWithOneAssetTheLaterWinsAndTheReportSaysSo()
    {
        var (game, one, two) = (Base(), _temp.Add("one", ["aidyn"]), _temp.Add("two", ["aidyn"]));
        Write(one, "aidyn/image/0x0012.png", TestArt.Png(16, 16));
        Write(one, "one/image/a.png", TestArt.Png(16, 16));
        var last = Write(two, "aidyn/image/0x0012.png", TestArt.Png(16, 16));
        var set = PluginSet.Load([game, one, two]);
        Assert.Equal(last, set.FindAsset(Icon, "png"));
        var conflict = Assert.Single(set.Conflicts);
        Assert.Equal((Icon, FieldConflict.File, "two"), (conflict.Record, conflict.Path, conflict.Winner));
        Assert.Equal(["one", "two"], conflict.Plugins);
    }

    public static TheoryData<string, byte[], string> Unfit => new()
    {
        { "aidyn/image/0x0012.png", [], "empty" },
        { "aidyn/image/0x0012.png", TestArt.Png(16, 16)[..60], "cut short" },
        { "aidyn/image/0x0012.png", [0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0], "a JPEG" },
        { "aidyn/image/0x0012.png", TestArt.Png(4097, 1), "4096 pixels a side" },
        { "aidyn/image/0x0012.jpg", [0xFF, 0xD8, 0xFF, 0xE0], "Save it as a PNG" },
        { "aidyn/image/0x0999.png", TestArt.Png(16, 16), "There's no aidyn:image/0x0999 to replace" },
        { "elsewhere/image/a.png", TestArt.Png(16, 16), "elsewhere isn't installed" },
        { "mymod/image/Straw Hat.png", TestArt.Png(16, 16), "small letters" },
        { "hat.png", TestArt.Png(16, 16), "assets/mymod/image" },
        { "mymod/item/hat.png", TestArt.Png(16, 16), "have no file of their own" },
        { "mymod/scene/hut.gltf", "{}"u8.ToArray(), "glTF Binary" },
        { "mymod/scene/hut.glb", [], "empty" },
        { "mymod/scene/hut.glb", TestArt.Hut()[..2000], "cut short" },
        { "mymod/scene/hut.glb", TestArt.Png(4, 4), "a PNG" },
    };

    [Theory, MemberData(nameof(Unfit))]
    public void AFileThatCantBeUsedIsAProblemWithItsReasonAndLeftOut(string name, byte[] content, string says)
    {
        var (game, mod) = (Base(), _temp.Add("mymod", ["aidyn"]));
        Write(mod, name, content);
        var set = PluginSet.LoadWithProblems([game, mod]);
        var problem = Assert.Single(set.LoadProblems);
        Assert.Contains(says, problem.Message);
        Assert.Contains($"assets/{name}", problem.ToString());
        Assert.Equal("mymod", problem.Plugin);
        // The game's own is drawn instead.
        Assert.StartsWith(game, set.FindAsset(Icon, "png"), StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => PluginSet.Load([game, mod]));
    }

    [Fact]
    public void WhatNamesABrokenModelIsntAProblemOfItsOwn()
    {
        var (game, mod) = (Base(), _temp.Mod("mymod", """{ "id": "mymod:item/hat", "kind": "Misc", "name": "Hat", "icon": "mymod:image/hat" }"""));
        Write(mod, "mymod/image/hat.png", []);
        var report = PluginSet.LoadWithProblems([game, mod]).Validate();
        Assert.Contains("assets/mymod/image/hat.png", Assert.Single(report.All).ToString());
        Assert.NotNull(report.DescribeFollowing());
    }

    // ---- Models ----------------------------------------------------------------------------------------------------------

    [Fact]
    public void ABlenderExportIsReadWithItsFacesAndMaterials()
    {
        var made = OrdinaryModel.Read(TestArt.Hut());
        using var scene = SceneAsset.Parse(made);
        Assert.True(OrdinaryModel.IsOrdinary(scene.Reader.Root));
        Assert.Equal(12, SceneMesh.Read(made).Count);
        var materials = scene.Reader.Root.GetProperty("materials");
        Assert.True(materials[0].GetProperty("doubleSided").GetBoolean());
        Assert.Equal(0.35f, materials[1].GetProperty("pbrMetallicRoughness").GetProperty("baseColorFactor")[1].GetSingle());
        Assert.True(ImageHeader.IsPng(scene.Reader.Image(0)));
        Assert.False(scene.HasAnimator);
        Assert.Empty(OrdinaryModel.Notes(TestArt.Hut()));
        // Read again, it's the same.
        Assert.Equal(12, SceneMesh.Read(OrdinaryModel.Read(made)).Count);
    }

    [Fact]
    public void TheImportersOwnIsLeftAsItIs()
    {
        var importers = TestArt.Hut(j => j["asset"]!["generator"] = OrdinaryModel.Importer);
        Assert.Same(importers, OrdinaryModel.Read(importers));
    }

    [Fact]
    public void ANodesNameMeansNothingButALocators()
    {
        using var scene = SceneAsset.Parse(TestArt.Hut(j => (j["nodes"]![0]!["name"], j["nodes"]![1]!["name"]) = ("sign facing", "locator 3")));
        Assert.Equal(["node 0", "locator 3"], scene.Reader.Root.GetProperty("nodes").EnumerateArray().Select(n => n.GetProperty("name").GetString()).Order(StringComparer.Ordinal).Reverse());
    }

    public static TheoryData<string, Action<JsonObject>, string> Refused => new()
    {
        { "Draco", j => j["extensionsUsed"] = new JsonArray("KHR_draco_mesh_compression"), "Compression off" },
        { "meshopt", j => j["extensionsRequired"] = new JsonArray("EXT_meshopt_compression"), "gltfpack" },
        { "WebP", j => j["extensionsRequired"] = new JsonArray("EXT_texture_webp"), "PNG or JPEG" },
        { "something new", j => j["extensionsRequired"] = new JsonArray("ACME_future"), "ACME_future" },
        { "an armature", j => (j["skins"], j["nodes"]![0]!["skin"]) = (new JsonArray(new JsonObject { ["joints"] = new JsonArray(1) }), 0), "armature" },
        { "strips", j => j["meshes"]![0]!["primitives"]![0]!["mode"] = 5, "strips or fans" },
        { "sparse", j => j["accessors"]![0]!["sparse"] = new JsonObject(), "sparsely" },
        { "a moved texture", j => j["materials"]![0]!["pbrMetallicRoughness"]!["baseColorTexture"]!["extensions"] =
            new JsonObject { ["KHR_texture_transform"] = new JsonObject { ["scale"] = new JsonArray(2, 2) } }, "Planks" },
        { "a file outside", j => j["images"]![0] = new JsonObject { ["uri"] = "../../secret.png" }, "files outside it" },
        { "nothing in it", j => j["nodes"] = new JsonArray(new JsonObject(), new JsonObject()), "nothing in it to draw" },
        { "a loop", j => j["nodes"]![1]!["children"] = new JsonArray(0), "never ends" },
        { "a view past the end", j => j["bufferViews"]![0]!["byteOffset"] = 1 << 30, "cut short" },
        { "a count past the end", j => j["accessors"]![0]!["count"] = 1 << 30, "cut short" },
        { "an old version", j => j["asset"]!["version"] = "1.0", "glTF 2.0" },
        { "a node that isn't there", j => j["scenes"]![0]!["nodes"] = new JsonArray(77), "put together" },
        { "a text for a number", j => j["nodes"]![0]!["mesh"] = "Cube", "put together" },
    };

    [Theory, MemberData(nameof(Refused))]
    public void WhatCantBeDrawnIsRefusedInWords(string what, Action<JsonObject> change, string says)
    {
        var problem = AssetCheck.Of(RecordTypes.Scene, TestArt.Hut(change)).Problem;
        Assert.True(problem?.Contains(says) == true, $"{what}: {problem}");
    }

    [Fact]
    public void WhatsOnlyLeftOutIsANote()
    {
        var notes = OrdinaryModel.Notes(TestArt.Hut(j =>
        {
            j["animations"] = new JsonArray(new JsonObject());
            j["materials"]![0]!["normalTexture"] = new JsonObject { ["index"] = 0 };
            j["materials"]![1]!["emissiveFactor"] = new JsonArray(1, 1, 1);
            j["nodes"]![0]!["scale"] = new JsonArray(1000, 1000, 1000);
        }));
        Assert.Equal(4, notes.Count);
        Assert.Contains(notes, n => n.Contains("animations"));
        Assert.Contains(notes, n => n.Contains("\"Thatch\" glows"));
        Assert.Contains(notes, n => n.Contains("5000 units"));
    }

    [Fact]
    public void NoBrokenFileIsAnythingButAProblem()
    {
        // Every kind of damage a file may have, in its glTF and in its numbers.
        var whole = TestArt.Hut();
        var random = new Random(5);
        for (var i = 0; i < 3000; i++)
        {
            var broken = (byte[])whole.Clone();
            for (var n = random.Next(1, 4); n > 0; n--)
                broken[random.Next(random.Next(2) == 0 ? 2600 : broken.Length)] = (byte)random.Next(256);
            AssetCheck.Of(RecordTypes.Scene, random.Next(4) == 0 ? broken[..random.Next(broken.Length)] : broken);
        }
    }

    // ---- Bringing in -----------------------------------------------------------------------------------------------------

    private ModSession Session()
    {
        Base();
        var session = ModSession.New(_temp.Root, new PluginManifest("mymod", "Mine", "1.0.0", ["aidyn"]));
        session.Save();
        return session;
    }

    private string Desktop(string name, byte[] content)
    {
        var path = Path.Combine(_temp.Root, "desktop", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    [Fact]
    public void AFileBroughtInIsAStepThatsThereAtOnceAndSavedWithTheRest()
    {
        var session = Session();
        var picture = TestArt.Png(64, 64);
        var (change, made) = BringIn.BringAll(session, [Desktop("Straw Hat.png", picture), Desktop("hut.glb", TestArt.Hut())]);
        Assert.Equal(["mymod:image/straw_hat", "mymod:scene/hut"], made.Select(m => m.ToString()));
        Assert.True(change.Assets);
        Assert.Equal(made.ToHashSet(), change.Records.ToHashSet());
        Assert.All(made, id => Assert.Equal(ChangeKind.Added, session.ChangeTo(id)!.Kind));
        Assert.All(made, id => Assert.NotNull(session.Catalog.Find(id)));
        // Before it's saved it's read from elsewhere, and nothing is in the mod's folder.
        Assert.Equal(picture, File.ReadAllBytes(session.Plugins.FindAsset(made[0], "png")!));
        Assert.False(Directory.Exists(Path.Combine(session.Mod!.Directory, "assets")));

        session.Undo();
        Assert.Null(session.Catalog.Find(made[0]));
        Assert.Null(session.Plugins.FindAsset(made[1], "glb"));
        session.Redo();
        session.Save();
        Assert.Equal(picture, File.ReadAllBytes(Path.Combine(session.Mod.Directory, "assets", "mymod", "image", "straw_hat.png")));
        Assert.True(ModSession.Open(_temp.Root, "mymod").CheckRest().Report.IsClean);

        session.Remove(made[0]);
        session.Save();
        Assert.False(File.Exists(Path.Combine(session.Mod.Directory, "assets", "mymod", "image", "straw_hat.png")));
    }

    [Fact]
    public void AnotherFileForTheSameAssetIsAChangeToWhatHasIt()
    {
        var session = Session();
        BringIn.Bring(session, Desktop("a.png", TestArt.Png(16, 16)), Icon);
        Assert.Equal(ChangeKind.Changed, session.ChangeTo(Icon)!.Kind);
        var first = session.Plugins.FindAsset(Icon, "png");
        var change = BringIn.Bring(session, Desktop("a.png", TestArt.Png(16, 16, 0x00FF00FFu)), Icon).Change;
        Assert.Equal([Icon], change.Records);
        Assert.NotEqual(first, session.Plugins.FindAsset(Icon, "png"));
        session.Save();

        // Drawn over by the artist, whose program saved it in the mod's folder.
        Write(session.Mod!.Directory, "aidyn/image/0x0012.png", TestArt.Png(32, 32));
        Assert.Empty(session.Refresh());
        Assert.Equal((32, 32), PngHeader.Size(session.Plugins.FindAsset(Icon, "png")!));
        // Saved badly, it's said, and then it isn't.
        Write(session.Mod.Directory, "aidyn/image/0x0012.png", []);
        session.Refresh();
        Assert.Contains("assets/aidyn/image/0x0012.png", Assert.Single(session.CheckRest().Report.All).ToString());
        session.Undo();
        Assert.True(session.CheckRest().Report.IsClean);

        session.Remove(Icon);
        Assert.StartsWith(Path.Combine(_temp.Root, BasePlugin.Folder), session.Plugins.FindAsset(Icon, "png"), StringComparison.Ordinal);
        Assert.Null(session.ChangeTo(Icon));
    }

    [Fact]
    public void AGltfComesWithItsFilesInIt()
    {
        var session = Session();
        var (json, bin) = TestArt.HutParts();
        json = (JsonObject)JsonNode.Parse(json.ToJsonString())!;
        var view = json["bufferViews"]![json["images"]![0]!["bufferView"]!.GetValue<int>()]!;
        var planks = bin[view["byteOffset"]!.GetValue<int>()..][..view["byteLength"]!.GetValue<int>()];
        json["images"]![0] = new JsonObject { ["uri"] = "textures/my%20planks.png" };
        json["buffers"]![0]!["uri"] = "hut.bin";
        var path = Desktop("hut.gltf", Encoding.UTF8.GetBytes(json.ToJsonString()));
        Assert.Contains("hut.bin", Assert.Throws<ModEditException>(() => BringIn.Bring(session, path, Hut)).Message);
        Desktop("hut.bin", bin);
        Desktop("textures/my planks.png", planks);
        BringIn.Bring(session, path, Hut);
        using var scene = SceneAsset.Parse(session.Mod!.Asset(Hut)!);
        Assert.Equal(planks, scene.Reader.Image(0));
        Assert.Equal(12, SceneMesh.For(session.Plugins, Hut).Count);

        // Nothing is read from outside its folder.
        foreach (var outside in new[] { "../secret.bin", "C:/secret.bin", "/etc/secret.bin", "%2e%2e/secret.bin", "https://example.com/hut.bin", "textures/..\\\\..\\\\secret.bin" })
        {
            json["buffers"]![0]!["uri"] = outside;
            Desktop("hut.gltf", Encoding.UTF8.GetBytes(json.ToJsonString()));
            Assert.Contains("own folder", Assert.Throws<ModEditException>(() => BringIn.Bring(session, path, Hut)).Message);
        }
    }

    [Fact]
    public void WhatCantBeBroughtInChangesNothing()
    {
        var session = Session();
        foreach (var (file, content, id, says) in new (string, byte[], RecordId, string)[]
        {
            ("hat.jpg", [0xFF, 0xD8, 0xFF], Hat, "isn't a PNG"), ("hut.blend", [1], Hut, "export it as glTF"), ("song.ogg", [1], Hat, "can't be an image"), ("hat.png", [1], Hat, "something else"),
            ("hat.png", TestArt.Png(4, 4), Hut, "can't be a model"), ("hat.png", TestArt.Png(4, 4), RecordId.Parse("aidyn:image/0x0999"), "0x0999"),
            ("hat.png", TestArt.Png(4, 4), RecordId.Parse("other:image/a"), "other:image/a"),
        })
        {
            var path = Desktop(file, content);
            Assert.Contains(says, Assert.Throws<ModEditException>(() => BringIn.Bring(session, path, id)).Message);
        }
        Assert.Throws<ModEditException>(() => BringIn.BringAll(session, [Desktop("a.png", TestArt.Png(4, 4)), Desktop("b.png", [])]));
        Assert.False(session.HasUnsaved);
        Assert.Null(session.Mod!.Undoable);
    }

    [Fact]
    public void AStretchedPictureAndALeftOutPartAreWorthALook()
    {
        var session = Session();
        BringIn.Bring(session, Desktop("a.png", TestArt.Png(64, 16)), Icon);
        BringIn.Bring(session, Desktop("hut.glb", TestArt.Hut(j => j["animations"] = new JsonArray(new JsonObject()))), Hut);
        BringIn.Bring(session, Desktop("g.png", TestArt.Png(64, 64)), Grass);
        var notes = ModNotes.Of(session);
        Assert.Equal([Icon, Hut], notes.Select(n => n.Record));
        Assert.Contains("stretched", notes[0].Says);
        Assert.Contains("animations", notes[1].Says);
    }
}
