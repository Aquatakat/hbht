using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using HBHT.Plugins.Records;
using NVorbis;

namespace HBHT.Plugins.Assets;

/// <summary>What a recording is, by its headers.</summary>
/// <param name="Frames">How long it is, in samples of a channel.</param>
public sealed record RecordingFacts(bool IsWav, int Rate, int Channels, int Frames)
{
    public double Seconds => (double)Frames / Rate;
}

/// <summary>
/// A recorded sound, a WAV or an OGG Vorbis, which a mod has in place of a sequence's notes (docs/systems/audio.md#a-mods-own-sounds). What it is is told from its headers alone, and <see cref="Open()"/> reads
/// it, from anywhere in it. One that can't be used is an <see cref="InvalidDataException"/> that says what's to be done about it.
/// </summary>
public sealed class RecordingFile
{
    /// <summary>The longest one may be, in seconds.</summary>
    public const int LongestSeconds = 30 * 60;

    private const int LowestRate = 4000, HighestRate = 192000;

    private readonly Func<Stream> _source;
    private readonly WavData? _wav;

    private RecordingFile(Func<Stream> source, WavData? wav, int rate, int channels, int frames, SampleLoop? loop)
    {
        (_source, _wav, Rate, Channels, Frames) = (source, wav, rate, channels, frames);
        _loop = loop;
    }

    /// <summary>How the samples of a WAV lie in it.</summary>
    private readonly record struct WavData(long At, int Bits, bool IsFloat)
    {
        public int Bytes => Bits / 8;
    }

    /// <summary>How many samples a second each channel has.</summary>
    public int Rate { get; }

    /// <summary>1 or 2.</summary>
    public int Channels { get; }

    /// <summary>How long it is, in samples of a channel.</summary>
    public int Frames { get; }

    public double Seconds => (double)Frames / Rate;

    public RecordingFacts Facts => new(IsWav, Rate, Channels, Frames);

    public bool IsWav => _wav is not null;

    /// <summary>The extension a file of the kind has, <c>ogg</c>, <c>wav</c> or <c>dcm</c>, by its first bytes: anything that's neither of the first two is taken for a sequence's notes.</summary>
    public static string ExtensionFor(ReadOnlySpan<byte> file) => file.StartsWith("OggS"u8) ? "ogg" : IsWave(file) ? "wav" : "dcm";

    private static bool IsWave(ReadOnlySpan<byte> file) => file.StartsWith("RIFF"u8) || file.StartsWith("RF64"u8) || file.StartsWith("RIFX"u8);

    /// <summary>A file on disk. A WAV is read from there as it's played, and an OGG, which is a tenth of the size, is held.</summary>
    public static RecordingFile Read(string path)
    {
        using var file = OpenFile(path);
        Span<byte> first = stackalloc byte[12];
        var had = file.ReadAtLeast(first, first.Length, throwOnEndOfStream: false);
        if (IsWave(first[..had]))
        {
            file.Position = 0;
            return Wave(file, () => OpenFile(path));
        }
        return Parse(File.ReadAllBytes(path));
    }

    // It may be replaced or taken out by whoever is making it while it plays.
    private static FileStream OpenFile(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, FileOptions.SequentialScan);

    /// <summary>A file's bytes.</summary>
    public static RecordingFile Parse(byte[] file)
    {
        Stream Source() => new MemoryStream(file, writable: false);
        if (IsWave(file))
            return Wave(Source(), Source);
        if (file.AsSpan().StartsWith("OggS"u8))
            return Ogg(file, Source);
        throw new InvalidDataException(
            file.AsSpan().StartsWith("ID3"u8) || file.Length > 2 && file[0] == 0xFF && (file[1] & 0xE0) == 0xE0 ? $"It's an MP3, whatever it's called. {SaveAs}"
            : file.AsSpan().StartsWith("fLaC"u8) ? $"It's a FLAC, whatever it's called. {SaveAs}"
            : file.AsSpan().StartsWith("FORM"u8) ? $"It's an AIFF, whatever it's called. {SaveAs}"
            : file.Length == 0 ? "There's nothing in it." : $"It isn't a WAV or an OGG. {SaveAs}");
    }

    /// <summary>What to do with a sound that's of another kind.</summary>
    internal const string SaveAs = "Save it as OGG Vorbis, or as WAV, in a sound editor such as Audacity.";

