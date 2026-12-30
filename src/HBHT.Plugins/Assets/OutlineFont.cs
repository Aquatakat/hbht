using System.Buffers.Binary;
using System.Collections.Concurrent;

namespace HBHT.Plugins.Assets;

/// <summary>
/// What a TTF's or an OTF's bytes say of its characters: which glyph each draws, how wide it is and how far it goes above and below its line, without Godot, so
/// that text is measured alike everywhere (docs/formats/text.md#a-font-from-a-ttf-or-an-otf). The outlines themselves are left to what draws them.
/// </summary>
/// <remarks>
/// The file is anyone's. Every place in it is checked before it's read, nothing in it says how much is set aside or how long is spent, and one that isn't as
/// it should be is an <see cref="InvalidDataException"/> in words for its author.
/// </remarks>
public sealed class OutlineFont
{
    private const string CutShort = "The font is damaged, or was cut short. Export or download it again.";

    private static readonly ConcurrentDictionary<(string Path, long Size, DateTime Written), OutlineFont?> Read = [];

    // By character: its glyph, or 0, which is every font's glyph for what it hasn't got.
    private readonly ushort[] _glyphs = new ushort[char.MaxValue + 1];
    private readonly ushort[] _widths;

    private OutlineFont(ReadOnlySpan<byte> file)
    {
        var tables = Tables(file);
        var head = tables.Need(file, "head");
        if (U32(head, 12) != 0x5F0F3CF5)
            throw new InvalidDataException(CutShort);
        Em = U16(head, 18);
        if (Em is < 16 or > 16384)
            throw new InvalidDataException(CutShort);
        Glyphs = U16(tables.Need(file, "maxp"), 4);
        if (Glyphs == 0)
            throw new InvalidDataException("There's nothing in the font: it has no glyphs.");
        if (!tables.Has("CFF ") && !tables.Has("CFF2") && !(tables.Has("glyf") && tables.Has("loca")))
            throw new InvalidDataException("The font has no outlines, only pictures of its characters. Save it as a TTF or an OTF with outlines, or bring the picture in and make a font with a sheet.");

        var hhea = tables.Need(file, "hhea");
        (Ascent, Descent) = (I16(hhea, 4), -I16(hhea, 6));
        // Some leave these out, and say it only for Windows.
        if (Ascent + Descent <= 0 && tables.Has("OS/2") && tables.Need(file, "OS/2") is { Length: >= 78 } os)
            (Ascent, Descent) = (U16(os, 74), U16(os, 76));
        if (Ascent + Descent <= 0)
            (Ascent, Descent) = (Em * 4 / 5, Em / 5);

        // The last of the widths is that of every glyph after it.
        var hmtx = tables.Need(file, "hmtx");
        var measured = Math.Min((int)U16(hhea, 34), Glyphs);
        if (measured == 0)
            throw new InvalidDataException(CutShort);
        _widths = new ushort[measured];
        for (var i = 0; i < measured; i++)
            _widths[i] = U16(hmtx, i * 4);

        Map(tables.Need(file, "cmap"));
        IsVariable = tables.Has("fvar");
        // Bit 1 alone: may not be embedded, whatever else it may be.
        IsRestricted = tables.Has("OS/2") && tables.Need(file, "OS/2") is { Length: >= 10 } rights && (U16(rights, 8) & 0xF) == 2;
    }

    /// <summary>How many of its own units the font's size is.</summary>
    public int Em { get; }

    /// <summary>How far it goes above the line its letters stand on, in its units.</summary>
    public int Ascent { get; }

    /// <summary>How far it goes below the line its letters stand on, in its units.</summary>
    public int Descent { get; }

    public int Glyphs { get; }

    /// <summary>Whether it's one of many weights or widths in a file, of which only the first is drawn.</summary>
    public bool IsVariable { get; }

    /// <summary>Whether the font says that it may not be put in what's given to others.</summary>
    public bool IsRestricted { get; }

