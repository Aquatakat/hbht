using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using HBHT.Plugins.Assets;

namespace HBHT.Plugins.Editing;

// The mod's asset files (docs/systems/mod-writer.md#assets), which are kept as its other files are, so that they're saved, undone and read again with them.
public sealed partial class ModProject
{
    // What reads an asset reads a file, so one that isn't saved has a copy in the temporary files, named for what's in it: a text is never changed, so neither is its hash.
    private static readonly string Unsettled = Path.Combine(Path.GetTempPath(), "hbht-assets");
    private static readonly ConditionalWeakTable<byte[], string> Hashes = [];

    // How long a copy is kept with nothing having asked for it. A session that's open longer makes it again as it next needs it.
    private static readonly TimeSpan KeptFor = TimeSpan.FromDays(7);

    static ModProject() => Sweep();

    /// <summary>The mod's asset files, from its folder.</summary>
    public IReadOnlyList<string> Assets => [.. _files.Keys.Where(ModPaths.IsAsset).Order(StringComparer.Ordinal)];

    /// <summary>The bytes of the mod's own file for an asset, or null where it has none.</summary>
    public byte[]? Asset(RecordId id) => AssetFile(id) is { } file ? _files[file] : null;

    /// <summary>The mod's own file for an asset, or null where it has none. A sequence's may be of several kinds, and is one of them.</summary>
    private string? AssetFile(RecordId id) => AssetCheck.ExtensionsOf(id.Type).Select(e => AssetPath(id, e)).FirstOrDefault(_files.ContainsKey);

    /// <summary>
    /// Gives the mod a file for an asset: one of its own (<c>mymod:image/hat</c>), or one in place of another's (<c>aidyn:image/0x0012</c>). Null takes the mod's out, so that
    /// another's is what it was. A file that can't be drawn is a <see cref="ModEditException"/>, and so is one in place of an asset that nothing the mod needs has.
    /// </summary>
    public void SetAsset(RecordId id, byte[]? content)
    {
        var was = AssetFile(id);
        if (AssetCheck.ExtensionsOf(id.Type) is [])
            throw new ModEditException($"{id} is a record, which has no file of its own.");
        if (content is not null)
        {
            CheckCase(AssetPath(id, AssetCheck.ExtensionFor(id.Type, content)!));
            if (id.Namespace != Id && AssetCheck.ExtensionsOf(id.Type).All(e => Beneath.FindAsset(id, e) is null))
                throw new ModEditException(id.Type == RecordTypes.Animation && id.Namespace == RecordId.BaseNamespace ? AssetCheck.GamesAnimation : NotThere(id));
            if (AssetCheck.IsReady(id.Type) && AssetCheck.Of(id.Type, content).Problem is { } problem)
                throw new ModEditException(problem);
        }
        else if (was is null)
            throw new ModEditException($"The mod has no file for {id}.");
        Step(content is null ? $"Remove {id}" : $"Change {id}", () =>
        {
            var file = content is null ? was! : AssetPath(id, AssetCheck.ExtensionFor(id.Type, content)!);
            // An OGG in place of a WAV leaves the mod without the WAV.
            if (was is not null && was != file)
                Put(was, null);
            Put(file, content);
        });
    }

    private static string AssetPath(RecordId id, string extension) => ModPaths.Check($"{ModPaths.Assets}/{id.Namespace}/{id.Type}/{id.Key}.{extension}", ModPaths.Assets, "." + extension);

    /// <summary>The asset files as they're to be, each with where it can be read.</summary>
    private Dictionary<string, PluginAsset> AssetSnapshot() => _files.Where(f => ModPaths.IsAsset(f.Key)).ToDictionary(f => f.Key, f =>
    {
        var hash = HashOf(f.Value);
        return new PluginAsset(_disk.TryGetValue(f.Key, out var saved) && Equal(saved, f.Value) ? PathOf(f.Key) : Spilled(f.Key, f.Value, hash), hash);
    }, StringComparer.OrdinalIgnoreCase);

    private static string HashOf(byte[] content) => Hashes.GetValue(content, c => Convert.ToHexStringLower(SHA256.HashData(c)));

    private static string Spilled(string file, byte[] content, string hash)
    {
        var path = Path.Combine(Unsettled, hash + Path.GetExtension(file).ToLowerInvariant());
        try
        {
            if (File.Exists(path))
            {
                Try(() => File.SetLastAccessTimeUtc(path, DateTime.UtcNow));
                return path;
            }
            System.IO.Directory.CreateDirectory(Unsettled);
            var beside = $"{path}.{Guid.NewGuid():N}.tmp";
            File.WriteAllBytes(beside, content);
            File.Move(beside, path, overwrite: true);
            return path;
        }
        catch (Exception e) when (IsUnreadable(e))
        {
            // Another program may have made it in the meantime.
            return File.Exists(path) ? path : throw new ModEditException($"{file} can't be kept until it's saved, as the temporary files can't be written: {e.Message}", e);
        }
    }

    /// <summary>Deletes copies that nothing has asked for in a while.</summary>
    private static void Sweep()
    {
        if (!System.IO.Directory.Exists(Unsettled))
            return;
        Try(() =>
        {
            foreach (var file in new DirectoryInfo(Unsettled).EnumerateFiles().Where(f => DateTime.UtcNow - f.LastAccessTimeUtc > KeptFor))
                Try(file.Delete);
        });
    }
}
