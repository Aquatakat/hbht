using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>
/// A menu's record made ready to lay out in a style: the elements of that, from its root, in each other, in order, with their looks and fonts found. What <see cref="PluginSet.Validate"/> would refuse, which only the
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
        public MenuLookRecord? Look { get; init; }
        public RecordId Font { get; init; }

        /// <summary>How many times its record's size the font is.</summary>
        public float FontScale { get; init; } = 1;

        /// <summary>How its text is measured, or null for one without.</summary>
        public TextLayout? Layout { get; init; }

        /// <summary>Its text's words and names.</summary>
        public IReadOnlyList<MenuTextPart> Text { get; init; } = [];

        /// <summary>The controls whose buttons its text shows, each once.</summary>
        public IReadOnlyList<string> Buttons { get; init; } = [];

        /// <summary>What a button's name is drawn in, where its look says.</summary>
        public CapParts? Cap { get; init; }

        /// <summary>Whether it's drawn anywhere but where it's laid out, or in another colour, or goes there by a glide.</summary>
        public bool Moves { get; } = element is { Glide: > 0 } or { Shift: not null } or { Orbit: not null } or { Turn: not null } or { Tint: not null } or { Change: not null };

        /// <summary>For a list that scrolls, what of a row's own values, and what else, those in it go by, as how tall a row is does.</summary>
        public IReadOnlyList<string> RowNames { get; private set; } = [];
        public IReadOnlyList<string> OtherNames { get; private set; } = [];

        /// <summary>Finds those, once what's in it is there.</summary>
        public void FindNames()
        {
            if (Element is not { Rows: { } rows, Scroll: not null })
                return;
            var isRows = All(Parts).SelectMany(p => NamesIn(p.Element).Concat(p.Text.Where(t => t.IsName).Select(t => t.Text))).Distinct().ToLookup(n => n.StartsWith(rows.As + ".", StringComparison.Ordinal));
            (RowNames, OtherNames) = ([.. isRows[true]], [.. isRows[false].Where(n => MenuButtonNames.ActionOf(n) is null)]);
        }

        private static IEnumerable<string> NamesIn(MenuElement e) =>
            new[] { e.Visible?.Bind, e.Width?.Bind, e.Height?.Bind, e.MinWidth?.Bind, e.MinHeight?.Bind, e.MaxWidth?.Bind, e.MaxHeight?.Bind, e.Image?.Bind }.OfType<string>();

        /// <summary>Whether its opacity is worked out as it's drawn, as it glides or goes by a moving value.</summary>
        public bool Fades { get; init; }
    }

    /// <summary>The look of a button's box, with its font found and how its name is measured.</summary>
    internal sealed record CapParts(MenuLookRecord? Look, RecordId Font, float FontScale, TextLayout? Layout);

    private MenuPlan(MenuRecord menu, MenuStyleRecord style, int height, List<Part> parts) =>
        (Menu, Style, Height, Scale, Parts, HasButtons) = (menu, style, height, ScaleOf(style, height), parts, All(parts).Any(p => p.Buttons.Count > 0));

    public MenuRecord Menu { get; }

    /// <summary>The style of the menu's own that's shown, which is the one that's picked or what answers to it (<see cref="MenuStyles.In"/>).</summary>
    public MenuStyleRecord Style { get; }

    /// <summary>How many of its units tall the menu's screen is.</summary>
    public int Height { get; }

    /// <summary>How many of its units there are to a pixel of a screen of the style's lines, which is what a font and a picture are sized in (docs/systems/menus.md#units).</summary>
    public float Scale { get; }

    private static float ScaleOf(MenuStyleRecord style, int height) => (float)height / Math.Max(style.Lines, 1);

    /// <summary>What's on the screen itself: the style's root, or where a menu that's refused has none, all that's in nothing.</summary>
    public List<Part> Parts { get; }

    /// <summary>The elements that show the minimap, as each does it at a pace of its own, there or not.</summary>
    public IEnumerable<Part> Maps => All(Parts).Where(p => p.Element.Map is not null);

    /// <summary>Whether any of its texts shows a button.</summary>
    public bool HasButtons { get; }

    private static IEnumerable<Part> All(List<Part> parts) => parts.SelectMany(p => All(p.Parts).Prepend(p));

    /// <param name="picked">The style that's picked, whose looks are used whichever of the menu's own is shown.</param>
    /// <param name="declared">What its model declares, or null for what its kind's does.</param>
    public static MenuPlan Of(PluginSet plugins, MenuRecord menu, MenuStyleRecord picked, MenuModel? declared = null)
    {
        var own = MenuStyles.In(plugins, menu, picked);
        var root = own?.Its.Root is { } named && menu.Elements.TryGetValue(named, out var top) && top.Parent is null ? named : null;
        var under = menu.Elements.Take(MenuRecord.MostElements).ToLookup(e => e.Value.Parent ?? "", StringComparer.Ordinal);
        var main = plugins.TrySingleton<GameRecord>()?.MainFont ?? RecordId.Decimal(RecordTypes.Font, 0);
        var model = declared ?? MenuModels.Of(menu.Kind);
        var (style, height) = (own?.Style ?? picked, Math.Clamp(own?.Its.Height ?? picked.Lines, 1, MenuRecord.MostHeight));
        var scale = ScaleOf(style, height);
        // From the screen down, so that what's in a ring, or in nothing, is never come to.
        return new MenuPlan(menu, style, height, In("", 0, inRow: false));

        List<Part> In(string parent, int deep, bool inRow)
        {
            var parts = new List<Part>();
            if (deep >= MenuRecord.MostDeep)
                return parts;
            foreach (var (name, element) in MenuOutline.InOrder(under[parent].Where(e => e.Key.Length > 0 && (deep > 0 || root is null || e.Key == root))))
            {
                if (element.Rows is not null && inRow)
                    continue;
                var look = element.Look is { Type: RecordTypes.MenuLook } id ? LookOf(id) : null;
                var (font, fontScale, layout) = FontOf(look);
                IReadOnlyList<MenuTextPart> text = element.Text is null ? [] : MenuTemplate.Parts(element.Text, out _);
                List<string> buttons = [.. text.Where(t => t.IsName).Select(t => MenuButtonNames.ActionOf(t.Text)).OfType<string>().Distinct().Take(MenuButtons.Most)];
                var part = new Part(name, element)
                {
                    Look = look, Font = font, FontScale = fontScale, Layout = element.Text is null ? null : layout(), Text = text, Buttons = buttons,
                    Cap = buttons.Count > 0 && look?.Buttons?.Cap is { Type: RecordTypes.MenuLook } cap && LookOf(cap) is { } its && FontOf(its) is var (capFont, capScale, capLayout) ? new(its, capFont, capScale, capLayout()) : null,
                    Fades = element.Opacity is { Bind: { } fades } && (element.Glide > 0 || model.Value(fades) is { IsMoving: true }),
                };
                part.Parts.AddRange(In(name, deep + 1, inRow || element.Rows is not null));
                part.FindNames();
                parts.Add(part);
            }
            return parts;
        }

        (RecordId Font, float Scale, Func<TextLayout?> Layout) FontOf(MenuLookRecord? look)
        {
            var font = look?.Font is { Type: RecordTypes.Font } named ? named : main;
            var faces = plugins.Faces(font);
            // A size is the outline's in place of its own, and what fills in for it is that much larger with it.
            var fontScale = look?.Size is { } size && faces is [{ Outline: { } outline }, ..] ? (float)Math.Clamp(size, 1, MenuRecord.MostTextSize) / Math.Max(outline.Size, 1) : scale;
            return (font, fontScale, () => faces.Count == 0 ? null : TextLayout.Of(plugins, font, fontScale));
        }

        MenuLookRecord? LookOf(RecordId id) => (MenuStyles.LookFor(id, picked) is { Type: RecordTypes.MenuLook } by && by != id ? plugins.TryGet<MenuLookRecord>(by) : null) ?? plugins.TryGet<MenuLookRecord>(id);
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
