using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>
/// A menu of a mod's own while it's up (docs/systems/menus.md#a-menu-of-a-mods-own): what its values are and where its cursors are. It's the core's, changed only by ops and the player's
/// buttons, and gone when the menu closes: no save has any of it.
/// </summary>
public sealed class CustomMenu
{
    /// <summary>A list with its cursor.</summary>
    internal sealed class Rows(MenuOwnValue declared)
    {
        public MenuOwnValue Declared { get; } = declared;
        public MenuList<IReadOnlyDictionary<string, MenuGiven>> List { get; } = new([]);
    }

    private readonly Dictionary<string, (MenuValueKind Kind, object? Value)> _values = [];
    private readonly Dictionary<string, Rows> _lists = [];
    private readonly List<string> _cursors = [];

    internal CustomMenu(MenuRecord record)
    {
        Record = record;
        Model = MenuModels.For(record);
        foreach (var (name, its) in MenuModels.Declared(record.Values))
        {
            // One called what the game's is called is the game's.
            if (its.Kind == MenuOwnKind.List ? Model.List(name) is not { } list || MenuModels.Of(MenuKind.Custom).List(name) is not null : MenuModels.Of(MenuKind.Custom).Value(name) is not null)
                continue;
            if (its.Kind == MenuOwnKind.List)
            {
                _lists[name] = new Rows(its);
                if (its.Cursor)
                    _cursors.Add(name);
                // A list with too many is empty, as one that's given too many stays as it was.
                if (its.Rows is { Count: <= MenuOwnValue.MostRows } rows)
                    _lists[name].List.Rows = rows;
            }
            else
            {
                var kind = MenuOwnValue.KindOf(its.Kind);
                _values[name] = (kind, (its.Start ?? default).As(kind));
            }
        }
        Focus = _cursors.FirstOrDefault() ?? "";
    }

    public MenuRecord Record { get; }

    /// <summary>What it knows and can ask for.</summary>
    public MenuModel Model { get; }

    /// <summary>Whether the game stands still under it.</summary>
    public bool Holds => Record.HeldBy != false;

    /// <summary>Which way the player scrolls its pages (<see cref="MenuScroll.Pace"/>), where none of its lists has a cursor to move.</summary>
    private readonly ScrollHold _hold = new();

    public int Scrolling => _hold.Way;

    /// <summary>What it's stepped by, which goes on once it has closed, for it to fade out.</summary>
    public MenuClock Clock { get; } = new();

    /// <summary>The ticks of that it was closed at.</summary>
    public int ClosedFrom { get; private set; }

    public bool IsClosed { get; private set; }

    /// <summary>Goes up whenever anything of it is otherwise.</summary>
    public int Version { get; private set; } = 1;

    /// <summary>The list that the stick moves in, of those with a cursor, or nothing where there's none.</summary>
    public string Focus { get; private set; }

    public object? Value(string name) => _values.TryGetValue(name, out var its) ? its.Value : null;

    public int RowsOf(string list) => _lists.TryGetValue(list, out var its) ? its.List.Rows.Count : 0;

    public int CursorOf(string list) => _lists.TryGetValue(list, out var its) && its.Declared.Cursor && its.List.Rows.Count > 0 ? its.List.Cursor : -1;

    /// <summary>What a row has under a name, as its kind has it.</summary>
    public object? Value(string list, int row, string name)
    {
        if (!_lists.TryGetValue(list, out var its) || row < 0 || row >= its.List.Rows.Count || its.Declared.Row?.TryGetValue(name, out var kind) != true)
            return null;
        return (its.List.Rows[row] is { } of && of.TryGetValue(name, out var given) ? given : default).As(MenuOwnValue.KindOf(kind));
    }

    /// <summary>The names of what a list's rows have.</summary>
    internal IEnumerable<string> RowOf(string list) => _lists.TryGetValue(list, out var its) ? its.Declared.Row?.Keys ?? [] : [];

    internal bool IsList(string name) => _lists.ContainsKey(name);

