using System.Numerics;
using HBHT.Core.Audio;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.AudioData;

namespace HBHT.Core.Tests;

using Recording = HBHT.Core.Audio.Recording;

/// <summary>
/// A mod's own sounds and music as the engine plays them (docs/systems/audio.md#a-mods-own-sounds): what comes out against what's in the file, for its pitch, its length, its sides, its loop and its loudness. Which places play one is
/// in Rom.Tests' <c>ModSoundPlacesTests</c>.
/// </summary>
public sealed class ModSoundsTests : IDisposable
{
    private const int Rate = 44100;

    private static readonly RecordId Horn = RecordId.Parse("mymod:sequence/horn"), Tune = RecordId.Hex(RecordTypes.Sequence, 1);

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static Sequence Of(byte[] file, SequenceRecording? says = null) => Sequence.Of(new Recording(RecordingFile.Parse(file), says));

    /// <summary>How loud a file says it is that's to be played with its samples as they are, but for the square of the volume.</summary>
    private static SequenceRecording AsItIs(SampleLoop? loop = null) => new(1, Recording.SoundLoudness, loop);

    private static (double[] Left, double[] Right) Render(AudioEngine engine, int frames)
    {
        var heard = new short[frames * 2];
        engine.Render(heard);
        return ([.. Enumerable.Range(0, frames).Select(i => heard[i * 2] / 32768.0)], [.. Enumerable.Range(0, frames).Select(i => heard[i * 2 + 1] / 32768.0)]);
    }

    private static double Loud(double[] of) => Math.Sqrt(of.Average(s => s * s));

    // ---- What's heard is what's in the file ----------------------------------------------------------------------------------------

    [Fact]
    public void AStereoFileIsHeardOnItsOwnSidesSampleForSample()
    {
        double Sample(int f, int c) => TestSound.Tone(c == 0 ? 440 : 660, Rate)(f, c);
        var engine = new AudioEngine(Rate);
        engine.Play(Of(TestSound.Wav(Rate, 2, 5000, Sample), AsItIs()));
        var (left, right) = Render(engine, 6000);
        for (var i = 0; i < 6000; i++)
        {
            Assert.Equal(i < 5000 ? Sample(i, 0) : 0, left[i], 2.1 / 32768);
            Assert.Equal(i < 5000 ? Sample(i, 1) : 0, right[i], 2.1 / 32768);
        }
    }

    [Fact]
    public void AMonoFileIsInTheMiddleAndAPanTakesItToASide()
    {
        var file = TestSound.Wav(Rate, 1, 5000, TestSound.Tone(440, Rate));
        var engine = new AudioEngine(Rate);
        engine.Play(Of(file, AsItIs()));
        var (left, right) = Render(engine, 5000);
        Assert.Equal(Loud(left), Loud(right), 0.005);
        Assert.Equal(0.5 / Math.Sqrt(2) / Math.Sqrt(2), Loud(left), 0.005);

        engine = new AudioEngine(Rate);
        engine.Play(Of(file, AsItIs()), pan: 0);
        (left, right) = Render(engine, 5000);
        Assert.True(Loud(left) > 100 * Loud(right));
        // A stereo one is brought together to the side it comes from.
        engine = new AudioEngine(Rate);
        engine.Play(Of(TestSound.Wav(Rate, 2, 5000, TestSound.Tone(440, Rate)), AsItIs()), pan: 0xFF);
        (left, right) = Render(engine, 5000);
        Assert.True(Loud(right) > 100 * Loud(left));
    }

