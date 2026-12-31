using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>The HUDs that are shown with the game's own (<see cref="GameRecord.Alongside"/>, docs/systems/menus.md#more-than-one-hud).</summary>
public static class HudsAlongside
{
    /// <summary>Those of a kind, in the order they're drawn over the one that the game uses.</summary>
    public static IReadOnlyList<MenuRecord> Of(PluginSet plugins, MenuKind kind)
    {
        if (plugins.TrySingleton<GameRecord>() is not { Alongside: { Count: > 0 } alongside } game)
            return [];
        return [.. alongside.Where(a => a.Value is not null && game.Menus?.GetValueOrDefault(kind) != a.Key).OrderBy(a => a.Value.Order).ThenBy(a => a.Key.ToString(), StringComparer.Ordinal)
            .Select(a => plugins.TryGet<MenuRecord>(a.Key)).OfType<MenuRecord>().Where(m => m.Kind == kind)];
    }
}
