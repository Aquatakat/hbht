using HBHT.Core.MapObjects;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>A popup's model, from one over the world in trek (<see cref="TrekPopup"/>). One that's been closed is there still for its menu to fade out on, however long that takes.</summary>
/// <param name="use">What steps the popups.</param>
/// <param name="popup">The popup, or null for none, which shows nothing.</param>
public sealed class PopupModel(MapObjectUse? use, TrekPopup? popup) : IMenuModel
{
    /// <summary>No popup.</summary>
    public static PopupModel None { get; } = new(null, null);

    private readonly int _lines = popup?.Text.Count(c => c == '\n') + 1 ?? 0;
    private int _version = popup is null ? 0 : 1;
    private int _cursor = popup?.Choices.Cursor ?? 0;

    /// <summary>The popup it's of.</summary>
    public TrekPopup? Popup { get; } = popup;

    public MenuKind Kind => MenuKind.Popup;

    public int Ticks => use?.Ticks ?? 0;

    public bool Shown => Popup is { IsClosed: false };

    public int ShownFrom => Popup is not { } its ? 0 : its.IsClosed ? its.ClosedFrom : its.ShownFrom;

    public int StartedFrom => Popup?.ShownFrom ?? 0;

    public int Version
    {
        get
        {
            if (Popup is { } its && its.Choices.Cursor != _cursor)
                (_cursor, _version) = (its.Choices.Cursor, _version + 1);
            return _version;
        }
    }

    public object? Value(string name) => name switch
    {
        MenuModels.PopupText => Popup?.Text ?? "",
        MenuModels.PopupLines => _lines,
        MenuModels.PopupRoom => Math.Min(Popup?.Room ?? MenuRecord.Furthest, MenuRecord.Furthest),
        MenuModels.PopupDamage => Popup?.Kind == TrekPopupKind.Damage,
        _ => throw new ArgumentException($"A popup has nothing called {name}.", nameof(name)),
    };

    public int Rows(string list) => list == MenuModels.Choices ? Popup?.Choices.Rows.Count ?? 0 : throw new ArgumentException($"A popup has no list called {list}.", nameof(list));

    public int Cursor(string list) => _cursor;

    public object? Value(string list, int row, string name) => (list, name) switch
    {
        (MenuModels.Choices, MenuModels.ChoiceText) => Popup!.Choices.Rows[row],
        (MenuModels.Choices, MenuModels.ChoiceNumber) => row + 1,
        _ => throw new ArgumentException($"A popup has no {name} in {list}.", nameof(name)),
    };
}
