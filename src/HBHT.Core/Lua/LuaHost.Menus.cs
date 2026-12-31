using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Plugins.Records;

using Lua;

namespace HBHT.Core.Lua;

/// <content>The <c>menu</c> table (docs/systems/lua.md#menus): the menus of mods' own, opened, closed and told things.</content>
public sealed partial class LuaHost
{
    private LuaTable Menu() => new()
    {
        ["open"] = Function("menu.open", c =>
        {
            var id = Known<MenuRecord>(c, Parse(c, 0, RecordTypes.Menu, "menu.open"));
            if (_plugins.TryGet<MenuRecord>(id)!.Kind != MenuKind.Custom)
                throw LuaSandbox.Error(c, $"{id} is {MenuModels.Of(_plugins.TryGet<MenuRecord>(id)!.Kind).What}, and what opens is a menu whose kind is {MenuKind.Custom}");
            Dictionary<string, MenuGiven>? values = null;
            if (Given(c, 1))
                values = c.GetArgument(1).TryRead<LuaTable>(out var with) ? RowOf(c, with, "menu.open")
                    : throw LuaSandbox.Error(c, $"bad argument #2 to 'menu.open' (a table of the menu's values expected, got {LuaSandbox.Name(c.GetArgument(1))})");
            Ask(c, new ScriptOp.MenuOpen(id, values));
            Forget(Now(c));
            return c.Return();
        }),
        ["close"] = Function("menu.close", c =>
        {
            Ask(c, new ScriptOp.MenuClose());
            Forget(Now(c));
            return c.Return();
        }),
        ["set"] = Function("menu.set", c =>
        {
            var name = LuaSandbox.StringArgument(c, 0, "menu.set");
            var value = c.ArgumentCount > 1 ? c.GetArgument(1) : LuaValue.Nil;
            var set = value.TryRead<LuaTable>(out var rows) ? new ScriptOp.MenuSet(name, null, RowsOf(c, rows))
                : new ScriptOp.MenuSet(name, value.Type == LuaValueType.Nil ? (MenuGiven?)null : GivenOf(c, value, name, "menu.set"));
            // Of the menu that's there, what's wrong with it is said at once, at its line.
            if (Now(c) is { IsOtherMenu: false } now && Current(now) is { } there && MenuModels.WhyNotSet(there.Record, set) is { } why)
                throw LuaSandbox.Error(c, why);
            Ask(c, set);
            Now(c).MenuValues[name] = set;
            return c.Return();
        }),
        ["get"] = Function("menu.get", c =>
        {
            var (name, now) = (LuaSandbox.StringArgument(c, 0, "menu.get"), Now(c));
            var there = now.IsOtherMenu ? null : Current(now);
            if (now.MenuValues.TryGetValue(name, out var set))
                return c.Return(set.Rows is { } rows ? Listed(rows) : set.To is { } to ? ValueOf(to) : LuaValue.Nil);
            if (there is null)
                return c.Return(LuaValue.Nil);
            if (!there.IsList(name))
                return c.Return(there.Record.Values?.ContainsKey(name) == true ? Told(there.Value(name)) : throw LuaSandbox.Error(c, $"{there.Record.Id} has no value called \"{name}\""));
            var list = new LuaTable();
            for (var i = 0; i < there.RowsOf(name); i++)
                list[i + 1] = RowOf(there, name, i);
            _sandbox!.Charge(there.RowsOf(name));
            return c.Return(list);
        }),
    };

    private CustomMenu? Current(Running now) => now.Call.Menu is { IsClosed: false } own ? own : now.World is GameState game ? game.Menus.Current : null;

    private static void Forget(Running now)
    {
        now.MenuValues.Clear();
        now.IsOtherMenu = true;
    }

    /// <summary>A list's rows, given as a list of tables.</summary>
    internal static List<IReadOnlyDictionary<string, MenuGiven>> RowsOf(LuaFunctionExecutionContext c, LuaTable rows)
    {
        if (rows.ArrayLength > MenuOwnValue.MostRows)
            throw LuaSandbox.Error(c, $"bad argument #2 to 'menu.set' ({rows.ArrayLength} rows given, and {MenuOwnValue.MostRows} is the most)");
        if (rows.HashMapCount > 0)
            throw LuaSandbox.Error(c, "bad argument #2 to 'menu.set' (a list's rows are a list of tables, { { name = \"one\" }, { name = \"two\" } })");
        var list = new List<IReadOnlyDictionary<string, MenuGiven>>(rows.ArrayLength);
        for (var i = 1; i <= rows.ArrayLength; i++)
            list.Add(rows[i].TryRead<LuaTable>(out var row) ? RowOf(c, row, "menu.set") : throw LuaSandbox.Error(c, $"bad argument #2 to 'menu.set' (row {i} is a table of its values, got {LuaSandbox.Name(rows[i])})"));
        return list;
    }

    private static Dictionary<string, MenuGiven> RowOf(LuaFunctionExecutionContext c, LuaTable row, string function)
    {
        var values = new Dictionary<string, MenuGiven>(StringComparer.Ordinal);
        foreach (var (key, value) in row)
        {
            if (!key.TryRead<string>(out var name))
                throw LuaSandbox.Error(c, $"bad argument #2 to '{function}' (its values go by their names, {{ name = \"one\" }})");
            values[name] = GivenOf(c, value, name, function);
            if (values.Count > MenuOwnValue.Most)
                throw LuaSandbox.Error(c, $"bad argument #2 to '{function}' ({MenuOwnValue.Most} values is the most)");
        }
        return values;
    }

    private static MenuGiven GivenOf(LuaFunctionExecutionContext c, LuaValue value, string name, string function) => value.Type switch
    {
        LuaValueType.String => new MenuGiven(value.Read<string>()),
        LuaValueType.Number => new MenuGiven(null, value.Read<double>()),
        LuaValueType.Boolean => new MenuGiven(null, Flag: value.ToBoolean()),
        _ => throw LuaSandbox.Error(c, $"bad argument #2 to '{function}' ({name} is words, a number, or true or false, got {LuaSandbox.Name(value)})"),
    };

    private static LuaValue ValueOf(MenuGiven given) => given.Text is { } text ? text : given.Number is { } number ? number : given.Flag ?? false;

    private static LuaTable Listed(IReadOnlyList<IReadOnlyDictionary<string, MenuGiven>> rows)
    {
        var list = new LuaTable();
        for (var i = 0; i < rows.Count; i++)
        {
            var row = new LuaTable();
            foreach (var (name, given) in rows[i])
                row[name] = ValueOf(given);
            list[i + 1] = row;
        }
        return list;
    }

    /// <summary>What a row of a menu's list has, for a handler, fresh for it.</summary>
    private static LuaTable RowOf(CustomMenu menu, string list, int row)
    {
        var values = new LuaTable();
        foreach (var name in menu.RowOf(list))
            values[name] = Told(menu.Value(list, row, name));
        return values;
    }

    /// <summary>A menu's value as Lua has it.</summary>
    internal static LuaValue Told(object? value) => value switch
    {
        string text => text,
        int number => number,
        float number => number,
        bool flag => flag,
        RecordId id => id.ToString(),
        _ => LuaValue.Nil,
    };
}
