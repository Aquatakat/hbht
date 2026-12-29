using HBHT.Core.Audio;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Music;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>NA 1.0's sequences written as modules and brought back (docs/systems/audio.md#music-from-a-tracker).</summary>
public sealed class ModuleRoundTripTests(Na10Import fixture) : IDisposable
{
    private static readonly RecordId Jundar = RecordId.Parse("aidyn:sequence/0x061C");

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void EverySequenceIsWrittenAndNearlyAllComeBackAsTheyWere()
    {
        var plugins = fixture.Data.Set;
        var same = 0;
        Parallel.ForEach(plugins.All<SequenceRecord>(RecordTypes.Sequence).ToList(), record =>
        {
            var stream = File.ReadAllBytes(plugins.FindAsset(record.Id, "dcm")!);
            var song = SequenceStream.Read(stream, record.Tracks, record.LoopPosition);
            Assert.Equal(stream, SequenceStream.Write(song).Stream);

            var module = XmFile.Read(ModuleSong.Write(plugins, record.Id, record.Id.Key).File.Write());
            var back = XmPlayer.Play(module).Song;
            Assert.Equal(song.Ticks.Count, back.Ticks.Count);
            if (SongCompare.Of(song, back).IsSame)
                Interlocked.Increment(ref same);
        });
        // The rest have slides in pitch, or notes closer than a row (docs/systems/audio.md has what's left).
        Assert.True(same >= 385, $"Only {same} came back the same.");
    }

    [Fact]
    public void TheJundarMusicBroughtBackInIsTheSameToTheLastSample()
    {
        _temp.Add("music", ["aidyn"]);
        var folder = Path.Combine(_temp.Root, "desktop");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "jundar.xm");
        var written = ModuleSong.Write(fixture.Data.Set, Jundar, "jundar");
        File.WriteAllBytes(file, written.File.Write());
        Assert.Contains("4 of its tracks have notes that the game never plays", Assert.Single(written.Says));

        // Each instrument is the original's own, but for the silent one.
        Assert.Equal(6, written.File.Instruments.Count);

        var module = ModuleSong.Read(File.ReadAllBytes(file), fixture.Data.Set, RecordId.Parse("music:sequence/jundar"), "music");
        Assert.Empty(module.Samples);
        Assert.True(module.Instruments.All(i => i.Sample.Namespace == RecordId.BaseNamespace));

        Assert.Equal(48, SequenceStream.HighNotes(File.ReadAllBytes(fixture.Data.Set.FindAsset(Jundar, "dcm")!), 10));

        // Its C7s wrap round to low notes in the game's own, and don't in one that's brought in.
        Assert.True(module.HighNotes);
        var was = Sequence.Load(fixture.Data.Set, Jundar);
        var now = new Sequence(module.Tracks, [.. module.Instruments.Select(i => Loaded(i))], module.Stream, module.LoopPosition);
        Assert.Equal(Render(was), Render(now));
        Assert.NotEqual(Render(was), Render(now with { HighNotes = true }));

        Instrument Loaded(SequenceInstrument i) =>
            new(HBHT.Plugins.Assets.Wav.Decode(File.ReadAllBytes(fixture.Data.Set.FindAsset(i.Sample, "wav")!)), i.Loop);

        static short[] Render(Sequence sequence)
        {
            var engine = new AudioEngine(22050);
            engine.Play(sequence);
            var frames = new short[22050 * 2 * 218];
            engine.Render(frames);
            return frames;
        }
    }
}
