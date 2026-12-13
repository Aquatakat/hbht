using HBHT.Plugins;
using HBHT.Rom.Import;
using HBHT.Rom.Maps;

namespace HBHT.Rom.Tests;

/// <summary>
/// The player's choices at import (<see cref="ImportOptions"/>) and the ROM the editor's import page takes (<see cref="ImportableRom"/>).
/// The mushroom's move itself is <c>GameSessionTests.Mushroom.cs</c>'s, over the shared default import.
/// </summary>
public sealed class ImportOptionsTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public ImportOptionsTests() => Directory.CreateDirectory(_temp.Root);

    public void Dispose() => _temp.Dispose();

    private static (IReadOnlyList<MapChunk> Chunks, Dictionary<int, Borg9Map> Maps, int Borg9) RoogD01()
    {
        var rom = TestRoms.Get(RomVersionId.Na10);
        var chunks = MapChunks.Read(rom);
        var borg9 = chunks.Single(c => c.Set == MapSet.RoogCave && c.Name == "D01").Collision;
        return (chunks, new Dictionary<int, Borg9Map> { [borg9] = Borg9Map.Parse(Borg.BorgArchive.Open(rom).Read(borg9)) }, borg9);
    }

    [Fact]
    public void KeepingTheMushroomLeavesTheRomsMapAsItIs()
    {
        var (chunks, maps, borg9) = RoogD01();
        var rom = maps[borg9];
        MapCorrections.Apply(chunks, maps, new ImportOptions(FixMushroom: false));
        // The same map, so its object's position and its collision's vertices are the ROM's.
        Assert.Same(rom, maps[borg9]);
        Assert.Empty(MapCorrections.Moved(new ImportOptions(FixMushroom: false)));
    }

    [Fact]
    public void FixingTheMushroomIsTheDefault()
    {
        Assert.True(ImportOptions.Default.FixMushroom);
        var (chunks, maps, borg9) = RoogD01();
        var rom = maps[borg9];
        MapCorrections.Apply(chunks, maps, ImportOptions.Default);
        var moved = MapCorrections.RoogCaveMushroom;
        Assert.Equal(rom.Objects[moved.Object].Position + moved.By, maps[borg9].Objects[moved.Object].Position);
        Assert.Equal(rom.Vertices[rom.Triangles[moved.FirstTriangle].A] + moved.By, maps[borg9].Vertices[rom.Triangles[moved.FirstTriangle].A]);
    }

    private string Write(string name, ReadOnlySpan<byte> bytes)
    {
        var path = Path.Combine(_temp.Root, name);
        File.WriteAllBytes(path, bytes.ToArray());
        return path;
    }

    [Fact]
    public void TheImportPageTakesNa10InAnyByteOrder()
    {
        var rom = TestRoms.Get(RomVersionId.Na10);
        var swapped = rom.Data.ToArray();
        RomByteOrders.Swap(swapped, RomByteOrder.ByteSwapped);
        var opened = ImportableRom.Open(Write("rom.v64", swapped));
        Assert.Equal((RomVersionId.Na10, RomByteOrder.ByteSwapped), (opened.Version.Id, opened.OriginalByteOrder));
    }

    [Fact]
    public void TheImportPageTakesNa11AndEditedRoms()
    {
        Assert.Equal(RomVersionId.Na11, ImportableRom.Open(Write("rom11.z64", TestRoms.Get(RomVersionId.Na11).Data)).Version.Id);
        var edited = TestRoms.Get(RomVersionId.Na10).Data.ToArray();
        edited[RomVersions.Na10.Layout.DbTables[DbTable.Items].Offset + 0x30] ^= 1;
        Assert.Equal(["db/Items"], ImportableRom.Open(Write("hack.z64", edited)).Edits!.Parts);
    }

    [Fact]
    public void TheImportPageRefusesTheDebugRomWithItsName()
    {
        var rom = TestRoms.Get(RomVersionId.Debug);
        var e = Assert.Throws<InvalidDataException>(() => ImportableRom.Open(Write("rom.z64", rom.Data)));
        Assert.Equal($"This is the Debug 02.01d-PRERELEASE ROM, which HBHT reads only for research. {ImportableRom.Wanted}", e.Message);
    }

    [Fact]
    public void TheImportPageSaysWhyAnEditItCantFollowIsRefused()
    {
        var bytes = TestRoms.Get(RomVersionId.Na10).Data.ToArray();
        bytes[0x6E834 + 3] += 0x10;
        Assert.StartsWith("This ROM can't be imported. It's an edit of NA 1.0 whose code reads the ROM past the Borg archive",
            Assert.Throws<InvalidDataException>(() => ImportableRom.Open(Write("moved.z64", bytes))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheImportPageSaysWhatsWrongWithAFileThatIsntTheGame()
    {
        Assert.StartsWith("This file isn't an N64 ROM.", Assert.Throws<InvalidDataException>(() => ImportableRom.Open(Write("notes.z64", "hello"u8))).Message,
            StringComparison.Ordinal);
        Assert.Equal("Choose a ROM to import.", Assert.Throws<InvalidDataException>(() => ImportableRom.Open(" ")).Message);
        Assert.Throws<FileNotFoundException>(() => ImportableRom.Open(Path.Combine(_temp.Root, "missing.z64")));

        // An N64 ROM that isn't one HBHT knows or an edit of one: NA 1.0 without its boot code's Borg loader.
        var other = TestRoms.Get(RomVersionId.Na10).Data.ToArray();
        other.AsSpan(RomVersions.Na10.Layout.BorgLoader, 20).Clear();
        Assert.Contains("isn't a ROM of Aidyn Chronicles: The First Mage that HBHT knows",
            Assert.Throws<InvalidDataException>(() => ImportableRom.Open(Write("other.z64", other))).Message, StringComparison.Ordinal);
    }
}
