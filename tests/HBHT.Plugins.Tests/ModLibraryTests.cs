using System.IO.Compression;
using System.Text;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Installed;

namespace HBHT.Plugins.Tests;

/// <summary>What the player chooses of the mods installed, and mods in a file (docs/systems/mods.md).</summary>
public sealed class ModLibraryTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private ModLibrary Library(params (string Id, string[] Needs)[] mods)
    {
        _temp.AddRaw(BasePlugin.Folder, TempPlugins.Manifest("aidyn"));
        foreach (var (id, needs) in mods)
            _temp.Add(id, ["aidyn", .. needs]);
        return new ModLibrary(_temp.Root);
    }

    private string[] Loaded() => [.. PluginSet.LoadInstalled(_temp.Root).Plugins.Skip(1).Select(p => p.Manifest.Id)];

    private static string[] Ids(IEnumerable<InstalledMod> mods) => [.. mods.Select(m => m.Folder)];

    private string Zip(params (string Name, string Text)[] files)
    {
        var path = Path.Combine(_temp.Root, "archives", Guid.NewGuid().ToString("N") + ".zip");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, text) in files)
        {
            using var stream = zip.CreateEntry(name).Open();
            stream.Write(Encoding.UTF8.GetBytes(text));
        }
        return path;
    }

    private static string Versioned(string id, string version) => $$"""{ "id": "{{id}}", "name": "{{id}}", "version": "{{version}}", "dependencies": ["aidyn"] }""";

    [Fact]
    public void AModThatsOffIsntLoadedAndStaysInTheList()
    {
        var library = Library(("a", []), ("b", []));
        Assert.Empty(library.Turn("a", on: false));
        Assert.Equal(["b"], Loaded());
        Assert.Equal([("a", false), ("b", true)], new ModLibrary(_temp.Root).Mods.Select(m => (m.Folder, m.IsOn)));
        library.Turn("a", on: true);
        Assert.Equal(["a", "b"], Loaded());
    }

    [Fact]
    public void WhatNeedsAModGoesOffWithItAndWhatItNeedsComesOnWithIt()
    {
        var library = Library(("a", []), ("b", ["a"]), ("c", ["b"]), ("d", []));
        Assert.Equal(["b", "c"], Ids(library.Turn("a", on: false)));
        Assert.Equal(["d"], Loaded());
        Assert.Equal(["a", "b"], Ids(library.Turn("c", on: true)));
        Assert.Equal(["a", "b", "c", "d"], Loaded());
    }

    [Fact]
    public void ThePlayersOrderHoldsButForWhatAModNeeds()
    {
        var library = Library(("a", []), ("b", ["a"]), ("c", []));
        library.Move("c", -1);
        Assert.Equal(["a", "c", "b"], Loaded());
        library.Move("c", -1);
        Assert.Equal(["c", "a", "b"], Loaded());
        Assert.Equal("b has to load after a.", library.WhyNotMove("b", -1));
        Assert.Equal("b has to load after a.", library.WhyNotMove("a", 1));
        Assert.Throws<ModEditException>(() => library.Move("b", -1));
        Assert.NotNull(library.WhyNotMove("c", -1));
        // One that's installed since goes after those the player put in order.
        _temp.Add("aa", ["aidyn"]);
        Assert.Equal(["c", "a", "b", "aa"], Loaded());
    }

    [Fact]
    public void TheLaterOfTwoModsHasItsWay()
    {
        _temp.Add(BasePlugin.Folder, null, ("flags.json", """[{ "id": "aidyn:flag/1", "label": "base" }]"""));
        _temp.AddRaw(BasePlugin.Folder, TempPlugins.Manifest("aidyn"));
        foreach (var id in new[] { "a", "b" })
            _temp.Mod(id, $$"""{ "patch": "aidyn:flag/1", "label": "{{id}}" }""");
        Assert.Equal("b", Label());
        new ModLibrary(_temp.Root).Move("a", 1);
        Assert.Equal("a", Label());

        string? Label() => PluginSet.LoadInstalled(_temp.Root).PeekString(Flag(1), "label");
    }

    [Fact]
    public void AModWhoseManifestCantBeReadCanBeTurnedOff()
    {
        var library = Library(("a", []));
        _temp.AddRaw("broken", "{ not json");
        library.Read();
        Assert.Contains("can't be read", library.Find("broken")!.Error, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(Loaded);
        library.Turn("broken", on: false);
        Assert.Equal(["a"], Loaded());
    }

    [Fact]
    public void AMissingModThatsOffIsSaidToBe()
    {
        Library(("a", []), ("b", ["a"]));
        new ModChoices([], ["a"]).Write(_temp.Root);
        Assert.Contains("b needs a, which is turned off", Assert.Throws<InvalidDataException>(Loaded).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("new_mod-main/")]
    [InlineData("new_mod-main\\")]
    public void AnArchiveInstallsFromItsTopOrItsOneFolder(string inside)
    {
        var library = Library();
        var zip = Zip(($"{inside}plugin.json", TempPlugins.Manifest("new_mod", "aidyn")), ($"{inside}records/flags.json", """{ "id": "new_mod:flag/met", "label": "Met" }"""), ("__MACOSX/plugin.json", "x"));
        Assert.Equal("new_mod", library.Install(zip).Folder);
        Assert.Equal(["new_mod"], Loaded());
        Assert.True(File.Exists(Path.Combine(_temp.Root, "new_mod", "records", "flags.json")));
        Assert.False(Directory.Exists(Path.Combine(_temp.Root, ".installing")));
    }

    [Fact]
    public void AnotherVersionIsPutInPlaceOnlyIfAskedAndStaysOff()
    {
        var library = Library(("a", []));
        File.WriteAllText(Path.Combine(_temp.Root, "a", "old.txt"), "");
        library.Turn("a", on: false);
        var zip = Zip(("plugin.json", Versioned("a", "2.0.0")));
        Assert.Throws<ModEditException>(() => library.Install(zip));
        string? discarded = null;
        var now = library.Install(zip, replace: true, discard: folder => discarded = File.Exists(Path.Combine(folder, "old.txt")) ? Path.GetFileName(folder) : null);
        Assert.Equal(("2.0.0", false, "a"), (now.Version, now.IsOn, discarded));
        Assert.False(File.Exists(Path.Combine(_temp.Root, "a", "old.txt")));
    }

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("records/../../evil.txt")]
    [InlineData("/evil.txt")]
    [InlineData("C:/evil.txt")]
    [InlineData("..\\evil.txt")]
    [InlineData("records/con.json")]
    public void AnArchiveWithANameThatCantBeIsRefusedAndTheModThatWasThereStays(string name)
    {
        var library = Library(("a", []));
        var zip = Zip(("plugin.json", Versioned("a", "2.0.0")), (name, "x"));
        Assert.Throws<ModEditException>(() => library.Install(zip, replace: true));
        Assert.Equal("1.0.0", new ModLibrary(_temp.Root).Find("a")!.Version);
        Assert.Equal(["a"], Loaded());
    }

    [Fact]
    public void WhatIsntAModOfSomeonesIsRefused()
    {
        var library = Library();
        string Refused(string path) => Assert.Throws<ModEditException>(() => library.Install(path)).Message;
        var text = Path.Combine(_temp.Root, "no.zip");
        File.WriteAllText(text, "not a zip");
        Assert.Contains("isn't a zip", Refused(text), StringComparison.Ordinal);
        Assert.Contains("no mod in", Refused(Zip(("readme.txt", "x"))), StringComparison.Ordinal);
        Assert.Contains("2 mods", Refused(Zip(("a/plugin.json", TempPlugins.Manifest("a")), ("b/plugin.json", TempPlugins.Manifest("b")))), StringComparison.Ordinal);
        Assert.Contains("can't be read", Refused(Zip(("plugin.json", "{"))), StringComparison.Ordinal);
        foreach (var own in new[] { TempPlugins.Manifest("aidyn"), TempPlugins.Manifest("fixes"), """{ "id": "x", "name": "x", "version": "1", "import": { "importer": 1, "rom": "a", "romVersion": "b" } }""" })
            Assert.Contains("only from your ROM", Refused(Zip(("plugin.json", own))), StringComparison.Ordinal);
    }

    [Fact]
    public void ArchivesInTheFolderWaitUntilTheirVersionIsInstalled()
    {
        var library = Library(("a", []));
        File.Move(Zip(("plugin.json", Versioned("a", "1.0.0"))), Path.Combine(_temp.Root, "a1.zip"));
        File.Move(Zip(("plugin.json", Versioned("a", "2.0.0"))), Path.Combine(_temp.Root, "a2.hbhp"));
        File.WriteAllText(Path.Combine(_temp.Root, "junk.zip"), "x");
        Assert.Equal("2.0.0", Assert.Single(library.Waiting()).Manifest.Version);
    }

    [Fact]
    public void RemovingAModTurnsOffWhatNeedsItAndForgetsIt()
    {
        var library = Library(("a", []), ("b", ["a"]));
        library.Remove("a");
        Assert.Equal([("b", false)], library.Mods.Select(m => (m.Folder, m.IsOn)));
        Assert.Equal(["a"], library.Lacks("b"));
        _temp.AddRaw("fixes", """{ "id": "fixes", "name": "Bug fixes", "version": "1.0.0", "import": { "importer": 1, "rom": "a", "romVersion": "b" } }""");
        library.Read();
        Assert.Throws<ModEditException>(() => library.Remove("fixes"));
        library.Turn("fixes", on: false);
        Assert.Empty(Loaded());
    }

    [Fact]
    public void AModsPackageInstallsAsItWasWithoutWhatTheGameHasNoUseFor()
    {
        var library = Library();
        var mod = _temp.Mod("mine", """{ "id": "mine:flag/met", "label": "Met" }""");
        TempPlugins.Lua(mod, "talk.lua", "return 1");
        foreach (var file in new[] { "assets/mine/image/hat.png", "assets/mine/image/hat.psd", "hat.blend", "LICENSE", "notes/font.txt", ".git/config", "records/old.json.bak" })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(mod, file))!);
            File.WriteAllText(Path.Combine(mod, file), file);
        }
        var to = Path.Combine(_temp.Root, ModPackage.NameFor(Plugin.Open(mod).Manifest));
        var package = ModPackage.Write(mod, to);
        Assert.Equal(("mine-1.0.0.hbhp", 6), (Path.GetFileName(package.Path), package.Files));
        Assert.Equal([".git/config", "assets/mine/image/hat.psd", "hat.blend", "records/old.json.bak"], package.LeftOut);
        // Written over, as a second go at it is.
        ModPackage.Write(mod, to);
        library.Read();
        library.Remove("mine");
        Assert.Equal("mine", library.Install(to).Folder);
        Assert.Equal(6, Directory.GetFiles(mod, "*", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public void TheAuthorAndDescriptionAreWrittenAndTakenOut()
    {
        Library(("a", []));
        var mod = ModProject.Open(_temp.Root, "a");
        mod.SetManifest(mod.Manifest with { Author = "Maren", Description = "Bows." });
        mod.Save();
        Assert.Equal(("Maren", "Bows."), (Plugin.Open(mod.Directory).Manifest.Author, Plugin.Open(mod.Directory).Manifest.Description));
        mod.SetManifest(mod.Manifest with { Author = null, Description = null });
        mod.Save();
        Assert.DoesNotContain("author", File.ReadAllText(Path.Combine(mod.Directory, "plugin.json")), StringComparison.Ordinal);
    }
}
