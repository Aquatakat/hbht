using System.Reflection;
using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>A mod's own sounds and music as files (docs/systems/audio.md#a-mods-own-sounds): what can be read and what's said of what can't, how loud they are, and bringing them in. All of it is made here.</summary>
public sealed class ModSoundFilesTests : IDisposable
{
    private const int Rate = 44100;

    private static readonly RecordId Horn = RecordId.Parse("mymod:sequence/horn"), Theme = RecordId.Parse("aidyn:sequence/0x0001");

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static byte[] Tone(double seconds = 1, int rate = Rate, int channels = 1, double loud = 0.5, (int, int)? loop = null) => TestSound.Wav(rate, channels, (int)(seconds * rate), TestSound.Tone(440, rate, loud), loop: loop);

    // ---- What can be read ------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(8, 1 / 128.0)]
    [InlineData(16, 1 / 32768.0)]
    [InlineData(24, 1 / 8388608.0)]
    [InlineData(32, 1e-7)]
    [InlineData(-32, 1e-7)]
    [InlineData(-64, 1e-7)]
    public void EveryUsualWavIsReadAsItWasWritten(int bits, double within)
    {
        double Sample(int f, int c) => 0.9 * Math.Sin(f * (c + 1) * 0.05);
        foreach (var (rate, channels) in new[] { (8000, 1), (22050, 2), (48000, 2), (192000, 1) })
        {
            var file = RecordingFile.Parse(TestSound.Wav(rate, channels, 3001, Sample, bits));
            Assert.Equal((true, rate, channels, 3001), (file.IsWav, file.Rate, file.Channels, file.Frames));
            var all = file.Whole();
            for (var i = 0; i < all.Length; i++)
                Assert.Equal(Sample(i / channels, i % channels), all[i], within);
            // From anywhere in it.
            using var reader = file.Open();
            reader.Seek(1234);
            var some = new float[channels];
            Assert.Equal(1, reader.Read(some));
            Assert.Equal(all[1234 * channels], some[0]);
        }
    }

    [Fact]
    public void AnOggIsReadAndSaysWhereItLoops()
    {
        var sides = RecordingFile.Parse(TestSound.Ogg("sides"));
        Assert.Equal((false, Rate, 2, Rate), (sides.IsWav, sides.Rate, sides.Channels, sides.Frames));
        Assert.False(sides.EndsAbruptly);
        Assert.Null(sides.OwnLoop());
        Assert.Equal(new SampleLoop(10000, 30000), RecordingFile.Parse(TestSound.Ogg("loop")).OwnLoop());
        Assert.Equal(new SampleLoop(1000, 9000), RecordingFile.Parse(Tone(loop: (1000, 9000))).OwnLoop());
        // One that ends past the file's end is no loop.
        Assert.Null(RecordingFile.Parse(Tone(loop: (1000, 90000))).OwnLoop());

        var file = RecordingFile.Parse(TestSound.Ogg("sweep"));
        var all = file.Whole();
        using var reader = file.Open();
        foreach (var at in new[] { 0, 1, 777, 100_000, 300_001, 5, file.Frames - 40 })
        {
            reader.Seek(at);
            var some = new float[80];
            var had = 0;
            while (had < 40 && reader.Read(some.AsSpan(had * 2)) is > 0 and var more)
                had += more;
            Assert.Equal(all[(at * 2)..(at * 2 + 80)], some);
        }
    }

