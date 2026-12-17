using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// A chunk's cell and identity: its map set, row and column, by which <see cref="ChunkIndex"/> finds the chunk in a cell. The core's
/// chunk streamer puts a loaded chunk's collision (<c>CollisionWorld</c>) and drawn surfaces (<c>VisibleWorld</c>) in under it and keys
/// its map objects (<c>LoadedMap.Key</c>) by it, and a trigger triangle names its map by it. Two map
/// sets' I08 are different keys, so a stage's or an arena's chunks can't be taken for trek's.
/// </summary>
/// <param name="MapSet">The map set's record, <c>aidyn:mapset/&lt;n&gt;</c>.</param>
/// <param name="Row">As in <see cref="ChunkRecord.Row"/>.</param>
/// <param name="Column">As in <see cref="ChunkRecord.Column"/>.</param>
public readonly record struct ChunkKey(RecordId MapSet, int Row, int Column)
{
    /// <summary>A chunk's cell.</summary>
    public static ChunkKey Of(ChunkRecord chunk) => new(chunk.MapSet, chunk.Row, chunk.Column);

    /// <summary>As the editor and the quest report name it, such as <c>aidyn:mapset/0 I08</c>.</summary>
    public override string ToString() => $"{MapSet} {ChunkRecord.NameOf(Row, Column)}";
}
