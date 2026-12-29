using HBHT.Core.Audio;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

public class AudioEngineTests
{
    private const int Rate = 44100;

    /// <summary>Pitch 44,100 Hz as an event's u16: base 0x4000 plus 13,858 shifted left once.</summary>
    private static readonly byte[] PitchAtRate = [0x22, 0x76];

    /// <summary>A track's first row: pitch, volume 255, pan 0x80, instrument 0, and a note.</summary>
    private static readonly byte[] NoteAtFullVolume = [0x7A, .. PitchAtRate, 0xFF, 0x80, 0x00];

    private static Sequence OneTrack(params byte[][] rows) =>
        new(1, [new Instrument([.. Enumerable.Repeat((short)1000, 100_000)], null)], [.. rows.SelectMany(r => r)]);

    private static short[] Render(AudioEngine engine, double ms)
    {
        var frames = new short[(int)(Rate * ms / 1000) * 2];
        engine.Render(frames);
        return frames;
    }

    [Fact]
    public void ANoteAtTheOutputRatePlaysItsSampleSquaredInVolumeAndPannedByEqualPower()
    {
        var engine = new AudioEngine(Rate);
        engine.Play(OneTrack(NoteAtFullVolume, [0], [0]));
        var frames = Render(engine, 10);

        // Volume 255 is track volume 15, times 255 / 16 is 239, << 6 is 15296, squared is 0.218 of
        // full. Pan 0x80 is the synthesizer's 64 of 127, whose gains are 0.703 and 0.711.
        var (left, right) = (frames[^2], frames[^1]);
        Assert.Equal(1000 * 0.2179 * 0.7027, left, 1.0);
        Assert.Equal(1000 * 0.2179 * 0.7115, right, 1.0);
    }

    [Fact]
    public void APitchOver16BitsWrapsAsTheOriginalsDoesUnlessItsSequenceHasHighNotes()
    {
        // 84,292 Hz: base 0xC000 and 8,785 shifted left twice, which wraps to 18,756.
        byte[] high = [0x7A, 0x51, 0xA2, 0xFF, 0x80, 0x00], low = [0x7A, 0xA2, 0x44, 0xFF, 0x80, 0x00];
        var ramp = new Instrument([.. Enumerable.Range(0, 30000).Select(i => (short)i)], null);
        short After10Ms(bool hasHigh, byte[] row)
        {
            var engine = new AudioEngine(Rate);
            engine.Play(new Sequence(1, [ramp], [.. row, 0, 0]) { HighNotes = hasHigh });
            return Render(engine, 10)[^1];
        }
        Assert.Equal(After10Ms(false, low), After10Ms(false, high), 2.0);
        Assert.Equal(84292.0 / 18756, (double)After10Ms(true, high) / After10Ms(false, high), 0.1);
    }

    [Fact]
    public void RowsComeEvery20MsUntilATempoEventMakesThem2500OverItsValue()
    {
        Assert.Equal(3 * 20, AudioEngine.Milliseconds(OneTrack(NoteAtFullVolume, [0], [0])));

        // Effect 0x40 with tempo 100: 125000 / (100 × 50) − 1 = 24 calls between rows, so 25 ms.
        byte[] tempo = [0x7B, .. PitchAtRate, 0xFF, 0x80, 0x00, 0x40, 100];
        Assert.Equal(3 * 25, AudioEngine.Milliseconds(OneTrack(tempo, [0], [0])));
    }

    [Fact]
    public void ASequenceStopsAfterItsLastRowUnlessItLoops()
    {
        var sequence = OneTrack(NoteAtFullVolume, [0], [0]);
        var engine = new AudioEngine(Rate);
        var once = engine.Play(sequence);
        var looped = engine.Play(sequence, loop: true);

        // The last row is read 40 ms in, and the sequence stops there.
        Render(engine, 39);
        Assert.True(engine.IsPlaying(once));
        Render(engine, 2);
        Assert.False(engine.IsPlaying(once));
        Render(engine, 500);
        Assert.True(engine.IsPlaying(looped));
    }

