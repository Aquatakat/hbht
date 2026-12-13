using System.Buffers.Binary;
using System.Security.Cryptography;

namespace HBHT.Rom;

/// <summary>
/// What an edited ROM, a ROM hack, changes from the version it was made from (docs/formats/rom.md#edited-roms, ADR 0007): the
/// parts of the ROM the importer reads whose bytes aren't the version's (<see cref="RomParts"/>).
/// </summary>
/// <param name="Parts">The parts that differ, in <see cref="RomParts"/>'s order.</param>
/// <param name="Borgs">How many Borgs its <c>Borg_List</c> lists.</param>
/// <param name="BaseBorgs">How many the version's lists.</param>
/// <param name="ArchiveMoved">Its boot code puts <c>Borg_List</c> or the archive somewhere other than the version does.</param>
public sealed record RomEdits(IReadOnlyList<string> Parts, int Borgs, int BaseBorgs, bool ArchiveMoved)
{
    /// <summary>It changes the game's code, outside the tables the importer reads, which HBHT doesn't run.</summary>
    public bool ChangesCode => Parts.Contains(RomParts.Code);

    /// <summary>What it changes, worded for the player: one sentence a part, the code's warning first.</summary>
    public IEnumerable<string> Describe()
    {
        if (ChangesCode)
            yield return "It changes the game's code, which HBHT doesn't run: what those changes do (to the rules, the AI, the menus) won't carry over.";
        if (Parts.Contains(RomParts.Borgs))
        {
            var count = Borgs == BaseBorgs ? $"{Borgs} Borgs, as the original has"
                : Borgs > BaseBorgs ? $"{Borgs} Borgs, {Borgs - BaseBorgs} more than the original"
                : $"{Borgs} Borgs, {BaseBorgs - Borgs} fewer than the original";
            yield return $"It changes the art, maps, sound or scripts in the Borg archive ({count}{(ArchiveMoved ? ", in a moved archive" : "")}).";
        }
        if (Parts.Contains(RomParts.MapChunkLists))
            yield return "It changes the map sets' chunk lists.";
        foreach (var (prefix, what) in new[] { (RomParts.DbPrefix, "database"), (RomParts.StringsPrefix, "string"), (RomParts.CodeTablePrefix, "code's") })
        {
            var names = Parts.Where(p => p.StartsWith(prefix, StringComparison.Ordinal)).Select(p => p[prefix.Length..]).ToList();
            if (names.Count > 0)
                yield return $"It changes the {what} {(names.Count == 1 ? "table" : "tables")} {List(names)}.";
        }
    }

