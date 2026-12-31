using System.Numerics;
using HBHT.Core;
using HBHT.Core.Playtest;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Rom.Tests;

/// <summary>What the editor hands the game as a mod is tried (docs/systems/editor.md#trying-it-in-the-game): the plugins, the save, the settings and the folder they're in.</summary>
public sealed class PlaytestTests(Na10Import import) : IDisposable
{
    private static readonly RecordId Overworld = Id("aidyn:mapset/0"), I08 = Id("aidyn:chunk/0/I08"), Maren = Id("sample:entity/maren"),
        Kendall = Id("aidyn:flag/5"), MetEdur = Id("aidyn:flag/45"), Edur = Id("aidyn:script/0x0391");

    private readonly TempPlugins _temp = new();

    private static RecordId Id(string id) => RecordId.Parse(id);

    public void Dispose() => _temp.Dispose();

    /// <summary>The sample mod open, in a folder of the test's, beside the import and whatever else is installed.</summary>
    private ModSession Sample(params string[] others)
    {
        var folder = Path.Combine(_temp.Root, "sample");
        var from = Path.Combine(TestRoms.RepoRoot(), "mods", "sample");
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(folder, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }
        return ModSession.Over(_temp.Root, ModProject.Open(folder, [import.Data.Dir, .. others]));
    }

    private string SettingsFile(Settings settings)
    {
        var path = Path.Combine(_temp.Root, "player", "settings.json");
        settings.Save(path);
        return path;
    }

    private static PlaytestSpot Spot(PluginSet plugins, float x, float z, float? height = null)
    {
        var set = plugins.Get<MapSetRecord>(Overworld);
        var chunk = plugins.Get<ChunkRecord>(I08);
        return new PlaytestSpot(set, set.Origin(chunk.Row, chunk.Column) + new Vector3(x, height ?? 0, z), height is not null, new Vector2(0, 2));
    }

