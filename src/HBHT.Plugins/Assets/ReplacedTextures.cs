using System.Buffers.Binary;
using System.Text;

namespace HBHT.Plugins.Assets;

/// <summary>
/// The files that mods have in place of the base game's textures (<see cref="PluginSet.ReplacedTextures"/>). Two are equal where they're the same files, written at the same times.
/// </summary>
public sealed class ReplacedTextures : IEquatable<ReplacedTextures>
{
    private readonly IReadOnlyDictionary<int, string> _files;
    private readonly string _key;

    /// <param name="files">By the texture's number.</param>
    internal ReplacedTextures(IReadOnlyDictionary<int, string> files) =>
        (_files, _key) = (files, string.Join('\n', files.OrderBy(f => f.Key).Select(f => $"{f.Key} {f.Value} {File.GetLastWriteTimeUtc(f.Value).Ticks}")));

    public static ReplacedTextures None { get; } = new(new Dictionary<int, string>());

    /// <summary>The file in place of an image of the importer's glTFs, by its name there (<see cref="SceneNames.TryImage"/>), or null for the game's own.</summary>
    public string? For(string? image) => _files.Count > 0 && SceneNames.TryImage(image ?? "", out var borg1) ? _files.GetValueOrDefault(borg1) : null;

    /// <summary>The files in place of those a glTF has in it.</summary>
    public IReadOnlyList<string> In(byte[] glb)
    {
        if (_files.Count == 0 || glb.Length < 20)
            return [];
        var json = glb.AsSpan(20, Math.Clamp(BinaryPrimitives.ReadInt32LittleEndian(glb.AsSpan(12)), 0, glb.Length - 20));
        var found = new List<string>();
        foreach (var (borg1, file) in _files.OrderBy(f => f.Key))
        {
            if (json.IndexOf(Encoding.UTF8.GetBytes($"\"{SceneNames.Image(borg1)}\"")) >= 0)
                found.Add(file);
        }
        return found;
    }

    public bool Equals(ReplacedTextures? other) => other is not null && _key == other._key;

    public override bool Equals(object? obj) => Equals(obj as ReplacedTextures);

    public override int GetHashCode() => _key.GetHashCode(StringComparison.Ordinal);
}
