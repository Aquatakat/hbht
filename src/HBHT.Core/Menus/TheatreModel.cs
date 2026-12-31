using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>The Theatre's model, from its page (<see cref="TheatreMenu"/>). One that has been left is there still for its menu to fade out on.</summary>
/// <param name="theatre">The page, or null for none, which shows nothing.</param>
public sealed class TheatreModel(TheatreMenu? theatre) : IMenuModel
{
    /// <summary>No page.</summary>
    public static TheatreModel None { get; } = new(null);

    private int _version = theatre is null ? 0 : 1;
    private int _cursor = theatre?.Items.Cursor ?? 0;

    /// <summary>The page it's of.</summary>
    public TheatreMenu? Theatre { get; } = theatre;

    public MenuKind Kind => MenuKind.Theatre;

    public int Ticks => Theatre?.Clock.Ticks ?? 0;

    public bool Shown => Theatre is { IsClosed: false };

    public int ShownFrom => Theatre is not { } its ? 0 : its.IsClosed ? its.ClosedFrom : its.ShownFrom;

    public int StartedFrom => Theatre?.OpenedAt ?? 0;

    public int Version
    {
        get
        {
            if (Theatre is { } its && its.Items.Cursor != _cursor)
                (_cursor, _version) = (its.Items.Cursor, _version + 1);
            return _version;
        }
    }

    public object? Value(string name) => throw new ArgumentException($"The Theatre has nothing called {name}.", nameof(name));

    public int Rows(string list) => list == MenuModels.Films ? Theatre?.Items.Rows.Count ?? 0 : throw new ArgumentException($"The Theatre has no list called {list}.", nameof(list));

    public int Cursor(string list) => _cursor;

    public object? Value(string list, int row, string name) => (list, name) switch
    {
        // With the space the DB ends a title with, by which it's centred.
        (MenuModels.Films, MenuModels.FilmText) => Theatre!.Items.Rows[row] is { Seen: true } its ? its.Label + " " : TheatreRow.Dashes,
        (MenuModels.Films, MenuModels.FilmSeen) => Theatre!.Items.Rows[row].Seen,
        (MenuModels.Films, MenuModels.FilmNumber) => row + 1,
        _ => throw new ArgumentException($"The Theatre has no {name} in {list}.", nameof(name)),
    };
}