    private static int Checked(long frames, int rate, int channels)
    {
        if (channels is < 1 or > 2)
            throw new InvalidDataException($"It has {channels} channels, and a sound is mono or stereo: mix it down to two.");
        if (rate is < LowestRate or > HighestRate)
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"Its rate is {rate:N0} Hz, and one from {LowestRate:N0} to {HighestRate:N0} can be played: save it at 44,100."));
        if (frames <= 0)
            throw new InvalidDataException("There's no sound in it.");
        if (frames > (long)LongestSeconds * rate)
            throw new InvalidDataException($"It's {frames / rate / 60} minutes long, and a sound or a piece of music may be {LongestSeconds / 60} at most.");
        return (int)frames;
    }

    // ---- WAV -------------------------------------------------------------------------------------------------------------

    private static RecordingFile Wave(Stream file, Func<Stream> source)
    {
        var head = new byte[12];
        if (file.ReadAtLeast(head, 12, throwOnEndOfStream: false) < 12 || !head.AsSpan(8).SequenceEqual("WAVE"u8))
            throw new InvalidDataException("It begins as a WAV does, and isn't one. Export it again.");
        if (!head.AsSpan().StartsWith("RIFF"u8))
            throw new InvalidDataException("It's a kind of WAV for very large files. Save it as an ordinary WAV, or as OGG Vorbis.");
        (int Kind, int Channels, int Rate, int Align, int Bits)? format = null;
        (long At, long Size)? data = null;
        SampleLoop? loop = null;
        var chunk = new byte[8];
        while (file.ReadAtLeast(chunk, 8, throwOnEndOfStream: false) == 8)
        {
            var id = chunk.AsSpan(0, 4);
            var (size, at) = ((long)BinaryPrimitives.ReadUInt32LittleEndian(chunk.AsSpan(4)), file.Position);
            if (id.SequenceEqual("fmt "u8))
            {
                var body = Body(40);
                if (body.Length < 16)
                    throw new InvalidDataException("Its format can't be read. Export it again.");
                int kind = BinaryPrimitives.ReadUInt16LittleEndian(body);
                // The extensible kind says which it is further on.
                if (kind == 0xFFFE && body.Length >= 26)
                    kind = BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(24));
                format = (kind, BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(2)), (int)Math.Min(int.MaxValue, BinaryPrimitives.ReadUInt32LittleEndian(body.AsSpan(4))),
                    BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(12)), BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(14)));
            }
            else if (id.SequenceEqual("smpl"u8))
            {
                // Its first loop, whose end is the last sample that's played.
                var body = Body(60);
                if (body.Length >= 52 && BinaryPrimitives.ReadUInt32LittleEndian(body.AsSpan(28)) > 0)
                    loop = LoopOf(BinaryPrimitives.ReadUInt32LittleEndian(body.AsSpan(44)), (long)BinaryPrimitives.ReadUInt32LittleEndian(body.AsSpan(48)) + 1);
            }
            else if (id.SequenceEqual("data"u8))
            {
                var there = file.Length - at;
                // What was written as it was recorded may never have been told how much there is.
                if (size is 0 or 0xFFFFFFFF && there > 0)
                    size = there;
                if (size > there)
                    throw new InvalidDataException(format is { Align: > 0, Rate: > 0 } f
                        ? string.Create(CultureInfo.InvariantCulture, $"It's been cut short: it says it's {(double)size / f.Align / f.Rate:0.#} seconds long, and only {(double)there / f.Align / f.Rate:0.#} are there. Export or copy it again.")
                        : "It's been cut short. Export or copy it again.");
                data = (at, size);
            }
            var next = at + size + (size & 1);
            if (next > file.Length)
                break;
            file.Position = next;

            byte[] Body(int most)
            {
                var body = new byte[Math.Min(most, size)];
                return body[..file.ReadAtLeast(body, body.Length, throwOnEndOfStream: false)];
            }
        }
        if (format is not { } its)
            throw new InvalidDataException("It doesn't say what format it's in. Export it again.");
        if (its.Kind is not (1 or 3))
            throw new InvalidDataException($"It's a WAV that's packed ({its.Kind switch { 2 or 17 => "ADPCM", 6 => "A-law", 7 => "µ-law", 0x55 => "MP3", _ => $"format {its.Kind}" }}). Save it as an ordinary one, 16-bit PCM, or as OGG Vorbis.");
        if (its is not ({ Kind: 1, Bits: 8 or 16 or 24 or 32 } or { Kind: 3, Bits: 32 or 64 }) || its.Channels > 0 && its.Align != its.Channels * its.Bits / 8)
            throw new InvalidDataException($"It has {its.Bits} bits a sample, which can't be read. Save it as 16-bit PCM.");
        if (data is not { } samples)
            throw new InvalidDataException("There's no sound in it.");
        var frames = Checked(its.Align == 0 ? 0 : samples.Size / its.Align, its.Rate, its.Channels);
        return new RecordingFile(source, new WavData(samples.At, its.Bits, its.Kind == 3), its.Rate, its.Channels, frames, Fit(loop, frames));
    }

    private static SampleLoop? LoopOf(long start, long end) => start >= 0 && end > start && end <= int.MaxValue ? new SampleLoop((int)start, (int)end) : null;

    private static SampleLoop? Fit(SampleLoop? loop, int frames) => loop is { } l && l.End <= frames ? l : null;

    // ---- OGG -------------------------------------------------------------------------------------------------------------

    private static RecordingFile Ogg(byte[] file, Func<Stream> source)
    {
        const int Header = 27;
        (int Channels, int Rate)? sound = null;
        var (serial, last, isOver) = (0u, 0L, false);
        for (var at = 0; at < file.Length;)
        {
            var page = file.AsSpan(at);
            if (page.Length < 4 || !page.StartsWith("OggS"u8))
            {
                // What some programs put after the end, or a stretch that's spoiled.
                var next = page.Length < 4 ? -1 : page[1..].IndexOf("OggS"u8);
                if (next < 0)
                    break;
                at += 1 + next;
                continue;
            }
            var segments = page.Length < Header ? 0 : page[26];
            var body = Header + segments;
            var size = body;
            if (page.Length >= body)
            {
                foreach (var segment in page.Slice(Header, segments))
                    size += segment;
            }
            if (page.Length < Header || page.Length < size)
                throw new InvalidDataException("It's been cut short, in the middle of the sound. Export or copy it again.");
            var (flags, position, its) = (page[5], BinaryPrimitives.ReadInt64LittleEndian(page[6..]), BinaryPrimitives.ReadUInt32LittleEndian(page[14..]));
            if ((flags & 2) != 0)
            {
                if (sound is not null)
                    throw new InvalidDataException("There's more than one thing in it, a picture or a second sound beside the first. Export the sound alone, as one OGG Vorbis file.");
                var first = page[body..size];
                if (first.Length < 16 || !first.StartsWith("\u0001vorbis"u8))
                    throw new InvalidDataException(first.StartsWith("OpusHead"u8) ? $"It's an OGG with Opus in it, and only Vorbis can be played. {SaveAs}"
                        : first.Length > 5 && first[1..].StartsWith("FLAC"u8) ? $"It's an OGG with FLAC in it, and only Vorbis can be played. {SaveAs}" : $"It's an OGG, but not of Vorbis, which is what can be played. {SaveAs}");
                sound = (first[11], BinaryPrimitives.ReadInt32LittleEndian(first[12..]));
                serial = its;
            }
            else if (its == serial && position >= 0)
            {
                last = Math.Max(last, position);
                isOver |= (flags & 4) != 0;
            }
            at += size;
        }
        if (sound is not var (channels, rate))
            throw new InvalidDataException($"There's no sound in it. {SaveAs}");
        return new RecordingFile(source, null, rate, channels, Checked(last, rate, channels), null) { EndsAbruptly = !isOver };
    }

    /// <summary>Whether an OGG has no end to it, as one that was cut short between two of its pages hasn't.</summary>
    public bool EndsAbruptly { get; private init; }

    private readonly SampleLoop? _loop;

    /// <summary>
    /// Where the file itself says it loops, as samplers write it in a WAV and games' composers in an OGG's tags (<c>LOOPSTART</c> with <c>LOOPLENGTH</c> or <c>LOOPEND</c>, in samples), or null for one that
    /// doesn't say.
    /// </summary>
    public SampleLoop? OwnLoop()
    {
        if (_wav is not null)
            return _loop;
        using var reader = Vorbis();
        long? Tag(string name) => long.TryParse(reader.Tags.GetTagSingle(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;
        return Tag("LOOPSTART") is { } start ? Fit(LoopOf(start, Tag("LOOPLENGTH") is { } length ? start + length : Tag("LOOPEND") ?? Frames), Frames) : null;
    }

    private VorbisReader Vorbis()
    {
        try
        {
            var reader = new VorbisReader(_source(), leaveOpen: false);
            reader.Initialize();
            reader.ClipSamples = false;
            return reader;
        }
        catch (Exception e) when (e is ArgumentException or InvalidDataException or InvalidOperationException or IndexOutOfRangeException or NullReferenceException or OverflowException)
        {
            throw new InvalidDataException("It's put together as an OGG is, but its sound can't be read. Export it again.", e);
        }
    }

    // ---- Its samples -----------------------------------------------------------------------------------------------------

    /// <summary>Reads its samples, from its beginning on.</summary>
    public RecordingReader Open() => _wav is { } wav ? new WaveReader(this, _source(), wav) : new VorbisSamples(this, Vorbis());

    /// <summary>All of its samples, each channel's in turn.</summary>
    public float[] Whole()
    {
        using var reader = Open();
        var all = new float[Frames * Channels];
        var had = 0;
        while (had < all.Length && reader.Read(all.AsSpan(had)) is > 0 and var more)
            had += more * Channels;
        return all;
    }

    private sealed class WaveReader(RecordingFile of, Stream file, WavData data) : RecordingReader(of.Channels)
    {
        private readonly byte[] _bytes = new byte[4096 * of.Channels * data.Bytes];
        private int _at = -1;
        private int _next;

        public override void Seek(int frame) => _next = Math.Clamp(frame, 0, of.Frames);

        public override int Read(Span<float> samples)
        {
            var align = Channels * data.Bytes;
            if (_at != _next)
                file.Position = data.At + (long)_next * align;
            var frames = Math.Min(Math.Min(samples.Length / Channels, of.Frames - _next), _bytes.Length / align);
            var had = file.ReadAtLeast(_bytes.AsSpan(0, frames * align), frames * align, throwOnEndOfStream: false) / align;
            var bytes = _bytes.AsSpan(0, had * align);
            var into = samples[..(had * Channels)];
            switch (data)
            {
                case { Bits: 8 }:
                    for (var i = 0; i < into.Length; i++)
                        into[i] = (bytes[i] - 128) / 128f;
                    break;
                case { Bits: 16 }:
                    for (var i = 0; i < into.Length; i++)
                        into[i] = BinaryPrimitives.ReadInt16LittleEndian(bytes[(i * 2)..]) / 32768f;
                    break;
                case { Bits: 24 }:
                    for (var i = 0; i < into.Length; i++)
                        into[i] = (bytes[i * 3] << 8 | bytes[i * 3 + 1] << 16 | bytes[i * 3 + 2] << 24) / 2147483648f;
                    break;
                case { Bits: 32, IsFloat: false }:
                    for (var i = 0; i < into.Length; i++)
                        into[i] = BinaryPrimitives.ReadInt32LittleEndian(bytes[(i * 4)..]) / 2147483648f;
                    break;
                case { Bits: 32 }:
                    MemoryMarshal.Cast<byte, float>(bytes).CopyTo(into);
                    break;
                default:
                    for (var i = 0; i < into.Length; i++)
                        into[i] = (float)BinaryPrimitives.ReadDoubleLittleEndian(bytes[(i * 8)..]);
                    break;
            }
            if (data.IsFloat)
            {
                foreach (ref var sample in into)
                    sample = float.IsFinite(sample) ? sample : 0;
            }
            _at = _next += had;
            return had;
        }

        public override void Dispose() => file.Dispose();
    }

    private sealed class VorbisSamples(RecordingFile of, VorbisReader reader) : RecordingReader(of.Channels)
    {
        public override void Seek(int frame) => Try(() =>
        {
            reader.SeekTo(Math.Clamp(frame, 0, of.Frames));
            return 0;
        });

        public override int Read(Span<float> samples)
        {
            var whole = samples[..(samples.Length / Channels * Channels)];
            if (whole.IsEmpty)
                return 0;
            try
            {
                return reader.ReadSamples(whole);
            }
            catch (Exception e) when (IsSpoiled(e))
            {
                throw Spoiled(e);
            }
        }

        private static void Try(Func<int> act)
        {
            try
            {
                act();
            }
            catch (Exception e) when (IsSpoiled(e))
            {
                throw Spoiled(e);
            }
        }

        // What the library throws where a file is spoiled is whatever it came to.
        private static bool IsSpoiled(Exception e) => e is ArgumentException or InvalidDataException or InvalidOperationException or IndexOutOfRangeException or NullReferenceException or OverflowException;

        private static InvalidDataException Spoiled(Exception e) => new("Its sound is spoiled part-way. Export or copy it again.", e);

        public override void Dispose() => reader.Dispose();
    }
}

/// <summary>Reads a recording's samples in order, from wherever it's put.</summary>
public abstract class RecordingReader(int channels) : IDisposable
{
    public int Channels { get; } = channels;

    /// <summary>Has the next that's read be a sample of each channel's.</summary>
    public abstract void Seek(int frame);

    /// <summary>Reads on, a sample of each channel's in turn, and says how many samples of a channel there were: fewer than there's room for, perhaps, and none at the end.</summary>
    public abstract int Read(Span<float> samples);

    public abstract void Dispose();
}