    [Fact]
    public void ADurationStopsASequenceThatWouldLoop()
    {
        var engine = new AudioEngine(Rate);
        var handle = engine.Play(OneTrack(NoteAtFullVolume, [0], [0]), loop: true, durationMs: 100);
        Render(engine, 99);
        Assert.True(engine.IsPlaying(handle));
        Render(engine, 2);
        Assert.False(engine.IsPlaying(handle));
        Assert.All(Render(engine, 1), s => Assert.Equal(0, s));
    }

    [Fact]
    public void ANoteOffCutsTheTracksVoice()
    {
        var engine = new AudioEngine(Rate);
        engine.Play(OneTrack(NoteAtFullVolume, [0x01, 0x80], [0]), loop: true);
        Assert.NotEqual(0, Render(engine, 15)[^2]);
        Assert.All(Render(engine, 10)[^100..], s => Assert.Equal(0, s));
    }

    [Fact]
    public void AdvancingASequenceThenPlayingItSoundsAsPlayingItThrough()
    {
        // A looping saw, three notes at two pitches five rows apart, and the sequence looping: over a second, a few hundred rows.
        var saw = new Instrument([.. Enumerable.Range(0, 200).Select(i => (short)(i * 100 - 10_000))], new SampleLoop(0, 200));
        byte[] stream = [.. NoteAtFullVolume, 0x83, 0x42, 0x00, 0x50, 0x83, 0x42, .. PitchAtRate, 0x83];
        var sequence = new Sequence(1, [saw], stream);
        const int steps = 1234;

        // At the original's rate a sequencer call is 44 frames.
        var through = new AudioEngine(AudioEngine.OriginalRate);
        through.Play(sequence, loop: true);
        through.Render(new short[steps * 44 * 2]);
        var advanced = new AudioEngine(AudioEngine.OriginalRate);
        var handle = advanced.Play(sequence, loop: true);
        advanced.Advance(handle, steps * 44.0 / AudioEngine.OriginalRate);

        var (a, b) = (new short[4410 * 2], new short[4410 * 2]);
        through.Render(a);
        advanced.Render(b);
        Assert.Contains(a, s => Math.Abs((int)s) > 500);
        Assert.All(a.Zip(b), p => Assert.InRange(p.First - p.Second, -2, 2));
    }

    [Fact]
    public void ALoopingInstrumentGoesBackToItsLoopStart()
    {
        // A ramp of 100 samples that loops over its last 50 never falls below 50 once it's there.
        var ramp = new Instrument([.. Enumerable.Range(0, 100).Select(i => (short)(i * 100))], new SampleLoop(50, 100));
        var engine = new AudioEngine(Rate);
        engine.Play(new Sequence(1, [ramp], [.. NoteAtFullVolume, .. new byte[9]]));
        var frames = Render(engine, 30);
        var left = frames.Where((_, i) => i % 2 == 0).Skip(200).ToList();
        Assert.All(left, s => Assert.InRange(s, 100 * 48 * 0.2179 * 0.7027, 10_000));
    }

    [Fact]
    public void NoMoreThan32SequencesPlayAtOnce()
    {
        var engine = new AudioEngine(Rate);
        var sequence = OneTrack(NoteAtFullVolume, [0]);
        var handles = Enumerable.Range(0, 33).Select(_ => engine.Play(sequence, loop: true)).ToList();
        Assert.All(handles[..32], h => Assert.True(engine.IsPlaying(h)));
        Assert.True(handles[32].IsNone);
    }

    [Fact]
    public void ASequencesPanNarrowsItsTracksPansTowardsIt()
    {
        // A track hard left in a sequence panned hard right ends up near the right.
        var engine = new AudioEngine(Rate);
        engine.Play(OneTrack([0x7A, .. PitchAtRate, 0xFF, 0x00, 0x00], [0]), pan: 0xF0, loop: true);
        var frames = Render(engine, 10);
        Assert.True(frames[^1] > 4 * frames[^2], $"left {frames[^2]}, right {frames[^1]}");
    }
}
