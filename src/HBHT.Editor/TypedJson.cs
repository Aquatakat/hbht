using HBHT.Plugins;

namespace HBHT.Editor;

/// <summary>
/// What's typed as JSON and not applied, record by record: one for the whole editor, so that closing a tab loses none of it, two tabs of one record agree, and the question on
/// leaving names them all.
/// </summary>
public sealed class TypedJson
{
    private Dictionary<RecordId, string> _typed = [];

    public IReadOnlyCollection<RecordId> Records => _typed.Keys;

    /// <summary>Something was typed of a record, or it was applied or put back, by <c>By</c>.</summary>
    public event Action<RecordId, object?>? Changed;

    public string? Of(RecordId record) => _typed.GetValueOrDefault(record);

    /// <summary>Keeps what's typed of a record, or with null forgets it.</summary>
    public void Set(RecordId record, string? text, object? by = null)
    {
        if (_typed.GetValueOrDefault(record) == text)
            return;
        if (text is null)
            _typed.Remove(record);
        else
            _typed[record] = text;
        Changed?.Invoke(record, by);
    }

    /// <summary>Has what's typed of a record that's been renamed be of what it's called now, its <c>id</c> as it was typed: that's the author's to change, or to be told of.</summary>
    /// <param name="now">What each is called now, or null for one that's called what it was.</param>
    public void Rename(Func<RecordId, RecordId?> now) => _typed = _typed.ToDictionary(t => now(t.Key) ?? t.Key, t => t.Value);

    /// <summary>Forgets all of it, as another mod is opened.</summary>
    public void Clear()
    {
        foreach (var record in _typed.Keys.ToList())
            Set(record, null);
    }
}
