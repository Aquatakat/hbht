using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <content>What a menu's own Lua gives it besides its model (docs/systems/menus.md#a-menus-lua).</content>
public static partial class MenuModels
{
    /// <summary>What a menu knows and can ask for with what its Lua adds, where that isn't called what the model's is.</summary>
    private static MenuModel WithOwn(MenuRecord menu, MenuModel model)
    {
        var values = Declared(menu.Own).Where(v => model.Value(v.Key) is null && model.List(v.Key) is null).ToLookup(v => v.Value.Kind == MenuOwnKind.List);
        var presses = (menu.Lua?.Presses ?? new Dictionary<string, MenuOwnPress>()).Where(p => p.Value is not null && model.Command(p.Key) is null).Take(MenuOwnValue.Most);
        return new(model.Kind, model.What, [.. model.Values, .. values[false].Select(ValueOf)], [.. model.Lists, .. values[true].Select(ListOf)], model.HasMap,
            [.. model.Commands, .. presses.Select(p => new MenuCommandInfo(p.Key, p.Value.Label ?? "", p.Value.Takes, p.Value.Takes == MenuCommandTakes.Row ? p.Value.List : null) { IsLua = true })]);
    }
}
