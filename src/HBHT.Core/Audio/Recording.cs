using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Audio;

/// <summary>
/// A mod's own sound or music, from a file, ready to play in place of a sequence's notes (docs/systems/audio.md#a-mods-own-sounds). A short one is held whole, and a longer one is read as it plays, so that a song costs no more to start
/// than a footstep.
/// </summary>
public sealed class Recording
{
    /// <summary>How loud a piece of music is played with everything at full, in LUFS: as the middle one of the game's own is.</summary>
    public const double MusicLoudness = -25;

    /// <summary>How loud any other sound is: as the louder of the game's own, thunder and voices, are.</summary>
    public const double SoundLoudness = -28;

    /// <summary>How loud a file is taken to be that wasn't measured: as most music is made to be.</summary>
    public const double Unmeasured = -14;

    /// <summary>The longest that's held whole, in samples of all its channels: about five seconds.</summary>
    private const int MostHeld = 480_000;

    // As far up as a quiet file is brought, so that one that's nearly silent isn't all noise.
    private const double MostGain = 16;

    private readonly RecordingFile _file;
    private readonly float[]? _whole;

    public Recording(RecordingFile file, SequenceRecording? says = null)
    {
        _file = file;
        Loop = says?.Loop is { } loop && loop.Start >= 0 && loop.End > loop.Start && loop.End <= file.Frames ? loop : new SampleLoop(0, file.Frames);
        var volume = says?.Volume ?? 1;
        Gain = (float)(Math.Min(MostGain, Math.Pow(10, ((says?.Music == true ? MusicLoudness : SoundLoudness) - (says?.Loudness ?? Unmeasured)) / 20)) * volume * volume);
        if (file.Frames * (long)file.Channels <= MostHeld)
            _whole = file.Whole();
    }

    public int Rate => _file.Rate;

    public int Channels => _file.Channels;

    /// <summary>How long it is, in samples of a channel.</summary>
    public int Frames => _file.Frames;

    /// <summary>What a looping play goes round, once it has come to its end: all of it, where nothing else is said.</summary>
    public SampleLoop Loop { get; }

    /// <summary>What its samples are multiplied by at full volume, for it to be as loud as the game's own.</summary>
    public float Gain { get; }

    /// <summary>Whether all of it is in memory.</summary>
    public bool IsHeld => _whole is not null;

    /// <summary>How long it plays for once through.</summary>
    public int Milliseconds => (int)Math.Ceiling(Frames * 1000.0 / Rate);

    /// <summary>Which of its samples a looping play is at once it has gone on for so many.</summary>
    public int Wrap(long frames) => (int)(frames < Loop.End ? frames : Loop.Start + (frames - Loop.Start) % (Loop.End - Loop.Start));

    internal RecordingReader Open() => _whole is { } whole ? new Held(whole, Channels) : _file.Open();

    private sealed class Held(float[] whole, int channels) : RecordingReader(channels)
    {
        private int _next;

        public override void Seek(int frame) => _next = Math.Clamp(frame * Channels, 0, whole.Length);

        public override int Read(Span<float> samples)
        {
            var some = Math.Min(samples.Length / Channels * Channels, whole.Length - _next);
            whole.AsSpan(_next, some).CopyTo(samples);
            _next += some;
            return some / Channels;
        }

        public override void Dispose()
        {
        }
    }
}