    [Theory]
    [InlineData(8000)]
    [InlineData(22050)]
    [InlineData(44100)]
    [InlineData(48000)]
    [InlineData(96000)]
    public void AnyRateIsInTuneAndAsLong(int rate)
    {
        var engine = new AudioEngine(Rate);
        engine.Play(Of(TestSound.Wav(rate, 1, rate / 2, TestSound.Tone(1000, rate)), AsItIs()), pan: 0);
        var (left, _) = Render(engine, Rate);
        var steady = left[2000..20000];
        Assert.Equal(0.5, TestSound.Strength(steady, 1000, Rate), 0.005);
        // And nothing else is in it.
        var rest = steady.Select((s, i) => s - 0.5 * Math.Sin(2 * Math.PI * 1000 * (i + 2000) / Rate)).ToArray();
        Assert.True(Loud(rest) < 0.0005, $"{Loud(rest)}");
        Assert.True(Loud(left[(Rate / 2 - 200)..(Rate / 2 - 60)]) > 0.3);
        Assert.Equal(0, Loud(left[(Rate / 2 + 60)..]));
    }

    [Fact]
    public void WhatTheEngineHasNoRoomForIsntHeardAsAnotherPitch()
    {
        var engine = new AudioEngine(Rate);
        engine.Play(Of(TestSound.Wav(96000, 1, 48000, TestSound.Tone(30000, 96000)), AsItIs()), pan: 0);
        Assert.True(Loud(Render(engine, 20000).Left[1000..]) < 0.0005);
    }

    [Fact]
    public void AnOggIsHeardAsItWasMade()
    {
        var engine = new AudioEngine(Rate);
        engine.Play(Of(TestSound.Ogg("sides"), AsItIs()));
        var (left, right) = Render(engine, Rate + 4000);
        Assert.Equal(0.5, TestSound.Strength(left[4000..40000], 440, Rate), 0.02);
        Assert.Equal(0.5, TestSound.Strength(right[4000..40000], 660, Rate), 0.02);
        Assert.True(TestSound.Strength(left[4000..40000], 660, Rate) < 0.01);
        Assert.Equal(0, Loud(left[(Rate + 100)..]));
    }

    // ---- Part-way, round and round, and stopping -------------------------------------------------------------------------------------

