using HBHT.Core.Lua;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>
/// A menu's model with what's the menu's own over it: the values that its Lua sets (<see cref="MenuRecord.Own"/>, docs/systems/menus.md#a-menus-lua). It's a view's, made for each menu that's shown, and what's in it
/// is gone when the menu is: the core's model is under it, unchanged.
/// </summary>
public sealed class OwnModel : IMenuModel
{
    /// <summary>One of the menu's own values.</summary>
    internal sealed class Own(MenuOwnValue declared)
    {
        public MenuOwnValue Declared { get; } = declared;
        public MenuValueKind Kind { get; } = MenuOwnValue.KindOf(declared.Kind);

        /// <summary>What it is, but for a moving one or a list.</summary>
        public object? Value;

        /// <summary>What a moving one is.</summary>
        public float Now;

        /// <summary>A picture's ID as the Lua gave it, so that the same one again is known without reading it.</summary>
        public string? Given;

        public IReadOnlyList<IReadOnlyDictionary<string, MenuGiven>> Rows = [];

        /// <summary>Has it be what it is as the menu comes up. Whether it's otherwise than it was.</summary>
        public bool Reset()
        {
            Given = null;
            if (Declared.Kind == MenuOwnKind.List)
            {
                var rows = Declared.Rows is { Count: <= MenuOwnValue.MostRows } its ? its : [];
                var wasRows = Rows;
                Rows = rows;
                return !ReferenceEquals(rows, wasRows);
            }
            var start = (Declared.Start ?? default).As(Kind);
            Now = start is float number ? number : 0;
            var was = Value;
            Value = start;
            return !Declared.Moves && !Equals(was, start);
        }
    }

    private readonly Dictionary<string, Own> _own = [];
    private readonly MenuLuaHost? _lua;
    private readonly MenuModel _known;
    private int _changes, _seen = -1, _seenChanges, _version;
    private bool _isUp;

    private OwnModel(PluginSet plugins, IMenuModel inner, MenuRecord menu, MenuTies ties, MenuNamed named)
    {
        (Inner, Named) = (inner, named);
        _known = MenuModels.For(menu with { Own = null, Lua = null, Tracks = null }, inner.Declared);
        foreach (var (name, declared) in MenuModels.Declared(menu.Own))
        {
            if (_known.Value(name) is not null || _known.List(name) is not null)
                continue;
            _own[name] = new Own(declared);
            _own[name].Reset();
        }
        if (menu.Lua is { } lua)
            _lua = new MenuLuaHost(plugins, menu, lua, this, ties);
    }

    /// <summary>A model as a menu has it: with its own over it, or as it is for one with nothing of its own.</summary>
    internal static IMenuModel Over(PluginSet plugins, IMenuModel model, MenuRecord? menu, MenuTies ties, MenuNamed named) =>
        model is OwnModel || menu is null or { Kind: MenuKind.Part } || menu.Lua is null && menu.Own is not { Count: > 0 } ? model : new OwnModel(plugins, model, menu, ties, named);

    /// <summary>The core's.</summary>
    public IMenuModel Inner { get; }

    /// <summary>What the menu knows by a record's ID.</summary>
    internal MenuNamed Named { get; }

    /// <summary>What the core's has, without the menu's own.</summary>
    internal MenuModel Known => _known;

    /// <summary>The menu's Lua, or null for a menu that has none.</summary>
    internal MenuLuaHost? Lua => _lua;

    /// <summary>One of the menu's own values, or null for what isn't one.</summary>
    internal Own? Of(string name) => _own.GetValueOrDefault(name);

    internal IEnumerable<string> Names => _own.Keys;

    /// <summary>Says that one of its values is otherwise, for the menu to be laid out again.</summary>
    internal void Changed() => _changes++;

    /// <summary>Has the Lua begin afresh where the menu has come up, before it's first laid out.</summary>
    internal bool Bring(bool isUp)
    {
        if (isUp == _isUp)
            return false;
        _isUp = isUp;
        if (!isUp)
            return false;
        foreach (var own in _own.Values)
        {
            if (own.Reset())
                _changes++;
        }
        _lua?.Open();
        return true;
    }

    /// <summary>A 60 Hz tick of the menu's Lua, while it's up.</summary>
    internal void Tick()
    {
        if (_isUp)
            _lua?.Tick();
    }

    public MenuKind Kind => Inner.Kind;

    public MenuModel Declared => Inner.Declared;

    public int Ticks => Inner.Ticks;

    public bool IsStill => Inner.IsStill;

    public bool Shown => Inner.Shown;

    public int ShownFrom => Inner.ShownFrom;

    public int StartedFrom => Inner.StartedFrom;

    public int Version
    {
        get
        {
            var now = Inner.Version;
            if (now == 0)
                return 0;
            if (now != _seen || _changes != _seenChanges)
                (_seen, _seenChanges, _version) = (now, _changes, _version + 1);
            return _version;
        }
    }

    public MenuTracks? Tracks => Inner.Tracks;

    public IMinimap? Map => Inner.Map;

    public string[] Transitions(bool isClosing) => Inner.Transitions(isClosing);

    public string? FileOf(RecordId image) => Inner.FileOf(image);

    public object? Value(string name) => _own.TryGetValue(name, out var own) ? own.Declared.Moves ? own.Now : own.Value : Inner.Value(name);

    public float Moving(string name) => _own.TryGetValue(name, out var own) ? own.Now : Inner.Moving(name);

    public bool? Flag(RecordId flag) => Inner.Flag(flag);

    public int Rows(string list) => _own.TryGetValue(list, out var own) ? own.Rows.Count : Inner.Rows(list);

    public int Cursor(string list) => _own.ContainsKey(list) ? -1 : Inner.Cursor(list);

    public bool IsUsed(string list) => !_own.ContainsKey(list) && Inner.IsUsed(list);

    public int Start(string list) => _own.ContainsKey(list) ? 0 : Inner.Start(list);

    public int Held(string list) => Inner.Held(list);

    public object? Value(string list, int row, string name)
    {
        if (!_own.TryGetValue(list, out var own))
            return Inner.Value(list, row, name);
        if (row < 0 || row >= own.Rows.Count || own.Declared.Row?.TryGetValue(name, out var kind) != true)
            return null;
        return (own.Rows[row] is { } of && of.TryGetValue(name, out var given) ? given : default).As(MenuOwnValue.KindOf(kind));
    }
}
