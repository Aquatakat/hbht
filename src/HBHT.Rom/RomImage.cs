using System.Security.Cryptography;

namespace HBHT.Rom;

/// <summary>
/// Thrown for a ROM that is a valid N64 image but neither a version in <see cref="RomVersions"/> nor an edit of one the importer
/// can follow (<see cref="RomEdits"/>).
/// </summary>
/// <param name="reason">Why, if it's an edit of a known version that can't be followed.</param>
public sealed class UnsupportedRomException(string sha1, RomHeader header, string? reason = null)
    : Exception($"Unsupported ROM (SHA-1 {sha1}, name \"{header.Name}\", code \"{header.GameCode}\", revision {header.Revision}). " +
                (reason ?? $"Supported: {string.Join(", ", RomVersions.All.Select(v => v.Name))}, and edits of them."))
{
    public string Sha1 { get; } = sha1;
    public RomHeader Header { get; } = header;

    /// <summary>Why the ROM can't be read, if it's an edit of a known version (<see cref="RomEdits"/>), or null.</summary>
    public string? Reason { get; } = reason;
}

/// <summary>
/// An identified ROM, normalised to big-endian (roadmap 0.2, ADR 0007): a version HBHT knows, by its SHA-1, or an edit of one, a
/// ROM hack, with what it changes (<see cref="Edits"/>).
/// </summary>
public sealed class RomImage
{
    private readonly byte[] _data;

    private RomImage(byte[] data, RomByteOrder originalOrder, string sha1, RomHeader header, RomVersion version, RomLayout layout, RomEdits? edits)
    {
        _data = data;
        OriginalByteOrder = originalOrder;
        Sha1 = sha1;
        Header = header;
        Version = version;
        Layout = layout;
        Edits = edits;
    }

    /// <summary>The whole image, big-endian.</summary>
    public ReadOnlySpan<byte> Data => _data;

    public RomByteOrder OriginalByteOrder { get; }
    public string Sha1 { get; }
    public RomHeader Header { get; }

    /// <summary>The version, or for an edited ROM the version it was made from.</summary>
    public RomVersion Version { get; }

    /// <summary>Where things are: the version's layout, but for an edited ROM's Borg archive, which is where its boot code says.</summary>
    public RomLayout Layout { get; }

    /// <summary>
    /// What an edited ROM changes from <see cref="Version"/>, or null for the version itself, or for an edit of nothing the importer
    /// reads, which imports as the version does.
    /// </summary>
    public RomEdits? Edits { get; }

    /// <summary>The version's name, with ", edited" for an edited ROM.</summary>
    public string VersionName => Edits is null ? Version.Name : Version.Name + ", edited";

    public static RomImage Load(string path) => FromBytes(File.ReadAllBytes(path));

    /// <summary>
    /// Identifies a ROM dump in any byte order. <paramref name="data"/> is normalised to
    /// big-endian in place and owned by the returned image.
    /// </summary>
    /// <exception cref="InvalidDataException">Not an N64 ROM.</exception>
    /// <exception cref="UnsupportedRomException">An N64 ROM, but neither a known version nor an edit of one it can follow.</exception>
    public static RomImage FromBytes(byte[] data)
    {
        var order = RomByteOrders.Detect(data);
        RomByteOrders.Swap(data, order);

        var header = RomHeader.Parse(data);
        var sha1 = Convert.ToHexStringLower(SHA1.HashData(data));
        if (RomVersions.FindBySha1(sha1) is { } version)
            return new RomImage(data, order, sha1, header, version, version.Layout, null);
        var (based, layout, edits) = RomEdits.Identify(data, sha1, header) ?? throw new UnsupportedRomException(sha1, header);
        // An edit of nothing the importer reads, such as the header's name or checksums, imports as the version.
        return new RomImage(data, order, sha1, header, based, layout, edits.Parts.Count == 0 ? null : edits);
    }

    /// <summary>A bounds-checked view of <paramref name="range"/>.</summary>
    public ReadOnlySpan<byte> Slice(RomRange range) => Slice(range.Offset, range.Length);

    public ReadOnlySpan<byte> Slice(int offset, int length)
    {
        if (offset < 0 || length < 0 || offset > _data.Length - length)
            throw new InvalidDataException($"Range 0x{offset:X}+0x{length:X} is outside the {_data.Length:X}-byte ROM.");
        return _data.AsSpan(offset, length);
    }

    /// <summary>The bytes of a table in the code segment, or an error if this version doesn't locate it.</summary>
    public ReadOnlySpan<byte> Table(CodeTable table) => Slice(Locate(Layout.CodeTables, table, "table"));

    /// <summary>The bytes of a table in the DB block, or an error if this version doesn't locate it.</summary>
    public ReadOnlySpan<byte> Table(DbTable table) => Slice(Locate(Layout.DbTables, table, "table"));

    /// <summary>The bytes of a string table's block, or an error if this version doesn't locate it.</summary>
    public ReadOnlySpan<byte> Table(RomStringTable table) => Slice(Locate(Layout.StringTables, table, "string table"));

    private RomRange Locate<T>(IReadOnlyDictionary<T, RomRange> tables, T table, string kind) where T : notnull =>
        tables.TryGetValue(table, out var range)
            ? range
            : throw new NotSupportedException($"{Version.Name} has no verified location for the {table} {kind}.");
}
