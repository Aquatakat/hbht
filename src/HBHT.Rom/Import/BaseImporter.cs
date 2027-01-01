using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins;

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
    /// import leaves the old one in place. The bugfix mod goes beside it (<see cref="BugfixMod"/>), if it's among the choices.
    /// </summary>
    /// <returns>What a ROM hack's changes left out of the bugfix mod, to tell the player.</returns>
    public static IReadOnlyList<string> Import(RomImage rom, string directory, IProgress<string>? progress = null, ImportOptions? options = null)
    {
        if (rom.Version.ResearchOnly)
            throw new UnsupportedRomException(rom.Sha1, rom.Header, $"The {rom.Version.Name} ROM is for research only (ADR 0007).");
        options ??= ImportOptions.Default;

        directory = Path.GetFullPath(directory);
        var fixes = BugfixPlugin.DirectoryFor(directory);
        if (!BugfixPlugin.IsOurs(fixes))
            throw new InvalidDataException($"There's a mod at {fixes} that the importer didn't write, where the bugfix mod goes. Move it elsewhere and import again.");
        var staging = directory + ".importing";
        if (Directory.Exists(staging))
            Directory.Delete(staging, recursive: true);
        Directory.CreateDirectory(staging);

        var import = new ImportInfo(BasePlugin.ImporterVersion, rom.Sha1, rom.Version.Name, options, rom.Edits?.Parts);
        var context = new ImportContext(rom, staging, progress, options);
        context.WriteJson(PluginManifest.FileName, new PluginManifest(
            RecordId.BaseNamespace, "Aidyn Chronicles: The First Mage", "1.0.0",
            Import: import));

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
        FlagImporter.WriteFlags(context);

        // What was written reads back, every record of it (PluginSet.Validate), as it was built, before it replaces the old import: a
        // field left out reads back as what it was (docs/systems/plugins.md#how-records-are-written).
        progress?.Report("Checking");
        var written = PluginSet.Load([staging]);
        var report = written.Validate();
        if (!report.IsClean)
            throw new InvalidDataException($"The import doesn't read back. {report.Describe(20)}");
        if (ReadBackDiffers(written, context.Built) is { Count: > 0 } differ)
            throw new InvalidDataException($"The import doesn't read back as it was built: {string.Join(", ", differ.Take(20))}{(differ.Count > 20 ? $" and {differ.Count - 20} more" : "")}.");

        IReadOnlyList<string> left = [];
        var fixing = fixes + ".importing";
        if (Directory.Exists(fixing))
            Directory.Delete(fixing, recursive: true);
        if (options is { BugfixMod: true } or { FixMushroom: true })
        {
            left = BugfixMod.Write(written, fixing, import);
            var both = PluginSet.Load([staging, fixing]).Validate(unread: false);
            if (!both.IsClean)
                throw new InvalidDataException($"The bugfix mod doesn't fit the import. {both.Describe(20)}");
        }

        foreach (var (made, place) in new[] { (staging, directory), (fixing, fixes) })
        {
            if (Directory.Exists(place))
                Directory.Delete(place, recursive: true);
            if (Directory.Exists(made))
                Move(made, place);
        }
        return left;
    }

    /// <summary>Moves a folder just written. Windows refuses while anything, such as a virus scanner, has one of its files open, so it's tried for a few seconds.</summary>
    private static void Move(string from, string to)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Move(from, to);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < 40)
            {
                Thread.Sleep(250);
            }
        }
    }

    /// <summary>The records that, read back, don't hold what the importer built, each written whole (<see cref="PluginJson.Complete"/>).</summary>
    internal static List<RecordId> ReadBackDiffers(PluginSet written, IReadOnlyDictionary<RecordId, JsonObject> built) =>
    [
        .. built.Where(b => RecordTypes.ClassOf(b.Key.Type) is not { } type || written.GetJson(b.Key) is not { } json
                || !JsonNode.DeepEquals(JsonSerializer.SerializeToNode(json.Deserialize(type, PluginJson.Options), type, PluginJson.Complete), b.Value))
            .Select(b => b.Key).OrderBy(id => id.ToString(), StringComparer.Ordinal),
    ];
}
