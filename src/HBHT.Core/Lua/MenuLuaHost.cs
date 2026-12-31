using HBHT.Core.Menus;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

using Lua;
using Lua.Runtime;

namespace HBHT.Core.Lua;

/// <summary>
/// Runs a menu's own Lua (docs/systems/menus.md#a-menus-lua), in the sandbox that handlers have, with an API of its own: it reads what the menu shows, sets the menu's own values, and in answer to the player asks for
/// what the menu can ask for. Nothing of the game is in its reach, so unlike a handler it keeps what it has from call to call, until the menu goes.
/// </summary>
internal sealed class MenuLuaHost
{
    /// <summary>What a call each tick may spend, which is a tenth of what the others may, as there are 60 a second.</summary>
    internal const long TickBudget = LuaLimits.Budget / 10;

    /// <summary>The most values that it may keep between calls (<see cref="LuaSandbox.KeptIn"/>), and how much it allocates before that's counted again.</summary>
    internal const long MostKept = 200_000, CountedEvery = 8 << 20;

    /// <summary>How many things it may ask for in answer to one press.</summary>
    internal const int MostAsked = 8;

    private readonly PluginSet _plugins;
    private readonly MenuRecord _menu;
    private readonly MenuLua _lua;
    private readonly OwnModel _model;
    private readonly MenuTies _ties;
    private readonly MenuModel _all;
    private readonly List<(string Command, int Number)> _asked = [];
    private readonly LuaFunction?[] _functions = new LuaFunction?[Enum.GetValues<MenuLuaCall>().Length];
    private LuaSandbox? _sandbox;
    private LuaTable? _file;
    private long _allocated;
    private int _from;
    private MenuLuaCall? _running;
    private (string? Press, string? List, int Row) _pointed = (null, null, -1);

    public MenuLuaHost(PluginSet plugins, MenuRecord menu, MenuLua lua, OwnModel model, MenuTies ties) =>
        (_plugins, _menu, _lua, _model, _ties, _all) = (plugins, menu, lua, model, ties, MenuModels.For(menu, model.Declared));

    /// <summary>What went wrong with it, after which none of it runs again while the menu's there, or null.</summary>
    public string? Problem { get; private set; }

    /// <summary>How many calls of it there have been.</summary>
    internal long Calls { get; private set; }

    /// <summary>Everything that it can call or use, by its name, which a test lists.</summary>
    internal IEnumerable<string> Names() => Api().SelectMany(t => t.Value.Select(f => $"{t.Key}.{f.Key.Read<string>()}")).Concat(LuaSandbox.Allowed.SelectMany(l => l.Value.Select(f => l.Key.Length == 0 ? f : $"{l.Key}.{f}")));

    /// <summary>The menu has come up: the file runs afresh, with nothing of what it had the last time, and then its <c>opened</c>.</summary>
    public void Open()
    {
        if (Problem is not null)
            return;
        (_from, _file, _allocated, _pointed) = (_model.Ticks, null, 0, (null, null, -1));
        Array.Clear(_functions);
        var file = _plugins.Lua.Get(_lua.File);
        if (file.Problem is { } broken)
        {
            Fail(null, broken);
            return;
        }
        // Its own stream, as one draw on the game's would have the game go otherwise.
        _sandbox ??= new LuaSandbox(new Lcg((uint)Environment.TickCount), Api()) { Output = text => _ties.Print?.Invoke(text) };
        Guarded(null, () =>
        {
            _file = _sandbox.Load(file.Code!);
            _allocated += _sandbox.Allocated;
            foreach (var call in _lua.Has ?? [])
            {
                if (!Enum.IsDefined(call))
                    continue;
                var name = MenuLua.NameOf(call);
                _functions[(int)call] = _file[name].TryRead<LuaFunction>(out var function) ? function : throw new KeyNotFoundException($"it has no function {name}, which the menu says it has");
            }
        });
        Call(MenuLuaCall.Opened, LuaValue.Nil, LuaLimits.Budget);
    }

    public void Tick() => Call(MenuLuaCall.Tick, LuaValue.Nil, TickBudget);

