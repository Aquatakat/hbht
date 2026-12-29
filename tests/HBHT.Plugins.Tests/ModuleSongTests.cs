using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Music;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>Music from a tracker (docs/systems/audio.md#music-from-a-tracker): modules as they're read, written and played out, and brought into a mod. All of it is made here.</summary>
public sealed class ModuleSongTests : IDisposable
{
    private static readonly short[] Saw = [.. Enumerable.Range(0, 400).Select(i => (short)(i % 100 * 300 - 15000))];
    private static readonly short[] Bell = [.. Enumerable.Range(0, 900).Select(i => (short)(20000 * Math.Sin(i * 0.2) * (900 - i) / 900))];

    private static readonly RecordId Theme = RecordId.Parse("aidyn:sequence/0x0001"), Song = RecordId.Parse("mymod:sequence/song");

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static XmCell Note(int note, int instrument = 1, int volume = 0, int effect = 0, int parameter = 0) => new((byte)note, (byte)instrument, (byte)volume, (byte)effect, (byte)parameter);

    /// <summary>A module of one track and one pattern, a row to each cell.</summary>
    private static XmFile Module(XmInstrument instrument, params XmCell[] rows) => new("test", 1, [0], 0, [[.. rows.Select(r => new[] { r })]], [instrument]);

    private static XmInstrument Plain(string name = "saw", short[]? pcm = null) => new(name, [new XmSample(name, pcm ?? Saw)]);

    private static TrackTick[] Heard(XmFile module) => [.. XmPlayer.Play(module).Song.Ticks.Select(t => t[0])];

    [Fact]
    public void AModuleIsReadAsItWasWritten()
    {
        var its = new XmInstrument("bell", [new XmSample("ring", Bell, XmLoop.PingPong, 100, 800, 40, 200, -30, 12)],
            new XmEnvelope([(0, 64), (10, 20), (30, 0)], 1, (0, 2)), new XmEnvelope([(0, 32), (8, 40)]), 128, new byte[96], 1, 2, 3, 4);
        var module = Module(its, Note(49, 1, 0x30, 0x0F, 0x80), default, Note(XmCell.KeyOff, 0)) with { Speed = 5, Tempo = 140, Restart = 0 };
        var read = XmFile.Read(module.Write());
        Assert.Equal(module.Patterns[0].SelectMany(r => r), read.Patterns[0].SelectMany(r => r));
        Assert.Equal((5, 140, 1), (read.Speed, read.Tempo, read.Channels));
        var (was, now) = (its.Samples[0], Assert.Single(read.Instruments[0].Samples));
        Assert.Equal(was.Pcm, now.Pcm);
        Assert.Equal(was with { Pcm = [] }, now with { Pcm = [] }, (a, b) => a!.Name == b!.Name && (a.Loop, a.LoopStart, a.LoopEnd, a.Volume, a.Pan, a.FineTune, a.RelativeNote) == (b.Loop, b.LoopStart, b.LoopEnd, b.Volume, b.Pan, b.FineTune, b.RelativeNote));
        var back = read.Instruments[0];
        Assert.Equal(its.Volume!.Points, back.Volume!.Points);
        Assert.Equal((its.Volume.Sustain, its.Volume.Loop, its.FadeOut), (back.Volume.Sustain, back.Volume.Loop, back.FadeOut));
        Assert.Equal((its.VibratoType, its.VibratoSweep, its.VibratoDepth, its.VibratoRate), (back.VibratoType, back.VibratoSweep, back.VibratoDepth, back.VibratoRate));
    }

    [Fact]
    public void NoBrokenModuleIsAnythingButAProblem()
    {
        var whole = Module(Plain(), Note(49), default, Note(52)).Write();
        var random = new Random(4);
        for (var i = 0; i < 2000; i++)
        {
            var broken = random.Next(4) == 0 ? whole[..random.Next(whole.Length)] : (byte[])whole.Clone();
            for (var n = random.Next(1, 4); n > 0 && broken.Length > 0; n--)
                broken[random.Next(broken.Length)] = (byte)random.Next(256);
            try
            {
                XmPlayer.Play(XmFile.Read(broken));
            }
            catch (InvalidDataException)
            {
                // It's said.
            }
        }
    }

    [Fact]
    public void ANotePlaysAtItsPitchAndVolumeAndMiddleCIsTheTrackersOwn()
    {
        var ticks = Heard(Module(Plain(), Note(49), Note(61, 1, 0x10 + 32), default));
        Assert.Equal(18, ticks.Length);
        Assert.Equal((true, 8363, 255), (ticks[0].Note, ticks[0].Hz, ticks[0].Volume));
        Assert.False(ticks[1].Note);
        Assert.Equal((true, 16726, 128), (ticks[6].Note, ticks[6].Hz, ticks[6].Volume));
    }

    [Fact]
    public void EffectsAreWorkedOutATickAtATime()
    {
        // A slide in volume, on every tick but a row's first.
        Assert.Equal([255, 240, 224, 208, 192, 176], Heard(Module(Plain(), Note(49, 1, 0, 0x0A, 0x04))).Select(t => (int)t.Volume));
        // A glide goes up to its note and starts none.
        var glide = Heard(Module(Plain(), Note(49), Note(51, 0, 0, 0x03, 0x10), default));
        Assert.Equal(8363, glide[6].Hz);
        Assert.InRange(glide[7].Hz, 8364, 9386);
        Assert.Equal((int)(8363 * Math.Pow(2, 2 / 12.0)), glide[^1].Hz);
        Assert.Equal(1, glide.Count(t => t.Note));
        // A chord, a note put off and one cut off.
        Assert.Equal(3, Heard(Module(Plain(), Note(49, 1, 0, 0, 0x47))).Select(t => t.Hz).Distinct().Count());
        Assert.Equal(3, Array.FindIndex(Heard(Module(Plain(), Note(49, 1, 0, 0x0E, 0xD3))), t => t.Note));
        Assert.Equal([255, 255, 0, 0, 0, 0], Heard(Module(Plain(), Note(49, 1, 0, 0x0E, 0xC2))).Select(t => (int)t.Volume));
        // Three times round.
        Assert.Equal(3, Heard(Module(Plain(), Note(49), Note(0, 0, 0, 0x0E, 0x62))).Count(t => t.Note));
    }

    [Fact]
    public void ANoteThatsLetGoGoesOnPastItsSustainAndFades()
    {
        var its = Plain() with { Volume = new XmEnvelope([(0, 64), (2, 32), (4, 32)], 1), FadeOut = 4096 };
        var ticks = Heard(Module(its, Note(49), new XmCell(XmCell.KeyOff, 0, 0, 0, 0), default)).Select(t => (int)t.Volume).ToArray();
        Assert.Equal([255, 192, 128, 128, 128, 128, 128, 112, 96], ticks[..9]);
        Assert.Equal(0, ticks[^1]);
    }

    [Fact]
    public void ASongCanGoBackToAPlaceWithinIt()
    {
        var module = Module(Plain(), Note(49), Note(50), Note(51), Note(52, 1, 0, 0x0B, 0x01)) with { Orders = [0, 1], Patterns = [[[Note(49)], [default]], [[Note(56)], [Note(58, 1, 0, 0x0B, 0x01)]]] };
        var song = XmPlayer.Play(module).Song;
        Assert.Equal((24, 12), (song.Ticks.Count, song.LoopTick));
        var (stream, at) = SequenceStream.Write(song);
        var read = SequenceStream.Read(stream, 1, at);
        Assert.Equal(12, read.LoopTick);
        Assert.Equal(song.Ticks.Select(t => t[0].Note), read.Ticks.Select(t => t[0].Note));
        // It says all of itself again there, and the tempo, as the player comes to it from the end.
        Assert.Equal(0x7B, stream[at]);
    }

    [Fact]
    public void WhatsWrittenFromASequenceComesBackTheSame()
    {
        // Notes that fade, some let go, on rows of six ticks.
        var fading = Plain() with { Volume = new XmEnvelope([(0, 64), (7, 30), (40, 5)]), FadeOut = 700 };
        XmCell[] rows = [.. Enumerable.Range(0, 80).Select(i => i % 8 == 0 ? Note(40 + i / 4, 1, i % 16 == 0 ? 0 : 0x10 + 27) : i % 24 == 3 ? new XmCell(XmCell.KeyOff, 0, 0, 0, 0) : default)];
        var song = XmPlayer.Play(Module(fading, rows)).Song;
        var written = SequenceModule.Make("back", song, [new ModuleSample("saw", Saw, null, null)]);
        Assert.Equal(6, written.File.Speed);
        Assert.Equal(700, Assert.Single(written.File.Instruments).FadeOut);
        Assert.True(SongCompare.Of(song, XmPlayer.Play(XmFile.Read(written.File.Write())).Song).IsSame);
        Assert.Empty(written.Says);
    }

    // ---- Into a mod ------------------------------------------------------------------------------------------------------------------

    private string Desktop(string name, byte[] content)
    {
        Directory.CreateDirectory(Path.Combine(_temp.Root, "desktop"));
        var path = Path.Combine(_temp.Root, "desktop", name);
        File.WriteAllBytes(path, content);
        return path;
    }

    private ModSession Session()
    {
        var game = _temp.Add("aidyn", null, ("sequences.json", """[{ "id": "aidyn:sequence/0x0001", "tracks": 1, "instruments": [{ "sample": "aidyn:sample/0x0002" }], "loopPosition": 0 }]"""));
        void Write(string path, byte[] content)
        {
            var file = Path.Combine(game, "assets", "aidyn", path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, content);
        }
        Write("sequence/0x0001.dcm", [0x7A, 0x22, 0x76, 0xFF, 0x80, 0x00, 0]);
        Write("sample/0x0002.wav", Wav.Encode(Saw, 8363));
        _temp.Add("mymod", ["aidyn"]);
        return ModSession.Open(_temp.Root, "mymod");
    }

    [Fact]
    public void ASongComesInWithItsOwnSamplesAndNeverTheGames()
    {
        var session = Session();
        var module = Module(Plain("aidyn:sample/0x0002"), Note(49), Note(49, 2), Note(96, 2)) with { Instruments = [Plain("aidyn:sample/0x0002"), Plain("Big Bell", Bell)] };
        var brought = BringIn.Bring(session, Desktop("Song.xm", module.Write()), Song);
        var record = session.Plugins.Get<SequenceRecord>(Song);
        Assert.Equal(["aidyn:sample/0x0002", "mymod:sample/song_big_bell"], record.Instruments!.Select(i => i.Sample.ToString()));
        Assert.True(record.HighNotes);
        Assert.Equal((1, "Song", null), (record.Tracks, record.Label, record.Recording));
        Assert.Contains(brought.Says, s => s.Contains("1 of the game's samples and 1 of its own"));
        session.Save();
        Assert.Equal(["song.dcm", "song_big_bell.wav"], Directory.GetFiles(Path.Combine(session.Mod!.Directory, "assets"), "*", SearchOption.AllDirectories).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.True(ModSession.Open(_temp.Root, "mymod").CheckRest().Report.IsClean);

        // A newer one without the bell takes it out, and keeps the name it's been given.
        session.Edit("Name it", mod => mod.Change(Song, r => r["label"] = "Mine"));
        BringIn.Bring(session, Desktop("Song.xm", Module(Plain("aidyn:sample/0x0002"), Note(49)).Write()), Song);
        record = session.Plugins.Get<SequenceRecord>(Song);
        Assert.Equal((1, "Mine", false), (record.Instruments!.Count, record.Label, record.HighNotes));
        session.Save();
        Assert.Equal("song.dcm", Path.GetFileName(Assert.Single(Directory.GetFiles(Path.Combine(session.Mod.Directory, "assets"), "*", SearchOption.AllDirectories))));
    }

    [Fact]
    public void ItTakesThePlaceOfOneOfTheGamesAndOfARecording()
    {
        var session = Session();
        BringIn.Bring(session, Desktop("tone.wav", TestSound.Wav(8000, 1, 8000, TestSound.Tone(440, 8000, 0.5))), Theme);
        Assert.NotNull(session.Plugins.FindRecording(Theme));
        BringIn.Bring(session, Desktop("song.xm", Module(Plain("other", Bell), Note(49), Note(52)).Write()), Theme);
        Assert.Null(session.Plugins.FindRecording(Theme));
        Assert.Null(session.Plugins.Get<SequenceRecord>(Theme).Recording);
        Assert.Equal("mymod:sample/0x0001_other", Assert.Single(session.Plugins.Get<SequenceRecord>(Theme).Instruments!).Sample.ToString());
        session.Save();
        Assert.True(ModSession.Open(_temp.Root, "mymod").CheckRest().Report.IsClean);
    }

    [Fact]
    public void HighNotesAreCountedAsTheyreHeardAndCanBeTurnedOnAndOff()
    {
        // One at 133,808 Hz, one that's silent, and one that's low.
        var (stream, _) = SequenceStream.Write(XmPlayer.Play(Module(Plain(), Note(97 - 1), Note(96, 1, 0x10), Note(49)) with { Instruments = [new("saw", [new XmSample("saw", Saw, RelativeNote: 1)])] }).Song);
        Assert.Equal(1, SequenceStream.HighNotes(stream, 1));

        var session = Session();
        SoundEdits.SetHighNotes(session, Theme, true);
        Assert.True(session.Plugins.Get<SequenceRecord>(Theme).HighNotes);
        session.Save();
        Assert.True(ModSession.Open(_temp.Root, "mymod").CheckRest().Report.IsClean);
        // Off again, there's nothing left of it in the mod.
        SoundEdits.SetHighNotes(session, Theme, false);
        Assert.Null(session.ChangeTo(Theme));
    }

    [Fact]
    public void WhatCantBeUsedIsRefusedWithTheReason()
    {
        var session = Session();
        foreach (var (name, content, says) in new[]
        {
            ("a.it", (byte[])[1], "save it as an XM"), ("a.xm", [1], "isn't an XM module"), ("b.xm", Module(Plain(), Note(49)).Write()[..300], "cut short"),
            ("c.xm", Module(Plain(), default(XmCell)).Write(), "no notes"),
        })
            Assert.Contains(says, Assert.Throws<ModEditException>(() => BringIn.Bring(session, Desktop(name, content), Song)).Message);
        Assert.False(session.HasUnsaved);
    }
}