    private static string List(IReadOnlyList<string> names) =>
        names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];

    /// <summary>
    /// The version <paramref name="rom"/> was made from, where its archive is and what it changes, or null if it isn't an edit of
    /// a version HBHT knows: the version whose boot code loads the Borg archive where the ROM's does (<see cref="RomLayout.BorgLoader"/>),
    /// with a <c>Borg_List</c> that reads at the address it gives, and of those the one it changes least.
    /// </summary>
    /// <exception cref="UnsupportedRomException">
    /// It's an edit of a version HBHT knows, but its code reads the ROM past the Borg archive where the version's doesn't
    /// (<see cref="RomParts.ReferencesHash"/>): it moves or resizes the DB block's tables, which the importer can't follow.
    /// </exception>
    internal static (RomVersion Version, RomLayout Layout, RomEdits Edits)? Identify(ReadOnlySpan<byte> rom, string sha1, RomHeader header)
    {
        (RomVersion Version, RomLayout Layout, RomEdits Edits)? best = null;
        foreach (var version in RomVersions.All)
        {
            if (RomFingerprints.Of(version.Id) is not { } known
                || ReadBorgLoader(rom, version.Layout) is not var (list, archive)
                || CountBorgs(rom, list, archive) is not { } count)
                continue;
            var layout = version.Layout with { BorgList = list, BorgArchive = archive };
            var parts = RomParts.Hash(rom, layout, version.Layout).Where(p => known.Parts[p.Key] != p.Value).Select(p => p.Key).ToList();
            var moved = list != version.Layout.BorgList || archive != version.Layout.BorgArchive;
            if (best is null || parts.Count < best.Value.Edits.Parts.Count)
                best = (version, layout, new RomEdits(parts, count, known.Borgs, moved));
        }
        if (best is { } found && RomParts.ReferencesHash(rom, found.Version.Layout) != RomFingerprints.Of(found.Version.Id)!.References)
            throw new UnsupportedRomException(sha1, header,
                $"It's an edit of {found.Version.Name} whose code reads the ROM past the Borg archive where {found.Version.Name}'s doesn't: " +
                "it moves or resizes the database's tables, which HBHT can't follow yet.");
        return best;
    }

    /// <summary>The ROM offsets of <c>Borg_List</c> and the archive that the boot code at <see cref="RomLayout.BorgLoader"/> loads, or null if it isn't the loader.</summary>
    internal static (int List, int Archive)? ReadBorgLoader(ReadOnlySpan<byte> rom, RomLayout layout)
    {
        var at = layout.BorgLoader;
        if (at < 0 || at + 20 > rom.Length)
            return null;
        Span<uint> word = stackalloc uint[5];
        for (var i = 0; i < 5; i++)
            word[i] = BinaryPrimitives.ReadUInt32BigEndian(rom[(at + 4 * i)..]);
        // lui $a0; addiu $a0, $a0; lui $a1; jal; addiu $a1, $a1.
        if (word[0] >> 16 != 0x3C04 || word[1] >> 16 != 0x2484 || word[2] >> 16 != 0x3C05 || word[3] >> 26 != 0x03 || word[4] >> 16 != 0x24A5)
            return null;
        var (list, archive) = (Offset(word[0], word[1]), Offset(word[2], word[4]));
        return list >= 0 && list < rom.Length && archive >= 0 && archive < rom.Length ? ((int)list, (int)archive) : null;

        static long Offset(uint hi, uint lo) => ((long)(hi & 0xFFFF) << 16) + (short)(lo & 0xFFFF) - RomParts.CartBase;
    }

    /// <summary>How many Borgs the <c>Borg_List</c> at <paramref name="list"/> lists, or null if it doesn't read as one.</summary>
    private static int? CountBorgs(ReadOnlySpan<byte> rom, int list, int archive)
    {
        if (list + 8 > rom.Length)
            return null;
        var count = BinaryPrimitives.ReadInt32BigEndian(rom[list..]);
        if (count <= 0 || count > (rom.Length - list - 8) / 16)
            return null;
        for (var i = 0; i < count; i++)
        {
            var entry = rom.Slice(list + 8 + 16 * i, 16);
            var (type, compression) = (BinaryPrimitives.ReadInt16BigEndian(entry), BinaryPrimitives.ReadInt16BigEndian(entry[2..]));
            var (size, offset) = (BinaryPrimitives.ReadInt32BigEndian(entry[4..]), BinaryPrimitives.ReadInt32BigEndian(entry[12..]));
            if (type is < 0 or > 14 || compression is < 0 or > 2 || size < 0 || offset < 0 || (long)archive + offset + size > rom.Length)
                return null;
        }
        return count;
    }
}

/// <summary>
/// The parts of a ROM the importer reads, each hashed, by which <see cref="RomEdits"/> tells what an edited ROM changes: the code
/// segment outside its tables, the Borg archive with its list, the map sets' chunk lists, and each table of the code segment and
/// the DB block. <see cref="RomFingerprints"/> holds each version's.
/// </summary>
public static class RomParts
{
    public const string Code = "code", Borgs = "borgs", MapChunkLists = "mapsets";
    public const string CodeTablePrefix = "code/", DbPrefix = "db/", StringsPrefix = "strings/";

    /// <summary>Where the cartridge's ROM is in the CPU's address space, through the uncached segment the code reads it by.</summary>
    internal const long CartBase = 0xB0000000;

    /// <summary>Where the code segment starts. It ends at the version's Borg archive.</summary>
    internal const int CodeStart = 0x1000;

