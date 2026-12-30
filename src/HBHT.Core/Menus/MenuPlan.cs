using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>
/// A menu's record made ready to lay out: its elements in each other, in order, with their styles and fonts found. What <see cref="PluginSet.Validate"/> would refuse, which only the
/// editor lets this far, is left out or taken as nothing, so that what's sound of a broken menu still shows and laying it out always ends.
/// </summary>
internal sealed class MenuPlan
{
    /// <summary>An element, with what it's made of looked up.</summary>
    internal sealed class Part(string name, MenuElement element)
    {
        public string Name { get; } = name;
        public MenuElement Element { get; } = element;
        public List<Part> Parts { get; } = [];
        public MenuStyleRecord? Style { get; init; }
        public RecordId Font { get; init; }

        /// <summary>How its text is measured, or null for one without.</summary>
        public TextLayout? Layout { get; init; }

        /// <summary>Its text's words and names.</summary>
        public IReadOnlyList<MenuTextPart> Text { get; init; } = [];
    }

    private MenuPlan(MenuRecord menu, List<Part> parts) => (Menu, Parts) = (menu, parts);

    public MenuRecord Menu { get; }

    /// <summary>What's on the screen itself.</summary>
    public List<Part> Parts { get; }

    public static MenuPlan Of(PluginSet plugins, MenuRecord menu)
    {
        var under = menu.Elements.Take(MenuRecord.MostElements).ToLookup(e => e.Value.Parent ?? "", StringComparer.Ordinal);
        var main = plugins.TrySingleton<GameRecord>()?.MainFont ?? RecordId.Decimal(RecordTypes.Font, 0);
        // From the screen down, so that what's in a ring, or in nothing, is never come to.
        return new MenuPlan(menu, In("", 0, inRow: false));

        List<Part> In(string parent, int deep, bool inRow)
        {
            var parts = new List<Part>();
            if (deep >= MenuRecord.MostDeep)
                return parts;
            foreach (var (name, element) in under[parent].Where(e => e.Key.Length > 0).OrderBy(e => e.Value.Order).ThenBy(e => e.Key, StringComparer.Ordinal))
            {
                if (element.Rows is not null && inRow)
                    continue;
                var style = element.Style is { Type: RecordTypes.MenuStyle } id ? plugins.TryGet<MenuStyleRecord>(id) : null;
                var font = style?.Font is { Type: RecordTypes.Font } named ? named : main;
                var part = new Part(name, element)
                {
                    Style = style, Font = font, Layout = element.Text is null || plugins.Faces(font).Count == 0 ? null : TextLayout.Of(plugins, font),
                    Text = element.Text is null ? [] : MenuTemplate.Parts(element.Text, out _),
                };
                part.Parts.AddRange(In(name, deep + 1, inRow || element.Rows is not null));
                parts.Add(part);
            }
            return parts;
        }
    }

    /// <summary>
    /// The menu used for a kind: the one the game record names, or where that isn't one of the kind that can be read, as in a mod that's being written, the base game's own. Null
    /// only where there isn't even that.
    /// </summary>
    public static MenuRecord? Used(PluginSet plugins, MenuKind kind)
    {
        if (plugins.TrySingleton<GameRecord>()?.Menus?.TryGetValue(kind, out var id) == true && id.Type == RecordTypes.Menu && plugins.TryGet<MenuRecord>(id) is { } menu && menu.Kind == kind)
            return menu;
        return plugins.All<MenuRecord>().FirstOrDefault(m => m.Kind == kind && m.Id.Namespace == RecordId.BaseNamespace);
    }
}
