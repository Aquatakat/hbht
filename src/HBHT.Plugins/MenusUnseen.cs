using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>What a mod changes of a menu that isn't shown, as another mod has the game use one of its own in that place.</summary>
/// <param name="Plugin">The mod whose changes aren't seen.</param>
/// <param name="Menu">The menu that it changes.</param>
/// <param name="By">The mod that put another there.</param>
/// <param name="Used">The one that's used.</param>
public sealed record UnseenMenuPatch(string Plugin, RecordId Menu, string By, RecordId Used)
{
    public override string ToString() => $"What {Plugin} changes of {Menu} isn't seen, as {By} has the game use {Used} in its place.";
}

/// <summary>
/// Finds the patches of menus that do nothing beside another mod's menu (docs/systems/menus.md#two-mods-and-one-menu). No field is changed twice, so none of them is a <see cref="FieldConflict"/>.
/// </summary>
public static class MenusUnseen
{
    /// <summary>All there are among the plugins of a set, in the order they load.</summary>
    public static IReadOnlyList<UnseenMenuPatch> In(PluginSet plugins)
    {
        if (plugins.TrySingleton<GameRecord>() is not { Menus: { } used } game)
            return [];
        var patched = plugins.IdsOf(RecordTypes.Menu).Select(id => (Id: id, By: plugins.Patchers(id).Where(p => p != RecordId.BaseNamespace).ToList())).Where(p => p.By.Count > 0).ToList();
        if (patched.Count == 0)
            return [];
        var shown = new HashSet<RecordId>();
        foreach (var id in used.Values.Concat(game.Alongside?.Where(a => a.Value is not null).Select(a => a.Key) ?? []))
            Holds(id, shown);
        // An op brings one of a mod's own up, whatever the game uses.
        foreach (var menu in plugins.IdsOf(RecordTypes.Menu).Where(id => plugins.TryGet<MenuRecord>(id) is { Kind: MenuKind.Custom }))
            Holds(menu, shown);

        var found = new List<UnseenMenuPatch>();
        foreach (var (id, by) in patched.Where(p => !shown.Contains(p.Id)))
        {
            foreach (var plugin in by)
            {
                if (KindsOf(id).Select(kind => Replaced(kind, plugin)).FirstOrDefault(r => r is not null) is { } replaced)
                    found.Add(new UnseenMenuPatch(plugin, id, replaced.By, replaced.Used));
            }
        }
        return [.. found.OrderBy(f => plugins.LoadIndex(f.Plugin)).ThenBy(f => f.Menu.ToString(), StringComparer.Ordinal)];

        // Who had the game use another menu for a kind, if that's another mod.
        (string By, RecordId Used)? Replaced(MenuKind kind, string plugin) =>
            used.TryGetValue(kind, out var its) && plugins.Setters(game.Id, $"menus.{kind}") is [.., var by] && by != RecordId.BaseNamespace && by != plugin ? (by, its) : null;

        // What a menu is for: its kind, or for a part, that of each that holds it.
        IEnumerable<MenuKind> KindsOf(RecordId id) => plugins.TryGet<MenuRecord>(id) is not { } menu ? [] : menu.Kind != MenuKind.Part ? [menu.Kind]
            : plugins.IdsOf(RecordTypes.Menu).Where(m => plugins.TryGet<MenuRecord>(m) is { Kind: not (MenuKind.Part or MenuKind.Custom) } && Holds(m, []).Contains(id)).Select(m => plugins.Get<MenuRecord>(m).Kind).Distinct();

        // A menu and every part in it, each once.
        HashSet<RecordId> Holds(RecordId id, HashSet<RecordId> all)
        {
            if (!all.Add(id) || plugins.TryGet<MenuRecord>(id) is not { Elements: { } elements })
                return all;
            foreach (var part in elements.Values.Select(e => e?.Menu).OfType<RecordId>())
                Holds(part, all);
            return all;
        }
    }
}
