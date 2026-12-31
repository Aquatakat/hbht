using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>The model of a battle's held menus (<see cref="CombatMenu"/>), of whichever was last up. One that has gone is there still for its menu to fade out on.</summary>
/// <param name="clock">What counts the ticks drawn.</param>
public sealed class BattleMenuModel(IMenuClock clock) : IMenuModel
{
    /// <summary>None, of no battle's.</summary>
    public static BattleMenuModel None { get; } = new(new MenuClock());

    private int _version, _cursor;

    /// <summary>The menu that's up, or was last.</summary>
    public CombatMenu? Menu { get; private set; }

    /// <summary>Shows the one that's up now, or null for none. One with nothing in it is a popup's to say.</summary>
    public void Show(CombatMenu? menu)
    {
        if (menu is { Empty: not null })
            menu = null;
        if (menu == (Shown ? Menu : null))
            return;
        (Shown, ShownFrom) = (menu is not null, clock.Ticks);
        if (menu is null)
            return;
        // By its own ticks, so that one that's looked at late has pulsed for as long as it has been up.
        (Menu, ShownFrom, _cursor) = (menu, clock.Ticks - menu.Ticks, menu.Cursor);
        StartedFrom = ShownFrom;
        _version++;
    }

    public MenuKind Kind => MenuKind.BattleMenu;
    public int Ticks => clock.Ticks;
    public bool Shown { get; private set; }
    public int ShownFrom { get; private set; }
    public int StartedFrom { get; private set; }

    public int Version
    {
        get
        {
            if (Menu is { } its && its.Cursor != _cursor)
                (_cursor, _version) = (its.Cursor, _version + 1);
            return _version;
        }
    }

    public object? Value(string name) => name == MenuModels.HeldItems ? Menu is { Items: true } : throw new ArgumentException($"A held menu has nothing called {name}.", nameof(name));

    public int Rows(string list) => list == MenuModels.HeldRows ? Menu?.Rows.Count ?? 0 : throw new ArgumentException($"A held menu has no list called {list}.", nameof(list));

    public int Cursor(string list) => _cursor;

    public object? Value(string list, int row, string name) => (list, name) switch
    {
        (MenuModels.HeldRows, MenuModels.HeldText) => Menu!.Rows[row].Text,
        (MenuModels.HeldRows, MenuModels.HeldPicture) => Menu!.Rows[row].Icon,
        (MenuModels.HeldRows, MenuModels.HeldKind) => Menu!.Rows[row].Choice.ToString(),
        (MenuModels.HeldRows, MenuModels.HeldNumber) => row + 1,
        _ => throw new ArgumentException($"A held menu has no {name} in {list}.", nameof(name)),
    };
}