    /// <summary>Has one of its values be something else. Why it can't be, or null where it is.</summary>
    internal string? Set(ScriptOp.MenuSet to)
    {
        if (MenuModels.WhyNotSet(Record, to) is { } why)
            return why;
        if (_lists.TryGetValue(to.Value, out var list))
        {
            list.List.Rows = to.Rows ?? [];
            Version++;
        }
        else if (_values.TryGetValue(to.Value, out var its))
        {
            var now = (to.To ?? default).As(its.Kind);
            if (Equals(now, its.Value))
                return null;
            _values[to.Value] = (its.Kind, now);
            Version++;
        }
        return null;
    }

    /// <summary>Puts the cursor of a list on a row, as the pointer does, and has the stick move in that list. Whether there's such a row.</summary>
    internal bool Point(string list, int row)
    {
        if (!_cursors.Contains(list) || row < 0 || row >= RowsOf(list))
            return false;
        if (_lists[list].List.Cursor == row && Focus == list)
            return true;
        _lists[list].List.Point(row);
        (Focus, Version) = (list, Version + 1);
        return true;
    }

    /// <summary>A 60 Hz tick, with which way is held of up and down.</summary>
    internal void Step(int held)
    {
        Clock.Step();
        _hold.Step(_cursors.Count > 0 || IsClosed ? 0 : held);
    }

    /// <summary>Moves the cursor of the list that the stick is in, or where there's none, scrolls. Whether there was a cursor with anywhere to go.</summary>
    internal bool Move(int by)
    {
        if (_cursors.Count == 0)
            _hold.Press(by);
        if (!_lists.TryGetValue(Focus, out var its) || its.List.Rows.Count < 2)
            return false;
        its.List.Move(by);
        Version++;
        return true;
    }

    /// <summary>Has the stick move in the next list with a cursor and any rows, or the one before. Whether there was one.</summary>
    internal bool MoveAcross(int by)
    {
        for (var (i, at) = (1, _cursors.IndexOf(Focus)); i < _cursors.Count; i++)
        {
            var next = _cursors[((at + by * i) % _cursors.Count + _cursors.Count) % _cursors.Count];
            if (RowsOf(next) == 0)
                continue;
            (Focus, Version) = (next, Version + 1);
            return true;
        }
        return false;
    }

    internal void Close()
    {
        if (!IsClosed)
            (IsClosed, ClosedFrom) = (true, Clock.Ticks);
    }
}

/// <summary>What a menu of a mod's own is told (<see cref="IMenuModel"/>): what it declares, as the core has it, and what the trek HUD has of the game.</summary>
/// <param name="game">The HUD's model, or null for a menu that's shown by itself, where the game's values are nothing.</param>
public sealed class CustomModel(CustomMenu menu, IMenuModel? game = null) : IMenuModel
{
    private static readonly MenuModel Every = MenuModels.Of(MenuKind.Custom);

    private int _seen, _seenGame, _version;

    public CustomMenu Menu { get; } = menu;

    public MenuKind Kind => MenuKind.Custom;

    public int Ticks => Menu.Clock.Ticks;

    public bool Shown => !Menu.IsClosed;

    public int ShownFrom => Menu.IsClosed ? Menu.ClosedFrom : 0;

    public int StartedFrom => 0;

    public int Version
    {
        get
        {
            var now = game?.Version ?? 0;
            if (Menu.Version != _seen || now != _seenGame)
                (_seen, _seenGame, _version) = (Menu.Version, now, _version + 1);
            return _version;
        }
    }

    public object? Value(string name) => name == MenuModels.Focus ? Menu.Focus : Every.Value(name) is null ? Menu.Value(name) : game?.Value(name);

    public float Moving(string name) => game?.Moving(name) ?? 0;

    public bool? Flag(RecordId flag) => game?.Flag(flag);

    public int Rows(string list) => Every.List(list) is null ? Menu.RowsOf(list) : game?.Rows(list) ?? 0;

    public int Cursor(string list) => Every.List(list) is null ? Menu.CursorOf(list) : -1;

    public bool IsUsed(string list) => Menu.Focus == list;

    public int Held(string list) => Menu.Scrolling;

    public object? Value(string list, int row, string name) => Every.List(list) is null ? Menu.Value(list, row, name) : game?.Value(list, row, name);
}
