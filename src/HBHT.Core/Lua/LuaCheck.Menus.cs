using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Lua;

/// <content>A menu's own Lua (docs/systems/menus.md#a-menus-lua): what it asks its menu for, and which of its functions the menu says it has.</content>
public static partial class LuaCheck
{
    private sealed partial class Looking
    {
        private void Menus()
        {
            if (menus.Count == 0)
                return;
            if (callers.Count > 0)
            {
                _mistakes.Add(new LuaMistake(0, 0, $"It's {RecordNames.Of(catalog, menus[0].Id)}'s own Lua, and {callers[0].InWords(catalog)}, calls it as a handler. A menu's own has only its menu to call, so the two are to be in files of their own."));
                return;
            }
            foreach (var call in source.Calls)
            {
                if (call.Method is null && FunctionOf(call.Function) is { Table: "menu" } function && call.Arguments is [var first, ..] && source.TextOf(first) is { IsJoined: false } name)
                    Asked(function.Name, name);
            }
            foreach (var each in Enum.GetValues<MenuLuaCall>())
            {
                var named = MenuLua.NameOf(each);
                if (source.Handlers?.TryGetValue(named, out var its) == true && its.NameAt > 0 && menus.All(m => m.Lua!.Has?.Contains(each) != true))
                    _mistakes.Add(new LuaMistake(its.NameAt, its.NameAt + (its.Name?.Length ?? 0), $"{RecordNames.Of(catalog, menus[0].Id)} doesn't say in its lua that this has {each}, so it's never called."));
            }
        }

        private void Asked(string function, LuaString name)
        {
            foreach (var menu in menus)
            {
                var all = MenuModels.For(menu);
                var (own, known) = (menu.Own?.Keys.ToList() ?? [], NamesFor(function, menu));
                if (known.Contains(name.Value) || function == "get" && MenuModels.NamedValue(catalog.Plugins, menu.Kind, name.Value) is not null)
                    continue;
                if (function == "set" && (all.Value(name.Value) ?? (object?)all.List(name.Value)) is not null)
                {
                    Say(name, $"{name.Value} is the game's to say. A menu's Lua sets only what its menu has as its own{(own.Count == 0 ? ", which is nothing yet" : $": {string.Join(", ", own)}")}.");
                    return;
                }
                var near = TypedPath.Nearest(name.Value, [.. known]);
                Say(name, $"{RecordNames.Of(catalog, menu.Id)} has no {function switch { "count" or "cursor" => "list", "ask" => "command", _ => "value" }} called “{name.Value}”.{TypedPath.Likely(name.Value, [.. known])}", Instead(near, name.Start + 1, name.End - 1));
                return;
            }
        }
    }

    /// <summary>The names that a function of a menu's own Lua can be given first.</summary>
    internal static IReadOnlyList<string> NamesFor(string function, MenuRecord menu)
    {
        var model = MenuModels.For(menu);
        bool IsIts(string name) => menu.Values?.ContainsKey(name) == true;
        // The menu's own before what the game has.
        return function switch
        {
            "set" => [.. menu.Own?.Keys ?? []],
            "count" or "cursor" => [.. model.Lists.Select(l => l.Name).OrderByDescending(IsIts)],
            "ask" => [.. (model.Commands ?? []).Where(c => !c.IsLua).Select(c => c.Name)],
            "get" => [.. model.Values.Select(v => v.Name).Concat(model.Lists.Select(l => l.Name)).OrderByDescending(IsIts)],
            _ => [],
        };
    }
}
