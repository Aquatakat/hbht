using System.Buffers.Binary;
using System.Text;

namespace HBHT.Plugins.Music;

/// <summary>One track's cell of a row: a note from 1, C-0, to 96, or 97 to let go; and nothing where it's 0.</summary>
public readonly record struct XmCell(byte Note, byte Instrument, byte Volume, byte Effect, byte Parameter)
{
    public const byte KeyOff = 97;
}

/// <summary>What a note's volume or pan goes through, from the tick it starts: points with a straight line between them.</summary>
/// <param name="Sustain">The point it's held at until the note's let go, or null.</param>
public sealed record XmEnvelope(IReadOnlyList<(int Tick, int Value)> Points, int? Sustain = null, (int Start, int End)? Loop = null)
{
    /// <summary>Its value at a tick, as what made the game's sequences worked it out: whole, with the way from the last point rounded towards none.</summary>
    public int At(int tick)
    {
        for (var i = 0; i + 1 < Points.Count; i++)
        {
            var (from, to) = (Points[i], Points[i + 1]);
            if (tick < to.Tick)
                return Between(from, to, tick);
        }
        return Points[^1].Value;
    }

    public static int Between((int Tick, int Value) from, (int Tick, int Value) to, int tick) =>
        to.Tick <= from.Tick ? from.Value : from.Value + (tick - from.Tick) * (to.Value - from.Value) / (to.Tick - from.Tick);
}

public enum XmLoop
{
    None,
    Forward,
    PingPong,
}

/// <param name="LoopEnd">The sample after the loop's last.</param>
/// <param name="FineTune">In 128ths of a semitone.</param>
/// <param name="RelativeNote">Semitones over the note that's written. With none, C-4 plays it at 8,363 Hz.</param>
public sealed record XmSample(string Name, short[] Pcm, XmLoop Loop = XmLoop.None, int LoopStart = 0, int LoopEnd = 0, byte Volume = 64, byte Pan = 128, sbyte FineTune = 0, sbyte RelativeNote = 0);

/// <param name="Keys">Which of its samples each of the 96 notes plays.</param>
public sealed record XmInstrument(string Name, IReadOnlyList<XmSample> Samples, XmEnvelope? Volume = null, XmEnvelope? Pan = null, int FadeOut = 0, byte[]? Keys = null,
    byte VibratoType = 0, byte VibratoSweep = 0, byte VibratoDepth = 0, byte VibratoRate = 0);

