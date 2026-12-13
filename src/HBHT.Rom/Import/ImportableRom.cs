namespace HBHT.Rom.Import;

/// <summary>
/// The ROM a player picks to import, checked before the import starts, with what's wrong worded for them: a North American ROM,
/// 1.0 or 1.1, or an edit of one, a ROM hack (docs/formats/rom.md#edited-roms), in any byte order <see cref="RomImage"/> reads
/// (<c>.z64</c>, <c>.v64</c>, <c>.n64</c>). The debug ROM is for research only (ADR 0007).
/// </summary>
public static class ImportableRom
{
    /// <summary>What the editor's import page asks for.</summary>
    public const string Wanted = "A North American ROM of Aidyn Chronicles: The First Mage is required, 1.0 or 1.1. " +
        "An edited ROM (a ROM hack) of either imports too, with what it changes.";

    /// <summary>The ROM at <paramref name="path"/>, if the importer takes it.</summary>
    /// <exception cref="InvalidDataException">It isn't, with the reason worded for the player.</exception>
    /// <exception cref="IOException">It can't be read.</exception>
    public static RomImage Open(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new InvalidDataException("Choose a ROM to import.");
        if (!File.Exists(path))
            throw new FileNotFoundException($"There's no file at {path}.", path);
        RomImage rom;
        try
        {
            rom = RomImage.Load(path);
        }
        catch (UnsupportedRomException e) when (e.Reason is not null)
        {
            throw new InvalidDataException($"This ROM can't be imported. {e.Reason}", e);
        }
        catch (UnsupportedRomException e)
        {
            throw new InvalidDataException(
                $"This N64 ROM (\"{e.Header.Name.Trim()}\") isn't a ROM of Aidyn Chronicles: The First Mage that HBHT knows, or an edit of one. Its SHA-1 is {e.Sha1}. {Wanted}", e);
        }
        catch (InvalidDataException e)
        {
            throw new InvalidDataException($"This file isn't an N64 ROM. ({e.Message})", e);
        }
        if (rom.Version.ResearchOnly)
            throw new InvalidDataException($"This is the {rom.Version.Name} ROM, which HBHT reads only for research. {Wanted}");
        return rom;
    }
}
