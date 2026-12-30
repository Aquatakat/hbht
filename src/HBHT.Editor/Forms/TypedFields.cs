using HBHT.Plugins;

namespace HBHT.Editor;

/// <summary>
/// What's typed in forms and isn't the records' yet, or was refused, with why: the window's, by record and field, so that two forms on a record agree and closing one loses nothing. Beside it,
/// <see cref="TypedJson"/> is the JSON pages'.
/// </summary>
public sealed class TypedFields
{
    private Dictionary<RecordId, Dictionary<string, (string? Text, string? Error)>> _typed = [];

    /// <summary>A record's, by the field's path.</summary>
    public Dictionary<string, (string? Text, string? Error)> Of(RecordId record) => _typed.TryGetValue(record, out var of) ? of : _typed[record] = [];

    /// <summary>Every text there is, with the field it's typed in.</summary>
    public IReadOnlyList<(RecordId Record, string Path)> All => [.. _typed.SelectMany(r => r.Value.Where(t => t.Value.Text is not null).Select(t => (r.Key, t.Key)))];

    /// <summary>Follows an element that's been moved in its record (<see cref="Plugins.Forms.PathMoves"/>): what's typed in it goes with it, and with one that's gone, goes.</summary>
    public void Follow(RecordId record, Func<string, string?> moved)
    {
        var typed = Of(record);
        var now = typed.Select(t => (Path: moved(t.Key), t.Value)).Where(t => t.Path is not null).ToList();
        typed.Clear();
        foreach (var (path, value) in now)
            typed[path!] = value;
    }

    /// <summary>Has what's typed in a record that's been renamed be in what it's called now.</summary>
    /// <param name="now">What each is called now, or null for one that's called what it was.</param>
    public void Rename(Func<RecordId, RecordId?> now) => _typed = _typed.ToDictionary(t => now(t.Key) ?? t.Key, t => t.Value);

    /// <summary>Forgets what's said of gestures that were refused, with nothing typed to put right: they're over once something else is done. Returns whether there were any.</summary>
    public bool ForgetSaid()
    {
        var any = false;
        foreach (var typed in _typed.Values)
        {
            foreach (var path in typed.Where(t => t.Value.Text is null).Select(t => t.Key).ToList())
                any |= typed.Remove(path);
        }
        return any;
    }

    public void Clear() => _typed.Clear();
}
