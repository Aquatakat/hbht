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

        /// <summary>Every look it can have: one, or one for each of its stops where it goes by a value.</summary>
        public IReadOnlyList<LookParts> Looks { get; init; } = [];

        /// <summary>Its text's words and names.</summary>
        public IReadOnlyList<MenuTextPart> Text { get; init; } = [];

        /// <summary>The controls whose buttons its text shows, each once.</summary>
        public IReadOnlyList<string> Buttons { get; init; } = [];

        /// <summary>The look it has where it is.</summary>
        public LookParts LookIn(MenuScope scope) => Element.Look is { Bind: { } bind } look && Looks.Count > 1 ? Looks[Math.Min(MenuBinding.StopOf(scope[bind], look), Looks.Count - 1)] : Looks[0];

        /// <summary>Whether it's drawn anywhere but where it's laid out, or in another colour, or goes there by a glide.</summary>
        public bool Moves { get; } = element is { Glide: > 0 } or { Shift: not null } or { Orbit: not null } or { Turn: not null } or { Tint: not null } or { Change: not null } or { Group: true };

        /// <summary>Whether its box is filled by something that moves, so that it's worked out as it's drawn.</summary>
        public bool FillMoves { get; init; }

        /// <summary>For a list that scrolls, what of a row's own values, and what else, those in it go by, as how tall a row is does.</summary>
        public IReadOnlyList<string> RowNames { get; private set; } = [];
        public IReadOnlyList<string> OtherNames { get; private set; } = [];

        /// <summary>Finds those, once what's in it is there.</summary>
        public void FindNames()
        {
            if (Element is not { Rows: { } rows, Scroll: not null })
                return;
            var isRows = Beside(Parts).SelectMany(p => NamesIn(p.Element).Concat(p.Text.Where(t => t.IsName).Select(t => t.Text))).Distinct().ToLookup(n => n.StartsWith(rows.As + ".", StringComparison.Ordinal));
            (RowNames, OtherNames) = ([.. isRows[true]], [.. isRows[false].Where(n => MenuButtonNames.ActionOf(n) is null)]);
        }

        /// <summary>Some elements with all in them where names mean the same: not those of a part that's held, but what's in its slot.</summary>
        private static IEnumerable<Part> Beside(List<Part> parts) =>
            parts.SelectMany(p => (p.Held is null ? Beside(p.Parts) : Beside(p.Parts).SelectMany(s => Beside(s.Slotted))).Prepend(p));

        private static IEnumerable<string> NamesIn(MenuElement e) =>
            new[] { e.Visible?.Bind, e.Width?.Bind, e.Height?.Bind, e.MinWidth?.Bind, e.MinHeight?.Bind, e.MaxWidth?.Bind, e.MaxHeight?.Bind, e.Image?.Bind, e.Look?.Bind }.Concat((e.With?.Values ?? []).Select(v => v.Bind)).OfType<string>();

        /// <summary>Whether its opacity is worked out as it's drawn, as it glides or goes by a moving value.</summary>
        public bool Fades { get; init; }

        /// <summary>The part it holds, whose elements <see cref="Parts"/> then are, or null.</summary>
        public MenuHeld? Held { get; init; }

        /// <summary>In a part's slot, what's in the element that holds the part, where names mean what they do there.</summary>
        public List<Part> Slotted { get; } = [];
    }

    /// <summary>A look that an element has, with its fonts found and how its text is measured.</summary>
    /// <param name="Look">It, or null for none.</param>
    /// <param name="InRow">What it is in the cursor's row, with the box and the picture that it says are there.</param>
    /// <param name="FontScale">How many times its record's size the font is.</param>
    /// <param name="Layout">How the element's text is measured, or null for one without.</param>
    /// <param name="Cap">What a button's name is drawn in, where the look says.</param>
    /// <param name="Slim">The same look with the game's slim font found and how it's measured, for where the text is too wide, if it says so.</param>
    internal sealed record LookParts(MenuLookRecord? Look, MenuLookRecord? InRow, RecordId Font, float FontScale, TextLayout? Layout, CapParts? Cap, CapParts? Slim);

    /// <summary>The look of a button's box, with its font found and how its name is measured.</summary>
    internal sealed record CapParts(MenuLookRecord? Look, RecordId Font, float FontScale, TextLayout? Layout);

    private MenuPlan(MenuRecord menu, MenuModel model, MenuStyleRecord style, int height, List<Part> parts) =>
        (Menu, Model, Style, Height, Scale, Parts, HasButtons) = (menu, model, style, height, ScaleOf(style, height), parts, All(parts).Any(p => p.Buttons.Count > 0));

    public MenuRecord Menu { get; }

    /// <summary>What's known in it (<see cref="MenuModels.For"/>).</summary>
    public MenuModel Model { get; }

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
    public IEnumerable<Part> Scenes => All(Parts).Where(p => p.Element.Scene is not null);

    public IEnumerable<Part> Maps => All(Parts).Where(p => p.Element.Map is not null);

    /// <summary>Whether any of its texts shows a button.</summary>
    public bool HasButtons { get; }

    private static IEnumerable<Part> All(List<Part> parts) => parts.SelectMany(p => All(p.Parts).Concat(All(p.Slotted)).Prepend(p));

    /// <param name="picked">The style that's picked, whose looks are used whichever of the menu's own is shown.</param>
    /// <param name="declared">What its model declares, or null for what its kind's does.</param>
    public static MenuPlan Of(PluginSet plugins, MenuRecord menu, MenuStyleRecord picked, MenuModel? declared = null)
    {
        var own = MenuStyles.In(plugins, menu, picked);
        var game = plugins.TrySingleton<GameRecord>();
        var main = game?.MainFont ?? RecordId.Decimal(RecordTypes.Font, 0);
        var left = MenuRecord.MostInAll;
        var (style, height) = (own?.Style ?? picked, Math.Clamp(own?.Its.Height ?? picked.Lines, 1, MenuRecord.MostHeight));
        var scale = ScaleOf(style, height);
        // From the screen down, so that what's in a ring, or in nothing, is never come to.
        var whole = new Within(menu, picked, plugins, "", null, declared);
        return new MenuPlan(menu, whole.Model, style, height, In(whole, "", 0, inRow: false));

        List<Part> In(Within its, string parent, int deep, bool inRow)
        {
            var parts = new List<Part>();
            if (deep >= MenuRecord.MostDeep)
                return parts;
            foreach (var (name, element) in MenuOutline.InOrder(its.Under[parent].Where(e => e.Key.Length > 0 && (parent.Length > 0 || its.Root is null || e.Key == its.Root))))
            {
                if (element.Rows is not null && inRow || --left < 0)
                    continue;
                IReadOnlyList<MenuTextPart> text = element.Text is null ? [] : MenuTemplate.Parts(element.Text, out _);
                List<string> buttons = [.. text.Where(t => t.IsName).Select(t => MenuButtonNames.ActionOf(t.Text)).OfType<string>().Distinct().Take(MenuButtons.Most)];
                var held = element.Menu is { Type: RecordTypes.Menu } of && plugins.TryGet<MenuRecord>(of) is { Kind: MenuKind.Part, Elements: not null } there && !its.IsIn(there) ? new Within(there, picked, plugins, $"{its.Prefix}{name}.", its) : null;
                var part = new Part(its.Prefix + name, element)
                {
                    Looks = element.Look is { Bind: not null, Stops: { Count: > 0 } looks } ? [.. looks.Select(s => PartsOf(s.Value, element, buttons.Count > 0))] : [PartsOf(element.Look?.Given, element, buttons.Count > 0)],
                    Text = text, Buttons = buttons,
                    Fades = element.Opacity is { Bind: { } fades } && (element.Glide > 0 || its.Moves(fades)) || element is { Glide: > 0, Enter.Opacity: not null },
                    FillMoves = element.Fill is { Bind: { } fills } && its.Moves(fills),
                    Held = held is null ? null : new MenuHeld(held.Menu, held.Model, element.With ?? new Dictionary<string, MenuValue<MenuGiven>>()),
                };
                var rows = inRow || element.Rows is not null;
                its.Rows = element.Rows ?? its.Rows;
                part.Parts.AddRange(In(held ?? its, held is null ? name : "", deep + 1, rows));
                // What's in the element besides goes in the part's slot. A part without one has nowhere for it.
                if (held is not null && All(part.Parts).FirstOrDefault(p => p.Element is { Slot: true, Menu: null } && held.Menu.Elements.TryGetValue(p.Name[held.Prefix.Length..], out var slot) && slot == p.Element) is { } into)
                    into.Slotted.AddRange(In(its, name, deep + 1, rows));
                if (element.Rows is not null)
                    its.Rows = null;
                part.FindNames();
                parts.Add(part);
            }
            return parts;
        }

        LookParts PartsOf(RecordId? id, MenuElement element, bool hasButtons)
        {
            var look = id is { Type: RecordTypes.MenuLook } its ? LookOf(its) : null;
            var (font, fontScale, layout) = FontOf(look);
            return new LookParts(look, look?.Chosen is { Picture: null, Box: null } or null ? look : InRowOf(look), font, fontScale, element.Text is null ? null : layout(),
                hasButtons && look?.Buttons?.Cap is { Type: RecordTypes.MenuLook } cap && LookOf(cap) is { } box && FontOf(box) is var (capFont, capScale, capLayout) ? new(box, capFont, capScale, capLayout()) : null,
                element is { Text: not null, MaxWidth: not null } && look is { Slim: MenuSlim.TooWide, Font: null } && FontOf(look with { Slim = MenuSlim.Always }) is var (slimFont, slimScale, slimLayout) ? new(look, slimFont, slimScale, slimLayout()) : null);
        }

        static MenuLookRecord InRowOf(MenuLookRecord look) =>
            look with { Box = look.Chosen!.Box ?? look.Box, Slices = look.Chosen.Box is null ? look.Slices : null, Picture = look.Chosen.Picture ?? look.Picture };

        (RecordId Font, float Scale, Func<TextLayout?> Layout) FontOf(MenuLookRecord? look)
        {
            var font = look?.Font is { Type: RecordTypes.Font } named ? named : look is { Slim: MenuSlim.Always } ? game?.SlimFont ?? main : main;
            var faces = plugins.Faces(font);
            // A size is the outline's in place of its own, and what fills in for it is that much larger with it.
            var fontScale = look?.Size is { } size && faces is [{ Outline: { } outline }, ..] ? (float)Math.Clamp(size, 1, MenuRecord.MostTextSize) / Math.Max(outline.Size, 1) : scale;
            return (font, fontScale, () => faces.Count == 0 ? null : TextLayout.Of(plugins, font, fontScale));
        }

        MenuLookRecord? LookOf(RecordId id) => (MenuStyles.LookFor(id, picked) is { Type: RecordTypes.MenuLook } by && by != id ? plugins.TryGet<MenuLookRecord>(by) : null) ?? plugins.TryGet<MenuLookRecord>(id);
    }

    /// <summary>A menu's own elements, or those of a part in it, on the way to being made ready.</summary>
    /// <param name="prefix">What comes before its elements' names: the elements that hold it, each with a dot after.</param>
    /// <param name="declared">What its model declares, or null for what its kind's does.</param>
    private sealed class Within(MenuRecord menu, MenuStyleRecord picked, PluginSet plugins, string prefix, Within? above, MenuModel? declared = null)
    {
        public MenuRecord Menu { get; } = menu;
        public MenuModel Model { get; } = MenuModels.For(menu, declared);
        public string Prefix { get; } = prefix;

        /// <summary>The element that the style shows, or null for all that are in no other, as in a part that says nothing of styles.</summary>
        public string? Root { get; } = MenuStyles.In(plugins, menu, picked)?.Its.Root is { } named && menu.Elements.TryGetValue(named, out var top) && top.Parent is null ? named : null;

        public ILookup<string, KeyValuePair<string, MenuElement>> Under { get; } = menu.Elements.Take(MenuRecord.MostElements).ToLookup(e => e.Value.Parent ?? "", StringComparer.Ordinal);

        /// <summary>The list whose rows what's being made ready is in one of, or null for none.</summary>
        public MenuRows? Rows { get; set; }

        /// <summary>Whether a value moves, a row's among them.</summary>
        public bool Moves(string name) =>
            (Rows is { } rows && name.StartsWith(rows.As + ".", StringComparison.Ordinal) ? Model.List(rows.Bind)?.Value(name[(rows.As.Length + 1)..]) : Model.Value(name)) is { IsMoving: true };

        /// <summary>Whether it's a menu or in one, which can't be in it in its turn.</summary>
        public bool IsIn(MenuRecord menu) => Menu.Id == menu.Id || above?.IsIn(menu) == true;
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
