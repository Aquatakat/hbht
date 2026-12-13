using System.Buffers.Binary;
using System.Text;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Borg;
using HBHT.Rom.Db;
using HBHT.Rom.Import;

namespace HBHT.Rom.Tests;

/// <summary>
/// Edited ROMs, ROM hacks (docs/formats/rom.md#edited-roms, <see cref="RomEdits"/>): read as the version they were made from, with
/// the parts they change, an archive moved to add Borgs followed, and one whose code moves the DB block's tables refused.
/// </summary>
public class RomEditsTests
{
    /// <summary>Aidyn Plus (December 2023) and Action Edition (February 2026), the two the user brought, if they're beside the ROMs.</summary>
    private const string AidynPlus = "d57f9459a77c66490ff09b3d9d97545c7a65fad2", ActionEdition = "4bbb9fcd0f3124b145b8b54e7be927baae4e262e";

    /// <summary>The fingerprints are the versions' own, and when a part's bytes or extent change, the failure prints them anew.</summary>
    [Theory]
    [InlineData(RomVersionId.Na10)]
    [InlineData(RomVersionId.Na11)]
    public void TheFingerprintsAreTheVersions(RomVersionId id)
    {
        var rom = TestRoms.Get(id);
        var parts = RomParts.Hash(rom.Data, rom.Layout, rom.Version.Layout).ToList();
        var references = RomParts.ReferencesHash(rom.Data, rom.Layout);
        var count = BorgArchive.Open(rom).Count;
        var fresh = new StringBuilder($"        [RomVersionId.{id}] = new({count}, \"{references}\", new Dictionary<string, string>\n        {{\n");
        foreach (var (part, hash) in parts)
            fresh.Append($"            [\"{part}\"] = \"{hash}\",\n");
        fresh.Append("        }),\n");

        var known = RomFingerprints.Of(id);
        Assert.True(known is not null && known.Borgs == count && known.References == references && known.Parts.SequenceEqual(parts),
            $"RomFingerprints' {id} isn't the ROM's. It is:\n{fresh}");
    }

    [Fact]
    public void TheDebugRomHasNoFingerprint() => Assert.Null(RomFingerprints.Of(RomVersionId.Debug));

    [Theory]
    [InlineData(RomVersionId.Na10)]
    [InlineData(RomVersionId.Na11)]
    public void AnEditedRomIsItsVersionWithTheTablesItChanges(RomVersionId id)
    {
        var bytes = TestRoms.Get(id).Data.ToArray();
        var layout = RomVersions.Get(id).Layout;
        bytes[layout.DbTables[DbTable.Items].Offset + 0x30] ^= 1;
        bytes[layout.CodeTables[CodeTable.PotionPrices].Offset] ^= 1;
        bytes[layout.StringTables[RomStringTable.Common].Offset + 0x100] ^= 1;

        var rom = RomImage.FromBytes(bytes);
        Assert.Equal(id, rom.Version.Id);
        Assert.Equal(RomVersions.Get(id).Name + ", edited", rom.VersionName);
        Assert.Equal(["code/PotionPrices", "db/Items", "strings/Common"], rom.Edits!.Parts);
        Assert.False(rom.Edits.ChangesCode);
        Assert.Equal(["It changes the database table Items.", "It changes the string table Common.", "It changes the code's table PotionPrices."],
            rom.Edits.Describe());
    }

    [Fact]
    public void AnEditOfTheCodeSaysItWontCarryOver()
    {
        var bytes = TestRoms.Get(RomVersionId.Na10).Data.ToArray();
        bytes[0x2000] ^= 1;
        bytes[0x1000000] ^= 1;

        var edits = RomImage.FromBytes(bytes).Edits!;
        Assert.Equal([RomParts.Code, RomParts.Borgs], edits.Parts);
        Assert.True(edits.ChangesCode);
        Assert.StartsWith("It changes the game's code, which HBHT doesn't run", edits.Describe().First(), StringComparison.Ordinal);
        Assert.Contains("(14585 Borgs, as the original has)", edits.Describe().ElementAt(1), StringComparison.Ordinal);
    }