    [Theory]
    [InlineData("short.wav")]
    [InlineData("long.wav")]
    [InlineData("long.ogg")]
    public void FromPartWayItsWhereItWouldHaveBeen(string which)
    {
        // A sweep, no moment of which is as another. A long one is read from its file as it plays.
        var (isLong, isOgg) = (which.StartsWith("long", StringComparison.Ordinal), which.EndsWith("ogg", StringComparison.Ordinal));
        double Sweep(int f, int _) => 0.5 * Math.Sin(2 * Math.PI * (200 * (double)f / Rate + 50 * Math.Pow((double)f / Rate, 2)));
        var sequence = Of(isOgg ? TestSound.Ogg("sweep") : TestSound.Wav(Rate, 2, Rate * (isLong ? 8 : 3), Sweep), AsItIs());
        Assert.Equal(!isLong, sequence.Recording!.IsHeld);
        var engine = new AudioEngine(Rate);
        var handle = engine.Play(sequence);
        engine.Advance(handle, 2);
        var (left, _) = Render(engine, 2000);
        for (var i = 400; i < 2000; i++)
            Assert.Equal(Sweep(2 * Rate + i, 0), left[i], isOgg ? 0.02 : 2.1 / 32768);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALoopGoesBackFromItsEndToItsStartWithNothingBetween(bool isOgg)
    {
        // 441 Hz is 100 samples a turn, so its join is the same as any other place in it. The end past the loop is another pitch, which is never come to.
        double Sample(int f, int _) => TestSound.Tone(f < 40000 ? 441 : 3000, Rate)(f, 0);
        var loop = new SampleLoop(10000, 30000);
        var file = isOgg ? TestSound.Ogg("loop") : TestSound.Wav(Rate, 1, 50000, Sample);
        var engine = new AudioEngine(Rate);
        var handle = engine.Play(Of(file, AsItIs(loop)), pan: 0, loop: true);
        var (left, _) = Render(engine, 120000);
        for (var i = 1000; i < 120000; i++)
            Assert.Equal(TestSound.Tone(441, Rate)(i, 0), left[i], isOgg ? 0.02 : 2.1 / 32768);
        Assert.True(engine.IsPlaying(handle));

        // With no loop of its own it goes round all of it, and played once it isn't gone round at all.
        engine = new AudioEngine(Rate);
        engine.Play(Of(TestSound.Wav(Rate, 1, 20000, Sample), AsItIs()), pan: 0, loop: true);
        (left, _) = Render(engine, 60000);
        for (var i = 0; i < 60000; i++)
            Assert.Equal(TestSound.Tone(441, Rate)(i, 0), left[i], 2.1 / 32768);
        engine = new AudioEngine(Rate);
        engine.Play(Of(file, AsItIs(loop)), pan: 0);
        (left, _) = Render(engine, 60000);
        Assert.Equal(0.5, TestSound.Strength(left[41000..49000], 3000, Rate), 0.03);
        Assert.Equal(0, Loud(left[50100..]));
    }

    [Fact]
    public void AtAnotherRateTheJoinIsntHeardEither()
    {
        const int From = 48000;
        // 480 Hz is 100 samples a turn there.
        var engine = new AudioEngine(Rate);
        engine.Play(Of(TestSound.Wav(From, 1, 30000, TestSound.Tone(480, From)), AsItIs(new SampleLoop(5000, 25000))), pan: 0, loop: true);
        var (left, _) = Render(engine, 100000);
        for (var i = 100; i < 100000; i++)
            Assert.Equal(TestSound.Tone(480, Rate)(i, 0), left[i], 0.001);
    }

    [Fact]
    public void StoppedOrMadeQuieterItNeverClicks()
    {
        var engine = new AudioEngine(Rate);
        var handle = engine.Play(Of(TestSound.Wav(Rate, 1, Rate * 2, (_, _) => 0.5), AsItIs()), pan: 0);
        Render(engine, 1000);
        engine.SetVolume(handle, 0x80);
        var quieter = Render(engine, 2000).Left;
        Assert.Equal(0.5 * Math.Pow(128 / 255.0, 2), quieter[^1], 0.001);
        engine.Stop(handle);
        Assert.False(engine.IsPlaying(handle));
        var gone = Render(engine, 1000).Left;
        foreach (var heard in new[] { quieter, gone })
            Assert.All(heard.Zip(heard.Skip(1)), s => Assert.True(Math.Abs(s.Second - s.First) < 0.01));
        Assert.Equal(0, Loud(gone[400..]));
    }

    [Fact]
    public void HeldThroughAPauseItGoesOnFromWhereItWas()
    {
        var file = TestSound.Wav(Rate, 1, Rate * 2, TestSound.Tone(441, Rate));
        var engine = new AudioEngine(Rate);
        var handle = engine.Play(Of(file, AsItIs()), pan: 0);
        Render(engine, 4410);
        engine.Hold(default);
        Assert.Equal(0, Loud(Render(engine, 10000).Left[500..]));
        Assert.True(engine.IsPlaying(handle));
        engine.Release();
        var left = Render(engine, 100000).Left;
        Assert.Equal(0.5, TestSound.Strength(left[1000..80000], 441, Rate), 0.005);
        Assert.InRange(Array.FindLastIndex(left, s => s != 0), Rate * 2 - 4410 - 500, Rate * 2 - 4410);
    }

    // ---- Beside the game's own ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void ItTakesNoneOfTheVoicesThatTheGamesOwnPlayWith()
    {
        short[] Heard(bool withFile)
        {
            var engine = new AudioEngine(Rate);
            for (var i = 0; i < 8; i++)
                engine.Play(LongNote(), 0x40);
            if (withFile)
                engine.Play(Of(TestSound.Wav(Rate, 1, Rate, (_, _) => 0), AsItIs()));
            var heard = new short[2 * Rate];
            engine.Render(heard);
            return heard;
        }
        Assert.Equal(Heard(false), Heard(true));
    }

    [Theory]
    [InlineData(0.9, false)]
    [InlineData(0.05, false)]
    [InlineData(0.9, true)]
    public void AFileIsAsLoudAsTheGamesOwnHoweverLoudItWasMade(double loud, bool isMusic)
    {
        double Noise(int f, int _) => loud * (0.6 * Math.Sin(2 * Math.PI * 500 * f / Rate) + 0.4 * Math.Sin(2 * Math.PI * 1370 * f / Rate));
        var file = RecordingFile.Parse(TestSound.Wav(Rate, 2, Rate * 4, Noise));
        var says = new SequenceRecording(1, RecordingMeasure.Of(file, stop: TestContext.Current.CancellationToken).PlayedBy, null, isMusic);
        var engine = new AudioEngine(Rate);
        engine.Play(Sequence.Of(new Recording(file, says)));
        var heard = new short[2 * Rate * 4];
        engine.Render(heard);
        var measured = RecordingMeasure.Of(RecordingFile.Parse(TestSound.Wav(Rate, 2, Rate * 4, (f, c) => heard[f * 2 + c] / 32768.0)), stop: TestContext.Current.CancellationToken);
        Assert.Equal(isMusic ? Recording.MusicLoudness : Recording.SoundLoudness, measured.Loudness, 0.3);
        // At half its volume it's a quarter as strong, as with every volume in the game.
        Assert.Equal(0.25, new Recording(file, says with { Volume = 0.5 }).Gain / new Recording(file, says).Gain, 0.001);
    }

    // ---- What the game keeps of it ------------------------------------------------------------------------------------------------------

    private GameAudio Audio(byte[] file, string recording = """{ "volume": 1 }""")
    {
        var game = _temp.Add(BasePlugin.Folder, null, ("a.json", """[{ "id": "aidyn:flag/1", "label": "one" }]"""));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
        var mod = _temp.Mod("mymod", $$"""[{ "id": "mymod:sequence/horn", "label": "Horn", "recording": {{recording}} }]""");
        var path = Path.Combine(mod, "assets", "mymod", "sequence", $"horn.{RecordingFile.ExtensionFor(file)}");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, file);
        return new GameAudio(new SoundBank(PluginSet.Load([game, mod])), Rate);
    }