    private static Dictionary<string, byte[]> FilesOf(string folder) => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllBytes);

    /// <summary>A picture that's been brought in is in the game that's tried, saved or not.</summary>
    [Fact]
    public void ThePicturesInItAreTheOnesBeingEdited()
    {
        var session = Sample();
        var (hat, icon) = (RecordId.Parse("sample:image/hat"), RecordId.Parse("aidyn:image/0x0108"));
        session.Edit("Bring in a hat", m => { m.SetAsset(hat, TestArt.Png(20, 20)); m.SetAsset(icon, TestArt.Png(30, 30)); });
        var made = PlaytestFolder.Make(session.Plugins, "The mod", PlaytestStart.Of(session.Plugins, GameState.NewGame(session.Plugins).Save()).Save, SettingsFile(new Settings()));
        try
        {
            var played = PlaytestFolder.At(made.Path)!.LoadPlugins();
            Assert.Equal(TestArt.Png(20, 20), File.ReadAllBytes(played.FindAsset(hat, "png")!));
            Assert.Equal(TestArt.Png(30, 30), File.ReadAllBytes(played.FindAsset(icon, "png")!));
            Assert.False(Directory.Exists(Path.Combine(_temp.Root, "sample", "assets", "sample")));
        }
        finally
        {
            Directory.Delete(made.Path, recursive: true);
        }
    }

    // ---- What it's handed ------------------------------------------------------------------------------------------------

    /// <summary>The game plays the mod as it's being edited, over what it needs and nothing else that's installed, and nothing that was there is touched.</summary>
    [Fact]
    public void TheGameGetsTheModAsItIsAndNothingElseThatsInstalled()
    {
        var needed = _temp.Mod("needed", """{ "id": "needed:flag/seen", "label": "Seen" }""");
        var other = _temp.Mod("other", """{ "patch": "sample:entity/maren", "name": "Not hers" }""");
        var session = Sample(needed, other);
        session.Edit("Need the other mod", m => m.SetManifest(m.Manifest with { Dependencies = ["aidyn", "needed"] }));
        session.Edit("Rename", m => m.Change(Maren, r => r["name"] = "Marenka"));
        var settings = SettingsFile(new Settings { MusicVolume = 12, Fullscreen = true, MouseSensitivity = 3 });
        var before = FilesOf(_temp.Root);

        var made = PlaytestFolder.Make(session.Plugins, "The mod", PlaytestStart.Of(session.Plugins, GameState.NewGame(session.Plugins).Save()).Save, settings, Id("sample:menu/ledger"));
        try
        {
            var folder = PlaytestFolder.At(made.Path)!;
            var plugins = folder.LoadPlugins();
            Assert.Equal(["aidyn", "needed", "sample"], plugins.Plugins.Select(p => p.Manifest.Id));
            Assert.Equal("Marenka", plugins.Get<EntityRecord>(Maren).Name);
            foreach (var id in session.Plugins.Touched)
                Assert.Equal(session.Plugins.GetJson(id)?.ToJsonString(), plugins.GetJson(id)?.ToJsonString());
            // Its assets are where they were.
            Assert.All(plugins.Plugins.Zip(session.Plugins.Plugins), p => Assert.Equal(Path.GetFullPath(p.Second.Directory), p.First.Directory));
            Assert.Equal(("The mod", Environment.ProcessId), (folder.Name, folder.Owner));

            // It starts from the save, in the player's settings but for the window's.
            Assert.Equal(["--save", Path.Combine(folder.Path, "start.json"), "--open", "sample:menu/ledger"], folder.Options);
            Assert.Empty(GameState.Load(plugins, SaveFile.Read(folder.Options[1], plugins)).Problems);
            var its = Settings.Load(Path.Combine(folder.Path, "settings.json"));
            Assert.Equal((12, 3f, false, false), (its.MusicVolume, its.MouseSensitivity, its.Fullscreen, its.CheckForUpdates));

            // What it's told to write by is the folder's, and what was there is as it was.
            Assert.All([folder.Options[1], folder.Log], p => Assert.StartsWith(folder.Path, p, StringComparison.Ordinal));
            var after = FilesOf(_temp.Root);
            Assert.Equal(before.Keys.Order(), after.Keys.Order());
            Assert.All(before, f => Assert.Equal(f.Value, after[f.Key]));
        }
        finally
        {
            made.Delete();
        }
        Assert.False(Directory.Exists(made.Path));
    }

    /// <summary>A new mod that was never saved has no folder, and plays all the same.</summary>
    [Fact]
    public void AModThatWasNeverSavedPlays()
    {
        var mod = ModProject.Create(Path.Combine(_temp.Root, "fresh"), new PluginManifest("fresh", "Fresh", "1.0.0", ["aidyn"]), [import.Data.Dir]);
        var session = ModSession.Over(_temp.Root, mod);
        session.Edit("A flag", m => m.Set(Id("fresh:flag/met"), (System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse("""{ "id": "fresh:flag/met", "label": "Met" }""")!));
        var folder = PlaytestFolder.Make(session.Plugins, "Fresh", null, SettingsFile(new Settings()));
        try
        {
            Assert.True(folder.LoadPlugins().Contains(Id("fresh:flag/met")));
            // No save is a new game with its opening, past the title.
            Assert.Equal(["--opening", "on"], folder.Options);
        }
        finally
        {
            folder.Delete();
        }
        Assert.False(Directory.Exists(mod.Directory));
    }

    /// <summary>The game refuses what the editor knows to be wrong, a mod that isn't installed among it, which another installed one can't hide.</summary>
    [Fact]
    public void AMissingDependencyIsKnownBeforeItStarts()
    {
        var session = Sample(_temp.Mod("other", """{ "id": "other:flag/a", "label": "A" }"""));
        File.WriteAllText(Path.Combine(_temp.Root, "sample", PluginManifest.FileName), TempPlugins.Manifest("sample", "aidyn", "gone"));
        session.Refresh();
        Assert.Contains(session.CheckRest().Report.All, p => p.Message.Contains("gone", StringComparison.Ordinal));
        var folder = PlaytestFolder.Make(session.Plugins, "Broken", null, SettingsFile(new Settings()));
        try
        {
            Assert.Contains("gone", Assert.Throws<InvalidDataException>(folder.LoadPlugins).Message, StringComparison.Ordinal);
        }
        finally
        {
            folder.Delete();
        }
    }

    /// <summary>A folder whose maker has ended is cleared away, and one whose maker runs isn't.</summary>
    [Fact]
    public void FoldersLeftBehindAreSwept()
    {
        var folder = PlaytestFolder.Make(import.Data.Set, "Left", null, SettingsFile(new Settings()));
        try
        {
            PlaytestFolder.Sweep();
            Assert.True(Directory.Exists(folder.Path));
            var file = Path.Combine(folder.Path, PlaytestFolder.FileName);
            File.WriteAllText(file, File.ReadAllText(file).Replace($"\"owner\": {Environment.ProcessId}", $"\"owner\": {int.MaxValue}", StringComparison.Ordinal));
            Assert.Equal(int.MaxValue, PlaytestFolder.At(folder.Path)!.Owner);
            PlaytestFolder.Sweep();
            Assert.False(Directory.Exists(folder.Path));
        }
        finally
        {
            folder.Delete();
        }
    }

    /// <summary>A folder whose maker's number has gone to a process that can't be asked about stays, and those after it are still cleared.</summary>
    [Fact]
    public void AProcessThatCantBeAskedDoesntStopTheClearing()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Process 4 is Windows itself.");
        PlaytestFolder[] all = [.. Enumerable.Range(0, 3).Select(i => PlaytestFolder.Make(import.Data.Set, $"Left {i}", null, SettingsFile(new Settings())))];
        try
        {
            foreach (var (folder, owner) in all.Zip([4, int.MaxValue, int.MaxValue]))
            {
                var file = Path.Combine(folder.Path, PlaytestFolder.FileName);
                File.WriteAllText(file, File.ReadAllText(file).Replace($"\"owner\": {Environment.ProcessId}", $"\"owner\": {owner}", StringComparison.Ordinal));
            }
            PlaytestFolder.Sweep();
            Assert.Equal([true, false, false], all.Select(f => Directory.Exists(f.Path)));
        }
        finally
        {
            foreach (var folder in all)
                folder.Delete();
        }
    }

    /// <summary>The folder goes with the game, however it ends, and where it can't be started at all.</summary>
    [Fact]
    public void TheFolderGoesWithTheGame()
    {
        var folder = PlaytestFolder.Make(import.Data.Set, "Ends", null, SettingsFile(new Settings()));
        // Anything that runs and ends will do for the game.
        using (var run = PlaytestRun.Start("dotnet", ["--version"], folder))
        {
            Assert.True(SpinWait.SpinUntil(() => run.HasEnded, TimeSpan.FromSeconds(30)));
            Assert.Empty(run.Read());
        }
        Assert.False(Directory.Exists(folder.Path));

        folder = PlaytestFolder.Make(import.Data.Set, "Never", null, SettingsFile(new Settings()));
        Assert.ThrowsAny<System.ComponentModel.Win32Exception>(() => PlaytestRun.Start(Path.Combine(folder.Path, "nothing"), [], folder));
        Assert.False(Directory.Exists(folder.Path));
    }

    // ---- Where it starts -------------------------------------------------------------------------------------------------

    /// <summary>
    /// Beside Maren, in a new game with a flag set: the flag holds, the opening is over, and Edur's cut-scene, which starts where she stands, has been seen. The player stands there, and is
    /// still there as trek goes on.
    /// </summary>
    [Fact]
    public void PlayingFromASpotStandsThereWithTheStoryAsItWas()
    {
        var plugins = Sample().Plugins;
        var game = GameState.NewGame(plugins);
        game.Flags.Set(Id("sample:flag/returned"), true);
        var start = PlaytestStart.Of(plugins, game.Save(), Spot(plugins, 18, 77));

        Assert.Equal([Edur], start.Passed);
        Assert.Empty(start.Warnings);
        Assert.Superset(new HashSet<RecordId> { Id("sample:flag/returned"), Kendall, MetEdur }, start.Save.Flags.ToHashSet());
        var place = start.Save.Place!;
        Assert.Equal((Overworld, "I08", new Vector2(0, 1)), (place.MapSet, place.Chunk, place.Heading));
        Assert.Equal((18, 77), (place.Position.X, place.Position.Z), (a, b) => Math.Abs(a.Item1 - b.Item1) < 0.1f && Math.Abs(a.Item2 - b.Item2) < 0.1f);

        var host = HBHT.Core.Headless.HeadlessHost.From(GameState.Load(plugins, start.Save));
        for (var i = 0; i < 120; i++)
            host.Step();
        Assert.True(host.PlayerHasControl);
        var now = host.Session.Trek.Player.Sphere.Position - plugins.Get<MapSetRecord>(Overworld).Origin(ChunkRecord.CellOf("I08")!.Value.Row, ChunkRecord.CellOf("I08")!.Value.Column);
        Assert.True(Vector3.Distance(now, place.Position) < 0.2f, $"{place.Position} → {now}");
    }

    /// <summary>With no spot it's where the game stands: a new game's arrival, with its opening over, or just where a save does.</summary>
    [Fact]
    public void PlayingFromWhereTheGameStands()
    {
        var plugins = import.Data.Set;
        var start = PlaytestStart.Of(plugins, GameState.NewGame(plugins).Save());
        var arrival = GameStart.OfNewGame(plugins);
        Assert.Equal((arrival.Chunk, arrival.Local.X, arrival.Local.Z), (start.Save.Place!.Chunk, start.Save.Place.Position.X, start.Save.Place.Position.Z),
            (a, b) => a.Item1 == b.Item1 && Math.Abs(a.Item2 - b.Item2) < 0.5f && Math.Abs(a.Item3 - b.Item3) < 0.5f);
        Assert.Contains(Kendall, start.Save.Flags);
        Assert.False(GameState.Load(plugins, start.Save).StartsAsNewGame);

        var again = PlaytestStart.Of(plugins, start.Save with { Time = start.Save.Time + 1000 });
        Assert.Equal((start.Save.Place, start.Save.Time + 1000), (again.Save.Place, again.Save.Time));
        Assert.Equal(start.Save.Flags, again.Save.Flags);
        Assert.Empty(again.Passed);
    }

    /// <summary>A cut-scene the mod has changed is what's being tried, so it plays.</summary>
    [Fact]
    public void ACutSceneOfTheModsIsntPassedOver()
    {
        var session = Sample();
        session.Edit("A line", m => m.Change(Edur, r => r["label"] = "Edur again"));
        var start = PlaytestStart.Of(session.Plugins, GameState.NewGame(session.Plugins).Save(), Spot(session.Plugins, 18, 77));
        Assert.Empty(start.Passed);
        Assert.DoesNotContain(MetEdur, start.Save.Flags);

        session.Undo();
        session.Edit("Wider", m => m.Change(I08, r => r["objects"]!.AsArray().First(o => (o!["index"] as System.Text.Json.Nodes.JsonValue)?.TryGetValue<int>(out var n) == true && n == 4)!["radius"] = 20));
        Assert.Empty(PlaytestStart.Of(session.Plugins, GameState.NewGame(session.Plugins).Save(), Spot(session.Plugins, 18, 77)).Passed);
    }

    [Fact]
    public void ASpotWhereNobodyCanStandIsRefused() =>
        Assert.StartsWith("Nobody can stand there", Assert.Throws<PlaytestException>(() => PlaytestStart.Of(import.Data.Set, GameState.NewGame(import.Data.Set).Save(), Spot(import.Data.Set, 5000, 77))).Message, StringComparison.Ordinal);
}
