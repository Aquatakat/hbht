using System.Buffers.Binary;

namespace HBHT.Plugins.Assets;

/// <summary>What a PNG asset's header says, read without decoding it.</summary>
public static class PngHeader
{
    /// <summary>A PNG's width and height in pixels, from its header, or null if it isn't a PNG.</summary>
    public static (int Width, int Height)? Size(string path)
    {
        Span<byte> header = stackalloc byte[24];
        using var file = File.OpenRead(path);
        return file.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length ? null : Size(header);
    }

    /// <summary>As <see cref="Size(string)"/>, of a PNG's bytes, or of its first 24.</summary>
    public static (int Width, int Height)? Size(ReadOnlySpan<byte> header)
    {
        if (header.Length < 24 || header[12..16].SequenceCompareTo("IHDR"u8) != 0)
            return null;
        return (BinaryPrimitives.ReadInt32BigEndian(header[16..]), BinaryPrimitives.ReadInt32BigEndian(header[20..]));
    }
}