    public static TheoryData<string, byte[], string> Unfit => new()
    {
        { "horn.wav", [], "nothing in it" },
        { "horn.wav", [0xFF, 0xFB, 0x90, 0, 0, 0, 0, 0, 0, 0, 0, 0], "an MP3, whatever it's called" },
        { "horn.ogg", "ID3\u0004"u8.ToArray(), "an MP3, whatever it's called" },
        { "horn.wav", "fLaC1234"u8.ToArray(), "a FLAC" },
        { "horn.wav", "FORM1234AIFF"u8.ToArray(), "an AIFF" },
        { "horn.ogg", "hello, world"u8.ToArray(), "isn't a WAV or an OGG" },
        { "horn.wav", "RF641234WAVE"u8.ToArray(), "very large files" },
        { "horn.wav", "RIFF1234AVI "u8.ToArray(), "isn't one" },
        { "horn.wav", "RIFF1234WAVE"u8.ToArray(), "doesn't say what format" },
        { "horn.wav", Tone()[..40_000], "only 0.5 are there" },
        { "horn.wav", TestSound.Wav(Rate, 2, 100, (_, _) => 0, format: 17), "ADPCM" },
        { "horn.wav", TestSound.Wav(Rate, 6, 100, (_, _) => 0), "6 channels" },
        { "horn.wav", TestSound.Wav(2000, 1, 100, (_, _) => 0), "Its rate is 2,000 Hz" },
        { "horn.wav", TestSound.Wav(Rate, 1, 0, (_, _) => 0), "no sound in it" },
        { "horn.ogg", TestSound.Ogg("sides")[..5000], "cut short" },
        { "horn.ogg", TestSound.Ogg("opus"), "Opus" },
        { "horn.ogg", [.. TestSound.Ogg("sides"), .. TestSound.Ogg("sides")], "more than one thing" },
    };

    [Theory, MemberData(nameof(Unfit))]
    public void WhatCantBeUsedSaysWhyInAFileAndOnceItsInAMod(string name, byte[] content, string says)
    {
        Assert.Contains(says, Assert.Throws<InvalidDataException>(() => RecordingFile.Parse(content)).Message);

        var (game, mod) = (Base(), _temp.Mod("mymod", """[{ "id": "mymod:sequence/horn", "recording": { "volume": 1 } }]"""));
        Write(mod, $"mymod/sequence/{name}", content);
        var problem = PluginSet.LoadWithProblems([game, mod]).LoadProblems[0];
        Assert.Contains($"assets/mymod/sequence/{name}", problem.ToString());

        var session = Session("other");
        var refused = Assert.Throws<ModEditException>(() => BringIn.BringAll(session, [Desktop(name, content)])).Message;
        Assert.StartsWith($"{name} can't be used. ", refused, StringComparison.Ordinal);
        Assert.False(session.HasUnsaved);
    }

    [Fact]
    public void AnythingUpToHalfAnHourIsTaken()
    {
        byte[] Of(int minutes) => TestSound.Wav(4000, 1, 4000 * 60 * minutes, (_, _) => 0, bits: 8);
        Assert.Equal(1800, RecordingFile.Parse(Of(30)).Seconds);
        Assert.Contains("31 minutes long", Assert.Throws<InvalidDataException>(() => RecordingFile.Parse(Of(31))).Message);
    }

    [Fact]
    public void NoBrokenFileIsAnythingButAProblem()
    {
        var random = new Random(6);
        foreach (var whole in new[] { TestSound.Ogg("sides"), Tone(0.1) })
        {
            for (var i = 0; i < 600; i++)
            {
                var broken = (byte[])whole.Clone();
                for (var n = random.Next(1, 4); n > 0; n--)
                    broken[random.Next(random.Next(2) == 0 ? 200 : broken.Length)] = (byte)random.Next(256);
                try
                {
                    var file = RecordingFile.Parse(random.Next(4) == 0 ? broken[..random.Next(broken.Length)] : broken);
                    file.OwnLoop();
                    file.Whole();
                }
                catch (InvalidDataException)
                {
                }
            }
        }
    }

