using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Import;

/// <summary>
/// Turns a ROM into <c>aidyn.base</c> (ADR 0001): records under <c>records/</c> and converted assets
/// under <c>assets/aidyn/</c>, keyed by record ID. The output is deterministic: the same ROM and
/// <see cref="BasePlugin.ImporterVersion"/> always give the same bytes. It's read back whole before it replaces the last import, so
/// a record the plugin set can't read is the importer's error, found here, and the runtime needn't read the base plugin's lazily
/// loaded records to check them (docs/systems/plugins.md#lazy-loading).
/// </summary>
/// <remarks>
/// The families of records each have an importer, which builds them from what an <see cref="ImportContext"/>
/// reads of the ROM and writes them through it: <see cref="WorldImporter"/>, <see cref="CombatImporter"/>,
/// <see cref="MagicImporter"/>, <see cref="FlagImporter"/>, <see cref="CharacterImporter"/>, <see cref="ItemImporter"/>,
/// <see cref="TextImporter"/>, <see cref="ScriptImporter"/>, <see cref="CinematicImporter"/>,
/// <see cref="TriggerImporter"/>, <see cref="MapImporter"/>, <see cref="GraphicsImporter"/> and <see cref="AudioImporter"/>.
/// </remarks>
public static class BaseImporter
{
    /// <summary>
    /// Imports <paramref name="rom"/> into <paramref name="directory"/>, replacing what's there, with the player's choices
    /// (<see cref="ImportOptions.Default"/> if none), which the manifest records. It writes to a sibling folder first, so a failed
    /// import leaves the old one in place.
    /// </summary>
    public static void Import(RomImage rom, string directory, IProgress<string>? progress = null, ImportOptions? options = null)
    {
        if (rom.Version.ResearchOnly)
            throw new UnsupportedRomException(rom.Sha1, rom.Header, $"The {rom.Version.Name} ROM is for research only (ADR 0007).");
        options ??= ImportOptions.Default;

        directory = Path.GetFullPath(directory);
        var staging = directory + ".importing";
        if (Directory.Exists(staging))
            Directory.Delete(staging, recursive: true);
        Directory.CreateDirectory(staging);

        var context = new ImportContext(rom, staging, progress, options);
        context.WriteJson(PluginManifest.FileName, new PluginManifest(
            RecordId.BaseNamespace, "Aidyn Chronicles: The First Mage", "1.0.0",
            Import: new ImportInfo(BasePlugin.ImporterVersion, rom.Sha1, rom.Version.Name, options, rom.Edits?.Parts)));

        WorldImporter.Import(context);
        KindImporter.Import(context);
        CombatImporter.Import(context);
        MagicImporter.Import(context);
        FlagImporter.Import(context);
        CharacterImporter.Import(context);
        ItemImporter.Import(context);
        TextImporter.Import(context);
        ScriptImporter.Import(context);
        CinematicImporter.Import(context);
        MapImporter.Import(context);
        TriggerImporter.Import(context);
        GraphicsImporter.Import(context);
        AudioImporter.Import(context);

        // What was written reads back, every record of it (PluginSet.Validate), before it replaces the old import.
        progress?.Report("Checking");
        var report = PluginSet.Load([staging]).Validate();
        if (!report.IsClean)
            throw new InvalidDataException($"The import doesn't read back. {report.Describe(20)}");

        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
        Directory.Move(staging, directory);
    }
}