    /// <summary>An edit of nothing the importer reads, here the header's name, imports as the version does.</summary>
    [Fact]
    public void AnEditOfNothingTheImporterReadsIsTheVersion()
    {
        var bytes = TestRoms.Get(RomVersionId.Na10).Data.ToArray();
        Encoding.ASCII.GetBytes("AIDYN RENAMED       ").CopyTo(bytes, 0x20);

        var rom = RomImage.FromBytes(bytes);
        Assert.Equal((RomVersionId.Na10, (RomEdits?)null, "NA 1.0"), (rom.Version.Id, rom.Edits, rom.VersionName));
        Assert.NotEqual(RomVersions.Na10.Sha1, rom.Sha1);
    }

    /// <summary>
    /// A hack that adds a Borg has to move <c>Borg_List</c>, which the DB block follows: here it's past 1.0's 32 MB, with the new
    /// Borg, a copy of Borg 0, after it, and the boot code pointed at it. The archive it reads is the moved one.
    /// </summary>
    [Fact]
    public void AnArchiveMovedToAddBorgsIsFollowed()
    {
        var na10 = TestRoms.Get(RomVersionId.Na10);
        var layout = na10.Layout;
        var bytes = new byte[0x2400000];
        na10.Data.CopyTo(bytes);
        var count = BinaryPrimitives.ReadInt32BigEndian(na10.Data[layout.BorgList..]);
        const int list = 0x2000000;
        na10.Data.Slice(layout.BorgList, 8 + 16 * count).CopyTo(bytes.AsSpan(list));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(list), count + 1);
        var first = na10.Data.Slice(layout.BorgList + 8, 16);
        var stored = BinaryPrimitives.ReadInt32BigEndian(first[4..]);
        var at = list + 8 + 16 * (count + 1) + 15 & ~15;
        na10.Data.Slice(layout.BorgArchive + BinaryPrimitives.ReadInt32BigEndian(first[12..]), stored).CopyTo(bytes.AsSpan(at));
        var added = bytes.AsSpan(list + 8 + 16 * count, 16);
        first.CopyTo(added);
        BinaryPrimitives.WriteInt32BigEndian(added[12..], at - layout.BorgArchive);
        // lui $a0, hi; addiu $a0, $a0, lo: the list's cart address.
        var cart = 0xB0000000u + list;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(layout.BorgLoader + 2), (ushort)((cart + 0x8000) >> 16));
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(layout.BorgLoader + 6), (ushort)cart);

        var rom = RomImage.FromBytes(bytes);
        Assert.Equal((RomVersionId.Na10, list, layout.BorgArchive), (rom.Version.Id, rom.Layout.BorgList, rom.Layout.BorgArchive));
        Assert.Equal([RomParts.Borgs], rom.Edits!.Parts);
        Assert.Equal((count + 1, count, true), (rom.Edits.Borgs, rom.Edits.BaseBorgs, rom.Edits.ArchiveMoved));
        Assert.Contains($"({count + 1} Borgs, 1 more than the original, in a moved archive)", rom.Edits.Describe().Single(), StringComparison.Ordinal);
        var archive = BorgArchive.Open(rom);
        Assert.Equal(count + 1, archive.Count);
        Assert.Equal(archive.Read(0), archive.Read(count));
    }

    /// <summary>The code reaches the weapon DB by its start, built at 1.0's <c>0x6E830</c>: a hack that points it elsewhere is refused.</summary>
    [Fact]
    public void AnEditThatMovesADatabaseTableIsRefused()
    {
        var bytes = TestRoms.Get(RomVersionId.Na10).Data.ToArray();
        Assert.Equal(0x3C, bytes[0x6E830] & 0xFC);
        bytes[0x6E834 + 3] += 0x10;

        var e = Assert.Throws<UnsupportedRomException>(() => RomImage.FromBytes(bytes));
        Assert.Contains("moves or resizes the database's tables", e.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void AnotherGameIsntAnEdit()
    {
        var bytes = TestRoms.Get(RomVersionId.Na10).Data.ToArray();
        bytes.AsSpan(RomVersions.Na10.Layout.BorgLoader, 20).Clear();
        var e = Assert.Throws<UnsupportedRomException>(() => RomImage.FromBytes(bytes));
        Assert.Null(e.Reason);
    }

    [Theory]
    [InlineData(AidynPlus, new[] { "code/EntityModels", "code/SkillTrainingCosts", "code/WeaponTrainingCosts", "code/PotionPrices", "code/PotionRecipes",
        "db/Entities", "db/Weapons", "db/Armor", "db/Spells", "db/Items", "db/Chests", "db/Shops" })]
    [InlineData(ActionEdition, new[] { "code/StatTrainingCosts", "code/SkillTrainingCosts", "code/WeaponTrainingCosts", "code/PotionPrices", "code/PotionRecipes",
        "db/Entities", "db/Weapons", "db/Armor", "db/Items", "db/Chests", "db/Shops" })]
    public void TheCommunityEditsAreEditsOfNa10(string sha1, string[] parts)
    {
        var rom = TestRoms.Edited(sha1);
        Assert.Equal((RomVersionId.Na10, RomVersions.Na10.Layout.BorgList), (rom.Version.Id, rom.Layout.BorgList));
        Assert.Equal(parts, rom.Edits!.Parts);
        Assert.False(rom.Edits.ChangesCode);
    }

    /// <summary>
    /// What an edited ROM's DB needs: the item list's IDs, which the game knows items by (Aidyn Plus changes its Dispel scrolls' in the
    /// DB alone), no stat past Stamina (its Life Stave's 17), and no spell without charges (its Cursed Sickle's).
    /// </summary>
    [Fact]
    public void AnEditedDbTakesTheItemListsIdsAndDropsWhatCantPlay()
    {
        var rom = TestRoms.Get(RomVersionId.Na10);
        var db = GameDb.Read(rom);
        var place = db.Gear.ToList().FindIndex(g => g.Id.Value == 0x1146);
        var scroll = db.Gear[place];
        var gear = db.Gear.ToList();
        gear[place] = scroll with { Id = new ItemId(0x0046), Bonuses = scroll.Bonuses with { Stat = 17, StatBonus = 1, SpellCharges = 0 } };

        var normal = EditedDb.Normalize(rom, db with { Gear = gear }).Gear[place];
        Assert.Equal((0x1146, (byte)0xFF, (sbyte)0, ItemId.None), (normal.Id.Value, normal.Bonuses.Stat, normal.Bonuses.StatBonus, normal.Bonuses.Spell));
        Assert.Equal(db.Gear.Select(g => g.Id), EditedDb.Normalize(rom, db).Gear.Select(g => g.Id));
    }

    /// <summary>Both community edits import whole, read back, and say they're edited; their changes come through.</summary>
    [Theory]
    [Trait("Category", "Slow")]
    [InlineData(AidynPlus, "aidyn:item/0x1146", "` Dispel Necro")]
    [InlineData(ActionEdition, "aidyn:item/0x0760", "Poisoned Bow")]
    public void TheCommunityEditsImport(string sha1, string item, string name)
    {
        var rom = TestRoms.Edited(sha1);
        using var temp = new TempPlugins();
        var dir = Path.Combine(temp.Root, BasePlugin.Folder);
        BaseImporter.Import(rom, dir);

        var import = BasePlugin.ImportOf(temp.Root)!;
        Assert.Equal(("NA 1.0", "NA 1.0, edited"), (import.RomVersion, import.Describe()));
        Assert.Equal(rom.Edits!.Parts, import.Edits!);
        Assert.Equal(name, PluginSet.Load([dir]).Get<ItemRecord>(RecordId.Parse(item)).Name);
    }
}