    /// <summary>One of the presses that the menu says are its own.</summary>
    /// <param name="number">The row, or the share in thousandths, for one that takes either.</param>
    public void Press(MenuCommandInfo press, int number)
    {
        if (_functions[(int)MenuLuaCall.Pressed] is null || press.Takes == MenuCommandTakes.Row && (number < 0 || number >= _model.Rows(press.List!)))
            return;
        var what = new LuaTable { ["press"] = press.Name };
        if (press.Takes == MenuCommandTakes.Row)
            (what["row"], what["values"]) = (number + 1, RowOf(press.List!, number));
        else if (press.Takes == MenuCommandTakes.Share)
            what["share"] = number / (double)MenuCommandInfo.Whole;
        Call(MenuLuaCall.Pressed, what, LuaLimits.Budget);
    }

    /// <summary>What the pointer is on now: what a press there asks for, and the row there, or neither. It's told only of what's otherwise than the last.</summary>
    public void Point(string? press, string? list, int row)
    {
        if (_functions[(int)MenuLuaCall.Pointed] is null || _pointed == (press, list, row))
            return;
        _pointed = (press, list, row);
        LuaValue what = LuaValue.Nil;
        if (press is not null || list is not null)
        {
            var table = new LuaTable();
            if (press is not null)
                table["press"] = press;
            if (list is not null)
                (table["list"], table["row"]) = (list, row + 1);
            what = table;
        }
        Call(MenuLuaCall.Pointed, what, LuaLimits.Budget);
    }

    private void Call(MenuLuaCall call, LuaValue argument, long budget)
    {
        if (Problem is not null || _running is not null || _functions[(int)call] is not { } function)
            return;
        _asked.Clear();
        _running = call;
        Calls++;
        Guarded(call, () =>
        {
            _sandbox!.Call(function, argument, budget);
            _allocated += _sandbox.Allocated;
            if (_allocated < CountedEvery)
                return;
            _allocated = 0;
            if (_sandbox.KeptIn(_file!, _functions, MostKept) >= MostKept)
                throw new LuaStopped($"it keeps more than {MostKept:N0} values from one call to the next", memory: true);
        });
        _running = null;
        if (Problem is not null)
            return;
        // Once it has returned, as what's asked for may close the menu.
        for (var i = 0; i < _asked.Count; i++)
            _ties.Ask?.Invoke(_menu.Kind, _asked[i].Command, _asked[i].Number);
    }

    private void Guarded(MenuLuaCall? call, Action run)
    {
        try
        {
            run();
        }
        catch (OperationCanceledException e) when (LuaHost.Stopped(e) is { } stopped)
        {
            Fail(call, stopped.Message);
        }
        catch (LuaRuntimeException e)
        {
            Fail(call, e.ErrorObject.Type is LuaValueType.String or LuaValueType.Number or LuaValueType.Nil ? LuaFiles.Message(e) : $"it raised a {LuaSandbox.Name(e.ErrorObject)} as its error");
        }
        catch (Exception e) when (e is KeyNotFoundException or LuaStopped or LuaCompileException or InvalidOperationException or OutOfMemoryException or InsufficientExecutionStackException)
        {
            Fail(call, LuaFiles.Message(e));
        }
    }

    private void Fail(MenuLuaCall? call, string message)
    {
        Problem = $"{_menu.Id}: {_lua.File}{(call is { } its ? $" {MenuLua.NameOf(its)}" : "")}: {message}. The menu goes on without its Lua.";
        Array.Clear(_functions);
        _file = null;
        _ties.Warn?.Invoke(Problem);
    }

    // ---- What it can call ----------------------------------------------------------------------------------------------------

