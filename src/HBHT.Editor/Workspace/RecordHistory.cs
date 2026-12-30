using HBHT.Plugins;

namespace HBHT.Editor;

/// <summary>
/// The records gone to, one after another, whichever tabs they were in, for Back and Forward. A record is gone back to in the tab that has it, or where it
/// would open.
/// </summary>
public sealed class RecordHistory
{
    // More than anyone goes back, so that a day's browsing doesn't add up.
    private const int Most = 1000;

    private readonly List<RecordId> _visits = [];
    private int _at = -1;

    /// <summary>The record gone to last, or null before any.</summary>
    public RecordId? Current => _at >= 0 ? _visits[_at] : null;

    /// <summary>The last record gone to that's of some kind, or null where none was.</summary>
    public RecordId? Last(Func<RecordId, bool> which) => Enumerable.Reverse(_visits).Where(which).Select(r => (RecordId?)r).FirstOrDefault();

    /// <summary>Notes a record gone to, after the one that's current, and forgets those that were ahead. Going to the one that's current is nothing.</summary>
    public void Visit(RecordId record)
    {
        if (_at >= 0 && _visits[_at] == record)
            return;
        _visits.RemoveRange(_at + 1, _visits.Count - _at - 1);
        _visits.Add(record);
        if (_visits.Count > Most)
            _visits.RemoveRange(0, _visits.Count - Most);
        _at = _visits.Count - 1;
    }

    /// <summary>Has it name what's been renamed by what it's called now.</summary>
    /// <param name="now">What each is called now, or null for one that's called what it was.</param>
    public void Rename(Func<RecordId, RecordId?> now)
    {
        for (var i = 0; i < _visits.Count; i++)
            _visits[i] = now(_visits[i]) ?? _visits[i];
    }

    /// <summary>The nearest record back (-1) or forward (1) that's still there, or null where there's none.</summary>
    public RecordId? Next(int by, Func<RecordId, bool> isThere) => Find(by, isThere) is { } at ? _visits[at] : null;

    /// <summary>Goes to <see cref="Next"/>, which is then the current one.</summary>
    public RecordId? Go(int by, Func<RecordId, bool> isThere)
    {
        if (Find(by, isThere) is not { } at)
            return null;
        return _visits[_at = at];
    }

    private int? Find(int by, Func<RecordId, bool> isThere)
    {
        for (var at = _at + by; at >= 0 && at < _visits.Count; at += by)
        {
            if (isThere(_visits[at]))
                return at;
        }
        return null;
    }
}