/// <summary>
/// A FastTracker II module (XM), the tracker format that the game's sequences are nearest to (docs/formats/audio.md#made-from-tracker-modules): read from any tracker's file, and written for one.
/// </summary>
/// <param name="Patterns">By row, a cell for each channel.</param>
public sealed record XmFile(string Name, int Channels, IReadOnlyList<byte> Orders, int Restart, IReadOnlyList<XmCell[][]> Patterns, IReadOnlyList<XmInstrument> Instruments,
    int Speed = 6, int Tempo = 125, bool IsLinear = true)
{
    private const string Magic = "Extended Module: ";
    public const int MostPoints = 12;

    public static bool Is(ReadOnlySpan<byte> file) => file.StartsWith("Extended Module: "u8);

    public byte[] Write()
    {
        using var bytes = new MemoryStream();
        using var to = new BinaryWriter(bytes);
        Text(to, Magic, 17);
        Text(to, Name, 20);
        to.Write((byte)0x1A);
        Text(to, "Hoo Boy", 20);
        to.Write((ushort)0x0104);
        to.Write(276);
        to.Write((ushort)Orders.Count);
        to.Write((ushort)Restart);
        to.Write((ushort)Channels);
        to.Write((ushort)Patterns.Count);
        to.Write((ushort)Instruments.Count);
        to.Write((ushort)(IsLinear ? 1 : 0));
        to.Write((ushort)Speed);
        to.Write((ushort)Tempo);
        to.Write([.. Orders, .. new byte[256 - Orders.Count]]);
        foreach (var pattern in Patterns)
        {
            var packed = Pack(pattern);
            to.Write(9);
            to.Write((byte)0);
            to.Write((ushort)pattern.Length);
            to.Write((ushort)packed.Length);
            to.Write(packed);
        }
        foreach (var instrument in Instruments)
            Write(to, instrument);
        return bytes.ToArray();
    }

    private static byte[] Pack(XmCell[][] pattern)
    {
        var packed = new List<byte>();
        foreach (var cell in pattern.SelectMany(r => r))
        {
            var mask = 0x80;
            var body = new List<byte>();
            foreach (var (value, i) in new[] { cell.Note, cell.Instrument, cell.Volume, cell.Effect, cell.Parameter }.Select((v, i) => (v, i)))
                if (value != 0)
                {
                    mask |= 1 << i;
                    body.Add(value);
                }
            packed.Add((byte)mask);
            packed.AddRange(body);
        }
        return [.. packed];
    }

    private static void Write(BinaryWriter to, XmInstrument its)
    {
        to.Write(its.Samples.Count == 0 ? 29 : 263);
        Text(to, its.Name, 22);
        to.Write((byte)0);
        to.Write((ushort)its.Samples.Count);
        if (its.Samples.Count == 0)
            return;
        to.Write(40);
        to.Write(its.Keys ?? new byte[96]);
        foreach (var envelope in new[] { its.Volume, its.Pan })
            for (var i = 0; i < MostPoints; i++)
            {
                var point = envelope is not null && i < envelope.Points.Count ? envelope.Points[i] : default;
                to.Write((ushort)point.Tick);
                to.Write((ushort)point.Value);
            }
        to.Write((byte)(its.Volume?.Points.Count ?? 0));
        to.Write((byte)(its.Pan?.Points.Count ?? 0));
        foreach (var envelope in new[] { its.Volume, its.Pan })
        {
            to.Write((byte)(envelope?.Sustain ?? 0));
            to.Write((byte)(envelope?.Loop?.Start ?? 0));
            to.Write((byte)(envelope?.Loop?.End ?? 0));
        }
        foreach (var envelope in new[] { its.Volume, its.Pan })
            to.Write((byte)(envelope is null ? 0 : 1 | (envelope.Sustain is null ? 0 : 2) | (envelope.Loop is null ? 0 : 4)));
        to.Write([its.VibratoType, its.VibratoSweep, its.VibratoDepth, its.VibratoRate]);
        to.Write((ushort)its.FadeOut);
        to.Write(new byte[22]);
        foreach (var s in its.Samples)
        {
            to.Write(s.Pcm.Length * 2);
            to.Write(s.Loop == XmLoop.None ? 0 : s.LoopStart * 2);
            to.Write(s.Loop == XmLoop.None ? 0 : (s.LoopEnd - s.LoopStart) * 2);
            to.Write(s.Volume);
            to.Write(s.FineTune);
            to.Write((byte)((int)s.Loop | 0x10));
            to.Write(s.Pan);
            to.Write(s.RelativeNote);
            to.Write((byte)0);
            Text(to, s.Name, 22);
        }
        foreach (var s in its.Samples)
        {
            short last = 0;
            foreach (var value in s.Pcm)
            {
                to.Write((short)(value - last));
                last = value;
            }
        }
    }

    private static void Text(BinaryWriter to, string text, int length)
    {
        var bytes = new byte[length];
        Encoding.ASCII.GetBytes(text.Length > length ? text[..length] : text, bytes);
        to.Write(bytes);
    }

    /// <summary>Reads one. A file that isn't one, or that's cut short, is an <see cref="InvalidDataException"/> that says so in an author's words.</summary>
    public static XmFile Read(byte[] file)
    {
        if (!Is(file))
            throw new InvalidDataException("It isn't an XM module.");
        try
        {
            return ReadWhole(file);
        }
        catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException or OverflowException)
        {
            throw new InvalidDataException("It's cut short, or it isn't as an XM module is. Open it in OpenMPT and save it again.", e);
        }
    }

    private static XmFile ReadWhole(byte[] file)
    {
        int U8(int at) => file[at];
        int U16(int at) => BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(at));
        int U32(int at) => checked((int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(at)));
        string Name(int at, int length) => Encoding.Latin1.GetString(file, at, length).Split('\0')[0].Trim();

        if (U16(58) != 0x0104)
            throw new InvalidDataException("It's an early kind of XM module. Open it in OpenMPT and save it again.");
        var (channels, patternCount, instrumentCount) = (U16(68), U16(70), U16(72));
        var orders = file.AsSpan(80, Math.Min(U16(64), 256)).ToArray();
        if (channels is < 1 or > 32)
            throw new InvalidDataException($"It has {channels} channels, and the game plays 32 at most.");

        var at = 60 + U32(60);
        var patterns = new List<XmCell[][]>();
        for (var p = 0; p < patternCount; p++)
        {
            var (rows, size) = (U16(at + 5), U16(at + 7));
            at += U32(at);
            var end = at + size;
            var pattern = new XmCell[rows][];
            for (var r = 0; r < rows; r++)
            {
                pattern[r] = new XmCell[channels];
                for (var c = 0; c < channels && size > 0; c++)
                {
                    var mask = U8(at);
                    if ((mask & 0x80) != 0)
                        at++;
                    else
                        mask = 0x1F;
                    byte Field(int bit) => (mask & bit) != 0 ? file[at++] : (byte)0;
                    pattern[r][c] = new XmCell(Field(1), Field(2), Field(4), Field(8), Field(16));
                }
            }
            at = end;
            patterns.Add(pattern);
        }

        var instruments = new List<XmInstrument>();
        for (var i = 0; i < instrumentCount; i++)
        {
            var (head, name, count) = (at, Name(at + 4, 22), U16(at + 27));
            at += U32(head);
            if (count == 0)
            {
                instruments.Add(new XmInstrument(name, []));
                continue;
            }
            var headerSize = U32(head + 29);
            XmEnvelope? Envelope(int points, int number, int marks, int type)
            {
                if ((U8(head + type) & 1) == 0 || U8(head + number) == 0)
                    return null;
                var n = Math.Min(U8(head + number), MostPoints);
                int Mark(int m) => Math.Min(U8(head + marks + m), n - 1);
                return new XmEnvelope([.. Enumerable.Range(0, n).Select(k => (U16(head + points + k * 4), U16(head + points + k * 4 + 2)))],
                    (U8(head + type) & 2) != 0 ? Mark(0) : null, (U8(head + type) & 4) != 0 ? (Mark(1), Mark(2)) : null);
            }
            var volume = Envelope(129, 225, 227, 233);
            var pan = Envelope(177, 226, 230, 234);
            var headers = at;
            at += count * headerSize;
            var samples = new List<XmSample>();
            for (var s = 0; s < count; s++)
            {
                var h = headers + s * headerSize;
                var (length, start, loops, type) = (U32(h), U32(h + 4), U32(h + 8), U8(h + 14));
                var called = Name(h + 18, 22);
                if (U8(h + 17) == 0xAD && (type & 0x10) == 0)
                    throw new InvalidDataException($"Its sample \"{called}\" is squeezed (ADPCM). Save it without compression.");
                if ((type & 0x20) != 0)
                    throw new InvalidDataException($"Its sample \"{called}\" is stereo, and the game's instruments are mono. Make it mono in the sample editor.");
                var wide = (type & 0x10) != 0 ? 2 : 1;
                var pcm = new short[length / wide];
                var last = 0;
                for (var k = 0; k < pcm.Length; k++)
                {
                    last += wide == 2 ? U16(at + k * 2) : U8(at + k);
                    pcm[k] = wide == 2 ? (short)last : (short)((sbyte)last << 8);
                }
                at += length;
                var loop = (type & 3) is var kind && kind is 0 or 3 || loops / wide == 0 ? XmLoop.None : (XmLoop)kind;
                samples.Add(new XmSample(called, pcm, loop, start / wide, Math.Min((start + loops) / wide, pcm.Length), (byte)Math.Min(U8(h + 12), 64), file[h + 15], (sbyte)file[h + 13], (sbyte)file[h + 16]));
            }
            instruments.Add(new XmInstrument(name, samples, volume, pan, U16(head + 239), file.AsSpan(head + 33, 96).ToArray(), file[head + 235], file[head + 236], file[head + 237], file[head + 238]));
        }
        return new XmFile(Name(17, 20), channels, orders, U16(66), patterns, instruments, U16(76), U16(78), (U16(74) & 1) != 0);
    }
}