    // ---- How loud they are -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void LoudnessIsWhatTheStandardSaysItIs()
    {
        // BS.1770's own check: 997 Hz at full scale on one side is −3.01 LUFS, and on both 3.01 more.
        RecordingMeasure Of(double loud, int channels, int rate = 48000) => RecordingMeasure.Of(RecordingFile.Parse(TestSound.Wav(rate, channels, rate * 4, TestSound.Tone(997, rate, loud), bits: -32)), stop: TestContext.Current.CancellationToken);
        Assert.Equal(-3.01, Of(1, 1).Loudness, 0.05);
        Assert.Equal(0, Of(1, 2).Loudness, 0.05);
        Assert.Equal(-20, Of(0.1, 2).Loudness, 0.05);
        Assert.Equal(-20, Of(0.1, 2, 22050).Loudness, 0.15);
        Assert.Equal(0.1, Of(0.1, 2).Peak, 0.001);
        Assert.True(Of(0, 2).IsSilent);
        // Silence around it doesn't count against it.
        var late = RecordingMeasure.Of(RecordingFile.Parse(TestSound.Wav(48000, 2, 48000 * 10, (f, c) => f is < 96000 or > 288000 ? 0 : TestSound.Tone(997, 48000, 0.1)(f, c), bits: -32)), parts: 100, TestContext.Current.CancellationToken);
        Assert.Equal(-20, late.Loudness, 0.5);
        Assert.Equal(2, late.SilentFor, 0.02);
        Assert.Equal(100, late.Shape.Count);
        Assert.Equal((0, 0), late.Shape[5]);
        Assert.Equal(0.1, late.Shape[40].Most, 0.005);
    }

    // ---- Bringing in -------------------------------------------------------------------------------------------------------------------

    private string Base()
    {
        var dir = _temp.Add(BasePlugin.Folder, null, ("a.json", """[{ "id": "aidyn:sequence/0x0001", "tracks": 1, "instruments": [], "loopPosition": 0 }, { "id": "aidyn:flag/1", "label": "one" }]"""));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
        Write(dir, "aidyn/sequence/0x0001.dcm", [0, 0, 0]);
        return dir;
    }

