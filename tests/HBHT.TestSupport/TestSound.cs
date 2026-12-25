using System.Buffers.Binary;

namespace HBHT.TestSupport;

/// <summary>Sounds made here, as a sound editor would save them: nothing in them is the game's, nor anybody's.</summary>
public static class TestSound
{
    /// <summary>A tone by the sample, half of full scale unless said.</summary>
    public static Func<int, int, double> Tone(double hertz, int rate, double loud = 0.5) => (frame, _) => loud * Math.Sin(2 * Math.PI * hertz * frame / rate);

    /// <summary>A WAV.</summary>
    /// <param name="sample">What each frame of each channel is, from −1 to 1.</param>
    /// <param name="bits">8, 16, 24 or 32 for whole numbers, or −32 or −64 for floating ones.</param>
    /// <param name="loop">Where a sampler has it loop, from the first sample to the one after the last, or null.</param>
    /// <param name="format">What it says its format is, or null for what it is.</param>
    public static byte[] Wav(int rate, int channels, int frames, Func<int, int, double> sample, int bits = 16, (int Start, int End)? loop = null, int? format = null)
    {
        var size = Math.Abs(bits) / 8;
        var data = new byte[frames * channels * size];
        for (var i = 0; i < frames * channels; i++)
        {
            var value = sample(i / channels, i % channels);
            var at = data.AsSpan(i * size);
            switch (bits)
            {
                case 8:
                    at[0] = (byte)Math.Clamp(Math.Round(value * 128) + 128, 0, 255);
                    break;
                case 16:
                    BinaryPrimitives.WriteInt16LittleEndian(at, (short)Math.Clamp(Math.Round(value * 32768), short.MinValue, short.MaxValue));
                    break;
                case 24:
                    var whole = (int)Math.Clamp(Math.Round(value * 8388608), -8388608, 8388607);
                    (at[0], at[1], at[2]) = ((byte)whole, (byte)(whole >> 8), (byte)(whole >> 16));
                    break;
                case 32:
                    BinaryPrimitives.WriteInt32LittleEndian(at, (int)Math.Clamp(Math.Round(value * 2147483648), int.MinValue, int.MaxValue));
                    break;
                case -32:
                    BinaryPrimitives.WriteSingleLittleEndian(at, (float)value);
                    break;
                default:
                    BinaryPrimitives.WriteDoubleLittleEndian(at, value);
                    break;
            }
        }
        var head = new byte[16];
        BinaryPrimitives.WriteUInt16LittleEndian(head, (ushort)(format ?? (bits < 0 ? 3 : 1)));
        BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(2), (ushort)channels);
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(4), rate);
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(8), rate * channels * size);
        BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(12), (ushort)(channels * size));
        BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(14), (ushort)Math.Abs(bits));
        byte[] body = [.. "WAVE"u8, .. Chunk("fmt "u8, head), .. Chunk("data"u8, data)];
        if (loop is var (start, end))
        {
            var sampler = new byte[60];
            BinaryPrimitives.WriteInt32LittleEndian(sampler.AsSpan(28), 1);
            BinaryPrimitives.WriteInt32LittleEndian(sampler.AsSpan(44), start);
            BinaryPrimitives.WriteInt32LittleEndian(sampler.AsSpan(48), end - 1);
            body = [.. body, .. Chunk("smpl"u8, sampler)];
        }
        return Chunk("RIFF"u8, body);
    }

    private static byte[] Chunk(ReadOnlySpan<byte> name, byte[] body)
    {
        var size = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(size, body.Length);
        return [.. name, .. size, .. body, .. new byte[body.Length & 1]];
    }

    /// <summary>An OGG that <c>Sounds/make.sh</c> made, and says what it is: <c>sides</c>, <c>loop</c>, <c>sweep</c> or <c>opus</c>.</summary>
    public static byte[] Ogg(string name)
    {
        using var file = typeof(TestSound).Assembly.GetManifestResourceStream($"{name}.ogg")!;
        var all = new byte[file.Length];
        file.ReadExactly(all);
        return all;
    }

    /// <summary>How strong a tone is in some samples, from 0 to 1 of full scale: what's of that pitch alone (Goertzel's way).</summary>
    public static double Strength(IReadOnlyList<double> samples, double hertz, int rate)
    {
        var (re, im) = (0.0, 0.0);
        for (var i = 0; i < samples.Count; i++)
        {
            var (sin, cos) = Math.SinCos(2 * Math.PI * hertz * i / rate);
            // By a window, so that what's of another pitch doesn't run over.
            var by = 1 - Math.Cos(2 * Math.PI * i / samples.Count);
            (re, im) = (re + samples[i] * cos * by, im + samples[i] * sin * by);
        }
        return 2 * Math.Sqrt(re * re + im * im) / samples.Count;
    }
}