    private Dictionary<string, LuaTable> Api() => new()
    {
        ["menu"] = new()
        {
            ["get"] = Function("menu.get", c =>
            {
                var name = LuaSandbox.StringArgument(c, 0, "menu.get");
                if (IsList(name))
                {
                    if (c.ArgumentCount > 1)
                    {
                        var (row, value) = (Row(c, name, 1, "menu.get"), LuaSandbox.StringArgument(c, 2, "menu.get"));
                        return c.Return(ListOf(name)!.Value(value) is null ? throw LuaSandbox.Error(c, $"a row of {name} has no value called \"{value}\"") : LuaHost.Told(value == MenuModels.Chosen ? row == _model.Cursor(name) : _model.Value(name, row, value)));
                    }
                    var list = new LuaTable();
                    var count = _model.Rows(name);
                    _sandbox!.Charge(count);
                    for (var i = 0; i < count; i++)
                        list[i + 1] = RowOf(name, i);
                    return c.Return(list);
                }
                if (MenuModels.IsNamed(name))
                    return c.Return(MenuModels.NamedValue(_plugins, _menu.Kind, name) is null ? throw Unknown(c, name) : LuaHost.Told(_model.Named[name]));
                if (_model.Of(name) is { } own)
                    return c.Return(own.Declared.Moves ? own.Now : LuaHost.Told(own.Value));
                return c.Return(_model.Known.Value(name) is not { } known || _model.Known.OfLists.Contains(known) ? throw Unknown(c, name) : known.IsMoving ? _model.Moving(name) : LuaHost.Told(_model.Value(name)));
            }),
            ["count"] = Function("menu.count", c =>
            {
                var name = LuaSandbox.StringArgument(c, 0, "menu.count");
                return c.Return(IsList(name) ? _model.Rows(name) : throw LuaSandbox.Error(c, $"the menu has no list called \"{name}\""));
            }),
            ["cursor"] = Function("menu.cursor", c =>
            {
                var name = LuaSandbox.StringArgument(c, 0, "menu.cursor");
                if (!IsList(name))
                    throw LuaSandbox.Error(c, $"the menu has no list called \"{name}\"");
                return c.Return(_model.Rows(name) > 0 && ListOf(name)!.HasCursor && _model.Cursor(name) is >= 0 and var at ? at + 1 : LuaValue.Nil);
            }),
            ["set"] = Function("menu.set", c =>
            {
                Set(c, LuaSandbox.StringArgument(c, 0, "menu.set"), c.ArgumentCount > 1 ? c.GetArgument(1) : LuaValue.Nil);
                return c.Return();
            }),
            ["ask"] = Function("menu.ask", c =>
            {
                Ask(c, LuaSandbox.StringArgument(c, 0, "menu.ask"));
                return c.Return();
            }),
            ["ticks"] = Function("menu.ticks", c => c.Return(_model.Ticks - _from)),
        },
    };

    private static LuaFunction Function(string name, Func<LuaFunctionExecutionContext, int> body) => new(name, (c, ct) => new(body(c)));

    /// <summary>A list, of the model's or the menu's own.</summary>
    private MenuListInfo? ListOf(string name) => _all.List(name);

    private bool IsList(string name) => ListOf(name) is not null;

