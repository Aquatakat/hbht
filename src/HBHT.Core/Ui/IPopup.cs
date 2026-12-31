namespace HBHT.Core.Ui;

/// <summary>What counts ticks for a menu that's a record, so that what's gone goes on fading by it (<see cref="Menus.IMenuModel.Ticks"/>).</summary>
public interface IMenuClock
{
    int Ticks { get; }
}

/// <summary>A clock that's stepped with what it's for.</summary>
public sealed class MenuClock : IMenuClock
{
    public int Ticks { get; private set; }

    public void Step() => Ticks++;
}

/// <summary>What a popup is about, which its menu goes by as a number (docs/systems/menus.md#popup). A number is never changed.</summary>
public enum PopupAbout
{
    /// <summary>Anything else: a message wherever it is, or a question over the world.</summary>
    Anything = 0,

    /// <summary>What a trap did, with a line for each it hurt.</summary>
    Trap = 1,

    /// <summary>How making something, or healing someone, went.</summary>
    Making = 2,

    /// <summary>That there's something here that must be taken.</summary>
    MustTake = 3,

    /// <summary>A question in the pause menu.</summary>
    Question = 4,

    /// <summary>One that says first what an answer would lose.</summary>
    Warning = 5,

    /// <summary>The save and load screens' question.</summary>
    Save = 6,

    /// <summary>How many to sell, or to drop.</summary>
    Amount = 7,
}

/// <summary>A message or a question over what's under it, wherever it is, as its menu is told of it (<see cref="Menus.PopupModel"/>).</summary>
public interface IPopup
{
    string Text { get; }

    /// <summary>The widest its text is to be, in the pixels of the original's screen, or null for as wide as it is.</summary>
    int? Room { get; }

    PopupAbout About { get; }

    /// <summary>The answers to a question, none for a message, and the one the cursor is on.</summary>
    IReadOnlyList<string> Answers { get; }
    int Cursor { get; }

    /// <summary>What it's stepped by, and the ticks of that it came up at and was closed at. Null before it's up.</summary>
    IMenuClock? Clock { get; }
    int ShownFrom { get; }
    int ClosedFrom { get; }

    bool IsClosed { get; }
}

/// <summary>A popup of the pause menu's, the title's or the short pause's (<see cref="MenuOverlay"/>).</summary>
/// <param name="cursor">The answer the cursor is on, for a question.</param>
public sealed class MenuPopup(IMenuClock clock, string text, int room, PopupAbout about, IReadOnlyList<string> answers, Func<int>? cursor = null) : IPopup
{
    public string Text => text;
    public int? Room => room;
    public PopupAbout About => about;
    public IReadOnlyList<string> Answers => answers;
    public int Cursor => cursor?.Invoke() ?? 0;
    public IMenuClock Clock => clock;
    public int ShownFrom { get; } = clock.Ticks;
    public int ClosedFrom { get; private set; }
    public bool IsClosed { get; private set; }

    /// <summary>Has it go, from now.</summary>
    internal void Close()
    {
        if (!IsClosed)
            (IsClosed, ClosedFrom) = (true, clock.Ticks);
    }
}
