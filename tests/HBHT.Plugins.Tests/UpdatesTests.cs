using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using HBHT.Plugins.Updates;

namespace HBHT.Plugins.Tests;

/// <summary>The program's updates (docs/systems/updates.md): reading GitHub's release, and replacing an install's files with a newer one's.</summary>
public sealed class UpdatesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "hbht-test-" + Guid.NewGuid().ToString("N"));

    public UpdatesTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    /// <summary>GitHub's reply for a release, cut to what the program reads, as release.yml and release-notes.ps1 make one.</summary>
    private const string Latest = """
        {
          "html_url": "https://github.com/Aquatakat/hbht/releases/tag/v5",
          "tag_name": "v5",
          "name": "HBHT beta 5",
          "draft": false,
          "prerelease": false,
          "body": "A beta of HBHT: it plays.\n\n## Changes since v4\n\n- The title menu offers an update. ([`f387601`](https://github.com/Aquatakat/hbht/commit/f3876011dde2c3cc7a640715701bdf7d31217124))\n- Saves keep the \\*time\\* &lt;played&gt;. ([`6e44e9a`](https://github.com/Aquatakat/hbht/commit/6e44e9a))\n\n[Every change since v4](https://github.com/Aquatakat/hbht/compare/v4...v5), with the commits' full messages.",
          "assets": [
            { "name": "HBHT-beta-5-linux-x86_64.tar.gz", "size": 26200000, "digest": "sha256:AB12", "browser_download_url": "https://github.com/Aquatakat/hbht/releases/download/v5/HBHT-beta-5-linux-x86_64.tar.gz" },
            { "name": "HBHT-beta-5-windows-portable.zip", "size": 54800000, "digest": null, "browser_download_url": "https://github.com/Aquatakat/hbht/releases/download/v5/HBHT-beta-5-windows-portable.zip" },
            { "name": "HBHT-beta-5-windows.msi", "size": 36000000, "browser_download_url": "https://github.com/Aquatakat/hbht/releases/download/v5/HBHT-beta-5-windows.msi" },
            { "name": "insecure.zip", "size": 1, "browser_download_url": "http://example.com/insecure.zip" }
          ]
        }
        """;

    [Fact]
    public void AReleaseIsItsTagsNumberAndItsTitleLessHbht()
    {
        var release = Release.Parse(Latest)!;

        Assert.Equal(5, release.Number);
        Assert.Equal("beta 5", release.Name);
        Assert.Equal("https://github.com/Aquatakat/hbht/releases/tag/v5", release.Page.ToString());
        // Only what's fetched over HTTPS.
        Assert.Equal(3, release.Assets.Count);
        Assert.Equal("ab12", release.Assets[0].Sha256);
        Assert.Null(release.Assets[1].Sha256);
        Assert.Null(release.Assets[2].Sha256);
        // The changes, from the first heading, without their commits' links or Markdown or the link to every change.
        Assert.Equal([new NoteBlock(NoteKind.Heading, "Changes since v4"), new NoteBlock(NoteKind.Bullet, "The title menu offers an update."),
            new NoteBlock(NoteKind.Bullet, "Saves keep the *time* <played>.")], release.Changes());
    }

    [Fact]
    public void NotesOfTheUsersOwnAreReadFromUnderTheirRule()
    {
        // As beta 4's: the opening, a rule, then prose under headings, a paragraph's lines joined.
        var notes = "A beta of HBHT.\r\n\r\n**Windows:** the `.msi` installs it.\r\n\r\n---\r\n\r\nThis release completes a milestone.\r\n\r\n" +
            "## Edited ROM support\r\n\r\nThe game imports **NA 1.1** and\r\n[edited ROMs](https://example.com).\r\n";
        var release = new Release(4, "beta 4", notes, Release.LatestPage, []);
        Assert.Equal([new NoteBlock(NoteKind.Paragraph, "This release completes a milestone."), new NoteBlock(NoteKind.Heading, "Edited ROM support"),
            new NoteBlock(NoteKind.Paragraph, "The game imports NA 1.1 and edited ROMs.")], release.Changes());
        Assert.Empty(new Release(4, "beta 4", "Just an opening.", Release.LatestPage, []).Changes());
    }

    [Theory]
    [InlineData("""{ "tag_name": "v5", "draft": true }""")]
    [InlineData("""{ "tag_name": "v5", "prerelease": true }""")]
    [InlineData("""{ "tag_name": "beta-5" }""")]
    [InlineData("""{ "name": "HBHT beta 5" }""")]
    [InlineData("""[]""")]
    public void ADraftAPrereleaseOrATagThatIsntVAndANumberIsNone(string json) => Assert.Null(Release.Parse(json));

    [Fact]
    public void AReleaseWithNoTitleIsNamedByItsTag() => Assert.Equal("v8", Release.Parse("""{ "tag_name": "v8", "name": "" }""")!.Name);

    [Theory]
    [InlineData(@"C:\Program Files\HBHT", true, InstallKind.Installer, "HBHT-beta-5-windows.msi")]
    [InlineData(@"C:\Program Files\HBHT\", true, InstallKind.Installer, "HBHT-beta-5-windows.msi")]
    [InlineData(@"C:\Games\HBHT", true, InstallKind.Folder, "HBHT-beta-5-windows-portable.zip")]
    [InlineData("/home/player/HBHT-beta-4", false, InstallKind.Folder, "HBHT-beta-5-linux-x86_64.tar.gz")]
    public void AnInstallTakesItsKindsPackage(string folder, bool windows, InstallKind kind, string package)
    {
        // Paths are compared as this machine has them; a Windows path on Linux is only a name.
        if (windows != OperatingSystem.IsWindows())
            return;
        Assert.Equal(kind, Installation.Detect(folder, windows, linux: !windows, windows ? @"C:\Program Files" : null));
        Assert.Equal(package, Release.Parse(Latest)!.Package(kind, windows)!.Name);
    }

    [Fact]
    public void NoFolderOrAPlatformWithNoPackageIsNoInstall()
    {
        Assert.Equal(InstallKind.None, Installation.Detect(null, windows: true, linux: false, @"C:\Program Files"));
        Assert.Equal(InstallKind.None, Installation.Detect("/Applications/HBHT", windows: false, linux: false, null));
        Assert.Null(Release.Parse(Latest)!.Package(InstallKind.None, windows: true));
    }

    [Fact]
    public async Task ADownloadIsCheckedAgainstItsSizeAndDigest()
    {
        var bytes = Encoding.UTF8.GetBytes("the package");
        var digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
        using var http = new HttpClient(new Serve(bytes));
        var path = Path.Combine(_root, "downloads", "HBHT-beta-5-windows-portable.zip");
        List<(long, long)> progress = [];

        await Installation.DownloadAsync(http, Asset(bytes.Length, digest), path, new Progress(progress.Add), TestContext.Current.CancellationToken);
        Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.Equal((bytes.Length, bytes.Length), progress[^1]);

        // Another file than GitHub lists, or a short one, leaves nothing behind.
        File.Delete(path);
        await Assert.ThrowsAsync<InvalidDataException>(() => Installation.DownloadAsync(http, Asset(bytes.Length, new string('0', 64)), path, null, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<InvalidDataException>(() => Installation.DownloadAsync(http, Asset(bytes.Length + 1, null), path, null, TestContext.Current.CancellationToken));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    [Fact]
    public void AZipUnpacksToItsRootAndATarballToItsOneFolder()
    {
        var zip = Path.Combine(_root, "p.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            Write(archive, "hbht.exe", "new exe");
            Write(archive, "data_HBHT_windows_x86_64/HBHT.dll", "new dll");
        }
        var root = Installation.Unpack(zip, Path.Combine(_root, "zip"), windows: true);
        Assert.Equal(Path.Combine(_root, "zip"), root);
        Assert.Equal("new dll", File.ReadAllText(Path.Combine(root, "data_HBHT_windows_x86_64", "HBHT.dll")));

        var tar = Path.Combine(_root, "p.tar.gz");
        using (var file = File.Create(tar))
        using (var gzip = new GZipStream(file, CompressionLevel.Fastest))
        using (var writer = new TarWriter(gzip))
        {
            foreach (var (name, text) in new[] { ("HBHT-beta-5/hbht", "new program"), ("HBHT-beta-5/hbht.pck", "new pck") })
            {
                var entry = new PaxTarEntry(TarEntryType.RegularFile, name)
                {
                    DataStream = new MemoryStream(Encoding.UTF8.GetBytes(text)),
                    Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                };
                writer.WriteEntry(entry);
            }
        }
        root = Installation.Unpack(tar, Path.Combine(_root, "tar"), windows: false);
        Assert.Equal(Path.Combine(_root, "tar", "HBHT-beta-5"), root);
        Assert.Equal("new pck", File.ReadAllText(Path.Combine(root, "hbht.pck")));

        // A package without the program isn't one.
        using (var archive = ZipFile.Open(Path.Combine(_root, "empty.zip"), ZipArchiveMode.Create))
            Write(archive, "README.md", "");
        Assert.Throws<InvalidDataException>(() => Installation.Unpack(Path.Combine(_root, "empty.zip"), Path.Combine(_root, "empty"), windows: true));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ApplyingReplacesThePackagesFilesAndLeavesTheRest(bool copy)
    {
        var app = Folder("app", ("hbht.exe", "old exe"), ("hbht.pck", "old pck"), ("data_HBHT_windows_x86_64/HBHT.dll", "old dll"),
            ("data_HBHT_windows_x86_64/Gone.dll", "old only"), ("portable.txt", "mine"), ("data/plugins/aidyn.base/plugin.json", "the import"),
            ("notes.txt", "the player's"));
        var package = Folder("package", ("hbht.exe", "new exe"), ("hbht.pck", "new pck"), ("data_HBHT_windows_x86_64/HBHT.dll", "new dll"),
            ("hbht-editor.exe", "new launcher"), ("portable.txt", "theirs"));
        var aside = Path.Combine(_root, "old");

        Installation.Apply(package, app, aside, copy);

        Assert.Equal("new exe", Read(app, "hbht.exe"));
        Assert.Equal("new pck", Read(app, "hbht.pck"));
        Assert.Equal("new launcher", Read(app, "hbht-editor.exe"));
        // The data folder is the package's whole: nothing of the old one's stays in it.
        Assert.Equal("new dll", Read(app, "data_HBHT_windows_x86_64/HBHT.dll"));
        Assert.False(File.Exists(Path.Combine(app, "data_HBHT_windows_x86_64", "Gone.dll")));
        // A portable install's data and the player's own files are left, and so is its portable.txt, which the package's replaces.
        Assert.Equal("the import", Read(app, "data/plugins/aidyn.base/plugin.json"));
        Assert.Equal("the player's", Read(app, "notes.txt"));
        Assert.Equal("theirs", Read(app, "portable.txt"));
        // The old files are set aside.
        Assert.Equal("old exe", Read(aside, "hbht.exe"));
        Assert.Equal("old only", Read(aside, "data_HBHT_windows_x86_64/Gone.dll"));
        Assert.Equal(copy, Directory.Exists(Path.Combine(package, "data_HBHT_windows_x86_64")));
    }

    [Fact]
    public void AnInstallWithoutPortableTxtIsntMadePortable()
    {
        // The player took portable.txt away, so the data is in the local application data folder: the update mustn't move it.
        var app = Folder("app", ("hbht.exe", "old exe"));
        var package = Folder("package", ("hbht.exe", "new exe"), ("portable.txt", "theirs"));

        Installation.Apply(package, app, Path.Combine(_root, "old"), copy: true);

        Assert.Equal("new exe", Read(app, "hbht.exe"));
        Assert.False(File.Exists(Path.Combine(app, "portable.txt")));
    }

    [Fact]
    public void CleaningUpTakesTheUpdateFolderAway()
    {
        var app = Folder("app", ("hbht.exe", "exe"), ("update/new/hbht.exe", "exe"), ("update/old/hbht.exe", "exe"));
        Installation.CleanUp(app);
        Assert.False(Directory.Exists(Path.Combine(app, Installation.UpdateFolder)));
        Assert.True(File.Exists(Path.Combine(app, "hbht.exe")));
        Installation.CleanUp(app);
    }

    [Fact]
    public void AFolderThatCantBeWrittenToIsSaid() => Assert.False(Installation.CanWrite(Path.Combine(_root, "missing")));

    private static ReleaseAsset Asset(long size, string? digest) =>
        new("HBHT-beta-5-windows-portable.zip", new Uri("https://example.com/p.zip"), size, digest);

    private string Folder(string name, params (string Path, string Text)[] files)
    {
        var folder = Path.Combine(_root, name);
        foreach (var (path, text) in files)
        {
            var full = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, text);
        }
        return folder;
    }

    private static string Read(string folder, string path) => File.ReadAllText(Path.Combine(folder, path));

    private static void Write(ZipArchive archive, string name, string text)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name).Open());
        writer.Write(text);
    }

    /// <summary>Reports at once, where <see cref="Progress{T}"/> would post to a context.</summary>
    private sealed class Progress(Action<(long, long)> report) : IProgress<(long Done, long Total)>
    {
        public void Report((long Done, long Total) value) => report(value);
    }

    private sealed class Serve(byte[] bytes) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
    }
}