    /// <summary>Where the mod has its horn.</summary>
    private string HornFile => Directory.GetFiles(_temp.Root, "horn.*", SearchOption.AllDirectories).Single();

    private static double Heard(GameAudio audio)
    {
        var frames = new short[2 * 735];
        audio.Render(frames);
        return Math.Sqrt(frames.Average(f => (double)f * f));
    }

    [Fact]
    public void AOneShotIsHeardToItsEndHoweverSoonTheGamesOwnWouldBeStopped()
    {
        // Seven seconds, where a script's sound has five and a menu's a second.
        var audio = Audio(TestSound.Wav(Rate, 1, Rate * 7, TestSound.Tone(440, Rate)));
        audio.Play(Horn, OneShot.MenuTicks);
        var last = 0;
        for (var tick = 1; tick < 600; tick++)
        {
            audio.Step();
            if (Heard(audio) > 0)
                last = tick;
        }
        Assert.InRange(last, 419, 422);
        Assert.Equal(0, audio.SoundsPlaying);
        Assert.Equal(7000, audio.Length(Horn));
    }

    [Fact]
    public void AMissingOrSpoiledFileIsSilentAndSaysWhy()
    {
        var audio = Audio(TestSound.Wav(Rate, 1, 1000, TestSound.Tone(440, Rate)));
        File.WriteAllBytes(HornFile, [.. "RIFF0000WAVE"u8]);
        var said = new List<string>();
        audio.Bank.Missing += (_, why) => said.Add(why);
        Assert.True(audio.Start(Horn, 0xFF, 0x80, loop: false).IsNone);
        Assert.Contains("format", Assert.Single(said));
    }