    private static string Write(string plugin, string name, byte[] content)
    {
        var path = Path.Combine(plugin, "assets", name.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    private string Desktop(string name, byte[] content)
    {
        var path = Path.Combine(_temp.Root, "desktop", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    private ModSession Session(string id = "mymod")
    {
        Base();
        var session = ModSession.New(_temp.Root, new PluginManifest(id, "Mine", "1.0.0", ["aidyn"]));
        session.Save();
        return session;
    }

    [Fact]
    public void AHornIsBroughtInNamedMeasuredUndoneAndSaved()
    {
        var session = Session();
        var file = Tone(3);
        var (change, made) = BringIn.BringAll(session, [Desktop("Horn of Kynon.wav", file)]);
        var id = Assert.Single(made);
        Assert.Equal("mymod:sequence/horn_of_kynon", id.ToString());
        Assert.Contains(id, change.Records);
        var record = session.Plugins.Get<SequenceRecord>(id);
        Assert.Equal("Horn of Kynon", record.Label);
        Assert.Equal((1.0, null, false), (record.Recording!.Volume, record.Recording.Loop, record.Recording.Music));
        // A tone at half of full scale on one side: 3 dB under the standard's, and 6 more.
        Assert.InRange(record.Recording.Loudness!.Value, -10.5, -8.5);
        Assert.Contains("a sound", session.Catalog.Find(id)!.Summary);
        Assert.Equal(file, File.ReadAllBytes(session.Plugins.FindRecording(id)!));

        session.Undo();
        Assert.Null(session.Plugins.FindRecording(id));
        Assert.Null(session.Plugins.TryGet<SequenceRecord>(id));
        session.Redo();
        session.Save();
        Assert.True(File.Exists(Path.Combine(session.Mod!.Directory, "assets", "mymod", "sequence", "horn_of_kynon.wav")));
        Assert.True(ModSession.Open(_temp.Root, "mymod").CheckRest().Report.IsClean);
        // What picks a sound finds it by its name, and first.
        Assert.Equal(id, new LinkSearch(session.Catalog, [RecordTypes.Sequence]).Find("", 5, out _)[0].Id);

        session.Remove(id);
        session.Save();
        Assert.Empty(Directory.GetFiles(session.Mod.Directory, "horn*", SearchOption.AllDirectories));
        Assert.Null(session.Plugins.TryGet<SequenceRecord>(id));
    }

    [Fact]
    public void ANewerFileTakesItsPlaceAndKeepsWhatItsAuthorSaid()
    {
        var session = Session();
        BringIn.Bring(session, Desktop("horn.wav", Tone(3)), Horn);
        SoundEdits.SetVolume(session, Horn, 0.6);
        SoundEdits.SetLoop(session, Horn, new SampleLoop(22050, 88200));
        session.Edit("Name it", mod => mod.Change(Horn, r => r["label"] = "The horn"));
        session.Save();

        // Half the rate, so its loop is as far on in half the samples, and louder.
        BringIn.Bring(session, Desktop("take2.wav", Tone(3, 22050, loud: 1)), Horn);
        var record = session.Plugins.Get<SequenceRecord>(Horn);
        Assert.Equal(("The horn", 0.6, new SampleLoop(11025, 44100)), (record.Label, record.Recording!.Volume, record.Recording.Loop));
        Assert.InRange(record.Recording.Loudness!.Value, -4.5, -2.5);

        // An OGG in place of a WAV leaves one file, with the loop that it says itself.
        BringIn.Bring(session, Desktop("take3.ogg", TestSound.Ogg("loop")), Horn);
        Assert.Equal(new SampleLoop(10000, 30000), session.Plugins.Get<SequenceRecord>(Horn).Recording!.Loop);
        Assert.EndsWith(".ogg", session.Plugins.FindRecording(Horn), StringComparison.Ordinal);
        session.Save();
        Assert.EndsWith(".ogg", Assert.Single(Directory.GetFiles(session.Mod!.Directory, "horn.*", SearchOption.AllDirectories), f => !f.EndsWith("json", StringComparison.Ordinal)), StringComparison.Ordinal);

        // One that's over before the loop is goes round all of it, and it's said.
        var says = BringIn.Bring(session, Desktop("take4.wav", Tone(0.3)), Horn).Says;
        Assert.Contains(says, s => s.Contains("over before the loop"));
        Assert.Null(session.Plugins.Get<SequenceRecord>(Horn).Recording!.Loop);
        session.Undo();
        Assert.EndsWith(".ogg", session.Plugins.FindRecording(Horn), StringComparison.Ordinal);
        Assert.NotNull(session.Plugins.Get<SequenceRecord>(Horn).Recording!.Loop);
    }

    [Fact]
    public void ALongOneOrOneThatLoopsIsMusicAndItsAuthorHasTheLastWord()
    {
        var session = Session();
        BringIn.BringAll(session, [Desktop("song.wav", Tone(31, 8000)), Desktop("drone.ogg", TestSound.Ogg("loop")), Desktop("bell.wav", Tone(29, 8000))]);
        bool IsMusic(string name) => session.Plugins.Get<SequenceRecord>(RecordId.Parse($"mymod:sequence/{name}")).Recording!.Music;
        Assert.Equal((true, true, false), (IsMusic("song"), IsMusic("drone"), IsMusic("bell")));
        session.Edit("It's a sound", mod => mod.Change(RecordId.Parse("mymod:sequence/song"), r => ((JsonObject)r["recording"]!).Remove("music")));
        BringIn.Bring(session, Desktop("song.wav", Tone(40, 8000)), RecordId.Parse("mymod:sequence/song"));
        Assert.False(IsMusic("song"));
    }

    [Fact]
    public void OneOfTheGamesIsReplacedAndComesBack()
    {
        var session = Session();
        BringIn.Bring(session, Desktop("mine.wav", Tone()), Theme);
        Assert.NotNull(session.Plugins.Get<SequenceRecord>(Theme).Recording);
        Assert.NotNull(session.Plugins.FindRecording(Theme));
        Assert.Equal(ChangeKind.Changed, session.ChangeTo(Theme)!.Kind);
        session.Save();
        Assert.True(ModSession.Open(_temp.Root, "mymod").CheckRest().Report.IsClean);
        session.Remove(Theme);
        Assert.Null(session.Plugins.FindRecording(Theme));
        Assert.Null(session.Plugins.Get<SequenceRecord>(Theme).Recording);
    }

    [Fact]
    public void AFilePutInPlaceByHandNeedsNoRecordOverOneOfTheGamesAndOneOfItsOwn()
    {
        var (game, mod) = (Base(), _temp.Add("mymod", ["aidyn"]));
        var theme = Write(mod, "aidyn/sequence/0x0001.wav", Tone());
        var set = PluginSet.Load([game, mod]);
        Assert.Equal(theme, set.FindRecording(Theme));
        Assert.Equal([(Theme, theme)], set.Recordings());

        Write(mod, "mymod/sequence/horn.wav", Tone());
        Assert.Contains("mymod:sequence/horn", Assert.Single(PluginSet.LoadWithProblems([game, mod]).Validate().All).ToString());
    }

    [Fact]
    public void WithNoneInAnyModNothingIsLookedFor()
    {
        var set = PluginSet.Load([Base()]);
        Assert.Empty(set.Recordings());
        Assert.Null(set.FindRecording(Theme));
    }

    [Fact]
    public void OfTwoModsWithOneSoundTheLaterWinsWhateverKindOfFileEachHas()
    {
        var (game, one, two) = (Base(), _temp.Add("one", ["aidyn"]), _temp.Add("two", ["aidyn"]));
        Write(one, "aidyn/sequence/0x0001.wav", Tone());
        var last = Write(two, "aidyn/sequence/0x0001.ogg", TestSound.Ogg("sides"));
        var set = PluginSet.Load([game, one, two]);
        Assert.Equal(last, set.FindRecording(Theme));
        var conflict = Assert.Single(set.Conflicts);
        Assert.Equal((Theme, FieldConflict.File, "two"), (conflict.Record, conflict.Path, conflict.Winner));
        // One mod with both is told to keep one.
        Write(one, "aidyn/sequence/0x0001.ogg", TestSound.Ogg("sides"));
        Assert.NotEmpty(PluginSet.LoadWithProblems([game, one, two]).LoadProblems);
    }

    [Fact]
    public void WhatIsAskedForBrokenIsRefused()
    {
        var session = Session();
        foreach (var (name, content, says) in new (string, byte[], string)[]
        {
            ("a.wav", TestSound.Wav(Rate, 1, 1000, (_, _) => 0), "silent from beginning to end"), ("a.mp3", [1], "isn't a WAV or an OGG"), ("a.flac", [1], "Save it as OGG Vorbis"), ("a.mid", [1], "notes to be played"),
        })
            Assert.Contains(says, Assert.Throws<ModEditException>(() => BringIn.BringAll(session, [Desktop(name, content)])).Message);
        Assert.False(session.HasUnsaved);
        // Late, it's brought in and said.
        Assert.Contains(BringIn.BringAll(session, [Desktop("late.wav", TestSound.Wav(Rate, 1, Rate, (f, _) => f < 20000 ? 0 : TestSound.Tone(440, Rate)(f, 0)))]).Says, s => s.Contains("0.45 seconds of silence"));
    }

    [Theory]
    [InlineData("""{ "volume": 0 }""", "A volume is over 0")]
    [InlineData("""{ "volume": 3 }""", "at most 2")]
    [InlineData("""{ "volume": 1, "loudness": 40 }""", "in LUFS")]
    [InlineData("""{ "volume": 1, "loop": { "start": 500, "end": 400 } }""", "its start, which is before it")]
    [InlineData("""{ "volume": 1, "loop": { "start": 0, "end": 44101 } }""", "only 44100 samples long")]
    [InlineData("""{ "volume": 1, "loop": { "start": 0, "end": 3 } }""", "a buzz")]
    public void HowItsPlayedHasToFitIt(string recording, string says)
    {
        var (game, mod) = (Base(), _temp.Mod("mymod", $$"""[{ "id": "mymod:sequence/horn", "recording": {{recording}} }]"""));
        Write(mod, "mymod/sequence/horn.wav", Tone());
        Assert.Contains(says, Assert.Single(PluginSet.LoadWithProblems([game, mod]).Validate().All).ToString());
    }

    [Theory]
    [InlineData("""{ "id": "mymod:sequence/horn", "label": "Horn" }""")]
    [InlineData("""{ "id": "mymod:sequence/horn", "label": "Horn", "recording": { "volume": 1 } }""")]
    [InlineData("""{ "id": "mymod:sequence/horn", "tracks": 1, "instruments": [], "loopPosition": 0 }""")]
    public void OneWithNoFileSaysWhereItGoes(string record)
    {
        var (game, mod) = (Base(), _temp.Mod("mymod", $"[{record}]"));
        Assert.Contains("assets/mymod/sequence/horn.ogg", Assert.Single(PluginSet.LoadWithProblems([game, mod]).Validate().All).ToString());
    }

    [Fact]
    public void CheckingHearsWhatsSilentLateOrNotAsLoudAsItsSaidToBe()
    {
        var session = Session();
        BringIn.Bring(session, Desktop("horn.wav", Tone()), Horn);
        Assert.Empty(ModNotes.Of(session, hears: true));
        session.Edit("Say it's quieter", mod => mod.Change(Horn, r => r["recording"]!["loudness"] = -30));
        Assert.Single(ModNotes.Of(session, hears: true));
        // The editor, which asks after every change, doesn't hear them through.
        Assert.Empty(ModNotes.Of(session));
        // A large WAV is worth making an OGG of.
        Assert.Contains("OGG", string.Join(' ', AssetCheck.Of(RecordTypes.Sequence, TestSound.Wav(Rate, 2, Rate * 70, (_, _) => 0)).Notes));
    }

    // ---- Everywhere a sound is named ------------------------------------------------------------------------------------------------------

    /// <summary>Every field that names a sequence, which docs/systems/audio.md's table has with what plays it. A new one is to be put there, and in <c>ModSoundPlacesTests</c>, which plays a mod's own in each.</summary>
    [Fact]
    public void EveryFieldThatNamesASoundIsInTheTable()
    {
        var fields = typeof(SequenceRecord).Assembly.GetTypes().SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(p => p.GetCustomAttribute<RefersToAttribute>()?.Types.Contains(RecordTypes.Sequence) == true).Select(p => $"{p.DeclaringType!.Name}.{p.Name}").Order(StringComparer.Ordinal);
        Assert.Equal(
        [
            "ChunkRecord.Music", "CinematicShot.Music", "CinematicSound.Sound", "ContainerKindRecord.Sound", "MagicPresentation.Sound", "MapSetRecord.Music",
            "MenuOwnSound.Sound", "MenuSounds.Accept", "MenuSounds.Back", "MenuSounds.CheatAccepted", "MenuSounds.CheatRejected", "MenuSounds.Cursor", "MenuSounds.LevelUp", "MenuSounds.Member", "MenuSounds.PageCursor", "MenuSounds.TabBack", "MenuSounds.TabForward",
            "SoundKey.Sounds", "SoundObject.Sound", "SoundPlay.Sound", "SoundsRecord.CreditsMusic", "SoundsRecord.Experience", "SoundsRecord.Explosions", "SoundsRecord.GoldGained", "SoundsRecord.GoldPaid", "SoundsRecord.Rain", "SoundsRecord.TitleMusic",
            "TimedSound.Sound", "WeaponStats.Sounds",
        ], fields);
    }
}