    /// <summary>
    /// Each part's hash, in order: the first 8 bytes of the SHA-256 of its bytes, in hex. <paramref name="layout"/> is where the
    /// ROM has things; <paramref name="version"/>, the version's own layout, bounds the code segment.
    /// </summary>
    public static IEnumerable<KeyValuePair<string, string>> Hash(ReadOnlySpan<byte> rom, RomLayout layout, RomLayout version)
    {
        var result = new List<KeyValuePair<string, string>>();
        var lists = ChunkListsLength(rom, layout.MapChunkLists);

        // The code, but for its tables, which are parts of their own, and the Borg loader's addresses, which an archive that
        // moved changes.
        var code = rom[CodeStart..version.BorgArchive].ToArray();
        void Blank(int offset, int length)
        {
            var start = Math.Clamp(offset - CodeStart, 0, code.Length);
            code.AsSpan(start, Math.Clamp(offset - CodeStart + length, 0, code.Length) - start).Clear();
        }
        foreach (var range in layout.CodeTables.Values)
            Blank(range.Offset, range.Length);
        Blank(layout.MapChunkLists, lists);
        foreach (var word in new[] { 0, 1, 2, 4 })
            Blank(layout.BorgLoader + 4 * word + 2, 2);
        result.Add(new(Code, Of(code)));

        using (var borgs = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            var count = BinaryPrimitives.ReadInt32BigEndian(rom[layout.BorgList..]);
            borgs.AppendData(rom.Slice(layout.BorgList, 8 + 16 * count));
            for (var i = 0; i < count; i++)
            {
                var entry = rom.Slice(layout.BorgList + 8 + 16 * i, 16);
                borgs.AppendData(rom.Slice(layout.BorgArchive + BinaryPrimitives.ReadInt32BigEndian(entry[12..]), BinaryPrimitives.ReadInt32BigEndian(entry[4..])));
            }
            result.Add(new(Borgs, Convert.ToHexStringLower(borgs.GetHashAndReset().AsSpan(0, 8))));
        }

        result.Add(new(MapChunkLists, Of(rom.Slice(layout.MapChunkLists, lists))));
        foreach (var table in Enum.GetValues<CodeTable>().Where(layout.CodeTables.ContainsKey))
            result.Add(new(CodeTablePrefix + table, Of(rom.Slice(layout.CodeTables[table].Offset, layout.CodeTables[table].Length))));
        foreach (var table in Enum.GetValues<DbTable>().Where(layout.DbTables.ContainsKey))
            result.Add(new(DbPrefix + table, Of(rom.Slice(layout.DbTables[table].Offset, layout.DbTables[table].Length))));
        foreach (var table in Enum.GetValues<RomStringTable>().Where(layout.StringTables.ContainsKey))
            result.Add(new(StringsPrefix + table, Of(rom.Slice(layout.StringTables[table].Offset, layout.StringTables[table].Length))));
        return result;
    }

    private static string Of(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes).AsSpan(0, 8));

    /// <summary>How many bytes the map sets' chunk lists take, each ending with an all-zero 12-byte entry (<see cref="Maps.MapChunks"/>).</summary>
    private static int ChunkListsLength(ReadOnlySpan<byte> rom, int start)
    {
        var offset = start;
        for (var set = 0; set < Enum.GetValues<Maps.MapSet>().Length; set++)
        {
            while (offset + 12 <= rom.Length && rom.Slice(offset, 12).ContainsAnyExcept((byte)0))
                offset += 12;
            offset += 12;
        }
        return Math.Min(offset, rom.Length) - start;
    }

    /// <summary>
    /// The hash of every cart address the code segment builds past the version's Borg archive (a <c>lui</c> and the <c>addiu</c>
    /// or <c>ori</c> that completes it) with where it's built, but the Borg loader's. The code reaches each table of the DB block
    /// by its start and end, so an edited ROM that moves or resizes one changes this; the rest are the library's, past the ROM.
    /// </summary>
    public static string ReferencesHash(ReadOnlySpan<byte> rom, RomLayout version)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> pair = stackalloc byte[12];
        foreach (var (site, offset) in CartAddresses(rom, version.BorgArchive))
        {
            if (offset < version.BorgArchive || site == version.BorgLoader || site == version.BorgLoader + 8)
                continue;
            BinaryPrimitives.WriteInt32BigEndian(pair, site);
            BinaryPrimitives.WriteInt64BigEndian(pair[4..], offset);
            hash.AppendData(pair);
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset().AsSpan(0, 8));
    }

    /// <summary>The cart addresses the code segment builds, as ROM offsets, with the offset of the <c>lui</c> that starts each.</summary>
    internal static IEnumerable<(int Site, long Offset)> CartAddresses(ReadOnlySpan<byte> rom, int codeEnd)
    {
        var found = new List<(int, long)>();
        codeEnd = Math.Min(codeEnd, rom.Length);
        for (var i = CodeStart; i + 4 <= codeEnd; i += 4)
        {
            var lui = BinaryPrimitives.ReadUInt32BigEndian(rom[i..]);
            if (lui >> 26 != 0x0F || (lui & 0xFFFF) is < 0xB000 or > 0xB3FF)
                continue;
            var register = (lui >> 16) & 31;
            for (var j = i + 4; j < Math.Min(codeEnd, i + 64); j += 4)
            {
                var next = BinaryPrimitives.ReadUInt32BigEndian(rom[j..]);
                var (op, source) = (next >> 26, (next >> 21) & 31);
                if (source != register || op is not (0x08 or 0x09 or 0x0D))
                    continue;
                long value = op == 0x0D ? (lui & 0xFFFF) << 16 | (next & 0xFFFF) : ((lui & 0xFFFF) << 16) + (short)(next & 0xFFFF);
                found.Add((i, value - CartBase));
            }
        }
        return found;
    }
}
