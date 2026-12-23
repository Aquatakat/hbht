namespace HBHT.Plugins.Assets;

/// <summary>
/// A scene's file with the clips of mods' own that play on it (<see cref="PluginSet.SceneFile"/>), which are files of their own and are put in as it's read. Whoever plays or draws a scene reads it by this,
/// not by its path, or a mod's animations aren't in it. Two are equal where they're the same files.
/// </summary>
/// <param name="Path">The scene's own file.</param>
public sealed record SceneFile(RecordId Scene, string Path)
{
    /// <summary>The clips' IDs and files, in the order of their IDs.</summary>
    public IReadOnlyList<(RecordId Id, string Path)> Clips { get; init; } = [];

    /// <summary>The scene's glTF, the clips that can play on it among its animations.</summary>
    public byte[] Read()
    {
        var glb = File.ReadAllBytes(Path);
        if (Clips.Count == 0)
            return glb;
        var clips = Clips.Select(c => (c.Id, ModClip.Of(c.Path))).Where(c => c.Item2 is not null).Select(c => (c.Id, c.Item2!)).ToList();
        return ModClip.AddTo(OrdinaryModel.Read(glb), Scene, clips);
    }

    /// <summary>When the last of its files was written, for whoever keeps something made from them.</summary>
    public DateTime Written => Clips.Select(c => File.GetLastWriteTimeUtc(c.Path)).Append(File.GetLastWriteTimeUtc(Path)).Max();

    public bool Equals(SceneFile? other) => other is not null && Scene == other.Scene && Path == other.Path && Clips.SequenceEqual(other.Clips);

    public override int GetHashCode() => HashCode.Combine(Scene, Path, Clips.Count);
}
