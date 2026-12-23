using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;

namespace HBHT.Editor.Tests;

/// <summary>Which picture belongs to what, and which are kept and cleared away.</summary>
public sealed class PicturesTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static RecordId Id(string id) => RecordId.Parse(id);

    // ---- What a picture is of --------------------------------------------------------------------------------------------

    private ModSession Session()
    {
        var aidyn = _temp.Add("aidyn", null, ("all.json", """
            [
              { "id": "aidyn:entity/0x0001", "name": "Ardra", "body": { "actor": "aidyn:actor/0x0010" } },
              { "id": "aidyn:actor/0x0010", "scene": "aidyn:scene/0x0020", "rootTransform": 2, "initialState": 1, "head": { "scene": "aidyn:scene/0x0021", "locator": 3 },
                "states": [{ "index": 0, "animation": "aidyn:animation/0x0005", "branches": [] }, { "index": 1, "animation": "aidyn:animation/0x0006", "branches": [] }] },
              { "id": "aidyn:actor/0x0011", "scene": "aidyn:scene/0x00FF", "rootTransform": 0, "initialState": 0, "states": [] },
              { "id": "aidyn:flag/1", "label": "Met Ardra" }
            ]
            """));
        TestGlb.Write(aidyn, "0x0020", """{ "nodes": [{ "name": "body" }] }""");
        TestGlb.Write(aidyn, "0x0021", """{ "nodes": [{ "name": "head" }] }""");
        TestGlb.Write(aidyn, "0x0022", """{ "nodes": [{ "name": "barrel" }] }""");
        _temp.Add("mm", ["aidyn"]);
        return ModSession.Open(_temp.Root, "mm");
    }

    private static string KeyOf(ModelPicture what) => what.Key(File.ReadAllBytes(what.File.Path), what.Head is { } head ? File.ReadAllBytes(head) : null);

    [Fact]
    public void AnActorStandsAsItsFirstStateHasIt()
    {
        var catalog = Session().Catalog;
        var actor = ModelPicture.Of(catalog, Id("aidyn:actor/0x0010"))!;
        Assert.Equal((SceneNames.Animation(6), 3, true), (actor.Animation, actor.Locator, actor.IsSomeone));
        Assert.EndsWith("0x0021.glb", actor.Head, StringComparison.Ordinal);
        // Its scene stands as it does, with no head, which is a scene of its own.
        var scene = ModelPicture.Of(catalog, Id("aidyn:scene/0x0020"))!;
        Assert.Equal((SceneNames.Animation(6), null), (scene.Animation, scene.Head));
        Assert.Null(ModelPicture.Of(catalog, Id("aidyn:scene/0x0022"))!.Actor);
        // With no file there's nothing to draw.
        Assert.Null(ModelPicture.Of(catalog, Id("aidyn:actor/0x0011")));
        Assert.Null(ModelPicture.Of(catalog, Id("aidyn:scene/0x00FF")));
        Assert.Null(ModelPicture.Of(catalog, Id("aidyn:flag/1")));
    }

    /// <summary>The large ones are drawn only for a grid of those, and kept beside the small, which keep the names they've had.</summary>
    [Fact]
    public void ALargePictureIsKeptBesideTheSmall()
    {
        var what = ModelPicture.Of(Session().Catalog, Id("aidyn:scene/0x0022"))!;
        var scene = File.ReadAllBytes(what.File.Path);
        Assert.Equal(32, what.Key(scene, null).Length);
        Assert.Equal($"{what.Key(scene, null)}_256", what.Key(scene, null, PictureSizes.Had(192, isModel: true)));
        Assert.Equal([128, 128, 128, 256, 256], PictureSizes.Shown.Select(s => PictureSizes.Had(s, isModel: true)));
        Assert.Equal(PictureSizes.Shown, PictureSizes.Shown.Select(s => PictureSizes.Had(s, isModel: false)));
    }

    [Fact]
    public void ThePicturesGoLargerAndSmallerAndStopAtTheEnds()
    {
        Assert.Contains(PictureSizes.Default, PictureSizes.Shown);
        Assert.Equal((192, 96), (PictureSizes.Next(128, larger: true), PictureSizes.Next(128, larger: false)));
        Assert.Equal((256, 64), (PictureSizes.Next(256, larger: true), PictureSizes.Next(64, larger: false)));
        // As a size that was kept may be none of them, or absent.
        Assert.Equal((64, 192, 256), (PictureSizes.Nearest(0), PictureSizes.Nearest(200), PictureSizes.Nearest(999)));
    }

    [Fact]
    public void AnEditMakesAnotherPictureOnlyOfWhatItChanged()
    {
        var session = Session();
        var (id, scene) = (Id("aidyn:actor/0x0010"), Id("aidyn:scene/0x0022"));
        var (was, barrel) = (ModelPicture.Of(session.Catalog, id)!, ModelPicture.Of(session.Catalog, scene)!);
        session.Edit("Rename a flag", mod => mod.Change(Id("aidyn:flag/1"), r => r["label"] = "Met him"));
        Assert.Equal(was, ModelPicture.Of(session.Catalog, id));
        session.Edit("Start otherwise", mod => mod.Change(id, r => r["initialState"] = 0));
        var now = ModelPicture.Of(session.Catalog, id)!;
        Assert.NotEqual(was, now);
        Assert.NotEqual(KeyOf(was), KeyOf(now));
        Assert.Equal(barrel, ModelPicture.Of(session.Catalog, scene));
        session.Undo();
        Assert.Equal(KeyOf(was), KeyOf(ModelPicture.Of(session.Catalog, id)!));
    }

    /// <summary>The same model imported again, or into another folder, has the picture it had, and another model hasn't.</summary>
    [Fact]
    public void APictureIsKeptByWhatsInTheFile()
    {
        var what = ModelPicture.Of(Session().Catalog, Id("aidyn:scene/0x0022"))!;
        var key = KeyOf(what);
        File.WriteAllBytes(what.File.Path, File.ReadAllBytes(what.File.Path));
        File.SetLastWriteTimeUtc(what.File.Path, DateTime.UtcNow.AddDays(3));
        Assert.Equal(key, KeyOf(what with { File = what.File }));
        File.WriteAllBytes(what.File.Path, TestGlb.Of("""{ "nodes": [{ "name": "crate" }] }"""));
        Assert.NotEqual(key, KeyOf(what));
    }

    // ---- What's kept -----------------------------------------------------------------------------------------------------

    private string Folder => Path.Combine(_temp.Root, "editor", "pictures");

    [Fact]
    public void WhatsDrawnIsKeptBesideThePlugins()
    {
        var folder = PictureFolder.For(Path.Combine(_temp.Root, "plugins"));
        Assert.Null(folder.Find("a"));
        Assert.False(folder.Has("a"));
        folder.Keep("a", new KeptPicture([1, 2, 3], null));
        folder.Keep("b", new KeptPicture(null, "Nothing to see"));
        Assert.Equal([1, 2, 3], folder.Find("a")!.Png!);
        Assert.Equal(new KeptPicture(null, "Nothing to see"), folder.Find("b"));
        Assert.True(folder.Has("a") && folder.Has("b") && !folder.Has("c"));
        Assert.Equal(["a.png", "b.txt"], Directory.GetFiles(Folder).Select(Path.GetFileName).Order());
        // One that was cut short is drawn again.
        File.WriteAllBytes(Path.Combine(Folder, "c.png"), []);
        Assert.Null(folder.Find("c"));
    }

    [Fact]
    public void ThoseNobodyLooksAtAreClearedAway()
    {
        var folder = new PictureFolder(Folder);
        Assert.Equal(0, folder.Clear());
        foreach (var key in new[] { "old", "looked-at", "new", "none" })
            folder.Keep(key, new KeptPicture(key == "none" ? null : [1], "Nothing to see"));
        void Age(string file, double days) => File.SetLastWriteTimeUtc(Path.Combine(Folder, file), DateTime.UtcNow.AddDays(-days));
        // All alike, however long ago, are as they were left.
        foreach (var file in new[] { "old.png", "looked-at.png", "new.png", "none.txt" })
            Age(file, 400);
        Assert.Equal(0, folder.Clear());
        // Looking at one, or only for one, counts as using it.
        Assert.NotNull(folder.Find("looked-at"));
        Assert.True(folder.Has("none"));
        Age("new.png", 20);
        File.WriteAllText(Path.Combine(Folder, "half.png.0.part"), "");
        File.WriteAllText(Path.Combine(Folder, "writing.png.1.part"), "");
        Age("half.png.0.part", 1);
        File.WriteAllText(Path.Combine(Folder, "readme.md"), "not a picture");
        Age("readme.md", 400);
        Assert.Equal(2, folder.Clear());
        Assert.Equal(["looked-at.png", "new.png", "none.txt", "readme.md", "writing.png.1.part"], Directory.GetFiles(Folder).Select(Path.GetFileName).Order());
    }

    /// <summary>A folder that can't be written to costs the keeping, not the editor.</summary>
    [Fact]
    public void AFolderThatCantBeThereIsAsThoughEmpty()
    {
        Directory.CreateDirectory(_temp.Root);
        var file = Path.Combine(_temp.Root, "taken");
        File.WriteAllText(file, "");
        var folder = new PictureFolder(Path.Combine(file, "pictures"));
        folder.Keep("a", new KeptPicture([1], null));
        Assert.Null(folder.Find("a"));
        Assert.Equal(0, folder.Clear());
    }
}
