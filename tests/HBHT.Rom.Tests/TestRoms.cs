using HBHT.Plugins;
using HBHT.Rom.Rig;

namespace HBHT.Rom.Tests;

/// <summary>
/// Finds the user's ROMs for tests that need real data. They're read from <c>roms/</c> at the
/// repository root, or from <c>HBHT_ROMS</c> if set, and identified by hash rather than name.
/// Tests that need a missing ROM are skipped: ROM-derived fixtures can't be committed (ADR 0001).
/// It also holds what the ROM tests share: the versions to run over, and the checkpoints next to the ROMs.
/// </summary>
public static class TestRoms
{
    private static readonly Lazy<(string Folder, Dictionary<RomVersionId, RomImage> Images, Dictionary<string, RomImage> Edited)> Found = new(Scan);

    public static string Folder => Found.Value.Folder;

    public static RomImage Get(RomVersionId id)
    {
        if (!Found.Value.Images.TryGetValue(id, out var image))
            Assert.Skip($"No {RomVersions.Get(id).Name} ROM in {Folder}.");
        return image;
    }

    /// <summary>The edited ROM (a ROM hack) with this SHA-1 beside the versions, or a skip if there's none (docs/formats/rom.md#edited-roms).</summary>
    public static RomImage Edited(string sha1)
    {
        if (!Found.Value.Edited.TryGetValue(sha1, out var image))
            Assert.Skip($"No edited ROM with SHA-1 {sha1} in {Folder}.");
        return image;
    }

    /// <summary>Every ROM version, for <c>[MemberData(nameof(TestRoms.Versions), MemberType = typeof(TestRoms))]</c>.</summary>
    public static TheoryData<RomVersionId> Versions() => [.. RomVersions.All.Select(v => v.Id)];

    /// <summary>
    /// The names of the story checkpoints next to the ROMs (<c>… - label.bs1</c> to <c>.bs4</c>), for a theory over each:
    /// the four story labels' (docs/reference-rig.md#checkpoint-library), not the others, which hold none of the story's facts the theories check, nor ares's own numbered slots. A theory with
    /// no checkpoints gets one empty name, which <see cref="Checkpoint"/> skips.
    /// </summary>
    public static TheoryData<string> Checkpoints() => Named(IsStory);

    private static readonly string[] StoryLabels = ["Before Shamsuk's Tower", "Before Rooughah", "Before final encounter", "Before Rooughah, in Terminor"];

    private static bool IsStory(string name) => StoryLabels.Any(l => name[..^4].EndsWith($" - {l}", StringComparison.Ordinal));

    private static TheoryData<string> Named(Func<string, bool> which)
    {
        var data = new TheoryData<string>();
        var names = Directory.Exists(Folder)
            ? Directory.EnumerateFiles(Folder).Select(Path.GetFileName).OfType<string>()
                .Where(n => n.Contains(" - ") && n.Length > 4 && n[^4..^1] == ".bs" && n[^1] is >= '1' and <= '4')
                .Where(which)
                .Order(StringComparer.Ordinal)
            : Enumerable.Empty<string>();
        foreach (var name in names)
            data.Add(name);
        if (data.Count == 0)
            data.Add("");
        return data;
    }

    /// <summary>
    /// The checkpoint with this file name, or a skip if there is none: the empty name <see cref="Checkpoints"/> gives, or a file that isn't there.
    /// Each is read once and shared (<see cref="AresCheckpoint"/> is read-only): the formula vectors build a battle from one apiece, and
    /// reading its 8.5 MB afresh each time, on every core at once, kept the collector busy.
    /// </summary>
    public static AresCheckpoint Checkpoint(string name)
    {
        if (name.Length == 0)
            Assert.Skip($"No checkpoints in {Folder}.");
        var path = Path.Combine(Folder, name);
        if (!File.Exists(path))
            Assert.Skip($"No {name} in {Folder}.");
        return ReadCheckpoints.GetOrAdd(path, p => new Lazy<AresCheckpoint>(() => AresCheckpoint.Read(p))).Value;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<AresCheckpoint>> ReadCheckpoints = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A line as the user reads it: without the button glyphs, and trimmed.</summary>
    /// <summary>What trek says of a new journal entry, the base plugin's trigger's message, from 1.0's code.</summary>
    public const string JournalNotice = "A new journal entry has been added.";

    public static string Plain(string line) => new string([.. line.Where(c => c is < '\u0080' or > '\u009F')]).Trim();

    /// <summary>The record of the item a checkpoint's 16-bit item ID names: a weapon, armor or other item, by its high byte.</summary>
    public static RecordId ItemId(ushort id) => (id >> 8) switch
    {
        _ => RecordId.Hex(RecordTypes.Item, id),
    };

    private static (string, Dictionary<RomVersionId, RomImage>, Dictionary<string, RomImage>) Scan()
    {
        var folder = Environment.GetEnvironmentVariable("HBHT_ROMS") ?? Path.Combine(RepoRoot(), "roms");
        var images = new Dictionary<RomVersionId, RomImage>();
        var edited = new Dictionary<string, RomImage>();
        if (!Directory.Exists(folder))
            return (folder, images, edited);

        foreach (var path in Directory.EnumerateFiles(folder))
        {
            if (Path.GetExtension(path).ToLowerInvariant() is not (".z64" or ".v64" or ".n64"))
                continue;
            try
            {
                var image = RomImage.Load(path);
                // An edited ROM is read as its version, but it isn't the version the tests mean.
                if (image.Sha1 == image.Version.Sha1)
                    images.TryAdd(image.Version.Id, image);
                else
                    edited.TryAdd(image.Sha1, image);
            }
            catch (Exception e) when (e is UnsupportedRomException or InvalidDataException)
            {
            }
        }
        return (folder, images, edited);
    }

    internal static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "HBHT.slnx")))
                return dir.FullName;
        }
        throw new InvalidOperationException("Can't find the repository root (HBHT.slnx).");
    }
}