    private LuaRuntimeException Unknown(LuaFunctionExecutionContext c, string name) => LuaSandbox.Error(c, $"the menu knows nothing called \"{name}\".{HBHT.Plugins.Forms.TypedPath.Likely(name,
        [.. _model.Names, .. _model.Known.Values.Select(v => v.Name), .. _model.Known.Lists.Select(l => l.Name)])}");

    /// <summary>A row that's asked for, counted from 1.</summary>
    private int Row(LuaFunctionExecutionContext c, string list, int argument, string function)
    {
        var row = LuaSandbox.IntegerArgument(c, argument, function);
        return row >= 1 && row <= _model.Rows(list) ? (int)row - 1 : throw LuaSandbox.Error(c, $"bad argument #{argument + 1} to '{function}' ({list} has no row {row}: it has {_model.Rows(list)})");
    }

    private LuaTable RowOf(string list, int row)
    {
        var values = new LuaTable();
        foreach (var value in ListOf(list)!.Values)
            values[value.Name] = LuaHost.Told(_model.Value(list, row, value.Name));
        return values;
    }

    /// <summary>Sets one of the menu's own values, which it's laid out again for only where that's another than it was.</summary>
    private void Set(LuaFunctionExecutionContext c, string name, LuaValue to)
    {
        if (_model.Of(name) is not { } own)
        {
            throw _model.Known.Value(name) is not null || IsList(name) ? LuaSandbox.Error(c, $"{name} is the game's to say: a menu's Lua sets only what the menu has in \"own\"") : Unknown(c, name);
        }
        if (own.Declared.Kind == MenuOwnKind.List)
        {
            var rows = to.TryRead<LuaTable>(out var table) ? LuaHost.RowsOf(c, table) : throw Wrong("a list of tables");
            if (MenuModels.WhyNotRows(name, own.Declared, rows) is { } why)
                throw LuaSandbox.Error(c, why);
            _sandbox!.Charge(rows.Count);
            if (AreSame(own.Rows, rows))
                return;
            own.Rows = rows;
            _model.Changed();
            return;
        }
        switch (own.Kind)
        {
            case MenuValueKind.Text:
                var words = to.Type == LuaValueType.Nil ? "" : to.TryRead<string>(out var text) ? text : throw Wrong("words");
                if (words.Length > MenuOwnValue.MostLetters)
                    throw LuaSandbox.Error(c, $"{name} is given {words.Length} letters, and {MenuOwnValue.MostLetters} is the most");
                if (own.Value is string was && was == words)
                    return;
                own.Value = words;
                break;
            case MenuValueKind.Number:
                var whole = to.Type == LuaValueType.Nil ? 0 : to.TryRead<double>(out var d) && d == Math.Floor(d) && Math.Abs(d) <= int.MaxValue ? (int)d : throw Wrong("a whole number");
                if (own.Value is int n && n == whole)
                    return;
                own.Value = whole;
                break;
            case MenuValueKind.Measure:
                var number = to.Type == LuaValueType.Nil ? 0 : to.TryRead<double>(out var m) && float.IsFinite((float)m) ? (float)m : throw Wrong("a number");
                if (own.Declared.Moves)
                {
                    own.Now = number;
                    return;
                }
                if (own.Value is float f && f == number)
                    return;
                own.Value = number;
                break;
            case MenuValueKind.Flag:
                var isSo = to.Type is LuaValueType.Nil or LuaValueType.Boolean ? to.ToBoolean() : throw Wrong("true or false");
                if (own.Value is bool b && b == isSo)
                    return;
                own.Value = isSo;
                break;
            default:
                var id = to.Type == LuaValueType.Nil ? null : to.TryRead<string>(out var its) ? its : throw Wrong("a picture's ID");
                if (id == own.Given && (id is not null || own.Value is null))
                    return;
                if (id is not null && (!RecordId.TryParse(id, out var image) || image.Type != RecordTypes.Image || _plugins.FindAsset(image, "png") is null))
                    throw LuaSandbox.Error(c, $"{name} is a picture, and there's none called \"{id}\"");
                (own.Given, own.Value) = (id, id is null ? null : RecordId.Parse(id));
                break;
        }
        _model.Changed();

        LuaRuntimeException Wrong(string what) => LuaSandbox.Error(c, $"{name} is {what}, got {LuaSandbox.Name(to)}{(to.Type is LuaValueType.Number or LuaValueType.String ? $" {to}" : "")}");
    }

    private static bool AreSame(IReadOnlyList<IReadOnlyDictionary<string, MenuGiven>> a, IReadOnlyList<IReadOnlyDictionary<string, MenuGiven>> b)
    {
        if (a.Count != b.Count)
            return false;
        for (var i = 0; i < a.Count; i++)
        {
            if (a[i].Count != b[i].Count)
                return false;
            foreach (var (name, value) in a[i])
            {
                if (!b[i].TryGetValue(name, out var other) || other != value)
                    return false;
            }
        }
        return true;
    }

    private void Ask(LuaFunctionExecutionContext c, string name)
    {
        if (_running is not (MenuLuaCall.Pressed or MenuLuaCall.Pointed))
            throw LuaSandbox.Error(c, $"menu.ask is only for {MenuLua.NameOf(MenuLuaCall.Pressed)} and {MenuLua.NameOf(MenuLuaCall.Pointed)}: a menu asks the game for something when the player does, and never by itself");
        if (_model.Known.Command(name) is not { } command)
            throw LuaSandbox.Error(c, $"the menu can't ask for \"{name}\".{HBHT.Plugins.Forms.TypedPath.Likely(name, [.. _model.Known.Commands.Select(a => a.Name)])}");
        if (_asked.Count == MostAsked)
            throw LuaSandbox.Error(c, $"it asked for more than {MostAsked} things at once");
        var number = 0;
        if (command.Takes == MenuCommandTakes.Row)
        {
            number = Row(c, command.List!, 1, "menu.ask");
        }
        else if (command.Takes == MenuCommandTakes.Share)
        {
            number = c.ArgumentCount > 1 && c.GetArgument(1).TryRead<double>(out var share) && share is >= 0 and <= 1 ? (int)Math.Round(share * MenuCommandInfo.Whole)
                : throw LuaSandbox.Error(c, $"bad argument #2 to 'menu.ask' ({name} takes a number from 0 to 1)");
        }
        _asked.Add((name, number));
    }
}
