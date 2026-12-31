using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>The parts that menus hold (docs/systems/menus.md#parts), for whoever changes a menu or checks one.</summary>
public static class MenuParts
{
    /// <summary>The part that an element holds, or null for none that's there.</summary>
    public static MenuRecord? In(PluginSet plugins, MenuElement? element) =>
        element?.Menu is { Type: RecordTypes.Menu } id && plugins.TryGet<MenuRecord>(id) is { Kind: MenuKind.Part, Elements: not null } part ? part : null;

    /// <summary>The element of a part that all goes in that's in what holds it, or null for a part without one.</summary>
    public static MenuElement? SlotOf(MenuRecord part) => part.Elements?.Values.FirstOrDefault(o => o is { Slot: true, Menu: null });

    /// <summary>What everything in an element is really in: the element, or where that holds a part, the part's slot.</summary>
    public static MenuElement? RoomOf(PluginSet plugins, MenuElement? holder) => In(plugins, holder) is { } part && SlotOf(part) is { } slot ? slot : holder;

    /// <summary>What's called <c>card.title</c> in a menu, which is an element of a part that one of its own holds, or of a part in that. Null for one of the menu's own, or for none.</summary>
    /// <returns>The part that has it, what it's called there, and the element of the menu's own that holds it all.</returns>
    public static (MenuRecord Part, string Element, string Holder)? Within(PluginSet plugins, MenuRecord menu, string name)
    {
        var (names, of) = (name.Split('.'), menu);
        foreach (var holder in names[..^1])
        {
            if (In(plugins, of.Elements.GetValueOrDefault(holder)) is not { } part)
                return null;
            of = part;
        }
        return names.Length > 1 && of.Elements.ContainsKey(names[^1]) ? (of, names[^1], names[0]) : null;
    }

    /// <summary>Whether what a part is told by a name is a length, in the units of the menu that holds it, as it's a place or a size in the part just as it is.</summary>
    public static bool IsLength(PluginSet plugins, MenuRecord part, string parameter) => IsLength(plugins, part, parameter, MenuRecord.MostDeep);

    private static bool IsLength(PluginSet plugins, MenuRecord part, string parameter, int deep)
    {
        return part.Elements.Values.Any(e => Is(e.X) || Is(e.Y) || Is(e.Width) || Is(e.Height) || Is(e.MinWidth) || Is(e.MaxWidth) || Is(e.MinHeight) || Is(e.MaxHeight)
            || Is(e.Shift?.X) || Is(e.Shift?.Y) || Is(e.Orbit?.Radius) || Is(e.Orbit?.RadiusDown) || Is(e.Clip?.Left) || Is(e.Clip?.Top) || Is(e.Clip?.Right) || Is(e.Clip?.Bottom) || Is(e.Ink?.ShadowX) || Is(e.Ink?.ShadowY)
            || deep > 0 && e.With is { } with && In(plugins, e) is { } inner && with.Any(w => w.Value.Bind == parameter && IsLength(plugins, inner, w.Key, deep - 1)));

        bool Is<T>(MenuValue<T>? value) where T : struct => value is { Stops: null, Each: null } its && its.Bind == parameter;
    }

    /// <summary>What comes before the names of a part's elements and tracks in a menu that holds it, once for each time it does: <c>card.</c>, or by a part between them <c>row.card.</c>.</summary>
    public static IReadOnlyList<string> PrefixesOf(PluginSet plugins, MenuRecord menu, RecordId part)
    {
        var (all, left) = (new List<string>(), MenuRecord.MostInAll);
        Look(menu, "", []);
        return all;

        void Look(MenuRecord of, string prefix, List<RecordId> way)
        {
            foreach (var (name, element) in of.Elements ?? new Dictionary<string, MenuElement>())
            {
                if (--left < 0 || way.Count >= MenuRecord.MostDeep)
                    return;
                if (In(plugins, element) is not { } its || way.Contains(its.Id))
                    continue;
                if (its.Id == part)
                    all.Add($"{prefix}{name}.");
                else
                    Look(its, $"{prefix}{name}.", [.. way, its.Id]);
            }
        }
    }
}
