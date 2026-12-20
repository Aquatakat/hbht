using HBHT.Plugins;

namespace HBHT.Editor;

/// <summary>
/// What's typed in forms and isn't the records' yet, or was refused, with why: the window's, by record and field, so that two forms on a record agree and closing one loses nothing. Beside it,
/// <see cref="TypedJson"/> is the JSON pages'.
/// </summary>
public sealed class TypedFields
{
    private readonly Dictionary<RecordId, Dictionary<string, (string? Text, string? Error)>> _typed = [];

    /// <summary>A record's, by the field's path.</summary>
    public Dictionary<string, (string? Text, string? Error)> Of(RecordId record) => _typed.TryGetValue(record, out var of) ? of : _typed[record] = [];

    /// <summary>Every text there is, with the field it's typed in.</summary>
    public IReadOnlyList<(RecordId Record, string Path)> All => [.. _typed.SelectMany(r => r.Value.Where(t => t.Value.Text is not null).Select(t => (r.Key, t.Key)))];

    public void Clear() => _typed.Clear();
}
