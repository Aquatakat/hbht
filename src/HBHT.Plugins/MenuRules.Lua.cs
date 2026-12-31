using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <content>What a menu's Lua asks of it (docs/systems/menus.md#a-menus-lua).</content>
internal static partial class MenuRules
{
    private sealed partial class Checker
    {
        private IEnumerable<(string, string)> LuaRules()
        {
            if (menu.Kind == MenuKind.Part)
            {
                if (menu.Lua is not null || menu.Own is { Count: > 0 })
                    yield return (menu.Lua is not null ? "lua" : "own", "A part has no Lua of its own: the menu that holds it has, and tells it what it is.");
                yield break;
            }
            // What it knows before its Lua adds to it.
            var there = MenuModels.For(menu with { Own = null, Lua = null, Tracks = null });
            foreach (var problem in Declares("own", menu.Own, there, mayMove: true))
                yield return problem;
            foreach (var (name, its) in menu.Own ?? new Dictionary<string, MenuOwnValue>())
            {
                if (its is { Cursor: true })
                    yield return ($"own.{name}.cursor", "A list that the menu's Lua makes has no cursor, as the cursor is the game's. What's in a row can ask for something by its press.");
            }
            if (menu.Lua is not { } lua)
            {
                if (menu.Own is { Count: > 0 })
                    yield return ("own", "Nothing sets these: they're for the menu's Lua, and it has none. \"lua\" names a file.");
                yield break;
            }
            if (!LuaFiles.TryParse(lua.File, out _, out _))
                yield return ("lua.file", $"\"{lua.File}\" isn't a Lua file: it's a plugin's ID, a colon and the file's place in that plugin's {LuaFiles.Folder} folder, such as my_mod:hud.lua.");
            else if (set.Lua.Get(lua.File).Problem is { } broken)
                yield return ("lua.file", broken);
            if (lua.Has is not { Count: > 0 })
                yield return ("lua.has", $"This says which functions the file has, so that they're called: any of {string.Join(", ", Enum.GetNames<MenuLuaCall>())}.");
            foreach (var (call, i) in (lua.Has ?? []).Select((c, i) => (c, i)))
            {
                if (!Enum.IsDefined(call))
                    yield return ($"lua.has[{i}]", $"A function is one of {string.Join(", ", Enum.GetNames<MenuLuaCall>())}.");
                else if (lua.Has!.Take(i).Contains(call))
                    yield return ($"lua.has[{i}]", $"{call} is there twice.");
            }
            if (lua.Presses?.Count > MenuOwnValue.Most)
                yield return ("lua.presses", $"A menu has at most {MenuOwnValue.Most} of these, and this has {lua.Presses.Count}.");
            if (lua.Presses is { Count: > 0 } && lua.Has?.Contains(MenuLuaCall.Pressed) != true)
                yield return ("lua.presses", $"The file is told of these by its function pressed, which \"has\" doesn't say it has: add {MenuLuaCall.Pressed} to that.");
            var buttons = (menu.Commands ?? new Dictionary<string, MenuOwnCommand>()).Where(c => c.Value?.Button is not null).DistinctBy(c => c.Value.Button).ToDictionary(c => c.Value.Button!.Value, c => c.Key);
            foreach (var (name, its) in lua.Presses ?? new Dictionary<string, MenuOwnPress>())
            {
                var at = $"lua.presses.{name}";
                if (its is null)
                    continue;
                if (!OwnName().IsMatch(name))
                    yield return (at, $"\"{name}\" can't be what a press is called: {OwnNameIs}");
                else if (there.Command(name) is not null || name == MenuModels.Back)
                    yield return (at, $"{name} is something the game does already: call this something else. The menu's Lua can ask for that by menu.ask.");
                if (its.Takes == MenuCommandTakes.Row && (its.List is not { } list || _model.List(list) is null))
                    yield return ($"{at}.list", its.List is null ? $"{name} takes a row, so it has to say of which list." : $"The menu has no list called \"{its.List}\".{Forms.TypedPath.Likely(its.List, [.. _model.Lists.Select(l => l.Name)])}");
                else if (its.Takes != MenuCommandTakes.Row && its.List is not null)
                    yield return ($"{at}.list", $"{name} takes no row, so it has no list: have it take one, or take the list out.");
                if (its.Button is not { } button)
                    continue;
                if (!Enum.IsDefined(button))
                    yield return ($"{at}.button", $"A button is {string.Join(", ", Enum.GetNames<MenuOwnButton>())}.");
                else if (menu.Kind != MenuKind.Custom)
                    yield return ($"{at}.button", $"The buttons in {_model.What} are the game's, so this is only for a pointer. Only a menu whose kind is {MenuKind.Custom} has buttons to give.");
                else if (its.Takes == MenuCommandTakes.Share || its.Takes == MenuCommandTakes.Row && _model.List(its.List ?? "") is { HasCursor: false })
                    yield return ($"{at}.button", $"A button can't say {(its.Takes == MenuCommandTakes.Share ? "how far across an element it was pressed" : $"which row, as {its.List} has no cursor")}.");
                else if (!buttons.TryAdd(button, name))
                    yield return ($"{at}.button", $"{button} does {buttons[button]} already.");
            }
        }
    }
}