    [Fact]
    public void AFileThatsTakenAwayAsItPlaysIsOverThere()
    {
        var audio = Audio(TestSound.Wav(Rate, 1, Rate * 20, TestSound.Tone(440, Rate)));
        audio.Start(Horn, 0xFF, 0x80, loop: false);
        Assert.True(Heard(audio) > 0);
        using (var file = new FileStream(HornFile, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            file.SetLength(100_000);
        for (var i = 0; i < 200; i++)
            Heard(audio);
        Assert.Equal(0, Heard(audio));
    }

    [Fact]
    public async Task WarmingReadsNothingWithoutAModsSounds()
    {
        var bank = new SoundBank(PluginSet.Load([]));
        Assert.Same(Task.CompletedTask, bank.WarmAsync(Rate));
        // And with one, it's as it was: nothing of it is playing.
        var audio = Audio(TestSound.Ogg("sides"));
        await audio.Bank.WarmAsync(Rate);
        Assert.Equal(0, Heard(audio));
    }

    // ---- In a cinematic ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void InACinematicALoopIsWhereItWouldBeHoweverItsComeTo()
    {
        // A second and a half, which goes round its last second. Each second of it is a pitch of its own.
        double Sample(int f, int _) => TestSound.Tone(f < Rate / 2 ? 441 : f < Rate ? 882 : 1764, Rate)(f, 0);
        const string Says = """{ "volume": 1, "loop": { "start": 22050, "end": 66150 } }""";
        var file = TestSound.Wav(Rate, 1, Rate * 3 / 2, Sample);
        var record = new CinematicRecord(RecordId.Parse("mymod:cinematic/film"), "Film",
            [new CinematicShot(RecordId.Hex(RecordTypes.Scene, 1), RecordId.Hex(RecordTypes.Animation, 2), 603, null, 0.1f, 35, [], [], Sounds: [new CinematicSound(Horn, 0, 500)])], RecordId.Decimal(RecordTypes.Flag, 1));
        var timeline = new CinematicTimeline(record, "Brian");

        List<double> Pitch(GameAudio audio, int from)
        {
            var (sounds, mixer, pitches) = (new CinematicSounds(PluginSet.Load([]), timeline, CinematicSounds.LengthsOf(audio.Bank)), new CinematicSoundMixer(audio), new List<double>());
            var heard = new short[2 * 735];
            for (var tick = from; tick < 400; tick++)
            {
                mixer.Hear(tick, sounds.At(tick, _ => null));
                audio.Render(heard);
                var left = Enumerable.Range(0, 735).Select(i => heard[i * 2] / 32768.0).ToList();
                pitches.Add(new[] { 441.0, 882, 1764 }.MaxBy(h => TestSound.Strength(left, h, Rate)));
            }
            return pitches;
        }
        var whole = Pitch(Audio(file, Says), 0);
        Assert.Equal([441.0, 882, 1764, 882, 1764, 882], new[] { 10, 45, 75, 105, 135, 165 }.Select(t => whole[t]));
        Assert.Equal(whole[205..], Pitch(new GameAudio(Reload(), Rate), 200)[5..]);

        SoundBank Reload() => new(PluginSet.Load([Path.Combine(_temp.Root, BasePlugin.Folder), Path.Combine(_temp.Root, "mymod")]));
    }

    // ---- Where an errand's sound is made -------------------------------------------------------------------------------------------------

    [Fact]
    public void AnErrandsIsHeardToItsEndToo()
    {
        var audio = Audio(TestSound.Wav(Rate, 1, Rate * 7, TestSound.Tone(440, Rate)));
        var keys = new AudioKeys(audio, _ => null, new Rng.Lcg()) { Eye = new Vector3(0, 0, 5), Aim = Vector3.Zero };
        keys.Sound(new BodyAudio(), Horn, Vector3.Zero);
        audio.Render(new short[2 * Rate * 6]);
        Assert.True(Heard(audio) > 0);
        audio.Render(new short[2 * Rate]);
        Assert.Equal(0, Heard(audio));
    }
}
