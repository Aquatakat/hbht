using System.Buffers.Binary;
using System.IO.Compression;

namespace HBHT.Plugins.Assets;

/// <summary>What a PNG's or a JPEG's bytes say they are, and whether they can be drawn, without Godot (docs/systems/plugins.md#a-mods-assets).</summary>
public static class ImageHeader
{
    /// <summary>The longest side an image may have: every graphics card that runs the game takes it.</summary>
    public const int MostPixels = 4096;

    private static ReadOnlySpan<byte> PngSignature => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    public static bool IsPng(ReadOnlySpan<byte> file) => file.StartsWith(PngSignature);

    public static bool IsJpeg(ReadOnlySpan<byte> file) => file.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]);

    /// <summary>What a file that's no PNG seems to be, for saying so.</summary>
    public static string Kind(ReadOnlySpan<byte> file) => file.Length == 0 ? "empty"
        : IsPng(file) ? "a PNG"
        : IsJpeg(file) ? "a JPEG"
        : file.Length > 12 && file.StartsWith("RIFF"u8) && file[8..12].SequenceEqual("WEBP"u8) ? "a WebP"
        : file.StartsWith("GIF8"u8) ? "a GIF"
        : file.StartsWith("BM"u8) ? "a BMP"
        : file.StartsWith("8BPS"u8) ? "a Photoshop file"
        : file.StartsWith("DDS "u8) ? "a DDS"
        : file.StartsWith("glTF"u8) ? "a glTF model"
        : "something else";

    /// <summary>What keeps a PNG from being drawn, as a sentence, or null for nothing.</summary>
    public static string? PngProblem(ReadOnlySpan<byte> png)
    {
        if (!IsPng(png))
            return $"It isn't a PNG: it's {Kind(png)}. Save it as a PNG in an image editor.";
        int width = 0, height = 0, depth = 0, color = 0;
        bool interlaced = false, ended = false, palette = false;
        using var data = new MemoryStream();
        for (var at = PngSignature.Length; at < png.Length && !ended;)
        {
            if (at + 12 > png.Length || BinaryPrimitives.ReadInt32BigEndian(png[at..]) is var length && (length < 0 || length > png.Length - at - 12))
                return CutShort;
            var type = png.Slice(at + 4, 4);
            var chunk = png.Slice(at + 8, length);
            if (at == PngSignature.Length != type.SequenceEqual("IHDR"u8))
                return "The PNG is damaged. Save it again in an image editor.";
            if (type.SequenceEqual("IHDR"u8))
            {
                if (length < 13)
                    return CutShort;
                (width, height, depth, color, interlaced) = (BinaryPrimitives.ReadInt32BigEndian(chunk), BinaryPrimitives.ReadInt32BigEndian(chunk[4..]), chunk[8], chunk[9], chunk[12] != 0);
                if (SizeProblem(width, height) is { } size)
                    return size;
            }
            else if (type.SequenceEqual("PLTE"u8))
                palette = true;
            else if (type.SequenceEqual("IDAT"u8))
                data.Write(chunk);
            ended = type.SequenceEqual("IEND"u8);
            at += 12 + length;
        }
        var channels = color switch { 0 or 3 => 1, 2 => 3, 4 => 2, 6 => 4, _ => 0 };
        if (channels == 0 || depth is not (1 or 2 or 4 or 8 or 16) || color == 3 && !palette)
            return "The PNG is damaged. Save it again in an image editor.";
        if (!ended || data.Length == 0)
            return CutShort;
        // The pixels are all there. An interlaced one is in seven passes, each with its own rows, so it's only looked at whether it unpacks to at least the pixels.
        var row = (long)width * channels * depth;
        var wanted = interlaced ? row * height / 8 : ((row + 7) / 8 + 1) * height;
        data.Position = 0;
        try
        {
            using var zlib = new ZLibStream(data, CompressionMode.Decompress);
            var buffer = new byte[81920];
            var had = 0L;
            while (had < wanted && zlib.Read(buffer) is > 0 and var n)
                had += n;
            return had < wanted ? CutShort : null;
        }
        catch (InvalidDataException)
        {
            return "The PNG is damaged. Save it again in an image editor.";
        }
    }

    /// <summary>What keeps a model's PNG or JPEG from being drawn, or null for nothing.</summary>
    public static string? Problem(ReadOnlySpan<byte> image) => IsJpeg(image)
        ? JpegSize(image) is var (width, height) ? SizeProblem(width, height) : "The JPEG is damaged."
        : IsPng(image) ? PngProblem(image) : $"It's {Kind(image)}, and a model's images are PNGs or JPEGs.";

    private const string CutShort = "The PNG is cut short: it ends before its picture does. Save or copy it again.";

    private static string? SizeProblem(int width, int height) => width <= 0 || height <= 0 ? "It has no pixels."
        : width > MostPixels || height > MostPixels ? $"It's {width} × {height}, and an image may be {MostPixels} pixels a side at most: make it smaller." : null;

    /// <summary>A JPEG's width and height, from its first frame's header, or null if there's none.</summary>
    public static (int Width, int Height)? JpegSize(ReadOnlySpan<byte> jpeg)
    {
        for (var at = 2; at + 9 < jpeg.Length;)
        {
            if (jpeg[at] != 0xFF)
                return null;
            var marker = jpeg[at + 1];
            if (marker == 0xFF)
            {
                at++;
                continue;
            }
            // A start of frame, of whatever kind but the three markers among them that aren't.
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
                return (BinaryPrimitives.ReadUInt16BigEndian(jpeg[(at + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(jpeg[(at + 5)..]));
            if (marker == 0xDA)
                return null;
            at += 2 + BinaryPrimitives.ReadUInt16BigEndian(jpeg[(at + 2)..]);
        }
        return null;
    }
}