    /// <summary>
    /// The glyph a character draws, or null where the font has none. Never a control character's: those from <c>\u007F</c> are the controller's buttons in the game's
    /// text, which some fonts have an empty box for.
    /// </summary>
    public int? GlyphOf(char c) => c < ' ' || c is >= '\u007F' and < '\u00A0' || char.IsSurrogate(c) || _glyphs[c] == 0 ? null : _glyphs[c];

    /// <summary>How far a glyph moves the pen, in the font's units. Nothing is as wide as eight letters but by a mistake.</summary>
    public int WidthOf(int glyph) => Math.Min((int)_widths[Math.Min(glyph, _widths.Length - 1)], Em * 8);

    /// <summary>What a file has, or an <see cref="InvalidDataException"/> that says why it can't be used.</summary>
    public static OutlineFont Parse(ReadOnlySpan<byte> file) => new(file);

    /// <summary>What a file on disk has, or null for one that can't be used. It's kept, by where the file is, its size and when it was written.</summary>
    public static OutlineFont? Load(string path)
    {
        try
        {
            var file = new FileInfo(path);
            var key = (path, file.Length, file.LastWriteTimeUtc);
            return Read.TryGetValue(key, out var known) ? known : Read[key] = file.Length > AssetCheck.MostBytes ? null : Parse(File.ReadAllBytes(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>The extension a font's file has by what's in it: an OTF's outlines are of another kind than a TTF's.</summary>
    public static string ExtensionFor(ReadOnlySpan<byte> file) => file.StartsWith("OTTO"u8) ? "otf" : "ttf";

    // ---- The characters ---------------------------------------------------------------------------------------------------

    private void Map(ReadOnlySpan<byte> cmap)
    {
        // The table of the most characters is taken, of those that are Unicode's or as good as.
        var (best, at) = (0, 0L);
        for (var i = 0; i < U16(cmap, 2); i++)
        {
            var (platform, encoding, offset) = (U16(cmap, 4 + i * 8), U16(cmap, 6 + i * 8), U32(cmap, 8 + i * 8));
            var format = U16(cmap, offset);
            var worth = (platform, encoding, format) switch
            {
                (3, 10, 12) or (0, _, 12) => 6,
                (3, 1, 4 or 6 or 12) => 5,
                (0, _, 4 or 6) => 4,
                // A font of signs has them from F000 up, for the characters from 0.
                (3, 0, 4) => 3,
                // The Mac's own, which is as Unicode is for a plain keyboard's.
                (1, 0, 0 or 6) => 2,
                _ => 0,
            };
            if (worth > best)
                (best, at) = (worth, offset);
        }
        if (best == 0)
            throw new InvalidDataException("The font doesn't say which character each of its glyphs is, in any way the game can read. Save it again in a font editor, with Unicode characters.");
        var table = cmap[(int)at..];
        switch (U16(table, 0))
        {
            case 0:
                for (var c = 0; c < 0x7F; c++)
                    Put(c, U8(table, 6 + c));
                break;
            case 4:
                Segments(table);
                break;
            case 6:
                var (first, count) = (U16(table, 6), U16(table, 8));
                for (var i = 0; i < count && (best != 2 || first + i < 0x7F); i++)
                    Put(first + i, U16(table, 10 + i * 2));
                break;
            default:
                Groups(table);
                break;
        }
        if (best == 3)
        {
            for (var c = 0; c < 0x100; c++)
            {
                if (_glyphs[c] == 0)
                    _glyphs[c] = _glyphs[0xF000 + c];
            }
        }
    }

    // Both kinds are in the characters' order. Whatever isn't is gone past, so that none is looked at twice, however many there say they are.
    private void Segments(ReadOnlySpan<byte> table)
    {
        int size = U16(table, 6) & ~1, next = 0;
        for (var i = 0; i < size; i += 2)
        {
            int end = U16(table, 14 + i), start = U16(table, 16 + size + i), delta = U16(table, 16 + size * 2 + i), offsetAt = 16 + size * 3 + i, offset = U16(table, offsetAt);
            for (var c = Math.Max(start, next); c <= end; c++)
            {
                var glyph = c;
                if (offset != 0)
                {
                    // The last of many fonts' goes past the end, for no character.
                    var at = offsetAt + offset + (c - start) * 2;
                    glyph = at + 2 <= table.Length ? U16(table, at) : 0;
                    if (glyph == 0)
                        continue;
                }
                Put(c, glyph + delta & 0xFFFF);
            }
            next = Math.Max(next, end + 1);
        }
    }

    private void Groups(ReadOnlySpan<byte> table)
    {
        long count = U32(table, 12), next = 0;
        for (var i = 0L; i < count && next <= char.MaxValue; i++)
        {
            long start = U32(table, 16 + i * 12), end = U32(table, 20 + i * 12), glyph = U32(table, 24 + i * 12);
            for (var c = Math.Max(start, next); c <= Math.Min(end, char.MaxValue); c++)
                Put((int)c, glyph + c - start);
            next = Math.Max(next, end + 1);
        }
    }

    private void Put(int character, long glyph)
    {
        if (character <= char.MaxValue && glyph < Glyphs)
            _glyphs[character] = (ushort)glyph;
    }

    // ---- The tables -------------------------------------------------------------------------------------------------------

    private readonly struct Directory(Dictionary<string, (int At, int Length)> tables)
    {
        public bool Has(string name) => tables.ContainsKey(name);

        public ReadOnlySpan<byte> Need(ReadOnlySpan<byte> file, string name) =>
            tables.TryGetValue(name, out var table) ? file.Slice(table.At, table.Length) : throw new InvalidDataException(CutShort);
    }

    private static Directory Tables(ReadOnlySpan<byte> file)
    {
        if (file.StartsWith("ttcf"u8))
            throw new InvalidDataException("It's a collection of several fonts in one file. Save the one you want as a TTF or an OTF of its own, in a font editor.");
        if (file.StartsWith("wOFF"u8) || file.StartsWith("wOF2"u8))
            throw new InvalidDataException("It's a font packed for web pages (WOFF). Get it as a TTF or an OTF: most that are given away are to be had as one.");
        if (!file.StartsWith((ReadOnlySpan<byte>)[0, 1, 0, 0]) && !file.StartsWith("OTTO"u8) && !file.StartsWith("true"u8))
            throw new InvalidDataException(file.Length == 0 ? "The file is empty." : "It isn't a TTF or an OTF.");
        var tables = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
        for (var i = 0; i < U16(file, 4); i++)
        {
            var entry = 12L + i * 16;
            long at = U32(file, entry + 8), length = U32(file, entry + 12);
            if (at + length > file.Length)
                throw new InvalidDataException(CutShort);
            tables.TryAdd(string.Create(4, U32(file, entry), static (name, tag) =>
            {
                for (var c = 0; c < 4; c++)
                    name[c] = (char)(tag >> (24 - c * 8) & 0xFF);
            }), ((int)at, (int)length));
        }
        return new Directory(tables);
    }

    private static byte U8(ReadOnlySpan<byte> of, long at) => At(of, at, 1)[0];

    private static ushort U16(ReadOnlySpan<byte> of, long at) => BinaryPrimitives.ReadUInt16BigEndian(At(of, at, 2));

    private static short I16(ReadOnlySpan<byte> of, long at) => BinaryPrimitives.ReadInt16BigEndian(At(of, at, 2));

    private static uint U32(ReadOnlySpan<byte> of, long at) => BinaryPrimitives.ReadUInt32BigEndian(At(of, at, 4));

    private static ReadOnlySpan<byte> At(ReadOnlySpan<byte> of, long at, int length) =>
        at >= 0 && at + length <= of.Length ? of.Slice((int)at, length) : throw new InvalidDataException(CutShort);
}
