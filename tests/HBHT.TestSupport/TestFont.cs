using System.Buffers.Binary;
using System.Text;

namespace HBHT.TestSupport;

/// <summary>
/// A small TTF made by the tests, whose glyphs are empty: 1,000 units to its size, 800 above the line and 200 under it. Each character has a glyph of its own, as wide as it's said to be.
/// </summary>
public static class TestFont
{
    /// <param name="widths">The characters, in order, each with its glyph's width in units.</param>
    /// <param name="format">The kind of table that says which glyph a character is: 4, 6, 12, 0, or 3 for a font of signs, its characters from F000.</param>
    /// <param name="tables">Tables in place of its own, or besides them; one of null is left out.</param>
    public static byte[] Make(IReadOnlyList<(char Character, int Width)> widths, int format = 4, params (string Tag, byte[]? Table)[] tables)
    {
        var all = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["head"] = Bytes([0, 1, 0, 0, 0, 0, 0x5F0F, 0x3CF5, 0, 1000, .. new int[17]]),
            ["hhea"] = Bytes([0, 1, 800, -200, 0, .. new int[12], widths.Count + 1]),
            ["maxp"] = Bytes([1, 0, widths.Count + 1, .. new int[13]]),
            ["hmtx"] = Bytes([500, 0, .. widths.SelectMany(w => (int[])[w.Width, 0])]),
            ["cmap"] = Characters([.. widths.Select(w => w.Character)], format),
            ["loca"] = new byte[(widths.Count + 2) * 2],
            ["glyf"] = new byte[4],
        };
        foreach (var (tag, table) in tables)
        {
            if (table is null)
                all.Remove(tag);
            else
                all[tag] = table;
        }
        var file = new List<byte>([0, 1, 0, 0, .. Bytes(all.Count, 0, 0, 0)]);
        var at = 12 + all.Count * 16;
        foreach (var (tag, table) in all)
        {
            file.AddRange([.. Encoding.ASCII.GetBytes(tag), .. Long(0), .. Long(at), .. Long(table.Length)]);
            at += table.Length + 3 & ~3;
        }
        foreach (var table in all.Values)
            file.AddRange([.. table, .. new byte[(4 - table.Length % 4) % 4]]);
        return [.. file];
    }

    /// <summary>Numbers of two bytes each, the larger first, as a font has them.</summary>
    public static byte[] Bytes(params int[] numbers) => [.. numbers.SelectMany(n => (byte[])[(byte)(n >> 8), (byte)n])];

    /// <summary>A number of four.</summary>
    public static byte[] Long(long number)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)number);
        return bytes;
    }

    // The characters' glyphs are from 1 up, as 0 is for one that a font hasn't got.
    private static byte[] Characters(char[] of, int format)
    {
        var (platform, encoding) = format switch { 12 => (3, 10), 0 => (1, 0), 3 => (3, 0), _ => (3, 1) };
        byte[] table;
        switch (format)
        {
            case 0:
                var glyphs = new byte[256];
                for (var i = 0; i < of.Length; i++)
                    glyphs[of[i]] = (byte)(i + 1);
                table = [.. Bytes(0, 262, 0), .. glyphs];
                break;
            case 6:
                table = Bytes([6, 0, 0, of[0], of[^1] - of[0] + 1, .. Enumerable.Range(of[0], of[^1] - of[0] + 1).Select(c => Array.IndexOf(of, (char)c) + 1)]);
                break;
            case 12:
                table = [.. Bytes(12, 0), .. Long(16 + of.Length * 12), .. Long(0), .. Long(of.Length), .. of.SelectMany((c, i) => (byte[])[.. Long(c), .. Long(c), .. Long(i + 1)])];
                break;
            default:
                // A segment for each character, and the last that every font has.
                var codes = of.Select(c => format == 3 ? c + 0xF000 : c).ToArray();
                table = Bytes([4, 0, 0, (of.Length + 1) * 2, 0, 0, 0, .. codes, 0xFFFF, 0, .. codes, 0xFFFF, .. codes.Select((c, i) => i + 1 - c), 1, .. new int[of.Length + 1]]);
                break;
        }
        return [.. Bytes(0, 1, platform, encoding), .. Long(12), .. table];
    }
}
