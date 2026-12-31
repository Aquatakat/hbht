using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>The journal's model, from its state (<see cref="JournalMenu"/>).</summary>
/// <param name="journal">The journal, or null for none, which shows nothing.</param>
public sealed class JournalModel(JournalMenu? journal) : IMenuModel
{
    /// <summary>No journal.</summary>
    public static JournalModel None { get; } = new(null);

    private int _cursor = journal?.Cursor ?? 0;
    private int _version = journal is null ? 0 : 1;

    /// <summary>The journal it's of.</summary>
    public JournalMenu? Journal { get; } = journal;

    public MenuKind Kind => MenuKind.Journal;

    public int Ticks => Journal?.Ticks ?? 0;

    public bool Shown => Journal is { Closing: false };

    public int ShownFrom => Journal is { Closing: true } its ? its.ClosedFrom : 0;

    public int StartedFrom => 0;

    public int Version
    {
        get
        {
            if (Journal is { } its && its.Cursor != _cursor)
                (_cursor, _version) = (its.Cursor, _version + 1);
            return _version;
        }
    }

    private JournalEntry? Read => Journal is { Entries: { Count: > 0 } entries } ? entries[_cursor] : null;

    public object? Value(string name) => name switch
    {
        MenuModels.ReadText => Read?.Text ?? "",
        MenuModels.ReadNew => Read?.IsNew ?? false,
        MenuModels.ReadNumber => Read is null ? 0 : _cursor + 1,
        MenuModels.NoEntries => Journal is { Entries.Count: 0 } its ? its.NoEntries : "",
        _ => throw new ArgumentException($"The journal has nothing called {name}.", nameof(name)),
    };

    public int Rows(string list) => list == MenuModels.Entries ? Journal?.Entries.Count ?? 0 : throw new ArgumentException($"The journal has no list called {list}.", nameof(list));

    public int Cursor(string list) => _cursor;

    public int Steps(string list) => Journal?.Steps ?? 0;

    public int Held(string list) => Journal?.Held ?? 0;

    public object? Value(string list, int row, string name) => (list, name) switch
    {
        (MenuModels.Entries, MenuModels.EntryText) => Journal!.Entries[row].Text,
        (MenuModels.Entries, MenuModels.EntryNew) => Journal!.Entries[row].IsNew,
        (MenuModels.Entries, MenuModels.EntryNumber) => row + 1,
        _ => throw new ArgumentException($"The journal has no {name} in {list}.", nameof(name)),
    };
}
