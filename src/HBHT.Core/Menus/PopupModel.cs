using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>A popup's model, from one over the world in trek (<see cref="MapObjects.TrekPopup"/>) or over the pause menu, the title or the short pause (<see cref="MenuPopup"/>). One that's been closed is there still for its menu to fade out on, however long that takes.</summary>
/// <param name="popup">The popup, or null for none, which shows nothing.</param>
public sealed class PopupModel(IPopup? popup) : IMenuModel
{
    /// <summary>No popup.</summary>
    public static PopupModel None { get; } = new(null);

    private readonly int _lines = popup?.Text.Count(c => c == '\n') + 1 ?? 0;
    private int _version = popup is null ? 0 : 1;
    private int _cursor = popup?.Cursor ?? 0;

    /// <summary>The popup it's of.</summary>
    public IPopup? Popup { get; } = popup;

    public MenuKind Kind => MenuKind.Popup;

    public int Ticks => Popup?.Clock?.Ticks ?? 0;

    public bool Shown => Popup is { IsClosed: false };

    public int ShownFrom => Popup is not { } its ? 0 : its.IsClosed ? its.ClosedFrom : its.ShownFrom;

    public int StartedFrom => Popup?.ShownFrom ?? 0;

    public int Version
    {
        get
        {
            if (Popup is { } its && its.Cursor != _cursor)
                (_cursor, _version) = (its.Cursor, _version + 1);
            return _version;
        }
    }

    public object? Value(string name) => name switch
    {
        MenuModels.PopupText => Popup?.Text ?? "",
        MenuModels.PopupLines => _lines,
        MenuModels.PopupRoom => Math.Min(Popup?.Room ?? MenuRecord.Furthest, MenuRecord.Furthest),
        MenuModels.PopupDamage => Popup?.About == PopupAbout.Trap,
        MenuModels.PopupSubject => (Popup?.About ?? PopupAbout.Anything).ToString(),
        _ => throw new ArgumentException($"A popup has nothing called {name}.", nameof(name)),
    };

    public int Rows(string list) => list == MenuModels.Choices ? Popup?.Answers.Count ?? 0 : throw new ArgumentException($"A popup has no list called {list}.", nameof(list));

    public int Cursor(string list) => _cursor;

    public object? Value(string list, int row, string name) => (list, name) switch
    {
        (MenuModels.Choices, MenuModels.ChoiceText) => Popup!.Answers[row],
        (MenuModels.Choices, MenuModels.ChoiceNumber) => row + 1,
        _ => throw new ArgumentException($"A popup has no {name} in {list}.", nameof(name)),
    };
}
