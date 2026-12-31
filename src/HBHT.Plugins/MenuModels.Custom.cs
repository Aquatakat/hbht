using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <content>What a menu of a mod's own has besides what it declares (docs/systems/menus.md#a-menu-of-a-mods-own).</content>
public static partial class MenuModels
{
    /// <summary>What any menu of a mod's own can ask for without saying so, and the list that the stick moves in.</summary>
    public const string Close = "close", Focus = "focus";

    /// <summary>What the trek HUD has that means the same anywhere in the game.</summary>
    private static string[] Anywhere => [Outdoors, Sky, Hour, Time, Date, MoonPhase, MoonWaxing, MoonPicture, Gold];

    /// <summary>Every kind's model with that of mods' own before the parts', which is last.</summary>
    private static IReadOnlyList<MenuModel> WithCustom(IReadOnlyList<MenuModel> all) => [.. all.SkipLast(1), CustomOf(all.First(m => m.Kind == MenuKind.TrekHud)), all[^1]];

    private static MenuModel CustomOf(MenuModel hud) => new(MenuKind.Custom, "a menu of a mod's own",
        [
            .. hud.Values.Where(v => Anywhere.Contains(v.Name)),
            new(Focus, MenuValueKind.Text, "The list that the stick moves in now, by its name, of those it declares with a cursor. Empty where there's none."),
        ],
        hud.Lists, Commands: [new(Close, "Closes the menu.")]);

    /// <summary>What a menu of a mod's own knows and can ask for: what every one does, and what it declares that isn't called the same.</summary>
    private static MenuModel WithDeclared(MenuRecord menu, MenuModel model)
    {
        var values = Declared(menu.Values).Where(v => model.Value(v.Key) is null && model.List(v.Key) is null).ToLookup(v => v.Value.Kind == MenuOwnKind.List);
        return new(model.Kind, model.What, [.. model.Values, .. values[false].Select(ValueOf)], [.. model.Lists, .. values[true].Select(ListOf)], model.HasMap,
            [.. model.Commands, .. (menu.Commands ?? new Dictionary<string, MenuOwnCommand>()).Where(c => c.Value is not null && c.Key != Close).Take(MenuOwnValue.Most)
                .Select(c => new MenuCommandInfo(c.Key, c.Value.Label ?? "", c.Value.Takes, c.Value.Takes == MenuCommandTakes.Row ? c.Value.List : null))]);
    }

    /// <summary>The values that a menu declares and that can be read, by name: a half-written one is none.</summary>
    public static IEnumerable<KeyValuePair<string, MenuOwnValue>> Declared(IReadOnlyDictionary<string, MenuOwnValue>? values) =>
        (values ?? new Dictionary<string, MenuOwnValue>()).Where(v => v.Value is not null && v.Key.Length > 0).Take(MenuOwnValue.Most);

    /// <summary>Why a menu's value can't be set to something, or null where it can.</summary>
    public static string? WhyNotSet(MenuRecord menu, ScriptOp.MenuSet to) => MenuRules.SetProblem(menu, to);

    /// <summary>Why a list can't have some rows, or null where it can.</summary>
    public static string? WhyNotRows(string name, MenuOwnValue list, IReadOnlyList<IReadOnlyDictionary<string, MenuGiven>> rows) => MenuRules.RowsProblem(name, list, rows);

    private static MenuValueInfo ValueOf(KeyValuePair<string, MenuOwnValue> its) =>
        new(its.Key, MenuOwnValue.KindOf(its.Value.Kind), its.Value.Label ?? "", its.Value is { Moves: true, Kind: MenuOwnKind.Measure });

    private static MenuListInfo ListOf(KeyValuePair<string, MenuOwnValue> its) => new(its.Key, its.Value.Label ?? "", its.Value.Cursor,
        [.. (its.Value.Row ?? new Dictionary<string, MenuOwnKind>()).Take(MenuOwnValue.Most).Select(r => new MenuValueInfo(r.Key, MenuOwnValue.KindOf(r.Value), ""))], its.Value.Key);
}
